using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ShouTech.App.Reporting;
using ShouTech.App.Services;

namespace ShouTech.App.Views.Reports;

// Sales report catalog completion (sales spec section 13): the five
// categories that had no window at the formula-upgrade base. Every
// window reads posted documents through RptQuery and totals reconcile
// across the set (period net == by-customer == by-warehouse).

internal static class SalRptUtil
{
    public static RptFlt[] DateFilters() => new RptFlt[]
    {
        new() { Key = "From", LabelTextKey = "Reports.Filter.DateFrom", Kind = RptFltKind.DateFrom, DefaultValue = new DateTime(DateTime.Today.Year, 1, 1) },
        new() { Key = "To", LabelTextKey = "Reports.Filter.DateTo", Kind = RptFltKind.DateTo, DefaultValue = DateTime.Today },
    };

    public static (DateTime From, DateTime To) Dates(RptFltValues filters)
        => (filters.GetDateOr("From", new DateTime(DateTime.Today.Year, 1, 1)),
            filters.GetDateOr("To", DateTime.Today));

}

/// <summary>Net sales per day/month/year (invoices minus returns).</summary>
public sealed class SalPeriodWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.ByPeriod",
        TitleTextKey = "Reports.SalesByPeriod",
        Columns = new RptCol[]
        {
            new() { Key = "Period", HeaderTextKey = "Reports.Col.Period", Type = RptColType.Text, Width = 120 },
            new() { Key = "DocCount", HeaderTextKey = "Reports.Col.DocCount", Type = RptColType.WholeNumber, Width = 100 },
            new() { Key = "Invoiced", HeaderTextKey = "Reports.Col.Invoiced", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "Returns", HeaderTextKey = "Reports.Col.Returns", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "Net", HeaderTextKey = "Reports.Col.Net", Type = RptColType.Money, Width = 140, Format = "N2" },
        },
        Filters = new RptFlt[]
        {
            new() { Key = "From", LabelTextKey = "Reports.Filter.DateFrom", Kind = RptFltKind.DateFrom, DefaultValue = new DateTime(DateTime.Today.Year, 1, 1) },
            new() { Key = "To", LabelTextKey = "Reports.Filter.DateTo", Kind = RptFltKind.DateTo, DefaultValue = DateTime.Today },
            new()
            {
                Key = "Granularity", LabelTextKey = "Reports.Filter.Granularity", Kind = RptFltKind.Choice,
                Choices = new[]
                {
                    new KeyValuePair<string, string>("Month", "Reports.GranularityMonth"),
                    new KeyValuePair<string, string>("Day", "Reports.GranularityDay"),
                    new KeyValuePair<string, string>("Year", "Reports.GranularityYear"),
                }
            },
        }
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.SalesByPeriodAsync(from, to, filters.GetString("Granularity") ?? "Month", ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows, Totals = RptWinUtil.SumTotals(rows, def.Columns, T("Reports.Totals"), "Period") };
    }
}

/// <summary>Posted sales grouped by customer.</summary>
public sealed class SalByCustWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.ByCustomer",
        TitleTextKey = "Reports.SalesByCustomer",
        Columns = new RptCol[]
        {
            new() { Key = "PartyCode", HeaderTextKey = "Reports.Col.PartyCode", Type = RptColType.Text, Width = 110 },
            new() { Key = "PartyName", HeaderTextKey = "Reports.Col.PartyName", Type = RptColType.Text, Width = 240 },
            new() { Key = "Actual", HeaderTextKey = "Reports.Col.Total", Type = RptColType.Money, Width = 150, Format = "N2" },
        },
        Filters = SalRptUtil.DateFilters()
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.SalesByPartyAsync(from, to, ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows, Totals = RptWinUtil.SumTotals(rows, def.Columns, T("Reports.Totals"), "PartyName") };
    }
}

/// <summary>Net posted sales grouped by warehouse.</summary>
public sealed class SalByWhWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.ByWarehouse",
        TitleTextKey = "Reports.SalesByWarehouse",
        Columns = new RptCol[]
        {
            new() { Key = "WarehouseCode", HeaderTextKey = "Reports.Col.Warehouse", Type = RptColType.Text, Width = 110 },
            new() { Key = "WarehouseName", HeaderTextKey = "Reports.Col.Name", Type = RptColType.Text, Width = 220 },
            new() { Key = "DocCount", HeaderTextKey = "Reports.Col.DocCount", Type = RptColType.WholeNumber, Width = 100 },
            new() { Key = "Subtotal", HeaderTextKey = "Reports.Col.Subtotal", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "Tax", HeaderTextKey = "Reports.Col.Tax", Type = RptColType.Money, Width = 110, Format = "N2" },
            new() { Key = "Total", HeaderTextKey = "Reports.Col.Total", Type = RptColType.Money, Width = 140, Format = "N2" },
        },
        Filters = SalRptUtil.DateFilters()
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.SalesByWarehouseAsync(from, to, ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows, Totals = RptWinUtil.SumTotals(rows, def.Columns, T("Reports.Totals"), "WarehouseName") };
    }
}

/// <summary>Posted sales returns with their recorded reasons.</summary>
public sealed class SalReturnsWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.Returns",
        TitleTextKey = "Reports.SalesReturns",
        Columns = new RptCol[]
        {
            new() { Key = "DocDate", HeaderTextKey = "Reports.Col.Date", Type = RptColType.Date, Width = 100 },
            new() { Key = "DocNo", HeaderTextKey = "Reports.Col.DocNo", Type = RptColType.Text, Width = 120 },
            new() { Key = "PartyCode", HeaderTextKey = "Reports.Col.PartyCode", Type = RptColType.Text, Width = 100 },
            new() { Key = "PartyName", HeaderTextKey = "Reports.Col.PartyName", Type = RptColType.Text, Width = 200 },
            new() { Key = "ReasonName", HeaderTextKey = "Reports.Col.Reason", Type = RptColType.Text, Width = 180 },
            new() { Key = "Subtotal", HeaderTextKey = "Reports.Col.Subtotal", Type = RptColType.Money, Width = 120, Format = "N2" },
            new() { Key = "Tax", HeaderTextKey = "Reports.Col.Tax", Type = RptColType.Money, Width = 100, Format = "N2" },
            new() { Key = "Total", HeaderTextKey = "Reports.Col.Total", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "Currency", HeaderTextKey = "Reports.Col.Currency", Type = RptColType.Text, Width = 70 },
        },
        Filters = SalRptUtil.DateFilters()
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.SalesReturnsAsync(from, to, ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows, Totals = RptWinUtil.SumTotals(rows, def.Columns, T("Reports.Totals"), "PartyName") };
    }
}

/// <summary>Contract fulfillment: contracted vs delivered vs invoiced value.</summary>
public sealed class ContractFulWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.ContractFulfillment",
        TitleTextKey = "Reports.ContractFulfillment",
        Columns = new RptCol[]
        {
            new() { Key = "ContractNo", HeaderTextKey = "Reports.Col.ContractNo", Type = RptColType.Text, Width = 120 },
            new() { Key = "PartyName", HeaderTextKey = "Reports.Col.PartyName", Type = RptColType.Text, Width = 200 },
            new() { Key = "Status", HeaderTextKey = "Reports.Col.Status", Type = RptColType.Text, Width = 100 },
            new() { Key = "StartDate", HeaderTextKey = "Reports.Col.StartDate", Type = RptColType.Date, Width = 100 },
            new() { Key = "EndDate", HeaderTextKey = "Reports.Col.EndDate", Type = RptColType.Date, Width = 100 },
            new() { Key = "ContractedValue", HeaderTextKey = "Reports.Col.ContractedValue", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "DeliveredValue", HeaderTextKey = "Reports.Col.DeliveredValue", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "InvoicedValue", HeaderTextKey = "Reports.Col.InvoicedValue", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "RemainingValue", HeaderTextKey = "Reports.Col.Remaining", Type = RptColType.Money, Width = 130, Format = "N2" },
            new() { Key = "FulfillmentPct", HeaderTextKey = "Reports.Col.FulfillmentPct", Type = RptColType.Percent, Width = 110 },
        },
        Filters = SalRptUtil.DateFilters()
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.ContractFulfillmentAsync(from, to, ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows, Totals = RptWinUtil.SumTotals(rows, def.Columns, T("Reports.Totals"), "PartyName", "FulfillmentPct") };
    }
}

/// <summary>Customers created in the period.</summary>
public sealed class NewCustWin : RptBase
{
    protected override RptDef BuildDefinition() => new()
    {
        ReportKey = "Sales.NewCustomers",
        TitleTextKey = "Reports.NewCustomers",
        Columns = new RptCol[]
        {
            new() { Key = "PartyCode", HeaderTextKey = "Reports.Col.PartyCode", Type = RptColType.Text, Width = 110 },
            new() { Key = "PartyName", HeaderTextKey = "Reports.Col.PartyName", Type = RptColType.Text, Width = 240 },
            new() { Key = "CreatedDate", HeaderTextKey = "Reports.Col.Date", Type = RptColType.Date, Width = 110 },
            new() { Key = "CreatedBy", HeaderTextKey = "Reports.Col.User", Type = RptColType.Text, Width = 140 },
        },
        Filters = SalRptUtil.DateFilters()
    };

    protected override async Task<RptData> LoadDataAsync(RptFltValues filters, CancellationToken ct)
    {
        var (from, to) = SalRptUtil.Dates(filters);
        var raw = await RptQuery.NewCustomersAsync(from, to, ct);
        var def = BuildDefinition();
        var rows = RptWinUtil.Map(raw, def.Columns);
        return new RptData { Columns = def.Columns, Rows = rows };
    }
}
