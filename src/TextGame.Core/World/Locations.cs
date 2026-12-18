namespace TextGame.Core;

/// <summary>One place in the village. Ids are stable; names are content.</summary>
public sealed record Location(string Id, string Name, string Description, IReadOnlyList<string> Roads);

/// <summary>
/// The village map as places and roads. The core only knows ids and
/// connections, so a later 2D/3D front-end can draw the same places
/// without changing any rule.
/// </summary>
public static class Locations
{
    public static readonly IReadOnlyList<Location> All =
    [
        new("square", "میدان روستا", "قلب روستا؛ خبر و شایعه اول اینجا می‌چرخد.",
            ["bakery", "farm", "smithy", "market", "forest-road"]),
        new("forest-road", "جاده خروجی روستا", "جاده خاکی که از روستا بیرون می‌رود و به جنگل آذرکوه می‌رسد.",
            ["square", "forest"]),
        new("forest", "جنگل آذرکوه", "درخت‌های بلند کوهستان؛ با تبر می‌شود چوب برید و به روستا برد.",
            ["forest-road"]),
        new("bakery", "نانوایی یوسف", "بوی نان تازه و صف سهمیه روزانه.",
            ["square"]),
        new("farm", "مزرعه‌ها", "زمین‌های گندم؛ وضع محصول از اینجا معلوم است.",
            ["square", "mine"]),
        new("mine", "معدن آهن", "دهانه معدن و گاری‌های سنگ آهن.",
            ["farm", "smithy"]),
        new("smithy", "آهنگری داوود", "کوره، آهن و ابزارهای روستا.",
            ["square", "mine"]),
        new("market", "بازار و دکان نادر", "دکان تاجر، آش گندم و خبرهای بیرون روستا.",
            ["square", "chief-house"]),
        new("chief-house", "خانه کدخدا و انبار", "خانه فرهاد و انبار ذخیره اضطراری روستا.",
            ["market"]),
    ];

    private static readonly Dictionary<string, Location> ByIdMap =
        All.ToDictionary(l => l.Id);

    public static Location ById(string id) =>
        ByIdMap.TryGetValue(id, out Location? location)
            ? location
            : throw new ArgumentException($"مکان ناشناخته: {id}");

    public static bool AreConnected(string fromId, string toId) =>
        ById(fromId).Roads.Contains(toId);
}
