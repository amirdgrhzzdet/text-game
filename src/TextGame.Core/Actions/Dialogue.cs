namespace TextGame.Core;

/// <summary>One choice the player can pick in a conversation. A spent
/// choice stays visible but disabled, with the reason, instead of
/// silently farming relationship, money or information.</summary>
public sealed record DialogueChoice(
    string Id, string Text, bool Enabled = true, string DisabledReason = "");

/// <summary>What an NPC says, and the choices offered to the player.</summary>
public sealed record DialogueScene(
    Person Npc, string Opening, IReadOnlyList<DialogueChoice> Choices, int Turn = 1);

/// <summary>One back-and-forth: the answer, then the next scene with
/// the previous choice removed and a follow-up that refers to it.</summary>
public sealed record DialogueTurn(string Result, DialogueScene? Next);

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
        return ApplySection(session, session.Player, content.Story, section).Text;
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
        if (!npc.IsAlive)
            return $"{npc.Name} مرده است؛ دیگر گفتگویی با او نیست.";
        if (npc.IsImprisoned)
            return $"{npc.Name} زندانی است و نگهبان‌ها نمی‌گذارند با او حرف بزنی.";
        if (npc.LeftVillage)
            return $"{npc.Name} از روستا رفته است.";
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

    private static string UsedTodayKey(GameSession session, Person npc, string choiceId) =>
        $"dialogue:{npc.Id}:{choiceId}:{session.CurrentDay}";

    private static List<DialogueChoice> BuildChoices(
        GameSession session, Person npc, DialogueFile file, DialogueContent content,
        IReadOnlyCollection<string>? usedInConversation = null) =>
        content.MergedChoices(file)
            .Where(choice => session.IsDeveloperMode
                             || choice.Conditions.All(c => ConditionHolds(session, npc, c)))
            .Where(choice => usedInConversation is null
                             || !usedInConversation.Contains(choice.Id)
                             || choice.Id == "leave")
            .Select(choice =>
            {
                bool spent = choice.Id != "leave"
                             && session.HasDone(UsedTodayKey(session, npc, choice.Id));
                return new DialogueChoice(choice.Id,
                    Render(session, npc, choice.Text),
                    Enabled: !spent,
                    DisabledReason: spent
                        ? "امروز این را گفته‌ای/انجام داده‌ای؛ فردا با حرف تازه برگرد."
                        : "");
            })
            .ToList();

    public static DialogueScene Start(GameSession session, string npcId)
    {
        Person npc = FindNpc(session, npcId);
        if (TalkRefusal(session, npc) is { } refusal)
            return new DialogueScene(npc, refusal, [new DialogueChoice("leave", "برگشت")]);
        DialogueContent content = DialogueContent.Load();
        DialogueFile file = PersonFile(content, npc);
        var choices = BuildChoices(session, npc, file, content);

        string greeting = PickSection(session, npc, file, content, "سلام")
            ?? throw MissingSection(npc, "سلام");
        string situation = PickSection(session, npc, file, content, "وضعیت")
            ?? throw MissingSection(npc, "وضعیت");

        // Conversation memory: this visit counts, and a finished promise
        // is brought up once, in this greeting, not silently forgotten.
        session.MarkPeopleHereSeen();
        if (npc.LastTalkDay == session.CurrentDay) npc.TalksToday++;
        else { npc.LastTalkDay = session.CurrentDay; npc.TalksToday = 1; }
        npc.TalkCount++;
        session.Player.GoalProgressMutable["quest-talk-count"] =
            session.Player.ProgressOf("quest-talk-count") + 1;
        if (session.Commitment is { } commitment && commitment.GiverId == npc.Id &&
            commitment.Status != CommitmentStatus.Active)
            commitment.Confronted = true;
        return new DialogueScene(npc, $"{greeting}\n{situation}", choices);
    }

    public static string Choose(GameSession session, string npcId, string choiceId) =>
        ChooseTurn(session, npcId, choiceId, []).Result;

    /// <summary>
    /// One turn of a real conversation: the answer is executed, the
    /// choice is spent for today, and the next scene offers the
    /// remaining choices with a follow-up line that refers to what the
    /// player just said and to the freshest event this person knows.
    /// </summary>
    public static DialogueTurn ChooseTurn(
        GameSession session, string npcId, string choiceId,
        IReadOnlyCollection<string> usedInConversation, int turn = 1)
    {
        Person npc = FindNpc(session, npcId);
        if (TalkRefusal(session, npc) is { } refusal)
            return new DialogueTurn(refusal, null);
        if (choiceId != "leave" && usedInConversation.Contains(choiceId))
            return new DialogueTurn(
                "این را همین حالا در همین گفتگو گفته‌ای؛ حرف تازه‌ای بزن.", null);
        if (choiceId != "leave"
            && session.HasDone(UsedTodayKey(session, npc, choiceId)))
            return new DialogueTurn(
                "امروز این را گفته‌ای/انجام داده‌ای و تکرارش چیزی را عوض نمی‌کند؛ فردا با حرف تازه برگرد.",
                null);
        DialogueContent content = DialogueContent.Load();
        DialogueFile file = PersonFile(content, npc);

        DialogueChoiceDef? choiceDef = content.MergedChoices(file)
            .FirstOrDefault(c => c.Id == choiceId);
        DialogueSection? section = choiceDef is not null
            ? PickSectionRaw(session, npc, file, content, $"پاسخ: {choiceId}")
            : content.Common.Named("انتخاب-ناشناخته").FirstOrDefault();
        if (section is null)
            throw MissingSection(npc, $"پاسخ: {choiceId}");
        if (!session.IsDeveloperMode && choiceDef is not null
            && !choiceDef.Conditions.All(c => ConditionHolds(session, npc, c)))
            return new DialogueTurn(
                "هنوز آن‌قدر از این موضوع نمی‌دانی که چنین حرفی بزنی؛ اول از مردم، شایعه یا تحقیق بفهم چه خبر است.",
                null);

        (string result, bool applied) = ApplySection(session, npc, file, section);
        if (applied)
            LearnFromConversation(session, npc, choiceId);
        if (choiceId == "leave")
            return new DialogueTurn(result, null);
        // A choice whose effects could not be carried out is not spent:
        // the player can try again once the money, bread or grudge is there.
        if (applied)
            session.MarkDone(UsedTodayKey(session, npc, choiceId));
        if (choiceDef is not null)
            session.RememberDialogueChoice(npc.Id, Render(session, npc, choiceDef.Text));
        DialogueSection record = content.Common.Named("ثبت-گفتگو").First();
        ApplySection(session, npc, file, record);

        var used = usedInConversation.Append(choiceId).ToList();
        var nextChoices = BuildChoices(session, npc, file, content, used);
        string followUp = PickSection(session, npc, file, content, "پیگیری")
            ?? $"{npc.Name} منتظر حرف بعدی تو ماند.";
        return new DialogueTurn(result,
            new DialogueScene(npc, followUp, nextChoices, turn + 1));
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
        return ApplySection(session, giver, file, section, extra).Text.TrimEnd();
    }

    internal static string CommitmentFailed(GameSession session, Commitment commitment, int memoryDay)
    {
        Person giver = session.PersonById(commitment.GiverId);
        DialogueFile file = PersonFile(DialogueContent.Load(), giver);
        DialogueSection section = file.Named("قول-انجام-نشد").FirstOrDefault()
            ?? throw MissingSection(giver, "قول-انجام-نشد");
        return ApplySection(session, giver, file, section,
            CommitmentPlaceholders(commitment), memoryDay).Text;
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
        content.People.TryGetValue(npc.DialogueFileId, out DialogueFile? file)
            ? file
            : throw new DialogueContentException(
                $"فایل دیالوگ {npc.Name} پیدا نشد: content/dialogues/{npc.DialogueFileId}.txt — " +
                "هر شخصیت باید فایل خودش را داشته باشد.");

    private static DialogueContentException MissingSection(Person npc, string name) => new(
        $"برای گفتگو با {npc.Name} بخش [{name}] پیدا نشد؛ " +
        $"آن را در {npc.Id}.txt یا common.txt بنویس (یا شرط‌هایش را بررسی کن).");

    /// <summary>First section whose conditions hold: person's file, then common.
    /// Greetings are the one exception: a stateful conditional greeting
    /// (broken promise, grudge, trust, debt...) must not be shadowed by a
    /// character file that only has an unconditional «همیشه» greeting, so
    /// for «سلام» stateful conditionals from both files come first. The
    /// generic common greetings (first/repeat visit, plain relationship)
    /// still yield to the character's own greeting, so their voice is
    /// not replaced by a generic line on an ordinary day.</summary>
    private static DialogueSection? PickSectionRaw(
        GameSession session, Person npc, DialogueFile file, DialogueContent content, string name)
    {
        IEnumerable<DialogueSection> candidates =
            file.Named(name).Concat(content.Common.Named(name));
        if (name == "سلام")
            candidates = file.Named(name).Where(s => !IsGenericGreeting(s))
                .Concat(content.Common.Named(name).Where(s => !IsGenericGreeting(s)))
                .Concat(file.Named(name).Where(IsGenericGreeting))
                .Concat(content.Common.Named(name).Where(IsGenericGreeting));
        return candidates
            .FirstOrDefault(s => s.Conditions.All(c => ConditionHolds(session, npc, c)));
    }

    /// <summary>A greeting that says nothing about the current state:
    /// unconditional, «همیشه», first/repeat visit, or a plain
    /// relationship comparison.</summary>
    private static bool IsGenericGreeting(DialogueSection section) =>
        section.Conditions.All(c => c.Alternatives.All(alt =>
            alt is "همیشه" or "دیدار-اول" or "دیدار-تکراری"
            || alt.StartsWith("رابطه ")));

    private static string? PickSection(
        GameSession session, Person npc, DialogueFile file, DialogueContent content, string name) =>
        PickSectionRaw(session, npc, file, content, name) is { } section
            ? Render(session, npc, string.Join("\n", section.TextLines))
            : null;

    /// <summary>
    /// Executes a section's effects in written order, then renders its
    /// text (so {پول-بازیکن} and friends show the state after the effect).
    /// The whole section is one transaction: every effect is checked
    /// first (money both ways, the full debt, a mediation enemy and its
    /// 3 coins, guest bread actually in hand), and if any of them
    /// cannot be carried out, none of them run and a neutral fallback
    /// text is shown instead of the section's success words. Applied
    /// tells the caller whether the choice really happened, so no one
    /// has to guess it back from the rendered text.
    /// </summary>
    internal static (string Text, bool Applied) ApplySection(
        GameSession session, Person npc, DialogueFile file, DialogueSection section,
        Dictionary<string, string>? extra = null, int? memoryDay = null)
    {
        double playerMoneyNeeded = section.Effects
            .Where(e => e.Kind == "پول" && e.Number < 0).Sum(e => -e.Number);
        double moneyGain = section.Effects
            .Where(e => e.Kind == "پول" && e.Number > 0).Sum(e => e.Number);
        bool impossible = false;
        int guestBread = 0;
        foreach (DialogueEffect effect in section.Effects)
        {
            switch (effect.Kind)
            {
                case "پرداخت-بدهی-او":
                    if (npc.Debt <= 0
                        || session.People.All(p => p.Id != npc.DebtCreditorId))
                        impossible = true;
                    else
                        playerMoneyNeeded += npc.Debt;
                    break;
                case "میانجیگری-کینه":
                    if (StrongestGrudge(session, npc).Enemy is null)
                        impossible = true;
                    else
                        playerMoneyNeeded += 3;
                    break;
                case "نان-مهمان":
                    guestBread++;
                    break;
            }
        }
        if (npc.InventoryMutable[Good.Bread] < guestBread)
            impossible = true;
        bool moneyShort = session.Player.Money < playerMoneyNeeded
                          || npc.Money < moneyGain;
        if (impossible || moneyShort)
        {
            DialogueSection fallback = DialogueContent.Load().Common
                .Named(moneyShort && !impossible ? "پول-کافی-نیست" : "انجام-نشد")
                .First();
            return (Render(session, npc, string.Join("\n", fallback.TextLines), extra),
                false);
        }

        foreach (DialogueEffect effect in section.Effects)
            ApplyEffect(session, npc, file, effect, extra, memoryDay);
        return (Render(session, npc, string.Join("\n", section.TextLines), extra), true);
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
                // A conversation moves both sides: the villager who
                // was listened to, helped or insulted feels it too.
                // Adjusting only the player's side left the friendship
                // goal and the morning report reading a direction
                // dialogue never changed, so «غریبه» never moved.
                Person other = effect.Arg.Length == 0 ? npc : session.PersonById(effect.Arg);
                RelationshipSystem.Adjust(player, other, effect.Number);
                RelationshipSystem.Adjust(other, player, effect.Number);
                break;
            case "رابطه-هدیه":
                double giftGain = GiftRelationshipGain(npc);
                RelationshipSystem.Adjust(player, npc, giftGain);
                RelationshipSystem.Adjust(npc, player, giftGain);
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
            case "دانش-بازیکن":
                session.TeachPlayer(effect.Arg, KnowledgeSource.Told, 0.75,
                    Render(session, npc, effect.Text, extra));
                break;
            case "دانش-او":
                EventSystem.Teach(npc, effect.Arg, KnowledgeSource.Told, 0.75,
                    session.CurrentDay, Render(session, npc, effect.Text, extra));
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
                // ApplySection already checked the bread is there; this
                // guard keeps the inventory from ever going negative.
                if (npc.InventoryMutable[Good.Bread] >= 1)
                {
                    npc.InventoryMutable[Good.Bread] -= 1;
                    player.InventoryMutable[Good.Bread] += 1;
                }
                break;
            case "نان-مهمان-اگر-دارد":
                if (npc.InventoryMutable[Good.Bread] >= 1)
                {
                    npc.InventoryMutable[Good.Bread] -= 1;
                    player.InventoryMutable[Good.Bread] += 1;
                }
                break;
            case "نادر":
                session.Simulation.NaderDialogueEffect(effect.Arg, session.CurrentDay);
                break;
            case "قول-پرداخت":
                if (session.Commitment is { Status: CommitmentStatus.Active } active
                    && active.GiverId == npc.Id)
                {
                    active.Progress = active.Target;
                    session.CompleteCommitmentNow(active);
                }
                break;
            case "کشف-پول":
                session.RevealMoney(npc);
                break;
            case "اعتماد":
                RelationshipSystem.AdjustTrust(npc, player.Id, effect.Number);
                break;
            case "کینه":
                npc.GrudgesMutable[player.Id] = Math.Clamp(
                    RelationshipSystem.GrudgeOf(npc, player.Id) + effect.Number, 0, 100);
                break;
            case "آشتی":
                RelationshipSystem.Reconcile(npc, player, effect.Number, day);
                break;
            case "خیانت":
                RelationshipSystem.RecordBetrayal(npc, player, effect.Number, day,
                    Render(session, npc, effect.Arg, extra));
                break;
            case "پرداخت-بدهی-او":
                if (npc.Debt > 0 && player.Money >= npc.Debt)
                {
                    Person creditor = session.PersonById(npc.DebtCreditorId);
                    double amount = npc.Debt;
                    if (!session.Simulation.TryPlayerGiveMoney(creditor, amount))
                        break;
                    npc.Debt = 0;
                    npc.DebtCreditorId = "";
                    RelationshipSystem.AdjustTrust(npc, player.Id, 18);
                    RelationshipSystem.Adjust(player, npc, 8);
                    RelationshipSystem.Adjust(npc, player, 8);
                    RelationshipSystem.Remember(npc, day,
                        "بازیکن بدهی‌ام را پرداخت؛ این لطف را فراموش نمی‌کنم.");
                }
                break;
            case "میانجیگری-کینه":
            {
                (Person? enemy, double grudge) = StrongestGrudge(session, npc);
                if (enemy is not null && player.Money >= 3)
                {
                    if (!session.Simulation.TryPlayerGiveMoney(npc, 3))
                        break;
                    RelationshipSystem.Reconcile(npc, enemy, 35, day);
                    RelationshipSystem.AdjustTrust(npc, player.Id, 8);
                }
                break;
            }
            case "تشویق-انتقام":
            {
                (Person? enemy, double grudge) = StrongestGrudge(session, npc);
                if (enemy is not null)
                {
                    npc.GrudgesMutable[enemy.Id] = Math.Clamp(grudge + 20, 0, 100);
                    RelationshipSystem.AdjustTrust(npc, player.Id, 3);
                }
                break;
            }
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
        return (hash & 3);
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
            case "توان-خرید-نان":
                return session.Player.Money >= session.Prices[Good.Bread];
            case "توان-خرید-نان-ندارد":
                return session.Player.Money < session.Prices[Good.Bread];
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
            case "تنوع-ج": return Variation(session, npc) == 2;
            case "تنوع-د": return Variation(session, npc) == 3;
            case "بدهکار": return npc.Debt > 0;
            case "گرسنه": return npc.HungerStreak > 0;
            case "کینه-دارد": return StrongestGrudge(session, npc).Enemy is not null;
            case "راز-دارد": return FreshKnowledge(session, npc) is not null;
            case "اتفاق-تازه":
                return FreshKnowledge(session, npc) is not null
                       && (session.IsDeveloperMode || npc.Traits.Social >= 55
                           || RelationshipSystem.Get(session.Player, npc.Id) >= 5);
            case "حالت-عادی": return !session.IsDeveloperMode;
            case "حالت-توسعه‌دهنده": return session.IsDeveloperMode;
            case "حرف-قبلی": return session.LastDialogueChoiceFor(npc.Id).Length > 0;
            case "سیاست-می‌داند":
                return EventSystem.Knows(npc, "michael-plot", 0.3)
                       || EventSystem.Knows(npc, "michael-took-power", 0.3)
                       || EventSystem.Knows(npc, "farhad-executed", 0.3);
            case "بحران-قدرت":
                return session.PoliticsChoices.Any(c => c.Enabled)
                       || EventSystem.Knows(npc, "michael-plot", 0.3);
        }
        if (alt.StartsWith("انتخاب-امروز "))
            return session.HasDone(UsedTodayKey(session, npc,
                alt["انتخاب-امروز ".Length..].Trim()));
        if (alt.StartsWith("بازیکن-می‌داند "))
            return session.PlayerKnows(alt["بازیکن-می‌داند ".Length..].Trim());
        if (alt.StartsWith("بازیکن-نمی‌داند "))
            return !session.PlayerKnows(alt["بازیکن-نمی‌داند ".Length..].Trim());
        if (alt.StartsWith("شخصیت-می‌داند "))
            return EventSystem.Knows(npc, alt["شخصیت-می‌داند ".Length..].Trim(), 0.3);
        if (alt.StartsWith("انجام‌شده "))
            return session.HasDone(alt["انجام‌شده ".Length..].Trim());
        if (alt.StartsWith("انجام‌نشده "))
            return !session.HasDone(alt["انجام‌نشده ".Length..].Trim());
        if (DialogueContent.IsComparison(alt, out string field, out string op, out double value))
        {
            double actual = field switch
            {
                "رابطه" => RelationshipSystem.Get(session.Player, npc.Id),
                "اعتماد" => RelationshipSystem.TrustOf(npc, session.Player.Id),
                "کینه" => RelationshipSystem.GrudgeOf(npc, session.Player.Id),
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

    /// <summary>Talking is how the player learns: a willing NPC shares
    /// the freshest fact they actually know, and investigating a person
    /// can turn visible behaviour into a suspicion. Developer mode does
    /// not rewrite player knowledge by merely looking; executing a
    /// conversation is an action in a marked test save.</summary>
    private static void LearnFromConversation(
        GameSession session, Person npc, string choiceId)
    {
        if (choiceId == "grudge-talk")
        {
            (Person? enemy, double grudge) = StrongestGrudge(session, npc);
            if (enemy is not null)
                session.TeachPlayer($"grudge-{npc.Id}", KnowledgeSource.Told, 0.85,
                    $"{npc.Name} از {enemy.Name} کینه دارد و خیانتش را فراموش نکرده است.");
        }
        if (choiceId is "ask" or "request" or "secret-talk")
        {
            KnowledgeEntry? known = FreshKnowledge(session, npc);
            double relationship = RelationshipSystem.Get(session.Player, npc.Id);
            if (known is not null && known.Confidence >= 0.5
                && (npc.Traits.Social >= 55 || relationship >= 5))
                session.TeachPlayer(known.FactId, KnowledgeSource.Told,
                    Math.Min(0.75, known.Confidence), known.DetailFa);
        }
        if (choiceId != "investigate") return;
        double rel = RelationshipSystem.Get(session.Player, npc.Id);
        switch (npc.Id)
        {
            case "nader":
                session.TeachPlayer("nader-rent-seeking", KnowledgeSource.Suspected,
                    0.65, "نادر دنبال رانت و سود خودش است و طرفی را می‌گیرد که بیشتر بپردازد.");
                if (session.CurrentDay >= 3 || rel >= 5
                    || session.CurrentDay is >= 31 and <= 60)
                    session.TeachPlayer("nader-corruption", KnowledgeSource.Suspected,
                        0.45, "به انحصار و فساد نادر بدگمان شده‌ای؛ هنوز مدرک قطعی نداری.");
                break;
            case "bahram":
                session.TeachPlayer("bahram-hoarding", KnowledgeSource.Suspected,
                    0.6, "بهرام گندمش را برای قیمت بالاتر نگه می‌دارد.");
                break;
            case "michael":
                session.TeachPlayer("michael-ambition", KnowledgeSource.Suspected,
                    0.65, "مایکل چشمش به جای پدرش است و برای قدرت آدم جمع می‌کند.");
                break;
            case "arman":
                session.TeachPlayer("arman-faith", KnowledgeSource.Told,
                    0.75, "آرمان بسیار مذهبی و سخت‌گیر است و خانواده‌اش را از روستا دور نگه می‌دارد.");
                break;
        }
    }

    /// <summary>The freshest thing this person actually knows, so talk
    /// changes with the day instead of repeating a memorised line.</summary>
    private static KnowledgeEntry? FreshKnowledge(GameSession session, Person npc) =>
        npc.Knowledge.Values
            .Where(k => session.CurrentDay - k.LearnedDay <= 3)
            .OrderByDescending(k => k.LearnedDay)
            .ThenByDescending(k => k.Confidence)
            .FirstOrDefault();

    private static string FreshEventFa(GameSession session, Person npc)
    {
        KnowledgeEntry? known = FreshKnowledge(session, npc);
        if (known is not null) return known.DetailFa;
        GameEvent? ev = session.Simulation.Events.Events
            .Where(e => session.CurrentDay - e.Day <= 3
                        && (e.ActorId == npc.Id || e.TargetId == npc.Id
                            || e.WitnessIds.Contains(npc.Id)))
            .OrderByDescending(e => e.Day)
            .FirstOrDefault();
        return ev?.OutcomeFa ?? "اتفاق تازه‌ای نیست؛ روستا همان روستای دیروز است.";
    }

    private static string Render(
        GameSession session, Person npc, string text,
        Dictionary<string, string>? extra = null)
    {
        // System notes in parentheses are for the writer, not the
        // player: "(رابطه +۲)" and friends never reach the screen. Only
        // a real system note is dropped — one carrying a numeric delta
        // (+۲, -۵, +{افزایش-رابطه}) or an exact system phrase — so a
        // literary parenthetical that merely mentions رابطه or قول
        // stays in the scene where the writer put it.
        text = string.Join("\n", text.Split('\n').Where(line =>
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith('(') || !trimmed.EndsWith(')'))
                return true;
            bool numericDelta = System.Text.RegularExpressions.Regex.IsMatch(
                trimmed, @"[+\-−]\s*([0-9۰-۹]|\{)");
            string[] systemPhrases =
                ["اطلاعات گرفتی", "هیچ تغییری نکرد", "چیزی عوض نشد"];
            return !numericDelta
                   && !systemPhrases.Any(phrase => trimmed.Contains(phrase));
        }));
        var values = new Dictionary<string, string>
        {
            ["نام"] = npc.Name,
            ["شغل"] = JobLabel(npc.Job),
            ["رضایت"] = session.IsDeveloperMode
                ? npc.Satisfaction.ToString("0.0")
                : npc.Satisfaction switch
                {
                    >= 75 => "زیاد", >= 60 => "معمولی", >= 45 => "کم",
                    >= 30 => "خیلی کم", _ => "در حد بحران",
                },
            ["حال"] = npc.Satisfaction switch
            {
                >= 75 => "سرحال و راضی",
                >= 60 => "معمولی",
                >= 45 => "خسته و نگران",
                >= 30 => "ناراضی",
                _ => "خیلی ناراضی",
            },
            ["رضایت-روستا"] = session.IsDeveloperMode
                ? session.MeanSatisfaction.ToString("0.0")
                : session.VillageMoodLabelFa,
            // Exact money is private; only an investigated estimate shows.
            ["پول"] = session.MoneyEstimateFor(npc),
            ["برآورد-پول"] = session.MoneyEstimateFor(npc),
            ["بدهی"] = session.IsDeveloperMode
                ? npc.Debt > 0 ? $"{npc.Debt:0.0} سکه" : "ندارد"
                : npc.Debt > 0 ? "دارد" : "ندارد",
            ["مهارت"] = session.IsDeveloperMode
                ? npc.Skill.ToString("0.0")
                : npc.Skill switch
                {
                    >= 30 => "استادکار", >= 18 => "باتجربه",
                    >= 8 => "در حال یادگیری", _ => "تازه‌کار",
                },
            ["مکان"] = Locations.ById(npc.LocationId).Name,
            ["پول-بازیکن"] = session.Player.Money.ToString("0.00"),
            ["نان-بازیکن"] = session.Player.InventoryMutable[Good.Bread].ToString("0.0"),
            ["سلامت-بازیکن"] = session.Player.Health.ToString("0"),
            ["نان"] = session.IsDeveloperMode
                ? npc.InventoryMutable[Good.Bread].ToString("0.0")
                : AmountLabel(npc.InventoryMutable[Good.Bread]),
            ["گندم"] = session.IsDeveloperMode
                ? npc.InventoryMutable[Good.Wheat].ToString("0.0")
                : AmountLabel(npc.InventoryMutable[Good.Wheat]),
            ["آهن"] = session.IsDeveloperMode
                ? npc.InventoryMutable[Good.Iron].ToString("0.0")
                : AmountLabel(npc.InventoryMutable[Good.Iron]),
            ["ابزار"] = session.IsDeveloperMode
                ? npc.InventoryMutable[Good.Tools].ToString("0.0")
                : AmountLabel(npc.InventoryMutable[Good.Tools]),
            ["سلامت-ابزار"] = session.IsDeveloperMode
                ? npc.ToolHealth.ToString("0")
                : npc.ToolHealth switch
                {
                    >= 75 => "خوب", >= 50 => "قابل استفاده",
                    >= 25 => "فرسوده", _ => "در حال شکستن",
                },
            ["آش"] = session.IsDeveloperMode
                ? npc.InventoryMutable[Good.Porridge].ToString("0.0")
                : AmountLabel(npc.InventoryMutable[Good.Porridge]),
            ["قیمت-آش"] = session.Prices[Good.Porridge].ToString("0.00"),
            ["قیمت-نان"] = session.Prices[Good.Bread].ToString("0.00"),
            ["قیمت-آهن"] = session.Prices[Good.Iron].ToString("0.00"),
            ["گندم-روستا"] = session.IsDeveloperMode
                ? session.Stock(Good.Wheat).ToString("0.0")
                : AmountLabel(session.Stock(Good.Wheat)),
            ["روز"] = session.CurrentDay.ToString(),
            ["مهلت"] = (session.CurrentDay + CommitmentDeadlineDays(npc)).ToString(),
            ["افزایش-رابطه"] = GiftRelationshipGain(npc).ToString("0"),
            ["اتفاق-تازه"] = FreshEventFa(session, npc),
            ["دانش-تازه"] = FreshKnowledge(session, npc)?.DetailFa ?? FreshEventFa(session, npc),
            ["حرف-قبلی"] = session.LastDialogueChoiceFor(npc.Id) is { Length: > 0 } last
                ? last : "حرف قبلی‌ای در کار نیست",
            ["وضعیت-سیاست"] = session.PoliticsStatusFa,
            ["کالای-کمیاب"] = session.Simulation.ScarcestGoodFa().Name,
            ["قیمت-کالای-کمیاب"] = session.Simulation.ScarcestGoodFa().Price.ToString("0.00"),
            ["حمایت-نادر"] = session.IsDeveloperMode
                             || session.PlayerKnows("nader-support")
                             || session.PlayerKnows("nader-rent-seeking")
                ? session.Simulation.NaderSupportFa()
                : "هنوز موضعش را نمی‌دانی",
            ["اعتماد"] = session.IsDeveloperMode
                ? RelationshipSystem.TrustOf(npc, session.Player.Id).ToString("0")
                : RelationshipSystem.TrustOf(npc, session.Player.Id) switch
                {
                    >= 40 => "زیاد", >= 15 => "متوسط", >= -10 => "کم",
                    _ => "اصلاً ندارد",
                },
            ["کینه"] = session.IsDeveloperMode
                ? RelationshipSystem.GrudgeOf(npc, session.Player.Id).ToString("0")
                : RelationshipSystem.GrudgeOf(npc, session.Player.Id) switch
                {
                    >= 50 => "سنگین", >= 25 => "دارد", > 0 => "کم", _ => "ندارد",
                },
            ["دشمن"] = StrongestGrudge(session, npc).Enemy?.Name ?? "کسی",
            ["دوست"] = session.People
                .Where(p => p.Id != npc.Id)
                .OrderByDescending(p => RelationshipSystem.TrustOf(npc, p.Id))
                .FirstOrDefault()?.Name ?? "کسی",
            ["وضعیت-آرمان"] = session.IsDeveloperMode
                               || session.PlayerKnows("nader-arman-funding")
                               || session.PlayerKnows("arman-preaching")
                ? session.Simulation.NaderArmanStatusFa()
                : "از نقشه‌ای برای علم کردن آرمان خبر نداری",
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

    private static (Person? Enemy, double Grudge) StrongestGrudge(
        GameSession session, Person npc)
    {
        (string id, double grudge) = npc.GrudgesMutable
            .Where(kv => kv.Value >= 25 && kv.Key != session.Player.Id)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key, kv.Value))
            .FirstOrDefault();
        return id is null ? (null, 0)
            : (session.People.FirstOrDefault(p => p.Id == id), grudge);
    }

    private static string AmountLabel(double amount) => amount switch
    {
        <= 0 => "هیچ",
        < 3 => "کم",
        < 12 => "متوسط",
        < 35 => "زیاد",
        _ => "خیلی زیاد",
    };

    private static int CommitmentDeadlineDays(Person npc)
    {
        DialogueContent content = DialogueContent.Load();
        if (content.People.TryGetValue(npc.DialogueFileId, out DialogueFile? file) &&
            file.Named("قول").FirstOrDefault() is { } section &&
            section.Fields.TryGetValue("مهلت", out string? days))
            return (int)DialogueContent.ParseNumber(days, section.Source);
        return 4;
    }
}
