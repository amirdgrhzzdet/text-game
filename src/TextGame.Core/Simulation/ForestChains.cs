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
        if (!_byId.TryGetValue(sellerId, out Person? seller) || !IsActive(seller))
            return (false, "فروشنده امروز نیست که چیزی بفروشد.");
        if (Player.Money < offer.Price)
            return (false,
                $"پولت برای {item.NameFa} کافی نیست؛ قیمتش {offer.Price:0.0} سکه است و تو {Player.Money:0.00} سکه داری.");
        Pay(Player, seller, offer.Price);
        if (item.IsAxe)
        {
            Player.AxeId = item.Id;
            Player.AxeDurability = item.Durability;
            Player.GoalProgressMutable["axe-quality"] = 1.0;
        }
        else
        {
            Player.SwordId = item.Id;
            Player.SwordDurability = item.Durability;
            Player.GoalProgressMutable["sword-quality"] = 1.0;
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

        double yield = axe.Power * EdgeQuality("axe-quality")
            * (1 + Player.Skill / 200.0);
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
        if (!_byId.TryGetValue(buyerId, out Person? buyer) || !IsActive(buyer))
            return (false, "خریدار امروز نیست که چوبت را بخرد.");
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

    /// <summary>The forest regrows a little every day, up to its size,
    /// and animal populations recover toward their starting numbers.</summary>
    private void ForestRegrows()
    {
        ForestTrees = Math.Min(400, ForestTrees + 0.7);
        foreach (AnimalKind kind in Animals.Catalog)
        {
            double pop = AnimalPopulations[kind.Id];
            AnimalPopulations[kind.Id] = Math.Min(kind.StartPopulation,
                pop + Math.Max(0.05, pop * 0.01));
        }
    }

    /// <summary>Looks for an animal in the forest. What appears depends
    /// on who actually lives there now; an over-hunted forest is quiet.</summary>
    public (bool Ok, string Message) PlayerSeekAnimal()
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        if (EncounterAnimalId.Length > 0)
            return (false, "همین حالا با یک حیوان روبه‌رویی؛ اول تکلیف آن را روشن کن.");
        var alive = Animals.Catalog
            .Where(a => AnimalPopulations[a.Id] >= 1).ToList();
        if (alive.Count == 0)
            return (false, "جنگل ساکت است؛ حیوانی نمانده. باید صبر کنی تا دوباره پر شود.");
        double total = alive.Sum(a => AnimalPopulations[a.Id]);
        double roll = Uniform01() * total;
        AnimalKind found = alive[^1];
        foreach (AnimalKind kind in alive)
        {
            roll -= AnimalPopulations[kind.Id];
            if (roll <= 0) { found = kind; break; }
        }
        EncounterAnimalId = found.Id;
        EncounterHealth = found.Health;
        return (true, found.IsPredator
            ? $"یک {found.NameFa} از میان درخت‌ها بیرون آمد و راهت را بست! سلامتش {found.Health:0} و حمله‌اش {found.Attack:0} است. بجنگ یا فرار کن."
            : $"یک {found.NameFa} دیدی. اگر شمشیر یا تبر داری می‌توانی شکارش کنی، وگرنه فرار می‌کند.");
    }

    /// <summary>One round of turn-based combat: the player's weapon
    /// strikes, then a living predator strikes back. Prey may flee.</summary>
    public (bool Ok, string Message) PlayerFightRound()
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        AnimalKind? animal = Animals.ById(EncounterAnimalId);
        if (animal is null) return (false, "حیوانی روبه‌رویت نیست؛ اول در جنگل دنبال حیوان بگرد.");
        EquipmentItem? sword = Equipment.ById(Player.SwordId);
        EquipmentItem? axe = Equipment.ById(Player.AxeId);
        double power = sword is not null && Player.SwordDurability > 0
            ? sword.Power * EdgeQuality("sword-quality")
            : axe is not null && Player.AxeDurability > 0
                ? axe.Power * 1.5 * EdgeQuality("axe-quality") : 1.5;
        string weaponFa = sword is not null && Player.SwordDurability > 0
            ? sword.NameFa
            : axe is not null && Player.AxeDurability > 0 ? axe.NameFa : "دست خالی";
        double damage = power * (0.8 + Uniform01() * 0.5) + Player.Skill / 20.0;
        EncounterHealth -= damage;
        if (sword is not null) Player.SwordDurability -= 1;
        else if (axe is not null) Player.AxeDurability -= 1;
        Player.Skill = Math.Min(60, Player.Skill + 0.5);

        if (EncounterHealth <= 0)
        {
            AnimalPopulations[animal.Id] = Math.Max(0, AnimalPopulations[animal.Id] - 1);
            Player.InventoryMutable[Good.Meat] += animal.MeatYield;
            Player.InventoryMutable[Good.Pelt] += animal.PeltYield;
            _produced[Good.Meat] += animal.MeatYield;
            _produced[Good.Pelt] += animal.PeltYield;
            EncounterAnimalId = "";
            EncounterHealth = 0;
            string broken = "";
            if (sword is not null && Player.SwordDurability <= 0)
            { broken = $" {sword.NameFa} شکست."; Player.SwordId = ""; }
            return (true,
                $"با {weaponFa} {damage:0.0} آسیب زدی و {animal.NameFa} افتاد. {animal.MeatYield:0.0} واحد گوشت و {animal.PeltYield:0.0} پوست گرفتی.{broken}");
        }
        if (!animal.IsPredator && Uniform01() < animal.FleeChance)
        {
            EncounterAnimalId = "";
            EncounterHealth = 0;
            return (true,
                $"با {weaponFa} {damage:0.0} آسیب زدی، ولی {animal.NameFa} زخمی فرار کرد و در جنگل گم شد.");
        }
        if (animal.IsPredator)
        {
            double wound = animal.Attack * (0.7 + Uniform01() * 0.6);
            Player.Health = Math.Clamp(Player.Health - wound, 0, 100);
            return (true,
                $"با {weaponFa} {damage:0.0} آسیب زدی؛ سلامت {animal.NameFa} {EncounterHealth:0.0} ماند. او هم حمله کرد و {wound:0.0} آسیب دیدی؛ سلامتت {Player.Health:0} شد.");
        }
        return (true,
            $"با {weaponFa} {damage:0.0} آسیب زدی؛ سلامت {animal.NameFa} {EncounterHealth:0.0} ماند و هنوز فرار نکرده است.");
    }

    public (bool Ok, string Message) PlayerFleeAnimal()
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        AnimalKind? animal = Animals.ById(EncounterAnimalId);
        if (animal is null) return (false, "حیوانی روبه‌رویت نیست.");
        double chance = animal.IsPredator ? 0.65 : 0.95;
        if (Uniform01() < chance)
        {
            EncounterAnimalId = "";
            EncounterHealth = 0;
            return (true, $"از {animal.NameFa} فرار کردی و به جاده برگشتی.");
        }
        double wound = animal.Attack * (0.7 + Uniform01() * 0.6);
        Player.Health = Math.Clamp(Player.Health - wound, 0, 100);
        return (true,
            $"خواستی فرار کنی ولی {animal.NameFa} به تو رسید و {wound:0.0} آسیب زد؛ سلامتت {Player.Health:0} شد. هنوز روبه‌رویش هستی.");
    }

    /// <summary>Sells meat and pelts to Nader at market prices.</summary>
    public (bool Ok, string Message) PlayerSellHunt()
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        double meat = Player.InventoryMutable[Good.Meat];
        double pelt = Player.InventoryMutable[Good.Pelt];
        if (meat < 0.5 && pelt < 0.5)
            return (false, "گوشت یا پوستی برای فروش نداری؛ اول در جنگل شکار کن.");
        Person nader = _byId["nader"];
        var prices = ComputePrices();
        double value = meat * prices[Good.Meat] + pelt * prices[Good.Pelt];
        double paid = Pay(nader, Player, Math.Min(value, nader.Money));
        double ratio = value > 0 ? paid / value : 0;
        Player.InventoryMutable[Good.Meat] -= meat * ratio;
        nader.InventoryMutable[Good.Meat] += meat * ratio;
        Player.InventoryMutable[Good.Pelt] -= pelt * ratio;
        nader.InventoryMutable[Good.Pelt] += pelt * ratio;
        return (true,
            $"گوشت و پوست شکار را به نادر فروختی و {paid:0.00} سکه گرفتی. حالا {Player.Money:0.00} سکه داری.");
    }

    /// <summary>Player eats one meat portion; false when none.</summary>
    public bool PlayerEatMeat()
    {
        if (Player is null || Player.InventoryMutable[Good.Meat] < 1) return false;
        Player.InventoryMutable[Good.Meat] -= 1;
        _consumed[Good.Meat] += 1;
        return true;
    }

    /// <summary>How true the edge of the player's own forged or
    /// sharpened piece is, from the smithy hammer work: 0.85 for a
    /// crooked piece to 1.15 for a masterly one. A bought piece and
    /// an old save sit at 1.</summary>
    private double EdgeQuality(string key)
    {
        double quality = Player?.ProgressOf(key) ?? 0;
        return quality <= 0 ? 1.0 : Clamp(quality, 0.8, 1.2);
    }
}
