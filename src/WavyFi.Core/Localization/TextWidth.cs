using System.Globalization;
using System.Text;

namespace WavyFi.Localization;

/// <summary>
/// Terminal column arithmetic for the command-line tables. Chinese (and
/// other East Asian wide) characters take two cells each, so padding by
/// string length misaligns every column after one.
/// </summary>
public static class TextWidth
{
    /// <summary>How many terminal cells a text occupies.</summary>
    public static int Of(string text)
    {
        int cells = 0;
        foreach (var rune in text.EnumerateRunes())
            cells += Cells(rune);
        return cells;
    }

    public static int Cells(Rune rune)
    {
        int c = rune.Value;
        bool wide =
            c is >= 0x1100 and <= 0x115F      // Hangul Jamo
              or >= 0x2E80 and <= 0x303E      // CJK radicals, punctuation
              or >= 0x3041 and <= 0x33FF      // kana, CJK symbols
              or >= 0x3400 and <= 0x4DBF      // CJK extension A
              or >= 0x4E00 and <= 0x9FFF      // CJK unified ideographs
              or >= 0xA000 and <= 0xA4CF      // Yi
              or >= 0xAC00 and <= 0xD7A3      // Hangul syllables
              or >= 0xF900 and <= 0xFAFF      // CJK compatibility ideographs
              or >= 0xFE30 and <= 0xFE4F      // CJK compatibility forms
              or >= 0xFF00 and <= 0xFF60      // fullwidth forms
              or >= 0xFFE0 and <= 0xFFE6
              or >= 0x1F300 and <= 0x1FAFF    // emoji
              or >= 0x20000 and <= 0x3FFFD;   // CJK extensions B and later
        if (wide) return 2;

        return Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark or UnicodeCategory.Format ? 0 : 1;
    }

    /// <summary>Pads to a column width; a text already wider is returned
    /// as it is (the column overflows rather than losing data).</summary>
    public static string Pad(string text, int width, bool right = false)
    {
        int missing = width - Of(text);
        if (missing <= 0) return text;
        var padding = new string(' ', missing);
        return right ? padding + text : text + padding;
    }

    /// <summary>Cuts a text that is wider than the column, ending it with
    /// "…"; the result is not padded.</summary>
    public static string Truncate(string text, int width)
    {
        if (Of(text) <= width) return text;
        var result = new StringBuilder();
        int used = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            int cells = Cells(rune);
            if (used + cells > width - 1) break;
            result.Append(rune.ToString());
            used += cells;
        }
        return result.Append('…').ToString();
    }

    /// <summary>Word-wraps to a line width. A word longer than a line —
    /// which is what a Chinese sentence without spaces amounts to — is
    /// broken where the line ends.</summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new StringBuilder();
        int used = 0;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int wordCells = Of(word);
            if (used > 0 && used + 1 + wordCells <= width)
            {
                line.Append(' ').Append(word);
                used += 1 + wordCells;
                continue;
            }
            if (used > 0 && wordCells <= width)
            {
                yield return line.ToString();
                line.Clear();
                used = 0;
            }
            else if (used > 0)
            {
                line.Append(' ');
                used++;
            }

            foreach (var rune in word.EnumerateRunes())
            {
                int cells = Cells(rune);
                if (used > 0 && used + cells > width)
                {
                    yield return line.ToString().TrimEnd();
                    line.Clear();
                    used = 0;
                }
                line.Append(rune.ToString());
                used += cells;
            }
        }
        if (used > 0) yield return line.ToString();
    }
}
