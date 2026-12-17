namespace TextGame.Core;

/// <summary>One choice the player can pick in a conversation.</summary>
public sealed record DialogueChoice(string Id, string Text);

/// <summary>What an NPC says, and the choices offered to the player.</summary>
public sealed record DialogueScene(Person Npc, string Opening, IReadOnlyList<DialogueChoice> Choices);

/// <summary>
/// Talking to villagers. The words themselves live in editable text
/// files (content/dialogues/, one per character plus common.txt) so the
/// writer owns the story; this class only reads those files, checks
/// their conditions against the living world, and executes their
/// effects: relationship, money, information, memory, a commitment, an
/// NPC changing a decision, or a village-level economic/political effect.
///
/// Like real life, some people ignore you. Whether an NPC listens comes
/// from their character and situation (greed, ambition, caution, how
/// social they are, how they feel about you), never from a blind dice
/// roll. When they ignore you, the game says so honestly, the choice
/// changes nothing, and they still remember that you asked.
/// </summary>
public static class Dialogue
{
    public static string JobLabel(Job job) => job switch
    {
        Job.Farmer => "کشاورز",
        Job.Baker => "نانوا",
        Job.Miner => "معدن‌کار",
        Job.Blacksmith => "آهنگر",
        Job.Trader => "تاجر",
        Job.Chief => "کدخدا",
        Job.ChiefSon => "پسر کدخدا",
        Job.Worker => "کارگر روزمزد",
        Job.Repairer => "تعمیرکار",
        Job.Unemployed => "بیکار",
        _ => "بازیکن",
    };

    /// <summary>
    /// For front-ends without a file system (the web window): hand the
    /// core the narrative texts directly. They still come from the same
    /// editable content/ files; the front-end only carries them in.
    /// Keys are character ids plus "common"; story is intro.txt's text.
    /// </summary>
    public static void UseContentTexts(
        IReadOnlyDictionary<string, string> dialogueTexts, string storyText) =>
        DialogueContent.UseTexts(dialogueTexts, storyText);

    /// <summary>Loads and checks every dialogue file; called at game start.</summary>
    internal static void ValidateContent(GameSession session) =>
        DialogueContent.Load().ValidatePeople(session.People);

    /// <summary>
    /// A narrative section from content/story/intro.txt (opening, farewell,
    /// day-boundary notes), with its effects applied. The writer owns
    /// these words; menu labels and numbers stay in code.
    /// </summary>
    public static string StoryText(GameSession session, string sectionName)
    {
        DialogueContent content = DialogueContent.Load();
        DialogueSection section = content.Story.Named(sectionName).FirstOrDefault()
            ?? throw new DialogueContentException(
                $"در فایل content/story/intro.txt بخش [{sectionName}] پیدا نشد.");
        return ApplySection(session, session.Player, content.Story, section);
    }

    /// <summary>
    /// Why a conversation cannot happen right now, or null when it can.
    /// Talking is only possible face to face: the core enforces this
    /// itself, so no front-end (console, web, desktop) can talk to a
    /// villager who is somewhere else. A refused talk counts for
    /// nothing: no memory, no relationship, no investigation.
    /// </summary>
    private static string? TalkRefusal(GameSession session, Person npc)
    {
        if (session.PlayerDown)
            return "بیهوشی و نمی‌توانی با کسی حرف بزنی.";
        if (npc.LocationId == session.PlayerLocationId)
            return null;
        string where = Locations.All.FirstOrDefault(l => l.Id == npc.LocationId)?.Name
                       ?? "جای دیگری";
        return $"{npc.Name} اینجا نیست؛ الان در {where} است. " +
               "برای حرف زدن باید از جاده به همان مکان بروی.";
    }

    private static Person FindNpc(GameSession session, string npcId) =>
        session.People.FirstOrDefault(p => p.Id == npcId)
        ?? throw new ArgumentException($"شخصیت ناشناخته: {npcId}");

    public static DialogueScene Start(GameSession session, string npcId)
    {
        Person npc = FindNpc(session, npcId);
        if (TalkRefusal(session, npc) is { } refusal)
            return new DialogueScene(npc, refusal, [new DialogueChoice("leave", "برگشت")]);
        DialogueContent content = DialogueContent.Load();
        DialogueFile file = PersonFile(content, npc);

        var choices = content.MergedChoices(file)
            .Where(choice => choice.Conditions.All(c => ConditionHolds(session, npc, c)))
            .Select(choice => new DialogueChoice(choice.Id, Render(session, npc, choice.Text)))
            .ToList();

        string greeting = PickSection(session, npc, file, content, "سلام")
            ?? throw MissingSection(npc, "سلام");
        string situation = PickSection(session, npc, file, content, "وضعیت")
            ?? throw MissingSection(npc, "وضعیت");

        // Conversation memory: this visit counts, and a finished promise
        // is brought up once, in this greeting, not silently forgotten.
        if (npc.LastTalkDay == session.CurrentDay) npc.TalksToday++;
        else { npc.LastTalkDay = session.CurrentDay; npc.TalksToday = 1; }
        npc.TalkCount++;
        if (session.Commitment is { } commitment && commitment.GiverId == npc.Id &&
            commitment.Status != CommitmentStatus.Active)
            commitment.Confronted = true;
        return new DialogueScene(npc, $"{greeting}\n{situation}", choices);
    }

    public static string Choose(GameSession session, string npcId, string choiceId)
    {
        Person npc = FindNpc(session, npcId);
        if (TalkRefusal(session, npc) is { } refusal)
            return refusal;
        DialogueContent content = DialogueContent.Load();
        DialogueFile file = PersonFile(content, npc);

        bool knownChoice = content.MergedChoices(file).Any(c => c.Id == choiceId);
        DialogueSection? section = knownChoice
            ? PickSectionRaw(session, npc, file, content, $"پاسخ: {choiceId}")
            : content.Common.Named("انتخاب-ناشناخته").FirstOrDefault();
        if (section is null)
            throw MissingSection(npc, $"پاسخ: {choiceId}");

        string result = ApplySection(session, npc, file, section);
        if (choiceId != "leave")
        {
            DialogueSection record = content.Common.Named("ثبت-گفتگو").First();
            ApplySection(session, npc, file, record);
        }
        return result;
    }

    // ------------------------------------------------------- commitment text

    /// <summary>Title/description/target/deadline of a promise, from [قول].</summary>
    internal static (string Title, string Description, double Target, int DeadlineDays)
        CommitmentDefinition(Person giver)
    {
        DialogueFile file = PersonFile(DialogueContent.Load(), giver);
        DialogueSection section = file.Named("قول").FirstOrDefault()
            ?? throw MissingSection(giver, "قول");
        string Field(string key) => section.Fields.TryGetValue(key, out string? value)
            ? value
            : throw new DialogueContentException(
                $"در بخش [قول] فایل {giver.Id}.txt خط «{key}:» نیست.");
        return (Field("عنوان"), Field("توضیح"),
            DialogueContent.ParseNumber(Field("هدف"), section.Source),
            (int)DialogueContent.ParseNumber(Field("مهلت"), section.Source));
    }

    internal static string CommitmentProgress(GameSession session, Commitment commitment)
    {
        Person giver = session.PersonById(commitment.GiverId);
        DialogueFile file = PersonFile(DialogueContent.Load(), giver);
        DialogueSection section = file.Named("قول-پیشرفت").FirstOrDefault()
            ?? throw MissingSection(giver, "قول-پیشرفت");
        return Render(session, giver, string.Join("\n", section.TextLines),
            CommitmentPlaceholders(commitment));
    }

    internal static string CommitmentDone(GameSession session, Commitment commitment)
    {
        Person giver = session.PersonById(commitment.GiverId);
        DialogueFile file = PersonFile(DialogueContent.Load(), giver);
        DialogueSection section = file.Named("قول-انجام-شد").FirstOrDefault()
            ?? throw MissingSection(giver, "قول-انجام-شد");
        var extra = CommitmentPlaceholders(commitment);
        extra["جایزه"] = giver.InventoryMutable[Good.Bread] >= 1 &&
                         file.Named("قول-جایزه").FirstOrDefault() is { } reward
            ? Render(session, giver, string.Join("\n", reward.TextLines), extra)
            : "";
        return ApplySection(session, giver, file, section, extra).TrimEnd();
    }

    internal static string CommitmentFailed(GameSession session, Commitment commitment, int memoryDay)
    {
        Person giver = session.PersonById(commitment.GiverId);
        DialogueFile file = PersonFile(DialogueContent.Load(), giver);
        DialogueSection section = file.Named("قول-انجام-نشد").FirstOrDefault()
            ?? throw MissingSection(giver, "قول-انجام-نشد");
        return ApplySection(session, giver, file, section,
            CommitmentPlaceholders(commitment), memoryDay);
    }

    private static Dictionary<string, string> CommitmentPlaceholders(Commitment commitment) => new()
    {
        ["عنوان-تعهد"] = commitment.Title,
        ["پیشرفت"] = Math.Min(commitment.Progress, commitment.Target).ToString("0.0"),
        ["هدف"] = commitment.Target.ToString("0.0"),
        ["مهلت"] = commitment.DeadlineDay.ToString(),
    };

    // ------------------------------------------------------------- internals

    private static DialogueFile PersonFile(DialogueContent content, Person npc) =>
        content.People.TryGetValue(npc.Id, out DialogueFile? file)
            ? file
            : throw new DialogueContentException(
                $"فایل دیالوگ {npc.Name} پیدا نشد: content/dialogues/{npc.Id}.txt — " +
                "هر شخصیت باید فایل خودش را داشته باشد.");

    private static DialogueContentException MissingSection(Person npc, string name) => new(
        $"برای گفتگو با {npc.Name} بخش [{name}] پیدا نشد؛ " +
        $"آن را در {npc.Id}.txt یا common.txt بنویس (یا شرط‌هایش را بررسی کن).");

    /// <summary>First section whose conditions hold: person's file, then common.</summary>
    private static DialogueSection? PickSectionRaw(
        GameSession session, Person npc, DialogueFile file, DialogueContent content, string name) =>
        file.Named(name).Concat(content.Common.Named(name))
            .FirstOrDefault(s => s.Conditions.All(c => ConditionHolds(session, npc, c)));

    private static string? PickSection(
        GameSession session, Person npc, DialogueFile file, DialogueContent content, string name) =>
        PickSectionRaw(session, npc, file, content, name) is { } section
            ? Render(session, npc, string.Join("\n", section.TextLines))
            : null;

    /// <summary>
    /// Executes a section's effects in written order, then renders its
    /// text (so {پول-بازیکن} and friends show the state after the effect).
    /// </summary>
    private static string ApplySection(
        GameSession session, Person npc, DialogueFile file, DialogueSection section,
        Dictionary<string, string>? extra = null, int? memoryDay = null)
    {
        double moneyCost = section.Effects
            .Where(e => e.Kind == "پول" && e.Number < 0).Sum(e => -e.Number);
        double moneyGain = section.Effects
            .Where(e => e.Kind == "پول" && e.Number > 0).Sum(e => e.Number);
        if (session.Player.Money < moneyCost || npc.Money < moneyGain)
        {
            DialogueSection fallback = DialogueContent.Load().Common
                .Named("پول-کافی-نیست").First();
            return Render(session, npc, string.Join("\n", fallback.TextLines), extra);
        }

        foreach (DialogueEffect effect in section.Effects)
            ApplyEffect(session, npc, file, effect, extra, memoryDay);
        return Render(session, npc, string.Join("\n", section.TextLines), extra);
    }

    private static void ApplyEffect(
        GameSession session, Person npc, DialogueFile file, DialogueEffect effect,
        Dictionary<string, string>? extra, int? memoryDay)
    {
        Person player = session.Player;
        int day = memoryDay ?? session.CurrentDay;
        switch (effect.Kind)
        {
            case "رابطه":
                Person other = effect.Arg.Length == 0 ? npc : session.PersonById(effect.Arg);
                RelationshipSystem.Adjust(player, other, effect.Number);
                break;
            case "رابطه-هدیه":
                RelationshipSystem.Adjust(player, npc, GiftRelationshipGain(npc));
                break;
            case "پول":
                bool moved = effect.Number < 0
                    ? session.Simulation.TryPlayerGiveMoney(npc, -effect.Number)
                    : session.Simulation.TryNpcGiveMoney(npc, effect.Number);
                if (!moved)
                    throw new DialogueContentException(
                        $"{effect.Source}: جابه‌جایی پول انجام نشد؛ موجودی کافی نیست.");
                break;
            case "رضایت":
                Person target = effect.Arg == "بازیکن" ? player : npc;
                target.Satisfaction = Math.Clamp(target.Satisfaction + effect.Number, 0, 100);
                break;
            case "خاطره او":
                RelationshipSystem.Remember(npc, day, Render(session, npc, effect.Text, extra));
                break;
            case "خاطره بازیکن":
                RelationshipSystem.Remember(player, day, Render(session, npc, effect.Text, extra));
                break;
            case "دفتر":
                session.Log(Render(session, npc, effect.Text, extra));
                break;
            case "تصمیم":
                switch (effect.Arg)
                {
                    case "بهرام-کمتر-احتکار": session.Simulation.PersuadeBahramToSellMore(); break;
                    case "مایکل-سکوت": session.Simulation.CalmMichaelUntil(session.CurrentDay + 10); break;
                    case "واردات-زودتر": session.Simulation.ChiefImportsEarlier(); break;
                }
                break;
            case "انجام‌شده":
                session.MarkDone(effect.Arg);
                break;
            case "نان-مهمان":
                npc.InventoryMutable[Good.Bread] -= 1;
                player.InventoryMutable[Good.Bread] += 1;
                break;
            case "نان-مهمان-اگر-دارد":
                if (npc.InventoryMutable[Good.Bread] >= 1)
                {
                    npc.InventoryMutable[Good.Bread] -= 1;
                    player.InventoryMutable[Good.Bread] += 1;
                }
                break;
            case "کشف-پول":
                session.RevealMoney(npc);
                break;
            case "قول":
                var (title, description, target2, deadlineDays) = CommitmentDefinition(npc);
                int deadline = session.CurrentDay + deadlineDays;
                var commitment = new Commitment
                {
                    GiverId = npc.Id,
                    Title = title,
                    Description = description,
                    Target = target2,
                    DeadlineDay = deadline,
                };
                session.StartCommitment(commitment);
                break;
            default:
                throw new DialogueContentException(
                    $"{effect.Source}: پیامد «{effect.Kind}» شناخته نشد.");
        }
    }

    private static double GiftRelationshipGain(Person npc) =>
        npc.Traits.Ambition >= 90 ? -2
        : npc.Traits.Greed >= 75 ? 3
        : npc.Traits.Social >= 80 ? 6
        : npc.Traits.Caution >= 75 ? 2
        : 4;

    private static bool IgnoresPlayer(GameSession session, Person npc)
    {
        double relationship = RelationshipSystem.Get(session.Player, npc.Id);
        return (npc.Traits.Social < 45 && relationship < 10) || npc.Satisfaction < 35;
    }

    /// <summary>Controlled variety: same seed, same day, same talk -> same variant.</summary>
    private static int Variation(GameSession session, Person npc)
    {
        int hash = 42;
        foreach (char c in npc.Id) hash = hash * 31 + c;
        hash = hash * 31 + session.CurrentDay;
        hash = hash * 31 + npc.TalkCount;
        return (hash & 1) == 0 ? 0 : 1;
    }

    private static bool ConditionHolds(GameSession session, Person npc, DialogueCondition condition) =>
        condition.Alternatives.Any(alt => AlternativeHolds(session, npc, alt));

    private static bool AlternativeHolds(GameSession session, Person npc, string alt)
    {
        bool drought = session.CurrentDay is >= 31 and <= 60;
        switch (alt)
        {
            case "همیشه": return true;
            case "خشکسالی": return drought;
            case "آرام": return !drought;
            case "گوش-می‌دهد": return !IgnoresPlayer(session, npc);
            case "نادیده-می‌گیرد": return IgnoresPlayer(session, npc);
            case "نان-دارد": return npc.InventoryMutable[Good.Bread] >= 1;
            case "نان-ندارد": return npc.InventoryMutable[Good.Bread] < 1;
            case "تعهد-دارد": return session.Commitment is not null;
            case "تعهد-ندارد": return session.Commitment is null;
            case "دیدار-اول": return npc.TalkCount == 0;
            case "دیدار-تکراری": return npc.TalkCount > 0;
            case "امروز-حرف-زدیم":
                return npc.LastTalkDay == session.CurrentDay && npc.TalksToday > 0;
            case "قول-شکسته-تازه":
                return session.Commitment is { Status: CommitmentStatus.Failed, Confronted: false } failed
                       && failed.GiverId == npc.Id;
            case "قول-انجام‌شده-تازه":
                return session.Commitment is { Status: CommitmentStatus.Done, Confronted: false } done
                       && done.GiverId == npc.Id;
            case "تنوع-الف": return Variation(session, npc) == 0;
            case "تنوع-ب": return Variation(session, npc) == 1;
        }
        if (alt.StartsWith("انجام‌شده "))
            return session.HasDone(alt["انجام‌شده ".Length..].Trim());
        if (alt.StartsWith("انجام‌نشده "))
            return !session.HasDone(alt["انجام‌نشده ".Length..].Trim());
        if (DialogueContent.IsComparison(alt, out string field, out string op, out double value))
        {
            double actual = field switch
            {
                "رابطه" => RelationshipSystem.Get(session.Player, npc.Id),
                "رضایت" => npc.Satisfaction,
                "اجتماعی" => npc.Traits.Social,
                "طمع" => npc.Traits.Greed,
                "احتیاط" => npc.Traits.Caution,
                "جاه‌طلبی" => npc.Traits.Ambition,
                "غرور" => npc.Traits.Ambition,
                "ریسک" => npc.Traits.Risk,
                "سلامت" => npc.Health,
                "دیدارها" => npc.TalkCount,
                "گرسنگی" => npc.HungerStreak,
                "پول" => session.Player.Money,
                "روز" => session.CurrentDay,
                _ => 0,
            };
            return op switch
            {
                ">=" => actual >= value,
                "<=" => actual <= value,
                ">" => actual > value,
                "<" => actual < value,
                _ => Math.Abs(actual - value) < 0.0001,
            };
        }
        return false;
    }

    private static string Render(
        GameSession session, Person npc, string text,
        Dictionary<string, string>? extra = null)
    {
        var values = new Dictionary<string, string>
        {
            ["نام"] = npc.Name,
            ["شغل"] = JobLabel(npc.Job),
            ["رضایت"] = npc.Satisfaction.ToString("0.0"),
            ["حال"] = npc.Satisfaction switch
            {
                >= 75 => "سرحال و راضی",
                >= 60 => "معمولی",
                >= 45 => "خسته و نگران",
                >= 30 => "ناراضی",
                _ => "خیلی ناراضی",
            },
            ["رضایت-روستا"] = session.MeanSatisfaction.ToString("0.0"),
            // Exact money is private; only an investigated estimate shows.
            ["پول"] = session.MoneyEstimateFor(npc),
            ["برآورد-پول"] = session.MoneyEstimateFor(npc),
            ["مکان"] = Locations.ById(npc.LocationId).Name,
            ["پول-بازیکن"] = session.Player.Money.ToString("0.00"),
            ["نان-بازیکن"] = session.Player.InventoryMutable[Good.Bread].ToString("0.0"),
            ["سلامت-بازیکن"] = session.Player.Health.ToString("0"),
            ["نان"] = npc.InventoryMutable[Good.Bread].ToString("0.0"),
            ["گندم"] = npc.InventoryMutable[Good.Wheat].ToString("0.0"),
            ["آهن"] = npc.InventoryMutable[Good.Iron].ToString("0.0"),
            ["ابزار"] = npc.InventoryMutable[Good.Tools].ToString("0.0"),
            ["سلامت-ابزار"] = npc.ToolHealth.ToString("0"),
            ["آش"] = npc.InventoryMutable[Good.Porridge].ToString("0.0"),
            ["قیمت-آش"] = session.Prices[Good.Porridge].ToString("0.00"),
            ["قیمت-نان"] = session.Prices[Good.Bread].ToString("0.00"),
            ["قیمت-آهن"] = session.Prices[Good.Iron].ToString("0.00"),
            ["گندم-روستا"] = session.Stock(Good.Wheat).ToString("0.0"),
            ["روز"] = session.CurrentDay.ToString(),
            ["مهلت"] = (session.CurrentDay + CommitmentDeadlineDays(npc)).ToString(),
            ["افزایش-رابطه"] = GiftRelationshipGain(npc).ToString("0"),
        };
        if (extra is not null)
            foreach ((string key, string value) in extra) values[key] = value;

        return System.Text.RegularExpressions.Regex.Replace(text, @"\{([^{}]+)\}", match =>
        {
            string name = match.Groups[1].Value.Trim();
            return values.TryGetValue(name, out string? value)
                ? value
                : throw new DialogueContentException(
                    $"جای خالی {{{name}}} در این متن مقدار ندارد.");
        });
    }

    private static int CommitmentDeadlineDays(Person npc)
    {
        DialogueContent content = DialogueContent.Load();
        if (content.People.TryGetValue(npc.Id, out DialogueFile? file) &&
            file.Named("قول").FirstOrDefault() is { } section &&
            section.Fields.TryGetValue("مهلت", out string? days))
            return (int)DialogueContent.ParseNumber(days, section.Source);
        return 4;
    }
}
