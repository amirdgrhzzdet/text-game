namespace TextGame.Core;

/// <summary>
/// Governance between crises: the ruler sets a real tax rate, collects
/// it from real pockets, and holds a legitimacy that rises and falls
/// with hunger, satisfaction, tax fairness and exposed corruption.
/// Named villagers take council stances from trust, relationship and
/// grudges. Low legitimacy becomes a square protest the ruler must
/// answer with concession or repression. The player can petition,
/// publicly support, or demand an audit of Nader when they know enough.
/// </summary>
public sealed partial class Simulation
{
    public double TaxRateOf(Person chief) =>
        chief.ProgressOf("tax-rate") > 0 ? chief.ProgressOf("tax-rate") : 1.0;

    public double LegitimacyOf(Person chief) =>
        chief.ProgressOf("legitimacy") > 0
            ? chief.ProgressOf("legitimacy")
            : chief.Id == "farhad" ? 65 : 35;

    public string GovernanceStatusFa(bool developerView = false)
    {
        Person? chief = RulingChief;
        if (chief is null)
            return "روستا حاکم ندارد؛ خلأ قدرت است و مالیات و مزدی در کار نیست.";
        double legitimacy = LegitimacyOf(chief);
        double tax = TaxRateOf(chief);
        if (developerView)
            return $"حاکم: {chief.Name} | مشروعیت {legitimacy:0} از ۱۰۰ | ضریب مالیات {tax:0.00} | خزانه {chief.Money:0.0} سکه.";
        string legitimacyFa = legitimacy switch
        {
            >= 65 => "مردم هنوز او را حاکم خودشان می‌دانند",
            >= 45 => "مشروعیتش ترک برداشته ولی هنوز سرپاست",
            >= 30 => "بیشتر مردم دیگر او را قبول ندارند",
            _ => "مشروعیتش تقریباً تمام شده و روستا منتظر جرقه است",
        };
        string taxFa = tax switch
        {
            < 0.8 => "مالیات سبک است",
            <= 1.15 => "مالیات معمولی است",
            <= 1.5 => "مالیات سنگین شده",
            _ => "مالیات کمر مردم را خم کرده",
        };
        return $"{chief.Name} حاکم روستاست؛ {legitimacyFa} و {taxFa}.";
    }

    private void GovernanceDecides(bool drought, int day, List<string> events)
    {
        if (day % 7 != 3) return;
        Person? chief = RulingChief;
        if (chief is null) return;

        // --- tax policy from the ruler's own character
        double hungerPressure = Math.Max(0, 60 - MeanVillageSatisfaction) / 60.0;
        double desiredTax = chief.Id == "michael"
            ? 1.35 + chief.Traits.Greed / 250.0 - hungerPressure * 0.2
            : 1.0 - (drought ? 0.25 : 0) - hungerPressure * 0.3
              + Math.Max(0, 20 - chief.Money) / 120.0;
        double oldTax = TaxRateOf(chief);
        double newTax = Math.Clamp(oldTax + Math.Clamp(desiredTax - oldTax, -0.15, 0.15),
            0.5, 1.9);
        chief.GoalProgressMutable["tax-rate"] = newTax;
        if (Math.Abs(newTax - oldTax) >= 0.1)
            events.Add(newTax > oldTax
                ? $"{chief.Name} مالیات روستا را سنگین‌تر کرد؛ مردم در بازار غر زدند"
                : $"{chief.Name} مالیات روستا را سبک‌تر کرد تا مردم نفس بکشند");

        // --- legitimacy drift
        double legitimacy = LegitimacyOf(chief);
        double drift = (MeanVillageSatisfaction - 58) / 18.0
                       - Math.Max(0, newTax - 1.1) * 2.2
                       + Math.Max(0, 0.9 - newTax) * 1.2
                       - (drought ? 0.5 : 0);
        if (EventSystem.Knows(chief, "nader-corruption", 0.6)
            && chief.Id == "farhad")
            drift += 0.4; // seen to fight corruption
        legitimacy = Math.Clamp(legitimacy + drift, 0, 100);
        chief.GoalProgressMutable["legitimacy"] = legitimacy;

        // Soldier loyalty follows legitimacy of their patron.
        PopulationGroup farhadSoldiers = Population.Group("farhad-soldiers");
        PopulationGroup michaelSoldiers = Population.Group("michael-soldiers");
        if (chief.Id == "farhad")
            farhadSoldiers.LoyaltyFarhad = Clamp(
                farhadSoldiers.LoyaltyFarhad + (legitimacy - 55) / 25.0, 0, 100);
        else
            michaelSoldiers.LoyaltyMichael = Clamp(
                michaelSoldiers.LoyaltyMichael + (legitimacy - 45) / 25.0, 0, 100);

        CouncilStances(chief, day, events);
        ProtestIfNeeded(chief, legitimacy, day, events);
    }

    /// <summary>Named villagers declare support or opposition from
    /// trust, relationship and grudges — a council, not a dice roll.</summary>
    private void CouncilStances(Person chief, int day, List<string> events)
    {
        int supporters = 0, opponents = 0;
        foreach (Person person in _people)
        {
            if (person.Id == chief.Id || !person.IsAlive
                || person.LeftVillage || person.IsImprisoned)
                continue;
            double stance = RelationshipSystem.TrustOf(person, chief.Id)
                            + RelationshipSystem.Get(person, chief.Id) * 0.6
                            - RelationshipSystem.GrudgeOf(person, chief.Id)
                            + (MeanVillageSatisfaction - 55) * 0.4;
            person.GoalProgressMutable["council-stance"] =
                stance > 15 ? 1 : stance < -15 ? -1 : 0;
            if (stance > 15) supporters++;
            else if (stance < -15) opponents++;
        }
        chief.GoalProgressMutable["council-support"] = supporters;
        chief.GoalProgressMutable["council-opposition"] = opponents;
        if (day % 28 == 3)
            events.Add(
                $"شورای روستا پیش {chief.Name} جمع شد: {supporters} نفر از آدم‌های مهم طرف او بودند و {opponents} نفر مخالفش حرف زدند");
    }

    private void ProtestIfNeeded(
        Person chief, double legitimacy, int day, List<string> events)
    {
        if (legitimacy >= 32 || MeanVillageSatisfaction >= 48) return;
        if (day - chief.ProgressOf("last-protest-day") < 14) return;
        chief.GoalProgressMutable["last-protest-day"] = day;
        RecordEvent("village-protest", day, "square", "laborers", chief.Id,
            $"مردم در میدان علیه {chief.Name} جمع شدند؛ نان و مالیات حرف اصلی بود.");
        double concessionScore = DecisionSystem.Utility(chief,
            idealism: 0.5, faith: 0.3, pride: -0.6, strictness: -0.3,
            pressure: (45 - legitimacy) / 40.0);
        if (concessionScore > 0.55)
        {
            chief.GoalProgressMutable["tax-rate"] =
                Math.Max(0.5, TaxRateOf(chief) - 0.25);
            double relief = Pay(chief, _byId["yusuf"],
                Math.Min(6, Math.Max(0, chief.Money - 5)));
            chief.GoalProgressMutable["legitimacy"] =
                Math.Clamp(legitimacy + 7, 0, 100);
            events.Add(
                $"اعتراض میدان {chief.Name} را عقب راند: مالیات سبک شد و {relief:0.0} سکه برای نان مردم کنار گذاشت");
        }
        else
        {
            foreach (PopulationGroup group in Population.Groups)
                group.Satisfaction = Clamp(group.Satisfaction - 4, 0, 100);
            chief.GoalProgressMutable["legitimacy"] =
                Math.Clamp(legitimacy - 6, 0, 100);
            if (chief.Id == "michael")
                Michael.GoalProgressMutable["supporters"] =
                    Math.Max(0, Michael.ProgressOf("supporters") - 0.5);
            events.Add(
                $"سربازهای {chief.Name} اعتراض میدان را با زور خواباندند؛ میدان خالی شد، ولی کینه ماند");
        }
    }

    /// <summary>Governance choices the player can take outside a power
    /// crisis: petition, public support, or an audit demand.</summary>
    public IReadOnlyList<PoliticsChoice> GovernanceChoices(bool developerView = false)
    {
        Person? chief = RulingChief;
        if (chief is null)
            return
            [
                new("petition-tax", "از حاکم بخواه مالیات را سبک کند", false,
                    "روستا حاکم ندارد؛ خلأ قدرت است."),
                new("public-support", "در میدان علناً از حاکم حمایت کن", false,
                    "روستا حاکم ندارد؛ خلأ قدرت است."),
                new("demand-audit", "خواستار حسابرسی از نادر و انحصارش شو", false,
                    "روستا حاکم ندارد؛ خلأ قدرت است."),
            ];
        bool knowsCorruption = Player is not null
            && (EventSystem.Knows(Player, "nader-corruption", 0.3)
                || EventSystem.Knows(Player, "nader-rent-seeking", 0.3));
        return
        [
            new("petition-tax", $"از {chief.Name} بخواه مالیات را سبک کند", true),
            new("public-support", $"در میدان علناً از {chief.Name} حمایت کن", true),
            new("demand-audit", "خواستار حسابرسی از نادر و انحصارش شو",
                developerView || knowsCorruption,
                "هنوز از فساد یا رانت نادر خبر روشنی نداری."),
        ];
    }

    public (bool Ok, string Message) TryGovernanceChoice(
        string choiceId, int day, bool developerView = false)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        if (Player.ProgressOf("governance-day") == day)
            return (false, "امروز یک کار سیاسی کرده‌ای؛ فردا دوباره می‌توانی.");
        PoliticsChoice? choice = GovernanceChoices(developerView)
            .FirstOrDefault(c => c.Id == choiceId);
        if (choice is null) return (false, "چنین انتخابی نیست.");
        if (!choice.Enabled) return (false, choice.DisabledReason);
        Person? chief = RulingChief;
        if (chief is null) return (false, "روستا حاکم ندارد؛ خلأ قدرت است.");
        Player.GoalProgressMutable["governance-day"] = day;
        string message;
        switch (choiceId)
        {
            case "petition-tax":
            {
                double score = DecisionSystem.Utility(chief,
                    idealism: 0.4, pride: -0.3, greed: -0.4,
                    relationship: RelationshipSystem.Get(chief, Player.Id),
                    pressure: Math.Max(0, 50 - LegitimacyOf(chief)) / 50.0);
                if (score > 0.5)
                {
                    chief.GoalProgressMutable["tax-rate"] =
                        Math.Max(0.5, TaxRateOf(chief) - 0.15);
                    chief.GoalProgressMutable["legitimacy"] =
                        Math.Clamp(LegitimacyOf(chief) + 3, 0, 100);
                    RelationshipSystem.Adjust(Player, chief, 3);
                    message = $"{chief.Name} دادخواستت را پذیرفت و مالیات را سبک‌تر کرد؛ مردم فهمیدند حرفت به جایی می‌رسد.";
                }
                else
                {
                    RelationshipSystem.Adjust(Player, chief, -2);
                    message = $"{chief.Name} دادخواست مالیات را رد کرد: «خزانه خالی است؛ روستا با حرف نمی‌چرخد.»";
                }
                break;
            }
            case "public-support":
                chief.GoalProgressMutable["legitimacy"] =
                    Math.Clamp(LegitimacyOf(chief) + 4, 0, 100);
                RelationshipSystem.Adjust(Player, chief, 4);
                RelationshipSystem.AdjustTrust(chief, Player.Id, 6);
                message = $"در میدان علناً از {chief.Name} حمایت کردی؛ مشروعیتش کمی بالا رفت و مخالفانش اسمت را یادداشت کردند.";
                break;
            default: // demand-audit
            {
                Person nader = _byId["nader"];
                EventSystem.Teach(chief, "nader-corruption",
                    KnowledgeSource.Told, 0.7, day,
                    "بازیکن خواستار حسابرسی از نادر شد.");
                RelationshipSystem.RecordBetrayal(nader, Player, 1.0, day,
                    "خواستار حسابرسی از من شد و انحصارم را به خطر انداخت.");
                chief.GoalProgressMutable["legitimacy"] =
                    Math.Clamp(LegitimacyOf(chief) + 2, 0, 100);
                message = "خواستار حسابرسی از نادر شدی؛ حاکم حرفت را شنید، ولی نادر این را خیانت دانست و کینه‌ات را گرفت.";
                break;
            }
        }
        RecordEvent($"governance-{choiceId}", day, Player.LocationId,
            "player", chief.Id, message, part: DayPart.Evening);
        return (true, message);
    }
}
