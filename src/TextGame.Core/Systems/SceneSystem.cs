namespace TextGame.Core;

/// <summary>
/// Turns the day's important events into short visible scenes instead
/// of a dry report line. These are temporary system texts, separate
/// from the final story/dialogue Ali and his collaborator write;
/// the simulation decides what happened, this only shows it.
/// </summary>
public static class SceneSystem
{
    public static IReadOnlyList<string> FromDay(
        int day, bool drought, double foodRation, int hungryCount,
        IReadOnlyList<string> events)
    {
        var scenes = new List<string>();

        foreach (string ev in events)
        {
            string? scene = SceneFor(ev);
            if (scene is not null && !scenes.Contains(scene))
                scenes.Add(scene);
            if (scenes.Count >= 3) break;
        }

        if (scenes.Count == 0)
        {
            scenes.Add(foodRation < 0.8
                ? $"عصر روز {day} صف نانوایی ساکت‌تر از همیشه بود؛ {hungryCount} نفر با سهمیه ناقص به خانه برگشتند و بوی آش گندم بازار، جای نان را نگرفت."
                : drought
                    ? $"روز {day} زیر آفتاب خشکسالی گذشت؛ کارگرها از مزرعه برگشتند، بافنده‌ها دکان را بستند و سربازها دور میدان چشم چرخاندند."
                    : $"روز {day} روستا زندگی عادی‌اش را کرد: صبح مزرعه و معدن، ظهر بازار و نانوایی، عصر حرف و خبر در میدان.");
        }
        return scenes;
    }

    /// <summary>
    /// Builds scenes from event data — who did what, where, who saw it —
    /// instead of matching fixed sentences. The writer's final text will
    /// one day be chosen by the same event data; these system sentences
    /// are temporary and separate from dialogue content.
    /// </summary>
    public static IReadOnlyList<string> FromEvents(
        int day, bool drought, double foodRation, int hungryCount,
        IReadOnlyList<GameEvent> dayEvents,
        IReadOnlyList<string> dayEventTexts,
        Func<string, string> nameOf)
    {
        var scenes = new List<string>();
        foreach (GameEvent ev in dayEvents)
        {
            string? scene = SceneForEvent(ev, nameOf);
            if (scene is not null && !scenes.Contains(scene))
                scenes.Add(scene);
            if (scenes.Count >= 3) break;
        }
        if (scenes.Count == 0)
            return FromDay(day, drought, foodRation, hungryCount, dayEventTexts);
        return scenes;
    }

    private static string? SceneForEvent(GameEvent ev, Func<string, string> nameOf)
    {
        string actor = nameOf(ev.ActorId);
        string target = nameOf(ev.TargetId);
        string place = Locations.All.FirstOrDefault(l => l.Id == ev.LocationId)?.Name
                       ?? ev.LocationId;
        string witnesses = ev.WitnessIds.Count == 0
            ? "هیچ‌کس ندید"
            : string.Join(" و ", ev.WitnessIds.Take(3).Select(nameOf))
              + (ev.WitnessIds.Count == 1 ? " دید" : " دیدند");
        return ev.KindId switch
        {
            "tool-theft" =>
                $"در {place}، {actor} ابزار خوب {target} را برداشت و ابزار فرسوده خودش را جا گذاشت؛ {witnesses}.",
            "tool-theft-noticed" =>
                $"{actor} ابزار فرسوده را در دست چرخاند و فهمید ابزار خوبش نیست. نگاهش به {target} ماند؛ هنوز مدرکی نداشت.",
            "tool-theft-unnoticed" =>
                $"{actor} هنوز متوجه نشده ابزار خوبش عوض شده است؛ {target} در معدن ساکت‌تر از همیشه کار کرد.",
            "tool-accusation" =>
                $"در {place} صدا بالا رفت: {actor}، {target} را به دزدی ابزار متهم کرد. {ev.OutcomeFa}",
            "tool-accusation-silence" =>
                $"{actor} چیزی نگفت، ولی از آن روز در معدن کنار {target} نایستاد. سکوت هم یک جور اتهام است.",
            "arman-backs-rostam" =>
                $"{actor} جلو آمد و طرف {target} را گرفت؛ در آذرکوه، حرف او وزن دارد و همه شنیدند.",
            "kaveh-seeks-michael" =>
                $"{actor} غروب سراغ {target} رفت و از او پناه خواست. {target} لبخند زد؛ اختلاف مردم برای او سرمایه است.",
            "michael-exploits-dispute" =>
                $"{target} اختلاف معدن را در میدان تعریف کرد و گفت روستا مدیریت تازه می‌خواهد. چند نفر سر تکان دادند.",
            "cellar-rumor" =>
                $"در {place} پچ‌پچ شروع شد: می‌گویند {actor} گندم را جایی پنهان کرده است. هنوز هیچ‌کس مطمئن نیست، ولی خبر دارد راه می‌رود.",
            "cellar-discovered" =>
                $"درِ زیرزمین خانه {actor} باز شد و گندم احتکارشده جلوی چشم مردم بیرون آمد. {target} همان‌جا مصادره‌اش کرد و {actor}، بی‌حرف، به جمعیت نگاه کرد.",
            "soldier-betrayal" =>
                $"یکی از سربازهای {target} شبانه از او جدا شد و به طرف {actor} رفت؛ {witnesses}.",
            "soldier-betrayal-news" =>
                $"خبر خیانت سرباز در بازار پیچید. مردم درباره {actor} بدبین‌تر شدند و چند سرباز دیگر هم به فکر جدایی افتادند.",
            "player-bought-loyalty" =>
                $"پول بازیکن بین {target} دست‌به‌دست شد؛ {witnesses} و خبرش به گوش اربابشان هم می‌رسد.",
            "amirhossein-bought" =>
                $"در {place}، {actor} کیسه سکه را جلوی {target} گذاشت. {target} اول به پول نگاه کرد، بعد به درِ خانه کدخدا؛ و پول را برداشت.",
            "amirhossein-refuses" =>
                $"{target} پول {actor} را پس زد. {actor} خندید، ولی خنده‌اش به چشم‌هایش نرسید؛ تحقیر را یادش ماند.",
            "amirhossein-informs" =>
                $"{actor} شبانه سراغ {target} رفت و همه‌چیز را گفت: پول، نقشه و اسم‌ها. {target} همان شب سربازها را بیدار کرد.",
            "michael-plot-started" =>
                $"در {place} پچ‌پچ شروع شد: {actor} دارد برای گرفتن قدرت از {target} آدم و پول جمع می‌کند؛ {witnesses}.",
            "michael-plot-rumor" =>
                $"در {place} شایعه نقشه {actor} پیچید و هر دهان، آن را خونین‌تر کرد.",
            "forced-reconciliation" =>
                $"در {place} پدر و پسر جلوی سربازها دست دادند. دست‌ها سرد بود و هیچ‌کس باور نکرد دعوا تمام شده است.",
            "michael-revolt" =>
                $"در {place} شمشیرها بیرون آمد. {ev.OutcomeFa}",
            "farhad-arrested" =>
                $"سربازهای {actor} در {place}، {target} را گرفتند و بردند. {actor} روی جای پدرش نشست و به در نگاه کرد.",
            "farhad-poisoned" or "farhad-poisoned-dead" =>
                $"در {place}، {target} بعد از غذا افتاد. {ev.OutcomeFa}",
            "farhad-executed" =>
                $"در {place} مردم را جمع کردند. {actor} فرمان داد و {target} گردن زده شد؛ صدای میدان بعد از آن، سکوت بود.",
            "farhad-kept-prisoner" =>
                $"{actor} هنوز {target} را زنده نگه داشته است. در روستا می‌پرسند این رحم است یا حساب‌وکتاب.",
            "michael-arrested" =>
                $"نقشه {target} شکست خورد و {actor} او را زندانی کرد. سربازهای پسر، سرشان را پایین انداختند.",
            "michael-plot-failed-escape" =>
                $"نقشه {target} شکست خورد، ولی سربازهای وفادارش او را از دست {actor} بیرون کشیدند.",
            "poison-evidence" =>
                $"در {place} نشانه‌های زهر و حرف شاهدها به {target} رسید. مشروعیتش همان‌جا ترک برداشت.",
            "michael-released" =>
                $"{target} از زندان بیرون آمد؛ غرورش زخمی‌تر و کینه‌اش عمیق‌تر از روزی بود که رفت.",
            "farhad-released" =>
                $"{target} از زندان بیرون آمد و قدرت دوباره محل دعوا شد.",
            "player-gave-food" =>
                $"بازیکن در {place} نان پخش کرد و {target} یادشان ماند چه کسی در تنگی کنارشان بود.",
            _ => null,
        };
    }

    private static string? SceneFor(string ev)
    {
        if (ev.Contains("زیرزمین مخفی بهرام لو رفت"))
            return "درِ زیرزمین خانه بهرام باز شد و گندم احتکارشده جلوی چشم مردم بیرون آمد. فرهاد همان‌جا مصادره‌اش کرد و بهرام، بی‌حرف، به جمعیت نگاه کرد؛ این نگاه فراموش نمی‌شود.";
        if (ev.Contains("کاوه ابزار رستم را دزدید"))
            return "در معدن صدا بالا رفت: ابزار خوب رستم دست کاوه بود. رفاقت دو معدن‌کار همان‌جا شکست و فرهاد جریمه را جلوی همه اعلام کرد.";
        if (ev.Contains("ابزار خوب رستم گم شد"))
            return "رستم ابزار فرسوده را در دست چرخاند و به کاوه نگاه کرد. مدرکی نبود، ولی در معدن از آن روز سکوت سنگین‌تر شد.";
        if (ev.Contains("حلقه آدم‌های مایکل"))
            return "عصر در میدان، چند سرباز و کارگر دور مایکل جمع شدند. فرهاد از دور دید و چیزی نگفت؛ نادر هم دید و لبخند زد.";
        if (ev.Contains("مایکل در میدان، گناه بحران"))
            return "مایکل وسط میدان ایستاد و گناه خشکسالی را گردن پدرش انداخت. چند نفر سر تکان دادند، چند نفر به زمین نگاه کردند و سارا شروع کرد به حرف زدن.";
        if (ev.Contains("نادر خواست فرهاد را با پول نرم کند"))
            return "نادر با لبخند وارد خانه کدخدا شد و بی‌لبخند بیرون آمد. فرهاد رشوه را پس زده بود، ولی فشار دور گردنش تنگ‌تر شد.";
        if (ev.Contains("نادر بی‌سروصدا به مایکل پول رساند"))
            return "پشت دکان نادر، کیسه کوچکی دست‌به‌دست شد. مایکل آن را گرفت و نادر چیزی نگفت؛ در آذرکوه پول مجانی وجود ندارد.";
        if (ev.Contains("بهرام در اوج گرانی"))
            return "یوسف گندم را با قیمت بالا از بهرام خرید و به انبار خالی نانوایی نگاه کرد. هیچ‌کس نپرسید این گندم تا دیروز کجا بوده؛ همه حدس می‌زدند.";
        if (ev.Contains("صلیب کلیسا"))
            return "آرمان صلیب را بالای در خانه‌اش گذاشت. مریم و بچه‌ها نگاه کردند و او، سخت‌گیرتر از همیشه، در را بست.";
        if (ev.Contains("امیرحسین از سارا کشاورزی یاد گرفت"))
            return "در مزرعه، سارا دست امیرحسین را روی دسته بیل درست کرد و خندید. او دیگر فقط جوان بیکار روستا نبود.";
        if (ev.Contains("امیرحسین از بن‌بست روستا"))
            return "امیرحسین صبح زود از جاده ورودی روستا رفت. جایش در میدان خالی ماند و سارا آن روز کمتر حرف زد.";
        if (ev.Contains("مینا در کار پرخطر"))
            return "مینا با بار نادر زمین خورد و مزدش را گرفت، ولی تا خانه لنگید. پس‌اندازش بیشتر شد و بدنش کمتر.";
        if (ev.Contains("سارا از سهم خودش"))
            return "سارا سهم خودش را قسمت کرد و همان‌طور که حرف می‌زد، خبر کمکش به همه کوچه‌ها رسید.";
        if (ev.Contains("نان نانوایی تمام شد"))
            return "در نانوایی را که بستند، چند نفر دست خالی ماندند. اسم بازیکن در صف پیچید؛ مردم حافظه خوبی دارند.";
        if (ev.Contains("خشکسالی شروع شد"))
            return "آسمان صاف ماند و زمین ترک برداشت. کشاورزها به مزرعه نگاه کردند و کارگرها فهمیدند امسال نان ارزان نمی‌شود.";
        if (ev.Contains("بارندگی برگشت"))
            return "اولین باران روی بام‌ها خورد. بچه‌ها به کوچه دویدند و پیرها به آسمان نگاه کردند؛ روستا هنوز زنده بود.";
        if (ev.Contains("از ذخیره اضطراری داد"))
            return "انبار کدخدا باز شد و گندم ذخیره به نانوایی رفت. فرهاد جلوی در ایستاد تا همه ببینند چیزی دزدیده نمی‌شود.";
        if (ev.Contains("گندم وارد کرد"))
            return "گاری گندم از جاده ورودی آمد و مردم دورش جمع شدند. فرهاد حساب هر واحد را بلند خواند.";
        if (ev.Contains("نادر از سفر برگشت"))
            return "نادر با گاری گندم از شهر برگشت و قبل از سلام، قیمتش را گفت. انحصار یعنی همین.";
        if (ev.Contains("از ضعف و گرسنگی افتاد"))
            return "یکی از مردم از ضعف افتاد و دورش جمع شدند. گرسنگی در آذرکوه دیگر عدد نبود؛ بدن بود.";
        return null;
    }
}
