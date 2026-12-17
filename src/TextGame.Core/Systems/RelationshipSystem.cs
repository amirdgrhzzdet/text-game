namespace TextGame.Core;

/// <summary>
/// Relationships and memory between two people. A conversation is always
/// remembered, even when the other side ignores what was said; whether it
/// changes anything depends on the people involved, not on a dice roll.
/// </summary>
public static class RelationshipSystem
{
    public static double Get(Person person, string otherId)
        => person.RelationshipsMutable.TryGetValue(otherId, out double value) ? value : 0;

    /// <summary>Adjusts both sides of a relationship, clamped to -100..100.</summary>
    public static void Adjust(Person a, Person b, double delta)
    {
        double next = Math.Clamp(Get(a, b.Id) + delta, -100, 100);
        a.RelationshipsMutable[b.Id] = next;
        b.RelationshipsMutable[a.Id] = next;
    }

    public static void Remember(Person person, int day, string memory)
        => person.MemoryMutable.Add($"روز {day}: {memory}");

    /// <summary>Plain-language label for a relationship value.</summary>
    public static string Label(double value) => value switch
    {
        >= 40 => "دوست نزدیک",
        >= 15 => "خوب",
        >= 5 => "کمی آشنا",
        > -5 => "غریبه",
        > -20 => "سرد",
        _ => "بد",
    };
}
