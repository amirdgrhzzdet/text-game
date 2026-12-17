namespace TextGame.Core;

/// <summary>
/// One background population group: living extras, not full NPCs.
/// The 13 named villagers keep goals, memory and dialogue; these groups
/// eat, work, earn, pay, hunger and shift loyalty as a body, so the
/// village is about 100 people without 100 dialogue files.
/// </summary>
public sealed class PopulationGroup
{
    public PopulationGroup(string id, string nameFa, string roleFa, int count,
        double money, double satisfaction, double loyaltyFarhad, double loyaltyMichael)
    {
        Id = id;
        NameFa = nameFa;
        RoleFa = roleFa;
        Count = count;
        Money = money;
        Satisfaction = satisfaction;
        LoyaltyFarhad = loyaltyFarhad;
        LoyaltyMichael = loyaltyMichael;
        foreach (Good good in Enum.GetValues<Good>())
            InventoryMutable[good] = 0;
    }

    public string Id { get; }
    public string NameFa { get; }
    public string RoleFa { get; }
    public int Count { get; internal set; }
    public double Money { get; internal set; }
    public double Satisfaction { get; internal set; }

    /// <summary>Collective loyalty/support, 0-100 each; they need not sum to 100.</summary>
    public double LoyaltyFarhad { get; internal set; }
    public double LoyaltyMichael { get; internal set; }
    public double SupportPlayer { get; internal set; }

    public string LocationId { get; internal set; } = "square";
    public int HungerStreak { get; internal set; }

    /// <summary>Accumulated hungry person-days inside the group (fractional).</summary>
    public double HungerPersonDays { get; internal set; }

    /// <summary>Extra wheat the group will produce tomorrow because the player hired them.</summary>
    public double HiredBonusWheat { get; internal set; }

    /// <summary>Cooldowns so player manipulation cannot be farmed by
    /// pressing the same group button again and again in one day.</summary>
    public int LastPlayerFoodDay { get; internal set; }
    public int LastPlayerPayDay { get; internal set; }

    private readonly Dictionary<Good, double> _inventory = new();
    public IReadOnlyDictionary<Good, double> Inventory => _inventory;
    internal Dictionary<Good, double> InventoryMutable => _inventory;

    private readonly List<string> _memory = new();
    public IReadOnlyList<string> Memory => _memory;
    internal List<string> MemoryMutable => _memory;

    /// <summary>Facts this group has collectively heard, by stable fact id.</summary>
    private readonly HashSet<string> _knownFacts = new();
    public IReadOnlyCollection<string> KnownFacts => _knownFacts;
    internal HashSet<string> KnownFactsMutable => _knownFacts;

    internal void Remember(int day, string text)
    {
        _memory.Add($"روز {day}: {text}");
        if (_memory.Count > 12) _memory.RemoveAt(0);
    }
}

/// <summary>
/// Owner of the background population: who the groups are, where they
/// are in each part of the day, and what they produce. Money and goods
/// still move only through Simulation's ledger; this system never
/// creates food or coins by itself.
/// </summary>
public sealed class PopulationSystem
{
    private readonly List<PopulationGroup> _groups;

    public PopulationSystem()
    {
        _groups =
        [
            new("laborers", "کارگرها", "کار روزانه در مزرعه و معدن و حمل بار", 26, 90, 62, 55, 25),
            new("weavers", "بافنده‌ها", "بافت پارچه برای فروش بیرون روستا", 14, 70, 66, 50, 30),
            new("families", "زن‌ها و بچه‌ها", "خانواده‌های روستا و کار خانه و زمین کوچک", 31, 80, 64, 60, 20),
            new("farhad-soldiers", "سربازهای فرهاد", "نگهبانان شخصی کدخدا", 8, 40, 68, 85, 10),
            new("michael-soldiers", "سربازهای مایکل", "آدم‌های مسلح دور پسر کدخدا", 8, 40, 60, 20, 85),
        ];
        Group("laborers").InventoryMutable[Good.Wheat] = 25;
        Group("families").InventoryMutable[Good.Wheat] = 20;
        Group("weavers").InventoryMutable[Good.Wheat] = 5;
        AssignLocations(day: 1, part: DayPart.Morning);
    }

    public IReadOnlyList<PopulationGroup> Groups => _groups;

    /// <summary>Background headcount (87); with the 13 named villagers the village is 100.</summary>
    public int TotalCount => _groups.Sum(g => g.Count);

    public PopulationGroup Group(string id) =>
        _groups.FirstOrDefault(g => g.Id == id)
        ?? throw new ArgumentException($"گروه جمعیتی ناشناخته: {id}");

    public bool TryGroup(string id, out PopulationGroup group)
    {
        group = _groups.FirstOrDefault(g => g.Id == id)!;
        return group is not null;
    }

    public IReadOnlyList<PopulationGroup> GroupsAt(string locationId) =>
        _groups.Where(g => g.LocationId == locationId).ToList();

    public int CountAt(string locationId) => GroupsAt(locationId).Sum(g => g.Count);

    public double MeanSatisfaction =>
        _groups.Sum(g => g.Satisfaction * g.Count) / Math.Max(1, TotalCount);

    /// <summary>Where each group lives its day, part by part.</summary>
    public void AssignLocations(int day, DayPart part)
    {
        foreach (PopulationGroup group in _groups)
        {
            group.LocationId = (group.Id, part) switch
            {
                ("laborers", DayPart.Morning or DayPart.Midday) => day % 3 == 0 ? "mine" : "farm",
                ("laborers", DayPart.Evening) => "square",
                ("laborers", _) => "farm",
                ("weavers", DayPart.Morning or DayPart.Midday) => "market",
                ("weavers", DayPart.Evening) => "square",
                ("weavers", _) => "market",
                ("families", DayPart.Morning) => "bakery",
                ("families", DayPart.Midday) => "farm",
                ("families", DayPart.Evening) => "square",
                ("families", _) => "square",
                ("farhad-soldiers", DayPart.Midday) => "square",
                ("farhad-soldiers", _) => "chief-house",
                ("michael-soldiers", DayPart.Morning or DayPart.Evening) => "square",
                ("michael-soldiers", _) => "chief-house",
                _ => "square",
            };
        }
    }

    /// <summary>
    /// Real production by the background population. Returns wheat made
    /// and cloth-export money earned from outside; Simulation records
    /// both in the goods/money ledger. Soldiers produce nothing: they
    /// are paid, fed and politically useful instead.
    /// </summary>
    public (double WheatProduced, double ExportMoney) Produce(double rainFactor)
    {
        double wheat = 0;
        double exportMoney = 0;
        foreach (PopulationGroup group in _groups)
        {
            double strength = 0.75 + 0.25 * (group.Satisfaction / 100.0);
            double perPerson = group.Id switch
            {
                "laborers" => 1.75,
                "families" => 0.90,
                "weavers" => 0.15,
                _ => 0,
            };
            double made = group.Count * perPerson * rainFactor * strength;
            if (group.HiredBonusWheat > 0)
            {
                made += group.HiredBonusWheat;
                group.HiredBonusWheat = 0;
            }
            group.InventoryMutable[Good.Wheat] += made;
            wheat += made;

            if (group.Id == "weavers")
            {
                // Cloth leaves the village; outside money comes in.
                double earned = group.Count * 0.75 * strength;
                group.Money += earned;
                exportMoney += earned;
            }
        }
        return (wheat, exportMoney);
    }

    /// <summary>Wheat a group keeps back before selling to baker/trader.</summary>
    public static double WheatReserve(PopulationGroup group) => group.Id switch
    {
        "laborers" => 8,
        "families" => 8,
        "weavers" => 2,
        _ => 0,
    };
}
