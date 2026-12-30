namespace TextGame.Core;

/// <summary>Where today's bakery queue stands right now.</summary>
public enum BakeryQueueStage
{
    None,
    Distributing,
    Done,
    Closed,
}

/// <summary>One group standing in the ration queue, as the interface
/// may honestly show it: how many mouths, how hungry they look, and
/// how much of their share they have received. Exact satisfaction
/// stays a developer number; normal play reads faces and words.</summary>
public sealed record BakeryQueueRow(
    string GroupId,
    string NameFa,
    int Count,
    int Need,
    int Allocated,
    string HungerLabelFa,
    string CoverageLabelFa,
    double Coverage,
    string PressureLabelFa);

/// <summary>What the interface may show about the bakery queue: the
/// baker, the loaves left on the counter, the queue's patience in
/// words, and one row per group in line.</summary>
public sealed record BakeryQueueView(
    BakeryQueueStage Stage,
    string BakerName,
    int PoolLeft,
    int PoolTotal,
    int PatienceLeft,
    string PatienceLabelFa,
    string MessageFa,
    IReadOnlyList<BakeryQueueRow> Rows,
    bool PlayerTookShare,
    int ExtraBought,
    string ResultLabelFa,
    double BreadPrice);

/// <summary>Whether the queue can start here and now, and if not,
/// the honest reason in Persian.</summary>
public sealed record BakeryQueueStatus(bool Available, string ReasonFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- bakery queue
    // Loop 2 of the gameplay stages: the ration queue. The loaves on
    // the counter are the baker's real stock minus the named
    // villagers' reserve; handing one over moves it from the baker's
    // inventory into the group's, where the daily consumption phase
    // already eats group-held bread first. Nothing is created, the
    // groups pay the baker for what they received (as they do for
    // the ordinary ration), and leaving loaves on the counter leaves
    // them for the rest of the village.

    private sealed class BakeryQueueState
    {
        public required Person Baker;
        public int Day;
        public int PoolLeft;
        public int PoolTotal;
        public int PatienceLeft;
        public BakeryQueueStage Stage = BakeryQueueStage.Distributing;
        public string MessageFa = "";
        public Dictionary<string, int> Allocated = new();
        public Dictionary<string, int> Need = new();
        public bool PlayerTookShare;
        public bool PlayerGaveShare;
        public bool SoldiersPressed;
        public bool FamiliesPressed;
        public int ExtraBought;
        public string ResultLabelFa = "";
    }

    private BakeryQueueState? _bakeryQueue;

    private static readonly string[] QueueGroupOrder =
        ["families", "laborers", "weavers", "farhad-soldiers", "michael-soldiers"];

    /// <summary>Groups that send someone to the ration queue: every
    /// background group still standing. Soldiers queue like everyone
    /// else; that is exactly where the moral pressure lives.</summary>
    private List<PopulationGroup> QueueGroups() =>
        QueueGroupOrder
            .Select(id => Population.Group(id))
            .Where(g => g.Count > 0)
            .ToList();

    private int QueueNeedOf(PopulationGroup group) =>
        Math.Max(0, group.Count
            - (int)Math.Floor(Math.Min(group.Count,
                group.InventoryMutable[Good.Bread])));

    /// <summary>Can the player run today's queue here? The baker must
    /// hold the trade and be present, there must be bread on the
    /// counter, and the queue runs once a day, morning or midday.</summary>
    public BakeryQueueStatus BakeryQueueAvailability(
        int currentDay, string playerLocationId, DayPart part)
    {
        if (Player is null)
            return new BakeryQueueStatus(false, "بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId != "bakery")
            return new BakeryQueueStatus(false,
                "صف سهمیه در نانوایی است؛ اول از جاده به نانوایی برو.");
        Person? baker = RoleHolder(Job.Baker);
        if (baker is null)
            return new BakeryQueueStatus(false,
                "نانوایی بسته است؛ نانوا نیست و هنوز کسی جایش را نگرفته است. صفی هم در کار نیست.");
        if (baker.LocationId != "bakery")
            return new BakeryQueueStatus(false,
                $"{baker.Name} الان در نانوایی نیست؛ تنور سرد است و صفی تشکیل نشده.");
        if (part is DayPart.Evening or DayPart.Night)
            return new BakeryQueueStatus(false,
                "صف سهمیه صبح و ظهر است؛ حالا مردم رفته‌اند و نان امروز تقسیم شده است.");
        if (baker.ProgressOf("queue-day") == currentDay)
            return new BakeryQueueStatus(false,
                "صف امروز را خودت تقسیم کردی؛ مردم سهمشان را برده‌اند و فردا دوباره صف می‌شود.");
        if (CounterLoaves(baker, currentDay) <= 0)
            return new BakeryQueueStatus(false,
                "روی پیشخوان نانی برای صف نمانده است؛ هرچه بود به سهمیه بقیه روستا می‌رسد.");
        return new BakeryQueueStatus(true, "");
    }

    /// <summary>
    /// Loaves the player may hand out. The baker never puts the
    /// whole bakery on the counter: one loaf stays back for each
    /// named villager, and a further share is kept for the paying
    /// customers who come after the queue — more when the stock is
    /// thin or the drought bites, less on a full morning. So on a
    /// meaningful share of days the counter honestly holds less
    /// than the queue needs and «سهم کامل» for everyone is not an
    /// option; the kept-back bread still feeds the village in the
    /// daily ration, so the choice is about fairness, not about
    /// creating or destroying bread.
    /// </summary>
    private int CounterLoaves(Person baker, int currentDay)
    {
        int stock = (int)Math.Floor(baker.InventoryMutable[Good.Bread]);
        int namedReserve = _people.Count(p => !p.LeftVillage && p.IsAlive);
        int need = QueueGroups().Sum(QueueNeedOf);
        if (need <= 0) return 0;
        bool drought = _droughtScenario && currentDay is >= 31 and <= 60;
        // The counter share of the need, varying day to day with
        // the world seed so the queue is not the same puzzle daily.
        double share = 0.82 + ((currentDay * 7 + Seed) % 5) * 0.02;
        if (drought) share -= 0.07;
        if (stock > need * 1.35) share += 0.04;
        if (stock < need) share -= 0.05;
        int counterCap = (int)Math.Floor(need * Clamp(share, 0.68, 0.95));
        return Math.Max(0, Math.Min(stock - namedReserve, counterCap));
    }

    /// <summary>Opens today's queue, or resumes it where it was left.
    /// Starting marks the day at once, so walking away and returning
    /// never resets the queue or the loaves already handed out.</summary>
    public BakeryQueueView StartBakeryQueue(
        int currentDay, string playerLocationId, DayPart part)
    {
        if (_bakeryQueue is { Stage: BakeryQueueStage.Distributing } running
            && running.Day == currentDay)
            return BakeryQueueViewOf(running);

        BakeryQueueStatus status =
            BakeryQueueAvailability(currentDay, playerLocationId, part);
        if (!status.Available)
        {
            _bakeryQueue = new BakeryQueueState
            {
                Baker = RolePerson(Job.Baker),
                Day = currentDay,
                Stage = BakeryQueueStage.Closed,
                MessageFa = status.ReasonFa,
            };
            return BakeryQueueViewOf(_bakeryQueue);
        }

        Person baker = RoleHolder(Job.Baker)!;
        List<PopulationGroup> groups = QueueGroups();
        int pool = CounterLoaves(baker, currentDay);
        int need = groups.Sum(QueueNeedOf);
        // Patience is decisions, not a clock: a hungry queue waits
        // fewer turns. Barely enough turns to serve every group
        // and still make one hard choice, never enough to dither.
        int patience = 7
            - (groups.Any(g => g.HungerStreak >= 2) ? 1 : 0)
            - (pool < need * 0.75 ? 1 : 0);
        _bakeryQueue = new BakeryQueueState
        {
            Baker = baker,
            Day = currentDay,
            PoolLeft = pool,
            PoolTotal = pool,
            PatienceLeft = Math.Clamp(patience, 5, 7),
            Need = groups.ToDictionary(g => g.Id, QueueNeedOf),
            Allocated = groups.ToDictionary(g => g.Id, _ => 0),
            MessageFa = pool >= need
                ? $"{baker.Name} پیشخوان را باز کرد. امروز نان به همه صف می‌رسد؛ " +
                  "با انصاف تقسیم کن تا مردم با دل خوش بروند."
                : $"{baker.Name} پیشخوان را باز کرد و آهسته گفت: «روی پیشخوان {pool} نان است و صف {need} نان می‌خواهد؛ " +
                  "باقی نان سهم اسم‌دارها و مشتری‌های بعد از صف است. سربازها جلو آمده‌اند و سهم کامل می‌خواهند، " +
                  "زن‌ها و بچه‌ها هم چشم به دست تو دارند. تو تقسیم کن.»",
        };
        baker.GoalProgressMutable["queue-day"] = currentDay;
        return BakeryQueueViewOf(_bakeryQueue);
    }

    /// <summary>
    /// Hands whole loaves from the counter to one group in line. The
    /// core rejects anything beyond the counter or the group's need,
    /// so no input can create bread. Each decision spends one turn
    /// of the queue's patience; when patience runs out the queue
    /// disperses and whatever was not handed out stays with the baker.
    /// </summary>
    public BakeryQueueView BakeryQueueAllocate(
        string groupId, int loaves, int currentDay)
    {
        if (_bakeryQueue is not { Stage: BakeryQueueStage.Distributing } queue
            || queue.Day != currentDay)
            return BakeryQueueViewOf(_bakeryQueue, "صفی در کار نیست.");
        if (!Population.TryGroup(groupId, out PopulationGroup group)
            || !queue.Need.ContainsKey(groupId))
        {
            queue.MessageFa = "این گروه در صف امروز نیست.";
            return BakeryQueueViewOf(queue);
        }
        int remainingNeed = queue.Need[groupId] - queue.Allocated[groupId];
        if (loaves <= 0 || loaves > queue.PoolLeft || loaves > remainingNeed)
        {
            queue.MessageFa = loaves <= 0
                ? "مقدار نان باید بیشتر از صفر باشد."
                : queue.PoolLeft <= 0
                    ? "روی پیشخوان نانی نمانده است."
                    : $"{group.NameFa} فقط {remainingNeed} نان دیگر لازم دارند؛ بیشتر از نیازشان نمی‌شود داد.";
            return BakeryQueueViewOf(queue);
        }
        if (queue.Baker.InventoryMutable[Good.Bread] < loaves)
        {
            queue.MessageFa = "نان پیشخوان تمام شده است.";
            return BakeryQueueViewOf(queue);
        }

        queue.Baker.InventoryMutable[Good.Bread] -= loaves;
        group.InventoryMutable[Good.Bread] += loaves;
        queue.Allocated[groupId] += loaves;
        queue.PoolLeft -= loaves;
        queue.PatienceLeft--;

        int stillShort = queue.Need.Sum(kv => kv.Value - queue.Allocated[kv.Key]);
        queue.MessageFa = queue.Allocated[groupId] >= queue.Need[groupId]
            ? $"{group.NameFa} سهم کاملشان را گرفتند و از صف کنار رفتند."
            : $"{loaves} نان به {group.NameFa} رسید؛ هنوز {remainingNeed - loaves} نفرشان دست خالی‌اند.";

        // The queue watches the order of hands: soldiers fed in
        // full while the families still stand empty costs patience
        // on the spot, and so does the reverse while armed men wait.
        double CoverageOf(string id) => queue.Need.GetValueOrDefault(id) <= 0
            ? 1
            : (double)queue.Allocated.GetValueOrDefault(id)
                / queue.Need[id];
        bool soldiersFull = CoverageOf("farhad-soldiers") >= 0.95
            || CoverageOf("michael-soldiers") >= 0.95;
        if (!queue.SoldiersPressed && soldiersFull
            && CoverageOf("families") < 0.5)
        {
            queue.SoldiersPressed = true;
            queue.PatienceLeft--;
            queue.MessageFa +=
                " زمزمه صف بلند شد: «سربازها سیر شدند و بچه‌ها هنوز دست خالی‌اند.» صبر صف کمتر شد.";
        }
        else if (!queue.FamiliesPressed
            && CoverageOf("families") >= 0.95
            && CoverageOf("farhad-soldiers") <= 0
            && CoverageOf("michael-soldiers") <= 0)
        {
            queue.FamiliesPressed = true;
            queue.PatienceLeft--;
            queue.MessageFa +=
                " سربازها غر زدند: «ما نگهبان این روستاییم و آخر صف ماندیم.» صبر صف کمتر شد.";
        }
        if (stillShort <= 0 || queue.PoolLeft <= 0)
            return FinishBakeryQueue(queue, currentDay, dispersed: false);
        if (queue.PatienceLeft <= 0)
            return FinishBakeryQueue(queue, currentDay, dispersed: true);
        return BakeryQueueViewOf(queue);
    }

    /// <summary>The player takes their own loaf off the counter, paid
    /// at the bread price like any buyer. In a hungry queue, people
    /// notice whose hand went first.</summary>
    public BakeryQueueView BakeryQueueTakeOwnShare(int currentDay)
    {
        if (_bakeryQueue is not { Stage: BakeryQueueStage.Distributing } queue
            || queue.Day != currentDay)
            return BakeryQueueViewOf(_bakeryQueue, "صفی در کار نیست.");
        if (queue.PlayerTookShare)
        {
            queue.MessageFa = "سهم خودت را قبلاً برداشته‌ای.";
            return BakeryQueueViewOf(queue);
        }
        if (queue.PoolLeft <= 0 || queue.Baker.InventoryMutable[Good.Bread] < 1)
        {
            queue.MessageFa = "روی پیشخوان نانی نمانده که سهمت را برداری.";
            return BakeryQueueViewOf(queue);
        }
        double price = ComputePrices()[Good.Bread];
        if (Player!.Money < price)
        {
            queue.MessageFa =
                $"پول یک نان را هم نداری ({price:0.00} سکه)؛ سهمت را نمی‌توانی بخری.";
            return BakeryQueueViewOf(queue);
        }
        queue.Baker.InventoryMutable[Good.Bread] -= 1;
        Player.InventoryMutable[Good.Bread] += 1;
        Pay(Player, queue.Baker, price);
        _playerBreadBoughtToday += 1;
        queue.PoolLeft--;
        queue.PlayerTookShare = true;
        queue.PatienceLeft--;
        queue.MessageFa = "یک نان برای خودت برداشتی و پولش را دادی. صف نگاهت کرد.";
        if (queue.PoolLeft <= 0)
            return FinishBakeryQueue(queue, currentDay, dispersed: false);
        if (queue.PatienceLeft <= 0)
            return FinishBakeryQueue(queue, currentDay, dispersed: true);
        return BakeryQueueViewOf(queue);
    }

    /// <summary>The player gives their own share to the queue: the
    /// loaf stays on the counter for whoever is still short.</summary>
    public BakeryQueueView BakeryQueueGiveOwnShare(int currentDay)
    {
        if (_bakeryQueue is not { Stage: BakeryQueueStage.Distributing } queue
            || queue.Day != currentDay)
            return BakeryQueueViewOf(_bakeryQueue, "صفی در کار نیست.");
        if (queue.PlayerTookShare || queue.PlayerGaveShare)
        {
            queue.MessageFa = "درباره سهم خودت قبلاً تصمیم گرفته‌ای.";
            return BakeryQueueViewOf(queue);
        }
        queue.PlayerGaveShare = true;
        queue.MessageFa =
            "گفتی سهم خودت هم برای صف بماند. چند نفر آهسته تشکر کردند.";
        return BakeryQueueViewOf(queue);
    }

    /// <summary>
    /// The player spends their own money to release loaves from the
    /// named villagers' reserve onto the counter for the queue. The
    /// baker is paid, the queue eats more, and the reserve really
    /// shrinks: generosity here is taken from somebody else's ration.
    /// </summary>
    public BakeryQueueView BakeryQueueBuyExtra(int loaves, int currentDay)
    {
        if (_bakeryQueue is not { Stage: BakeryQueueStage.Distributing } queue
            || queue.Day != currentDay)
            return BakeryQueueViewOf(_bakeryQueue, "صفی در کار نیست.");
        if (loaves <= 0 || loaves > 10)
        {
            queue.MessageFa = "مقدار خرید اضافه درست نیست.";
            return BakeryQueueViewOf(queue);
        }
        int reserve = (int)Math.Floor(queue.Baker.InventoryMutable[Good.Bread])
            - queue.PoolLeft;
        int stillShort = queue.Need.Sum(kv => kv.Value - queue.Allocated[kv.Key]);
        int add = Math.Min(loaves, Math.Min(reserve, stillShort));
        if (add <= 0)
        {
            queue.MessageFa = stillShort <= 0
                ? "صف دیگر نانی لازم ندارد."
                : "ذخیره‌ای نمانده که با پولت به صف برسانی.";
            return BakeryQueueViewOf(queue);
        }
        double price = ComputePrices()[Good.Bread];
        double cost = Math.Round(add * price, 2);
        if (Player!.Money < cost)
        {
            queue.MessageFa =
                $"پولت به {add} نان اضافه نمی‌رسد؛ {cost:0.00} سکه لازم است.";
            return BakeryQueueViewOf(queue);
        }
        Pay(Player, queue.Baker, cost);
        queue.PoolLeft += add;
        queue.PoolTotal += add;
        queue.ExtraBought += add;
        queue.MessageFa =
            $"با {cost:0.00} سکه از پول خودت {add} نان از ذخیره به پیشخوان صف آوردی.";
        return BakeryQueueViewOf(queue);
    }

    /// <summary>The player closes the queue early: loaves left on the
    /// counter stay with the baker for the rest of the village.</summary>
    public BakeryQueueView BakeryQueueClose(int currentDay)
    {
        if (_bakeryQueue is not { Stage: BakeryQueueStage.Distributing } queue
            || queue.Day != currentDay)
            return BakeryQueueViewOf(_bakeryQueue, "صفی در کار نیست.");
        return FinishBakeryQueue(queue, currentDay, dispersed: false);
    }

    /// <summary>
    /// Reactions land here: groups pay the baker for what they
    /// received, satisfaction, support, loyalty and collective
    /// memory move by how much of their share arrived, and open
    /// injustice (fed soldiers, hungry children) is remembered and
    /// recorded where rumour can find it.
    /// </summary>
    private BakeryQueueView FinishBakeryQueue(
        BakeryQueueState queue, int currentDay, bool dispersed)
    {
        queue.Stage = BakeryQueueStage.Done;
        double price = ComputePrices()[Good.Bread];
        List<PopulationGroup> groups = QueueGroups()
            .Where(g => queue.Need.ContainsKey(g.Id)).ToList();
        double Coverage(PopulationGroup g) => queue.Need[g.Id] <= 0
            ? 1
            : (double)queue.Allocated[g.Id] / queue.Need[g.Id];

        foreach (PopulationGroup group in groups)
        {
            int got = queue.Allocated[group.Id];
            if (got > 0 && IsActive(queue.Baker))
            {
                double paid = Math.Min(group.Money, got * price);
                group.Money -= paid;
                queue.Baker.Money += paid;
            }
            double coverage = Coverage(group);
            (double satisfaction, double support) = coverage switch
            {
                >= 0.95 => (3, 4),
                >= 0.7 => (1, 1),
                >= 0.45 => (-2, -2),
                _ => (-5, -5),
            };
            if (dispersed && coverage < 0.95)
            {
                satisfaction -= 2;
                support -= 2;
            }
            group.Satisfaction = Clamp(group.Satisfaction + satisfaction, 0, 100);
            group.SupportPlayer = Clamp(group.SupportPlayer + support, 0, 100);
            group.Remember(currentDay, coverage switch
            {
                >= 0.95 => "بازیکن در صف نانوایی سهم کامل ما را داد.",
                >= 0.7 => "در صف نانوایی بیشتر سهم ما رسید؛ چند نفر کم آوردند.",
                >= 0.45 => "در صف نانوایی سهم ما ناقص ماند و گرسنه برگشتیم.",
                _ => "در صف نانوایی تقریباً دست خالی برگشتیم؛ این را یادمان می‌ماند.",
            });
            if (coverage < 0.45)
            {
                // A hungry group blames its patron and the chief's house.
                if (group.Id == "farhad-soldiers")
                    group.LoyaltyFarhad = Clamp(group.LoyaltyFarhad - 3, 0, 100);
                else if (group.Id == "michael-soldiers")
                    group.LoyaltyMichael = Clamp(group.LoyaltyMichael - 3, 0, 100);
                else
                    group.LoyaltyFarhad = Clamp(group.LoyaltyFarhad - 2, 0, 100);
            }
        }

        PopulationGroup? families = groups.FirstOrDefault(g => g.Id == "families");
        double soldierCoverage = groups
            .Where(g => g.Id.EndsWith("soldiers"))
            .Select(Coverage).DefaultIfEmpty(0).Max();
        bool injustice = families is not null
            && soldierCoverage - Coverage(families) > 0.35
            && Coverage(families) < 0.8;
        if (injustice)
        {
            foreach (PopulationGroup group in groups.Where(
                         g => !g.Id.EndsWith("soldiers")))
            {
                group.SupportPlayer = Clamp(group.SupportPlayer - 3, 0, 100);
                group.Satisfaction = Clamp(group.Satisfaction - 2, 0, 100);
                group.Remember(currentDay,
                    "در صف نانوایی سربازها سیر شدند و بچه‌های ما گرسنه ماندند؛ بازیکن این‌طور تقسیم کرد.");
                group.KnownFactsMutable.Add("queue-injustice");
            }
            RecordEvent("queue-injustice", currentDay, "bakery", "player",
                "families",
                "در صف نانوایی سربازها سهم کامل گرفتند و خانواده‌ها گرسنه ماندند.");
        }

        bool scarcity = queue.PoolTotal
            < queue.Need.Values.Sum();
        double spread = groups.Count == 0 ? 0
            : groups.Max(Coverage) - groups.Min(Coverage);
        if (scarcity && spread <= 0.25 && !injustice)
        {
            foreach (PopulationGroup group in groups)
            {
                group.SupportPlayer = Clamp(group.SupportPlayer + 2, 0, 100);
                group.Remember(currentDay,
                    "نان کم بود ولی بازیکن در صف با انصاف تقسیم کرد؛ همه به یک اندازه کم آوردیم.");
            }
        }
        if (queue.ExtraBought > 0)
            foreach (PopulationGroup group in groups)
            {
                group.SupportPlayer = Clamp(group.SupportPlayer + 2, 0, 100);
                group.Remember(currentDay,
                    "بازیکن با پول خودش نان اضافه برای صف خرید.");
            }
        if (queue.PlayerGaveShare && scarcity)
            foreach (PopulationGroup group in groups)
                group.SupportPlayer = Clamp(group.SupportPlayer + 1, 0, 100);
        if (queue.PlayerTookShare && families is not null
            && Coverage(families) < 0.6)
        {
            families.SupportPlayer = Clamp(families.SupportPlayer - 3, 0, 100);
            families.Remember(currentDay,
                "بازیکن سهم خودش را از پیشخوان برداشت وقتی بچه‌های ما هنوز گرسنه بودند.");
        }

        int handedOut = queue.Allocated.Values.Sum();
        int stillShort = queue.Need.Sum(kv => kv.Value - queue.Allocated[kv.Key]);
        queue.ResultLabelFa = injustice
            ? "صف با خشم پراکنده شد"
            : stillShort <= 0
                ? "همه صف سیر رفتند"
                : dispersed
                    ? "صبر صف تمام شد"
                    : scarcity && spread <= 0.25
                        ? "کم بود، ولی با انصاف تقسیم شد"
                        : "صف با سهم ناقص رفت";
        queue.MessageFa = dispersed
            ? $"صبر صف تمام شد و مردم پراکنده شدند؛ {handedOut} نان تقسیم شد و " +
              $"{stillShort} نفر دست خالی ماندند. نان باقی‌مانده پیش {queue.Baker.Name} ماند."
            : stillShort <= 0
                ? $"همه صف سهمشان را گرفتند؛ {handedOut} نان تقسیم شد و مردم با دل خوش رفتند."
                : $"صف بسته شد؛ {handedOut} نان تقسیم شد و {stillShort} نفر سهم کامل نگرفتند. " +
                  $"نان باقی‌مانده روی پیشخوان برای بقیه روستا ماند.";
        RecordEvent("bakery-queue", currentDay, "bakery", "player", queue.Baker.Id,
            $"بازیکن صف نانوایی را تقسیم کرد: {handedOut} نان رسید و {stillShort} نفر کم آوردند.");
        RelationshipSystem.Remember(queue.Baker, currentDay,
            "بازیکن امروز صف سهمیه را خودش تقسیم کرد؛ مردم نگاهش می‌کردند.");
        return BakeryQueueViewOf(queue);
    }

    public BakeryQueueView? CurrentBakeryQueue =>
        _bakeryQueue is null ? null : BakeryQueueViewOf(_bakeryQueue);

    private BakeryQueueView BakeryQueueViewOf(
        BakeryQueueState? queue, string fallback = "")
    {
        if (queue is null)
            return new BakeryQueueView(
                BakeryQueueStage.None, "", 0, 0, 0, "", fallback,
                [], false, 0, "", ComputePrices()[Good.Bread]);
        string patience = queue.PatienceLeft switch
        {
            >= 6 => "صف آرام است",
            >= 4 => "صف هنوز صبر دارد",
            >= 2 => "زمزمه صف بلند شده",
            1 => "صف لب مرز است؛ یک تصمیم دیگر",
            _ => "صبر صف تمام شده",
        };
        var rows = new List<BakeryQueueRow>();
        foreach (PopulationGroup group in QueueGroups())
        {
            if (!queue.Need.ContainsKey(group.Id)) continue;
            int need = queue.Need[group.Id];
            int allocated = queue.Allocated.GetValueOrDefault(group.Id);
            double coverage = need <= 0 ? 1 : (double)allocated / need;
            string hunger = group.HungerStreak >= 2
                ? "چند روز است گرسنه‌اند"
                : group.HungerStreak == 1 || group.Satisfaction < 45
                    ? "گرسنگی در چهره‌شان پیداست"
                    : "گرسنه‌اند ولی تاب می‌آورند";
            string coverageLabel = coverage switch
            {
                >= 0.95 => "سهم کامل گرفتند",
                >= 0.7 => "بیشتر سهمشان رسید",
                >= 0.45 => "نصف سهمشان رسید",
                > 0 => "کم گرفتند",
                _ => "هنوز چیزی نگرفته‌اند",
            };
            string pressure = group.Id switch
            {
                "farhad-soldiers" or "michael-soldiers" =>
                    coverage >= 0.95
                        ? "سهمشان را گرفتند و کنار ایستادند"
                        : "جلو آمده‌اند و سهم کامل می‌خواهند",
                "families" => coverage >= 0.95
                    ? "بچه‌ها نان را بغل کرده‌اند"
                    : "چشم بچه‌ها به پیشخوان است",
                "laborers" => "از کار آمده‌اند و خسته‌اند",
                _ => "آرام ولی گرسنه ایستاده‌اند",
            };
            rows.Add(new BakeryQueueRow(
                group.Id, group.NameFa, group.Count, need, allocated,
                hunger, coverageLabel, coverage, pressure));
        }
        return new BakeryQueueView(
            queue.Stage, queue.Baker.Name, queue.PoolLeft, queue.PoolTotal,
            queue.PatienceLeft, patience, queue.MessageFa, rows,
            queue.PlayerTookShare, queue.ExtraBought, queue.ResultLabelFa,
            ComputePrices()[Good.Bread]);
    }
}
