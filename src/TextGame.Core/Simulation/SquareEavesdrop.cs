namespace TextGame.Core;

/// <summary>Where one evening of listening in the square stands.</summary>
public enum EavesdropStage
{
    None,
    Listening,   // fragments are in the air; pick the true three
    Assembled,   // a story is pieced together; spread it or keep it
    Done,
    Quiet,       // honest evening: no fresh news, only daily talk
    Closed,      // wrong place, wrong hour, or today's listening spent
}

/// <summary>One overheard fragment as the interface may show it.
/// The fragment never says whether it is true; the readable signs
/// are who says it, how they could know, and whether its details
/// sit consistently beside the others.</summary>
public sealed record EavesdropFragmentView(
    int Index,
    string SpeakerName,
    string TextFa,
    string ReliabilityFa,
    string ClueFa,
    bool Selected);

/// <summary>Whether listening is possible here and now, and if
/// not, the honest reason in Persian.</summary>
public sealed record EavesdropStatus(bool Available, string ReasonFa);

/// <summary>What the interface may show about the evening's
/// listening: the fragments, the story pieced from them, and
/// after spreading or keeping it, what really followed.</summary>
public sealed record EavesdropView(
    EavesdropStage Stage,
    IReadOnlyList<EavesdropFragmentView> Fragments,
    int SelectedCount,
    int NeededCount,
    string AssembledFa,
    string ResultLabelFa,
    string MessageFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- square eavesdropping
    // Place mini-game: in the evening square the player listens
    // to the village talk and pieces one true story out of the
    // fragments — three true pieces of a fact somebody present
    // really knows, mixed with distorted pieces and daily
    // chatter. No news is invented: a story exists only when a
    // person standing in the square honestly knows the fact,
    // and a quiet evening honestly says so. Pieced right, the
    // player learns it as rumour (never proof) and may spread
    // it through the same knowledge system; pieced wrong and
    // spread, the false story comes back as an innocent
    // person's grudge and a distorted rumour walking the
    // village. Kept, a wrong story is only a weak suspicion.

    private sealed record NewsDef(
        string Id, string[] Facts, string SubjectId, string InnocentId,
        string TrueDetailFa, string DistortedDetailFa,
        string[] TrueFragments, string[] DistortedFragments);

    private static readonly NewsDef[] SquareNews =
    [
        new("nader-corruption",
            ["nader-corruption", "nader-rent-seeking"], "nader", "davud",
            "نادر از معامله‌های بازار سهم پنهانی می‌گیرد؛ دفترش دو رو دارد و گرانی اول جیب او را پر می‌کند.",
            "داوود از آهن معدن سهم پنهانی برمی‌دارد و گرانی کار آهنگر است، نه نادر.",
            [
                "«دفتر نادر دو ستون دارد؛ یکی برای چشم مردم، یکی برای خودش.»",
                "«گندمی که از بازار رد می‌شود، پیش از رسیدن به نانوایی یک سهمش گم می‌شود.»",
                "«هر وقت قیمت بالا می‌رود، اول دست نادر پر می‌شود، بعد بقیه خبردار می‌شوند.»",
            ],
            [
                "«می‌گویند داوود از آهن معدن سهم پنهانی برمی‌دارد و در دفترش نمی‌نویسد.»",
                "«قیمت‌ها را آهنگر بالا می‌برد؛ نادر فقط فروشنده است و تقصیری ندارد.»",
            ]),
        new("bahram-cellar",
            ["bahram-cellar", "bahram-hoarding"], "bahram", "arman",
            "بهرام گندم را زیر خانه‌اش پنهان کرده و در گرانی، کم‌کم و گران می‌فروشد.",
            "آرمان گندم روستا را در انبار مزرعه‌اش قایم کرده و به کسی نمی‌دهد.",
            [
                "«شب‌ها از زیر خانه بهرام بوی گندم تازه می‌آید، ولی در بازار گندمی نیست.»",
                "«کیسه‌ها را نصفه‌شب می‌برد پایین؛ صبحش می‌گوید انبارم خالی است.»",
                "«هر بار نان گران‌تر می‌شود، بهرام یک کیسه تازه برای فروش رو می‌کند.»",
            ],
            [
                "«می‌گویند آرمان گندم‌ها را در انبار مزرعه‌اش قایم کرده و درش را قفل زده.»",
                "«بهرام خودش هم گرسنه است؛ هر چه دارد از مزرعه آرمان دزدیده شده.»",
            ]),
        new("michael-plot",
            ["michael-plot", "michael-ambition"], "michael", "amirhossein",
            "مایکل سرباز و هوادار جمع می‌کند تا قدرت را از پدرش فرهاد بگیرد.",
            "امیرحسین دارد جوان‌های روستا را برای شورش علیه کدخدا جمع می‌کند.",
            [
                "«سربازهای مایکل شب‌ها جدا از بقیه تمرین می‌کنند و به خود او قسم خورده‌اند.»",
                "«به هر کس قول زمین و سکه می‌دهد، اگر روز موعود کنارش بایستد.»",
                "«پیش مردم از پدرش بد می‌گوید تا کدخدا را ضعیف نشان بدهد.»",
            ],
            [
                "«می‌گویند امیرحسین جوان‌ها را دور خودش جمع کرده و خواب شورش می‌بیند.»",
                "«مایکل فقط دنبال خوش‌گذرانی است؛ قدرت را امیرحسین می‌خواهد.»",
            ]),
        new("nader-arman-funding",
            ["nader-arman-funding"], "nader", "sara",
            "پول موعظه‌ها و سخت‌گیری‌های آرمان از کیسه نادر می‌آید.",
            "سارا برای موعظه‌های آرمان پول می‌دهد تا مردم را به مزرعه‌اش بکشاند.",
            [
                "«کیسه سکه را خودم دیدم که از دکان نادر به خانه آرمان رفت.»",
                "«از وقتی پول رسید، موعظه‌های آرمان تندتر و مجلس‌هایش شلوغ‌تر شد.»",
                "«نادر به دین آرمان کاری ندارد؛ به شلوغی دور او کار دارد.»",
            ],
            [
                "«می‌گویند سارا پول موعظه‌ها را می‌دهد تا کارگر برای مزرعه‌اش جمع کند.»",
                "«آرمان از سارا سکه می‌گیرد و برای همین از او بد نمی‌گوید.»",
            ]),
        new("tool-theft",
            ["tool-theft"], "kaveh", "amirhossein",
            "ابزار رستم را کاوه برداشته؛ ابزار گم‌شده پیش او دیده شده است.",
            "امیرحسین ابزار رستم را از معدن برداشته و پنهان کرده است.",
            [
                "«ابزار رستم از همان روزی گم شد که کاوه شیفتش را عوض کرد.»",
                "«دسته ابزارش را شناختم؛ همان خط و خش قدیمی را داشت و دست کاوه بود.»",
                "«کاوه از آن روز از رستم دوری می‌کند و چشمش را می‌دزدد.»",
            ],
            [
                "«می‌گویند امیرحسین دور معدن می‌چرخیده و ابزار را همان برداشته.»",
                "«کاوه بی‌گناه است؛ جوان بیکار روستا هر چه گم شود گردنش می‌افتد.»",
            ]),
        new("soldier-betrayal",
            ["soldier-betrayal"], "michael", "farhad",
            "بخشی از سربازها وفاداری‌شان را به مایکل فروخته‌اند و دستور او را می‌برند.",
            "فرهاد سربازهای خودش را خریده تا علیه روستا بایستند.",
            [
                "«سربازهایی که نان کدخدا را می‌خورند، شب گزارششان را به مایکل می‌دهند.»",
                "«سکه‌های تازه در جیبشان است و اسم مایکل را با احترام می‌آورند.»",
                "«روز درگیری معلوم نیست کنار کدخدا بایستند یا روبه‌رویش.»",
            ],
            [
                "«می‌گویند فرهاد سربازها را خریده تا مردم را بترساند.»",
                "«مایکل از سربازها خبر ندارد؛ این‌ها بازی خود کدخداست.»",
            ]),
        new("arman-preaching",
            ["arman-preaching", "servants-of-god"], "arman", "mina",
            "آرمان شاخه سخت‌گیر خودش را می‌سازد و بر پوشش و رفت‌وآمد زن‌ها فشار می‌آورد.",
            "مینا زن‌های روستا را علیه دین و خانواده تحریک می‌کند.",
            [
                "«آرمان می‌گوید بندگان خدا از بقیه جدایند و قانون خودشان را دارند.»",
                "«زن‌ها را سر راه نگه می‌دارند و از پوشش و رفتنشان بازخواست می‌کنند.»",
                "«هر هفته آدم تازه‌ای به مجلسش می‌رود و از خانواده‌اش دورتر می‌شود.»",
            ],
            [
                "«می‌گویند مینا زن‌ها را جمع می‌کند و علیه دین حرف می‌زند.»",
                "«فشار روی زن‌ها کار میناست؛ آرمان فقط موعظه می‌کند.»",
            ]),
        new("nader-mercenary",
            ["nader-mercenary", "nader-raid"], "nader", "kaveh",
            "نادر با آدم‌های بیرون روستا قرار دارد و برای روز مبادا مزدور نگه داشته است.",
            "کاوه دزدهای بیرون روستا را به آذرکوه راه داده است.",
            [
                "«غریبه‌ها شب به دکان نادر می‌آیند و پیش از صبح از روستا می‌روند.»",
                "«سکه‌ای که به آن‌ها می‌رسد از فروش بازار نیست؛ برای کار دیگری است.»",
                "«نادر اگر روزی گیر بیفتد، تنها نمی‌ماند؛ آدم‌هایش بیرون منتظرند.»",
            ],
            [
                "«می‌گویند کاوه راه دزدها را به روستا نشان داده و سهم گرفته.»",
                "«غریبه‌ها دوست کاوه‌اند؛ نادر از آن‌ها خبر ندارد.»",
            ]),
    ];

    private static readonly string[] SquareChatter =
    [
        "«نان امروز سبک‌تر بود؛ یوسف می‌گوید گندم تازه هنوز نرسیده.»",
        "«بز همسایه دوباره رفته توی مزرعه؛ صدای دادش تا میدان آمد.»",
        "«اگر باران بیاید، راه معدن گل می‌شود و آهن دیر می‌رسد.»",
        "«دخترم برای زمستان پشم می‌بافد؛ دست‌هایش از حالا خسته است.»",
        "«چاه میدان کم‌آب شده؛ صبح زود باید دلو را انداخت.»",
        "«قیمت چوب بالا رفته؛ زمستان امسال هیزم را باید شمرد.»",
        "«سگ‌های ده دیشب تا صبح پارس کردند؛ شاید گرگ نزدیک شده.»",
        "«مادر پیرم می‌گوید امسال گندم از پارسال دیرتر می‌رسد.»",
    ];

    private enum FragmentKind { True, Distorted, Chatter }

    private sealed class EavesdropFragment
    {
        public string SpeakerId = "";
        public string TextFa = "";
        public string ReliabilityFa = "";
        public string ClueFa = "";
        public FragmentKind Kind;
        public bool Selected;
    }

    private sealed class EavesdropState
    {
        public NewsDef? News;
        public List<EavesdropFragment> Fragments = new();
        public EavesdropStage Stage = EavesdropStage.Listening;
        public bool Correct;
        public string AssembledFa = "";
        public string ResultLabelFa = "";
        public string MessageFa = "";
    }

    private EavesdropState? _eavesdrop;

    private const int EavesdropNeeded = 3;

    private bool EavesdroppedToday(int currentDay) =>
        Player is not null
        && Player.ProgressOf("eavesdrop-day") == currentDay;

    /// <summary>Can the player listen here? Evening, in the
    /// square, with people actually standing there, and the
    /// day's listening not already spent — leaving and returning
    /// never resets it.</summary>
    public EavesdropStatus EavesdropAvailability(
        int currentDay, string playerLocationId, DayPart part)
    {
        if (Player is null)
            return new EavesdropStatus(false, "بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId != "square")
            return new EavesdropStatus(false,
                "حرف‌های روستا عصر در میدان می‌چرخد؛ اول به میدان برو.");
        if (part != DayPart.Evening)
            return new EavesdropStatus(false,
                "مردم عصر دور چاه و نیمکت‌های میدان جمع می‌شوند و حرف می‌زنند؛ آن وقت برگرد.");
        if (PresentInSquare().Count < 3)
            return new EavesdropStatus(false,
                "میدان خالی است و کسی نمانده که حرفش را بشنوی.");
        if (EavesdroppedToday(currentDay)
            && _eavesdrop is not
                { Stage: EavesdropStage.Listening or EavesdropStage.Assembled })
            return new EavesdropStatus(false,
                "امروز عصر حرف‌های میدان را شنیده‌ای؛ خبر تازه فردا می‌آید، اگر بیاید.");
        return new EavesdropStatus(true, "");
    }

    private List<Person> PresentInSquare() =>
        _people.Where(p => p.LocationId == "square" && IsActive(p)).ToList();

    /// <summary>News somebody standing in the square honestly
    /// knows and the player does not already hold at rumour
    /// strength. The subject's own knowledge does not count —
    /// nobody gossips their own secret in the square — and a
    /// story already attempted stays out of the talk for a few
    /// days, so the same news cannot be farmed every evening.</summary>
    private (NewsDef News, List<Person> Knowers)? FreshSquareNews(
        int currentDay, List<Person> present)
    {
        (NewsDef News, List<Person> Knowers, int Learned, double Conf)? best =
            null;
        foreach (NewsDef news in SquareNews)
        {
            if (news.Facts.Any(f =>
                    EventSystem.ConfidenceOf(Player!, f) >= 0.5))
                continue;
            double attempted =
                Player!.ProgressOf($"eavesdrop-{news.Id}-day");
            if (attempted > 0 && currentDay - attempted < 4) continue;
            var knowers = new List<Person>();
            int learned = 0;
            double conf = 0;
            foreach (Person person in present)
            {
                if (person.Id == news.SubjectId) continue;
                foreach (string fact in news.Facts)
                {
                    if (!person.Knowledge.TryGetValue(fact,
                            out KnowledgeEntry? entry)
                        || entry.Confidence < 0.5)
                        continue;
                    if (!knowers.Contains(person)) knowers.Add(person);
                    learned = Math.Max(learned, entry.LearnedDay);
                    conf = Math.Max(conf, entry.Confidence);
                }
            }
            if (knowers.Count == 0) continue;
            if (best is null || learned > best.Value.Learned
                || (learned == best.Value.Learned && conf > best.Value.Conf))
                best = (news, knowers, learned, conf);
        }
        return best is null ? null : (best.Value.News, best.Value.Knowers);
    }

    private string ReliabilityOf(Person speaker, NewsDef news)
    {
        KnowledgeEntry? entry = news.Facts
            .Select(f => speaker.Knowledge.TryGetValue(f,
                out KnowledgeEntry? e) ? e : null)
            .Where(e => e is not null && e.Confidence >= 0.5)
            .OrderByDescending(e => e!.Confidence)
            .FirstOrDefault();
        return entry?.Source switch
        {
            KnowledgeSource.Witnessed => "خودش نزدیک ماجرا بوده",
            KnowledgeSource.Told => "از آدم مطمئنی شنیده",
            _ => "حرف مردم را تکرار می‌کند",
        };
    }

    /// <summary>Starts the evening's listening, or resumes the
    /// one already under way. The day is marked the moment
    /// listening starts. With no fresh news the evening is
    /// honestly quiet: daily talk only, no invented story.</summary>
    public EavesdropView StartEavesdrop(
        int currentDay, string playerLocationId, DayPart part)
    {
        EavesdropView Refused(string message) => new(
            EavesdropStage.Closed, [], 0, EavesdropNeeded, "", "",
            message);

        if (Player is null) return Refused("بازیکنی در این شبیه‌سازی نیست.");
        if (_eavesdrop is
            { Stage: EavesdropStage.Listening or EavesdropStage.Assembled }
            running)
            return EavesdropViewOf(running);
        EavesdropStatus status =
            EavesdropAvailability(currentDay, playerLocationId, part);
        if (!status.Available) return Refused(status.ReasonFa);

        List<Person> present = PresentInSquare();
        Player.GoalProgressMutable["eavesdrop-day"] = currentDay;
        var state = new EavesdropState();

        (NewsDef News, List<Person> Knowers)? fresh =
            FreshSquareNews(currentDay, present);
        if (fresh is null)
        {
            state.Stage = EavesdropStage.Quiet;
            state.ResultLabelFa = "میدان آرام است";
            state.MessageFa =
                "امشب خبر تازه‌ای در میدان نیست؛ مردم از نان و باران و هیزم می‌گویند و حرف‌ها به جایی نمی‌رسد. چیزی را از خودت نساز؛ فردا شاید خبری باشد.";
            List<Person> talkers = present
                .OrderBy(_ => Uniform01()).Take(4).ToList();
            for (int i = 0; i < talkers.Count; i++)
                state.Fragments.Add(new EavesdropFragment
                {
                    SpeakerId = talkers[i].Id,
                    TextFa = SquareChatter[
                        (currentDay + i * 3) % SquareChatter.Length],
                    ReliabilityFa = "حرف روزمره می‌زند",
                    ClueFa = "از زندگی روزانه می‌گوید، نه از خبری پنهان.",
                    Kind = FragmentKind.Chatter,
                });
            _eavesdrop = state;
            return EavesdropViewOf(state);
        }

        (NewsDef news, List<Person> knowers) = fresh.Value;
        state.News = news;
        Player.GoalProgressMutable[$"eavesdrop-{news.Id}-day"] = currentDay;

        // True pieces come from the people who really know;
        // distorted pieces from mouths that only guess, and
        // daily chatter fills the square around them.
        List<Person> others = present
            .Where(p => !knowers.Contains(p) && p.Id != news.SubjectId)
            .OrderBy(_ => Uniform01()).ToList();
        for (int i = 0; i < news.TrueFragments.Length; i++)
        {
            Person speaker = knowers[i % knowers.Count];
            state.Fragments.Add(new EavesdropFragment
            {
                SpeakerId = speaker.Id,
                TextFa = news.TrueFragments[i],
                ReliabilityFa = ReliabilityOf(speaker, news),
                ClueFa = "جزئیات مشخص دارد و با تکه‌های هم‌جنسش جور درمی‌آید.",
                Kind = FragmentKind.True,
            });
        }
        for (int i = 0; i < news.DistortedFragments.Length; i++)
        {
            Person speaker = others.Count > 0
                ? others[i % others.Count]
                : knowers[i % knowers.Count];
            state.Fragments.Add(new EavesdropFragment
            {
                SpeakerId = speaker.Id,
                TextFa = news.DistortedFragments[i],
                ReliabilityFa = "حرفش پر از حدس و اغراق است",
                ClueFa = "شخص و جزئیاتش با حرف‌های مشخص‌تر نمی‌خواند.",
                Kind = FragmentKind.Distorted,
            });
        }
        List<Person> chatterers = present
            .Where(p => p.Id != news.SubjectId)
            .OrderBy(_ => Uniform01()).Take(3).ToList();
        for (int i = 0; i < chatterers.Count; i++)
            state.Fragments.Add(new EavesdropFragment
            {
                SpeakerId = chatterers[i].Id,
                TextFa = SquareChatter[
                    (currentDay + i * 3 + 1) % SquareChatter.Length],
                ReliabilityFa = "حرف روزمره می‌زند",
                ClueFa = "از زندگی روزانه می‌گوید، نه از خبری پنهان.",
                Kind = FragmentKind.Chatter,
            });

        state.Fragments = state.Fragments
            .OrderBy(_ => Uniform01()).ToList();
        state.MessageFa =
            "غروب میدان شلوغ است. میان حرف‌های مردم، تکه‌های یک خبر می‌چرخد. سه تکه‌ای را که به هم می‌خورند انتخاب کن؛ به گوینده و جزئیاتش نگاه کن، نه به بلندی صدا.";
        _eavesdrop = state;
        return EavesdropViewOf(state);
    }

    /// <summary>Marks or unmarks one fragment. Invalid input
    /// changes nothing and invents no knowledge.</summary>
    public EavesdropView ToggleEavesdropFragment(int index)
    {
        if (_eavesdrop is not { Stage: EavesdropStage.Listening } state)
            return EavesdropViewOf(_eavesdrop, "الآن حرفی در میدان نیست که بچینی.");
        if (index < 0 || index >= state.Fragments.Count)
        {
            state.MessageFa = "چنین تکه‌ای میان حرف‌ها نیست.";
            return EavesdropViewOf(state);
        }
        EavesdropFragment fragment = state.Fragments[index];
        if (!fragment.Selected
            && state.Fragments.Count(f => f.Selected) >= EavesdropNeeded)
        {
            state.MessageFa =
                "سه تکه انتخاب کرده‌ای؛ اول یکی را بردار، بعد تکه دیگری بگذار.";
            return EavesdropViewOf(state);
        }
        fragment.Selected = !fragment.Selected;
        return EavesdropViewOf(state);
    }

    /// <summary>Pieces the chosen fragments into one story. The
    /// story is true only when all three true pieces are in it;
    /// anything else is the distorted version, whether the
    /// player knows it yet or not.</summary>
    public EavesdropView AssembleEavesdrop()
    {
        if (_eavesdrop is not { Stage: EavesdropStage.Listening } state
            || state.News is null)
            return EavesdropViewOf(_eavesdrop, "خبری در دست نیست که بچینی.");
        List<EavesdropFragment> chosen =
            state.Fragments.Where(f => f.Selected).ToList();
        if (chosen.Count != EavesdropNeeded)
        {
            state.MessageFa =
                "خبر کامل سه تکه می‌خواهد؛ هنوز تکه‌هایت کامل نیست.";
            return EavesdropViewOf(state);
        }
        state.Correct = chosen.All(f => f.Kind == FragmentKind.True);
        state.AssembledFa = state.Correct
            ? state.News.TrueDetailFa
            : state.News.DistortedDetailFa;
        state.Stage = EavesdropStage.Assembled;
        state.ResultLabelFa = "خبری که چیدی";
        state.MessageFa =
            "تکه‌ها را کنار هم گذاشتی و این خبر از آن‌ها درآمد. حالا انتخاب با توست: همین‌جا میان مردم پخشش کنی، یا در دلت نگه داری و بعداً با مدرک قوی‌تر برگردی؟";
        return EavesdropViewOf(state);
    }

    /// <summary>Keeps the pieced story to oneself. A true story
    /// becomes rumour-strength knowledge the evidence loop and
    /// the village cases can use; a wrong one stays a weak
    /// suspicion, never the truth and never proof.</summary>
    public EavesdropView KeepEavesdrop(int currentDay)
    {
        if (_eavesdrop is not { Stage: EavesdropStage.Assembled } state
            || state.News is null)
            return EavesdropViewOf(_eavesdrop, "خبری نیست که نگه داری.");
        NewsDef news = state.News;
        if (state.Correct)
            EventSystem.Teach(Player!, news.Facts[0],
                KnowledgeSource.Rumor, 0.55, currentDay,
                news.TrueDetailFa);
        else
            EventSystem.Teach(Player!, news.Facts[0],
                KnowledgeSource.Suspected, 0.35, currentDay,
                $"گمانی از حرف‌های میدان: {news.DistortedDetailFa}");
        state.Stage = EavesdropStage.Done;
        state.ResultLabelFa = "در دلت نگه داشتی";
        state.MessageFa =
            "حرفت را نزد خودت نگه داشتی. این هنوز حرف مردم است، نه مدرک؛ ولی حالا می‌دانی کجا را باید بگردی و پیش چه کسی می‌شود رویش کرد.";
        return EavesdropViewOf(state);
    }

    /// <summary>Spreads the pieced story in the square. A true
    /// story walks the village through the same knowledge
    /// system and the subject hears who spread it; a false one
    /// lands on an innocent person, who remembers, holds a
    /// grudge, and the distorted rumour keeps walking.</summary>
    public EavesdropView SpreadEavesdrop(int currentDay)
    {
        if (_eavesdrop is not { Stage: EavesdropStage.Assembled } state
            || state.News is null)
            return EavesdropViewOf(_eavesdrop, "خبری نیست که پخش کنی.");
        NewsDef news = state.News;
        List<Person> present = PresentInSquare();
        state.Stage = EavesdropStage.Done;

        if (state.Correct)
        {
            EventSystem.Teach(Player!, news.Facts[0],
                KnowledgeSource.Rumor, 0.55, currentDay,
                news.TrueDetailFa);
            foreach (Person person in present)
            {
                if (person.Id == news.SubjectId) continue;
                EventSystem.Teach(person, news.Facts[0],
                    KnowledgeSource.Rumor, 0.5, currentDay,
                    news.TrueDetailFa);
            }
            foreach (PopulationGroup group in Population.GroupsAt("square"))
                group.KnownFactsMutable.Add(news.Facts[0]);
            Person subject = _byId[news.SubjectId];
            if (IsActive(subject))
            {
                RelationshipSystem.Adjust(subject, Player!, -4);
                subject.GrudgesMutable[Player!.Id] = Math.Clamp(
                    RelationshipSystem.GrudgeOf(subject, Player.Id) + 8,
                    0, 100);
                RelationshipSystem.Remember(subject, currentDay,
                    "بازیکن حرفم را در میدان پخش کرد؛ مردم حالا بیشتر می‌دانند.");
                EventSystem.Teach(subject, $"player-spread-{news.Id}",
                    KnowledgeSource.Told, 0.8, currentDay,
                    "بازیکن خبر را در میدان پخش کرد.");
            }
            RecordEvent("square-rumor-true", currentDay, "square",
                "player", news.SubjectId, news.TrueDetailFa,
                part: DayPart.Evening);
            state.ResultLabelFa = "خبر درست پخش شد";
            state.MessageFa =
                $"حرفت در میدان چرخید: {news.TrueDetailFa} مردم حالا این را از زبان تو شنیده‌اند و {subject.Name} هم می‌داند از کجا پخش شده؛ محتاط‌تر و دلخورتر می‌شود.";
            return EavesdropViewOf(state);
        }

        // Wrong story, spread aloud: it comes back.
        EventSystem.Teach(Player!, news.Facts[0],
            KnowledgeSource.Suspected, 0.35, currentDay,
            $"گمانی از حرف‌های میدان: {news.DistortedDetailFa}");
        string falseFact = $"false-rumor-{news.InnocentId}";
        foreach (Person person in present)
        {
            if (person.Id == news.InnocentId) continue;
            EventSystem.Teach(person, falseFact,
                KnowledgeSource.Rumor, 0.45, currentDay,
                news.DistortedDetailFa);
        }
        foreach (PopulationGroup group in Population.GroupsAt("square"))
            group.KnownFactsMutable.Add(falseFact);
        Person innocent = _byId[news.InnocentId];
        if (IsActive(innocent))
        {
            RelationshipSystem.Adjust(innocent, Player!, -10);
            RelationshipSystem.AdjustTrust(innocent, Player!.Id, -12);
            innocent.GrudgesMutable[Player.Id] = Math.Clamp(
                RelationshipSystem.GrudgeOf(innocent, Player.Id) + 18,
                0, 100);
            RelationshipSystem.Remember(innocent, currentDay,
                "بازیکن در میدان حرف نادرستی درباره‌ام پخش کرد؛ بی‌گناه بودم و یادم می‌ماند.");
            EventSystem.Teach(innocent, falseFact,
                KnowledgeSource.Told, 0.8, currentDay,
                "شایعه نادرستی درباره‌ام در میدان پخش شد.");
        }
        RecordEvent("false-rumor", currentDay, "square",
            "player", news.InnocentId, news.DistortedDetailFa,
            part: DayPart.Evening);
        state.ResultLabelFa = "شایعه تحریف‌شده پخش شد";
        state.MessageFa =
            $"تکه‌ها را اشتباه چیده بودی و حرفت همان‌طور غلط در میدان چرخید: {news.DistortedDetailFa} {innocent.Name} بی‌گناه بود؛ حرف به گوشش رسید، کینه‌ات را گرفت و شایعه حالا در روستا راه خودش را می‌رود.";
        return EavesdropViewOf(state);
    }

    /// <summary>Developer mode only: a real secret in the mouths
    /// of people standing in the square, so the scene can be
    /// seen and screenshot without waiting for the village to
    /// produce news. The fragments still come from knowledge
    /// those people honestly hold in the state.</summary>
    public string DeveloperEavesdropSetup(int currentDay)
    {
        foreach (string id in new[] { "sara", "yusuf" })
        {
            Person person = _byId[id];
            person.LocationId = "square";
            EventSystem.Teach(person, "bahram-cellar",
                KnowledgeSource.Witnessed, 0.9, currentDay,
                "گندم زیر خانه بهرام پنهان است و شب‌ها کیسه می‌برد پایین.");
        }
        if (Player is not null)
        {
            Player.KnowledgeMutable.Remove("bahram-cellar");
            Player.KnowledgeMutable.Remove("bahram-hoarding");
            Player.GoalProgressMutable.Remove("eavesdrop-day");
            Player.GoalProgressMutable.Remove("eavesdrop-bahram-cellar-day");
        }
        _eavesdrop = null;
        return "حالت توسعه‌دهنده: سارا و یوسف در میدان راز زیرزمین بهرام را می‌دانند؛ عصر است و شنود آماده است.";
    }

    public EavesdropView? CurrentEavesdrop =>
        _eavesdrop is null ? null : EavesdropViewOf(_eavesdrop);

    private EavesdropView EavesdropViewOf(
        EavesdropState? state, string fallback = "")
    {
        if (state is null)
            return new EavesdropView(EavesdropStage.None, [], 0,
                EavesdropNeeded, "", "", fallback);
        var fragments = new List<EavesdropFragmentView>(
            state.Fragments.Count);
        for (int i = 0; i < state.Fragments.Count; i++)
        {
            EavesdropFragment f = state.Fragments[i];
            fragments.Add(new EavesdropFragmentView(
                i, NameOf(f.SpeakerId), f.TextFa, f.ReliabilityFa,
                f.ClueFa, f.Selected));
        }
        return new EavesdropView(
            state.Stage, fragments,
            state.Fragments.Count(f => f.Selected), EavesdropNeeded,
            state.AssembledFa, state.ResultLabelFa,
            state.MessageFa.Length > 0 ? state.MessageFa : fallback);
    }
}
