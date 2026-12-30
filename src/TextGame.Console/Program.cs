using System.Diagnostics;
using System.Globalization;
using TextGame.Core;
using static TextGame.ConsoleApp.PersianTerminal;

// Console front-end. The game brain (TextGame.Core) knows nothing about
// this window, so the same session can later run on web or desktop.
//
//   dotnet run --project src/TextGame.Console              -> play the game
//   dotnet run --project src/TextGame.Console -- --simulate -> 100-day experiment
//   dotnet run --project src/TextGame.Console -- --dev      -> developer mode
//   dotnet run --project src/TextGame.Console -- --check    -> ready-made checks
//   dotnet run --project src/TextGame.Console -- --seeds    -> 100 worlds, statistics
//   dotnet run --project src/TextGame.Console -- --virtual  -> virtual players + replay

// Persian text needs UTF-8 on both sides of the console. On Windows the
// legacy console also has its own code page, so set that to 65001 (UTF-8)
// before printing anything; otherwise Persian letters become "????".
// Even then the Windows console does no Persian shaping/bidi, so every
// Write/WriteLine below goes through PersianTerminal, which converts each
// line to joined, visual-order glyphs on Windows (see PersianTerminal.cs).
// Core strings stay in normal logical order; only display is converted.
if (OperatingSystem.IsWindows())
{
    SetConsoleOutputCP(65001);
    SetConsoleCP(65001);
}
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.InputEncoding = System.Text.Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern bool SetConsoleOutputCP(uint codePage);

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern bool SetConsoleCP(uint codePage);

try
{
    if (args.Contains("--check"))
    {
        (bool ok, IReadOnlyList<string> lines) = SelfCheck.Run();
        foreach (string line in lines) WriteLine(line);
        return ok ? 0 : 1;
    }
    if (args.Contains("--virtual"))
    {
        foreach (string line in VirtualPlayers.RunAll()) WriteLine(line);
        return 0;
    }
    if (args.Contains("--simulate"))
        return RunExperiment();
    if (args.Contains("--seeds"))
    {
        int count = 100;
        int at = Array.IndexOf(args, "--seeds");
        if (at + 1 < args.Length) int.TryParse(args[at + 1], out count);
        return RunSeeds(Math.Clamp(count, 1, 5000));
    }
    if (args.Contains("--week"))
    {
        int seed = 42;
        int at = Array.IndexOf(args, "--week");
        if (at + 1 < args.Length) int.TryParse(args[at + 1], out seed);
        foreach (string line in Simulation.RunWeekScenario(false, seed)) WriteLine(line);
        WriteLine();
        foreach (string line in Simulation.RunWeekScenario(true, seed)) WriteLine(line);
        return 0;
    }
    return PlayGame(args.Contains("--dev") ? GameMode.Developer : GameMode.Normal);
}
catch (InvariantException ex)
{
    WriteLine($"خطای بررسی خودکار: {ex.Message}");
    return 1;
}
catch (DialogueContentException ex)
{
    WriteLine($"خطای فایل‌های دیالوگ: {ex.Message}");
    return 1;
}
catch (SaveGameException ex)
{
    WriteLine($"خطای ذخیره بازی: {ex.Message}");
    return 1;
}

// ------------------------------------------------------------------- game

static int PlayGame(GameMode mode)
{
    GameSession session = GameSession.NewGame(mode);
    // Opening narrative lives in content/story/intro.txt, owned by the writer.
    WriteLine(Dialogue.StoryText(session, "آغاز"));

    while (true)
    {
        WriteLine();
        WriteLine($"--- {session.ModeLabelFa} | روز {session.CurrentDay} ({session.PhaseLabel}) | {session.CurrentPartLabel} | جمعیت {session.VillagePopulation} نفر | {session.PlayerLocation.Name} | " +
                          $"پول: {session.Player.Money:0.00} سکه | نان: {session.Player.Inventory[Good.Bread]:0.0} | " +
                          $"آش: {session.Player.Inventory[Good.Porridge]:0.0} | سلامت: {session.Player.Health:0} ---");
        WriteLine($"هدف امروز: {session.TodayGoal.HeadlineFa}");
        foreach (DailySubGoal step in session.TodayGoal.SubGoals)
            WriteLine($"  {(step.Done ? "✓" : "○")} {step.TextFa}" +
                      (step.ProgressLabelFa.Length > 0
                          ? $" ({step.ProgressLabelFa})" : ""));
        if (session.PlayerDown)
        {
            WriteLine("بیهوش شده‌ای و این شخصیت دیگر نمی‌تواند ادامه دهد.");
            WriteLine("۱) بازی تازه شروع کن");
            WriteLine("۲) بازی ذخیره‌شده را ادامه بده");
            WriteLine("۰) خروج");
        }
        else
        {
            WriteLine("۱) نگاه به اطراف و اطلاعات این مکان");
            WriteLine("۲) رفتن از جاده به مکان دیگر");
            WriteLine("۳) گفتگو با حاضرین اینجا");
            WriteLine("۴) خرید غذا");
            WriteLine("۵) کار روزانه اینجا");
            WriteLine("۶) وضعیت جهان و اقتصاد");
            WriteLine("۷) مردم روستا");
            WriteLine("۸) دفتر اقدامات، تعهد و خاطره‌ها");
            WriteLine("۹) ذخیره بازی");
            WriteLine("۱۰) ادامه بازی ذخیره‌شده");
            WriteLine("۱۱) جلو بردن وقت روز (صبح/ظهر/عصر/شب)");
            WriteLine("۱۲) دستکاری جمعیت حاضر (پخش نان، استخدام، خرید وفاداری)");
            WriteLine("۱۳) خوابیدن و جلو بردن یک روز");
            WriteLine("۱۴) سیاست روستا: هشدار، حمایت، میانجی‌گری یا سکوت");
            WriteLine("۰) خروج");
        }
        Write("انتخاب تو: ");

        string? input = Console.ReadLine();
        if (input is null) return 0; // end of input: leave quietly
        string choice = NormalizeDigits(input.Trim());
        if (session.PlayerDown)
        {
            switch (choice)
            {
                case "1":
                    session = GameSession.NewGame(session.Mode);
                    WriteLine(Dialogue.StoryText(session, "آغاز"));
                    break;
                case "2":
                    session = LoadSession(session);
                    break;
                case "0":
                    WriteLine(Dialogue.StoryText(session, "پایان"));
                    return 0;
                default:
                    WriteLine("این انتخاب را نفهمیدم؛ یکی از عددهای منو را بزن.");
                    break;
            }
            continue;
        }
        switch (choice)
        {
            case "1": WriteLine(session.LocationInfo()); break;
            case "2": Travel(session); break;
            case "3": Talk(session); break;
            case "4": BuyFood(session); break;
            case "5": WriteLine(session.Work()); break;
            case "6": ShowWorld(session); break;
            case "7": ShowPeople(session); break;
            case "8": ShowDiary(session); break;
            case "9": SaveSession(session); break;
            case "10": session = LoadSession(session); break;
            case "11":
                WriteLine(session.AdvancePart());
                WriteLine(session.LocationInfo());
                break;
            case "12": PopulationActions(session); break;
            case "13": Advance(session); break;
            case "14": Politics(session); break;
            case "0":
                WriteLine(Dialogue.StoryText(session, "پایان"));
                return 0;
            default:
                WriteLine("این انتخاب را نفهمیدم؛ یکی از عددهای منو را بزن.");
                break;
        }
    }
}

static void SaveSession(GameSession session)
{
    try
    {
        SaveGame.Save(session);
        WriteLine($"{session.ModeLabelFa} در فایل {SaveGame.PathFor(session.Mode)} ذخیره شد؛ روز {session.CurrentDay}، {session.PlayerLocation.Name}.");
    }
    catch (SaveGameException ex)
    {
        WriteLine(ex.Message);
    }
}

static GameSession LoadSession(GameSession current)
{
    try
    {
        GameSession loaded = SaveGame.Load(current.Mode);
        WriteLine($"{loaded.ModeLabelFa} ادامه پیدا کرد: روز {loaded.CurrentDay}، {loaded.PlayerLocation.Name}.");
        return loaded;
    }
    catch (SaveGameException ex)
    {
        WriteLine(ex.Message);
        return current;
    }
}

static void Travel(GameSession session)
{
    WriteLine();
    WriteLine($"از {session.PlayerLocation.Name} جاده‌ها به اینجاها می‌روند:");
    IReadOnlyList<string> roads = session.PlayerLocation.Roads;
    for (int i = 0; i < roads.Count; i++)
    {
        Location target = Locations.ById(roads[i]);
        int? present = session.VisiblePresentCountAt(target.Id);
        WriteLine(present is { } count
            ? $"{i + 1}) {target.Name} ({count} نفر آنجاست)"
            : $"{i + 1}) {target.Name} (از حاضرینش خبر نداری)");
    }
    WriteLine("۰) برگشت");
    Write("انتخاب تو: ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > roads.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0")
            WriteLine("این انتخاب را نفهمیدم.");
        return;
    }
    WriteLine(session.Travel(roads[index - 1]));
}

static void ShowWorld(GameSession session)
{
    WriteLine();
    WriteLine($"وضعیت جهان در صبح روز {session.CurrentDay} ({session.PhaseLabel}):");
    if (session.IsDeveloperMode)
    {
        WriteLine($"قیمت‌ها: گندم {session.Prices[Good.Wheat]:0.00} | نان {session.Prices[Good.Bread]:0.00} | " +
                          $"آش گندم {session.Prices[Good.Porridge]:0.00} | آهن {session.Prices[Good.Iron]:0.00} | " +
                          $"ابزار {session.Prices[Good.Tools]:0.00} سکه");
        WriteLine($"موجودی روستا: گندم {session.Stock(Good.Wheat):0.0} | نان {session.Stock(Good.Bread):0.0} | " +
                          $"آش گندم {session.Stock(Good.Porridge):0.0} | آهن {session.Stock(Good.Iron):0.0} | " +
                          $"ابزار {session.Stock(Good.Tools):0.0}");
        WriteLine($"رضایت میانگین مردم: {session.MeanSatisfaction:0.0} از ۱۰۰");
    }
    else
    {
        WriteLine($"قیمت نان {session.Prices[Good.Bread]:0.00} و آش {session.Prices[Good.Porridge]:0.00} سکه است.");
        WriteLine($"{session.VillageFoodLabelFa}. {session.VillageMoodLabelFa}.");
    }
    WriteLine($"سیاست: {session.PoliticsStatusFa}");
    if (session.LastReport is { } last)
    {
        if (session.IsDeveloperMode)
            WriteLine($"دیروز (روز {last.Day}): سهمیه نان هر نفر {last.BreadRation:0.00}، آش {last.PorridgeRation:0.00}، " +
                              $"{last.HungryCount} نفر گرسنه ماندند و رضایت میانگین {last.MeanSatisfaction:0.0} بود.");
        else
            WriteLine($"دیروز (روز {last.Day}) گذشت؛ {session.VillageFoodLabelFa} و {session.VillageMoodLabelFa}.");
        foreach (string scene in last.Scenes)
            WriteLine(scene);
    }
    else
    {
        WriteLine(Dialogue.StoryText(session, "جهان-روز-اول"));
    }
}

static void ShowPeople(GameSession session)
{
    WriteLine();
    WriteLine(session.IsDeveloperMode
        ? "مردم روستا (پول دقیقشان را نمی‌دانی؛ با تحقیق در گفتگو معلوم می‌شود):"
        : "آدم‌هایی که دیده‌ای (پول دقیقشان را نمی‌دانی؛ با تحقیق در گفتگو معلوم می‌شود):");
    foreach (Person person in session.KnownPeople)
    {
        double relationship = RelationshipSystem.Get(session.Player, person.Id);
        string mood = person.Satisfaction switch
        {
            >= 75 => "سرحال",
            >= 60 => "معمولی",
            >= 45 => "خسته و نگران",
            >= 30 => "ناراضی",
            _ => "خیلی ناراضی",
        };
        string health = person.Health switch
        {
            >= 80 => "سالم",
            >= 55 => "کمی خسته",
            >= 30 => "ضعیف",
            _ => "خیلی ضعیف",
        };
        bool here = person.LocationId == session.PlayerLocationId;
        string place = session.IsDeveloperMode || here
            ? Locations.ById(person.LocationId).Name
            : "الان کجاست نمی‌دانی";
        string goal = !session.IsDeveloperMode && !here
            ? "نامعلوم"
            : person.StateLabelFa.Length > 0
            ? person.StateLabelFa
            : person.LeftVillage
            ? "روستا را ترک کرده"
            : session.IsDeveloperMode && person.GoalIds.Count > 0
                ? CharacterProfiles.GoalLabelFa(person.GoalIds[0])
                : "نامعلوم";
        string relation = session.IsDeveloperMode
            ? $"{RelationshipSystem.Label(relationship)} ({relationship:0})"
            : RelationshipSystem.Label(relationship);
        WriteLine($"- {person.Name} ({Dialogue.JobLabel(person.Job)}، {person.Age} ساله) | {place} | " +
                          $"وضعیت: {goal} | حال: {mood} | سلامت: {health} | پول: {session.MoneyEstimateFor(person)} | " +
                          $"رابطه با تو: {relation}");
    }
    WriteLine();
    if (session.IsDeveloperMode)
    {
        WriteLine($"جمعیت پس‌زمینه روستا ({session.VillagePopulation} نفر با شخصیت‌های اسم‌دار):");
        foreach (PopulationGroup group in session.PopulationGroups)
            WriteLine($"- {group.NameFa} ({group.Count} نفر) | {Locations.ById(group.LocationId).Name} | " +
                              $"رضایت {group.Satisfaction:0} | حمایت از تو {group.SupportPlayer:0} | " +
                              $"وفاداری فرهاد/مایکل {group.LoyaltyFarhad:0}/{group.LoyaltyMichael:0}");
    }
    else
    {
        WriteLine($"جمعیت روستا حدود {session.VillagePopulation} نفر است؛ گروه‌ها را وقتی می‌بینی که همان‌جا حاضر باشند.");
        foreach (PopulationGroup group in session.GroupsHere)
            WriteLine($"- {group.NameFa} ({group.Count} نفر) اینجاست.");
    }
}

static void PopulationActions(GameSession session)
{
    WriteLine();
    IReadOnlyList<PopulationGroup> groups = session.GroupsHere;
    if (groups.Count == 0)
    {
        WriteLine($"در {session.PlayerLocation.Name} در وقت {session.CurrentPartLabel} گروهی از مردم حاضر نیست.");
        return;
    }
    for (int i = 0; i < groups.Count; i++)
    {
        PopulationGroup g = groups[i];
        WriteLine(session.IsDeveloperMode
            ? $"{i + 1}) {g.NameFa} ({g.Count} نفر) | رضایت {g.Satisfaction:0} | حمایت از تو {g.SupportPlayer:0} | وفاداری فرهاد/مایکل {g.LoyaltyFarhad:0}/{g.LoyaltyMichael:0}"
            : $"{i + 1}) {g.NameFa} ({g.Count} نفر) اینجاست.");
    }
    WriteLine("۰) برگشت");
    Write("کدام گروه؟ ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > groups.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0") WriteLine("این انتخاب را نفهمیدم.");
        return;
    }
    PopulationGroup group = groups[index - 1];
    WriteLine("۱) پخش ۵ نان بین گروه");
    WriteLine(group.Id.Contains("soldiers")
        ? "۲) خرید وفاداری با ۵ سکه"
        : "۲) استخدام گروه با ۵ سکه");
    Write("انتخاب تو: ");
    input = Console.ReadLine();
    if (input is null) return;
    switch (NormalizeDigits(input.Trim()))
    {
        case "1": WriteLine(session.GiveFoodToGroup(group.Id, 5)); break;
        case "2": WriteLine(session.PayGroup(group.Id, 5)); break;
        default: WriteLine("این انتخاب را نفهمیدم."); break;
    }
}

static void Talk(GameSession session)
{
    IReadOnlyList<Person> present = session.PeopleHere;
    WriteLine();
    if (present.Count == 0)
    {
        WriteLine($"در {session.PlayerLocation.Name} کسی نیست؛ از جاده به مکان دیگری برو.");
        return;
    }
    WriteLine($"در {session.PlayerLocation.Name} با چه کسی حرف می‌زنی؟");
    for (int i = 0; i < present.Count; i++)
        WriteLine($"{i + 1}) {present[i].Name} ({Dialogue.JobLabel(present[i].Job)})");
    WriteLine("۰) برگشت");
    Write("انتخاب تو: ");

    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > present.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0")
            WriteLine("این انتخاب را نفهمیدم.");
        return;
    }

    DialogueScene scene = Dialogue.Start(session, present[index - 1].Id);
    var used = new List<string>();
    while (true)
    {
        WriteLine();
        WriteLine(scene.Opening);
        for (int i = 0; i < scene.Choices.Count; i++)
            WriteLine(scene.Choices[i].Enabled
                ? $"{i + 1}) {scene.Choices[i].Text}"
                : $"{i + 1}) {scene.Choices[i].Text} — بسته است: {scene.Choices[i].DisabledReason}");
        Write("انتخاب تو: ");
        input = Console.ReadLine();
        if (input is null) return;
        if (!int.TryParse(NormalizeDigits(input.Trim()), out int choice) ||
            choice < 1 || choice > scene.Choices.Count)
        {
            WriteLine("این انتخاب را نفهمیدم؛ گفتگو تمام شد.");
            return;
        }
        DialogueChoice picked = scene.Choices[choice - 1];
        if (!picked.Enabled)
        {
            WriteLine(picked.DisabledReason);
            continue;
        }
        DialogueTurn turn = Dialogue.ChooseTurn(
            session, scene.Npc.Id, picked.Id, used, scene.Turn);
        WriteLine(turn.Result);
        if (turn.Next is null) return;
        used.Add(picked.Id);
        scene = turn.Next;
    }
}

static void Politics(GameSession session)
{
    WriteLine();
    WriteLine($"سیاست روستا: {session.PoliticsStatusFa}");
    IReadOnlyList<PoliticsChoice> choices = session.PoliticsChoices;
    for (int i = 0; i < choices.Count; i++)
        WriteLine(choices[i].Enabled
            ? $"{i + 1}) {choices[i].Text}"
            : $"{i + 1}) {choices[i].Text} — بسته است: {choices[i].DisabledReason}");
    WriteLine("۰) برگشت");
    Write("انتخاب تو: ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > choices.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0")
            WriteLine("این انتخاب را نفهمیدم.");
        return;
    }
    WriteLine(session.ChoosePolitics(choices[index - 1].Id));
}

static void BuyFood(GameSession session)
{
    WriteLine();
    bool bread = session.PlayerLocationId == "bakery";
    bool porridge = session.PlayerLocationId == "market";
    if (!bread && !porridge)
    {
        WriteLine("اینجا غذا نمی‌فروشند؛ نان در نانوایی و آش گندم در بازار است.");
        return;
    }
    string foodName = bread ? "نان" : "آش گندم";
    double price = bread ? session.Prices[Good.Bread] : session.Prices[Good.Porridge];
    double stock = bread
        ? (session.Baker?.Inventory[Good.Bread] ?? 0)
        : session.PersonById("nader").Inventory[Good.Porridge];
    WriteLine(session.IsDeveloperMode
        ? $"قیمت هر {foodName} {price:0.00} سکه است، {stock:0.0} واحد موجود است و تو {session.Player.Money:0.00} سکه داری."
        : $"قیمت هر {foodName} {price:0.00} سکه است و تو {session.Player.Money:0.00} سکه داری.");
    if (bread)
        WriteLine("یادآوری: سهمیه روزانه مردم از همین نان است؛ اگر همه را بخری، مردم گرسنه می‌مانند و یادشان می‌ماند.");
    Write($"چند {foodName} می‌خری؟ ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!double.TryParse(NormalizeDigits(input.Trim()), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double quantity))
    {
        WriteLine("عدد را نفهمیدم؛ مثلاً بنویس 2");
        return;
    }
    WriteLine(bread ? session.BuyBread(quantity) : session.BuyPorridge(quantity));
}

static void ShowDiary(GameSession session)
{
    WriteLine();
    WriteLine("دفتر اقدامات تو:");
    foreach (string entry in session.ActionLog)
        WriteLine($"- {entry}");

    WriteLine();
    if (session.Commitment is { } commitment)
    {
        string status = commitment.Status switch
        {
            CommitmentStatus.Active => "در جریان",
            CommitmentStatus.Done => "انجام‌شده",
            _ => "انجام‌نشده",
        };
        WriteLine($"تعهد: {commitment.Title} | پیشرفت {Math.Min(commitment.Progress, commitment.Target):0.0} از {commitment.Target:0.0} | " +
                          $"مهلت تا پایان روز {commitment.DeadlineDay} | وضعیت: {status}");
        WriteLine(commitment.Description);
    }
    else
    {
        WriteLine(Dialogue.StoryText(session, "بدون-تعهد"));
    }

    WriteLine();
    WriteLine("چیزهایی که یاد گرفته‌ای:");
    if (session.PlayerKnowledge.Count == 0)
        WriteLine("- هنوز چیز مهمی از رازهای روستا نمی‌دانی؛ با مردم حرف بزن و تحقیق کن.");
    foreach (KnowledgeEntry known in session.PlayerKnowledge)
        WriteLine($"- روز {known.LearnedDay}: {known.DetailFa}");
    if (session.IsDeveloperMode)
    {
        WriteLine();
        WriteLine($"بذر جهان: {session.WorldSeed}");
        WriteLine("خاطره‌هایی که مردم از تو دارند:");
        bool any = false;
        foreach (Person person in session.People)
            foreach (string memory in person.Memory)
            {
                WriteLine($"- {person.Name}: {memory}");
                any = true;
            }
        if (!any) WriteLine("- هنوز هیچ‌کس خاطره‌ای از تو ندارد.");
    }
}

static void Advance(GameSession session)
{
    (DayReport report, IReadOnlyList<string> notes) = session.AdvanceDay();
    WriteLine();
    WriteLine($"=== روز {report.Day} گذشت{(report.Drought ? " (خشکسالی)" : "")} ===");
    foreach (string note in notes)
        WriteLine($"- {note}");
    foreach (string scene in report.Scenes)
        WriteLine(scene);
    if (session.IsDeveloperMode)
        WriteLine($"قیمت نان {report.Prices[Good.Bread]:0.00} سکه | سهمیه نان هر نفر {report.BreadRation:0.00} | " +
                          $"آش هر نفر {report.PorridgeRation:0.00} | {report.HungryCount} نفر گرسنه ماندند | " +
                          $"رضایت میانگین {report.MeanSatisfaction:0.0}");
    else
        WriteLine($"قیمت نان {report.Prices[Good.Bread]:0.00} سکه است؛ {session.VillageFoodLabelFa} و {session.VillageMoodLabelFa}.");
    foreach (string line in session.LastMorningReportFa)
        WriteLine(line);
}

// ------------------------------------------------------------- experiment

static int RunExperiment()
{
    SimulationResult drought = RunScenario(drought: true, title: "سناریوی خشکسالی (روز ۳۱ تا ۶۰)");
    SimulationResult normal = RunScenario(drought: false, title: "سناریوی عادی (بدون خشکسالی)");

    WriteLine();
    WriteLine("=== مقایسه نهایی ===");
    PrintComparison(drought.Summary, normal.Summary);
    WriteLine("بررسی‌های خودکار: همه سبز شدند (پول و موجودی منفی نشد، قیمت‌ها در بازه ماندند، دفتر کالا و پول بالانس بود).");
    return 0;
}

static SimulationResult RunScenario(bool drought, string title)
{
    WriteLine();
    WriteLine($"=== {title} ===");
    WriteLine("روز | قیمت گندم/نان/آهن/ابزار/آش | موجودی گندم/نان/آهن/ابزار/آش | سهمیه نان | آش | گرسنه‌ها | رضایت میانگین | رویدادها");

    var stopwatch = Stopwatch.StartNew();
    SimulationResult result = Simulation.Run(drought);
    stopwatch.Stop();

    foreach (DayReport day in result.Days)
    {
        string prices = string.Join("/", Enum.GetValues<Good>().Select(g => day.Prices[g].ToString("0.00")));
        string stocks = string.Join("/", Enum.GetValues<Good>().Select(g => day.TotalStocks[g].ToString("0.0")));
        string events = day.Events.Count > 0 ? string.Join("؛ ", day.Events) : "-";
        WriteLine(
            $"{day.Day,3} | {prices} | {stocks} | {day.BreadRation:0.00} | {day.PorridgeRation:0.00} | {day.HungryCount} | {day.MeanSatisfaction:0.0} | {events}");
    }

    SimulationSummary s = result.Summary;
    WriteLine(
        $"خلاصه: بیشترین قیمت نان {s.MaxBreadPrice:0.00} | روزهای گرسنگی (نفر-روز) {s.HungerPersonDays} | " +
        $"کمترین رضایت میانگین {s.MinMeanSatisfaction:0.0} | رضایت پایانی {s.FinalMeanSatisfaction:0.0} | " +
        $"کمترین رضایت مایکل {s.MichaelMinSatisfaction:0.0} | ورشکستگی {s.Bankruptcies} | " +
        $"گندم واردشده در بحران {s.CrisisWheatImported:0.0}");
    WriteLine("پول پایانی: " + string.Join("، ", s.FinalMoney.Select(kv => $"{kv.Key} {kv.Value:0.0}")));
    WriteLine($"زمان اجرای شبیه‌سازی: {stopwatch.Elapsed.TotalMilliseconds:0.0} میلی‌ثانیه");
    return result;
}

static int RunSeeds(int count)
{
    var stopwatch = Stopwatch.StartNew();
    SeedRunReport r = SeedRunner.RunMany(count);
    stopwatch.Stop();
    WriteLine($"=== اجرای {r.Runs} جهان با بذر متفاوت، هر کدام {r.Days} روز با خشکسالی ===");
    WriteLine($"جهان‌های خراب (قانون جهان شکست): {r.Failures.Count}");
    foreach ((int seed, string error) in r.Failures)
        WriteLine($"- بذر {seed}: {error}");
    WriteLine($"مرگ شخصیت اسم‌دار: در {r.RunsWithDeathPercent:0.0}٪ جهان‌ها، میانگین {r.AverageDeaths:0.00} نفر در هر جهان");
    WriteLine($"ترک روستا: در {r.RunsWithMigrationPercent:0.0}٪ جهان‌ها");
    WriteLine($"ورشکستگی پایانی: میانگین {r.AverageBankruptcies:0.00} در هر جهان");
    WriteLine($"بدهکار پایانی: میانگین {r.AverageFinalDebtors:0.00} نفر، مجموع بدهی میانگین {r.AverageFinalDebt:0.0} سکه، دیرکرد بدهی میانگین {r.AverageDebtDefaults:0.00}، قرض گرفته‌شده میانگین {r.AverageLoansTaken:0.00} بار");
    WriteLine($"خیانت: فروش راز میانگین {r.AverageSecretsSold:0.00} بار و انتقام کینه میانگین {r.AverageGrudgeRevenge:0.00} بار در هر جهان");
    WriteLine($"گرسنگی: میانگین {r.AverageHungerPersonDays:0} نفر-روز در هر جهان");
    WriteLine($"رضایت میانگین: کمترینِ هر جهان به‌طور میانگین {r.AverageMinSatisfaction:0.0}، پایانی {r.AverageFinalSatisfaction:0.0}");
    WriteLine($"بیشترین قیمت نان: میانگین {r.AverageMaxBreadPrice:0.00} سکه، بدترین جهان {r.WorstMaxBreadPrice:0.00} سکه");
    WriteLine("بدترین جهان‌ها از نظر رضایت پایانی (بذر): " +
              string.Join("، ", r.WorstSatisfactionSeeds));
    WriteLine($"زمان اجرا: {stopwatch.Elapsed.TotalSeconds:0.0} ثانیه");
    return r.Failures.Count == 0 ? 0 : 1;
}

static void PrintComparison(SimulationSummary drought, SimulationSummary normal)
{
    WriteLine($"{"شاخص",-28} {"خشکسالی",-12} {"عادی",-12}");
    Row("بیشترین قیمت نان", drought.MaxBreadPrice, normal.MaxBreadPrice, "0.00");
    Row("روزهای گرسنگی (نفر-روز)", drought.HungerPersonDays, normal.HungerPersonDays, "0");
    Row("کمترین رضایت میانگین", drought.MinMeanSatisfaction, normal.MinMeanSatisfaction, "0.0");
    Row("رضایت روز ۱۰۰", drought.FinalMeanSatisfaction, normal.FinalMeanSatisfaction, "0.0");
    Row("کمترین رضایت مایکل", drought.MichaelMinSatisfaction, normal.MichaelMinSatisfaction, "0.0");
    Row("ورشکستگی", drought.Bankruptcies, normal.Bankruptcies, "0");
    Row("گندم واردشده در بحران", drought.CrisisWheatImported, normal.CrisisWheatImported, "0.0");

    static void Row(string label, double droughtValue, double normalValue, string format)
        => WriteLine($"{label,-28} {droughtValue.ToString(format),-12} {normalValue.ToString(format),-12}");
}

// --------------------------------------------------------------- helpers

/// <summary>Accepts Persian/Arabic digits as well as English ones.</summary>
static string NormalizeDigits(string text)
{
    char[] chars = text.ToCharArray();
    for (int i = 0; i < chars.Length; i++)
    {
        if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
        else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
    }
    return new string(chars);
}
