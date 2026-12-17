namespace TextGame.Core;

/// <summary>
/// Nader's own chain: a greedy monopolist who backs whoever pays rent
/// and squeezes whoever does not. Support is scored from profit, rent
/// and danger, so the same man can fund Michael heavily, lightly, not
/// at all, back Farhad, or invest in the player. Alliance with the
/// hoarder, an embargo, hired muscle and a corruption exposure are
/// real state with real money, knowledge and relationship effects.
/// Three/four-faction war and a player chief are a future vision and
/// are deliberately not built here; only their seeds (stance, mercenary
/// money, player backing) exist.
/// </summary>
public sealed partial class Simulation
{
    private Person Nader => _byId["nader"];

    /// <summary>0 undecided, 1 Michael, 2 Farhad, 3 nobody, 4 player.</summary>
    internal int NaderStance => (int)Nader.ProgressOf("nader-stance");
    internal int NaderSupportLevel => Math.Clamp((int)Nader.ProgressOf("nader-support-level"), 1, 3);
    internal bool NaderEmbargoActive => Day < Nader.ProgressOf("nader-embargo-until");
    internal bool NaderDiscountActive => Day < Nader.ProgressOf("nader-discount-until");

    public string NaderSupportFa()
    {
        string level = NaderSupportLevel switch { 1 => "کم", 2 => "متوسط", _ => "زیاد" };
        return NaderStance switch
        {
            1 => $"حمایت {level} از مایکل",
            2 => $"حمایت {level} از فرهاد",
            3 => "حمایت از هیچ‌کدام",
            4 => $"حمایت {level} از تو",
            _ => "هنوز طرفی نگرفته",
        };
    }

    /// <summary>The scarcest good right now, from real stock vs target.</summary>
    public (string Name, double Price) ScarcestGoodFa()
    {
        Good scarcest = Enum.GetValues<Good>()
            .OrderBy(g => TotalStock(g) / TargetStock[g]).First();
        string name = scarcest switch
        {
            Good.Wheat => "گندم",
            Good.Bread => "نان",
            Good.Iron => "آهن",
            Good.Tools => "ابزار",
            _ => "آش گندم",
        };
        return (name, ComputePrices()[scarcest]);
    }

    private int SupportLevelFor(Person target, double rent, double danger)
    {
        double score = DecisionSystem.Utility(Nader,
            greed: 0.8, ambition: 0.6, corruptibility: 0.5,
            relationship: RelationshipSystem.Get(Nader, target.Id))
            + rent - danger
            + Math.Min(0.4, Nader.Money / 600.0);
        return score >= 1.55 ? 3 : score >= 1.05 ? 2 : 1;
    }

    private void SetSupport(int stance, Person? target, int level, int day, string detail)
    {
        Nader.GoalProgressMutable["nader-stance"] = stance;
        Nader.GoalProgressMutable["nader-support-level"] = level;
        double amount = target is null ? 0
            : Math.Min(Nader.Money * 0.12, level switch { 1 => 3.0, 2 => 7.0, _ => 14.0 });
        if (target is not null && amount > 0) Pay(Nader, target, amount);
        RelationshipSystem.Remember(Nader, day, detail);
        if (target is not null && target.Id != "player")
        {
            RelationshipSystem.Adjust(Nader, target, level * 2);
            EventSystem.Teach(target, "nader-support", KnowledgeSource.Told, 0.85, day, detail);
        }
        RecordEvent("nader-support", day, "market", "nader",
            target?.Id ?? "farhad", detail, part: DayPart.Evening);
    }

    /// <summary>Dialogue effects for Nader; text lives in nader.txt.</summary>
    internal void NaderDialogueEffect(string key, int day)
    {
        Person michael = _byId["michael"], farhad = _byId["farhad"], bahram = _byId["bahram"];
        switch (key)
        {
            case "حمایت-مایکل":
            {
                int level = SupportLevelFor(michael, rent: 0.45,
                    danger: EventSystem.ConfidenceOf(farhad, "michael-plot") * 0.5);
                SetSupport(1, michael, level, day,
                    $"نادر حمایت {level} از مایکل را انتخاب کرد؛ رانت آینده‌اش را حساب کرده است.");
                michael.GoalProgressMutable["supporters"] =
                    Math.Min(16, michael.ProgressOf("supporters") + level * 0.3);
                farhad.GoalProgressMutable["pressure"] = farhad.ProgressOf("pressure") + level * 0.5;
                break;
            }
            case "حمایت-فرهاد":
            {
                int level = SupportLevelFor(farhad, rent: 0.1,
                    danger: Math.Max(0, -RelationshipSystem.Get(Nader, "farhad")) / 60.0);
                SetSupport(2, farhad, level, day,
                    $"نادر این بار حمایت {level} از فرهاد را انتخاب کرد؛ سودش را در ثبات دید.");
                farhad.GoalProgressMutable["preparedness"] =
                    farhad.ProgressOf("preparedness") + level * 0.7;
                farhad.GoalProgressMutable["pressure"] =
                    Math.Max(0, farhad.ProgressOf("pressure") - level * 0.4);
                RelationshipSystem.Adjust(Nader, michael, -level * 2);
                break;
            }
            case "حمایت-هیچ‌کدام":
                SetSupport(3, null, 1, day, "نادر از هیچ‌کدام حمایت نکرد؛ پولش را نگه داشت تا برنده معلوم شود.");
                break;
            case "حمایت-بازیکن":
            {
                if (Player is null) break;
                int level = SupportLevelFor(Player, rent: 0.25,
                    danger: Math.Max(0, -RelationshipSystem.Get(Nader, "player")) / 50.0);
                SetSupport(4, Player, level, day,
                    $"نادر حمایت {level} از بازیکن را انتخاب کرد؛ روی آینده او سرمایه گذاشت.");
                foreach (PopulationGroup g in Population.Groups)
                    g.SupportPlayer = Clamp(g.SupportPlayer + level * 2, 0, 100);
                RelationshipSystem.Adjust(Player, Nader, level * 2);
                break;
            }
            case "اتحاد-بهرام":
            {
                double qty = Math.Min(3.0, Nader.InventoryMutable[Good.Wheat]);
                Nader.InventoryMutable[Good.Wheat] -= qty;
                bahram.HiddenWheat += qty;
                bahram.Suspicion = Clamp(bahram.Suspicion + 0.08, 0, 1);
                _bahramDroughtReserve = 9;
                Nader.GoalProgressMutable["nader-bahram-alliance"] = 1;
                RelationshipSystem.Adjust(Nader, bahram, 8);
                RelationshipSystem.Remember(Nader, day, "با بهرام محتکار بستم؛ گندم را قایم می‌کند و من گران می‌فروشم.");
                RelationshipSystem.Remember(bahram, day, "نادر شریک احتکارم شد؛ پولش پشت زیرزمینم است.");
                RecordEvent("nader-bahram-alliance", day, "market", "nader", "bahram",
                    "نادر و بهرام محتکار متحد شدند.", part: DayPart.Evening);
                break;
            }
            case "شکستن-اتحاد-بهرام":
                _bahramDroughtReserve = 4;
                Nader.GoalProgressMutable["nader-bahram-alliance"] = 0;
                RelationshipSystem.Adjust(Nader, bahram, -10);
                EventSystem.Teach(farhad, "bahram-cellar", KnowledgeSource.Suspected, 0.55, day,
                    "نادر از بهرام برید و زیر لب از گندم پنهانش گفت.");
                RelationshipSystem.Remember(bahram, day, "نادر اتحادمان را شکست؛ دیگر به او اعتماد ندارم.");
                break;
            case "تحریم":
                Nader.GoalProgressMutable["nader-embargo-until"] = day + 5;
                foreach (PopulationGroup g in Population.Groups)
                    g.Satisfaction = Clamp(g.Satisfaction - 2, 0, 100);
                RelationshipSystem.Adjust(Nader, farhad, -5);
                farhad.GoalProgressMutable["pressure"] = farhad.ProgressOf("pressure") + 1.5;
                RecordEvent("nader-embargo", day, "market", "nader", "farhad",
                    "نادر روستا را تحریم کرد و دکانش را بست.", part: DayPart.Evening);
                break;
            case "مزدور":
            {
                double cost = Math.Min(15.0, Nader.Money * 0.08);
                Nader.Money -= cost; _externalMoneyOut += cost;
                Nader.GoalProgressMutable["nader-mercenary"] =
                    Nader.ProgressOf("nader-mercenary") + 1;
                if (Player is not null)
                {
                    Player.Health = Clamp(Player.Health - 3, 0, 100);
                    Player.Satisfaction = Clamp(Player.Satisfaction - 4, 0, 100);
                    RelationshipSystem.Adjust(Player, Nader, -12);
                    RelationshipSystem.Remember(Player, day,
                        "آدم‌های نادر سر راهم سبز شدند؛ تهدیدش فقط حرف نبود.");
                }
                EventSystem.Teach(farhad, "nader-mercenary", KnowledgeSource.Rumor, 0.5, day,
                    "می‌گویند نادر از بیرون روستا آدم اجیر کرده است.");
                RecordEvent("nader-mercenary", day, "market", "nader", "player",
                    "نادر برای فشار آوردن مزدور اجیر کرد.", part: DayPart.Evening);
                break;
            }
            case "لو-دادن-فساد":
                Nader.GoalProgressMutable["nader-evidence"] = 1;
                Nader.Satisfaction = Clamp(Nader.Satisfaction - 6, 0, 100);
                foreach (string id in new[] { "farhad", "sara", "michael" })
                    EventSystem.Teach(_byId[id], "nader-corruption", KnowledgeSource.Told, 0.8, day,
                        "فساد و انحصار نادر لو رفت؛ بازیکن مدرک را رو کرد.");
                if (Player is not null) RelationshipSystem.Adjust(Player, Nader, -10);
                RelationshipSystem.Remember(Nader, day, "فسادم لو رفت؛ لو دهنده را فراموش نمی‌کنم.");
                RecordEvent("nader-corruption-exposed", day, "market", "player", "nader",
                    "فساد نادر لو رفت.", part: DayPart.Evening);
                break;
            case "انکار-فساد":
                Nader.GoalProgressMutable["nader-evidence"] =
                    Math.Max(0, Nader.ProgressOf("nader-evidence") - 0.3);
                RelationshipSystem.Adjust(Nader, farhad, -3);
                RelationshipSystem.Remember(Nader, day, "فساد را انکار کردم؛ گردن نمی‌گیرم.");
                break;
            case "سوزاندن-مدرک":
            {
                double cost = Math.Min(4.0, Nader.Money);
                Nader.Money -= cost; _externalMoneyOut += cost;
                Nader.GoalProgressMutable["nader-evidence"] = 0;
                EventSystem.Teach(farhad, "nader-corruption", KnowledgeSource.Suspected, 0.7, day,
                    "مدرک نادر سوخت، ولی بوی دودش خودش یک مدرک است.");
                RelationshipSystem.Remember(Nader, day, "مدرک‌ها را سوزاندم؛ حالا ثابت کنند.");
                break;
            }
            case "تهدید-وکیل":
            {
                double cost = Math.Min(8.0, Nader.Money);
                Nader.Money -= cost; _externalMoneyOut += cost;
                Nader.GoalProgressMutable["nader-evidence"] =
                    Math.Max(0, Nader.ProgressOf("nader-evidence") - 0.2);
                farhad.GoalProgressMutable["pressure"] = farhad.ProgressOf("pressure") + 1;
                RelationshipSystem.Remember(Nader, day, "تهدید کردم وکیل از شهر می‌آورم و شکایت می‌کنم.");
                break;
            }
            case "انتقام":
            {
                if (Player is not null)
                {
                    double stolen = Math.Min(8.0, Player.Money);
                    Pay(Player, Nader, stolen);
                    Player.Health = Clamp(Player.Health - 4, 0, 100);
                    RelationshipSystem.Adjust(Player, Nader, -15);
                    RelationshipSystem.Remember(Player, day,
                        "بعد از لو دادن نادر، جیبم خالی و تنم کوفته شد؛ کار خودش بود، بی‌مدرک.");
                }
                Nader.GoalProgressMutable["nader-revenge"] =
                    Nader.ProgressOf("nader-revenge") + 1;
                EventSystem.Teach(_byId["sara"], "nader-revenge", KnowledgeSource.Rumor, 0.45, day,
                    "می‌گویند بلایی که سر بازیکن آمد کار آدم‌های نادر بود.");
                RecordEvent("nader-revenge", day, "square", "nader", "player",
                    "نادر غیرمستقیم از لو دهنده انتقام گرفت.", part: DayPart.Evening);
                break;
            }
            case "تخفیف":
                Nader.GoalProgressMutable["nader-discount-until"] = day + 3;
                break;
            case "علم-کردن-آرمان":
            case "حمله-مزدور":
            case "هشدار-آرمان":
                NaderArmanDialogueEffect(key, day);
                break;
            case "اعتراض-قیمت":
            {
                double rel = Player is null ? 0 : RelationshipSystem.Get(Player, "nader");
                Nader.GoalProgressMutable["nader-price-grievance"] =
                    Nader.ProgressOf("nader-price-grievance") + 1;
                if (rel >= 10) Nader.GoalProgressMutable["nader-discount-until"] = day + 2;
                foreach (PopulationGroup g in Population.Groups)
                    g.Satisfaction = Clamp(g.Satisfaction + 0.5, 0, 100);
                break;
            }
        }
    }
}
