namespace TextGame.Core;

/// <summary>One day of the simulation, for reporting.</summary>
public sealed record DayReport(
    int Day,
    bool Drought,
    IReadOnlyDictionary<Good, double> Prices,
    IReadOnlyDictionary<Good, double> TotalStocks,
    double BreadRation,
    double PorridgeRation,
    int HungryCount,
    double MeanSatisfaction,
    double MichaelSatisfaction,
    IReadOnlyList<string> Events,
    IReadOnlyList<string> Scenes)
{
    /// <summary>Today's events as data (actor, target, place, witnesses,
    /// cause), so scenes and tests read facts, not sentences.</summary>
    public IReadOnlyList<GameEvent> EventData { get; init; } = [];
}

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
