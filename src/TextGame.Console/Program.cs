using System.Diagnostics;
using System.Globalization;
using TextGame.Core;

// Console front-end. The game brain (TextGame.Core) knows nothing about
// this window, so the same session can later run on web or desktop.
//
//   dotnet run --project src/TextGame.Console              -> play the game
//   dotnet run --project src/TextGame.Console -- --simulate -> 100-day experiment

// Persian text needs UTF-8 on both sides of the console. On Windows the
// legacy console also has its own code page, so set that to 65001 (UTF-8)
// before printing anything; otherwise Persian letters become "????".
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
    if (args.Contains("--simulate"))
        return RunExperiment();
    return PlayGame();
}
catch (InvariantException ex)
{
    Console.WriteLine($"خطای بررسی خودکار: {ex.Message}");
    return 1;
}

// ------------------------------------------------------------------- game

static int PlayGame()
{
    GameSession session = GameSession.NewGame();
    Console.WriteLine("=== بازی متنی: روستای آذرکوه ===");
    Console.WriteLine("تو تازه وارد روستا شده‌ای؛ با ۴۰ سکه و ۲ نان.");
    Console.WriteLine("روستا بدون تو هم زنده است: مردم کار می‌کنند، قیمت‌ها عوض می‌شود و از روز ۳۱ خشکسالی می‌آید.");
    Console.WriteLine("هر روز یک نان می‌خوری. با مردم حرف بزن؛ بعضی‌ها گوش می‌دهند و بعضی‌ها حرفت را پشت گوش می‌اندازند.");

    while (true)
    {
        Console.WriteLine();
        Console.WriteLine($"--- روز {session.CurrentDay} ({session.PhaseLabel}) | پول: {session.Player.Money:0.00} سکه | " +
                          $"نان: {session.Player.Inventory[Good.Bread]:0.0} | سلامت: {session.Player.Health:0} ---");
        Console.WriteLine("۱) وضعیت جهان و اقتصاد");
        Console.WriteLine("۲) مردم روستا");
        Console.WriteLine("۳) گفتگو با یک نفر");
        Console.WriteLine("۴) خرید نان از نانوایی");
        Console.WriteLine("۵) دفتر اقدامات، تعهد و خاطره‌ها");
        Console.WriteLine("۶) جلو بردن یک روز");
        Console.WriteLine("۰) خروج");
        Console.Write("انتخاب تو: ");

        string? input = Console.ReadLine();
        if (input is null) return 0; // end of input: leave quietly
        switch (NormalizeDigits(input.Trim()))
        {
            case "1": ShowWorld(session); break;
            case "2": ShowPeople(session); break;
            case "3": Talk(session); break;
            case "4": BuyBread(session); break;
            case "5": ShowDiary(session); break;
            case "6": Advance(session); break;
            case "0":
                Console.WriteLine("خداحافظ! روستا بدون تو به زندگی‌اش ادامه می‌دهد.");
                return 0;
            default:
                Console.WriteLine("این انتخاب را نفهمیدم؛ یکی از عددهای منو را بزن.");
                break;
        }
    }
}

static void ShowWorld(GameSession session)
{
    Console.WriteLine();
    Console.WriteLine($"وضعیت جهان در صبح روز {session.CurrentDay} ({session.PhaseLabel}):");
    Console.WriteLine($"قیمت‌ها: گندم {session.Prices[Good.Wheat]:0.00} | نان {session.Prices[Good.Bread]:0.00} | " +
                      $"آهن {session.Prices[Good.Iron]:0.00} | ابزار {session.Prices[Good.Tools]:0.00} سکه");
    Console.WriteLine($"موجودی روستا: گندم {session.Stock(Good.Wheat):0.0} | نان {session.Stock(Good.Bread):0.0} | " +
                      $"آهن {session.Stock(Good.Iron):0.0} | ابزار {session.Stock(Good.Tools):0.0}");
    Console.WriteLine($"رضایت میانگین مردم: {session.MeanSatisfaction:0.0} از ۱۰۰");
    if (session.LastReport is { } last)
    {
        Console.WriteLine($"دیروز (روز {last.Day}): جیره نان {last.BreadRation:0.00} و رضایت میانگین {last.MeanSatisfaction:0.0} بود.");
        Console.WriteLine(last.Events.Count > 0
            ? "اتفاق‌های دیروز: " + string.Join("؛ ", last.Events)
            : "دیروز اتفاق خاصی نیفتاد.");
    }
    else
    {
        Console.WriteLine("هنوز روزی نگذشته است؛ روستا در آرامش شروع می‌کند.");
    }
}

static void ShowPeople(GameSession session)
{
    Console.WriteLine();
    Console.WriteLine("مردم روستا:");
    foreach (Person person in session.People)
    {
        double relationship = RelationshipSystem.Get(session.Player, person.Id);
        Console.WriteLine($"- {person.Name} ({Dialogue.JobLabel(person.Job)}، {person.Age} ساله) | " +
                          $"رضایت {person.Satisfaction:0.0} | سلامت {person.Health:0} | پول {person.Money:0.0} سکه | " +
                          $"رابطه با تو: {RelationshipSystem.Label(relationship)} ({relationship:0})");
    }
}

static void Talk(GameSession session)
{
    Console.WriteLine();
    Console.WriteLine("با چه کسی حرف می‌زنی؟");
    for (int i = 0; i < session.People.Count; i++)
        Console.WriteLine($"{i + 1}) {session.People[i].Name} ({Dialogue.JobLabel(session.People[i].Job)})");
    Console.WriteLine("۰) برگشت");
    Console.Write("انتخاب تو: ");

    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > session.People.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0")
            Console.WriteLine("این انتخاب را نفهمیدم.");
        return;
    }

    DialogueScene scene = Dialogue.Start(session, session.People[index - 1].Id);
    Console.WriteLine();
    Console.WriteLine(scene.Opening);
    for (int i = 0; i < scene.Choices.Count; i++)
        Console.WriteLine($"{i + 1}) {scene.Choices[i].Text}");
    Console.Write("انتخاب تو: ");

    input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int choice) ||
        choice < 1 || choice > scene.Choices.Count)
    {
        Console.WriteLine("این انتخاب را نفهمیدم؛ گفتگو تمام شد.");
        return;
    }
    Console.WriteLine(Dialogue.Choose(session, scene.Npc.Id, scene.Choices[choice - 1].Id));
}

static void BuyBread(GameSession session)
{
    Console.WriteLine();
    Console.WriteLine($"قیمت هر نان {session.Prices[Good.Bread]:0.00} سکه است و تو {session.Player.Money:0.00} سکه داری.");
    Console.Write("چند نان می‌خری؟ ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!double.TryParse(NormalizeDigits(input.Trim()), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double quantity))
    {
        Console.WriteLine("عدد را نفهمیدم؛ مثلاً بنویس 2");
        return;
    }
    Console.WriteLine(session.BuyBread(quantity));
}

static void ShowDiary(GameSession session)
{
    Console.WriteLine();
    Console.WriteLine("دفتر اقدامات تو:");
    foreach (string entry in session.ActionLog)
        Console.WriteLine($"- {entry}");

    Console.WriteLine();
    if (session.Commitment is { } commitment)
    {
        string status = commitment.Status switch
        {
            CommitmentStatus.Active => "در جریان",
            CommitmentStatus.Done => "انجام‌شده",
            _ => "انجام‌نشده",
        };
        Console.WriteLine($"تعهد: {commitment.Title} | پیشرفت {Math.Min(commitment.Progress, commitment.Target):0.0} از {commitment.Target:0.0} | " +
                          $"مهلت تا پایان روز {commitment.DeadlineDay} | وضعیت: {status}");
        Console.WriteLine(commitment.Description);
    }
    else
    {
        Console.WriteLine("فعلاً تعهدی نداری. با یوسف نانوا حرف بزن تا شاید کاری به تو بسپارد.");
    }

    Console.WriteLine();
    Console.WriteLine("خاطره‌هایی که مردم از تو دارند:");
    bool any = false;
    foreach (Person person in session.People)
        foreach (string memory in person.Memory)
        {
            Console.WriteLine($"- {person.Name}: {memory}");
            any = true;
        }
    if (!any) Console.WriteLine("- هنوز هیچ‌کس خاطره‌ای از تو ندارد.");
}

static void Advance(GameSession session)
{
    (DayReport report, IReadOnlyList<string> notes) = session.AdvanceDay();
    Console.WriteLine();
    Console.WriteLine($"=== روز {report.Day} گذشت{(report.Drought ? " (خشکسالی)" : "")} ===");
    foreach (string note in notes)
        Console.WriteLine($"- {note}");
    if (report.Events.Count > 0)
        Console.WriteLine("اتفاق‌های روستا: " + string.Join("؛ ", report.Events));
    Console.WriteLine($"قیمت نان {report.Prices[Good.Bread]:0.00} سکه | جیره نان مردم {report.BreadRation:0.00} | " +
                      $"رضایت میانگین {report.MeanSatisfaction:0.0} | رضایت مایکل {report.MichaelSatisfaction:0.0}");
}

// ------------------------------------------------------------- experiment

static int RunExperiment()
{
    SimulationResult drought = RunScenario(drought: true, title: "سناریوی خشکسالی (روز ۳۱ تا ۶۰)");
    SimulationResult normal = RunScenario(drought: false, title: "سناریوی عادی (بدون خشکسالی)");

    Console.WriteLine();
    Console.WriteLine("=== مقایسه نهایی ===");
    PrintComparison(drought.Summary, normal.Summary);
    Console.WriteLine("بررسی‌های خودکار: همه سبز شدند (پول و موجودی منفی نشد، قیمت‌ها در بازه ماندند، دفتر کالا و پول بالانس بود).");
    return 0;
}

static SimulationResult RunScenario(bool drought, string title)
{
    Console.WriteLine();
    Console.WriteLine($"=== {title} ===");
    Console.WriteLine("روز | قیمت گندم/نان/آهن/ابزار | موجودی گندم/نان/آهن/ابزار | جیره نان | رضایت میانگین | رضایت مایکل | رویدادها");

    var stopwatch = Stopwatch.StartNew();
    SimulationResult result = Simulation.Run(drought);
    stopwatch.Stop();

    foreach (DayReport day in result.Days)
    {
        string prices = string.Join("/", Enum.GetValues<Good>().Select(g => day.Prices[g].ToString("0.00")));
        string stocks = string.Join("/", Enum.GetValues<Good>().Select(g => day.TotalStocks[g].ToString("0.0")));
        string events = day.Events.Count > 0 ? string.Join("؛ ", day.Events) : "-";
        Console.WriteLine(
            $"{day.Day,3} | {prices} | {stocks} | {day.BreadRation:0.00} | {day.MeanSatisfaction:0.0} | {day.MichaelSatisfaction:0.0} | {events}");
    }

    SimulationSummary s = result.Summary;
    Console.WriteLine(
        $"خلاصه: بیشترین قیمت نان {s.MaxBreadPrice:0.00} | روزهای گرسنگی (نفر-روز) {s.HungerPersonDays} | " +
        $"کمترین رضایت میانگین {s.MinMeanSatisfaction:0.0} | رضایت پایانی {s.FinalMeanSatisfaction:0.0} | " +
        $"کمترین رضایت مایکل {s.MichaelMinSatisfaction:0.0} | ورشکستگی {s.Bankruptcies} | " +
        $"گندم واردشده در بحران {s.CrisisWheatImported:0.0}");
    Console.WriteLine("پول پایانی: " + string.Join("، ", s.FinalMoney.Select(kv => $"{kv.Key} {kv.Value:0.0}")));
    Console.WriteLine($"زمان اجرای شبیه‌سازی: {stopwatch.Elapsed.TotalMilliseconds:0.0} میلی‌ثانیه");
    return result;
}

static void PrintComparison(SimulationSummary drought, SimulationSummary normal)
{
    Console.WriteLine($"{"شاخص",-28} {"خشکسالی",-12} {"عادی",-12}");
    Row("بیشترین قیمت نان", drought.MaxBreadPrice, normal.MaxBreadPrice, "0.00");
    Row("روزهای گرسنگی (نفر-روز)", drought.HungerPersonDays, normal.HungerPersonDays, "0");
    Row("کمترین رضایت میانگین", drought.MinMeanSatisfaction, normal.MinMeanSatisfaction, "0.0");
    Row("رضایت روز ۱۰۰", drought.FinalMeanSatisfaction, normal.FinalMeanSatisfaction, "0.0");
    Row("کمترین رضایت مایکل", drought.MichaelMinSatisfaction, normal.MichaelMinSatisfaction, "0.0");
    Row("ورشکستگی", drought.Bankruptcies, normal.Bankruptcies, "0");
    Row("گندم واردشده در بحران", drought.CrisisWheatImported, normal.CrisisWheatImported, "0.0");

    static void Row(string label, double droughtValue, double normalValue, string format)
        => Console.WriteLine($"{label,-28} {droughtValue.ToString(format),-12} {normalValue.ToString(format),-12}");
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
