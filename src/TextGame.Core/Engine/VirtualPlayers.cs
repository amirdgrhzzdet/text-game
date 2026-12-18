namespace TextGame.Core;

/// <summary>One recorded run: seed plus every action, replayable.</summary>
public sealed record ReplayLog(
    int Seed, string Style, IReadOnlyList<string> Actions, string Fingerprint);

/// <summary>
/// Virtual players and replay, the last testing tools: four artificial
/// players (economic, adventurer, troublemaker, idle) play whole
/// games through the same public session a human uses, every action
/// is recorded, and a replay re-executes seed plus actions and checks
/// the final fingerprint matches. A broken run can therefore be
/// reproduced exactly instead of guessed at.
/// </summary>
public static class VirtualPlayers
{
    public static readonly string[] Styles =
        ["economic", "adventurer", "troublemaker", "idle"];

    public static string StyleNameFa(string style) => style switch
    {
        "economic" => "اقتصادی",
        "adventurer" => "ماجراجو",
        "troublemaker" => "خرابکار",
        _ => "بی‌تفاوت",
    };

    private static string Fingerprint(GameSession session) =>
        $"day={session.CurrentDay};money={session.Player.Money:0.00};" +
        $"health={session.Player.Health:0.0};sat={session.MeanSatisfaction:0.0};" +
        $"loc={session.PlayerLocationId};pop={session.VillagePopulation};" +
        $"bread={session.Stock(Good.Bread):0.0};wheat={session.Stock(Good.Wheat):0.0};" +
        $"down={(session.PlayerDown ? 1 : 0)}";

    /// <summary>Plays one whole game in a style and returns its log.</summary>
    public static ReplayLog Play(string style, int seed, int days = 60)
    {
        GameSession session = GameSession.NewGame(seed, GameMode.Developer);
        var actions = new List<string>();
        void Do(string action)
        {
            actions.Add(action);
            Apply(session, action);
        }

        for (int day = 0; day < days; day++)
        {
            // A fainted player stops acting, but the world keeps living
            // to the same final day for every style. Stopping the run at
            // the faint would measure satisfaction before the drought
            // for one style and after it for another, which compares
            // different lengths of history, not different behaviour.
            if (session.PlayerDown)
            {
                Do("advance-day");
                continue;
            }
            // Every virtual player eats: buy bread at the bakery
            // every other day, or hunger ends the run early.
            if (day % 2 == 0 && style != "idle")
            {
                Do("travel:bakery");
                Do("buy-bread:3");
                Do("travel:square");
                Do("travel:market");
                Do("buy-porridge:3");
                Do("travel:square");
            }
            if (day % 3 == 2 && style != "idle") Do("rest");
            switch (style)
            {
                case "economic":
                    Do("travel:farm");
                    Do("work");
                    Do("travel:square");
                    break;
                case "adventurer":
                    if (day == 0)
                    {
                        Do("travel:smithy");
                        Do("buy-equipment:davud:axe-iron");
                        Do("travel:square");
                    }
                    Do("travel:forest-road");
                    Do("travel:forest");
                    Do("chop");
                    Do("seek-animal");
                    Do("fight");
                    Do("flee");
                    Do("travel:forest-road");
                    Do("travel:square");
                    Do("travel:smithy");
                    Do("sell-wood");
                    Do("travel:square");
                    Do("travel:market");
                    Do("sell-hunt");
                    Do("travel:square");
                    break;
                case "troublemaker":
                    Do("travel:farm");
                    Do("work");
                    Do("travel:square");
                    if (day % 7 == 0) Do("religion:oppose");
                    if (day == 3) Do("recruit:3:infantry");
                    if (day == 10)
                    {
                        Do("battle-start:nader");
                        Do("battle:charge");
                        Do("battle:retreat");
                    }
                    Do("travel:market");
                    Do("travel:square");
                    break;
                default:
                    break;
            }
            Do("advance-day");
        }
        return new ReplayLog(seed, style, actions, Fingerprint(session));
    }

    private static void Apply(GameSession session, string action)
    {
        string[] parts = action.Split(':');
        try
        {
            switch (parts[0])
            {
                case "travel": session.Travel(parts[1]); break;
                case "work": session.Work(); break;
                case "buy-bread": session.BuyBread(double.Parse(parts[1])); break;
                case "buy-porridge": session.BuyPorridge(double.Parse(parts[1])); break;
                case "buy-equipment": session.BuyEquipment(parts[1], parts[2]); break;
                case "chop": session.ChopTree(); break;
                case "seek-animal": session.SeekAnimal(); break;
                case "fight": session.FightRound(); break;
                case "flee": session.FleeAnimal(); break;
                case "religion": session.PlayerReligion(parts[1]); break;
                case "recruit":
                    session.Recruit(int.Parse(parts[1]), parts[2]); break;
                case "battle-start": session.StartBattle(parts[1]); break;
                case "battle": session.BattleRound(parts[1]); break;
                case "advance-day": session.AdvanceDay(); break;
                case "rest": session.Rest(); break;
                case "sell-wood": session.SellWood("davud"); break;
                case "sell-hunt": session.SellHunt(); break;
            }
        }
        catch (InvariantException)
        {
            throw;
        }
        catch
        {
            // A virtual player may try something the world refuses;
            // refusal is part of the test, not a crash.
        }
    }

    /// <summary>Re-executes a recorded run and verifies the fingerprint.</summary>
    public static (bool Ok, string Message) Replay(ReplayLog log)
    {
        GameSession session = GameSession.NewGame(log.Seed, GameMode.Developer);
        foreach (string action in log.Actions)
            Apply(session, action);
        string fingerprint = Fingerprint(session);
        bool ok = fingerprint == log.Fingerprint;
        return (ok, ok
            ? $"بازپخش بازیکن {StyleNameFa(log.Style)} با بذر {log.Seed} دقیقاً همان نتیجه را داد."
            : $"بازپخش بازیکن {StyleNameFa(log.Style)} با بذر {log.Seed} فرق کرد: {fingerprint} در برابر {log.Fingerprint}");
    }

    /// <summary>Runs every style over several seeds; returns a report.
    /// Any broken world or failed replay is named with its seed.</summary>
    public static IReadOnlyList<string> RunAll(int seedsPerStyle = 5, int days = 60)
    {
        var lines = new List<string>
        {
            $"=== بازیکن‌های مجازی: {Styles.Length} سبک × {seedsPerStyle} بذر × {days} روز ===",
        };
        int broken = 0;
        foreach (string style in Styles)
        {
            double money = 0, satisfaction = 0, finalDay = 0;
            int down = 0;
            for (int i = 0; i < seedsPerStyle; i++)
            {
                int seed = 1000 + i * 37;
                try
                {
                    ReplayLog log = Play(style, seed, days);
                    (bool ok, string message) = Replay(log);
                    if (!ok)
                    {
                        broken++;
                        lines.Add(message);
                    }
                    string[] fields = log.Fingerprint.Split(';');
                    finalDay += double.Parse(fields[0].Split('=')[1]);
                    money += double.Parse(fields[1].Split('=')[1]);
                    satisfaction += double.Parse(fields[3].Split('=')[1]);
                    if (fields[^1].Split('=')[1] == "1") down++;
                }
                catch (InvariantException ex)
                {
                    broken++;
                    lines.Add(
                        $"جهان خراب: بازیکن {StyleNameFa(style)} بذر {seed}: {ex.Message}");
                }
            }
            lines.Add(
                $"بازیکن {StyleNameFa(style)}: روز پایانی میانگین {finalDay / seedsPerStyle:0.0}، " +
                $"پول پایانی میانگین {money / seedsPerStyle:0.0}، " +
                $"رضایت روستا میانگین {satisfaction / seedsPerStyle:0.0}، بیهوشی {down} بار");
        }
        lines.Add(broken == 0
            ? "همه اجراها سالم بودند و همه بازپخش‌ها دقیقاً همان نتیجه را دادند."
            : $"{broken} اجرای خراب یا بازپخش ناموفق پیدا شد؛ بذرهایشان بالا نوشته شده است.");
        return lines;
    }
}
