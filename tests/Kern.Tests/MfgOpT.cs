using System.Collections.Generic;
using ShouTech.Domain.Entities;
using Xunit;

namespace ShouTech.Kern.Tests;

/// <summary>
/// Manufacturing operations domain rules (migration 147): planned
/// minutes/cost math and the BOM standard cost including routing
/// operations. The transactional behavior (job-card generation,
/// sequence discipline, WIP posting, cancel reversal) is proven by
/// tools/MfgOpsHarness against a migrated database.
/// </summary>
public sealed class MfgOpsTests
{
    [Fact]
    public void BomOperation_PlannedMinutes_AddsSetupToRunTime()
    {
        var operation = new BomOperation { SetupMinutes = 30m, RunMinutesPerUnit = 6m };
        Assert.Equal(90m, operation.PlannedMinutes(10m));
        Assert.Equal(30m, operation.PlannedMinutes(0m));
    }

    [Fact]
    public void BomOperation_PlannedCost_PricesMinutesAtHourlyRate()
    {
        var operation = new BomOperation { SetupMinutes = 30m, RunMinutesPerUnit = 6m };
        Assert.Equal(90m, operation.PlannedCost(10m, 60m));
        Assert.Equal(0m, operation.PlannedCost(10m, 0m));
    }

    [Fact]
    public void Bom_StandardUnitCost_IncludesOperationCost()
    {
        var bom = new Bom
        {
            OutputQty = 10m,
            Lines = new List<BomLine>
            {
                new() { ComponentCode = "RM-1", Qty = 25m, StandardUnitCost = 2m }
            },
            Operations = new List<BomOperation>
            {
                new() { StepNo = 1, OperationName = "Cut", SetupMinutes = 30m, RunMinutesPerUnit = 6m, HourlyRate = 60m },
                new() { StepNo = 2, OperationName = "Assemble", SetupMinutes = 0m, RunMinutesPerUnit = 12m, HourlyRate = 30m }
            }
        };
        // Lines 50 + operations 90 + 60 = 200 per batch of 10.
        Assert.Equal(200m, bom.StandardBatchCost);
        Assert.Equal(20m, bom.StandardUnitCost);
    }

    [Fact]
    public void Bom_WithoutOperations_KeepsLineOnlyStandardCost()
    {
        var bom = new Bom
        {
            OutputQty = 10m,
            Lines = new List<BomLine>
            {
                new() { ComponentCode = "RM-1", Qty = 25m, StandardUnitCost = 2m }
            }
        };
        Assert.Equal(50m, bom.StandardBatchCost);
        Assert.Equal(5m, bom.StandardUnitCost);
    }

    [Fact]
    public void JobCard_MinutesVariance_IsActualMinusPlanned()
    {
        var card = new JobCard { PlannedMinutes = 90m, ActualMinutes = 120m };
        Assert.Equal(30m, card.MinutesVariance);
    }
}
