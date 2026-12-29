namespace TextGame.Core;

/// <summary>One real political stance the player can take in a power crisis.</summary>
public sealed record PoliticsChoice(
    string Id, string Text, bool Enabled, string DisabledReason = "");

/// <summary>
/// Politics and betrayal as a chain, not a scripted coup scene.
/// Michael needs money, backers, soldiers and a bought or broken
/// Amirhossein; Farhad's defence is his soldiers, public satisfaction,
/// what he actually knows and who warned him. The attempt can become
/// open revolt, poison, arrest and execution, failure and Michael's
/// imprisonment, or a forced reconciliation. Every step is scored from
/// power, loyalty, knowledge, witnesses and the seed, and the player
/// can bend it once per crisis by warning, supporting, mediating or
/// staying silent.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Week-fixture switch: politics starts with the tested week,
    /// not during the 37 days that only build the drought pressure.</summary>
    internal bool PoliticsEnabled { get; set; } = true;

    private Person Michael => _byId["michael"];
    private Person Farhad => _byId["farhad"];
    private Person Amir => _byId["amirhossein"];

    private double MeanVillageSatisfaction =>
        (_people.Where(p => p.IsAlive && !p.LeftVillage).Sum(p => p.Satisfaction)
         + Population.Groups.Sum(g => g.Satisfaction * g.Count))
        / Math.Max(1, _people.Count(p => p.IsAlive && !p.LeftVillage) + Population.TotalCount);

    private double MichaelPower()
    {
        PopulationGroup soldiers = Population.Group("michael-soldiers");
        double power = soldiers.Count * soldiers.LoyaltyMichael / 55.0
                       + Michael.ProgressOf("supporters") * 1.35
                       + Math.Min(5, Michael.Money / 18.0)
                       + Math.Max(0, 62 - MeanVillageSatisfaction) / 7.0
                       + Math.Max(0, RelationshipSystem.Get(_byId["nader"], "michael")) / 18.0
                       + Math.Max(0, RelationshipSystem.Get(_byId["bahram"], "michael")) / 25.0;
        if (RulingChief?.Id == "michael")
            power += (LegitimacyOf(Michael) - 40) / 12.0;
        if (Michael.ProgressOf("amir-stance") == 1) power += 2.2; // bought inside man
        if (Michael.ProgressOf("player-stance") == 2) power += 2.5; // player support
        return power;
    }

    private double FarhadPower()
    {
        PopulationGroup soldiers = Population.Group("farhad-soldiers");
        double power = soldiers.Count * soldiers.LoyaltyFarhad / 48.0
                       + MeanVillageSatisfaction / 13.0
                       + Farhad.Health / 28.0
                       + Farhad.ProgressOf("preparedness")
                       + EventSystem.ConfidenceOf(Farhad, "michael-plot") * 5.0;
        power += (LegitimacyOf(Farhad) - 55) / 10.0;
        if (Michael.ProgressOf("player-stance") == 1) power += 3.0; // warned
        if (Michael.ProgressOf("amir-stance") == 3) power += 3.0; // informer
        return power;
    }

    private bool PoliticalTensionVisible(int day, bool drought) =>
        Michael.IsAlive && !Michael.IsImprisoned && Farhad.IsAlive
        && RulingChief?.Id != "michael"
        && (Michael.ProgressOf("plot-stage") == 1
            || (drought && day >= 31 && Michael.ProgressOf("supporters") >= 1)
            || Michael.ProgressOf("supporters") >= 3);

    /// <summary>What an observer may honestly say about power in the village.</summary>
    public string PoliticsStatusFa(bool playerView = false, bool developerView = false)
    {
        if (!Farhad.IsAlive)
            return Michael.IsAlive
                ? "فرهاد مرده است و مایکل خانه کدخدا و قدرت روستا را گرفته؛ مشروعیتش هنوز محل دعواست."
                : "فرهاد و مایکل هر دو از قدرت افتاده‌اند و روستا بی‌صاحب مانده است.";
        if (Farhad.IsImprisoned)
            return "فرهاد زندانی است و مایکل عملاً روستا را می‌چرخاند؛ سرنوشت پدر هنوز معلوم نیست.";
        if (Michael.IsImprisoned)
            return "مایکل زندانی است و فرهاد قدرت را نگه داشته، ولی سربازها و حامیان پسرش ساکت نشده‌اند.";
        bool playerKnows = Player is not null
                           && EventSystem.Knows(Player, "michael-plot", 0.3);
        bool playerKnowsAmbition = Player is not null
            && EventSystem.Knows(Player, "michael-ambition", 0.3);
        if (playerView && !developerView)
        {
            if (Michael.ProgressOf("plot-stage") == 1 && playerKnows)
            {
                double diff = MichaelPower() - FarhadPower();
                string balance = diff > 2 ? "مایکل دست بالا را دارد"
                    : diff < -2 ? "فرهاد هنوز دست بالا را دارد"
                    : "قدرت دو طرف نزدیک است";
                return $"از نقشه مایکل برای گرفتن قدرت خبر داری؛ {balance}، ولی از جزئیات و آدم‌های داخل نقشه خبر دقیقی نداری.";
            }
            if (Michael.ProgressOf("plot-outcome") > 0)
                return $"آخرین بحران قدرت علنی: {PlotOutcomeFa((int)Michael.ProgressOf("plot-outcome"))}. " +
                       "حلقه و سربازهای مایکل هنوز در روستا دیده می‌شوند، ولی عدد و وفاداری دقیقشان را نمی‌دانی.";
            return playerKnowsAmbition
                ? "فرهاد کدخداست و می‌دانی مایکل چشمش به جای پدر است؛ از نقشه و حلقه دقیقش خبر روشنی نداری."
                : "فرهاد کدخداست و مایکل پسر اوست؛ از دعوای قدرت خبر روشنی نداری.";
        }
        if (Michael.ProgressOf("plot-stage") == 1 && (!playerView || playerKnows || developerView))
            return (developerView
                       ? $"مایکل برای گرفتن قدرت نقشه می‌کشد؛ قدرتش حدود {MichaelPower():0.0} و قدرت دفاع فرهاد حدود {FarhadPower():0.0} است. "
                       : $"مایکل برای گرفتن قدرت نقشه می‌کشد؛ حلقه‌اش {SupportersCount()} نفره است و سربازهایش وفاداری {SatisfactionLabelFa(Population.Group("michael-soldiers").LoyaltyMichael)} دارند. ") +
                   AmirStanceFa();
        if (Michael.ProgressOf("plot-outcome") > 0)
            return $"آخرین بحران قدرت: {PlotOutcomeFa((int)Michael.ProgressOf("plot-outcome"))}. " +
                   $"حلقه مایکل {SupportersCount()} نفر و وفاداری سربازهایش {SatisfactionLabelFa(Population.Group("michael-soldiers").LoyaltyMichael)} است.";
        return $"فرهاد کدخداست، ولی مایکل حلقه‌ای {SupportersCount()} نفره دور خودش ساخته " +
               $"و سربازهایش وفاداری {SatisfactionLabelFa(Population.Group("michael-soldiers").LoyaltyMichael)} دارند.";
    }

    private string AmirStanceFa() => (int)Michael.ProgressOf("amir-stance") switch
    {
        1 => "امیرحسین با پول مایکل خریده شده است.",
        2 => "امیرحسین پول مایکل را رد کرده است.",
        3 => "امیرحسین خبرچین فرهاد شده است.",
        _ => "امیرحسین هنوز وارد نقشه نشده است.",
    };

    internal static string PlotOutcomeFa(int outcome) => outcome switch
    {
        1 => "شورش مایکل و گرفتن قدرت",
        2 => "زهر دادن به فرهاد",
        3 => "دستگیری فرهاد",
        4 => "اعدام فرهاد",
        5 => "شکست مایکل و زندانی شدنش",
        6 => "آشتی اجباری پدر و پسر",
        7 => "فرار مایکل بعد از شکست",
        _ => "نامعلوم",
    };

    /// <summary>The player's one stance in this crisis, with honest reasons
    /// when a choice is already spent or there is no crisis to enter.</summary>
    public IReadOnlyList<PoliticsChoice> PlayerPoliticsChoices(
        int day, bool developerView = false)
    {
        bool drought = _droughtScenario && day is >= 31 and <= 60;
        bool tension = PoliticalTensionVisible(day, drought);
        int stance = (int)Michael.ProgressOf("player-stance");
        bool playerKnows = Player is not null
                           && EventSystem.Knows(Player, "michael-plot", 0.3);
        bool playerKnowsAmbition = Player is not null
            && EventSystem.Knows(Player, "michael-ambition", 0.3);
        bool publicCrisis = drought && Michael.ProgressOf("supporters") >= 3;
        bool visible = tension
            && (developerView || playerKnows || playerKnowsAmbition || publicCrisis);
        // Normal mode does not even list the stances before the player
        // has heard of the power struggle; the option texts themselves
        // would leak the secret.
        if (!visible) return [];
        string spent = stance switch
        {
            1 => "در این بحران قبلاً به فرهاد هشدار داده‌ای.",
            2 => "در این بحران قبلاً طرف مایکل ایستاده‌ای.",
            3 => "در این بحران قبلاً میانجی شده‌ای.",
            4 => "در این بحران قبلاً سکوت را انتخاب کرده‌ای.",
            _ => "",
        };
        string unavailable = !tension
            ? "هنوز بحران قدرت آشکاری نیست که واردش شوی."
            : !visible
                ? "از دعوای قدرت خبر روشنی نداری؛ اول از مردم و شایعه‌ها بفهم چه خبر است."
                : spent;
        bool enabled = visible && stance == 0;
        return
        [
            new("warn", playerKnows
                ? "به فرهاد هشدار بده که مایکل نقشه دارد"
                : "به فرهاد هشدار بده که مایکل دارد آدم و سرباز جمع می‌کند",
                enabled, unavailable),
            new("support", "از مایکل حمایت کن و کنارش بایست", enabled, unavailable),
            new("mediate", "میان پدر و پسر میانجی‌گری کن", enabled, unavailable),
            new("silence", "سکوت کن و وارد دعوای قدرت نشو", enabled, unavailable),
        ];
    }

    /// <summary>Applies the player's stance once; repeating it changes nothing.</summary>
    public (bool Ok, string Message) TryPlayerPoliticsChoice(
        string choiceId, int day, bool developerView = false)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        PoliticsChoice? choice = PlayerPoliticsChoices(day, developerView)
            .FirstOrDefault(c => c.Id == choiceId);
        if (choice is null) return (false, "چنین انتخاب سیاسی‌ای نیست.");
        if (!choice.Enabled) return (false, choice.DisabledReason);

        int stance = choiceId switch
        {
            "warn" => 1,
            "support" => 2,
            "mediate" => 3,
            _ => 4,
        };
        Michael.GoalProgressMutable["player-stance"] = stance;
        Michael.GoalProgressMutable["player-stance-day"] = day;
        string message;
        switch (choiceId)
        {
            case "warn":
                EventSystem.Teach(Farhad, "michael-plot", KnowledgeSource.Told,
                    0.85, day, "بازیکن هشدار داد که مایکل برای گرفتن قدرت آدم جمع می‌کند.");
                Farhad.GoalProgressMutable["preparedness"] =
                    Farhad.ProgressOf("preparedness") + 2.5;
                RelationshipSystem.Adjust(Player, Farhad, 5);
                RelationshipSystem.Remember(Farhad, day,
                    "بازیکن قبل از بحران به من هشدار داد؛ سربازها را آماده کردم.");
                message = "به فرهاد هشدار دادی؛ سربازهایش را آماده کرد و حرفت را جدی گرفت. اگر مایکل بفهمد، دشمنی‌اش با تو واقعی می‌شود.";
                break;
            case "support":
                Michael.GoalProgressMutable["supporters"] =
                    Math.Min(16, Michael.ProgressOf("supporters") + 1);
                PopulationGroup soldiers = Population.Group("michael-soldiers");
                soldiers.LoyaltyMichael = Clamp(soldiers.LoyaltyMichael + 5, 0, 100);
                RelationshipSystem.Adjust(Player, Michael, 7);
                RelationshipSystem.Remember(Michael, day,
                    "بازیکن در دعوای قدرت طرف من ایستاد.");
                message = "طرف مایکل ایستادی؛ حلقه‌اش بزرگ‌تر و سربازهایش دلگرم‌تر شدند. فرهاد اگر بفهمد، این را خیانت می‌داند.";
                break;
            case "mediate":
                RelationshipSystem.Adjust(Player, Farhad, 2);
                RelationshipSystem.Adjust(Player, Michael, 2);
                Michael.GoalProgressMutable["mediation"] =
                    1 + Math.Max(0, RelationshipSystem.Get(Player, "farhad")) / 40.0
                      + Math.Max(0, RelationshipSystem.Get(Player, "michael")) / 40.0;
                if (Michael.ProgressOf("plot-stage") == 1)
                    Michael.GoalProgressMutable["plot-attempt-day"] =
                        Michael.ProgressOf("plot-attempt-day") + 1;
                message = "میانجی شدی؛ مایکل یک روز عقب افتاد و آشتی اجباری ممکن شد، ولی غرور او و مقررات فرهاد هنوز سر جایش است.";
                break;
            default:
                RelationshipSystem.Remember(Player, day,
                    "در دعوای قدرت پدر و پسر سکوت کردم.");
                message = "سکوت کردی. هر طرف برنده شود، یادش می‌ماند که وقتی لازم بود کنارش نبودی.";
                break;
        }
        RecordEvent($"player-politics-{choiceId}", day, Player.LocationId,
            "player", choiceId == "warn" ? "farhad" : "michael", message,
            part: DayPart.Evening);
        return (true, message);
    }

    // ------------------------------------------------------------- the chain

    private void PoliticsDecides(bool drought, int day, List<string> events)
    {
        if (!PoliticsEnabled) return;
        ReleasePrisoners(day, events);
        if (!IsActive(Michael) || !IsActive(Farhad)) return;
        if (RulingChief?.Id == "michael") return;

        if (Michael.ProgressOf("plot-stage") == 1)
        {
            if (day >= Michael.ProgressOf("plot-attempt-day"))
                ResolvePlotAttempt(day, events);
            return;
        }

        double resolvedDay = Michael.ProgressOf("plot-resolved-day");
        if (resolvedDay > 0 && day - resolvedDay < 24) return;
        if (day <= _michaelCalmedUntilDay) return;

        double tension = (drought ? 0.55 : 0)
                         + Math.Max(0, 64 - MeanVillageSatisfaction) / 45.0
                         + Michael.ProgressOf("supporters") / 7.0
                         + Population.Group("michael-soldiers").LoyaltyMichael / 180.0
                         + Farhad.ProgressOf("pressure") / 12.0;
        bool ready = drought
            ? day >= 35 && Michael.ProgressOf("supporters") >= 1.1
            : day >= 68 && Michael.ProgressOf("supporters") >= 3.2
              && MeanVillageSatisfaction < 66;
        if (!ready || Michael.Money < 7) return;
        double score = DecisionSystem.Utility(Michael,
            ambition: 0.9, pride: 0.55, risk: 0.45, loyalty: -0.5,
            pressure: tension,
            relationship: -RelationshipSystem.Get(Michael, "farhad") / 2);
        if (score < 1.35 || Uniform01() >= Math.Clamp(0.20 + tension * 0.18, 0.2, 0.55))
            return;
        StartPlot(day, events);
    }

    private void StartPlot(int day, List<string> events)
    {
        // Backers put real money in before anybody moves. Nader expects
        // rent; Bahram expects his money to buy protection later.
        foreach ((string id, double amount) in new[] { ("nader", 9.0), ("bahram", 5.0) })
        {
            Person backer = _byId[id];
            if (!backer.IsAlive || backer.IsImprisoned || backer.Money < amount + 12) continue;
            double score = DecisionSystem.Utility(backer,
                greed: 0.55, ambition: 0.65, corruptibility: 0.35,
                relationship: RelationshipSystem.Get(backer, "michael"));
            if (score < 0.85) continue;
            Pay(backer, Michael, amount);
            Michael.GoalProgressMutable["supporters"] =
                Math.Min(16, Michael.ProgressOf("supporters") + 0.35);
            EventSystem.Teach(backer, "michael-plot", KnowledgeSource.Told,
                0.9, day, "به مایکل برای گرفتن قدرت پول رساندم.");
            RelationshipSystem.Remember(backer, day,
                "برای نقشه مایکل پول دادم؛ این پول مجانی نیست.");
        }

        RecruitAmirhossein(day, events);

        double michaelPower = MichaelPower();
        double farhadPower = FarhadPower();
        int method;
        double roll = Uniform01();
        if (Michael.ProgressOf("amir-stance") == 1 && roll < 0.48)
            method = 2; // poison through the bought inside man
        else if (michaelPower >= farhadPower * 0.92 && roll < 0.72)
            method = roll < 0.38 ? 1 : 3; // revolt or arrest
        else if (roll < 0.42)
            method = 2; // poison when open force looks weak
        else
            method = roll < 0.72 ? 3 : 1;

        Michael.GoalProgressMutable["plot-stage"] = 1;
        Michael.GoalProgressMutable["plot-start-day"] = day;
        Michael.GoalProgressMutable["plot-method"] = method;
        Michael.GoalProgressMutable["plot-attempt-day"] =
            day + 2 + (int)Math.Floor(Uniform01() * 2); // 2-3 days
        if (day - Michael.ProgressOf("player-stance-day") > 7)
        {
            Michael.GoalProgressMutable["player-stance"] = 0;
            Michael.GoalProgressMutable["mediation"] = 0;
        }
        EventSystem.Teach(Michael, "michael-plot", KnowledgeSource.Witnessed,
            1, day, "نقشه گرفتن قدرت از پدرم را شروع کردم.");
        RelationshipSystem.Remember(Michael, day,
            "دیگر منتظر نمی‌مانم؛ قدرت را از پدرم می‌گیرم، به هر قیمتی.");

        string[] possibleWitnesses = ["mina", "esmail", "sara"];
        string[] witnesses = Uniform01() < 0.38
            ? [possibleWitnesses[(int)Math.Floor(Uniform01() * possibleWitnesses.Length)]]
            : [];
        GameEvent ev = RecordEvent("michael-plot-started", day, "square",
            "michael", "farhad",
            "مایکل پشت پرده برای گرفتن قدرت از پدرش آدم و پول جمع کرد.",
            part: DayPart.Evening, extraWitnessIds: witnesses);
        foreach (string witnessId in witnesses)
            EventSystem.Teach(_byId[witnessId], "michael-plot",
                KnowledgeSource.Witnessed, 0.72, day,
                "دیدم مایکل برای دعوای قدرت آدم جمع می‌کند.");
        if (witnesses.Length > 0)
            events.Add("در میدان پچ‌پچ شد که مایکل دارد برای گرفتن قدرت از پدرش آدم جمع می‌کند");
        Events.Schedule(day + 1, "politics-rumor", ev.InstanceId, "michael", "farhad");
    }

    private void RecruitAmirhossein(int day, List<string> events)
    {
        if (!Amir.IsAlive || Amir.LeftVillage || Amir.IsImprisoned) return;
        double offer = Math.Clamp(17 - Amir.Money * 0.25 + (Amir.Skill >= 20 ? 4 : 0), 8, 19);
        offer = Math.Min(offer, Math.Max(0, Michael.Money - 4));
        if (offer < 5) return;

        double acceptScore = DecisionSystem.Utility(Amir,
            greed: 0.35, ambition: 0.55, risk: 0.4, corruptibility: 0.65,
            idealism: -0.45, loyalty: -0.3,
            pressure: DecisionSystem.NeedPressure(Amir) + offer / 24.0,
            relationship: RelationshipSystem.Get(Amir, "michael"))
            - Amir.Skill / 42.0
            - Math.Max(0, RelationshipSystem.Get(Amir, "sara")) / 55.0
            + 0.68 + (Uniform01() - 0.5) * 0.9;
        double informScore = DecisionSystem.Utility(Amir,
            idealism: 0.65, loyalty: 0.55, faith: 0.35, corruptibility: -0.55,
            pressure: DecisionSystem.NeedPressure(Amir) * 0.25,
            relationship: RelationshipSystem.Get(Amir, "farhad")
                          + RelationshipSystem.Get(Amir, "sara") / 2)
            - 0.05 + (Uniform01() - 0.5) * 0.9;

        EventSystem.Teach(Amir, "michael-plot", KnowledgeSource.Told,
            0.95, day, "مایکل از من خواست در گرفتن قدرت کمکش کنم.");
        if (informScore > acceptScore && informScore > 0.88)
        {
            // He takes the coin and betrays the buyer: money is real,
            // and so is the knowledge Farhad gains.
            double paid = Pay(Michael, Amir, offer);
            Michael.GoalProgressMutable["amir-stance"] = 3;
            Michael.GoalProgressMutable["amir-bribe"] = paid;
            EventSystem.Teach(Farhad, "michael-plot", KnowledgeSource.Told,
                0.95, day, "امیرحسین خبر آورد که مایکل او را خریده و نقشه قدرت دارد.");
            Farhad.GoalProgressMutable["preparedness"] =
                Farhad.ProgressOf("preparedness") + 3;
            RelationshipSystem.Adjust(Amir, Farhad, 10);
            RelationshipSystem.AdjustTrust(Farhad, Amir.Id, 25);
            RelationshipSystem.RecordBetrayal(Michael, Amir, 2.0, day,
                "پولم را گرفت و خبر نقشه‌ام را به پدرم داد.");
            RelationshipSystem.Remember(Amir, day,
                "پول مایکل را گرفتم و خبر نقشه‌اش را به فرهاد دادم.");
            RelationshipSystem.Remember(Farhad, day,
                "امیرحسین خبر نقشه پسرم را آورد؛ آماده‌ام.");
            RecordEvent("amirhossein-informs", day, "chief-house",
                "amirhossein", "farhad",
                $"امیرحسین {paid:0.0} سکه مایکل را گرفت و خبر نقشه‌اش را به فرهاد داد.",
                part: DayPart.Evening);
            events.Add("امیرحسین پول مایکل را گرفت، ولی خبر نقشه‌اش را به فرهاد داد");
            return;
        }
        if (acceptScore > 0.78)
        {
            double paid = Pay(Michael, Amir, offer);
            Michael.GoalProgressMutable["amir-stance"] = 1;
            Michael.GoalProgressMutable["amir-bribe"] = paid;
            Michael.GoalProgressMutable["supporters"] =
                Math.Min(16, Michael.ProgressOf("supporters") + 1.1);
            RelationshipSystem.Adjust(Amir, Michael, 12);
            RelationshipSystem.Adjust(Amir, Farhad, -8);
            Amir.Satisfaction = Clamp(Amir.Satisfaction + 4, 0, 100);
            RelationshipSystem.Remember(Amir, day,
                "مایکل مرا با پول خرید؛ دیگر جوان بیکار روستا نیستم، آدم او هستم.");
            RelationshipSystem.Remember(Michael, day,
                "امیرحسین را خریدم؛ جوان بیکار دیروز، امروز راه ورود من به خانه پدر است.");
            RecordEvent("amirhossein-bought", day, "square",
                "michael", "amirhossein",
                $"مایکل امیرحسین را با {paid:0.0} سکه خرید و وارد حلقه قدرتش کرد.",
                part: DayPart.Evening);
            events.Add($"مایکل امیرحسین را با {paid:0.0} سکه خرید و او طرف پسر کدخدا ایستاد");
            return;
        }

        Michael.GoalProgressMutable["amir-stance"] = 2;
        Michael.GoalProgressMutable["amir-bribe"] = 0;
        RelationshipSystem.Adjust(Amir, Michael, -10);
        RelationshipSystem.Remember(Amir, day,
            "مایکل خواست مرا بخرد؛ قبول نکردم، ولی می‌دانم نقشه‌ای دارد.");
        RelationshipSystem.Remember(Michael, day,
            "امیرحسین پولم را رد کرد؛ این تحقیر را یادم می‌ماند.");
        RecordEvent("amirhossein-refuses", day, "square",
            "amirhossein", "michael",
            "امیرحسین پول مایکل را رد کرد و وارد نقشه‌اش نشد.",
            part: DayPart.Evening);
        events.Add("امیرحسین پول مایکل را رد کرد و وارد حلقه‌اش نشد");
    }

    private void PoliticsRumor(PendingReaction pending, int day, List<string> events)
    {
        if (Michael.ProgressOf("plot-stage") != 1) return;
        IReadOnlyList<Person> learned = EventSystem.SpreadRumor(
            _people, "michael-plot",
            "می‌گویند مایکل برای گرفتن قدرت از پدرش آدم جمع می‌کند.",
            "شایعه است که مایکل همین شب‌ها پدرش را می‌کشد و کدخدا می‌شود.",
            day, Uniform01);
        foreach (PopulationGroup group in Population.Groups)
            if (group.LocationId is "square" or "market" && Uniform01() < 0.45)
                group.KnownFactsMutable.Add("michael-plot");
        if (Player is not null && Player.LocationId is "square" or "market" or "chief-house"
            && Uniform01() < 0.65)
            EventSystem.Teach(Player, "michael-plot", KnowledgeSource.Rumor,
                0.55, day, "شایعه نقشه مایکل برای گرفتن قدرت را شنیدی.");
        if (learned.Count > 0)
        {
            RecordEvent("michael-plot-rumor", day, "market", "michael", "farhad",
                $"شایعه نقشه مایکل به گوش {learned.Count} نفر دیگر رسید.",
                pending.CauseInstanceId, DayPart.Evening);
            events.Add("شایعه نقشه مایکل در بازار پیچید؛ فرهاد هم ممکن است شنیده باشد");
        }
        if (EventSystem.Knowers(_people, "michael-plot").Count >= 4
            && Uniform01() < 0.7)
        {
            EventSystem.Teach(Farhad, "michael-plot", KnowledgeSource.Rumor,
                0.62, day, "شایعه نقشه پسرم به گوشم رسید.");
            Farhad.GoalProgressMutable["preparedness"] =
                Farhad.ProgressOf("preparedness") + 1.2;
        }
    }

    private void ResolvePlotAttempt(int day, List<string> events)
    {
        int method = (int)Michael.ProgressOf("plot-method");
        double michaelPower = MichaelPower();
        double farhadPower = FarhadPower();

        double mediationChance = Michael.ProgressOf("player-stance") == 3
            ? 0.16 + Michael.ProgressOf("mediation") * 0.10
              + Math.Max(0, RelationshipSystem.Get(Player ?? Michael, "farhad")) / 250.0
            : 0.03;
        if (Michael.ProgressOf("amir-stance") == 3) mediationChance += 0.05;
        if (Uniform01() < mediationChance)
        {
            ForcedReconciliation(day, events);
            return;
        }

        double chance = 0.56 + (michaelPower - farhadPower) / 18.0;
        chance += method switch
        {
            2 => (Michael.ProgressOf("amir-stance") == 1 ? 0.16 : -0.05)
                 - EventSystem.ConfidenceOf(Farhad, "michael-plot") * 0.18,
            3 => (Population.Group("michael-soldiers").LoyaltyMichael
                  - Population.Group("farhad-soldiers").LoyaltyFarhad) / 260.0,
            _ => Math.Max(0, 60 - MeanVillageSatisfaction) / 180.0,
        };
        chance = Math.Clamp(chance, 0.12, 0.88);
        bool success = Uniform01() < chance;

        Michael.GoalProgressMutable["plot-stage"] = 2;
        Michael.GoalProgressMutable["plot-resolved-day"] = day;
        if (success) PlotSucceeds(method, day, events);
        else PlotFails(method, day, events);
        PlayerPoliticsAftermath(day, events, success);
    }

    private void ForcedReconciliation(int day, List<string> events)
    {
        Michael.GoalProgressMutable["plot-stage"] = 2;
        Michael.GoalProgressMutable["plot-resolved-day"] = day;
        Michael.GoalProgressMutable["plot-outcome"] = 6;
        Michael.GoalProgressMutable["supporters"] =
            Math.Max(0, Michael.ProgressOf("supporters") * 0.55);
        PopulationGroup michaelSoldiers = Population.Group("michael-soldiers");
        PopulationGroup farhadSoldiers = Population.Group("farhad-soldiers");
        michaelSoldiers.LoyaltyMichael = Clamp(michaelSoldiers.LoyaltyMichael - 8, 0, 100);
        farhadSoldiers.LoyaltyFarhad = Clamp(farhadSoldiers.LoyaltyFarhad + 4, 0, 100);
        double concession = Pay(Farhad, Michael, 10);
        AdjustRelationship("michael", "farhad", 4);
        Michael.Satisfaction = Clamp(Michael.Satisfaction - 5, 0, 100);
        Farhad.Satisfaction = Clamp(Farhad.Satisfaction - 3, 0, 100);
        RelationshipSystem.Remember(Michael, day,
            "مجبور شدم با پدرم آشتی کنم؛ قدرت را نگرفتم، ولی فراموش نمی‌کنم.");
        RelationshipSystem.Remember(Farhad, day,
            "پسرم را با امتیاز و تهدید سر جایش نشاندم؛ این آشتی از روی محبت نیست.");
        RecordEvent("forced-reconciliation", day, "chief-house",
            "farhad", "michael",
            $"پدر و پسر زیر فشار سربازها و مردم آشتی اجباری کردند؛ فرهاد {concession:0.0} سکه امتیاز داد و مایکل عقب نشست.",
            part: DayPart.Evening);
        events.Add("آشتی اجباری پدر و پسر در خانه کدخدا؛ مایکل عقب نشست، ولی کینه‌اش ماند");
        PlayerPoliticsAftermath(day, events, success: false);
    }

    private void PlotSucceeds(int method, int day, List<string> events)
    {
        PopulationGroup michaelSoldiers = Population.Group("michael-soldiers");
        PopulationGroup farhadSoldiers = Population.Group("farhad-soldiers");
        switch (method)
        {
            case 2:
            {
                double damage = 48 + Uniform01() * 42;
                Farhad.Health = Math.Max(0, Farhad.Health - damage);
                bool dies = Farhad.Health <= 12 || Uniform01() < 0.42;
                Michael.GoalProgressMutable["plot-outcome"] = 2;
                if (dies)
                {
                    Farhad.IsAlive = false;
                    Farhad.Health = 0;
                    Farhad.Satisfaction = 0;
                    RecordEvent("farhad-poisoned-dead", day, "chief-house",
                        "michael", "farhad",
                        "فرهاد بعد از خوردن غذای خانه کدخدا افتاد و مرد؛ مایکل همان شب خانه و قدرت را گرفت.",
                        part: DayPart.Night);
                    events.Add("فرهاد مسموم شد و مرد؛ مایکل خانه کدخدا و قدرت روستا را گرفت");
                }
                else
                {
                    Farhad.IsImprisoned = true;
                    Michael.GoalProgressMutable["farhad-imprisoned-until"] = day + 18;
                    RecordEvent("farhad-poisoned", day, "chief-house",
                        "michael", "farhad",
                        "فرهاد مسموم و زمین‌گیر شد؛ مایکل او را زندانی کرد و قدرت را گرفت.",
                        part: DayPart.Night);
                    events.Add("فرهاد مسموم و زندانی شد؛ مایکل قدرت روستا را گرفت");
                    Events.Schedule(day + 3, "farhad-fate", 0, "michael", "farhad");
                }
                Events.Schedule(day + 2, "poison-investigation", 0, "michael", "farhad");
                break;
            }
            case 3:
            {
                Farhad.IsImprisoned = true;
                Farhad.Health = Clamp(Farhad.Health - 8, 5, 100);
                Michael.GoalProgressMutable["farhad-imprisoned-until"] = day + 21;
                Michael.GoalProgressMutable["plot-outcome"] = 3;
                int defect = farhadSoldiers.Count > 4 && Uniform01() < 0.65 ? 1 : 0;
                farhadSoldiers.Count -= defect;
                michaelSoldiers.Count += defect;
                RecordEvent("farhad-arrested", day, "chief-house",
                    "michael", "farhad",
                    "سربازهای مایکل فرهاد را در خانه خودش دستگیر کردند و مایکل کدخدا شد.",
                    part: DayPart.Evening);
                events.Add("مایکل پدرش فرهاد را دستگیر و زندانی کرد و قدرت روستا را گرفت");
                Events.Schedule(day + 2, "farhad-fate", 0, "michael", "farhad");
                break;
            }
            default:
            {
                int michaelLoss = michaelSoldiers.Count > 4 ? 1 + (Uniform01() < 0.5 ? 1 : 0) : 0;
                int farhadLoss = farhadSoldiers.Count > 4 ? 1 + (Uniform01() < 0.65 ? 1 : 0) : 0;
                michaelSoldiers.Count -= michaelLoss;
                farhadSoldiers.Count -= farhadLoss;
                Population.Group("laborers").Count += michaelLoss + farhadLoss;
                Michael.Health = Clamp(Michael.Health - 6 - Uniform01() * 12, 5, 100);
                Farhad.Health = Clamp(Farhad.Health - 14 - Uniform01() * 20, 0, 100);
                if (Michael.ProgressOf("amir-stance") == 1)
                    Amir.Health = Clamp(Amir.Health - 10, 5, 100);
                Michael.GoalProgressMutable["plot-outcome"] = 1;
                if (Farhad.Health <= 8 || Uniform01() < 0.28)
                {
                    Farhad.IsAlive = false;
                    Farhad.Health = 0;
                    Farhad.Satisfaction = 0;
                    RecordEvent("michael-revolt", day, "square", "michael", "farhad",
                        "شورش مایکل در میدان به خون کشیده شد؛ فرهاد کشته شد و مایکل قدرت را گرفت.",
                        part: DayPart.Evening);
                    events.Add("شورش مایکل در میدان خون‌ریزی راه انداخت؛ فرهاد کشته شد و مایکل کدخدا شد");
                }
                else
                {
                    Farhad.IsImprisoned = true;
                    Michael.GoalProgressMutable["farhad-imprisoned-until"] = day + 21;
                    RecordEvent("michael-revolt", day, "square", "michael", "farhad",
                        "شورش مایکل در میدان پیروز شد؛ فرهاد زخمی و زندانی شد و مایکل قدرت را گرفت.",
                        part: DayPart.Evening);
                    events.Add("شورش مایکل پیروز شد؛ فرهاد زخمی و زندانی شد و مایکل کدخدا شد");
                    Events.Schedule(day + 2, "farhad-fate", 0, "michael", "farhad");
                }
                break;
            }
        }

        michaelSoldiers.LoyaltyMichael = Clamp(michaelSoldiers.LoyaltyMichael + 8, 0, 100);
        farhadSoldiers.LoyaltyFarhad = Clamp(farhadSoldiers.LoyaltyFarhad - 12, 0, 100);
        foreach (PopulationGroup group in Population.Groups)
        {
            group.Satisfaction = Clamp(group.Satisfaction - 7, 0, 100);
            group.KnownFactsMutable.Add("michael-took-power");
        }
        foreach (Person person in _people.Where(p => p.IsAlive))
        {
            EventSystem.Teach(person, "michael-took-power", KnowledgeSource.Witnessed,
                1, day, "مایکل قدرت را از فرهاد گرفت.");
            person.Satisfaction = Clamp(person.Satisfaction - 5, 0, 100);
        }
        AdjustRelationship("michael", "farhad", -45);
        RelationshipSystem.Remember(Michael, day,
            "قدرت را از پدرم گرفتم؛ حالا روستا باید از من بترسد و حساب ببرد.");
        if (Farhad.IsAlive)
            RelationshipSystem.Remember(Farhad, day,
                "پسرم مرا زندانی کرد و جایم نشست؛ این خیانت را فراموش نمی‌کنم.");
    }

    private void PlotFails(int method, int day, List<string> events)
    {
        PopulationGroup michaelSoldiers = Population.Group("michael-soldiers");
        PopulationGroup farhadSoldiers = Population.Group("farhad-soldiers");
        Michael.Health = Clamp(Michael.Health - (method == 1 ? 16 : 7), 5, 100);
        Farhad.Health = Clamp(Farhad.Health - (method == 2 ? 18 : 5), 5, 100);
        bool escapes = michaelSoldiers.LoyaltyMichael >= 72 && Uniform01() < 0.3;
        if (escapes)
        {
            Michael.GoalProgressMutable["plot-outcome"] = 7;
            Michael.GoalProgressMutable["supporters"] =
                Math.Max(0, Michael.ProgressOf("supporters") * 0.45);
            RecordEvent("michael-plot-failed-escape", day, "square",
                "farhad", "michael",
                "نقشه مایکل شکست خورد، ولی سربازهای وفادارش او را از دست فرهاد بیرون کشیدند.",
                part: DayPart.Evening);
            events.Add("نقشه مایکل شکست خورد و او با کمک سربازهایش از دستگیری گریخت");
        }
        else
        {
            Michael.IsImprisoned = true;
            Michael.GoalProgressMutable["michael-imprisoned-until"] = day + 14;
            Michael.GoalProgressMutable["plot-outcome"] = 5;
            Michael.GoalProgressMutable["supporters"] =
                Math.Max(0, Michael.ProgressOf("supporters") * 0.35);
            RecordEvent("michael-arrested", day, "chief-house",
                "farhad", "michael",
                "نقشه مایکل لو رفت و شکست خورد؛ فرهاد پسرش را دستگیر و زندانی کرد.",
                part: DayPart.Evening);
            events.Add("نقشه مایکل شکست خورد؛ فرهاد او را دستگیر و زندانی کرد");
        }

        int defect = michaelSoldiers.Count > 4 ? 1 + (Uniform01() < 0.45 ? 1 : 0) : 0;
        michaelSoldiers.Count -= defect;
        farhadSoldiers.Count += defect;
        michaelSoldiers.LoyaltyMichael = Clamp(michaelSoldiers.LoyaltyMichael - 14, 0, 100);
        farhadSoldiers.LoyaltyFarhad = Clamp(farhadSoldiers.LoyaltyFarhad + 6, 0, 100);

        if (Michael.ProgressOf("amir-stance") == 1)
        {
            Amir.IsImprisoned = Uniform01() < 0.65;
            Amir.Health = Clamp(Amir.Health - 8, 5, 100);
            Michael.GoalProgressMutable["amir-imprisoned-until"] =
                Amir.IsImprisoned ? day + 7 : 0;
            RelationshipSystem.Remember(Amir, day,
                "طرف مایکل ایستادم و نقشه‌اش شکست خورد؛ حالا بهای پولش را می‌دهم.");
            events.Add(Amir.IsImprisoned
                ? "امیرحسینِ خریده‌شده هم دستگیر و زندانی شد"
                : "امیرحسینِ خریده‌شده زخمی شد، ولی از زندان گریخت");
        }
        else if (Michael.ProgressOf("amir-stance") == 3)
        {
            double reward = Pay(Farhad, Amir, 5);
            RelationshipSystem.Adjust(Amir, Farhad, 6);
            events.Add($"فرهاد به امیرحسین خبرچین {reward:0.0} سکه پاداش داد");
        }
        AdjustRelationship("michael", "farhad", -35);
        RelationshipSystem.Remember(Michael, day,
            "نقشه‌ام شکست خورد و پدرم مرا تحقیر کرد؛ این پایان کار نیست.");
        RelationshipSystem.Remember(Farhad, day,
            "پسرم علیه من نقشه کشید و شکست خورد؛ مجبور شدم زندانی‌اش کنم.");
        foreach (Person person in _people.Where(p => p.IsAlive))
            EventSystem.Teach(person, "michael-plot-failed", KnowledgeSource.Witnessed,
                0.95, day, "نقشه مایکل برای گرفتن قدرت شکست خورد.");
    }

    private void PlayerPoliticsAftermath(int day, List<string> events, bool success)
    {
        if (Player is null) return;
        int stance = (int)Michael.ProgressOf("player-stance");
        if (stance == 0) return;
        switch (stance)
        {
            case 1 when !success:
                double reward = Pay(Farhad, Player, 6);
                RelationshipSystem.Adjust(Player, Farhad, 6);
                RelationshipSystem.Adjust(Player, Michael, -12);
                events.Add($"فرهاد بابت هشدار بازیکن {reward:0.0} سکه پاداش داد؛ مایکل این خیانت را یادش ماند");
                break;
            case 1 when success:
                RelationshipSystem.Adjust(Player, Michael, -15);
                events.Add("مایکل فهمید بازیکن به پدرش هشدار داده بود و او را دشمن خودش می‌داند");
                break;
            case 2 when success:
                double share = Pay(Michael, Player, 8);
                RelationshipSystem.Adjust(Player, Michael, 6);
                RelationshipSystem.Adjust(Player, Farhad, -15);
                events.Add($"مایکل بعد از گرفتن قدرت {share:0.0} سکه سهم بازیکن حامی‌اش را داد");
                break;
            case 2 when !success:
                double fine = Pay(Player, Farhad, Math.Min(8, Player.Money));
                RelationshipSystem.Adjust(Player, Farhad, -12);
                events.Add($"فرهاد بازیکن حامی مایکل را {fine:0.0} سکه جریمه کرد");
                break;
            case 3:
                RelationshipSystem.Adjust(Player, Farhad, 3);
                RelationshipSystem.Adjust(Player, Michael, 3);
                events.Add("مردم میانجی‌گری بازیکن را یادشان ماند، هرچند بحران قدرت تمام نشده است");
                break;
            case 4:
                RelationshipSystem.Adjust(Player, Farhad, -3);
                RelationshipSystem.Adjust(Player, Michael, -3);
                events.Add("سکوت بازیکن در بحران قدرت یاد هر دو طرف ماند");
                break;
        }
    }

    private void FarhadFate(PendingReaction pending, int day, List<string> events)
    {
        if (!Farhad.IsAlive || !Farhad.IsImprisoned || RulingChief?.Id != "michael")
            return;
        double executionChance = 0.18
                                 + Michael.Temperament.Pride / 260.0
                                 + Math.Max(0, 58 - MeanVillageSatisfaction) / 160.0
                                 + (Michael.ProgressOf("player-stance") == 2 ? 0.08 : 0)
                                 - (Michael.ProgressOf("player-stance") == 3 ? 0.12 : 0)
                                 - Population.Group("farhad-soldiers").LoyaltyFarhad / 420.0;
        if (Uniform01() < Math.Clamp(executionChance, 0.05, 0.62))
        {
            Farhad.IsAlive = false;
            Farhad.IsImprisoned = false;
            Farhad.Health = 0;
            Farhad.Satisfaction = 0;
            Michael.GoalProgressMutable["plot-outcome"] = 4;
            RecordEvent("farhad-executed", day, "square", "michael", "farhad",
                "مایکل پدرش فرهاد را در میدان گردن زد تا هیچ‌کس جرئت برگرداندنش را نداشته باشد.",
                pending.CauseInstanceId, DayPart.Morning);
            events.Add("مایکل فرهاد را در میدان گردن زد؛ روستا در سکوت و ترس فرو رفت");
            foreach (PopulationGroup group in Population.Groups)
            {
                group.Satisfaction = Clamp(group.Satisfaction - 10, 0, 100);
                group.KnownFactsMutable.Add("farhad-executed");
            }
            foreach (Person person in _people.Where(p => p.IsAlive))
            {
                EventSystem.Teach(person, "farhad-executed", KnowledgeSource.Witnessed,
                    1, day, "مایکل پدرش فرهاد را گردن زد.");
                person.Satisfaction = Clamp(person.Satisfaction - 7, 0, 100);
            }
            RelationshipSystem.Remember(Michael, day,
                "پدرم را گردن زدم؛ حالا قدرت فقط مال من است.");
            return;
        }
        Michael.GoalProgressMutable["farhad-imprisoned-until"] = day + 21;
        RecordEvent("farhad-kept-prisoner", day, "chief-house", "michael", "farhad",
            "مایکل فعلاً فرهاد را زنده و زندانی نگه داشت؛ مردم نمی‌دانند این رحم است یا حساب‌وکتاب.",
            pending.CauseInstanceId, DayPart.Evening);
        events.Add("مایکل فرهاد را فعلاً زنده و زندانی نگه داشت");
    }

    private void PoisonInvestigation(PendingReaction pending, int day, List<string> events)
    {
        double evidence = EventSystem.Knowers(_people, "michael-plot").Count / 9.0
                          + (Michael.ProgressOf("amir-stance") == 3 ? 0.35 : 0)
                          + (Michael.ProgressOf("player-stance") == 1 ? 0.2 : 0);
        if (Uniform01() >= evidence) 
        {
            events.Add("درباره مسموم شدن فرهاد پچ‌پچ ماند، ولی مدرک روشنی علیه مایکل پیدا نشد");
            return;
        }
        RecordEvent("poison-evidence", day, "market", "sara", "michael",
            "نشانه‌های زهر و حرف شاهدها به مایکل رسید و مشروعیتش ترک برداشت.",
            pending.CauseInstanceId, DayPart.Evening);
        events.Add("مدرک زهر به مایکل رسید؛ مردم و سربازها به مشروعیتش بدبین شدند");
        Population.Group("michael-soldiers").LoyaltyMichael =
            Clamp(Population.Group("michael-soldiers").LoyaltyMichael - 12, 0, 100);
        foreach (PopulationGroup group in Population.Groups)
            group.Satisfaction = Clamp(group.Satisfaction - 5, 0, 100);
        if (Farhad.IsAlive && MichaelPower() < FarhadPower() * 0.75)
        {
            Farhad.IsImprisoned = false;
            Michael.IsImprisoned = true;
            Michael.GoalProgressMutable["michael-imprisoned-until"] = day + 14;
            // Power has changed hands back: the poisoning outcome is
            // superseded by Michael's failure and arrest, Farhad is no
            // longer a prisoner with a release date, and the 24-day
            // plot cooldown runs from the restoration, not the coup.
            Michael.GoalProgressMutable["farhad-imprisoned-until"] = 0;
            Michael.GoalProgressMutable["plot-outcome"] = 5;
            Michael.GoalProgressMutable["plot-resolved-day"] = day;
            RecordEvent("farhad-restored", day, "chief-house", "farhad", "michael",
                "مدرک زهر، فرهاد را آزاد و مایکل را زندانی کرد؛ قدرت به کدخدای پیشین برگشت.",
                pending.CauseInstanceId, DayPart.Evening);
            events.Add("فرهاد آزاد شد و مایکل به جرم زهر دادن زندانی شد");
        }
    }

    private void ReleasePrisoners(int day, List<string> events)
    {
        if (Michael.IsImprisoned && day >= Michael.ProgressOf("michael-imprisoned-until")
            && Michael.ProgressOf("michael-imprisoned-until") > 0)
        {
            Michael.IsImprisoned = false;
            Michael.GoalProgressMutable["michael-imprisoned-until"] = 0;
            Michael.GoalProgressMutable["plot-resolved-day"] = day;
            RecordEvent("michael-released", day, "chief-house", "farhad", "michael",
                "مایکل از زندان آزاد شد؛ غرورش زخمی‌تر و کینه‌اش عمیق‌تر است.",
                part: DayPart.Morning);
            events.Add("مایکل از زندان آزاد شد؛ کینه‌اش از پدر عمیق‌تر شده است");
        }
        if (Farhad.IsImprisoned && day >= Michael.ProgressOf("farhad-imprisoned-until")
            && Michael.ProgressOf("farhad-imprisoned-until") > 0)
        {
            Farhad.IsImprisoned = false;
            Michael.GoalProgressMutable["farhad-imprisoned-until"] = 0;
            RecordEvent("farhad-released", day, "chief-house", "michael", "farhad",
                "فرهاد از زندان بیرون آمد و قدرت دوباره محل دعوا شد.",
                part: DayPart.Morning);
            events.Add("فرهاد از زندان آزاد شد و قدرت دوباره به او برگشت");
        }
        if (Amir.IsImprisoned && day >= Michael.ProgressOf("amir-imprisoned-until")
            && Michael.ProgressOf("amir-imprisoned-until") > 0)
        {
            Amir.IsImprisoned = false;
            Michael.GoalProgressMutable["amir-imprisoned-until"] = 0;
            events.Add("امیرحسین از زندان آزاد شد");
        }
    }
}
