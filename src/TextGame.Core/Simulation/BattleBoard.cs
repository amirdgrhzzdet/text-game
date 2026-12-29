namespace TextGame.Core;

/// <summary>One order the player may give one unit this round, with
/// the terrain and counter hint read before committing. The enemy's
/// orders are never in here: they are chosen in secret and only
/// revealed by the simultaneous execution.</summary>
public sealed record BattleOrderOption(
    string Id, string LabelFa, string HintFa);

/// <summary>One unit on the tactical board: whole people, qualitative
/// morale for normal play (the exact number rides along only so the
/// developer view can show it), a cell on the field, and where it
/// stood before the last round so the interface can animate the
/// simultaneous move.</summary>
public sealed record BattleUnitView(
    string Id, string Side, string Kind, string KindFa,
    int Troops, int Wounded, double Morale, string MoraleLabelFa,
    int Column, int Lane, int PrevColumn, int PrevLane,
    string State, string StateFa, string LastOrder,
    bool WasHit, IReadOnlyList<BattleOrderOption> Orders);

/// <summary>What the interface may show of the battle: the field and
/// its terrain, both armies as units, the player's own supply, the
/// commanders, and after a round the narration with whole-people
/// casualties and the reason each thing happened.</summary>
public sealed record BattleBoardView(
    bool Active, string EnemyId, string EnemyName,
    string TerrainId, string TerrainFa, int Round,
    IReadOnlyList<BattleUnitView> Units,
    string CommanderFa, string EnemyCommanderFa,
    string SupplyFa, string MessageFa,
    IReadOnlyList<string> EventsFa, bool Finished, string ResultFa);

public sealed partial class Simulation
{
    // ------------------------------------------------ tactical board
    // The proper war mini-game: the same WEGO battle as WarChains,
    // but each army stands on the field as infantry, archers and
    // cavalry units the player orders one by one. No parallel war:
    // soldiers come from the real armies, a long battle eats real
    // bread and wheat from the leaders' stores, casualties are whole
    // people applied by the same EndBattle accounting, and the old
    // one-order BattleRound is just every unit given that order.
    // Board state rides in the player's goal-progress keys, so the
    // save format does not change and old saves load untouched; a
    // battle saved before this stage rebuilds its units from the
    // saved army totals on first view.

    private static readonly string[] BoardKinds =
        ["infantry", "archers", "cavalry"];

    public static string UnitKindFa(string kind) => kind switch
    {
        "infantry" => "پیاده",
        "archers" => "کماندار",
        "cavalry" => "سواره",
        _ => kind,
    };

    public static string BoardOrderFa(string order) => order switch
    {
        "advance" => "پیشروی و حمله",
        "shield" => "دیوار سپر",
        "volley" => "باران تیر",
        "flank" => "حمله از پهلو",
        "rally" => "جمع کردن روحیه",
        "retreat" => "عقب‌نشینی منظم",
        "flee" => "فرار",
        _ => order,
    };

    private sealed class BoardUnit
    {
        public required string Side;   // "mine" | "enemy"
        public required string Kind;
        public int Troops;
        public int Wounded;
        public double Morale;
        public int Column;             // 0..4, mine marches right
        public int Lane;               // 0..2
        public int PrevColumn;
        public int PrevLane;
        public double Pressure;
        public string State = "active"; // active|retreated|routed|gone
        public string LastOrder = "";
        public bool WasHit;
        public string Id => $"{Side}-{Kind}";
        public bool OnField => State == "active" && Troops > 0;
    }

    private string BoardKey(BoardUnit u, string field) =>
        $"bb-{u.Side}-{u.Kind}-{field}";

    private void SaveBoardUnit(BoardUnit u)
    {
        Player!.GoalProgressMutable[BoardKey(u, "troops")] = u.Troops;
        Player.GoalProgressMutable[BoardKey(u, "wounded")] = u.Wounded;
        Player.GoalProgressMutable[BoardKey(u, "morale")] = u.Morale;
        Player.GoalProgressMutable[BoardKey(u, "col")] = u.Column;
        Player.GoalProgressMutable[BoardKey(u, "lane")] = u.Lane;
        Player.GoalProgressMutable[BoardKey(u, "pcol")] = u.PrevColumn;
        Player.GoalProgressMutable[BoardKey(u, "plane")] = u.PrevLane;
        Player.GoalProgressMutable[BoardKey(u, "pressure")] = u.Pressure;
        Player.GoalProgressMutable[BoardKey(u, "state")] = u.State switch
        {
            "retreated" => 1, "routed" => 2, "gone" => 3, _ => 0,
        };
    }

    private List<BoardUnit> LoadBoard()
    {
        var units = new List<BoardUnit>();
        foreach (string side in new[] { "mine", "enemy" })
        foreach (string kind in BoardKinds)
        {
            var u = new BoardUnit { Side = side, Kind = kind };
            double Get(string f) => Player!.ProgressOf(BoardKey(u, f));
            u.Troops = Math.Max(0, (int)Math.Round(Get("troops")));
            u.Wounded = Math.Max(0, (int)Math.Round(Get("wounded")));
            u.Morale = Get("morale");
            u.Column = Math.Clamp((int)Math.Round(Get("col")), 0, 4);
            u.Lane = Math.Clamp((int)Math.Round(Get("lane")), 0, 2);
            u.PrevColumn = Math.Clamp((int)Math.Round(Get("pcol")), 0, 4);
            u.PrevLane = Math.Clamp((int)Math.Round(Get("plane")), 0, 2);
            u.Pressure = Math.Max(0, Get("pressure"));
            u.State = (int)Math.Round(Get("state")) switch
            {
                1 => "retreated", 2 => "routed", 3 => "gone",
                _ => u.Troops > 0 ? "active" : "gone",
            };
            units.Add(u);
        }
        return units;
    }

    /// <summary>Splits a whole army into whole units by its real mix;
    /// largest remainder, so the units sum to the army exactly and
    /// nobody is invented or lost in the split.</summary>
    private static int[] SplitUnits(int troops, (double Inf, double Arc, double Cav) mix)
    {
        double[] shares = [mix.Inf, mix.Arc, mix.Cav];
        var counts = shares.Select(s => (int)Math.Floor(s * troops)).ToArray();
        int left = troops - counts.Sum();
        foreach (int i in Enumerable.Range(0, 3)
                     .OrderByDescending(i => shares[i] * troops - counts[i]))
        {
            if (left <= 0) break;
            counts[i]++;
            left--;
        }
        return counts;
    }

    private void InitBattleBoard(Person enemy)
    {
        _battleTerrain = Player!.LocationId;
        Player.GoalProgressMutable["battle-terrain"] =
            Math.Max(0, Locations.All.ToList()
                .FindIndex(l => l.Id == _battleTerrain));
        (string Side, Person Leader, int Troops, double Morale)[] sides =
        [
            ("mine", Player, TroopsOf(Player), MoraleOf(Player)),
            ("enemy", enemy, TroopsOf(enemy), MoraleOf(enemy)),
        ];
        foreach ((string side, Person leader, int troops, double morale) in sides)
        {
            int[] counts = SplitUnits(troops, UnitMixOf(leader));
            for (int i = 0; i < BoardKinds.Length; i++)
            {
                string kind = BoardKinds[i];
                bool mine = side == "mine";
                var u = new BoardUnit
                {
                    Side = side,
                    Kind = kind,
                    Troops = counts[i],
                    Morale = morale,
                    Column = kind == "archers" ? (mine ? 0 : 4) : (mine ? 1 : 3),
                    Lane = kind switch
                    {
                        "infantry" => 1,
                        "archers" => 1,
                        _ => mine ? 0 : 2,
                    },
                    State = counts[i] > 0 ? "active" : "gone",
                };
                u.PrevColumn = u.Column;
                u.PrevLane = u.Lane;
                SaveBoardUnit(u);
            }
        }
        Player.GoalProgressMutable["bb-ready"] = 1;
    }

    /// <summary>A battle saved before the board existed: rebuild the
    /// units from the saved army totals so it can be finished on the
    /// board instead of breaking.</summary>
    private void EnsureBoard(Person enemy)
    {
        int terrainIndex = (int)Math.Round(
            Player!.ProgressOf("battle-terrain"));
        if (terrainIndex >= 0 && terrainIndex < Locations.All.Count)
            _battleTerrain = Locations.All[terrainIndex].Id;
        if (Player.ProgressOf("bb-ready") >= 1) return;
        int myTroops = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-my-troops")));
        int enemyTroops = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-enemy-troops")));
        (string Side, Person Leader, int Troops, double Morale)[] sides =
        [
            ("mine", Player, myTroops,
                Player.ProgressOf("battle-my-morale")),
            ("enemy", enemy, enemyTroops,
                Player.ProgressOf("battle-enemy-morale")),
        ];
        foreach ((string side, Person leader, int troops, double morale) in sides)
        {
            int[] counts = SplitUnits(troops, UnitMixOf(leader));
            for (int i = 0; i < BoardKinds.Length; i++)
            {
                string kind = BoardKinds[i];
                bool mine = side == "mine";
                var u = new BoardUnit
                {
                    Side = side, Kind = kind, Troops = counts[i],
                    Morale = morale > 0 ? morale : 60,
                    Column = kind == "archers" ? (mine ? 0 : 4) : (mine ? 1 : 3),
                    Lane = kind switch
                    {
                        "infantry" => 1, "archers" => 1,
                        _ => mine ? 0 : 2,
                    },
                    State = counts[i] > 0 ? "active" : "gone",
                };
                u.PrevColumn = u.Column;
                u.PrevLane = u.Lane;
                SaveBoardUnit(u);
            }
        }
        Player.GoalProgressMutable["bb-ready"] = 1;
    }

    private string TerrainHintFa(string order) => (_battleTerrain, order) switch
    {
        ("forest", "flank") => "جنگل دور زدن را پنهان می‌کند؛ ضربه پهلو سنگین‌تر است.",
        ("forest", "advance") => "درخت‌ها حمله مستقیم را کند می‌کنند.",
        ("square", "advance") => "میدان باز است؛ حمله مستقیم تندتر می‌رسد.",
        ("farm", "shield") => "جوی و پرچین مزرعه دیوار سپر را محکم‌تر می‌کند.",
        ("mine", "shield") => "سنگ‌های معدن پناه دیوار سپرند.",
        ("market", "volley") => "از بام‌های بازار تیر بهتر می‌بارد.",
        ("forest-road", "flank") => "پیچ جاده برای کمین از پهلو خوب است.",
        _ => "",
    };

    private List<BattleOrderOption> BoardOrdersFor(BoardUnit u)
    {
        string[] orders = u.Kind switch
        {
            "archers" => ["volley", "advance", "rally", "retreat", "flee"],
            "cavalry" => ["flank", "advance", "rally", "retreat", "flee"],
            _ => ["advance", "shield", "rally", "retreat", "flee"],
        };
        return orders.Select(order =>
        {
            string hint = order switch
            {
                "advance" => u.Kind == "cavalry"
                    ? "دو خانه می‌تازد؛ کماندار بی‌پناه را له می‌کند، دیوار سپر پیاده جلویش را می‌گیرد."
                    : u.Kind == "archers"
                        ? "جلو می‌رود تا برد تیرش برسد؛ نزدیک شمشیر آسیب‌پذیر است."
                        : "یک خانه جلو و درگیر می‌شود؛ باران تیر را می‌شکند، به دیوار سپر سخت می‌خورد.",
                "shield" => "سر جایش می‌ایستد؛ حمله و سواره را کند می‌کند و تیر کمتر می‌خورد، ولی از پهلو دور زده می‌شود.",
                "volley" => "از دور تیر می‌بارد؛ پیاده در حرکت و واحد در حال دور زدن را می‌زند، دیوار سپر تیر را می‌گیرد.",
                "flank" => "از پهلو می‌تازد و کماندار و دیوار سپر را دور می‌زند؛ باران تیر در راه می‌زندش.",
                "rally" => "نمی‌جنگد؛ فرمانده روحیه‌اش را جمع می‌کند تا نشکند و نگریزد.",
                "retreat" => "منظم عقب می‌نشیند و از لبه میدان سالم بیرون می‌رود؛ اگر همه عقب بنشینند نبرد تمام می‌شود و میدان مال دشمن است.",
                "flee" => "پراکنده می‌گریزد؛ بخشی از نفراتش گم می‌شوند ولی بقیه از مرگ نجات پیدا می‌کنند.",
                _ => "",
            };
            string terrain = TerrainHintFa(order);
            if (terrain.Length > 0) hint += " " + terrain;
            return new BattleOrderOption(order, BoardOrderFa(order), hint);
        }).ToList();
    }

    private BattleBoardView BoardView(
        Person enemy, List<BoardUnit> units, string message,
        IReadOnlyList<string> events, bool finished, string resultFa)
    {
        double food = Player!.Inventory[Good.Bread]
                      + Player.Inventory[Good.Wheat];
        int round = Math.Max(1,
            (int)Math.Round(Player.ProgressOf("battle-round")));
        string supply = round <= 2
            ? $"آذوقه همراه لشکر برای دو دور اول بس است؛ بعد از آن هر دور از نان و گندم تو می‌خورد (حالا {food:0} واحد داری)."
            : food > 0
                ? $"لشکر هر دور از نان و گندمت می‌خورد؛ {food:0} واحد مانده است."
                : "نان و گندمت تمام شده؛ لشکر گرسنه می‌جنگد و روحیه‌اش می‌شکند.";
        return new BattleBoardView(
            Active: !finished,
            EnemyId: enemy.Id, EnemyName: enemy.Name,
            TerrainId: _battleTerrain,
            TerrainFa: Locations.ById(_battleTerrain).Name,
            Round: round,
            Units: units
                .Where(u => u.State != "gone" || u.Wounded > 0)
                .Select(u => new BattleUnitView(
                    u.Id, u.Side, u.Kind, UnitKindFa(u.Kind),
                    u.Troops, u.Wounded, u.Morale,
                    MoraleLabelFa(u.Morale),
                    u.Column, u.Lane, u.PrevColumn, u.PrevLane,
                    u.State,
                    u.State switch
                    {
                        "retreated" => "عقب نشست و سالم بیرون رفت",
                        "routed" => "شکست و گریخت",
                        "gone" => "از میدان رفت",
                        _ => u.Wounded > 0
                            ? $"سالم و {u.Wounded} زخمی"
                            : "سالم",
                    },
                    u.LastOrder, u.WasHit,
                    u.Side == "mine" && u.OnField && !finished
                        ? BoardOrdersFor(u)
                        : []))
                .ToList(),
            CommanderFa: AppointedCommander?.Name ?? "خودت",
            EnemyCommanderFa: enemy.Name,
            SupplyFa: supply,
            MessageFa: message,
            EventsFa: events,
            Finished: finished,
            ResultFa: resultFa);
    }

    /// <summary>The board as it stands, or an honest empty view when
    /// no battle is running — never a fake field.</summary>
    public BattleBoardView BattleBoard()
    {
        if (Player is null || !InBattle)
            return new BattleBoardView(false, "", "", "", "", 0, [],
                "", "", "", "نبردی در جریان نیست؛ میدان خالی است.",
                [], false, "");
        Person enemy = _byId[BattleEnemyId()];
        EnsureBoard(enemy);
        return BoardView(enemy, LoadBoard(),
            $"دور {(int)Math.Round(Player.ProgressOf("battle-round"))}: برای هر واحدت دستور بده؛ تا «اجرا» را نزنی می‌توانی عوضشان کنی. دستور دشمن را نمی‌بینی؛ هر دو هم‌زمان اجرا می‌شوند.",
            [], false, "");
    }

    private static string DefaultBoardOrder(BoardUnit u) => u.Kind switch
    {
        "archers" => "volley",
        "cavalry" => "flank",
        _ => "shield",
    };

    private static bool BoardOrderAllowed(BoardUnit u, string order) =>
        order switch
        {
            "advance" or "rally" or "retreat" or "flee" => true,
            "shield" => u.Kind == "infantry",
            "volley" => u.Kind == "archers",
            "flank" => u.Kind == "cavalry",
            _ => false,
        };

    /// <summary>The enemy commander orders each of his units from the
    /// field, his morale and his character: Michael and Arman charge
    /// and rarely step back, Farhad holds the shield wall, Nader
    /// shoots from behind and leaves early when it turns.</summary>
    private string EnemyBoardOrder(
        Person enemy, BoardUnit u, List<BoardUnit> units)
    {
        double myMorale = u.Morale;
        int mine = units.Where(x => x.Side == "enemy" && x.OnField)
            .Sum(x => x.Troops);
        int theirs = units.Where(x => x.Side == "mine" && x.OnField)
            .Sum(x => x.Troops);
        bool losing = mine < theirs * 0.7;
        if (myMorale < 22)
        {
            double stubborn = enemy.Id switch
            {
                "michael" => 0.25, "arman" => 0.35,
                "farhad" => 0.1, _ => 0.0,
            };
            if (Uniform01() > stubborn)
                return enemy.Id == "nader" ? "flee" : "retreat";
            return "rally";
        }
        if (myMorale < 40 && Uniform01() < 0.45) return "rally";
        if (losing && enemy.Id == "nader" && Uniform01() < 0.5)
            return "retreat";
        return u.Kind switch
        {
            "archers" => "volley",
            "cavalry" => enemy.Id == "farhad" && Uniform01() < 0.4
                ? "advance" : "flank",
            _ => enemy.Id switch
            {
                "farhad" => Uniform01() < 0.65 ? "shield" : "advance",
                "nader" => Uniform01() < 0.55 ? "shield" : "advance",
                _ => Uniform01() < 0.8 ? "advance" : "shield",
            },
        };
    }

    private static int BoardDistance(BoardUnit a, BoardUnit b) =>
        Math.Abs(a.Column - b.Column) + Math.Abs(a.Lane - b.Lane);

    /// <summary>Kind counter and order matchup in one factor:
    /// cavalry rides down archers, arrows punish moving infantry,
    /// a shield wall blunts cavalry and arrows but is turned from
    /// the flank, a charge breaks a volley.</summary>
    private static double BoardCounter(
        BoardUnit attacker, string attackOrder,
        BoardUnit target, string targetOrder)
    {
        double factor = 1.0;
        if (attacker.Kind == "cavalry" && target.Kind == "archers")
            factor *= 1.5;
        if (attacker.Kind == "archers" && target.Kind == "infantry")
            factor *= targetOrder == "shield" ? 0.45 : 1.3;
        if (attacker.Kind == "cavalry" && targetOrder == "shield")
            factor *= attackOrder == "flank" ? 1.35 : 0.5;
        if (attackOrder == "flank" && targetOrder == "shield")
            factor *= 1.3;
        if (attackOrder == "advance" && targetOrder == "volley")
            factor *= 1.3;
        if (attackOrder == "volley" && targetOrder is "flank" or "advance")
            factor *= 1.25;
        if (targetOrder is "retreat" or "flee")
            factor *= attackOrder == "flank" ? 1.3 : 0.8;
        if (targetOrder == "rally") factor *= 1.15;
        return factor;
    }

    private string BoardTerrainOrder(string order) => order switch
    {
        "advance" => "charge",
        "shield" => "shield-wall",
        _ => order,
    };

    /// <summary>One simultaneous round on the board. Orders arrive
    /// per player unit; anything unknown or impossible is clamped to
    /// holding ground, so tampered input creates no soldiers, no
    /// bread and no impossible move.</summary>
    public BattleBoardView ExecuteBattleBoard(
        IReadOnlyDictionary<string, string> orders, int day)
    {
        if (Player is null || !InBattle)
            return BattleBoard();
        Person enemy = _byId[BattleEnemyId()];
        EnsureBoard(enemy);
        List<BoardUnit> units = LoadBoard();
        int round = Math.Max(1,
            (int)Math.Round(Player.ProgressOf("battle-round")));
        var events = new List<string>();

        var orderOf = new Dictionary<string, string>();
        foreach (BoardUnit u in units.Where(u => u.OnField))
        {
            if (u.Side == "mine")
            {
                string wanted = orders.TryGetValue(u.Id, out string? o)
                    ? o : DefaultBoardOrder(u);
                orderOf[u.Id] = BoardOrderAllowed(u, wanted)
                    ? wanted : DefaultBoardOrder(u);
            }
            else
            {
                orderOf[u.Id] = EnemyBoardOrder(enemy, u, units);
            }
            u.PrevColumn = u.Column;
            u.PrevLane = u.Lane;
            u.LastOrder = orderOf[u.Id];
            u.WasHit = false;
        }

        // Whole-army withdrawal: every player unit stepping back ends
        // the battle this round, under pursuit — the real retreat.
        List<BoardUnit> myActive =
            units.Where(u => u.Side == "mine" && u.OnField).ToList();
        if (myActive.Count > 0 && myActive.All(u =>
                orderOf[u.Id] is "retreat" or "flee"))
        {
            bool fled = myActive.Any(u => orderOf[u.Id] == "flee");
            int pursuers = units.Where(u => u.Side == "enemy" && u.OnField)
                .Sum(u => u.Troops);
            double expected = pursuers * 0.10
                * (0.55 + CommanderSkillOf(enemy) / 90.0)
                * (fled ? 1.3 : 0.7);
            var mine = new Casualties(0, 0, 0);
            foreach (BoardUnit u in myActive)
            {
                double share = myActive.Sum(x => x.Troops) > 0
                    ? expected * u.Troops / myActive.Sum(x => x.Troops)
                    : 0;
                double pressure = u.Pressure;
                Casualties hit = ResolveCasualties(
                    share, u.Troops, ref pressure, rout: true);
                u.Pressure = pressure;
                u.Troops -= hit.Total;
                u.Wounded += hit.Wounded;
                u.State = "retreated";
                u.Column = 0;
                mine = new Casualties(mine.Killed + hit.Killed,
                    mine.Wounded + hit.Wounded, mine.Fled + hit.Fled);
            }
            foreach (BoardUnit u in units) SaveBoardUnit(u);
            SyncBoardTotals(units, mine, new Casualties(0, 0, 0));
            string retreatNarration =
                $"دور {round}: فرمان عقب‌نشینی همه لشکر را دادی" +
                (fled ? " و صف‌ها پراکنده گریختند" : " و صف‌ها منظم عقب نشستند") +
                $". در راه برگشت از نیروی تو {mine.Fa}؛ بقیه زنده ماندند، ولی میدان مال {enemy.Name} شد. شکست، پایان راه نیست؛ لشکرت هنوز هست.";
            (bool _, string message) = EndBattle(
                day, enemy, won: false, retreated: true, retreatNarration);
            return BoardView(enemy, units, message,
                [retreatNarration], finished: true,
                resultFa: "عقب‌نشینی؛ میدان مال دشمن شد");
        }

        // Simultaneous movement.
        foreach (BoardUnit u in units.Where(u => u.OnField))
        {
            int dir = u.Side == "mine" ? 1 : -1;
            switch (orderOf[u.Id])
            {
                case "advance":
                    u.Column = Math.Clamp(
                        u.Column + dir * (u.Kind == "cavalry" ? 2 : 1), 0, 4);
                    break;
                case "flank":
                {
                    BoardUnit? prey = units
                        .Where(x => x.Side != u.Side && x.OnField)
                        .OrderByDescending(x => x.Kind == "archers")
                        .ThenBy(x => BoardDistance(u, x))
                        .FirstOrDefault();
                    u.Column = Math.Clamp(u.Column + dir * 2, 0, 4);
                    if (prey is not null)
                        u.Lane = Math.Clamp(u.Lane
                            + Math.Sign(prey.Lane - u.Lane), 0, 2);
                    break;
                }
                case "retreat":
                    u.Column = Math.Clamp(
                        u.Column - dir * (u.Kind == "cavalry" ? 2 : 1), 0, 4);
                    if ((u.Side == "mine" && u.Column <= 0)
                        || (u.Side == "enemy" && u.Column >= 4))
                    {
                        u.State = "retreated";
                        events.Add(
                            $"{UnitKindFa(u.Kind)} {(u.Side == "mine" ? "تو" : enemy.Name)} منظم از میدان بیرون رفت و سالم ماند.");
                    }
                    break;
                case "flee":
                {
                    int scattered = Math.Min(u.Troops,
                        (int)Math.Ceiling(u.Troops * (0.25 + Uniform01() * 0.2)));
                    u.Troops -= scattered;
                    Player.GoalProgressMutable[
                        u.Side == "mine" ? "battle-my-fled" : "battle-enemy-fled"] =
                        Player.ProgressOf(
                            u.Side == "mine" ? "battle-my-fled" : "battle-enemy-fled")
                        + scattered;
                    u.Morale = Math.Max(0, u.Morale - 18);
                    u.Column = Math.Clamp(u.Column - dir * 2, 0, 4);
                    events.Add(
                        $"{UnitKindFa(u.Kind)} {(u.Side == "mine" ? "تو" : enemy.Name)} پراکنده گریخت؛ {scattered} نفرش در راه گم شدند.");
                    if (u.Troops <= 0
                        || (u.Side == "mine" && u.Column <= 0)
                        || (u.Side == "enemy" && u.Column >= 4))
                        u.State = u.Troops > 0 ? "retreated" : "routed";
                    break;
                }
            }
        }

        // Simultaneous combat from the positions just taken, on the
        // troops that stood there at the round's start of fighting.
        var expectedDamage = units.ToDictionary(u => u.Id, _ => 0.0);
        var flanked = new HashSet<string>();
        foreach (BoardUnit attacker in units.Where(u => u.OnField))
        {
            string order = orderOf[attacker.Id];
            if (order is "rally" or "retreat" or "flee") continue;
            List<BoardUnit> foes = units
                .Where(x => x.Side != attacker.Side && x.OnField)
                .ToList();
            if (foes.Count == 0) continue;
            BoardUnit? target = order switch
            {
                "volley" => foes
                    .Where(x => BoardDistance(attacker, x) <= 3)
                    .OrderBy(x => orderOf[x.Id] == "shield" ? 1 : 0)
                    .ThenBy(x => BoardDistance(attacker, x))
                    .FirstOrDefault(),
                "flank" => foes
                    .Where(x => BoardDistance(attacker, x) <= 2)
                    .OrderByDescending(x => x.Kind == "archers")
                    .ThenBy(x => BoardDistance(attacker, x))
                    .FirstOrDefault(),
                _ => foes
                    .Where(x => BoardDistance(attacker, x) <= 1)
                    .OrderBy(x => BoardDistance(attacker, x))
                    .FirstOrDefault(),
            };
            if (target is null) continue;
            Person leader = attacker.Side == "mine" ? Player : enemy;
            double kindPower = attacker.Kind switch
            {
                "cavalry" => 0.30, "archers" => 0.20, _ => 0.22,
            };
            if (order == "shield") kindPower *= 0.45;
            double damage = attacker.Troops * kindPower
                * (0.55 + CommanderSkillOf(leader) / 90.0)
                * (0.5 + attacker.Morale / 110.0)
                * TerrainBonus(BoardTerrainOrder(order))
                * BoardCounter(attacker, order, target, orderOf[target.Id])
                * (0.75 + Uniform01() * 0.5);
            expectedDamage[target.Id] += Math.Max(0, damage);
            if (order == "flank") flanked.Add(target.Id);
        }

        var myCasualties = new Casualties(0, 0, 0);
        var enemyCasualties = new Casualties(0, 0, 0);
        foreach (BoardUnit u in units.Where(u => u.OnField))
        {
            double pressure = u.Pressure;
            Casualties hit = ResolveCasualties(
                expectedDamage[u.Id], u.Troops, ref pressure);
            u.Pressure = pressure;
            if (hit.Total > 0)
            {
                u.WasHit = true;
                u.Troops -= hit.Total;
                u.Wounded += hit.Wounded;
                events.Add(
                    $"از {UnitKindFa(u.Kind)} {(u.Side == "mine" ? "تو" : enemy.Name)} {hit.Fa}" +
                    (flanked.Contains(u.Id) ? "؛ ضربه از پهلو صفش را به هم ریخت." : "."));
                if (u.Side == "mine")
                    myCasualties = new Casualties(
                        myCasualties.Killed + hit.Killed,
                        myCasualties.Wounded + hit.Wounded,
                        myCasualties.Fled + hit.Fled);
                else
                    enemyCasualties = new Casualties(
                        enemyCasualties.Killed + hit.Killed,
                        enemyCasualties.Wounded + hit.Wounded,
                        enemyCasualties.Fled + hit.Fled);
            }
            double moraleChange = -hit.Total * 3.0
                - (flanked.Contains(u.Id) ? 6 : 0);
            if (orderOf[u.Id] == "rally")
            {
                Person leader = u.Side == "mine" ? Player : enemy;
                moraleChange += 10 + CommanderSkillOf(leader) / 8.0;
                events.Add(
                    $"فرمانده {(u.Side == "mine" ? "تو" : enemy.Name)} {UnitKindFa(u.Kind)} را جمع کرد؛ روحیه‌اش برگشت.");
            }
            u.Morale = Math.Clamp(u.Morale + moraleChange, 0, 100);
        }

        // Supply: the first two rounds ride on carried rations; a
        // long battle eats the leaders' real bread and wheat, and
        // hunger breaks morale on whichever side runs out.
        if (round >= 3)
        {
            foreach ((string side, Person leader) in new[]
                     { ("mine", Player), ("enemy", enemy) })
            {
                int able = units.Where(u => u.Side == side && u.OnField)
                    .Sum(u => u.Troops);
                if (able <= 0) continue;
                double need = able * 0.12;
                double eaten = Math.Min(need,
                    leader.Inventory[Good.Bread]
                    + leader.Inventory[Good.Wheat]);
                double fromBread = Math.Min(eaten,
                    leader.Inventory[Good.Bread]);
                leader.InventoryMutable[Good.Bread] -= fromBread;
                leader.InventoryMutable[Good.Wheat] -= eaten - fromBread;
                _consumed[Good.Bread] += fromBread;
                _consumed[Good.Wheat] += eaten - fromBread;
                if (eaten < need * 0.5)
                {
                    foreach (BoardUnit u in units
                                 .Where(u => u.Side == side && u.OnField))
                        u.Morale = Math.Clamp(u.Morale - 8, 0, 100);
                    events.Add(side == "mine"
                        ? "نان لشکرت نرسید؛ گرسنگی روحیه صف‌ها را شکست."
                        : $"نان لشکر {enemy.Name} نرسید؛ صف‌هایش سست شدند.");
                }
            }
        }

        // Broken morale routs: the rest scatter as whole people.
        // A unit whose men all fell this same round still broke;
        // it is routed, not merely gone.
        foreach (BoardUnit u in units
                     .Where(u => u.State == "active").ToList())
        {
            if (u.Morale > 8) continue;
            // A rout is mostly flight: most of the remaining men
            // scatter, a few fall wounded, almost none stand to die.
            int remaining = u.Troops;
            int routFled = remaining == 0 ? 0
                : Math.Max(1, (int)Math.Ceiling(remaining * 0.6));
            int routKilled = remaining >= 5 ? 1 : 0;
            var rout = new Casualties(routKilled,
                remaining - routFled - routKilled, routFled);
            u.Pressure = 0;
            u.Troops = 0;
            u.Wounded += rout.Wounded;
            u.State = "routed";
            events.Add(
                $"روحیه {UnitKindFa(u.Kind)} {(u.Side == "mine" ? "تو" : enemy.Name)} شکست و پراکنده گریخت؛ {rout.Fa}.");
            if (u.Side == "mine")
                myCasualties = new Casualties(
                    myCasualties.Killed + rout.Killed,
                    myCasualties.Wounded + rout.Wounded,
                    myCasualties.Fled + rout.Fled);
            else
                enemyCasualties = new Casualties(
                    enemyCasualties.Killed + rout.Killed,
                    enemyCasualties.Wounded + rout.Wounded,
                    enemyCasualties.Fled + rout.Fled);
        }
        foreach (BoardUnit u in units.Where(u => u.OnField && u.Troops <= 0))
            u.State = "gone";

        foreach (BoardUnit u in units) SaveBoardUnit(u);
        SyncBoardTotals(units, myCasualties, enemyCasualties);
        Player.GoalProgressMutable["battle-round"] = round + 1;
        Player.Health = Clamp(
            Player.Health - myCasualties.Total * 1.2, 0, 100);

        int myAble = units.Where(u => u.Side == "mine" && u.OnField)
            .Sum(u => u.Troops);
        int enemyAble = units.Where(u => u.Side == "enemy" && u.OnField)
            .Sum(u => u.Troops);
        string ordersFa = string.Join("، ", myActive
            .Select(u => $"{UnitKindFa(u.Kind)}: {BoardOrderFa(orderOf[u.Id])}"));
        string enemyOrdersFa = string.Join("، ", units
            .Where(u => u.Side == "enemy" && orderOf.ContainsKey(u.Id))
            .Select(u => $"{UnitKindFa(u.Kind)}: {BoardOrderFa(orderOf[u.Id])}"));
        string narration =
            $"دور {round} در {Locations.ById(_battleTerrain).Name}: دستور تو ({ordersFa}) و دستور {enemy.Name} ({enemyOrdersFa}) هم‌زمان اجرا شد.\n" +
            (events.Count > 0
                ? string.Join("\n", events) + "\n"
                : "صف‌ها به هم نرسیدند و کسی نیفتاد؛ میدان هنوز باز است.\n") +
            $"حالا {myAble} نفر تو در میدان‌اند و {enemyAble} نفر {enemy.Name}.";

        if (enemyAble <= 0 && myAble > 0)
        {
            (bool _, string message) = EndBattle(day, enemy,
                won: true, retreated: false,
                narration + $"\nلشکر {enemy.Name} از میدان رفت؛ میدان مال توست.");
            return BoardView(enemy, units, message, events,
                finished: true, resultFa: "پیروزی؛ میدان مال توست");
        }
        if (myAble <= 0)
        {
            bool savedSome = units.Any(u =>
                u.Side == "mine" && u.State == "retreated");
            (bool _, string message) = EndBattle(day, enemy,
                won: false, retreated: savedSome,
                narration + (savedSome
                    ? "\nآنچه از لشکرت ماند عقب نشست؛ میدان مال دشمن شد، ولی آدم‌هایت زنده‌اند."
                    : $"\nلشکرت شکست و پراکنده شد؛ {enemy.Name} میدان را نگه داشت."));
            return BoardView(enemy, units, message, events,
                finished: true,
                resultFa: savedSome
                    ? "عقب‌نشینی؛ میدان مال دشمن شد"
                    : "شکست؛ لشکر پراکنده شد");
        }
        if (enemyAble <= 0)
        {
            (bool _, string message) = EndBattle(day, enemy,
                won: false, retreated: true,
                narration + "\nهر دو لشکر از میدان رفتند؛ کسی میدان را نگه نداشت.");
            return BoardView(enemy, units, message, events,
                finished: true, resultFa: "هر دو لشکر عقب نشستند");
        }
        return BoardView(enemy, units, narration, events,
            finished: false, resultFa: "");
    }

    /// <summary>Keeps the army-level battle totals the rest of the
    /// game reads in step with the units, so EndBattle's whole-people
    /// accounting (able + wounded + killed + fled = entered) holds.</summary>
    private void SyncBoardTotals(
        List<BoardUnit> units, Casualties mine, Casualties theirs)
    {
        Player!.GoalProgressMutable["battle-my-troops"] = units
            .Where(u => u.Side == "mine" && u.State is "active" or "retreated")
            .Sum(u => u.Troops);
        Player.GoalProgressMutable["battle-enemy-troops"] = units
            .Where(u => u.Side == "enemy" && u.State is "active" or "retreated")
            .Sum(u => u.Troops);
        Player.GoalProgressMutable["battle-my-wounded"] = units
            .Where(u => u.Side == "mine").Sum(u => u.Wounded);
        Player.GoalProgressMutable["battle-enemy-wounded"] = units
            .Where(u => u.Side == "enemy").Sum(u => u.Wounded);
        Player.GoalProgressMutable["battle-my-killed"] =
            Player.ProgressOf("battle-my-killed") + mine.Killed;
        Player.GoalProgressMutable["battle-my-fled"] =
            Player.ProgressOf("battle-my-fled") + mine.Fled;
        Player.GoalProgressMutable["battle-enemy-killed"] =
            Player.ProgressOf("battle-enemy-killed") + theirs.Killed;
        Player.GoalProgressMutable["battle-enemy-fled"] =
            Player.ProgressOf("battle-enemy-fled") + theirs.Fled;
        List<BoardUnit> myUnits = units
            .Where(u => u.Side == "mine" && u.OnField).ToList();
        if (myUnits.Count > 0)
            Player.GoalProgressMutable["battle-my-morale"] =
                myUnits.Average(u => u.Morale);
        List<BoardUnit> enemyUnits = units
            .Where(u => u.Side == "enemy" && u.OnField).ToList();
        if (enemyUnits.Count > 0)
            Player.GoalProgressMutable["battle-enemy-morale"] =
                enemyUnits.Average(u => u.Morale);
    }

    /// <summary>Developer-only test battle for screenshots and
    /// checking the board: a real recruited army and real bread,
    /// then the ordinary StartBattle against Michael. The session
    /// gates this to developer mode; normal play never sees it.</summary>
    public (bool Ok, string Message) DeveloperTestBattle(int day)
    {
        if (Player is null) return (false, "بازیکنی نیست.");
        if (InBattle) return (false, "همین حالا در نبردی.");
        Player.Money += 200;
        Player.InventoryMutable[Good.Bread] += 20;
        PlayerRecruit(4, "infantry");
        PlayerRecruit(3, "archers");
        PlayerRecruit(3, "cavalry");
        return StartBattle("michael", day);
    }
}
