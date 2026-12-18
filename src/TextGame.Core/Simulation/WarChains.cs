namespace TextGame.Core;

/// <summary>One army a leader can actually field. People are whole:
/// Troops are able-bodied soldiers, Wounded are real people out of
/// the fight until they recover or die. There is no fractional
/// person anywhere in this record.</summary>
public sealed record ArmyInfo(
    string LeaderId, string LeaderName, int Troops, int Wounded,
    double Morale, string MoraleLabelFa,
    double CommanderSkill, string CommanderSkillLabelFa,
    string CommanderName);

/// <summary>Discrete battle outcome for whole people.</summary>
public sealed record Casualties(int Killed, int Wounded, int Fled)
{
    public int Total => Killed + Wounded + Fled;
    public string Fa => Total == 0
        ? "کسی نیفتاد"
        : string.Join("، ", new[]
          {
              Killed > 0 ? $"{Killed} کشته" : "",
              Wounded > 0 ? $"{Wounded} زخمی" : "",
              Fled > 0 ? $"{Fled} گریخته" : "",
          }.Where(x => x.Length > 0));
}

/// <summary>
/// Turn-based epic war, chosen over real-time because this is a text
/// and web game: Mount &amp; Blade style orders (charge, shield wall,
/// flank, volley, rally, retreat), Crusader Kings style commanders
/// whose traits decide how they fight, and Victoria style armies with
/// morale, supply and upkeep. Farhad, Michael, Nader, Arman and the
/// player each field an army; NPC commanders score every order
/// against numbers, morale and their own character, so they fight
/// well instead of rolling dice. Casualties are real people: soldier
/// groups shrink, the dead are mourned, loot and legitimacy move.
/// </summary>
public sealed partial class Simulation
{
    private static readonly string[] WarLeaders =
        ["farhad", "michael", "nader", "arman"];

    private static readonly string[] BattleOrders =
        ["charge", "shield-wall", "flank", "volley", "rally"];

    public static string OrderNameFa(string order) => order switch
    {
        "charge" => "حمله مستقیم",
        "shield-wall" => "دیوار سپر",
        "flank" => "دور زدن از پهلو",
        "volley" => "باران تیر",
        "rally" => "جمع کردن نیرو و روحیه",
        "retreat" => "عقب‌نشینی",
        _ => order,
    };

    /// <summary>Qualitative labels for continuous stats: morale,
    /// skill, satisfaction and legitimacy are pressures, not counts,
    /// so normal play reads them as words, not decimals.</summary>
    public static string MoraleLabelFa(double morale) => morale switch
    {
        >= 75 => "استوار و جنگنده",
        >= 55 => "خوب",
        >= 40 => "متزلزل",
        >= 20 => "سست و ترسیده",
        _ => "در آستانه فرار",
    };

    public static string SkillLabelFa(double skill) => skill switch
    {
        >= 75 => "فرمانده‌ای کارکشته",
        >= 60 => "باتجربه",
        >= 45 => "معمولی",
        _ => "بی‌تجربه",
    };

    public static string SatisfactionLabelFa(double value) => value switch
    {
        >= 75 => "راضی",
        >= 60 => "معمولی",
        >= 45 => "خسته و نگران",
        >= 30 => "ناراضی",
        _ => "خیلی ناراضی",
    };

    public static string LegitimacyLabelFa(double value) => value switch
    {
        >= 75 => "استوار",
        >= 55 => "پذیرفته",
        >= 40 => "متزلزل",
        >= 25 => "سست",
        _ => "در آستانه سقوط",
    };

    /// <summary>Commander skill from character: Farhad the manager,
    /// Michael the proud swordsman, Arman the zealot, Nader the
    /// paymaster who fights with other men's swords.</summary>
    /// <summary>Unit mix shares (infantry, archers, light cavalry).
    /// Village scale: three kinds with real counters, not nine.</summary>
    public (double Infantry, double Archers, double Cavalry) UnitMixOf(Person leader)
    {
        double archers = leader.ProgressOf("army-archers");
        double cavalry = leader.ProgressOf("army-cavalry");
        if (archers <= 0 && cavalry <= 0)
            return leader.Id switch
            {
                "michael" => (0.55, 0.15, 0.30),
                "nader" => (0.45, 0.40, 0.15),
                "arman" => (0.80, 0.15, 0.05),
                "farhad" => (0.65, 0.25, 0.10),
                _ => (0.70, 0.20, 0.10),
            };
        double total = Math.Max(1, archers + cavalry + 1);
        return (1 / total, archers / total, cavalry / total);
    }

    public string UnitMixFa(Person leader)
    {
        (double inf, double arc, double cav) = UnitMixOf(leader);
        return $"پیاده {inf * 100:0}٪، کماندار {arc * 100:0}٪، سواره {cav * 100:0}٪";
    }

    /// <summary>The player may appoint a trusted person as commander;
    /// their skill replaces part of the player's own.</summary>
    public Person? AppointedCommander =>
        Player is not null && Player.ProgressOf("army-commander") > 0
            ? _byId[CommanderCandidates[(int)Player.ProgressOf("army-commander") - 1]]
            : null;

    private static readonly string[] CommanderCandidates =
        ["rostam", "kaveh", "amirhossein", "davud", "sara"];

    public (bool Ok, string Message) AppointCommander(string personId, int day)
    {
        if (Player is null) return (false, "بازیکنی نیست.");
        int index = Array.IndexOf(CommanderCandidates, personId);
        if (index < 0) return (false, "این آدم فرمانده نمی‌شود.");
        Person person = _byId[personId];
        if (!person.IsAlive) return (false, "او زنده نیست.");
        Person? previous = AppointedCommander;
        if (previous is not null && previous.Id != personId)
        {
            RelationshipSystem.RecordBetrayal(previous, Player, 0.8, day,
                "مرا از فرماندهی ارتشش برکنار کرد.");
        }
        Player.GoalProgressMutable["army-commander"] = index + 1;
        RelationshipSystem.Remember(person, day, "بازیکن مرا فرمانده ارتشش کرد.");
        AdjustRelationship(person.Id, "player", 4);
        return (true,
            $"{person.Name} فرمانده ارتش تو شد؛ {SkillLabelFa(CommanderSkillOf(person))} است." +
            (previous is not null && previous.Id != personId
                ? $" {previous.Name} برکناری‌اش را فراموش نمی‌کند."
                : ""));
    }

    public double CommanderSkillOf(Person leader) => leader.Id switch
    {
        "farhad" => 62 + leader.Temperament.Strictness * 0.15,
        "michael" => 58 + leader.Temperament.Pride * 0.2 + leader.Skill * 0.2,
        "arman" => 52 + leader.Temperament.Faith * 0.25,
        "nader" => 40 + leader.Traits.Caution * 0.2,
        "player" => AppointedCommander is { } commander
            ? (45 + leader.Skill * 0.5 + CommanderSkillOf(commander)) / 2
            : 45 + leader.Skill * 0.5,
        _ => 45 + leader.Skill * 0.3,
    };

    /// <summary>Extra hired troops, always whole people. Old saves
    /// may hold a fractional value from the old model; it is rounded
    /// to whole soldiers on read and never shown as a fraction.</summary>
    private static int ExtraTroopsOf(Person leader) =>
        Math.Max(0, (int)Math.Round(leader.ProgressOf("army-troops")));

    /// <summary>Michael's circle: the fractional part is influence
    /// still forming, not half a person; only whole supporters can
    /// stand in a battle line.</summary>
    private int SupportersCount() =>
        Math.Max(0, (int)Math.Floor(Michael.ProgressOf("supporters")));

    public int WoundedOf(Person leader) =>
        Math.Max(0, (int)Math.Round(leader.ProgressOf("army-wounded")));

    public int TroopsOf(Person leader)
    {
        int extra = ExtraTroopsOf(leader);
        return leader.Id switch
        {
            "farhad" => Population.Group("farhad-soldiers").Count + extra,
            "michael" => Population.Group("michael-soldiers").Count
                         + SupportersCount() + extra,
            "nader" => 4 + extra,
            "arman" => 3 + ArmanFollowers() + extra,
            _ => extra,
        };
    }

    private int ArmanFollowers() =>
        Math.Max(0, (int)Math.Floor(_byId["arman"].ProgressOf("followers")));

    public double MoraleOf(Person leader)
    {
        double stored = leader.ProgressOf("army-morale");
        if (stored > 0) return stored;
        return leader.Id switch
        {
            "farhad" => Population.Group("farhad-soldiers").LoyaltyFarhad,
            "michael" => Population.Group("michael-soldiers").LoyaltyMichael,
            "arman" => 75,
            "nader" => 55,
            _ => 65,
        };
    }

    public IReadOnlyList<ArmyInfo> Armies()
    {
        var armies = WarLeaders
            .Select(id => _byId[id])
            .Where(p => p.IsAlive && !p.IsImprisoned)
            .Select(p => new ArmyInfo(p.Id, p.Name, TroopsOf(p),
                WoundedOf(p), MoraleOf(p), MoraleLabelFa(MoraleOf(p)),
                CommanderSkillOf(p), SkillLabelFa(CommanderSkillOf(p)),
                p.Name))
            .ToList();
        if (Player is not null)
            armies.Add(new ArmyInfo("player", "تو", TroopsOf(Player),
                WoundedOf(Player), MoraleOf(Player),
                MoraleLabelFa(MoraleOf(Player)), CommanderSkillOf(Player),
                SkillLabelFa(CommanderSkillOf(Player)), "خودت"));
        return armies;
    }

    /// <summary>Recruit real troops with real money; upkeep and hunger
    /// will test them later.</summary>
    public (bool Ok, string Message) PlayerRecruit(int count, string kind = "infantry")
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        count = Math.Clamp(count, 1, 10);
        double cost = count * (kind == "cavalry" ? 8 : kind == "archers" ? 5 : 4);
        if (Player.Money < cost)
            return (false, $"برای {count} سرباز {cost:0} سکه لازم داری.");
        Pay(Player, _byId["yusuf"], cost);
        Player.GoalProgressMutable["army-troops"] =
            ExtraTroopsOf(Player) + count;
        if (kind == "archers")
            Player.GoalProgressMutable["army-archers"] =
                Player.ProgressOf("army-archers") + count;
        if (kind == "cavalry")
            Player.GoalProgressMutable["army-cavalry"] =
                Player.ProgressOf("army-cavalry") + count;
        if (Player.ProgressOf("army-morale") <= 0)
            Player.GoalProgressMutable["army-morale"] = 65;
        return (true,
            $"{count} نفر را به خدمت گرفتی؛ حالا {TroopsOf(Player):0} سرباز داری. مزد و نانشان با توست و اگر گرسنه بمانند، می‌روند.");
    }

    // ------------------------------------------------------------- battle

    public bool InBattle => Player is not null
        && Player.ProgressOf("battle-active") >= 1;

    public string BattleStatusFa()
    {
        if (!InBattle) return "نبردی در جریان نیست.";
        Person enemy = _byId[BattleEnemyId()];
        int myWounded = (int)Math.Round(Player!.ProgressOf("battle-my-wounded"));
        int enemyWounded = (int)Math.Round(Player.ProgressOf("battle-enemy-wounded"));
        return $"نبرد با {enemy.Name} — دور {Player.ProgressOf("battle-round"):0}: " +
               $"نیروی تو {Player.ProgressOf("battle-my-troops"):0} نفر سالم" +
               (myWounded > 0 ? $" و {myWounded} زخمی" : "") +
               $"، روحیه {MoraleLabelFa(Player.ProgressOf("battle-my-morale"))}؛ " +
               $"نیروی او {Player.ProgressOf("battle-enemy-troops"):0} نفر سالم" +
               (enemyWounded > 0 ? $" و {enemyWounded} زخمی" : "") +
               $"، روحیه {MoraleLabelFa(Player.ProgressOf("battle-enemy-morale"))}.";
    }

    private string BattleEnemyId() =>
        WarLeaders[(int)Player!.ProgressOf("battle-enemy")];

    public (bool Ok, string Message) StartBattle(string enemyId, int day)
    {
        if (Player is null) return (false, "بازیکنی در این شبیه‌سازی نیست.");
        if (InBattle) return (false, "همین حالا در نبردی.");
        int index = Array.IndexOf(WarLeaders, enemyId);
        if (index < 0 || !_byId[enemyId].IsAlive)
            return (false, "چنین دشمنی نیست.");
        if (TroopsOf(Player) < 3)
            return (false, "برای نبرد دست‌کم ۳ سرباز لازم داری؛ اول نیرو بگیر.");
        Person enemy = _byId[enemyId];
        _battleTerrain = Player.LocationId;
        Player.GoalProgressMutable["battle-active"] = 1;
        Player.GoalProgressMutable["battle-enemy"] = index;
        Player.GoalProgressMutable["battle-round"] = 1;
        Player.GoalProgressMutable["battle-my-troops"] = TroopsOf(Player);
        Player.GoalProgressMutable["battle-enemy-troops"] = TroopsOf(enemy);
        Player.GoalProgressMutable["battle-my-wounded"] = 0;
        Player.GoalProgressMutable["battle-enemy-wounded"] = 0;
        Player.GoalProgressMutable["battle-my-pressure"] = 0;
        Player.GoalProgressMutable["battle-enemy-pressure"] = 0;
        Player.GoalProgressMutable["battle-my-killed"] = 0;
        Player.GoalProgressMutable["battle-enemy-killed"] = 0;
        Player.GoalProgressMutable["battle-my-fled"] = 0;
        Player.GoalProgressMutable["battle-enemy-fled"] = 0;
        Player.GoalProgressMutable["battle-my-morale"] = MoraleOf(Player);
        Player.GoalProgressMutable["battle-enemy-morale"] = MoraleOf(enemy);
        RecordEvent("battle-start", day, Player.LocationId,
            "player", enemyId, $"نبرد بازیکن با {enemy.Name} آغاز شد.");
        return (true,
            $"دو لشکر در {Locations.ById(Player.LocationId).Name} روبه‌روی هم ایستادند: {TroopsOf(Player):0} نفر تو در برابر {TroopsOf(enemy):0} نفر {enemy.Name}. فرمانده او خودش است و آدم بی‌تجربه‌ای نیست. دستور اول را بده.");
    }

    /// <summary>Order matchup: charge breaks volley, shield wall blunts
    /// charge, flank breaks shield wall, volley punishes flank.</summary>
    private static double OrderMatchup(string mine, string theirs) =>
        (mine, theirs) switch
        {
            ("charge", "volley") => 1.45,
            ("charge", "shield-wall") => 0.6,
            ("shield-wall", "charge") => 1.35,
            ("shield-wall", "flank") => 0.65,
            ("flank", "shield-wall") => 1.5,
            ("flank", "volley") => 0.7,
            ("volley", "flank") => 1.4,
            ("volley", "charge") => 0.65,
            _ => 1.0,
        };

    private static double OrderAttack(string order) => order switch
    {
        "charge" => 1.35,
        "flank" => 1.2,
        "volley" => 1.0,
        "shield-wall" => 0.55,
        "rally" => 0.25,
        _ => 1.0,
    };

    /// <summary>The NPC commander scores every order from numbers,
    /// morale and character, then picks near the best — he fights
    /// well, but pride and zeal still bend his choices.</summary>
    private string CommanderChooses(
        Person commander, double myTroops, double enemyTroops,
        double myMorale, double enemyMorale, string? playerLastOrder)
    {
        double bestScore = double.MinValue;
        string best = "charge";
        foreach (string order in BattleOrders)
        {
            double score = OrderAttack(order)
                * (playerLastOrder is null
                    ? 1.0
                    : OrderMatchup(order, playerLastOrder));
            score += (myTroops - enemyTroops) * 0.01
                     * (order == "charge" ? 1 : -0.4);
            if (myMorale < 40 && order == "rally") score += 0.55;
            if (myMorale < 40 && order == "charge") score -= 0.3;
            if (enemyMorale < 40 && order == "charge") score += 0.4;
            score += commander.Id switch
            {
                "michael" when order == "charge" =>
                    commander.Temperament.Pride / 220.0,
                "farhad" when order == "shield-wall" => 0.35,
                "arman" when order == "charge" =>
                    commander.Temperament.Faith / 260.0,
                "nader" when order == "volley" => 0.3,
                "nader" when order == "charge" => -0.25,
                _ => 0,
            };
            score += (Uniform01() - 0.5) * 0.18;
            if (score > bestScore)
            {
                bestScore = score;
                best = order;
            }
        }
        return best;
    }

    private string _battleTerrain = "square";

    /// <summary>Terrain of the field: forest favours flank and ambush,
    /// the square favours charge, farm and mine favour the defender's
    /// shield wall, the market's roofs favour volley.</summary>
    private double TerrainBonus(string order) => (_battleTerrain, order) switch
    {
        ("forest", "flank") => 1.35,
        ("forest", "charge") => 0.75,
        ("square", "charge") => 1.2,
        ("farm", "shield-wall") => 1.25,
        ("mine", "shield-wall") => 1.25,
        ("market", "volley") => 1.2,
        ("forest-road", "flank") => 1.15,
        _ => 1.0,
    };

    private double BattleDamage(
        double troops, double commanderSkill, double morale,
        string myOrder, string theirOrder, Person? leader = null)
    {
        double composition = 1.0;
        if (leader is not null)
        {
            (double inf, double arc, double cav) = UnitMixOf(leader);
            composition = myOrder switch
            {
                "volley" => 0.55 + arc * 1.6,
                "charge" => 0.7 + cav * 1.1 + inf * 0.25,
                "flank" => 0.7 + cav * 0.9 + arc * 0.3,
                "shield-wall" => 0.65 + inf * 0.6,
                _ => 1.0,
            };
        }
        double power = troops * 0.16
                       * (0.55 + commanderSkill / 90.0)
                       * (0.5 + morale / 110.0)
                       * OrderAttack(myOrder)
                       * OrderMatchup(myOrder, theirOrder)
                       * TerrainBonus(myOrder)
                       * composition
                       * (0.75 + Uniform01() * 0.5);
        return Math.Max(0, power);
    }

    /// <summary>Turns continuous expected damage into whole people.
    /// The fractional remainder is carried as wound pressure — an
    /// internal pressure, never a person — so a 0.4 expected loss
    /// wounds nobody today but makes tomorrow's blow land, keeping
    /// the long-run math honest without fractional humans. Split is
    /// roughly a third killed, most of the rest wounded (out of the
    /// fight, may recover), the remainder fled; a rout flees more.</summary>
    private Casualties ResolveCasualties(
        double expected, int able, ref double pressure, bool rout = false)
    {
        double total = pressure + Math.Max(0, expected);
        int fallen = Math.Min(able, (int)Math.Floor(total));
        pressure = fallen >= able ? 0 : total - fallen;
        if (fallen <= 0) return new Casualties(0, 0, 0);
        double killedShare = rout ? 0.15 + Uniform01() * 0.1
                                  : 0.28 + Uniform01() * 0.16;
        int killed = Math.Clamp(
            (int)Math.Round(fallen * killedShare), 0, fallen);
        double woundedShare = rout ? 0.35 + Uniform01() * 0.2
                                   : 0.55 + Uniform01() * 0.25;
        int wounded = Math.Clamp(
            (int)Math.Round((fallen - killed) * woundedShare),
            0, fallen - killed);
        return new Casualties(killed, wounded, fallen - killed - wounded);
    }

    /// <summary>One turn of battle: your order against the enemy
    /// commander's scored answer, with epic narration.</summary>
    public (bool Ok, string Message) BattleRound(string order, int day)
    {
        if (Player is null || !InBattle)
            return (false, "نبردی در جریان نیست.");
        Person enemy = _byId[BattleEnemyId()];
        // Whole people only; old saves with fractional battle troops
        // round to whole soldiers here.
        int myTroops = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-my-troops")));
        int enemyTroops = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-enemy-troops")));
        int myWounded = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-my-wounded")));
        int enemyWounded = Math.Max(0,
            (int)Math.Round(Player.ProgressOf("battle-enemy-wounded")));
        double myPressure = Player.ProgressOf("battle-my-pressure");
        double enemyPressure = Player.ProgressOf("battle-enemy-pressure");
        double myMorale = Player.ProgressOf("battle-my-morale");
        double enemyMorale = Player.ProgressOf("battle-enemy-morale");
        double round = Player.ProgressOf("battle-round");

        void SaveBattleState()
        {
            Player.GoalProgressMutable["battle-my-troops"] = myTroops;
            Player.GoalProgressMutable["battle-enemy-troops"] = enemyTroops;
            Player.GoalProgressMutable["battle-my-wounded"] = myWounded;
            Player.GoalProgressMutable["battle-enemy-wounded"] = enemyWounded;
            Player.GoalProgressMutable["battle-my-pressure"] = myPressure;
            Player.GoalProgressMutable["battle-enemy-pressure"] = enemyPressure;
            Player.GoalProgressMutable["battle-my-morale"] = myMorale;
            Player.GoalProgressMutable["battle-enemy-morale"] = enemyMorale;
        }

        if (order == "retreat")
        {
            double expected = BattleDamage(enemyTroops,
                CommanderSkillOf(enemy), enemyMorale, "charge", "retreat")
                * 0.6;
            Casualties mine = ResolveCasualties(
                expected, myTroops, ref myPressure, rout: true);
            myTroops -= mine.Total;
            myWounded += mine.Wounded;
            Player.GoalProgressMutable["battle-my-killed"] =
                Player.ProgressOf("battle-my-killed") + mine.Killed;
            Player.GoalProgressMutable["battle-my-fled"] =
                Player.ProgressOf("battle-my-fled") + mine.Fled;
            SaveBattleState();
            return EndBattle(day, enemy, won: false, retreated: true,
                $"عقب نشستی؛ در راه برگشت از نیروی تو {mine.Fa}. " +
                $"لشکرت زنده ماند، ولی میدان مال {enemy.Name} شد.");
        }
        if (!BattleOrders.Contains(order))
            return (false, "چنین دستوری نیست.");

        string enemyOrder = CommanderChooses(enemy, enemyTroops,
            myTroops, enemyMorale, myMorale,
            round > 1 ? BattleOrders[(int)Player.ProgressOf("battle-last-order")] : null);
        double myDamage = BattleDamage(myTroops,
            CommanderSkillOf(Player), myMorale, order, enemyOrder, Player);
        double enemyDamage = BattleDamage(enemyTroops,
            CommanderSkillOf(enemy), enemyMorale, enemyOrder, order, enemy);
        if (order == "rally")
            myMorale = Math.Min(100, myMorale + 14);
        if (enemyOrder == "rally")
            enemyMorale = Math.Min(100, enemyMorale + 14);
        Casualties theirs = ResolveCasualties(
            myDamage, enemyTroops, ref enemyPressure);
        Casualties mine2 = ResolveCasualties(
            enemyDamage, myTroops, ref myPressure);
        enemyTroops -= theirs.Total;
        enemyWounded += theirs.Wounded;
        myTroops -= mine2.Total;
        myWounded += mine2.Wounded;
        Player.GoalProgressMutable["battle-my-killed"] =
            Player.ProgressOf("battle-my-killed") + mine2.Killed;
        Player.GoalProgressMutable["battle-my-fled"] =
            Player.ProgressOf("battle-my-fled") + mine2.Fled;
        Player.GoalProgressMutable["battle-enemy-killed"] =
            Player.ProgressOf("battle-enemy-killed") + theirs.Killed;
        Player.GoalProgressMutable["battle-enemy-fled"] =
            Player.ProgressOf("battle-enemy-fled") + theirs.Fled;
        enemyMorale = Math.Clamp(enemyMorale - theirs.Total * 2.2
                                 + (mine2.Total > theirs.Total ? 4 : 0), 0, 100);
        myMorale = Math.Clamp(myMorale - mine2.Total * 2.2
                              + (theirs.Total > mine2.Total ? 4 : 0), 0, 100);
        SaveBattleState();
        Player.GoalProgressMutable["battle-round"] = round + 1;
        Player.GoalProgressMutable["battle-last-order"] =
            Array.IndexOf(BattleOrders, order);
        Player.Health = Clamp(Player.Health - mine2.Total * 1.2, 0, 100);

        string narration =
            $"دور {round:0}: تو فرمان «{OrderNameFa(order)}» دادی و {enemy.Name} با «{OrderNameFa(enemyOrder)}» جواب داد.\n" +
            $"از نیروی او {theirs.Fa}؛ از نیروی تو {mine2.Fa}.\n" +
            $"حالا {myTroops} نفر سالم" +
            (myWounded > 0 ? $" و {myWounded} زخمی" : "") +
            $" با روحیه {MoraleLabelFa(myMorale)} در برابر {enemyTroops} نفر سالم" +
            (enemyWounded > 0 ? $" و {enemyWounded} زخمی" : "") +
            $" با روحیه {MoraleLabelFa(enemyMorale)} ایستاده‌اند.";

        if (enemyTroops <= 0 || enemyMorale <= 8)
            return EndBattle(day, enemy, won: true, retreated: false,
                narration + $"\nلشکر {enemy.Name} شکست و گریخت؛ میدان مال توست.");
        if (myTroops <= 0 || myMorale <= 8 || Player.Health <= 1)
            return EndBattle(day, enemy, won: false, retreated: false,
                narration + $"\nلشکرت شکست و پراکنده شد؛ {enemy.Name} میدان را نگه داشت.");
        return (true, narration);
    }

    private (bool Ok, string Message) EndBattle(
        int day, Person enemy, bool won, bool retreated, string narration)
    {
        Player!.GoalProgressMutable["battle-active"] = 0;
        // Whole-people accounting: able + wounded + killed + fled is
        // exactly the army that entered the battle.
        var mine = new Casualties(
            (int)Math.Round(Player.ProgressOf("battle-my-killed")),
            (int)Math.Round(Player.ProgressOf("battle-my-wounded")),
            (int)Math.Round(Player.ProgressOf("battle-my-fled")));
        var theirs = new Casualties(
            (int)Math.Round(Player.ProgressOf("battle-enemy-killed")),
            (int)Math.Round(Player.ProgressOf("battle-enemy-wounded")),
            (int)Math.Round(Player.ProgressOf("battle-enemy-fled")));
        ApplyCasualties(Player, mine);
        Player.GoalProgressMutable["army-morale"] =
            won ? 80 : retreated ? 45 : 30;
        ApplyCasualties(enemy, theirs);
        enemy.GoalProgressMutable["army-morale"] = won ? 30 : 80;

        string consequence;
        if (won)
        {
            double loot = Pay(enemy, Player,
                Math.Min(25, Math.Max(0, enemy.Money * 0.25)));
            RelationshipSystem.RecordBetrayal(enemy, Player, 2.0, day,
                "در نبرد لشکرم را شکست داد و میدان را گرفت.");
            if (enemy.Id == "michael")
                Michael.GoalProgressMutable["supporters"] =
                    Math.Max(0, Michael.ProgressOf("supporters") - 2);
            if (RulingChief.Id == enemy.Id)
                enemy.GoalProgressMutable["legitimacy"] = Math.Clamp(
                    LegitimacyOf(enemy) - 12, 0, 100);
            consequence =
                $"\nغنیمت {loot:0} سکه گرفتی و نامت در روستا پیچید؛ {enemy.Name} این شکست را فراموش نمی‌کند.";
        }
        else
        {
            double ransom = Pay(Player, enemy,
                Math.Min(15, Player.Money * 0.3));
            consequence = retreated
                ? "\nزنده برگشتی، ولی سربازهایت هنوز به فرمانت اعتماد دارند."
                : $"\n{ransom:0} سکه غرامت و باج اسیرها را دادی و نامت در روستا سبک شد.";
        }
        RelationshipSystem.Remember(enemy, day, won ? $"بازیکن در {Locations.ById(Player.LocationId).Name} لشکرم را شکست داد؛ این را فراموش نمی‌کنم." : $"لشکر بازیکن را در {Locations.ById(Player.LocationId).Name} شکست دادم.");
        RelationshipSystem.Remember(Player, day, won ? $"لشکر {enemy.Name} را شکست دادم." : $"از لشکر {enemy.Name} شکست خوردم.");
        RecordEvent(won ? "battle-won" : "battle-lost", day,
            Player.LocationId, "player", enemy.Id,
            narration + consequence, part: DayPart.Evening);
        return (true, narration + consequence);
    }

    /// <summary>Applies whole-people casualties to an army: killed
    /// and fled leave for good, wounded leave the able line but stay
    /// the leader's people (they eat half rations, draw half pay,
    /// recover over days, and a few die untreated).</summary>
    private void ApplyCasualties(Person leader, Casualties casualties)
    {
        if (casualties.Total <= 0) return;
        leader.GoalProgressMutable["army-wounded"] =
            WoundedOf(leader) + casualties.Wounded;
        int gone = casualties.Total;
        switch (leader.Id)
        {
            case "farhad":
            {
                PopulationGroup group = Population.Group("farhad-soldiers");
                int fromGroup = Math.Min(gone, Math.Max(0, group.Count - 2));
                group.Count -= fromGroup;
                gone -= fromGroup;
                break;
            }
            case "michael":
            {
                PopulationGroup group = Population.Group("michael-soldiers");
                int fromGroup = Math.Min(gone, Math.Max(0, group.Count - 2));
                group.Count -= fromGroup;
                gone -= fromGroup;
                int fromSupporters = Math.Min(gone, SupportersCount());
                Michael.GoalProgressMutable["supporters"] =
                    Math.Max(0, Michael.ProgressOf("supporters")
                                - fromSupporters);
                gone -= fromSupporters;
                break;
            }
        }
        if (gone > 0)
            leader.GoalProgressMutable["army-troops"] =
                Math.Max(0, ExtraTroopsOf(leader) - gone);
    }

    /// <summary>Daily: wounded soldiers recover one by one or, rarely
    /// and mostly when their leader cannot feed or pay for care, die
    /// of their wounds. Recovered men rejoin the able line.</summary>
    private void RecoverWounded(int day, List<string> events)
    {
        var leaders = WarLeaders.Select(id => _byId[id]).ToList();
        if (Player is not null) leaders.Add(Player);
        foreach (Person leader in leaders)
        {
            int wounded = WoundedOf(leader);
            if (wounded <= 0) continue;
            bool caredFor = leader.Money >= 5
                            && leader.Inventory[Good.Bread]
                               + leader.Inventory[Good.Wheat] >= 2;
            int recovered = 0, died = 0;
            for (int i = 0; i < wounded; i++)
            {
                double roll = Uniform01();
                if (roll < (caredFor ? 0.30 : 0.18)) recovered++;
                else if (roll > (caredFor ? 0.995 : 0.965)) died++;
            }
            if (recovered == 0 && died == 0) continue;
            leader.GoalProgressMutable["army-wounded"] =
                wounded - recovered - died;
            if (recovered > 0)
            {
                switch (leader.Id)
                {
                    case "farhad":
                        Population.Group("farhad-soldiers").Count += recovered;
                        break;
                    case "michael":
                        Population.Group("michael-soldiers").Count += recovered;
                        break;
                    default:
                        leader.GoalProgressMutable["army-troops"] =
                            ExtraTroopsOf(leader) + recovered;
                        break;
                }
            }
            string who = leader.Id == "player" ? "تو" : leader.Name;
            if (recovered > 0)
                events.Add(
                    $"{recovered} نفر از زخمی‌های لشکر {who} سر پا شدند و به صف برگشتند");
            if (died > 0)
                events.Add(
                    $"{died} نفر از زخمی‌های لشکر {who} از زخم مردند؛ روستا برایشان عزادار شد");
        }
    }

    // ------------------------------------------------- strategic layer

    /// <summary>Weekly: leaders recruit, pay upkeep, and when tension
    /// is real their armies clash without the player — resolved with
    /// the same battle engine, commander against commander.</summary>
    private void WarDecides(bool drought, int day, List<string> events)
    {
        if (day % 7 != 6) return;
        foreach (string id in WarLeaders)
        {
            Person leader = _byId[id];
            if (!leader.IsAlive || leader.IsImprisoned) continue;
            // Supply: the army eats real bread and wheat; hunger
            // breaks morale and sends soldiers home.
            // Wounded eat half rations and draw half pay.
            double foodNeed = (TroopsOf(leader)
                               + WoundedOf(leader) * 0.5) * 0.5;
            double eaten = Math.Min(foodNeed,
                leader.Inventory[Good.Bread] + leader.Inventory[Good.Wheat]);
            double fromBread = Math.Min(eaten, leader.Inventory[Good.Bread]);
            leader.InventoryMutable[Good.Bread] -= fromBread;
            leader.InventoryMutable[Good.Wheat] -= eaten - fromBread;
            _consumed[Good.Bread] += fromBread;
            _consumed[Good.Wheat] += eaten - fromBread;
            if (eaten < foodNeed * 0.5 && TroopsOf(leader) >= 3)
            {
                leader.GoalProgressMutable["army-morale"] =
                    Math.Max(20, MoraleOf(leader) - 10);
                if (ExtraTroopsOf(leader) > 0)
                    leader.GoalProgressMutable["army-troops"] =
                        ExtraTroopsOf(leader) - 1;
                events.Add(
                    $"ارتش {leader.Name} گرسنه ماند؛ روحیه‌اش افتاد و یک سرباز گریخت");
            }
            double upkeep = (TroopsOf(leader)
                             + WoundedOf(leader) * 0.5) * 0.35;
            double paid = Math.Min(leader.Money, upkeep);
            leader.Money -= paid;
            PopulationGroup group = Population.Group("laborers");
            group.Money += paid;
            if (paid < upkeep * 0.6 && ExtraTroopsOf(leader) > 0)
            {
                leader.GoalProgressMutable["army-troops"] =
                    ExtraTroopsOf(leader) - 1;
                events.Add(
                    $"یک سرباز {leader.Name} چون مزدش نرسید، رفت");
            }
            bool wantsArmy = id switch
            {
                "michael" => Michael.ProgressOf("supporters") >= 2,
                "nader" => leader.Money > 60,
                "arman" => ArmanFollowers() >= 2,
                _ => drought,
            };
            if (wantsArmy && leader.Money > 25)
            {
                // Whole recruits only: nobody hires 0.7 of a soldier.
                int recruits = Math.Clamp(
                    (int)(Math.Min(12, leader.Money * 0.15) / 4), 1, 3);
                double cost = recruits * 4;
                leader.Money -= cost;
                group.Money += cost;
                leader.GoalProgressMutable["army-troops"] =
                    ExtraTroopsOf(leader) + recruits;
            }
        }

        // Michael against Farhad when the plot is hot.
        if (Michael.IsAlive && Farhad.IsAlive
            && !Michael.IsImprisoned && !Farhad.IsImprisoned
            && RulingChief.Id != "michael"
            && Michael.ProgressOf("plot-stage") == 1
            && day - Michael.ProgressOf("last-clash-day") >= 21
            && Uniform01() < 0.5)
        {
            Michael.GoalProgressMutable["last-clash-day"] = day;
            events.Add(AutoBattle(Michael, Farhad, day));
        }
        // Nader's mercenaries against the village guard.
        Person nader = _byId["nader"];
        if (nader.IsAlive && TroopsOf(nader) >= 8
            && day - nader.ProgressOf("last-clash-day") >= 28
            && Uniform01() < 0.35)
        {
            nader.GoalProgressMutable["last-clash-day"] = day;
            events.Add(AutoBattle(nader, Farhad, day));
        }
    }

    /// <summary>Commander against commander, round by round, until one
    /// army breaks. The same orders and scoring as the player's war.</summary>
    private string AutoBattle(Person attacker, Person defender, int day)
    {
        int aTroops = TroopsOf(attacker), dTroops = TroopsOf(defender);
        double aMorale = MoraleOf(attacker), dMorale = MoraleOf(defender);
        double aPressure = 0, dPressure = 0;
        var aCasualties = new Casualties(0, 0, 0);
        var dCasualties = new Casualties(0, 0, 0);
        string? lastA = null, lastD = null;
        for (int round = 0; round < 12; round++)
        {
            string aOrder = CommanderChooses(attacker, aTroops, dTroops,
                aMorale, dMorale, lastD);
            string dOrder = CommanderChooses(defender, dTroops, aTroops,
                dMorale, aMorale, lastA);
            _battleTerrain = "square";
            double aDamage = BattleDamage(aTroops,
                CommanderSkillOf(attacker), aMorale, aOrder, dOrder, attacker);
            double dDamage = BattleDamage(dTroops,
                CommanderSkillOf(defender), dMorale, dOrder, aOrder, defender);
            if (aOrder == "rally") aMorale = Math.Min(100, aMorale + 14);
            if (dOrder == "rally") dMorale = Math.Min(100, dMorale + 14);
            Casualties dHit = ResolveCasualties(
                aDamage, dTroops, ref dPressure);
            Casualties aHit = ResolveCasualties(
                dDamage, aTroops, ref aPressure);
            dTroops -= dHit.Total;
            aTroops -= aHit.Total;
            dCasualties = new Casualties(
                dCasualties.Killed + dHit.Killed,
                dCasualties.Wounded + dHit.Wounded,
                dCasualties.Fled + dHit.Fled);
            aCasualties = new Casualties(
                aCasualties.Killed + aHit.Killed,
                aCasualties.Wounded + aHit.Wounded,
                aCasualties.Fled + aHit.Fled);
            dMorale = Math.Clamp(dMorale - dHit.Total * 2.2, 0, 100);
            aMorale = Math.Clamp(aMorale - aHit.Total * 2.2, 0, 100);
            lastA = aOrder;
            lastD = dOrder;
            if (aTroops <= 0 || aMorale <= 8
                || dTroops <= 0 || dMorale <= 8)
                break;
        }
        bool attackerWon = dTroops <= aTroops && dMorale <= aMorale + 20
                           && (dTroops <= 0 || dMorale <= 8
                               || dTroops < aTroops * 0.6);
        ApplyCasualties(attacker, aCasualties);
        ApplyCasualties(defender, dCasualties);
        Person winner = attackerWon ? attacker : defender;
        Person loser = attackerWon ? defender : attacker;
        loser.GoalProgressMutable["army-morale"] = 35;
        winner.GoalProgressMutable["army-morale"] = 80;
        if (loser.Id == "michael")
            Michael.GoalProgressMutable["supporters"] =
                Math.Max(0, Michael.ProgressOf("supporters") - 1);
        if (RulingChief.Id == loser.Id)
            loser.GoalProgressMutable["legitimacy"] = Math.Clamp(
                LegitimacyOf(loser) - 8, 0, 100);
        RecordEvent("army-clash", day, "square", attacker.Id, defender.Id,
            $"نبرد لشکر {attacker.Name} و {defender.Name}؛ {winner.Name} میدان را نگه داشت.");
        return $"در میدان روستا لشکر {attacker.Name} و {defender.Name} به هم زدند؛ " +
               $"شمشیرها و فریادها تا غروب ماند و سرانجام {winner.Name} میدان را نگه داشت و {loser.Name} عقب نشست.\n" +
               $"از نیروی {attacker.Name} {aTroops} نفر سالم ماند و {aCasualties.Fa}؛ " +
               $"از نیروی {defender.Name} {dTroops} نفر سالم ماند و {dCasualties.Fa}.";
    }
}
