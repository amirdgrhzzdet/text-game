namespace TextGame.Core;

/// <summary>
/// The road out of the village and the Azarkuh forest. Davud and Nader
/// sell graded axes and swords at different prices; the player fells
/// trees with the axe they own, the axe wears, the forest thins and
/// regrows slowly, and cut wood is a real good that can be sold back
/// in the village. Money and wood move through the same ledger as
/// everything else — nothing is created from nothing.
/// </summary>
public sealed partial class Simulation
{
    public (bool Ok, string Message) PlayerBuyEquipment(string sellerId, string itemId)
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        EquipmentItem? item = Equipment.ById(itemId);
        if (item is null) return (false, "چنین وسیله‌ای نیست.");
        (EquipmentItem Item, double Price) offer = Equipment.ShopOf(sellerId)
            .FirstOrDefault(o => o.Item.Id == itemId);
        if (offer.Item is null)
            return (false, "این فروشنده چنین وسیله‌ای ندارد.");
        Person seller = _byId[sellerId];
        if (Player.Money < offer.Price)
            return (false,
                $"پولت برای {item.NameFa} کافی نیست؛ قیمتش {offer.Price:0.0} سکه است و تو {Player.Money:0.00} سکه داری.");
        Pay(Player, seller, offer.Price);
        if (item.IsAxe)
        {
            Player.AxeId = item.Id;
            Player.AxeDurability = item.Durability;
        }
        else
        {
            Player.SwordId = item.Id;
            Player.SwordDurability = item.Durability;
        }
        RelationshipSystem.Remember(seller, _day + 1,
            $"بازیکن {item.NameFa} را از من خرید.");
        return (true,
            $"{item.NameFa} (کلاس {item.Level}، {item.ClassFa}) را از {seller.Name} به {offer.Price:0.0} سکه خریدی. {item.PowerLabelFa}؛ دوامش {item.Durability:0} ضربه است.");
    }

    public (bool Ok, string Message) PlayerChopTree(int day)
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        EquipmentItem? axe = Equipment.ById(Player.AxeId);
        if (axe is null || Player.AxeDurability <= 0)
            return (false,
                "تبر نداری؛ اول از داوود آهنگر یا نادر تبر بخر، بعد به جنگل بیا.");
        if (ForestTrees < 1)
            return (false,
                "جنگل خالی شده است؛ درختی برای بریدن نمانده. باید صبر کنی تا دوباره سبز شود.");
        double chopsToday = Player.ProgressOf("chop-day") == day
            ? Player.ProgressOf("chop-count") : 0;
        if (chopsToday >= 2)
            return (false, "امروز دو درخت بریده‌ای و دستت خسته است؛ فردا دوباره بیا.");

        double yield = axe.Power * (1 + Player.Skill / 200.0);
        ForestTrees -= 1;
        Player.InventoryMutable[Good.Wood] += yield;
        _produced[Good.Wood] += yield;
        Player.AxeDurability -= 1;
        Player.Skill = Math.Min(60, Player.Skill + 0.4);
        Player.GoalProgressMutable["chop-day"] = day;
        Player.GoalProgressMutable["chop-count"] = chopsToday + 1;
        string broken = "";
        if (Player.AxeDurability <= 0)
        {
            broken = $" {axe.NameFa} شکست و دیگر قابل استفاده نیست.";
            Player.AxeId = "";
        }
        return (true,
            $"با {axe.NameFa} یک درخت جنگل آذرکوه را بریدی و {yield:0.0} واحد چوب گرفتی. حالا {Player.InventoryMutable[Good.Wood]:0.0} واحد چوب داری و در جنگل حدود {ForestTrees:0} درخت مانده است.{broken}");
    }

    public (bool Ok, string Message) PlayerSellWood(string buyerId)
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        double wood = Player.InventoryMutable[Good.Wood];
        if (wood < 0.5) return (false, "چوبی برای فروش نداری؛ اول در جنگل درخت ببر.");
        Person buyer = _byId[buyerId];
        double price = ComputePrices()[Good.Wood];
        double amount = Math.Min(wood, buyer.Money / price);
        if (amount < 0.5)
            return (false, $"{buyer.Name} پول کافی برای خرید چوبت ندارد.");
        double paid = Pay(buyer, Player, amount * price);
        Player.InventoryMutable[Good.Wood] -= amount;
        buyer.InventoryMutable[Good.Wood] += amount;
        return (true,
            $"{amount:0.0} واحد چوب را به {buyer.Name} فروختی و {paid:0.00} سکه گرفتی. حالا {Player.Money:0.00} سکه داری.");
    }

    /// <summary>The forest regrows a little every day, up to its size.</summary>
    private void ForestRegrows() =>
        ForestTrees = Math.Min(400, ForestTrees + 0.7);
}
