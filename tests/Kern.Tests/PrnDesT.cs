using System;
using System.IO;
using ShouTech.App.Services;
using Xunit;

namespace Kern.Tests
{
    /// <summary>Unified print designer: per-window design-file
    /// extensions and import refusal. A design exported for one
    /// window must import only for that window — by extension and
    /// by the target key embedded in the encrypted envelope, so
    /// renaming another window's file does not smuggle it in.</summary>
    public class PrnDesT
    {
        private static string TempPath(string extension)
            => Path.Combine(Path.GetTempPath(), $"shoutech-prndes-{Guid.NewGuid():N}{extension}");

        [Fact]
        public void InvoiceDesign_ImportsOnlyForItsOwnInvoiceKind()
        {
            var salesPath = TempPath(PrnTgts.SalesInvoice.Extension);
            var renamedPath = TempPath(PrnTgts.PurchaseInvoice.Extension);
            try
            {
                Assert.True(DesignFileSvc.ExportForTarget(
                    salesPath, PrnTgts.SalesInvoice, "Sales design", "{\"v\":1}"));

                var payload = DesignFileSvc.ImportForTarget(
                    salesPath, PrnTgts.SalesInvoice, out var name);
                Assert.Equal("{\"v\":1}", payload);
                Assert.Equal("Sales design", name);

                // Another window's extension is refused outright.
                Assert.Null(DesignFileSvc.ImportForTarget(
                    salesPath, PrnTgts.PurchaseInvoice, out _));

                // Renaming the file to the other window's extension
                // still fails: the embedded target key differs.
                File.Copy(salesPath, renamedPath);
                Assert.Null(DesignFileSvc.ImportForTarget(
                    renamedPath, PrnTgts.PurchaseInvoice, out _));
            }
            finally
            {
                if (File.Exists(salesPath)) File.Delete(salesPath);
                if (File.Exists(renamedPath)) File.Delete(renamedPath);
            }
        }

        [Fact]
        public void PosDesign_ImportsOnlyForItsOwnPosWindow()
        {
            var receiptPath = TempPath(PrnTgts.PosReceipt.Extension);
            var renamedPath = TempPath(PrnTgts.PosSessionReport.Extension);
            try
            {
                var setup = PageSetup.ForPaper(PageSetup.PaperThermal80);
                Assert.True(DesignFileSvc.ExportForTarget(
                    receiptPath, PrnTgts.PosReceipt, "POS receipt", setup.ToJson()));

                var payload = DesignFileSvc.ImportForTarget(
                    receiptPath, PrnTgts.PosReceipt, out _);
                Assert.NotNull(PageSetup.FromJson(payload));

                Assert.Null(DesignFileSvc.ImportForTarget(
                    receiptPath, PrnTgts.PosSessionReport, out _));

                File.Copy(receiptPath, renamedPath);
                Assert.Null(DesignFileSvc.ImportForTarget(
                    renamedPath, PrnTgts.PosSessionReport, out _));
            }
            finally
            {
                if (File.Exists(receiptPath)) File.Delete(receiptPath);
                if (File.Exists(renamedPath)) File.Delete(renamedPath);
            }
        }

        [Fact]
        public void PosReportTargets_MapFromBuiltInReportKeys()
        {
            Assert.Equal(PrnTgts.PosCashReport.Key,
                PrnTgts.ForPosReportKey("POS.POSCashReport")?.Key);
            Assert.Equal(PrnTgts.PosPerformanceReport.Key,
                PrnTgts.ForPosReportKey("POS.Performance")?.Key);
            Assert.Equal(PrnTgts.PosSessionReport.Key,
                PrnTgts.ForPosReportKey("POS.ZReport")?.Key);
            Assert.Null(PrnTgts.ForPosReportKey("Inv.StockStatus"));
        }

        [Fact]
        public void ReportPageSize_RoundTripsThermalAndLabelRolls()
        {
            var thermal = PageSetup.FromReportPageSize("THERMAL80:400", 3, false);
            Assert.Equal(PageSetup.PaperThermal80, thermal.PaperKey);
            Assert.Equal(80, thermal.WidthMm);
            Assert.Equal(400, thermal.HeightMm);

            var label = PageSetup.FromReportPageSize("LABEL:50x30x3x2.5", 2, false);
            Assert.Equal(PageSetup.PaperLabelRoll, label.PaperKey);
            Assert.Equal(50, label.WidthMm);
            Assert.Equal(30, label.HeightMm);
            Assert.Equal(3, label.LabelColumns);
            Assert.Equal(2.5, label.LabelGapMm);
        }
    }
}
