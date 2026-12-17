namespace TextGame.Core;

public enum CommitmentStatus
{
    Active,
    Done,
    Failed,
}

/// <summary>
/// One simple, trackable promise the player made to a villager.
/// It is checked as days pass, so its result is seen in the future,
/// not only in the conversation where it was made.
/// </summary>
public sealed class Commitment
{
    public required string GiverId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required double Target { get; init; }
    public required int DeadlineDay { get; init; }
    public double Progress { get; set; }
    public CommitmentStatus Status { get; set; } = CommitmentStatus.Active;
}

/// <summary>
/// One play session: the player inside the living village.
/// The simulation keeps running by its own rules; the player observes,
/// talks, trades and advances days. UI-independent: a console, web or
/// desktop front-end can all drive the same session.
/// </summary>
public sealed class GameSession
{
    private readonly Simulation _simulation;

    private GameSession(Simulation simulation, Person player)
    {
        _simulation = simulation;
        Player = player;
    }

    public Person Player { get; }

    /// <summary>Current morning the player is acting in (1-based).</summary>
    public int CurrentDay => _simulation.Day + 1;

    public IReadOnlyList<Person> People => _simulation.People;
    public IReadOnlyDictionary<Good, double> Prices => _simulation.CurrentPrices;
    public DayReport? LastReport { get; private set; }
    public Commitment? Commitment { get; private set; }

    /// <summary>Everything the player did, in order, including being ignored.</summary>
    public List<string> ActionLog { get; } = new();

    internal Simulation Simulation => _simulation;

    // One-time decisions (supporting Michael, compensating Bahram, funding
    // the crisis reserve) cannot be farmed by repeating the same talk.
    private readonly HashSet<string> _doneOnce = new();
    internal bool HasDone(string key) => _doneOnce.Contains(key);
    internal void MarkDone(string key) => _doneOnce.Add(key);

    /// <summary>
    /// Starts a new game in the village. The drought scenario timeline is
    /// used (calm, drought on days 31-60, recovery), so the player can see
    /// the village change and feel the effect of earlier decisions.
    /// </summary>
    public static GameSession NewGame()
    {
        var player = new Person("player", "تو", 25, Job.Player, new Traits(50, 30, 60, 50, 50))
        {
            Money = 40,
            Satisfaction = 70,
        };
        player.Inventory[Good.Bread] = 2;
        var session = new GameSession(new Simulation(droughtScenario: true, player: player), player);
        // Fail early, with a clear Persian message, if a dialogue file
        // is missing or broken — not halfway through a conversation.
        Dialogue.ValidateContent(session);
        Dialogue.StoryText(session, "ورود"); // diary entry, from content/story/intro.txt
        return session;
    }

    public string PhaseLabel => CurrentDay switch
    {
        <= 30 => "روزهای آرام",
        <= 60 => "خشکسالی",
        <= 75 => "بهبود بعد از خشکسالی",
        _ => "روزهای عادی",
    };

    public double Stock(Good good) => _simulation.TotalStockOf(good);
    public double MeanSatisfaction => People.Average(p => p.Satisfaction);
    public Person PersonById(string id) => _simulation.PersonById(id);

    internal void Log(string entry) => ActionLog.Add($"روز {CurrentDay}: {entry}");

    /// <summary>Buys bread from the baker; the market really feels it.</summary>
    public string BuyBread(double quantity)
    {
        if (!_simulation.TryPlayerBuyBread(quantity, out double cost, out string failure))
        {
            Log($"خواستی {quantity:0.0} نان بخری، نشد: {failure}");
            return failure;
        }

        string result = $"{quantity:0.0} نان از یوسف خریدی و {cost:0.00} سکه دادی. " +
                        $"حالا {Player.Money:0.00} سکه و {Player.Inventory[Good.Bread]:0.0} نان داری.";
        Log($"از یوسف {quantity:0.0} نان خریدی ({cost:0.00} سکه).");

        if (Commitment is { Status: CommitmentStatus.Active } commitment)
        {
            commitment.Progress += quantity;
            result += "\n" + Dialogue.CommitmentProgress(this, commitment);
            if (commitment.Progress >= commitment.Target)
                result += "\n" + CompleteCommitment(commitment);
        }
        return result;
    }

    internal void StartCommitment(Commitment commitment)
    {
        Commitment = commitment;
        Log($"تعهد دادی: {commitment.Title} (تا پایان روز {commitment.DeadlineDay}).");
    }

    // The words and effects of finishing/failing a promise live in the
    // giver's dialogue file ([قول-انجام-شد] / [قول-انجام-نشد]).
    private string CompleteCommitment(Commitment commitment)
    {
        commitment.Status = CommitmentStatus.Done;
        return Dialogue.CommitmentDone(this, commitment);
    }

    /// <summary>
    /// Advances the world by one day: the player eats, the village lives
    /// by its own rules, and promises are checked against their deadline.
    /// </summary>
    public (DayReport Report, IReadOnlyList<string> Notes) AdvanceDay()
    {
        var notes = new List<string>();

        if (_simulation.PlayerEatBread())
        {
            Player.Health = Math.Clamp(Player.Health + 1, 0, 100);
            notes.Add(Dialogue.StoryText(this, "نان-خوردی"));
        }
        else
        {
            Player.HungerDays++;
            Player.Health = Math.Clamp(Player.Health - 3, 0, 100);
            notes.Add(Dialogue.StoryText(this, "گرسنه-خوابیدی"));
        }

        DayReport report = _simulation.StepDay();
        LastReport = report;

        if (Commitment is { Status: CommitmentStatus.Active } commitment &&
            report.Day >= commitment.DeadlineDay)
        {
            commitment.Status = CommitmentStatus.Failed;
            notes.Add(Dialogue.CommitmentFailed(this, commitment, report.Day));
        }

        Log($"روز {report.Day} گذشت؛ جیره نان روستا {report.BreadRation:0.00} و رضایت میانگین {report.MeanSatisfaction:0.0} بود.");
        return (report, notes);
    }
}
