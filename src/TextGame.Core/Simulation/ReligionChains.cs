namespace TextGame.Core;

/// <summary>
/// The new religion as a living system, not a flag: belief spreads
/// person to person through preaching, hunger, trust in Arman and
/// crisis; believers pay a tithe into a real fund; the fund feeds
/// the hungry and slowly raises a prayer house; the ruler tolerates,
/// adopts or suppresses it; exposure of Nader's money can split the
/// faithful. Arman's strict faith helps the poor and pressures the
/// village at the same time.
/// </summary>
public sealed partial class Simulation
{
    public bool PlayerIsGirl =>
        Player is not null && Player.ProgressOf("gender") >= 1;

    public string PlayerGenderFa => PlayerIsGirl ? "دختر" : "پسر";

    public string AppearanceFa => Player is not null
        && Player.ProgressOf("strict-appearance") >= 1
        ? "ظاهر سخت‌گیرانه و پوشیده" : "ظاهر آزاد خودت";

    /// <summary>Arman's radical Christian branch judges appearance and
    /// roaming, above all for women; the player chooses how to answer.</summary>
    public (bool Ok, string Message) PlayerAppearance(bool strict, int day)
    {
        if (Player is null) return (false, "بازیکنی نیست.");
        Player.GoalProgressMutable["strict-appearance"] = strict ? 1 : 0;
        Person arman = _byId["arman"];
        if (strict)
        {
            AdjustRelationship("arman", "player", 6);
            Player.GoalProgressMutable["belief"] =
                Math.Clamp(BeliefOf(Player) + 8, 0, 100);
            return (true, PlayerIsGirl
                ? "پوشش و رفتار سخت‌گیرانه آرمان را پذیرفتی؛ او با رضایت نگاهت کرد و گفت راه درست همین است، ولی سارا آرام پرسید این انتخاب خودت بود یا فشار او."
                : "ظاهر و رفتار سخت‌گیرانه آرمان را پذیرفتی؛ پیروانش تو را از خودشان دانستند.");
        }
        AdjustRelationship("arman", "player", -5);
        AdjustRelationship("sara", "player", 4);
        return (true, PlayerIsGirl
            ? "ظاهر آزاد خودت را نگه داشتی؛ آرمان با چشم‌غره از کنارت گذشت و پیروانش پچ‌پچ کردند، ولی سارا و مینا کنارت ایستادند."
            : "ظاهر آزاد خودت را نگه داشتی؛ آرمان آن را بی‌قیدی دانست و سارا گفت آدم باید خودش باشد.");
    }

    public double BeliefOf(Person person) =>
        person.Id == "arman" ? 100 : person.ProgressOf("belief");

    public int BelieverCount() =>
        _people.Count(p => p.IsAlive && BeliefOf(p) >= 50);

    public double TempleProgress() =>
        _byId["arman"].ProgressOf("temple-progress");

    public string ReligionStatusFa()
    {
        Person arman = _byId["arman"];
        double followers = arman.ProgressOf("faith-followers");
        if (followers < 1 && BelieverCount() <= 1)
            return "دین تازه هنوز در روستا ریشه نگرفته؛ آرمان به ایمان خودش زندگی می‌کند.";
        string temple = TempleProgress() >= 100
            ? "خانه نماز «بندگان خدا» ساخته شده است."
            : TempleProgress() > 0
                ? $"خانه نماز در حال ساخته شدن است ({TempleProgress():0}٪)."
                : "هنوز خانه نمازی نیست؛ موعظه در میدان است.";
        string stance = arman.ProgressOf("ruler-stance") switch
        {
            1 => "حاکم دین تازه را پذیرفته است.",
            2 => "حاکم دین تازه را سرکوب می‌کند.",
            _ => "حاکم فعلاً تحملش می‌کند.",
        };
        return $"شاخه تندرو مسیحی آرمان، «بندگان خدا»، {(int)Math.Floor(followers)} پیرو دارند و {BelieverCount()} نفر از آدم‌های اسم‌دار روستا به آن گرویده‌اند. " +
               $"صندوق خیریه {arman.ProgressOf("faith-fund"):0} سکه دارد. {temple} {stance}";
    }

    private void ReligionDecides(bool drought, int day, List<string> events)
    {
        Person arman = _byId["arman"];
        if (!IsActive(arman) || day % 7 != 3) return;
        double followers = arman.ProgressOf("faith-followers");
        bool preaching = followers >= 1
                         || arman.ProgressOf("arman-stage") >= 1;

        // Conversion: faith, hunger, trust in Arman and crisis pull
        // people in; pride and comfort push them away.
        if (preaching)
        {
            foreach (Person person in _people.Where(p =>
                         p.IsAlive && p.Id != "arman" && p.Id != "player"))
            {
                double pull = person.Temperament.Faith * 0.25
                              + person.HungerDays * 2.2
                              + Math.Max(0, RelationshipSystem.TrustOf(person, "arman")) * 0.25
                              + (drought ? 9 : 0)
                              - person.Temperament.Pride * 0.18
                              - (person.Money > 60 ? 8 : 0);
                double belief = BeliefOf(person);
                double delta = pull > 26 ? 7 + Uniform01() * 6
                    : pull > 16 ? 2.5
                    : -2;
                double next = Math.Clamp(belief + delta, 0, 100);
                person.GoalProgressMutable["belief"] = next;
                if (belief < 50 && next >= 50)
                {
                    RelationshipSystem.Remember(person, day,
                        "به «بندگان خدا»ی آرمان گرویدم.");
                    events.Add($"{person.Name} به «بندگان خدا» گروید؛ موعظه آرمان در او اثر کرد");
                }
            }
        }

        // Tithe into a real fund, then charity and building.
        double fund = arman.ProgressOf("faith-fund");
        foreach (Person believer in _people.Where(p =>
                     p.IsAlive && BeliefOf(p) >= 50 && p.Id != "arman"))
        {
            double tithe = Pay(believer, arman,
                Math.Min(1.2, believer.Money * 0.04));
            fund += tithe;
        }
        arman.GoalProgressMutable["faith-fund"] = fund;

        Person? hungry = _people
            .Where(p => p.IsAlive && p.HungerDays >= 2)
            .OrderByDescending(p => p.HungerDays)
            .FirstOrDefault();
        if (hungry is not null && fund >= 3
            && arman.Inventory[Good.Bread] >= 1)
        {
            arman.InventoryMutable[Good.Bread] -= 1;
            hungry.InventoryMutable[Good.Bread] += 1;
            arman.GoalProgressMutable["faith-fund"] = fund - 1;
            hungry.Satisfaction = Clamp(hungry.Satisfaction + 5, 0, 100);
            AdjustRelationship(hungry.Id, "arman", 5);
            events.Add(
                $"«بندگان خدا» از صندوق خیریه به {hungry.Name} نان رساندند؛ ایمان در روستا با شکم سیر پخش می‌شود");
        }

        if (fund >= 8 && TempleProgress() < 100)
        {
            double spend = Math.Min(8, fund);
            arman.GoalProgressMutable["faith-fund"] = fund - spend;
            double progress = Math.Min(100, TempleProgress() + spend * 1.6);
            arman.GoalProgressMutable["temple-progress"] = progress;
            Pay(arman, _byId["davud"], spend * 0.6);
            if (progress >= 100)
                events.Add(
                    "خانه نماز «بندگان خدا» ساخته شد؛ زنگش از میدان شنیده می‌شود و روستا دیگر مثل قبل نیست");
            else if (progress > 40 && arman.ProgressOf("temple-announced") < 1)
            {
                arman.GoalProgressMutable["temple-announced"] = 1;
                events.Add(
                    "دیوارهای خانه نماز «بندگان خدا» بالا رفت؛ بعضی خوشحال‌اند و بعضی نگران قدرت تازه آرمان");
            }
        }

        // The ruler answers a growing faith.
        Person? ruler = RulingChief;
        if (ruler is not null && followers >= 8 && ruler.Id != "arman")
        {
            double stanceScore = ruler.Temperament.Faith * 0.5
                                 + LegitimacyOf(ruler) * 0.3
                                 - followers * 1.4
                                 + (ruler.Id == "michael"
                                     ? ruler.Temperament.Pride * 0.3 : 0);
            int stance = stanceScore > 55 ? 1 : stanceScore < 18 ? 2 : 0;
            if (stance != (int)arman.ProgressOf("ruler-stance"))
            {
                arman.GoalProgressMutable["ruler-stance"] = stance;
                events.Add(stance switch
                {
                    1 => $"{ruler.Name} دین تازه را پذیرفت و در موعظه آرمان نشست؛ مشروعیتش میان پیروان بالا رفت",
                    2 => $"{ruler.Name} موعظه «بندگان خدا» را ممنوع کرد؛ پیروان در خانه‌ها جمع می‌شوند و کینه می‌ماند",
                    _ => $"{ruler.Name} فعلاً دین تازه را تحمل می‌کند، ولی چشمش به آرمان است",
                });
                if (stance == 1)
                    ruler.GoalProgressMutable["legitimacy"] = Math.Clamp(
                        LegitimacyOf(ruler) + 6, 0, 100);
                if (stance == 2)
                {
                    RelationshipSystem.RecordBetrayal(arman, ruler, 1.5, day,
                        "موعظه ما را ممنوع کرد.");
                    arman.GoalProgressMutable["faith-followers"] =
                        Math.Max(2, followers - 2);
                }
            }
        }

        // Schism: if the faithful learn Nader paid, some leave.
        if (arman.ProgressOf("schism-done") < 1
            && _people.Count(p => EventSystem.Knows(p, "nader-arman-funding")) >= 3
            && followers >= 6)
        {
            arman.GoalProgressMutable["schism-done"] = 1;
            arman.GoalProgressMutable["faith-followers"] =
                Math.Max(2, followers * 0.6);
            events.Add(
                "خبر پول نادر میان پیروان پیچید؛ «بندگان خدا» دو دسته شدند و بعضی گفتند ایمان را به تاجر فروختند");
        }

        // Strictness pressure: appearance and roaming are judged,
        // women first. Sara and Mina push back in their own ways.
        if (followers >= 4)
        {
            foreach (string womanId in new[] { "sara", "mina" })
            {
                Person woman = _byId[womanId];
                if (!woman.IsAlive || BeliefOf(woman) >= 50) continue;
                woman.Satisfaction = Clamp(woman.Satisfaction - 1.5, 0, 100);
                if (day % 28 == 3)
                    events.Add(womanId == "sara"
                        ? "سارا در میدان جواب موعظه آرمان را داد: «خدا را با چشم‌غره به زن‌ها نمی‌شود شناخت»؛ چند نفر خندیدند و پیروان آرمان خشمگین شدند"
                        : "مینا از فشار پیروان آرمان خسته شد و گفت کار و زندگی‌اش را خودش انتخاب می‌کند");
            }
            if (Player is not null && PlayerIsGirl
                && Player.ProgressOf("strict-appearance") < 1
                && day % 14 == 3)
            {
                AdjustRelationship("arman", "player", -2);
                events.Add(
                    "پیروان آرمان در راه بازار جلوی تو را گرفتند و از پوشش و گشتنت در روستا گفتند؛ آرمان گفت زن مؤمن جای خودش را می‌شناسد. انتخاب با توست که بپذیری یا بایستی");
            }
        }

        // Festival when the prayer house stands.
        if (TempleProgress() >= 100 && day % 28 == 3)
        {
            foreach (Person believer in _people.Where(p =>
                         p.IsAlive && BeliefOf(p) >= 50))
                believer.Satisfaction = Clamp(believer.Satisfaction + 4, 0, 100);
            events.Add(
                "جشن «بندگان خدا» در خانه نماز برگزار شد؛ نان و آش میان مردم پخش شد و میدان تا شب روشن ماند");
        }
    }

    /// <summary>Player stance toward the new faith.</summary>
    public (bool Ok, string Message) PlayerReligion(string action, int day)
    {
        if (Player is null) return (false, "بازیکنی نیست.");
        Person arman = _byId["arman"];
        switch (action)
        {
            case "donate":
            {
                if (Player.Money < 5) return (false, "پنج سکه لازم داری.");
                double paid = Pay(Player, arman, 5);
                arman.GoalProgressMutable["faith-fund"] =
                    arman.ProgressOf("faith-fund") + paid;
                AdjustRelationship("arman", "player", 5);
                Player.GoalProgressMutable["belief"] =
                    Math.Clamp(BeliefOf(Player) + 12, 0, 100);
                return (true,
                    "پنج سکه به صندوق «بندگان خدا» دادی؛ آرمان گفت خدا این را می‌بیند و مردم هم دیدند.");
            }
            case "attend":
            {
                Player.GoalProgressMutable["belief"] =
                    Math.Clamp(BeliefOf(Player) + 18, 0, 100);
                AdjustRelationship("arman", "player", 4);
                return (true,
                    "در موعظه آرمان نشستی؛ از گناه طمع و نان گرسنه گفت و حرفش، خواسته یا ناخواسته، در ذهنت ماند.");
            }
            case "oppose":
            {
                Player.GoalProgressMutable["belief"] =
                    Math.Clamp(BeliefOf(Player) - 20, 0, 100);
                RelationshipSystem.RecordBetrayal(arman, Player, 1.0, day,
                    "در میدان علیه موعظه‌ام حرف زد.");
                return (true,
                    "در میدان علیه «بندگان خدا» حرف زدی؛ بعضی سر تکان دادند و پیروان آرمان نامت را یادشان ماند.");
            }
            default:
                return (false, "چنین کاری نیست.");
        }
    }
}
