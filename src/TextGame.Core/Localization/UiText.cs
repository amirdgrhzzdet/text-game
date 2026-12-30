namespace TextGame.Core;

/// <summary>
/// Language catalog for player-visible interface texts.
///
/// Persian is the source language and stays untouched in
/// content/i18n/ui.fa.txt; every other language lives beside it in
/// content/i18n/ui.&lt;code&gt;.txt with exactly the same stable keys.
/// Dialogues and core simulation texts join this same catalog in later
/// stages, system by system, so a key never changes meaning when a new
/// language arrives.
///
/// Language is an interface preference only: it is never written into a
/// save, so an old save loads in either language and the simulation
/// itself knows nothing about which language is on screen.
/// </summary>
public static class UiText
{
    public const string SourceLanguage = "fa";

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>>
        Catalogs = new(StringComparer.Ordinal);

    /// <summary>Languages loaded so far, source language first.</summary>
    public static IReadOnlyList<string> Languages =>
        Catalogs.Keys
            .OrderBy(code => code == SourceLanguage ? 0 : 1)
            .ThenBy(code => code, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Parse one catalog file: "key = text" per line, blank lines and
    /// lines starting with # are ignored. A malformed line or a
    /// repeated key is a clear error naming the file and line, the same
    /// contract the dialogue files already have.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Parse(
        string language, string fileLabel, string text)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int split = line.IndexOf('=');
            if (split <= 0)
                throw new DialogueContentException(
                    $"فایل زبان {fileLabel} خط {i + 1}: قالب درست «کلید = متن» است.");
            string key = line[..split].Trim();
            string value = line[(split + 1)..].Trim();
            if (key.Length == 0 || value.Length == 0)
                throw new DialogueContentException(
                    $"فایل زبان {fileLabel} خط {i + 1}: کلید و متن هر دو باید باشند.");
            if (!entries.TryAdd(key, value))
                throw new DialogueContentException(
                    $"فایل زبان {fileLabel} خط {i + 1}: کلید «{key}» تکراری است.");
        }
        if (entries.Count == 0)
            throw new DialogueContentException(
                $"فایل زبان {fileLabel} خالی است؛ زبان {language} متنی ندارد.");
        return entries;
    }

    /// <summary>
    /// Load the source catalog plus translations and verify parity:
    /// every language must carry exactly the source keys, no missing
    /// and no extra. This is what keeps a half-translated screen from
    /// ever reaching the player silently.
    /// </summary>
    public static void UseCatalogs(
        IReadOnlyDictionary<string, string> textsByLanguage)
    {
        if (!textsByLanguage.TryGetValue(SourceLanguage, out string? sourceText))
            throw new DialogueContentException(
                "کاتالوگ زبان فارسی (content/i18n/ui.fa.txt) در محتوای برنامه نیست.");
        var parsed = new Dictionary<string, IReadOnlyDictionary<string, string>>(
            StringComparer.Ordinal)
        {
            [SourceLanguage] = Parse(
                SourceLanguage, "content/i18n/ui.fa.txt", sourceText),
        };
        foreach ((string language, string text) in textsByLanguage)
        {
            if (language == SourceLanguage) continue;
            var catalog = Parse(language, $"content/i18n/ui.{language}.txt", text);
            VerifyParity(language, parsed[SourceLanguage], catalog);
            parsed[language] = catalog;
        }
        Catalogs.Clear();
        foreach ((string language, var catalog) in parsed)
            Catalogs[language] = catalog;
    }

    /// <summary>Parity check, separate so tests can call it directly.</summary>
    public static void VerifyParity(
        string language,
        IReadOnlyDictionary<string, string> source,
        IReadOnlyDictionary<string, string> catalog)
    {
        string[] missing = source.Keys
            .Where(key => !catalog.ContainsKey(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();
        string[] extra = catalog.Keys
            .Where(key => !source.ContainsKey(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();
        if (missing.Length == 0 && extra.Length == 0) return;
        string detail = "";
        if (missing.Length > 0)
            detail += $" کلید گمشده در {language}: {string.Join("، ", missing)}.";
        if (extra.Length > 0)
            detail += $" کلید اضافه در {language} که در فارسی نیست: {string.Join("، ", extra)}.";
        throw new DialogueContentException(
            "کاتالوگ زبان‌ها هم‌کلید نیستند؛ فارسی منبع اصلی است." + detail);
    }

    public static bool HasLanguage(string language) =>
        Catalogs.ContainsKey(language);

    /// <summary>
    /// Text for a key in a language. An unknown language or key falls
    /// back to the Persian source instead of breaking the screen; a key
    /// missing even there is returned as itself so the gap is visible
    /// in testing rather than hidden.
    /// </summary>
    public static string Get(string language, string key)
    {
        if (Catalogs.TryGetValue(language, out var catalog)
            && catalog.TryGetValue(key, out string? value))
            return value;
        if (Catalogs.TryGetValue(SourceLanguage, out var source)
            && source.TryGetValue(key, out string? sourceValue))
            return sourceValue;
        return key;
    }

    /// <summary>Right-to-left languages the interface knows today.</summary>
    public static bool IsRightToLeft(string language) =>
        language is "fa" or "ar" or "ur" or "he";
}
