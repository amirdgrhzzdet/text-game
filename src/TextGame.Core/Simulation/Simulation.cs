namespace TextGame.Core;

/// <summary>Thrown when an automatic invariant check fails.</summary>
public sealed class InvariantException(string message) : Exception(message);

/// <summary>
/// The village simulation: the UI-independent "brain" of the game.
///
/// Approved design (v0.2) and the three fixes from the mathematical test:
///  1. Bread price is derived from the wheat price plus the baker's margin,
///     so it reacts gradually instead of jumping at the end of a drought.
///  2. Every farmer has a personal inventory and sells personally,
///     so hoarding (Bahram) is meaningful.
///  3. Every job has a defined daily buyer/income, so nobody silently
///     goes bankrupt.
///
/// Each day runs four phases in a fixed order:
///  event+production, market, consumption/needs, satisfaction/memory/report.
/// The run is deterministic: the same seed always gives the same result.
/// </summary>
public sealed class Simulation
{
    public const int DefaultSeed = 42;
    public const int DefaultDays = 100;

    private static readonly Dictionary<Good, double> BasePrice = new()
    {
        [Good.Wheat] = 0.8,
        [Good.Bread] = 1.0,
        [Good.Iron] = 1.6,
        [Good.Tools] = 5.0,
        [Good.Porridge] = 0.7,
    };

    private static readonly Dictionary<Good, double> TargetStock = new()
    {
        [Good.Wheat] = 45,
        [Good.Bread] = 18,
        [Good.Iron] = 14,
        [Good.Tools] = 3,
        [Good.Porridge] = 10,
    };

    private const double PriceCapFactor = 2.6;
    private const double PriceFloorFactor = 0.6;
    private const double BakerMargin = 0.36; // 0.8 / 1.25 + 0.36 = 1.0 base bread price

    private readonly List<Person> _people;
    private readonly Dictionary<string, Person> _byId;
    private readonly bool _droughtScenario;
    private XorShift _rng;
    private int _day;

    // Decisions the player can change by talking to people (stage 2).
    // Defaults reproduce the original simulation exactly.
    private double _bahramDroughtReserve = 7;
    private int _michaelCalmedUntilDay;
    private double _crisisImportThreshold = 32;

    // Ledger counters, used by the invariant checks.
    private readonly Dictionary<Good, double> _initialStock = new();
    private readonly Dictionary<Good, double> _produced = new();
    private readonly Dictionary<Good, double> _convertedIn = new();
    private readonly Dictionary<Good, double> _convertedOut = new();
    private readonly Dictionary<Good, double> _consumed = new();
    private readonly Dictionary<Good, double> _exported = new();
    private readonly Dictionary<Good, double> _imported = new();
    private double _initialMoney;
    private double _externalMoneyIn;
    private double _externalMoneyOut;
    private double _crisisImported;
    private double _playerBreadBoughtToday;
    private double _playerWorkWheatBonus;
    private double _playerWorkIronBonus;

    /// <summary>The player character, when this simulation backs a game session.</summary>
    public Person? Player { get; }

    /// <summary>Villagers (the player is not part of the automatic daily economy).</summary>
    public IReadOnlyList<Person> People => _people;

    /// <summary>Last completed day; 0 before the first day runs.</summary>
    public int Day => _day;

    public bool DroughtScenario => _droughtScenario;

    /// <summary>True when the next day to run falls in the drought window.</summary>
    public bool DroughtTomorrow => _droughtScenario && _day + 1 is >= 31 and <= 60;

    public Person PersonById(string id) => _byId[id];

    public double TotalStockOf(Good good) => TotalStock(good);

    /// <summary>Prices the market would use right now, from current stocks.</summary>
    public IReadOnlyDictionary<Good, double> CurrentPrices => ComputePrices();

    public Simulation(bool droughtScenario, int seed = DefaultSeed, Person? player = null)
    {
        _droughtScenario = droughtScenario;
        Player = player;
        _rng = new XorShift(seed);
        _people = CreatePeople();
        _byId = _people.ToDictionary(p => p.Id);
        SeedInitialStocks();
        SeedRelationships();

        foreach (Good good in Enum.GetValues<Good>())
        {
            _initialStock[good] = TotalStock(good);
            _produced[good] = _convertedIn[good] = _convertedOut[good] = 0;
            _consumed[good] = _exported[good] = _imported[good] = 0;
        }
        _initialMoney = _people.Sum(p => p.Money) + (Player?.Money ?? 0);
    }

    /// <summary>Runs one scenario. Drought days 31-60 when <paramref name="drought"/> is true.</summary>
    public static SimulationResult Run(bool drought, int seed = DefaultSeed, int days = DefaultDays)
        => new Simulation(drought, seed).RunInternal(days);

    // ---------------------------------------------------------------- setup

    private static List<Person> CreatePeople()
    {
        // Starting money, satisfaction, health and tool condition differ by
        // job, age and standing: the chief is not the unemployed youth.
        Person Make(string id, string name, int age, Job job, Traits traits,
            double money, double satisfaction, double health, double toolHealth = 85) =>
            new(id, name, age, job, traits)
            {
                Money = money,
                Satisfaction = satisfaction,
                Health = health,
                ToolHealth = toolHealth,
            };

        List<Person> people =
        [
            Make("arman", "آرمان", 42, Job.Farmer, new Traits(80, 30, 50, 25, 40), 45, 68, 88, 80),
            Make("sara", "سارا", 27, Job.Farmer, new Traits(45, 25, 85, 45, 55), 30, 74, 92, 88),
            Make("bahram", "بهرام", 34, Job.Farmer, new Traits(30, 80, 45, 85, 70), 55, 62, 90, 92),
            Make("yusuf", "یوسف", 38, Job.Baker, new Traits(70, 45, 55, 30, 50), 70, 66, 84),
            Make("rostam", "رستم", 45, Job.Miner, new Traits(65, 35, 40, 35, 45), 45, 60, 78, 70),
            Make("kaveh", "کاوه", 29, Job.Miner, new Traits(35, 55, 60, 75, 60), 35, 58, 88, 82),
            Make("davud", "داوود", 40, Job.Blacksmith, new Traits(75, 50, 45, 25, 55), 65, 64, 82),
            Make("nader", "نادر", 36, Job.Trader, new Traits(40, 85, 70, 80, 80), 120, 70, 86),
            Make("farhad", "فرهاد", 55, Job.Chief, new Traits(70, 20, 65, 30, 60), 160, 65, 76),
            // Michael: pampered and very proud, good with accounts and a sword,
            // set on taking power from his father at any price.
            Make("michael", "مایکل", 24, Job.ChiefSon, new Traits(20, 75, 45, 75, 98), 35, 55, 95),
            Make("mina", "مینا", 24, Job.Worker, new Traits(40, 25, 90, 50, 45), 14, 72, 90),
            Make("esmail", "اسماعیل", 60, Job.Repairer, new Traits(80, 20, 70, 20, 30), 28, 68, 68),
            // Amirhossein starts with almost nothing; his income is the
            // public-works wage and odd jobs, never money from nowhere.
            Make("amirhossein", "امیرحسین", 21, Job.Unemployed, new Traits(35, 35, 65, 65, 55), 4, 48, 86),
        ];
        // Temperament, goals, needs, family and land come from the
        // character profiles; decisions read them every day.
        foreach (Person person in people) CharacterProfiles.Apply(person);
        return people;
    }

    private void SeedInitialStocks()
    {
        // Starting stores, distributed into personal inventories. The baker
        // starts with a full day's ration plus a few loaves to sell, and the
        // trader with wheat and cooked porridge, the second food.
        _byId["arman"].InventoryMutable[Good.Wheat] = 10;
        _byId["sara"].InventoryMutable[Good.Wheat] = 7;
        _byId["bahram"].InventoryMutable[Good.Wheat] = 9;
        _byId["yusuf"].InventoryMutable[Good.Wheat] = 12;
        _byId["farhad"].InventoryMutable[Good.Wheat] = 8; // emergency reserve
        _byId["nader"].InventoryMutable[Good.Wheat] = 4;
        _byId["yusuf"].InventoryMutable[Good.Bread] = 18;
        _byId["nader"].InventoryMutable[Good.Porridge] = 6;
        _byId["rostam"].InventoryMutable[Good.Iron] = 4;
        _byId["kaveh"].InventoryMutable[Good.Iron] = 2;
        _byId["davud"].InventoryMutable[Good.Iron] = 5;
        _byId["davud"].InventoryMutable[Good.Tools] = 3;
    }

    private void SeedRelationships()
    {
        void Rel(string a, string b, double value)
        {
            _byId[a].RelationshipsMutable[b] = value;
            _byId[b].RelationshipsMutable[a] = value;
        }

        Rel("arman", "sara", 40);       // cooperation
        Rel("arman", "bahram", -20);    // rivalry
        Rel("rostam", "kaveh", 35);     // colleagues
        Rel("davud", "kaveh", 10);      // economic
        Rel("mina", "esmail", 45);      // friendship
        // One-sided: Amirhossein admires Sara and wants to learn from
        // her; she barely notices him yet.
        _byId["amirhossein"].RelationshipsMutable["sara"] = 35;
        _byId["sara"].RelationshipsMutable["amirhossein"] = 12;
        Rel("farhad", "michael", 5);    // father and son; Farhad knows what Michael wants
        Rel("nader", "michael", 30);    // the rent alliance: Nader installs, Michael repays
        Rel("nader", "farhad", -25);    // Farhad will not be bought; Nader squeezes him
        Rel("bahram", "michael", 10);   // money quietly backs the son
        Rel("bahram", "nader", 15);     // hoarder and monopolist understand each other
        Rel("sara", "michael", -10);    // idealist vs the pampered prince
        Rel("arman", "michael", -15);   // strict father vs the proud son
        Rel("davud", "rostam", 20);     // quality tool, quality customer
        Rel("yusuf", "arman", 15);      // steady wheat, steady bread
        Rel("mina", "amirhossein", 10); // two young workers
        Rel("esmail", "davud", 25);     // repairer and smith
    }

    private IEnumerable<Person> Farmers => _people.Where(p => p.Job == Job.Farmer);
    private IEnumerable<Person> Miners => _people.Where(p => p.Job == Job.Miner);
    private IEnumerable<Person> ToolUsers => _people.Where(p => p.Job is Job.Farmer or Job.Miner);

    // ------------------------------------------------------------------ run

    private SimulationResult RunInternal(int days)
    {
        var reports = new List<DayReport>();
        for (int i = 0; i < days; i++)
            reports.Add(StepDay());

        var summary = new SimulationSummary(
            _droughtScenario ? "drought" : "normal",
            reports.Max(r => r.Prices[Good.Bread]),
            _people.Sum(p => p.HungerDays),
            reports.Min(r => r.MeanSatisfaction),
            reports[^1].MeanSatisfaction,
            reports.Min(r => r.MichaelSatisfaction),
            reports[^1].MichaelSatisfaction,
            _people.Count(p => p.Money < 0.01),
            _crisisImported,
            Enum.GetValues<Good>().ToDictionary(g => g, TotalStock),
            _people.ToDictionary(p => p.Name, p => p.Money));

        return new SimulationResult(reports, summary, _people);
    }

    /// <summary>
    /// Runs exactly one day (the four fixed phases) and returns its report.
    /// A game session calls this once per player day; the 100-day experiment
    /// calls it in a loop, so both use identical rules.
    /// </summary>
    public DayReport StepDay()
    {
        int day = ++_day;
        bool drought = _droughtScenario && day is >= 31 and <= 60;
        bool recovery = _droughtScenario && day is >= 61 and <= 75;
        double rainFactor = drought ? 0.48 : recovery ? 1.12 : 1.0;
        var events = new List<string>();

        if (_droughtScenario && day == 31) events.Add("خشکسالی شروع شد");
        if (_droughtScenario && day == 61) events.Add("بارندگی برگشت");

        AssignLocations(day, drought);
        Produce(rainFactor, drought, events);
        Dictionary<Good, double> prices = ComputePrices();
        Decisions(prices, drought, day, events);
        Market(prices, drought, day, events);
        (double ration, double porridgeRation, int hungryCount) = Consume(prices, day, events);
        Satisfy(prices, ration + porridgeRation, drought, day, events);
        _playerBreadBoughtToday = 0;

        CheckInvariants(day, prices);

        return new DayReport(
            day,
            drought,
            prices,
            Enum.GetValues<Good>().ToDictionary(g => g, TotalStock),
            ration,
            porridgeRation,
            hungryCount,
            _people.Average(p => p.Satisfaction),
            _byId["michael"].Satisfaction,
            events);
    }

    /// <summary>Where everyone is today: at their work, with a living rhythm.</summary>
    public void AssignLocations(int day, bool drought)
    {
        foreach (Person person in _people)
        {
            person.LocationId = person.Job switch
            {
                Job.Farmer => "farm",
                Job.Baker => "bakery",
                Job.Miner => "mine",
                Job.Blacksmith => "smithy",
                Job.Trader => "market",
                Job.Chief => drought && day % 5 == 0 ? "square" : "chief-house",
                // Michael courts the square, more so in a crisis.
                Job.ChiefSon => (drought ? day % 2 == 0 : day % 3 == 0) ? "square" : "chief-house",
                Job.Worker => day % 2 == 1 ? "farm" : "square",
                Job.Repairer => day % 2 == 1 ? "smithy" : "market",
                // Amirhossein shadows Sara at the farm to learn, when he
                // has not given up and left the village.
                Job.Unemployed => person.LeftVillage ? "market"
                    : day % 3 == 1 ? "farm" : day % 3 == 0 ? "market" : "square",
                _ => "square",
            };
        }
    }

    // ------------------------------------------------- player-facing actions
    // The player trades with real villagers at real prices; every transfer
    // stays inside the same goods/money ledger the invariant checks verify.

    /// <summary>Buys bread from the baker at the current market price.</summary>
    public bool TryPlayerBuyBread(double quantity, out double cost, out string failure)
    {
        cost = 0;
        failure = "";
        if (Player is null) { failure = "بازیکنی در این شبیه‌سازی نیست."; return false; }
        Person baker = _byId["yusuf"];
        double price = ComputePrices()[Good.Bread];
        cost = quantity * price;
        if (quantity <= 0) { failure = "مقدار خرید باید بیشتر از صفر باشد."; return false; }
        if (baker.InventoryMutable[Good.Bread] < quantity)
        { failure = $"نانوایی فقط {baker.InventoryMutable[Good.Bread]:0.0} نان دارد."; return false; }
        if (Player.Money < cost)
        { failure = $"پولت کافی نیست؛ این خرید {cost:0.00} سکه می‌شود و تو {Player.Money:0.00} سکه داری."; return false; }
        baker.InventoryMutable[Good.Bread] -= quantity;
        Player.InventoryMutable[Good.Bread] += quantity;
        Pay(Player, baker, cost);
        _playerBreadBoughtToday += quantity;
        return true;
    }

    /// <summary>Buys cooked wheat porridge (the second food) from the trader.</summary>
    public bool TryPlayerBuyPorridge(double quantity, out double cost, out string failure)
    {
        cost = 0;
        failure = "";
        if (Player is null) { failure = "بازیکنی در این شبیه‌سازی نیست."; return false; }
        Person trader = _byId["nader"];
        double price = ComputePrices()[Good.Porridge];
        cost = quantity * price;
        if (quantity <= 0) { failure = "مقدار خرید باید بیشتر از صفر باشد."; return false; }
        if (trader.InventoryMutable[Good.Porridge] < quantity)
        { failure = $"بازار فقط {trader.InventoryMutable[Good.Porridge]:0.0} واحد آش گندم دارد."; return false; }
        if (Player.Money < cost)
        { failure = $"پولت کافی نیست؛ این خرید {cost:0.00} سکه می‌شود و تو {Player.Money:0.00} سکه داری."; return false; }
        trader.InventoryMutable[Good.Porridge] -= quantity;
        Player.InventoryMutable[Good.Porridge] += quantity;
        Pay(Player, trader, cost);
        return true;
    }

    /// <summary>
    /// A day of player labour. The wage comes from real employers and the
    /// extra output is real goods in the ledger, produced by the work.
    /// Weakness (low health, hunger) cuts both wage and output.
    /// </summary>
    public (bool Ok, string Message) PlayerWork(string kind)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        double strength = Player.Health < 15 ? 0 : Player.Health < 35 ? 0.5 : 1.0;
        if (strength <= 0)
            return (false, "آن‌قدر ضعیفی که امروز نمی‌توانی کار کنی؛ اول غذا بخور و استراحت کن.");
        if (Player.HungerStreak >= 2) strength *= 0.7;

        switch (kind)
        {
            case "farm":
            {
                double wage = 2.2 * strength;
                double paid = 0;
                foreach (Person farmer in Farmers) paid += Pay(farmer, Player, wage / 3);
                double bonus = 1.2 * strength;
                foreach (Person farmer in Farmers) farmer.InventoryMutable[Good.Wheat] += bonus / 3;
                _produced[Good.Wheat] += bonus;
                _playerWorkWheatBonus += bonus;
                return (true, $"در مزرعه کار کردی؛ {paid:0.00} سکه مزد گرفتی و {bonus:0.0} واحد گندم بیشتر برداشت شد.");
            }
            case "mine":
            {
                double wage = 2.6 * strength;
                double paid = 0;
                foreach (Person miner in Miners) paid += Pay(miner, Player, wage / 2);
                double bonus = 0.5 * strength;
                foreach (Person miner in Miners) miner.InventoryMutable[Good.Iron] += bonus / 2;
                _produced[Good.Iron] += bonus;
                _playerWorkIronBonus += bonus;
                return (true, $"در معدن کار کردی؛ {paid:0.00} سکه مزد گرفتی و {bonus:0.0} واحد آهن بیشتر بیرون آمد.");
            }
            case "market":
            {
                Person trader = _byId["nader"];
                double wage = 1.8 * strength;
                double paid = Pay(trader, Player, wage);
                return (true, $"در بازار بار جابه‌جا کردی و دکان را مرتب کردی؛ نادر {paid:0.00} سکه مزدت را داد.");
            }
            default:
                return (false, "اینجا کاری برای امروز نیست.");
        }
    }

    /// <summary>Player gives money to a villager (gift, help, contribution).</summary>
    public bool TryPlayerGiveMoney(Person villager, double amount)
    {
        if (Player is null || amount <= 0 || Player.Money < amount) return false;
        Pay(Player, villager, amount);
        return true;
    }

    /// <summary>A villager gives money to the player (reward, payment).</summary>
    public bool TryNpcGiveMoney(Person villager, double amount)
    {
        if (Player is null || amount <= 0 || villager.Money < amount) return false;
        Pay(villager, Player, amount);
        return true;
    }

    /// <summary>Player eats one bread from their own stock; false when hungry.</summary>
    public bool PlayerEatBread()
    {
        if (Player is null || Player.InventoryMutable[Good.Bread] < 1) return false;
        Player.InventoryMutable[Good.Bread] -= 1;
        _consumed[Good.Bread] += 1;
        return true;
    }

    /// <summary>Player eats one porridge from their own stock; false when none.</summary>
    public bool PlayerEatPorridge()
    {
        if (Player is null || Player.InventoryMutable[Good.Porridge] < 1) return false;
        Player.InventoryMutable[Good.Porridge] -= 1;
        _consumed[Good.Porridge] += 1;
        return true;
    }

    // ------------------------------------------- decisions changed by talking

    /// <summary>Bahram agrees to keep a smaller reserve and sell more wheat.</summary>
    public void PersuadeBahramToSellMore() => _bahramDroughtReserve = 4;

    /// <summary>Michael holds back his public criticism until the given day.</summary>
    public void CalmMichaelUntil(int day) => _michaelCalmedUntilDay = Math.Max(_michaelCalmedUntilDay, day);

    /// <summary>The chief starts crisis wheat imports earlier (higher stock trigger).</summary>
    public void ChiefImportsEarlier() => _crisisImportThreshold = 40;

    // ------------------------------------------------------- phase 1: produce

    private void Produce(double rainFactor, bool drought, List<string> events)
    {
        // Esmail repairs the most worn tool a little each day.
        Person worn = ToolUsers.MinBy(p => p.ToolHealth)!;
        Person esmail = _byId["esmail"];
        double repair = esmail.Health < 35 ? 0.3 : 0.6; // at 60, his body sets the pace
        worn.ToolHealth = Clamp(worn.ToolHealth + repair, 0, 100);

        double totalWheat = TotalStock(Good.Wheat);
        double stockFactor = totalWheat > 85 ? 0.4 : totalWheat > 60 ? 0.7 : 1.0;

        foreach (Person farmer in Farmers)
        {
            double toolFactor = 0.62 + 0.38 * (farmer.ToolHealth / 100);
            double healthFactor = 0.7 + 0.3 * (farmer.Health / 100);
            double output = 5.3 * farmer.LandFactor * toolFactor * healthFactor * rainFactor * stockFactor * _rng.Uniform(0.9, 1.1);
            farmer.InventoryMutable[Good.Wheat] += output;
            _produced[Good.Wheat] += output;
            farmer.ToolHealth = Clamp(farmer.ToolHealth - 1.15, 0, 100);
        }

        // Mina's farm labour, shared between the farmers she helps.
        double minaHelp = 0.9 * rainFactor;
        foreach (Person farmer in Farmers) farmer.InventoryMutable[Good.Wheat] += minaHelp / 3;
        _produced[Good.Wheat] += minaHelp;

        double totalIron = TotalStock(Good.Iron);
        foreach (Person miner in Miners)
        {
            double toolFactor = 0.55 + 0.45 * (miner.ToolHealth / 100);
            double healthFactor = 0.55 + 0.45 * (miner.Health / 100);
            double ironStockFactor = totalIron > 30 ? 0.3 : 1.0;
            double output = 1.0 * toolFactor * healthFactor * ironStockFactor * _rng.Uniform(0.9, 1.1);
            miner.InventoryMutable[Good.Iron] += output;
            _produced[Good.Iron] += output;
            miner.ToolHealth = Clamp(miner.ToolHealth - 1.5, 0, 100);
        }

        // Baker converts his own wheat: 1 wheat -> 1.25 bread. He bakes for
        // the whole village ration plus a few loaves to sell, so a normal
        // day really has bread for everyone; scarcity comes from wheat.
        Person baker = _byId["yusuf"];
        // Bread the player already took today is not silently replaced:
        // today's baking was for today's ration.
        double needWheat = Math.Max(0, (_people.Count(p => !p.LeftVillage) + 3 - baker.InventoryMutable[Good.Bread] - _playerBreadBoughtToday) / 1.25);
        double usedWheat = Math.Min(baker.InventoryMutable[Good.Wheat], Math.Min(needWheat, 16));
        baker.InventoryMutable[Good.Wheat] -= usedWheat;
        baker.InventoryMutable[Good.Bread] += usedWheat * 1.25;
        _convertedIn[Good.Wheat] += usedWheat;
        _convertedOut[Good.Bread] += usedWheat * 1.25;

        // Trader cooks wheat porridge, the second food: 1 wheat -> 1 porridge.
        // Less efficient than bread, so it is the fallback, not the staple.
        Person trader = _byId["nader"];
        double porridgeNeed = Math.Max(0, 6 - trader.InventoryMutable[Good.Porridge]);
        double cooked = Math.Min(trader.InventoryMutable[Good.Wheat], porridgeNeed);
        trader.InventoryMutable[Good.Wheat] -= cooked;
        trader.InventoryMutable[Good.Porridge] += cooked;
        _convertedIn[Good.Wheat] += cooked;
        _convertedOut[Good.Porridge] += cooked;

        // Blacksmith converts his own iron: 3 iron -> 1 tool, while spares are low.
        Person smith = _byId["davud"];
        if (smith.InventoryMutable[Good.Tools] < 3 && smith.InventoryMutable[Good.Iron] >= 1.5)
        {
            double made = Math.Min(0.25, smith.InventoryMutable[Good.Iron] / 3);
            smith.InventoryMutable[Good.Iron] -= made * 3;
            smith.InventoryMutable[Good.Tools] += made;
            _convertedIn[Good.Iron] += made * 3;
            _convertedOut[Good.Tools] += made;
        }

        // Tool replacement for the most worn worker, bought from the smith.
        if (worn.ToolHealth < 35 && smith.InventoryMutable[Good.Tools] >= 1)
        {
            smith.InventoryMutable[Good.Tools] -= 1;
            _consumed[Good.Tools] += 1; // the worn-out tool is discarded
            worn.ToolHealth = 100;
            Pay(worn, smith, PriceOf(Good.Tools, TotalStock(Good.Tools)));
            events.Add($"{worn.Name} ابزار تازه خرید");
            worn.MemoryMutable.Add($"ابزار تازه از داوود خرید");
        }
    }

    // -------------------------------------------------------- phase 2: market

    private void Market(Dictionary<Good, double> prices, bool drought, int day, List<string> events)
    {
        Person baker = _byId["yusuf"];
        Person smith = _byId["davud"];
        Person trader = _byId["nader"];
        Person chief = _byId["farhad"];

        // Baker buys wheat for tomorrow from each farmer personally (fix 2).
        // Each farmer keeps a personal reserve; Bahram hoards in a drought.
        double bakerWants = Math.Max(0, 16 - baker.InventoryMutable[Good.Wheat]);
        foreach (Person farmer in Farmers)
        {
            if (bakerWants <= 0) break;
            double reserve = farmer.Id switch
            {
                // Arman feeds Maryam, Dina and Daniel before the market:
                // his family reserve comes first, drought or not.
                "arman" => drought ? 6 : 4.5,
                "bahram" => drought ? _bahramDroughtReserve : 3, // hoards when greedy
                _ => 1.0,                                        // Sara sells freely
            };
            double offer = Math.Max(0, farmer.InventoryMutable[Good.Wheat] - reserve);
            double qty = Math.Min(offer, bakerWants);
            qty = Math.Min(qty, baker.Money / prices[Good.Wheat]);
            if (qty <= 0) continue;
            farmer.InventoryMutable[Good.Wheat] -= qty;
            baker.InventoryMutable[Good.Wheat] += qty;
            Pay(baker, farmer, qty * prices[Good.Wheat]);
            bakerWants -= qty;
        }

        // If farmers could not supply him, the chief releases emergency wheat.
        if (bakerWants > 0 && chief.InventoryMutable[Good.Wheat] > 0)
        {
            double qty = Math.Min(chief.InventoryMutable[Good.Wheat], bakerWants);
            chief.InventoryMutable[Good.Wheat] -= qty;
            baker.InventoryMutable[Good.Wheat] += qty;
            Pay(baker, chief, qty * prices[Good.Wheat]);
            if (drought) events.Add($"کدخدا {qty:0.0} واحد گندم از ذخیره اضطراری داد");
        }

        // Trader buys wheat for tomorrow's porridge from the farmers.
        double traderWants = Math.Max(0, 6 - trader.InventoryMutable[Good.Wheat]);
        foreach (Person farmer in Farmers)
        {
            if (traderWants <= 0) break;
            double offer = Math.Max(0, farmer.InventoryMutable[Good.Wheat] - 2);
            double qty = Math.Min(offer, traderWants);
            qty = Math.Min(qty, trader.Money / prices[Good.Wheat]);
            if (qty <= 0) continue;
            farmer.InventoryMutable[Good.Wheat] -= qty;
            trader.InventoryMutable[Good.Wheat] += qty;
            // Monopoly margin: the village has no other buyer, so Nader
            // pays a little under the market price and keeps the rest.
            Pay(trader, farmer, qty * prices[Good.Wheat] * 0.97);
            traderWants -= qty;
        }

        // Miners sell iron daily: smith first (fix 3), trader takes the rest.
        foreach (Person miner in Miners)
        {
            double offer = Math.Max(0, miner.InventoryMutable[Good.Iron] - 1);
            double smithWants = Math.Max(0, 7 - smith.InventoryMutable[Good.Iron]);
            double toSmith = Math.Min(offer, smithWants);
            toSmith = Math.Min(toSmith, smith.Money / (prices[Good.Iron] * 0.9));
            if (toSmith > 0)
            {
                miner.InventoryMutable[Good.Iron] -= toSmith;
                smith.InventoryMutable[Good.Iron] += toSmith;
                Pay(smith, miner, toSmith * prices[Good.Iron] * 0.9);
                offer -= toSmith;
            }
            if (offer > 0)
            {
                double toTrader = Math.Min(offer, trader.Money / (prices[Good.Iron] * 0.9));
                miner.InventoryMutable[Good.Iron] -= toTrader;
                trader.InventoryMutable[Good.Iron] += toTrader;
                Pay(trader, miner, toTrader * prices[Good.Iron] * 0.9);
            }
        }

        // Trader exports surplus wheat and iron out of the village (fix 3).
        if (TotalStock(Good.Wheat) > 60)
        {
            foreach (Person farmer in Farmers)
            {
                double qty = Math.Min(Math.Max(0, farmer.InventoryMutable[Good.Wheat] - 8), 1.5);
                if (qty <= 0) continue;
                farmer.InventoryMutable[Good.Wheat] -= qty;
                _exported[Good.Wheat] += qty;
                double revenue = qty * prices[Good.Wheat];
                _externalMoneyIn += revenue;
                farmer.Money += revenue * 0.6;
                trader.Money += revenue * 0.4;
            }
        }
        if (trader.InventoryMutable[Good.Iron] > 2)
        {
            double qty = trader.InventoryMutable[Good.Iron] - 2;
            trader.InventoryMutable[Good.Iron] -= qty;
            _exported[Good.Iron] += qty;
            double revenue = qty * prices[Good.Iron];
            _externalMoneyIn += revenue;
            trader.Money += revenue;
        }

        // Smith makes export metal goods when iron is plentiful (fix 3).
        if (smith.InventoryMutable[Good.Iron] > 4 && smith.InventoryMutable[Good.Tools] >= 3)
        {
            double made = Math.Min(0.4, smith.InventoryMutable[Good.Iron] / 3);
            smith.InventoryMutable[Good.Iron] -= made * 3;
            _convertedIn[Good.Iron] += made * 3;
            _convertedOut[Good.Tools] += made;
            _exported[Good.Tools] += made; // leaves the village as metal goods
            double revenue = made * BasePrice[Good.Tools] * 1.6;
            _externalMoneyIn += revenue;
            smith.Money += revenue * 0.7;
            trader.Money += revenue * 0.3;
        }

        // Taxes fund the chief; farmers pay land tax (fix 3).
        foreach (Person person in _people)
            if (person.Id != "farhad")
                Pay(person, chief, person.Job == Job.Farmer ? 0.70 : 0.10);

        // Wages and allowances: every job has a defined daily income (fix 3).
        Pay(chief, _byId["mina"], 0.25);
        Pay(chief, _byId["esmail"], 0.25);
        Pay(chief, _byId["michael"], 1.4);       // allowance: pampered, spends it
        if (!_byId["amirhossein"].LeftVillage)
            Pay(chief, _byId["amirhossein"], 0.85);  // public-works wage: his real income
        foreach (Person farmer in Farmers) Pay(farmer, _byId["mina"], 0.15);
        foreach (Person user in ToolUsers)
        {
            Pay(user, _byId["esmail"], 0.05);    // repairs
            // Davud's maintenance fee follows iron scarcity: quality
            // costs more exactly when tools are hardest to replace.
            Pay(user, smith, 0.12 * Clamp(prices[Good.Iron] / BasePrice[Good.Iron], 0.8, 2.2));
        }

        // Baker's operating costs recirculate his margin.
        double breadRevenueEstimate = _people.Count * prices[Good.Bread] * 0.85;
        Pay(baker, _byId["mina"], breadRevenueEstimate * 0.05);
        Pay(baker, _byId["esmail"], breadRevenueEstimate * 0.06);
        Pay(baker, chief, breadRevenueEstimate * 0.18);
        if (!_byId["amirhossein"].LeftVillage)
            Pay(baker, _byId["amirhossein"], breadRevenueEstimate * 0.02);

        // Non-food living costs at the trader's shop; most of it is restocked
        // from outside, so that money leaves the village.
        Pay(_byId["michael"], trader, drought ? 0.16 : 0.30); // pampered spending; in a crisis he hoards for power
        double shopRevenue = 0;
        foreach (Person person in _people)
            if (person.Id != "nader")
                shopRevenue += Pay(person, trader, 0.08);
        double restock = Math.Min(trader.Money, shopRevenue * 0.62); // monopoly keeps more in the village — in Nader's pocket
        trader.Money -= restock;
        _externalMoneyOut += restock;

        // Crisis import: chief buys wheat from outside, capped per day and total.
        // Pressure from Nader and his son ties Farhad's hands: the more
        // squeezed he is, the earlier he must act to keep the peace.
        double importThreshold = _crisisImportThreshold
            + Math.Min(6, chief.ProgressOf("pressure"));
        if (drought && TotalStock(Good.Wheat) < importThreshold && _crisisImported < 25)
        {
            double unitCost = BasePrice[Good.Wheat] * 2.2;
            double qty = Math.Min(2.0, Math.Min(importThreshold - TotalStock(Good.Wheat), 25 - _crisisImported));
            qty = Math.Min(qty, chief.Money / unitCost);
            if (qty > 0)
            {
                chief.Money -= qty * unitCost;
                _externalMoneyOut += qty * unitCost;
                chief.InventoryMutable[Good.Wheat] += qty;
                _imported[Good.Wheat] += qty;
                _crisisImported += qty;
                if (day is 31 or 40 or 50)
                    events.Add($"کدخدا {qty:0.0} واحد گندم وارد کرد");
            }
        }
    }


    // ------------------------------------- phase 2.5: character decisions
    // Nobody here is a flag. Each act is scored from traits, temperament,
    // today's pressure and relationships (DecisionSystem), and only
    // happens when it beats doing nothing. Money and goods always move
    // between real people or across the village border in the ledger.

    private void Decisions(Dictionary<Good, double> prices, bool drought, int day, List<string> events)
    {
        ArmanDecides(day, events);
        SaraDecides(day, events);
        BahramDecides(prices, drought, day, events);
        KavehDecides(prices, day, events);
        NaderDecides(drought, day, events);
        MichaelDecides(drought, day, events);
        AmirhosseinDecides(day, events);
        MinaDecides(day, events);
    }

    private void ArmanDecides(int day, List<string> events)
    {
        Person arman = _byId["arman"];
        // Saving for the church cross: only after the family's reserve
        // and a safety margin of money are secure. Faith pulls, caution
        // and four mouths hold him back.
        if (day % 7 != 0 || arman.ProgressOf("church-cross-done") > 0) return;
        double score = DecisionSystem.Utility(arman,
            faith: 0.9, strictness: 0.3, caution: -0.4,
            pressure: -DecisionSystem.NeedPressure(arman));
        if (score < 0.55 || arman.Money < 46 || arman.InventoryMutable[Good.Wheat] < 3.5)
            return;
        double saved = Math.Min(1.4, arman.Money - 42);
        arman.Money -= saved;
        _externalMoneyOut += saved; // set aside for the church, outside the village
        double total = arman.ProgressOf("church-cross") + saved;
        arman.GoalProgressMutable["church-cross"] = total;
        if (total >= 8)
        {
            arman.GoalProgressMutable["church-cross-done"] = 1;
            arman.Satisfaction = Clamp(arman.Satisfaction + 6, 0, 100);
            events.Add("آرمان پس‌اندازش را کامل کرد و صلیب کلیسا را برای خانه‌اش خرید");
            RelationshipSystem.Remember(arman, day,
                "صلیب کلیسا را خریدم؛ خانه‌ام زیر سایه ایمان است.");
        }
    }

    private void SaraDecides(int day, List<string> events)
    {
        Person sara = _byId["sara"];
        // Idealist and social: she shares with whoever is worst off,
        // and her talking carries the village's news — which is also
        // why Michael's smearing never fully lands.
        if (day % 3 == 0)
        {
            Person? needy = _people
                .Where(p => p.Id != "sara" && !p.LeftVillage
                            && (p.HungerStreak > 0 || p.Satisfaction < 45))
                .OrderByDescending(p => p.HungerStreak)
                .ThenBy(p => p.Money)
                .FirstOrDefault();
            double score = DecisionSystem.Utility(sara,
                idealism: 0.8, social: 0.6, greed: -0.5,
                relationship: needy is null ? 0 : RelationshipSystem.Get(sara, needy.Id) * 2);
            if (needy is not null && score > 0.75)
            {
                if (needy.Job == Job.Farmer && sara.InventoryMutable[Good.Wheat] > 4)
                {
                    sara.InventoryMutable[Good.Wheat] -= 0.6;
                    needy.InventoryMutable[Good.Wheat] += 0.6;
                }
                else if (sara.Money > 18)
                {
                    Pay(sara, needy, 0.5);
                }
                else return;
                RelationshipSystem.Adjust(sara, needy, 2);
                if (day % 18 == 0)
                {
                    events.Add($"سارا از سهم خودش به {needy.Name} کمک کرد و خبرهای روستا را همه‌جا پخش کرد");
                    RelationshipSystem.Remember(needy, day, "سارا وقتی وضعم بد بود کمکم کرد.");
                }
            }
        }
    }

    private void BahramDecides(Dictionary<Good, double> prices, bool drought, int day, List<string> events)
    {
        Person bahram = _byId["bahram"];
        Person baker = _byId["yusuf"];
        Person farhad = _byId["farhad"];

        // Livestock from his father's inheritance: a weekly outside sale.
        if (day % 7 == 2)
        {
            _externalMoneyIn += 0.8;
            bahram.Money += 0.8;
        }

        // The secret cellar: when wheat is dear or drought bites, stock
        // above his open reserve disappears underground where the baker
        // cannot buy it. Greed and risk pull; caution barely whispers.
        double hoardScore = DecisionSystem.Utility(bahram,
            greed: 0.9, risk: 0.5, ambition: 0.4, caution: -0.3,
            pressure: Math.Max(0, prices[Good.Wheat] - BasePrice[Good.Wheat]));
        if ((drought || prices[Good.Wheat] > 1.0) && hoardScore > 0.8
            && bahram.HiddenWheat < 10)
        {
            double move = Math.Min(0.55,
                Math.Max(0, bahram.InventoryMutable[Good.Wheat] - (drought ? _bahramDroughtReserve : 3)));
            bahram.InventoryMutable[Good.Wheat] -= move;
            bahram.HiddenWheat += move;
        }

        // Selling from the cellar at a premium when the baker is short:
        // hoarding was never about eating it himself.
        if (bahram.HiddenWheat > 0.5 && baker.InventoryMutable[Good.Wheat] < 8
            && prices[Good.Wheat] > 1.05 && baker.Money > 4)
        {
            double qty = Math.Min(3.0, bahram.HiddenWheat);
            qty = Math.Min(qty, baker.Money / (prices[Good.Wheat] * 1.15));
            if (qty > 0.1)
            {
                bahram.HiddenWheat -= qty;
                baker.InventoryMutable[Good.Wheat] += qty;
                Pay(baker, bahram, qty * prices[Good.Wheat] * 1.15);
                if (day % 7 == 0)
                    events.Add("بهرام در اوج گرانی، گندم را با قیمت بالا به نانوا فروخت؛ معلوم نیست از کجا آورده بود");
            }
        }

        // Suspicion grows with the hidden pile and with hungry days.
        // Discovery is a real risk, not a scripted day.
        if (bahram.HiddenWheat > 1)
        {
            bahram.Suspicion = Clamp(
                bahram.Suspicion + bahram.HiddenWheat * 0.004
                + (prices[Good.Bread] > 1.25 ? 0.02 : 0), 0, 1);
            if (_rng.Uniform(0, 1) < bahram.Suspicion * 0.12)
            {
                double seized = bahram.HiddenWheat;
                bahram.HiddenWheat = 0;
                farhad.InventoryMutable[Good.Wheat] += seized;
                double fine = Pay(bahram, farhad, Math.Min(16, bahram.Money * 0.22));
                bahram.CellarDiscovered = true;
                bahram.Suspicion = 0;
                bahram.Satisfaction = Clamp(bahram.Satisfaction - 8, 0, 100);
                farhad.Satisfaction = Clamp(farhad.Satisfaction + 3, 0, 100);
                foreach (Person person in _people)
                    if (person.Id != "bahram")
                        RelationshipSystem.Adjust(person, bahram, -6);
                events.Add($"زیرزمین مخفی بهرام لو رفت؛ فرهاد {seized:0.0} واحد گندم احتکارشده را مصادره و {fine:0.0} سکه جریمه‌اش کرد");
                RelationshipSystem.Remember(bahram, day,
                    "زیرزمینم لو رفت و فرهاد گندم و پولم را گرفت؛ این را جبران می‌کنم.");
                RelationshipSystem.Remember(farhad, day,
                    "احتکار بهرام را پیدا و مصادره کردم؛ فساد را تحمل نمی‌کنم.");
            }
        }

        // His money backs people or moves against them — in a crisis he
        // quietly funds Michael. Theft and killing are not his way;
        // there is deliberately no such action anywhere in his scoring.
        if (drought && day % 10 == 0 && bahram.Money > 42)
        {
            double score = DecisionSystem.Utility(bahram,
                greed: 0.4, ambition: 0.6, risk: 0.3,
                relationship: RelationshipSystem.Get(bahram, "michael"));
            if (score > 0.75)
            {
                Pay(bahram, _byId["michael"], 2.0);
                _byId["michael"].GoalProgressMutable["supporters"] =
                    Math.Min(7, _byId["michael"].ProgressOf("supporters") + 0.2);
                RelationshipSystem.Adjust(bahram, _byId["michael"], 2);
                RelationshipSystem.Remember(bahram, day,
                    "به مایکل پول رساندم؛ وقتی قدرت عوض شود، طلبم را پس می‌گیرم.");
            }
        }
    }

    private void KavehDecides(Dictionary<Good, double> prices, int day, List<string> events)
    {
        Person kaveh = _byId["kaveh"];
        Person rostam = _byId["rostam"];
        if (kaveh.ProgressOf("tool-theft") > 0) return;

        // Stealing his friend's tool needs all of it at once: tools far
        // too expensive, his own tool worn, empty pockets, and a
        // character that bends that way. Otherwise he just endures.
        double toolPrice = prices[Good.Tools];
        double pressure = Math.Max(0, toolPrice / BasePrice[Good.Tools] - 1)
                          + Math.Max(0, 40 - kaveh.ToolHealth) / 40.0
                          + (kaveh.Money < toolPrice ? 0.55 : 0)
                          + DecisionSystem.NeedPressure(kaveh) * 0.5;
        double score = DecisionSystem.Utility(kaveh,
            greed: 0.35, risk: 0.45, ambition: 0.25, loyalty: -0.55,
            pressure: pressure,
            relationship: -RelationshipSystem.Get(kaveh, "rostam") / 2);
        if (toolPrice < BasePrice[Good.Tools] * 1.6
            || kaveh.ToolHealth >= 40
            || kaveh.Money >= toolPrice
            || score < 1.75)
            return;

        double stolenHealth = rostam.ToolHealth;
        rostam.ToolHealth = Math.Max(10, kaveh.ToolHealth - 15);
        kaveh.ToolHealth = stolenHealth;
        kaveh.GoalProgressMutable["tool-theft"] = 1;
        bool discovered = _rng.Uniform(0, 1) < 0.7;
        if (discovered)
        {
            RelationshipSystem.Adjust(kaveh, rostam, -45);
            rostam.Satisfaction = Clamp(rostam.Satisfaction - 8, 0, 100);
            kaveh.Satisfaction = Clamp(kaveh.Satisfaction - 4, 0, 100);
            double fine = Pay(kaveh, _byId["farhad"], Math.Min(4, kaveh.Money * 0.3));
            events.Add($"کاوه ابزار رستم را دزدید و لو رفت؛ فرهاد {fine:0.0} سکه جریمه‌اش کرد و رستم دیگر به او اعتماد ندارد");
            RelationshipSystem.Remember(rostam, day,
                "کاوه ابزارم را دزدید؛ رفاقت معدن با او تمام شد.");
            RelationshipSystem.Remember(kaveh, day,
                "ابزار رستم را دزدیدم و لو رفتم؛ شرم و جریمه‌اش ماند.");
        }
        else
        {
            RelationshipSystem.Adjust(kaveh, rostam, -15);
            events.Add("ابزار خوب رستم گم شد و ابزار فرسوده‌ای جایش ماند؛ رستم به کاوه بدگمان است");
            RelationshipSystem.Remember(rostam, day,
                "ابزارم گم شد؛ دلم گواهی می‌دهد کار کاوه است، ولی مدرک ندارم.");
            RelationshipSystem.Remember(kaveh, day,
                "ابزار رستم را برداشتم و کسی نفهمید؛ هنوز دستم می‌لرزد.");
        }
    }

    private void NaderDecides(bool drought, int day, List<string> events)
    {
        Person nader = _byId["nader"];
        Person michael = _byId["michael"];
        Person farhad = _byId["farhad"];

        // Contacts in other villages and towns: he returns with wheat
        // bought outside — at his price, of course.
        if (day % 21 == 0 && nader.Money > 20)
        {
            double qty = 3.0;
            double cost = qty * BasePrice[Good.Wheat] * 1.5;
            nader.Money -= cost;
            _externalMoneyOut += cost;
            nader.InventoryMutable[Good.Wheat] += qty;
            _imported[Good.Wheat] += qty;
            events.Add("نادر از سفر برگشت و با خودش گندم از شهر آورد؛ به قیمت خودش می‌فروشد");
        }

        // Funding Michael is an investment: a rent-giving chief's son
        // repays in monopoly and favours.
        if (day % 7 == 3 && nader.Money > 35 && (drought || day > 20))
        {
            double score = DecisionSystem.Utility(nader,
                greed: 0.7, ambition: 0.7, corruptibility: 0.5,
                relationship: RelationshipSystem.Get(nader, "michael"));
            if (score > 1.0)
            {
                double amount = Math.Min(3.0, nader.Money * 0.025);
                Pay(nader, michael, amount);
                michael.GoalProgressMutable["supporters"] =
                    Math.Min(7, michael.ProgressOf("supporters") + 0.25);
                farhad.GoalProgressMutable["pressure"] =
                    farhad.ProgressOf("pressure") + 0.7;
                farhad.Satisfaction = Clamp(farhad.Satisfaction - 0.6, 0, 100);
                RelationshipSystem.Adjust(nader, michael, 2);
                if (day % 28 == 3)
                {
                    events.Add("نادر بی‌سروصدا به مایکل پول رساند؛ همه می‌دانند این پول مجانی نیست");
                    RelationshipSystem.Remember(farhad, day,
                        "نادر دارد پسرم را می‌خرد تا روستا را انحصاری خودش کند.");
                }
            }
        }

        // The bribe Farhad always refuses — and the refusal itself
        // tightens the squeeze on him.
        if (day % 28 == 0 && nader.Money > 30)
        {
            double refusal = DecisionSystem.Utility(farhad,
                faith: 0.8, strictness: 0.7, idealism: 0.6, corruptibility: -0.9);
            if (refusal > 0.8)
            {
                RelationshipSystem.Adjust(nader, farhad, -3);
                farhad.GoalProgressMutable["pressure"] =
                    farhad.ProgressOf("pressure") + 1;
                farhad.Satisfaction = Clamp(farhad.Satisfaction - 0.4, 0, 100);
                events.Add("نادر خواست فرهاد را با پول نرم کند؛ فرهاد رد کرد و فشار روی کدخدا بیشتر شد");
                RelationshipSystem.Remember(farhad, day,
                    "نادر رشوه آورد و پسش زدم؛ دست‌وپایم دارد بسته می‌شود، ولی فساد را تحمل نمی‌کنم.");
            }
        }
    }

    private void MichaelDecides(bool drought, int day, List<string> events)
    {
        Person michael = _byId["michael"];
        // Supporters grow out of crisis and grievance, and Sara's
        // talking blunts his smearing. Recruiting costs real money
        // paid to real people who remember it.
        double before = michael.ProgressOf("supporters");
        double growth = (drought ? 0.025 : 0.008) * michael.Traits.Ambition / 100.0
                        - _byId["sara"].Temperament.Talkative / 100.0 * 0.012;
        if (day > _michaelCalmedUntilDay)
            michael.GoalProgressMutable["supporters"] =
                Math.Clamp(before + growth, 0, 7); // a village of 13 has limits

        if (day % 5 == 0 && michael.Money > 12 && day > _michaelCalmedUntilDay)
        {
            Person recruit = new[] { "mina", "amirhossein", "kaveh" }
                .Select(id => _byId[id])
                .Where(p => !p.LeftVillage)
                .MinBy(p => p.Money)!;
            double score = DecisionSystem.Utility(michael,
                ambition: 0.9, pride: 0.5, greed: -0.3,
                relationship: RelationshipSystem.Get(michael, recruit.Id));
            if (score > 0.8)
            {
                Pay(michael, recruit, 0.8);
                RelationshipSystem.Adjust(michael, recruit, 3);
                michael.GoalProgressMutable["supporters"] =
                    Math.Min(7, michael.ProgressOf("supporters") + 0.15);
                RelationshipSystem.Remember(recruit, day,
                    "مایکل برای جمع کردن آدم دور خودش به من پول داد.");
            }
        }

        double after = michael.ProgressOf("supporters");
        if ((int)before < (int)after && after >= 2)
            events.Add($"حلقه آدم‌های مایکل بزرگ‌تر شد؛ حالا حدود {(int)after} نفر چشم به او دارند و فرهاد مراقب است");
    }

    private void AmirhosseinDecides(int day, List<string> events)
    {
        Person amir = _byId["amirhossein"];
        if (amir.LeftVillage) return;
        Person sara = _byId["sara"];

        // Learning by shadowing Sara at the farm. One-sided admiration
        // makes him show up; her patience decides how much sticks.
        if (amir.LocationId == "farm" && amir.HungerStreak == 0)
        {
            double before = amir.Skill;
            amir.Skill += 0.7 + Math.Max(0, RelationshipSystem.Get(amir, "sara")) / 60.0;
            if (before < 20 && amir.Skill >= 20)
            {
                amir.Satisfaction = Clamp(amir.Satisfaction + 6, 0, 100);
                events.Add("امیرحسین از سارا کشاورزی یاد گرفت و حالا کشاورزها برای کار صدایش می‌کنند");
                RelationshipSystem.Remember(amir, day,
                    "از سارا یاد گرفتم؛ دیگر فقط جوان بیکار روستا نیستم.");
                RelationshipSystem.Adjust(amir, sara, 4);
            }
        }

        // A learned skill turns into real farm wages.
        if (amir.Skill >= 20 && day % 7 == 4)
        {
            double paid = 0;
            foreach (Person farmer in Farmers) paid += Pay(farmer, amir, 0.5);
            amir.GoalProgressMutable["independence"] =
                amir.ProgressOf("independence") + paid;
        }

        // Deadlock: no skill, no money, no hope left — he leaves.
        if (day > 40 && amir.Skill < 8 && amir.Money < 1.5 && amir.Satisfaction < 28)
        {
            double score = DecisionSystem.Utility(amir,
                ambition: 0.6, risk: 0.5, loyalty: -0.4,
                pressure: DecisionSystem.NeedPressure(amir));
            if (score > 1.1)
            {
                amir.LeftVillage = true;
                events.Add("امیرحسین از بن‌بست روستا خسته شد و راه شهر را گرفت؛ جایش در میدان خالی ماند");
                RelationshipSystem.Remember(sara, day,
                    "امیرحسین رفت؛ شاید اگر زودتر یادش داده بودم، می‌ماند.");
            }
        }
    }

    private void MinaDecides(int day, List<string> events)
    {
        Person mina = _byId["mina"];
        // Risky carrying jobs for Nader: she weighs them, usually takes
        // them, and sometimes pays with her body. Savings are the goal.
        if (day % 6 != 0) return;
        Person nader = _byId["nader"];
        double score = DecisionSystem.Utility(mina,
            social: 0.4, risk: 0.6, ambition: 0.4,
            pressure: DecisionSystem.NeedPressure(mina),
            relationship: RelationshipSystem.Get(mina, "nader"));
        if (score < 0.7 || nader.Money < 5) return;
        double paid = Pay(nader, mina, 1.1);
        mina.GoalProgressMutable["save-money"] =
            mina.ProgressOf("save-money") + paid * 0.5;
        RelationshipSystem.Adjust(mina, nader, 1);
        if (_rng.Uniform(0, 1) < 0.2)
        {
            mina.Health = Clamp(mina.Health - 4, 5, 100);
            events.Add("مینا در کار پرخطر حمل بار برای نادر آسیب دید؛ مزدش را گرفت، ولی بدنش پرداخت");
            RelationshipSystem.Remember(mina, day,
                "برای پس‌انداز، کار پرخطر نادر را گرفتم و آسیب دیدم.");
        }
    }

    // ---------------------------------------------------- phase 3: consumption

    /// <summary>
    /// Everyone eats from real stock: bread ration first, then porridge for
    /// whoever is still hungry. If the player bought the bakery empty, the
    /// ration really is short that day, people go hungry, and they remember
    /// who took the bread. No invisible loaves.
    /// </summary>
    private (double BreadRation, double PorridgeRation, int HungryCount) Consume(
        Dictionary<Good, double> prices, int day, List<string> events)
    {
        Person baker = _byId["yusuf"];
        Person trader = _byId["nader"];
        // Someone who left the village no longer eats its ration.
        List<Person> active = _people.Where(p => !p.LeftVillage).ToList();
        double ration = Clamp(baker.InventoryMutable[Good.Bread] / active.Count, 0, 1);
        double eatenBread = ration * active.Count;
        baker.InventoryMutable[Good.Bread] -= eatenBread;
        _consumed[Good.Bread] += eatenBread;

        double missing = 1 - ration;
        double porridgeEach = missing <= 0
            ? 0
            : Clamp(trader.InventoryMutable[Good.Porridge] / active.Count, 0, missing);
        double eatenPorridge = porridgeEach * active.Count;
        trader.InventoryMutable[Good.Porridge] -= eatenPorridge;
        _consumed[Good.Porridge] += eatenPorridge;

        double food = ration + porridgeEach;
        int hungryCount = 0;
        bool playerTookBread = _playerBreadBoughtToday >= 3 && ration < 0.8;
        foreach (Person person in active)
        {
            if (person.Id != "yusuf")
                Pay(person, baker, ration * prices[Good.Bread]);
            if (person.Id != "nader" && porridgeEach > 0)
                Pay(person, trader, porridgeEach * prices[Good.Porridge]);

            if (food < 0.8)
            {
                hungryCount++;
                person.HungerDays++;
                person.HungerStreak++;
                // Hunger compounds: the second hungry day hurts more.
                double damage = (0.8 - food) * (2.2 + 1.1 * (person.HungerStreak - 1));
                double before = person.Health;
                person.Health = Clamp(person.Health - damage, 5, 100);
                if (before >= 20 && person.Health < 20)
                    events.Add($"{person.Name} از ضعف و گرسنگی افتاد و توان کارش کم شد");
                if (playerTookBread)
                {
                    RelationshipSystem.Remember(person, day,
                        "بازیکن نان نانوایی را خرید و سهمیه‌ام نرسید؛ گرسنه ماندم.");
                    if (Player is not null)
                        RelationshipSystem.Adjust(person, Player, -2);
                }
            }
            else
            {
                person.HungerStreak = 0;
                person.Health = Clamp(person.Health + 0.25, 0, 100);
            }
        }
        if (playerTookBread)
            events.Add("نان نانوایی تمام شد و سهمیه چند نفر نرسید؛ مردم می‌دانند بازیکن نان‌ها را خریده است");

        // Arman's household is real mouths, not a label: Maryam, Dina
        // and Daniel eat from his wheat reserve every day. When the
        // reserve cannot cover them, the strict father's satisfaction
        // falls harder than anyone else's.
        Person arman = _byId["arman"];
        double familyNeed = (arman.HouseholdMouths - 1) * 0.12;
        double familyEaten = Math.Min(arman.InventoryMutable[Good.Wheat], familyNeed);
        arman.InventoryMutable[Good.Wheat] -= familyEaten;
        _consumed[Good.Wheat] += familyEaten;
        if (familyEaten < familyNeed)
        {
            arman.Satisfaction = Clamp(arman.Satisfaction - 1.4, 0, 100);
            if (day % 7 == 0)
                RelationshipSystem.Remember(arman, day,
                    "ذخیره‌ام به سیر کردن مریم و بچه‌ها نرسید؛ این را فراموش نمی‌کنم.");
        }
        return (ration, porridgeEach, hungryCount);
    }

    // ------------------------------------------- phase 4: satisfaction/report

    private void Satisfy(
        Dictionary<Good, double> prices, double ration, bool drought, int day, List<string> events)
    {
        foreach (Person person in _people)
        {
            double delta = -(1 - ration) * 5
                           - Math.Max(0, prices[Good.Bread] - BasePrice[Good.Bread]) * 1.6;
            if (drought && person.Id == "michael" && day > _michaelCalmedUntilDay)
                delta -= 0.55; // ambitious: blames his father's management
            // Faith carries Arman and Farhad through a crisis steadier;
            // a strict household head with hungry children falls harder.
            if (delta < 0)
                delta *= 1 - person.Temperament.Faith / 400.0;
            if (person.Id == "arman" && ration < 0.8)
                delta -= 0.3;
            if (person.Id == "rostam" && person.ToolHealth < 30)
                delta -= 0.4; // a miner without a quality tool is half a man
            if (ration >= 0.99)
                delta += Clamp((76 - person.Satisfaction) * 0.06, -0.12, 0.65);
            person.Satisfaction = Clamp(person.Satisfaction + delta, 0, 100);
        }

        // Michael is reported only when he does something that matters:
        // blaming his father in the crisis, courting followers, hoarding.
        Person michael = _byId["michael"];
        if (drought && day % 10 == 0 && day > _michaelCalmedUntilDay)
        {
            events.Add("مایکل در میدان، گناه بحران را گردن پدرش انداخت و از مدیریت او انتقاد کرد");
            michael.MemoryMutable.Add($"روز {day}: گناه بحران را گردن پدرم انداختم");
            AdjustRelationship("michael", "farhad", -2);
        }
        if (day == 45 && day > _michaelCalmedUntilDay)
        {
            events.Add("مایکل دور خودش آدم جمع می‌کند و از «مدیریت تازه» حرف می‌زند؛ فرهاد بی‌سروصدا مراقب اوست");
            michael.MemoryMutable.Add($"روز {day}: دنبال آدم و پشتیبان گشتم");
        }
        if (drought && ration < 0.8 && day % 7 == 0 && day > _michaelCalmedUntilDay)
        {
            events.Add("مایکل بحران را شدیدتر از آنچه هست جلوه داد تا مردم از پدرش ناامید شوند");
            AdjustRelationship("michael", "farhad", -1);
        }
        if (ration < 0.8)
            foreach (Person person in _people)
                if (person.Id != "farhad")
                    AdjustRelationship(person.Id, "farhad", -0.2);
    }

    private void AdjustRelationship(string a, string b, double delta)
    {
        if (_byId[a].RelationshipsMutable.TryGetValue(b, out double value))
        {
            double next = Clamp(value + delta, -100, 100);
            _byId[a].RelationshipsMutable[b] = next;
            _byId[b].RelationshipsMutable[a] = next;
        }
    }

    // ---------------------------------------------------------------- prices

    private Dictionary<Good, double> ComputePrices()
    {
        var prices = Enum.GetValues<Good>().ToDictionary(g => g, g => PriceOf(g, TotalStock(g)));
        // Fix 1: bread price follows the wheat price plus the baker's margin.
        prices[Good.Bread] = Clamp(
            prices[Good.Wheat] / 1.25 + BakerMargin,
            BasePrice[Good.Bread] * PriceFloorFactor,
            BasePrice[Good.Bread] * PriceCapFactor);
        return prices;
    }

    private static double PriceOf(Good good, double stock)
    {
        double scarcity = 1.55 * TargetStock[good] / (stock + TargetStock[good] * 0.55);
        return Clamp(BasePrice[good] * scarcity,
            BasePrice[good] * PriceFloorFactor,
            BasePrice[good] * PriceCapFactor);
    }

    // ------------------------------------------------------------- invariants

    private void CheckInvariants(int day, Dictionary<Good, double> prices)
    {
        foreach (Person person in Player is null ? _people : _people.Append(Player))
        {
            if (person.Money < -1e-9)
                throw new InvariantException($"روز {day}: پول {person.Name} منفی شد ({person.Money:0.00})");
            foreach (Good good in Enum.GetValues<Good>())
                if (person.InventoryMutable[good] < -1e-9)
                    throw new InvariantException($"روز {day}: موجودی {good} برای {person.Name} منفی شد");
            if (person.HiddenWheat < -1e-9)
                throw new InvariantException($"روز {day}: گندم پنهان {person.Name} منفی شد");
        }

        foreach (Good good in Enum.GetValues<Good>())
        {
            double price = prices[good];
            if (price < BasePrice[good] * PriceFloorFactor - 1e-9 ||
                price > BasePrice[good] * PriceCapFactor + 1e-9)
                throw new InvariantException($"روز {day}: قیمت {good} از بازه مجاز بیرون رفت ({price:0.00})");

            double expected = _initialStock[good] + _produced[good] + _convertedOut[good]
                              + _imported[good] - _convertedIn[good] - _consumed[good] - _exported[good];
            double actual = TotalStock(good);
            if (Math.Abs(expected - actual) > 1e-6)
                throw new InvariantException(
                    $"روز {day}: دفتر کالا برای {good} بالانس نیست (انتظار {expected:0.00}، واقعی {actual:0.00})");
        }

        double expectedMoney = _initialMoney + _externalMoneyIn - _externalMoneyOut;
        double actualMoney = _people.Sum(p => p.Money) + (Player?.Money ?? 0);
        if (Math.Abs(expectedMoney - actualMoney) > 1e-6)
            throw new InvariantException(
                $"روز {day}: دفتر پول بالانس نیست (انتظار {expectedMoney:0.00}، واقعی {actualMoney:0.00})");
    }

    // ------------------------------------------------------------- save state

    internal sealed class Snapshot
    {
        public int Day;
        public uint RngState;
        public double BahramReserve;
        public int MichaelCalmedUntilDay;
        public double CrisisThreshold;
        public Dictionary<Good, double> InitialStock = new();
        public Dictionary<Good, double> Produced = new();
        public Dictionary<Good, double> ConvertedIn = new();
        public Dictionary<Good, double> ConvertedOut = new();
        public Dictionary<Good, double> Consumed = new();
        public Dictionary<Good, double> Exported = new();
        public Dictionary<Good, double> Imported = new();
        public double InitialMoney;
        public double ExternalIn;
        public double ExternalOut;
        public double CrisisImported;
        public double PlayerBreadBoughtToday;
    }

    internal Snapshot Capture() => new()
    {
        Day = _day,
        RngState = _rng.State,
        BahramReserve = _bahramDroughtReserve,
        MichaelCalmedUntilDay = _michaelCalmedUntilDay,
        CrisisThreshold = _crisisImportThreshold,
        InitialStock = new Dictionary<Good, double>(_initialStock),
        Produced = new Dictionary<Good, double>(_produced),
        ConvertedIn = new Dictionary<Good, double>(_convertedIn),
        ConvertedOut = new Dictionary<Good, double>(_convertedOut),
        Consumed = new Dictionary<Good, double>(_consumed),
        Exported = new Dictionary<Good, double>(_exported),
        Imported = new Dictionary<Good, double>(_imported),
        InitialMoney = _initialMoney,
        ExternalIn = _externalMoneyIn,
        ExternalOut = _externalMoneyOut,
        CrisisImported = _crisisImported,
        PlayerBreadBoughtToday = _playerBreadBoughtToday,
    };

    internal void Restore(Snapshot snapshot)
    {
        _day = snapshot.Day;
        _rng.State = snapshot.RngState;
        _bahramDroughtReserve = snapshot.BahramReserve;
        _michaelCalmedUntilDay = snapshot.MichaelCalmedUntilDay;
        _crisisImportThreshold = snapshot.CrisisThreshold;
        void Copy(Dictionary<Good, double> from, Dictionary<Good, double> to)
        {
            foreach (Good good in Enum.GetValues<Good>())
                to[good] = from.TryGetValue(good, out double value) ? value : 0;
        }
        Copy(snapshot.InitialStock, _initialStock);
        Copy(snapshot.Produced, _produced);
        Copy(snapshot.ConvertedIn, _convertedIn);
        Copy(snapshot.ConvertedOut, _convertedOut);
        Copy(snapshot.Consumed, _consumed);
        Copy(snapshot.Exported, _exported);
        Copy(snapshot.Imported, _imported);
        _initialMoney = snapshot.InitialMoney;
        _externalMoneyIn = snapshot.ExternalIn;
        _externalMoneyOut = snapshot.ExternalOut;
        _crisisImported = snapshot.CrisisImported;
        _playerBreadBoughtToday = snapshot.PlayerBreadBoughtToday;
    }

    // ---------------------------------------------------------------- helpers

    private double TotalStock(Good good)
        => _people.Sum(p => p.InventoryMutable[good]
                            + (good == Good.Wheat ? p.HiddenWheat : 0))
           + (Player?.InventoryMutable[good] ?? 0);

    private static double Pay(Person payer, Person payee, double amount)
    {
        amount = Math.Max(0, Math.Min(amount, payer.Money));
        payer.Money -= amount;
        payee.Money += amount;
        return amount;
    }

    private static double Clamp(double value, double min, double max)
        => Math.Max(min, Math.Min(max, value));

    /// <summary>Small deterministic RNG so results do not depend on runtime internals.</summary>
    private struct XorShift(int seed)
    {
        private uint _state = (uint)(seed == 0 ? 1 : seed) * 2654435761u + 1;

        public uint State { get => _state; set => _state = value == 0 ? 1 : value; }

        public double Uniform(double min, double max)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            double unit = _state / (double)uint.MaxValue;
            return min + unit * (max - min);
        }
    }
}
