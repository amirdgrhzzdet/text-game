namespace TextGame.Core;

/// <summary>One buyable thing with a real effect, not decoration.</summary>
public sealed record ItemKind(
    string Id, string NameFa, double Price, string SellerId,
    string EffectFa);

/// <summary>
/// Village items: medicine, a warm cloak, good boots, a ledger book,
/// a church cross and a hunting horn. Each changes something real —
/// health, illness, work, investigation or trust — and Nader buys
/// them back at half price, which is itself an income path with risk.
/// </summary>
public static class Items
{
    public static readonly IReadOnlyList<ItemKind> Catalog =
    [
        new("medicine-bundle", "بسته دارو و گیاه", 6, "nader",
            "یک بار بیماری خودت را سخت کم می‌کند"),
        new("warm-cloak", "شنل گرم پشمی", 12, "nader",
            "هر روز کمی سلامت برمی‌گرداند و سرما کمتر اذیتت می‌کند"),
        new("good-boots", "چکمه چرمی خوب", 15, "davud",
            "در جنگل و کار، مهارتت سریع‌تر رشد می‌کند"),
        new("ledger-book", "دفتر حساب و قلم", 10, "nader",
            "تحقیق درباره پول و فساد دقیق‌تر می‌شود"),
        new("church-cross", "صلیب کلیسا", 18, "nader",
            "هدیه‌ای که دل آرمان و مؤمنان را می‌برد"),
        new("hunting-horn", "شاخ شکار", 9, "davud",
            "در جنگل حیوان را راحت‌تر پیدا می‌کنی"),
    ];

    public static ItemKind? Find(string id) =>
        Catalog.FirstOrDefault(item => item.Id == id);
}
