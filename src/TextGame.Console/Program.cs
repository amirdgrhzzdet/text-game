using System.Diagnostics;
using System.Globalization;
using TextGame.Core;
using static TextGame.ConsoleApp.PersianTerminal;

// Console front-end. The game brain (TextGame.Core) knows nothing about
// this window, so the same session can later run on web or desktop.
//
//   dotnet run --project src/TextGame.Console              -> play the game
//   dotnet run --project src/TextGame.Console -- --simulate -> 100-day experiment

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
    if (args.Contains("--simulate"))
        return RunExperiment();
    return PlayGame();
}
catch (InvariantException ex)
{
    WriteLine($"خطای بررسی خودکار: {ex.Message}");
    return 1;
}

// ------------------------------------------------------------------- game

static int PlayGame()
{
    GameSession session = GameSession.NewGame();
    WriteLine("=== بازی متنی: روستای آذرکوه ===");
    WriteLine("تو تازه وارد روستا شده‌ای؛ با ۴۰ سکه و ۲ نان.");
    WriteLine("روستا بدون تو هم زنده است: مردم کار می‌کنند، قیمت‌ها عوض می‌شود و از روز ۳۱ خشکسالی می‌آید.");
    WriteLine("هر روز یک نان می‌خوری. با مردم حرف بزن؛ بعضی‌ها گوش می‌دهند و بعضی‌ها حرفت را پشت گوش می‌اندازند.");

    while (true)
    {
        WriteLine();
        WriteLine($"--- روز {session.CurrentDay} ({session.PhaseLabel}) | پول: {session.Player.Money:0.00} سکه | " +
                          $"نان: {session.Player.Inventory[Good.Bread]:0.0} | سلامت: {session.Player.Health:0} ---");
        WriteLine("۱) وضعیت جهان و اقتصاد");
        WriteLine("۲) مردم روستا");
        WriteLine("۳) گفتگو با یک نفر");
        WriteLine("۴) خرید نان از نانوایی");
        WriteLine("۵) دفتر اقدامات، تعهد و خاطره‌ها");
        WriteLine("۶) جلو بردن یک روز");
        WriteLine("۰) خروج");
        Write("انتخاب تو: ");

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
                WriteLine("خداحافظ! روستا بدون تو به زندگی‌اش ادامه می‌دهد.");
                return 0;
            default:
                WriteLine("این انتخاب را نفهمیدم؛ یکی از عددهای منو را بزن.");
                break;
        }
    }
}

static void ShowWorld(GameSession session)
{
    WriteLine();
    WriteLine($"وضعیت جهان در صبح روز {session.CurrentDay} ({session.PhaseLabel}):");
    WriteLine($"قیمت‌ها: گندم {session.Prices[Good.Wheat]:0.00} | نان {session.Prices[Good.Bread]:0.00} | " +
                      $"آهن {session.Prices[Good.Iron]:0.00} | ابزار {session.Prices[Good.Tools]:0.00} سکه");
    WriteLine($"موجودی روستا: گندم {session.Stock(Good.Wheat):0.0} | نان {session.Stock(Good.Bread):0.0} | " +
                      $"آهن {session.Stock(Good.Iron):0.0} | ابزار {session.Stock(Good.Tools):0.0}");
    WriteLine($"رضایت میانگین مردم: {session.MeanSatisfaction:0.0} از ۱۰۰");
    if (session.LastReport is { } last)
    {
        WriteLine($"دیروز (روز {last.Day}): جیره نان {last.BreadRation:0.00} و رضایت میانگین {last.MeanSatisfaction:0.0} بود.");
        WriteLine(last.Events.Count > 0
            ? "اتفاق‌های دیروز: " + string.Join("؛ ", last.Events)
            : "دیروز اتفاق خاصی نیفتاد.");
    }
    else
    {
        WriteLine("هنوز روزی نگذشته است؛ روستا در آرامش شروع می‌کند.");
    }
}

static void ShowPeople(GameSession session)
{
    WriteLine();
    WriteLine("مردم روستا:");
    foreach (Person person in session.People)
    {
        double relationship = RelationshipSystem.Get(session.Player, person.Id);
        WriteLine($"- {person.Name} ({Dialogue.JobLabel(person.Job)}، {person.Age} ساله) | " +
                          $"رضایت {person.Satisfaction:0.0} | سلامت {person.Health:0} | پول {person.Money:0.0} سکه | " +
                          $"رابطه با تو: {RelationshipSystem.Label(relationship)} ({relationship:0})");
    }
}

static void Talk(GameSession session)
{
    WriteLine();
    WriteLine("با چه کسی حرف می‌زنی؟");
    for (int i = 0; i < session.People.Count; i++)
        WriteLine($"{i + 1}) {session.People[i].Name} ({Dialogue.JobLabel(session.People[i].Job)})");
    WriteLine("۰) برگشت");
    Write("انتخاب تو: ");

    string? input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int index) ||
        index < 1 || index > session.People.Count)
    {
        if (NormalizeDigits(input.Trim()) != "0")
            WriteLine("این انتخاب را نفهمیدم.");
        return;
    }

    DialogueScene scene = Dialogue.Start(session, session.People[index - 1].Id);
    WriteLine();
    WriteLine(scene.Opening);
    for (int i = 0; i < scene.Choices.Count; i++)
        WriteLine($"{i + 1}) {scene.Choices[i].Text}");
    Write("انتخاب تو: ");

    input = Console.ReadLine();
    if (input is null) return;
    if (!int.TryParse(NormalizeDigits(input.Trim()), out int choice) ||
        choice < 1 || choice > scene.Choices.Count)
    {
        WriteLine("این انتخاب را نفهمیدم؛ گفتگو تمام شد.");
        return;
    }
    WriteLine(Dialogue.Choose(session, scene.Npc.Id, scene.Choices[choice - 1].Id));
}

static void BuyBread(GameSession session)
{
    WriteLine();
    WriteLine($"قیمت هر نان {session.Prices[Good.Bread]:0.00} سکه است و تو {session.Player.Money:0.00} سکه داری.");
    Write("چند نان می‌خری؟ ");
    string? input = Console.ReadLine();
    if (input is null) return;
    if (!double.TryParse(NormalizeDigits(input.Trim()), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double quantity))
    {
        WriteLine("عدد را نفهمیدم؛ مثلاً بنویس 2");
        return;
    }
    WriteLine(session.BuyBread(quantity));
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
        WriteLine("فعلاً تعهدی نداری. با یوسف نانوا حرف بزن تا شاید کاری به تو بسپارد.");
    }

    WriteLine();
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

static void Advance(GameSession session)
{
    (DayReport report, IReadOnlyList<string> notes) = session.AdvanceDay();
    WriteLine();
    WriteLine($"=== روز {report.Day} گذشت{(report.Drought ? " (خشکسالی)" : "")} ===");
    foreach (string note in notes)
        WriteLine($"- {note}");
    if (report.Events.Count > 0)
        WriteLine("اتفاق‌های روستا: " + string.Join("؛ ", report.Events));
    WriteLine($"قیمت نان {report.Prices[Good.Bread]:0.00} سکه | جیره نان مردم {report.BreadRation:0.00} | " +
                      $"رضایت میانگین {report.MeanSatisfaction:0.0} | رضایت مایکل {report.MichaelSatisfaction:0.0}");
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
    WriteLine("روز | قیمت گندم/نان/آهن/ابزار | موجودی گندم/نان/آهن/ابزار | جیره نان | رضایت میانگین | رضایت مایکل | رویدادها");

    var stopwatch = Stopwatch.StartNew();
    SimulationResult result = Simulation.Run(drought);
    stopwatch.Stop();

    foreach (DayReport day in result.Days)
    {
        string prices = string.Join("/", Enum.GetValues<Good>().Select(g => day.Prices[g].ToString("0.00")));
        string stocks = string.Join("/", Enum.GetValues<Good>().Select(g => day.TotalStocks[g].ToString("0.0")));
        string events = day.Events.Count > 0 ? string.Join("؛ ", day.Events) : "-";
        WriteLine(
            $"{day.Day,3} | {prices} | {stocks} | {day.BreadRation:0.00} | {day.MeanSatisfaction:0.0} | {day.MichaelSatisfaction:0.0} | {events}");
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
