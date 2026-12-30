namespace TextGame.Core;

/// <summary>Where presenting evidence in a conversation stands.</summary>
public enum EvidenceStage
{
    None,
    Choosing,
    Done,
    Closed,
}

/// <summary>One way the player may present what they know. Only a
/// source the player honestly holds is enabled: a rumour heard, a
/// witness who told them, or what they saw with their own eyes.
/// Presenting weaker than the truth is allowed — holding the strong
/// card back is a choice — presenting stronger is not.</summary>
public sealed record EvidenceSourceOption(
    int Level,
    string LabelFa,
    string DetailFa,
    bool Enabled,
    string DisabledReasonFa);

/// <summary>One secret the player could lay on the table in front of
/// this person: the accused himself, the ruler, or the other side
/// of the secret. Nothing appears here that the player does not
/// already know.</summary>
public sealed record EvidenceOption(
    string SecretId,
    string TitleFa,
    string AccusedName,
    string TargetRoleFa,
    string DetailFa,
    int MaxLevel,
    int LastLevel,
    IReadOnlyList<EvidenceSourceOption> Sources,
    string BlockedReasonFa);

/// <summary>What the interface may show: the secrets on the table,
/// and after a confrontation the reaction — denial, fear, anger,
/// confession — with what really moved.</summary>
public sealed record EvidenceView(
    EvidenceStage Stage,
    string NpcId,
    string NpcName,
    IReadOnlyList<EvidenceOption> Options,
    string ResultLabelFa,
    string MessageFa,
    string Mood,
    string PaidLabelFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- evidence in dialogue
    // Last gameplay loop: in conversation, the player may lay a
    // secret they truly know on the table — Nader's corruption,
    // Bahram's cellar, Michael's plot, Nader's money to Arman,
    // Kaveh's stolen tool — and choose how to present it: as a
    // rumour heard, as a witness's word, or as proof seen with
    // their own eyes. The source is the player's real knowledge
    // (EventSystem), never invented: weak sources are denied with
    // a grudge, a witness makes the accused half-retreat, proof
    // is the «گرفتمت» moment — a bribe from real coin or hidden
    // wheat, a confession, burned evidence, a threat. Laying it
    // before the ruler is different from laying it before the
    // accused. The same secret cannot be farmed: only a stronger
    // source than last time reopens it, and a denial that later
    // meets stronger proof is remembered as a lie.

    private sealed record SecretDef(
        string Id, string[] Facts, string AccusedId,
        string TitleFa, string ExtraTargetId = "");

    private static readonly SecretDef[] Secrets =
    [
        new("nader-corruption",
            ["nader-corruption", "nader-rent-seeking"], "nader",
            "فساد و رانت نادر"),
        new("bahram-cellar",
            ["bahram-cellar", "bahram-hoarding"], "bahram",
            "احتکار و زیرزمین بهرام"),
        new("michael-plot",
            ["michael-plot", "michael-ambition"], "michael",
            "نقشه مایکل برای قدرت"),
        new("nader-arman-funding",
            ["nader-arman-funding"], "nader",
            "پول نادر به آرمان", ExtraTargetId: "arman"),
        new("tool-theft",
            ["tool-theft"], "kaveh",
            "دزدی ابزار رستم"),
    ];

    /// <summary>How strongly the player holds a secret: 1 rumour or
    /// suspicion, 2 a witness told them, 3 seen with their own
    /// eyes. Zero means they honestly do not know it.</summary>
    private (int Level, double Confidence, string DetailFa)
        SecretKnowledge(SecretDef secret, bool developerView)
    {
        if (developerView) return (3, 0.95, "حالت توسعه‌دهنده: مدرک کامل در دستت است.");
        int bestLevel = 0;
        double bestConfidence = 0;
        string detail = "";
        foreach (string fact in secret.Facts)
        {
            if (!Player!.Knowledge.TryGetValue(fact,
                    out KnowledgeEntry? entry) || entry.Confidence < 0.3)
                continue;
            int level = entry.Source switch
            {
                KnowledgeSource.Witnessed => 3,
                KnowledgeSource.Told => 2,
                _ => 1,
            };
            if (level > bestLevel
                || (level == bestLevel && entry.Confidence > bestConfidence))
            {
                bestLevel = level;
                bestConfidence = entry.Confidence;
                detail = entry.DetailFa;
            }
        }
        return (bestLevel, bestConfidence, detail);
    }

    private static string EvidenceSourceLabelFa(int level) => level switch
    {
        1 => "شایعه شنیده‌ام",
        2 => "شاهد گفته است",
        _ => "خودم دیدم؛ مدرک دارم",
    };

    private static string EvidenceSourceDetailFa(int level) => level switch
    {
        1 => "ارزان و بی‌خطر به نظر می‌رسد، ولی انکارش آسان است و کینه می‌سازد.",
        2 => "شاهد، عقب‌نشینی نصفه می‌آورد؛ باج یا تهدید.",
        _ => "لحظه «گرفتمت»؛ اعتراف، باج واقعی، یا سوختن مدرک و انتقام.",
    };

    private bool EvidenceTargetEligible(SecretDef secret, Person target)
    {
        if (target.Id == secret.AccusedId) return true;
        if (secret.ExtraTargetId.Length > 0
            && target.Id == secret.ExtraTargetId) return true;
        Person? chief = RulingChief;
        return chief is not null && target.Id == chief.Id
               && chief.Id != secret.AccusedId;
    }

    private string EvidenceTargetRoleFa(SecretDef secret, Person target) =>
        target.Id == secret.AccusedId ? "خود متهم"
        : secret.ExtraTargetId == target.Id ? "طرف دیگر راز"
        : "حاکم روستا";

    /// <summary>Secrets the player could present to this person right
    /// now. Empty when they know nothing relevant — no option is
    /// invented and no secret leaks.</summary>
    public EvidenceView EvidenceOptionsFor(string npcId, int currentDay,
        string playerLocationId, bool developerView = false)
    {
        if (Player is null || !_byId.TryGetValue(npcId, out Person? target)
            || !IsActive(target) || target.LocationId != playerLocationId)
            return new EvidenceView(EvidenceStage.Closed, npcId, "",
                [], "", "آن شخص اینجا نیست که مدرکی جلویش بگذاری.",
                "", "");

        var options = new List<EvidenceOption>();
        foreach (SecretDef secret in Secrets)
        {
            if (!EvidenceTargetEligible(secret, target)) continue;
            (int level, _, string detail) =
                SecretKnowledge(secret, developerView);
            if (level == 0) continue;
            int last = (int)target.ProgressOf(
                $"evidence-{secret.Id}-level");
            var sources = new List<EvidenceSourceOption>();
            for (int sourceLevel = 1; sourceLevel <= 3; sourceLevel++)
            {
                bool held = sourceLevel <= level;
                bool fresh = sourceLevel > last;
                sources.Add(new EvidenceSourceOption(
                    sourceLevel,
                    EvidenceSourceLabelFa(sourceLevel),
                    EvidenceSourceDetailFa(sourceLevel),
                    held && fresh,
                    !held
                        ? "این منبع را واقعاً نداری؛ نمی‌شود ساختش."
                        : !fresh
                            ? "با این قدرت قبلاً رو کرده‌ای؛ تکرارش فقط کینه می‌سازد."
                            : ""));
            }
            options.Add(new EvidenceOption(
                secret.Id, secret.TitleFa,
                _byId[secret.AccusedId].Name,
                EvidenceTargetRoleFa(secret, target),
                detail, level, last, sources,
                last >= level
                    ? "حرفت را با قوی‌ترین منبعی که داشتی زده‌ای؛ مدرک قوی‌تر که آمد، دوباره باز می‌شود."
                    : ""));
        }
        return new EvidenceView(
            options.Count > 0 ? EvidenceStage.Choosing : EvidenceStage.None,
            target.Id, target.Name, options, "",
            options.Count > 0
                ? "کارتت را روی میز بگذار؛ با چه منبعی رو می‌کنی؟"
                : "",
            "", "");
    }

    /// <summary>Lays one secret on the table at one source strength.
    /// The reaction follows the source, the person and the grudge
    /// already between you; money and wheat move through the real
    /// ledger, and the accused is warier, poorer or more hostile
    /// afterwards — never unchanged.</summary>
    public EvidenceView ConfrontEvidence(string npcId, string secretId,
        int level, int currentDay, string playerLocationId,
        DayPart part, bool developerView = false)
    {
        EvidenceView Closed(string message) => new(
            EvidenceStage.Closed, npcId, "", [], "", message, "", "");
        if (Player is null) return Closed("بازیکنی در این شبیه‌سازی نیست.");
        SecretDef? secret = Secrets.FirstOrDefault(s => s.Id == secretId);
        if (secret is null
            || !_byId.TryGetValue(npcId, out Person? target)
            || !IsActive(target) || target.LocationId != playerLocationId
            || !EvidenceTargetEligible(secret, target))
            return Closed("اینجا و پیش این شخص، این مدرک جایی ندارد.");

        (int heldLevel, double confidence, _) =
            SecretKnowledge(secret, developerView);
        if (heldLevel == 0)
            return Closed("این راز را واقعاً نمی‌دانی که رو کنی؛ حدس، مدرک نیست.");
        if (level < 1 || level > heldLevel)
            return Closed("منبعی قوی‌تر از آنچه داری نمی‌شود ساخت؛ فقط همان که واقعاً داری.");
        int last = (int)target.ProgressOf($"evidence-{secret.Id}-level");
        if (level <= last)
            return Closed("با این قدرت قبلاً رو کرده‌ای؛ تکرارش چیزی نمی‌آورد جز کینه. مدرک قوی‌تر بیاور.");

        Person accused = _byId[secret.AccusedId];
        bool lieExposed = target.ProgressOf(
            $"evidence-{secret.Id}-denied") > 0;
        target.GoalProgressMutable[$"evidence-{secret.Id}-level"] = level;
        target.GoalProgressMutable[$"evidence-{secret.Id}-day"] = currentDay;
        EventSystem.Teach(accused, $"player-accused-{secret.Id}",
            KnowledgeSource.Witnessed, 0.9, currentDay,
            $"بازیکن راز «{secret.TitleFa}» را رو کرد.");

        EvidenceView result = target.Id == secret.AccusedId
            ? ConfrontAccused(secret, accused, level, confidence,
                lieExposed, currentDay, playerLocationId, part)
            : secret.ExtraTargetId == target.Id
                ? ConfrontOtherSide(secret, target, accused, level,
                    lieExposed, currentDay, playerLocationId, part)
                : ConfrontRuler(secret, target, accused, level,
                    confidence, lieExposed, currentDay,
                    playerLocationId, part);

        if (lieExposed && level > 1)
        {
            RelationshipSystem.Remember(target, currentDay,
                $"انکارم سر «{secret.TitleFa}» با مدرک قوی‌تر بازیکن لو رفت؛ دروغم یادش ماند.");
            result = result with
            {
                MessageFa = result.MessageFa
                    + " انکار قبلی‌اش هم حالا دروغ از آب درآمد و خودش هم می‌داند که می‌دانی.",
            };
        }
        RecordEvent($"evidence-{secret.Id}", currentDay, playerLocationId,
            "player", target.Id, result.MessageFa, part: part);
        return result;
    }

    private void MarkWary(Person accused, int currentDay, int days)
    {
        accused.GoalProgressMutable["evidence-wary-until"] =
            Math.Max(accused.ProgressOf("evidence-wary-until"),
                currentDay + days);
    }

    private EvidenceView ConfrontAccused(SecretDef secret, Person accused,
        int level, double confidence, bool lieExposed, int currentDay,
        string locationId, DayPart part)
    {
        EvidenceView Done(string label, string message, string mood,
            string paid = "") => new(EvidenceStage.Done, accused.Id,
            accused.Name, [], label, message, mood, paid);

        if (level == 1)
        {
            accused.GoalProgressMutable[$"evidence-{secret.Id}-denied"] = 1;
            RelationshipSystem.Adjust(accused, Player!, -5);
            accused.GrudgesMutable[Player!.Id] = Clamp(
                RelationshipSystem.GrudgeOf(accused, Player.Id)
                + 6 + accused.Temperament.Pride / 12.0, 0, 100);
            MarkWary(accused, currentDay, 7);
            RelationshipSystem.Remember(accused, currentDay,
                $"بازیکن با شایعه سراغم آمد: «{secret.TitleFa}». انکار کردم، ولی چشمش دنبالم است.");
            string denial = accused.Id switch
            {
                "nader" => "نادر خندید و دفترش را بست: «شایعه؟ بازار پر از حرف مفت است. مدرک داری بیاور، نداری وقت من را نگیر.»",
                "bahram" => "بهرام رنگش پرید ولی زود خودش را جمع کرد: «زیرزمین؟ خانه من انبار ندارد. مردم از گرسنگی حرف می‌زنند.»",
                "michael" => "مایکل از بالا نگاهت کرد: «تو غریبه‌ای و شایعه جمع می‌کنی؟ مراقب زبانت باش.»",
                "kaveh" => "کاوه دستپاچه شد: «من؟ ابزار رستم؟ نه... من آن روز معدن نبودم.»",
                _ => $"{accused.Name} انکار کرد: «حرف مردم مدرک نمی‌شود.»",
            };
            return Done("انکار کرد", denial
                + " شایعه به جایی نرسید، ولی حالا محتاط‌تر است و کینه‌ات را گرفت.",
                "denial");
        }

        int settledLevel = (int)accused.ProgressOf(
            $"evidence-{secret.Id}-settled-level");
        double scale = 0.8 + accused.Traits.Greed / 250.0
            + (lieExposed ? 0.25 : 0);

        switch (accused.Id)
        {
            case "michael":
            {
                // Michael does not buy silence; pride answers proof
                // with contempt and a marked enemy.
                accused.GoalProgressMutable[
                    $"evidence-{secret.Id}-denied"] = 1;
                RelationshipSystem.Adjust(accused, Player!, -10 - level * 4);
                accused.GrudgesMutable[Player!.Id] = Clamp(
                    RelationshipSystem.GrudgeOf(accused, Player.Id)
                    + 10 + level * 5, 0, 100);
                accused.GoalProgressMutable["michael-enemy-player-day"] =
                    currentDay;
                MarkWary(accused, currentDay, 14);
                RelationshipSystem.Remember(accused, currentDay,
                    level == 3
                        ? "بازیکن مدرک نقشه‌ام را رو کرد؛ این غریبه دشمن من است."
                        : "بازیکن شاهد آورد و از نقشه‌ام گفت؛ باید مراقبش باشم.");
                return Done(
                    level == 3 ? "گرفتمت؛ ولی تهدید کرد" : "تهدید و تحقیر",
                    level == 3
                        ? "رنگ مایکل پرید، ولی عقب ننشست: «هرچه دیده‌ای، پیش خودت نگه دار. روستا مال کسی است که جرئت دارد، نه غریبه‌ای که جاسوسی می‌کند.» از امروز دشمنش هستی."
                        : "مایکل شاهدت را مسخره کرد: «شاهد؟ بیاورش جلوی پدرم بگوید.» ولی چشمش دنبالت ماند.",
                    "anger");
            }
            case "bahram":
            {
                double want = (level == 3 ? 7 : 3) * scale;
                double already = settledLevel >= 2 ? 3 * scale : 0;
                double qty = Math.Min(Math.Max(0, want - already),
                    accused.HiddenWheat + accused.InventoryMutable[Good.Wheat]);
                double fromHidden = Math.Min(qty, accused.HiddenWheat);
                accused.HiddenWheat -= fromHidden;
                accused.InventoryMutable[Good.Wheat] -= qty - fromHidden;
                Player!.InventoryMutable[Good.Wheat] += qty;
                accused.Suspicion = Clamp(accused.Suspicion + 0.12, 0, 1);
                accused.GoalProgressMutable[
                    $"evidence-{secret.Id}-settled-level"] = level;
                RelationshipSystem.Adjust(accused, Player!, -7);
                accused.GrudgesMutable[Player.Id] = Clamp(
                    RelationshipSystem.GrudgeOf(accused, Player.Id) + 10,
                    0, 100);
                MarkWary(accused, currentDay, 14);
                RelationshipSystem.Remember(accused, currentDay,
                    "بازیکن زیرزمینم را رو کرد و گندم گرفت تا ساکت بماند.");
                return Done(
                    level == 3 ? "گرفتمت؛ باج گندم داد" : "عقب نشست و باج داد",
                    level == 3
                        ? $"بهرام در زیرزمین را که دیدی، دیگر انکار نکرد: «بگیر و ساکت بمان. مردم بفهمند، من تمامم.» {qty:0.0} واحد گندم از زیرزمینش به تو رسید."
                        : $"بهرام شاهد را که شنید، دستش لرزید: «این گندم را بگیر و حرفش را نزن.» {qty:0.0} واحد گندم داد.",
                    "fear", $"{qty:0.0} واحد گندم از بهرام گرفتی");
            }
            case "kaveh":
            {
                double want = (level == 3 ? 8 : 4) * scale;
                double already = settledLevel >= 2 ? 4 * scale : 0;
                double paid = Pay(accused, Player!,
                    Math.Max(0, want - already));
                if (level == 3 && _byId.TryGetValue("rostam",
                        out Person? rostam))
                    rostam.ToolHealth = Clamp(rostam.ToolHealth + 10, 0, 100);
                accused.GoalProgressMutable[
                    $"evidence-{secret.Id}-settled-level"] = level;
                RelationshipSystem.Adjust(accused, Player!, -4);
                MarkWary(accused, currentDay, 10);
                RelationshipSystem.Remember(accused, currentDay,
                    "بازیکن دزدی ابزار را رو کرد؛ اعتراف کردم و پول دادم.");
                return Done(
                    level == 3 ? "گرفتمت؛ اعتراف کرد" : "نیمه اعتراف و باج",
                    level == 3
                        ? $"کاوه سرش را پایین انداخت: «ابزار را من برداشتم. این پول را بگیر، به رستم نگو.» {paid:0.0} سکه داد و ابزار رستم هم به دستش برگشت."
                        : $"کاوه شاهد را که شنید، رنگش پرید و {paid:0.0} سکه جلویت گذاشت: «ساکت بمان، جبران می‌کنم.»",
                    "confession", $"{paid:0.0} سکه از کاوه گرفتی");
            }
            default: // nader: denial, then coin, then burned paper
            {
                double want = (level == 3 ? 18 : 8) * scale;
                double already = settledLevel >= 2 ? 8 * scale : 0;
                double paid = Pay(accused, Player!,
                    Math.Max(0, want - already));
                accused.GoalProgressMutable[
                    $"evidence-{secret.Id}-settled-level"] = level;
                if (level == 3)
                {
                    accused.GoalProgressMutable[
                        $"evidence-{secret.Id}-burned-day"] = currentDay;
                    RelationshipSystem.RecordBetrayal(accused, Player!, 1.0,
                        currentDay,
                        "مدرک فسادم را رو کرد و باج گرفت؛ دفترم را سوزاندم.");
                }
                else
                {
                    RelationshipSystem.Adjust(accused, Player!, -7);
                    accused.GrudgesMutable[Player!.Id] = Clamp(
                        RelationshipSystem.GrudgeOf(accused, Player.Id) + 10,
                        0, 100);
                }
                MarkWary(accused, currentDay, 14);
                RelationshipSystem.Remember(accused, currentDay,
                    level == 3
                        ? "بازیکن مدرک را رو کرد؛ پول دادم و دفتر را سوزاندم. انتقامش می‌ماند."
                        : "بازیکن شاهد آورد؛ پول دادم تا ساکت بماند.");
                return Done(
                    level == 3 ? "گرفتمت؛ باج داد و مدرک را سوزاند"
                        : "عقب نشست و باج داد",
                    level == 3
                        ? $"نادر مدرک را دید، ساکت شد، {paid:0.0} سکه شمرد و کاغذها را در آتش انداخت: «این پول دهانت را می‌بندد. دفعه بعد مدرکی نیست.» کینه‌اش ماند."
                        : $"نادر شاهد را که شنید، لبخندش خشک شد: «این {paid:0.0} سکه را بگیر و این حرف همین‌جا تمام شود.»",
                    level == 3 ? "anger" : "fear",
                    $"{paid:0.0} سکه از نادر گرفتی");
            }
        }
    }

    private EvidenceView ConfrontOtherSide(SecretDef secret, Person target,
        Person accused, int level, bool lieExposed, int currentDay,
        string locationId, DayPart part)
    {
        // Arman took Nader's money: faith answers differently from
        // greed — shame and confession, not a purchased silence.
        EvidenceView Done(string label, string message, string mood,
            string paid = "") => new(EvidenceStage.Done, target.Id,
            target.Name, [], label, message, mood, paid);
        if (level == 1)
        {
            target.GoalProgressMutable[$"evidence-{secret.Id}-denied"] = 1;
            RelationshipSystem.Adjust(target, Player!, -6);
            target.GrudgesMutable[Player!.Id] = Clamp(
                RelationshipSystem.GrudgeOf(target, Player.Id) + 8, 0, 100);
            RelationshipSystem.Remember(target, currentDay,
                "بازیکن با شایعه پول نادر سراغم آمد؛ انکار کردم.");
            return Done("انکار کرد و دلخور شد",
                "آرمان سرخ شد: «من پول حرام نمی‌گیرم. شایعه را به خانه من نیاور.»",
                "denial");
        }
        double paid = Pay(target, Player!, level == 3 ? 10 : 6);
        RelationshipSystem.Adjust(target, Player!, level == 3 ? 6 : 3);
        RelationshipSystem.AdjustTrust(target, Player!.Id, 6);
        target.GoalProgressMutable[$"evidence-{secret.Id}-settled-level"] =
            level;
        RelationshipSystem.Remember(target, currentDay,
            "بازیکن پول نادر را رو کرد؛ اعتراف کردم و برگرداندم.");
        EventSystem.Teach(accused, $"player-accused-{secret.Id}",
            KnowledgeSource.Told, 0.8, currentDay,
            "آرمان پول را برگرداند؛ بازیکن راز را می‌داند.");
        return Done(
            level == 3 ? "گرفتمت؛ اعتراف کرد" : "اعتراف نصفه",
            level == 3
                ? $"آرمان مدرک را دید و سرش را پایین انداخت: «پول نادر را گرفتم و خودم را فروختم. این {paid:0.0} سکه را بگیر، به گرسنه‌ها برسان.»"
                : $"آرمان شاهد را که شنید، ساکت شد: «قسمتی از حرفت درست است.» {paid:0.0} سکه برگرداند.",
            "confession", $"{paid:0.0} سکه از آرمان برگشت");
    }

    private EvidenceView ConfrontRuler(SecretDef secret, Person chief,
        Person accused, int level, double confidence, bool lieExposed,
        int currentDay, string locationId, DayPart part)
    {
        EvidenceView Done(string label, string message, string mood,
            string paid = "") => new(EvidenceStage.Done, chief.Id,
            chief.Name, [], label, message, mood, paid);

        if (level == 1)
        {
            chief.GoalProgressMutable[$"evidence-{secret.Id}-denied"] = 1;
            RelationshipSystem.Adjust(chief, Player!, -3);
            EventSystem.Teach(chief, secret.Facts[0],
                KnowledgeSource.Suspected, 0.4, currentDay,
                $"بازیکن شایعه «{secret.TitleFa}» را آورد.");
            accused.GrudgesMutable[Player!.Id] = Clamp(
                RelationshipSystem.GrudgeOf(accused, Player.Id) + 4, 0, 100);
            MarkWary(accused, currentDay, 7);
            RelationshipSystem.Remember(chief, currentDay,
                $"بازیکن با شایعه «{secret.TitleFa}» آمد؛ مدرک خواست.");
            return Done("حاکم رد کرد",
                $"{chief.Name} حرفت را شنید و گفت: «با شایعه نمی‌شود کسی را گرفت. شاهد یا مدرک بیاور.» خبرش به {accused.Name} هم می‌رسد؛ محتاط‌تر می‌شود.",
                "dismissal");
        }

        if (level == 2)
        {
            EventSystem.Teach(chief, secret.Facts[0],
                KnowledgeSource.Told, 0.7, currentDay,
                $"شاهد بازیکن از «{secret.TitleFa}» گفت.");
            chief.GoalProgressMutable["legitimacy"] = Clamp(
                LegitimacyOf(chief) + 2, 0, 100);
            accused.GrudgesMutable[Player!.Id] = Clamp(
                RelationshipSystem.GrudgeOf(accused, Player.Id) + 8, 0, 100);
            MarkWary(accused, currentDay, 10);
            RelationshipSystem.Remember(chief, currentDay,
                $"شاهد بازیکن «{secret.TitleFa}» را گفت؛ دستور تحقیق دادم.");
            RelationshipSystem.Remember(accused, currentDay,
                "بازیکن شاهد پیش حاکم برد؛ زیر نظر رفتم.");
            return Done("حاکم تحقیق را شروع کرد",
                $"{chief.Name} شاهد را جدی گرفت: «تحقیق می‌کنم. {accused.Name} از امروز زیر چشم من است.» مشروعیتش هم جان گرفت.",
                "action");
        }

        // Proof before the ruler: the village acts.
        EventSystem.Teach(chief, secret.Facts[0],
            KnowledgeSource.Witnessed, 0.9, currentDay,
            $"بازیکن مدرک «{secret.TitleFa}» را رو کرد.");
        chief.GoalProgressMutable["legitimacy"] = Clamp(
            LegitimacyOf(chief) + 5, 0, 100);
        RelationshipSystem.Adjust(chief, Player!, 5);
        accused.GoalProgressMutable[$"evidence-{secret.Id}-settled-level"] = 3;
        MarkWary(accused, currentDay, 21);
        string outcome;
        string paidLabel = "";
        switch (accused.Id)
        {
            case "bahram":
            {
                double seized = Math.Min(8, accused.HiddenWheat);
                accused.HiddenWheat -= seized;
                Person baker = RoleHolder(Job.Baker) ?? _byId["yusuf"];
                baker.InventoryMutable[Good.Wheat] += seized;
                accused.Suspicion = Clamp(accused.Suspicion + 0.3, 0, 1);
                outcome = $"{chief.Name} در زیرزمین را باز کرد و {seized:0.0} واحد گندم احتکارشده به نانوایی رسید.";
                paidLabel = $"{seized:0.0} واحد گندم به نانوایی رسید";
                break;
            }
            case "michael":
                outcome =
                    $"{chief.Name} مدرک نقشه پسرش را دید و رنگش پرید؛ مایکل از امروز زیر نظر پدر است و مشروعیت حاکم جان گرفت.";
                break;
            case "kaveh":
            {
                double fine = Pay(accused, _byId["rostam"],
                    Math.Min(6, accused.Money));
                _byId["rostam"].ToolHealth = Clamp(
                    _byId["rostam"].ToolHealth + 10, 0, 100);
                outcome =
                    $"{chief.Name} کاوه را جریمه کرد و {fine:0.0} سکه به رستم رسید؛ ابزار هم برگشت.";
                paidLabel = $"{fine:0.0} سکه جریمه به رستم رسید";
                break;
            }
            default: // nader fined into the treasury
            {
                double fine = Pay(accused, chief,
                    Math.Min(20, accused.Money * 0.15 + 5));
                outcome =
                    $"{chief.Name} دفتر نادر را باز کرد و {fine:0.0} سکه جریمه به خزانه رفت.";
                paidLabel = $"{fine:0.0} سکه جریمه به خزانه رفت";
                break;
            }
        }
        RelationshipSystem.RecordBetrayal(accused, Player!, 1.0,
            currentDay, $"مدرک «{secret.TitleFa}» را پیش حاکم رو کرد.");
        EventSystem.SpreadRumor(_people, secret.Facts[0],
            $"حاکم مدرک «{secret.TitleFa}» را دید و اقدام کرد.",
            $"می‌گویند حاکم سر «{secret.TitleFa}» کاری کرده است.",
            currentDay, Uniform01);
        return Done("گرفتمت؛ حاکم اقدام کرد",
            outcome + $" {accused.Name} این را فراموش نمی‌کند.",
            "action", paidLabel);
    }
}
