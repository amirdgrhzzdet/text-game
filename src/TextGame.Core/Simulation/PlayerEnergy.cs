namespace TextGame.Core;

/// <summary>
/// What the interface may honestly show about the player's body:
/// a bar and a word for how tired they are. The exact number is a
/// developer detail, like every other fractional-feeling stat.
/// </summary>
public sealed record EnergyView(
    double Value,
    double Max,
    string LabelFa,
    string HintFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- player energy
    // The stranger has a body, not just a purse: walking the roads,
    // a day's work and the heavy mini-games all spend the same
    // strength, and food, rest and the turning of the day give it
    // back. Talking and looking cost nothing. The value lives in
    // the player's saved progress, so old saves (which have no
    // energy key) simply wake up rested instead of broken.
    //
    // Balance: a full day is 100. A normal day — market, bakery
    // queue, one heavy job, evening council — fits with the small
    // recovery each day-part brings; doing every heavy thing in
    // the village does not, and the player must eat, rest or let
    // time pass. Advancing time and sleeping are never refused,
    // so exhaustion can slow the player but never soft-lock them.

    public const double PlayerEnergyMax = 100;

    // One place for the prices of effort, so the session gates and
    // the checks read the same numbers the design chose.
    public const double EnergyCostTravel = 6;
    public const double EnergyCostForestRoad = 10;
    public const double EnergyCostWork = 30;
    public const double EnergyCostChop = 18;
    public const double EnergyCostSeekAnimal = 12;
    public const double EnergyCostFightRound = 10;
    public const double EnergyCostFlee = 8;
    public const double EnergyCostHaggle = 4;
    public const double EnergyCostBakeryQueue = 8;
    public const double EnergyCostForge = 18;
    public const double EnergyCostMineDig = 20;
    public const double EnergyCostForestPath = 15;
    public const double EnergyCostForestAct = 6;
    public const double EnergyCostCouncil = 6;
    public const double EnergyCostEavesdrop = 4;
    public const double EnergyCostBattle = 20;
    public const double EnergyCostBattleRound = 12;

    public const double EnergyRestoreDayPart = 15;
    public const double EnergyRestoreRest = 35;
    public const double EnergyRestoreBread = 25;
    public const double EnergyRestorePorridge = 20;
    public const double EnergyRestoreMeat = 35;

    /// <summary>Current strength, 0..100. A save from before energy
    /// existed has no key and loads rested.</summary>
    public double PlayerEnergy =>
        Player is null ? PlayerEnergyMax
        : Player.GoalProgressMutable.TryGetValue("energy", out double value)
            ? Clamp(value, 0, PlayerEnergyMax)
            : PlayerEnergyMax;

    public EnergyView EnergyViewOf()
    {
        double energy = PlayerEnergy;
        string label = energy switch
        {
            >= 75 => "سرحالی",
            >= 50 => "هنوز جان داری",
            >= 30 => "خسته شده‌ای",
            >= 12 => "نفس‌نفس می‌زنی",
            _ => "از پا افتاده‌ای",
        };
        string hint = energy >= 30
            ? "راه رفتن و کار سنگین جانت را می‌گیرد؛ غذا و استراحت برش می‌گرداند."
            : "جان کمی مانده است؛ چیزی بخور، استراحت کن یا وقت روز را جلو ببر.";
        return new EnergyView(energy, PlayerEnergyMax, label, hint);
    }

    /// <summary>Spends strength for one effort, or refuses in
    /// Persian with the way forward. Nothing is spent on refusal.</summary>
    public bool TrySpendEnergy(double cost, string actionFa,
        out string refusalFa)
    {
        refusalFa = "";
        if (Player is null || cost <= 0) return true;
        if (PlayerEnergy < cost)
        {
            refusalFa =
                $"جانت برای {actionFa} نمی‌رسد؛ از خستگی پاهایت می‌لرزد. " +
                "چیزی بخور، استراحت کن یا وقت روز را جلو ببر تا نفسی تازه کنی.";
            return false;
        }
        Player.GoalProgressMutable["energy"] =
            Clamp(PlayerEnergy - cost, 0, PlayerEnergyMax);
        return true;
    }

    /// <summary>Spends whatever strength is left without refusing:
    /// fleeing a beast or walking home must never soft-lock.</summary>
    public void SpendEnergyUpTo(double cost)
    {
        if (Player is null || cost <= 0) return;
        Player.GoalProgressMutable["energy"] =
            Clamp(PlayerEnergy - cost, 0, PlayerEnergyMax);
    }

    public void RestoreEnergy(double amount)
    {
        if (Player is null || amount <= 0) return;
        Player.GoalProgressMutable["energy"] =
            Clamp(PlayerEnergy + amount, 0, PlayerEnergyMax);
    }

    /// <summary>Sets the morning strength after sleep: a fed night
    /// restores fully, a hungry one only partly.</summary>
    public void WakeEnergy(bool fed)
    {
        if (Player is null) return;
        Player.GoalProgressMutable["energy"] =
            fed ? PlayerEnergyMax : 65;
    }

    /// <summary>
    /// The player eats one portion from their own stock during the
    /// day — meat first, then bread, then porridge — and strength
    /// comes back. The food really leaves the inventory and enters
    /// the same consumption ledger as the night meal.
    /// </summary>
    public (bool Ok, string Message) PlayerEatForEnergy()
    {
        if (Player is null)
            return (false, "بازیکنی در این شبیه‌سازی نیست.");
        if (PlayerEnergy >= PlayerEnergyMax - 1)
            return (false,
                "سیر و سرحالی؛ خوردن حالا فقط نانت را هدر می‌دهد. وقتی خسته شدی بخور.");
        if (PlayerEatMeat())
        {
            RestoreEnergy(EnergyRestoreMeat);
            Player.Health = Clamp(Player.Health + 1, 0, 100);
            return (true,
                $"گوشت شکار خوردی و جانت برگشت. حالا {EnergyViewOf().LabelFa}.");
        }
        if (PlayerEatBread())
        {
            RestoreEnergy(EnergyRestoreBread);
            Player.Health = Clamp(Player.Health + 0.5, 0, 100);
            return (true,
                $"یک نان خوردی و نفسی تازه کردی. حالا {EnergyViewOf().LabelFa}.");
        }
        if (PlayerEatPorridge())
        {
            RestoreEnergy(EnergyRestorePorridge);
            Player.Health = Clamp(Player.Health + 0.5, 0, 100);
            return (true,
                $"کاسه‌ای آش گندم خوردی و جانت برگشت. حالا {EnergyViewOf().LabelFa}.");
        }
        return (false,
            "غذایی در کیسه‌ات نیست؛ از نانوایی نان یا از بازار آش بخر، یا استراحت کن.");
    }
}
