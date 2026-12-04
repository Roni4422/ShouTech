#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace ShouTech.App.Services;

/// <summary>
/// Unified print page setup + design targets (unified print
/// designer). One page-setup contract drives invoice, voucher/form,
/// report and label printing: sheet papers (A4/A5/A3/Letter/Legal/
/// custom), thermal rolls and adhesive label rolls. Each printable
/// window/document kind is a <see cref="PrnTgt"/> with its OWN
/// proprietary design-file extension; DesignFileSvc embeds the
/// target key in the encrypted envelope and refuses another
/// window's file on import.
/// </summary>
public sealed class PageSetup
{
    public const string PaperA4 = "A4";
    public const string PaperA5 = "A5";
    public const string PaperA3 = "A3";
    public const string PaperLetter = "LETTER";
    public const string PaperLegal = "LEGAL";
    public const string PaperThermal58 = "THERMAL58";
    public const string PaperThermal80 = "THERMAL80";
    public const string PaperLabelRoll = "LABELROLL";
    public const string PaperCustom = "CUSTOM";

    public string PaperKey { get; set; } = PaperA4;
    public double WidthMm { get; set; } = 210;
    public double HeightMm { get; set; } = 297;
    public bool Landscape { get; set; }
    public double MarginTopMm { get; set; } = 10;
    public double MarginBottomMm { get; set; } = 10;
    public double MarginLeftMm { get; set; } = 10;
    public double MarginRightMm { get; set; } = 10;
    public double ScalePercent { get; set; } = 100;
    public int Copies { get; set; } = 1;
    public bool RepeatHeader { get; set; } = true;
    public bool RepeatFooter { get; set; } = true;
    public bool ShowPageNumbers { get; set; } = true;

    /// <summary>Thermal roll: ask the printer to cut after the job
    /// where the driver supports it (recorded in the print ticket
    /// path; harmless on sheet printers).</summary>
    public bool ThermalCut { get; set; } = true;

    /// <summary>Adhesive label roll: labels across one row.</summary>
    public int LabelColumns { get; set; } = 1;
    public double LabelGapMm { get; set; } = 2;

    public bool IsThermal => PaperKey is PaperThermal58 or PaperThermal80;
    public bool IsLabelRoll => PaperKey == PaperLabelRoll;

    public static PageSetup Default() => new();

    public static PageSetup ForPaper(string paperKey)
    {
        var key = NormalizePaperKey(paperKey);
        return key switch
        {
            PaperA5 => new() { PaperKey = key, WidthMm = 148, HeightMm = 210 },
            PaperA3 => new() { PaperKey = key, WidthMm = 297, HeightMm = 420 },
            PaperLetter => new() { PaperKey = key, WidthMm = 216, HeightMm = 279 },
            PaperLegal => new() { PaperKey = key, WidthMm = 216, HeightMm = 356 },
            PaperThermal58 => new()
            {
                PaperKey = key, WidthMm = 58, HeightMm = 297,
                MarginTopMm = 3, MarginBottomMm = 3, MarginLeftMm = 3, MarginRightMm = 3,
                ShowPageNumbers = false
            },
            PaperThermal80 => new()
            {
                PaperKey = key, WidthMm = 80, HeightMm = 297,
                MarginTopMm = 3, MarginBottomMm = 3, MarginLeftMm = 3, MarginRightMm = 3,
                ShowPageNumbers = false
            },
            PaperLabelRoll => new()
            {
                PaperKey = key, WidthMm = 50, HeightMm = 30,
                MarginTopMm = 2, MarginBottomMm = 2, MarginLeftMm = 2, MarginRightMm = 2,
                ShowPageNumbers = false, RepeatHeader = false, RepeatFooter = false
            },
            PaperCustom => new() { PaperKey = key, WidthMm = 210, HeightMm = 297 },
            _ => new() { PaperKey = PaperA4, WidthMm = 210, HeightMm = 297 }
        };
    }

    public static string NormalizePaperKey(string? paperKey)
    {
        var key = (paperKey ?? string.Empty).Trim().ToUpperInvariant().Replace(" ", string.Empty);
        return key switch
        {
            "A4" => PaperA4,
            "A5" => PaperA5,
            "A3" => PaperA3,
            "LETTER" => PaperLetter,
            "LEGAL" => PaperLegal,
            "THERMAL58" or "ROLL58" => PaperThermal58,
            "THERMAL80" or "ROLL80" => PaperThermal80,
            "LABELROLL" or "LABEL" or "ADHESIVE" => PaperLabelRoll,
            "CUSTOM" => PaperCustom,
            _ => PaperA4
        };
    }

    public static IReadOnlyList<string> PaperKeys { get; } = new[]
    {
        PaperA4, PaperA5, PaperA3, PaperLetter, PaperLegal,
        PaperThermal58, PaperThermal80, PaperLabelRoll, PaperCustom
    };

    /// <summary>Clamps every value into a printable range; invalid
    /// stored setups degrade to safe paper instead of breaking
    /// printing.</summary>
    public PageSetup Normalized()
    {
        PaperKey = NormalizePaperKey(PaperKey);
        if (PaperKey is PaperA4 or PaperA5 or PaperA3 or PaperLetter or PaperLegal)
        {
            var preset = ForPaper(PaperKey);
            WidthMm = preset.WidthMm;
            HeightMm = preset.HeightMm;
        }
        else if (IsThermal)
        {
            // Roll width is fixed by the roll; page length stays
            // editable for continuous thermal output.
            WidthMm = ForPaper(PaperKey).WidthMm;
        }
        WidthMm = Clamp(WidthMm, 20, 1000, 210);
        HeightMm = Clamp(HeightMm, 20, 2000, 297);
        MarginTopMm = Clamp(MarginTopMm, 0, 100, 10);
        MarginBottomMm = Clamp(MarginBottomMm, 0, 100, 10);
        MarginLeftMm = Clamp(MarginLeftMm, 0, 100, 10);
        MarginRightMm = Clamp(MarginRightMm, 0, 100, 10);
        ScalePercent = Clamp(ScalePercent, 25, 200, 100);
        Copies = Math.Clamp(Copies, 1, 99);
        LabelColumns = Math.Clamp(LabelColumns, 1, 12);
        LabelGapMm = Clamp(LabelGapMm, 0, 50, 2);
        return this;
    }

    private static double Clamp(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    public static double MmToDip(double mm) => Math.Max(0, mm) * 96.0 / 25.4;
    public static double DipToMm(double dip) => Math.Max(0, dip) * 25.4 / 96.0;

    /// <summary>Page size in WPF device-independent units. Thermal
    /// rolls use their roll width with a long page; the cut flag
    /// travels with the setup for the print-ticket path.</summary>
    public Size SizeDip()
    {
        Normalized();
        var w = MmToDip(WidthMm);
        var h = MmToDip(HeightMm);
        if (Landscape && !IsThermal && !IsLabelRoll)
            (w, h) = (h, w);
        return new Size(w, h);
    }

    public Thickness MarginDip() => new(
        MmToDip(MarginLeftMm), MmToDip(MarginTopMm),
        MmToDip(MarginRightMm), MmToDip(MarginBottomMm));

    /// <summary>Encodes the setup into the report PageSize string
    /// contract (reports persist PageSize/MarginMm/IsLandscape).</summary>
    public string ToReportPageSize()
    {
        Normalized();
        var inv = CultureInfo.InvariantCulture;
        return PaperKey switch
        {
            PaperCustom => $"CUSTOM:{WidthMm.ToString("0.##", inv)}x{HeightMm.ToString("0.##", inv)}",
            PaperLabelRoll => $"LABEL:{WidthMm.ToString("0.##", inv)}x{HeightMm.ToString("0.##", inv)}x{LabelColumns}x{LabelGapMm.ToString("0.##", inv)}",
            PaperThermal58 or PaperThermal80 => $"{PaperKey}:{HeightMm.ToString("0.##", inv)}",
            PaperLetter => "Letter",
            _ => PaperKey
        };
    }

    public static PageSetup FromReportPageSize(string? pageSize, double marginMm, bool landscape)
    {
        var raw = (pageSize ?? "A4").Trim();
        var upper = raw.ToUpperInvariant();
        PageSetup setup;
        if (upper.StartsWith("CUSTOM:", StringComparison.Ordinal))
        {
            setup = ForPaper(PaperCustom);
            var parts = raw[7..].Split('x', 'X');
            if (parts.Length == 2 &&
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
            {
                setup.WidthMm = w;
                setup.HeightMm = h;
            }
        }
        else if (upper.StartsWith("LABEL:", StringComparison.Ordinal))
        {
            setup = ForPaper(PaperLabelRoll);
            var parts = raw[6..].Split('x', 'X');
            if (parts.Length >= 2 &&
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
            {
                setup.WidthMm = w;
                setup.HeightMm = h;
            }
            if (parts.Length >= 3 && int.TryParse(parts[2], out var cols))
                setup.LabelColumns = cols;
            if (parts.Length >= 4 &&
                double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var gap))
                setup.LabelGapMm = gap;
        }
        else if (upper.StartsWith(PaperThermal58, StringComparison.Ordinal) ||
                 upper.StartsWith(PaperThermal80, StringComparison.Ordinal))
        {
            setup = ForPaper(upper.StartsWith(PaperThermal58, StringComparison.Ordinal)
                ? PaperThermal58
                : PaperThermal80);
            var colon = raw.IndexOf(':');
            if (colon >= 0 &&
                double.TryParse(raw[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
                setup.HeightMm = h;
        }
        else
        {
            setup = ForPaper(upper);
        }
        setup.MarginTopMm = setup.MarginBottomMm = setup.MarginLeftMm = setup.MarginRightMm =
            marginMm > 0 ? marginMm : setup.MarginTopMm;
        setup.Landscape = landscape;
        return setup.Normalized();
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public string ToJson() => JsonSerializer.Serialize(Normalized(), JsonOptions);

    public static PageSetup? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<PageSetup>(json, JsonOptions)?.Normalized();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>One printable window/document kind in the unified
/// print designer. The extension is specific to this window: a
/// design file for another window carries a different extension
/// and a different embedded target key, and import refuses it.</summary>
public sealed record PrnTgt(
    string Key,
    DesignFileSvc.Kind Family,
    string Extension,
    string LangKey,
    string? DocKindKey = null)
{
    public string Filter => $"ShouTech design (*{Extension})|*{Extension}";
}

public static class PrnTgts
{
    public static PrnTgt SalesInvoice { get; } = new("SALES_INVOICE", DesignFileSvc.Kind.Invoice, ".stsi", "InvDesigner.KindSalesInvoice", "SALES_INVOICE");
    public static PrnTgt PurchaseInvoice { get; } = new("PURCHASE_INVOICE", DesignFileSvc.Kind.Invoice, ".stpi", "InvDesigner.KindPurchaseInvoice", "PURCHASE_INVOICE");
    public static PrnTgt SalesReturn { get; } = new("SALES_RETURN", DesignFileSvc.Kind.Invoice, ".stsr", "InvDesigner.KindSalesReturn", "SALES_RETURN");
    public static PrnTgt PurchaseReturn { get; } = new("PURCHASE_RETURN", DesignFileSvc.Kind.Invoice, ".stpr", "InvDesigner.KindPurchaseReturn", "PURCHASE_RETURN");
    public static PrnTgt StockEntry { get; } = new("STOCK_ENTRY", DesignFileSvc.Kind.Invoice, ".sten", "InvDesigner.KindStockEntry", "STOCK_ENTRY");
    public static PrnTgt StockExit { get; } = new("STOCK_EXIT", DesignFileSvc.Kind.Invoice, ".stex", "InvDesigner.KindStockExit", "STOCK_EXIT");
    public static PrnTgt JournalVoucher { get; } = new("JOURNAL_VOUCHER", DesignFileSvc.Kind.Invoice, ".stjv", "PrintDesigner.JournalVoucher");
    public static PrnTgt CashVoucher { get; } = new("CASH_VOUCHER", DesignFileSvc.Kind.Invoice, ".stcv", "PrintDesigner.CashVoucher");
    public static PrnTgt ChequeForm { get; } = new("CHEQUE_FORM", DesignFileSvc.Kind.Invoice, ".stch", "PrintDesigner.ChequeForm");
    public static PrnTgt PosReceipt { get; } = new("POS_RECEIPT", DesignFileSvc.Kind.Invoice, ".stpor", "PrintDesigner.PosReceipt");
    public static PrnTgt PosCashReport { get; } = new("POS_CASH_REPORT", DesignFileSvc.Kind.Report, ".stpcr", "PrintDesigner.PosCashReport");
    public static PrnTgt PosPerformanceReport { get; } = new("POS_PERFORMANCE_REPORT", DesignFileSvc.Kind.Report, ".stppf", "PrintDesigner.PosPerformanceReport");
    public static PrnTgt PosSessionReport { get; } = new("POS_SESSION_REPORT", DesignFileSvc.Kind.Report, ".stpss", "PrintDesigner.PosSessionReport");
    public static PrnTgt CustomReport { get; } = new("CUSTOM_REPORT", DesignFileSvc.Kind.Report, ".strd", "PrintDesigner.CustomReport");
    public static PrnTgt BarcodeLabel { get; } = new("BARCODE_LABEL", DesignFileSvc.Kind.Label, ".stld", "PrintDesigner.BarcodeLabel");

    public static IReadOnlyList<PrnTgt> All { get; } = new[]
    {
        SalesInvoice, PurchaseInvoice, SalesReturn, PurchaseReturn,
        StockEntry, StockExit, JournalVoucher, CashVoucher, ChequeForm,
        PosReceipt, PosCashReport, PosPerformanceReport, PosSessionReport,
        CustomReport, BarcodeLabel
    };

    public static PrnTgt? ByKey(string? key)
        => All.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    public static PrnTgt ForInvoiceKind(string docKindKey)
        => All.FirstOrDefault(t => string.Equals(t.DocKindKey, docKindKey, StringComparison.OrdinalIgnoreCase))
           ?? SalesInvoice;

    /// <summary>The POS report target for a built-in POS report
    /// key, or null for non-POS reports. POS reports print through
    /// XptServ/RptRend, which resolves the target's stored page
    /// setup (thermal roll or sheet) at print/PDF time.</summary>
    public static PrnTgt? ForPosReportKey(string? reportKey) => reportKey?.Trim() switch
    {
        "POS.POSCashReport" => PosCashReport,
        "POS.Performance" => PosPerformanceReport,
        "POS.ZReport" => PosSessionReport,
        _ => null
    };

    /// <summary>The target for one base report. The extension is
    /// derived from the report key so a design file for another
    /// report is refused by extension and by embedded target.</summary>
    public static PrnTgt ForReport(string? reportKey)
    {
        var key = string.IsNullOrWhiteSpace(reportKey) ? "CUSTOM_REPORT" : reportKey.Trim();
        var code = new string(key.Where(char.IsLetterOrDigit).Take(10).ToArray()).ToLowerInvariant();
        if (code.Length == 0)
            code = "report";
        return new PrnTgt("REPORT:" + key.ToUpperInvariant(), DesignFileSvc.Kind.Report,
            ".st" + code, "PrintDesigner.CustomReport");
    }
}
