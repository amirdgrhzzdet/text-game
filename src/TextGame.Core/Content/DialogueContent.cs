using System.Globalization;
using System.Text.RegularExpressions;

namespace TextGame.Core;

/// <summary>
/// A problem in the editable dialogue files, explained in plain Persian
/// with the file (and line, when known) so the writer can fix it.
/// </summary>
public sealed class DialogueContentException(string message) : Exception(message);

/// <summary>One parsed "پیامد:" (effect) line from a dialogue file.</summary>
internal sealed record DialogueEffect(string Kind, string Arg, double Number, string Text, string Source);

/// <summary>One parsed "شرط:" (condition) line; alternatives are OR-ed.</summary>
internal sealed record DialogueCondition(IReadOnlyList<string> Alternatives, string Source);

/// <summary>One [بخش] of a dialogue file.</summary>
internal sealed class DialogueSection
{
    public required string Name { get; init; }
    public required string Source { get; init; }
    public List<DialogueCondition> Conditions { get; } = new();
    public List<string> TextLines { get; } = new();
    public List<DialogueEffect> Effects { get; } = new();
    public Dictionary<string, string> Fields { get; } = new();
}

/// <summary>One choice line from a [انتخاب‌ها] section.</summary>
internal sealed class DialogueChoiceDef
{
    public required string Id { get; init; }
    public required string Text { get; init; }
    public required string Source { get; init; }
    public List<DialogueCondition> Conditions { get; } = new();
}

/// <summary>One person's dialogue file (or common.txt).</summary>
internal sealed class DialogueFile
{
    public required string Id { get; init; }
    public required string Path { get; init; }
    public List<DialogueSection> Sections { get; } = new();
    public List<DialogueChoiceDef> Choices { get; } = new();

    public IEnumerable<DialogueSection> Named(string name) =>
        Sections.Where(s => s.Name == name);
}

/// <summary>
/// The narrative layer of the game, kept OUT of the code: plain Persian
/// text files in content/dialogues/, one per character plus common.txt.
/// The writer (Ali) edits those files by hand; the engine only reads,
/// validates and executes the conditions and effects written in them.
/// Format guide for the writer: content/dialogues/guide-fa.md.
///
/// Files are found, in order: $TEXTGAME_CONTENT_DIR, the repository root
/// above the program (so Visual Studio F5 and `dotnet run` both work and
/// edits in the repo are what runs), content/dialogues next to the
/// program (published copy), then above the working directory.
/// </summary>
internal sealed class DialogueContent
{
    private static DialogueContent? _cached;

    public required string DirectoryPath { get; init; }
    public required DialogueFile Common { get; init; }
    public required IReadOnlyDictionary<string, DialogueFile> People { get; init; }

    /// <summary>content/story/intro.txt — opening and day-boundary narrative.</summary>
    public required DialogueFile Story { get; init; }

    public static DialogueContent Load() => _cached ??= LoadFresh();

    /// <summary>Test hook: forget the cached copy so edits are re-read.</summary>
    internal static void ResetCache() => _cached = null;

    /// <summary>
    /// Supplies the narrative texts directly, for front-ends with no
    /// file system (the browser). The texts still come from the same
    /// editable content/ files in the repository; the web build embeds
    /// them, so editing those files and rebuilding is all it takes.
    /// Keys are character ids plus "common".
    /// </summary>
    internal static void UseTexts(IReadOnlyDictionary<string, string> dialogueTexts, string storyText)
    {
        if (!dialogueTexts.TryGetValue("common", out string? commonText))
            throw new DialogueContentException(
                "فایل متن‌های عمومی (content/dialogues/common.txt) در محتوای برنامه نیست.");
        var people = new Dictionary<string, DialogueFile>();
        foreach ((string id, string text) in dialogueTexts)
        {
            if (id == "common") continue;
            people[id] = ParseText(id, $"content/dialogues/{id}.txt", text);
        }
        var content = new DialogueContent
        {
            DirectoryPath = "محتوای تعبیه‌شده در برنامه",
            Common = ParseText("common", "content/dialogues/common.txt", commonText),
            People = people,
            Story = ParseText("intro", "content/story/intro.txt", storyText),
        };
        content.ValidateCommon();
        content.ValidateStory();
        _cached = content;
    }

    private static DialogueContent LoadFresh()
    {
        string dir = FindDirectory();
        string commonPath = Path.Combine(dir, "common.txt");
        if (!File.Exists(commonPath))
            throw new DialogueContentException(
                $"فایل متن‌های عمومی پیدا نشد: {commonPath} — پوشه content/dialogues باید کامل باشد.");

        var people = new Dictionary<string, DialogueFile>();
        foreach (string path in Directory.GetFiles(dir, "*.txt"))
        {
            string id = Path.GetFileNameWithoutExtension(path);
            if (id == "common") continue;
            people[id] = ParseFile(id, path);
        }

        string storyPath = Path.Combine(Path.GetDirectoryName(dir)!, "story", "intro.txt");
        if (!File.Exists(storyPath))
            throw new DialogueContentException(
                $"فایل متن آغاز بازی پیدا نشد: {storyPath} — پوشه content/story باید کامل باشد.");

        var content = new DialogueContent
        {
            DirectoryPath = dir,
            Common = ParseFile("common", commonPath),
            People = people,
            Story = ParseFile("intro", storyPath),
        };
        content.ValidateCommon();
        content.ValidateStory();
        return content;
    }

    private static string FindDirectory()
    {
        string? env = Environment.GetEnvironmentVariable("TEXTGAME_CONTENT_DIR");
        if (!string.IsNullOrWhiteSpace(env))
        {
            string candidate = Path.Combine(env, "dialogues");
            if (Directory.Exists(candidate)) return candidate;
            if (Directory.Exists(env)) return env;
            throw new DialogueContentException(
                $"پوشه دیالوگ‌ها که با TEXTGAME_CONTENT_DIR مشخص شده پیدا نشد: {env}");
        }

        // Repository root above the program: editing the repo files is
        // what runs, even though a copy also sits next to the program.
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            string candidate = Path.Combine(d.FullName, "content", "dialogues");
            if (File.Exists(Path.Combine(d.FullName, "TextGame.slnx")) && Directory.Exists(candidate))
                return candidate;
        }

        string besideProgram = Path.Combine(AppContext.BaseDirectory, "content", "dialogues");
        if (Directory.Exists(besideProgram)) return besideProgram;

        for (DirectoryInfo? d = new(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
        {
            string candidate = Path.Combine(d.FullName, "content", "dialogues");
            if (Directory.Exists(candidate)) return candidate;
        }

        throw new DialogueContentException(
            "پوشه فایل‌های دیالوگ (content/dialogues) پیدا نشد. " +
            "بازی را از داخل پوشه پروژه اجرا کن، یا مطمئن شو پوشه content کنار برنامه هست.");
    }

    // ------------------------------------------------------------ validation

    private void ValidateCommon()
    {
        foreach (string required in new[]
                 { "سلام", "وضعیت", "انتخاب‌ها", "پاسخ: leave", "ثبت-گفتگو", "انتخاب-ناشناخته", "پول-کافی-نیست", "انجام-نشد" })
        {
            bool present = required == "انتخاب‌ها"
                ? Common.Choices.Count > 0
                : Common.Named(required).Any();
            if (!present)
                throw new DialogueContentException(
                    $"در فایل common.txt بخش [{required}] نیست؛ این بخش لازم است و نباید حذف شود.");
        }
    }

    private void ValidateStory()
    {
        foreach (string required in new[]
                 { "آغاز", "ورود", "پایان", "نان-خوردی", "آش-خوردی", "گرسنه-خوابیدی", "بیهوشی", "جهان-روز-اول", "بدون-تعهد" })
        {
            if (!Story.Named(required).Any())
                throw new DialogueContentException(
                    $"در فایل content/story/intro.txt بخش [{required}] نیست؛ این بخش لازم است و نباید حذف شود.");
        }
    }

    /// <summary>Every villager needs a file, and every offered choice an answer.</summary>
    public void ValidatePeople(IEnumerable<Person> people)
    {
        foreach (Person person in people)
        {
            if (!People.TryGetValue(person.DialogueFileId, out DialogueFile? file))
                throw new DialogueContentException(
                    $"فایل دیالوگ {person.Name} پیدا نشد: content/dialogues/{person.DialogueFileId}.txt — " +
                    "هر شخصیت باید فایل خودش را داشته باشد.");
            foreach (DialogueChoiceDef choice in MergedChoices(file))
            {
                if (!file.Named($"پاسخ: {choice.Id}").Any() &&
                    !Common.Named($"پاسخ: {choice.Id}").Any())
                    throw new DialogueContentException(
                        $"برای انتخاب «{choice.Id}» در گفتگو با {person.Name} هیچ پاسخی نوشته نشده؛ " +
                        $"بخش [پاسخ: {choice.Id}] را در {person.DialogueFileId}.txt یا common.txt اضافه کن.");
            }
            foreach (DialogueSection section in file.Sections)
                foreach (DialogueEffect effect in section.Effects)
                    if (effect.Kind == "قول" && !file.Named("قول").Any())
                        throw new DialogueContentException(
                            $"در {person.DialogueFileId}.txt پیامد «قول» هست ولی بخش [قول] (عنوان و هدف تعهد) نیست.");
        }
    }

    /// <summary>Common choices, overridden/extended by the person's own file.</summary>
    public List<DialogueChoiceDef> MergedChoices(DialogueFile file)
    {
        var merged = new List<DialogueChoiceDef>(Common.Choices);
        foreach (DialogueChoiceDef choice in file.Choices)
        {
            int existing = merged.FindIndex(c => c.Id == choice.Id);
            if (existing >= 0)
            {
                merged[existing] = choice;
            }
            else
            {
                int leave = merged.FindIndex(c => c.Id == "leave");
                if (leave >= 0) merged.Insert(leave, choice);
                else merged.Add(choice);
            }
        }
        return merged;
    }

    // --------------------------------------------------------------- parsing

    internal static readonly HashSet<string> KnownPlaceholders = new()
    {
        "نام", "شغل", "رضایت", "رضایت-روستا", "پول", "پول-بازیکن",
        "نان-بازیکن", "سلامت-بازیکن",
        "نان", "گندم", "آهن", "ابزار", "سلامت-ابزار",
        "قیمت-نان", "قیمت-آهن", "گندم-روستا", "روز", "مهلت",
        "افزایش-رابطه", "عنوان-تعهد", "پیشرفت", "هدف", "جایزه",
        "حال", "برآورد-پول", "بدهی", "مهارت", "اعتماد", "کینه", "دشمن", "دوست", "مکان", "آش", "قیمت-آش",
        "اتفاق-تازه", "حرف-قبلی", "دانش-تازه", "وضعیت-سیاست",
        "کالای-کمیاب", "قیمت-کالای-کمیاب", "حمایت-نادر", "وضعیت-آرمان",
    };

    private static readonly Regex PlaceholderPattern = new(@"\{([^{}]+)\}", RegexOptions.Compiled);
    private static readonly Regex ComparisonPattern = new(
        @"^(رابطه|اعتماد|کینه|رضایت|اجتماعی|طمع|احتیاط|جاه‌طلبی|غرور|ریسک|سلامت|دیدارها|گرسنگی|پول|روز)\s*(>=|<=|>|<|=)\s*(-?[0-9۰-۹٠-٩]+(?:\.[0-9۰-۹]+)?)$",
        RegexOptions.Compiled);

    private static DialogueFile ParseFile(string id, string path) =>
        ParseText(id, path, File.ReadAllText(path));

    private static DialogueFile ParseText(string id, string pathLabel, string text)
    {
        var file = new DialogueFile { Id = id, Path = pathLabel };
        DialogueSection? section = null;
        DialogueChoiceDef? lastChoice = null;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            string line = raw.Trim();
            string source = $"{Path.GetFileName(pathLabel)} خط {i + 1}";
            if (line.Length == 0 || line.StartsWith('#')) continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = new DialogueSection { Name = line[1..^1].Trim(), Source = source };
                file.Sections.Add(section);
                lastChoice = null;
                continue;
            }
            if (section is null)
                throw new DialogueContentException(
                    $"{source}: این خط بیرون از هر بخشی است. هر متن باید زیر یک عنوان مثل [سلام] باشد.");

            if (line.StartsWith("شرط:"))
            {
                DialogueCondition condition = ParseCondition(line["شرط:".Length..].Trim(), source);
                if (section.Name == "انتخاب‌ها" && lastChoice is not null)
                    lastChoice.Conditions.Add(condition);
                else
                    section.Conditions.Add(condition);
                continue;
            }
            if (line.StartsWith("پیامد:"))
            {
                section.Effects.Add(ParseEffect(line["پیامد:".Length..].Trim(), source));
                continue;
            }
            if (section.Name == "انتخاب‌ها")
            {
                if (!line.StartsWith("- "))
                    throw new DialogueContentException(
                        $"{source}: خط انتخاب باید این شکلی باشد: - ask | متن انتخاب");
                string[] parts = line[2..].Split('|', 2);
                if (parts.Length != 2 || parts[0].Trim().Length == 0 || parts[1].Trim().Length == 0)
                    throw new DialogueContentException(
                        $"{source}: خط انتخاب باید این شکلی باشد: - ask | متن انتخاب");
                lastChoice = new DialogueChoiceDef
                {
                    Id = parts[0].Trim(),
                    Text = parts[1].Trim(),
                    Source = source,
                };
                ValidatePlaceholders(lastChoice.Text, source);
                file.Choices.Add(lastChoice);
                continue;
            }
            if (section.Name == "قول" && TrySplitField(line, out string key, out string value))
            {
                section.Fields[key] = value;
                ValidatePlaceholders(value, source);
                continue;
            }
            ValidatePlaceholders(line, source);
            section.TextLines.Add(line);
        }
        return file;
    }

    private static bool TrySplitField(string line, out string key, out string value)
    {
        key = value = "";
        int colon = line.IndexOf(':');
        if (colon <= 0) return false;
        string candidate = line[..colon].Trim();
        if (candidate is not ("عنوان" or "توضیح" or "هدف" or "مهلت" or "ثبت")) return false;
        key = candidate;
        value = line[(colon + 1)..].Trim();
        return value.Length > 0;
    }

    private static void ValidatePlaceholders(string text, string source)
    {
        foreach (Match match in PlaceholderPattern.Matches(text))
        {
            string name = match.Groups[1].Value.Trim();
            if (!KnownPlaceholders.Contains(name))
                throw new DialogueContentException(
                    $"{source}: جای خالی {{{name}}} شناخته نشد. " +
                    $"جاهای خالی مجاز در راهنما (guide-fa.md) آمده‌اند.");
        }
    }

    internal static double ParseNumber(string text, string source)
    {
        char[] chars = text.Trim().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
            else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
            else if (chars[i] == '٫') chars[i] = '.';
        }
        if (!double.TryParse(new string(chars), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double value))
            throw new DialogueContentException($"{source}: عدد «{text}» خوانده نشد.");
        return value;
    }

    private static DialogueCondition ParseCondition(string text, string source)
    {
        string[] alternatives = text.Split(" یا ", StringSplitOptions.TrimEntries);
        foreach (string alt in alternatives)
        {
            bool known = alt is "همیشه" or "خشکسالی" or "آرام" or "گوش-می‌دهد" or "نادیده-می‌گیرد"
                             or "نان-دارد" or "نان-ندارد" or "تعهد-دارد" or "تعهد-ندارد"
                             or "دیدار-اول" or "دیدار-تکراری" or "امروز-حرف-زدیم"
                             or "قول-شکسته-تازه" or "قول-انجام‌شده-تازه"
                             or "تنوع-الف" or "تنوع-ب" or "تنوع-ج" or "تنوع-د"
                             or "بدهکار" or "گرسنه" or "کینه-دارد" or "راز-دارد"
                             or "اتفاق-تازه" or "بحران-قدرت" or "حرف-قبلی"
                             or "سیاست-می‌داند" or "حالت-عادی" or "حالت-توسعه‌دهنده"
                             or "توان-خرید-نان" or "توان-خرید-نان-ندارد"
                         || IsTodayChoiceCondition(alt)
                         || IsKnowledgeCondition(alt)
                         || alt.StartsWith("انجام‌شده ") || alt.StartsWith("انجام‌نشده ")
                         || ComparisonPattern.IsMatch(alt);
            if (!known)
                throw new DialogueContentException(
                    $"{source}: شرط «{alt}» شناخته نشد. شرط‌های مجاز در راهنما (guide-fa.md) آمده‌اند.");
        }
        return new DialogueCondition(alternatives, source);
    }

    /// <summary>«انتخاب-امروز quest»: a follow-up choice that only opens
    /// after another choice was really made today (Yusuf's bread offer,
    /// then accept/refuse). The id is a stable choice id.</summary>
    private static bool IsTodayChoiceCondition(string alt)
    {
        if (!alt.StartsWith("انتخاب-امروز ")) return false;
        string id = alt["انتخاب-امروز ".Length..].Trim();
        return id.Length > 0 && id.All(c =>
            c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
    }

    private static bool IsKnowledgeCondition(string alt)
    {
        foreach (string prefix in new[]
                 { "بازیکن-می‌داند ", "بازیکن-نمی‌داند ", "شخصیت-می‌داند " })
        {
            if (!alt.StartsWith(prefix)) continue;
            string fact = alt[prefix.Length..].Trim();
            return fact.Length > 0 && fact.All(c =>
                c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        }
        return false;
    }

    private static DialogueEffect ParseEffect(string text, string source)
    {
        DialogueContentException Unknown() => new(
            $"{source}: پیامد «{text}» شناخته نشد. پیامدهای مجاز در راهنما (guide-fa.md) آمده‌اند.");

        foreach (string prefix in new[] { "خاطره او:", "خاطره بازیکن:", "دفتر:" })
        {
            if (text.StartsWith(prefix))
            {
                string body = text[prefix.Length..].Trim();
                if (body.Length == 0) throw Unknown();
                ValidatePlaceholders(body, source);
                return new DialogueEffect(prefix[..^1], "", 0, body, source);
            }
        }
        foreach (string prefix in new[] { "دانش-بازیکن:", "دانش-او:" })
        {
            if (!text.StartsWith(prefix)) continue;
            string body = text[prefix.Length..].Trim();
            string[] factParts = body.Split('|', 2, StringSplitOptions.TrimEntries);
            if (factParts.Length != 2 || factParts[0].Length == 0
                || factParts[1].Length == 0
                || !factParts[0].All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
                throw Unknown();
            ValidatePlaceholders(factParts[1], source);
            return new DialogueEffect(prefix[..^1], factParts[0], 0, factParts[1], source);
        }
        if (text.StartsWith("تصمیم:"))
        {
            string decision = text["تصمیم:".Length..].Trim();
            if (decision is not ("بهرام-کمتر-احتکار" or "مایکل-سکوت" or "واردات-زودتر"))
                throw Unknown();
            return new DialogueEffect("تصمیم", decision, 0, "", source);
        }
        if (text.StartsWith("نادر:"))
        {
            string key = text["نادر:".Length..].Trim();
            if (key is not ("حمایت-مایکل" or "حمایت-فرهاد" or "حمایت-هیچ‌کدام" or "حمایت-بازیکن"
                or "اتحاد-بهرام" or "شکستن-اتحاد-بهرام" or "تحریم" or "مزدور"
                or "لو-دادن-فساد" or "انکار-فساد" or "سوزاندن-مدرک" or "تهدید-وکیل"
                or "انتقام" or "تخفیف" or "اعتراض-قیمت"
                or "علم-کردن-آرمان" or "حمله-مزدور" or "هشدار-آرمان"))
                throw Unknown();
            return new DialogueEffect("نادر", key, 0, "", source);
        }
        if (text.StartsWith("انجام‌شده:"))
        {
            string key = text["انجام‌شده:".Length..].Trim();
            if (key.Length == 0 || key.Contains(' ')) throw Unknown();
            return new DialogueEffect("انجام‌شده", key, 0, "", source);
        }
        if (text is "رابطه-هدیه" or "نان-مهمان" or "نان-مهمان-اگر-دارد" or "قول" or "کشف-پول" or "قول-پرداخت"
            or "پرداخت-بدهی-او" or "میانجیگری-کینه" or "تشویق-انتقام")
            return new DialogueEffect(text, "", 0, "", source);
        if (text.StartsWith("خیانت:"))
        {
            string body = text["خیانت:".Length..].Trim();
            string[] factParts = body.Split('|', 2, StringSplitOptions.TrimEntries);
            if (factParts.Length != 2)
                throw Unknown();
            ValidatePlaceholders(factParts[1], source);
            return new DialogueEffect("خیانت", factParts[1],
                ParseNumber(factParts[0], source), "", source);
        }

        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // رابطه +۲   |   رابطه farhad -۲   |   پول -۵   |   رضایت او +۱
        if (parts.Length >= 2 && parts[0] == "رابطه")
        {
            if (parts.Length == 2)
                return new DialogueEffect("رابطه", "", ParseNumber(parts[1], source), "", source);
            if (parts.Length == 3)
                return new DialogueEffect("رابطه", parts[1], ParseNumber(parts[2], source), "", source);
        }
        if (parts.Length == 2 && parts[0] is "اعتماد" or "کینه" or "آشتی")
            return new DialogueEffect(parts[0], "", ParseNumber(parts[1], source), "", source);
        if (parts.Length == 2 && parts[0] == "پول")
            return new DialogueEffect("پول", "", ParseNumber(parts[1], source), "", source);
        if (parts.Length == 3 && parts[0] == "رضایت" && parts[1] is "او" or "بازیکن")
            return new DialogueEffect("رضایت", parts[1], ParseNumber(parts[2], source), "", source);
        throw Unknown();
    }

    internal static bool IsComparison(string alternative, out string field, out string op, out double value)
    {
        Match match = ComparisonPattern.Match(alternative);
        field = op = "";
        value = 0;
        if (!match.Success) return false;
        field = match.Groups[1].Value;
        op = match.Groups[2].Value;
        value = ParseNumber(match.Groups[3].Value, "شرط");
        return true;
    }
}
