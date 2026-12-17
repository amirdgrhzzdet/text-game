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

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class PersonDto
    {
        public string Id { get; set; } = "";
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
        public List<string> Memory { get; set; } = new();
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
    }

    private sealed class SaveDto
    {
        public int FormatVersion { get; set; }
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
    }

    private sealed class KnownMoneyDto
    {
        public string Estimate { get; set; } = "";
        public int Day { get; set; }
    }

    private static PersonDto ToDto(Person person) => new()
    {
        Id = person.Id,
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
        Inventory = new Dictionary<Good, double>(person.Inventory),
        Relationships = new Dictionary<string, double>(person.Relationships),
        Memory = new List<string>(person.Memory),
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
            person.Inventory[good] = dto.Inventory.TryGetValue(good, out double value) ? value : 0;
        person.Relationships.Clear();
        foreach ((string id, double value) in dto.Relationships)
            person.Relationships[id] = value;
        person.Memory.Clear();
        person.Memory.AddRange(dto.Memory);
    }

    public static void Save(GameSession session, string path = DefaultFileName)
    {
        Simulation.Snapshot snapshot = session.Simulation.Capture();
        var dto = new SaveDto
        {
            FormatVersion = FormatVersion,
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
            },
            Player = ToDto(session.Player),
            People = session.People.Select(ToDto).ToList(),
            PlayerLocationId = session.PlayerLocationId,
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
            ActionLog = new List<string>(session.ActionLog),
            DoneOnce = session.DoneOnceKeys.ToList(),
            KnownMoney = session.KnownMoney.ToDictionary(
                kv => kv.Key,
                kv => new KnownMoneyDto { Estimate = kv.Value.Estimate, Day = kv.Value.Day }),
        };
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(dto, Options), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SaveGameException($"ذخیره بازی در فایل {path} انجام نشد: {ex.Message}");
        }
    }

    public static GameSession Load(string path = DefaultFileName)
    {
        if (!File.Exists(path))
            throw new SaveGameException(
                $"فایل ذخیره پیدا نشد: {path} — اول یک بازی را ذخیره کن، بعد ادامه بده.");
        SaveDto dto;
        try
        {
            dto = JsonSerializer.Deserialize<SaveDto>(File.ReadAllText(path, Encoding.UTF8), Options)
                  ?? throw new SaveGameException($"فایل ذخیره {path} خالی یا خراب است.");
        }
        catch (JsonException ex)
        {
            throw new SaveGameException(
                $"فایل ذخیره {path} خراب است و خوانده نشد ({ex.Message}). " +
                "اگر دستی ویرایشش کرده‌ای، قالب JSON را بررسی کن یا بازی تازه شروع کن.");
        }
        if (dto.FormatVersion != FormatVersion)
            throw new SaveGameException(
                $"نسخه قالب فایل ذخیره {dto.FormatVersion} است و این نسخه بازی قالب {FormatVersion} را می‌خواند.");

        var player = new Person("player", "تو", 25, Job.Player, new Traits(50, 30, 60, 50, 50));
        ApplyDto(player, dto.Player);
        var simulation = new Simulation(droughtScenario: true, player: player);
        foreach (PersonDto personDto in dto.People)
        {
            Person? person = simulation.People.FirstOrDefault(p => p.Id == personDto.Id);
            if (person is null)
                throw new SaveGameException(
                    $"در فایل ذخیره شخصیتی با شناسه {personDto.Id} هست که در این نسخه بازی نیست.");
            ApplyDto(person, personDto);
        }
        SimulationDto sim = dto.Simulation;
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
        });

        GameSession session = GameSession.Restore(simulation, player);
        session.PlayerLocationId = dto.PlayerLocationId;
        session.PlayerDown = dto.PlayerDown;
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
        session.ActionLog.AddRange(dto.ActionLog);
        foreach (string key in dto.DoneOnce) session.MarkDone(key);
        foreach ((string id, KnownMoneyDto known) in dto.KnownMoney)
            session.KnownMoney[id] = (known.Estimate, known.Day);
        Dialogue.ValidateContent(session);
        session.Log("بازی ذخیره‌شده ادامه پیدا کرد.");
        return session;
    }
}
