namespace TextGame.Core;

/// <summary>Where tonight's council stands right now.</summary>
public enum CouncilStage
{
    None,
    Lobbying,
    Voting,
    Done,
    Closed,
}

/// <summary>The four ways the player can work on one council member
/// before the vote. Evidence only exists when the player really
/// knows the fact behind it.</summary>
public enum CouncilMove
{
    Argument,
    Promise,
    Bribe,
    Evidence,
}

/// <summary>Whether a council can sit here tonight, what it would
/// debate, and if it cannot, the honest reason in Persian.</summary>
public sealed record CouncilStatus(
    bool Available,
    string ReasonFa,
    string TopicId,
    string TopicTitleFa,
    bool PlayerIsMember = false,
    string PlayerRoleLabelFa = "",
    string MembershipHintFa = "");

/// <summary>One seat at the council table as the interface may show
/// it: who sits there, whether the chair is empty and why, their
/// lean in words (the exact score is a developer number), and —
/// once revealed — their vote with its short reason.</summary>
public sealed record CouncilMemberView(
    string Id,
    string Name,
    string RoleFa,
    bool Present,
    string AbsentReasonFa,
    string LeanLabelFa,
    double LeanScore,
    bool WorkedWith,
    string VoteLabelFa,
    string VoteReasonFa);

/// <summary>
/// What the interface may honestly show about tonight's council:
/// the agenda drawn from the village's real state, the seats, the
/// lobbying actions left, and the tally as votes are revealed one
/// by one. Nobody's final vote is visible before it is cast.
/// </summary>
public sealed record CouncilView(
    CouncilStage Stage,
    string TopicId,
    string TopicTitleFa,
    string TopicDetailFa,
    string ChiefName,
    IReadOnlyList<CouncilMemberView> Members,
    int ActionsLeft,
    bool EvidenceAvailable,
    string EvidenceLabelFa,
    double BribePrice,
    double PromiseAmount,
    int YesVotes,
    int NoVotes,
    int Abstentions,
    string ResultLabelFa,
    string MessageFa,
    bool PlayerIsMember = false,
    string PlayerRoleLabelFa = "",
    string PlayerVoteLabelFa = "",
    string MembershipHintFa = "");

public sealed partial class Simulation
{
    // ------------------------------------------------- council night
    // Loop 4 of the gameplay stages: once a night, in the chief's
    // house or the square, the village council sits over an agenda
    // drawn from the real state of the village — a heavy tax, an
    // emergency store while people hunger, an audit of Nader when
    // the player truly knows enough, or confidence in a ruler whose
    // legitimacy is cracking. The player is a low-power stranger:
    // a few conversations before the vote (argument, a real coin
    // promise, a bribe with exposure risk, or evidence they really
    // hold), then the vote happens member by member in the open and
    // the result moves tax, store, legitimacy, relationships and
    // memory through the same rules as everything else. Nothing is
    // created: bribes and fines move real coin, the store moves
    // real wheat, and a broken promise is remembered.

    private const int CouncilActionsTotal = 4;
    private const double CouncilBribePrice = 8.0;
    private const double CouncilPromiseAmount = 6.0;

    /// <summary>The seven seats. The chief presides and does not
    /// vote; a dead, imprisoned or departed member's chair stands
    /// empty and casts nothing.</summary>
    private static readonly string[] CouncilSeatIds =
        ["nader", "arman", "sara", "bahram", "yusuf", "davud", "rostam"];

    private sealed class CouncilMemberState
    {
        public required Person Person;
        public bool Present;
        public string AbsentReasonFa = "";
        public double Lean;
        public bool WorkedWith;
        public int Vote; // 0 unrevealed, 1 yes, -1 no, 2 abstain
        public string VoteReasonFa = "";
    }

    private sealed class CouncilState
    {
        public required Person Chief;
        public required string TopicId;
        public required string TopicTitleFa;
        public required string TopicDetailFa;
        public required string LocationId;
        public required int Day;
        public List<CouncilMemberState> Members = [];
        public int ActionsLeft = CouncilActionsTotal;
        public bool PlayerIsMember;
        public int PlayerVote; // 0 not cast, 1 yes, -1 no, 2 abstain
        public CouncilStage Stage = CouncilStage.Lobbying;
        public string ResultLabelFa = "";
        public string MessageFa = "";
    }

    private CouncilState? _council;

    private bool CouncilTopicCooling(Person chief, string topicId,
        int currentDay, int cooldownDays)
    {
        double last = chief.ProgressOf($"council-topic-{topicId}-day");
        return last > 0 && currentDay - last < cooldownDays;
    }

    /// <summary>The fact the player could lay on the table for this
    /// agenda, or empty when they honestly hold no such evidence.</summary>
    private string CouncilEvidenceFact(string topicId, bool developerView)
    {
        if (Player is null) return "";
        (string fact, double confidence)[] candidates = topicId switch
        {
            "audit-nader" =>
                [("nader-corruption", 0.3), ("nader-rent-seeking", 0.3)],
            "confidence" =>
                [("michael-plot", 0.3), ("nader-corruption", 0.3)],
            _ =>
                [("bahram-cellar", 0.3), ("bahram-hoarding", 0.3)],
        };
        foreach ((string fact, double confidence) in candidates)
            if (developerView || EventSystem.Knows(Player, fact, confidence))
                return fact;
        return "";
    }

    private string CouncilEvidenceLabelFa(string topicId) => topicId switch
    {
        "audit-nader" => "مدرک فساد و رانت نادر را رو کن",
        "confidence" => "آنچه از نقشه‌های پشت پرده می‌دانی رو کن",
        _ => "مدرک احتکار و زیرزمین بهرام را رو کن",
    };

    /// <summary>Tonight's agenda from the village's real state, with
    /// its urgency. A topic on cooldown does not come back without
    /// a reason, and a calm village simply holds no council.</summary>
    private (string TopicId, string TitleFa, string DetailFa)?
        CouncilAgenda(Person chief, int currentDay, bool developerView)
    {
        bool drought = _droughtScenario && currentDay is >= 31 and <= 60;
        double tax = TaxRateOf(chief);
        double legitimacy = LegitimacyOf(chief);
        double mean = MeanVillageSatisfaction;
        double breadPrice = ComputePrices()[Good.Bread];
        var options = new List<(int Urgency, int Order, string Id,
            string Title, string Detail)>();

        bool knowsNader = CouncilEvidenceFact("audit-nader", developerView)
            .Length > 0;
        if (knowsNader && IsActive(_byId["nader"])
            && !CouncilTopicCooling(chief, "audit-nader", currentDay, 14))
            options.Add((85, 0, "audit-nader",
                "حسابرسی از نادر و انحصارش",
                "حرف فساد و رانت نادر به شورا رسیده است؛ اگر رأی بیاورد، دفترش باز می‌شود و جریمه می‌دهد."));

        if (chief.InventoryMutable[Good.Wheat] >= 3
            && !CouncilTopicCooling(chief, "emergency-store", currentDay, 7))
        {
            int urgency = drought ? 72 : mean < 50 ? 68
                : breadPrice > 1.25 ? 60 : mean < 56 ? 52 : 0;
            if (urgency > 0)
                options.Add((urgency, 1, "emergency-store",
                    "باز کردن انبار اضطراری روستا",
                    $"در انبار خانه کدخدا گندم خوابیده و مردم {(drought ? "در خشکسالی " : "")}سخت می‌گذرانند؛ اگر رأی بیاورد، گندم به نانوایی می‌رسد."));
        }

        if (!CouncilTopicCooling(chief, "tax-relief", currentDay, 7))
        {
            int urgency = tax > 1.3 ? 78 : tax > 1.08 ? 62
                : drought && tax > 0.85 ? 58
                : mean < 52 && tax > 0.8 ? 55
                : tax > 0.75 ? 34 : 0;
            if (urgency > 0)
                options.Add((urgency, 2, "tax-relief",
                    "سبک کردن مالیات روستا",
                    tax > 1.08
                        ? "مالیات سنگین شده و غرغر بازار به شورا رسیده است؛ اگر رأی بیاورد، مالیات سبک‌تر می‌شود."
                        : "مالیات و خرج خانه حرف هر شب روستاست؛ اگر رأی بیاورد، مالیات سبک‌تر می‌شود."));
        }

        if (!CouncilTopicCooling(chief, "confidence", currentDay, 10))
        {
            int urgency = legitimacy < 35 ? 74 : legitimacy < 48 ? 60
                : legitimacy < 55 ? 36 : 0;
            if (urgency > 0)
                options.Add((urgency, 3, "confidence",
                    $"رأی اعتماد به {chief.Name}",
                    $"مشروعیت {chief.Name} ترک برداشته است؛ شورا می‌گوید هنوز او را حاکم خودشان می‌دانند یا نه."));
        }

        if (options.Count == 0) return null;
        var best = options.OrderByDescending(o => o.Urgency)
            .ThenBy(o => o.Order).First();
        return (best.Id, best.Title, best.Detail);
    }

    /// <summary>
    /// Whether the stranger has earned a seat, derived only from
    /// state the game already tracks: days lived in the village,
    /// the chief's trust and regard, the background groups'
    /// support, and quests actually finished. A newcomer starts
    /// as an observer who may speak and lay evidence on the table
    /// but holds no vote and cannot work the room with coin; a
    /// mid-game save that already qualifies loads as a member, and
    /// two weeks in the village without the chief's hatred earns
    /// the seat on its own. No new save field: the announcement
    /// flag rides in the player's saved progress.
    /// </summary>
    public (bool IsMember, string ReasonFa, string HintFa)
        CouncilMembership(int currentDay)
    {
        Person? chief = RulingChief;
        if (Player is null || chief is null)
            return (false, "", "اول باید روستا حاکمی داشته باشد تا شورا بنشیند.");
        double trust = RelationshipSystem.TrustOf(chief, Player.Id);
        double regard = RelationshipSystem.Get(chief, Player.Id);
        double grudge = RelationshipSystem.GrudgeOf(chief, Player.Id);
        double support = Population.Groups.Count == 0 ? 0
            : Population.Groups.Sum(g => g.SupportPlayer * g.Count)
                / Math.Max(1, Population.TotalCount);
        int questsDone = Player.GoalProgressMutable
            .Count(kv => kv.Key.StartsWith("quest-")
                && kv.Key.EndsWith("-state") && kv.Value == 2);

        int score = 0;
        if (currentDay >= 4) score++;
        if (currentDay >= 8) score++;
        if (trust >= 10) score++;
        if (regard >= 15) score++;
        if (support >= 6) score++;
        if (questsDone >= 1) score++;
        if (questsDone >= 3) score++;

        bool member = grudge < 40
            && (score >= 3 || currentDay >= 14);
        if (member)
        {
            string reason = questsDone >= 3
                ? "کارهایی که برای مردم روستا کرده‌ای به گوش همه رسیده است"
                : trust >= 10
                    ? $"{chief.Name} به تو اعتماد پیدا کرده است"
                    : support >= 6
                        ? "مردم روستا پشتت ایستاده‌اند"
                        : currentDay >= 14
                            ? "دیگر غریبه نیستی؛ دو هفته است در این روستا زندگی می‌کنی"
                            : "روستا تو را از خود دانسته است";
            return (true, reason, "");
        }
        string hint =
            "هنوز غریبه‌ای و در شورا ناظری: حرف بزن و مدرک رو کن، ولی رأی و قول و رشوه مال اعضاست. " +
            "چند روز در روستا بمان، برای مردم کار کن و اعتماد کدخدا را به دست بیاور تا صندلی بگیری.";
        return (false, "", hint);
    }

    /// <summary>Can the council sit here tonight? Night, the chief's
    /// house or the square, a living ruler, enough members able to
    /// come, an agenda the village really has, and not twice in
    /// one night.</summary>
    public CouncilStatus CouncilAvailability(
        int currentDay, string playerLocationId, DayPart part,
        bool developerView = false)
    {
        CouncilStatus No(string reason)
        {
            (bool member, _, string hint) = CouncilMembership(currentDay);
            return new CouncilStatus(false, reason, "", "", member,
                member ? "عضو شورا هستی و رأی داری"
                    : "ناظر شورا هستی؛ هنوز رأی نداری", hint);
        }
        if (Player is null) return No("بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId is not ("chief-house" or "square"))
            return No("شورا شب‌ها در خانه کدخدا یا میدان می‌نشیند؛ اول خودت را به یکی از آن دو برسان.");
        if (part != DayPart.Night)
            return No("شورا کار شب است؛ فانوس‌ها که روشن شد، در خانه کدخدا یا میدان جمع می‌شوند. وقت روز را جلو ببر تا شب شود.");
        Person? chief = RulingChief;
        if (chief is null)
            return No("روستا حاکم ندارد؛ خلأ قدرت است و کسی نیست شورا را اداره کند.");
        if (chief.ProgressOf("council-night-day") == currentDay)
            return No("شورای امشب تمام شده است؛ فانوس‌ها خاموش‌اند و فردا شب دوباره می‌شود.");
        int present = CouncilSeatIds.Count(id =>
            _byId.TryGetValue(id, out Person? p) && IsActive(p)
            && p.Id != chief.Id);
        if (present < 4)
            return No("از اعضای شورا آن‌قدر کم مانده‌اند که جلسه‌ای شکل نمی‌گیرد؛ صندلی‌های خالی بیشتر از آدم‌هاست.");
        var agenda = CouncilAgenda(chief, currentDay, developerView);
        if (agenda is null)
            return No("امشب دستور جلسه‌ای نیست؛ روستا آرام است و شورا بی‌دلیل جمع نمی‌شود.");
        (bool isMember, _, string hint) = CouncilMembership(currentDay);
        return new CouncilStatus(true, "", agenda.Value.TopicId,
            agenda.Value.TitleFa, isMember,
            isMember ? "عضو شورا هستی و رأی داری" : "ناظر شورا هستی؛ هنوز رأی نداری",
            hint);
    }

    /// <summary>How one member leans on tonight's agenda before the
    /// player says a word: character, hunger, tax, legitimacy,
    /// relationship, trust and grudge — never a coin flip, and
    /// never so fixed that lobbying cannot move it.</summary>
    private double CouncilBaseLean(Person member, Person chief,
        string topicId, int currentDay)
    {
        bool drought = _droughtScenario && currentDay is >= 31 and <= 60;
        double hunger = Math.Max(0, 60 - MeanVillageSatisfaction);
        double tax = TaxRateOf(chief);
        double lean = RelationshipSystem.Get(member, Player!.Id) * 0.12
            + RelationshipSystem.TrustOf(member, Player.Id) * 0.08
            - RelationshipSystem.GrudgeOf(member, Player.Id) * 0.30
            + (member.Satisfaction - 60) * 0.05;
        bool farhadRules = chief.Id == "farhad";

        switch (topicId)
        {
            case "tax-relief":
                lean += member.Id switch
                {
                    "arman" => 14 + hunger * 0.3,
                    "sara" => 16 + hunger * 0.4,
                    "bahram" => 10,
                    "rostam" => 12,
                    "yusuf" => 8,
                    "davud" => 7,
                    // Nader profits from a squeezed village and a
                    // weakened Farhad; under Michael he guards the
                    // treasury his rent will come from.
                    "nader" => -16,
                    _ => 4,
                };
                lean += (tax - 1.0) * 22
                    + (member.Temperament.Idealism - 40) * 0.08
                    + (drought ? 4 : 0);
                break;
            case "emergency-store":
                lean += member.Id switch
                {
                    "sara" => 20 + hunger * 0.5,
                    "arman" => 15 + hunger * 0.35,
                    "yusuf" => 14,
                    "rostam" => 8,
                    "davud" => 6,
                    // Scarcity is Bahram's and Nader's profit.
                    "bahram" => -18,
                    "nader" => -15,
                    _ => 4,
                };
                lean += hunger * 0.25 + (drought ? 5 : 0);
                break;
            case "audit-nader":
                lean += member.Id switch
                {
                    "nader" => -45,
                    "bahram" => -14,
                    "sara" => 17,
                    "arman" => 14,
                    "davud" => 10,
                    "rostam" => 9,
                    "yusuf" => 3,
                    _ => 5,
                };
                lean += (member.Temperament.Idealism - 40) * 0.12
                    - RelationshipSystem.Get(member, "nader") * 0.15
                    + RelationshipSystem.GrudgeOf(member, "nader") * 0.2;
                break;
            default: // confidence in the chief
                lean += RelationshipSystem.TrustOf(member, chief.Id) * 0.35
                    + RelationshipSystem.Get(member, chief.Id) * 0.30
                    - RelationshipSystem.GrudgeOf(member, chief.Id) * 0.45
                    + (LegitimacyOf(chief) - 50) * 0.25;
                lean += member.Id switch
                {
                    "nader" => farhadRules ? -26 : 24,
                    "bahram" => farhadRules ? -8 : 12,
                    "arman" => farhadRules ? 12 : -14,
                    "sara" => farhadRules ? 4 : -16,
                    _ => 0,
                };
                break;
        }
        return Clamp(lean, -70, 70);
    }

    private static string CouncilLeanLabelFa(double lean) => lean switch
    {
        > 18 => "دلش با پیشنهاد است",
        > 5 => "کمی مایل است",
        > -5 => "دو دل است",
        > -18 => "کمی مخالف است",
        _ => "سخت مخالف است",
    };

    private static string CouncilRoleFa(Person member) => member.Job switch
    {
        Job.Farmer => "کشاورز",
        Job.Baker => "نانوا",
        Job.Blacksmith => "آهنگر",
        Job.Trader => "تاجر بازار",
        Job.Miner => "معدنچی",
        _ => "از آدم‌های مهم روستا",
    };

    /// <summary>Opens tonight's council, or resumes the one already
    /// sitting. The night is marked the moment the lanterns are
    /// lit, so leaving and returning never restarts it.</summary>
    public CouncilView StartCouncil(int currentDay, string playerLocationId,
        DayPart part, bool developerView = false)
    {
        if (_council is { Stage: CouncilStage.Lobbying or CouncilStage.Voting } running
            && running.Day == currentDay)
            return CouncilViewOf(running, developerView);
        CouncilStatus status = CouncilAvailability(
            currentDay, playerLocationId, part, developerView);
        if (!status.Available)
            return CouncilClosedView(status.ReasonFa);
        Person chief = RulingChief!;
        var agenda = CouncilAgenda(chief, currentDay, developerView)!.Value;
        var council = new CouncilState
        {
            Chief = chief,
            TopicId = agenda.TopicId,
            TopicTitleFa = agenda.TitleFa,
            TopicDetailFa = agenda.DetailFa,
            LocationId = playerLocationId,
            Day = currentDay,
        };
        foreach (string id in CouncilSeatIds)
        {
            Person member = _byId[id];
            bool present = IsActive(member) && member.Id != chief.Id;
            council.Members.Add(new CouncilMemberState
            {
                Person = member,
                Present = present,
                AbsentReasonFa = present ? ""
                    : member.Id == chief.Id
                        ? "حاکم است و جلسه را اداره می‌کند"
                        : !member.IsAlive ? "مرده است؛ صندلی‌اش خالی است"
                        : member.IsImprisoned ? "زندانی است؛ صندلی‌اش خالی است"
                        : "از روستا رفته است؛ صندلی‌اش خالی است",
                Lean = present
                    ? CouncilBaseLean(member, chief, agenda.TopicId, currentDay)
                    : 0,
            });
        }
        (bool isMember, string seatReason, string seatHint) =
            CouncilMembership(currentDay);
        council.PlayerIsMember = isMember;
        chief.GoalProgressMutable["council-night-day"] = currentDay;
        council.MessageFa =
            $"فانوس‌ها روشن شد و شورا دور میز نشست. {chief.Name} دستور جلسه را خواند: «{agenda.TitleFa}». ";
        if (isMember
            && Player!.ProgressOf("council-seat-announced") <= 0)
        {
            Player.GoalProgressMutable["council-seat-announced"] = currentDay;
            RelationshipSystem.Adjust(chief, Player, 2);
            RelationshipSystem.Remember(chief, currentDay,
                "به غریبه در شورا صندلی دادم؛ دیگر یکی از ماست.");
            council.MessageFa +=
                $"بعد رو به تو کرد: «از امشب تو هم در شورا صندلی و رأی داری؛ {seatReason}.» ";
        }
        council.MessageFa += isMember
            ? "پیش از رأی، با چند نفرشان حرف بزن؛ بعد رأی‌گیری جلوی همه است و رأی تو هم شمرده می‌شود."
            : $"تو کنار میز ایستاده‌ای، نه دور آن: {seatHint} پیش از رأی با چند نفرشان حرف بزن یا مدرکت را رو کن.";
        _council = council;
        return CouncilViewOf(council, developerView);
    }

    /// <summary>One lobbying conversation with one member. Argument
    /// leans on the village's real hunger, tax and legitimacy;
    /// a promise is real coin owed within three days; a bribe is
    /// real coin now, refused with offence by the incorruptible
    /// and risky for everyone; evidence exists only when the
    /// player truly holds it.</summary>
    public CouncilView CouncilLobby(string memberId, CouncilMove move,
        int currentDay, bool developerView = false)
    {
        if (_council is not { Stage: CouncilStage.Lobbying } council)
            return CouncilViewOf(_council, developerView,
                "شورایی در کار نیست که کسی را قانع کنی.");
        CouncilMemberState? seat = council.Members
            .FirstOrDefault(m => m.Person.Id == memberId);
        if (seat is null || !seat.Present)
        {
            council.MessageFa = "آن صندلی خالی است؛ کسی نیست که با او حرف بزنی.";
            return CouncilViewOf(council, developerView);
        }
        if (seat.WorkedWith)
        {
            council.MessageFa =
                $"با {seat.Person.Name} امشب حرفت را زده‌ای؛ دوباره سراغش رفتن فقط خسته‌اش می‌کند.";
            return CouncilViewOf(council, developerView);
        }
        if (council.ActionsLeft <= 0)
        {
            council.MessageFa =
                "وقت حرف‌های پیش از رأی تمام شد؛ شورا منتظر رأی‌گیری است.";
            return CouncilViewOf(council, developerView);
        }
        if (!council.PlayerIsMember
            && move is CouncilMove.Promise or CouncilMove.Bribe)
        {
            council.MessageFa =
                "تو هنوز ناظری و صندلی نداری؛ قول سکه و رشوه از دهان غریبه در شورا خریدار ندارد. " +
                "با استدلال و مدرک حرفت را بزن تا روستا تو را از خود بداند.";
            return CouncilViewOf(council, developerView);
        }

        Person member = seat.Person;
        Person chief = council.Chief;
        double hunger = Math.Max(0, 60 - MeanVillageSatisfaction);
        string message;
        switch (move)
        {
            case CouncilMove.Argument:
            {
                double pressure = council.TopicId switch
                {
                    "tax-relief" => Math.Max(0, TaxRateOf(chief) - 0.8) * 14
                        + hunger * 0.25,
                    "emergency-store" => hunger * 0.45,
                    "audit-nader" => 6,
                    _ => Math.Max(0, 55 - LegitimacyOf(chief)) * 0.25,
                };
                double delta = 5 + pressure
                    + (member.Temperament.Idealism - 40) * 0.10
                    + (member.Id == "arman"
                        ? member.Temperament.Faith * 0.06 : 0)
                    + RelationshipSystem.TrustOf(member, Player!.Id) * 0.05;
                delta = Clamp(delta, 2, 22);
                seat.Lean = Clamp(seat.Lean + delta, -75, 75);
                RelationshipSystem.Adjust(member, Player, 1);
                message = member.Id switch
                {
                    "sara" => "سارا به صف نانوایی و بچه‌های گرسنه اشاره کرد: «حرفت را می‌فهمم. رأی من برای مردم است.»",
                    "arman" => "آرمان از زمین پدرش و نان زن و بچه‌ها گفت و سر تکان داد: «خدا شاهد است، این حرف حق است.»",
                    "nader" => "نادر لبخند زد و حساب کرد: «حرف قشنگی است. ببینم سودش کجاست.»",
                    _ => $"{member.Name} گوش داد و فکر کرد: «حرفت بی‌راه نیست.»",
                };
                break;
            }
            case CouncilMove.Promise:
            {
                if (Player!.ProgressOf("council-promise-due") >= currentDay
                    && Player.ProgressOf("council-promise-due") > 0)
                {
                    council.MessageFa =
                        "همین حالا یک قول پرداخت‌نشده از شورا داری؛ اول آن را ادا کن، بعد قول تازه بده.";
                    return CouncilViewOf(council, developerView);
                }
                member.GoalProgressMutable["council-promise-due"] =
                    currentDay + 3;
                member.GoalProgressMutable["council-promise-amount"] =
                    CouncilPromiseAmount;
                Player.GoalProgressMutable["council-promise-due"] =
                    currentDay + 3;
                double delta = 6
                    + member.Traits.Greed * 0.12
                    + member.Temperament.Corruptibility * 0.08
                    + RelationshipSystem.TrustOf(member, Player.Id) * 0.06;
                seat.Lean = Clamp(seat.Lean + Clamp(delta, 3, 20), -75, 75);
                message =
                    $"قول دادی تا سه روز دیگر {CouncilPromiseAmount:0} سکه به {member.Name} برسانی. {member.Name} گفت: «قولت را یادم می‌ماند؛ روستا هم یادش می‌ماند.»";
                break;
            }
            case CouncilMove.Bribe:
            {
                if (Player!.Money < CouncilBribePrice)
                {
                    council.MessageFa =
                        $"پول رشوه را نداری؛ {CouncilBribePrice:0} سکه لازم است و تو {Player.Money:0.00} سکه داری.";
                    return CouncilViewOf(council, developerView);
                }
                if (member.Temperament.Corruptibility < 20)
                {
                    seat.Lean = Clamp(seat.Lean - 12, -75, 75);
                    RelationshipSystem.Adjust(member, Player, -8);
                    member.GrudgesMutable[Player.Id] = Clamp(
                        RelationshipSystem.GrudgeOf(member, Player.Id) + 10,
                        0, 100);
                    RelationshipSystem.Remember(member, currentDay,
                        "بازیکن شب شورا خواست رأیم را بخرد؛ دستش را پس زدم.");
                    message =
                        $"{member.Name} پول را پس زد و رو ترش کرد: «رأی من فروشی نیست.» حالا از تو دلخور است.";
                    break;
                }
                Pay(Player, member, CouncilBribePrice);
                double delta = 8
                    + member.Temperament.Corruptibility * 0.16
                    + member.Traits.Greed * 0.08;
                seat.Lean = Clamp(seat.Lean + Clamp(delta, 5, 24), -75, 75);
                member.GoalProgressMutable["council-bribe-day"] = currentDay;
                RelationshipSystem.Remember(member, currentDay,
                    "بازیکن شب شورا پولم داد؛ رأیم را خرید، ولی این را کسی نباید بفهمد.");
                message =
                    $"{CouncilBribePrice:0} سکه بی‌صدا دست {member.Name} رسید. سر تکان داد، ولی چشم‌های دور میز همه‌چیز را می‌بینند.";
                // Exposure: a talkative member or a watching room
                // can carry the whisper to the chief before the vote.
                double exposure = 0.14 + member.Temperament.Talkative / 500.0;
                if (Uniform01() < exposure)
                {
                    foreach (CouncilMemberState other in council.Members)
                        if (other.Present && other.Person.Id != member.Id)
                            other.Lean = Clamp(other.Lean - 6, -75, 75);
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 3, 0, 100);
                    RecordEvent("council-bribe-exposed", currentDay,
                        council.LocationId, "player", member.Id,
                        $"پچ‌پچ رشوه شب شورا به گوش {chief.Name} رسید.",
                        part: DayPart.Night);
                    message +=
                        $" پچ‌پچش دور میز چرخید و به گوش {chief.Name} رسید؛ بقیه اعضا سرد شدند و مشروعیت جلسه ترک برداشت.";
                }
                break;
            }
            default: // Evidence
            {
                string fact = CouncilEvidenceFact(
                    council.TopicId, developerView);
                if (fact.Length == 0)
                {
                    council.MessageFa =
                        "مدرکی در دستت نیست که رو کنی؛ اول باید واقعاً چیزی بدانی، نه حدس بزنی.";
                    return CouncilViewOf(council, developerView);
                }
                double confidence = developerView ? 0.9
                    : EventSystem.ConfidenceOf(Player!, fact);
                EventSystem.Teach(member, fact, KnowledgeSource.Told,
                    Math.Min(0.85, confidence), currentDay,
                    "بازیکن شب شورا مدرکش را نشانم داد.");
                double delta = 14 + confidence * 12
                    + (member.Temperament.Idealism - 40) * 0.08;
                seat.Lean = Clamp(seat.Lean + Clamp(delta, 8, 28), -75, 75);
                message = fact switch
                {
                    "bahram-cellar" or "bahram-hoarding" =>
                        $"{member.Name} مدرک احتکار بهرام را دید و رنگش پرید: «پس گندم هست و مردم گرسنه‌اند.»",
                    "michael-plot" =>
                        $"{member.Name} آنچه از نقشه پشت پرده می‌دانستی شنید و ساکت شد: «این را باید جدی گرفت.»",
                    _ =>
                        $"{member.Name} مدرک فساد نادر را دید و ابرو در هم کشید: «دیگر نمی‌شود چشم بست.»",
                };
                break;
            }
        }
        seat.WorkedWith = true;
        council.ActionsLeft -= 1;
        council.MessageFa = message;
        return CouncilViewOf(council, developerView);
    }

    /// <summary>The lobbying ends and the vote begins. Votes are
    /// cast from each member's lean with a little human noise, but
    /// revealed one by one so the player watches the room decide.</summary>
    public CouncilView CouncilCallVote(int currentDay,
        bool developerView = false)
    {
        if (_council is not { Stage: CouncilStage.Lobbying } council)
            return CouncilViewOf(_council, developerView,
                "شورایی در کار نیست که رأی بگیرد.");
        council.Stage = CouncilStage.Voting;
        council.MessageFa =
            $"{council.Chief.Name} دستش را بالا برد: «حرف‌ها تمام شد. رأی می‌گیریم.»";
        return CouncilViewOf(council, developerView);
    }

    /// <summary>
    /// The player's own vote, once the village has given them a
    /// seat: 1 yes, -1 no, 2 abstain. An observer has no vote to
    /// cast, and the tally honestly runs without them.
    /// </summary>
    public CouncilView CouncilCastPlayerVote(int direction,
        int currentDay, bool developerView = false)
    {
        if (_council is not { Stage: CouncilStage.Lobbying
                or CouncilStage.Voting } council)
            return CouncilViewOf(_council, developerView,
                "شورایی در کار نیست که رأی بدهی.");
        if (!council.PlayerIsMember)
        {
            council.MessageFa =
                "تو ناظری و رأی نداری؛ اعضا رأی می‌دهند و تو نگاه می‌کنی. " +
                "اعتماد روستا را که به دست آوردی، صندلی و رأی هم می‌آید.";
            return CouncilViewOf(council, developerView);
        }
        if (council.PlayerVote != 0)
        {
            council.MessageFa = "رأیت را داده‌ای؛ رأی شورا پس گرفته نمی‌شود.";
            return CouncilViewOf(council, developerView);
        }
        council.PlayerVote = direction switch
        {
            1 => 1,
            -1 => -1,
            _ => 2,
        };
        council.MessageFa = council.PlayerVote switch
        {
            1 => "رأیت را دادی: موافق. دور میز سرها به طرفت چرخید.",
            -1 => "رأیت را دادی: مخالف. دور میز سرها به طرفت چرخید.",
            _ => "رأی ندادی و سرت را پایین انداختی؛ شورا این را هم دید.",
        };
        if (council.Stage == CouncilStage.Voting
            && council.Members.All(m => !m.Present || m.Vote != 0))
            return SettleCouncil(council, currentDay, developerView);
        return CouncilViewOf(council, developerView);
    }

    /// <summary>Reveals the next member's vote; after the last seat
    /// the result is settled in the village's real state.</summary>
    public CouncilView CouncilRevealVote(int currentDay,
        bool developerView = false)
    {
        if (_council is not { Stage: CouncilStage.Voting } council)
            return CouncilViewOf(_council, developerView,
                "رأی‌گیری‌ای در کار نیست.");
        CouncilMemberState? seat = council.Members
            .FirstOrDefault(m => m.Present && m.Vote == 0);
        if (seat is null)
        {
            if (council.PlayerIsMember && council.PlayerVote == 0)
            {
                council.MessageFa =
                    $"{council.Chief.Name} رو به تو کرد: «رأی تو مانده است.» موافق، مخالف، یا رأی نمی‌دهی؟";
                return CouncilViewOf(council, developerView);
            }
            return SettleCouncil(council, currentDay, developerView);
        }

        double score = seat.Lean + Uniform01() * 16 - 8;
        seat.Vote = score > 4 ? 1 : score < -4 ? -1 : 2;
        seat.VoteReasonFa = CouncilVoteReasonFa(council, seat);
        council.MessageFa = seat.Vote switch
        {
            1 => $"{seat.Person.Name} گفت: «موافقم.» {seat.VoteReasonFa}",
            -1 => $"{seat.Person.Name} گفت: «مخالفم.» {seat.VoteReasonFa}",
            _ => $"{seat.Person.Name} سرش را پایین انداخت: «رأی نمی‌دهم.» {seat.VoteReasonFa}",
        };
        if (council.Members.All(m => !m.Present || m.Vote != 0)
            && (!council.PlayerIsMember || council.PlayerVote != 0))
            return SettleCouncil(council, currentDay, developerView);
        return CouncilViewOf(council, developerView);
    }

    private string CouncilVoteReasonFa(CouncilState council,
        CouncilMemberState seat)
    {
        Person member = seat.Person;
        if (seat.Vote == 2)
            return "«نه دلم با این است، نه جرئت مخالفتش را دارم.»";
        bool yes = seat.Vote == 1;
        return (council.TopicId, member.Id, yes) switch
        {
            ("tax-relief", "sara", true) => "«مردم نان ندارند، مالیات سنگین‌ترشان نکند.»",
            ("tax-relief", "nader", false) => "«خزانه خالی شود، روستا می‌خوابد.»",
            ("emergency-store", "bahram", false) => "«ذخیره را امروز بخوریم، فردا چه؟»",
            ("emergency-store", "sara", true) => "«گندم خوابیده و بچه‌ها گرسنه‌اند؛ بازش کنید.»",
            ("audit-nader", "nader", false) => "«دفتر من به کسی مربوط نیست.»",
            ("audit-nader", _, true) => "«حساب باید روشن باشد.»",
            ("confidence", "nader", _) => council.Chief.Id == "farhad"
                ? "«روستا حاکم تازه می‌خواهد.»"
                : "«حاکم همین است که هست.»",
            (_, "arman", _) => yes
                ? "«برای زن و بچه‌های روستا، موافقم.»"
                : "«این راه درستی نیست.»",
            _ => yes ? "«به نفع روستاست.»" : "«به ضرر روستاست.»",
        };
    }

    /// <summary>The tally becomes village reality: tax, store,
    /// audit or confidence is executed through the same ledger and
    /// legitimacy the daily simulation uses. A tie is a compromise
    /// with its own consequence, never a dead end. Losers remember.</summary>
    private CouncilView SettleCouncil(CouncilState council, int currentDay,
        bool developerView)
    {
        Person chief = council.Chief;
        int yes = council.Members.Count(m => m.Vote == 1)
            + (council.PlayerVote == 1 ? 1 : 0);
        int no = council.Members.Count(m => m.Vote == -1)
            + (council.PlayerVote == -1 ? 1 : 0);
        bool passed = yes > no;
        bool tie = yes == no;
        double strength = passed ? 1.0 : tie ? 0.5 : 0.0;
        string outcome;

        switch (council.TopicId)
        {
            case "tax-relief":
                if (strength > 0)
                {
                    chief.GoalProgressMutable["tax-rate"] = Math.Max(0.5,
                        TaxRateOf(chief) - 0.2 * strength);
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) + 4 * strength, 0, 100);
                    foreach (PopulationGroup group in Population.Groups)
                        group.Satisfaction = Clamp(
                            group.Satisfaction + 2 * strength, 0, 100);
                    outcome = tie
                        ? "رأی مساوی شد؛ شورا راه میانه را گرفت و مالیات کمی سبک شد."
                        : "مالیات روستا سبک‌تر شد و مردم نفس کشیدند.";
                }
                else
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 3, 0, 100);
                    outcome =
                        "پیشنهاد رد شد؛ مالیات همان ماند و غرغر بازار بلندتر شد.";
                }
                break;
            case "emergency-store":
            {
                Person baker = RoleHolder(Job.Baker) ?? _byId["yusuf"];
                double qty = Math.Min(6 * strength,
                    chief.InventoryMutable[Good.Wheat]);
                if (qty > 0 && IsActive(baker))
                {
                    chief.InventoryMutable[Good.Wheat] -= qty;
                    baker.InventoryMutable[Good.Wheat] += qty;
                    Pay(baker, chief,
                        qty * ComputePrices()[Good.Wheat] * 0.5);
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) + 4 * strength, 0, 100);
                    foreach (PopulationGroup group in Population.Groups)
                        group.Satisfaction = Clamp(
                            group.Satisfaction + 3 * strength, 0, 100);
                    outcome = tie
                        ? $"رأی مساوی شد؛ نیمی از راه باز شد و {qty:0.0} واحد گندم انبار به نانوایی رسید."
                        : $"انبار اضطراری باز شد و {qty:0.0} واحد گندم به نانوایی رسید؛ فردا نان بیشتری هست.";
                }
                else
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 4, 0, 100);
                    outcome =
                        "پیشنهاد رد شد؛ در انبار بسته ماند و صف نانوایی این را فراموش نمی‌کند.";
                }
                break;
            }
            case "audit-nader":
            {
                Person nader = _byId["nader"];
                if (passed)
                {
                    double fine = Pay(nader, chief,
                        Math.Min(25, nader.Money * 0.15));
                    EventSystem.Teach(chief, "nader-corruption",
                        KnowledgeSource.Told, 0.85, currentDay,
                        "شورا دفتر نادر را باز کرد.");
                    foreach (CouncilMemberState seat in council.Members)
                        if (seat.Present)
                            EventSystem.Teach(seat.Person,
                                "nader-corruption", KnowledgeSource.Witnessed,
                                0.85, currentDay,
                                "شب شورا حسابرسی نادر را دیدم.");
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) + 5, 0, 100);
                    RelationshipSystem.RecordBetrayal(nader, Player!, 1.0,
                        currentDay,
                        "شورا را علیه من چرخاند و دفترم را باز کرد.");
                    outcome =
                        $"دفتر نادر باز شد و {fine:0.0} سکه جریمه به خزانه رفت. نادر این شب را فراموش نمی‌کند.";
                }
                else if (tie)
                {
                    EventSystem.Teach(chief, "nader-corruption",
                        KnowledgeSource.Told, 0.6, currentDay,
                        "شورا سر حسابرسی نادر مساوی شد.");
                    nader.GoalProgressMutable["council-audit-warned-day"] =
                        currentDay;
                    RelationshipSystem.Adjust(nader, Player!, -6);
                    outcome =
                        "رأی مساوی شد؛ حسابرسی عقب افتاد، ولی نادر فهمید شورا دنبالش است و مدرکش را جمع می‌کند.";
                }
                else
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 2, 0, 100);
                    RelationshipSystem.Adjust(nader, Player!, -8);
                    outcome =
                        "پیشنهاد رد شد؛ نادر لبخند زد و دفترش بسته ماند. کینه‌ات را هم گرفت.";
                }
                break;
            }
            default: // confidence
                if (passed)
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) + 8, 0, 100);
                    RelationshipSystem.Adjust(chief, Player!, 4);
                    outcome =
                        $"شورا به {chief.Name} رأی اعتماد داد؛ مشروعیتش جان گرفت.";
                }
                else if (tie)
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 3, 0, 100);
                    outcome =
                        $"رأی مساوی شد؛ {chief.Name} ماند، ولی همه فهمیدند نیمی از شورا دیگر پشتش نیست.";
                }
                else
                {
                    chief.GoalProgressMutable["legitimacy"] = Clamp(
                        LegitimacyOf(chief) - 10, 0, 100);
                    outcome =
                        $"شورا اعتمادش را از {chief.Name} پس گرفت؛ مشروعیتش فرو ریخت و میدان منتظر جرقه است.";
                }
                break;
        }

        // Winners and losers both remember the night; whoever the
        // player lobbied remembers whose side the stranger took.
        foreach (CouncilMemberState seat in council.Members)
        {
            if (!seat.Present || seat.Vote == 2) continue;
            bool won = (seat.Vote == 1) == passed && !tie;
            RelationshipSystem.Remember(seat.Person, currentDay,
                tie
                    ? $"شورای «{council.TopicTitleFa}» مساوی شد؛ هیچ‌کس کامل نبرد."
                    : won
                        ? $"در شورای «{council.TopicTitleFa}» رأیم برد."
                        : $"در شورای «{council.TopicTitleFa}» رأیم باخت؛ یادم می‌ماند.");
            if (seat.WorkedWith && !tie)
                RelationshipSystem.Adjust(seat.Person, Player!,
                    won ? 2 : -2);
        }
        chief.GoalProgressMutable[$"council-topic-{council.TopicId}-day"] =
            currentDay;
        council.Stage = CouncilStage.Done;
        council.ResultLabelFa = passed ? "پیشنهاد تصویب شد"
            : tie ? "رأی مساوی؛ راه میانه" : "پیشنهاد رد شد";
        council.MessageFa =
            $"رأی‌ها شمرده شد: {yes} موافق، {no} مخالف. {outcome}";
        RecordEvent($"council-{council.TopicId}", currentDay,
            council.LocationId, "player", chief.Id, council.MessageFa,
            part: DayPart.Night,
            extraWitnessIds: council.Members.Where(m => m.Present)
                .Select(m => m.Person.Id).ToList());
        return CouncilViewOf(council, developerView);
    }

    /// <summary>Council coin promises come due: paid from the
    /// player's real purse if it can, broken with a grudge and a
    /// memory if it cannot. Called as days advance.</summary>
    public IReadOnlyList<string> CheckCouncilPromises(int currentDay)
    {
        var notes = new List<string>();
        if (Player is null) return notes;
        foreach (Person member in _people)
        {
            double due = member.ProgressOf("council-promise-due");
            if (due <= 0 || currentDay < due) continue;
            double amount = member.ProgressOf("council-promise-amount");
            member.GoalProgressMutable["council-promise-due"] = 0;
            member.GoalProgressMutable["council-promise-amount"] = 0;
            if (Player.ProgressOf("council-promise-due") == due)
                Player.GoalProgressMutable["council-promise-due"] = 0;
            if (amount <= 0) continue;
            if (Player.Money >= amount && IsActive(member))
            {
                Pay(Player, member, amount);
                RelationshipSystem.AdjustTrust(member, Player.Id, 8);
                RelationshipSystem.Remember(member, currentDay,
                    "بازیکن قول شب شورا را ادا کرد؛ حرفش حرف است.");
                notes.Add(
                    $"قول شب شورا را ادا کردی: {amount:0} سکه به {member.Name} رسید.");
            }
            else
            {
                RelationshipSystem.RecordBetrayal(member, Player, 1.0,
                    currentDay, "قول سکه شب شورا را شکست.");
                notes.Add(
                    $"قول شب شورا به {member.Name} شکست؛ پولش نرسید و کینه‌اش ماند.");
            }
        }
        return notes;
    }

    public CouncilView? CurrentCouncil => _council is null
        ? null
        : CouncilViewOf(_council, developerView: false);

    private CouncilView CouncilClosedView(string message) => new(
        CouncilStage.Closed, "", "", "", "", [], 0, false, "",
        CouncilBribePrice, CouncilPromiseAmount, 0, 0, 0, "", message);

    private CouncilView CouncilViewOf(CouncilState? council,
        bool developerView, string fallback = "")
    {
        if (council is null)
            return new CouncilView(CouncilStage.None, "", "", "", "",
                [], 0, false, "", CouncilBribePrice,
                CouncilPromiseAmount, 0, 0, 0, "", fallback);
        string fact = CouncilEvidenceFact(council.TopicId, developerView);
        return new CouncilView(
            council.Stage,
            council.TopicId,
            council.TopicTitleFa,
            council.TopicDetailFa,
            council.Chief.Name,
            council.Members.Select(seat => new CouncilMemberView(
                seat.Person.Id,
                seat.Person.Name,
                CouncilRoleFa(seat.Person),
                seat.Present,
                seat.AbsentReasonFa,
                seat.Present ? CouncilLeanLabelFa(seat.Lean) : "",
                seat.Lean,
                seat.WorkedWith,
                seat.Vote switch
                {
                    1 => "موافق",
                    -1 => "مخالف",
                    2 => "رأی نداد",
                    _ => "",
                },
                seat.VoteReasonFa)).ToList(),
            council.ActionsLeft,
            fact.Length > 0,
            CouncilEvidenceLabelFa(council.TopicId),
            CouncilBribePrice,
            CouncilPromiseAmount,
            council.Members.Count(m => m.Vote == 1)
                + (council.PlayerVote == 1 ? 1 : 0),
            council.Members.Count(m => m.Vote == -1)
                + (council.PlayerVote == -1 ? 1 : 0),
            council.Members.Count(m => m.Vote == 2)
                + (council.PlayerVote == 2 ? 1 : 0),
            council.ResultLabelFa,
            council.MessageFa.Length > 0 ? council.MessageFa : fallback,
            council.PlayerIsMember,
            council.PlayerIsMember
                ? "عضو شورا هستی و رأی داری"
                : "ناظر شورا هستی؛ هنوز رأی نداری",
            council.PlayerVote switch
            {
                1 => "موافق",
                -1 => "مخالف",
                2 => "رأی ندادی",
                _ => "",
            },
            council.PlayerIsMember
                ? ""
                : CouncilMembership(council.Day).HintFa);
    }
}
