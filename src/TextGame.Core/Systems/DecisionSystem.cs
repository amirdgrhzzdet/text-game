namespace TextGame.Core;

/// <summary>
/// Simple, readable utility scoring for NPC decisions. A character is
/// not a row of flags: each possible action is scored from who they
/// are (traits and temperament), what presses on them today (hunger,
/// prices, empty pockets) and who it involves (relationship). The
/// action happens only when its score beats doing nothing, so the
/// same situation produces different behaviour in different people —
/// and a dark act needs real pressure plus the character to match,
/// never a bare flag flip.
/// </summary>
public static class DecisionSystem
{
    /// <summary>
    /// Scores one possible action for one person. Weights say how much
    /// each part of the person pulls toward the action; pressure is
    /// today's need (roughly 0 = comfortable, 1+ = desperate);
    /// relationship is -100..100 toward the other person involved.
    /// </summary>
    public static double Utility(
        Person person,
        double greed = 0,
        double caution = 0,
        double ambition = 0,
        double social = 0,
        double risk = 0,
        double pride = 0,
        double faith = 0,
        double idealism = 0,
        double strictness = 0,
        double corruptibility = 0,
        double loyalty = 0,
        double pressure = 0,
        double relationship = 0)
    {
        Traits t = person.Traits;
        Temperament m = person.Temperament;
        return (greed * t.Greed
                + caution * t.Caution
                + ambition * t.Ambition
                + social * t.Social
                + risk * t.Risk
                + pride * m.Pride
                + faith * m.Faith
                + idealism * m.Idealism
                + strictness * m.Strictness
                + corruptibility * m.Corruptibility
                + loyalty * m.Loyalty) / 100.0
               + pressure
               + relationship / 100.0;
    }

    /// <summary>How desperate a person is today: hunger, health, money.</summary>
    public static double NeedPressure(Person person)
    {
        double pressure = person.HungerStreak * 0.35
                          + Math.Max(0, 60 - person.Health) / 60.0
                          + Math.Max(0, 45 - person.Satisfaction) / 90.0;
        if (person.Money < 5) pressure += 0.35;
        else if (person.Money < 15) pressure += 0.15;
        // A family to feed multiplies every shortage.
        pressure *= 1 + (person.HouseholdMouths - 1) * 0.25;
        return pressure;
    }
}
