namespace TextGame.Core;

/// <summary>How a person came to know a fact. Memory is what they lived;
/// knowledge is what they have actually seen or heard — the two are kept
/// apart so a secret stays secret until somebody witnesses or repeats it.</summary>
public enum KnowledgeSource
{
    Witnessed,
    Told,
    Rumor,
    Suspected,
}

/// <summary>One fact a person knows, with how sure they are (0-1).</summary>
public sealed record KnowledgeEntry(
    string FactId,
    KnowledgeSource Source,
    double Confidence,
    int LearnedDay,
    string DetailFa);

/// <summary>
/// One thing that happened in the world, as data: stable kind id, day and
/// part of day, place, actor, target, witnesses, the event that caused it
/// and its outcome. Scenes and chain reactions read this record; nobody
/// has to parse a Persian sentence to find out what happened.
/// </summary>
public sealed record GameEvent(
    int InstanceId,
    string KindId,
    int Day,
    DayPart Part,
    string LocationId,
    string ActorId,
    string TargetId,
    IReadOnlyList<string> WitnessIds,
    int CauseInstanceId,
    string OutcomeFa);

/// <summary>A reaction scheduled for a later day: events beget events,
/// but not instantly and never for certain.</summary>
public sealed record PendingReaction(
    int DueDay,
    string KindId,
    int CauseInstanceId,
    string ActorId,
    string TargetId);

/// <summary>
/// Owner of events and knowledge. It records what happened, who saw it,
/// who has heard of it and which reactions are still pending. It does not
/// decide outcomes itself — Simulation's chain rules do, reading who
/// knows what from here. A fact nobody witnessed does not spread, and a
/// rumour arrives weaker and sometimes distorted.
/// </summary>
public sealed class EventSystem
{
    private readonly List<GameEvent> _events = new();
    private readonly List<PendingReaction> _pending = new();
    private int _nextInstanceId = 1;

    public IReadOnlyList<GameEvent> Events => _events;
    public IReadOnlyList<PendingReaction> Pending => _pending;

    public GameEvent Record(
        string kindId, int day, DayPart part, string locationId,
        string actorId, string targetId,
        IReadOnlyList<string> witnessIds,
        string outcomeFa, int causeInstanceId = 0)
    {
        var ev = new GameEvent(
            _nextInstanceId++, kindId, day, part, locationId,
            actorId, targetId, witnessIds.ToList(), causeInstanceId, outcomeFa);
        _events.Add(ev);
        if (_events.Count > 400) _events.RemoveAt(0); // keep the recent past
        return ev;
    }

    public void Schedule(int dueDay, string kindId, int causeInstanceId,
        string actorId, string targetId)
        => _pending.Add(new PendingReaction(dueDay, kindId, causeInstanceId, actorId, targetId));

    /// <summary>Reactions due today (or overdue); they leave the queue.</summary>
    public IReadOnlyList<PendingReaction> TakeDue(int day)
    {
        List<PendingReaction> due = _pending.Where(p => p.DueDay <= day).ToList();
        _pending.RemoveAll(p => p.DueDay <= day);
        return due;
    }

    public bool HasPending(string kindId) => _pending.Any(p => p.KindId == kindId);

    // ------------------------------------------------------------- knowledge

    /// <summary>Teaches a person a fact; surer knowledge replaces weaker.</summary>
    public static void Teach(Person person, string factId, KnowledgeSource source,
        double confidence, int day, string detailFa)
    {
        confidence = Math.Clamp(confidence, 0, 1);
        if (person.KnowledgeMutable.TryGetValue(factId, out KnowledgeEntry? old)
            && old.Confidence >= confidence)
            return;
        person.KnowledgeMutable[factId] =
            new KnowledgeEntry(factId, source, confidence, day, detailFa);
    }

    public static bool Knows(Person person, string factId, double minConfidence = 0.3)
        => person.KnowledgeMutable.TryGetValue(factId, out KnowledgeEntry? entry)
           && entry.Confidence >= minConfidence;

    public static double ConfidenceOf(Person person, string factId)
        => person.KnowledgeMutable.TryGetValue(factId, out KnowledgeEntry? entry)
            ? entry.Confidence
            : 0;

    public static IReadOnlyList<Person> Knowers(
        IEnumerable<Person> people, string factId, double minConfidence = 0.3)
        => people.Where(p => Knows(p, factId, minConfidence)).ToList();

    /// <summary>
    /// One evening of talk: people who know a fact may repeat it to people
    /// standing with them. Talkative knowers (Sara) spread news faster;
    /// a rumour arrives with less confidence and, sometimes, a distorted
    /// detail. Only active people (alive, not imprisoned, still in the
    /// village) talk or listen, a weak suspicion alone does not start a
    /// rumour, and a rumour never arrives surer than its teller was, so
    /// the chain cannot amplify itself. Returns who learned it today.
    /// </summary>
    public static IReadOnlyList<Person> SpreadRumor(
        IReadOnlyList<Person> people, string factId, string detailFa,
        string distortedFa, int day, Func<double> uniform)
    {
        List<Person> knowers = Knowers(people, factId, minConfidence: 0.5)
            .Where(Simulation.IsActive).ToList();
        if (knowers.Count == 0) return [];
        var learned = new List<Person>();
        foreach (Person person in people)
        {
            if (!Simulation.IsActive(person) || Knows(person, factId)) continue;
            List<Person> near = knowers
                .Where(k => k.LocationId == person.LocationId)
                .ToList();
            if (near.Count == 0) continue;
            double talk = near.Max(k => k.Temperament.Talkative) / 100.0;
            double chance = 0.10 + 0.35 * talk + 0.05 * (near.Count - 1);
            if (uniform() >= chance) continue;
            double sourceConfidence = near.Max(k => ConfidenceOf(k, factId));
            double received = Math.Min(0.55, sourceConfidence - 0.05);
            bool distorted = uniform() < 0.3;
            Teach(person, factId, KnowledgeSource.Rumor,
                distorted ? Math.Min(0.4, received - 0.1) : received, day,
                distorted ? distortedFa : detailFa);
            learned.Add(person);
        }
        return learned;
    }

    // ------------------------------------------------------------- save state

    internal sealed class Snapshot
    {
        public List<GameEvent> Events = new();
        public List<PendingReaction> Pending = new();
        public int NextInstanceId = 1;
    }

    internal Snapshot Capture() => new()
    {
        Events = _events.ToList(),
        Pending = _pending.ToList(),
        NextInstanceId = _nextInstanceId,
    };

    internal void Restore(Snapshot snapshot)
    {
        _events.Clear();
        _events.AddRange(snapshot.Events);
        _pending.Clear();
        _pending.AddRange(snapshot.Pending);
        _nextInstanceId = Math.Max(1, snapshot.NextInstanceId);
    }
}
