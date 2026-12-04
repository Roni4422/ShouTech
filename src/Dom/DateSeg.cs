using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShouTech.Domain;

/// <summary>The three numeric segments of a date field.</summary>
public enum DateSegKind
{
    Day,
    Month,
    Year,
}

/// <summary>One numeric segment's span inside displayed date text.</summary>
public readonly record struct DateSegSpan(DateSegKind Kind, int Start, int Length)
{
    /// <summary>Exclusive end index (start + length).</summary>
    public int End => Start + Length;
}

/// <summary>
/// Pure segmented-date arithmetic for keyboard date control
/// (owner directive 2026-12-02: arrow keys control the date when
/// focus is in a date field). No UI types: the app layer maps
/// key events onto these operations, so the segment rules are
/// provable headlessly.
///
/// Rules (the standard segmented-date pattern):
///  - Segments follow the token order of the effective date
///    pattern (dd/MM/yyyy, yyyy-MM-dd, MM/dd/yyyy, dd.MM.yyyy,
///    M/d/yyyy, ...).
///  - Stepping a segment rolls over naturally (31 Jan + 1 day =
///    1 Feb) and clamps where the target month is shorter
///    (31 Jan + 1 month = 28/29 Feb; 29 Feb + 1 year = 28 Feb).
///  - Left/Right move between segments; under RTL the visual
///    direction mirrors, so the logical index moves the other
///    way for the same physical key.
/// </summary>
public static class DateSeg
{
    private static readonly DateSegKind[] FallbackOrder =
        { DateSegKind.Day, DateSegKind.Month, DateSegKind.Year };

    /// <summary>
    /// The segment kinds in display order for a .NET date pattern.
    /// Quoted literals are ignored; weekday/month-name tokens
    /// (ddd, MMMM, ...) are not numeric segments. Falls back to
    /// day/month/year when the pattern does not name exactly one
    /// numeric day, month and year.
    /// </summary>
    public static IReadOnlyList<DateSegKind> Order(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return FallbackOrder;

        var order = new List<DateSegKind>(3);
        var i = 0;
        while (i < pattern.Length)
        {
            var c = pattern[i];
            if (c == '\'')
            {
                // Quoted literal; '' is an escaped quote.
                i++;
                while (i < pattern.Length)
                {
                    if (pattern[i] == '\'')
                    {
                        if (i + 1 < pattern.Length && pattern[i + 1] == '\'')
                        {
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (c is 'd' or 'M' or 'y')
            {
                var start = i;
                while (i < pattern.Length && pattern[i] == c)
                    i++;
                var run = i - start;
                var kind = c switch
                {
                    'd' when run <= 2 => DateSegKind.Day,
                    'M' when run <= 2 => DateSegKind.Month,
                    'y' => DateSegKind.Year,
                    _ => (DateSegKind?)null,
                };
                if (kind is { } k && !order.Contains(k))
                    order.Add(k);
                continue;
            }

            i++;
        }

        return order.Count == 3 ? order : FallbackOrder;
    }

    /// <summary>
    /// The numeric segment spans of displayed date text under a
    /// pattern, in display order. Empty when the text does not
    /// carry exactly three digit groups.
    /// </summary>
    public static IReadOnlyList<DateSegSpan> Spans(string? text, string? pattern)
    {
        if (string.IsNullOrEmpty(text))
            return Array.Empty<DateSegSpan>();

        var groups = new List<(int Start, int Length)>(3);
        var i = 0;
        while (i < text.Length)
        {
            if (!char.IsDigit(text[i]))
            {
                i++;
                continue;
            }
            var start = i;
            while (i < text.Length && char.IsDigit(text[i]))
                i++;
            groups.Add((start, i - start));
        }

        var order = Order(pattern);
        if (groups.Count != order.Count)
            return Array.Empty<DateSegSpan>();

        var spans = new List<DateSegSpan>(groups.Count);
        for (var g = 0; g < groups.Count; g++)
            spans.Add(new DateSegSpan(order[g], groups[g].Start, groups[g].Length));
        return spans;
    }

    /// <summary>
    /// Index of the segment a caret position belongs to: the
    /// first segment whose end is at or after the caret, so a
    /// caret on a separator belongs to the following segment and
    /// a caret just after a segment's digits stays on it.
    /// -1 when the text has no segments.
    /// </summary>
    public static int IndexAtCaret(string? text, int caretIndex, string? pattern)
    {
        var spans = Spans(text, pattern);
        if (spans.Count == 0)
            return -1;

        var caret = Math.Clamp(caretIndex, 0, text!.Length);
        for (var s = 0; s < spans.Count; s++)
        {
            if (caret <= spans[s].End)
                return s;
        }
        return spans.Count - 1;
    }

    /// <summary>
    /// Steps one segment by a signed amount with rollover and
    /// clamping (DateTime.AddMonths/AddYears clamp to the last
    /// valid day). Stepping past the representable range leaves
    /// the value unchanged instead of throwing.
    /// </summary>
    public static DateTime Step(DateTime value, DateSegKind kind, int delta)
    {
        if (delta == 0)
            return value;
        try
        {
            return kind switch
            {
                DateSegKind.Day => value.AddDays(delta),
                DateSegKind.Month => value.AddMonths(delta),
                _ => value.AddYears(delta),
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return value;
        }
    }

    /// <summary>
    /// Moves a segment index for a Left/Right key. The visual
    /// direction is +1 for Right and -1 for Left; under RTL the
    /// logical index moves the opposite way so the highlight
    /// travels toward the visually adjacent segment. Movement
    /// stops at both ends (no wrap).
    /// </summary>
    public static int MoveIndex(int currentIndex, int visualDirection, bool isRtl, int segmentCount = 3)
    {
        if (segmentCount <= 0)
            return -1;
        var logicalDelta = isRtl ? -visualDirection : visualDirection;
        var next = currentIndex + Math.Sign(logicalDelta);
        return Math.Clamp(next, 0, segmentCount - 1);
    }

    /// <summary>
    /// Strictly parses displayed date text under a pattern's
    /// token order. Two-digit years follow the .NET pivot
    /// (00-49 = 2000s, 50-99 = 1900s).
    /// </summary>
    public static bool TryParseDisplayed(string? text, string? pattern, out DateTime value)
    {
        value = default;
        if (!TryReadGroups(text, pattern, out var day, out var month, out var year))
            return false;
        if (month is < 1 or > 12 || year is < 1 or > 9999)
            return false;
        if (day < 1 || day > DateTime.DaysInMonth(year, month))
            return false;
        value = new DateTime(year, month, day);
        return true;
    }

    /// <summary>
    /// Parses displayed text, clamping out-of-range groups into a
    /// valid date (month 13 becomes December, 31 Feb becomes
    /// 28/29 Feb) so arrow stepping can always start from what
    /// the user typed. Returns the fallback when the text carries
    /// no usable digit groups.
    /// </summary>
    public static DateTime ParseOrClamp(string? text, string? pattern, DateTime fallback)
    {
        if (!TryReadGroups(text, pattern, out var day, out var month, out var year))
            return fallback;
        year = Math.Clamp(year, 1, 9999);
        month = Math.Clamp(month, 1, 12);
        day = Math.Clamp(day, 1, DateTime.DaysInMonth(year, month));
        return new DateTime(year, month, day);
    }

    /// <summary>Formats a date with a pattern, invariant digits.</summary>
    public static string Format(DateTime value, string? pattern) =>
        value.ToString(
            string.IsNullOrWhiteSpace(pattern) ? "dd/MM/yyyy" : pattern,
            CultureInfo.InvariantCulture);

    private static bool TryReadGroups(
        string? text, string? pattern, out int day, out int month, out int year)
    {
        day = month = year = 0;
        var spans = Spans(text, pattern);
        if (spans.Count != 3)
            return false;

        foreach (var span in spans)
        {
            var slice = text!.AsSpan(span.Start, span.Length);
            if (!int.TryParse(slice, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return false;
            switch (span.Kind)
            {
                case DateSegKind.Day:
                    day = n;
                    break;
                case DateSegKind.Month:
                    month = n;
                    break;
                default:
                    year = span.Length <= 2 ? (n <= 49 ? 2000 + n : 1900 + n) : n;
                    break;
            }
        }
        return true;
    }
}
