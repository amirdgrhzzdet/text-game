using System.Text;

namespace TextGame.ConsoleApp;

/// <summary>
/// Display-only fix for Persian text in terminals that do no Arabic shaping
/// and no bidirectional reordering (the Windows console / Visual Studio debug
/// console on Ali's Windows 10 machine: letters came out separated and in
/// reverse order, even with UTF-8 and code page 65001).
///
/// The game brain (TextGame.Core) keeps normal logical-order Persian strings.
/// Only this console front-end converts each line right before printing:
///   1. Arabic/Persian letters are replaced by their joining presentation
///      forms (isolated / final / initial / medial), including پ چ گ ژ،
///      ک/ك، ی/ي، ة، آ، أ، إ، ؤ، ئ، the لا ligature and ZWNJ (نیم‌فاصله).
///   2. Right-to-left runs are reversed into visual order, while embedded
///      left-to-right runs (numbers in Persian or English digits, Latin
///      words) keep their internal order and land in the right place.
///
/// The converter is enabled on Windows only, because Linux/macOS terminals
/// already shape and reorder Persian correctly and converting there would
/// break the text. For testing it can be forced either way with the
/// environment variable TEXTGAME_PERSIAN_TERMINAL=1 (force on) or =0 (off).
/// No external package is used; this is our own small implementation.
/// </summary>
public static class PersianTerminal
{
    private static readonly bool Enabled = ResolveEnabled();

    private static bool ResolveEnabled()
    {
        string? forced = Environment.GetEnvironmentVariable("TEXTGAME_PERSIAN_TERMINAL");
        if (forced == "1") return true;
        if (forced == "0") return false;
        return OperatingSystem.IsWindows();
    }

    // ------------------------------------------------------------ output

    public static void WriteLine() => Console.WriteLine();

    public static void WriteLine(string text) => Console.WriteLine(Convert(text));

    /// <summary>Writes a prompt; the trailing ": " / "؟ " stays at the end so
    /// the cursor sits after it, where the player types.</summary>
    public static void Write(string text) => Console.Write(Convert(text, isPrompt: true));

    // --------------------------------------------------------- conversion

    public static string Convert(string text, bool isPrompt = false)
    {
        if (!Enabled || text.Length == 0 || !text.Any(IsArabicLetter))
            return text;

        string suffix = "";
        if (isPrompt)
        {
            foreach (string tail in new[] { ": ", "؟ ", "? " })
            {
                if (text.EndsWith(tail, StringComparison.Ordinal))
                {
                    suffix = tail;
                    text = text[..^tail.Length];
                    break;
                }
            }
        }

        List<Token> tokens = Tokenize(text);
        ResolveNeutrals(tokens);

        // Merge neighbouring tokens of the same direction into runs.
        var runs = new List<Token>();
        foreach (Token token in tokens)
        {
            if (runs.Count > 0 && runs[^1].Direction == token.Direction)
                runs[^1].Text += token.Text;
            else
                runs.Add(new Token(token.Direction, token.Text));
        }

        // Base direction is right-to-left (the line contains Persian):
        // visual order is the runs in reverse, each RTL run shaped and
        // reversed, each LTR run (numbers, Latin) left as it is.
        var builder = new StringBuilder();
        for (int i = runs.Count - 1; i >= 0; i--)
            builder.Append(runs[i].Direction == Direction.RightToLeft
                ? ShapeRun(runs[i].Text)
                : runs[i].Text);
        builder.Append(suffix);
        return builder.ToString();
    }

    // --------------------------------------------------------- tokenizing

    // Number is kept apart from LeftToRight: digits are weak in bidi terms, so
    // two separate numbers in a Persian line swap places visually (the list
    // marker "2)" ends up right of the "۵" inside the sentence), while a
    // Latin phrase keeps its word order.
    private enum Direction { RightToLeft, LeftToRight, Number, Neutral }

    private sealed class Token(Direction direction, string text)
    {
        public Direction Direction { get; set; } = direction;
        public string Text { get; set; } = text;
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (IsArabicLetter(c) || IsDiacritic(c) || c is '\u200C' or '\u200D')
            {
                int start = i;
                while (i < text.Length &&
                       (IsArabicLetter(text[i]) || IsDiacritic(text[i]) ||
                        text[i] is '\u200C' or '\u200D'))
                    i++;
                tokens.Add(new Token(Direction.RightToLeft, text[start..i]));
            }
            else if (IsLeftToRightChar(c) ||
                     ((c is '-' or '+' or '.') && i + 1 < text.Length && IsDigit(text[i + 1]) &&
                      (tokens.Count == 0 || tokens[^1].Direction == Direction.Neutral)))
            {
                int start = i;
                i++; // first char (letter, digit, or a sign before a digit)
                while (i < text.Length)
                {
                    if (IsLeftToRightChar(text[i])) { i++; continue; }
                    // Keep separators inside numbers/words: 40.00, 1/2, a-b.
                    if (text[i] is '.' or ',' or '/' or ':' or '-' or '+' or '_' or '%' &&
                        i + 1 < text.Length && IsLeftToRightChar(text[i + 1]))
                    {
                        i += 2;
                        continue;
                    }
                    if (text[i] == '%' && i > start && IsDigit(text[i - 1])) { i++; continue; }
                    break;
                }
                // A list marker such as "۱)" or "1)" travels with its number,
                // so it stays readable at the right edge of the line instead
                // of being mirrored into "(۱".
                if (start == 0 && i < text.Length && text[i] == ')' && IsDigit(text[i - 1]) &&
                    (i + 1 == text.Length || text[i + 1] == ' '))
                    i++;
                string tokenText = text[start..i];
                bool hasLatin = tokenText.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
                tokens.Add(new Token(
                    hasLatin ? Direction.LeftToRight : Direction.Number, tokenText));
            }
            else
            {
                int start = i;
                while (i < text.Length && !IsArabicLetter(text[i]) && !IsDiacritic(text[i]) &&
                       text[i] is not ('\u200C' or '\u200D') && !IsLeftToRightChar(text[i]))
                {
                    // Stop a neutral run before a signed number, e.g. " -5".
                    if (text[i] is '-' or '+' && i > start && i + 1 < text.Length &&
                        IsDigit(text[i + 1]))
                        break;
                    i++;
                }
                tokens.Add(new Token(Direction.Neutral, text[start..i]));
            }
        }
        return tokens;
    }

    /// <summary>Neutrals (spaces, punctuation) between two runs of the same
    /// direction take that direction; otherwise they take the base
    /// right-to-left direction. This keeps e.g. the colon of "پول:" attached
    /// to the Persian word and the spaces inside a Persian sentence inside
    /// the RTL run, so word order reverses as a whole.</summary>
    private static void ResolveNeutrals(List<Token> tokens)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Direction != Direction.Neutral) continue;
            Direction? before = i > 0 ? tokens[i - 1].Direction : null;
            Direction? after = i + 1 < tokens.Count ? tokens[i + 1].Direction : null;
            tokens[i].Direction =
                before is not null && before == after && before != Direction.Number
                    ? before.Value
                    : Direction.RightToLeft;
        }
    }

    // ------------------------------------------------------------ shaping

    /// <summary>Shapes one RTL run and returns it in visual (reversed) order.</summary>
    private static string ShapeRun(string run)
    {
        // Build clusters in logical order first (a shaped glyph plus any
        // diacritics that belong to it), then reverse the cluster list.
        var clusters = new List<string>();
        for (int i = 0; i < run.Length; i++)
        {
            char c = run[i];

            if (c == '\u200C') continue; // ZWNJ: breaks joining, prints nothing
            if (c == '\u200D') continue; // ZWJ: forces joining, prints nothing
            if (IsDiacritic(c))
            {
                if (clusters.Count > 0) clusters[^1] += c;
                else clusters.Add(c.ToString());
                continue;
            }

            if (Forms.TryGetValue(c, out LetterForms forms))
            {
                bool joinsPrevious = JoinsToPrevious(run, i);
                bool joinsNext = forms.DualJoining && JoinsToNext(run, i);

                // Lam-alef ligature: لا، لآ، لأ، لإ become one glyph.
                if (c == 'ل' && NextSignificant(run, i) is int next &&
                    run[next] is 'ا' or 'آ' or 'أ' or 'إ')
                {
                    char ligature = run[next] switch
                    {
                        'آ' => joinsPrevious ? '\uFEF6' : '\uFEF5',
                        'أ' => joinsPrevious ? '\uFEF8' : '\uFEF7',
                        'إ' => joinsPrevious ? '\uFEFA' : '\uFEF9',
                        _ => joinsPrevious ? '\uFEFC' : '\uFEFB',
                    };
                    clusters.Add(ligature.ToString());
                    i = next; // consume the alef as well
                    continue;
                }

                char glyph = (joinsPrevious, joinsNext) switch
                {
                    (true, true) => forms.Medial ?? forms.Final ?? forms.Isolated,
                    (true, false) => forms.Final ?? forms.Isolated,
                    (false, true) => forms.Initial ?? forms.Isolated,
                    _ => forms.Isolated,
                };
                clusters.Add(glyph.ToString());
            }
            else
            {
                // Spaces, punctuation, brackets: keep the character, but
                // mirror brackets so "(آرام)" still encloses the word.
                clusters.Add(Mirror(c).ToString());
            }
        }

        clusters.Reverse();
        return string.Concat(clusters);
    }

    /// <summary>True when the previous significant character joins forward
    /// into the letter at <paramref name="index"/> (no ZWNJ in between).</summary>
    private static bool JoinsToPrevious(string run, int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            char c = run[i];
            if (IsDiacritic(c)) continue;
            if (c == '\u200D') return true;
            if (c == '\u200C') return false;
            return Forms.TryGetValue(c, out LetterForms prev) && prev.DualJoining;
        }
        return false;
    }

    /// <summary>True when the next significant character is a letter that
    /// accepts a join from the left (everything except ء), with no ZWNJ
    /// in between.</summary>
    private static bool JoinsToNext(string run, int index)
    {
        for (int i = index + 1; i < run.Length; i++)
        {
            char c = run[i];
            if (IsDiacritic(c)) continue;
            if (c == '\u200D') return true;
            if (c == '\u200C') return false;
            return Forms.ContainsKey(c) && c != 'ء';
        }
        return false;
    }

    private static int? NextSignificant(string run, int index)
    {
        for (int i = index + 1; i < run.Length; i++)
        {
            if (IsDiacritic(run[i])) continue;
            return i;
        }
        return null;
    }

    private static char Mirror(char c) => c switch
    {
        '(' => ')',
        ')' => '(',
        '[' => ']',
        ']' => '[',
        '{' => '}',
        '}' => '{',
        '<' => '>',
        '>' => '<',
        _ => c,
    };

    // ------------------------------------------------------- character sets

    private static bool IsArabicLetter(char c) =>
        (c is >= '\u0621' and <= '\u064A' && c != '\u0640') || // ء..ي (tatweel below)
        c == '\u0640' ||                                        // ـ tatweel
        (c is >= '\u066E' and <= '\u06D3' && !IsDigit(c)) ||    // پ چ گ ژ ک ی ...
        c is >= '\uFB50' and <= '\uFDFF' ||                     // already shaped
        c is >= '\uFE80' and <= '\uFEFC';

    private static bool IsDiacritic(char c) =>
        c is >= '\u064B' and <= '\u065F' || c == '\u0670' ||
        c is >= '\u06D6' and <= '\u06ED';

    private static bool IsDigit(char c) =>
        c is >= '0' and <= '9' || c is >= '۰' and <= '۹' || c is >= '٠' and <= '٩';

    private static bool IsLeftToRightChar(char c) =>
        IsDigit(c) || c is >= 'a' and <= 'z' || c is >= 'A' and <= 'Z' ||
        c is >= 'À' and <= 'ÿ';

    // ---------------------------------------------------- presentation forms

    private readonly record struct LetterForms(
        char Isolated, char? Final, char? Initial, char? Medial, bool DualJoining);

    // Isolated / final / initial / medial presentation forms.
    // Right-joining letters (ا د ر ز ژ و ة آ أ إ ؤ ى) have no initial/medial.
    private static readonly Dictionary<char, LetterForms> Forms = new()
    {
        ['ء'] = new('\uFE80', null, null, null, false),
        ['آ'] = new('\uFE81', '\uFE82', null, null, false),
        ['أ'] = new('\uFE83', '\uFE84', null, null, false),
        ['ؤ'] = new('\uFE85', '\uFE86', null, null, false),
        ['إ'] = new('\uFE87', '\uFE88', null, null, false),
        ['ئ'] = new('\uFE89', '\uFE8A', '\uFE8B', '\uFE8C', true),
        ['ا'] = new('\uFE8D', '\uFE8E', null, null, false),
        ['ب'] = new('\uFE8F', '\uFE90', '\uFE91', '\uFE92', true),
        ['ة'] = new('\uFE93', '\uFE94', null, null, false),
        ['ت'] = new('\uFE95', '\uFE96', '\uFE97', '\uFE98', true),
        ['ث'] = new('\uFE99', '\uFE9A', '\uFE9B', '\uFE9C', true),
        ['ج'] = new('\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0', true),
        ['ح'] = new('\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4', true),
        ['خ'] = new('\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8', true),
        ['د'] = new('\uFEA9', '\uFEAA', null, null, false),
        ['ذ'] = new('\uFEAB', '\uFEAC', null, null, false),
        ['ر'] = new('\uFEAD', '\uFEAE', null, null, false),
        ['ز'] = new('\uFEAF', '\uFEB0', null, null, false),
        ['س'] = new('\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4', true),
        ['ش'] = new('\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8', true),
        ['ص'] = new('\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC', true),
        ['ض'] = new('\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0', true),
        ['ط'] = new('\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4', true),
        ['ظ'] = new('\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8', true),
        ['ع'] = new('\uFEC9', '\uFECA', '\uFECB', '\uFECC', true),
        ['غ'] = new('\uFECD', '\uFECE', '\uFECF', '\uFED0', true),
        ['ف'] = new('\uFED1', '\uFED2', '\uFED3', '\uFED4', true),
        ['ق'] = new('\uFED5', '\uFED6', '\uFED7', '\uFED8', true),
        ['ك'] = new('\uFED9', '\uFEDA', '\uFEDB', '\uFEDC', true), // Arabic kaf
        ['ل'] = new('\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0', true),
        ['م'] = new('\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4', true),
        ['ن'] = new('\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8', true),
        ['ه'] = new('\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC', true),
        ['و'] = new('\uFEED', '\uFEEE', null, null, false),
        ['ى'] = new('\uFEEF', '\uFEF0', null, null, false),
        ['ي'] = new('\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4', true), // Arabic yeh
        ['پ'] = new('\uFB56', '\uFB57', '\uFB58', '\uFB59', true),
        ['چ'] = new('\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D', true),
        ['ژ'] = new('\uFB8A', '\uFB8B', null, null, false),
        ['ک'] = new('\uFB8E', '\uFB8F', '\uFB90', '\uFB91', true), // Persian kaf
        ['گ'] = new('\uFB92', '\uFB93', '\uFB94', '\uFB95', true),
        ['ی'] = new('\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF', true), // Persian yeh
        ['ـ'] = new('\u0640', '\u0640', '\u0640', '\u0640', true), // tatweel
    };
}
