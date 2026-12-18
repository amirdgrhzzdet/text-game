namespace TextGame.Core;

/// <summary>
/// One kind of forest animal. Prey flees or is hunted for meat and
/// pelt; predators fight back and can wound or down the player.
/// Population is living state in the simulation, so over-hunting
/// empties the forest and it recovers slowly.
/// </summary>
public sealed record AnimalKind(
    string Id, string NameFa, bool IsPredator,
    double Health, double Attack, double FleeChance,
    double MeatYield, double PeltYield, double StartPopulation);

public static class Animals
{
    public static readonly IReadOnlyList<AnimalKind> Catalog =
    [
        new("rabbit", "خرگوش", false, 6, 0, 0.55, 1.0, 0.5, 60),
        new("deer", "آهو", false, 16, 0, 0.45, 3.0, 1.0, 35),
        new("boar", "گراز وحشی", true, 26, 5, 0.25, 3.5, 1.0, 18),
        new("wolf", "گرگ", true, 22, 7, 0.20, 2.0, 1.5, 14),
        new("bear", "خرس آذرکوه", true, 55, 12, 0.10, 6.0, 2.5, 5),
    ];

    public static AnimalKind? ById(string id) =>
        Catalog.FirstOrDefault(a => a.Id == id);
}
