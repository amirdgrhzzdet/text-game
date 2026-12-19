namespace TextGame.Core;

/// <summary>
/// Household economy: every named person keeps a cash reserve sized by
/// the mouths they feed and who they are. Falling under it under real
/// pressure (hunger, a broken tool, drought prices) can mean borrowing
/// — from the chief in a crisis, or from Nader at interest — and debt
/// then lives in the world: repayment when able, shame and damaged
/// relationships when overdue. Surplus is not idle either: Sara
/// improves her land, Rostam stores iron, Kaveh saves toward a tool.
/// Money always moves between real people; nothing is created here.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Cash a household tries to keep untouched.</summary>
    internal static double CashReserveTarget(Person person)
    {
        // Roughly a month of household safety: below this, a hungry
        // or broken-tool day is enough to send someone borrowing.
        double target = 14 + person.HouseholdMouths * 7;
        target += person.Traits.Caution * 0.12;
        if (person.Job is Job.Baker or Job.Trader or Job.Blacksmith)
            target += 16; // working capital: tomorrow's stock comes first
        return target;
    }

    private void HouseholdEconomyDecides(
        Dictionary<Good, double> prices, bool drought, int day, List<string> events)
    {
        foreach (Person person in _people)
        {
            if (!person.IsAlive || person.IsImprisoned || person.LeftVillage)
                continue;
            person.GoalProgressMutable["cash-reserve"] = CashReserveTarget(person);
            if (person.Debt > 0) RepayOrDefault(person, day, events);
            else MaybeBorrow(person, prices, drought, day, events);
        }
        InvestSurplus(day, events);
    }

    private void MaybeBorrow(
        Person borrower, Dictionary<Good, double> prices,
        bool drought, int day, List<string> events)
    {
        if (borrower.Id is "nader" or "farhad" or "michael") return;
        double reserve = CashReserveTarget(borrower);
        bool toolPressure = borrower.Job is Job.Farmer or Job.Miner
                            && borrower.ToolHealth < 45;
        bool foodPressure = borrower.HungerStreak > 0
                            || (drought && prices[Good.Bread] > BasePrice[Good.Bread] * 1.5);
        if (borrower.Money >= reserve || (!toolPressure && !foodPressure))
            return;

        double pressure = DecisionSystem.NeedPressure(borrower)
                          + (toolPressure ? 0.4 : 0)
                          + Math.Max(0, reserve - borrower.Money) / 30.0;
        double score = DecisionSystem.Utility(borrower,
            caution: -0.3, pride: -0.5, risk: 0.2,
            pressure: pressure);
        if (score < 0.55) return;

        Person? chief = RulingChief;
        Person nader = _byId["nader"];
        // The chief lends in a crisis to people he does not distrust;
        // otherwise Nader is the village's bank, at his price.
        bool chiefLends = drought && chief is not null && chief.Id != borrower.Id
                          && chief.Money > 30
                          && RelationshipSystem.Get(chief, borrower.Id) > -25;
        Person lender = chiefLends ? chief! : nader;
        if (lender.Id == borrower.Id || !IsActive(lender))
            return;
        double lenderScore = lender.Id == "nader"
            ? DecisionSystem.Utility(lender, greed: 0.8, corruptibility: 0.4,
                relationship: RelationshipSystem.Get(lender, borrower.Id))
            : DecisionSystem.Utility(lender, idealism: 0.7, strictness: 0.2,
                relationship: RelationshipSystem.Get(lender, borrower.Id));
        if (lenderScore < 0.45 || lender.Money < 8) return;

        double amount = Math.Clamp(reserve - borrower.Money + 3, 2, 12);
        amount = Math.Min(amount, lender.Money * 0.25);
        if (amount < 1) return;
        double interest = lender.Id == "nader" ? 0.20 : 0.0;
        Pay(lender, borrower, amount);
        borrower.Debt = amount * (1 + interest);
        borrower.DebtCreditorId = lender.Id;
        borrower.DebtDueDay = day + 14;
        borrower.Satisfaction = Clamp(borrower.Satisfaction - 2, 0, 100);
        RelationshipSystem.Remember(borrower, day,
            $"از {lender.Name} قرض گرفتم؛ تا روز {borrower.DebtDueDay} باید پس بدهم.");
        RelationshipSystem.Remember(lender, day,
            $"{borrower.Name} از من قرض گرفت؛ طلبم را فراموش نمی‌کنم.");
        RecordEvent("household-loan", day, borrower.LocationId,
            lender.Id, borrower.Id,
            $"{borrower.Name} از {lender.Name} قرض گرفت.");
        if (lender.Id == "nader")
            events.Add($"{borrower.Name} زیر فشار خرج خانه از نادر قرض گرفت؛ نادر قرض مجانی نمی‌دهد");
    }

    private void RepayOrDefault(Person borrower, int day, List<string> events)
    {
        if (!_byId.TryGetValue(borrower.DebtCreditorId, out Person? lender))
        {
            borrower.Debt = 0;
            borrower.DebtCreditorId = "";
            return;
        }
        double reserve = CashReserveTarget(borrower) * 0.6;
        double payable = Math.Min(borrower.Debt,
            Math.Max(0, borrower.Money - reserve));
        bool overdue = day > borrower.DebtDueDay;
        if (payable > 0.05 && (overdue || borrower.Money > CashReserveTarget(borrower)))
        {
            double paid = Pay(borrower, lender, payable);
            borrower.Debt -= paid;
            if (borrower.Debt <= 0.05)
            {
                borrower.Debt = 0;
                borrower.DebtCreditorId = "";
                borrower.Satisfaction = Clamp(borrower.Satisfaction + 3, 0, 100);
                RelationshipSystem.Adjust(lender, borrower, 3);
                RelationshipSystem.Remember(borrower, day,
                    $"قرضم را به {lender.Name} پس دادم؛ سبک شدم.");
                return;
            }
        }
        if (overdue && day % 7 == 0)
        {
            borrower.GoalProgressMutable["debt-defaults"] =
                borrower.ProgressOf("debt-defaults") + 1;
            borrower.Satisfaction = Clamp(borrower.Satisfaction - 3, 0, 100);
            RelationshipSystem.Adjust(lender, borrower, -4);
            RelationshipSystem.Adjust(borrower, lender, -2);
            RelationshipSystem.Remember(lender, day,
                $"{borrower.Name} قرضش را سر وقت پس نداد.");
            RecordEvent("debt-overdue", day, borrower.LocationId,
                lender.Id, borrower.Id,
                $"{borrower.Name} قرضش به {lender.Name} را سر وقت پس نداد.");
            events.Add($"{borrower.Name} قرضش به {lender.Name} را سر وقت پس نداد و حرفش در روستا پیچید");
            // Nader's patience is priced: overdue debt grows.
            if (lender.Id == "nader") borrower.Debt *= 1.05;
        }
    }

    private void InvestSurplus(int day, List<string> events)
    {
        if (day % 7 != 4) return;

        // Sara improves her land when the household is secure: labour
        // is paid to real people, the land itself gets a little better.
        Person sara = _byId["sara"];
        if (sara.IsAlive && !sara.IsImprisoned && sara.Debt <= 0
            && sara.Money > CashReserveTarget(sara) + 18
            && sara.LandFactor < 1.25)
        {
            double score = DecisionSystem.Utility(sara,
                idealism: 0.5, ambition: 0.5, caution: -0.2);
            if (score > 0.6)
            {
                Pay(sara, _byId["mina"], 2.0);
                Pay(sara, _byId["amirhossein"], 1.0);
                sara.LandFactor = Math.Min(1.25, sara.LandFactor + 0.01);
                sara.GoalProgressMutable["expand-farm"] =
                    sara.ProgressOf("expand-farm") + 1;
                if (day % 28 == 4)
                    events.Add("سارا با پس‌اندازش مزرعه‌اش را بهتر کرد و برای کارگرها مزد داد");
            }
        }

        // Rostam stores iron against scarcity; Kaveh saves toward a
        // tool of his own, which is also pressure that does not turn
        // into theft.
        Person rostam = _byId["rostam"];
        Person trader = _byId["nader"];
        if (rostam.IsAlive && rostam.Debt <= 0
            && rostam.Money > CashReserveTarget(rostam) + 10
            && trader.InventoryMutable[Good.Iron] > 1)
        {
            double qty = Math.Min(0.5, trader.InventoryMutable[Good.Iron]);
            double price = ComputePrices()[Good.Iron];
            if (rostam.Money >= qty * price)
            {
                trader.InventoryMutable[Good.Iron] -= qty;
                rostam.InventoryMutable[Good.Iron] += qty;
                Pay(rostam, trader, qty * price);
                rostam.GoalProgressMutable["iron-reserve"] =
                    rostam.ProgressOf("iron-reserve") + qty;
            }
        }

        Person kaveh = _byId["kaveh"];
        if (kaveh.IsAlive && kaveh.Debt <= 0
            && kaveh.Money > CashReserveTarget(kaveh))
        {
            kaveh.GoalProgressMutable["cheap-tool"] =
                Math.Min(10, kaveh.ProgressOf("cheap-tool")
                             + Math.Min(1.0, kaveh.Money - CashReserveTarget(kaveh)));
        }
    }
}
