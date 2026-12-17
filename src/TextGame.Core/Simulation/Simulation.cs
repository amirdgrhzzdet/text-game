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
    };

    private static readonly Dictionary<Good, double> TargetStock = new()
    {
        [Good.Wheat] = 45,
        [Good.Bread] = 18,
        [Good.Iron] = 14,
        [Good.Tools] = 3,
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

    private static List<Person> CreatePeople() =>
    [
        new("arman", "آرمان", 42, Job.Farmer, new Traits(80, 30, 50, 25, 40)),
        new("sara", "سارا", 27, Job.Farmer, new Traits(45, 25, 85, 45, 55)),
        new("bahram", "بهرام", 34, Job.Farmer, new Traits(30, 80, 45, 85, 70)),
        new("yusuf", "یوسف", 38, Job.Baker, new Traits(70, 45, 55, 30, 50)),
        new("rostam", "رستم", 45, Job.Miner, new Traits(65, 35, 40, 35, 45)),
        new("kaveh", "کاوه", 29, Job.Miner, new Traits(35, 55, 60, 75, 60)),
        new("davud", "داوود", 40, Job.Blacksmith, new Traits(75, 50, 45, 25, 55)),
        new("nader", "نادر", 36, Job.Trader, new Traits(40, 85, 70, 80, 80)),
        new("farhad", "فرهاد", 55, Job.Chief, new Traits(70, 20, 65, 30, 60)),
        new("michael", "مایکل", 24, Job.ChiefSon, new Traits(25, 60, 55, 70, 95)),
        new("mina", "مینا", 24, Job.Worker, new Traits(40, 25, 90, 50, 45)),
        new("esmail", "اسماعیل", 60, Job.Repairer, new Traits(80, 20, 70, 20, 30)),
        new("amirhossein", "امیرحسین", 21, Job.Unemployed, new Traits(35, 35, 65, 65, 55)),
    ];

    private void SeedInitialStocks()
    {
        // Approved starting stores, distributed into personal inventories:
        // wheat 40, bread 15, iron 10, tools 3.
        foreach (Person farmer in Farmers) farmer.Inventory[Good.Wheat] = 8;
        _byId["yusuf"].Inventory[Good.Wheat] = 10;
        _byId["farhad"].Inventory[Good.Wheat] = 6; // emergency reserve
        _byId["yusuf"].Inventory[Good.Bread] = 15;
        _byId["rostam"].Inventory[Good.Iron] = 3;
        _byId["kaveh"].Inventory[Good.Iron] = 3;
        _byId["davud"].Inventory[Good.Iron] = 4;
        _byId["davud"].Inventory[Good.Tools] = 3;
    }

    private void SeedRelationships()
    {
        void Rel(string a, string b, double value)
        {
            _byId[a].Relationships[b] = value;
            _byId[b].Relationships[a] = value;
        }

        Rel("arman", "sara", 40);       // cooperation
        Rel("arman", "bahram", -20);    // rivalry
        Rel("rostam", "kaveh", 35);     // colleagues
        Rel("davud", "kaveh", 10);      // economic
        Rel("mina", "esmail", 45);      // friendship
        Rel("amirhossein", "sara", 25); // wants to learn
        Rel("farhad", "michael", 20);   // father and son, already strained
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

        Produce(rainFactor, drought, events);
        Dictionary<Good, double> prices = ComputePrices();
        Market(prices, drought, day, events);
        double ration = Consume(prices);
        Satisfy(prices, ration, drought, day, events);

        CheckInvariants(day, prices);

        return new DayReport(
            day,
            drought,
            prices,
            Enum.GetValues<Good>().ToDictionary(g => g, TotalStock),
            ration,
            _people.Average(p => p.Satisfaction),
            _byId["michael"].Satisfaction,
            events);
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
        if (baker.Inventory[Good.Bread] < quantity)
        { failure = $"نانوایی فقط {baker.Inventory[Good.Bread]:0.0} نان دارد."; return false; }
        if (Player.Money < cost)
        { failure = $"پولت کافی نیست؛ این خرید {cost:0.00} سکه می‌شود و تو {Player.Money:0.00} سکه داری."; return false; }
        baker.Inventory[Good.Bread] -= quantity;
        Player.Inventory[Good.Bread] += quantity;
        Pay(Player, baker, cost);
        return true;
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
        if (Player is null || Player.Inventory[Good.Bread] < 1) return false;
        Player.Inventory[Good.Bread] -= 1;
        _consumed[Good.Bread] += 1;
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
        worn.ToolHealth = Clamp(worn.ToolHealth + 0.6, 0, 100);

        double totalWheat = TotalStock(Good.Wheat);
        double stockFactor = totalWheat > 85 ? 0.4 : totalWheat > 60 ? 0.7 : 1.0;

        foreach (Person farmer in Farmers)
        {
            double toolFactor = 0.62 + 0.38 * (farmer.ToolHealth / 100);
            double output = 5.3 * toolFactor * rainFactor * stockFactor * _rng.Uniform(0.9, 1.1);
            farmer.Inventory[Good.Wheat] += output;
            _produced[Good.Wheat] += output;
            farmer.ToolHealth = Clamp(farmer.ToolHealth - 1.15, 0, 100);
        }

        // Mina's farm labour, shared between the farmers she helps.
        double minaHelp = 0.9 * rainFactor;
        foreach (Person farmer in Farmers) farmer.Inventory[Good.Wheat] += minaHelp / 3;
        _produced[Good.Wheat] += minaHelp;

        double totalIron = TotalStock(Good.Iron);
        foreach (Person miner in Miners)
        {
            double toolFactor = 0.55 + 0.45 * (miner.ToolHealth / 100);
            double ironStockFactor = totalIron > 30 ? 0.3 : 1.0;
            double output = 0.85 * toolFactor * ironStockFactor * _rng.Uniform(0.9, 1.1);
            miner.Inventory[Good.Iron] += output;
            _produced[Good.Iron] += output;
            miner.ToolHealth = Clamp(miner.ToolHealth - 1.5, 0, 100);
        }

        // Baker converts his own wheat: 1 wheat -> 1.25 bread.
        Person baker = _byId["yusuf"];
        double needWheat = Math.Max(0, (_people.Count + 4 - baker.Inventory[Good.Bread]) / 1.25);
        double usedWheat = Math.Min(baker.Inventory[Good.Wheat], Math.Min(needWheat, 13));
        baker.Inventory[Good.Wheat] -= usedWheat;
        baker.Inventory[Good.Bread] += usedWheat * 1.25;
        _convertedIn[Good.Wheat] += usedWheat;
        _convertedOut[Good.Bread] += usedWheat * 1.25;

        // Blacksmith converts his own iron: 3 iron -> 1 tool, while spares are low.
        Person smith = _byId["davud"];
        if (smith.Inventory[Good.Tools] < 3 && smith.Inventory[Good.Iron] >= 1.5)
        {
            double made = Math.Min(0.25, smith.Inventory[Good.Iron] / 3);
            smith.Inventory[Good.Iron] -= made * 3;
            smith.Inventory[Good.Tools] += made;
            _convertedIn[Good.Iron] += made * 3;
            _convertedOut[Good.Tools] += made;
        }

        // Tool replacement for the most worn worker, bought from the smith.
        if (worn.ToolHealth < 35 && smith.Inventory[Good.Tools] >= 1)
        {
            smith.Inventory[Good.Tools] -= 1;
            _consumed[Good.Tools] += 1; // the worn-out tool is discarded
            worn.ToolHealth = 100;
            Pay(worn, smith, PriceOf(Good.Tools, TotalStock(Good.Tools)));
            events.Add($"{worn.Name} ابزار تازه خرید");
            worn.Memory.Add($"ابزار تازه از داوود خرید");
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
        double bakerWants = Math.Max(0, 14 - baker.Inventory[Good.Wheat]);
        foreach (Person farmer in Farmers)
        {
            if (bakerWants <= 0) break;
            double reserve = farmer.Id switch
            {
                "arman" => 4,                                  // cautious
                "bahram" => drought ? _bahramDroughtReserve : 3, // hoards when greedy
                _ => 1.5,                                        // Sara sells freely
            };
            double offer = Math.Max(0, farmer.Inventory[Good.Wheat] - reserve);
            double qty = Math.Min(offer, bakerWants);
            qty = Math.Min(qty, baker.Money / prices[Good.Wheat]);
            if (qty <= 0) continue;
            farmer.Inventory[Good.Wheat] -= qty;
            baker.Inventory[Good.Wheat] += qty;
            Pay(baker, farmer, qty * prices[Good.Wheat]);
            bakerWants -= qty;
        }

        // If farmers could not supply him, the chief releases emergency wheat.
        if (bakerWants > 0 && chief.Inventory[Good.Wheat] > 0)
        {
            double qty = Math.Min(chief.Inventory[Good.Wheat], bakerWants);
            chief.Inventory[Good.Wheat] -= qty;
            baker.Inventory[Good.Wheat] += qty;
            Pay(baker, chief, qty * prices[Good.Wheat]);
            if (drought) events.Add($"کدخدا {qty:0.0} واحد گندم از ذخیره اضطراری داد");
        }

        // Miners sell iron daily: smith first (fix 3), trader takes the rest.
        foreach (Person miner in Miners)
        {
            double offer = Math.Max(0, miner.Inventory[Good.Iron] - 1);
            double smithWants = Math.Max(0, 7 - smith.Inventory[Good.Iron]);
            double toSmith = Math.Min(offer, smithWants);
            toSmith = Math.Min(toSmith, smith.Money / (prices[Good.Iron] * 0.8));
            if (toSmith > 0)
            {
                miner.Inventory[Good.Iron] -= toSmith;
                smith.Inventory[Good.Iron] += toSmith;
                Pay(smith, miner, toSmith * prices[Good.Iron] * 0.8);
                offer -= toSmith;
            }
            if (offer > 0)
            {
                double toTrader = Math.Min(offer, trader.Money / (prices[Good.Iron] * 0.8));
                miner.Inventory[Good.Iron] -= toTrader;
                trader.Inventory[Good.Iron] += toTrader;
                Pay(trader, miner, toTrader * prices[Good.Iron] * 0.8);
            }
        }

        // Trader exports surplus wheat and iron out of the village (fix 3).
        if (TotalStock(Good.Wheat) > 60)
        {
            foreach (Person farmer in Farmers)
            {
                double qty = Math.Min(Math.Max(0, farmer.Inventory[Good.Wheat] - 8), 1.5);
                if (qty <= 0) continue;
                farmer.Inventory[Good.Wheat] -= qty;
                _exported[Good.Wheat] += qty;
                double revenue = qty * prices[Good.Wheat];
                _externalMoneyIn += revenue;
                farmer.Money += revenue * 0.6;
                trader.Money += revenue * 0.4;
            }
        }
        if (trader.Inventory[Good.Iron] > 2)
        {
            double qty = trader.Inventory[Good.Iron] - 2;
            trader.Inventory[Good.Iron] -= qty;
            _exported[Good.Iron] += qty;
            double revenue = qty * prices[Good.Iron];
            _externalMoneyIn += revenue;
            trader.Money += revenue;
        }

        // Smith makes export metal goods when iron is plentiful (fix 3).
        if (smith.Inventory[Good.Iron] > 4 && smith.Inventory[Good.Tools] >= 3)
        {
            double made = Math.Min(0.4, smith.Inventory[Good.Iron] / 3);
            smith.Inventory[Good.Iron] -= made * 3;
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
                Pay(person, chief, person.Job == Job.Farmer ? 0.45 : 0.10);

        // Wages and allowances: every job has a defined daily income (fix 3).
        Pay(chief, _byId["mina"], 0.25);
        Pay(chief, _byId["esmail"], 0.25);
        Pay(chief, _byId["michael"], 0.8);       // allowance
        Pay(chief, _byId["amirhossein"], 0.3);   // public-works wage
        foreach (Person farmer in Farmers) Pay(farmer, _byId["mina"], 0.15);
        foreach (Person user in ToolUsers)
        {
            Pay(user, _byId["esmail"], 0.05);    // repairs
            Pay(user, smith, 0.12);              // maintenance
        }

        // Baker's operating costs recirculate his margin.
        double breadRevenueEstimate = _people.Count * prices[Good.Bread] * 0.85;
        Pay(baker, _byId["mina"], breadRevenueEstimate * 0.10);
        Pay(baker, _byId["esmail"], breadRevenueEstimate * 0.06);
        Pay(baker, chief, breadRevenueEstimate * 0.08);
        Pay(baker, _byId["amirhossein"], breadRevenueEstimate * 0.06);

        // Non-food living costs at the trader's shop; most of it is restocked
        // from outside, so that money leaves the village.
        double shopRevenue = 0;
        foreach (Person person in _people)
            if (person.Id != "nader")
                shopRevenue += Pay(person, trader, 0.08);
        double restock = Math.Min(trader.Money, shopRevenue * 0.70);
        trader.Money -= restock;
        _externalMoneyOut += restock;

        // Crisis import: chief buys wheat from outside, capped per day and total.
        if (drought && TotalStock(Good.Wheat) < _crisisImportThreshold && _crisisImported < 25)
        {
            double unitCost = BasePrice[Good.Wheat] * 2.2;
            double qty = Math.Min(2.0, Math.Min(_crisisImportThreshold - TotalStock(Good.Wheat), 25 - _crisisImported));
            qty = Math.Min(qty, chief.Money / unitCost);
            if (qty > 0)
            {
                chief.Money -= qty * unitCost;
                _externalMoneyOut += qty * unitCost;
                chief.Inventory[Good.Wheat] += qty;
                _imported[Good.Wheat] += qty;
                _crisisImported += qty;
                if (day is 31 or 40 or 50)
                    events.Add($"کدخدا {qty:0.0} واحد گندم وارد کرد");
            }
        }
    }

    // ---------------------------------------------------- phase 3: consumption

    private double Consume(Dictionary<Good, double> prices)
    {
        Person baker = _byId["yusuf"];
        double ration = Clamp(baker.Inventory[Good.Bread] / _people.Count, 0, 1);
        double eaten = ration * _people.Count;
        baker.Inventory[Good.Bread] -= eaten;
        _consumed[Good.Bread] += eaten;

        foreach (Person person in _people)
        {
            if (person.Id != "yusuf")
                Pay(person, baker, ration * prices[Good.Bread]);

            if (ration < 0.8)
            {
                person.HungerDays++;
                person.Health = Clamp(person.Health - (0.8 - ration) * 2.2, 0, 100);
            }
            else
            {
                person.Health = Clamp(person.Health + 0.25, 0, 100);
            }
        }
        return ration;
    }

    // ------------------------------------------- phase 4: satisfaction/report

    private void Satisfy(
        Dictionary<Good, double> prices, double ration, bool drought, int day, List<string> events)
    {
        foreach (Person person in _people)
        {
            double delta = -(1 - ration) * 6
                           - Math.Max(0, prices[Good.Bread] - BasePrice[Good.Bread]) * 1.6;
            if (drought && person.Id == "michael" && day > _michaelCalmedUntilDay)
                delta -= 0.55; // ambitious: blames his father's management
            if (ration >= 0.99)
                delta += Clamp((76 - person.Satisfaction) * 0.06, -0.12, 0.65);
            person.Satisfaction = Clamp(person.Satisfaction + delta, 0, 100);
        }

        // Michael criticises the chief publicly during the crisis.
        Person michael = _byId["michael"];
        if (drought && day % 10 == 0 && day > _michaelCalmedUntilDay)
        {
            events.Add("مایکل از مدیریت پدرش در بحران انتقاد کرد");
            michael.Memory.Add($"روز {day}: از مدیریت پدرم انتقاد کردم");
            AdjustRelationship("michael", "farhad", -2);
        }
        if (ration < 0.8)
            foreach (Person person in _people)
                if (person.Id != "farhad")
                    AdjustRelationship(person.Id, "farhad", -0.2);
    }

    private void AdjustRelationship(string a, string b, double delta)
    {
        if (_byId[a].Relationships.TryGetValue(b, out double value))
        {
            double next = Clamp(value + delta, -100, 100);
            _byId[a].Relationships[b] = next;
            _byId[b].Relationships[a] = next;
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
                if (person.Inventory[good] < -1e-9)
                    throw new InvariantException($"روز {day}: موجودی {good} برای {person.Name} منفی شد");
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

    // ---------------------------------------------------------------- helpers

    private double TotalStock(Good good)
        => _people.Sum(p => p.Inventory[good]) + (Player?.Inventory[good] ?? 0);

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
