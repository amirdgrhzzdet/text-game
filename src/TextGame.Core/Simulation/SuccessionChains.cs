namespace TextGame.Core;

/// <summary>
/// Role succession for the two vital one-person trades: the bakery
/// and the smithy. When the holder dies, is imprisoned or leaves,
/// the workshop does NOT refill by magic. It stands empty for days —
/// bread and tools really run short, prices and tempers feel it —
/// and then one ordinary villager from the background population,
/// from the group closest to the work, steps forward as an
/// independent person with their own name, age and temperament.
/// They start with far less skill than the master and learn over
/// weeks. The workshop stock passes to them; their starting money
/// is their real share taken out of their group, so the village
/// headcount and both ledgers stay exact: one background person
/// becomes one named person, nobody is created from nothing.
///
/// Nader and Michael can smell the vacancy: whoever scores the
/// opening as profit or power funds the successor with real money
/// and holds a real claim (debt to Nader, loyalty to Michael).
/// The player can put money into the empty workshop instead.
///
/// Deliberately not covered here: farmers and miners (several named
/// plus the background groups keep producing), the chief (the power
/// vacuum and ruling succession already exist), the trader (Nader
/// is a political actor, not just a shop; his porridge and imports
/// stopping is a real loss the village feels, and a successor
/// trader is a later stage), worker/repairer/unemployed (no single
/// service stops with them).
/// </summary>
public sealed partial class Simulation
{
    private sealed record CandidateProfile(
        string Name, int Age, Traits Traits, Temperament Temperament);

    // Ordinary villagers, not copies of Yusuf or Davud. A baker comes
    // from the families who bake at home; a smith from the labourers
    // who haul iron and charcoal.
    private static readonly CandidateProfile[] BakerCandidates =
    [
        new("زهرا محمدی", 34, new Traits(55, 35, 70, 40, 45),
            new Temperament(Pride: 45, Faith: 55, Strictness: 50, Idealism: 55,
                Talkative: 65, Corruptibility: 30, Loyalty: 65)),
        new("خدیجه رضایی", 47, new Traits(70, 30, 60, 25, 35),
            new Temperament(Pride: 50, Faith: 65, Strictness: 60, Idealism: 45,
                Talkative: 40, Corruptibility: 20, Loyalty: 70)),
        new("سکینه احمدی", 29, new Traits(40, 45, 80, 55, 50),
            new Temperament(Pride: 40, Faith: 40, Strictness: 35, Idealism: 60,
                Talkative: 80, Corruptibility: 35, Loyalty: 55)),
        new("ربابه کریمی", 41, new Traits(65, 50, 50, 35, 40),
            new Temperament(Pride: 60, Faith: 50, Strictness: 55, Idealism: 35,
                Talkative: 35, Corruptibility: 40, Loyalty: 60)),
    ];

    private static readonly CandidateProfile[] SmithCandidates =
    [
        new("حسن قاسمی", 31, new Traits(50, 40, 55, 50, 45),
            new Temperament(Pride: 55, Faith: 40, Strictness: 45, Idealism: 40,
                Talkative: 45, Corruptibility: 35, Loyalty: 60)),
        new("رضا عباسی", 26, new Traits(35, 50, 65, 70, 60),
            new Temperament(Pride: 65, Faith: 30, Strictness: 30, Idealism: 35,
                Talkative: 60, Corruptibility: 50, Loyalty: 40)),
        new("قاسم نادری", 44, new Traits(75, 35, 40, 30, 35),
            new Temperament(Pride: 70, Faith: 55, Strictness: 65, Idealism: 30,
                Talkative: 25, Corruptibility: 20, Loyalty: 75)),
        new("عباس حسینی", 36, new Traits(60, 45, 60, 45, 50),
            new Temperament(Pride: 50, Faith: 45, Strictness: 50, Idealism: 50,
                Talkative: 55, Corruptibility: 30, Loyalty: 65)),
    ];

    private static string RoleLabelFa(Job job) =>
        job == Job.Baker ? "نانوایی" : "آهنگری";

    private static string RoleWorkerFa(Job job) =>
        job == Job.Baker ? "نانوا" : "آهنگر";

    /// <summary>Skill growth while working a trade. A successor
    /// learns fast at first, then slower; the master barely changes.
    /// Weeks, not days, separate the successor from the master.</summary>
    private static void LearnCraft(Person holder)
    {
        double gain = holder.Skill < 12 ? 0.35
            : holder.Skill < 24 ? 0.15
            : 0.05;
        holder.Skill = Math.Min(60, holder.Skill + gain);
    }

    /// <summary>
    /// Morning of each day, before production: notice a fresh vacancy
    /// and, once enough empty days have passed, bring the successor
    /// in so they work that same day — weakly.
    /// </summary>
    private void SuccessionMorning(int day, List<string> events)
    {
        foreach ((Job job, RoleState role) in _roles)
        {
            Person holder = _byId[role.HolderId];
            if (IsActive(holder))
            {
                role.VacantSinceDay = 0;
                role.ReadyDay = 0;
                continue;
            }

            if (role.VacantSinceDay == 0)
            {
                // First empty morning. The delay is scored from the
                // village itself: a content, well-fed village finds
                // a candidate sooner than a hungry, angry one. Never
                // the same day, never magic.
                role.VacantSinceDay = day;
                double mood = Population.MeanSatisfaction;
                double roll = _rng.Uniform(0, 1);
                int delay = roll < 0.5 ? 3 : roll < 0.85 ? 4 : 5;
                if (mood < 45) delay += 1;
                role.ReadyDay = day + delay;
                string why = !holder.IsAlive ? "مرده است"
                    : holder.IsImprisoned ? "زندانی است"
                    : "از روستا رفته است";
                events.Add(
                    $"{RoleLabelFa(job)} تعطیل شد؛ {holder.Name} {why} و هنوز کسی جایش را نگرفته است. مردم از کمبود حرف می‌زنند");
                RecordEvent("role-vacant", day,
                    job == Job.Baker ? "bakery" : "smithy",
                    holder.Id, "",
                    $"{RoleLabelFa(job)} بدون {RoleWorkerFa(job)} ماند.");
                continue;
            }

            if (day >= role.ReadyDay)
                PromoteSuccessor(job, role, holder, day, events);
            else if (day == role.VacantSinceDay + 1)
                events.Add(
                    $"{RoleLabelFa(job)} هنوز بسته است؛ صف و کمبود، مردم را کلافه کرده و هر کس حدسی می‌زند چه کسی جلو می‌آید");
        }
    }

    private void PromoteSuccessor(
        Job job, RoleState role, Person predecessor, int day, List<string> events)
    {
        // The candidate comes from the background group closest to
        // the work, scored by how that group is actually doing:
        // a satisfied, numerous group can spare someone willing;
        // a starving group holds on to its own.
        string[] sourceIds = job == Job.Baker
            ? ["families", "laborers"]
            : ["laborers", "families"];
        PopulationGroup? source = sourceIds
            .Select(id => Population.Group(id))
            .Where(g => g.Count > 2)
            .OrderByDescending(g =>
                g.Satisfaction * 0.6 + g.Count * 0.8
                + g.SupportPlayer * 0.3)
            .FirstOrDefault();
        if (source is null)
        {
            // Nobody can be spared yet; the vacancy honestly lasts.
            role.ReadyDay = day + 2;
            events.Add(
                $"هنوز کسی برای {RoleLabelFa(job)} جلو نیامده است؛ روستا آدم اضافه ندارد");
            return;
        }

        CandidateProfile[] pool =
            job == Job.Baker ? BakerCandidates : SmithCandidates;
        int pick = (int)(_rng.Uniform(0, 1) * pool.Length) % pool.Length;
        CandidateProfile profile = pool[(pick + role.SuccessorCount) % pool.Length];
        role.SuccessorCount++;
        string id = $"successor-{(job == Job.Baker ? "baker" : "blacksmith")}-{role.SuccessorCount}";

        var successor = new Person(id, profile.Name, profile.Age, job, profile.Traits)
        {
            Temperament = profile.Temperament,
            DialogueFileId = job == Job.Baker
                ? "successor-baker" : "successor-blacksmith",
            GoalIds = job == Job.Baker
                ? ["keep-bakery", "learn-baking", "feed-family"]
                : ["keep-smithy", "learn-smithing", "feed-family"],
            NeedIds = job == Job.Baker
                ? ["food", "wheat", "fuel"]
                : ["food", "iron", "fuel"],
            HouseholdMouths = 2,
            Satisfaction = Clamp(source.Satisfaction
                + _rng.Uniform(-5, 8), 5, 95),
            Health = Clamp(78 + _rng.Uniform(0, 16), 0, 100),
            // Far below the master's 30: the first weeks hurt.
            Skill = 2 + _rng.Uniform(0, 3),
            LocationId = job == Job.Baker ? "bakery" : "smithy",
        };

        // One real person leaves the group and becomes named. Their
        // share of the group's money goes with them; the headcount
        // and the money ledger do not move by a single coin.
        // Their household share plus a small stake the group puts
        // behind its own candidate — real group money, not conjured.
        double share = source.Count > 0
            ? Math.Min(source.Money * 0.2, source.Money / source.Count * 4)
            : 0;
        source.Count -= 1;
        source.Money -= share;
        successor.Money = share;

        // The workshop passes on: stock and tools are inherited, not
        // conjured and not left rotting in a dead person's name. The
        // predecessor's money is NOT taken — inheritance and debts
        // already have their own rules.
        foreach (Good good in Enum.GetValues<Good>())
        {
            successor.InventoryMutable[good] +=
                predecessor.InventoryMutable[good];
            predecessor.InventoryMutable[good] = 0;
        }
        if (predecessor.HiddenWheat > 0)
        {
            successor.HiddenWheat += predecessor.HiddenWheat;
            predecessor.HiddenWheat = 0;
        }
        successor.ToolHealth = predecessor.ToolHealth;

        // Money the player put into the empty workshop is waiting.
        if (role.PlayerFund > 0)
        {
            successor.Money += role.PlayerFund;
            if (Player is not null)
            {
                RelationshipSystem.Adjust(successor, Player, 18);
                RelationshipSystem.AdjustTrust(successor, Player.Id, 15);
                RelationshipSystem.Remember(successor, day,
                    "وقتی کارگاه خالی بود بازیکن برایش پول گذاشت؛ این را فراموش نمی‌کنم.");
            }
            role.PlayerFund = 0;
        }

        _people.Add(successor);
        _byId[id] = successor;
        role.HolderId = id;
        role.VacantSinceDay = 0;
        role.ReadyDay = 0;

        source.Remember(day,
            $"{successor.Name} از میان ما جلو آمد و {RoleWorkerFa(job)} روستا شد.");
        RelationshipSystem.Remember(successor, day,
            $"جای {predecessor.Name} را در {RoleLabelFa(job)} گرفتم؛ هنوز تازه‌کارم و همه چشمشان به من است.");
        events.Add(
            $"{successor.Name} از مردم روستا جلو آمد و {RoleLabelFa(job)} را تحویل گرفت؛ تازه‌کار است و کارش هنوز به پای {predecessor.Name} نمی‌رسد");
        RecordEvent("role-successor", day, successor.LocationId,
            successor.Id, predecessor.Id,
            $"{successor.Name} {RoleWorkerFa(job)} تازه روستا شد.");

        ExploitVacancy(successor, job, day, events);
    }

    /// <summary>
    /// The vacancy is an opening and the village's predators know
    /// it. Nader funds the successor for rent and holds the debt;
    /// Michael funds them for loyalty. Whoever's scored desire is
    /// stronger moves first — with real money, or not at all.
    /// </summary>
    private void ExploitVacancy(
        Person successor, Job job, int day, List<string> events)
    {
        Person nader = _byId["nader"];
        Person michael = _byId["michael"];

        double naderScore = IsActive(nader) && nader.Money > 70
            ? DecisionSystem.Utility(nader,
                greed: 0.9, ambition: 0.5, risk: 0.4, caution: -0.2,
                relationship: RelationshipSystem.Get(nader, successor.Id))
            : 0;
        double michaelScore = IsActive(michael) && michael.Money > 35
            && RulingChief?.Id != "michael"
            ? DecisionSystem.Utility(michael,
                ambition: 0.9, pride: 0.4, greed: 0.2,
                relationship: RelationshipSystem.Get(michael, successor.Id))
            : 0;

        if (naderScore > 0.85 && naderScore >= michaelScore)
        {
            double loan = Math.Min(nader.Money * 0.25, 40);
            Pay(nader, successor, loan);
            successor.Debt = Math.Round(loan * 1.25, 2);
            successor.DebtCreditorId = "nader";
            successor.DebtDueDay = day + 21;
            RelationshipSystem.Adjust(successor, nader, 12);
            RelationshipSystem.AdjustTrust(successor, "nader", 5);
            RelationshipSystem.Remember(successor, day,
                "نادر همان روز اول برای کارگاه پول داد؛ حالا به او بدهکارم و خودش خوب می‌داند.");
            RelationshipSystem.Remember(nader, day,
                $"{successor.Name} را با پول خودم سر {RoleLabelFa(job)} نشاندم؛ طلبم را سر وقتش پس می‌گیرم.");
            events.Add(
                $"نادر بی‌درنگ خودش را به {RoleLabelFa(job)} رساند و به {successor.Name} پول داد؛ مردم پچ‌پچ می‌کنند که این مهربانی بی‌قیمت نیست");
            // Suspicion, not certain knowledge, for everyone else.
            if (RulingChief is { } chief && chief.Id != "nader")
                EventSystem.Teach(chief, "nader-funds-successor",
                    KnowledgeSource.Suspected, 0.5, day,
                    $"گمان می‌کنم نادر {successor.Name} را با پول خودش سر {RoleLabelFa(job)} نشانده است.");
        }
        else if (michaelScore > 0.85)
        {
            double gift = Math.Min(michael.Money * 0.4, 20);
            Pay(michael, successor, gift);
            RelationshipSystem.Adjust(successor, michael, 20);
            RelationshipSystem.AdjustTrust(successor, "michael", 12);
            michael.GoalProgressMutable["supporters"] =
                Math.Min(16, michael.ProgressOf("supporters") + 0.5);
            RelationshipSystem.Remember(successor, day,
                "مایکل روز اول برای کارگاه پول داد و گفت روستا به مدیریت تازه نیاز دارد؛ حرفش در گوشم ماند.");
            events.Add(
                $"مایکل پیش از همه به {RoleLabelFa(job)} سر زد و به {successor.Name} کمک کرد تا خودش را مرد روزهای سخت نشان دهد");
        }
    }

    /// <summary>
    /// The player puts real money into an empty workshop so whoever
    /// steps in starts with working capital and remembers who
    /// helped. Only while the trade is actually vacant.
    /// </summary>
    public (bool Ok, string Message) PlayerSupportVacantWorkshop(
        Job job, double amount)
    {
        if (Player is null) return (false, "بازیکنی در کار نیست.");
        if (!IsValidAmount(amount))
            return (false, "مبلغ کمک باید عددی بیشتر از صفر باشد.");
        if (!_roles.TryGetValue(job, out RoleState? role)
            || RoleHolder(job) is not null)
            return (false,
                $"{RoleLabelFa(job)} صاحب دارد و سر پاست؛ کمکی برای کارگاه خالی نیست.");
        if (Player.Money < amount)
            return (false,
                $"پولت کافی نیست؛ {amount:0.0} سکه می‌خواهی بدهی و {Player.Money:0.00} سکه داری.");
        Player.Money -= amount;
        role.PlayerFund += amount;
        return (true,
            $"{amount:0.0} سکه برای {RoleLabelFa(job)} خالی گذاشتی؛ هر کس جلو بیاید با همین سرمایه شروع می‌کند و یادش می‌ماند چه کسی در روزهای بسته کمک کرد.");
    }

    /// <summary>Plain-language vacancy state for interfaces; empty
    /// when the trade is staffed. No exact countdown: the player
    /// sees a closed workshop, not a timer.</summary>
    public string VacancyLabelFa(Job job)
    {
        if (!_roles.TryGetValue(job, out RoleState? role)
            || RoleHolder(job) is not null)
            return "";
        Person predecessor = _byId[role.HolderId];
        string fund = role.PlayerFund > 0
            ? $" تو {role.PlayerFund:0.0} سکه برای شروع کارش گذاشته‌ای."
            : "";
        return $"{RoleLabelFa(job)} بسته است؛ {predecessor.Name} نیست و هنوز کسی از مردم روستا جایش را نگرفته است.{fund}";
    }

    /// <summary>Adds a restored successor back into the world on
    /// save load. Identity comes from the save; nothing is invented.</summary>
    internal void RestoreSuccessor(Person successor)
    {
        if (_byId.ContainsKey(successor.Id)) return;
        _people.Add(successor);
        _byId[successor.Id] = successor;
    }
}
