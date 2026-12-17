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
        foreach (Good good in Enum.GetValues<Good>())
            Inventory[good] = 0;
    }

    public string Id { get; }
    public string Name { get; }
    public int Age { get; }
    public Job Job { get; }
    public Traits Traits { get; }

    public double Money { get; set; } = 60;
    public double Satisfaction { get; set; } = 70;
    public double Health { get; set; } = 100;

    /// <summary>Total hungry days over the whole run (for reports).</summary>
    public int HungerDays { get; set; }

    /// <summary>Consecutive hungry days right now; hunger compounds.</summary>
    public int HungerStreak { get; set; }

    /// <summary>Where this person is today (a Locations id).</summary>
    public string LocationId { get; set; } = "square";

    // Conversation memory: how often, and when, the player talked to them.
    public int TalkCount { get; set; }
    public int LastTalkDay { get; set; }
    public int TalksToday { get; set; }

    /// <summary>Only meaningful for farmers and miners (0-100).</summary>
    public double ToolHealth { get; set; } = 85;

    public Dictionary<Good, double> Inventory { get; } = new();

    /// <summary>Sparse relationships: only pairs that matter are stored (-100..100).</summary>
    public Dictionary<string, double> Relationships { get; } = new();

    /// <summary>Simple event memory, in the person's own words.</summary>
    public List<string> Memory { get; } = new();
}
