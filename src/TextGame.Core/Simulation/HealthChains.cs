namespace TextGame.Core;

/// <summary>
/// Health and death as one causal system. Hunger, wounds and crowding
/// breed illness; illness spreads to people sharing a place, weakens
/// work, and can kill — especially the already hungry. Care is real:
/// an ally or the player spends food and money, Nader sells medicine
/// at his price, and rest helps. Death is not a flag flip: money is
/// inherited, mourners remember, a funeral gathers the village, and
/// a ruler's death shakes legitimacy and succession.
/// </summary>
public sealed partial class Simulation
{
    public double IllnessOf(Person person) => person.ProgressOf("illness");
    public bool IsSick(Person person) => IllnessOf(person) >= 1;

    public string HealthLabelFa(Person person, bool developerView = false)
    {
        if (!person.IsAlive) return "مرده";
        double illness = IllnessOf(person);
        if (developerView)
            return $"سلامت {person.Health:0}، بیماری {illness:0.0}، گرسنگی پیاپی {person.HungerStreak} روز";
        if (illness >= 6) return "سخت بیمار و بستری";
        if (illness >= 3) return "بیمار و ضعیف";
        if (illness >= 1) return "ناخوش";
        if (person.Health < 25) return "از پا افتاده";
        if (person.Health < 50) return "ضعیف";
        return "سرحال";
    }

    private void HealthDecides(bool drought, int day, List<string> events)
    {
        List<Person> alive = _people
            .Where(p => p.IsAlive && !p.LeftVillage).ToList();

        // --- onset: hunger, low health and drought water breed illness
        foreach (Person person in alive)
        {
            if (IsSick(person)) continue;
            double risk = 0.0006
                          + person.HungerStreak * 0.0015
                          + Math.Max(0, 45 - person.Health) * 0.0006
                          + (drought ? 0.002 : 0);
            // Contagion from sick people sharing today's place.
            int sickHere = alive.Count(other =>
                other.Id != person.Id
                && other.LocationId == person.LocationId
                && IsSick(other));
            risk += sickHere * 0.004;
            if (Uniform01() < risk)
            {
                person.GoalProgressMutable["illness"] =
                    1 + Uniform01() * 2;
                person.GoalProgressMutable["illness-day"] = day;
                events.Add(sickHere > 0
                    ? $"{person.Name} از بیمارهای کنارش ناخوشی گرفت"
                    : $"{person.Name} ناخوش شد و تب کرد");
            }
        }

        // --- course: food, rest and care heal; hunger and neglect kill
        foreach (Person person in alive)
        {
            double illness = IllnessOf(person);
            if (illness < 1) continue;
            bool fed = person.HungerStreak == 0;
            double care = person.ProgressOf("care-today");
            person.GoalProgressMutable["care-today"] = 0;
            double change = (fed ? -0.8 : 0.3)
                            + (person.Health < 35 ? 0.35 : -0.15)
                            - care
                            + (Uniform01() - 0.5) * 0.5;
            illness = Math.Max(0, illness + change);
            person.GoalProgressMutable["illness"] = illness;
            person.Health = Clamp(person.Health - illness * 0.3
                                  + (fed ? 0.8 : 0), 0, 100);
            person.Satisfaction = Clamp(person.Satisfaction - illness * 0.4, 0, 100);
            if (illness < 1 && illness > 0)
            {
                person.GoalProgressMutable["illness"] = 0;
                events.Add($"{person.Name} از بیماری برخاست و دوباره سر پا شد");
            }
            else if (illness >= 7 && person.Health < 30)
                events.Add($"{person.Name} سخت بیمار است و اگر درمان نشود، جانش در خطر است");
        }

        // --- allies nurse the sick with real food and money
        foreach (Person sick in alive.Where(p => IllnessOf(p) >= 3))
        {
            Person? carer = alive
                .Where(other => other.Id != sick.Id && !IsSick(other)
                                && RelationshipSystem.TrustOf(other, sick.Id) > 30
                                && other.Money > CashReserveTarget(other) + 2)
                .OrderByDescending(other =>
                    RelationshipSystem.TrustOf(other, sick.Id))
                .FirstOrDefault();
            if (carer is null) continue;
            double cost = Pay(carer, _byId["nader"], 1.2);
            if (cost < 0.6) continue;
            sick.GoalProgressMutable["care-today"] =
                sick.ProgressOf("care-today") + 0.8;
            RelationshipSystem.AdjustTrust(sick, carer.Id, 5);
            RelationshipSystem.Remember(sick, day,
                $"{carer.Name} در بیماری‌ام از من پرستاری کرد و برایم دارو گرفت.");
            events.Add($"{carer.Name} از {sick.Name} پرستاری کرد و برایش دارو گرفت");
        }

        // --- death from hunger or illness, with consequences
        foreach (Person person in alive.ToList())
        {
            bool starving = person.Health <= 0.5 && person.HungerStreak >= 10;
            bool dyingIll = person.Health <= 0.5 && IllnessOf(person) >= 7;
            if (!starving && !dyingIll) continue;
            KillPerson(person, day,
                starving ? "از گرسنگی و ضعف جان داد" : "بیماری او را از پا درآورد",
                events);
        }
    }

    /// <summary>One death path for hunger, illness and violence alike:
    /// inheritance, mourning, funeral, succession shock.</summary>
    internal void KillPerson(
        Person person, int day, string causeFa, List<string> events)
    {
        if (!person.IsAlive) return;
        person.IsAlive = false;
        person.Health = 0;
        person.GoalProgressMutable["death-day"] = day;
        RecordEvent("death", day, person.LocationId, person.Id, "",
            $"{person.Name} {causeFa}.");
        events.Add($"{person.Name} {causeFa}");

        // Inheritance: money goes to the most trusted living person,
        // or the chief when there is nobody.
        Person? heir = _people
            .Where(other => other.Id != person.Id && other.IsAlive
                            && !other.LeftVillage)
            .OrderByDescending(other =>
                RelationshipSystem.TrustOf(person, other.Id))
            .FirstOrDefault();
        if (heir is not null && person.Money > 0)
        {
            heir.Money += person.Money;
            events.Add(
                $"دارایی {person.Name} به {heir.Name} رسید: {person.Money:0.0} سکه");
            person.Money = 0;
        }

        // Mourning: those who trusted the dead grieve and remember.
        foreach (Person other in _people.Where(o =>
                     o.Id != person.Id && o.IsAlive))
        {
            double trust = RelationshipSystem.TrustOf(other, person.Id);
            if (trust <= 20) continue;
            other.Satisfaction = Clamp(
                other.Satisfaction - trust / 6.0, 0, 100);
            RelationshipSystem.Remember(other, day,
                $"{person.Name} مرد؛ هنوز باورش برایم سخت است.");
        }

        // Funeral gathers the village; a ruler's death shakes power.
        events.Add($"مردم برای خاکسپاری {person.Name} جمع شدند");
        if (person.Id is "farhad" or "michael")
        {
            Person? successor = RulingChief;
            if (successor is null)
                events.Add(
                    $"مرگ {person.Name} روستا را بی‌حاکم گذاشت؛ خلأ قدرت شروع شد");
            else if (successor.Id != person.Id)
            {
                successor.GoalProgressMutable["legitimacy"] = Math.Clamp(
                    LegitimacyOf(successor) - 10, 0, 100);
                events.Add(
                    $"مرگ {person.Name} قدرت را لرزاند؛ {successor.Name} حالا حاکم است ولی مشروعیتش ترک برداشته");
            }
        }
    }

    /// <summary>Player care: spend real money on medicine from Nader
    /// and nurse a sick person who is here.</summary>
    public (bool Ok, string Message) PlayerCareFor(string personId, int day)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        if (!_byId.TryGetValue(personId, out Person? sick)
            || !sick.IsAlive || !IsSick(sick))
            return (false, "این آدم بیمار نیست.");
        if (sick.LocationId != Player.LocationId)
            return (false, $"{sick.Name} اینجا نیست که از او پرستاری کنی.");
        if (Player.Money < 3)
            return (false, "برای دارو و غذای بیمار دست‌کم ۳ سکه لازم داری.");
        double paid = Pay(Player, _byId["nader"], 3);
        if (paid < 3) return (false, "پولت برای دارو کافی نیست.");
        sick.GoalProgressMutable["care-today"] =
            sick.ProgressOf("care-today") + 1.6;
        sick.Health = Clamp(sick.Health + 4, 0, 100);
        Player.GoalProgressMutable["quest-cared"] = 1;
        RelationshipSystem.AdjustTrust(sick, Player.Id, 10);
        RelationshipSystem.Adjust(Player, sick, 6);
        RelationshipSystem.Remember(sick, day,
            "بازیکن در بیماری‌ام دارو آورد و از من پرستاری کرد.");
        return (true,
            $"برای {sick.Name} از نادر دارو گرفتی و از او پرستاری کردی؛ حالش بهتر شد و این را فراموش نمی‌کند.");
    }

    /// <summary>Player rest: a day part of real rest heals wounds and
    /// illness, at the cost of doing nothing else that part.</summary>
    public (bool Ok, string Message) PlayerRest()
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        double illness = IllnessOf(Player);
        Player.Health = Clamp(Player.Health + 6, 0, 100);
        RestoreEnergy(EnergyRestoreRest);
        if (illness > 0)
            Player.GoalProgressMutable["illness"] =
                Math.Max(0, illness - 0.8);
        return (true, illness > 0
            ? "استراحت کردی؛ تبت خوابید و جانت کمی برگشت."
            : "استراحت کردی و خستگی از تنت رفت.");
    }
}
