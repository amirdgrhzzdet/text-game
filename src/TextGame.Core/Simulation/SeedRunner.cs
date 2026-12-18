namespace TextGame.Core;

/// <summary>Aggregate outcome of running many worlds with different seeds.</summary>
public sealed record SeedRunReport(
    int Runs,
    int Days,
    bool Drought,
    IReadOnlyList<(int Seed, string Error)> Failures,
    double RunsWithDeathPercent,
    double AverageDeaths,
    double RunsWithMigrationPercent,
    double AverageBankruptcies,
    double AverageFinalDebtors,
    double AverageFinalDebt,
    double AverageDebtDefaults,
    double AverageLoansTaken,
    double AverageSecretsSold,
    double AverageGrudgeRevenge,
    double AverageHungerPersonDays,
    double AverageMinSatisfaction,
    double AverageFinalSatisfaction,
    double AverageMaxBreadPrice,
    double WorstMaxBreadPrice,
    IReadOnlyList<int> WorstSatisfactionSeeds);

/// <summary>
/// Runs the same village many times with different seeds and reports
/// the shape of the outcomes, not one story. This is how gradual
/// imbalance shows up: a debt spiral or a satisfaction collapse that
/// one playthrough never sees is visible across a hundred worlds.
/// A seed that breaks a world law is reported by number so the exact
/// world can be reproduced with the week/simulation routes.
/// </summary>
public static class SeedRunner
{
    public static SeedRunReport RunMany(
        int runs = 100, int days = 100, bool drought = true, int firstSeed = 1)
    {
        var failures = new List<(int, string)>();
        var finalSatisfaction = new List<(int Seed, double Value)>();
        int deathRuns = 0, migrationRuns = 0;
        double deaths = 0, bankruptcies = 0, debtors = 0, debt = 0,
            defaults = 0, loans = 0, secrets = 0, revenge = 0, hunger = 0, minSatisfaction = 0,
            finalSat = 0, maxBread = 0, worstBread = 0;
        int completed = 0;

        for (int i = 0; i < runs; i++)
        {
            int seed = firstSeed + i;
            try
            {
                SimulationResult result = Simulation.Run(drought, seed, days);
                completed++;
                int dead = result.People.Count(p => !p.IsAlive);
                int left = result.People.Count(p => p.LeftVillage);
                if (dead > 0) deathRuns++;
                if (left > 0) migrationRuns++;
                deaths += dead;
                bankruptcies += result.Summary.Bankruptcies;
                debtors += result.People.Count(p => p.Debt > 0);
                debt += result.People.Sum(p => p.Debt);
                defaults += result.People.Sum(p => p.ProgressOf("debt-defaults"));
                loans += result.Days.Sum(d => d.EventData.Count(
                    e => e.KindId == "household-loan"));
                secrets += result.Days.Sum(d => d.EventData.Count(
                    e => e.KindId == "secret-sold"));
                revenge += result.Days.Sum(d => d.EventData.Count(
                    e => e.KindId == "grudge-revenge"));
                hunger += result.Summary.HungerPersonDays;
                minSatisfaction += result.Summary.MinMeanSatisfaction;
                finalSat += result.Summary.FinalMeanSatisfaction;
                maxBread += result.Summary.MaxBreadPrice;
                worstBread = Math.Max(worstBread, result.Summary.MaxBreadPrice);
                finalSatisfaction.Add((seed, result.Summary.FinalMeanSatisfaction));
            }
            catch (InvariantException ex)
            {
                failures.Add((seed, ex.Message));
            }
        }

        double Avg(double total) => completed == 0 ? 0 : total / completed;
        return new SeedRunReport(
            Runs: runs,
            Days: days,
            Drought: drought,
            Failures: failures,
            RunsWithDeathPercent: completed == 0 ? 0 : 100.0 * deathRuns / completed,
            AverageDeaths: Avg(deaths),
            RunsWithMigrationPercent: completed == 0 ? 0 : 100.0 * migrationRuns / completed,
            AverageBankruptcies: Avg(bankruptcies),
            AverageFinalDebtors: Avg(debtors),
            AverageFinalDebt: Avg(debt),
            AverageDebtDefaults: Avg(defaults),
            AverageLoansTaken: Avg(loans),
            AverageSecretsSold: Avg(secrets),
            AverageGrudgeRevenge: Avg(revenge),
            AverageHungerPersonDays: Avg(hunger),
            AverageMinSatisfaction: Avg(minSatisfaction),
            AverageFinalSatisfaction: Avg(finalSat),
            AverageMaxBreadPrice: Avg(maxBread),
            WorstMaxBreadPrice: worstBread,
            WorstSatisfactionSeeds: finalSatisfaction
                .OrderBy(x => x.Value).Take(5).Select(x => x.Seed).ToList());
    }
}
