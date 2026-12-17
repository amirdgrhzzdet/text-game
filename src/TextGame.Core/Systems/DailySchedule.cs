namespace TextGame.Core;

/// <summary>The four visible parts of a village day.</summary>
public enum DayPart
{
    Morning,
    Midday,
    Evening,
    Night,
}

/// <summary>
/// Owner of the daily rhythm: where each named villager is in the
/// morning, midday, evening and night. Dialogue and presence read
/// this; nobody is everywhere at once any more.
/// </summary>
public static class DailySchedule
{
    public static string LabelFa(DayPart part) => part switch
    {
        DayPart.Morning => "صبح",
        DayPart.Midday => "ظهر",
        DayPart.Evening => "عصر",
        _ => "شب",
    };

    public static DayPart? Next(DayPart part) => part switch
    {
        DayPart.Morning => DayPart.Midday,
        DayPart.Midday => DayPart.Evening,
        DayPart.Evening => DayPart.Night,
        _ => null, // night ends by sleeping into the next day
    };

    public static string LocationFor(Person person, int day, bool drought, DayPart part)
    {
        if (person.LeftVillage) return "market";
        return (person.Job, part) switch
        {
            (Job.Farmer, DayPart.Evening) => day % 2 == 0 ? "square" : "market",
            (Job.Farmer, _) => "farm",
            (Job.Baker, DayPart.Evening) => "square",
            (Job.Baker, _) => "bakery",
            (Job.Miner, DayPart.Evening) => "square",
            (Job.Miner, _) => "mine",
            (Job.Blacksmith, DayPart.Evening) => day % 2 == 0 ? "market" : "square",
            (Job.Blacksmith, _) => "smithy",
            (Job.Trader, DayPart.Evening) => "square",
            (Job.Trader, _) => "market",
            (Job.Chief, DayPart.Midday) => drought || day % 5 == 0 ? "square" : "chief-house",
            (Job.Chief, _) => "chief-house",
            // Michael courts the square morning and evening, more in crisis.
            (Job.ChiefSon, DayPart.Morning) => drought || day % 3 == 0 ? "square" : "chief-house",
            (Job.ChiefSon, DayPart.Evening) => "square",
            (Job.ChiefSon, _) => "chief-house",
            (Job.Worker, DayPart.Morning) => "farm",
            (Job.Worker, DayPart.Midday) => day % 2 == 1 ? "farm" : "market",
            (Job.Worker, DayPart.Evening) => "square",
            (Job.Worker, _) => "square",
            (Job.Repairer, DayPart.Morning) => "smithy",
            (Job.Repairer, DayPart.Midday) => "market",
            (Job.Repairer, DayPart.Evening) => "square",
            (Job.Repairer, _) => "smithy",
            (Job.Unemployed, DayPart.Morning) => "farm", // shadowing Sara
            (Job.Unemployed, DayPart.Midday) => day % 3 == 0 ? "market" : "square",
            (Job.Unemployed, DayPart.Evening) => "square",
            (Job.Unemployed, _) => "square",
            _ => "square",
        };
    }
}
