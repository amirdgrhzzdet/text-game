namespace TextGame.Core;

/// <summary>The four goods in the first village simulation.</summary>
public enum Good
{
    Wheat,
    Bread,
    Iron,
    Tools,
}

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
}

/// <summary>Personality traits as numbers from 0 to 100, so decisions can use them.</summary>
public sealed record Traits(int Caution, int Greed, int Social, int Risk, int Ambition);

/// <summary>
/// One villager. Every person owns their money and inventory personally;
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
    public int HungerDays { get; set; }

    /// <summary>Only meaningful for farmers and miners (0-100).</summary>
    public double ToolHealth { get; set; } = 85;

    public Dictionary<Good, double> Inventory { get; } = new();

    /// <summary>Sparse relationships: only pairs that matter are stored (-100..100).</summary>
    public Dictionary<string, double> Relationships { get; } = new();

    /// <summary>Simple event memory: recorded and reported, not yet used for decisions.</summary>
    public List<string> Memory { get; } = new();
}

/// <summary>One day of the simulation, for reporting.</summary>
public sealed record DayReport(
    int Day,
    bool Drought,
    IReadOnlyDictionary<Good, double> Prices,
    IReadOnlyDictionary<Good, double> TotalStocks,
    double BreadRation,
    double MeanSatisfaction,
    double MichaelSatisfaction,
    IReadOnlyList<string> Events);

/// <summary>Final numbers of one 100-day run.</summary>
public sealed record SimulationSummary(
    string Scenario,
    double MaxBreadPrice,
    int HungerPersonDays,
    double MinMeanSatisfaction,
    double FinalMeanSatisfaction,
    double MichaelMinSatisfaction,
    double MichaelFinalSatisfaction,
    int Bankruptcies,
    double CrisisWheatImported,
    IReadOnlyDictionary<Good, double> FinalStocks,
    IReadOnlyDictionary<string, double> FinalMoney);

public sealed record SimulationResult(
    IReadOnlyList<DayReport> Days,
    SimulationSummary Summary,
    IReadOnlyList<Person> People);
