using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TextGame.Core;

/// <summary>A save file problem, explained in plain Persian.</summary>
public sealed class SaveGameException(string message) : Exception(message);

/// <summary>
/// Saving and loading in an open, readable JSON file with a format
/// version, so saves stay portable between console, web and desktop
/// front-ends and never lock the game to one platform.
/// </summary>
public static class SaveGame
{
    public const int FormatVersion = 1;
    public const string DefaultFileName = "savegame.json";
    public const string DeveloperFileName = "savegame-developer.json";
    public static string FileNameFor(GameMode mode) =>
        mode == GameMode.Developer ? DeveloperFileName : DefaultFileName;

    /// <summary>
    /// Where the default save lives: the project root above the program
    /// (the folder with TextGame.slnx), or next to the program in a
    /// published copy. Deliberately NOT the working directory, so saving
    /// under Visual Studio F5 and loading with `dotnet run` (or the other
    /// way round) find the same file instead of "save not found".
    /// </summary>
    public static string DefaultPath => PathFor(GameMode.Normal);

    public static string PathFor(GameMode mode)
    {
        string fileName = FileNameFor(mode);
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "TextGame.slnx")))
                return Path.Combine(d.FullName, fileName);
        return Path.Combine(AppContext.BaseDirectory, fileName);
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class PersonDto
    {
        public string Id { get; set; } = "";
        // Optional identity: only successors promoted from the
        // background population need it, because they are not part
        // of the fixed cast a fresh simulation starts with. Old
        // saves have none and load exactly as before.
        public string? Name { get; set; }
        public int? Age { get; set; }
        public Job? Job { get; set; }
        public int[]? Traits { get; set; }
        public int[]? Temperament { get; set; }
        public string? DialogueFileId { get; set; }
        public double Money { get; set; }
        public double Satisfaction { get; set; }
        public double Health { get; set; }
        public int HungerDays { get; set; }
        public int HungerStreak { get; set; }
        public string LocationId { get; set; } = "square";
        public double ToolHealth { get; set; }
        public int TalkCount { get; set; }
        public int LastTalkDay { get; set; }
        public int TalksToday { get; set; }
        public Dictionary<Good, double> Inventory { get; set; } = new();
        public Dictionary<string, double> Relationships { get; set; } = new();
        // Optional: saves from before trust/grudge derive trust from
        // relationships and start with no grudges.
        public Dictionary<string, double> Trust { get; set; } = new();
        public Dictionary<string, double> Grudges { get; set; } = new();
        public List<string> Memory { get; set; } = new();
        // Optional so saves written before character depth existed
        // still load with honest defaults (no cellar, no skill yet).
        public double HiddenWheat { get; set; }
        public double Suspicion { get; set; }
        public bool CellarDiscovered { get; set; }
        public double Skill { get; set; }
        // Optional: saves from before household debt load debt-free.
        public double Debt { get; set; }
        public string DebtCreditorId { get; set; } = "";
        public int DebtDueDay { get; set; }
        // Optional: saves from before equipment load with none.
        public string AxeId { get; set; } = "";
        public double AxeDurability { get; set; }
        public string SwordId { get; set; } = "";
        public double SwordDurability { get; set; }
        public bool LeftVillage { get; set; }
        // Optional: saves from before death/imprisonment load alive and free.
        public bool? IsAlive { get; set; }
        public bool IsImprisoned { get; set; }
        public Dictionary<string, double> GoalProgress { get; set; } = new();
        // Optional: saves from before knowledge existed load knowing nothing.
        public List<KnowledgeDto> Knowledge { get; set; } = new();
    }

    private sealed class KnowledgeDto
    {
        public string FactId { get; set; } = "";
        public KnowledgeSource Source { get; set; }
        public double Confidence { get; set; }
        public int LearnedDay { get; set; }
        public string DetailFa { get; set; } = "";
    }

    private sealed class GameEventDto
    {
        public int InstanceId { get; set; }
        public string KindId { get; set; } = "";
        public int Day { get; set; }
        public DayPart Part { get; set; }
        public string LocationId { get; set; } = "square";
        public string ActorId { get; set; } = "";
        public string TargetId { get; set; } = "";
        public List<string> WitnessIds { get; set; } = new();
        public int CauseInstanceId { get; set; }
        public string OutcomeFa { get; set; } = "";
    }

    private sealed class PendingDto
    {
        public int DueDay { get; set; }
        public string KindId { get; set; } = "";
        public int CauseInstanceId { get; set; }
        public string ActorId { get; set; } = "";
        public string TargetId { get; set; } = "";
    }

    private sealed class CommitmentDto
    {
        public string GiverId { get; set; } = "";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public double Target { get; set; }
        public int DeadlineDay { get; set; }
        public double Progress { get; set; }
        public CommitmentStatus Status { get; set; }
        public bool Confronted { get; set; }
    }

    private sealed class SimulationDto
    {
        public int Day { get; set; }
        public uint RngState { get; set; }
        public double BahramReserve { get; set; }
        public int MichaelCalmedUntilDay { get; set; }
        public double CrisisThreshold { get; set; }
        public Dictionary<Good, double> InitialStock { get; set; } = new();
        public Dictionary<Good, double> Produced { get; set; } = new();
        public Dictionary<Good, double> ConvertedIn { get; set; } = new();
        public Dictionary<Good, double> ConvertedOut { get; set; } = new();
        public Dictionary<Good, double> Consumed { get; set; } = new();
        public Dictionary<Good, double> Exported { get; set; } = new();
        public Dictionary<Good, double> Imported { get; set; } = new();
        public double InitialMoney { get; set; }
        public double ExternalIn { get; set; }
        public double ExternalOut { get; set; }
        public double CrisisImported { get; set; }
        public double PlayerBreadBoughtToday { get; set; }
        // Optional: saves from before the forest load with a full forest.
        public double? ForestTrees { get; set; }
        public Dictionary<string, double>? AnimalPopulations { get; set; }
        public string EncounterAnimalId { get; set; } = "";
        public double EncounterHealth { get; set; }
    }

    private sealed class SaveDto
    {
        public int FormatVersion { get; set; }
        // Optional: saves from before random world seeds have no value
        // here and load as the old fixed seed 42.
        public int WorldSeed { get; set; }
        // Optional: saves from before modes existed were played with
        // every choice/dashboard open, so they load as developer saves.
        public GameMode? Mode { get; set; }
        public List<string>? MetPeople { get; set; }
        public int SavedOnDay { get; set; }
        public SimulationDto Simulation { get; set; } = new();
        public PersonDto Player { get; set; } = new();
        public List<PersonDto> People { get; set; } = new();
        public string PlayerLocationId { get; set; } = "square";
        public bool PlayerDown { get; set; }
        public int WorkedOnDay { get; set; }
        public CommitmentDto? Commitment { get; set; }
        public List<string> ActionLog { get; set; } = new();
        public List<string> DoneOnce { get; set; } = new();
        public Dictionary<string, KnownMoneyDto> KnownMoney { get; set; } = new();
        // Optional so saves written before this field existed still load.
        public DayReportDto? LastReport { get; set; }
        // Optional: saves from before the 100-person village and the
        // four parts of the day load with fresh groups in the morning.
        public List<PopulationGroupDto>? Population { get; set; }
        // Optional: saves from before events/knowledge load with none.
        public List<GameEventDto>? Events { get; set; }
        public List<PendingDto>? PendingReactions { get; set; }
        public int NextEventInstanceId { get; set; }
        public DayPart CurrentPart { get; set; } = DayPart.Morning;
        // Optional: saves from before multi-turn dialogue load with none.
        public Dictionary<string, string>? LastDialogueChoices { get; set; }
        // Optional: saves from before role succession load with the
        // original holders and no vacancy counted yet.
        public List<RoleStateDto>? Roles { get; set; }
    }

    private sealed class RoleStateDto
    {
        public Job Job { get; set; }
        public string HolderId { get; set; } = "";
        public int VacantSinceDay { get; set; }
        public int ReadyDay { get; set; }
        public int SuccessorCount { get; set; }
        public double PlayerFund { get; set; }
    }

    private sealed class DayReportDto
    {
        public int Day { get; set; }
        public bool Drought { get; set; }
        public Dictionary<Good, double> Prices { get; set; } = new();
        public Dictionary<Good, double> TotalStocks { get; set; } = new();
        public double BreadRation { get; set; }
        public double PorridgeRation { get; set; }
        public int HungryCount { get; set; }
        public double MeanSatisfaction { get; set; }
        public double MichaelSatisfaction { get; set; }
        public List<string> Events { get; set; } = new();
        public List<string> Scenes { get; set; } = new();
        // Optional: saves from before this field load with the report's
        // event data rebuilt empty, exactly as they did before.
        public List<GameEventDto>? EventData { get; set; }
    }

    private sealed class PopulationGroupDto
    {
        public string Id { get; set; } = "";
        public int Count { get; set; }
        public double Money { get; set; }
        public double Satisfaction { get; set; }
        public double LoyaltyFarhad { get; set; }
        public double LoyaltyMichael { get; set; }
        public double SupportPlayer { get; set; }
        public string LocationId { get; set; } = "square";
        public int HungerStreak { get; set; }
        public double HungerPersonDays { get; set; }
        public double HiredBonusWheat { get; set; }
        public Dictionary<Good, double> Inventory { get; set; } = new();
        public List<string> Memory { get; set; } = new();
        public List<string> KnownFacts { get; set; } = new();
        // Optional cooldowns; old saves load with no group action spent.
        public int LastPlayerFoodDay { get; set; }
        public int LastPlayerPayDay { get; set; }
    }

    private sealed class KnownMoneyDto
    {
        public string Estimate { get; set; } = "";
        public int Day { get; set; }
    }

    private static PersonDto ToDto(Person person) => new()
    {
        Id = person.Id,
        Name = person.Id.StartsWith("successor-") ? person.Name : null,
        Age = person.Id.StartsWith("successor-") ? person.Age : null,
        Job = person.Id.StartsWith("successor-") ? person.Job : null,
        Traits = person.Id.StartsWith("successor-")
            ? [person.Traits.Caution, person.Traits.Greed, person.Traits.Social,
               person.Traits.Risk, person.Traits.Ambition]
            : null,
        Temperament = person.Id.StartsWith("successor-")
            ? [person.Temperament.Pride, person.Temperament.Faith,
               person.Temperament.Strictness, person.Temperament.Idealism,
               person.Temperament.Talkative, person.Temperament.Corruptibility,
               person.Temperament.Loyalty]
            : null,
        DialogueFileId = person.Id.StartsWith("successor-")
            ? person.DialogueFileId : null,
        Money = person.Money,
        Satisfaction = person.Satisfaction,
        Health = person.Health,
        HungerDays = person.HungerDays,
        HungerStreak = person.HungerStreak,
        LocationId = person.LocationId,
        ToolHealth = person.ToolHealth,
        TalkCount = person.TalkCount,
        LastTalkDay = person.LastTalkDay,
        TalksToday = person.TalksToday,
        Inventory = new Dictionary<Good, double>(person.InventoryMutable),
        Relationships = new Dictionary<string, double>(person.RelationshipsMutable),
        Trust = new Dictionary<string, double>(person.TrustMutable),
        Grudges = new Dictionary<string, double>(person.GrudgesMutable),
        Memory = new List<string>(person.MemoryMutable),
        HiddenWheat = person.HiddenWheat,
        Suspicion = person.Suspicion,
        CellarDiscovered = person.CellarDiscovered,
        Skill = person.Skill,
        Debt = person.Debt,
        DebtCreditorId = person.DebtCreditorId,
        DebtDueDay = person.DebtDueDay,
        AxeId = person.AxeId,
        AxeDurability = person.AxeDurability,
        SwordId = person.SwordId,
        SwordDurability = person.SwordDurability,
        LeftVillage = person.LeftVillage,
        IsAlive = person.IsAlive,
        IsImprisoned = person.IsImprisoned,
        GoalProgress = new Dictionary<string, double>(person.GoalProgressMutable),
        Knowledge = person.KnowledgeMutable.Values.Select(k => new KnowledgeDto
        {
            FactId = k.FactId, Source = k.Source, Confidence = k.Confidence,
            LearnedDay = k.LearnedDay, DetailFa = k.DetailFa,
        }).ToList(),
    };

    private static void ApplyDto(Person person, PersonDto dto)
    {
        person.Money = dto.Money;
        person.Satisfaction = dto.Satisfaction;
        person.Health = dto.Health;
        person.HungerDays = dto.HungerDays;
        person.HungerStreak = dto.HungerStreak;
        person.LocationId = dto.LocationId;
        person.ToolHealth = dto.ToolHealth;
        person.TalkCount = dto.TalkCount;
        person.LastTalkDay = dto.LastTalkDay;
        person.TalksToday = dto.TalksToday;
        foreach (Good good in Enum.GetValues<Good>())
            person.InventoryMutable[good] = dto.Inventory.TryGetValue(good, out double value) ? value : 0;
        person.RelationshipsMutable.Clear();
        foreach ((string id, double value) in dto.Relationships)
            person.RelationshipsMutable[id] = value;
        person.TrustMutable.Clear();
        if (dto.Trust is not null)
            foreach ((string id, double value) in dto.Trust)
                person.TrustMutable[id] = value;
        person.GrudgesMutable.Clear();
        if (dto.Grudges is not null)
            foreach ((string id, double value) in dto.Grudges)
                person.GrudgesMutable[id] = value;
        person.MemoryMutable.Clear();
        person.MemoryMutable.AddRange(dto.Memory);
        person.HiddenWheat = dto.HiddenWheat;
        person.Suspicion = dto.Suspicion;
        person.CellarDiscovered = dto.CellarDiscovered;
        person.Skill = dto.Skill;
        person.Debt = dto.Debt;
        person.DebtCreditorId = dto.DebtCreditorId ?? "";
        person.DebtDueDay = dto.DebtDueDay;
        person.AxeId = dto.AxeId ?? "";
        person.AxeDurability = dto.AxeDurability;
        person.SwordId = dto.SwordId ?? "";
        person.SwordDurability = dto.SwordDurability;
        person.LeftVillage = dto.LeftVillage;
        person.IsAlive = dto.IsAlive ?? true;
        person.IsImprisoned = dto.IsImprisoned;
        person.GoalProgressMutable.Clear();
        if (dto.GoalProgress is not null)
            foreach ((string id, double value) in dto.GoalProgress)
                person.GoalProgressMutable[id] = value;
        person.KnowledgeMutable.Clear();
        if (dto.Knowledge is not null)
            foreach (KnowledgeDto k in dto.Knowledge)
                person.KnowledgeMutable[k.FactId] = new KnowledgeEntry(
                    k.FactId, k.Source, k.Confidence, k.LearnedDay, k.DetailFa);
    }

    /// <summary>
    /// The whole save as JSON text — the same open format as
    /// savegame.json. Front-ends without files (the browser) keep this
    /// text in local storage or hand it to the player as a download.
    /// </summary>
    public static string ToJson(GameSession session)
    {
        session.Player.LocationId = session.PlayerLocationId;
        Simulation.Snapshot snapshot = session.Simulation.Capture();
        var dto = new SaveDto
        {
            FormatVersion = FormatVersion,
            WorldSeed = session.WorldSeed,
            Mode = session.Mode,
            MetPeople = session.MetPeople.ToList(),
            SavedOnDay = session.CurrentDay,
            Simulation = new SimulationDto
            {
                Day = snapshot.Day,
                RngState = snapshot.RngState,
                BahramReserve = snapshot.BahramReserve,
                MichaelCalmedUntilDay = snapshot.MichaelCalmedUntilDay,
                CrisisThreshold = snapshot.CrisisThreshold,
                InitialStock = snapshot.InitialStock,
                Produced = snapshot.Produced,
                ConvertedIn = snapshot.ConvertedIn,
                ConvertedOut = snapshot.ConvertedOut,
                Consumed = snapshot.Consumed,
                Exported = snapshot.Exported,
                Imported = snapshot.Imported,
                InitialMoney = snapshot.InitialMoney,
                ExternalIn = snapshot.ExternalIn,
                ExternalOut = snapshot.ExternalOut,
                CrisisImported = snapshot.CrisisImported,
                PlayerBreadBoughtToday = snapshot.PlayerBreadBoughtToday,
                ForestTrees = snapshot.ForestTrees,
                AnimalPopulations = snapshot.AnimalPopulations,
                EncounterAnimalId = snapshot.EncounterAnimalId,
                EncounterHealth = snapshot.EncounterHealth,
            },
            Player = ToDto(session.Player),
            People = session.People.Select(ToDto).ToList(),
            PlayerLocationId = session.PlayerLocationId,
            CurrentPart = session.CurrentPart,
            Population = session.PopulationGroups.Select(g => new PopulationGroupDto
            {
                Id = g.Id,
                Count = g.Count,
                Money = g.Money,
                Satisfaction = g.Satisfaction,
                LoyaltyFarhad = g.LoyaltyFarhad,
                LoyaltyMichael = g.LoyaltyMichael,
                SupportPlayer = g.SupportPlayer,
                LocationId = g.LocationId,
                HungerStreak = g.HungerStreak,
                HungerPersonDays = g.HungerPersonDays,
                HiredBonusWheat = g.HiredBonusWheat,
                Inventory = new Dictionary<Good, double>(g.InventoryMutable),
                Memory = new List<string>(g.MemoryMutable),
                KnownFacts = g.KnownFactsMutable.ToList(),
                LastPlayerFoodDay = g.LastPlayerFoodDay,
                LastPlayerPayDay = g.LastPlayerPayDay,
            }).ToList(),
            Events = snapshot.EventState.Events.Select(e => new GameEventDto
            {
                InstanceId = e.InstanceId, KindId = e.KindId, Day = e.Day,
                Part = e.Part, LocationId = e.LocationId, ActorId = e.ActorId,
                TargetId = e.TargetId, WitnessIds = e.WitnessIds.ToList(),
                CauseInstanceId = e.CauseInstanceId, OutcomeFa = e.OutcomeFa,
            }).ToList(),
            PendingReactions = snapshot.EventState.Pending.Select(r => new PendingDto
            {
                DueDay = r.DueDay, KindId = r.KindId,
                CauseInstanceId = r.CauseInstanceId, ActorId = r.ActorId,
                TargetId = r.TargetId,
            }).ToList(),
            NextEventInstanceId = snapshot.EventState.NextInstanceId,
            PlayerDown = session.PlayerDown,
            WorkedOnDay = session.WorkedOnDay,
            Commitment = session.Commitment is { } c
                ? new CommitmentDto
                {
                    GiverId = c.GiverId,
                    Title = c.Title,
                    Description = c.Description,
                    Target = c.Target,
                    DeadlineDay = c.DeadlineDay,
                    Progress = c.Progress,
                    Status = c.Status,
                    Confronted = c.Confronted,
                }
                : null,
            Roles = session.Simulation.RoleStates.Select(kv => new RoleStateDto
            {
                Job = kv.Key,
                HolderId = kv.Value.HolderId,
                VacantSinceDay = kv.Value.VacantSinceDay,
                ReadyDay = kv.Value.ReadyDay,
                SuccessorCount = kv.Value.SuccessorCount,
                PlayerFund = kv.Value.PlayerFund,
            }).ToList(),
            ActionLog = new List<string>(session.ActionLogMutable),
            LastDialogueChoices = new Dictionary<string, string>(session.LastDialogueChoices),
            DoneOnce = session.DoneOnceKeys.ToList(),
            KnownMoney = session.KnownMoneyMutable.ToDictionary(
                kv => kv.Key,
                kv => new KnownMoneyDto { Estimate = kv.Value.Estimate, Day = kv.Value.Day }),
            LastReport = session.LastReport is { } report
                ? new DayReportDto
                {
                    Day = report.Day,
                    Drought = report.Drought,
                    Prices = new Dictionary<Good, double>(report.Prices),
                    TotalStocks = new Dictionary<Good, double>(report.TotalStocks),
                    BreadRation = report.BreadRation,
                    PorridgeRation = report.PorridgeRation,
                    HungryCount = report.HungryCount,
                    MeanSatisfaction = report.MeanSatisfaction,
                    MichaelSatisfaction = report.MichaelSatisfaction,
                    Events = new List<string>(report.Events),
                    Scenes = new List<string>(report.Scenes),
                    EventData = report.EventData.Select(e => new GameEventDto
                    {
                        InstanceId = e.InstanceId, KindId = e.KindId, Day = e.Day,
                        Part = e.Part, LocationId = e.LocationId, ActorId = e.ActorId,
                        TargetId = e.TargetId, WitnessIds = e.WitnessIds.ToList(),
                        CauseInstanceId = e.CauseInstanceId, OutcomeFa = e.OutcomeFa,
                    }).ToList(),
                }
                : null,
        };
        return JsonSerializer.Serialize(dto, Options);
    }

    public static void Save(GameSession session, string? path = null)
    {
        path ??= PathFor(session.Mode);
        try
        {
            // Write beside the target, then swap in one move: a crash or
            // power cut mid-save must not destroy the previous save.
            string tempPath = path + ".tmp";
            // No BOM: the open JSON should open cleanly in any editor/tool.
            File.WriteAllText(tempPath, ToJson(session),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new SaveGameException($"ذخیره بازی در فایل {path} انجام نشد: {ex.Message}");
        }
    }

    public static GameSession Load(GameMode mode = GameMode.Normal, string? path = null)
    {
        if (path is null)
        {
            path = PathFor(mode);
            if (!File.Exists(path))
            {
                // Saves from before the fixed location sat in the working
                // directory; keep finding those instead of orphaning them.
                // A pre-mode savegame.json is a developer save, so only
                // the developer slot falls back to it.
                string legacy = Path.Combine(Directory.GetCurrentDirectory(),
                    mode == GameMode.Developer ? DefaultFileName : FileNameFor(mode));
                if (File.Exists(legacy)) path = legacy;
                else if (mode == GameMode.Developer && File.Exists(DefaultPath))
                    path = DefaultPath;
            }
        }
        if (!File.Exists(path))
            throw new SaveGameException(
                $"فایل ذخیره پیدا نشد: {path} — اول یک بازی را از منو ذخیره کن، بعد ادامه بده.");
        string json;
        try
        {
            json = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SaveGameException($"فایل ذخیره {path} خوانده نشد: {ex.Message}");
        }
        return FromJson(json, path);
    }

    /// <summary>
    /// Loads a save from JSON text (browser local storage, an uploaded
    /// savegame.json). Same format and same checks as the file route;
    /// <paramref name="sourceName"/> only names the source in messages.
    /// </summary>
    public static GameSession FromJson(string json, string sourceName = "ذخیره بازی")
    {
        SaveDto dto;
        try
        {
            dto = JsonSerializer.Deserialize<SaveDto>(json, Options)
                  ?? throw new SaveGameException($"{sourceName} خالی یا خراب است.");
        }
        catch (JsonException ex)
        {
            throw new SaveGameException(
                $"{sourceName} خراب است و خوانده نشد ({ex.Message}). " +
                "اگر دستی ویرایشش کرده‌ای، قالب JSON را بررسی کن یا بازی تازه شروع کن.");
        }
        if (dto.FormatVersion != FormatVersion)
            throw new SaveGameException(
                $"نسخه قالب ذخیره {dto.FormatVersion} است و این نسخه بازی قالب {FormatVersion} را می‌خواند.");

        var player = new Person("player", "تو", 25, Job.Player, new Traits(50, 30, 60, 50, 50));
        int worldSeed = dto.WorldSeed > 0 ? dto.WorldSeed : Simulation.DefaultSeed;
        var simulation = new Simulation(droughtScenario: true, seed: worldSeed, player: player);
        FillMissingGoods(dto);
        Validate(dto, sourceName, simulation);
        // Successors are not in the fixed cast: rebuild them from
        // the identity stored in the save before applying state.
        foreach (PersonDto personDto in dto.People)
        {
            if (simulation.People.Any(p => p.Id == personDto.Id)) continue;
            int[] t = personDto.Traits!;
            int[] m = personDto.Temperament!;
            var successor = new Person(personDto.Id, personDto.Name!,
                personDto.Age!.Value, personDto.Job!.Value,
                new Traits(t[0], t[1], t[2], t[3], t[4]))
            {
                Temperament = new Temperament(m[0], m[1], m[2], m[3], m[4], m[5], m[6]),
                DialogueFileId = personDto.DialogueFileId!,
                GoalIds = personDto.Job == Job.Baker
                    ? ["keep-bakery", "learn-baking", "feed-family"]
                    : ["keep-smithy", "learn-smithing", "feed-family"],
                NeedIds = personDto.Job == Job.Baker
                    ? ["food", "wheat", "fuel"] : ["food", "iron", "fuel"],
                HouseholdMouths = 2,
            };
            simulation.RestoreSuccessor(successor);
        }
        ApplyDto(player, dto.Player);
        foreach (PersonDto personDto in dto.People)
        {
            Person? person = simulation.People.FirstOrDefault(p => p.Id == personDto.Id);
            if (person is null)
                throw new SaveGameException(
                    $"در فایل ذخیره شخصیتی با شناسه {personDto.Id} هست که در این نسخه بازی نیست.");
            ApplyDto(person, personDto);
        }
        // Saves from before succession: the original masters keep
        // full craft instead of suddenly baking like beginners.
        foreach (string masterId in new[] { "yusuf", "davud" })
        {
            Person master = simulation.PersonById(masterId);
            master.GoalProgressMutable.TryAdd("role-mastery", 30);
        }
        SimulationDto sim = dto.Simulation;
        if (dto.Population is null)
        {
            // Migration from a pre-population save: the fresh groups
            // enter with their starting stock and money, so the ledger
            // counters grow by exactly that much and stay balanced.
            foreach (PopulationGroup group in simulation.Population.Groups)
            {
                foreach (Good good in Enum.GetValues<Good>())
                    sim.InitialStock[good] += group.InventoryMutable[good];
                sim.InitialMoney += group.Money;
            }
            if (sim.CrisisThreshold <= 40) sim.CrisisThreshold = 190;
        }
        else
        {
            foreach (PopulationGroupDto groupDto in dto.Population)
            {
                PopulationGroup group = simulation.Population.Group(groupDto.Id);
                group.Count = groupDto.Count;
                group.Money = groupDto.Money;
                group.Satisfaction = groupDto.Satisfaction;
                group.LoyaltyFarhad = groupDto.LoyaltyFarhad;
                group.LoyaltyMichael = groupDto.LoyaltyMichael;
                group.SupportPlayer = groupDto.SupportPlayer;
                group.LocationId = groupDto.LocationId;
                group.HungerStreak = groupDto.HungerStreak;
                group.HungerPersonDays = groupDto.HungerPersonDays;
                group.HiredBonusWheat = groupDto.HiredBonusWheat;
                foreach (Good good in Enum.GetValues<Good>())
                    group.InventoryMutable[good] =
                        groupDto.Inventory.TryGetValue(good, out double value) ? value : 0;
                group.MemoryMutable.Clear();
                group.MemoryMutable.AddRange(groupDto.Memory);
                group.KnownFactsMutable.Clear();
                if (groupDto.KnownFacts is not null)
                    foreach (string fact in groupDto.KnownFacts)
                        group.KnownFactsMutable.Add(fact);
                group.LastPlayerFoodDay = groupDto.LastPlayerFoodDay;
                group.LastPlayerPayDay = groupDto.LastPlayerPayDay;
            }
        }
        simulation.Restore(new Simulation.Snapshot
        {
            Day = sim.Day,
            RngState = sim.RngState,
            BahramReserve = sim.BahramReserve,
            MichaelCalmedUntilDay = sim.MichaelCalmedUntilDay,
            CrisisThreshold = sim.CrisisThreshold,
            InitialStock = sim.InitialStock,
            Produced = sim.Produced,
            ConvertedIn = sim.ConvertedIn,
            ConvertedOut = sim.ConvertedOut,
            Consumed = sim.Consumed,
            Exported = sim.Exported,
            Imported = sim.Imported,
            InitialMoney = sim.InitialMoney,
            ExternalIn = sim.ExternalIn,
            ExternalOut = sim.ExternalOut,
            CrisisImported = sim.CrisisImported,
            PlayerBreadBoughtToday = sim.PlayerBreadBoughtToday,
            ForestTrees = sim.ForestTrees ?? 400,
            AnimalPopulations = sim.AnimalPopulations ?? new(),
            EncounterAnimalId = sim.EncounterAnimalId ?? "",
            EncounterHealth = sim.EncounterHealth,
            Roles = (dto.Roles ?? [])
                .Where(r => r.Job is Job.Baker or Job.Blacksmith)
                .ToDictionary(r => r.Job, r => new Simulation.RoleState
                {
                    HolderId = r.HolderId,
                    VacantSinceDay = r.VacantSinceDay,
                    ReadyDay = r.ReadyDay,
                    SuccessorCount = r.SuccessorCount,
                    PlayerFund = r.PlayerFund,
                }),
            EventState = new EventSystem.Snapshot
            {
                Events = (dto.Events ?? []).Select(e => new GameEvent(
                    e.InstanceId, e.KindId, e.Day, e.Part, e.LocationId,
                    e.ActorId, e.TargetId, e.WitnessIds, e.CauseInstanceId,
                    e.OutcomeFa)).ToList(),
                Pending = (dto.PendingReactions ?? []).Select(r =>
                    new PendingReaction(r.DueDay, r.KindId, r.CauseInstanceId,
                        r.ActorId, r.TargetId)).ToList(),
                NextInstanceId = Math.Max(1, dto.NextEventInstanceId),
            },
        });

        GameMode mode = dto.Mode ?? GameMode.Developer;
        GameSession session = GameSession.Restore(simulation, player, mode);
        if (dto.MetPeople is null)
        {
            foreach (Person person in session.People)
                session.MetPeopleMutable.Add(person.Id);
        }
        else
        {
            foreach (string id in dto.MetPeople)
                if (session.People.Any(p => p.Id == id))
                    session.MetPeopleMutable.Add(id);
        }
        session.PlayerLocationId = dto.PlayerLocationId;
        session.CurrentPart = dto.CurrentPart;
        simulation.AssignLocations(session.CurrentDay,
            drought: session.CurrentDay is >= 31 and <= 60, session.CurrentPart);
        player.LocationId = dto.PlayerLocationId;
        session.PlayerDown = dto.PlayerDown;
        if (dto.LastReport is { } r)
            session.LastReport = new DayReport(
                r.Day, r.Drought, r.Prices, r.TotalStocks, r.BreadRation,
                r.PorridgeRation, r.HungryCount, r.MeanSatisfaction,
                r.MichaelSatisfaction, r.Events,
                r.Scenes is { Count: > 0 } ? r.Scenes
                    : SceneSystem.FromDay(r.Day, r.Drought,
                        r.BreadRation + r.PorridgeRation, r.HungryCount, r.Events))
            {
                EventData = (r.EventData ?? []).Select(e => new GameEvent(
                    e.InstanceId, e.KindId, e.Day, e.Part, e.LocationId,
                    e.ActorId, e.TargetId, e.WitnessIds, e.CauseInstanceId,
                    e.OutcomeFa)).ToList(),
            };
        session.WorkedOnDay = dto.WorkedOnDay;
        if (dto.Commitment is { } c)
        {
            session.Commitment = new Commitment
            {
                GiverId = c.GiverId,
                Title = c.Title,
                Description = c.Description,
                Target = c.Target,
                DeadlineDay = c.DeadlineDay,
                Progress = c.Progress,
                Status = c.Status,
                Confronted = c.Confronted,
            };
        }
        session.ActionLogMutable.AddRange(dto.ActionLog);
        foreach (string key in dto.DoneOnce) session.MarkDone(key);
        if (dto.LastDialogueChoices is not null)
            foreach ((string npcId, string text) in dto.LastDialogueChoices)
                session.LastDialogueChoicesMutable[npcId] = text;
        foreach ((string id, KnownMoneyDto known) in dto.KnownMoney)
            session.KnownMoneyMutable[id] = (known.Estimate, known.Day);
        Dialogue.ValidateContent(session);
        session.Log("بازی ذخیره‌شده ادامه پیدا کرد.");
        return session;
    }

    /// <summary>
    /// A hand-edited or half-written save must fail here with a plain
    /// Persian explanation, not load as a half-empty world and crash
    /// later (unknown place, missing villager, broken ledger...).
    /// Only structure and sanity are checked; the numbers themselves
    /// stay the player's to edit in the open JSON.
    /// </summary>
    /// <summary>Saves from before a good existed (wood) load with zero
    /// of it everywhere instead of failing as corrupt.</summary>
    private static void FillMissingGoods(SaveDto dto)
    {
        void Fill(Dictionary<Good, double>? dict)
        {
            if (dict is null) return;
            foreach (Good good in Enum.GetValues<Good>())
                dict.TryAdd(good, 0);
        }
        if (dto.Simulation is { } sim)
        {
            Fill(sim.InitialStock); Fill(sim.Produced);
            Fill(sim.ConvertedIn); Fill(sim.ConvertedOut);
            Fill(sim.Consumed); Fill(sim.Exported); Fill(sim.Imported);
        }
        Fill(dto.Player?.Inventory);
        if (dto.People is not null)
            foreach (PersonDto person in dto.People) Fill(person.Inventory);
        if (dto.Population is not null)
            foreach (PopulationGroupDto group in dto.Population) Fill(group.Inventory);
        Fill(dto.LastReport?.Prices);
        Fill(dto.LastReport?.TotalStocks);
    }

    private static void Validate(SaveDto dto, string path, Simulation simulation)
    {
        SaveGameException Bad(string reason) => new(
            $"فایل ذخیره {path} خراب است: {reason}. " +
            "اگر دستی ویرایشش کرده‌ای، آن را اصلاح کن یا بازی تازه شروع کن.");
        void Require(bool ok, string reason)
        {
            if (!ok) throw Bad(reason);
        }
        bool GoodsComplete(Dictionary<Good, double>? dict) =>
            dict is not null && Enum.GetValues<Good>().All(dict.ContainsKey)
            && dict.Values.All(double.IsFinite);
        bool KnownLocation(string? id) => Locations.All.Any(l => l.Id == id);

        SimulationDto sim = dto.Simulation ?? throw Bad("بخش Simulation نیست");
        PersonDto playerDto = dto.Player ?? throw Bad("بخش Player نیست");
        List<PersonDto> people = dto.People ?? throw Bad("بخش People نیست");
        Require(dto.ActionLog is not null && dto.ActionLog.All(e => e is not null),
            "بخش ActionLog نیست یا خالیِ خراب دارد");
        Require(dto.LastDialogueChoices is null
                || dto.LastDialogueChoices.All(kv => kv.Key is not null && kv.Value is not null),
            "حرف قبلی گفتگوها درست نیست");
        Require(dto.DoneOnce is not null && dto.DoneOnce.All(e => e is not null),
            "بخش DoneOnce نیست یا خالیِ خراب دارد");
        Dictionary<string, KnownMoneyDto> knownMoney =
            dto.KnownMoney ?? throw Bad("بخش KnownMoney نیست");
        Require(dto.WorldSeed >= 0, "بذر جهان (WorldSeed) درست نیست");
        Require(dto.Mode is null || Enum.IsDefined(dto.Mode.Value),
            "حالت بازی (Mode) درست نیست");
        Require(dto.MetPeople is null || dto.MetPeople.All(id => id is not null),
            "فهرست آدم‌های دیده‌شده (MetPeople) درست نیست");
        Require(dto.SavedOnDay >= 1, "روز ذخیره (SavedOnDay) درست نیست");
        Require(sim.Day >= 0 && dto.SavedOnDay == sim.Day + 1,
            "روز شبیه‌سازی با روز ذخیره نمی‌خواند");
        Require(dto.WorkedOnDay >= 0 && dto.WorkedOnDay <= dto.SavedOnDay,
            "روز کار روزانه (WorkedOnDay) درست نیست");
        Require(KnownLocation(dto.PlayerLocationId),
            $"مکان بازیکن («{dto.PlayerLocationId}») در روستا نیست");
        Require(GoodsComplete(sim.InitialStock) && GoodsComplete(sim.Produced)
                && GoodsComplete(sim.ConvertedIn) && GoodsComplete(sim.ConvertedOut)
                && GoodsComplete(sim.Consumed) && GoodsComplete(sim.Exported)
                && GoodsComplete(sim.Imported),
            "دفتر کالای شبیه‌سازی کامل نیست");
        Require(sim.RngState != 0,
            "وضعیت تصادفی جهان (RngState) صفر است و جهان را منجمد می‌کند");
        Require(double.IsFinite(sim.BahramReserve) && double.IsFinite(sim.CrisisThreshold)
                && double.IsFinite(sim.InitialMoney) && double.IsFinite(sim.ExternalIn)
                && double.IsFinite(sim.ExternalOut) && double.IsFinite(sim.CrisisImported)
                && double.IsFinite(sim.PlayerBreadBoughtToday) && sim.PlayerBreadBoughtToday >= 0
                && sim.MichaelCalmedUntilDay >= 0,
            "عددهای شبیه‌سازی درست نیستند");

        var peopleIds = simulation.People.Select(p => p.Id).ToHashSet();
        // Successors promoted from the background population carry
        // their identity in the save; they are real extra people,
        // not corruption. Anything else unknown is still rejected.
        var successorIds = (dto.People ?? [])
            .Where(p => p is not null && p.Id is not null
                        && p.Id.StartsWith("successor-")
                        && !peopleIds.Contains(p.Id))
            .Select(p => p.Id).ToHashSet();
        var knownIds = new HashSet<string>(peopleIds) { "player" };
        knownIds.UnionWith(successorIds);

        void ValidatePerson(PersonDto? person, string who)
        {
            if (person is null) throw Bad($"اطلاعات {who} نیست");
            Require(KnownLocation(person.LocationId),
                $"مکان {who} («{person.LocationId}») در روستا نیست");
            Require(double.IsFinite(person.Money) && person.Money >= -1e-9
                    && double.IsFinite(person.Satisfaction) && double.IsFinite(person.Health)
                    && double.IsFinite(person.ToolHealth),
                $"عددهای {who} (پول/رضایت/سلامت) درست نیستند");
            Require(person.HungerDays >= 0 && person.HungerStreak >= 0
                    && person.TalkCount >= 0 && person.TalksToday >= 0
                    && person.LastTalkDay >= 0 && person.LastTalkDay <= dto.SavedOnDay,
                $"شمارنده‌های {who} (گرسنگی/گفتگو) درست نیستند");
            Require(GoodsComplete(person.Inventory)
                    && person.Inventory.Values.All(v => v >= -1e-9),
                $"موجودی کالای {who} کامل نیست یا منفی است");
            Require(person.Relationships is not null
                    && person.Relationships.All(kv => knownIds.Contains(kv.Key)
                                                       && double.IsFinite(kv.Value)),
                $"رابطه‌های {who} درست نیستند");
            Require((person.Trust is null || person.Trust.All(kv =>
                        knownIds.Contains(kv.Key) && double.IsFinite(kv.Value)))
                    && (person.Grudges is null || person.Grudges.All(kv =>
                        knownIds.Contains(kv.Key) && double.IsFinite(kv.Value)
                        && kv.Value >= -1e-9)),
                $"اعتماد و کینه‌های {who} درست نیستند");
            Require(person.Memory is not null && person.Memory.All(m => m is not null),
                $"خاطره‌های {who} درست نیستند");
            Require(person.Knowledge is null || person.Knowledge.All(k =>
                        k is not null && !string.IsNullOrEmpty(k.FactId)
                        && Enum.IsDefined(k.Source)
                        && double.IsFinite(k.Confidence)
                        && k.Confidence is >= 0 and <= 1
                        && k.LearnedDay >= 0 && k.DetailFa is not null),
                $"دانش {who} درست نیست");
            Require(double.IsFinite(person.HiddenWheat) && person.HiddenWheat >= -1e-9
                    && double.IsFinite(person.Suspicion)
                    && person.Suspicion is >= -1e-9 and <= 1 + 1e-9
                    && double.IsFinite(person.Skill) && person.Skill >= -1e-9
                    && double.IsFinite(person.Debt) && person.Debt >= -1e-9
                    && person.DebtDueDay >= 0
                    && (person.GoalProgress is null
                        || person.GoalProgress.All(kv => kv.Key is not null
                                                         && double.IsFinite(kv.Value))),
                $"وضعیت شخصی {who} (گندم پنهان/مهارت/هدف‌ها) درست نیست");
        }

        Require(playerDto.Id == "player", "شناسه بازیکن (Player.Id) باید player باشد");
        ValidatePerson(playerDto, "بازیکن");

        Require(people.All(p => p is not null), "در فهرست مردم جای خالی هست");
        var expectedIds = new HashSet<string>(peopleIds);
        expectedIds.UnionWith(successorIds);
        Require(people.Count == expectedIds.Count
                && people.Select(p => p.Id).ToHashSet().SetEquals(expectedIds),
            "فهرست مردم کامل نیست؛ هر ۱۳ شخصیت و جانشین‌هایشان باید دقیقاً یک بار باشند");
        foreach (PersonDto person in people)
        {
            ValidatePerson(person, $"شخصیت {person.Id}");
            if (successorIds.Contains(person.Id))
                Require(!string.IsNullOrEmpty(person.Name)
                        && person.Age is >= 16 and <= 90
                        && person.Job is Job.Baker or Job.Blacksmith
                        && person.Traits is { Length: 5 }
                        && person.Traits.All(v => v is >= 0 and <= 100)
                        && person.Temperament is { Length: 7 }
                        && person.Temperament.All(v => v is >= 0 and <= 100)
                        && person.DialogueFileId is "successor-baker" or "successor-blacksmith",
                    $"هویت جانشین «{person.Id}» کامل نیست");
        }
        Require(dto.Roles is null || dto.Roles.All(r => r is not null
                    && r.Job is Job.Baker or Job.Blacksmith
                    && knownIds.Contains(r.HolderId)
                    && r.VacantSinceDay >= 0 && r.ReadyDay >= 0
                    && r.SuccessorCount >= 0
                    && double.IsFinite(r.PlayerFund) && r.PlayerFund >= 0),
            "وضعیت جانشینی نقش‌ها (Roles) درست نیست");

        if (dto.Commitment is { } commitment)
        {
            Require(knownIds.Contains(commitment.GiverId),
                $"تعهددهنده («{commitment.GiverId}») در این نسخه بازی نیست");
            Require(Enum.IsDefined(commitment.Status), "وضعیت تعهد (Status) شناخته نشد");
            Require(double.IsFinite(commitment.Target) && commitment.Target > 0
                    && double.IsFinite(commitment.Progress) && commitment.Progress >= 0
                    && commitment.DeadlineDay >= 1,
                "عددهای تعهد (هدف/پیشرفت/مهلت) درست نیستند");
            Require(commitment.Title is not null && commitment.Description is not null,
                "عنوان یا توضیح تعهد نیست");
        }

        foreach ((string id, KnownMoneyDto known) in knownMoney)
        {
            if (known is null || !knownIds.Contains(id)
                || string.IsNullOrEmpty(known.Estimate)
                || known.Day < 1 || known.Day > dto.SavedOnDay)
                throw Bad($"تحقیق پول برای «{id}» درست نیست");
        }

        Require(Enum.IsDefined(dto.CurrentPart), "بخش روز (CurrentPart) شناخته نشد");
        Require(dto.Events is null || dto.Events.All(e =>
                    e is not null && e.InstanceId >= 1
                    && !string.IsNullOrEmpty(e.KindId)
                    && e.Day >= 1 && Enum.IsDefined(e.Part)
                    && KnownLocation(e.LocationId)
                    && e.WitnessIds is not null && e.OutcomeFa is not null),
            "رویدادهای ذخیره درست نیستند");
        Require(dto.Events is null
                || dto.Events.Select(e => e.InstanceId).Distinct().Count()
                   == dto.Events.Count,
            "شناسه رویدادهای ذخیره تکراری است");
        // Old saves from before events carry 0 here and no events;
        // they still load. With events present, the next id must be
        // strictly ahead of every recorded one.
        Require(dto.NextEventInstanceId >= 0
                && (dto.Events is null || dto.Events.Count == 0
                    || dto.NextEventInstanceId > dto.Events.Max(e => e.InstanceId)),
            "شناسه رویداد بعدی (NextEventInstanceId) از رویدادهای ذخیره جلوتر نیست");
        Require(dto.PendingReactions is null || dto.PendingReactions.All(r =>
                    r is not null && r.DueDay >= 1
                    && !string.IsNullOrEmpty(r.KindId)),
            "واکنش‌های معلق ذخیره درست نیستند");
        if (dto.Population is not null)
        {
            var groupIds = simulation.Population.Groups.Select(g => g.Id).ToHashSet();
            Require(dto.Population.All(g => g is not null)
                    && dto.Population.Count == groupIds.Count
                    && dto.Population.Select(g => g.Id).ToHashSet().SetEquals(groupIds),
                "فهرست گروه‌های جمعیت کامل نیست");
            foreach (PopulationGroupDto group in dto.Population)
                Require(group.Count > 0 && KnownLocation(group.LocationId)
                        && double.IsFinite(group.Money) && group.Money >= -1e-9
                        && double.IsFinite(group.Satisfaction)
                        && double.IsFinite(group.LoyaltyFarhad)
                        && double.IsFinite(group.LoyaltyMichael)
                        && double.IsFinite(group.SupportPlayer)
                        && group.HungerStreak >= 0
                        && group.LastPlayerFoodDay >= 0 && group.LastPlayerPayDay >= 0
                        && double.IsFinite(group.HungerPersonDays) && group.HungerPersonDays >= 0
                        && double.IsFinite(group.HiredBonusWheat) && group.HiredBonusWheat >= 0
                        && GoodsComplete(group.Inventory)
                        && group.Inventory.Values.All(v => v >= -1e-9)
                        && group.Memory is not null && group.Memory.All(m => m is not null),
                    $"وضعیت گروه جمعیتی «{group.Id}» درست نیست");
        }

        if (dto.LastReport is { } report)
            Require(report.Day >= 1 && report.Day <= sim.Day
                    && GoodsComplete(report.Prices) && GoodsComplete(report.TotalStocks)
                    && report.Events is not null && report.Events.All(e => e is not null)
                    && (report.Scenes is null || report.Scenes.All(e => e is not null))
                    && (report.EventData is null || report.EventData.All(e =>
                        e is not null && e.InstanceId >= 1
                        && !string.IsNullOrEmpty(e.KindId)
                        && e.Day >= 1 && Enum.IsDefined(e.Part)
                        && KnownLocation(e.LocationId)
                        && e.WitnessIds is not null && e.OutcomeFa is not null))
                    && report.HungryCount >= 0
                    && double.IsFinite(report.BreadRation) && double.IsFinite(report.PorridgeRation)
                    && double.IsFinite(report.MeanSatisfaction)
                    && double.IsFinite(report.MichaelSatisfaction),
                "گزارش روز قبل (LastReport) درست نیست");
    }
}
