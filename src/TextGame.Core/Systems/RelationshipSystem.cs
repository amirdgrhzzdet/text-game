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

    /// <summary>Adjusts only a's feeling toward b, clamped to
    /// -100..100. Relationships are asymmetric: Amirhossein's 35
    /// toward Sara and her 12 toward him are different facts, and
    /// moving one must never overwrite the other. A missing entry
    /// starts from the neutral default 0 (see Get).</summary>
    public static void Adjust(Person a, Person b, double delta)
        => a.RelationshipsMutable[b.Id] =
            Math.Clamp(Get(a, b.Id) + delta, -100, 100);

    /// <summary>How much <paramref name="person"/> trusts the other.
    /// Without a recorded betrayal or earned trust, it follows the
    /// relationship and the person's own loyalty.</summary>
    public static double TrustOf(Person person, string otherId)
        => person.TrustMutable.TryGetValue(otherId, out double value)
            ? value
            : Math.Clamp(Get(person, otherId) * 0.8
                         + (person.Temperament.Loyalty - 50) * 0.3, -100, 100);

    public static void AdjustTrust(Person person, string otherId, double delta)
        => person.TrustMutable[otherId] =
            Math.Clamp(TrustOf(person, otherId) + delta, -100, 100);

    public static double GrudgeOf(Person person, string otherId)
        => person.GrudgesMutable.TryGetValue(otherId, out double value) ? value : 0;

    /// <summary>
    /// A betrayal is not a relationship delta: trust collapses on the
    /// victim's side only, a grudge is born, and both remember it in
    /// their own words. Severity is roughly 1 (a sold secret) to
    /// 3 (theft from a friend, informing on a buyer).
    /// </summary>
    public static void RecordBetrayal(
        Person victim, Person betrayer, double severity, int day, string whatFa)
    {
        Adjust(victim, betrayer, -12 * severity);
        AdjustTrust(victim, betrayer.Id, -35 * severity);
        victim.GrudgesMutable[betrayer.Id] = Math.Clamp(
            GrudgeOf(victim, betrayer.Id) + 22 * severity, 0, 100);
        Remember(victim, day, $"{betrayer.Name} به من خیانت کرد: {whatFa}");
        Remember(betrayer, day, $"به {victim.Name} خیانت کردم: {whatFa}");
    }

    /// <summary>Apology and compensation: grudge drains, trust returns
    /// only part of the way — forgiveness is not forgetting.</summary>
    public static void Reconcile(Person victim, Person other, double amount, int day)
    {
        victim.GrudgesMutable[other.Id] = Math.Max(0,
            GrudgeOf(victim, other.Id) - amount);
        AdjustTrust(victim, other.Id, amount * 0.4);
        Adjust(victim, other, amount * 0.25);
        Remember(victim, day, $"{other.Name} برای جبران آمد؛ کینه‌ام کمتر شد، ولی فراموش نکردم.");
    }

    public static void Remember(Person person, int day, string memory)
        => person.MemoryMutable.Add($"روز {day}: {memory}");

    /// <summary>Plain-language label for a relationship value.</summary>
    public static string Label(double value) => value switch
    {
        >= 40 => "دوست نزدیک",
        >= 15 => "خوب",
        >= 5 => "کمی آشنا",
        >= 2 => "تازه آشنا",
        > -5 => "غریبه",
        > -20 => "سرد",
        _ => "بد",
    };
}
