namespace TextGame.Core;

/// <summary>Where one smithy commission stands right now.</summary>
public enum ForgeStage
{
    None,
    Forging,
    Done,
    Closed,
}

/// <summary>One commission the player can take at the anvil: forge a
/// graded axe or sword, or sharpen their own. Unavailable orders say
/// honestly why — no iron, not enough coin, or the day's work is
/// done — instead of vanishing.</summary>
public sealed record ForgeOffer(
    string OrderId,
    string LabelFa,
    double BasePrice,
    double IronNeeded,
    bool Available,
    string ReasonFa);

/// <summary>Whether the anvil can be worked here and now, and if
/// not, the honest reason in Persian.</summary>
public sealed record ForgeStatus(bool Available, string ReasonFa);

/// <summary>
/// What the interface may honestly show about a commission: the
/// smith, the order, the strikes left, the iron's heat in words and
/// where the hot zone sits for this strike. Exact heat and score
/// are developer numbers; normal play reads the iron's colour and
/// the smith's face.
/// </summary>
public sealed record ForgeView(
    ForgeStage Stage,
    string SmithName,
    string OrderId,
    string OrderLabelFa,
    double BasePrice,
    int StrikesLeft,
    int StrikesTotal,
    int Heat,
    string HeatLabelFa,
    double ZoneCenter,
    double ZoneHalfWidth,
    double MarkerSpeed,
    string LastStrikeLabelFa,
    int ReheatsLeft,
    double CharcoalPrice,
    double FinalPrice,
    string QualityLabelFa,
    string ResultLabelFa,
    string MessageFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- smithy hammer
    // Loop 3 of the gameplay stages: the player takes a commission
    // at Davud's anvil and hammers it themselves. The iron comes out
    // of the smith's real stock (converted, like his daily tool
    // making), the coin moves through the same ledger, and the
    // finished piece is the same graded equipment the shop sells —
    // only its durability, its edge and its final price bend inside
    // a bounded band by how the strikes landed. Nothing is created:
    // no iron and no coin means no commission, and no input can
    // push quality or price outside the band.

    private const int ForgeStrikesTotal = 5;
    private const int ForgeDailyCap = 2;
    private const double ForgeCharcoalPrice = 1.0;
    private const double SharpenBasePrice = 2.0;

    private sealed class ForgeState
    {
        public required Person Smith;
        public required string OrderId;
        public required string OrderLabelFa;
        public EquipmentItem? Item;          // null when sharpening
        public bool SharpenAxe;              // sharpening: which tool
        public double BasePrice;
        public int Level;
        public int StrikesLeft = ForgeStrikesTotal;
        public int Score;
        public int Heat = 100;
        public int ReheatsLeft = 3;
        public double ZoneCenter = 0.5;
        public double ZoneHalfWidth = 0.1;
        public double MarkerSpeed = 1.0;
        public string LastStrikeLabelFa = "";
        public ForgeStage Stage = ForgeStage.Forging;
        public double FinalPrice;
        public string QualityLabelFa = "";
        public string ResultLabelFa = "";
        public string MessageFa = "";
    }

    private ForgeState? _forge;

    private int ForgeCountToday(Person smith, int currentDay) =>
        smith.ProgressOf("forge-day") == currentDay
            ? (int)smith.ProgressOf("forge-count")
            : 0;

    private static double ForgeIronNeeded(EquipmentItem item) =>
        (item.IsAxe ? 1 : 2) + item.Level - 1;

    /// <summary>Can the anvil be worked here? The smith must hold
    /// the trade and stand in the smithy; a closed workshop or an
    /// absent smith gives an honest scene, never a fake game.</summary>
    public ForgeStatus SmithyForgeStatus(string playerLocationId)
    {
        if (Player is null)
            return new ForgeStatus(false, "بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId != "smithy")
            return new ForgeStatus(false,
                "سندان و کوره در آهنگری است؛ اول از جاده به آهنگری برو.");
        Person? smith = RoleHolder(Job.Blacksmith);
        if (smith is null)
            return new ForgeStatus(false,
                "آهنگری بسته است؛ آهنگر نیست و هنوز کسی جایش را نگرفته است. کوره سرد است و سفارشی گرفته نمی‌شود.");
        if (smith.LocationId != "smithy")
            return new ForgeStatus(false,
                $"{smith.Name} الان در آهنگری نیست؛ کوره خوابیده و سفارشی گرفته نمی‌شود. صبح یا ظهر برگرد.");
        return new ForgeStatus(true, "");
    }

    /// <summary>The commissions on offer at the anvil right now:
    /// sharpening the player's own axe or sword for a few coin, and
    /// forging the graded pieces this smith can honestly make.
    /// Every order carries its real price and iron cost, and says
    /// why it cannot be taken when it cannot.</summary>
    public IReadOnlyList<ForgeOffer> SmithyForgeOffers(int currentDay)
    {
        var offers = new List<ForgeOffer>();
        if (Player is null) return offers;
        Person? smith = RoleHolder(Job.Blacksmith);
        if (smith is null || smith.LocationId != "smithy") return offers;
        bool capReached = ForgeCountToday(smith, currentDay) >= ForgeDailyCap;

        ForgeOffer Offer(string id, string label, double basePrice,
            double ironNeeded)
        {
            string reason =
                capReached
                    ? $"{smith.Name} امروز دو سفارش با تو کار کرده؛ بازوها خسته‌اند و فردا دوباره."
                : smith.InventoryMutable[Good.Iron] < ironNeeded
                    ? $"آهن {smith.Name} برای این کار کافی نیست؛ معدن باید آهن برساند."
                : Player.Money < basePrice * 1.10
                    ? $"پولت به بدترین قیمتش نمی‌رسد؛ حدود {basePrice * 1.10:0.0} سکه لازم است و تو {Player.Money:0.00} سکه داری."
                    : "";
            return new ForgeOffer(id, label, basePrice, ironNeeded,
                reason.Length == 0, reason);
        }

        EquipmentItem? axe = Equipment.ById(Player.AxeId);
        if (axe is not null && Player.AxeDurability > 0)
            offers.Add(Offer("sharpen-axe",
                $"تیز کردن {axe.NameFa} خودت", SharpenBasePrice, 0));
        EquipmentItem? sword = Equipment.ById(Player.SwordId);
        if (sword is not null && Player.SwordDurability > 0)
            offers.Add(Offer("sharpen-sword",
                $"تیز کردن {sword.NameFa} خودت", SharpenBasePrice, 0));
        foreach ((EquipmentItem item, double price) in
                 Equipment.ShopOf(smith.Id).Where(o => o.Item.Level >= 2))
            offers.Add(Offer(item.Id,
                $"ساختن {item.NameFa} با دست خودت", price,
                ForgeIronNeeded(item)));
        return offers;
    }

    private void ForgeNextZone(ForgeState forge)
    {
        forge.ZoneCenter = 0.30 + Uniform01() * 0.40;
        // The work quickens as the piece takes shape: every strike
        // already landed makes the marker faster and the hot zone a
        // little narrower, so the last strike is honestly harder
        // than the first. Sharpening stays the gentle work and a
        // level-3 piece the hard one, at every step.
        int strikesDone = ForgeStrikesTotal - forge.StrikesLeft;
        double halfWidth = forge.Item is null ? 0.12
            : forge.Level >= 3 ? 0.080 : 0.105;
        // A successor smith's anvil work is less forgiving than the
        // master's; the zone narrows a little, never impossibly.
        halfWidth *= 0.82 + 0.18 * CraftFactor(forge.Smith);
        halfWidth *= 1.0 - 0.06 * strikesDone;
        forge.ZoneHalfWidth = Clamp(halfWidth, 0.05, 0.13);
        double baseSpeed = forge.Item is null ? 0.80
            : forge.Level >= 3 ? 1.08 : 0.92;
        forge.MarkerSpeed = baseSpeed * (1.0 + 0.13 * strikesDone);
    }

    /// <summary>Opens a commission, or resumes the one already on
    /// the anvil. The iron leaves the smith's stock the moment work
    /// starts, and the day's commission count is marked then too —
    /// walking away and returning never resets either.</summary>
    public ForgeView StartForge(
        string orderId, int currentDay, string playerLocationId)
    {
        ForgeView Refused(string message) => new(
            ForgeStage.Closed, "", orderId, "", 0, 0, ForgeStrikesTotal,
            0, "", 0.5, 0.1, 1.0, "", 0, ForgeCharcoalPrice, 0, "", "",
            message);

        if (Player is null) return Refused("بازیکنی در این شبیه‌سازی نیست.");
        if (_forge is { Stage: ForgeStage.Forging } running)
            return ForgeViewOf(running);
        ForgeStatus status = SmithyForgeStatus(playerLocationId);
        if (!status.Available) return Refused(status.ReasonFa);
        Person smith = RoleHolder(Job.Blacksmith)!;

        ForgeOffer? offer = SmithyForgeOffers(currentDay)
            .FirstOrDefault(o => o.OrderId == orderId);
        if (offer is null)
            return Refused("چنین سفارشی روی سندان این آهنگر نیست.");
        if (!offer.Available) return Refused(offer.ReasonFa);

        EquipmentItem? item = Equipment.ById(orderId);
        var forge = new ForgeState
        {
            Smith = smith,
            OrderId = orderId,
            OrderLabelFa = offer.LabelFa,
            Item = item,
            SharpenAxe = orderId == "sharpen-axe",
            BasePrice = offer.BasePrice,
            Level = item?.Level ?? 1,
        };
        if (offer.IronNeeded > 0)
        {
            smith.InventoryMutable[Good.Iron] -= offer.IronNeeded;
            _convertedIn[Good.Iron] += offer.IronNeeded;
        }
        smith.GoalProgressMutable["forge-day"] = currentDay;
        smith.GoalProgressMutable["forge-count"] =
            ForgeCountToday(smith, currentDay) + 1;
        ForgeNextZone(forge);
        forge.MessageFa = item is null
            ? $"{smith.Name} لبه را روی سندان گذاشت: «آهن داغ است. نشان را روی ناحیه سرخ نگه دار و بزن؛ سرد که شد، ضربه‌ها هدر می‌رود.»"
            : $"{smith.Name} شمش آهن را از کوره بیرون کشید: «{item.NameFa} را خودت می‌سازی. نشان روی ناحیه سرخ، بعد چکش؛ آهن که سرد شد، اول داغش کن.»";
        _forge = forge;
        return ForgeViewOf(forge);
    }

    /// <summary>One hammer strike where the player stopped the
    /// marker (0..1 across the bar). The core validates the input,
    /// grades it against the hot zone it chose, and lets the iron
    /// cool: a cold iron wastes the strike however true the aim.
    /// After the last strike the piece is settled in the ledger.</summary>
    public ForgeView ForgeStrike(double position, int currentDay)
    {
        if (_forge is not { Stage: ForgeStage.Forging } forge)
            return ForgeViewOf(_forge, "آهنی روی سندان نیست.");
        if (!double.IsFinite(position))
        {
            forge.MessageFa = "چکش از دستت در رفت؛ نشان را نگه دار و دوباره بزن.";
            return ForgeViewOf(forge);
        }
        Person smith = forge.Smith;
        if (!IsActive(smith) || smith.LocationId != "smithy")
        {
            forge.Stage = ForgeStage.Closed;
            forge.MessageFa =
                $"{smith.Name} دیگر پای سندان نیست؛ کار نیمه‌کاره ماند و پولی جابه‌جا نشد.";
            return ForgeViewOf(forge);
        }

        position = Clamp(position, 0, 1);
        double distance = Math.Abs(position - forge.ZoneCenter);
        int grade = distance <= forge.ZoneHalfWidth ? 2
            : distance <= forge.ZoneHalfWidth * 2.6 ? 1
            : 0;
        string label;
        if (forge.Heat < 35)
        {
            grade = 0;
            label = "آهن سرد بود؛ ضربه هدر رفت";
        }
        else if (forge.Heat < 55 && grade == 2)
        {
            grade = 1;
            label = "آهن رو به سردی بود؛ ضربه نیمه‌کاره شد";
        }
        else
        {
            label = grade switch
            {
                2 => "ضربه دقیق، درست روی لبه",
                1 => "ضربه نزدیک، لبه را گرفت",
                _ => "ضربه کج رفت",
            };
        }
        forge.Score += grade;
        forge.StrikesLeft -= 1;
        forge.Heat = Math.Max(0, forge.Heat - 20);
        forge.LastStrikeLabelFa = label;

        if (forge.StrikesLeft <= 0)
            return SettleForge(forge, currentDay);
        ForgeNextZone(forge);
        forge.MessageFa = forge.Heat < 35
            ? $"{smith.Name} سر تکان داد: «آهن سرد شده. یا با زغال داغش کن یا ضربه‌ها را هدر بده.»"
            : $"{label}. {smith.Name} آهن را چرخاند: «باز بزن.»";
        return ForgeViewOf(forge);
    }

    /// <summary>Back into the fire: charcoal costs real coin, paid
    /// to the smith now, and never eats the coin reserved for the
    /// piece itself.</summary>
    public ForgeView ForgeReheat(int currentDay)
    {
        if (_forge is not { Stage: ForgeStage.Forging } forge)
            return ForgeViewOf(_forge, "آهنی روی سندان نیست.");
        if (forge.ReheatsLeft <= 0)
        {
            forge.MessageFa = "زغال کوره تمام شده؛ با همین گرما کار را تمام کن.";
            return ForgeViewOf(forge);
        }
        if (Player!.Money - ForgeCharcoalPrice < forge.BasePrice * 1.10)
        {
            forge.MessageFa =
                "پول زغال را بدهی، پول خود کار نمی‌ماند؛ با همین گرما ادامه بده.";
            return ForgeViewOf(forge);
        }
        Pay(Player, forge.Smith, ForgeCharcoalPrice);
        forge.ReheatsLeft -= 1;
        forge.Heat = Math.Min(100, forge.Heat + 60);
        forge.MessageFa =
            $"آهن دوباره در کوره سرخ شد و {ForgeCharcoalPrice:0} سکه زغال دادی. حالا بزن.";
        return ForgeViewOf(forge);
    }

    /// <summary>The piece is finished: quality from the strikes
    /// bends durability, edge and price inside their bands, the
    /// coin moves, and the smith remembers what kind of hands the
    /// player has.</summary>
    private ForgeView SettleForge(ForgeState forge, int currentDay)
    {
        Person smith = forge.Smith;
        double quality = Clamp(forge.Score / (ForgeStrikesTotal * 2.0), 0, 1);
        double priceFactor = 1.10 - 0.20 * quality;
        double finalPrice = Math.Round(forge.BasePrice * priceFactor, 2);
        forge.FinalPrice = finalPrice;
        forge.QualityLabelFa = quality switch
        {
            >= 0.8 => "استادانه",
            >= 0.55 => "خوب",
            >= 0.3 => "معمولی",
            _ => "کج و ضعیف",
        };

        // The reserve check at the start guarantees the coin; if
        // something still cannot be paid, no piece changes hands.
        if (Player!.Money < finalPrice)
        {
            forge.Stage = ForgeStage.Closed;
            forge.MessageFa =
                $"پولت به {finalPrice:0.00} سکه نمی‌رسد؛ {smith.Name} کار را روی طاقچه گذاشت و پولی جابه‌جا نشد.";
            return ForgeViewOf(forge);
        }
        Pay(Player, smith, finalPrice);

        string madeFa;
        if (forge.Item is { } item)
        {
            double durability = Math.Round(
                item.Durability * (0.70 + 0.60 * quality));
            double edge = 0.85 + 0.30 * quality;
            if (item.IsAxe)
            {
                Player.AxeId = item.Id;
                Player.AxeDurability = durability;
                Player.GoalProgressMutable["axe-quality"] = edge;
            }
            else
            {
                Player.SwordId = item.Id;
                Player.SwordDurability = durability;
                Player.GoalProgressMutable["sword-quality"] = edge;
            }
            madeFa = $"{item.NameFa} با دست خودت ساخته شد؛ کیفیتش {forge.QualityLabelFa} و دوامش {durability:0} ضربه است";
        }
        else
        {
            EquipmentItem tool = Equipment.ById(
                forge.SharpenAxe ? Player.AxeId : Player.SwordId)!;
            double restored = tool.Durability * (0.35 + 0.45 * quality);
            double edge = 0.90 + 0.25 * quality;
            if (forge.SharpenAxe)
            {
                Player.AxeDurability = Math.Min(tool.Durability,
                    Player.AxeDurability + restored);
                Player.GoalProgressMutable["axe-quality"] = edge;
                madeFa = $"{tool.NameFa} تیز شد؛ لبه‌اش {forge.QualityLabelFa} و دوامش {Player.AxeDurability:0} ضربه شد";
            }
            else
            {
                Player.SwordDurability = Math.Min(tool.Durability,
                    Player.SwordDurability + restored);
                Player.GoalProgressMutable["sword-quality"] = edge;
                madeFa = $"{tool.NameFa} تیز شد؛ لبه‌اش {forge.QualityLabelFa} و دوامش {Player.SwordDurability:0} ضربه شد";
            }
        }

        Player.Skill = Math.Min(60, Player.Skill + 0.2 + 0.4 * quality);
        forge.Stage = ForgeStage.Done;
        (forge.ResultLabelFa, forge.MessageFa) = quality switch
        {
            >= 0.8 => ("شاگرد خوب سندان",
                $"{smith.Name} لبه را نگاه کرد و ابرو بالا داد: «دستت به کار می‌رود.» {madeFa} و {finalPrice:0.00} سکه دادی."),
            >= 0.3 => ("کار تمام شد",
                $"{smith.Name} سر تکان داد: «بد نشد.» {madeFa} و {finalPrice:0.00} سکه دادی."),
            _ => ("مشتری بی‌دقت",
                $"{smith.Name} به لبه کج نگاه کرد: «آهن را هدر دادی.» {madeFa} و {finalPrice:0.00} سکه دادی."),
        };
        RelationshipSystem.Adjust(smith, Player,
            quality >= 0.8 ? 3 : quality < 0.3 ? -2 : 1);
        RelationshipSystem.Remember(smith, currentDay, quality switch
        {
            >= 0.8 => "بازیکن پای سندانم مثل شاگرد خوب کار کرد؛ دستش به چکش می‌رود.",
            < 0.3 => "بازیکن پای سندان بی‌دقت بود و آهن را کج کرد.",
            _ => "بازیکن پای سندانم کار کرد و سفارشش را خودش ساخت.",
        });
        return ForgeViewOf(forge);
    }

    public ForgeView? CurrentForge =>
        _forge is null ? null : ForgeViewOf(_forge);

    private ForgeView ForgeViewOf(ForgeState? forge, string fallback = "")
    {
        if (forge is null)
            return new ForgeView(
                ForgeStage.None, "", "", "", 0, 0, ForgeStrikesTotal,
                0, "", 0.5, 0.1, 1.0, "", 0, ForgeCharcoalPrice, 0, "",
                "", fallback);
        string heat = forge.Heat switch
        {
            >= 75 => "آهن سفید و داغ است",
            >= 55 => "آهن سرخ و آماده است",
            >= 35 => "آهن رو به سردی است",
            _ => "آهن سرد شده است",
        };
        return new ForgeView(
            forge.Stage, forge.Smith.Name, forge.OrderId,
            forge.OrderLabelFa, forge.BasePrice, forge.StrikesLeft,
            ForgeStrikesTotal, forge.Heat, heat, forge.ZoneCenter,
            forge.ZoneHalfWidth, forge.MarkerSpeed,
            forge.LastStrikeLabelFa, forge.ReheatsLeft,
            ForgeCharcoalPrice, forge.FinalPrice, forge.QualityLabelFa,
            forge.ResultLabelFa, forge.MessageFa);
    }
}
