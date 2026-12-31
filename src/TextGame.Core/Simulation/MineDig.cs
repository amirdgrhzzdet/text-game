namespace TextGame.Core;

/// <summary>Where one trip into the mine face stands right now.</summary>
public enum MineDigStage
{
    None,
    Digging,
    Left,       // walked out with the iron in hand
    Collapsed,  // the roof came down; part of the iron stayed under it
    Closed,     // honest refusal: wrong place, wrong hour, day's work done
}

/// <summary>What one cell of the rock face honestly shows. An
/// unopened cell never names its contents; it only carries the
/// readable signs — cracks from loose stone beside it, a glint
/// from an iron vein beside it, a hollow knock from empty rock
/// beside it — so the dig is a decision, not blind luck.</summary>
public sealed record MineCellView(
    int Index,
    bool Opened,
    string KindFa,        // opened only: "رگه آهن" / "سنگ خالی" / "سنگ سست"
    double IronYield,     // opened iron cells: what came out
    int CrackSigns,       // unopened: loose neighbours
    bool IronGlint,       // unopened: an iron vein touches this cell
    bool HollowKnock,     // unopened: mostly empty rock around it
    int GlintSigns = 0,   // unopened: iron neighbours, counted
    // Unopened: a neighbour with no cracks proves this cell is
    // not loose — the one deduction every player must be able
    // to make, so the face marks it «امن» instead of hiding it
    // in a sentence nobody can apply under pressure.
    bool ProvenSafe = false);

/// <summary>Whether the face can be worked here and now, and if
/// not, the honest reason in Persian.</summary>
public sealed record MineDigStatus(bool Available, string ReasonFa);

/// <summary>
/// What the interface may honestly show about a dig: the face, the
/// iron in hand, and the tunnel's stability in words. The exact
/// stability number is a developer figure; normal play reads the
/// timbers' creaking and the dust.
/// </summary>
public sealed record MineDigView(
    MineDigStage Stage,
    IReadOnlyList<MineCellView> Cells,
    int Columns,
    double IronInHand,
    double IronKept,
    int Stability,
    string StabilityLabelFa,
    string ToolLabelFa,
    string ResultLabelFa,
    string MessageFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- mine digging
    // Place mini-game 4 of the gameplay stages: the player works
    // their own face in the iron mine, cell by cell, like a
    // minesweeper of readable signs. Greed is the game: every dig
    // shakes the roof looser, deeper rows pay richer iron, and the
    // player may walk out with what they hold at any moment. Iron
    // is produced by the work itself and enters the same ledger
    // as the miners' daily output (_produced), then sits in the
    // player's own stock to sell to the smith or Nader. Nothing
    // is created from nowhere and no input can mint iron.

    private const int MineColumns = 5;
    private const int MineRows = 4;
    private const int MineCells = MineColumns * MineRows;

    private enum MineCellKind { Rock, Iron, Loose }

    private sealed class MineDigState
    {
        public MineCellKind[] Kinds = new MineCellKind[MineCells];
        public bool[] Opened = new bool[MineCells];
        public double[] Yields = new double[MineCells];
        public double IronInHand;
        public double IronKept;
        public int Stability = 100;
        public double ToolFactor = 1.0;   // roof-shake multiplier
        public string ToolLabelFa = "";
        public MineDigStage Stage = MineDigStage.Digging;
        public string ResultLabelFa = "";
        public string MessageFa = "";
    }

    private MineDigState? _mineDig;

    private bool MineDugToday(int currentDay) =>
        Player is not null
        && Player.ProgressOf("mine-dig-day") == currentDay;

    /// <summary>Can the face be worked here? The player must stand
    /// in the mine in working hours, a miner must still hold the
    /// pit, and the day's digging must not already be spent —
    /// leaving and returning never resets it.</summary>
    public MineDigStatus MineDigAvailability(
        int currentDay, string playerLocationId, DayPart part)
    {
        if (Player is null)
            return new MineDigStatus(false, "بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId != "mine")
            return new MineDigStatus(false,
                "دهانه معدن جنوب‌شرق روستاست؛ اول از جاده به معدن برو.");
        if (part is DayPart.Evening or DayPart.Night)
            return new MineDigStatus(false,
                "عصر و شب معدن تاریک و خالی است؛ معدنچی‌ها رفته‌اند و کندن در تاریکی کار عاقلانه‌ای نیست. صبح یا ظهر برگرد.");
        if (!Miners.Any())
            return new MineDigStatus(false,
                "معدنچی‌ای نمانده و دهانه معدن بی‌نگهبان است؛ کسی نمی‌گذارد تنها زیر زمین بروی.");
        if (Player.Health < 15)
            return new MineDigStatus(false,
                "آن‌قدر ضعیفی که کلنگ دستت نمی‌ماند؛ اول غذا بخور و استراحت کن.");
        if (MineDugToday(currentDay)
            && _mineDig is not { Stage: MineDigStage.Digging })
            return new MineDigStatus(false,
                "امروز سهم کندنت را کرده‌ای و بازوهایت خسته‌اند؛ فردا دوباره می‌شود زیر زمین رفت.");
        return new MineDigStatus(true, "");
    }

    /// <summary>How the player's tool treats the roof. A true edge
    /// from the smithy hammer cuts clean and shakes the timbers
    /// less; bare hands and a crooked piece shake them more, but
    /// digging stays possible either way.</summary>
    private (double Factor, string LabelFa) MineTool()
    {
        EquipmentItem? axe = Equipment.ById(Player!.AxeId);
        if (axe is null || Player.AxeDurability <= 0)
            return (1.30, "بدون ابزار درست‌وحسابی با سنگ و دست می‌کنی؛ کند و پرتکان است");
        double edge = EdgeQuality("axe-quality");
        double factor = Clamp(1.15 - 0.35 * (edge - 0.85) / 0.30, 0.80, 1.15);
        string label = edge >= 1.08
            ? $"{axe.NameFa} با لبه استادانه‌اش سنگ را تمیز می‌برد و سقف را کمتر می‌لرزاند"
            : edge < 0.95
                ? $"{axe.NameFa} لبه‌اش کج است و هر ضربه سقف را بیشتر می‌لرزاند"
                : $"{axe.NameFa} دستت است و سنگ را معمولی می‌برد";
        return (factor, label);
    }

    /// <summary>Opens a fresh face, or resumes the one already
    /// being worked. The day's digging is marked the moment work
    /// starts, so walking away and returning never resets it. The
    /// face is laid out from the world seed's own stream: iron
    /// veins richer in the deeper rows, loose stone scattered
    /// where the signs can warn about it.</summary>
    public MineDigView StartMineDig(
        int currentDay, string playerLocationId, DayPart part)
    {
        MineDigView Refused(string message) => new(
            MineDigStage.Closed, [], MineColumns, 0, 0, 0, "", "",
            "", message);

        if (Player is null) return Refused("بازیکنی در این شبیه‌سازی نیست.");
        if (_mineDig is { Stage: MineDigStage.Digging } running)
            return MineDigViewOf(running);
        MineDigStatus status =
            MineDigAvailability(currentDay, playerLocationId, part);
        if (!status.Available) return Refused(status.ReasonFa);

        var dig = new MineDigState();
        (dig.ToolFactor, dig.ToolLabelFa) = MineTool();

        // Lay the face: deeper rows carry richer, likelier veins,
        // and loose stone is common enough that the crack signs
        // matter. Counts stay bounded so a careful player can
        // always read a safe path.
        int ironLeft = 6, looseLeft = 4;
        var order = Enumerable.Range(0, MineCells)
            .OrderBy(_ => Uniform01()).ToList();
        foreach (int index in order)
        {
            int row = index / MineColumns;
            double ironChance = 0.16 + 0.10 * row;
            double roll = Uniform01();
            if (ironLeft > 0 && roll < ironChance)
            {
                dig.Kinds[index] = MineCellKind.Iron;
                dig.Yields[index] = Math.Round(
                    0.4 + 0.25 * row + Uniform01() * 0.3, 2);
                ironLeft--;
            }
            else if (looseLeft > 0 && roll > 0.82)
            {
                dig.Kinds[index] = MineCellKind.Loose;
                looseLeft--;
            }
            else
            {
                dig.Kinds[index] = MineCellKind.Rock;
            }
        }
        // Guarantee a face worth working and worth fearing, even
        // on an unlucky roll: at least three veins, at least two
        // loose cells, placed on still-plain rock.
        EnsureMineCells(dig, MineCellKind.Iron, 3);
        EnsureMineCells(dig, MineCellKind.Loose, 2);

        Player.GoalProgressMutable["mine-dig-day"] = currentDay;
        dig.MessageFa =
            "فانوس را به تیر چوبی آویختی. نشانه هر سنگ مال همسایه‌هایش است، نه خودش: «برق کنارش» یعنی رگه آهن به آن چسبیده و «ترک کنارش» یعنی سنگ سست کنارش است. سنگی که رویش «امن» نوشته، از روی نشانه‌ها معلوم است سست نیست؛ از همان‌ها شروع کن و دنبال برق بگرد. هر کندن سقف را سست‌تر می‌کند؛ هر وقت خواستی با آهن دستت برگرد.";
        _mineDig = dig;
        return MineDigViewOf(dig);
    }

    private void EnsureMineCells(
        MineDigState dig, MineCellKind kind, int atLeast)
    {
        int have = dig.Kinds.Count(k => k == kind);
        foreach (int index in Enumerable.Range(0, MineCells)
                     .OrderBy(_ => Uniform01()))
        {
            if (have >= atLeast) return;
            if (dig.Kinds[index] != MineCellKind.Rock) continue;
            dig.Kinds[index] = kind;
            if (kind == MineCellKind.Iron)
                dig.Yields[index] = Math.Round(
                    0.4 + 0.25 * (index / MineColumns)
                    + Uniform01() * 0.3, 2);
            have++;
        }
    }

    private IEnumerable<int> MineNeighbours(int index)
    {
        int row = index / MineColumns, col = index % MineColumns;
        for (int dr = -1; dr <= 1; dr++)
        for (int dc = -1; dc <= 1; dc++)
        {
            if (dr == 0 && dc == 0) continue;
            int r = row + dr, c = col + dc;
            if (r is >= 0 and < MineRows && c is >= 0 and < MineColumns)
                yield return r * MineColumns + c;
        }
    }

    /// <summary>One dig at the chosen cell. Rock and iron shake
    /// the roof a little; loose stone shakes it hard. When the
    /// stability runs out the roof comes down — never without
    /// the creaking warnings first, and never fatally: part of
    /// the iron stays under the rubble, the player crawls out
    /// hurt, and the day's work is over.</summary>
    public MineDigView MineDigCell(int index, int currentDay)
    {
        if (_mineDig is not { Stage: MineDigStage.Digging } dig)
            return MineDigViewOf(_mineDig, "کلنگی در دستت نیست.");
        if (index is < 0 or >= MineCells || dig.Opened[index])
        {
            dig.MessageFa = "این سنگ را قبلاً کنده‌ای؛ یکی دیگر را انتخاب کن.";
            return MineDigViewOf(dig);
        }

        // The first dig of the day never hits loose stone: a new
        // player must learn the signs from a fair first result,
        // not from a roof-shake they could not have read yet.
        // The loose stone swaps places with plain rock, so the
        // face keeps its counts and every sign stays true.
        if (!dig.Opened.Any(o => o)
            && dig.Kinds[index] == MineCellKind.Loose)
        {
            int swap = Enumerable.Range(0, MineCells)
                .FirstOrDefault(i => i != index
                    && dig.Kinds[i] == MineCellKind.Rock, -1);
            if (swap >= 0)
            {
                dig.Kinds[swap] = MineCellKind.Loose;
                dig.Kinds[index] = MineCellKind.Rock;
            }
        }

        int glintNeighbours = MineNeighbours(index)
            .Count(n => dig.Kinds[n] == MineCellKind.Iron);
        dig.Opened[index] = true;
        MineCellKind kind = dig.Kinds[index];
        int shake = kind switch
        {
            MineCellKind.Iron => 9,
            MineCellKind.Loose => 30,
            _ => 6,
        };
        dig.Stability -= (int)Math.Round(shake * dig.ToolFactor);

        string found = kind switch
        {
            MineCellKind.Iron =>
                $"برق آهن! {dig.Yields[index]:0.00} واحد آهن از رگه بیرون کشیدی.",
            MineCellKind.Loose =>
                "سنگ سست بود؛ خاک و خرده‌سنگ از سقف ریخت و تیرها ناله کردند.",
            _ => "سنگ خالی بود؛ فقط خاک و خستگی ماند.",
        };
        if (kind == MineCellKind.Iron)
            dig.IronInHand = Math.Round(
                dig.IronInHand + dig.Yields[index], 2);

        if (dig.Stability <= 0)
            return CollapseMine(dig, currentDay, found);

        // Teach the sign that just played out, in the moment it
        // matters: an empty glinting cell is the exact spot new
        // players call a lie, so say where the iron really is.
        string lesson = kind switch
        {
            MineCellKind.Rock when glintNeighbours > 0 =>
                " برقش دروغ نبود: رگه به سنگ کنارش چسبیده، نه به خودش؛ حالا سنگ‌های دورش را بکن.",
            MineCellKind.Loose =>
                " ترک روی سنگ‌های کنارش از همین خبر می‌داد؛ سنگ بی‌ترکِ کنار یک سنگ، آن سنگ را امن می‌کند.",
            _ => "",
        };
        // Same thresholds as the stability label, so the message
        // and the label never contradict each other.
        dig.MessageFa = found + lesson + (dig.Stability switch
        {
            <= 20 => " سقف دارد می‌نالد و غبار می‌ریزد؛ یک کندن دیگر شاید آخرین باشد. با آهن دستت برگرد یا خطر کن.",
            <= 45 => " تیرهای چوبی زیر بار خم شده‌اند؛ از اینجا به بعد هر کندن قمار است.",
            <= 70 => " تیرها صدا می‌دهند، ولی هنوز نگه داشته‌اند.",
            _ => " سقف هنوز محکم است.",
        });
        return MineDigViewOf(dig);
    }

    /// <summary>The roof comes down. Fair, not sudden death: half
    /// the iron in hand stays under the rubble, the player is
    /// hurt and done for the day, and the miners who dig them
    /// out remember the greed — or the luck.</summary>
    private MineDigView CollapseMine(
        MineDigState dig, int currentDay, string found)
    {
        dig.Stability = 0;
        dig.Stage = MineDigStage.Collapsed;
        double kept = Math.Round(dig.IronInHand / 2, 2);
        double buried = Math.Round(dig.IronInHand - kept, 2);
        dig.IronKept = kept;
        SettleMineIron(kept);
        Player!.Health = Clamp(Player.Health - 12, 5, 100);
        Player.Satisfaction = Clamp(Player.Satisfaction - 4, 0, 100);
        dig.ResultLabelFa = "ریزش معدن";
        dig.MessageFa =
            $"{found} بعد صدای شکستن تیر آمد و سقف پایین ریخت. معدنچی‌ها از زیر خاک و سنگ بیرونت کشیدند؛ {buried:0.00} واحد آهن زیر آوار ماند و {kept:0.00} واحد را با خودت آوردی. زخمی و خسته‌ای و کار امروزت تمام است.";
        foreach (Person miner in Miners)
            RelationshipSystem.Remember(miner, currentDay,
                "بازیکن در معدن طمع کرد و سقف رویش ریخت؛ از زیر آوار بیرونش کشیدیم.");
        return MineDigViewOf(dig);
    }

    /// <summary>Walk out while the roof still holds: every unit
    /// in hand is kept. Taking a rich haul from the miners' own
    /// pit is noticed — a modest take is fair work, a greedy one
    /// costs goodwill.</summary>
    public MineDigView LeaveMineDig(int currentDay)
    {
        if (_mineDig is not { Stage: MineDigStage.Digging } dig)
            return MineDigViewOf(_mineDig, "زیر زمین نیستی که برگردی.");
        dig.Stage = MineDigStage.Left;
        dig.IronKept = dig.IronInHand;
        SettleMineIron(dig.IronKept);
        Player!.Health = Clamp(Player.Health - 2, 0, 100);
        Player.Skill = Math.Min(60, Player.Skill + 0.2);
        dig.ResultLabelFa = dig.IronKept >= 2.5
            ? "بار سنگین آهن"
            : dig.IronKept > 0 ? "با آهن برگشتی" : "دست خالی برگشتی";
        dig.MessageFa = dig.IronKept > 0
            ? $"پیش از آنکه سقف تصمیمش را بگیرد، با {dig.IronKept:0.00} واحد آهن از دهانه معدن بیرون آمدی. آهن در دست توست؛ در آهنگری به آهنگر یا در بازار به نادر می‌توانی بفروشی‌اش."
            : "بی‌آنکه رگه‌ای پیدا کنی، پیش از ریزش برگشتی. دست خالی، ولی سالم.";
        if (dig.IronKept >= 2.5)
        {
            foreach (Person miner in Miners)
            {
                RelationshipSystem.Adjust(miner, Player, -3);
                miner.Satisfaction = Clamp(miner.Satisfaction - 2, 0, 100);
                RelationshipSystem.Remember(miner, currentDay,
                    "بازیکن از معدن ما بار سنگینی آهن برد؛ سهم ما کمتر شد.");
            }
            dig.MessageFa +=
                " معدنچی‌ها به بار سنگینت نگاه کردند؛ این رگه سهم آن‌ها هم بود و دلخور شدند.";
        }
        return MineDigViewOf(dig);
    }

    /// <summary>Iron the player carries out is real production,
    /// entered in the same ledger as the miners' daily output,
    /// and lands in the player's own stock.</summary>
    private void SettleMineIron(double iron)
    {
        if (iron <= 0) return;
        Player!.InventoryMutable[Good.Iron] += iron;
        _produced[Good.Iron] += iron;
    }

    /// <summary>Sells the player's carried iron to the smith at
    /// the smithy or to Nader at the market, at the going price,
    /// bounded by the buyer's real coin — the same shape as
    /// selling cut wood.</summary>
    public (bool Ok, string Message) PlayerSellIron(string buyerId)
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        double iron = Player.InventoryMutable[Good.Iron];
        if (iron < 0.1)
            return (false, "آهنی برای فروش نداری؛ اول در معدن بکن.");
        if (!_byId.TryGetValue(buyerId, out Person? buyer)
            || !IsActive(buyer))
            return (false, "خریدار امروز نیست که آهن را بخرد.");
        double price = ComputePrices()[Good.Iron];
        double amount = Math.Min(iron, buyer.Money / price);
        if (amount < 0.1)
            return (false,
                $"{buyer.Name} پول کافی برای خرید آهن ندارد.");
        amount = Math.Round(amount, 2);
        double paid = Pay(buyer, Player, amount * price);
        Player.InventoryMutable[Good.Iron] -= amount;
        buyer.InventoryMutable[Good.Iron] += amount;
        return (true,
            $"{amount:0.00} واحد آهن را به {buyer.Name} فروختی و {paid:0.00} سکه گرفتی. حالا {Player.Money:0.00} سکه داری.");
    }

    public MineDigView? CurrentMineDig =>
        _mineDig is null ? null : MineDigViewOf(_mineDig);

    private MineDigView MineDigViewOf(
        MineDigState? dig, string fallback = "")
    {
        if (dig is null)
            return new MineDigView(
                MineDigStage.None, [], MineColumns, 0, 0, 0, "", "",
                "", fallback);
        // Crack counts first: a cell is proven safe when one of
        // its still-closed neighbours shows no cracks at all,
        // because that neighbour's signs cover this cell too.
        int[] crackCounts = new int[MineCells];
        for (int i = 0; i < MineCells; i++)
            crackCounts[i] = MineNeighbours(i)
                .Count(n => dig.Kinds[n] == MineCellKind.Loose);
        var cells = new List<MineCellView>(MineCells);
        for (int i = 0; i < MineCells; i++)
        {
            if (dig.Opened[i])
            {
                cells.Add(new MineCellView(
                    i, true,
                    dig.Kinds[i] switch
                    {
                        MineCellKind.Iron => "رگه آهن",
                        MineCellKind.Loose => "سنگ سست",
                        _ => "سنگ خالی",
                    },
                    dig.Kinds[i] == MineCellKind.Iron
                        ? dig.Yields[i] : 0,
                    0, false, false));
            }
            else
            {
                int cracks = crackCounts[i], empties = 0, glints = 0;
                foreach (int n in MineNeighbours(i))
                {
                    switch (dig.Kinds[n])
                    {
                        case MineCellKind.Iron: glints++; break;
                        case MineCellKind.Rock: empties++; break;
                    }
                }
                bool provenSafe = MineNeighbours(i).Any(n =>
                    !dig.Opened[n] && crackCounts[n] == 0);
                cells.Add(new MineCellView(
                    i, false, "", 0, cracks, glints > 0,
                    empties >= 4, glints, provenSafe));
            }
        }
        string stability = dig.Stage == MineDigStage.Collapsed
            ? "سقف ریخت"
            : dig.Stability switch
            {
                > 70 => "سقف محکم است",
                > 45 => "تیرها صدا می‌دهند",
                > 20 => "سقف خم شده و غبار می‌ریزد",
                _ => "سقف دارد می‌نالد؛ ریزش نزدیک است",
            };
        return new MineDigView(
            dig.Stage, cells, MineColumns, dig.IronInHand,
            dig.IronKept, dig.Stability, stability, dig.ToolLabelFa,
            dig.ResultLabelFa, dig.MessageFa);
    }
}
