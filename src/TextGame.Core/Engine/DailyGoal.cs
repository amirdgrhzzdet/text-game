namespace TextGame.Core;

/// <summary>
/// One concrete step inside today's goal. Countable steps carry a
/// real progress and target (people talked to, loaves held, coins
/// saved) so the player sees «۱/۳» move; a target of zero means the
/// step is qualitative (follow a village case) and shows no count.
/// </summary>
public sealed record DailySubGoal(
    string Id,
    string TextFa,
    int Progress,
    int Target)
{
    public bool Done => Target > 0 && Progress >= Target;

    /// <summary>Progress in Persian digits, e.g. «۱/۳»; empty for
    /// qualitative steps.</summary>
    public string ProgressLabelFa => Target > 0
        ? $"{FaDigits.Of(Progress)}/{FaDigits.Of(Target)}"
        : "";
}

/// <summary>
/// Today's goal as the player may honestly see it: one headline that
/// names the most pressing thing right now, plus the concrete steps
/// under it. Derived entirely from state that already exists (food
/// held, money, people talked to, friendships, the active promise,
/// village cases, council seat); no new flags and no new save
/// fields, so when the world changes the goal changes with it — a
/// player who already has bread, coin and friends is pointed at the
/// next thing, not read the same sentence every morning.
/// </summary>
public sealed record DailyGoal(
    string HeadlineFa,
    IReadOnlyList<DailySubGoal> SubGoals);

/// <summary>Persian digits for player-visible counts.</summary>
internal static class FaDigits
{
    public static string Of(int value)
    {
        string latin = value.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        char[] chars = latin.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] is >= '0' and <= '9')
                chars[i] = (char)('۰' + chars[i] - '0');
        return new string(chars);
    }

    public static string Of(double value, string format = "0.#") =>
        Convert(value.ToString(format,
            System.Globalization.CultureInfo.InvariantCulture));

    private static string Convert(string latin)
    {
        char[] chars = latin.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] is >= '0' and <= '9')
                chars[i] = (char)('۰' + chars[i] - '0');
            else if (chars[i] == '.')
                chars[i] = '٫';
        return new string(chars);
    }
}

internal static class DailyGoalBoard
{
    public static DailyGoal For(GameSession s)
    {
        Person player = s.Player;
        int food = FoodUnits(player);
        int bread = (int)Math.Floor(player.Inventory[Good.Bread]);
        bool drought = s.CurrentDay is >= 31 and <= 60;
        int foodTarget = drought || s.CurrentDay >= 25 ? 3 : 2;
        int talked = s.LastDialogueChoices.Count;
        int friends = s.People.Count(p =>
            p.IsAlive && !p.LeftVillage
            && RelationshipSystem.Get(p, player.Id) >= 15);
        double money = player.Money;
        Commitment? promise =
            s.Commitment is { Status: CommitmentStatus.Active } c ? c : null;
        IReadOnlyList<VillageCase> cases = s.VillageCases;
        VillageCase? crisis = cases.FirstOrDefault(
            c => c.State == VillageCaseState.Crisis);
        VillageCase? forming = cases.FirstOrDefault(
            c => c.State == VillageCaseState.Forming);
        bool councilMember =
            s.Simulation.CouncilMembership(s.CurrentDay).IsMember;

        var subGoals = new List<DailySubGoal>
        {
            FoodStep(food, bread, foodTarget, drought),
            PeopleStep(talked, friends),
            promise is not null
                ? PromiseStep(s, promise)
                : MoneyStep(money, s.WorkedToday),
            VillageStep(crisis, forming, councilMember),
        };

        string headline;
        if (s.PlayerDown)
            headline = "از پا افتاده‌ای؛ اول باید به هوش بیایی و جانت را برگردانی.";
        else if (food == 0)
            headline = "امشب چیزی برای خوردن نداری؛ همین امروز از نانوایی نان یا از بازار آش بخر، وگرنه گرسنه می‌خوابی.";
        else if (promise is not null && promise.DeadlineDay <= s.CurrentDay)
            headline = $"مهلت قولی که به {GiverName(s, promise)} دادی امروز تمام می‌شود؛ «{promise.Title}» را همین امروز به سرانجام برسان.";
        else if (promise is not null && promise.DeadlineDay == s.CurrentDay + 1)
            headline = $"فردا مهلت قولی که به {GiverName(s, promise)} دادی تمام می‌شود؛ «{promise.Title}» را عقب نینداز.";
        else if (crisis is not null)
            headline = $"پرونده «{crisis.TitleFa}» بحرانی شده است؛ امروز نمی‌شود از کنارش گذشت.";
        else if (food < foodTarget && money < s.Prices[Good.Bread])
            headline = "غذا کم داری و پول خریدش را هم نداری؛ امروز در مزرعه، معدن یا بازار کار کن تا هم سکه بگیری هم نان.";
        else if (talked < 3)
            headline = "تازه به روستا آمده‌ای و کسی تو را نمی‌شناسد؛ امروز با چند نفر حرف بزن و جای خودت را پیدا کن.";
        else if (money < 15)
            headline = "کیسه‌ات سبک شده است؛ امروز کار کن تا برای نان فردا دستت خالی نماند.";
        else if (s.CurrentDay is >= 24 and <= 30 && food < foodTarget)
            headline = "خشکسالی نزدیک است و انبارت خالی است؛ تا قیمت‌ها بالا نرفته نان و سکه ذخیره کن.";
        else if (food < foodTarget)
            headline = bread == 0
                ? "نانت تمام شده است؛ امروز از نانوایی نان بگیر تا امشب و فردا گرسنه نمانی."
                : "برای امشب غذا داری، برای فردا نه؛ امروز یک نان دیگر بگیر تا خیالت راحت باشد.";
        else if (friends < 2)
            headline = "نان و سکه‌ات بد نیست، ولی در این روستا هنوز دوست واقعی نداری؛ امروز با کسی صمیمی‌تر شو.";
        else if (!councilMember)
            headline = "دیگر غریبه نیستی، ولی در شورا هنوز صندلی نداری؛ اعتماد کدخدا و مردم را بیشتر کن تا رأیت شمرده شود.";
        else if (forming is not null)
            headline = $"پرونده «{forming.TitleFa}» در حال شکل‌گیری است؛ امروز سرنخش را دنبال کن، پیش از آن‌که بحرانی شود.";
        else if (drought)
            headline = "خشکسالی روستا را گرفته است؛ زنده بمان و ببین کنار چه کسی می‌ایستی، چون پیامدش با تو می‌ماند.";
        else
            headline = "نان، سکه و دوست داری و در شورا هم صدایت شنیده می‌شود؛ امروز روستا را یک قدم جلو ببر و چشم به پرونده‌هایش داشته باش.";

        return new DailyGoal(headline, subGoals);
    }

    /// <summary>Whole night meals the player is carrying: each loaf,
    /// bowl of porridge or piece of meat is one night fed.</summary>
    internal static int FoodUnits(Person player) =>
        (int)Math.Floor(player.Inventory[Good.Bread])
        + (int)Math.Floor(player.Inventory[Good.Porridge])
        + (int)Math.Floor(player.Inventory[Good.Meat]);

    private static DailySubGoal FoodStep(
        int food, int bread, int target, bool drought)
    {
        string text = food switch
        {
            0 => "غذا برای امشب بخر؛ کیسه‌ات خالی است",
            1 => "یک غذای دیگر بگیر؛ برای فردا چیزی نداری",
            _ when food >= target => drought
                ? "انبار غذایت برای روزهای خشکسالی بد نیست"
                : "برای امشب و فردا غذا داری",
            _ => "غذای بیشتری ذخیره کن",
        };
        if (bread == 0 && food > 0 && food < target)
            text = "نانت تمام شده؛ از نانوایی نان بگیر";
        return new DailySubGoal("food", text,
            Math.Min(food, target), target);
    }

    private static DailySubGoal PeopleStep(int talked, int friends)
    {
        if (talked < 3)
            return new DailySubGoal("people",
                "با سه نفر از مردم روستا حرف بزن", talked, 3);
        if (talked < 6)
            return new DailySubGoal("people",
                "با آدم‌های بیشتری آشنا شو", talked, 6);
        if (friends < 2)
            return new DailySubGoal("people",
                "دو دوست واقعی در روستا پیدا کن", friends, 2);
        return new DailySubGoal("people",
            "دوست‌هایت را نگه دار؛ در روزهای سخت به کارت می‌آیند",
            Math.Min(friends, 2), 2);
    }

    private static DailySubGoal MoneyStep(double money, bool workedToday)
    {
        int coins = (int)Math.Floor(money);
        if (money < 15)
            return new DailySubGoal("money",
                workedToday
                    ? "امروز کار کرده‌ای؛ سکه‌هایت را برای نان نگه دار"
                    : "امروز در مزرعه، معدن یا بازار کار کن",
                Math.Max(0, coins), 15);
        if (money < 40)
            return new DailySubGoal("money",
                "پس‌اندازت را به چهل سکه برسان", coins, 40);
        if (money < 80)
            return new DailySubGoal("money",
                "برای روزهای سخت هشتاد سکه ذخیره کن", coins, 80);
        return new DailySubGoal("money",
            "پس‌اندازت برای روزهای سخت بد نیست", 80, 80);
    }

    private static DailySubGoal PromiseStep(
        GameSession s, Commitment promise)
    {
        int target = Math.Max(1, (int)Math.Ceiling(promise.Target));
        int progress = Math.Clamp(
            (int)Math.Floor(promise.Progress), 0, target);
        return new DailySubGoal("promise",
            $"قولی که به {GiverName(s, promise)} دادی: {promise.Title} " +
            $"(تا پایان روز {FaDigits.Of(promise.DeadlineDay)})",
            progress, target);
    }

    private static DailySubGoal VillageStep(
        VillageCase? crisis, VillageCase? forming, bool councilMember)
    {
        if (crisis is not null)
            return new DailySubGoal("village",
                $"پرونده «{crisis.TitleFa}»: {crisis.NextStepFa}", 0, 0);
        if (!councilMember)
            return new DailySubGoal("village",
                "در شورا صندلی بگیر: برای مردم کار کن و اعتماد کدخدا را به دست بیاور",
                0, 0);
        if (forming is not null)
            return new DailySubGoal("village",
                $"پرونده «{forming.TitleFa}»: {forming.NextStepFa}", 0, 0);
        return new DailySubGoal("village",
            "چشم به پرونده‌های روستا داشته باش؛ آرامش آذرکوه همیشگی نیست",
            0, 0);
    }

    private static string GiverName(GameSession s, Commitment promise) =>
        s.People.FirstOrDefault(p => p.Id == promise.GiverId)?.Name
        ?? "آن شخص";
}

/// <summary>
/// What the player wakes up to: the overnight consequences in plain
/// words, built by comparing the village as it was when the player
/// went to sleep with the village this morning. Nothing here is a
/// new save field; it is derived during AdvanceDay and kept on the
/// session for the interface to show, so an old save simply has no
/// morning report until its first new day.
/// </summary>
internal static class MorningReport
{
    internal sealed record Snapshot(
        double BreadPrice,
        double MeanSatisfaction,
        double Money,
        IReadOnlyDictionary<string, VillageCaseState> CaseStates,
        IReadOnlyDictionary<string, double> RegardTowardPlayer);

    public static Snapshot Capture(GameSession s) => new(
        s.Prices[Good.Bread],
        s.MeanSatisfaction,
        s.Player.Money,
        s.VillageCases.ToDictionary(c => c.Id, c => c.State),
        s.People.ToDictionary(
            p => p.Id,
            p => RelationshipSystem.Get(p, s.Player.Id)));

    public static IReadOnlyList<string> Build(
        GameSession s, Snapshot before, DayReport report)
    {
        var lines = new List<string>
        {
            $"☀ گزارش صبح روز {FaDigits.Of(s.CurrentDay)}",
        };

        // The player's own kitchen first: an empty bag must never be
        // discovered silently at nightfall.
        Person player = s.Player;
        int bread = (int)Math.Floor(player.Inventory[Good.Bread]);
        int food = DailyGoalBoard.FoodUnits(player);
        if (food == 0)
            lines.Add("⚠ کیسه‌ات خالی است: نه نان داری، نه آش، نه گوشت. " +
                      "اگر امروز غذا نخری، امشب گرسنه می‌خوابی و جانت کم می‌شود.");
        else if (bread == 0)
            lines.Add("نانت تمام شده است، ولی برای امشب هنوز غذا در کیسه‌ات هست؛ " +
                      "امروز از نانوایی نان بگیر تا فردا دستت خالی نماند.");
        else if (bread == 1)
            lines.Add("فقط یک نان در کیسه‌ات مانده است؛ برای امشب کافی است، برای فردا نه.");
        else
            lines.Add($"در کیسه‌ات {FaDigits.Of(bread)} نان مانده است؛ امشب گرسنه نمی‌مانی.");

        // Bread price direction, in words a buyer understands.
        double priceNow = s.Prices[Good.Bread];
        double priceDelta = priceNow - before.BreadPrice;
        string priceText = FaDigits.Of(priceNow, "0.0");
        lines.Add(priceDelta > 0.03
            ? $"قیمت نان از دیروز بالاتر رفته و حالا هر قرص حدود {priceText} سکه است."
            : priceDelta < -0.03
                ? $"قیمت نان از دیروز پایین‌تر آمده و حالا هر قرص حدود {priceText} سکه است."
                : $"قیمت نان همان حدود {priceText} سکه مانده است.");

        // The village: who went hungry, and which way the mood moved.
        double moodDelta = s.MeanSatisfaction - before.MeanSatisfaction;
        string moodMove = moodDelta >= 2
            ? "حال مردم از دیروز کمی بهتر شده است"
            : moodDelta <= -2
                ? "حال مردم از دیروز بدتر شده است"
                : "حال مردم تقریباً همان دیروز است";
        // The stock label describes this morning's shelves, which
        // can be empty even when last night's ration reached
        // everyone — say both facts without contradicting either.
        string shelves = s.Stock(Good.Bread) / Math.Max(1, s.VillagePopulation) < 0.45
            ? "انبار نان روستا برای امروز تقریباً خالی است"
            : s.VillageFoodLabelFa;
        lines.Add(report.HungryCount > 0
            ? $"دیشب {FaDigits.Of(report.HungryCount)} نفر از مردم گرسنه ماندند و {moodMove}؛ {shelves}."
            : $"دیشب سهمیه به همه رسید و کسی گرسنه نماند و {moodMove}؛ {shelves}.");

        // A case that changed state overnight is named, not buried.
        foreach (VillageCase villageCase in s.VillageCases)
            if (before.CaseStates.TryGetValue(villageCase.Id, out VillageCaseState was)
                && was != villageCase.State)
                lines.Add($"پرونده «{villageCase.TitleFa}» از «{LabelOf(was)}» " +
                          $"به «{villageCase.StateLabelFa}» رسید: {villageCase.StatusFa}");

        // The most notable change in how a villager regards the
        // player — only people the player has actually met, in
        // normal mode.
        Person? moved = null;
        double biggestMove = 0;
        foreach (Person person in s.People)
        {
            if (!person.IsAlive || person.LeftVillage) continue;
            if (!s.HasMet(person)) continue;
            if (!before.RegardTowardPlayer.TryGetValue(person.Id, out double was))
                continue;
            double move = RelationshipSystem.Get(person, player.Id) - was;
            if (Math.Abs(move) > Math.Abs(biggestMove))
            {
                biggestMove = move;
                moved = person;
            }
        }
        if (moved is not null && Math.Abs(biggestMove) >= 6)
            lines.Add(biggestMove > 0
                ? $"نگاه {moved.Name} به تو گرم‌تر شده است؛ حرف‌ها و کارهایت به گوشش رسیده."
                : $"نگاه {moved.Name} به تو سردتر شده است؛ چیزی از تو به دل گرفته است.");

        // Money that moved while the player slept (wages, debts,
        // council promises) is said out loud.
        double moneyDelta = player.Money - before.Money;
        if (Math.Abs(moneyDelta) >= 1)
            lines.Add(moneyDelta > 0
                ? $"پولت از دیروز بیشتر شده و حالا {FaDigits.Of(player.Money)} سکه داری."
                : $"پولت از دیروز کمتر شده و حالا {FaDigits.Of(player.Money)} سکه داری.");

        if (s.Commitment is { Status: CommitmentStatus.Active } promise
            && promise.DeadlineDay <= s.CurrentDay + 1)
            lines.Add(promise.DeadlineDay <= s.CurrentDay
                ? $"یادت باشد: مهلت قولی که دادی («{promise.Title}») امروز تمام می‌شود."
                : $"یادت باشد: مهلت قولی که دادی («{promise.Title}») فردا تمام می‌شود.");

        if (report.Drought && s.CurrentDay == 32)
            lines.Add("خشکسالی روستا را گرفته است؛ نان گران‌تر و صف نانوایی بلندتر می‌شود.");

        return lines;
    }

    private static string LabelOf(VillageCaseState state) => state switch
    {
        VillageCaseState.Quiet => "آرام",
        VillageCaseState.Forming => "در حال شکل‌گیری",
        VillageCaseState.Crisis => "بحرانی",
        _ => "بسته‌شده",
    };
}
