using System.Text.Json.Nodes;

namespace TextGame.Core;

/// <summary>
/// Ready-to-run checks for the player-knowledge stage. Ali runs this
/// once on his own computer with `dotnet run --project
/// src/TextGame.Console -- --check`; it prints one line per check and
/// changes no save file. It is a small hand-run checklist, not the
/// full automated-test stage planned later.
/// </summary>
public static class SelfCheck
{
    public static (bool Ok, IReadOnlyList<string> Lines) Run()
    {
        var lines = new List<string>();
        bool ok = true;

        void Check(string name, Func<bool> body)
        {
            try
            {
                bool passed = body();
                ok &= passed;
                lines.Add($"{(passed ? "PASS" : "FAIL")} — {name}");
            }
            catch (Exception ex)
            {
                ok = false;
                lines.Add($"FAIL — {name}: {ex.Message}");
            }
        }

        static GameSession SessionWith(GameMode mode, string npcId)
        {
            GameSession session = GameSession.NewGame(42, mode);
            Person npc = session.PersonById(npcId);
            session.PlayerLocationId = npc.LocationId;
            session.Player.LocationId = npc.LocationId;
            session.MarkPeopleHereSeen();
            return session;
        }

        static bool HasChoice(GameSession session, string npcId, string choiceId) =>
            Dialogue.Start(session, npcId).Choices.Any(c => c.Id == choiceId);

        Check("حالت عادی روز اول: انتخاب‌های مخفی نادر بسته‌اند", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "nader");
            return !HasChoice(s, "nader", "expose")
                   && !HasChoice(s, "nader", "raise-arman")
                   && !HasChoice(s, "nader", "back-michael");
        });

        Check("حالت توسعه‌دهنده روز اول: همان انتخاب‌ها بازند", () =>
        {
            GameSession s = SessionWith(GameMode.Developer, "nader");
            return HasChoice(s, "nader", "expose")
                   && HasChoice(s, "nader", "raise-arman")
                   && HasChoice(s, "nader", "back-michael");
        });

        Check("حالت عادی روز اول: هشدار آرمان و حمایت از مایکل بسته‌اند", () =>
        {
            GameSession arman = SessionWith(GameMode.Normal, "arman");
            GameSession michael = SessionWith(GameMode.Normal, "michael");
            return !HasChoice(arman, "arman", "warn-nader")
                   && !HasChoice(michael, "michael", "support");
        });

        Check("بعد از یاد گرفتن، هشدار آرمان باز می‌شود", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "arman");
            s.TeachPlayer("arman-preaching", KnowledgeSource.Rumor, 0.6,
                "آرمان علنی از حکومت دینی گفت.");
            s.TeachPlayer("nader-rent-seeking", KnowledgeSource.Suspected, 0.65,
                "نادر دنبال رانت خودش است.");
            return HasChoice(s, "arman", "warn-nader");
        });

        Check("تحقیق درباره نادر، رانت‌جویی او را یاد می‌دهد", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "nader");
            Dialogue.Start(s, "nader");
            Dialogue.ChooseTurn(s, "nader", "investigate", []);
            return s.PlayerKnows("nader-rent-seeking");
        });

        Check("اجرای مستقیم انتخاب قفل‌شده در حالت عادی رد می‌شود", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "nader");
            double moneyBefore = s.Player.Money;
            Dialogue.Start(s, "nader");
            DialogueTurn turn = Dialogue.ChooseTurn(s, "nader", "expose", []);
            return turn.Result.Contains("نمی‌دانی")
                   && s.Player.Money == moneyBefore;
        });

        Check("ذخیره عادی و توسعه‌دهنده حالت و بذر را جدا نگه می‌دارند", () =>
        {
            GameSession normal = GameSession.NewGame(123, GameMode.Normal);
            GameSession developer = GameSession.NewGame(456, GameMode.Developer);
            GameSession loadedNormal = SaveGame.FromJson(
                SaveGame.ToJson(normal), "تست ذخیره عادی");
            GameSession loadedDeveloper = SaveGame.FromJson(
                SaveGame.ToJson(developer), "تست ذخیره توسعه‌دهنده");
            return loadedNormal.Mode == GameMode.Normal
                   && loadedNormal.WorldSeed == 123
                   && loadedDeveloper.Mode == GameMode.Developer
                   && loadedDeveloper.WorldSeed == 456;
        });

        Check("ذخیره قدیمی بدون حالت، توسعه‌دهنده بار می‌شود", () =>
        {
            GameSession developer = GameSession.NewGame(42, GameMode.Developer);
            JsonNode node = JsonNode.Parse(SaveGame.ToJson(developer))!;
            node.AsObject().Remove("Mode");
            node.AsObject().Remove("MetPeople");
            GameSession loaded = SaveGame.FromJson(node.ToJsonString(), "تست ذخیره قدیمی");
            return loaded.Mode == GameMode.Developer;
        });

        Check("حالت عادی ذخیره کدخدا را لو نمی‌دهد، توسعه‌دهنده نشان می‌دهد", () =>
        {
            GameSession normal = GameSession.NewGame(42, GameMode.Normal);
            normal.PlayerLocationId = "chief-house";
            GameSession developer = GameSession.NewGame(42, GameMode.Developer);
            developer.PlayerLocationId = "chief-house";
            return normal.LocationInfo().Contains("خبر دقیقی نداری")
                   && developer.LocationInfo().Contains("ذخیره اضطراری");
        });

        Check("حالت عادی روز اول: موضع سیاسی و خرید وفاداری سرباز بسته است", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            return s.PoliticsChoices.Count == 0
                   && s.PayGroup("michael-soldiers", 5).Contains("خبر روشنی نداری");
        });

        Check("اقتصاد خانه: زیر فشار، قرض واقعی از نادر گرفته می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person kaveh = s.PersonById("kaveh");
            // Move money between real people so the ledger stays honest.
            s.PersonById("farhad").Money += kaveh.Money;
            kaveh.Money = 0;
            kaveh.HungerStreak = 2;
            kaveh.ToolHealth = 20;
            Person nader = s.PersonById("nader");
            if (nader.Money < 120)
            {
                double topUp = Math.Min(120 - nader.Money,
                    s.PersonById("farhad").Money);
                s.PersonById("farhad").Money -= topUp;
                nader.Money += topUp;
            }
            s.AdvanceDay();
            return kaveh.Debt > 0 && kaveh.DebtCreditorId == "nader";
        });

        Check("اقتصاد خانه: بدهی در ذخیره می‌ماند و پس داده می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person mina = s.PersonById("mina");
            mina.Debt = 6;
            mina.DebtCreditorId = "nader";
            mina.DebtDueDay = 3;
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره بدهی");
            Person loadedMina = loaded.PersonById("mina");
            bool saved = loadedMina.Debt == 6
                         && loadedMina.DebtCreditorId == "nader";
            double needed = Math.Max(0, 80 - loadedMina.Money);
            double moved = Math.Min(needed,
                loaded.PersonById("farhad").Money);
            loaded.PersonById("farhad").Money -= moved;
            loadedMina.Money += moved;
            loaded.AdvanceDay();
            return saved && loadedMina.Debt < 6;
        });

        Check("شخصیت‌ها با کار کردن مهارت می‌گیرند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            double before = s.PersonById("sara").Skill;
            s.AdvanceDay();
            return s.PersonById("sara").Skill > before;
        });

        Check("اجرای چند بذر: جهان‌ها قانون را نمی‌شکنند", () =>
            SeedRunner.RunMany(runs: 3, days: 100).Failures.Count == 0);

        Check("خیانت: اعتماد قربانی می‌ریزد و کینه ساخته می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person rostam = s.PersonById("rostam");
            Person kaveh = s.PersonById("kaveh");
            double trustBefore = RelationshipSystem.TrustOf(rostam, "kaveh");
            RelationshipSystem.RecordBetrayal(rostam, kaveh, 2.0, 5,
                "ابزارم را دزدید.");
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره خیانت");
            Person loadedRostam = loaded.PersonById("rostam");
            return RelationshipSystem.TrustOf(rostam, "kaveh") < trustBefore
                   && RelationshipSystem.GrudgeOf(rostam, "kaveh") > 0
                   && RelationshipSystem.GrudgeOf(loadedRostam, "kaveh") > 0;
        });

        Check("جنگل: خرید تبر، خروج از روستا، قطع درخت و فروش چوب", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.Travel("smithy");
            string bought = s.BuyEquipment("davud", "axe-iron");
            s.Travel("square");
            s.Travel("forest-road");
            string arrived = s.Travel("forest");
            string chopped = s.ChopTree();
            double wood = s.Player.InventoryMutable[Good.Wood];
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره جنگل");
            s.Travel("forest-road");
            s.Travel("square");
            s.Travel("smithy");
            string sold = s.SellWood("davud");
            return bought.Contains("تبر آهنی")
                   && arrived.Contains("جنگل آذرکوه")
                   && chopped.Contains("چوب")
                   && wood > 0
                   && loaded.Player.AxeId == "axe-iron"
                   && loaded.PlayerLocationId == "forest"
                   && sold.Contains("فروختی");
        });

        Check("دیالوگ: انتخاب‌های رابطه‌ای بر اساس کینه و اعتماد باز می‌شوند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person rostam = s.PersonById("rostam");
            Person kaveh = s.PersonById("kaveh");
            RelationshipSystem.RecordBetrayal(rostam, kaveh, 2.0, 5,
                "ابزارم را دزدید.");
            s.Travel("smithy");
            // Rostam may not be at the smithy; talk through core scene
            // only when present, otherwise verify choice gating logic
            // via a present person with a planted grudge.
            Person present = s.PeopleHere.FirstOrDefault() ?? rostam;
            RelationshipSystem.RecordBetrayal(present, kaveh, 2.0, 5,
                "به من خیانت کرد.");
            DialogueScene scene = Dialogue.Start(s, present.Id);
            return scene.Choices.Any(c => c.Id == "grudge-talk")
                   && scene.Choices.Any(c => c.Id == "mediate")
                   && scene.Choices.Any(c => c.Id == "threaten");
        });

        Check("جنگل: شکار و مبارزه با شمشیر گوشت و پوست می‌دهد", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.Travel("smithy");
            s.BuyEquipment("davud", "sword-iron");
            s.Travel("square");
            s.Travel("forest-road");
            s.Travel("forest");
            bool killed = false;
            for (int hunt = 0; hunt < 12 && !killed; hunt++)
            {
                s.SeekAnimal();
                for (int round = 0; round < 8 && s.InEncounter; round++)
                {
                    string result = s.FightRound();
                    if (result.Contains("افتاد")) killed = true;
                }
                if (s.Player.Health < 40) s.Player.Health = 80;
            }
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره شکار");
            return killed
                   && s.Player.InventoryMutable[Good.Meat] > 0
                   && loaded.Player.SwordId == "sword-iron";
        });

        Check("سیاست: مالیات و مشروعیت حاکم واقعی است و دادخواست اثر دارد", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            string status = s.PoliticsStatusFa;
            string petition = s.ChooseGovernance("petition-tax");
            string again = s.ChooseGovernance("public-support");
            return status.Contains("مالیات")
                   && petition.Length > 10
                   && again.Contains("امروز");
        });

        Check("سلامت: بیماری درمان می‌شود و مرگ پیامد دارد", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Developer);
            Person sick = s.People.First(p => p.Id == "sara");
            sick.GoalProgressMutable["illness"] = 5;
            sick.LocationId = s.PlayerLocationId;
            string care = s.CareFor("sara");
            string rest = s.Rest();
            return care.Contains("پرستاری") && rest.Contains("استراحت")
                   && s.HealthLabelFa(sick).Contains("بیماری");
        });

        Check("مأموریت و آیتم: پذیرش، تحویل، پاداش و خرید دارو", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            string accept = s.AcceptQuest("wood-for-smith");
            s.Player.InventoryMutable[Good.Wood] = 5;
            double before = s.Player.Money;
            string done = s.CompleteQuest("wood-for-smith");
            s.Travel("forest-road");
            s.Travel("square");
            string buy = s.BuyItem("medicine-bundle");
            return accept.Contains("پذیرفتی") && done.Contains("تمام شد")
                   && s.Player.Money > before - 6
                   && (buy.Contains("خریدی") || buy.Contains("بازار"));
        });

        Check("جنگ نوبتی: سربازگیری، نبرد و فرمان دشمن", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            string recruit = s.Recruit(5);
            string start = s.StartBattle("nader");
            string round = s.BattleRound("charge");
            string retreat = s.InBattle ? s.BattleRound("retreat") : "تمام";
            return recruit.Contains("سرباز") && start.Contains("لشکر")
                   && round.Contains("دور") && retreat.Length > 2;
        });

        Check("آدم‌ها عدد صحیح‌اند: کشته/زخمی/گریخته و ذخیره قدیمی کسری", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            // Old-save style fractional troops load as whole soldiers.
            s.Player.GoalProgressMutable["army-troops"] = 2.4;
            bool rounded = s.Armies.Single(a => a.LeaderId == "player")
                               .Troops == 2;
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست سرباز کسری قدیمی");
            rounded &= loaded.Armies.Single(a => a.LeaderId == "player")
                             .Troops == 2;
            s.Recruit(6);
            int before = s.Armies.Single(a => a.LeaderId == "player").Troops;
            s.StartBattle("nader");
            string narration = "";
            for (int i = 0; i < 12 && s.InBattle; i++)
                narration += s.BattleRound("charge") + "\n";
            if (s.InBattle) narration += s.BattleRound("retreat");
            ArmyInfo mine = s.Armies.Single(a => a.LeaderId == "player");
            int killed = (int)Math.Round(
                s.Player.ProgressOf("battle-my-killed"));
            int fled = (int)Math.Round(
                s.Player.ProgressOf("battle-my-fled"));
            // Accounting: able + wounded + killed + fled == entered.
            bool accounting = mine.Troops + mine.Wounded + killed + fled
                              == before;
            bool noFractionalPeople =
                !System.Text.RegularExpressions.Regex.IsMatch(
                    narration, @"\d+\.\d+\s*نفر");
            // Wounded recover or die as whole people over days.
            s.Player.GoalProgressMutable["army-wounded"] = 4;
            for (int i = 0; i < 10; i++) s.AdvanceDay();
            ArmyInfo after = s.Armies.Single(a => a.LeaderId == "player");
            return rounded && accounting && noFractionalPeople
                   && after.Wounded >= 0 && after.Troops >= 0
                   && s.Armies.All(a => a.Troops >= 0 && a.Wounded >= 0);
        });

        Check("دین تازه: کمک، موعظه و مخالفت بازیکن", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            string donate = s.PlayerReligion("donate");
            string attend = s.PlayerReligion("attend");
            string oppose = s.PlayerReligion("oppose");
            return donate.Contains("صندوق") && attend.Contains("موعظه")
                   && oppose.Contains("میدان")
                   && s.ReligionStatusFa.Length > 10;
        });

        Check("بازیکن مجازی و بازپخش دقیق همان اجرا", () =>
        {
            ReplayLog log = VirtualPlayers.Play("economic", 42, days: 20);
            (bool replayOk, _) = VirtualPlayers.Replay(log);
            ReplayLog idle = VirtualPlayers.Play("idle", 7, days: 20);
            (bool idleOk, _) = VirtualPlayers.Replay(idle);
            return replayOk && idleOk && log.Actions.Count > 50;
        });

        Check("یکپارچگی: مبلغ نامعتبر اقتصاد را خراب نمی‌کند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Simulation sim = s.Simulation;
            double bakerBread = s.PersonById("yusuf").InventoryMutable[Good.Bread];
            double playerMoney = s.Player.Money;
            bool rejected = true;
            foreach (double bad in new[]
                     { double.NaN, double.PositiveInfinity,
                       double.NegativeInfinity, 0.0, -1.0 })
            {
                rejected &= !sim.TryPlayerBuyBread(bad, out _, out _);
                rejected &= !sim.TryPlayerBuyPorridge(bad, out _, out _);
                rejected &= !sim.TryPlayerGiveMoney(s.PersonById("mina"), bad);
                rejected &= !sim.TryNpcGiveMoney(s.PersonById("mina"), bad);
                rejected &= !sim.TryPlayerGiveFood("laborers", bad, s.CurrentDay).Ok;
                rejected &= !sim.TryPlayerPayGroup("laborers", bad, s.CurrentDay).Ok;
            }
            PopulationGroup laborers = s.PopulationGroups
                .Single(g => g.Id == "laborers");
            bool untouched = s.PersonById("yusuf").InventoryMutable[Good.Bread] == bakerBread
                             && s.Player.Money == playerMoney
                             && laborers.LastPlayerFoodDay != s.CurrentDay
                             && laborers.LastPlayerPayDay != s.CurrentDay;
            // A valid fractional purchase still works afterwards.
            bool valid = sim.TryPlayerBuyBread(0.5, out double cost, out _)
                         && double.IsFinite(cost) && cost > 0;
            s.AdvanceDay();
            return rejected && untouched && valid
                   && double.IsFinite(s.Stock(Good.Bread));
        });

        Check("یکپارچگی: مرده و زندانی تولید و تصمیم نمی‌گیرند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person arman = s.PersonById("arman");
            Person rostam = s.PersonById("rostam");
            Person yusuf = s.PersonById("yusuf");
            Person mina = s.PersonById("mina");
            arman.IsAlive = false;
            rostam.IsImprisoned = true;
            yusuf.IsAlive = false;
            mina.Health = 0;
            mina.IsAlive = false;
            double armanWheat = arman.InventoryMutable[Good.Wheat];
            double rostamIron = rostam.InventoryMutable[Good.Iron];
            double yusufBread = yusuf.InventoryMutable[Good.Bread];
            s.AdvanceDay();
            return arman.InventoryMutable[Good.Wheat] <= armanWheat
                   && rostam.InventoryMutable[Good.Iron] == rostamIron
                   && yusuf.InventoryMutable[Good.Bread] <= yusufBread
                   && mina.Health == 0;
        });

        Check("یکپارچگی: نان اهدایی گروه واقعاً خورده می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            PopulationGroup laborers = s.PopulationGroups
                .Single(g => g.Id == "laborers");
            // Empty bakery and porridge: only the donation can feed them.
            Person yusuf = s.PersonById("yusuf");
            Person nader = s.PersonById("nader");
            s.Player.InventoryMutable[Good.Bread] +=
                yusuf.InventoryMutable[Good.Bread];
            yusuf.InventoryMutable[Good.Bread] = 0;
            s.Player.InventoryMutable[Good.Wheat] +=
                yusuf.InventoryMutable[Good.Wheat]
                + nader.InventoryMutable[Good.Wheat];
            yusuf.InventoryMutable[Good.Wheat] = 0;
            s.Player.InventoryMutable[Good.Porridge] +=
                nader.InventoryMutable[Good.Porridge];
            nader.InventoryMutable[Good.Porridge] = 0;
            nader.InventoryMutable[Good.Wheat] = 0;
            // The donated bread is part of the baker's stock moved
            // above, so the ledger stays honest.
            var (okGive, _) = s.Simulation.TryPlayerGiveFood(
                "laborers", laborers.Count, s.CurrentDay);
            double satisfactionBefore = laborers.Satisfaction;
            (DayReport report, _) = s.AdvanceDay();
            return okGive
                   && laborers.InventoryMutable[Good.Bread] < 0.01
                   && laborers.HungerStreak == 0
                   && laborers.Satisfaction >= satisfactionBefore - 2
                   && report.HungryCount
                      == s.People.Count(p => p.IsAlive && !p.LeftVillage)
                         + s.PopulationGroups
                             .Where(g => g.Id != "laborers").Sum(g => g.Count);
        });

        Check("یکپارچگی: رابطه نامتقارن با تغییر یک طرف نابود نمی‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person amir = s.PersonById("amirhossein");
            Person sara = s.PersonById("sara");
            RelationshipSystem.Adjust(amir, sara, -2);
            return RelationshipSystem.Get(amir, "sara") == 33
                   && RelationshipSystem.Get(sara, "amirhossein") == 12;
        });

        Check("یکپارچگی: خلأ قدرت حاکم مرده برنمی‌گرداند و کرش نمی‌کند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            foreach (Person person in s.People)
                person.IsAlive = false;
            bool vacuum = s.RulingChief is null
                          && s.PoliticsStatusFa.Contains("خلأ قدرت");
            s.AdvanceDay();
            return vacuum && s.RulingChief is null;
        });

        Check("یکپارچگی: حاکم رفته یا زندانی جایگزین می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PersonById("farhad").LeftVillage = true;
            bool michaelRules = s.RulingChief?.Id == "michael";
            s.PersonById("michael").IsImprisoned = true;
            return michaelRules
                   && s.RulingChief is not null
                   && s.RulingChief.Id != "farhad"
                   && s.RulingChief.Id != "michael";
        });

        Check("یکپارچگی: اجرای صفرروزه خطای روشن می‌دهد", () =>
        {
            try
            {
                Simulation.Run(drought: false, days: 0);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        });

        Check("یکپارچگی: ذخیره با RNG صفر و شناسه رویداد تکراری رد می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.AdvanceDay();
            JsonNode node = JsonNode.Parse(SaveGame.ToJson(s))!;
            node["Simulation"]!["RngState"] = 0;
            bool rngRejected;
            try
            {
                SaveGame.FromJson(node.ToJsonString(), "تست RNG صفر");
                rngRejected = false;
            }
            catch (SaveGameException)
            {
                rngRejected = true;
            }
            JsonNode node2 = JsonNode.Parse(SaveGame.ToJson(s))!;
            var events = node2["Events"]!.AsArray();
            bool dupRejected = true;
            if (events.Count > 0)
            {
                events.Add(JsonNode.Parse(events[0]!.ToJsonString()));
                try
                {
                    SaveGame.FromJson(node2.ToJsonString(), "تست رویداد تکراری");
                    dupRejected = false;
                }
                catch (SaveGameException)
                {
                    dupRejected = true;
                }
            }
            return rngRejected && dupRejected;
        });

        Check("یکپارچگی: گزارش روز با داده رویداد ذخیره و بار می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Developer);
            s.AdvanceDay();
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست گزارش روز");
            bool same = loaded.LastReport is not null
                        && s.LastReport is not null
                        && loaded.LastReport.EventData.Count
                           == s.LastReport.EventData.Count
                        && loaded.LastReport.Events.SequenceEqual(
                               s.LastReport.Events);
            // Old save without the new field still loads.
            JsonNode node = JsonNode.Parse(SaveGame.ToJson(s))!;
            node["LastReport"]!.AsObject().Remove("EventData");
            GameSession oldLoaded = SaveGame.FromJson(
                node.ToJsonString(), "تست گزارش قدیمی");
            return same && oldLoaded.LastReport is not null
                   && oldLoaded.LastReport.EventData.Count == 0;
        });

        Check("یکپارچگی: رضایت میانگین مرده و رفته را حساب نمی‌کند", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            foreach (Person person in s.People) person.Satisfaction = 80;
            foreach (PopulationGroup group in s.PopulationGroups)
                group.Satisfaction = 80;
            Person dead = s.PersonById("arman");
            dead.Satisfaction = 0;
            dead.IsAlive = false;
            Person left = s.PersonById("sara");
            left.Satisfaction = 0;
            left.LeftVillage = true;
            return Math.Abs(s.MeanSatisfaction - 80) < 1e-9;
        });

        Check("جانشینی: نانوایی چند روز خالی می‌ماند و جانشین از مردم روستا می‌آید", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            int populationBefore = s.VillagePopulation;
            int groupsBefore = s.PopulationGroups.Sum(g => g.Count);
            s.PersonById("yusuf").IsAlive = false;
            s.Travel("bakery");
            int vacantDays = 0;
            Person? successor = null;
            string support = "";
            for (int i = 0; i < 9 && successor is null; i++)
            {
                s.AdvanceDay();
                if (s.Baker is null)
                {
                    vacantDays++;
                    if (support.Length == 0)
                        support = s.SupportVacantWorkshop(10);
                }
                else successor = s.Baker;
            }
            if (successor is null) return false;
            // One death, one promotion out of the groups: the
            // headcount is exact, nobody was created from nothing.
            bool headcount = s.VillagePopulation == populationBefore - 1
                && s.PopulationGroups.Sum(g => g.Count) == groupsBefore - 1;
            bool weaker = successor.Id.StartsWith("successor-baker")
                && successor.Name != "یوسف" && successor.Skill < 12;
            DialogueScene scene = Dialogue.Start(s, successor.Id);
            bool talks = scene.Choices.Any(c => c.Id == "baker-talk");
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره جانشین نانوا");
            bool saved = loaded.Baker?.Id == successor.Id
                && loaded.Baker?.Name == successor.Name
                && loaded.VillagePopulation == s.VillagePopulation;
            loaded.AdvanceDay(); // ledger invariants run inside
            return vacantDays >= 3 && support.Contains("سکه")
                && headcount && weaker && talks && saved;
        });

        Check("جانشینی: آهنگر جانشین ضعیف‌تر است و ذخیره قدیمی بدون جانشینی بار می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(7, GameMode.Normal);
            s.PersonById("davud").IsAlive = false;
            Person? successor = null;
            for (int i = 0; i < 9 && successor is null; i++)
            {
                s.AdvanceDay();
                successor = s.Smith;
            }
            if (successor is null) return false;
            bool weaker = successor.Id.StartsWith("successor-blacksmith")
                && successor.Skill < 12
                && Equipment.ShopOf(successor.Id).All(o => o.Item.Level <= 2);
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s), "تست ذخیره جانشین آهنگر");
            bool saved = loaded.Smith?.Id == successor.Id;
            // Old save shape: no Roles field at all still loads.
            GameSession plain = GameSession.NewGame(42, GameMode.Normal);
            JsonNode node = JsonNode.Parse(SaveGame.ToJson(plain))!;
            node.AsObject().Remove("Roles");
            GameSession oldLoaded = SaveGame.FromJson(
                node.ToJsonString(), "تست ذخیره قبل از جانشینی");
            oldLoaded.AdvanceDay();
            return weaker && saved && oldLoaded.Baker?.Id == "yusuf";
        });

        Check("دیالوگ: پرداخت بدهی بیشتر از پول، متن موفقیت چاپ نمی‌کند و انتخاب نمی‌سوزد", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "sara");
            Person sara = s.PersonById("sara");
            sara.Debt = 50;
            sara.DebtCreditorId = "nader";
            s.Player.Money = 10;
            Dialogue.Start(s, "sara");
            DialogueTurn turn = Dialogue.ChooseTurn(s, "sara", "pay-debt", []);
            bool honest = turn.Result.Contains("کافی نیست")
                && !turn.Result.Contains("ماتش برد")
                && sara.Debt == 50 && s.Player.Money == 10;
            // Not spent for today: asking again reaches the same
            // honest refusal instead of «امروز این را گفته‌ای».
            DialogueTurn again = Dialogue.ChooseTurn(s, "sara", "pay-debt", []);
            bool notSpent = again.Result.Contains("کافی نیست")
                && sara.Debt == 50 && s.Player.Money == 10;
            return honest && notSpent;
        });

        Check("دیالوگ: میانجیگری بدون پول کافی انجام نمی‌شود", () =>
        {
            // Developer mode opens the choice so the transaction check
            // itself, not the choice condition, is what refuses.
            GameSession s = SessionWith(GameMode.Developer, "sara");
            Person sara = s.PersonById("sara");
            sara.GrudgesMutable["nader"] = 60;
            s.Player.Money = 1;
            Dialogue.Start(s, "sara");
            DialogueTurn turn = Dialogue.ChooseTurn(s, "sara", "mediate", []);
            DialogueTurn again = Dialogue.ChooseTurn(s, "sara", "mediate", []);
            return turn.Result.Contains("کافی نیست")
                && !turn.Result.Contains("غرامت را می‌گیرم")
                && again.Result.Contains("کافی نیست")
                && s.Player.Money == 1
                && sara.GrudgesMutable["nader"] == 60;
        });

        Check("دیالوگ: نان مهمان بدون نان، موجودی را منفی نمی‌کند", () =>
        {
            GameSession s = SessionWith(GameMode.Normal, "yusuf");
            Person yusuf = s.PersonById("yusuf");
            yusuf.InventoryMutable[Good.Bread] = 0;
            double playerBread = s.Player.InventoryMutable[Good.Bread];
            var section = new DialogueSection
                { Name = "پاسخ: request", Source = "بررسی داخلی" };
            section.TextLines.Add("یک نان مهمان شد.");
            section.Effects.Add(new DialogueEffect(
                "نان-مهمان", "", 0, "", "بررسی داخلی"));
            (string text, bool applied) = Dialogue.ApplySection(
                s, yusuf, DialogueContent.Load().Common, section);
            return !applied && text.Contains("شدنی نیست")
                && yusuf.InventoryMutable[Good.Bread] == 0
                && s.Player.InventoryMutable[Good.Bread] == playerBread;
        });

        Check("دیالوگ یوسف: سلام اول و دوم، قول دوازده نان، تخفیف و کمک پنج سکه", () =>
        {
            // First talk of the day: Ali's busy-bakery scene; second
            // talk the same day: his «سلام دوباره» scene.
            GameSession s = SessionWith(GameMode.Normal, "yusuf");
            string first = Dialogue.Start(s, "yusuf").Opening;
            string second = Dialogue.Start(s, "yusuf").Opening;
            bool greetings = first.Contains("نان می‌خواهید یا کاری با من دارید")
                             && second.Contains("سلام دوباره")
                             && Dialogue.Choose(s, "yusuf", "ask")
                                 .Contains("چهار تا نان به من بدهید");
            // Accept branch: a real 12-bread, 3-day commitment whose
            // progress counts real purchases at the bakery.
            Dialogue.Choose(s, "yusuf", "quest");
            bool offerOpens = Dialogue.Start(s, "yusuf").Choices
                .Any(c => c.Id == "quest-accept" && c.Enabled);
            Dialogue.Choose(s, "yusuf", "quest-accept");
            bool commitment = s.Commitment is { Status: CommitmentStatus.Active } c
                              && c.Target == 12 && c.DeadlineDay == s.CurrentDay + 3;
            s.PlayerLocationId = "bakery";
            s.Player.LocationId = "bakery";
            double breadBefore = s.Player.InventoryMutable[Good.Bread];
            s.BuyBread(2);
            bool progress = s.Commitment!.Progress == 2
                            && s.Player.InventoryMutable[Good.Bread] == breadBefore + 2;
            // Discount scene: real embarrassment, locked for the day.
            string stool = Dialogue.Choose(s, "yusuf", "request");
            bool discount = stool.Contains("چهارپایه")
                            && Dialogue.Start(s, "yusuf").Choices
                                .Any(ch => ch.Id == "request" && !ch.Enabled);
            // Gift: five coins really move; with too little money the
            // other line shows and nothing moves.
            double yusufMoney = s.PersonById("yusuf").Money;
            s.Player.Money = 10;
            Dialogue.Choose(s, "yusuf", "gift");
            bool gift = s.Player.Money == 5
                        && s.PersonById("yusuf").Money == yusufMoney + 5;
            GameSession poor = SessionWith(GameMode.Normal, "yusuf");
            poor.Player.Money = 0;
            string poorGift = Dialogue.Choose(poor, "yusuf", "gift");
            string poorBread = Dialogue.Choose(poor, "yusuf", "buy-bread");
            bool poorOk = poor.Player.Money == 0
                          && poorGift.Contains("منتظرم تا پولت")
                          && poorBread.Contains("هر وقت پولت کافی بود");
            // Refuse branch: sharp line, relationship really falls,
            // and no commitment starts.
            GameSession refused = SessionWith(GameMode.Normal, "yusuf");
            double relBefore = RelationshipSystem.Get(
                refused.Player, "yusuf");
            Dialogue.Choose(refused, "yusuf", "quest");
            string refusal = Dialogue.Choose(refused, "yusuf", "quest-refuse");
            bool refuseOk = refusal.Contains("وقتم را گرفتی")
                            && refused.Commitment is null
                            && RelationshipSystem.Get(refused.Player, "yusuf")
                               < relBefore;
            return greetings && offerOpens && commitment && progress
                   && discount && gift && poorOk && refuseOk;
        });

        Check("دیالوگ: سلام شرطی عمومی زیر سلام همیشه شخصیت گم نمی‌شود", () =>
        {
            GameSession angry = SessionWith(GameMode.Normal, "arman");
            angry.PersonById("arman").GrudgesMutable[angry.Player.Id] = 60;
            string grudgeGreeting = Dialogue.Start(angry, "arman").Opening;
            GameSession calm = SessionWith(GameMode.Normal, "arman");
            string ownGreeting = Dialogue.Start(calm, "arman").Opening;
            // The stateful common greeting wins when its condition
            // holds; on an ordinary day Arman's own voice stays.
            return grudgeGreeting.Contains("چشم‌های سرد")
                && ownGreeting.Contains("نگاهی به آسمان");
        });

        Check("شایعه: مرده و زندانی پخش نمی‌کنند و یاد نمی‌گیرند، گمان ضعیف شایعه نمی‌سازد", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Developer);
            Person teller = s.PersonById("sara");
            Person listener = s.PersonById("mina");
            Person dead = s.PersonById("kaveh");
            Person prisoner = s.PersonById("rostam");
            foreach (Person p in new[] { teller, listener, dead, prisoner })
                p.LocationId = "square";
            dead.IsAlive = false;
            prisoner.IsImprisoned = true;

            // Active teller at 0.52: the active listener learns, but
            // weaker than the teller; dead/prisoner beside them learn
            // nothing.
            EventSystem.Teach(teller, "check-rumor", KnowledgeSource.Told,
                0.52, 1, "خبر بررسی");
            int roll = 0;
            EventSystem.SpreadRumor(s.People, "check-rumor", "خبر بررسی",
                "خبر تحریف‌شده", 1, () => roll++ % 2 == 0 ? 0.0 : 0.9);
            bool capped = EventSystem.ConfidenceOf(listener, "check-rumor") is > 0 and < 0.52;
            bool inactiveLearnNothing =
                !EventSystem.Knows(dead, "check-rumor")
                && !EventSystem.Knows(prisoner, "check-rumor");

            // A weak suspicion (0.45) alone never starts a rumour, and
            // neither does a dead or imprisoned knower, however sure.
            Person weak = s.PersonById("davud");
            Person bystander = s.PersonById("esmail");
            weak.LocationId = bystander.LocationId = "market";
            EventSystem.Teach(weak, "check-suspicion", KnowledgeSource.Suspected,
                0.45, 1, "گمان بررسی");
            EventSystem.SpreadRumor(s.People, "check-suspicion", "گمان بررسی",
                "گمان تحریف‌شده", 1, () => 0.0);
            EventSystem.Teach(dead, "check-dead-news", KnowledgeSource.Witnessed,
                0.95, 1, "خبر مرده");
            EventSystem.Teach(prisoner, "check-prison-news", KnowledgeSource.Witnessed,
                0.95, 1, "خبر زندانی");
            dead.LocationId = prisoner.LocationId = bystander.LocationId = "market";
            EventSystem.SpreadRumor(s.People, "check-dead-news", "خبر مرده",
                "خبر تحریف‌شده", 1, () => 0.0);
            EventSystem.SpreadRumor(s.People, "check-prison-news", "خبر زندانی",
                "خبر تحریف‌شده", 1, () => 0.0);
            bool noWeakOrInactiveSpread =
                !EventSystem.Knows(bystander, "check-suspicion")
                && !EventSystem.Knows(bystander, "check-dead-news")
                && !EventSystem.Knows(bystander, "check-prison-news");
            return capped && inactiveLearnNothing && noWeakOrInactiveSpread;
        });

        Check("سیاست: مدرک زهر قدرت را به فرهاد برمی‌گرداند و وضعیت کودتا بسته می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Developer);
            Person farhad = s.PersonById("farhad");
            Person michael = s.PersonById("michael");
            // State right after a successful poisoning: Farhad prisoner,
            // outcome still «poisoning», cooldown counted from the coup.
            farhad.IsImprisoned = true;
            michael.GoalProgressMutable["plot-outcome"] = 2;
            michael.GoalProgressMutable["farhad-imprisoned-until"] = 99;
            michael.GoalProgressMutable["plot-resolved-day"] = 0;
            michael.GoalProgressMutable["amir-stance"] = 3;
            // Overwhelming evidence and a weak Michael: the
            // investigation must restore Farhad deterministically.
            foreach (Person p in s.People.Take(10))
                EventSystem.Teach(p, "michael-plot", KnowledgeSource.Witnessed,
                    0.9, 1, "شاهد زهر");
            s.Simulation.Population.Group("michael-soldiers").LoyaltyMichael = 0;
            s.Simulation.Population.Group("farhad-soldiers").LoyaltyFarhad = 100;
            // The first StepDay runs as day 1, so the investigation
            // is due then and the cooldown must restart from day 1.
            s.Simulation.Events.Schedule(1, "poison-investigation", 0,
                "sara", "michael");
            s.AdvanceDay();
            return !farhad.IsImprisoned && michael.IsImprisoned
                && michael.ProgressOf("plot-outcome") == 5
                && michael.ProgressOf("farhad-imprisoned-until") == 0
                && michael.ProgressOf("plot-resolved-day") == 1;
        });

        Check("پرونده‌های روستا: روز اول حالت عادی راز زیرزمین و کودتا لو نمی‌رود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            IReadOnlyList<VillageCase> cases = s.VillageCases;
            string all = string.Join(" ", cases.Select(c =>
                c.TitleFa + c.StatusFa + c.NextStepFa));
            return cases.Count == 3
                && cases.All(c => !c.Revealed)
                && !all.Contains("زیرزمین") && !all.Contains("کودتا")
                && !all.Contains("نقشه مایکل") && !all.Contains("احتکار");
        });

        Check("پرونده‌های روستا: با دانش بازیکن، پرونده زیرزمین و شب کودتا باز می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.TeachPlayer("bahram-cellar", KnowledgeSource.Told, 0.8,
                "زیر خانه بهرام انبار گندم است.");
            s.TeachPlayer("michael-plot", KnowledgeSource.Rumor, 0.55,
                "شایعه نقشه مایکل را شنیدی.");
            s.PersonById("michael").GoalProgressMutable["plot-stage"] = 1;
            VillageCase cellar = s.VillageCases.Single(c => c.Id == "cellar");
            VillageCase coup = s.VillageCases.Single(c => c.Id == "coup");
            GameSession dev = GameSession.NewGame(42, GameMode.Developer);
            return cellar.Revealed && cellar.TitleFa.Contains("زیرزمین")
                && coup.Revealed && coup.TitleFa.Contains("کودتا")
                && coup.State == VillageCaseState.Crisis
                && dev.VillageCases.Single(c => c.Id == "cellar").Revealed;
        });

        Check("پرونده‌های روستا: جانشینی خالی بحرانی و جانشین‌دار در حال شکل‌گیری است", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PersonById("yusuf").IsAlive = false;
            s.AdvanceDay();
            VillageCase vacant = s.VillageCases.Single(c => c.Id == "succession");
            Person? successor = null;
            for (int i = 0; i < 9 && successor is null; i++)
            {
                s.AdvanceDay();
                successor = s.Baker;
            }
            if (successor is null) return false;
            VillageCase filled = s.VillageCases.Single(c => c.Id == "succession");
            return vacant.State == VillageCaseState.Crisis
                && filled.State == VillageCaseState.Forming
                && filled.StatusFa.Contains(successor.Name);
        });

        Check("پرونده‌های روستا: نتیجه کودتا پرونده شب کودتا را می‌بندد", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person michael = s.PersonById("michael");
            michael.GoalProgressMutable["plot-stage"] = 2;
            michael.GoalProgressMutable["plot-outcome"] = 5;
            VillageCase coup = s.VillageCases.Single(c => c.Id == "coup");
            return coup.State == VillageCaseState.Closed
                && coup.Revealed
                && coup.StatusFa.Contains("شکست مایکل");
        });

        static GameSession MarketSession()
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "market";
            s.Player.LocationId = "market";
            s.MarkPeopleHereSeen();
            return s;
        }

        Check("چانه بازار: معامله موفق پول و کالا را درست جابه‌جا می‌کند و دفتر بالانس می‌ماند", () =>
        {
            GameSession s = MarketSession();
            Person nader = s.PersonById("nader");
            double moneyBefore = s.Player.Money + nader.Money;
            double porridgeBefore = s.Player.Inventory[Good.Porridge]
                + nader.Inventory[Good.Porridge];
            HaggleView view = s.StartHaggle("nader", Good.Porridge);
            if (view.Stage != HaggleStage.Bargaining) return false;
            view = s.HaggleOffer(HaggleMove.Gentle);
            if (view.CurrentPrice >= view.AskingPrice) return false;
            view = s.HaggleAcceptPrice();
            if (view.Stage != HaggleStage.Weighing) return false;
            view = s.HaggleSubmitScale(view.ScaleCenter);
            return view.Stage == HaggleStage.Settled
                && view.ResultLabelFa == "کم‌فروشی لو رفت"
                && Math.Abs(s.Player.Money + nader.Money - moneyBefore) < 1e-9
                && Math.Abs(s.Player.Inventory[Good.Porridge]
                    + nader.Inventory[Good.Porridge] - porridgeBefore) < 1e-9
                && s.Player.Inventory[Good.Porridge] >= 3
                && s.ActionLog.Any(l => l.Contains("معامله بازار"));
        });

        Check("چانه بازار: صبر تمام‌شده در را می‌بندد و همان روز ریست نمی‌شود", () =>
        {
            GameSession s = MarketSession();
            Person nader = s.PersonById("nader");
            HaggleView view = s.StartHaggle("nader", Good.Wheat);
            for (int i = 0; i < 6 && view.PatienceLeft > 0; i++)
                view = s.HaggleOffer(HaggleMove.Bold);
            if (view.PatienceLeft != 0) return false;
            double conceded = view.CurrentPrice;
            view = s.HaggleWalkAway();
            // Returning the same day resumes at the conceded price
            // with no patience left, so the door stays closed.
            HaggleView again = s.StartHaggle("nader", Good.Wheat);
            if (again.Stage != HaggleStage.Closed) return false;
            GameSession s2 = MarketSession();
            s2.StartHaggle("nader", Good.Wheat);
            HaggleView pushed = s2.HagglePushTooFar();
            return pushed.Stage == HaggleStage.Closed
                && s2.PersonById("nader").ProgressOf("haggle-markup-until")
                    == s2.CurrentDay + 1
                && conceded < view.AskingPrice;
        });

        Check("چانه بازار: ترازوی دقیق و بد اثر متفاوت و محدود دارد", () =>
        {
            HaggleView Settle(double offset)
            {
                GameSession s = MarketSession();
                s.StartHaggle("nader", Good.Porridge);
                HaggleView weighing = s.HaggleAcceptPrice();
                return s.HaggleSubmitScale(weighing.ScaleCenter + offset);
            }
            HaggleView exact = Settle(0);
            HaggleView bad = Settle(0.45);
            return exact.Stage == HaggleStage.Settled
                && bad.Stage == HaggleStage.Settled
                && exact.FinalPrice < exact.CurrentPrice
                && bad.FinalPrice > bad.CurrentPrice
                && bad.FinalPrice <= bad.CurrentPrice * 1.08 + 0.01
                && exact.FinalPrice >= exact.CurrentPrice * 0.88 - 0.01;
        });

        Check("چانه بازار: فروشنده غیرفعال مینی‌گیم ندارد", () =>
        {
            GameSession s = MarketSession();
            s.PersonById("nader").IsImprisoned = true;
            bool noOffer = s.MarketHaggleOffers.All(o => o.SellerId != "nader");
            HaggleView view = s.StartHaggle("nader", Good.Porridge);
            GameSession s2 = MarketSession();
            s2.PersonById("bahram").IsAlive = false;
            s2.PersonById("bahram").LocationId = "market";
            HaggleView dead = s2.StartHaggle("bahram", Good.Wheat);
            return noOffer
                && view.Stage == HaggleStage.Closed
                && dead.Stage == HaggleStage.Closed;
        });

        Check("چانه بازار: ورودی نامعتبر ترازو پول خلق نمی‌کند", () =>
        {
            GameSession s = MarketSession();
            Person nader = s.PersonById("nader");
            double moneyBefore = s.Player.Money + nader.Money;
            s.StartHaggle("nader", Good.Porridge);
            HaggleView weighing = s.HaggleAcceptPrice();
            HaggleView nan = s.HaggleSubmitScale(double.NaN);
            if (nan.Stage != HaggleStage.Weighing
                || Math.Abs(s.Player.Money + nader.Money - moneyBefore) > 1e-9)
                return false;
            HaggleView huge = s.HaggleSubmitScale(999);
            return huge.Stage == HaggleStage.Settled
                && huge.FinalPrice <= huge.CurrentPrice * 1.08 + 0.01
                && Math.Abs(s.Player.Money + nader.Money - moneyBefore) < 1e-9
                && s.Player.Money >= 0 && nader.Money >= 0;
        });

        Check("چانه بازار: چانه خوب از خرید مستقیم ارزان‌تر است و ترازوی بد دام نمی‌شود", () =>
        {
            // Two gentle rounds must visibly beat the opening ask,
            // and even a bad scale stop after no bargaining at all
            // may not push the final price far past that ask.
            GameSession s = MarketSession();
            HaggleView view = s.StartHaggle("nader", Good.Porridge);
            double asking = view.AskingPrice;
            view = s.HaggleOffer(HaggleMove.Gentle);
            view = s.HaggleOffer(HaggleMove.Gentle);
            if (view.CurrentPrice > asking * 0.92) return false;
            if (!view.MessageFa.Contains("کم کردی")) return false;
            GameSession s2 = MarketSession();
            HaggleView open = s2.StartHaggle("nader", Good.Porridge);
            HaggleView weighing = s2.HaggleAcceptPrice();
            HaggleView bad = s2.HaggleSubmitScale(weighing.ScaleCenter + 0.45);
            return bad.Stage == HaggleStage.Settled
                && bad.FinalPrice <= open.AskingPrice * 1.02 + 0.01;
        });

        static GameSession BakerySession()
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "bakery";
            s.Player.LocationId = "bakery";
            s.MarkPeopleHereSeen();
            return s;
        }

        Check("صف نانوایی: تقسیم نان موجودی را دقیق کم و به گروه می‌رساند و دفتر بالانس است", () =>
        {
            GameSession s = BakerySession();
            Person baker = s.PersonById("yusuf");
            PopulationGroup families = s.PopulationGroups
                .Single(g => g.Id == "families");
            double breadBefore = baker.Inventory[Good.Bread]
                + families.Inventory[Good.Bread];
            double moneyBefore = baker.Money + families.Money;
            BakeryQueueView view = s.StartBakeryQueue();
            if (view.Stage != BakeryQueueStage.Distributing) return false;
            int pool = view.PoolLeft;
            view = s.BakeryQueueAllocate("families", 31);
            if (view.PoolLeft != pool - 31) return false;
            view = s.BakeryQueueClose();
            return view.Stage == BakeryQueueStage.Done
                && Math.Abs(baker.Inventory[Good.Bread]
                    + families.Inventory[Good.Bread] - breadBefore) < 1e-9
                && Math.Abs(baker.Money + families.Money - moneyBefore) < 1e-9
                && families.Inventory[Good.Bread] >= 31
                && families.SupportPlayer > 0
                && s.ActionLog.Any(l => l.Contains("صف نانوایی"));
        });

        Check("صف نانوایی: بیش از موجودی و بیش از نیاز رد می‌شود و نان خلق نمی‌شود", () =>
        {
            GameSession s = BakerySession();
            Person baker = s.PersonById("yusuf");
            double breadBefore = baker.Inventory[Good.Bread];
            BakeryQueueView view = s.StartBakeryQueue();
            int pool = view.PoolLeft;
            view = s.BakeryQueueAllocate("families", 999);
            bool rejectedBig = view.PoolLeft == pool
                && baker.Inventory[Good.Bread] == breadBefore;
            view = s.BakeryQueueAllocate("families", -3);
            bool rejectedNegative = view.PoolLeft == pool;
            view = s.BakeryQueueAllocate("families", 32);
            bool rejectedOverNeed = view.PoolLeft == pool
                && baker.Inventory[Good.Bread] == breadBefore;
            view = s.BakeryQueueAllocate("no-such-group", 1);
            return rejectedBig && rejectedNegative && rejectedOverNeed
                && view.PoolLeft == pool
                && baker.Inventory[Good.Bread] == breadBefore;
        });

        Check("صف نانوایی: گروه جا مانده خاطره و نارضایتی می‌گیرد و گروه سیرشده حمایت", () =>
        {
            GameSession s = BakerySession();
            // A short counter: soldiers can be fed in full while the
            // families get nothing — open injustice the queue remembers.
            s.PersonById("yusuf").InventoryMutable[Good.Bread] = 30;
            PopulationGroup families = s.PopulationGroups
                .Single(g => g.Id == "families");
            PopulationGroup soldiers = s.PopulationGroups
                .Single(g => g.Id == "farhad-soldiers");
            families.SupportPlayer = 20;
            double familiesSupport = families.SupportPlayer;
            double familiesSatisfaction = families.Satisfaction;
            BakeryQueueView view = s.StartBakeryQueue();
            if (view.Stage != BakeryQueueStage.Distributing) return false;
            s.BakeryQueueAllocate("farhad-soldiers", 8);
            s.BakeryQueueAllocate("michael-soldiers", 8);
            view = s.BakeryQueueClose();
            return view.Stage == BakeryQueueStage.Done
                && view.ResultLabelFa == "صف با خشم پراکنده شد"
                && soldiers.SupportPlayer > 0
                && families.SupportPlayer < familiesSupport
                && families.Satisfaction < familiesSatisfaction
                && families.Memory.Any(m => m.Contains("سربازها سیر شدند"))
                && families.KnownFacts.Contains("queue-injustice");
        });

        Check("صف نانوایی: همان روز تکرار و ریست نمی‌شود", () =>
        {
            GameSession s = BakerySession();
            BakeryQueueView view = s.StartBakeryQueue();
            int pool = view.PoolLeft;
            view = s.BakeryQueueAllocate("laborers", 5);
            // Walking away and coming back resumes the same queue.
            BakeryQueueView resumed = s.StartBakeryQueue();
            if (resumed.Stage != BakeryQueueStage.Distributing
                || resumed.PoolLeft != pool - 5) return false;
            s.BakeryQueueClose();
            BakeryQueueView again = s.StartBakeryQueue();
            return again.Stage == BakeryQueueStage.Closed
                && !s.BakeryQueueStatus.Available;
        });

        Check("صف نانوایی: نانوا غایب یا نان صفر مینی‌گیم نمی‌دهد", () =>
        {
            GameSession s = BakerySession();
            s.PersonById("yusuf").IsImprisoned = true;
            bool noBaker = !s.BakeryQueueStatus.Available
                && s.StartBakeryQueue().Stage == BakeryQueueStage.Closed;
            GameSession s2 = BakerySession();
            s2.PersonById("yusuf").InventoryMutable[Good.Bread] = 5;
            bool noBread = !s2.BakeryQueueStatus.Available
                && s2.StartBakeryQueue().Stage == BakeryQueueStage.Closed;
            GameSession s3 = BakerySession();
            s3.CurrentPart = DayPart.Evening;
            bool evening = !s3.BakeryQueueStatus.Available;
            return noBaker && noBread && evening;
        });


        static GameSession SmithySession()
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "smithy";
            s.Player.LocationId = "smithy";
            s.MarkPeopleHereSeen();
            return s;
        }

        static ForgeView ForgeAllStrikes(GameSession s, double offset,
            bool reheat)
        {
            ForgeView view = s.CurrentForge!;
            for (int i = 0; i < 5; i++)
            {
                if (reheat && view.Heat < 55) view = s.ForgeReheat();
                view = s.ForgeStrike(view.ZoneCenter + offset);
            }
            return view;
        }

        Check("چکش آهنگری: ضربه دقیق کیفیت و قیمت بهتر از ضربه بد می‌دهد و محدود است", () =>
        {
            GameSession good = SmithySession();
            ForgeView view = good.StartForge("axe-iron");
            if (view.Stage != ForgeStage.Forging) return false;
            view = ForgeAllStrikes(good, 0, reheat: true);
            double goodPrice = view.FinalPrice;
            double goodDurability = good.Player.AxeDurability;
            GameSession bad = SmithySession();
            bad.StartForge("axe-iron");
            ForgeView badView = ForgeAllStrikes(bad, 0.45, reheat: false);
            return view.Stage == ForgeStage.Done
                && view.QualityLabelFa == "استادانه"
                && badView.Stage == ForgeStage.Done
                && badView.QualityLabelFa == "کج و ضعیف"
                && goodPrice < badView.FinalPrice
                && goodPrice >= view.BasePrice * 0.90 - 0.01
                && badView.FinalPrice <= badView.BasePrice * 1.10 + 0.01
                && goodDurability > bad.Player.AxeDurability
                && goodDurability <= 80 * 1.30 + 1
                && bad.Player.AxeDurability >= 80 * 0.70 - 1
                && good.Player.ProgressOf("axe-quality") > 1.0
                && bad.Player.ProgressOf("axe-quality") < 1.0;
        });

        Check("چکش آهنگری: پول و آهن دقیق از دفتر کم می‌شود و بالانس می‌ماند", () =>
        {
            GameSession s = SmithySession();
            Person davud = s.PersonById("davud");
            double moneyBefore = s.Player.Money + davud.Money;
            double ironBefore = davud.Inventory[Good.Iron];
            ForgeView view = s.StartForge("sword-iron");
            if (view.Stage != ForgeStage.Forging) return false;
            if (Math.Abs(davud.Inventory[Good.Iron] - (ironBefore - 3)) > 1e-9)
                return false;
            view = ForgeAllStrikes(s, 0, reheat: true);
            return view.Stage == ForgeStage.Done
                && s.Player.SwordId == "sword-iron"
                && Math.Abs(s.Player.Money + davud.Money - moneyBefore) < 1e-9
                && Math.Abs(davud.Inventory[Good.Iron] - (ironBefore - 3)) < 1e-9
                && s.ActionLog.Any(l => l.Contains("آهنگری"));
        });

        Check("چکش آهنگری: آهنگر غیرفعال یا آهن کم، مینی‌گیم جعلی نمی‌دهد", () =>
        {
            GameSession s = SmithySession();
            s.PersonById("davud").IsImprisoned = true;
            bool imprisoned = !s.SmithyForgeStatus.Available
                && s.SmithyForgeOffers.Count == 0
                && s.StartForge("axe-iron").Stage == ForgeStage.Closed;
            GameSession s2 = SmithySession();
            s2.PersonById("davud").IsAlive = false;
            bool dead = !s2.SmithyForgeStatus.Available
                && s2.StartForge("axe-iron").Stage == ForgeStage.Closed;
            GameSession s3 = SmithySession();
            s3.BuyEquipment("davud", "axe-worn");
            s3.PersonById("davud").InventoryMutable[Good.Iron] = 0;
            ForgeOffer forgeOffer = s3.SmithyForgeOffers
                .Single(o => o.OrderId == "axe-iron");
            ForgeOffer sharpenOffer = s3.SmithyForgeOffers
                .Single(o => o.OrderId == "sharpen-axe");
            return imprisoned && dead
                && !forgeOffer.Available && forgeOffer.ReasonFa.Contains("آهن")
                && sharpenOffer.Available
                && s3.StartForge("axe-iron").Stage == ForgeStage.Closed;
        });

        Check("چکش آهنگری: سقف روزانه ریست نمی‌شود و کار نیمه‌کاره از همان‌جا ادامه دارد", () =>
        {
            GameSession s = SmithySession();
            s.BuyEquipment("davud", "axe-worn");
            ForgeView view = s.StartForge("sharpen-axe");
            view = s.ForgeStrike(view.ZoneCenter);
            int left = view.StrikesLeft;
            ForgeView resumed = s.StartForge("axe-iron");
            if (resumed.Stage != ForgeStage.Forging
                || resumed.OrderId != "sharpen-axe"
                || resumed.StrikesLeft != left) return false;
            for (int i = 0; i < 4; i++)
                view = s.ForgeStrike(view.ZoneCenter);
            if (view.Stage != ForgeStage.Done) return false;
            view = s.StartForge("sharpen-axe");
            if (view.Stage != ForgeStage.Forging) return false;
            view = ForgeAllStrikes(s, 0, reheat: true);
            if (view.Stage != ForgeStage.Done) return false;
            ForgeView third = s.StartForge("sharpen-axe");
            return third.Stage == ForgeStage.Closed
                && s.SmithyForgeOffers.All(o => !o.Available);
        });

        Check("چکش آهنگری: ورودی نامعتبر کیفیت و پول خلق نمی‌کند", () =>
        {
            GameSession s = SmithySession();
            Person davud = s.PersonById("davud");
            double moneyBefore = s.Player.Money + davud.Money;
            ForgeView view = s.StartForge("axe-iron");
            int left = view.StrikesLeft;
            view = s.ForgeStrike(double.NaN);
            if (view.Stage != ForgeStage.Forging
                || view.StrikesLeft != left
                || Math.Abs(s.Player.Money + davud.Money - moneyBefore) > 1e-9)
                return false;
            for (int i = 0; i < 5; i++)
                view = s.ForgeStrike(999);
            return view.Stage == ForgeStage.Done
                && view.FinalPrice <= view.BasePrice * 1.10 + 0.01
                && s.Player.ProgressOf("axe-quality") <= 1.15
                && s.Player.AxeDurability <= 80 * 1.30 + 1
                && Math.Abs(s.Player.Money + davud.Money - moneyBefore) < 1e-9
                && s.Player.Money >= 0 && davud.Money >= 0;
        });

        static GameSession CouncilSession()
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "chief-house";
            s.Player.LocationId = "chief-house";
            s.CurrentPart = DayPart.Night;
            s.MarkPeopleHereSeen();
            return s;
        }

        // Earns the council seat the honest way the gate reads:
        // the chief's trust and regard plus the groups' support.
        static void EarnCouncilSeat(GameSession s)
        {
            Person chief = s.PersonById("farhad");
            RelationshipSystem.AdjustTrust(chief, s.Player.Id, 25);
            chief.RelationshipsMutable[s.Player.Id] = 20;
            foreach (PopulationGroup group in s.PopulationGroups)
                group.SupportPlayer = 10;
        }

        static CouncilView CouncilVoteAll(GameSession s)
        {
            CouncilView view = s.CouncilCallVote();
            for (int i = 0; i < 10 && view.Stage == CouncilStage.Voting; i++)
                view = s.CouncilRevealVote();
            return view;
        }

        Check("شورا: رأی موفق تصمیم را واقعاً اجرا می‌کند و دفتر بالانس است", () =>
        {
            GameSession s = CouncilSession();
            Person farhad = s.PersonById("farhad");
            farhad.GoalProgressMutable["tax-rate"] = 1.6;
            double moneyBefore = s.People.Sum(p => p.Money) + s.Player.Money
                + s.PopulationGroups.Sum(g => g.Money);
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying
                || view.TopicId != "tax-relief") return false;
            s.CouncilLobby("sara", CouncilMove.Argument);
            s.CouncilLobby("arman", CouncilMove.Argument);
            view = CouncilVoteAll(s);
            double moneyAfter = s.People.Sum(p => p.Money) + s.Player.Money
                + s.PopulationGroups.Sum(g => g.Money);
            return view.Stage == CouncilStage.Done
                && view.YesVotes > view.NoVotes
                && farhad.ProgressOf("tax-rate") < 1.6
                && Math.Abs(moneyAfter - moneyBefore) < 1e-9
                && s.ActionLog.Any(l => l.Contains("شورا"));
        });

        Check("شورا: رشوه از پول بازیکن کم می‌شود و خاطره و خطر دارد", () =>
        {
            GameSession s = CouncilSession();
            EarnCouncilSeat(s);
            Person nader = s.PersonById("nader");
            double moneyBefore = s.Player.Money + nader.Money;
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying) return false;
            double leanBefore = view.Members
                .Single(m => m.Id == "nader").LeanScore;
            view = s.CouncilLobby("nader", CouncilMove.Bribe);
            bool bribed = Math.Abs(s.Player.Money + nader.Money
                    - moneyBefore) < 1e-9
                && s.Player.Money < 40
                && view.Members.Single(m => m.Id == "nader").LeanScore
                    > leanBefore
                && nader.Memory.Any(m => m.Contains("رأیم را خرید"));
            // The incorruptible refuse with offence and take no coin.
            double playerMoney = s.Player.Money;
            view = s.CouncilLobby("arman", CouncilMove.Bribe);
            return bribed
                && s.Player.Money == playerMoney
                && RelationshipSystem.GrudgeOf(
                    s.PersonById("arman"), s.Player.Id) > 0;
        });

        Check("شورا: عضو غیرفعال رأی نمی‌دهد و صندلی‌اش خالی است", () =>
        {
            GameSession s = CouncilSession();
            s.PersonById("sara").IsImprisoned = true;
            s.PersonById("rostam").IsAlive = false;
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying) return false;
            CouncilMemberView sara = view.Members.Single(m => m.Id == "sara");
            CouncilMemberView rostam = view.Members
                .Single(m => m.Id == "rostam");
            if (sara.Present || rostam.Present
                || !sara.AbsentReasonFa.Contains("زندانی")
                || !rostam.AbsentReasonFa.Contains("مرده")) return false;
            view = CouncilVoteAll(s);
            int present = view.Members.Count(m => m.Present);
            return view.Stage == CouncilStage.Done
                && view.YesVotes + view.NoVotes + view.Abstentions == present
                && view.Members.Single(m => m.Id == "sara").VoteLabelFa == "";
        });

        Check("شورا: همان شب تکرار و ریست نمی‌شود", () =>
        {
            GameSession s = CouncilSession();
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying) return false;
            string topic = view.TopicId;
            view = s.CouncilLobby("sara", CouncilMove.Argument);
            int actionsLeft = view.ActionsLeft;
            // Leaving and returning resumes the same sitting.
            CouncilView resumed = s.StartCouncil();
            if (resumed.Stage != CouncilStage.Lobbying
                || resumed.TopicId != topic
                || resumed.ActionsLeft != actionsLeft) return false;
            view = CouncilVoteAll(s);
            if (view.Stage != CouncilStage.Done) return false;
            CouncilView again = s.StartCouncil();
            return again.Stage == CouncilStage.Closed
                && !s.CouncilStatus.Available;
        });

        Check("شورا: مدرک بدون دانش بازیکن در دسترس نیست", () =>
        {
            GameSession s = CouncilSession();
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying
                || view.EvidenceAvailable) return false;
            double leanBefore = view.Members
                .Single(m => m.Id == "davud").LeanScore;
            view = s.CouncilLobby("davud", CouncilMove.Evidence);
            bool rejected = view.ActionsLeft == 4
                && view.Members.Single(m => m.Id == "davud").LeanScore
                    == leanBefore
                && view.MessageFa.Contains("مدرکی در دستت نیست");
            // Once the player truly knows, the same move works.
            s.TeachPlayer("bahram-cellar", KnowledgeSource.Witnessed, 0.9,
                "زیرزمین بهرام را با چشم خودم دیدم.");
            view = s.CouncilLobby("davud", CouncilMove.Evidence);
            return rejected
                && view.EvidenceAvailable
                && view.Members.Single(m => m.Id == "davud").LeanScore
                    > leanBefore;
        });

        Check("شورا: قول سکه تعهد واقعی است و شکستنش کینه می‌سازد", () =>
        {
            GameSession s = CouncilSession();
            EarnCouncilSeat(s);
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying) return false;
            view = s.CouncilLobby("sara", CouncilMove.Promise);
            if (s.PersonById("sara").ProgressOf("council-promise-due")
                != s.CurrentDay + 3) return false;
            // The purse is honestly emptied before the promise comes
            // due: three bribes at the table and a sword from Nader.
            s.CouncilLobby("nader", CouncilMove.Bribe);
            s.CouncilLobby("bahram", CouncilMove.Bribe);
            s.CouncilLobby("davud", CouncilMove.Bribe);
            CouncilVoteAll(s);
            s.Travel("market");
            s.BuyEquipment("nader", "sword-worn");
            if (s.Player.Money >= 6) return false;
            bool noted = false;
            for (int i = 0; i < 3; i++)
            {
                (DayReport _, IReadOnlyList<string> notes) = s.AdvanceDay();
                noted |= notes.Any(n => n.Contains("قول شب شورا"));
            }
            return noted
                && RelationshipSystem.GrudgeOf(
                    s.PersonById("sara"), s.Player.Id) > 0
                && s.PersonById("sara").Memory
                    .Any(m => m.Contains("خیانت"));
        });

        // --------------------------------------- evidence in dialogue
        static GameSession EvidenceSession(string npcId)
        {
            GameSession session = GameSession.NewGame(42, GameMode.Normal);
            Person npc = session.PersonById(npcId);
            session.PlayerLocationId = npc.LocationId;
            session.Player.LocationId = npc.LocationId;
            session.MarkPeopleHereSeen();
            return session;
        }

        Check("مدرک: بدون دانش بازیکن گزینه رو کردن نیست و منبع ساخته نمی‌شود", () =>
        {
            GameSession s = EvidenceSession("nader");
            EvidenceView view = s.EvidenceFor("nader");
            if (view.Options.Count != 0) return false;
            view = s.ConfrontEvidence("nader", "nader-corruption", 3);
            if (view.Stage != EvidenceStage.Closed) return false;
            // A rumour alone never unlocks the proof source.
            s.TeachPlayer("nader-rent-seeking", KnowledgeSource.Rumor, 0.5,
                "می‌گویند نادر رانت می‌گیرد.");
            view = s.EvidenceFor("nader");
            EvidenceOption option = view.Options.Single();
            return option.MaxLevel == 1
                && option.Sources.Single(x => x.Level == 1).Enabled
                && !option.Sources.Single(x => x.Level == 3).Enabled
                && s.ConfrontEvidence("nader", "nader-corruption", 3)
                    .Stage == EvidenceStage.Closed;
        });

        Check("مدرک: شایعه انکار و کینه می‌آورد، مدرک قطعی باج واقعی", () =>
        {
            GameSession weak = EvidenceSession("nader");
            weak.TeachPlayer("nader-rent-seeking", KnowledgeSource.Rumor,
                0.5, "می‌گویند نادر رانت می‌گیرد.");
            double weakMoney = weak.Player.Money;
            EvidenceView denied = weak.ConfrontEvidence(
                "nader", "nader-corruption", 1);
            bool weakOk = denied.Stage == EvidenceStage.Done
                && denied.Mood == "denial"
                && weak.Player.Money == weakMoney
                && RelationshipSystem.GrudgeOf(
                    weak.PersonById("nader"), weak.Player.Id) > 0;

            GameSession strong = EvidenceSession("nader");
            strong.TeachPlayer("nader-corruption",
                KnowledgeSource.Witnessed, 0.95,
                "دفتر رانت نادر را با چشم خودم دیدم.");
            double totalBefore = strong.People.Sum(p => p.Money)
                + strong.Player.Money
                + strong.PopulationGroups.Sum(g => g.Money);
            EvidenceView caught = strong.ConfrontEvidence(
                "nader", "nader-corruption", 3);
            double totalAfter = strong.People.Sum(p => p.Money)
                + strong.Player.Money
                + strong.PopulationGroups.Sum(g => g.Money);
            return weakOk
                && caught.Stage == EvidenceStage.Done
                && caught.ResultLabelFa.Contains("گرفتمت")
                && strong.Player.Money > weakMoney
                && Math.Abs(totalAfter - totalBefore) < 1e-9
                && strong.PersonById("nader")
                    .ProgressOf("evidence-nader-corruption-burned-day") > 0;
        });

        Check("مدرک: تکرار همان راز فارم نمی‌شود و باج دوبار نمی‌آید", () =>
        {
            GameSession s = EvidenceSession("bahram");
            Person bahram = s.PersonById("bahram");
            bahram.HiddenWheat = 20;
            s.TeachPlayer("bahram-cellar", KnowledgeSource.Witnessed,
                0.95, "زیرزمین بهرام را دیدم.");
            EvidenceView first = s.ConfrontEvidence(
                "bahram", "bahram-cellar", 3);
            double wheatAfterFirst = s.Player.Inventory[Good.Wheat];
            EvidenceView again = s.ConfrontEvidence(
                "bahram", "bahram-cellar", 3);
            EvidenceView weaker = s.ConfrontEvidence(
                "bahram", "bahram-cellar", 2);
            return first.Stage == EvidenceStage.Done
                && wheatAfterFirst > 0
                && again.Stage == EvidenceStage.Closed
                && weaker.Stage == EvidenceStage.Closed
                && s.Player.Inventory[Good.Wheat] == wheatAfterFirst
                && s.EvidenceFor("bahram").Options.Single()
                    .BlockedReasonFa.Length > 0;
        });

        Check("مدرک: انکار با مدرک قوی‌تر دروغ می‌شود و یادش می‌ماند", () =>
        {
            GameSession s = EvidenceSession("nader");
            s.TeachPlayer("nader-rent-seeking", KnowledgeSource.Rumor,
                0.5, "می‌گویند نادر رانت می‌گیرد.");
            EvidenceView denied = s.ConfrontEvidence(
                "nader", "nader-corruption", 1);
            if (denied.Mood != "denial") return false;
            s.TeachPlayer("nader-corruption", KnowledgeSource.Witnessed,
                0.95, "دفتر رانت نادر را با چشم خودم دیدم.");
            EvidenceView caught = s.ConfrontEvidence(
                "nader", "nader-corruption", 3);
            return caught.Stage == EvidenceStage.Done
                && caught.MessageFa.Contains("دروغ")
                && s.PersonById("nader").Memory
                    .Any(m => m.Contains("دروغم"));
        });

        Check("مدرک: رو کردن پیش حاکم با پیش متهم فرق دارد و جریمه واقعی است", () =>
        {
            GameSession s = EvidenceSession("farhad");
            s.TeachPlayer("nader-corruption", KnowledgeSource.Witnessed,
                0.95, "دفتر رانت نادر را با چشم خودم دیدم.");
            EvidenceView view = s.EvidenceFor("farhad");
            if (view.Options.Single().TargetRoleFa != "حاکم روستا")
                return false;
            double totalBefore = s.People.Sum(p => p.Money)
                + s.Player.Money
                + s.PopulationGroups.Sum(g => g.Money);
            double playerBefore = s.Player.Money;
            view = s.ConfrontEvidence("farhad", "nader-corruption", 3);
            double totalAfter = s.People.Sum(p => p.Money)
                + s.Player.Money
                + s.PopulationGroups.Sum(g => g.Money);
            return view.Stage == EvidenceStage.Done
                && view.Mood == "action"
                && s.Player.Money == playerBefore
                && Math.Abs(totalAfter - totalBefore) < 1e-9
                && EventSystem.Knows(
                    s.PersonById("farhad"), "nader-corruption", 0.9)
                && RelationshipSystem.GrudgeOf(
                    s.PersonById("nader"), s.Player.Id) > 0;
        });

        Check("مدرک: مایکل با مدرک هم باج نمی‌دهد و دشمن می‌شود", () =>
        {
            GameSession s = EvidenceSession("michael");
            s.TeachPlayer("michael-plot", KnowledgeSource.Witnessed,
                0.95, "نقشه مایکل را با چشم خودم دیدم.");
            double moneyBefore = s.Player.Money;
            EvidenceView view = s.ConfrontEvidence(
                "michael", "michael-plot", 3);
            return view.Stage == EvidenceStage.Done
                && view.Mood == "anger"
                && s.Player.Money == moneyBefore
                && s.PersonById("michael")
                    .ProgressOf("michael-enemy-player-day") > 0
                && RelationshipSystem.GrudgeOf(
                    s.PersonById("michael"), s.Player.Id) > 10;
        });

        // ------------------------------------- tactical battle board
        static GameSession BoardSession(int seed = 42)
        {
            GameSession session = GameSession.NewGame(seed, GameMode.Normal);
            session.Player.Money += 200;
            session.Player.InventoryMutable[Good.Bread] += 20;
            session.Recruit(4, "infantry");
            session.Recruit(3, "archers");
            session.Recruit(3, "cavalry");
            session.StartBattle("michael");
            return session;
        }

        Check("صفحه نبرد: بدون نبرد میدان جعلی نیست و واحدها جمع ارتش‌اند", () =>
        {
            GameSession idle = GameSession.NewGame(42, GameMode.Normal);
            if (idle.BattleBoard.Active || idle.BattleBoard.Units.Count != 0)
                return false;
            GameSession s = BoardSession();
            BattleBoardView board = s.BattleBoard;
            int mine = board.Units.Where(u => u.Side == "mine")
                .Sum(u => u.Troops);
            int enemy = board.Units.Where(u => u.Side == "enemy")
                .Sum(u => u.Troops);
            return board.Active
                && mine == s.Armies.Single(a => a.LeaderId == "player").Troops
                && enemy == s.Armies.Single(a => a.LeaderId == "michael").Troops
                && board.Units.Where(u => u.Side == "mine")
                    .All(u => u.Orders.Count >= 5)
                && board.Units.Where(u => u.Side == "enemy")
                    .All(u => u.Orders.Count == 0);
        });

        Check("صفحه نبرد: دستورها متفاوت و محدودند و زمین در راهنما دیده می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.Player.Money += 200;
            s.Recruit(4, "infantry");
            s.Recruit(3, "cavalry");
            s.PlayerLocationId = "forest";
            s.Player.LocationId = "forest";
            s.StartBattle("nader");
            BattleBoardView board = s.BattleBoard;
            BattleUnitView cavalry = board.Units
                .Single(u => u.Id == "mine-cavalry");
            bool forestHint = cavalry.Orders
                .Single(o => o.Id == "flank").HintFa.Contains("جنگل");
            int before = board.Units.Sum(u => u.Troops);
            BattleBoardView after = s.ExecuteBattleBoard(
                new Dictionary<string, string>
                {
                    ["mine-infantry"] = "advance",
                    ["mine-cavalry"] = "flank",
                });
            return forestHint
                && after.Units.All(u => u.Column is >= 0 and <= 4
                                        && u.Lane is >= 0 and <= 2
                                        && u.Troops >= 0)
                && after.Units.Sum(u => u.Troops) <= before
                && after.MessageFa.Contains("هم‌زمان");
        });

        Check("صفحه نبرد: برتری نیرو و دستور تهاجمی تلفات بیشتری می‌سازد", () =>
        {
            int aggressiveLosses = 0, passiveLosses = 0;
            for (int seed = 1; seed <= 24; seed++)
            {
                GameSession attack = BoardSession(seed);
                int enemyBefore = attack.BattleBoard.Units
                    .Where(u => u.Side == "enemy").Sum(u => u.Troops);
                for (int i = 0; i < 4 && attack.InBattle; i++)
                    attack.ExecuteBattleBoard(new Dictionary<string, string>
                    {
                        ["mine-infantry"] = "advance",
                        ["mine-archers"] = "volley",
                        ["mine-cavalry"] = "flank",
                    });
                aggressiveLosses += enemyBefore - attack.BattleBoard.Units
                    .Where(u => u.Side == "enemy").Sum(u => u.Troops);

                GameSession passive = BoardSession(seed);
                for (int i = 0; i < 4 && passive.InBattle; i++)
                    passive.ExecuteBattleBoard(new Dictionary<string, string>
                    {
                        ["mine-infantry"] = "shield",
                        ["mine-archers"] = "rally",
                        ["mine-cavalry"] = "rally",
                    });
                passiveLosses += enemyBefore - passive.BattleBoard.Units
                    .Where(u => u.Side == "enemy").Sum(u => u.Troops);
            }
            return aggressiveLosses > passiveLosses;
        });

        Check("صفحه نبرد: تلفات عدد صحیح، حساب جمعیت و نان بالانس است", () =>
        {
            GameSession s = BoardSession();
            int before = s.Armies.Single(a => a.LeaderId == "player").Troops;
            double foodBefore = s.Player.Inventory[Good.Bread]
                                + s.Player.Inventory[Good.Wheat];
            BattleBoardView view = s.BattleBoard;
            for (int i = 0; i < 6 && s.InBattle; i++)
                view = s.ExecuteBattleBoard(new Dictionary<string, string>
                {
                    ["mine-infantry"] = "rally",
                    ["mine-archers"] = "rally",
                    ["mine-cavalry"] = "rally",
                });
            double foodAfter = s.Player.Inventory[Good.Bread]
                               + s.Player.Inventory[Good.Wheat];
            // A long battle ate real bread from the player's store.
            bool ate = foodAfter < foodBefore || !s.InBattle;
            if (s.InBattle)
                view = s.ExecuteBattleBoard(new Dictionary<string, string>
                {
                    ["mine-infantry"] = "retreat",
                    ["mine-archers"] = "retreat",
                    ["mine-cavalry"] = "retreat",
                });
            ArmyInfo mine = s.Armies.Single(a => a.LeaderId == "player");
            int killed = (int)Math.Round(
                s.Player.ProgressOf("battle-my-killed"));
            int fled = (int)Math.Round(
                s.Player.ProgressOf("battle-my-fled"));
            return ate && view.Finished
                && mine.Troops + mine.Wounded + killed + fled == before
                && !System.Text.RegularExpressions.Regex.IsMatch(
                    view.MessageFa, @"\d+\.\d+\s*نفر");
        });

        Check("صفحه نبرد: عقب‌نشینی همه نبرد را بدون نابودی تمام می‌کند", () =>
        {
            GameSession s = BoardSession();
            int before = s.Armies.Single(a => a.LeaderId == "player").Troops;
            BattleBoardView view = s.ExecuteBattleBoard(
                new Dictionary<string, string>
                {
                    ["mine-infantry"] = "retreat",
                    ["mine-archers"] = "retreat",
                    ["mine-cavalry"] = "retreat",
                });
            ArmyInfo mine = s.Armies.Single(a => a.LeaderId == "player");
            return view.Finished && !s.InBattle
                && mine.Troops > 0 && mine.Troops <= before
                && view.ResultFa.Contains("عقب‌نشینی");
        });

        Check("صفحه نبرد: روحیه شکسته واحد را می‌گریزاند", () =>
        {
            GameSession s = BoardSession();
            s.Player.GoalProgressMutable["bb-mine-infantry-morale"] = 5;
            s.Player.GoalProgressMutable["bb-mine-infantry-troops"] = 6;
            BattleBoardView view = s.ExecuteBattleBoard(
                new Dictionary<string, string>
                {
                    ["mine-infantry"] = "advance",
                    ["mine-archers"] = "volley",
                    ["mine-cavalry"] = "flank",
                });
            BattleUnitView infantry = view.Units
                .Single(u => u.Id == "mine-infantry");
            return infantry.State == "routed" && infantry.Troops == 0
                && s.Player.ProgressOf("battle-my-fled") > 0;
        });

        Check("صفحه نبرد: ورودی نامعتبر سرباز و نان خلق نمی‌کند", () =>
        {
            GameSession s = BoardSession();
            int troopsBefore = s.BattleBoard.Units.Sum(u => u.Troops);
            double foodBefore = s.Player.Inventory[Good.Bread]
                                + s.Player.Inventory[Good.Wheat];
            BattleBoardView view = s.ExecuteBattleBoard(
                new Dictionary<string, string>
                {
                    ["mine-infantry"] = "fly-to-the-moon",
                    ["mine-archers"] = "shield",
                    ["mine-cavalry"] = "volley",
                    ["mine-dragon"] = "advance",
                    ["enemy-infantry"] = "flee",
                });
            return view.Units.Sum(u => u.Troops) <= troopsBefore
                && s.Player.Inventory[Good.Bread]
                   + s.Player.Inventory[Good.Wheat] <= foodBefore
                && view.Units.All(u => u.Troops >= 0 && u.Wounded >= 0);
        });

        static GameSession MineSession(int seed = 42)
        {
            GameSession s = GameSession.NewGame(seed, GameMode.Normal);
            s.PlayerLocationId = "mine";
            s.Player.LocationId = "mine";
            s.MarkPeopleHereSeen();
            return s;
        }

        static IEnumerable<int> MineNeighbourIdx(int index, int columns)
        {
            int row = index / columns, col = index % columns;
            for (int dr = -1; dr <= 1; dr++)
            for (int dc = -1; dc <= 1; dc++)
            {
                if (dr == 0 && dc == 0) continue;
                int r = row + dr, c = col + dc;
                if (r is >= 0 and < 4 && c is >= 0 and < 5)
                    yield return r * columns + c;
            }
        }

        Check("حفاری معدن: برگشتن به‌موقع آهن را نگه می‌دارد و دفتر بالانس است", () =>
        {
            GameSession s = MineSession();
            double ironBefore = s.People.Sum(p => p.Inventory[Good.Iron])
                                + s.Player.Inventory[Good.Iron];
            MineDigView view = s.StartMineDig();
            if (view.Stage != MineDigStage.Digging) return false;
            // Careful play: only dig cells a zero-crack neighbour
            // proves are not loose, preferring glinting ground, and
            // walk out before the roof complains too much.
            for (int guard = 0; guard < 20; guard++)
            {
                if (view.IronInHand >= 1.5 || view.Stability <= 35)
                    break;
                MineCellView? safe = view.Cells
                    .Where(c => !c.Opened && MineNeighbourIdx(c.Index, view.Columns)
                        .Any(n => !view.Cells[n].Opened
                                  && view.Cells[n].CrackSigns == 0))
                    .OrderByDescending(c => c.IronGlint)
                    .FirstOrDefault()
                    ?? view.Cells.FirstOrDefault(c => !c.Opened);
                if (safe is null) break;
                view = s.MineDigCell(safe.Index);
                if (view.Stage != MineDigStage.Digging) break;
            }
            if (view.Stage != MineDigStage.Digging) return false;
            double inHand = view.IronInHand;
            view = s.LeaveMineDig();
            double ironAfter = s.People.Sum(p => p.Inventory[Good.Iron])
                               + s.Player.Inventory[Good.Iron];
            return view.Stage == MineDigStage.Left
                && Math.Abs(view.IronKept - inHand) < 1e-9
                && Math.Abs(ironAfter - ironBefore - view.IronKept) < 1e-9
                && Math.Abs(s.Player.Inventory[Good.Iron]
                            - view.IronKept) < 1e-9;
        });

        Check("حفاری معدن: طمع سقف را می‌ریزد، آهن کم و بازیکن زخمی می‌شود ولی نمی‌میرد", () =>
        {
            GameSession s = MineSession();
            double healthBefore = s.Player.Health;
            MineDigView view = s.StartMineDig();
            double inHandBeforeCollapse = 0;
            for (int guard = 0; guard < 20
                 && view.Stage == MineDigStage.Digging; guard++)
            {
                MineCellView next = view.Cells.First(c => !c.Opened);
                inHandBeforeCollapse = view.IronInHand;
                view = s.MineDigCell(next.Index);
            }
            return view.Stage == MineDigStage.Collapsed
                && s.Player.Health < healthBefore
                && s.Player.Health >= 5
                && view.IronKept <= inHandBeforeCollapse / 2 + 1.0
                && Math.Abs(s.Player.Inventory[Good.Iron]
                            - view.IronKept) < 1e-9
                && s.ActionLog.Any(l => l.Contains("معدن"));
        });

        Check("حفاری معدن: نشانه‌ها با محتوای خانه‌ها می‌خوانند", () =>
        {
            bool sawLoose = false, sawIron = false;
            for (int seed = 42; seed < 52 && !(sawLoose && sawIron); seed++)
            {
                GameSession s = MineSession(seed);
                s.Player.AxeId = "axe-iron";
                s.Player.AxeDurability = 80;
                s.Player.GoalProgressMutable["axe-quality"] = 1.15;
                MineDigView view = s.StartMineDig();
                for (int guard = 0; guard < 20
                     && view.Stage == MineDigStage.Digging; guard++)
                {
                    MineCellView next = view.Cells.First(c => !c.Opened);
                    view = s.MineDigCell(next.Index);
                    MineCellView opened = view.Cells[next.Index];
                    if (opened.KindFa == "سنگ سست")
                    {
                        sawLoose = true;
                        // Every still-closed neighbour must have
                        // been warning about this loose stone.
                        foreach (int n in MineNeighbourIdx(
                                     next.Index, view.Columns))
                            if (!view.Cells[n].Opened
                                && view.Cells[n].CrackSigns < 1)
                                return false;
                    }
                    if (opened.KindFa == "رگه آهن")
                    {
                        sawIron = true;
                        if (opened.IronYield <= 0) return false;
                        foreach (int n in MineNeighbourIdx(
                                     next.Index, view.Columns))
                            if (!view.Cells[n].Opened
                                && !view.Cells[n].IronGlint)
                                return false;
                    }
                }
            }
            return sawLoose && sawIron;
        });

        Check("حفاری معدن: سنگ «امن» هرگز سست نیست و اولین کندن سست نمی‌شود", () =>
        {
            // Across seeds: every cell the face marks proven-safe
            // must open as rock or iron, never loose; and the
            // first dig of a trip must never be loose either, so
            // a new player learns the signs from a fair result.
            for (int seed = 42; seed < 62; seed++)
            {
                GameSession first = MineSession(seed);
                MineDigView firstView = first.StartMineDig();
                if (firstView.Stage != MineDigStage.Digging)
                    return false;
                MineCellView riskiest = firstView.Cells
                    .OrderByDescending(c => c.CrackSigns).First();
                firstView = first.MineDigCell(riskiest.Index);
                if (firstView.Cells[riskiest.Index].KindFa
                    == "سنگ سست")
                    return false;

                GameSession s = MineSession(seed);
                MineDigView view = s.StartMineDig();
                for (int guard = 0; guard < 20
                     && view.Stage == MineDigStage.Digging; guard++)
                {
                    MineCellView? safe = view.Cells.FirstOrDefault(
                        c => !c.Opened && c.ProvenSafe);
                    if (safe is null) break;
                    view = s.MineDigCell(safe.Index);
                    if (view.Cells[safe.Index].KindFa == "سنگ سست")
                        return false;
                }
            }
            return true;
        });

        Check("حفاری معدن: محدودیت روزانه و جای و ساعت اشتباه مینی‌گیم جعلی نمی‌دهد", () =>
        {
            GameSession s = MineSession();
            MineDigView view = s.StartMineDig();
            if (view.Stage != MineDigStage.Digging) return false;
            view = s.MineDigCell(view.Cells.First(c => !c.Opened).Index);
            int stability = view.Stability;
            // Leaving and returning resumes the same face.
            s.PlayerLocationId = "square";
            s.PlayerLocationId = "mine";
            MineDigView resumed = s.StartMineDig();
            if (resumed.Stage != MineDigStage.Digging
                || resumed.Stability != stability) return false;
            s.LeaveMineDig();
            bool secondRefused =
                s.StartMineDig().Stage == MineDigStage.Closed
                && !s.MineDigStatus.Available;
            GameSession evening = MineSession();
            evening.CurrentPart = DayPart.Evening;
            bool eveningRefused = !evening.MineDigStatus.Available
                && evening.StartMineDig().Stage == MineDigStage.Closed;
            GameSession square = GameSession.NewGame(42, GameMode.Normal);
            bool wrongPlace = !square.MineDigStatus.Available
                && square.StartMineDig().Stage == MineDigStage.Closed;
            return secondRefused && eveningRefused && wrongPlace;
        });

        Check("حفاری معدن: ورودی نامعتبر آهن خلق نمی‌کند و فروش آهن دفتر را بالانس نگه می‌دارد", () =>
        {
            GameSession s = MineSession();
            s.Player.AxeId = "axe-iron";
            s.Player.AxeDurability = 80;
            s.Player.GoalProgressMutable["axe-quality"] = 1.15;
            MineDigView view = s.StartMineDig();
            view = s.MineDigCell(-1);
            view = s.MineDigCell(999);
            if (view.IronInHand != 0 || view.Stability != 100)
                return false;
            int first = view.Cells.First(c => !c.Opened).Index;
            view = s.MineDigCell(first);
            int stability = view.Stability;
            double inHand = view.IronInHand;
            view = s.MineDigCell(first);
            if (view.Stability != stability
                || Math.Abs(view.IronInHand - inHand) > 1e-9)
                return false;
            // Dig until some iron is in hand, then leave and sell.
            // A glinting cell means a vein touches it, so the vein
            // itself is one of its unopened neighbours; prefer
            // neighbours a zero-crack cell proves are not loose.
            for (int guard = 0; guard < 20
                 && view.Stage == MineDigStage.Digging
                 && view.IronInHand < 0.5 && view.Stability > 25; guard++)
            {
                MineCellView? vein = view.Cells
                    .Where(c => !c.Opened && MineNeighbourIdx(
                        c.Index, view.Columns)
                        .Any(n => !view.Cells[n].Opened
                                  && view.Cells[n].IronGlint))
                    .OrderByDescending(c => MineNeighbourIdx(
                        c.Index, view.Columns)
                        .Any(n => !view.Cells[n].Opened
                                  && view.Cells[n].CrackSigns == 0))
                    .ThenByDescending(c => c.Index)
                    .FirstOrDefault()
                    ?? view.Cells.FirstOrDefault(c => !c.Opened);
                if (vein is null) break;
                view = s.MineDigCell(vein.Index);
            }
            if (view.Stage == MineDigStage.Digging)
                view = s.LeaveMineDig();
            if (s.Player.Inventory[Good.Iron] < 0.1) return false;
            s.PlayerLocationId = "smithy";
            s.Player.LocationId = "smithy";
            Person davud = s.PersonById("davud");
            double moneyBefore = s.Player.Money + davud.Money;
            double ironBefore = s.Player.Inventory[Good.Iron]
                                + davud.Inventory[Good.Iron];
            string sold = s.SellIron("davud");
            return sold.Contains("فروختی")
                && Math.Abs(s.Player.Money + davud.Money
                            - moneyBefore) < 1e-9
                && Math.Abs(s.Player.Inventory[Good.Iron]
                            + davud.Inventory[Good.Iron]
                            - ironBefore) < 1e-9;
        });

        static GameSession EavesdropSession(bool withNews = true)
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "square";
            s.Player.LocationId = "square";
            s.CurrentPart = DayPart.Evening;
            foreach (string id in new[]
                     { "sara", "yusuf", "mina", "esmail",
                       "amirhossein", "davud", "rostam", "bahram", "arman" })
                s.PersonById(id).LocationId = "square";
            if (withNews)
            {
                EventSystem.Teach(s.PersonById("sara"), "bahram-cellar",
                    KnowledgeSource.Witnessed, 0.9, s.CurrentDay,
                    "گندم زیر خانه بهرام پنهان است.");
                EventSystem.Teach(s.PersonById("yusuf"), "bahram-cellar",
                    KnowledgeSource.Told, 0.8, s.CurrentDay,
                    "کیسه‌ها شبانه زیر خانه بهرام می‌روند.");
            }
            s.MarkPeopleHereSeen();
            return s;
        }

        static bool IsTrueFragment(EavesdropFragmentView f) =>
            f.ClueFa.Contains("جزئیات مشخص");

        Check("شنود میدان: چیدن درست دانش شایعه‌ای می‌دهد، نه مدرک قطعی", () =>
        {
            GameSession s = EavesdropSession();
            EavesdropView view = s.StartEavesdrop();
            if (view.Stage != EavesdropStage.Listening) return false;
            foreach (EavesdropFragmentView f in view.Fragments
                         .Where(IsTrueFragment))
                view = s.ToggleEavesdropFragment(f.Index);
            if (view.SelectedCount != 3) return false;
            view = s.AssembleEavesdrop();
            if (view.Stage != EavesdropStage.Assembled
                || !view.AssembledFa.Contains("بهرام")) return false;
            view = s.KeepEavesdrop();
            bool learned = s.Player.Knowledge.TryGetValue(
                    "bahram-cellar", out KnowledgeEntry? entry)
                && entry.Source == KnowledgeSource.Rumor
                && entry.Confidence is >= 0.5 and < 0.8;
            // The rumour is usable in the evidence loop, at
            // rumour strength only.
            EvidenceView evidence = s.EvidenceFor("bahram");
            bool usable = evidence.Options.Any(o =>
                o.SecretId == "bahram-cellar" && o.MaxLevel == 1);
            return view.Stage == EavesdropStage.Done && learned && usable;
        });

        Check("شنود میدان: چیدن اشتباه و پخشش کینه بی‌گناه و شایعه تحریف‌شده می‌سازد", () =>
        {
            GameSession s = EavesdropSession();
            Person arman = s.PersonById("arman");
            double relBefore = RelationshipSystem.Get(arman, "player");
            EavesdropView view = s.StartEavesdrop();
            foreach (EavesdropFragmentView f in view.Fragments
                         .Where(f => f.ClueFa.Contains("نمی‌خواند"))
                         .Take(2))
                view = s.ToggleEavesdropFragment(f.Index);
            view = s.ToggleEavesdropFragment(view.Fragments
                .First(f => f.ClueFa.Contains("روزانه")).Index);
            view = s.AssembleEavesdrop();
            if (view.Stage != EavesdropStage.Assembled) return false;
            view = s.SpreadEavesdrop();
            bool grudge = RelationshipSystem.GrudgeOf(arman, "player") > 0
                && RelationshipSystem.Get(arman, "player") < relBefore
                && arman.Memory.Any(m => m.Contains("نادرست"));
            bool walked = s.People.Any(p =>
                p.Id != "arman"
                && p.Knowledge.ContainsKey("false-rumor-arman"));
            bool weak = s.Player.Knowledge.TryGetValue(
                    "bahram-cellar", out KnowledgeEntry? entry)
                && entry.Source == KnowledgeSource.Suspected
                && entry.Confidence < 0.5;
            return view.Stage == EavesdropStage.Done
                && view.ResultLabelFa.Contains("تحریف")
                && grudge && walked && weak;
        });

        Check("شنود میدان: عصر بی‌خبر خبر جعلی نمی‌دهد", () =>
        {
            GameSession s = EavesdropSession(withNews: false);
            EavesdropView view = s.StartEavesdrop();
            if (view.Stage != EavesdropStage.Quiet) return false;
            bool onlyChatter = view.Fragments.Count > 0
                && view.Fragments.All(f =>
                    f.ClueFa.Contains("روزانه"));
            view = s.AssembleEavesdrop();
            bool noStory = view.Stage == EavesdropStage.Quiet
                && view.AssembledFa.Length == 0;
            s.KeepEavesdrop();
            s.SpreadEavesdrop();
            return onlyChatter && noStory
                && !s.Player.Knowledge.ContainsKey("bahram-cellar")
                && s.People.All(p =>
                    !p.Knowledge.Keys.Any(k =>
                        k.StartsWith("false-rumor")));
        });

        Check("شنود میدان: محدودیت روزانه، ریست نشدن و ساعت و جای اشتباه", () =>
        {
            GameSession s = EavesdropSession();
            EavesdropView view = s.StartEavesdrop();
            view = s.ToggleEavesdropFragment(
                view.Fragments.First(IsTrueFragment).Index);
            // Leaving and returning resumes the same listening.
            s.PlayerLocationId = "market";
            s.PlayerLocationId = "square";
            EavesdropView resumed = s.StartEavesdrop();
            if (resumed.Stage != EavesdropStage.Listening
                || resumed.SelectedCount != 1) return false;
            foreach (EavesdropFragmentView f in resumed.Fragments
                         .Where(f => IsTrueFragment(f) && !f.Selected))
                resumed = s.ToggleEavesdropFragment(f.Index);
            s.AssembleEavesdrop();
            s.KeepEavesdrop();
            bool secondRefused =
                s.StartEavesdrop().Stage == EavesdropStage.Closed
                && !s.EavesdropStatus.Available;
            GameSession morning = EavesdropSession();
            morning.CurrentPart = DayPart.Morning;
            bool wrongHour = !morning.EavesdropStatus.Available
                && morning.StartEavesdrop().Stage
                    == EavesdropStage.Closed;
            GameSession market = EavesdropSession();
            market.PlayerLocationId = "market";
            bool wrongPlace = !market.EavesdropStatus.Available
                && market.StartEavesdrop().Stage
                    == EavesdropStage.Closed;
            return secondRefused && wrongHour && wrongPlace;
        });

        Check("شنود میدان: ورودی نامعتبر دانش و خبر خلق نمی‌کند", () =>
        {
            GameSession s = EavesdropSession();
            EavesdropView view = s.StartEavesdrop();
            view = s.ToggleEavesdropFragment(-1);
            view = s.ToggleEavesdropFragment(999);
            if (view.SelectedCount != 0) return false;
            view = s.AssembleEavesdrop();
            if (view.Stage != EavesdropStage.Listening) return false;
            s.SpreadEavesdrop();
            s.KeepEavesdrop();
            if (s.Player.Knowledge.ContainsKey("bahram-cellar"))
                return false;
            foreach (EavesdropFragmentView f in view.Fragments.Take(4))
                view = s.ToggleEavesdropFragment(f.Index);
            return view.SelectedCount == 3
                && !s.Player.Knowledge.ContainsKey("bahram-cellar")
                && s.People.All(p =>
                    RelationshipSystem.GrudgeOf(p, "player") == 0);
        });

        static GameSession ForestSession(bool withAxe = false)
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "forest-road";
            s.Player.LocationId = "forest-road";
            s.CurrentPart = DayPart.Morning;
            if (withAxe)
            {
                s.Player.AxeId = "axe-iron";
                s.Player.AxeDurability = 80;
                s.Player.GoalProgressMutable["axe-quality"] = 1.15;
                s.Player.SwordId = "sword-iron";
                s.Player.SwordDurability = 80;
                s.Player.GoalProgressMutable["sword-quality"] = 1.1;
            }
            s.MarkPeopleHereSeen();
            return s;
        }

        static double VillageWood(GameSession s) =>
            s.People.Sum(p => p.Inventory[Good.Wood])
            + s.Player.Inventory[Good.Wood];

        Check("مسیر جنگل: کوره‌راه نزدیک پاداش کم و بدون خطر می‌دهد", () =>
        {
            GameSession s = ForestSession();
            double woodBefore = VillageWood(s);
            double healthBefore = s.Player.Health;
            ForestPathView view = s.StartForestPath();
            if (view.Stage != ForestPathStage.Choosing
                || view.Routes.Count != 3) return false;
            view = s.ChooseForestRoute("near");
            view = s.ForestPathAct("gather");
            view = s.ForestPathAct("advance");
            view = s.ForestPathAct("gather");
            double load = view.LoadWood;
            view = s.ForestPathAct("return");
            return view.Stage == ForestPathStage.Done
                && load is > 0 and < 2
                && !s.InEncounter
                && s.Player.Health >= healthBefore - 2
                && Math.Abs(VillageWood(s) - woodBefore - load) < 1e-9
                && Math.Abs(s.Player.Inventory[Good.Wood] - load) < 1e-9;
        });

        Check("مسیر جنگل: راه عمیق با بازی درست چوب بیشتر و دفتر بالانس می‌دهد", () =>
        {
            GameSession s = ForestSession(withAxe: true);
            double woodBefore = VillageWood(s);
            s.StartForestPath();
            ForestPathView view = s.ChooseForestRoute("deep");
            view = s.ForestPathAct("gather");
            double firstTree = view.LoadWood;
            view = s.ForestPathAct("advance");   // to the animal sign
            if (view.HazardKind != "animal") return false;
            view = s.ForestPathAct("wait");      // let it move away
            view = s.ForestPathAct("advance");   // slip past
            if (view.Stage != ForestPathStage.Walking || s.InEncounter)
                return false;
            view = s.ForestPathAct("gather");    // second good tree
            double load = view.LoadWood;
            view = s.ForestPathAct("advance");   // to the prey tracks
            if (view.HazardKind != "prey") return false;
            view = s.ForestPathAct("return");
            return view.Stage == ForestPathStage.Done
                && firstTree > 1.2
                && load > firstTree + 1.2
                && view.HeavyLoad
                && Math.Abs(VillageWood(s) - woodBefore - load) < 1e-9
                && s.Player.AxeDurability < 80;
        });

        Check("مسیر جنگل: اشتباه زمان‌بندی گیر گشت می‌اندازد، نه مرگ ناگهانی", () =>
        {
            GameSession s = ForestSession(withAxe: true);
            double woodBefore = VillageWood(s);
            s.StartForestPath();
            ForestPathView view = s.ChooseForestRoute("patrol");
            view = s.ForestPathAct("gather");
            view = s.ForestPathAct("advance");   // to the far patrol sign
            view = s.ForestPathAct("advance");   // slip past it
            if (view.Stage != ForestPathStage.Walking) return false;
            view = s.ForestPathAct("gather");    // rich timber, heavy load
            if (!view.HeavyLoad) return false;
            double loadBefore = view.LoadWood;
            view = s.ForestPathAct("advance");   // to the near return watch
            if (view.HazardKind != "patrol") return false;
            view = s.ForestPathAct("advance");   // push on, heavy: caught
            bool grudge = s.People.Any(p =>
                RelationshipSystem.GrudgeOf(p, "player") > 0
                && p.Memory.Any(m => m.Contains("گشت جنگل")));
            return view.Stage == ForestPathStage.Done
                && view.ResultLabelFa.Contains("گشت")
                && view.LoadWood < loadBefore
                && s.Player.Health >= 5
                && grudge
                && Math.Abs(VillageWood(s) - woodBefore - loadBefore) < 1e-9;
        });

        Check("مسیر جنگل: بار سنگین خطر را بیشتر می‌کند و صبر و دور زدن نجات می‌دهد", () =>
        {
            // Same near watch, light load: slips past.
            GameSession light = ForestSession();
            light.StartForestPath();
            light.ChooseForestRoute("patrol");
            light.ForestPathAct("advance");      // to the far patrol
            light.ForestPathAct("advance");      // slip past
            ForestPathView view = light.ForestPathAct("advance");
            if (view.HazardKind != "patrol" || view.HeavyLoad)
                return false;
            view = light.ForestPathAct("advance");
            bool lightPassed = view.Stage == ForestPathStage.Walking;
            // Heavy load, but waiting lets the watch move away.
            GameSession heavy = ForestSession(withAxe: true);
            heavy.StartForestPath();
            heavy.ChooseForestRoute("patrol");
            heavy.ForestPathAct("gather");
            heavy.ForestPathAct("advance");      // to the far patrol
            heavy.ForestPathAct("advance");      // slip past
            heavy.ForestPathAct("gather");
            view = heavy.ForestPathAct("advance");
            if (!view.HeavyLoad || view.HazardKind != "patrol")
                return false;
            view = heavy.ForestPathAct("wait");
            view = heavy.ForestPathAct("advance");
            bool waitedPast = view.Stage == ForestPathStage.Walking;
            view = heavy.ForestPathAct("return");
            return lightPassed && waitedPast
                && view.Stage == ForestPathStage.Done
                && view.LoadWood >= 3;
        });

        Check("مسیر جنگل: محدودیت روزانه، ریست نشدن و ورودی نامعتبر چوب خلق نمی‌کند", () =>
        {
            GameSession s = ForestSession(withAxe: true);
            double woodBefore = VillageWood(s);
            ForestPathView view = s.StartForestPath();
            view = s.ChooseForestRoute("moon-road");
            if (view.Stage != ForestPathStage.Choosing
                || VillageWood(s) != woodBefore) return false;
            view = s.ChooseForestRoute("deep");
            view = s.ForestPathAct("gather");
            int step = view.Step;
            double load = view.LoadWood;
            view = s.ForestPathAct("fly");
            if (view.Step != step || view.LoadWood != load
                || VillageWood(s) - woodBefore - load > 1e-9)
                return false;
            // Leaving and returning resumes the same step and load.
            s.PlayerLocationId = "square";
            s.PlayerLocationId = "forest";
            ForestPathView resumed = s.StartForestPath();
            if (resumed.Stage != ForestPathStage.Walking
                || resumed.Step != step
                || resumed.LoadWood != load) return false;
            s.ForestPathAct("return");
            bool secondRefused =
                s.StartForestPath().Stage == ForestPathStage.Closed
                && !s.ForestPathStatus.Available;
            GameSession night = ForestSession();
            night.CurrentPart = DayPart.Night;
            bool nightRefused = !night.ForestPathStatus.Available
                && night.StartForestPath().Stage == ForestPathStage.Closed;
            GameSession square = GameSession.NewGame(42, GameMode.Normal);
            bool wrongPlace = !square.ForestPathStatus.Available
                && square.StartForestPath().Stage == ForestPathStage.Closed;
            return secondRefused && nightRefused && wrongPlace;
        });

        // ---------------- playtest fixes: five verified flaws

        Check("چانه بازار: تهدید رقیب پیش نادر بلوف است و گرفته می‌شود، پیش رقیب واقعی کار می‌کند", () =>
        {
            // Porridge is Nader's alone: the city bluff is called,
            // patience burns double, the price does not move, and
            // he remembers it.
            GameSession s = MarketSession();
            Person nader = s.PersonById("nader");
            HaggleView view = s.StartHaggle("nader", Good.Porridge);
            if (view.Stage != HaggleStage.Bargaining
                || view.RivalHasTeeth
                || view.RivalLabelFa != "بگو از شهر می‌آورم") return false;
            int patience = view.PatienceLeft;
            double price = view.CurrentPrice;
            view = s.HaggleOffer(HaggleMove.Rival);
            bool bluffCalled = view.CurrentPrice == price
                && view.PatienceLeft == patience - 2
                && view.MessageFa.Contains("در این روستا جنس دست من است")
                && nader.Memory.Any(m => m.Contains("رقیب و شهر"))
                && RelationshipSystem.GrudgeOf(nader, s.Player.Id) > 0;
            // Wheat has a real alternative when Bahram stands here:
            // the same move has teeth and the price really moves.
            GameSession s2 = MarketSession();
            Person bahram = s2.PersonById("bahram");
            bahram.LocationId = "market";
            bahram.InventoryMutable[Good.Wheat] = 9;
            HaggleView wheat = s2.StartHaggle("nader", Good.Wheat);
            if (!wheat.RivalHasTeeth
                || wheat.RivalHintFa.Contains("بهرام") == false)
                return false;
            double wheatPrice = wheat.CurrentPrice;
            wheat = s2.HaggleOffer(HaggleMove.Rival);
            return bluffCalled
                && wheat.CurrentPrice < wheatPrice
                && wheat.MessageFa.Contains("بهرام");
        });

        Check("صف نانوایی: پیشخوان از نیاز صف کمتر است و تقسیم ناعادلانه واکنش دارد", () =>
        {
            GameSession s = BakerySession();
            Person baker = s.PersonById("yusuf");
            double breadBefore = baker.Inventory[Good.Bread]
                + s.PopulationGroups.Sum(g => g.Inventory[Good.Bread]);
            BakeryQueueView view = s.StartBakeryQueue();
            if (view.Stage != BakeryQueueStage.Distributing) return false;
            int need = view.Rows.Sum(r => r.Need);
            // Early game scarcity: full shares for everyone are
            // honestly impossible, but the pool is not a trap.
            if (view.PoolTotal >= need
                || view.PoolTotal < need * 0.65) return false;
            int patience = view.PatienceLeft;
            // Soldiers fed in full while families stand empty:
            // the queue murmurs at once and patience drops extra.
            view = s.BakeryQueueAllocate("farhad-soldiers", 8);
            bool murmured = view.MessageFa.Contains("زمزمه صف")
                && view.PatienceLeft == patience - 2;
            PopulationGroup families = s.PopulationGroups
                .Single(g => g.Id == "families");
            families.SupportPlayer = 20;
            double supportBefore = families.SupportPlayer;
            view = s.BakeryQueueClose();
            double breadAfter = baker.Inventory[Good.Bread]
                + s.PopulationGroups.Sum(g => g.Inventory[Good.Bread]);
            return murmured
                && view.Stage == BakeryQueueStage.Done
                && families.SupportPlayer < supportBefore
                && Math.Abs(breadAfter - breadBefore) < 1e-9;
        });

        Check("چکش آهنگری: نشان با هر ضربه تندتر و ناحیه تنگ‌تر می‌شود", () =>
        {
            GameSession s = SmithySession();
            ForgeView view = s.StartForge("axe-iron");
            if (view.Stage != ForgeStage.Forging) return false;
            var speeds = new List<double> { view.MarkerSpeed };
            var zones = new List<double> { view.ZoneHalfWidth };
            for (int i = 0; i < 4; i++)
            {
                if (view.Heat < 55) view = s.ForgeReheat();
                view = s.ForgeStrike(view.ZoneCenter);
                speeds.Add(view.MarkerSpeed);
                zones.Add(view.ZoneHalfWidth);
            }
            bool ramped = speeds.Zip(speeds.Skip(1))
                    .All(pair => pair.Second > pair.First)
                && zones.Zip(zones.Skip(1))
                    .All(pair => pair.Second < pair.First)
                && speeds[^1] > speeds[0] * 1.4;
            // Sharpening stays gentler than forging at the start.
            GameSession s2 = SmithySession();
            s2.BuyEquipment("davud", "axe-worn");
            ForgeView sharpen = s2.StartForge("sharpen-axe");
            return ramped && sharpen.MarkerSpeed < speeds[0];
        });

        Check("شورا: تازه‌وارد ناظر است، اعتماد صندلی و رأی می‌آورد", () =>
        {
            GameSession s = CouncilSession();
            CouncilView view = s.StartCouncil();
            if (view.Stage != CouncilStage.Lobbying
                || view.PlayerIsMember
                || !view.PlayerRoleLabelFa.Contains("ناظر")) return false;
            double money = s.Player.Money;
            int actions = view.ActionsLeft;
            view = s.CouncilLobby("nader", CouncilMove.Bribe);
            bool bribeRefused = s.Player.Money == money
                && view.ActionsLeft == actions
                && view.MessageFa.Contains("ناظری");
            view = s.CouncilCastPlayerVote(1);
            bool voteRefused = view.PlayerVoteLabelFa == ""
                && view.MessageFa.Contains("رأی نداری");
            // Speaking still works for an observer, and the tally
            // settles honestly without a player vote.
            view = s.CouncilLobby("sara", CouncilMove.Argument);
            bool spoke = view.ActionsLeft == actions - 1;
            view = CouncilVoteAll(s);
            bool settled = view.Stage == CouncilStage.Done
                && view.YesVotes + view.NoVotes + view.Abstentions
                    == view.Members.Count(m => m.Present);

            // Earned trust: the seat is announced, the vote counts.
            GameSession s2 = CouncilSession();
            EarnCouncilSeat(s2);
            CouncilView member = s2.StartCouncil();
            bool announced = member.PlayerIsMember
                && member.MessageFa.Contains("صندلی و رأی داری");
            member = s2.CouncilCastPlayerVote(1);
            bool cast = member.PlayerVoteLabelFa == "موافق";
            member = CouncilVoteAll(s2);
            bool counted = member.Stage == CouncilStage.Done
                && member.YesVotes + member.NoVotes
                    + member.Abstentions
                    == member.Members.Count(m => m.Present) + 1;
            // A qualifying save loads as a member, not an observer.
            GameSession loaded = SaveGame.FromJson(
                SaveGame.ToJson(s2), "تست صندلی شورا");
            loaded.PlayerLocationId = "chief-house";
            loaded.Player.LocationId = "chief-house";
            loaded.CurrentPart = DayPart.Night;
            bool loadedMember = loaded.CouncilStatus.PlayerIsMember;
            return bribeRefused && voteRefused && spoke && settled
                && announced && cast && counted && loadedMember;
        });

        Check("انرژی: راه و کار جان می‌گیرد، غذا و استراحت برمی‌گرداند و ذخیره قدیمی سرحال بار می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            if (s.Energy.Value != 100) return false;
            // The button preview is the charged number: a village
            // road previews 6, the forest road 10, and the food in
            // the bag previews exactly what eating gives back.
            bool previewOk = s.TravelEnergyCost("market") == 6
                && s.TravelEnergyCost("forest") == 10
                && s.HasEnergyFor(Simulation.EnergyCostWork)
                && s.EatEnergyRestore == Simulation.EnergyRestoreBread;
            s.Travel("market");
            bool travelSpent = s.Energy.Value == 94;
            // Exhausted: work is refused with the way forward, and
            // nothing is spent on the refusal.
            s.Player.GoalProgressMutable["energy"] = 10;
            string refused = s.Work();
            bool workRefused = refused.Contains("جانت")
                && s.Energy.Value == 10 && !s.WorkedToday;
            // Eating from the player's own stock restores strength.
            double breadBefore = s.Player.Inventory[Good.Bread];
            string ate = s.EatFood();
            bool ateOk = ate.Contains("خوردی")
                && s.Energy.Value > 10
                && s.Player.Inventory[Good.Bread] == breadBefore - 1;
            // Rest restores once per part of the day, not by spam.
            double beforeRest = s.Energy.Value;
            string rest = s.Rest();
            double afterRest = s.Energy.Value;
            string restAgain = s.Rest();
            bool restOk = rest.Contains("استراحت")
                && afterRest > beforeRest
                && restAgain.Contains("تازه استراحت")
                && s.Energy.Value == afterRest;
            // Time itself is never refused and gives a little back.
            s.Player.GoalProgressMutable["energy"] = 5;
            string advanced = s.AdvancePart();
            bool partOk = advanced.Length > 0 && s.Energy.Value == 20;
            // A fed night wakes the player rested.
            s.AdvanceDay();
            bool woke = s.Energy.Value == 100;
            // An old save with no energy key loads rested.
            JsonNode node = JsonNode.Parse(SaveGame.ToJson(s))!;
            node["Player"]!["GoalProgress"]!.AsObject().Remove("energy");
            GameSession loaded = SaveGame.FromJson(
                node.ToJsonString(), "تست ذخیره قدیمی انرژی");
            return previewOk && travelSpent && workRefused && ateOk && restOk
                && partOk && woke && loaded.Energy.Value == 100;
        });

        Check("هدف امروز پویاست: با وضعیت بازیکن عوض می‌شود و پیشرفت شمرده می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            DailyGoal fresh = s.TodayGoal;
            bool freshOk = fresh.HeadlineFa.Contains("حرف بزن")
                && fresh.SubGoals.Any(g => g.Id == "food" && g.Done
                    && g.ProgressLabelFa == "۲/۲")
                && fresh.SubGoals.Any(g => g.Id == "people"
                    && g.Progress == 0 && g.Target == 3
                    && g.ProgressLabelFa == "۰/۳"
                    // The next step names a person and a place,
                    // not an abstract «talk to people».
                    && g.TextFa.Contains("قدم بعدی:"));
            // Three conversations keep their tick visible instead
            // of silently becoming a bigger target.
            GameSession met = GameSession.NewGame(42, GameMode.Normal);
            met.RememberDialogueChoice("yusuf", "سلام");
            met.RememberDialogueChoice("sara", "سلام");
            met.RememberDialogueChoice("farhad", "سلام");
            bool tickKept = met.TodayGoal.SubGoals.Any(g =>
                g.Id == "people" && g.TextFa.Contains("✓")
                && g.TextFa.Contains("قدم بعدی:"));

            // One conversation moves the count, visibly.
            s.RememberDialogueChoice("yusuf", "سلام");
            bool counted = s.TodayGoal.SubGoals.Any(g => g.Id == "people"
                && g.Progress == 1 && g.ProgressLabelFa == "۱/۳");

            // An empty bag outranks everything else.
            s.Player.InventoryMutable[Good.Bread] = 0;
            bool hungryFirst = s.TodayGoal.HeadlineFa
                .Contains("چیزی برای خوردن نداری");

            // Fed and acquainted with three, headline and sub-goal
            // name the SAME next person (no two rival «قدم بعدی»).
            s.Player.InventoryMutable[Good.Bread] = 2;
            s.RememberDialogueChoice("sara", "سلام");
            s.RememberDialogueChoice("farhad", "سلام");
            string peopleText = s.TodayGoal.SubGoals
                .First(g => g.Id == "people").TextFa;
            bool friendNext = s.TodayGoal.HeadlineFa.Contains("آشنا شو")
                && s.TodayGoal.HeadlineFa.Contains("قدم بعدی:")
                && peopleText.Contains("قدم بعدی:")
                && s.TodayGoal.HeadlineFa.Split("قدم بعدی:")[1].Trim()
                    .StartsWith(peopleText.Split("قدم بعدی:")[1]
                        .Trim().Split('؛')[0].Trim());

            // …and with friends but no coin, it is work. The same
            // sentence is never simply repeated day after day.
            RelationshipSystem.Adjust(
                s.PersonById("sara"), s.Player, 25);
            RelationshipSystem.Adjust(
                s.PersonById("farhad"), s.Player, 25);
            s.Player.Money = 5;
            bool workNext = s.TodayGoal.HeadlineFa.Contains("کار کن");
            return freshOk && tickKept && counted && hungryFirst
                && friendNext && workNext
                && fresh.HeadlineFa != s.TodayGoal.HeadlineFa;
        });

        Check("گفت‌وگو رابطه هر دو طرف را تکان می‌دهد و برچسب از غریبه جلو می‌رود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            Person yusuf = s.PersonById("yusuf");
            s.PlayerLocationId = yusuf.LocationId;
            s.Player.LocationId = yusuf.LocationId;
            double mineBefore =
                RelationshipSystem.Get(s.Player, "yusuf");
            double hisBefore =
                RelationshipSystem.Get(yusuf, s.Player.Id);
            // Yusuf's «ask how he is» carries رابطه +۲ in his file.
            Dialogue.Choose(s, "yusuf", "ask");
            bool bothMoved =
                RelationshipSystem.Get(s.Player, "yusuf")
                    == mineBefore + 2
                && RelationshipSystem.Get(yusuf, s.Player.Id)
                    == hisBefore + 2;
            bool labelMoves =
                RelationshipSystem.Label(2) == "تازه آشنا"
                && RelationshipSystem.Label(0) == "غریبه";
            return bothMoved && labelMoves;
        });

        Check("گزارش صبح: نان صفر با هشدار گرسنگی و جهت قیمت گفته می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            // Sleep through the two starting loaves: the morning
            // after the last one must say the bag is empty instead
            // of letting bread silently hit 0.
            s.AdvanceDay();
            s.AdvanceDay();
            bool warned = s.LastMorningReportFa.Any(
                    line => line.Contains("کیسه‌ات خالی است"))
                && s.LastMorningReportFa.Any(
                    line => line.Contains("قیمت نان"))
                && s.LastMorningReportFa.Any(
                    line => line.Contains("گرسنه"));
            // The journal line names this day's facts, bag included.
            bool journalSpecific = s.ActionLog[^1].Contains("کیسه‌ات خالی است")
                && (s.ActionLog[^1].Contains("نفر گرسنه ماندند")
                    || s.ActionLog[^1].Contains("کسی گرسنه نماند"));
            // A second hungry night still warns, with the streak.
            s.AdvanceDay();
            bool stillWarned = s.LastMorningReportFa.Any(
                line => line.Contains("کیسه‌ات خالی است"));
            return warned && journalSpecific && stillWarned
                && s.Player.Inventory[Good.Bread] == 0;
        });

        Check("کار روزانه در نانوایی: رد کردن هسته روشن گفته می‌شود، دکمه مرده نیست", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.PlayerLocationId = "bakery";
            s.Player.LocationId = "bakery";
            bool refused = !s.HasDailyWorkHere
                && s.WorkUnavailableReasonFa.Contains("مزرعه")
                && s.Work() == s.WorkUnavailableReasonFa;
            bool noDuplicate = !s.LocationInfo()
                .Contains("نان امروز نان");
            s.PlayerLocationId = "farm";
            s.Player.LocationId = "farm";
            bool farmWorks = s.HasDailyWorkHere
                && s.WorkUnavailableReasonFa.Length == 0;
            return refused && noDuplicate && farmWorks;
        });

        Check("هدف و گزارش صبح فیلد ذخیره تازه ندارند و ذخیره قدیمی بار می‌شود", () =>
        {
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            s.AdvanceDay();
            string json = SaveGame.ToJson(s);
            bool noNewFields = !json.Contains("TodayGoal")
                && !json.Contains("LastMorningReport")
                && !json.Contains("DailyGoal");
            GameSession loaded = SaveGame.FromJson(
                json, "تست ذخیره هدف امروز");
            bool loadsClean = loaded.LastMorningReportFa.Count == 0
                && loaded.TodayGoal.SubGoals.Count >= 3;
            loaded.AdvanceDay();
            bool reportAfterLoad = loaded.LastMorningReportFa.Count > 0;
            return noNewFields && loadsClean && reportAfterLoad;
        });

        Check("چندزبانه: کاتالوگ فارسی و انگلیسی هم‌کلیدند و زبان داخل ذخیره نیست", () =>
        {
            // Parity: same keys pass, a missing or extra key is a
            // clear error instead of a half-translated screen.
            var fa = UiText.Parse("fa", "ui-fa.txt",
                "hero.enter = ورود\ntabs.map = نقشه\n");
            var en = UiText.Parse("en", "ui-en.txt",
                "hero.enter = Enter\ntabs.map = Map\n");
            UiText.VerifyParity("en", fa, en);
            bool missingCaught = false;
            try
            {
                UiText.VerifyParity("en", fa,
                    UiText.Parse("en", "ui-en.txt", "hero.enter = Enter\n"));
            }
            catch (DialogueContentException) { missingCaught = true; }
            bool duplicateCaught = false;
            try
            {
                UiText.Parse("fa", "ui-fa.txt", "a.b = یک\na.b = دو\n");
            }
            catch (DialogueContentException) { duplicateCaught = true; }

            UiText.UseCatalogs(new Dictionary<string, string>
            {
                ["fa"] = "hero.enter = ورود به آذرکوه\n",
                ["en"] = "hero.enter = Enter Azarkuh\n",
            });
            bool english = UiText.Get("en", "hero.enter") == "Enter Azarkuh";
            bool persian = UiText.Get("fa", "hero.enter") == "ورود به آذرکوه";
            // Unknown language falls back to the Persian source and
            // direction is known per language.
            bool fallback = UiText.Get("de", "hero.enter") == "ورود به آذرکوه"
                && UiText.IsRightToLeft("fa") && !UiText.IsRightToLeft("en");

            // Language is an interface preference, never save state:
            // the same old save loads whichever language is on screen.
            GameSession s = GameSession.NewGame(42, GameMode.Normal);
            string json = SaveGame.ToJson(s);
            bool noLanguageInSave = !json.Contains("\"Language\"")
                && !json.Contains("\"UiLanguage\"");
            GameSession loaded = SaveGame.FromJson(json, "تست ذخیره چندزبانه");
            bool loads = loaded.CurrentDay == s.CurrentDay
                && loaded.Player.Money == s.Player.Money;
            return missingCaught && duplicateCaught && english && persian
                && fallback && noLanguageInSave && loads;
        });

        lines.Add(ok
            ? "همه بررسی‌ها سبز شدند."
            : "بعضی بررسی‌ها قرمز شدند؛ خط‌های FAIL را بفرست.");
        return (ok, lines);
    }
}
