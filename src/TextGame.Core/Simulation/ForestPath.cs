namespace TextGame.Core;

/// <summary>Where one trip along the forest path stands right now.</summary>
public enum ForestPathStage
{
    None,
    Choosing,   // three routes, their signs readable before committing
    Walking,    // step by step: advance, wait, detour, gather, return
    Encounter,  // an animal is face to face; the existing sword combat decides
    Done,       // back at the road, with the load or after being caught
    Closed,     // honest refusal: wrong place, night, day's trip spent
}

/// <summary>One route the player may honestly judge before walking:
/// its reward and its signs are named up front, never hidden.</summary>
public sealed record ForestRouteView(
    string Id,
    string NameFa,
    string SignFa,
    string RewardFa,
    string RiskLabelFa);

public sealed record ForestPathStatus(bool Available, string ReasonFa);

/// <summary>
/// What the interface may honestly show about the trip: the routes
/// while choosing, then the current step's sign, the load on the
/// player's back and how heavy it feels. Exact hazard distance is
/// a developer figure; normal play reads tracks, eyes and lanterns.
/// </summary>
public sealed record ForestPathView(
    ForestPathStage Stage,
    IReadOnlyList<ForestRouteView> Routes,
    string RouteNameFa,
    int Step,
    int StepsTotal,
    string SignFa,
    string HazardKind,       // "" / "animal" / "patrol" / "prey" / "trees"
    int HazardDistance,      // 2 far, 1 near, 0 here; developer figure
    double LoadWood,
    string LoadLabelFa,
    bool HeavyLoad,
    string ResultLabelFa,
    string MessageFa);

public sealed partial class Simulation
{
    // ------------------------------------------------- forest path
    // Last place mini-game of the gameplay stages: the road out
    // of the village and the Azarkuh forest as a walk the player
    // actually plays. Three routes with readable signs — a near
    // safe path with little firewood, the deep forest with good
    // trees and animal tracks, and the pass by the soldiers'
    // patrol with the richest fallen timber. Each step the
    // player advances, waits for the patrol or the beast to move
    // on, detours through the bushes, gathers, or turns back.
    // Mistiming is real but never sudden death: an animal means
    // the existing turn-based sword combat, a patrol means
    // search, part of the load taken, a report to its commander
    // and a grudge. Wood and hunt enter the same ledger as
    // chopping and hunting always did; a heavy load is noisy and
    // makes every warning step shorter. Nothing is created from
    // nowhere and no input can mint wood or game.

    private enum ForestNodeKind { Clearing, Trees, Animal, Patrol, Prey, End }

    private sealed class ForestNode
    {
        public ForestNodeKind Kind;
        public int Distance = 2;   // hazard steps only
        public bool Gathered;
    }

    private sealed class ForestPathState
    {
        public ForestPathStage Stage = ForestPathStage.Choosing;
        public string RouteId = "";
        public string RouteNameFa = "";
        public List<ForestNode> Nodes = [];
        public int Step;
        public double LoadWood;
        public string PatrolOwnerId = "farhad";
        public string ResultLabelFa = "";
        public string MessageFa = "";
    }

    private ForestPathState? _forestPath;

    private bool ForestPathDoneToday(int currentDay) =>
        Player is not null
        && Player.ProgressOf("forest-path-day") == currentDay;

    private bool DroughtNow(int currentDay) =>
        _droughtScenario && currentDay is >= 31 and <= 60;

    /// <summary>How heavy the soldiers' presence on the road is,
    /// from the real armies: more troops, or a battle in progress,
    /// means the patrol is closer and harder to slip past.</summary>
    private int PatrolStrength()
    {
        int troops = TroopsOf(_byId["farhad"]) + TroopsOf(_byId["michael"]);
        return troops + (InBattle ? 8 : 0);
    }

    private string PatrolOwner()
    {
        // Whichever patron fields more soldiers owns the road watch.
        return TroopsOf(_byId["michael"]) > TroopsOf(_byId["farhad"])
            && IsActive(_byId["michael"])
            ? "michael" : "farhad";
    }

    public ForestPathStatus ForestPathAvailability(
        int currentDay, string playerLocationId, DayPart part)
    {
        if (Player is null)
            return new ForestPathStatus(false, "بازیکنی در این شبیه‌سازی نیست.");
        if (playerLocationId is not ("forest-road" or "forest"))
            return new ForestPathStatus(false,
                "مسیر جنگل از جاده خروجی روستا شروع می‌شود؛ اول از میدان به جاده جنگل برو.");
        if (part == DayPart.Night)
            return new ForestPathStatus(false,
                "شب جنگل تاریک است و رد پا و چشم حیوان دیده نمی‌شود؛ صبح تا عصر برگرد.");
        if (ForestTrees < 5)
            return new ForestPathStatus(false,
                "جنگل آن‌قدر بریده شده که کوره‌راهی نمانده؛ باید صبر کنی تا دوباره سبز شود.");
        if (Player.Health < 15)
            return new ForestPathStatus(false,
                "آن‌قدر ضعیفی که راه جنگل را نمی‌توانی بروی؛ اول غذا بخور و استراحت کن.");
        if (EncounterAnimalId.Length > 0)
            return new ForestPathStatus(false,
                "همین حالا با یک حیوان روبه‌رویی؛ اول تکلیف آن را روشن کن.");
        if (ForestPathDoneToday(currentDay)
            && _forestPath is not { Stage: ForestPathStage.Choosing
                or ForestPathStage.Walking or ForestPathStage.Encounter })
            return new ForestPathStatus(false,
                "امروز راه جنگل را رفته‌ای و پاهایت خسته‌اند؛ فردا دوباره می‌شود رفت.");
        return new ForestPathStatus(true, "");
    }

    private IReadOnlyList<ForestRouteView> ForestRoutes(int currentDay)
    {
        bool drought = DroughtNow(currentDay);
        int patrol = PatrolStrength();
        string ownerName = _byId[PatrolOwner()].Name;
        double predators = Animals.Catalog
            .Where(a => a.IsPredator).Sum(a => AnimalPopulations[a.Id]);
        return
        [
            new ForestRouteView("near", "کوره‌راه نزدیک",
                "بریدگی‌های تازه و خاکستر آتش قدیمی؛ رد پای تازه‌ای نیست و صدایی نمی‌آید.",
                "هیزم خشک کم، ولی راه کوتاه و برگشت آسان است.",
                "امن"),
            new ForestRouteView("deep", "راه عمیق جنگل",
                predators >= 3
                    ? $"رد پنجه تازه روی خاک نرم است و میان بوته‌ها گاهی دو چشم برق می‌زند.{(drought ? " خشکسالی حیوان‌ها را گرسنه و بی‌پروا کرده است." : "")}"
                    : "درخت‌های بلند و دست‌نخورده؛ رد حیوان هست ولی کهنه است.",
                "درخت‌های خوب و چوب بیشتر، و شاید شکار.",
                drought ? "خطرناک" : "میانه"),
            new ForestRouteView("patrol", "گذر کنار گشت سربازها",
                patrol >= 20
                    ? $"دود آتش گشت {ownerName} از دور پیداست و فانوس‌هایشان میان درخت‌ها می‌چرخد؛ سرباز زیاد است{(InBattle ? " و روستا درگیر جنگ است" : "")}."
                    : $"دود کم‌رنگ آتش گشت {ownerName} و جای چکمه روی جاده؛ گشت سبک است.",
                "تنه‌های افتاده و چوب فراوان کنار جاده، اگر از گشت رد شوی.",
                patrol >= 20 ? "خطرناک" : "میانه"),
        ];
    }

    /// <summary>Opens the route choice, or resumes the trip
    /// already under way at the same step. The day's trip is
    /// marked the moment a route is chosen, so leaving and
    /// returning never resets it.</summary>
    public ForestPathView StartForestPath(
        int currentDay, string playerLocationId, DayPart part)
    {
        ForestPathView Refused(string message) => new(
            ForestPathStage.Closed, [], "", 0, 0, "", "", 0, 0, "", false,
            "", message);

        if (Player is null) return Refused("بازیکنی در این شبیه‌سازی نیست.");
        if (_forestPath is { Stage: ForestPathStage.Choosing
                or ForestPathStage.Walking or ForestPathStage.Encounter }
            running)
            return ForestPathViewOf(running, currentDay);
        ForestPathStatus status =
            ForestPathAvailability(currentDay, playerLocationId, part);
        if (!status.Available) return Refused(status.ReasonFa);

        _forestPath = new ForestPathState
        {
            MessageFa =
                "سر جاده جنگل ایستاده‌ای. سه راه جلویت است و نشانه‌های هر سه را می‌بینی؛ یکی را انتخاب کن. هر گام می‌توانی جلو بروی، صبر کنی، از بوته‌ها دور بزنی، هیزم جمع کنی یا برگردی.",
        };
        return ForestPathViewOf(_forestPath, currentDay);
    }

    public ForestPathView ChooseForestRoute(string routeId, int currentDay)
    {
        if (_forestPath is not { Stage: ForestPathStage.Choosing } trip)
            return ForestPathViewOf(_forestPath, currentDay, "سر جاده نیستی.");
        if (routeId is not ("near" or "deep" or "patrol"))
        {
            trip.MessageFa = "چنین راهی نیست؛ یکی از سه کوره‌راه را انتخاب کن.";
            return ForestPathViewOf(trip, currentDay);
        }

        bool drought = DroughtNow(currentDay);
        int patrol = PatrolStrength();
        trip.RouteId = routeId;
        trip.PatrolOwnerId = PatrolOwner();
        trip.Nodes = routeId switch
        {
            "near" =>
            [
                new ForestNode { Kind = ForestNodeKind.Clearing },
                new ForestNode { Kind = ForestNodeKind.Clearing },
                new ForestNode { Kind = ForestNodeKind.End },
            ],
            "deep" =>
            [
                new ForestNode { Kind = ForestNodeKind.Trees },
                new ForestNode
                {
                    Kind = ForestNodeKind.Animal,
                    Distance = drought ? 1 : 2,
                },
                new ForestNode { Kind = ForestNodeKind.Trees },
                new ForestNode { Kind = ForestNodeKind.Prey },
                new ForestNode { Kind = ForestNodeKind.End },
            ],
            _ =>
            [
                new ForestNode { Kind = ForestNodeKind.Clearing },
                new ForestNode
                {
                    Kind = ForestNodeKind.Patrol,
                    Distance = patrol >= 20 ? 1 : 2,
                },
                new ForestNode { Kind = ForestNodeKind.Trees },
                new ForestNode
                {
                    // The return leg passes the watch again, and
                    // closer: this is where a heavy, noisy load
                    // is caught and a light one slips by.
                    Kind = ForestNodeKind.Patrol,
                    Distance = patrol >= 20 ? 0 : 1,
                },
                new ForestNode { Kind = ForestNodeKind.End },
            ],
        };
        trip.RouteNameFa = ForestRoutes(currentDay)
            .First(r => r.Id == routeId).NameFa;
        trip.Stage = ForestPathStage.Walking;
        trip.Step = 0;
        Player!.GoalProgressMutable["forest-path-day"] = currentDay;
        trip.MessageFa = routeId switch
        {
            "near" => "کوره‌راه نزدیک را گرفتی؛ خاکستر قدیمی و هیزم خشک دور و بر است.",
            "deep" => "وارد راه عمیق جنگل شدی؛ درخت‌ها بلندند و هوا بوی خاک خیس می‌دهد.",
            _ => $"راه گذر گشت را گرفتی؛ دود آتش سربازهای {_byId[trip.PatrolOwnerId].Name} از میان درخت‌ها پیداست.",
        };
        return ForestPathViewOf(trip, currentDay);
    }

    private ForestNode? CurrentNode(ForestPathState trip) =>
        trip.Step < trip.Nodes.Count ? trip.Nodes[trip.Step] : null;

    private bool HeavyLoad(ForestPathState trip) => trip.LoadWood >= 3.0;

    /// <summary>One step action on the path: "advance", "wait",
    /// "detour", "gather" or "return". Signs are honest: a hazard
    /// far away can be walked past, a near one only with a light
    /// load, and one that is here catches whoever pushes on.
    /// Waiting lets it move away; detouring always slips past but
    /// a heavy load snags in the bushes and sheds wood.</summary>
    public ForestPathView ForestPathAct(string action, int currentDay)
    {
        if (_forestPath is not { Stage: ForestPathStage.Walking } trip)
            return ForestPathViewOf(_forestPath, currentDay,
                "در راه جنگل نیستی.");
        ForestNode? node = CurrentNode(trip);
        if (node is null)
            return FinishForestPath(trip, currentDay,
                "به آخر راه رسیدی و برگشتی.");

        switch (action)
        {
            case "return":
                return FinishForestPath(trip, currentDay,
                    trip.LoadWood > 0
                        ? $"با {trip.LoadWood:0.00} واحد چوب روی دوشت به جاده برگشتی. چوب در دست توست؛ در آهنگری یا بازار می‌توانی بفروشی‌اش."
                        : "دست خالی ولی سالم به جاده برگشتی.");
            case "gather":
                return GatherOnPath(trip, node, currentDay);
            case "wait":
                if (node.Kind is ForestNodeKind.Animal
                    or ForestNodeKind.Patrol)
                {
                    node.Distance = Math.Min(2, node.Distance + 1);
                    trip.MessageFa = node.Kind == ForestNodeKind.Animal
                        ? "پشت بوته‌ها بی‌حرکت ماندی؛ صدای نفس حیوان دورتر شد و چشم‌ها میان برگ‌ها گم شدند."
                        : "پشت تنه درخت صبر کردی؛ فانوس گشت از پیچ جاده رد شد و دور شد.";
                }
                else
                {
                    trip.MessageFa =
                        "کمی ایستادی و به صدای جنگل گوش دادی؛ اتفاقی نیفتاد.";
                }
                return ForestPathViewOf(trip, currentDay);
            case "detour":
                if (node.Kind is ForestNodeKind.Animal
                    or ForestNodeKind.Patrol)
                {
                    string shed = "";
                    if (HeavyLoad(trip))
                    {
                        double lost = Math.Min(0.5, trip.LoadWood);
                        trip.LoadWood = Math.Round(trip.LoadWood - lost, 2);
                        Player!.InventoryMutable[Good.Wood] -= lost;
                        _consumed[Good.Wood] += lost;
                        shed = $" بار سنگینت به بوته‌ها گیر کرد و {lost:0.00} واحد چوب جا ماند.";
                    }
                    trip.Step++;
                    trip.MessageFa = (node.Kind == ForestNodeKind.Animal
                        ? "از میان بوته‌های خیس دور زدی و بی‌صدا از کنار کمین رد شدی."
                        : "از شیب کنار جاده پایین رفتی و از پشت سر گشت رد شدی؛ فانوسشان تو را ندید.")
                        + shed;
                    return ForestPathViewOf(trip, currentDay);
                }
                trip.MessageFa = "اینجا نیازی به دور زدن نیست؛ راه باز است.";
                return ForestPathViewOf(trip, currentDay);
            case "advance":
                return AdvanceOnPath(trip, node, currentDay);
            default:
                trip.MessageFa =
                    "چنین کاری در راه جنگل نمی‌شود؛ جلو برو، صبر کن، دور بزن، جمع کن یا برگرد.";
                return ForestPathViewOf(trip, currentDay);
        }
    }

    private ForestPathView AdvanceOnPath(
        ForestPathState trip, ForestNode node, int currentDay)
    {
        if (node.Kind is ForestNodeKind.Animal or ForestNodeKind.Patrol)
        {
            bool caught = node.Distance <= 0
                || (node.Distance == 1 && HeavyLoad(trip));
            if (caught)
                return node.Kind == ForestNodeKind.Animal
                    ? AnimalAmbush(trip, currentDay)
                    : CaughtByPatrol(trip, currentDay);
            trip.Step++;
            trip.MessageFa = node.Distance >= 2
                ? node.Kind == ForestNodeKind.Animal
                    ? "رد پنجه کهنه بود؛ با احتیاط رد شدی و جنگل ساکت ماند."
                    : "فانوس گشت دور بود؛ از سایه درخت‌ها رد شدی و کسی تو را ندید."
                : node.Kind == ForestNodeKind.Animal
                    ? "چشم‌ها نزدیک بودند، ولی بارت سبک بود و بی‌صدا از کنارشان گذشتی."
                    : "صدای چکمه‌ها نزدیک بود، ولی بارت سبک بود و در سایه گم شدی.";
            return ForestPathViewOf(trip, currentDay);
        }
        if (node.Kind == ForestNodeKind.Prey)
        {
            // Walking on past fresh prey tracks: the animal
            // breaks cover and the existing hunt decides.
            AnimalKind? prey = PickForestAnimal(predator: false);
            if (prey is null)
            {
                trip.Step++;
                trip.MessageFa =
                    "رد پا بود ولی حیوانی نمانده؛ جنگل از شکار خالی شده است.";
                return ForestPathViewOf(trip, currentDay);
            }
            EncounterAnimalId = prey.Id;
            EncounterHealth = prey.Health;
            trip.Stage = ForestPathStage.Encounter;
            trip.MessageFa =
                $"دنبال رد پا رفتی و یک {prey.NameFa} از بوته‌ها بیرون پرید! با شمشیر یا تبر شکارش کن یا بگذار برود؛ بعد با بارت برگرد.";
            return ForestPathViewOf(trip, currentDay);
        }
        trip.Step++;
        trip.MessageFa = node.Kind == ForestNodeKind.End
            ? "به آخر کوره‌راه رسیدی؛ از اینجا فقط برگشتن است."
            : "جلو رفتی؛ کوره‌راه میان درخت‌ها پیچ خورد.";
        return ForestPathViewOf(trip, currentDay);
    }

    private AnimalKind? PickForestAnimal(bool predator)
    {
        var alive = Animals.Catalog
            .Where(a => a.IsPredator == predator
                        && AnimalPopulations[a.Id] >= 1).ToList();
        if (alive.Count == 0) return null;
        double total = alive.Sum(a => AnimalPopulations[a.Id]);
        double roll = Uniform01() * total;
        foreach (AnimalKind kind in alive)
        {
            roll -= AnimalPopulations[kind.Id];
            if (roll <= 0) return kind;
        }
        return alive[^1];
    }

    /// <summary>The ambush the signs warned about: a real predator
    /// from the living forest, fought with the existing sword
    /// combat. The trip pauses until the fight is settled; the
    /// load stays on the player's back either way.</summary>
    private ForestPathView AnimalAmbush(
        ForestPathState trip, int currentDay)
    {
        AnimalKind? beast = PickForestAnimal(predator: true);
        if (beast is null)
        {
            trip.Step++;
            trip.MessageFa =
                "بوته‌ها تکان خوردند، ولی حیوانی نمانده بود؛ جنگل از درنده خالی شده و رد شدی.";
            return ForestPathViewOf(trip, currentDay);
        }
        EncounterAnimalId = beast.Id;
        EncounterHealth = beast.Health;
        trip.Stage = ForestPathStage.Encounter;
        trip.MessageFa = HeavyLoad(trip)
            ? $"بار سنگینت روی شاخه‌ها صدا کرد و یک {beast.NameFa} از کمین بیرون پرید و راهت را بست! بجنگ یا فرار کن؛ بعد با بارت برگرد."
            : $"یک {beast.NameFa} از میان بوته‌ها بیرون پرید و راهت را بست! بجنگ یا فرار کن؛ بعد با بارت برگرد.";
        return ForestPathViewOf(trip, currentDay);
    }

    /// <summary>Caught by the patrol: searched, part of the load
    /// taken into the commander's own stock, a report carried
    /// back and a grudge kept. Never sudden death.</summary>
    private ForestPathView CaughtByPatrol(
        ForestPathState trip, int currentDay)
    {
        Person owner = _byId[trip.PatrolOwnerId];
        double taken = Math.Round(trip.LoadWood / 2, 2);
        if (taken > 0)
        {
            Player!.InventoryMutable[Good.Wood] -= taken;
            owner.InventoryMutable[Good.Wood] += taken;
            trip.LoadWood = Math.Round(trip.LoadWood - taken, 2);
        }
        Player!.Health = Clamp(Player.Health - 3, 5, 100);
        RelationshipSystem.Adjust(owner, Player, -4);
        owner.GrudgesMutable["player"] = Clamp(
            RelationshipSystem.GrudgeOf(owner, "player") + 8, 0, 100);
        RelationshipSystem.Remember(owner, currentDay,
            "گشت جنگل بازیکن را کنار جاده گرفت و نصف بارش را ضبط کرد؛ گزارشش به من رسید.");
        trip.Stage = ForestPathStage.Done;
        trip.ResultLabelFa = "گیر گشت افتادی";
        trip.MessageFa =
            $"فانوس گشت رویت افتاد و سربازهای {owner.Name} راهت را بستند. بارت را گشتند"
            + (taken > 0
                ? $" و {taken:0.00} واحد چوب را به نام سهم جنگل ضبط کردند؛ {trip.LoadWood:0.00} واحد برایت ماند."
                : " و چون باری نداشتی، با اخطار رهایت کردند.")
            + $" گزارشت به {owner.Name} می‌رسد و این را یادش می‌ماند. زخمی نشدی، ولی راه امروزت همین‌جا تمام شد.";
        return ForestPathViewOf(trip, currentDay);
    }

    /// <summary>Gathering where the player stands: fallen firewood
    /// by hand on clearings, a real tree felled with the graded
    /// axe among good trees — the axe wears, the forest thins,
    /// and the edge the smithy hammer left decides the yield.</summary>
    private ForestPathView GatherOnPath(
        ForestPathState trip, ForestNode node, int currentDay)
    {
        if (node.Kind is ForestNodeKind.Animal or ForestNodeKind.Patrol)
        {
            trip.MessageFa =
                "اینجا جای جمع کردن نیست؛ اول از این گام رد شو یا دور بزن.";
            return ForestPathViewOf(trip, currentDay);
        }
        if (node.Gathered)
        {
            trip.MessageFa = "اینجا را جمع کرده‌ای؛ جلو برو یا برگرد.";
            return ForestPathViewOf(trip, currentDay);
        }
        if (node.Kind == ForestNodeKind.Prey)
        {
            trip.MessageFa =
                "رد پای تازه است؛ جلو برو تا شکار را دنبال کنی، یا برگرد.";
            return ForestPathViewOf(trip, currentDay);
        }

        EquipmentItem? axe = Equipment.ById(Player!.AxeId);
        bool hasAxe = axe is not null && Player.AxeDurability > 0;
        double yield;
        string how;
        if (node.Kind == ForestNodeKind.Trees && hasAxe
            && ForestTrees >= 1)
        {
            yield = Math.Round(
                axe!.Power * EdgeQuality("axe-quality")
                * (trip.RouteId == "patrol" ? 0.68 : 0.58)
                * (1 + Player.Skill / 200.0), 2);
            ForestTrees -= 1;
            Player.AxeDurability -= 1;
            how = $"با {axe.NameFa} یک درخت خوب را بریدی";
            if (Player.AxeDurability <= 0)
            {
                how += $" و {axe.NameFa} شکست";
                Player.AxeId = "";
            }
        }
        else
        {
            yield = node.Kind == ForestNodeKind.Trees ? 0.7 : 0.6;
            how = node.Kind == ForestNodeKind.Trees
                ? "تبر نداری؛ شاخه‌های افتاده پای درخت‌های خوب را جمع کردی"
                : "هیزم خشک افتاده را با دست جمع کردی";
        }
        node.Gathered = true;
        trip.LoadWood = Math.Round(trip.LoadWood + yield, 2);
        Player.InventoryMutable[Good.Wood] += yield;
        _produced[Good.Wood] += yield;
        Player.Skill = Math.Min(60, Player.Skill + 0.3);
        trip.MessageFa =
            $"{how} و {yield:0.00} واحد چوب روی دوشت گذاشتی."
            + (HeavyLoad(trip)
                ? " بارت سنگین شده و روی شاخه‌ها صدا می‌کند؛ از اینجا هر کمین و گشتی نزدیک‌تر حس می‌شود."
                : "");
        return ForestPathViewOf(trip, currentDay);
    }

    private ForestPathView FinishForestPath(
        ForestPathState trip, int currentDay, string message)
    {
        trip.Stage = ForestPathStage.Done;
        trip.ResultLabelFa = trip.LoadWood >= 3
            ? "بار سنگین از جنگل"
            : trip.LoadWood > 0 ? "با چوب برگشتی" : "دست خالی برگشتی";
        trip.MessageFa = message;
        Player!.Health = Clamp(Player.Health - 2, 0, 100);
        return ForestPathViewOf(trip, currentDay);
    }

    /// <summary>After an animal encounter on the path is settled
    /// with the existing combat, walk back with whatever load
    /// remains. Refused while the animal still faces the player.</summary>
    public ForestPathView ReturnFromForestPath(int currentDay)
    {
        if (_forestPath is not { Stage: ForestPathStage.Encounter } trip)
            return ForestPathViewOf(_forestPath, currentDay,
                "در راه جنگل نیستی.");
        if (EncounterAnimalId.Length > 0)
        {
            trip.MessageFa =
                "حیوان هنوز روبه‌رویت است؛ اول بجنگ یا فرار کن.";
            return ForestPathViewOf(trip, currentDay);
        }
        return FinishForestPath(trip, currentDay,
            trip.LoadWood > 0
                ? $"از کمین جان سالم به در بردی و با {trip.LoadWood:0.00} واحد چوب به جاده برگشتی."
                : "از کمین جان سالم به در بردی و دست خالی به جاده برگشتی.");
    }

    /// <summary>Developer-only staging for screenshots: a fresh
    /// trip can be started today, with a graded axe and sword in
    /// hand. Normal play never calls this.</summary>
    public string DeveloperForestPathSetup()
    {
        _forestPath = null;
        EncounterAnimalId = "";
        EncounterHealth = 0;
        Player!.GoalProgressMutable["forest-path-day"] = -1;
        Player.AxeId = "axe-iron";
        Player.AxeDurability = 80;
        Player.GoalProgressMutable["axe-quality"] = 1.15;
        Player.SwordId = "sword-iron";
        Player.SwordDurability = 80;
        Player.GoalProgressMutable["sword-quality"] = 1.1;
        return "مسیر جنگل آزمایشی آماده است: سر جاده جنگل ایستاده‌ای، تبر و شمشیر آهنی دستت است و امروز هنوز راه نرفته‌ای.";
    }

    public ForestPathView? CurrentForestPath =>
        _forestPath is null ? null : ForestPathViewOf(_forestPath, _day + 1);

    private string NodeSignFa(ForestPathState trip, ForestNode node)
    {
        return node.Kind switch
        {
            ForestNodeKind.Clearing => node.Gathered
                ? "این‌جا را جمع کرده‌ای؛ هیزم خشک دیگری نیست."
                : "هیزم خشک افتاده دور و بر است و صدایی نمی‌آید.",
            ForestNodeKind.Trees => node.Gathered
                ? "درخت بریده روی زمین افتاده و کار این‌جا تمام است."
                : trip.RouteId == "patrol"
                    ? "تنه‌های افتاده و چوب فراوان کنار جاده است."
                    : "درخت‌های بلند و خوب این‌جا ایستاده‌اند.",
            ForestNodeKind.Animal => node.Distance switch
            {
                >= 2 => "رد پنجه روی خاک است، ولی کهنه؛ صدایی نمی‌آید.",
                1 => "بوته‌ها تکان می‌خورند و دو چشم میان برگ‌ها برق می‌زند؛ حیوان نزدیک است. صبر کن تا دور شود، دور بزن، یا با بار سبک بی‌صدا رد شو.",
                _ => "غرش از بوته‌های روبه‌رو می‌آید؛ حیوان همین‌جاست. جلو رفتن یعنی روبه‌رو شدن؛ صبر کن یا دور بزن.",
            },
            ForestNodeKind.Patrol => node.Distance switch
            {
                >= 2 => "دود آتش گشت دور است و فانوسشان آن سوی پیچ می‌چرخد.",
                1 => "صدای چکمه و نور فانوس نزدیک است؛ گشت همین دور و بر است. صبر کن تا رد شود، دور بزن، یا با بار سبک در سایه رد شو.",
                _ => "فانوس گشت روی پیچ جاده افتاده؛ سربازها همین‌جا هستند. جلو رفتن یعنی گیر افتادن؛ صبر کن یا دور بزن.",
            },
            ForestNodeKind.Prey =>
                "رد پای تازه شکار روی خاک نرم است و علف‌ها هنوز خم‌اند؛ جلو برو تا دنبالش کنی.",
            _ => "آخر کوره‌راه است؛ از اینجا فقط برگشتن است.",
        };
    }

    private ForestPathView ForestPathViewOf(
        ForestPathState? trip, int currentDay, string fallback = "")
    {
        if (trip is null)
            return new ForestPathView(
                ForestPathStage.None, [], "", 0, 0, "", "", 0, 0, "",
                false, "", fallback);
        ForestNode? node = CurrentNode(trip);
        string hazard = trip.Stage == ForestPathStage.Walking && node is not null
            ? node.Kind switch
            {
                ForestNodeKind.Animal => "animal",
                ForestNodeKind.Patrol => "patrol",
                ForestNodeKind.Prey => "prey",
                ForestNodeKind.Trees or ForestNodeKind.Clearing => "trees",
                _ => "",
            }
            : "";
        string loadLabel = trip.LoadWood <= 0
            ? "دست خالی"
            : HeavyLoad(trip) ? "بار سنگین و پرصدا" : "بار سبک";
        return new ForestPathView(
            trip.Stage,
            trip.Stage == ForestPathStage.Choosing
                ? ForestRoutes(currentDay) : [],
            trip.RouteNameFa,
            Math.Min(trip.Step + 1, Math.Max(1, trip.Nodes.Count)),
            trip.Nodes.Count,
            trip.Stage == ForestPathStage.Walking && node is not null
                ? NodeSignFa(trip, node) : "",
            hazard,
            node?.Distance ?? 0,
            trip.LoadWood,
            loadLabel,
            HeavyLoad(trip),
            trip.ResultLabelFa,
            trip.MessageFa);
    }
}
