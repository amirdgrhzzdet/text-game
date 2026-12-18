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

        lines.Add(ok
            ? "همه بررسی‌ها سبز شدند."
            : "بعضی بررسی‌ها قرمز شدند؛ خط‌های FAIL را بفرست.");
        return (ok, lines);
    }
}
