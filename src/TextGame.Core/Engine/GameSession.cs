namespace TextGame.Core;

public enum CommitmentStatus
{
    Active,
    Done,
    Failed,
}

/// <summary>
/// One simple, trackable promise the player made to a villager.
/// It is checked as days pass, so its result is seen in the future,
/// not only in the conversation where it was made.
/// </summary>
public sealed class Commitment
{
    public required string GiverId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required double Target { get; init; }
    public required int DeadlineDay { get; init; }
    public double Progress { get; internal set; }
    public CommitmentStatus Status { get; internal set; } = CommitmentStatus.Active;

    /// <summary>True once the giver has brought the result up in conversation.</summary>
    public bool Confronted { get; internal set; }
}

/// <summary>
/// One play session: the player inside the living village.
/// The simulation keeps running by its own rules; the player observes,
/// talks, trades and advances days. UI-independent: a console, web or
/// desktop front-end can all drive the same session.
/// </summary>
public sealed class GameSession
{
    private readonly Simulation _simulation;

    private GameSession(Simulation simulation, Person player)
    {
        _simulation = simulation;
        Player = player;
    }

    public Person Player { get; }

    /// <summary>Seed this world started from, kept for bug reports.</summary>
    public int WorldSeed => _simulation.Seed;

    /// <summary>Current morning the player is acting in (1-based).</summary>
    public int CurrentDay => _simulation.Day + 1;

    public IReadOnlyList<Person> People => _simulation.People;

    /// <summary>Background population groups; village total is about 100.</summary>
    public IReadOnlyList<PopulationGroup> PopulationGroups => _simulation.Population.Groups;
    public int VillagePopulation => _simulation.VillagePopulation;

    /// <summary>Which visible part of the day the player is acting in.</summary>
    public DayPart CurrentPart { get; internal set; } = DayPart.Morning;
    public string CurrentPartLabel => DailySchedule.LabelFa(CurrentPart);
    public IReadOnlyDictionary<Good, double> Prices => _simulation.CurrentPrices;
    public DayReport? LastReport { get; internal set; }
    public Commitment? Commitment { get; internal set; }

    /// <summary>Where the player is standing (a Locations id).</summary>
    public string PlayerLocationId { get; internal set; } = "square";

    /// <summary>True when the player's health hit zero: unconscious, game over for this character.</summary>
    public bool PlayerDown { get; internal set; }

    private int _workedOnDay;
    internal int WorkedOnDay { get => _workedOnDay; set => _workedOnDay = value; }
    public bool WorkedToday => _workedOnDay == CurrentDay;

    /// <summary>What the player has learned about each person's money, by investigating.</summary>
    private readonly Dictionary<string, (string Estimate, int Day)> _knownMoney = new();
    public IReadOnlyDictionary<string, (string Estimate, int Day)> KnownMoney => _knownMoney;
    internal Dictionary<string, (string Estimate, int Day)> KnownMoneyMutable => _knownMoney;

    public string MoneyEstimateFor(Person person) =>
        KnownMoney.TryGetValue(person.Id, out (string Estimate, int Day) known)
            ? $"{known.Estimate} (تحقیق روز {known.Day})"
            : "نامعلوم؛ تحقیق نکرده‌ای";

    internal void RevealMoney(Person person)
    {
        double relationship = RelationshipSystem.Get(Player, person.Id);
        string estimate;
        if (relationship >= 25 || (person.Traits.Social >= 70 && relationship >= 0))
            estimate = $"حدود {Math.Round(person.Money / 5) * 5:0} سکه";
        else if (person.Money < 15) estimate = "کم؛ به‌سختی خرج روزانه‌اش می‌رسد";
        else if (person.Money < 50) estimate = "متوسط رو به کم";
        else if (person.Money < 100) estimate = "متوسط رو به زیاد";
        else estimate = "زیاد؛ از پولدارهای روستاست";
        KnownMoneyMutable[person.Id] = (estimate, CurrentDay);
        Log($"درباره وضع مالی {person.Name} تحقیق کردی: {estimate}.");
    }

    /// <summary>Everything the player did, in order, including being ignored.</summary>
    private readonly List<string> _actionLog = new();
    public IReadOnlyList<string> ActionLog => _actionLog;
    internal List<string> ActionLogMutable => _actionLog;

    internal Simulation Simulation => _simulation;

    internal static GameSession Restore(Simulation simulation, Person player) =>
        new(simulation, player);

    // One-time decisions (supporting Michael, compensating Bahram, funding
    // the crisis reserve) cannot be farmed by repeating the same talk.
    private readonly HashSet<string> _doneOnce = new();
    internal IReadOnlyCollection<string> DoneOnceKeys => _doneOnce;
    internal bool HasDone(string key) => _doneOnce.Contains(key);
    internal void MarkDone(string key) => _doneOnce.Add(key);

    // Last thing the player said to each person, so the next turn and
    // the next day can refer to it instead of restarting from zero.
    private readonly Dictionary<string, string> _lastDialogueChoice = new();
    internal IReadOnlyDictionary<string, string> LastDialogueChoices => _lastDialogueChoice;
    internal Dictionary<string, string> LastDialogueChoicesMutable => _lastDialogueChoice;
    internal string LastDialogueChoiceFor(string npcId) =>
        _lastDialogueChoice.TryGetValue(npcId, out string? text) ? text : "";
    internal void RememberDialogueChoice(string npcId, string text) =>
        _lastDialogueChoice[npcId] = text;

    /// <summary>
    /// Starts a new game in the village with a fresh random world seed,
    /// so repeating the same opening does not guarantee the same world.
    /// Automated tests do not use this path; they pass a fixed seed.
    /// </summary>
    public static GameSession NewGame() =>
        NewGame(Random.Shared.Next(1, int.MaxValue));

    /// <summary>
    /// Starts a new game from a known world seed, for reproducing a
    /// reported world. The drought scenario timeline is used (calm,
    /// drought on days 31-60, recovery), so the player can see the
    /// village change and feel the effect of earlier decisions.
    /// </summary>
    public static GameSession NewGame(int worldSeed)
    {
        if (worldSeed <= 0)
            throw new ArgumentOutOfRangeException(nameof(worldSeed),
                "World seed must be a positive number.");
        var player = new Person("player", "تو", 25, Job.Player, new Traits(50, 30, 60, 50, 50))
        {
            Money = 40,
            Satisfaction = 70,
        };
        player.InventoryMutable[Good.Bread] = 2;
        var simulation = new Simulation(droughtScenario: true, seed: worldSeed, player: player);
        simulation.AssignLocations(day: 1, drought: false, DayPart.Morning);
        var session = new GameSession(simulation, player);
        session.Log($"بازی تازه با بذر جهان {worldSeed} شروع شد.");
        // Fail early, with a clear Persian message, if a dialogue file
        // is missing or broken — not halfway through a conversation.
        Dialogue.ValidateContent(session);
        Dialogue.StoryText(session, "ورود"); // diary entry, from content/story/intro.txt
        return session;
    }

    public string PhaseLabel => CurrentDay switch
    {
        <= 30 => "روزهای آرام",
        <= 60 => "خشکسالی",
        <= 75 => "بهبود بعد از خشکسالی",
        _ => "روزهای عادی",
    };

    public double Stock(Good good) => _simulation.TotalStockOf(good);
    public double MeanSatisfaction =>
        (People.Sum(p => p.Satisfaction)
         + PopulationGroups.Sum(g => g.Satisfaction * g.Count))
        / Math.Max(1, People.Count + PopulationGroups.Sum(g => g.Count));
    public Person PersonById(string id) => _simulation.PersonById(id);

    internal void Log(string entry) => ActionLogMutable.Add($"روز {CurrentDay}: {entry}");

    public Location PlayerLocation => Locations.ById(PlayerLocationId);

    /// <summary>People standing where the player is; only they can be talked to.</summary>
    public IReadOnlyList<Person> PeopleHere =>
        People.Where(p => p.LocationId == PlayerLocationId && !p.LeftVillage
                          && p.IsAlive && !p.IsImprisoned).ToList();

    public IReadOnlyList<Person> PeopleAt(string locationId) =>
        People.Where(p => p.LocationId == locationId && !p.LeftVillage
                          && p.IsAlive && !p.IsImprisoned).ToList();

    /// <summary>Power in the village as the player can honestly see it.</summary>
    public string PoliticsStatusFa => _simulation.PoliticsStatusFa(playerView: true);
    public Person RulingChief => _simulation.RulingChief;
    public IReadOnlyList<PoliticsChoice> PoliticsChoices =>
        _simulation.PlayerPoliticsChoices(CurrentDay);

    /// <summary>Warn, support, mediate or stay silent — once per crisis.</summary>
    public string ChoosePolitics(string choiceId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی وارد دعوای قدرت شوی.";
        (bool ok, string message) = _simulation.TryPlayerPoliticsChoice(choiceId, CurrentDay);
        if (ok) Log(message);
        return message;
    }

    /// <summary>Background groups standing where the player is, this part of the day.</summary>
    public IReadOnlyList<PopulationGroup> GroupsHere =>
        _simulation.Population.GroupsAt(PlayerLocationId);

    public IReadOnlyList<PopulationGroup> GroupsAt(string locationId) =>
        _simulation.Population.GroupsAt(locationId);

    /// <summary>Named villagers plus background headcount at a place, right now.</summary>
    public int PresentCountAt(string locationId) =>
        PeopleAt(locationId).Count + _simulation.Population.CountAt(locationId);

    /// <summary>
    /// Moves morning to midday to evening to night without advancing
    /// the day: people and groups go to their next place, and dialogue
    /// follows whoever is actually present then.
    /// </summary>
    public string AdvancePart()
    {
        if (PlayerDown) return "بیهوشی و گذر وقت را حس نمی‌کنی.";
        DayPart? next = DailySchedule.Next(CurrentPart);
        if (next is null)
            return "شب شده است؛ برای رفتن به صبح فردا باید روز را جلو ببری و بخوابی.";
        CurrentPart = next.Value;
        _simulation.AssignLocations(CurrentDay,
            drought: CurrentDay is >= 31 and <= 60, CurrentPart);
        string present = PeopleHere.Count > 0
            ? string.Join("، ", PeopleHere.Select(p => p.Name))
            : "هیچ‌کدام از آدم‌های اسم‌دار";
        string groups = GroupsHere.Count > 0
            ? string.Join("، ", GroupsHere.Select(g => $"{g.NameFa} ({g.Count} نفر)"))
            : "گروهی از مردم";
        Log($"وقت به {CurrentPartLabel} رسید.");
        return $"{CurrentPartLabel} شد. در {PlayerLocation.Name} حاضرند: {present}؛ و از مردم روستا: {groups}.";
    }

    /// <summary>Hands real bread to a present background group.</summary>
    public string GiveFoodToGroup(string groupId, double quantity)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی غذا پخش کنی.";
        if (GroupsHere.All(g => g.Id != groupId))
            return "این گروه الان اینجا نیست؛ اول در نقشه ببین کجا جمع شده‌اند.";
        (bool ok, string message) = _simulation.TryPlayerGiveFood(groupId, quantity, CurrentDay);
        if (ok) Log(message);
        return message;
    }

    /// <summary>Hires a present group or buys soldier loyalty with real money.</summary>
    public string PayGroup(string groupId, double amount)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی کسی را استخدام کنی.";
        if (GroupsHere.All(g => g.Id != groupId))
            return "این گروه الان اینجا نیست؛ اول در نقشه ببین کجا جمع شده‌اند.";
        (bool ok, string message) = _simulation.TryPlayerPayGroup(groupId, amount, CurrentDay);
        if (ok) Log(message);
        return message;
    }

    /// <summary>Walks a road to a neighbouring place.</summary>
    public string Travel(string locationId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی حرکت کنی.";
        Location? target = Locations.All.FirstOrDefault(l => l.Id == locationId);
        if (target is null)
            return "چنین مکانی در روستا نیست؛ از جاده‌های همین مکان یکی را انتخاب کن.";
        if (!Locations.AreConnected(PlayerLocationId, locationId))
            return $"از {PlayerLocation.Name} جاده مستقیمی به {target.Name} نیست.";
        PlayerLocationId = locationId;
        Player.LocationId = locationId;
        Log($"به {target.Name} رفتی.");
        return $"از جاده به {target.Name} رسیدی. {target.Description}";
    }

    /// <summary>Real information about the place the player is standing in.</summary>
    public string LocationInfo()
    {
        Person baker = PersonById("yusuf");
        Person trader = PersonById("nader");
        string info = PlayerLocationId switch
        {
            "bakery" => $"نان موجود: {baker.InventoryMutable[Good.Bread]:0.0} | قیمت هر نان: {Prices[Good.Bread]:0.00} سکه | " +
                        $"سهمیه امروز مردم اگر همین حالا روز تمام شود: {Math.Min(1, baker.InventoryMutable[Good.Bread] / VillagePopulation):0.00} نان برای هر نفر از {VillagePopulation} نفر. " +
                        "اگر همه نان را بخری، سهمیه مردم نمی‌رسد و گرسنه می‌مانند.",
            "market" => $"آش گندم موجود: {trader.InventoryMutable[Good.Porridge]:0.0} واحد | قیمت هر واحد: {Prices[Good.Porridge]:0.00} سکه | " +
                        $"قیمت آهن: {Prices[Good.Iron]:0.00} سکه.",
            "farm" => $"گندم روستا: {Stock(Good.Wheat):0.0} واحد | قیمت گندم: {Prices[Good.Wheat]:0.00} سکه. " +
                      (CurrentDay is >= 31 and <= 60 ? "خشکسالی محصول را نصف کرده است." : "محصول در وضع عادی است."),
            "mine" => $"آهن روستا: {Stock(Good.Iron):0.0} واحد | قیمت آهن: {Prices[Good.Iron]:0.00} سکه.",
            "smithy" => $"ابزار موجود: {Stock(Good.Tools):0.0} | قیمت ابزار: {Prices[Good.Tools]:0.00} سکه.",
            "chief-house" => $"ذخیره اضطراری گندم کدخدا: {PersonById("farhad").InventoryMutable[Good.Wheat]:0.0} واحد.",
            _ => $"رضایت میانگین مردم: {MeanSatisfaction:0.0} از ۱۰۰ | قیمت نان: {Prices[Good.Bread]:0.00} سکه.",
        };
        string present = PeopleHere.Count > 0
            ? "حاضرین: " + string.Join("، ", PeopleHere.Select(p => $"{p.Name} ({Dialogue.JobLabel(p.Job)})"))
            : "از آدم‌های اسم‌دار کسی اینجا نیست.";
        string groups = GroupsHere.Count > 0
            ? "مردم حاضر: " + string.Join("، ", GroupsHere.Select(g => $"{g.NameFa} ({g.Count} نفر)"))
            : "از گروه‌های مردم کسی اینجا نیست.";
        return $"{PlayerLocation.Name} — {PlayerLocation.Description} ({CurrentPartLabel})\n{info}\n{present}\n{groups}";
    }

    /// <summary>A day of paid work where the player stands, once per day.</summary>
    public string Work()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی کار کنی.";
        if (WorkedToday) return "امروز کار کرده‌ای و خسته‌ای؛ فردا دوباره می‌توانی کار کنی.";
        string kind = PlayerLocationId switch
        {
            "farm" => "farm",
            "mine" => "mine",
            "market" => "market",
            _ => "",
        };
        if (kind.Length == 0)
            return "اینجا کار روزانه‌ای نیست؛ در مزرعه، معدن یا بازار کار پیدا می‌شود.";
        (bool ok, string message) = _simulation.PlayerWork(kind);
        if (!ok) return message;
        _workedOnDay = CurrentDay;
        Player.Health = Math.Clamp(Player.Health - 2, 0, 100);
        Player.Satisfaction = Math.Clamp(Player.Satisfaction - 1, 0, 100);
        Log(message);
        return message + $" سلامتت {Player.Health:0} شد.";
    }

    /// <summary>Buys porridge at the market; the second food.</summary>
    public string BuyPorridge(double quantity)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی خرید کنی.";
        if (PlayerLocationId != "market")
        {
            Log($"خواستی آش گندم بخری، ولی در {PlayerLocation.Name} آش نمی‌فروشند.");
            return "آش گندم فقط در بازار فروخته می‌شود؛ اول از جاده به بازار برو.";
        }
        if (!_simulation.TryPlayerBuyPorridge(quantity, out double cost, out string failure))
        {
            Log($"خواستی {quantity:0.0} واحد آش گندم بخری، نشد: {failure}");
            return failure;
        }
        string result = $"{quantity:0.0} واحد آش گندم از نادر خریدی و {cost:0.00} سکه دادی. " +
                        $"حالا {Player.Money:0.00} سکه و {Player.InventoryMutable[Good.Porridge]:0.0} واحد آش داری.";
        Log($"از بازار {quantity:0.0} واحد آش گندم خریدی ({cost:0.00} سکه).");
        return result;
    }

    /// <summary>Buys bread from the baker; the market really feels it.</summary>
    public string BuyBread(double quantity)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی خرید کنی.";
        if (PlayerLocationId != "bakery")
        {
            Log($"خواستی نان بخری، ولی در {PlayerLocation.Name} نان نمی‌فروشند.");
            return "نان فقط در نانوایی یوسف فروخته می‌شود؛ اول از جاده به نانوایی برو.";
        }
        if (!_simulation.TryPlayerBuyBread(quantity, out double cost, out string failure))
        {
            Log($"خواستی {quantity:0.0} نان بخری، نشد: {failure}");
            return failure;
        }

        string result = $"{quantity:0.0} نان از یوسف خریدی و {cost:0.00} سکه دادی. " +
                        $"حالا {Player.Money:0.00} سکه و {Player.InventoryMutable[Good.Bread]:0.0} نان داری.";
        Log($"از یوسف {quantity:0.0} نان خریدی ({cost:0.00} سکه).");

        if (Commitment is { Status: CommitmentStatus.Active } commitment)
        {
            commitment.Progress += quantity;
            result += "\n" + Dialogue.CommitmentProgress(this, commitment);
            if (commitment.Progress >= commitment.Target)
                result += "\n" + CompleteCommitment(commitment);
        }
        return result;
    }

    internal void StartCommitment(Commitment commitment)
    {
        Commitment = commitment;
        Log($"تعهد دادی: {commitment.Title} (تا پایان روز {commitment.DeadlineDay}).");
    }

    // The words and effects of finishing/failing a promise live in the
    // giver's dialogue file ([قول-انجام-شد] / [قول-انجام-نشد]).
    internal string CompleteCommitmentNow(Commitment commitment) => CompleteCommitment(commitment);

    private string CompleteCommitment(Commitment commitment)
    {
        commitment.Status = CommitmentStatus.Done;
        return Dialogue.CommitmentDone(this, commitment);
    }

    /// <summary>
    /// Advances the world by one day: the player eats, the village lives
    /// by its own rules, and promises are checked against their deadline.
    /// </summary>
    public (DayReport Report, IReadOnlyList<string> Notes) AdvanceDay()
    {
        var notes = new List<string>();

        if (_simulation.PlayerEatBread())
        {
            Player.HungerStreak = 0;
            Player.Health = Math.Clamp(Player.Health + 1, 0, 100);
            notes.Add(Dialogue.StoryText(this, "نان-خوردی"));
        }
        else if (_simulation.PlayerEatPorridge())
        {
            Player.HungerStreak = 0;
            Player.Health = Math.Clamp(Player.Health + 0.7, 0, 100);
            notes.Add(Dialogue.StoryText(this, "آش-خوردی"));
        }
        else
        {
            Player.HungerDays++;
            Player.HungerStreak++;
            // Hunger compounds: day two hurts more than day one.
            double damage = 3 + 2 * (Player.HungerStreak - 1);
            Player.Health = Math.Clamp(Player.Health - damage, 0, 100);
            notes.Add(Dialogue.StoryText(this, "گرسنه-خوابیدی") +
                      $" ({Player.HungerStreak} روز پیاپی گرسنگی؛ سلامتت {Player.Health:0} شد.)");
            if (Player.Health <= 0 && !PlayerDown)
            {
                PlayerDown = true;
                notes.Add(Dialogue.StoryText(this, "بیهوشی"));
                Log("از گرسنگی و ضعف بیهوش شدی.");
            }
        }

        DayReport report = _simulation.StepDay();
        LastReport = report;

        // StepDay placed everyone for the day that just ran; the player
        // now wakes into the next morning, so place everyone for the
        // new day too — otherwise the daily rhythm lags one day behind
        // what the player sees (Mina would still be at yesterday's place).
        CurrentPart = DayPart.Morning;
        _simulation.AssignLocations(CurrentDay,
            drought: CurrentDay is >= 31 and <= 60, CurrentPart);

        if (Commitment is { Status: CommitmentStatus.Active } commitment &&
            report.Day >= commitment.DeadlineDay)
        {
            commitment.Status = CommitmentStatus.Failed;
            notes.Add(Dialogue.CommitmentFailed(this, commitment, report.Day));
        }

        Log($"روز {report.Day} گذشت؛ جیره نان روستا {report.BreadRation:0.00} و رضایت میانگین {report.MeanSatisfaction:0.0} بود.");
        return (report, notes);
    }
}
