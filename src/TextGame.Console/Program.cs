using System.Diagnostics;
using System.Globalization;
using TextGame.Core;

// Plain console runner: proves the simulation core before any web/desktop UI.
// Runs the drought scenario and the normal comparison, both with seed 42.

Console.OutputEncoding = System.Text.Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

try
{
    SimulationResult drought = RunScenario(drought: true, title: "سناریوی خشکسالی (روز ۳۱ تا ۶۰)");
    SimulationResult normal = RunScenario(drought: false, title: "سناریوی عادی (بدون خشکسالی)");

    Console.WriteLine();
    Console.WriteLine("=== مقایسه نهایی ===");
    PrintComparison(drought.Summary, normal.Summary);
    Console.WriteLine("بررسی‌های خودکار: همه سبز شدند (پول و موجودی منفی نشد، قیمت‌ها در بازه ماندند، دفتر کالا و پول بالانس بود).");
    return 0;
}
catch (InvariantException ex)
{
    Console.WriteLine($"خطای بررسی خودکار: {ex.Message}");
    return 1;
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
