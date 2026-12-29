namespace TextGame.Core;

/// <summary>How hot a village case is right now, in words the player
/// can act on. Never a raw number in normal mode.</summary>
public enum VillageCaseState
{
    Quiet,
    Forming,
    Crisis,
    Closed,
}

/// <summary>
/// One living arc of the village as the player may honestly see it:
/// a title, a one-line state and one possible next step that already
/// exists in the game. <see cref="Revealed"/> is false while the
/// player has not learned the secret behind the case, so interfaces
/// must keep the title, text and motif vague until then.
/// </summary>
public sealed record VillageCase(
    string Id,
    string TitleFa,
    VillageCaseState State,
    string StatusFa,
    string NextStepFa,
    bool Revealed)
{
    public string StateLabelFa => State switch
    {
        VillageCaseState.Quiet => "آرام",
        VillageCaseState.Forming => "در حال شکل‌گیری",
        VillageCaseState.Crisis => "بحرانی",
        _ => "بسته‌شده",
    };
}

/// <summary>
/// The three village cases (Bahram's cellar, role succession, the
/// coup night) derived entirely from state that already exists:
/// player knowledge, plot stage/outcome, role holders and the
/// drought. No new flags and no new save fields; when the world
/// changes, the case changes with it. Normal mode only ever shows
/// what the player has learned or can see in the street; developer
/// mode sees the true state.
/// </summary>
internal static class VillageCaseBoard
{
    public static IReadOnlyList<VillageCase> For(GameSession session) =>
    [
        Cellar(session),
        Succession(session),
        Coup(session),
    ];

    private static bool Drought(GameSession s) =>
        s.CurrentDay is >= 31 and <= 60;

    // ---------------------------------------------------------- cellar

    private static VillageCase Cellar(GameSession s)
    {
        Person bahram = s.PersonById("bahram");
        bool dev = s.IsDeveloperMode;
        bool knowsCellar = dev || s.PlayerKnows("bahram-cellar");
        bool knowsHoarding = dev || s.PlayerKnows("bahram-hoarding");
        bool bahramGone = !bahram.IsAlive || bahram.LeftVillage;

        if (bahramGone)
            return knowsCellar
                ? new("cellar", "پرونده زیرزمین", VillageCaseState.Closed,
                    "بهرام دیگر در روستا نیست و راز انبارش هم با خودش رفت؛ گندم پنهان دیگر قیمت نان را نمی‌چرخاند.",
                    "به صف نانوایی نگاه کن؛ حالا گرانی، اگر باشد، از خشکسالی است نه از یک نفر.",
                    true)
                : new("cellar", "نان چرا گران است؟", VillageCaseState.Closed,
                    "سروصدای قیمت‌ها خوابیده و صف نانوایی به روال خودش برگشته است.",
                    "با نانوا و کشاورزها حرف بزن تا از حال روستا عقب نمانی.",
                    false);

        if (knowsCellar)
        {
            string devNote = dev
                ? $" گندم پنهان بهرام: \u200e{bahram.HiddenWheat:0.0}\u200e."
                : "";
            return Drought(s)
                ? new("cellar", "پرونده زیرزمین", VillageCaseState.Crisis,
                    "خشکسالی رسیده و تو می‌دانی گندم کجا خوابیده است؛ هر روزی که انبار بسته بماند، صف نان بلندتر می‌شود." + devNote,
                    "با بهرام حرف بزن: یا راضی‌اش کن زودتر بفروشد، یا جبران بده؛ یا رازش را پیش کدخدا رو کن.",
                    true)
                : new("cellar", "پرونده زیرزمین", VillageCaseState.Forming,
                    "راز انبار بهرام را می‌دانی، ولی هنوز فشار گرسنگی روستا را به انفجار نرسانده است." + devNote,
                    "با بهرام حرف بزن و از حال و قیمت‌ها بپرس؛ پیش از خشکسالی، دستت بازتر است.",
                    true);
        }

        if (knowsHoarding)
            return new("cellar", "نان چرا گران است؟",
                Drought(s) ? VillageCaseState.Crisis : VillageCaseState.Forming,
                "می‌دانی بهرام گندمش را برای قیمت بالاتر نگه می‌دارد، ولی از جای ذخیره‌اش خبر نداری.",
                "با بهرام حرف بزن و از او بخواه در خشکسالی احتکار نکند؛ یا درباره وضع مالی‌اش تحقیق کن.",
                false);

        return Drought(s)
            ? new("cellar", "نان چرا گران است؟", VillageCaseState.Forming,
                "خشکسالی رسیده، نان گران شده و صف نانوایی بوی سوءظن می‌دهد؛ انگار کسی از گرسنگی سود می‌برد.",
                "با نانوا و کشاورزها حرف بزن و از قیمت‌ها بپرس؛ در بازار گوش بسپار.",
                false)
            : new("cellar", "نان چرا گران است؟", VillageCaseState.Quiet,
                "صف نانوایی هنوز عادی است، ولی در آذرکوه قیمت‌ها همیشه بهانه‌ای برای بالا رفتن پیدا می‌کنند.",
                "با نانوا و کشاورزها حرف بزن؛ از حالشان و قیمت‌ها بپرس تا روستا را بشناسی.",
                false);
    }

    // ------------------------------------------------------ succession

    private static VillageCase Succession(GameSession s)
    {
        Person? baker = s.Baker;
        Person? smith = s.Smith;
        bool dev = s.IsDeveloperMode;

        var vacant = new List<string>();
        if (baker is null) vacant.Add("نانوایی");
        if (smith is null) vacant.Add("آهنگری");
        if (vacant.Count > 0)
            return new("succession", "تله جانشینی", VillageCaseState.Crisis,
                $"{string.Join(" و ", vacant)} بسته است و هنوز کسی از مردم روستا جای خالی را نگرفته؛ کمبودش را هر روز حس می‌کنی.",
                "به کارگاه بسته برو و برای جانشین سرمایه بگذار تا دست خالی شروع نکند، یا صبر کن کسی جلو بیاید.",
                true);

        Person b = baker!, sm = smith!;
        bool bakerSuccessor = b.Id.StartsWith("successor-");
        bool smithSuccessor = sm.Id.StartsWith("successor-");
        if (bakerSuccessor || smithSuccessor)
        {
            var fresh = new List<string>();
            if (bakerSuccessor) fresh.Add($"{b.Name} در نانوایی");
            if (smithSuccessor) fresh.Add($"{sm.Name} در آهنگری");
            bool stillWeak = (bakerSuccessor && b.Skill < 18)
                || (smithSuccessor && sm.Skill < 18);
            string devNote = dev
                ? $" مهارت نانوا \u200e{b.Skill:0}\u200e، آهنگر \u200e{sm.Skill:0}\u200e."
                : "";
            return stillWeak
                ? new("succession", "تله جانشینی", VillageCaseState.Forming,
                    $"{string.Join(" و ", fresh)} تازه سر کار آمده؛ دستش هنوز کند است و افت کیفیت را در نان و ابزار می‌بینی." + devNote,
                    "با جانشین حرف بزن و از کارش بخر؛ هر هفته‌ای که بگذرد، دستش روان‌تر می‌شود.",
                    true)
                : new("succession", "تله جانشینی", VillageCaseState.Closed,
                    $"{string.Join(" و ", fresh)} دیگر جای خودش را پیدا کرده و کارگاه دوباره سر پاست." + devNote,
                    "روستا از این تله گذشته است؛ چشم به پرونده‌های دیگر داشته باش.",
                    true);
        }

        return new("succession", "نانوا و آهنگر روستا",
            VillageCaseState.Quiet,
            $"{b.Name} و {sm.Name} سر کارشان‌اند؛ نان و ابزار روستا به دست همین دو نفر می‌چرخد.",
            "با هر دو آشنا شو؛ در روستایی به این کوچکی، نبودن یک نفر یعنی بسته شدن یک کارگاه.",
            false);
    }

    // ------------------------------------------------------------ coup

    private static VillageCase Coup(GameSession s)
    {
        Person farhad = s.PersonById("farhad");
        Person michael = s.PersonById("michael");
        bool dev = s.IsDeveloperMode;
        int stage = (int)michael.ProgressOf("plot-stage");
        int outcome = (int)michael.ProgressOf("plot-outcome");
        bool knowsPlot = dev || s.PlayerKnows("michael-plot");
        bool knowsAmbition = dev || s.PlayerKnows("michael-ambition");
        string devNote = dev
            ? $" مرحله نقشه \u200e{stage}\u200e، نتیجه \u200e{outcome}\u200e، حامیان \u200e{michael.ProgressOf("supporters"):0.0}\u200e."
            : "";

        if (outcome > 0 && stage != 1)
            return new("coup", "شب کودتا", VillageCaseState.Closed,
                $"بحران قدرت علنی شد: {Simulation.PlotOutcomeFa(outcome)}. روستا هنوز پیامد آن شب را زندگی می‌کند." + devNote,
                "با حاکم و بازنده‌های آن شب حرف بزن؛ قدرت تازه هنوز مشروعیت می‌خواهد.",
                true);

        if (michael.IsImprisoned)
            return new("coup", "شب کودتا", VillageCaseState.Forming,
                "مایکل زندانی است و فرهاد قدرت را نگه داشته، ولی سربازها و حامیان پسرش ساکت نشده‌اند." + devNote,
                "در تب اتفاق و سیاست موضعت را روشن نگه دار و با سربازها حرف بزن.",
                true);

        if (stage == 1)
            return knowsPlot
                ? new("coup", "شب کودتا", VillageCaseState.Crisis,
                    "نقشه مایکل برای گرفتن قدرت در حال اجراست و لحظه تصمیم نزدیک است؛ سکوت هم یک انتخاب است و پیامد دارد." + devNote,
                    "در تب اتفاق و سیاست موضع بگیر: به فرهاد هشدار بده، از مایکل حمایت کن، میانجی شو یا سکوت کن.",
                    true)
                : new("coup", "سایه‌ای روی خانه کدخدا",
                    VillageCaseState.Forming,
                    "سربازها بیشتر دور خانه کدخدا دیده می‌شوند و حرف‌ها در بازار نصفه می‌ماند؛ چیزی در راه است، ولی نمی‌دانی چه." + devNote,
                    "در بازار و میدان گوش بسپار و با مردم حرف بزن تا بفهمی چه خبر است.",
                    false);

        if (knowsAmbition)
            return new("coup", "سایه‌ای روی خانه کدخدا",
                VillageCaseState.Forming,
                "می‌دانی مایکل چشمش به جای پدر است، ولی از نقشه و حلقه‌اش خبر روشنی نداری." + devNote,
                "با فرهاد و مایکل حرف بزن و ببین قدرت روستا دست چه کسی است و چه کسی آن را می‌خواهد.",
                false);

        return new("coup", "سایه‌ای روی خانه کدخدا",
            VillageCaseState.Quiet,
            "فرهاد کدخداست و پسرش کنارش ایستاده؛ از دعوای قدرت خبر روشنی نداری." + devNote,
            "قدرت روستا را بشناس؛ با فرهاد و مایکل حرف بزن.",
            false);
    }
}
