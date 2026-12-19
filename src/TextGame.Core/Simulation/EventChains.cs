namespace TextGame.Core;

/// <summary>
/// Chain reactions: an event creates the conditions for the next event,
/// through who witnessed it and who has heard of it — never by script.
/// Kaveh's theft may go unnoticed, be accused, be backed by Arman or
/// drive Kaveh to Michael; Bahram's cellar is only as secret as its
/// witnesses; a soldier's betrayal becomes market news a day later.
/// Every step is scored from character, relationship and the seed's
/// chance, so no chain is forced and the player can bend the path.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Events and knowledge: what happened, who saw, who knows.</summary>
    public EventSystem Events { get; } = new();

    private double Uniform01() => _rng.Uniform(0, 1);

    private string NameOf(string id)
    {
        if (id == "player") return "بازیکن";
        if (_byId.TryGetValue(id, out Person? person)) return person.Name;
        return Population.TryGroup(id, out PopulationGroup group) ? group.NameFa : id;
    }

    /// <summary>Named villagers and groups standing at a place right now.</summary>
    private IReadOnlyList<string> WitnessIdsAt(string locationId, params string[] exclude)
    {
        var witnesses = _people
            .Where(p => p.LocationId == locationId && !p.LeftVillage
                        && !exclude.Contains(p.Id))
            .Select(p => p.Id)
            .ToList();
        witnesses.AddRange(Population.GroupsAt(locationId).Select(g => g.Id));
        return witnesses;
    }

    private GameEvent RecordEvent(
        string kindId, int day, string locationId, string actorId, string targetId,
        string outcomeFa, int causeInstanceId = 0, DayPart part = DayPart.Morning,
        IReadOnlyList<string>? extraWitnessIds = null)
    {
        List<string> witnesses = WitnessIdsAt(locationId, actorId, targetId).ToList();
        if (extraWitnessIds is not null)
            foreach (string id in extraWitnessIds)
                if (!witnesses.Contains(id)) witnesses.Add(id);
        GameEvent ev = Events.Record(kindId, day, part, locationId, actorId,
            targetId, witnesses, outcomeFa, causeInstanceId);
        // Witnesses know what they saw; actor and target know it happened.
        foreach (string witnessId in witnesses)
            if (_byId.TryGetValue(witnessId, out Person? witness))
                EventSystem.Teach(witness, kindId, KnowledgeSource.Witnessed,
                    0.9, day, outcomeFa);
        foreach (PopulationGroup group in Population.GroupsAt(locationId))
            group.KnownFactsMutable.Add(kindId);
        return ev;
    }

    private GameEvent? CauseOf(PendingReaction pending)
        => Events.Events.FirstOrDefault(e => e.InstanceId == pending.CauseInstanceId);

    /// <summary>Reactions due today, in the order they were scheduled.</summary>
    private void ProcessPendingReactions(int day, List<string> events)
    {
        foreach (PendingReaction pending in Events.TakeDue(day))
        {
            switch (pending.KindId)
            {
                case "theft-notice": TheftNotice(pending, day, events); break;
                case "theft-accusation": TheftAccusation(pending, day, events); break;
                case "cellar-rumor": CellarRumor(pending, day, events); break;
                case "betrayal-news": BetrayalNews(pending, day, events); break;
                case "loyalty-news": LoyaltyNews(pending, day, events); break;
                case "politics-rumor": PoliticsRumor(pending, day, events); break;
                case "farhad-fate": FarhadFate(pending, day, events); break;
                case "poison-investigation": PoisonInvestigation(pending, day, events); break;
            }
        }
    }

    // ---------------------------------------------------------- tool theft

    private void TheftNotice(PendingReaction pending, int day, List<string> events)
    {
        Person rostam = _byId["rostam"];
        Person kaveh = _byId["kaveh"];
        double tries = rostam.ProgressOf("theft-notice-tries");
        rostam.GoalProgressMutable["theft-notice-tries"] = tries + 1;
        // A quality tool is half his life: he notices the worn one, but
        // not always on the first day, and noticing is not proof.
        double noticeChance = 0.45 + rostam.Traits.Caution / 200.0 + tries * 0.2;
        if (Uniform01() >= noticeChance && tries < 2)
        {
            Events.Schedule(day + 2, "theft-notice", pending.CauseInstanceId,
                "rostam", "kaveh");
            RecordEvent("tool-theft-unnoticed", day, "mine", "rostam", "kaveh",
                "رستم هنوز متوجه عوض شدن ابزارش نشده است.", pending.CauseInstanceId);
            return;
        }
        bool witnessed = CauseOf(pending)?.WitnessIds.Count > 0;
        EventSystem.Teach(rostam, "tool-theft",
            witnessed ? KnowledgeSource.Told : KnowledgeSource.Suspected,
            witnessed ? 0.8 : 0.55, day,
            "ابزار خوبم نیست و ابزار فرسوده‌ای جایش است؛ دلم گواهی می‌دهد کار کاوه است.");
        RelationshipSystem.Remember(rostam, day,
            "ابزارم عوض شده؛ به کاوه بدگمانم و دنبال مدرکم.");
        GameEvent ev = RecordEvent("tool-theft-noticed", day, "mine",
            "rostam", "kaveh",
            "رستم فهمید ابزار خوبش نیست و به کاوه بدگمان شد.",
            pending.CauseInstanceId);
        events.Add("ابزار خوب رستم گم شد و ابزار فرسوده‌ای جایش ماند؛ رستم به کاوه بدگمان است");
        Events.Schedule(day + 1, "theft-accusation", ev.InstanceId, "rostam", "kaveh");
    }

    private void TheftAccusation(PendingReaction pending, int day, List<string> events)
    {
        Person rostam = _byId["rostam"];
        Person kaveh = _byId["kaveh"];
        Person? farhad = RulingChief;
        double confidence = EventSystem.ConfidenceOf(rostam, "tool-theft");
        double score = DecisionSystem.Utility(rostam,
            pride: 0.5, strictness: 0.6, caution: -0.3, loyalty: -0.3,
            pressure: confidence * 0.7,
            relationship: -RelationshipSystem.Get(rostam, "kaveh") / 2);

        if (score < 0.5)
        {
            // Silence is also a reaction: the friendship cools in private.
            RelationshipSystem.Adjust(rostam, kaveh, -18);
            rostam.Satisfaction = Clamp(rostam.Satisfaction - 4, 0, 100);
            RecordEvent("tool-accusation-silence", day, "mine", "rostam", "kaveh",
                "رستم چیزی نگفت، ولی دیگر کنار کاوه نایستاد.", pending.CauseInstanceId);
            events.Add("رستم درباره ابزار گمشده‌اش سکوت کرد، ولی رفاقتش با کاوه سرد شد");
            MaybeKavehSeeksMichael(day, events, pending.CauseInstanceId, accused: false);
            return;
        }

        bool witnessProof = Events.Events.Any(e =>
            e.KindId == "tool-theft" && e.WitnessIds.Count > 0);
        bool admits = Uniform01() < 0.15 + (100 - kaveh.Temperament.Pride) / 400.0;
        string outcome = admits
            ? "کاوه زیر فشار، دزدی را قبول کرد."
            : witnessProof
                ? "شاهد ماجرا حرف رستم را تأیید کرد و کاوه انکارش را پس گرفت."
                : "کاوه انکار کرد و مدرک روشنی نبود؛ اتهام در هوا ماند.";
        GameEvent ev = RecordEvent("tool-accusation", day, "square",
            "rostam", "kaveh", outcome, pending.CauseInstanceId, DayPart.Evening);
        events.Add($"رستم در میدان، کاوه را به دزدی ابزار متهم کرد؛ {outcome}");
        RelationshipSystem.RecordBetrayal(rostam, kaveh, 2.0, day,
            "ابزار خوبم را دزدید و ابزار فرسوده‌اش را جا گذاشت.");
        rostam.Satisfaction = Clamp(rostam.Satisfaction - 6, 0, 100);
        kaveh.Satisfaction = Clamp(kaveh.Satisfaction - 5, 0, 100);
        RelationshipSystem.Remember(rostam, day,
            "کاوه ابزارم را دزدید؛ رفاقت معدن با او تمام شد.");
        RelationshipSystem.Remember(kaveh, day,
            admits ? "دزدی ابزار رستم را قبول کردم؛ شرمش ماند."
                   : "رستم مرا به دزدی متهم کرد؛ انکار کردم، ولی همه شنیدند.");
        if (admits || witnessProof)
        {
            if (farhad is not null)
            {
                double fine = Pay(kaveh, farhad, Math.Min(4, kaveh.Money * 0.3));
                events.Add($"{farhad.Name} کاوه را {fine:0.0} سکه جریمه کرد");
                EventSystem.Teach(farhad, "tool-theft", KnowledgeSource.Told,
                    0.95, day, "دزدی ابزار رستم ثابت شد و جریمه‌اش کردم.");
            }
        }

        // Arman may back Rostam: strict, faithful, and no friend of theft.
        Person arman = _byId["arman"];
        double backScore = DecisionSystem.Utility(arman,
            strictness: 0.6, faith: 0.4, idealism: 0.3,
            relationship: RelationshipSystem.Get(arman, "rostam"));
        if (backScore > 0.8 && Uniform01() < 0.75)
        {
            RecordEvent("arman-backs-rostam", day, "square", "arman", "rostam",
                "آرمان طرف رستم را گرفت و گفت دزدی در روستا نباید بی‌جواب بماند.",
                ev.InstanceId, DayPart.Evening);
            events.Add("آرمان طرف رستم را گرفت و علیه کاوه حرف زد");
            RelationshipSystem.Adjust(arman, rostam, 5);
            RelationshipSystem.Adjust(arman, kaveh, -10);
        }
        MaybeKavehSeeksMichael(day, events, ev.InstanceId, accused: true);
    }

    private void MaybeKavehSeeksMichael(
        int day, List<string> events, int causeId, bool accused)
    {
        Person kaveh = _byId["kaveh"];
        Person michael = _byId["michael"];
        double score = DecisionSystem.Utility(kaveh,
            risk: 0.4, ambition: 0.3, loyalty: -0.4, corruptibility: 0.3,
            pressure: accused ? 0.55 : 0.25,
            relationship: RelationshipSystem.Get(kaveh, "michael"));
        if (score < 0.85 || Uniform01() >= 0.7) return;
        GameEvent ev = RecordEvent("kaveh-seeks-michael", day, "square",
            "kaveh", "michael",
            "کاوه از مایکل پناه و حمایت خواست.", causeId, DayPart.Evening);
        events.Add("کاوه سراغ مایکل رفت و از او حمایت خواست");
        RelationshipSystem.Adjust(kaveh, michael, 8);
        // Michael exploits any dispute: it is recruitment material.
        double exploit = DecisionSystem.Utility(michael,
            ambition: 0.8, pride: 0.4, corruptibility: 0.3);
        if (exploit > 0.8)
        {
            RecordEvent("michael-exploits-dispute", day, "square",
                "michael", "farhad",
                "مایکل اختلاف معدن را نشانه ضعف مدیریت پدرش دانست.",
                ev.InstanceId, DayPart.Evening);
            events.Add("مایکل از اختلاف رستم و کاوه برای بدنام کردن مدیریت پدرش استفاده کرد");
            michael.GoalProgressMutable["supporters"] =
                Math.Min(16, michael.ProgressOf("supporters") + 0.3);
            AdjustRelationship("michael", "farhad", -2);
        }
    }

    // ------------------------------------------------------- Bahram's cellar

    /// <summary>
    /// Hoarding is only as secret as its witnesses. A premium sale to a
    /// desperate baker, or a neighbour at the farm, can start the rumour;
    /// discovery comes through knowledge reaching Farhad, not a dice roll
    /// against the whole village at once.
    /// </summary>
    private void MaybeCellarWitnessed(int day, bool premiumSale)
    {
        Person bahram = _byId["bahram"];
        EventSystem.Teach(bahram, "bahram-cellar", KnowledgeSource.Witnessed,
            1, day, "گندم را خودم زیر خانه پنهان کردم.");
        if (bahram.HiddenWheat <= 0.5 || bahram.CellarDiscovered) return;
        Person? witness = null;
        double confidence = 0;
        if (premiumSale && Uniform01() < 0.7)
        {
            witness = _byId["yusuf"];
            confidence = 0.6;
        }
        else if (Uniform01() < 0.12)
        {
            witness = Uniform01() < 0.5 ? _byId["sara"] : _byId["arman"];
            confidence = 0.45;
        }
        if (witness is null) return;
        EventSystem.Teach(witness, "bahram-cellar", KnowledgeSource.Suspected,
            confidence, day,
            "گندم بهرام از جایی آمد که معلوم نیست؛ حدس می‌زنم جایی پنهانش کرده است.");
        if (!Events.HasPending("cellar-rumor"))
            Events.Schedule(day + 2, "cellar-rumor", 0, "bahram", witness.Id);
    }

    private void CellarRumor(PendingReaction pending, int day, List<string> events)
    {
        Person bahram = _byId["bahram"];
        Person? farhad = RulingChief;
        if (bahram.CellarDiscovered) return;

        IReadOnlyList<Person> learned = EventSystem.SpreadRumor(
            _people, "bahram-cellar",
            "می‌گویند بهرام گندم را زیر خانه‌اش پنهان کرده است.",
            "شایعه است که بهرام انبار گندم مخفی دارد و نصف روستا را گرسنه نگه داشته است.",
            day, Uniform01);
        foreach (PopulationGroup group in Population.Groups)
            if (group.LocationId is "square" or "market" && Uniform01() < 0.4)
                group.KnownFactsMutable.Add("bahram-cellar");

        int knowers = EventSystem.Knowers(_people, "bahram-cellar").Count;
        bahram.Suspicion = Clamp(knowers / 10.0 + bahram.HiddenWheat * 0.01, 0, 1);
        if (learned.Count > 0)
        {
            GameEvent ev = RecordEvent("cellar-rumor", day, "square",
                "bahram", learned[0].Id,
                $"شایعه زیرزمین بهرام به گوش {learned.Count} نفر دیگر رسید.",
                pending.CauseInstanceId, DayPart.Evening);
            events.Add("پچ‌پچ احتکار پنهانی بهرام در میدان پیچید؛ هنوز مدرکی نیست");
            pending = pending with { CauseInstanceId = ev.InstanceId };
        }

        // Enough talk reaches the chief's house even if he was not there.
        if (farhad is not null && knowers >= 3 && Uniform01() < 0.65)
            EventSystem.Teach(farhad, "bahram-cellar", KnowledgeSource.Told,
                0.6, day, "چند نفر از احتکار پنهانی بهرام خبر آوردند.");
        bool farhadKnows = farhad is not null
            && EventSystem.ConfidenceOf(farhad, "bahram-cellar") >= 0.55;
        if (farhad is not null && (farhadKnows || knowers >= 5) && bahram.HiddenWheat > 0.5)
        {
            double seized = bahram.HiddenWheat;
            bahram.HiddenWheat = 0;
            farhad.InventoryMutable[Good.Wheat] += seized;
            double fine = Pay(bahram, farhad, Math.Min(16, bahram.Money * 0.22));
            bahram.CellarDiscovered = true;
            bahram.Suspicion = 0;
            bahram.Satisfaction = Clamp(bahram.Satisfaction - 8, 0, 100);
            farhad.Satisfaction = Clamp(farhad.Satisfaction + 3, 0, 100);
            foreach (Person person in _people)
            {
                if (person.Id == "bahram") continue;
                RelationshipSystem.Adjust(person, bahram, -6);
                EventSystem.Teach(person, "bahram-cellar",
                    KnowledgeSource.Witnessed, 1, day,
                    "زیرزمین بهرام جلوی چشم همه باز و مصادره شد.");
            }
            RecordEvent("cellar-discovered", day, "farm", "bahram", "farhad",
                $"فرهاد {seized:0.0} واحد گندم احتکارشده را مصادره و بهرام را {fine:0.0} سکه جریمه کرد.",
                pending.CauseInstanceId);
            events.Add($"زیرزمین مخفی بهرام لو رفت؛ فرهاد {seized:0.0} واحد گندم احتکارشده را مصادره و {fine:0.0} سکه جریمه‌اش کرد");
            RelationshipSystem.Remember(bahram, day,
                "زیرزمینم لو رفت و فرهاد گندم و پولم را گرفت؛ این را جبران می‌کنم.");
            RelationshipSystem.Remember(farhad, day,
                "احتکار بهرام را پیدا و مصادره کردم؛ فساد را تحمل نمی‌کنم.");
            return;
        }
        if (bahram.HiddenWheat > 0.5)
            Events.Schedule(day + 3, "cellar-rumor", pending.CauseInstanceId,
                "bahram", pending.TargetId);
    }

    // ------------------------------------------------------ soldier betrayal

    /// <summary>
    /// One of Michael's soldiers may defect when loyalty, food or the
    /// player's money has loosened him. The defection is witnessed, and
    /// the news — not the act itself — is what shakes the rest tomorrow.
    /// </summary>
    private void SoldierBetrayalDecides(int day, List<string> events)
    {
        PopulationGroup soldiers = Population.Group("michael-soldiers");
        if (soldiers.Count <= 3 || Events.HasPending("betrayal-news")) return;
        // A defection shakes the rest, but not every week forever.
        if (day - _byId["michael"].ProgressOf("last-betrayal-day") < 14
            && _byId["michael"].ProgressOf("last-betrayal-day") > 0) return;
        double pressure = Math.Max(0, 62 - soldiers.LoyaltyMichael) / 40.0
                          + Math.Max(0, 45 - soldiers.Satisfaction) / 45.0
                          + soldiers.SupportPlayer / 60.0
                          + Math.Min(3, soldiers.HungerStreak) * 0.08;
        if (pressure < 0.25) return;
        if (Uniform01() >= 0.06 + pressure * 0.10) return;

        bool toFarhad = soldiers.LoyaltyFarhad >= 35 || Uniform01() < 0.5;
        soldiers.Count--;
        _byId["michael"].GoalProgressMutable["last-betrayal-day"] = day;
        Population.Group(toFarhad ? "farhad-soldiers" : "laborers").Count++;
        soldiers.LoyaltyMichael = Clamp(soldiers.LoyaltyMichael - 4, 0, 100);
        GameEvent ev = RecordEvent("soldier-betrayal", day, "square",
            toFarhad ? "farhad" : "laborers", "michael",
            toFarhad
                ? "یک سرباز مایکل به فرهاد پیوست."
                : "یک سرباز مایکل او را ترک کرد و به کارگرها پیوست.",
            part: DayPart.Evening);
        foreach (string id in new[] { "michael", "farhad" })
            EventSystem.Teach(_byId[id], "soldier-betrayal",
                KnowledgeSource.Told, 0.85, day, ev.OutcomeFa);
        soldiers.Remember(day, "یکی از ما مایکل را ترک کرد.");
        events.Add(toFarhad
            ? "یکی از سربازهای مایکل به فرهاد پیوست؛ مایکل خبرش را همان شب شنید"
            : "یکی از سربازهای مایکل او را ترک کرد و به کارگرها پیوست");
        Events.Schedule(day + 1, "betrayal-news", ev.InstanceId, "michael", "farhad");
    }

    private void BetrayalNews(PendingReaction pending, int day, List<string> events)
    {
        PopulationGroup soldiers = Population.Group("michael-soldiers");
        Person michael = _byId["michael"];
        foreach (PopulationGroup group in Population.Groups)
            if (group.LocationId is "square" or "market")
                group.KnownFactsMutable.Add("soldier-betrayal");
        EventSystem.SpreadRumor(_people, "soldier-betrayal",
            "یک سرباز مایکل او را ترک کرده است.",
            "شایعه است که سربازهای مایکل یکی‌یکی دارند از او جدا می‌شوند.",
            day, Uniform01);
        soldiers.LoyaltyMichael = Clamp(soldiers.LoyaltyMichael - 6, 0, 100);
        soldiers.Satisfaction = Clamp(soldiers.Satisfaction - 3, 0, 100);
        michael.Satisfaction = Clamp(michael.Satisfaction - 4, 0, 100);
        michael.GoalProgressMutable["supporters"] =
            Math.Max(0, michael.ProgressOf("supporters") - 0.5);
        string outcome = "خبر در بازار پیچید و وفاداری سربازهای مایکل کمتر شد.";
        if (soldiers.LoyaltyMichael < 45 && soldiers.Count > 3 && Uniform01() < 0.5)
        {
            soldiers.Count--;
            Population.Group("laborers").Count++;
            outcome += " یک سرباز دیگر هم جدا شد.";
        }
        RecordEvent("soldier-betrayal-news", day, "market", "michael", "farhad",
            outcome, pending.CauseInstanceId, DayPart.Midday);
        events.Add($"خبر خیانت سرباز مایکل در بازار پیچید؛ {outcome}");
        RelationshipSystem.Remember(michael, day,
            "سربازم به من خیانت کرد و خبرش همه‌جا پیچید؛ این تحقیر را جبران می‌کنم.");
    }

    private void LoyaltyNews(PendingReaction pending, int day, List<string> events)
    {
        // Money paid to soldiers is witnessed; the patron hears of it.
        string patronId = pending.TargetId == "michael-soldiers" ? "michael" : "farhad";
        Person patron = _byId[patronId];
        EventSystem.Teach(patron, "player-bought-loyalty",
            KnowledgeSource.Rumor, 0.6, day,
            "شایعه است که بازیکن به سربازهایم پول داده است.");
        if (Player is not null)
            RelationshipSystem.Adjust(patron, Player, -3);
        patron.Satisfaction = Clamp(patron.Satisfaction - 2, 0, 100);
        events.Add($"خبر پول بازیکن به سربازها به گوش {patron.Name} رسید و از بازیکن بدبین‌تر شد");
    }

    /// <summary>Evening talk: known facts travel between people standing
    /// together. Only facts somebody actually knows can spread.</summary>
    private void EveningRumors(int day, bool drought)
    {
        AssignLocations(day, drought, DayPart.Evening);
        foreach (string factId in new[] { "tool-theft", "bahram-cellar", "soldier-betrayal", "michael-plot", "arman-preaching", "nader-arman-funding", "village-raid" })
        {
            if (EventSystem.Knowers(_people, factId).Count == 0) continue;
            // A silent victim and the thief himself do not spread the
            // theft: rumour starts only once it is said out loud.
            if (factId == "tool-theft"
                && !Events.Events.Any(e => e.KindId == "tool-accusation"))
                continue;
            // Who paid for Arman stays secret while Nader is still his
            // hidden patron; it only becomes talk after a split, a
            // refusal reported to Farhad, or a corruption exposure.
            if (factId == "nader-arman-funding"
                && ArmanStance == 1
                && Nader.ProgressOf("nader-evidence") < 1)
                continue;
            EventSystem.SpreadRumor(_people, factId,
                factId switch
                {
                    "tool-theft" => "می‌گویند کاوه ابزار رستم را دزدیده است.",
                    "bahram-cellar" => "می‌گویند بهرام گندم را زیر خانه‌اش پنهان کرده است.",
                    "michael-plot" => "می‌گویند مایکل برای گرفتن قدرت از پدرش آدم جمع می‌کند.",
                    "arman-preaching" => "می‌گویند آرمان دارد حکومت دینی راه می‌اندازد و پیرو جمع می‌کند.",
                    "nader-arman-funding" => "می‌گویند پول علم شدن آرمان از نادر آمده است.",
                    "village-raid" => "می‌گویند حمله مزدورها کار پول یکی از داخل روستا بوده است.",
                    _ => "می‌گویند یک سرباز مایکل او را ترک کرده است.",
                },
                factId switch
                {
                    "tool-theft" => "شایعه است که کاوه ابزار همه معدن را دزدیده است.",
                    "bahram-cellar" => "شایعه است که بهرام انبار گندم مخفی دارد و نصف روستا را گرسنه نگه داشته است.",
                    "michael-plot" => "شایعه است که مایکل همین شب‌ها پدرش را می‌کشد و کدخدا می‌شود.",
                    "arman-preaching" => "شایعه است که «بندگان خدا»ی آرمان هر که را بی‌دین بدانند از روستا می‌رانند.",
                    "nader-arman-funding" => "شایعه است که نادر آرمان را خریده تا روستا را به اسم دین بچاپد.",
                    "village-raid" => "شایعه است که مزدورها دوباره برمی‌گردند و این بار همه روستا را می‌گیرند.",
                    _ => "شایعه است که سربازهای مایکل یکی‌یکی دارند از او جدا می‌شوند.",
                },
                day, Uniform01);
        }
    }

    /// <summary>
    /// The seven-day acceptance scenario, as a test fixture: the village
    /// is taken to a drought week (day 38) under real pressure — Kaveh
    /// broke with a worn tool, Bahram with wheat already hidden and one
    /// suspicious baker, Michael's soldiers already wavering — then it
    /// lives seven days on its own rules. Nothing after the setup is
    /// scripted; reactions are scored and chancy as in the real game.
    /// With player intervention, the player pays Michael's soldiers,
    /// persuades Bahram to sell more and calms Michael, and the same
    /// week runs again so the two paths can be compared.
    /// </summary>
    public static IReadOnlyList<string> RunWeekScenario(
        bool playerIntervenes, int seed = 42)
    {
        Person? player = playerIntervenes
            ? new Person("player", "بازیکن", 30, Job.Worker, new Traits(50, 50, 50, 50, 50))
            : null;
        var sim = new Simulation(true, seed, player) { PoliticsEnabled = false };
        if (player is not null) Pay(player, sim._byId["farhad"], 20); // 60 -> 40, ledger-safe
        for (int day = 1; day <= 37; day++) sim.StepDay();

        // --- pressure setup (fixture only; outcomes are not scripted) ---
        Person kaveh = sim._byId["kaveh"];
        Person rostam = sim._byId["rostam"];
        Person bahram = sim._byId["bahram"];
        Pay(kaveh, sim._byId["davud"], Math.Max(0, kaveh.Money - 2));
        kaveh.ToolHealth = 25;
        rostam.ToolHealth = 90;
        double hide = Math.Min(4, bahram.InventoryMutable[Good.Wheat]);
        bahram.InventoryMutable[Good.Wheat] -= hide;
        bahram.HiddenWheat += hide;
        EventSystem.Teach(bahram, "bahram-cellar",
            KnowledgeSource.Witnessed, 1, 37, "گندم را خودم زیر خانه پنهان کردم.");
        EventSystem.Teach(sim._byId["yusuf"], "bahram-cellar",
            KnowledgeSource.Suspected, 0.6, 37,
            "گندم بهرام از جایی آمد که معلوم نیست.");
        sim.Events.Schedule(39, "cellar-rumor", 0, "bahram", "yusuf");
        PopulationGroup soldiers = sim.Population.Group("michael-soldiers");
        soldiers.LoyaltyMichael = Math.Clamp(soldiers.LoyaltyMichael, 52, 68);
        soldiers.Satisfaction = Math.Min(soldiers.Satisfaction, 45);
        // Political pressure fixture: Michael already has a circle and
        // backers, Amirhossein is poor enough to be worth buying, and
        // Farhad's soldiers still stand behind him. Who wins, and how,
        // is decided by the politics chain, not by this setup.
        Person michael = sim._byId["michael"];
        Person amir = sim._byId["amirhossein"];
        michael.GoalProgressMutable["supporters"] =
            Math.Max(michael.ProgressOf("supporters"), 2.8);
        Pay(amir, sim._byId["sara"], Math.Max(0, amir.Money - 5));
        amir.Satisfaction = Math.Min(amir.Satisfaction, 44);
        sim.Population.Group("farhad-soldiers").LoyaltyFarhad =
            Math.Clamp(sim.Population.Group("farhad-soldiers").LoyaltyFarhad, 68, 84);

        sim.PoliticsEnabled = true;
        var lines = new List<string>
        {
            playerIntervenes
                ? "=== هفته خشکسالی با دخالت بازیکن (روز ۳۸ تا ۴۴) ==="
                : "=== هفته خشکسالی بدون دخالت بازیکن (روز ۳۸ تا ۴۴) ===",
        };
        if (playerIntervenes && player is not null)
        {
            lines.Add(sim.TryPlayerPayGroup("michael-soldiers", 15, 38).Message);
            sim.PersuadeBahramToSellMore();
            lines.Add(sim.TryPlayerPoliticsChoice("warn", 38, developerView: true).Message);
            lines.Add("بازیکن بهرام را راضی کرد در خشکسالی کمتر احتکار کند و به فرهاد هشدار داد.");
        }
        for (int day = 38; day <= 44; day++)
        {
            DayReport report = sim.StepDay();
            lines.Add($"--- روز {report.Day} | سهمیه نان {report.BreadRation:0.00} | رضایت میانگین {report.MeanSatisfaction:0.0}");
            foreach (string ev in report.Events) lines.Add($"  اتفاق: {ev}");
            foreach (string scene in report.Scenes) lines.Add($"  صحنه: {scene}");
        }
        lines.Add("چه کسی چه می‌داند:");
        foreach (string fact in new[] { "tool-theft", "bahram-cellar", "soldier-betrayal", "michael-plot", "arman-preaching", "nader-arman-funding", "village-raid" })
        {
            IReadOnlyList<Person> knowers = EventSystem.Knowers(sim._people, fact);
            lines.Add($"  {fact}: " + (knowers.Count == 0
                ? "هیچ‌کس"
                : string.Join("، ", knowers.Select(p =>
                    $"{p.Name} ({p.Knowledge[fact].Source}, {p.Knowledge[fact].Confidence:0.0})"))));
        }
        lines.Add("سیاست: " + sim.PoliticsStatusFa());
        lines.Add("نادر و آرمان: " + sim.NaderArmanStatusFa());
        lines.Add($"پایان هفته: سرباز مایکل {soldiers.Count} نفر، وفاداری به مایکل {soldiers.LoyaltyMichael:0}، "
                  + $"گندم پنهان بهرام {bahram.HiddenWheat:0.0}، ابزار کاوه {kaveh.ToolHealth:0}، ابزار رستم {rostam.ToolHealth:0}، "
                  + $"حلقه مایکل {(int)Math.Floor(sim._byId["michael"].ProgressOf("supporters"))} نفر");
        return lines;
    }
}
