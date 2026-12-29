namespace TextGame.Core;

/// <summary>One daily mission a villager actually needs done.</summary>
public sealed record QuestOffer(
    string Id, string GiverId, string TitleFa, string TextFa,
    double Reward, int DeadlineDay, string State);

/// <summary>
/// Daily missions born from the living village, in the spirit of
/// political text games: the smith needs wood, the baker needs hands,
/// the sick need care, the ruler needs eyes, Michael needs a quiet
/// errand. Accepting is a promise; finishing pays real money and
/// trust from the giver's own pocket; letting the deadline pass is
/// remembered. Three active missions at most.
/// </summary>
public sealed partial class Simulation
{
    private sealed record QuestDef(
        string Id, string GiverId, string TitleFa, string TextFa,
        double Reward, Func<Simulation, bool> CanOffer,
        Func<Simulation, bool> IsDone);

    private List<QuestDef> QuestCatalog() =>
    [
        new("wood-for-smith", "davud", "چوب برای کوره داوود",
            "داوود گفت: «کوره‌ام چوب می‌خواهد، نه حرف. پنج دسته چوب بیاور تا آتش آهنگری نخوابد.»",
            7, _ => true,
            s => s.Player!.InventoryMutable[Good.Wood] >= 5),
        new("meat-for-market", "nader", "گوشت و پوست برای بازار",
            "نادر لبخند زد: «جنگل پر از پول است، اگر جرئتش را داشته باشی. گوشت یا پوست بیاور، نقد می‌خرم.»",
            6, _ => true,
            s => s.Player!.InventoryMutable[Good.Meat] >= 2
                 || s.Player!.InventoryMutable[Good.Pelt] >= 1),
        new("bread-for-poor", "sara", "نان برای گرسنه‌ها",
            "سارا گفت: «امروز چند خانه نان ندارند. سه نان بخر و به دستشان برسان؛ من پولش را می‌دهم، تو آبرویش را.»",
            5, _ => true,
            s => s.Player!.InventoryMutable[Good.Bread] >= 3),
        new("eyes-for-farhad", "farhad", "چشم‌های کدخدا",
            "فرهاد آرام گفت: «روستا را بگرد و از سه نفر بپرس چه خبر است. حاکم بی‌خبر، حاکم کور است.»",
            6, _ => true,
            s => s.Player!.ProgressOf("quest-talk-count") >= 3),
        new("quiet-errand", "michael", "کار بی‌صدای مایکل",
            "مایکل نزدیک شد: «یک کار کوچک دارم که نباید اسمش در میدان بیاید. از دو نفر بپرس طرف کی هستند؛ همین.»",
            9, s => s.Player is not null
                    && EventSystem.Knows(s.Player, "michael-ambition", 0.3),
            s => s.Player!.ProgressOf("quest-talk-count") >= 2),
        new("cross-fund", "arman", "صلیب کلیسای آرمان",
            "آرمان گفت: «برای صلیب کلیسا پس‌انداز می‌کنم. اگر پنج سکه کمک کنی، دعایم پشت سرت است.»",
            0, _ => true,
            s => s.Player!.ProgressOf("quest-cross-paid") >= 1),
        new("tool-money", "kaveh", "ابزار کاوه",
            "کاوه سرش را پایین انداخت: «ابزارم دارد می‌میرد و من با آن. اگر امروز در معدن کار کنی و مزدت را به من قرض بدهی، فراموش نمی‌کنم.»",
            4, _ => true,
            s => s.Player!.ProgressOf("quest-worked-today") >= 1),
        new("care-sick", "mina", "پرستاری از بیمار",
            "مینا گفت: «در روستا بیمار داریم و دست تنها نمی‌رسم. از یک بیمار پرستاری کن تا جانش برگردد.»",
            6, s => s._people.Any(p => p.IsAlive && s.IsSick(p)),
            s => s.Player!.ProgressOf("quest-cared") >= 1),
    ];

    private string QuestState(string questId) =>
        Player is null ? "none"
        : Player.ProgressOf($"quest-{questId}-state") switch
        {
            1 => "active",
            2 => "done",
            3 => "failed",
            _ => "offered",
        };

    /// <summary>Today's offers rotate by day; active ones stay visible.</summary>
    public IReadOnlyList<QuestOffer> QuestOffers(int day)
    {
        if (Player is null) return [];
        List<QuestDef> catalog = QuestCatalog()
            .Where(q => _byId[q.GiverId].IsAlive && q.CanOffer(this))
            .ToList();
        var offers = new List<QuestOffer>();
        for (int i = 0; i < catalog.Count; i++)
        {
            QuestDef quest = catalog[i];
            string state = QuestState(quest.Id);
            bool rotating = (i + day) % 3 != 2;
            if (state == "offered" && !rotating) continue;
            if (state is "done" or "failed"
                && day - Player.ProgressOf($"quest-{quest.Id}-day") > 6)
                continue;
            offers.Add(new QuestOffer(quest.Id, quest.GiverId,
                quest.TitleFa, quest.TextFa, quest.Reward,
                (int)Player.ProgressOf($"quest-{quest.Id}-deadline"),
                state));
        }
        return offers;
    }

    public (bool Ok, string Message) AcceptQuest(string questId, int day)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        QuestDef? quest = QuestCatalog().FirstOrDefault(q => q.Id == questId);
        if (quest is null) return (false, "چنین مأموریتی نیست.");
        if (QuestState(questId) == "active")
            return (false, "این مأموریت را قبلاً پذیرفته‌ای.");
        int active = QuestCatalog().Count(q => QuestState(q.Id) == "active");
        if (active >= 3)
            return (false, "سه مأموریت فعال داری؛ اول یکی را تمام کن.");
        Player.GoalProgressMutable[$"quest-{questId}-state"] = 1;
        Player.GoalProgressMutable[$"quest-{questId}-day"] = day;
        Player.GoalProgressMutable[$"quest-{questId}-deadline"] = day + 3;
        Player.GoalProgressMutable["quest-talk-count"] = 0;
        Player.GoalProgressMutable["quest-worked-today"] = 0;
        Player.GoalProgressMutable["quest-cared"] = 0;
        Person giver = _byId[quest.GiverId];
        RelationshipSystem.Remember(giver, day,
            $"بازیکن مأموریت «{quest.TitleFa}» را پذیرفت و قول داد.");
        return (true,
            $"مأموریت «{quest.TitleFa}» را از {giver.Name} پذیرفتی؛ تا سه روز دیگر وقت داری.");
    }

    /// <summary>Hand in a finished mission: real reward, real trust,
    /// and goods actually change hands where the mission needs them.</summary>
    public (bool Ok, string Message) CompleteQuest(string questId, int day)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        QuestDef? quest = QuestCatalog().FirstOrDefault(q => q.Id == questId);
        if (quest is null || QuestState(questId) != "active")
            return (false, "این مأموریت فعال نیست.");
        if (questId == "cross-fund" && Player.Money >= 5
            && Player.ProgressOf("quest-cross-paid") < 1)
        {
            Pay(Player, _byId["arman"], 5);
            Player.GoalProgressMutable["quest-cross-paid"] = 1;
        }
        if (!quest.IsDone(this))
            return (false, "هنوز کار مأموریت تمام نشده است.");
        Person giver = _byId[quest.GiverId];
        // Goods change hands for delivery missions.
        switch (questId)
        {
            case "wood-for-smith":
                MoveGood(Player, giver, Good.Wood, 5);
                break;
            case "meat-for-market":
                MoveGood(Player, giver, Good.Meat,
                    Math.Min(2, Player.InventoryMutable[Good.Meat]));
                MoveGood(Player, giver, Good.Pelt,
                    Math.Min(1, Player.InventoryMutable[Good.Pelt]));
                break;
            case "bread-for-poor":
                Player.InventoryMutable[Good.Bread] -= 3;
                _consumed[Good.Bread] += 3;
                break;
        }
        double reward = quest.Reward > 0 ? Pay(giver, Player, quest.Reward) : 0;
        Player.GoalProgressMutable[$"quest-{questId}-state"] = 2;
        Player.GoalProgressMutable[$"quest-{questId}-day"] = day;
        RelationshipSystem.AdjustTrust(giver, Player.Id, 8);
        RelationshipSystem.Adjust(Player, giver, 5);
        RelationshipSystem.Remember(giver, day,
            $"بازیکن مأموریت «{quest.TitleFa}» را تمام کرد؛ سر قولش ماند.");
        RecordEvent($"quest-done-{questId}", day, Player.LocationId,
            "player", quest.GiverId,
            $"مأموریت «{quest.TitleFa}» تمام شد.", part: DayPart.Evening);
        return (true, reward > 0
            ? $"مأموریت «{quest.TitleFa}» تمام شد؛ {giver.Name} {reward:0.0} سکه داد و اعتمادش به تو بیشتر شد."
            : $"مأموریت «{quest.TitleFa}» تمام شد؛ {giver.Name} این نیکی را فراموش نمی‌کند.");
    }

    private void MoveGood(Person from, Person to, Good good, double amount)
    {
        double moved = Math.Min(amount, from.InventoryMutable[good]);
        if (moved <= 0) return;
        from.InventoryMutable[good] -= moved;
        to.InventoryMutable[good] += moved;
    }

    /// <summary>Deadlines bite: an expired promise is remembered.</summary>
    private void QuestsExpire(int day, List<string> events)
    {
        if (Player is null) return;
        foreach (QuestDef quest in QuestCatalog())
        {
            if (QuestState(quest.Id) != "active") continue;
            if (day <= Player.ProgressOf($"quest-{quest.Id}-deadline"))
                continue;
            Player.GoalProgressMutable[$"quest-{quest.Id}-state"] = 3;
            Player.GoalProgressMutable[$"quest-{quest.Id}-day"] = day;
            Person giver = _byId[quest.GiverId];
            RelationshipSystem.AdjustTrust(giver, Player.Id, -8);
            RelationshipSystem.Remember(giver, day,
                $"بازیکن مأموریت «{quest.TitleFa}» را پذیرفت و انجام نداد.");
            events.Add(
                $"مهلت مأموریت «{quest.TitleFa}» تمام شد و {giver.Name} قول انجام‌نشده‌ات را یادداشت کرد");
        }
    }
}

public sealed partial class Simulation
{
    /// <summary>Buy an item from its seller where the player stands;
    /// real money moves and ownership is saved state.</summary>
    public (bool Ok, string Message) PlayerBuyItem(string itemId)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        ItemKind? item = Items.Find(itemId);
        if (item is null) return (false, "چنین آیتمی نیست.");
        if (Player.ProgressOf($"item-{itemId}") >= 1)
            return (false, $"«{item.NameFa}» را داری.");
        string needed = item.SellerId == "davud" ? "smithy" : "market";
        if (Player.LocationId != needed)
            return (false, item.SellerId == "davud"
                ? "این را آهنگر در آهنگری می‌فروشد."
                : "این را نادر در بازار می‌فروشد.");
        if (Player.Money < item.Price)
            return (false, $"برای «{item.NameFa}» {item.Price:0} سکه لازم داری.");
        // Smithy goods come from whoever holds the smithy now.
        Person? seller = item.SellerId == "davud"
            ? RoleHolder(Job.Blacksmith)
            : _byId[item.SellerId];
        if (seller is null || !IsActive(seller))
            return (false, "فروشنده امروز نیست؛ مغازه‌اش بسته است.");
        Pay(Player, seller, item.Price);
        Player.GoalProgressMutable[$"item-{itemId}"] = 1;
        return (true, $"«{item.NameFa}» را خریدی: {item.EffectFa}.");
    }

    /// <summary>Use an owned item: medicine heals, the cross is a gift
    /// for Arman, the rest work passively and say so honestly.</summary>
    public (bool Ok, string Message) PlayerUseItem(string itemId, int day)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        ItemKind? item = Items.Find(itemId);
        if (item is null || Player.ProgressOf($"item-{itemId}") < 1)
            return (false, "این آیتم را نداری.");
        switch (itemId)
        {
            case "medicine-bundle":
                Player.GoalProgressMutable["item-medicine-bundle"] = 0;
                Player.GoalProgressMutable["illness"] =
                    Math.Max(0, IllnessOf(Player) - 4);
                Player.Health = Clamp(Player.Health + 10, 0, 100);
                return (true, "دارو را خوردی؛ تب و ضعف عقب نشست و جانت برگشت.");
            case "church-cross":
            {
                Person arman = _byId["arman"];
                if (arman.LocationId != Player.LocationId)
                    return (false, "آرمان اینجا نیست که صلیب را به او بدهی.");
                Player.GoalProgressMutable["item-church-cross"] = 0;
                RelationshipSystem.AdjustTrust(arman, Player.Id, 15);
                RelationshipSystem.Adjust(Player, arman, 10);
                RelationshipSystem.Remember(arman, day,
                    "بازیکن صلیب کلیسا را به من هدیه داد؛ ایمانش را دیدم.");
                return (true, "صلیب کلیسا را به آرمان دادی؛ دستش لرزید و گفت این نیکی را تا زنده است فراموش نمی‌کند.");
            }
            default:
                return (true, $"«{item.NameFa}» همراهت است و اثرش خودش کار می‌کند: {item.EffectFa}.");
        }
    }
}
