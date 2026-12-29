namespace TextGame.Core;

/// <summary>Jobs in the sample village. Names and jobs are temporary content.</summary>
public enum Job
{
    Farmer,
    Baker,
    Miner,
    Blacksmith,
    Trader,
    Chief,
    ChiefSon,
    Worker,
    Repairer,
    Unemployed,
    Player,
}

/// <summary>Personality traits as numbers from 0 to 100, so decisions can use them.</summary>
public sealed record Traits(int Caution, int Greed, int Social, int Risk, int Ambition);

/// <summary>
/// Deeper temperament (0-100): the parts of a person that make the same
/// event produce different decisions. Pride, faith and strictness drive
/// Arman and Farhad; idealism and talkativeness drive Sara;
/// corruptibility is how easily money can bend someone (Farhad: almost
/// never; Nader assumes everyone has a price).
/// </summary>
public sealed record Temperament(
    int Pride = 40,
    int Faith = 40,
    int Strictness = 40,
    int Idealism = 40,
    int Talkative = 40,
    int Corruptibility = 40,
    int Loyalty = 50);

/// <summary>
/// A family member who is not (yet) a full simulated person: they exist
/// as a real obligation on the character — mouths to feed, a goal to
/// provide for — without pretending to be a thirteenth-plus NPC.
/// </summary>
public sealed record Dependent(string Name, string RelationFa);

/// <summary>
/// One person in the world: a villager, or the player character.
/// Every person owns their money and inventory personally;
/// there is no shared village stock that goods silently move through.
/// </summary>
public sealed class Person
{
    public Person(string id, string name, int age, Job job, Traits traits)
    {
        Id = id;
        Name = name;
        Age = age;
        Job = job;
        Traits = traits;
        DialogueFileId = id;
        foreach (Good good in Enum.GetValues<Good>())
            InventoryMutable[good] = 0;
    }

    public string Id { get; }

    /// <summary>Which content/dialogues file speaks for this person.
    /// The 13 named villagers have their own file; a successor promoted
    /// from the background population shares the temporary successor
    /// file for their trade until the writers give them their own.</summary>
    public string DialogueFileId { get; internal set; }

    public string Name { get; }
    public int Age { get; }
    public Job Job { get; }
    public Traits Traits { get; }

    /// <summary>Deeper temperament; set from the character profile.</summary>
    public Temperament Temperament { get; internal set; } = new();

    /// <summary>Stable goal ids this person pursues (see CharacterProfiles).</summary>
    public IReadOnlyList<string> GoalIds { get; internal set; } = [];

    /// <summary>Stable need ids that press on this person daily.</summary>
    public IReadOnlyList<string> NeedIds { get; internal set; } = [];

    /// <summary>Family who depend on this person but are not full NPCs yet.</summary>
    public IReadOnlyList<Dependent> Dependents { get; internal set; } = [];

    /// <summary>Mouths this person must feed, including themselves.</summary>
    public int HouseholdMouths { get; internal set; } = 1;

    /// <summary>Relative size/quality of their land or workplace (1 = average).</summary>
    public double LandFactor { get; internal set; } = 1.0;

    // --- living state that grows out of goals and decisions (saved) ---

    /// <summary>Wheat hidden away from the market (Bahram's secret cellar).</summary>
    public double HiddenWheat { get; internal set; }

    /// <summary>How much the village suspects the hidden stock (0-1).</summary>
    public double Suspicion { get; internal set; }

    /// <summary>True once the hidden stock has been found and confiscated.</summary>
    public bool CellarDiscovered { get; internal set; }

    /// <summary>Learned skill (Amirhossein learning farming from Sara).</summary>
    public double Skill { get; internal set; }

    /// <summary>Money owed to another named person, with interest included.
    /// Zero means no debt. The creditor and due day are real state:
    /// repayment, shame and default all grow out of them.</summary>
    public double Debt { get; internal set; }
    public string DebtCreditorId { get; internal set; } = "";
    public int DebtDueDay { get; internal set; }

    /// <summary>Owned axe/sword (catalog ids in Equipment) and their
    /// remaining durability. Empty id means none owned yet.</summary>
    public string AxeId { get; internal set; } = "";
    public double AxeDurability { get; internal set; }
    public string SwordId { get; internal set; } = "";
    public double SwordDurability { get; internal set; }

    /// <summary>True when the person has given up and left the village.</summary>
    public bool LeftVillage { get; internal set; }

    /// <summary>False after a real death (poison, execution, violence).</summary>
    public bool IsAlive { get; internal set; } = true;

    /// <summary>True while held prisoner; they eat, but do not act or talk freely.</summary>
    public bool IsImprisoned { get; internal set; }

    /// <summary>Short visible state for interfaces; empty when ordinary.</summary>
    public string StateLabelFa => !IsAlive ? "مرده" : IsImprisoned ? "زندانی" : LeftVillage ? "رفته از روستا" : "";

    /// <summary>
    /// Progress toward personal goals, by stable goal id: Arman's church
    /// cross savings, Michael's supporters, Mina's savings, pressure on
    /// Farhad... Numbers, not flags: decisions read and grow them.
    /// </summary>
    private readonly Dictionary<string, double> _goalProgress = new();
    public IReadOnlyDictionary<string, double> GoalProgress => _goalProgress;
    internal Dictionary<string, double> GoalProgressMutable => _goalProgress;

    public double ProgressOf(string goalId)
        => _goalProgress.TryGetValue(goalId, out double value) ? value : 0;

    public double Money { get; internal set; } = 60;
    public double Satisfaction { get; internal set; } = 70;
    public double Health { get; internal set; } = 100;

    /// <summary>Total hungry days over the whole run (for reports).</summary>
    public int HungerDays { get; internal set; }

    /// <summary>Consecutive hungry days right now; hunger compounds.</summary>
    public int HungerStreak { get; internal set; }

    /// <summary>Where this person is today (a Locations id).</summary>
    public string LocationId { get; internal set; } = "square";

    // Conversation memory: how often, and when, the player talked to them.
    public int TalkCount { get; internal set; }
    public int LastTalkDay { get; internal set; }
    public int TalksToday { get; internal set; }

    /// <summary>Only meaningful for farmers and miners (0-100).</summary>
    public double ToolHealth { get; internal set; } = 85;

    private readonly Dictionary<Good, double> _inventory = new();
    public IReadOnlyDictionary<Good, double> Inventory => _inventory;
    internal Dictionary<Good, double> InventoryMutable => _inventory;

    /// <summary>Sparse relationships: only pairs that matter are stored (-100..100).</summary>
    private readonly Dictionary<string, double> _relationships = new();
    public IReadOnlyDictionary<string, double> Relationships => _relationships;
    internal Dictionary<string, double> RelationshipsMutable => _relationships;

    /// <summary>Simple event memory, in the person's own words.</summary>
    private readonly List<string> _memory = new();
    public IReadOnlyList<string> Memory => _memory;
    internal List<string> MemoryMutable => _memory;

    /// <summary>
    /// What this person actually knows, by stable fact id — separate from
    /// memory. A secret nobody witnessed is not in here, so nobody can
    /// react to it; rumour, spying and betrayal all grow out of this.
    /// </summary>
    /// <summary>Trust in each other person (-100..100), asymmetric:
    /// Farhad may trust Amirhossein while Michael never will again.
    /// Missing entries derive from the relationship value.</summary>
    private readonly Dictionary<string, double> _trust = new();
    public IReadOnlyDictionary<string, double> Trust => _trust;
    internal Dictionary<string, double> TrustMutable => _trust;

    /// <summary>Grudge held against each other person (0..100). Betrayal
    /// feeds it; time, apology and compensation drain it. A grudge is
    /// what turns a past betrayal into a future revenge.</summary>
    private readonly Dictionary<string, double> _grudges = new();
    public IReadOnlyDictionary<string, double> Grudges => _grudges;
    internal Dictionary<string, double> GrudgesMutable => _grudges;

    private readonly Dictionary<string, KnowledgeEntry> _knowledge = new();
    public IReadOnlyDictionary<string, KnowledgeEntry> Knowledge => _knowledge;
    internal Dictionary<string, KnowledgeEntry> KnowledgeMutable => _knowledge;
}
