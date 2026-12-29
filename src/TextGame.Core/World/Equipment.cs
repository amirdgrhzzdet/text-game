namespace TextGame.Core;

/// <summary>
/// One buyable axe or sword. Level is the class/grade the player sees:
/// 1 worn, 2 iron, 3 steel, 4 masterwork. Axes chop wood (yield per
/// tree), swords carry damage for the combat that comes later; both
/// wear out with use. Ids are stable; names are content.
/// </summary>
public sealed record EquipmentItem(
    string Id, string NameFa, bool IsAxe, int Level,
    double BasePrice, double Power, double Durability)
{
    public string ClassFa => Level switch
    {
        1 => "کهنه و معمولی",
        2 => "آهنی خوب",
        3 => "فولادی عالی",
        _ => "استادکار و کمیاب",
    };

    public string PowerLabelFa => IsAxe
        ? $"هر درخت حدود {Power:0.0} واحد چوب"
        : $"قدرت ضربه {Power:0}";
}

public static class Equipment
{
    public static readonly IReadOnlyList<EquipmentItem> Catalog =
    [
        new("axe-worn", "تبر کهنه", true, 1, 6, 2.0, 40),
        new("axe-iron", "تبر آهنی", true, 2, 14, 3.5, 80),
        new("axe-steel", "تبر فولادی", true, 3, 30, 5.5, 140),
        new("axe-master", "تبر استادکار داوود", true, 4, 60, 8.0, 220),
        new("sword-worn", "شمشیر کهنه", false, 1, 8, 4, 50),
        new("sword-iron", "شمشیر آهنی", false, 2, 20, 8, 90),
        new("sword-steel", "شمشیر فولادی", false, 3, 45, 13, 150),
        new("sword-knight", "شمشیر شوالیه", false, 4, 90, 20, 240),
    ];

    public static EquipmentItem? ById(string id) =>
        Catalog.FirstOrDefault(i => i.Id == id);

    /// <summary>
    /// Who sells what, at what price. Davud the smith sells honest
    /// work up to steel; Nader sells everything including the rare
    /// pieces, at his rent-seeking markup.
    /// </summary>
    public static IReadOnlyList<(EquipmentItem Item, double Price)> ShopOf(string sellerId) =>
        sellerId switch
        {
            "davud" => Catalog.Where(i => i.Level <= 3)
                .Select(i => (i, i.BasePrice)).ToList(),
            // A successor smith honestly cannot make or stock the
            // master's steel yet; the shelf is smaller until they learn.
            _ when sellerId.StartsWith("successor-blacksmith") =>
                Catalog.Where(i => i.Level <= 2)
                    .Select(i => (i, i.BasePrice)).ToList(),
            "nader" => Catalog
                .Select(i => (i, Math.Round(i.BasePrice * 1.35, 1))).ToList(),
            _ => [],
        };
}
