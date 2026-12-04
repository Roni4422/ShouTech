using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ShouTech.Domain;
using ShouTech.Domain.Entities;

namespace ShouTech.Application.Services;

/// <summary>
/// Bank statement file parser (migration 141): generic CSV with
/// column mapping, OFX (SGML and XML flavours), and QIF. Parsing is
/// pure — it reads bytes and returns lines; persistence, duplicate
/// control, and matching live in OperationsService/Repository.
/// Amounts are signed in bank-account terms (positive = money in =
/// book debit). Row-level problems are collected as row errors so
/// the preview can show them; a file that is not a statement at all
/// fails with ACC-5027 and an incomplete CSV mapping with ACC-5030.
/// </summary>
public static class BankStatementParser
{
    public sealed record ParseOutcome(
        string Format,
        IReadOnlyList<BankImportLine> Lines,
        IReadOnlyList<string> Headers,
        BankImportMapping DetectedMapping,
        DateOnly? PeriodFrom,
        DateOnly? PeriodTo,
        decimal? ClosingBalance,
        string? ExternalAccountId);

    public static string Sha256Hex(byte[] content)
        => Convert.ToHexString(SHA256.HashData(content));

    public static ParseOutcome Parse(string fileName, byte[] content, BankImportMapping? mapping)
    {
        ArgumentNullException.ThrowIfNull(content);
        var text = Decode(content);
        var format = DetectFormat(fileName, text);
        return format switch
        {
            "OFX" => ParseOfx(text),
            "QIF" => ParseQif(text, mapping),
            _ => ParseCsv(text, mapping)
        };
    }

    // ------------------------------------------------------------ decode / detect

    private static string Decode(byte[] content)
    {
        if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF)
            return Encoding.UTF8.GetString(content, 3, content.Length - 3);
        if (content.Length >= 2 && content[0] == 0xFF && content[1] == 0xFE)
            return Encoding.Unicode.GetString(content, 2, content.Length - 2);
        if (content.Length >= 2 && content[0] == 0xFE && content[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(content, 2, content.Length - 2);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }

    private static string DetectFormat(string fileName, string text)
    {
        var head = text.Length > 4096 ? text[..4096] : text;
        if (head.Contains("OFXHEADER", StringComparison.OrdinalIgnoreCase)
            || head.Contains("<OFX", StringComparison.OrdinalIgnoreCase)
            || head.Contains("<STMTTRN>", StringComparison.OrdinalIgnoreCase))
            return "OFX";
        if (head.Contains("!Type:", StringComparison.OrdinalIgnoreCase))
            return "QIF";
        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".ofx" => "OFX",
            ".qif" => "QIF",
            _ => "CSV"
        };
    }

    // ------------------------------------------------------------ CSV

    private static readonly Dictionary<string, string[]> HeaderAliases = new()
    {
        ["date"] = new[] { "date", "transactiondate", "valuedate", "postingdate", "entrydate", "\u0627\u0644\u062A\u0627\u0631\u064A\u062E", "\u062A\u0627\u0631\u064A\u062E" },
        ["reference"] = new[] { "reference", "ref", "referenceno", "referencenumber", "cheque", "chequeno", "checkno", "checknumber", "docno", "documentno", "\u0627\u0644\u0645\u0631\u062C\u0639", "\u0631\u0642\u0645\u0627\u0644\u0634\u064A\u0643", "\u0627\u0644\u0631\u0642\u0645" },
        ["description"] = new[] { "description", "narrative", "memo", "details", "particulars", "name", "\u0627\u0644\u0628\u064A\u0627\u0646", "\u0627\u0644\u0648\u0635\u0641", "\u0627\u0644\u062A\u0641\u0627\u0635\u064A\u0644" },
        ["amount"] = new[] { "amount", "value", "transactionamount", "\u0627\u0644\u0645\u0628\u0644\u063A", "\u0627\u0644\u0642\u064A\u0645\u0629" },
        ["debit"] = new[] { "debit", "withdrawal", "withdrawals", "paidout", "\u0645\u062F\u064A\u0646", "\u0633\u062D\u0628" },
        ["credit"] = new[] { "credit", "deposit", "deposits", "paidin", "\u062F\u0627\u0626\u0646", "\u0625\u064A\u062F\u0627\u0639", "\u0627\u064A\u062F\u0627\u0639" },
        ["external"] = new[] { "transactionid", "fitid", "uniqueid", "transactionref", "\u0631\u0642\u0645\u0627\u0644\u062D\u0631\u0643\u0629" }
    };

    private static ParseOutcome ParseCsv(string text, BankImportMapping? mapping)
    {
        var delimiter = mapping?.Delimiter ?? DetectDelimiter(text);
        var records = Tokenize(text, delimiter);
        records.RemoveAll(r => r.All(c => string.IsNullOrWhiteSpace(c)));
        if (records.Count == 0)
            throw new AppError(ErrorCodes.BankImportEmpty, "The statement file contains no rows.");

        var effective = Clone(mapping);
        var headers = new List<string>();
        var startRow = 0;
        if (effective.HasHeader)
        {
            headers.AddRange(records[0].Select(h => h.Trim()));
            startRow = 1;
            DetectMapping(headers, effective);
        }
        if (effective.DateColumn is null)
            throw new AppError(ErrorCodes.BankImportMappingInvalid, "No date column is mapped.");
        if (effective.AmountColumn is null && effective.DebitColumn is null && effective.CreditColumn is null)
            throw new AppError(ErrorCodes.BankImportMappingInvalid, "No amount (or debit/credit) column is mapped.");

        var lines = new List<BankImportLine>();
        for (var i = startRow; i < records.Count; i++)
        {
            var row = records[i];
            string Cell(int? index) => index is { } ix && ix >= 0 && ix < row.Count ? row[ix].Trim() : string.Empty;
            var sourceLine = i + 1;
            var dateText = Cell(effective.DateColumn);
            if (!TryParseDate(dateText, effective.DateFormat, out var date))
            {
                lines.Add(new BankImportLine(sourceLine, null, NullIfBlank(Cell(effective.ReferenceColumn)),
                    NullIfBlank(Cell(effective.DescriptionColumn)), 0m, NullIfBlank(Cell(effective.ExternalIdColumn)),
                    $"Line {sourceLine}: date '{dateText}' could not be read."));
                continue;
            }
            decimal amount;
            if (effective.AmountColumn is not null)
            {
                if (!TryParseAmount(Cell(effective.AmountColumn), out amount))
                {
                    lines.Add(new BankImportLine(sourceLine, date, NullIfBlank(Cell(effective.ReferenceColumn)),
                        NullIfBlank(Cell(effective.DescriptionColumn)), 0m, NullIfBlank(Cell(effective.ExternalIdColumn)),
                        $"Line {sourceLine}: amount '{Cell(effective.AmountColumn)}' could not be read."));
                    continue;
                }
            }
            else
            {
                var debitOk = TryParseAmount(Cell(effective.DebitColumn), out var debit);
                var creditOk = TryParseAmount(Cell(effective.CreditColumn), out var credit);
                if (!debitOk || !creditOk || (debit != 0m && credit != 0m))
                {
                    lines.Add(new BankImportLine(sourceLine, date, NullIfBlank(Cell(effective.ReferenceColumn)),
                        NullIfBlank(Cell(effective.DescriptionColumn)), 0m, NullIfBlank(Cell(effective.ExternalIdColumn)),
                        $"Line {sourceLine}: debit/credit amounts could not be read as a single movement."));
                    continue;
                }
                amount = Math.Abs(credit) - Math.Abs(debit);
            }
            if (effective.InvertAmount)
                amount = -amount;
            if (amount == 0m)
            {
                lines.Add(new BankImportLine(sourceLine, date, NullIfBlank(Cell(effective.ReferenceColumn)),
                    NullIfBlank(Cell(effective.DescriptionColumn)), 0m, NullIfBlank(Cell(effective.ExternalIdColumn)),
                    $"Line {sourceLine}: amount is zero."));
                continue;
            }
            lines.Add(new BankImportLine(sourceLine, date, NullIfBlank(Cell(effective.ReferenceColumn)),
                NullIfBlank(Cell(effective.DescriptionColumn)), amount, NullIfBlank(Cell(effective.ExternalIdColumn)), null));
        }
        if (headers.Count == 0 && records.Count > 0)
            headers.AddRange(Enumerable.Range(1, records[0].Count).Select(n => $"Column {n}"));
        return new ParseOutcome("CSV", lines, headers, effective, null, null, null, null);
    }

    private static BankImportMapping Clone(BankImportMapping? mapping) => mapping is null
        ? new BankImportMapping()
        : new BankImportMapping
        {
            HasHeader = mapping.HasHeader,
            Delimiter = mapping.Delimiter,
            DateColumn = mapping.DateColumn,
            ReferenceColumn = mapping.ReferenceColumn,
            DescriptionColumn = mapping.DescriptionColumn,
            AmountColumn = mapping.AmountColumn,
            DebitColumn = mapping.DebitColumn,
            CreditColumn = mapping.CreditColumn,
            ExternalIdColumn = mapping.ExternalIdColumn,
            DateFormat = mapping.DateFormat,
            InvertAmount = mapping.InvertAmount
        };

    private static void DetectMapping(IReadOnlyList<string> headers, BankImportMapping mapping)
    {
        string NormalizeHeader(string header)
        {
            var chars = header.Where(c => char.IsLetterOrDigit(c)).ToArray();
            return new string(chars).ToLowerInvariant();
        }
        int? Find(string field)
        {
            var aliases = HeaderAliases[field];
            for (var i = 0; i < headers.Count; i++)
            {
                var normalized = NormalizeHeader(headers[i]);
                if (aliases.Any(a => string.Equals(NormalizeHeader(a), normalized, StringComparison.Ordinal)))
                    return i;
            }
            return null;
        }
        mapping.DateColumn ??= Find("date");
        mapping.ReferenceColumn ??= Find("reference");
        mapping.DescriptionColumn ??= Find("description");
        mapping.AmountColumn ??= Find("amount");
        mapping.DebitColumn ??= Find("debit");
        mapping.CreditColumn ??= Find("credit");
        mapping.ExternalIdColumn ??= Find("external");
    }

    private static char DetectDelimiter(string text)
    {
        var firstLine = text.Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? string.Empty;
        var candidates = new[] { ',', ';', '\t', '|' };
        var best = ',';
        var bestCount = -1;
        foreach (var candidate in candidates)
        {
            var count = 0;
            var inQuotes = false;
            foreach (var c in firstLine)
            {
                if (c == '"') inQuotes = !inQuotes;
                else if (c == candidate && !inQuotes) count++;
            }
            if (count > bestCount) { bestCount = count; best = candidate; }
        }
        return best;
    }

    private static List<List<string>> Tokenize(string text, char delimiter)
    {
        var records = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
                continue;
            }
            if (c == '"' && field.Length == 0) { inQuotes = true; continue; }
            if (c == delimiter) { row.Add(field.ToString()); field.Clear(); continue; }
            if (c == '\r') continue;
            if (c == '\n') { row.Add(field.ToString()); field.Clear(); records.Add(row); row = new List<string>(); continue; }
            field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            records.Add(row);
        }
        return records;
    }

    // ------------------------------------------------------------ OFX

    private static ParseOutcome ParseOfx(string text)
    {
        string? Field(string block, string tag)
        {
            var match = Regex.Match(block, $"<{tag}>([^<\\r\\n]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        DateOnly? OfxDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 8)
                return null;
            return DateOnly.TryParseExact(value[..8], "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : null;
        }

        var blocks = Regex.Matches(text, "<STMTTRN>(.*?)(?:</STMTTRN>|(?=<STMTTRN>)|(?=</BANKTRANLIST>))",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (blocks.Count == 0)
            throw new AppError(ErrorCodes.BankImportParseFailed, "No OFX transactions (STMTTRN) were found in the file.");
        var lines = new List<BankImportLine>();
        var index = 0;
        foreach (Match block in blocks)
        {
            index++;
            var body = block.Groups[1].Value;
            var date = OfxDate(Field(body, "DTPOSTED") ?? Field(body, "DTUSER"));
            var amountText = Field(body, "TRNAMT");
            var reference = Field(body, "CHECKNUM") ?? Field(body, "REFNUM");
            var name = Field(body, "NAME");
            var memo = Field(body, "MEMO");
            var description = string.Join(" ", new[] { name, memo }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var external = Field(body, "FITID");
            if (date is null || !TryParseAmount(amountText, out var amount) || amount == 0m)
            {
                lines.Add(new BankImportLine(index, date, NullIfBlank(reference), NullIfBlank(description), 0m,
                    NullIfBlank(external), $"OFX transaction {index}: date or amount could not be read."));
                continue;
            }
            lines.Add(new BankImportLine(index, date, NullIfBlank(reference), NullIfBlank(description),
                amount, NullIfBlank(external), null));
        }
        decimal? closing = TryParseAmount(Field(text, "BALAMT"), out var bal) ? bal : null;
        return new ParseOutcome("OFX", lines, Array.Empty<string>(), new BankImportMapping(),
            OfxDate(Field(text, "DTSTART")), OfxDate(Field(text, "DTEND")), closing,
            NullIfBlank(Field(text, "ACCTID")));
    }

    // ------------------------------------------------------------ QIF

    private static ParseOutcome ParseQif(string text, BankImportMapping? mapping)
    {
        var typeMatch = Regex.Match(text, @"!Type:([A-Za-z]+)", RegexOptions.IgnoreCase);
        if (typeMatch.Success && !string.Equals(typeMatch.Groups[1].Value, "Bank", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(typeMatch.Groups[1].Value, "CCard", StringComparison.OrdinalIgnoreCase))
            throw new AppError(ErrorCodes.BankImportParseFailed,
                $"QIF type '{typeMatch.Groups[1].Value}' is not a bank statement.");
        var lines = new List<BankImportLine>();
        DateOnly? date = null;
        decimal? amount = null;
        string? reference = null, payee = null, memo = null;
        var recordNo = 0;
        void Flush()
        {
            if (date is null && amount is null && reference is null && payee is null && memo is null)
                return;
            recordNo++;
            var description = string.Join(" ", new[] { payee, memo }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (date is null || amount is null || amount.Value == 0m)
            {
                lines.Add(new BankImportLine(recordNo, date, NullIfBlank(reference), NullIfBlank(description), 0m, null,
                    $"QIF record {recordNo}: date or amount could not be read."));
            }
            else
            {
                lines.Add(new BankImportLine(recordNo, date, NullIfBlank(reference), NullIfBlank(description),
                    amount.Value, null, null));
            }
            date = null; amount = null; reference = null; payee = null; memo = null;
        }
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('!'))
                continue;
            if (line == "^") { Flush(); continue; }
            var value = line[1..].Trim();
            switch (char.ToUpperInvariant(line[0]))
            {
                case 'D':
                    date = TryParseDate(value, mapping?.DateFormat, out var parsed) ? parsed : null;
                    break;
                case 'T':
                case 'U':
                    amount = TryParseAmount(value, out var parsedAmount) ? parsedAmount : null;
                    break;
                case 'N': reference = value; break;
                case 'P': payee = value; break;
                case 'M': memo = value; break;
            }
        }
        Flush();
        if (lines.Count == 0)
            throw new AppError(ErrorCodes.BankImportParseFailed, "No QIF bank records were found in the file.");
        return new ParseOutcome("QIF", lines, Array.Empty<string>(), Clone(mapping), null, null, null, null);
    }

    // ------------------------------------------------------------ scalars

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static bool TryParseAmount(string? text, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var value = text.Trim();
        var negative = false;
        if (value.StartsWith('(') && value.EndsWith(')'))
        {
            negative = true;
            value = value[1..^1].Trim();
        }
        if (value.EndsWith('-'))
        {
            negative = true;
            value = value[..^1].Trim();
        }
        // Keep digits and separators only (currency symbols/codes go).
        value = new string(value.Where(c => char.IsDigit(c) || c is '.' or ',' or '-' or '+').ToArray());
        if (value.Length == 0)
            return false;
        var lastDot = value.LastIndexOf('.');
        var lastComma = value.LastIndexOf(',');
        if (lastDot >= 0 && lastComma >= 0)
        {
            // The last separator is the decimal one.
            if (lastComma > lastDot)
                value = value.Replace(".", string.Empty).Replace(',', '.');
            else
                value = value.Replace(",", string.Empty);
        }
        else if (lastComma >= 0)
        {
            var decimals = value.Length - lastComma - 1;
            value = decimals is >= 1 and <= 2 && value.Count(c => c == ',') == 1
                ? value.Replace(',', '.')
                : value.Replace(",", string.Empty);
        }
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            return false;
        if (negative)
            amount = -Math.Abs(amount);
        return true;
    }

    internal static bool TryParseDate(string? text, string? format, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var value = text.Trim();
        if (!string.IsNullOrWhiteSpace(format)
            && DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        string[] formats =
        {
            "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd", "dd-MM-yyyy", "dd.MM.yyyy",
            "dd MMM yyyy", "d MMM yyyy", "MMM dd, yyyy"
        };
        if (DateOnly.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        // Numeric d/m/Y or m/d/Y: disambiguate by component range;
        // truly ambiguous values read day-first (the owner's locale),
        // unless an explicit mapping format says otherwise.
        var parts = value.Split(new[] { '/', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3
            && int.TryParse(parts[0], out var first)
            && int.TryParse(parts[1], out var second)
            && int.TryParse(parts[2], out var year))
        {
            if (year < 100)
                year += year < 70 ? 2000 : 1900;
            var (day, month) = first > 12 ? (first, second) : second > 12 ? (second, first) : (first, second);
            try
            {
                date = new DateOnly(year, month, day);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }
        return false;
    }
}
