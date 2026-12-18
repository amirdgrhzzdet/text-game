namespace TextGame.Core;

/// <summary>
/// Betrayal and relationships as a living system. Trust is asymmetric
/// and grudges are real state: a sold secret, a theft from a friend or
/// an informer's coin collapses the victim's trust and plants a grudge
/// that later becomes revenge, a smear or a refused trade — or is
/// drained by apology and compensation. Secrets have a market: who
/// knows one, whom they trust, and how empty their pockets are decides
/// whether it gets sold, and the buyer really learns it. Allies with
/// real trust feed each other in a hungry week. Nothing here is a flag.
/// </summary>
public sealed partial class Simulation
{
    // Secrets worth money, who they are about, and who would pay.
    private static readonly (string FactId, string SubjectId, string[] BuyerIds,
        double Value, string LabelFa)[] SellableSecrets =
    [
        ("bahram-cellar", "bahram", ["farhad", "nader"], 5,
            "زیرزمین مخفی بهرام"),
        ("nader-corruption", "nader", ["farhad", "michael"], 6,
            "فساد و رانت نادر"),
        ("michael-plot", "michael", ["farhad", "nader"], 6,
            "نقشه قدرت مایکل"),
        ("nader-bahram-alliance", "nader", ["farhad", "michael"], 4,
            "اتحاد پنهانی نادر و بهرام"),
    ];

    private void BetrayalAndRelationshipsDecide(int day, List<string> events)
    {
        AllyHelp(day, events);
        if (day % 7 != 5) return;
        RelationshipDrift();
        SellSecrets(day, events);
        GrudgeOutcomes(day, events);
    }

    /// <summary>Relationships cool toward neutral without contact;
    /// trust heals slowly when nothing new breaks it.</summary>
    private void RelationshipDrift()
    {
        foreach (Person person in _people)
        {
            foreach (string otherId in person.RelationshipsMutable.Keys.ToList())
            {
                double value = person.RelationshipsMutable[otherId];
                person.RelationshipsMutable[otherId] =
                    value - Math.Sign(value) * Math.Min(Math.Abs(value), 0.4);
            }
            foreach (string otherId in person.TrustMutable.Keys.ToList())
            {
                double trust = person.TrustMutable[otherId];
                double target = RelationshipSystem.Get(person, otherId) * 0.8;
                person.TrustMutable[otherId] = trust
                    + Math.Clamp(target - trust, -0.5, 0.5);
            }
            foreach (string otherId in person.GrudgesMutable.Keys.ToList())
                person.GrudgesMutable[otherId] = Math.Max(0,
                    person.GrudgesMutable[otherId] - 0.7);
        }
    }

    /// <summary>Real trust feeds people: a hungry person with a trusting
    /// ally gets food or coin from them, and remembers it.</summary>
    private void AllyHelp(int day, List<string> events)
    {
        foreach (Person hungry in _people)
        {
            if (!hungry.IsAlive || hungry.LeftVillage || hungry.HungerStreak == 0)
                continue;
            Person? ally = _people
                .Where(p => p.Id != hungry.Id && p.IsAlive && !p.LeftVillage
                            && !p.IsImprisoned
                            && RelationshipSystem.TrustOf(p, hungry.Id) > 35
                            && RelationshipSystem.GrudgeOf(p, hungry.Id) < 10
                            && p.Money > CashReserveTarget(p))
                .OrderByDescending(p => RelationshipSystem.TrustOf(p, hungry.Id))
                .FirstOrDefault();
            if (ally is null) continue;
            double score = DecisionSystem.Utility(ally,
                idealism: 0.5, social: 0.4, greed: -0.4, loyalty: 0.4,
                relationship: RelationshipSystem.Get(ally, hungry.Id));
            if (score < 0.65) continue;
            if (ally.InventoryMutable[Good.Wheat] > 3)
            {
                ally.InventoryMutable[Good.Wheat] -= 0.5;
                hungry.InventoryMutable[Good.Wheat] += 0.5;
            }
            else
            {
                Pay(ally, hungry, 0.6);
            }
            RelationshipSystem.AdjustTrust(hungry, ally.Id, 4);
            RelationshipSystem.Adjust(ally, hungry, 1.5);
            if (day % 14 == 0)
                RelationshipSystem.Remember(hungry, day,
                    $"{ally.Name} در هفته گرسنگی کنارم ایستاد؛ این را فراموش نمی‌کنم.");
        }
    }

    /// <summary>A secret is sold when the knower trusts the subject
    /// little, bends easily, and needs the money. The buyer learns the
    /// real fact; if the sale is witnessed, the subject learns who sold
    /// them and the betrayal is recorded.</summary>
    private void SellSecrets(int day, List<string> events)
    {
        foreach ((string factId, string subjectId, string[] buyerIds,
                     double value, string labelFa) in SellableSecrets)
        {
            Person subject = _byId[subjectId];
            if (!subject.IsAlive) continue;
            foreach (Person seller in _people)
            {
                if (seller.Id == subjectId || !seller.IsAlive
                    || seller.LeftVillage || seller.IsImprisoned
                    || !seller.KnowledgeMutable.ContainsKey(factId)
                    || seller.ProgressOf($"sold-{factId}") > 0)
                    continue;
                double trust = RelationshipSystem.TrustOf(seller, subjectId);
                double score = DecisionSystem.Utility(seller,
                    greed: 0.6, corruptibility: 0.6, loyalty: -0.7,
                    idealism: -0.4,
                    pressure: DecisionSystem.NeedPressure(seller)
                              + Math.Max(0, -trust) / 60.0,
                    relationship: -RelationshipSystem.Get(seller, subjectId) / 2);
                if (score < 0.9) continue;

                Person? buyer = buyerIds
                    .Select(id => _byId[id])
                    .FirstOrDefault(b => b.Id != seller.Id && b.IsAlive
                                         && !b.IsImprisoned
                                         && !b.KnowledgeMutable.ContainsKey(factId)
                                         && b.Money > value + 10);
                if (buyer is null) continue;

                double paid = Pay(buyer, seller, value);
                seller.GoalProgressMutable[$"sold-{factId}"] = 1;
                EventSystem.Teach(buyer, factId, KnowledgeSource.Told, 0.85, day,
                    $"{seller.Name} راز {labelFa} را به من فروخت.");
                RelationshipSystem.AdjustTrust(buyer, seller.Id, -5);
                GameEvent ev = RecordEvent("secret-sold", day, seller.LocationId,
                    seller.Id, subjectId,
                    $"{seller.Name} راز {labelFa} را به {buyer.Name} فروخت.");
                if (ev.WitnessIds.Count > 0 && Uniform01() < 0.6)
                {
                    EventSystem.Teach(subject, factId, KnowledgeSource.Told,
                        0.8, day, $"{seller.Name} رازم را فروخته است.");
                    RelationshipSystem.RecordBetrayal(subject, seller, 1.2, day,
                        $"رازم را به {buyer.Name} فروخت.");
                    events.Add($"{subject.Name} فهمید {seller.Name} رازش را فروخته است؛ اعتمادشان تمام شد");
                }
                else
                {
                    RelationshipSystem.Remember(seller, day,
                        $"راز {labelFa} را {paid:0.0} سکه فروختم؛ امیدوارم نفهمد.");
                }
                break; // one sale per secret per week at most
            }
        }
    }

    /// <summary>A strong grudge becomes revenge or a smear; a moderate
    /// one, in a faithful or idealist heart, can become reconciliation
    /// with real compensation money.</summary>
    private void GrudgeOutcomes(int day, List<string> events)
    {
        foreach (Person victim in _people)
        {
            if (!victim.IsAlive || victim.LeftVillage || victim.IsImprisoned)
                continue;
            foreach ((string otherId, double grudge) in
                     victim.GrudgesMutable.ToList())
            {
                if (grudge < 25 || !_byId.TryGetValue(otherId, out Person? other)
                    || !other.IsAlive || other.LeftVillage)
                    continue;

                double reconcileScore = DecisionSystem.Utility(victim,
                    faith: 0.5, idealism: 0.5, pride: -0.5, strictness: -0.2,
                    relationship: RelationshipSystem.Get(victim, otherId));
                if (grudge < 55 && reconcileScore > 0.75
                    && other.Money > CashReserveTarget(other))
                {
                    double compensation = Math.Min(3.0,
                        other.Money - CashReserveTarget(other));
                    if (compensation > 0.5)
                    {
                        Pay(other, victim, compensation);
                        RelationshipSystem.Reconcile(victim, other, 30, day);
                        events.Add($"{other.Name} برای جبران خیانتش پیش {victim.Name} آمد و غرامت داد؛ کینه کمتر شد، ولی اعتماد مثل اول نشد");
                        continue;
                    }
                }

                double revengeScore = DecisionSystem.Utility(victim,
                    pride: 0.6, risk: 0.4, strictness: 0.3, idealism: -0.4,
                    pressure: grudge / 70.0,
                    relationship: -RelationshipSystem.Get(victim, otherId) / 2);
                if (revengeScore < 1.0) continue;

                // Revenge is social and economic, not a dice-roll murder:
                // a smear where people gather, trust and standing fall.
                RecordEvent("grudge-revenge", day, "square", victim.Id, other.Id,
                    $"{victim.Name} در میدان، {other.Name} را به خیانت متهم کرد و آبرویش را برد.");
                other.Satisfaction = Clamp(other.Satisfaction - 5, 0, 100);
                victim.Satisfaction = Clamp(victim.Satisfaction + 2, 0, 100);
                foreach (Person listener in _people.Where(p =>
                             p.LocationId == "square" && p.Id != other.Id))
                    RelationshipSystem.AdjustTrust(listener, other.Id, -6);
                victim.GrudgesMutable[otherId] = Math.Max(0, grudge - 18);
                events.Add($"{victim.Name} کینه خیانت {other.Name} را در میدان خالی کرد و آبرویش را برد");
            }
        }
    }
}
