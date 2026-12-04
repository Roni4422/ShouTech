// DateHarness — keyboard-arrow date control proof
// (owner directive 2026-12-02: arrows control the date when
// focus is in a date field).
//   A: segment order follows each Options date format + en-US.
//   B: caret positions map to the right segment, separators incl.
//   C: Up/Down stepping rolls over and clamps correctly.
//   D: Left/Right segment movement mirrors under RTL, stops at ends.
//   E: parse/format round-trips; invalid typed dates clamp.
//   F: census — the central class-handler registration exists and
//      every DatePicker construction site is covered by type.
using ShouTech.Domain;

var pass = 0;
var fail = 0;
void Report(string name, bool condition, string detail = "")
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")} - {name}{(condition || detail.Length == 0 ? "" : " | " + detail)}");
    if (condition) pass++; else fail++;
}

void RunSection(string title, Action<Check> section)
{
    try { section((n, c, d) => Report(n, c, d)); }
    catch (Exception ex) { Report($"{title} section executes headlessly", false, ex.GetType().Name + ": " + ex.Message); }
}

static string OrderText(string pattern) => string.Join(",", DateSeg.Order(pattern));

static int CountOccurrences(string text, string needle)
{
    var count = 0;
    var at = 0;
    while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
    {
        count++;
        at += needle.Length;
    }
    return count;
}

static string? FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "ShouTech.ERP.csproj")))
            return dir.FullName;
        dir = dir.Parent;
    }
    return null;
}

RunSection("A", check =>
{
    check("A1 dd/MM/yyyy order is Day,Month,Year",
        OrderText("dd/MM/yyyy") == "Day,Month,Year", OrderText("dd/MM/yyyy"));
    check("A2 yyyy-MM-dd order is Year,Month,Day",
        OrderText("yyyy-MM-dd") == "Year,Month,Day", OrderText("yyyy-MM-dd"));
    check("A3 MM/dd/yyyy order is Month,Day,Year",
        OrderText("MM/dd/yyyy") == "Month,Day,Year", OrderText("MM/dd/yyyy"));
    check("A4 dd.MM.yyyy order is Day,Month,Year",
        OrderText("dd.MM.yyyy") == "Day,Month,Year", OrderText("dd.MM.yyyy"));
    check("A5 en-US M/d/yyyy order is Month,Day,Year",
        OrderText("M/d/yyyy") == "Month,Day,Year", OrderText("M/d/yyyy"));
    check("A6 quoted literals are ignored",
        OrderText("dd'/'MM'/'yyyy") == "Day,Month,Year", OrderText("dd'/'MM'/'yyyy"));
    check("A7 unknown pattern falls back to Day,Month,Year",
        OrderText("") == "Day,Month,Year", OrderText(""));
});

RunSection("B", check =>
{
    const string text = "02/12/2026";
    const string pattern = "dd/MM/yyyy";
    var spans = DateSeg.Spans(text, pattern);
    check("B1 three spans found", spans.Count == 3, spans.Count.ToString());
    check("B2 span kinds follow pattern",
        spans.Count == 3 && spans[0].Kind == DateSegKind.Day &&
        spans[1].Kind == DateSegKind.Month && spans[2].Kind == DateSegKind.Year);
    check("B3 caret at start is segment 0", DateSeg.IndexAtCaret(text, 0, pattern) == 0);
    check("B4 caret just after day digits stays on day", DateSeg.IndexAtCaret(text, 2, pattern) == 0);
    check("B5 caret after separator is month", DateSeg.IndexAtCaret(text, 3, pattern) == 1);
    check("B6 caret inside year is segment 2", DateSeg.IndexAtCaret(text, 8, pattern) == 2);
    check("B7 caret at end is last segment", DateSeg.IndexAtCaret(text, 10, pattern) == 2);
    check("B8 empty text has no segment", DateSeg.IndexAtCaret("", 0, pattern) == -1);
    check("B9 ISO text spans map year first",
        DateSeg.Spans("2026-12-02", "yyyy-MM-dd") is { Count: 3 } iso &&
        iso[0].Kind == DateSegKind.Year && iso[2].Kind == DateSegKind.Day);
});

RunSection("C", check =>
{
    var jan31 = new DateTime(2026, 1, 31);
    check("C1 day +1 rolls into February",
        DateSeg.Step(jan31, DateSegKind.Day, 1) == new DateTime(2026, 2, 1));
    check("C2 day -1 rolls back into January",
        DateSeg.Step(new DateTime(2026, 2, 1), DateSegKind.Day, -1) == jan31);
    check("C3 month +1 clamps Jan 31 to Feb 28",
        DateSeg.Step(jan31, DateSegKind.Month, 1) == new DateTime(2026, 2, 28));
    check("C4 month +1 clamps Jan 31 to Feb 29 in a leap year",
        DateSeg.Step(new DateTime(2028, 1, 31), DateSegKind.Month, 1) == new DateTime(2028, 2, 29));
    check("C5 year +1 clamps Feb 29 to Feb 28",
        DateSeg.Step(new DateTime(2028, 2, 29), DateSegKind.Year, 1) == new DateTime(2029, 2, 28));
    check("C6 month -1 crosses the year boundary",
        DateSeg.Step(new DateTime(2026, 1, 15), DateSegKind.Month, -1) == new DateTime(2025, 12, 15));
    check("C7 day +1 crosses the year boundary",
        DateSeg.Step(new DateTime(2026, 12, 31), DateSegKind.Day, 1) == new DateTime(2027, 1, 1));
    check("C8 stepping past the maximum leaves the value unchanged",
        DateSeg.Step(DateTime.MaxValue.Date, DateSegKind.Day, 1) == DateTime.MaxValue.Date);
    check("C9 zero delta is a no-op",
        DateSeg.Step(jan31, DateSegKind.Month, 0) == jan31);
});

RunSection("D", check =>
{
    check("D1 LTR Right moves to next segment", DateSeg.MoveIndex(0, 1, false) == 1);
    check("D2 LTR Left moves to previous segment", DateSeg.MoveIndex(2, -1, false) == 1);
    check("D3 RTL Right moves to previous logical segment", DateSeg.MoveIndex(1, 1, true) == 0);
    check("D4 RTL Left moves to next logical segment", DateSeg.MoveIndex(1, -1, true) == 2);
    check("D5 movement stops at the last segment", DateSeg.MoveIndex(2, 1, false) == 2);
    check("D6 movement stops at the first segment", DateSeg.MoveIndex(0, -1, false) == 0);
    check("D7 RTL stops at the visual ends too",
        DateSeg.MoveIndex(0, 1, true) == 0 && DateSeg.MoveIndex(2, -1, true) == 2);
});

RunSection("E", check =>
{
    var date = new DateTime(2026, 12, 2);
    foreach (var pattern in new[] { "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "dd.MM.yyyy", "M/d/yyyy" })
    {
        var formatted = DateSeg.Format(date, pattern);
        check($"E round-trip {pattern} ({formatted})",
            DateSeg.TryParseDisplayed(formatted, pattern, out var parsed) && parsed == date);
    }
    check("E6 invalid day 31/02 does not strictly parse",
        !DateSeg.TryParseDisplayed("31/02/2026", "dd/MM/yyyy", out _));
    check("E7 invalid typed date clamps to Feb 28",
        DateSeg.ParseOrClamp("31/02/2026", "dd/MM/yyyy", DateTime.Today) == new DateTime(2026, 2, 28));
    check("E8 month 13 clamps to December",
        DateSeg.ParseOrClamp("15/13/2026", "dd/MM/yyyy", DateTime.Today) == new DateTime(2026, 12, 15));
    check("E9 two-digit year 26 reads as 2026",
        DateSeg.TryParseDisplayed("02/12/26", "dd/MM/yy", out var twoDigit) &&
        twoDigit == new DateTime(2026, 12, 2));
    check("E10 garbage text falls back",
        DateSeg.ParseOrClamp("abc", "dd/MM/yyyy", date) == date);
    check("E11 stepping a clamped typed date works",
        DateSeg.Step(DateSeg.ParseOrClamp("31/02/2026", "dd/MM/yyyy", date), DateSegKind.Day, 1) ==
        new DateTime(2026, 3, 1));
});

RunSection("F", check =>
{
    var root = FindRepoRoot();
    check("F1 repository root located", root != null);
    if (root == null) return;

    var appText = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));
    check("F2 central DatePicker class handler is registered",
        appText.Contains("typeof(DatePicker)") && appText.Contains("DateArw.OnPreviewKeyDown"));
    check("F3 grid behavior yields arrows to date editors",
        File.ReadAllText(Path.Combine(root, "app", "DataGridTableBehavior.cs"))
            .Contains("IsDateEditorFocused"));

    var xamlSites = 0;
    var codeSites = 0;
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "app"), "*.xaml", SearchOption.AllDirectories))
        xamlSites += CountOccurrences(File.ReadAllText(file), "<DatePicker");
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "app"), "*.cs", SearchOption.AllDirectories))
    {
        var text = File.ReadAllText(file);
        codeSites += CountOccurrences(text, "DatePicker _") + CountOccurrences(text, "new DatePicker");
    }
    check("F4 census finds XAML date fields", xamlSites > 0, xamlSites.ToString());
    check("F5 census finds code-built date fields", codeSites > 0, codeSites.ToString());
    Console.WriteLine($"INFO - census: {xamlSites} XAML DatePicker elements, {codeSites} code construction sites; " +
                      "the class handler covers every one by type.");
});

Console.WriteLine($"RESULT - {pass} PASS / {fail} FAIL");
return fail == 0 ? 0 : 1;

delegate void Check(string name, bool condition, string detail = "");
