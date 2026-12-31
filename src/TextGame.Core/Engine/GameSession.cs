namespace TextGame.Core;

/// <summary>Normal play is gated by what the player has actually
/// learned. Developer mode is the same game and same rules, but every
/// choice and exact world number is visible for testing; its saves are
/// marked and kept apart from normal saves.</summary>
public enum GameMode
{
    Normal,
    Developer,
}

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

    private GameSession(Simulation simulation, Person player, GameMode mode)
    {
        _simulation = simulation;
        Player = player;
        Mode = mode;
    }

    public Person Player { get; }
    public GameMode Mode { get; }
    public bool IsDeveloperMode => Mode == GameMode.Developer;
    public string ModeLabelFa => IsDeveloperMode ? "حالت توسعه‌دهنده" : "حالت عادی";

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

    public string MoneyEstimateFor(Person person)
    {
        if (!KnownMoney.TryGetValue(person.Id, out (string Estimate, int Day) known))
            return "نامعلوم؛ تحقیق نکرده‌ای";
        string debt = person.Debt > 0
            ? IsDeveloperMode
                ? $"؛ بدهی {person.Debt:0.0} سکه به {(People.FirstOrDefault(p => p.Id == person.DebtCreditorId)?.Name ?? "نامعلوم")} تا روز {person.DebtDueDay}"
                : "؛ بدهکار است"
            : "";
        return $"{known.Estimate} (تحقیق روز {known.Day}){debt}";
    }

    public string SkillLabelFor(Person person) => IsDeveloperMode
        ? person.Skill.ToString("0.0")
        : person.Skill switch
        {
            >= 30 => "استادکار", >= 18 => "باتجربه",
            >= 8 => "در حال یادگیری", _ => "تازه‌کار",
        };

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

    internal static GameSession Restore(
        Simulation simulation, Person player, GameMode mode) =>
        new(simulation, player, mode);

    // People the player has actually stood with. Normal mode does not
    // present the whole cast, their places and their state on day one.
    private readonly HashSet<string> _metPeople = new();
    public IReadOnlyCollection<string> MetPeople => _metPeople;
    internal HashSet<string> MetPeopleMutable => _metPeople;
    public bool HasMet(Person person) => IsDeveloperMode || _metPeople.Contains(person.Id);
    public IReadOnlyList<Person> KnownPeople =>
        People.Where(HasMet).ToList();
    internal void MarkPeopleHereSeen()
    {
        foreach (Person person in PeopleHere) _metPeople.Add(person.Id);
    }

    /// <summary>What the player character honestly knows, separate from
    /// the true world state and from what any NPC knows.</summary>
    public IReadOnlyList<KnowledgeEntry> PlayerKnowledge =>
        Player.Knowledge.Values
            .OrderByDescending(k => k.LearnedDay)
            .ThenByDescending(k => k.Confidence)
            .ToList();
    public bool PlayerKnows(string factId, double minConfidence = 0.3) =>
        EventSystem.Knows(Player, factId, minConfidence);
    public bool CanPaySoldiers => IsDeveloperMode
        || PlayerKnows("michael-ambition") || PlayerKnows("michael-plot");

    internal void TeachPlayer(string factId, KnowledgeSource source,
        double confidence, string detailFa, int? learnedDay = null)
    {
        bool isNew = !Player.Knowledge.ContainsKey(factId);
        EventSystem.Teach(Player, factId, source, confidence,
            learnedDay ?? CurrentDay, detailFa);
        if (isNew && Player.Knowledge.ContainsKey(factId))
            Log($"یاد گرفتی: {detailFa}");
    }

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
    public static GameSession NewGame() => NewGame(GameMode.Normal);

    public static GameSession NewGame(GameMode mode) =>
        NewGame(Random.Shared.Next(1, int.MaxValue), mode);

    public static GameSession NewGame(GameMode mode, bool girl) =>
        NewGame(Random.Shared.Next(1, int.MaxValue), mode, girl);

    /// <summary>
    /// Starts a new game from a known world seed, for reproducing a
    /// reported world. The drought scenario timeline is used (calm,
    /// drought on days 31-60, recovery), so the player can see the
    /// village change and feel the effect of earlier decisions.
    /// </summary>
    public static GameSession NewGame(
        int worldSeed, GameMode mode = GameMode.Normal, bool girl = false)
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
        player.GoalProgressMutable["gender"] = girl ? 1 : 0;
        var simulation = new Simulation(droughtScenario: true, seed: worldSeed, player: player);
        simulation.AssignLocations(day: 1, drought: false, DayPart.Morning);
        var session = new GameSession(simulation, player, mode);
        session.MarkPeopleHereSeen();
        session.Log(mode == GameMode.Developer
            ? $"بازی تازه در حالت توسعه‌دهنده با بذر جهان {worldSeed} شروع شد."
            : "بازی تازه شروع شد.");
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
    public double MeanSatisfaction
    {
        get
        {
            // The dead and those who left no longer vote with their mood.
            List<Person> living = People
                .Where(p => p.IsAlive && !p.LeftVillage).ToList();
            int total = living.Count + PopulationGroups.Sum(g => g.Count);
            return total == 0
                ? 0
                : (living.Sum(p => p.Satisfaction)
                   + PopulationGroups.Sum(g => g.Satisfaction * g.Count)) / total;
        }
    }
    public Person PersonById(string id) => _simulation.PersonById(id);

    /// <summary>Who holds the bakery / smithy now; null while the
    /// workshop stands empty waiting for a successor.</summary>
    public Person? Baker => _simulation.RoleHolder(Job.Baker);
    public Person? Smith => _simulation.RoleHolder(Job.Blacksmith);

    /// <summary>Closed-workshop text for the place the player is in,
    /// or empty when the trade is staffed.</summary>
    public string VacancyHereFa => PlayerLocationId switch
    {
        "bakery" => _simulation.VacancyLabelFa(Job.Baker),
        "smithy" => _simulation.VacancyLabelFa(Job.Blacksmith),
        _ => "",
    };

    /// <summary>Put real money into the empty workshop here, so the
    /// successor who steps in starts with capital and remembers.</summary>
    public string SupportVacantWorkshop(double amount)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی کمک کنی.";
        Job? job = PlayerLocationId switch
        {
            "bakery" => Job.Baker,
            "smithy" => Job.Blacksmith,
            _ => null,
        };
        if (job is null)
            return "اینجا کارگاه خالی‌ای نیست؛ کمک جانشینی در نانوایی یا آهنگریِ بسته معنا دارد.";
        (bool ok, string message) =
            _simulation.PlayerSupportVacantWorkshop(job.Value, amount);
        if (ok) Log(message);
        return message;
    }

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
    /// <summary>The three living village cases as the player may
    /// honestly see them; derived from existing state, no new flags.</summary>
    public IReadOnlyList<VillageCase> VillageCases =>
        VillageCaseBoard.For(this);

    /// <summary>Today's goal, derived from the player's real state
    /// (food, money, people, promise, cases, council seat) so it
    /// changes as the player acts instead of repeating one sentence
    /// for days. No new save field.</summary>
    public DailyGoal TodayGoal => DailyGoalBoard.For(this);

    /// <summary>What changed overnight, in plain words, from the
    /// last AdvanceDay. Derived during that call and kept only on
    /// the session: an old save loads with no morning report until
    /// its first new day, and nothing is written into the save.</summary>
    public IReadOnlyList<string> LastMorningReportFa { get; internal set; }
        = [];

    public string PoliticsStatusFa => _simulation.PoliticsStatusFa(
        playerView: !IsDeveloperMode, developerView: IsDeveloperMode)
        + " " + _simulation.GovernanceStatusFa(IsDeveloperMode);
    public IReadOnlyList<PoliticsChoice> GovernanceChoices =>
        _simulation.GovernanceChoices(IsDeveloperMode);

    public string HealthLabelFa(Person person) =>
        _simulation.HealthLabelFa(person, IsDeveloperMode);
    public bool IsSick(Person person) => _simulation.IsSick(person);

    public string CareFor(string personId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی از کسی پرستاری کنی.";
        (bool ok, string message) = _simulation.PlayerCareFor(personId, CurrentDay);
        if (ok) Log(message);
        return message;
    }

    public IReadOnlyList<QuestOffer> QuestOffers =>
        _simulation.QuestOffers(CurrentDay);
    public string AcceptQuest(string questId)
    {
        (bool ok, string message) = _simulation.AcceptQuest(questId, CurrentDay);
        if (ok) Log(message);
        return message;
    }
    public string CompleteQuest(string questId)
    {
        (bool ok, string message) = _simulation.CompleteQuest(questId, CurrentDay);
        if (ok) Log(message);
        return message;
    }
    public string BuyItem(string itemId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی خرید کنی.";
        (bool ok, string message) = _simulation.PlayerBuyItem(itemId);
        if (ok) Log(message);
        return message;
    }
    public string UseItem(string itemId)
    {
        (bool ok, string message) = _simulation.PlayerUseItem(itemId, CurrentDay);
        if (ok) Log(message);
        return message;
    }
    public bool OwnsItem(string itemId) =>
        Player.ProgressOf($"item-{itemId}") >= 1;

    public IReadOnlyList<ArmyInfo> Armies => _simulation.Armies();
    public bool InBattle => _simulation.InBattle;
    public string BattleStatusFa => _simulation.BattleStatusFa();
    public string Recruit(int count, string kind = "infantry")
    {
        (bool ok, string message) = _simulation.PlayerRecruit(count, kind);
        if (ok) Log(message);
        return message;
    }
    public string AppointCommander(string personId)
    {
        (bool ok, string message) =
            _simulation.AppointCommander(personId, CurrentDay);
        if (ok) Log(message);
        return message;
    }
    public string CommanderNameFa =>
        _simulation.AppointedCommander?.Name ?? "خودت";

    public string StartBattle(string enemyId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی فرماندهی کنی.";
        if (!_simulation.TrySpendEnergy(Simulation.EnergyCostBattle,
                "فرماندهی نبرد", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.StartBattle(enemyId, CurrentDay);
        if (!ok) _simulation.RestoreEnergy(Simulation.EnergyCostBattle);
        if (ok) Log(message);
        return message;
    }
    public string BattleRound(string order)
    {
        if (order != "retreat"
            && !_simulation.TrySpendEnergy(Simulation.EnergyCostBattleRound,
                "ادامه نبرد", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.BattleRound(order, CurrentDay);
        if (!ok && order != "retreat")
            _simulation.RestoreEnergy(Simulation.EnergyCostBattleRound);
        if (ok) Log(message);
        return message;
    }

    // Tactical battle board (BattleBoard.cs); the session only gates
    // that a downed player cannot command. Orders are chosen in the
    // interface and can be changed freely until execution; the core
    // validates every one of them.
    public BattleBoardView BattleBoard => _simulation.BattleBoard();

    public BattleBoardView ExecuteBattleBoard(
        IReadOnlyDictionary<string, string> orders)
    {
        BattleBoardView view = PlayerDown
            ? _simulation.BattleBoard()
            : _simulation.ExecuteBattleBoard(orders, CurrentDay);
        if (view.EventsFa.Count > 0 || view.Finished)
            Log(view.MessageFa);
        return view;
    }

    /// <summary>Developer mode only: a real test army and battle so
    /// the board can be seen and checked. Normal play never gets
    /// soldiers or bread from nowhere.</summary>
    public string DeveloperTestBattle()
    {
        if (!IsDeveloperMode)
            return "نبرد آزمایشی فقط در حالت توسعه‌دهنده است.";
        (bool ok, string message) =
            _simulation.DeveloperTestBattle(CurrentDay);
        if (ok) Log(message);
        return message;
    }

    public string ReligionStatusFa => _simulation.ReligionStatusFa();
    public string PlayerGenderFa => _simulation.PlayerGenderFa;
    public string AppearanceFa => _simulation.AppearanceFa;
    public string PlayerAppearance(bool strict)
    {
        (bool ok, string message) =
            _simulation.PlayerAppearance(strict, CurrentDay);
        if (ok) Log(message);
        return message;
    }
    public string PlayerReligion(string action)
    {
        (bool ok, string message) =
            _simulation.PlayerReligion(action, CurrentDay);
        if (ok) Log(message);
        return message;
    }

    /// <summary>The player's strength for the interface: bar, word
    /// and number, so a button can honestly preview its cost and
    /// the player can plan the day instead of being surprised.</summary>
    public EnergyView Energy => _simulation.EnergyViewOf();

    /// <summary>True when the player can pay this effort right now;
    /// the interface greys heavy buttons out instead of letting the
    /// player click into a refusal they could not foresee.</summary>
    public bool HasEnergyFor(double cost) => Energy.Value >= cost;

    /// <summary>Strength one road to this place will spend, the
    /// same number Travel charges — shown on the button first.</summary>
    public double TravelEnergyCost(string locationId) =>
        locationId == "forest" || PlayerLocationId == "forest"
            ? Simulation.EnergyCostForestRoad
            : Simulation.EnergyCostTravel;

    /// <summary>Strength the next eaten portion gives back (meat,
    /// then bread, then porridge — the order EatFood uses), or 0
    /// when the bag holds no food.</summary>
    public double EatEnergyRestore =>
        Player.Inventory[Good.Meat] >= 1 ? Simulation.EnergyRestoreMeat
        : Player.Inventory[Good.Bread] >= 1 ? Simulation.EnergyRestoreBread
        : Player.Inventory[Good.Porridge] >= 1 ? Simulation.EnergyRestorePorridge
        : 0;

    /// <summary>Eats one portion from the player's own stock to
    /// get strength back during the day.</summary>
    public string EatFood()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی غذا بخوری.";
        (bool ok, string message) = _simulation.PlayerEatForEnergy();
        if (ok) Log(message);
        return message;
    }

    public string Rest()
    {
        if (PlayerDown) return "بیهوشی و استراحت را حس نمی‌کنی.";
        // One real rest per part of the day: resting is not a
        // button to farm health and strength with.
        double mark = CurrentDay * 10 + (int)CurrentPart;
        if (Player.ProgressOf("energy-rest-mark") == mark)
            return "تازه استراحت کرده‌ای؛ یا کاری بکن، یا وقت روز را جلو ببر، یا شب بخواب.";
        Player.GoalProgressMutable["energy-rest-mark"] = mark;
        (bool ok, string message) = _simulation.PlayerRest();
        if (ok) Log(message);
        return message;
    }

    // Mini-game starts spend strength once; resuming one already
    // running is free, and a refused start spends nothing.
    private bool TryStartEnergy(double cost, string actionFa,
        bool alreadyRunning, out string refusalFa)
    {
        refusalFa = "";
        return alreadyRunning
            || _simulation.TrySpendEnergy(cost, actionFa, out refusalFa);
    }

    public string ChooseGovernance(string choiceId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی کار سیاسی کنی.";
        (bool ok, string message) = _simulation.TryGovernanceChoice(
            choiceId, CurrentDay, IsDeveloperMode);
        if (ok) Log(message);
        return message;
    }
    public Person? RulingChief => _simulation.RulingChief;
    public IReadOnlyList<PoliticsChoice> PoliticsChoices =>
        _simulation.PlayerPoliticsChoices(CurrentDay, IsDeveloperMode);

    /// <summary>Warn, support, mediate or stay silent — once per crisis.</summary>
    public string ChoosePolitics(string choiceId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی وارد دعوای قدرت شوی.";
        (bool ok, string message) = _simulation.TryPlayerPoliticsChoice(
            choiceId, CurrentDay, IsDeveloperMode);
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

    /// <summary>Exact headcount only where the player stands (or in
    /// developer mode); elsewhere normal play honestly does not know.</summary>
    public int? VisiblePresentCountAt(string locationId) =>
        IsDeveloperMode || locationId == PlayerLocationId
            ? PresentCountAt(locationId)
            : null;

    public string VillageMoodLabelFa => MeanSatisfaction switch
    {
        >= 75 => "مردم سرحال و راضی به نظر می‌رسند",
        >= 60 => "حال مردم معمولی است",
        >= 45 => "مردم خسته و نگران به نظر می‌رسند",
        >= 30 => "نارضایتی مردم آشکار است",
        _ => "مردم خیلی ناراضی و زیر فشارند",
    };

    public string VillageFoodLabelFa
    {
        get
        {
            double breadPerPerson = Stock(Good.Bread) / Math.Max(1, VillagePopulation);
            return breadPerPerson switch
            {
                >= 1.2 => "نان برای امروز کافی به نظر می‌رسد",
                >= 0.8 => "نان امروز تنگ است",
                >= 0.45 => "نان کم است و سهمیه به همه نمی‌رسد",
                _ => "نان بسیار کم است و گرسنگی آشکار است",
            };
        }
    }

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
        _simulation.RestoreEnergy(Simulation.EnergyRestoreDayPart);
        _simulation.AssignLocations(CurrentDay,
            drought: CurrentDay is >= 31 and <= 60, CurrentPart);
        MarkPeopleHereSeen();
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
        if (!IsDeveloperMode && groupId.Contains("soldiers")
            && !PlayerKnows("michael-ambition") && !PlayerKnows("michael-plot"))
            return "هنوز از دعوای قدرت خبر روشنی نداری؛ خرید وفاداری سربازها برایت معنا ندارد.";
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
        double travelCost = TravelEnergyCost(locationId);
        if (!_simulation.TrySpendEnergy(travelCost,
                $"راه رفتن تا {target.Name}", out string refusal))
            return refusal;
        PlayerLocationId = locationId;
        Player.LocationId = locationId;
        MarkPeopleHereSeen();
        Log($"به {target.Name} رفتی.");
        return $"از جاده به {target.Name} رسیدی. {target.Description}";
    }

    /// <summary>Real information about the place the player is standing in.</summary>
    public string LocationInfo()
    {
        // The bakery's stock lives with whoever holds it now; while
        // it stands empty, the predecessor's leftover is what remains.
        Person baker = Baker ?? _simulation.RolePerson(Job.Baker);
        Person trader = PersonById("nader");
        string info;
        if (IsDeveloperMode)
        {
            info = PlayerLocationId switch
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
                "forest" => $"درخت‌های جنگل: {_simulation.ForestTrees:0} | قیمت هر واحد چوب: {Prices[Good.Wood]:0.00} سکه. {EquipmentLabelFa}",
                "forest-road" => "جاده از روستا بیرون می‌رود؛ یک سرش میدان است و سر دیگرش جنگل آذرکوه.",
                _ => $"رضایت میانگین مردم: {MeanSatisfaction:0.0} از ۱۰۰ | قیمت نان: {Prices[Good.Bread]:0.00} سکه.",
            };
        }
        else
        {
            info = PlayerLocationId switch
            {
                "bakery" => $"{VillageFoodLabelFa} | قیمت هر نان: {Prices[Good.Bread]:0.00} سکه. " +
                            "اگر همه نان را بخری، سهمیه مردم نمی‌رسد و گرسنه می‌مانند.",
                "market" => $"آش گندم برای فروش هست | قیمت هر واحد: {Prices[Good.Porridge]:0.00} سکه | " +
                            $"قیمت آهن: {Prices[Good.Iron]:0.00} سکه.",
                "farm" => (CurrentDay is >= 31 and <= 60
                    ? "خشکسالی محصول را کم کرده و زمین تشنه است."
                    : "مزرعه در وضع عادی کار می‌کند.") +
                    $" قیمت گندم: {Prices[Good.Wheat]:0.00} سکه.",
                "mine" => $"معدن‌کارها سر کارند | قیمت آهن: {Prices[Good.Iron]:0.00} سکه.",
                "smithy" => $"ابزار و سفارش تعمیر در آهنگری دیده می‌شود | قیمت ابزار: {Prices[Good.Tools]:0.00} سکه.",
                "chief-house" => "خانه کدخداست؛ از ذخیره و حساب داخلی‌اش خبر دقیقی نداری.",
                "forest" => $"درخت‌های بلند آذرکوه دور و برت است؛ قیمت هر واحد چوب {Prices[Good.Wood]:0.00} سکه است. {EquipmentLabelFa}",
                "forest-road" => "جاده خاکی خروجی روستا؛ از اینجا می‌توانی به جنگل آذرکوه بروی یا به میدان برگردی.",
                _ => $"{VillageMoodLabelFa} | قیمت نان: {Prices[Good.Bread]:0.00} سکه.",
            };
        }
        string present = PeopleHere.Count > 0
            ? "حاضرین: " + string.Join("، ", PeopleHere.Select(p => $"{p.Name} ({Dialogue.JobLabel(p.Job)})"))
            : "از آدم‌های اسم‌دار کسی اینجا نیست.";
        string groups = GroupsHere.Count > 0
            ? "مردم حاضر: " + string.Join("، ", GroupsHere.Select(g => $"{g.NameFa} ({g.Count} نفر)"))
            : "از گروه‌های مردم کسی اینجا نیست.";
        return $"{PlayerLocation.Name} — {PlayerLocation.Description} ({CurrentPartLabel})\n{info}\n{present}\n{groups}";
    }

    /// <summary>Whether daily paid work exists where the player
    /// stands, so interfaces can say so on the button itself instead
    /// of offering a silent dead button. The rule lives here, not in
    /// any interface.</summary>
    public bool HasDailyWorkHere =>
        PlayerLocationId is "farm" or "mine" or "market";

    /// <summary>Why there is no daily work here, or empty when there
    /// is. Interfaces show this beside the work button; pressing the
    /// button still returns the same refusal from Work().</summary>
    public string WorkUnavailableReasonFa => HasDailyWorkHere
        ? ""
        : "اینجا کار روزانه‌ای نیست؛ در مزرعه، معدن یا بازار کار پیدا می‌شود.";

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
            return WorkUnavailableReasonFa;
        if (!_simulation.TrySpendEnergy(Simulation.EnergyCostWork,
                "کار روزانه", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.PlayerWork(kind);
        if (!ok)
        {
            _simulation.RestoreEnergy(Simulation.EnergyCostWork);
            return message;
        }
        _workedOnDay = CurrentDay;
        Player.GoalProgressMutable["quest-worked-today"] = 1;
        Player.Health = Math.Clamp(Player.Health - 2, 0, 100);
        Player.Satisfaction = Math.Clamp(Player.Satisfaction - 1, 0, 100);
        Log(message);
        return message + $" سلامتت {Player.Health:0} شد.";
    }

    /// <summary>Buys a graded axe or sword from Davud (smithy) or
    /// Nader (market). The seller must be where the player stands.</summary>
    public string BuyEquipment(string sellerId, string itemId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی خرید کنی.";
        // "davud" means the smithy: whoever holds it now sells there.
        if (sellerId == "davud")
        {
            if (Smith is null)
                return "آهنگری بسته است و هنوز کسی جایش را نگرفته؛ تبر و شمشیری فروخته نمی‌شود.";
            sellerId = Smith.Id;
        }
        string needed = sellerId == "nader" ? "market" : "smithy";
        if (PlayerLocationId != needed)
            return needed == "smithy"
                ? "تبر و شمشیر آهنگر در آهنگری فروخته می‌شود؛ اول به آهنگری برو."
                : "وسیله‌های نادر در بازار فروخته می‌شود؛ اول به بازار برو.";
        (bool ok, string message) = _simulation.PlayerBuyEquipment(sellerId, itemId);
        if (ok) Log(message);
        return message;
    }

    /// <summary>Fells one tree in the Azarkuh forest with the owned axe.</summary>
    public string ChopTree()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی درخت ببری.";
        if (PlayerLocationId != "forest")
            return "اینجا جنگل نیست؛ از میدان به جاده خروجی روستا و بعد به جنگل آذرکوه برو.";
        if (!_simulation.TrySpendEnergy(Simulation.EnergyCostChop,
                "تبر زدن و درخت بریدن", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.PlayerChopTree(CurrentDay);
        if (!ok) _simulation.RestoreEnergy(Simulation.EnergyCostChop);
        if (ok)
        {
            Player.Health = Math.Clamp(Player.Health - 1, 0, 100);
            Log(message);
        }
        return message;
    }

    /// <summary>Sells cut wood to Davud (smithy) or Nader (market).</summary>
    public string SellWood(string buyerId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی بفروشی.";
        if (buyerId == "davud")
        {
            if (Smith is null)
                return "آهنگری بسته است و هنوز کسی جایش را نگرفته؛ چوبت را در بازار به نادر بفروش.";
            buyerId = Smith.Id;
        }
        string needed = buyerId == "nader" ? "market" : "smithy";
        if (PlayerLocationId != needed)
            return "چوب را در آهنگری به آهنگر یا در بازار به نادر بفروش.";
        (bool ok, string message) = _simulation.PlayerSellWood(buyerId);
        if (ok) Log(message);
        return message;
    }

    public string SeekAnimal()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی شکار کنی.";
        if (PlayerLocationId != "forest")
            return "حیوان‌ها در جنگل آذرکوه‌اند؛ از میدان به جاده خروجی و جنگل برو.";
        if (!_simulation.TrySpendEnergy(Simulation.EnergyCostSeekAnimal,
                "گشتن دنبال حیوان در جنگل", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.PlayerSeekAnimal();
        if (!ok) _simulation.RestoreEnergy(Simulation.EnergyCostSeekAnimal);
        if (ok) Log(message);
        return message;
    }

    public string FightRound()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی بجنگی.";
        if (!_simulation.TrySpendEnergy(Simulation.EnergyCostFightRound,
                "جنگیدن با حیوان", out string refusal))
            return refusal;
        (bool ok, string message) = _simulation.PlayerFightRound();
        if (!ok) _simulation.RestoreEnergy(Simulation.EnergyCostFightRound);
        if (ok) Log(message);
        if (Player.Health <= 0 && !PlayerDown)
        {
            PlayerDown = true;
            message += " از زخم‌ها بیهوش شدی و در جنگل افتادی.";
            Log("در مبارزه با حیوان جنگل بیهوش شدی.");
        }
        return message;
    }

    public string FleeAnimal()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی فرار کنی.";
        // Fleeing is never refused for tiredness; it spends
        // whatever strength is left.
        _simulation.SpendEnergyUpTo(Simulation.EnergyCostFlee);
        (bool ok, string message) = _simulation.PlayerFleeAnimal();
        if (ok) Log(message);
        if (Player.Health <= 0 && !PlayerDown)
        {
            PlayerDown = true;
            message += " از زخم‌ها بیهوش شدی.";
        }
        return message;
    }

    public string SellHunt()
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی بفروشی.";
        if (PlayerLocationId != "market")
            return "گوشت و پوست را در بازار به نادر بفروش.";
        (bool ok, string message) = _simulation.PlayerSellHunt();
        if (ok) Log(message);
        return message;
    }

    public string EncounterLabelFa
    {
        get
        {
            AnimalKind? animal = Animals.ById(_simulation.EncounterAnimalId);
            return animal is null ? ""
                : $"{animal.NameFa} روبه‌رویت است؛ سلامتش {_simulation.EncounterHealth:0.0} از {animal.Health:0}"
                  + (animal.IsPredator ? $" و حمله‌اش {animal.Attack:0} است." : " و ممکن است فرار کند.");
        }
    }

    public bool InEncounter => _simulation.EncounterAnimalId.Length > 0;

    public string EquipmentLabelFa
    {
        get
        {
            EquipmentItem? axe = Equipment.ById(Player.AxeId);
            EquipmentItem? sword = Equipment.ById(Player.SwordId);
            string axeText = axe is null ? "تبر نداری"
                : $"{axe.NameFa} (کلاس {axe.Level}، دوام {Player.AxeDurability:0})";
            string swordText = sword is null ? "شمشیر نداری"
                : $"{sword.NameFa} (کلاس {sword.Level}، قدرت {sword.Power:0}، دوام {Player.SwordDurability:0})";
            return $"{axeText} | {swordText} | چوب: {Player.InventoryMutable[Good.Wood]:0.##} واحد";
        }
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

    // ------------------------------------------------ market haggle
    // Loop 1: bargaining plus the scale mini-game. The rules live in
    // Simulation (MarketHaggle.cs); the session only gates where the
    // player stands and writes the result into the diary.

    /// <summary>Bundles on the market stalls right now, if the player
    /// is standing in the market.</summary>
    public IReadOnlyList<HaggleOffer> MarketHaggleOffers =>
        PlayerLocationId == "market" && !PlayerDown
            ? _simulation.MarketHaggleOffers(CurrentDay)
            : [];

    public HaggleView? CurrentHaggle => _simulation.CurrentHaggle;

    public HaggleView StartHaggle(string sellerId, Good good)
    {
        if (PlayerDown)
            return _simulation.StartHaggle(sellerId, good, CurrentDay, "nowhere");
        bool running = CurrentHaggle is { Stage: HaggleStage.Bargaining };
        if (!TryStartEnergy(Simulation.EnergyCostHaggle,
                "چانه زدن سر بساط", running, out string refusal))
            return _simulation.StartHaggle(sellerId, good, CurrentDay, "nowhere")
                with { MessageFa = refusal };
        HaggleView view = _simulation.StartHaggle(
            sellerId, good, CurrentDay, PlayerLocationId);
        if (!running && view.Stage != HaggleStage.Bargaining)
            _simulation.RestoreEnergy(Simulation.EnergyCostHaggle);
        if (view.Stage == HaggleStage.Bargaining)
            Log($"پای بساط {view.SellerName} برای {view.Quantity:0} واحد {view.GoodLabelFa} چانه را شروع کردی.");
        return view;
    }

    public HaggleView HaggleOffer(HaggleMove move) =>
        _simulation.HaggleOffer(move, CurrentDay);

    public HaggleView HagglePushTooFar()
    {
        HaggleView view = _simulation.HagglePushTooFar(CurrentDay);
        if (view.Stage == HaggleStage.Closed) Log(view.MessageFa);
        return view;
    }

    public HaggleView HaggleWalkAway() => _simulation.HaggleWalkAway();

    public HaggleView HaggleAcceptPrice() =>
        _simulation.HaggleAcceptPrice(CurrentDay);

    public HaggleView HaggleSubmitScale(double position)
    {
        HaggleView view = _simulation.HaggleSubmitScale(position, CurrentDay);
        if (view.Stage == HaggleStage.Settled)
            Log($"معامله بازار با {view.SellerName}: {view.Quantity:0} واحد {view.GoodLabelFa} " +
                $"با {view.FinalPrice:0.00} سکه ({view.ResultLabelFa}).");
        return view;
    }

    // ------------------------------------------------ bakery queue
    // Loop 2: the ration queue mini-game. The rules live in
    // Simulation (BakeryQueue.cs); the session only gates where the
    // player stands and writes the result into the diary.

    /// <summary>Whether today's queue can start here, and if not, why.</summary>
    public BakeryQueueStatus BakeryQueueStatus =>
        PlayerDown
            ? new BakeryQueueStatus(false, "بیهوشی و نمی‌توانی صف را تقسیم کنی.")
            : _simulation.BakeryQueueAvailability(
                CurrentDay, PlayerLocationId, CurrentPart);

    public BakeryQueueView? CurrentBakeryQueue => _simulation.CurrentBakeryQueue;

    public BakeryQueueView StartBakeryQueue()
    {
        bool running = CurrentBakeryQueue
            is { Stage: BakeryQueueStage.Distributing };
        if (!PlayerDown && !TryStartEnergy(
                Simulation.EnergyCostBakeryQueue,
                "تقسیم صف نانوایی", running, out string refusal))
            return _simulation.StartBakeryQueue(
                    CurrentDay, "nowhere", CurrentPart)
                with { MessageFa = refusal };
        BakeryQueueView view = PlayerDown
            ? _simulation.StartBakeryQueue(CurrentDay, "nowhere", CurrentPart)
            : _simulation.StartBakeryQueue(
                CurrentDay, PlayerLocationId, CurrentPart);
        if (!running && view.Stage != BakeryQueueStage.Distributing)
            _simulation.RestoreEnergy(Simulation.EnergyCostBakeryQueue);
        if (view.Stage == BakeryQueueStage.Distributing)
            Log($"پای پیشخوان {view.BakerName} تقسیم صف سهمیه را شروع کردی؛ " +
                $"{view.PoolTotal} نان روی پیشخوان بود.");
        return view;
    }

    public BakeryQueueView BakeryQueueAllocate(string groupId, int loaves)
    {
        BakeryQueueView view =
            _simulation.BakeryQueueAllocate(groupId, loaves, CurrentDay);
        LogBakeryQueueResult(view);
        return view;
    }

    public BakeryQueueView BakeryQueueTakeOwnShare()
    {
        BakeryQueueView view = _simulation.BakeryQueueTakeOwnShare(CurrentDay);
        LogBakeryQueueResult(view);
        return view;
    }

    public BakeryQueueView BakeryQueueGiveOwnShare() =>
        _simulation.BakeryQueueGiveOwnShare(CurrentDay);

    public BakeryQueueView BakeryQueueBuyExtra(int loaves) =>
        _simulation.BakeryQueueBuyExtra(loaves, CurrentDay);

    public BakeryQueueView BakeryQueueClose()
    {
        BakeryQueueView view = _simulation.BakeryQueueClose(CurrentDay);
        LogBakeryQueueResult(view);
        return view;
    }

    private void LogBakeryQueueResult(BakeryQueueView view)
    {
        if (view.Stage == BakeryQueueStage.Done)
            Log($"صف نانوایی: {view.MessageFa} ({view.ResultLabelFa})");
    }

    // ------------------------------------------------ smithy hammer
    // Loop 3: the anvil commission mini-game. The rules live in
    // Simulation (SmithyHammer.cs); the session only gates where the
    // player stands and writes the result into the diary.

    /// <summary>Whether the anvil can be worked here, and if not, why.</summary>
    public ForgeStatus SmithyForgeStatus =>
        PlayerDown
            ? new ForgeStatus(false, "بیهوشی و نمی‌توانی چکش بزنی.")
            : _simulation.SmithyForgeStatus(PlayerLocationId);

    /// <summary>Commissions on offer at the anvil right now.</summary>
    public IReadOnlyList<ForgeOffer> SmithyForgeOffers =>
        PlayerLocationId == "smithy" && !PlayerDown
            ? _simulation.SmithyForgeOffers(CurrentDay)
            : [];

    public ForgeView? CurrentForge => _simulation.CurrentForge;

    public ForgeView StartForge(string orderId)
    {
        bool running = CurrentForge is { Stage: ForgeStage.Forging };
        if (!PlayerDown && !TryStartEnergy(Simulation.EnergyCostForge,
                "چکش زدن پای سندان", running, out string refusal))
            return _simulation.StartForge(orderId, CurrentDay, "nowhere")
                with { MessageFa = refusal };
        ForgeView view = PlayerDown
            ? _simulation.StartForge(orderId, CurrentDay, "nowhere")
            : _simulation.StartForge(orderId, CurrentDay, PlayerLocationId);
        if (!running && view.Stage != ForgeStage.Forging)
            _simulation.RestoreEnergy(Simulation.EnergyCostForge);
        if (view.Stage == ForgeStage.Forging)
            Log($"پای سندان {view.SmithName} سفارش را شروع کردی: {view.OrderLabelFa}.");
        return view;
    }

    public ForgeView ForgeStrike(double position)
    {
        ForgeView view = _simulation.ForgeStrike(position, CurrentDay);
        if (view.Stage == ForgeStage.Done)
            Log($"آهنگری: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    public ForgeView ForgeReheat() =>
        _simulation.ForgeReheat(CurrentDay);

    // ------------------------------------------------ mine digging
    // Place mini-game: the player's own face in the iron mine.
    // The rules live in Simulation (MineDig.cs); the session only
    // gates where the player stands and writes the result into
    // the diary.

    /// <summary>Whether the mine face can be worked here, and if
    /// not, why.</summary>
    public MineDigStatus MineDigStatus => PlayerDown
        ? new MineDigStatus(false, "بیهوشی و نمی‌توانی کلنگ بزنی.")
        : _simulation.MineDigAvailability(
            CurrentDay, PlayerLocationId, CurrentPart);

    public MineDigView? CurrentMineDig => _simulation.CurrentMineDig;

    public MineDigView StartMineDig()
    {
        bool running = CurrentMineDig is { Stage: MineDigStage.Digging };
        if (!PlayerDown && !TryStartEnergy(Simulation.EnergyCostMineDig,
                "کلنگ زدن در معدن", running, out string refusal))
            return _simulation.StartMineDig(CurrentDay, "nowhere", CurrentPart)
                with { MessageFa = refusal };
        MineDigView view = PlayerDown
            ? _simulation.StartMineDig(CurrentDay, "nowhere", CurrentPart)
            : _simulation.StartMineDig(
                CurrentDay, PlayerLocationId, CurrentPart);
        if (!running && view.Stage != MineDigStage.Digging)
            _simulation.RestoreEnergy(Simulation.EnergyCostMineDig);
        if (view.Stage == MineDigStage.Digging)
            Log("با فانوس زیر زمین معدن رفتی تا رگه آهن بکنی.");
        return view;
    }

    public MineDigView MineDigCell(int index)
    {
        MineDigView view = _simulation.MineDigCell(index, CurrentDay);
        if (view.Stage == MineDigStage.Collapsed)
            Log($"معدن: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    public MineDigView LeaveMineDig()
    {
        MineDigView view = _simulation.LeaveMineDig(CurrentDay);
        if (view.Stage == MineDigStage.Left)
            Log($"معدن: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    /// <summary>Sells carried iron to Davud (smithy) or Nader
    /// (market), like cut wood.</summary>
    public string SellIron(string buyerId)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی بفروشی.";
        if (buyerId == "davud")
        {
            if (Smith is null)
                return "آهنگری بسته است و هنوز کسی جایش را نگرفته؛ آهنت را در بازار به نادر بفروش.";
            buyerId = Smith.Id;
        }
        string needed = buyerId == "nader" ? "market" : "smithy";
        if (PlayerLocationId != needed)
            return "آهن را در آهنگری به آهنگر یا در بازار به نادر بفروش.";
        (bool ok, string message) = _simulation.PlayerSellIron(buyerId);
        if (ok) Log(message);
        return message;
    }

    // ------------------------------------------------ council night
    // Loop 4: the night council and its vote. The rules live in
    // Simulation (CouncilNight.cs); the session only gates where
    // the player stands and writes the result into the diary.

    /// <summary>Whether the council can sit here tonight, and if
    /// not, why — plus tonight's agenda when it can.</summary>
    public CouncilStatus CouncilStatus => PlayerDown
        ? new CouncilStatus(false, "بیهوشی و نمی‌توانی به شورا بروی.", "", "")
        : _simulation.CouncilAvailability(
            CurrentDay, PlayerLocationId, CurrentPart, IsDeveloperMode);

    public CouncilView? CurrentCouncil => _simulation.CurrentCouncil;

    public CouncilView StartCouncil()
    {
        bool running = CurrentCouncil is { Stage: CouncilStage.Lobbying
            or CouncilStage.Voting };
        if (!PlayerDown && !TryStartEnergy(Simulation.EnergyCostCouncil,
                "نشستن در شورای شب", running, out string refusal))
            return _simulation.StartCouncil(
                    CurrentDay, "nowhere", CurrentPart, IsDeveloperMode)
                with { MessageFa = refusal };
        CouncilView view = PlayerDown
            ? _simulation.StartCouncil(CurrentDay, "nowhere", CurrentPart,
                IsDeveloperMode)
            : _simulation.StartCouncil(
                CurrentDay, PlayerLocationId, CurrentPart, IsDeveloperMode);
        if (!running && view.Stage != CouncilStage.Lobbying)
            _simulation.RestoreEnergy(Simulation.EnergyCostCouncil);
        if (view.Stage == CouncilStage.Lobbying)
            Log($"شب شورا شروع شد؛ دستور جلسه: {view.TopicTitleFa}.");
        return view;
    }

    public CouncilView CouncilLobby(string memberId, CouncilMove move) =>
        _simulation.CouncilLobby(memberId, move, CurrentDay, IsDeveloperMode);

    public CouncilView CouncilCastPlayerVote(int direction)
    {
        CouncilView view = _simulation.CouncilCastPlayerVote(
            direction, CurrentDay, IsDeveloperMode);
        if (view.Stage == CouncilStage.Done)
            Log($"شورا: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    public CouncilView CouncilCallVote() =>
        _simulation.CouncilCallVote(CurrentDay, IsDeveloperMode);

    public CouncilView CouncilRevealVote()
    {
        CouncilView view =
            _simulation.CouncilRevealVote(CurrentDay, IsDeveloperMode);
        if (view.Stage == CouncilStage.Done)
            Log($"شورا: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    // ------------------------------------------------ evidence in dialogue
    // Last loop: laying a known secret on the table in conversation,
    // presented as rumour, witness or proof. The rules live in
    // Simulation (EvidenceConfront.cs); the session only gates that
    // the person is standing here and writes the result in the diary.

    /// <summary>Secrets the player could present to this person, from
    /// their real knowledge only; empty when they know nothing.</summary>
    public EvidenceView EvidenceFor(string npcId) => PlayerDown
        ? new EvidenceView(EvidenceStage.Closed, npcId, "", [], "",
            "بیهوشی و نمی‌توانی مدرکی رو کنی.", "", "")
        : _simulation.EvidenceOptionsFor(
            npcId, CurrentDay, PlayerLocationId, IsDeveloperMode);

    public EvidenceView ConfrontEvidence(
        string npcId, string secretId, int level)
    {
        EvidenceView view = PlayerDown
            ? new EvidenceView(EvidenceStage.Closed, npcId, "", [], "",
                "بیهوشی و نمی‌توانی مدرکی رو کنی.", "", "")
            : _simulation.ConfrontEvidence(npcId, secretId, level,
                CurrentDay, PlayerLocationId, CurrentPart,
                IsDeveloperMode);
        if (view.Stage == EvidenceStage.Done)
            Log($"رو کردن مدرک پیش {view.NpcName}: {view.MessageFa} " +
                $"({view.ResultLabelFa})");
        return view;
    }

    // ------------------------------------------------ square eavesdropping
    // Place mini-game: evening talk in the square, pieced into
    // one story. The rules live in Simulation
    // (SquareEavesdrop.cs); the session only gates where the
    // player stands and writes the result into the diary.

    /// <summary>Whether the evening talk can be heard here, and
    /// if not, why.</summary>
    public EavesdropStatus EavesdropStatus => PlayerDown
        ? new EavesdropStatus(false, "بیهوشی و نمی‌توانی به حرف‌های میدان گوش بدهی.")
        : _simulation.EavesdropAvailability(
            CurrentDay, PlayerLocationId, CurrentPart);

    public EavesdropView? CurrentEavesdrop => _simulation.CurrentEavesdrop;

    public EavesdropView StartEavesdrop()
    {
        bool running = CurrentEavesdrop
            is { Stage: EavesdropStage.Listening };
        if (!PlayerDown && !TryStartEnergy(
                Simulation.EnergyCostEavesdrop,
                "نشستن و گوش دادن در میدان", running, out string refusal))
            return _simulation.StartEavesdrop(
                    CurrentDay, "nowhere", CurrentPart)
                with { MessageFa = refusal };
        EavesdropView view = PlayerDown
            ? _simulation.StartEavesdrop(CurrentDay, "nowhere", CurrentPart)
            : _simulation.StartEavesdrop(
                CurrentDay, PlayerLocationId, CurrentPart);
        if (!running && view.Stage != EavesdropStage.Listening)
            _simulation.RestoreEnergy(Simulation.EnergyCostEavesdrop);
        if (view.Stage == EavesdropStage.Listening)
            Log("عصر در میدان کنار چاه نشستی تا حرف‌های مردم را بشنوی.");
        return view;
    }

    public EavesdropView ToggleEavesdropFragment(int index) =>
        _simulation.ToggleEavesdropFragment(index);

    public EavesdropView AssembleEavesdrop() =>
        _simulation.AssembleEavesdrop();

    public EavesdropView KeepEavesdrop()
    {
        EavesdropView view = _simulation.KeepEavesdrop(CurrentDay);
        if (view.Stage == EavesdropStage.Done)
            Log($"شنود میدان: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    public EavesdropView SpreadEavesdrop()
    {
        EavesdropView view = _simulation.SpreadEavesdrop(CurrentDay);
        if (view.Stage == EavesdropStage.Done)
            Log($"شنود میدان: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    /// <summary>Developer mode only: evening in the square with
    /// a real secret in people's mouths, so the scene can be
    /// seen without waiting for the village to produce news.</summary>
    public string DeveloperEavesdropSetup()
    {
        if (!IsDeveloperMode)
            return "این دکمه فقط در حالت توسعه‌دهنده است.";
        CurrentPart = DayPart.Evening;
        PlayerLocationId = "square";
        Player.LocationId = "square";
        _simulation.AssignLocations(CurrentDay,
            drought: CurrentDay is >= 31 and <= 60, CurrentPart);
        string message = _simulation.DeveloperEavesdropSetup(CurrentDay);
        MarkPeopleHereSeen();
        Log(message);
        return message;
    }

    // ------------------------------------------------ forest path
    // Last place mini-game: the road out and the forest as a
    // walk with readable signs. The rules live in Simulation
    // (ForestPath.cs); the session only gates where the player
    // stands and writes the result into the diary.

    /// <summary>Whether the forest path can be walked here, and
    /// if not, why.</summary>
    public ForestPathStatus ForestPathStatus => PlayerDown
        ? new ForestPathStatus(false, "بیهوشی و نمی‌توانی راه جنگل را بروی.")
        : _simulation.ForestPathAvailability(
            CurrentDay, PlayerLocationId, CurrentPart);

    public ForestPathView? CurrentForestPath =>
        _simulation.CurrentForestPath;

    public ForestPathView StartForestPath()
    {
        bool running = CurrentForestPath is { Stage: ForestPathStage.Choosing
            or ForestPathStage.Walking or ForestPathStage.Encounter };
        if (!PlayerDown && !TryStartEnergy(
                Simulation.EnergyCostForestPath,
                "راه افتادن در مسیر جنگل", running, out string refusal))
            return _simulation.StartForestPath(
                    CurrentDay, "nowhere", CurrentPart)
                with { MessageFa = refusal };
        ForestPathView view = PlayerDown
            ? _simulation.StartForestPath(CurrentDay, "nowhere", CurrentPart)
            : _simulation.StartForestPath(
                CurrentDay, PlayerLocationId, CurrentPart);
        if (!running && view.Stage != ForestPathStage.Choosing)
            _simulation.RestoreEnergy(Simulation.EnergyCostForestPath);
        if (view.Stage == ForestPathStage.Choosing)
            Log("سر جاده جنگل ایستادی تا یکی از سه کوره‌راه را انتخاب کنی.");
        return view;
    }

    public ForestPathView ChooseForestRoute(string routeId)
    {
        ForestPathView view =
            _simulation.ChooseForestRoute(routeId, CurrentDay);
        if (view.Stage == ForestPathStage.Walking)
            Log($"راه جنگل: {view.RouteNameFa} را گرفتی.");
        return view;
    }

    public ForestPathView ForestPathAct(string action)
    {
        // Gathering and pushing on cost strength; waiting, turning
        // back and returning never do, so the road home is open.
        bool heavy = action is "gather" or "advance" or "detour";
        if (heavy && !_simulation.TrySpendEnergy(
                Simulation.EnergyCostForestAct,
                "ادامه راه جنگل", out string refusal))
            return _simulation.CurrentForestPath is { } current
                ? current with { MessageFa = refusal }
                : _simulation.ForestPathAct(action, CurrentDay);
        ForestPathView view =
            _simulation.ForestPathAct(action, CurrentDay);
        if (view.Stage == ForestPathStage.Done)
            Log($"مسیر جنگل: {view.MessageFa} ({view.ResultLabelFa})");
        else if (view.Stage == ForestPathStage.Encounter)
            Log($"مسیر جنگل: {view.MessageFa}");
        return view;
    }

    public ForestPathView ReturnFromForestPath()
    {
        ForestPathView view =
            _simulation.ReturnFromForestPath(CurrentDay);
        if (view.Stage == ForestPathStage.Done)
            Log($"مسیر جنگل: {view.MessageFa} ({view.ResultLabelFa})");
        return view;
    }

    /// <summary>Developer mode only: morning on the forest road
    /// with a graded axe and sword, so the scene can be seen
    /// without first earning the tools.</summary>
    public string DeveloperForestPathSetup()
    {
        if (!IsDeveloperMode)
            return "این دکمه فقط در حالت توسعه‌دهنده است.";
        CurrentPart = DayPart.Morning;
        PlayerLocationId = "forest-road";
        Player.LocationId = "forest-road";
        string message = _simulation.DeveloperForestPathSetup();
        MarkPeopleHereSeen();
        Log(message);
        return message;
    }

    /// <summary>Buys bread from the baker; the market really feels it.</summary>
    public string BuyBread(double quantity)
    {
        if (PlayerDown) return "بیهوشی و نمی‌توانی خرید کنی.";
        if (PlayerLocationId != "bakery")
        {
            Log($"خواستی نان بخری، ولی در {PlayerLocation.Name} نان نمی‌فروشند.");
            return "نان فقط در نانوایی فروخته می‌شود؛ اول از جاده به نانوایی برو.";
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
        // The village as the player leaves it tonight, so the
        // morning report can name what actually changed overnight.
        MorningReport.Snapshot beforeSleep = MorningReport.Capture(this);

        bool fedTonight = true;
        if (_simulation.PlayerEatMeat())
        {
            Player.HungerStreak = 0;
            Player.Health = Math.Clamp(Player.Health + 2, 0, 100);
            notes.Add("گوشت شکار خوردی و جانت تازه شد.");
        }
        else if (_simulation.PlayerEatBread())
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
            fedTonight = false;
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

        _simulation.WakeEnergy(fedTonight);
        DayReport fullReport = _simulation.StepDay();
        DayReport report = IsDeveloperMode ? fullReport : VisibleReport(fullReport);
        LastReport = report;
        if (!IsDeveloperMode) LearnFromPublicEvents(fullReport);

        // StepDay placed everyone for the day that just ran; the player
        // now wakes into the next morning, so place everyone for the
        // new day too — otherwise the daily rhythm lags one day behind
        // what the player sees (Mina would still be at yesterday's place).
        CurrentPart = DayPart.Morning;
        _simulation.AssignLocations(CurrentDay,
            drought: CurrentDay is >= 31 and <= 60, CurrentPart);
        MarkPeopleHereSeen();

        if (Commitment is { Status: CommitmentStatus.Active } commitment &&
            report.Day >= commitment.DeadlineDay)
        {
            commitment.Status = CommitmentStatus.Failed;
            notes.Add(Dialogue.CommitmentFailed(this, commitment, report.Day));
        }

        // Council coin promises come due in the morning light.
        foreach (string note in _simulation.CheckCouncilPromises(CurrentDay))
        {
            notes.Add(note);
            Log(note);
        }

        // Morning consequences, derived from the overnight change:
        // the player's own food first, then price, hunger, mood,
        // cases and regard. Interfaces show this where the player
        // actually is, instead of burying it in a diary tab.
        LastMorningReportFa =
            MorningReport.Build(this, beforeSleep, report);

        // The journal line names this day's facts — who went
        // hungry, whether the player's bag is empty — instead of
        // repeating one identical sentence every morning.
        string hungryPart = report.HungryCount > 0
            ? $"{FaDigits.Of(report.HungryCount)} نفر گرسنه ماندند"
            : "کسی گرسنه نماند";
        string bagPart = DailyGoalBoard.FoodUnits(Player) == 0
            ? " و کیسه‌ات خالی است"
            : "";
        string shelvesPart = report.HungryCount == 0
                && Stock(Good.Bread) / Math.Max(1, VillagePopulation) < 0.45
            ? "انبار نان روستا خالی شده است"
            : VillageFoodLabelFa;
        Log(IsDeveloperMode
            ? $"روز {report.Day} گذشت؛ جیره نان روستا {report.BreadRation:0.00}، {hungryPart} و رضایت میانگین {report.MeanSatisfaction:0.0} بود{bagPart}."
            : $"روز {report.Day} گذشت؛ {shelvesPart}، {hungryPart} و {VillageMoodLabelFa}{bagPart}.");
        return (report, notes);
    }

    // Normal mode sees public happenings and rumours, not the
    // simulation's private event ledger. Developer mode keeps the full
    // report above.
    private static readonly HashSet<string> SecretEventKinds = new()
    {
        "tool-theft", "tool-theft-unnoticed", "tool-accusation-silence",
        "kaveh-seeks-michael", "soldier-betrayal",
        "amirhossein-bought", "amirhossein-refuses", "amirhossein-informs",
        "nader-support", "nader-bahram-alliance", "nader-mercenary",
        "arman-refuses-nader",
    };

    private DayReport VisibleReport(DayReport report)
    {
        string[] secretPhrases =
        [
            "بی‌صدا", "بی‌سروصدا", "پنهانی", "کسی نمی‌داند پولش از نادر",
            "نادر خواست آرمان را با پولش", "آرمان خبر پیشنهاد نادر",
            "امیرحسین را با", "خبرچین فرهاد شد", "خبر نقشه‌اش را به فرهاد", "پول مایکل را رد کرد",
            "اتحاد واقعی شد", "مدرک انحصار",
        ];
        // Primary filter is structured: narration matching a secret
        // event's recorded outcome is dropped by KindId, whatever
        // words it uses. The phrase list stays as a fallback for
        // narration that has no event record behind it.
        string[] secretOutcomes = report.EventData
            .Where(e => SecretEventKinds.Contains(e.KindId))
            .Select(e => e.OutcomeFa)
            .Where(o => o.Length > 0)
            .ToArray();
        var visibleEvents = report.Events
            .Where(e => !secretPhrases.Any(e.Contains)
                        && !secretOutcomes.Any(o => e.Contains(o) || o.Contains(e)))
            .ToList();
        var visibleData = report.EventData
            .Where(e => !SecretEventKinds.Contains(e.KindId))
            .ToList();
        var scenes = SceneSystem.FromEvents(report.Day, report.Drought,
            report.BreadRation + report.PorridgeRation, report.HungryCount,
            visibleData, visibleEvents,
            id => People.FirstOrDefault(p => p.Id == id)?.Name ?? id);
        return report with { Events = visibleEvents, Scenes = scenes, EventData = visibleData };
    }

    private void LearnFromPublicEvents(DayReport report)
    {
        foreach (GameEvent ev in report.EventData)
        {
            switch (ev.KindId)
            {
                case "michael-plot-started":
                case "michael-plot-rumor":
                    TeachPlayer("michael-plot", KnowledgeSource.Rumor, 0.55,
                        "می‌گویند مایکل برای گرفتن قدرت از پدرش آدم جمع می‌کند.", report.Day);
                    break;
                case "cellar-rumor":
                    TeachPlayer("bahram-cellar", KnowledgeSource.Rumor, 0.45,
                        "می‌گویند بهرام گندم را جایی پنهان کرده است.", report.Day);
                    break;
                case "cellar-discovered":
                    TeachPlayer("bahram-cellar", KnowledgeSource.Witnessed, 0.95,
                        "زیرزمین گندم بهرام جلوی مردم لو رفت.", report.Day);
                    break;
                case "tool-accusation":
                    TeachPlayer("tool-theft", KnowledgeSource.Rumor, 0.55,
                        "رستم، کاوه را به دزدی ابزار متهم کرد.", report.Day);
                    break;
                case "soldier-betrayal-news":
                    TeachPlayer("soldier-betrayal", KnowledgeSource.Rumor, 0.55,
                        "می‌گویند سربازهای مایکل دارند از او جدا می‌شوند.", report.Day);
                    break;
                case "arman-preaching":
                    TeachPlayer("arman-preaching", KnowledgeSource.Witnessed, 0.8,
                        "آرمان علنی از حکومت دینی گفت و پیرو جمع کرد.", report.Day);
                    break;
                case "arman-splits-nader":
                    TeachPlayer("nader-arman-funding", KnowledgeSource.Told, 0.8,
                        "آرمان از نادر جدا شد و راز پول گرفتنش از او لو رفت.", report.Day);
                    break;
                case "village-raid-repelled":
                case "village-raid-looted":
                case "village-raid-hostage":
                    TeachPlayer("village-raid", KnowledgeSource.Witnessed, 0.85,
                        "مزدورها و دزدها به روستا حمله کردند.", report.Day);
                    break;
                case "nader-corruption-exposed":
                    TeachPlayer("nader-corruption", KnowledgeSource.Told, 0.8,
                        "فساد و انحصار نادر علنی شد.", report.Day);
                    break;
            }
        }
        if (report.Day == 31)
            TeachPlayer("village-crisis", KnowledgeSource.Witnessed, 0.9,
                "خشکسالی شروع شد و روستا وارد بحران غذا شد.", report.Day);
    }
}
