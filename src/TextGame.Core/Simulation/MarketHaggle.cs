namespace TextGame.Core;

/// <summary>How hard the player pushes in one haggling round.</summary>
public enum HaggleMove
{
    Gentle,
    Bold,
    Rival,
}

/// <summary>Where one market haggle stands right now.</summary>
public enum HaggleStage
{
    None,
    Bargaining,
    Weighing,
    Settled,
    Closed,
}

/// <summary>
/// What the interface may honestly show about a market haggle: the
/// seller, the bundle, the price on the table and how much patience
/// is left, in words. Exact patience is a developer number; normal
/// play sees the seller's face change, not a counter.
/// </summary>
public sealed record HaggleView(
    HaggleStage Stage,
    string SellerId,
    string SellerName,
    Good Good,
    string GoodLabelFa,
    double Quantity,
    double AskingPrice,
    double CurrentPrice,
    string PatienceLabelFa,
    int PatienceLeft,
    string MessageFa,
    double ScaleCenter,
    double ScaleZoneHalfWidth,
    double ScaleSpeed,
    double FinalPrice,
    string ResultLabelFa,
    string RivalLabelFa,
    string RivalHintFa,
    bool RivalHasTeeth);

/// <summary>One bundle the player can start haggling over here.</summary>
public sealed record HaggleOffer(
    string SellerId,
    string SellerName,
    Good Good,
    string GoodLabelFa,
    double Quantity,
    double AskingPrice);

public sealed partial class Simulation
{
    // ------------------------------------------------- market haggle
    // Loop 1 of the gameplay stages: bargaining plus the scale.
    // The bundle, the money and the goods are the same ledger the
    // daily market uses; haggling only moves the price inside a
    // bounded band around the real market price, and the scale
    // result can only bend that agreed price a little. Nothing is
    // created: the seller's stock and the player's purse are checked
    // before anything moves.

    private sealed class HaggleState
    {
        public required Person Seller;
        public required Good Good;
        public double Quantity;
        public double AskingPrice;
        public double CurrentPrice;
        public double FloorPrice;
        public int PatienceLeft;
        public HaggleStage Stage = HaggleStage.Bargaining;
        public string MessageFa = "";
        public double ScaleCenter = 0.5;
        public double ScaleZoneHalfWidth = 0.09;
        public double ScaleSpeed = 1.0;
        public double FinalPrice;
        public string ResultLabelFa = "";
    }

    private HaggleState? _haggle;

    private static string HaggleGoodLabelFa(Good good) => good switch
    {
        Good.Porridge => "آش گندم",
        Good.Wheat => "گندم",
        Good.Bread => "نان",
        _ => good.ToString(),
    };

    /// <summary>The bundles on offer at the market right now: Nader's
    /// porridge and wheat, and Bahram's wheat when he stands here.
    /// A dead, imprisoned or absent seller offers nothing.</summary>
    public IReadOnlyList<HaggleOffer> MarketHaggleOffers(int currentDay)
    {
        var offers = new List<HaggleOffer>();
        if (Player is null) return offers;
        foreach ((string sellerId, Good good, double quantity) in new[]
                 {
                     ("nader", Good.Porridge, 6.0),
                     ("nader", Good.Wheat, 3.0),
                     ("bahram", Good.Wheat, 4.0),
                 })
        {
            Person seller = _byId[sellerId];
            if (!IsActive(seller) || seller.LocationId != "market") continue;
            if (sellerId == "nader" && NaderEmbargoActive) continue;
            if (seller.InventoryMutable[good] < quantity) continue;
            offers.Add(new HaggleOffer(
                sellerId, seller.Name, good, HaggleGoodLabelFa(good),
                quantity, HaggleAskingPrice(seller, good, quantity, currentDay)));
        }
        return offers;
    }

    /// <summary>What the same bundle costs bought directly at the
    /// market price, with no haggling. The haggle is anchored to
    /// this: the opening ask sits only a little above it and the
    /// seller's floor sits below it, so bargaining well is always
    /// cheaper than buying direct — never a trap that costs more
    /// than the plain purchase it replaces.</summary>
    private double HaggleMarketPrice(Person seller, Good good, double quantity)
    {
        double market = ComputePrices()[good] * quantity;
        if (seller.Id == "nader" && NaderDiscountActive) market *= 0.9;
        return market;
    }

    private double HaggleAskingPrice(
        Person seller, Good good, double quantity, int currentDay)
    {
        double market = HaggleMarketPrice(seller, good, quantity);
        // The opening ask carries a little of the seller's greed;
        // a seller the player annoyed yesterday opens higher still.
        double markup = 1.03 + seller.Traits.Greed / 2000.0;
        if (currentDay <= seller.ProgressOf("haggle-markup-until"))
            markup *= 1.05;
        return Math.Round(market * markup, 2);
    }

    private int HagglePatienceFor(Person seller, int currentDay)
    {
        // Patience spent today stays spent: leaving and returning
        // does not reset the seller's temper.
        if (seller.ProgressOf("haggle-day") == currentDay)
            return Math.Max(0, (int)seller.ProgressOf("haggle-patience"));
        double relationship = RelationshipSystem.Get(seller, "player");
        double grudge = RelationshipSystem.GrudgeOf(seller, "player");
        int patience = 4
            - (seller.Traits.Greed >= 75 ? 1 : 0)
            + (relationship >= 20 ? 1 : 0)
            - (grudge >= 30 ? 1 : 0);
        return Math.Clamp(patience, 2, 5);
    }

    private void SaveHagglePatience(Person seller, int currentDay, int patience)
    {
        seller.GoalProgressMutable["haggle-day"] = currentDay;
        seller.GoalProgressMutable["haggle-patience"] = patience;
    }

    /// <summary>Opens a haggle over one bundle, or resumes today's
    /// haggle with the same seller where it was left.</summary>
    public HaggleView StartHaggle(
        string sellerId, Good good, int currentDay, string playerLocationId)
    {
        HaggleView Refused(string message) => new(
            HaggleStage.Closed, sellerId, "", good, HaggleGoodLabelFa(good),
            0, 0, 0, "", 0, message, 0.5, 0.09, 1.0, 0, "",
            "تهدید به رقیبش کن", "«می‌روم پیش آن یکی»", false);

        if (Player is null) return Refused("بازیکنی در این شبیه‌سازی نیست.");
        if (!_byId.TryGetValue(sellerId, out Person? seller)
            || sellerId is not ("nader" or "bahram"))
            return Refused("اینجا کسی برای چانه‌زدن نیست.");
        if (!IsActive(seller))
            return Refused($"{seller.Name} امروز در بازار نیست که چانه بزند.");
        if (playerLocationId != "market" || seller.LocationId != "market")
            return Refused("چانه‌زنی بازار در خود بازار است؛ اول به بازار برو و کنار فروشنده بایست.");
        if (sellerId == "nader" && NaderEmbargoActive)
            return Refused("نادر بازار را تحریم کرده و دکانش بسته است؛ چانه‌ای در کار نیست.");
        if (good is not (Good.Porridge or Good.Wheat)
            || (sellerId == "bahram" && good != Good.Wheat))
            return Refused("این جنس روی بساط این فروشنده نیست.");

        double quantity = good == Good.Porridge ? 6.0 : sellerId == "bahram" ? 4.0 : 3.0;
        if (seller.InventoryMutable[good] < quantity)
            return Refused($"{seller.Name} آن‌قدر {HaggleGoodLabelFa(good)} ندارد که سرش چانه بزنی.");

        int patience = HagglePatienceFor(seller, currentDay);
        if (patience <= 0)
            return Refused(
                $"{seller.Name} امروز دیگر حوصله چانه ندارد؛ در را بسته و گفته فردا بیا.");
        int dealsToday = seller.ProgressOf("haggle-deals-day") == currentDay
            ? (int)seller.ProgressOf("haggle-deals")
            : 0;
        if (dealsToday >= 2)
            return Refused(
                $"{seller.Name} امروز دو معامله با تو کرده و دیگر سر قیمت بحث نمی‌کند.");

        double asking = HaggleAskingPrice(seller, good, quantity, currentDay);
        // Resuming today keeps yesterday's... today's last counter:
        // the price factor the seller already conceded stays conceded,
        // and walking away never reopens the opening ask.
        double factor = seller.ProgressOf("haggle-day") == currentDay
            && seller.ProgressOf("haggle-factor") > 0
                ? seller.ProgressOf("haggle-factor")
                : 1.0;
        double relationship = RelationshipSystem.Get(seller, "player");
        double grudge = RelationshipSystem.GrudgeOf(seller, "player");
        bool drought = _droughtScenario && currentDay is >= 31 and <= 60;
        // The floor is anchored to the direct market price, not to
        // the inflated ask: a good haggle ends below what buying
        // direct would have cost, and the player can feel it.
        double marketPrice = HaggleMarketPrice(seller, good, quantity);
        double floorFactor = 0.80
            + seller.Traits.Greed / 1000.0
            - Math.Clamp(relationship, -40, 40) / 800.0
            + Math.Min(grudge, 60) / 1200.0
            + (drought ? 0.03 : 0)
            - (seller.InventoryMutable[good] >= quantity * 6 ? 0.02 : 0);
        floorFactor = Clamp(floorFactor, 0.72, 0.95);

        _haggle = new HaggleState
        {
            Seller = seller,
            Good = good,
            Quantity = quantity,
            AskingPrice = asking,
            CurrentPrice = Math.Round(asking * factor, 2),
            FloorPrice = Math.Round(marketPrice * floorFactor, 2),
            PatienceLeft = patience,
            MessageFa = factor < 1.0
                ? $"{seller.Name} گفت: «باز برگشتی؟ همان قیمت آخر سر جایش است.»"
                : $"{seller.Name} کیسه را جلو کشید: «{quantity:0} واحد {HaggleGoodLabelFa(good)}، {asking:0.00} سکه. کمتر از این ضرر است.» " +
                  $"(خرید مستقیم همین مقدار حدود {marketPrice:0.00} سکه است؛ چانه برای پایین‌تر از آن است.)",
        };
        SaveHagglePatience(seller, currentDay, patience);
        return HaggleViewOf(_haggle);
    }

    /// <summary>
    /// The real alternative behind a rival threat, if one honestly
    /// exists: wheat is sold by both Nader and Bahram, so each is
    /// the other's rival when he stands at the market with stock.
    /// Porridge is Nader's alone — he is the village's only
    /// merchant and knows it — so against him, or when the other
    /// wheat seller is absent, the threat is a bluff about the
    /// road to the city, and he can call it.
    /// </summary>
    private Person? RivalAlternative(Person seller, Good good,
        double quantity)
    {
        if (good != Good.Wheat) return null;
        string otherId = seller.Id == "nader" ? "bahram" : "nader";
        if (!_byId.TryGetValue(otherId, out Person? other)) return null;
        if (!IsActive(other) || other.LocationId != "market") return null;
        if (otherId == "nader" && NaderEmbargoActive) return null;
        return other.InventoryMutable[good] >= quantity ? other : null;
    }

    /// <summary>One bargaining round. The seller counters toward his
    /// floor or, when his patience runs out, closes the door: the
    /// haggle is over for today and tomorrow he opens higher.</summary>
    public HaggleView HaggleOffer(HaggleMove move, int currentDay)
    {
        if (_haggle is not { Stage: HaggleStage.Bargaining } haggle)
            return HaggleViewOf(_haggle, "چانه‌ای در کار نیست.");
        Person seller = haggle.Seller;
        if (!IsActive(seller) || seller.LocationId != "market")
        {
            haggle.Stage = HaggleStage.Closed;
            haggle.MessageFa = $"{seller.Name} دیگر پای بساط نیست؛ چانه نیمه‌کاره ماند.";
            return HaggleViewOf(haggle);
        }

        double relationship = RelationshipSystem.Get(seller, "player");

        // A rival threat with no rival behind it is a bluff about
        // the city road, and a monopolist calls it: extra patience
        // burned, no real cut, and he remembers being played.
        if (move == HaggleMove.Rival
            && RivalAlternative(seller, haggle.Good, haggle.Quantity)
                is null)
        {
            haggle.PatienceLeft = Math.Max(0, haggle.PatienceLeft - 2);
            SaveHagglePatience(seller, currentDay, haggle.PatienceLeft);
            bool drought = _droughtScenario
                && currentDay is >= 31 and <= 60;
            if (relationship >= 20)
            {
                // A friend gets a token step, not a real concession.
                double token = haggle.CurrentPrice
                    - (haggle.CurrentPrice - haggle.FloorPrice) * 0.10;
                haggle.CurrentPrice = Math.Round(
                    Math.Max(token, haggle.FloorPrice), 2);
                seller.GoalProgressMutable["haggle-factor"] =
                    haggle.CurrentPrice / haggle.AskingPrice;
            }
            RelationshipSystem.Adjust(seller, Player!, -2);
            seller.GrudgesMutable["player"] = Clamp(
                RelationshipSystem.GrudgeOf(seller, "player") + 3, 0, 100);
            if (seller.ProgressOf("haggle-bluff-day") != currentDay)
            {
                seller.GoalProgressMutable["haggle-bluff-day"] = currentDay;
                RelationshipSystem.Remember(seller, currentDay,
                    "بازیکن خواست با حرف رقیب و شهر سرم کلاه بگذارد؛ در این روستا جنس دست من است.");
            }
            haggle.MessageFa = seller.Id == "nader"
                ? $"{seller.Name} خندید: «از شهر می‌آوری؟ جاده را دیده‌ای؟ " +
                  (drought
                      ? "در این خشکسالی کاروانی هم رد نمی‌شود. "
                      : "تا بروی و برگردی، گرسنه مانده‌ای. ") +
                  $"در این روستا جنس دست من است. {haggle.CurrentPrice:0.00} سکه، همین.»"
                : $"{seller.Name} شانه بالا انداخت: «رقیب؟ آن یکی امروز بساط ندارد. " +
                  $"از شهر هم که بیاوری، راهش دور است. {haggle.CurrentPrice:0.00} سکه، همین.»";
            if (haggle.PatienceLeft <= 0)
                haggle.MessageFa +=
                    $" دستش را روی کیسه گذاشت: «حرف آخرم همین بود؛ یا بخر یا برو.»";
            return HaggleViewOf(haggle);
        }

        int cost = move switch
        {
            HaggleMove.Gentle => 1,
            HaggleMove.Bold => 2,
            _ => relationship >= 15 ? 1 : 2,
        };
        double cut = move switch
        {
            HaggleMove.Gentle => 0.06,
            HaggleMove.Bold => 0.13,
            _ => 0.12,
        };
        double proposed = haggle.CurrentPrice * (1 - cut);
        haggle.PatienceLeft -= cost;
        SaveHagglePatience(seller, currentDay, Math.Max(0, haggle.PatienceLeft));

        if (proposed >= haggle.FloorPrice * 1.01)
        {
            haggle.CurrentPrice = Math.Round(proposed, 2);
            Person? rivalNow = move == HaggleMove.Rival
                ? RivalAlternative(seller, haggle.Good, haggle.Quantity)
                : null;
            haggle.MessageFa = rivalNow is not null
                ? $"{seller.Name} به بساط {rivalNow.Name} نگاه کرد و زود گفت: «باشد، {haggle.CurrentPrice:0.00} سکه. پیش او نرو، همین‌جا بکشیمش.»"
                : $"{seller.Name} مکث کرد و سر تکان داد: «باشد، {haggle.CurrentPrice:0.00} سکه. حالا بکشیمش.»";
            haggle.MessageFa += HaggleSavedSuffix(haggle);
            seller.GoalProgressMutable["haggle-factor"] =
                haggle.CurrentPrice / haggle.AskingPrice;
            return HaggleViewOf(haggle);
        }

        // Counter: he gives up part of the gap to his floor. Greed
        // makes the step smaller; a real rival makes it bigger.
        double step = move switch
        {
            HaggleMove.Gentle => 0.55,
            HaggleMove.Bold => 0.40,
            _ => relationship >= 0 ? 0.70 : 0.30,
        };
        step *= 1.0 - seller.Traits.Greed / 500.0;
        step = Clamp(step, 0.15, 0.75);
        double counter = haggle.CurrentPrice
            - (haggle.CurrentPrice - haggle.FloorPrice) * step;
        haggle.CurrentPrice = Math.Round(Math.Max(counter, haggle.FloorPrice), 2);
        seller.GoalProgressMutable["haggle-factor"] =
            haggle.CurrentPrice / haggle.AskingPrice;

        if (haggle.PatienceLeft <= 0)
        {
            haggle.PatienceLeft = 0;
            haggle.MessageFa =
                $"{seller.Name} دستش را روی کیسه گذاشت: «آخرش {haggle.CurrentPrice:0.00} سکه. یا بخر یا برو؛ دیگر حرفی نیست.»";
        }
        else
        {
            Person? rival = move == HaggleMove.Rival
                ? RivalAlternative(seller, haggle.Good, haggle.Quantity)
                : null;
            haggle.MessageFa = rival is not null
                ? $"{seller.Name} به بساط {rival.Name} نگاه کرد و دندان قروچه کرد: «{haggle.CurrentPrice:0.00} سکه. پیش او بروی، از این ارزان‌تر گیرت نمی‌آید.»"
                : $"{seller.Name} اخم کرد: «{haggle.CurrentPrice:0.00} سکه. از این کمتر نمی‌شود.»";
            haggle.MessageFa += HaggleSavedSuffix(haggle);
        }
        return HaggleViewOf(haggle);
    }

    /// <summary>The visible reward of bargaining so far: how much
    /// the player has already shaved off the opening ask. Shown
    /// only once it is big enough to feel.</summary>
    private static string HaggleSavedSuffix(HaggleState haggle)
    {
        double saved = haggle.AskingPrice - haggle.CurrentPrice;
        return saved >= 0.05
            ? $" (تا اینجا {saved:0.00} سکه از قیمت اولش کم کردی.)"
            : "";
    }

    /// <summary>The player pushes once too often, or walks away after
    /// the seller's last word: the door closes for today.</summary>
    public HaggleView HagglePushTooFar(int currentDay)
    {
        if (_haggle is not { Stage: HaggleStage.Bargaining } haggle)
            return HaggleViewOf(_haggle, "چانه‌ای در کار نیست.");
        Person seller = haggle.Seller;
        haggle.Stage = HaggleStage.Closed;
        haggle.PatienceLeft = 0;
        SaveHagglePatience(seller, currentDay, 0);
        seller.GoalProgressMutable["haggle-markup-until"] = currentDay + 1;
        RelationshipSystem.Adjust(seller, Player!, -4);
        seller.GrudgesMutable["player"] = Clamp(
            RelationshipSystem.GrudgeOf(seller, "player") + 6, 0, 100);
        RelationshipSystem.Remember(seller, currentDay,
            "بازیکن سر بساط آن‌قدر چانه زد که در را بستم؛ فردا گران‌تر حساب می‌کنم.");
        haggle.MessageFa =
            $"{seller.Name} کیسه را عقب کشید: «بس است. امروز به تو نمی‌فروشم؛ فردا هم گران‌تر است.»";
        return HaggleViewOf(haggle);
    }

    /// <summary>Walking away politely keeps the conceded price and
    /// the remaining patience for later today.</summary>
    public HaggleView HaggleWalkAway()
    {
        if (_haggle is { Stage: HaggleStage.Bargaining } haggle)
        {
            haggle.Stage = HaggleStage.Closed;
            haggle.MessageFa =
                $"از بساط {haggle.Seller.Name} دور شدی؛ قیمت آخر و حوصله‌اش برای امروز سر جایش ماند.";
        }
        return HaggleViewOf(_haggle, "چانه‌ای در کار نیست.");
    }

    /// <summary>The price is agreed; now the bundle goes on the
    /// scale. The core picks where the true weight sits and how
    /// wide the honest zone is; the interface only times the stop.</summary>
    public HaggleView HaggleAcceptPrice(int currentDay)
    {
        if (_haggle is not { Stage: HaggleStage.Bargaining } haggle)
            return HaggleViewOf(_haggle, "چانه‌ای در کار نیست.");
        Person seller = haggle.Seller;
        if (!IsActive(seller) || seller.LocationId != "market")
        {
            haggle.Stage = HaggleStage.Closed;
            haggle.MessageFa = $"{seller.Name} دیگر پای بساط نیست؛ معامله نشد.";
            return HaggleViewOf(haggle);
        }
        if (Player!.Money < haggle.CurrentPrice * 0.85)
        {
            haggle.MessageFa =
                $"پولت به این قیمت نمی‌رسد؛ {haggle.CurrentPrice:0.00} سکه لازم است و تو {Player.Money:0.00} سکه داری.";
            return HaggleViewOf(haggle);
        }
        bool drought = _droughtScenario && currentDay is >= 31 and <= 60;
        haggle.ScaleCenter = 0.32 + Uniform01() * 0.36;
        haggle.ScaleZoneHalfWidth = Clamp(
            0.105 - seller.Traits.Greed / 2500.0 - (drought ? 0.012 : 0),
            0.055, 0.11);
        haggle.ScaleSpeed = Clamp(
            0.85 + seller.Traits.Greed / 220.0 + (drought ? 0.15 : 0),
            0.85, 1.45);
        haggle.Stage = HaggleStage.Weighing;
        haggle.MessageFa =
            $"{seller.Name} کیسه را روی ترازو گذاشت. عقربه می‌لرزد؛ درست روی وزن واقعی نگهش دار.";
        return HaggleViewOf(haggle);
    }

    /// <summary>
    /// The scale stops where the player stopped it (0..1 across the
    /// dial). The core validates the input, grades it against the
    /// true weight it chose, and settles the trade in the real
    /// ledger: exact catches the short weight and wins compensation,
    /// near is an honest trade, bad lets the seller keep the upper
    /// hand. The bend is bounded, so no input can create money.
    /// </summary>
    public HaggleView HaggleSubmitScale(double position, int currentDay)
    {
        if (_haggle is not { Stage: HaggleStage.Weighing } haggle)
            return HaggleViewOf(_haggle, "ترازویی در کار نیست.");
        Person seller = haggle.Seller;
        if (!double.IsFinite(position))
        {
            haggle.MessageFa = "عقربه از دستت در رفت؛ دوباره نگهش دار.";
            return HaggleViewOf(haggle);
        }
        position = Clamp(position, 0, 1);
        double distance = Math.Abs(position - haggle.ScaleCenter);
        int grade = distance <= haggle.ScaleZoneHalfWidth ? 2
            : distance <= haggle.ScaleZoneHalfWidth * 2.6 ? 1
            : 0;
        double factor = grade switch { 2 => 0.90, 1 => 1.0, _ => 1.05 };
        // A clumsy scale stop can bend the agreed price up a
        // little, but never far past the opening ask: the
        // mini-game must not turn a won bargain into a loss
        // bigger than not bargaining at all.
        double finalPrice = Math.Round(Math.Min(
            haggle.CurrentPrice * factor, haggle.AskingPrice * 1.02), 2);

        if (!IsActive(seller) || seller.InventoryMutable[haggle.Good] < haggle.Quantity)
        {
            haggle.Stage = HaggleStage.Closed;
            haggle.MessageFa = "جنس دیگر روی بساط نیست؛ معامله نشد و پولی جابه‌جا نشد.";
            return HaggleViewOf(haggle);
        }
        if (Player!.Money < finalPrice)
        {
            haggle.Stage = HaggleStage.Closed;
            haggle.MessageFa =
                $"پولت به {finalPrice:0.00} سکه نمی‌رسد؛ معامله نشد و پولی جابه‌جا نشد.";
            return HaggleViewOf(haggle);
        }

        seller.InventoryMutable[haggle.Good] -= haggle.Quantity;
        Player.InventoryMutable[haggle.Good] += haggle.Quantity;
        Pay(Player, seller, finalPrice);
        if (haggle.Good == Good.Bread) _playerBreadBoughtToday += haggle.Quantity;

        int dealsToday = seller.ProgressOf("haggle-deals-day") == currentDay
            ? (int)seller.ProgressOf("haggle-deals")
            : 0;
        seller.GoalProgressMutable["haggle-deals-day"] = currentDay;
        seller.GoalProgressMutable["haggle-deals"] = dealsToday + 1;
        seller.GoalProgressMutable["haggle-factor"] = 1.0;

        haggle.Stage = HaggleStage.Settled;
        haggle.FinalPrice = finalPrice;
        (haggle.ResultLabelFa, haggle.MessageFa) = grade switch
        {
            2 => ("کم‌فروشی لو رفت",
                $"عقربه درست روی وزن واقعی ایستاد؛ کیسه سبک‌تر از حرف {seller.Name} بود. " +
                $"جبران کرد و {haggle.Quantity:0} واحد {HaggleGoodLabelFa(haggle.Good)} را {finalPrice:0.00} سکه بردی."),
            1 => ("معامله عادی",
                $"ترازو نزدیک وزن واقعی ایستاد؛ {haggle.Quantity:0} واحد {HaggleGoodLabelFa(haggle.Good)} " +
                $"را همان {finalPrice:0.00} سکه‌ای که چانه زده بودی بردی."),
            _ => ("دست بالا با فروشنده ماند",
                $"عقربه از وزن واقعی گذشت و {seller.Name} لبخند زد؛ " +
                $"{haggle.Quantity:0} واحد {HaggleGoodLabelFa(haggle.Good)} برایت {finalPrice:0.00} سکه تمام شد."),
        };
        double savedTotal = haggle.AskingPrice - finalPrice;
        haggle.MessageFa += savedTotal >= 0.05
            ? $" در مجموع {savedTotal:0.00} سکه از قیمت اولش ارزان‌تر بردی."
            : savedTotal <= -0.05
                ? $" در مجموع {-savedTotal:0.00} سکه از قیمت اولش گران‌تر شد."
                : "";
        RelationshipSystem.Adjust(seller, Player, grade == 2 ? 2 : grade == 0 ? -1 : 1);
        RelationshipSystem.Remember(seller, currentDay, grade switch
        {
            2 => "بازیکن کم‌فروشی‌ام را روی ترازو گرفت؛ مجبور شدم جبران کنم.",
            0 => "بازیکن روی ترازو ناشی بود؛ معامله به نفع من تمام شد.",
            _ => "با بازیکن چانه زدیم و معامله‌مان سر گرفت.",
        });
        return HaggleViewOf(haggle);
    }

    public HaggleView? CurrentHaggle =>
        _haggle is null ? null : HaggleViewOf(_haggle);

    private HaggleView HaggleViewOf(HaggleState? haggle, string fallback = "")
    {
        if (haggle is null)
            return new HaggleView(
                HaggleStage.None, "", "", Good.Wheat, "", 0, 0, 0,
                "", 0, fallback, 0.5, 0.09, 1.0, 0, "",
                "تهدید به رقیبش کن", "«می‌روم پیش آن یکی»", false);
        string patience = haggle.PatienceLeft switch
        {
            >= 4 => "حوصله‌اش زیاد است",
            3 => "هنوز حوصله دارد",
            2 => "حوصله‌اش کم شده",
            1 => "لب مرز است؛ یک حرف دیگر و در را می‌بندد",
            _ => "دیگر حوصله ندارد",
        };
        Person? rival = RivalAlternative(
            haggle.Seller, haggle.Good, haggle.Quantity);
        return new HaggleView(
            haggle.Stage, haggle.Seller.Id, haggle.Seller.Name,
            haggle.Good, HaggleGoodLabelFa(haggle.Good), haggle.Quantity,
            haggle.AskingPrice, haggle.CurrentPrice, patience,
            haggle.PatienceLeft, haggle.MessageFa, haggle.ScaleCenter,
            haggle.ScaleZoneHalfWidth, haggle.ScaleSpeed,
            haggle.FinalPrice, haggle.ResultLabelFa,
            rival is not null ? "تهدید به رقیبش کن" : "بگو از شهر می‌آورم",
            rival is not null
                ? $"«می‌روم پیش {rival.Name}»"
                : "راه شهر دور است؛ شاید باور نکند",
            rival is not null);
    }
}
