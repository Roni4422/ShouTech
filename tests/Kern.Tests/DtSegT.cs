using System;
using ShouTech.Domain;
using Xunit;

namespace Kern.Tests
{
    /// <summary>
    /// Keyboard-arrow date control (owner directive 2026-12-02):
    /// the pure segment rules behind DateArw — token order per
    /// Options date format, stepping with rollover/clamping, and
    /// RTL-mirrored segment movement.
    /// </summary>
    public class DateSegTests
    {
        [Theory]
        [InlineData("dd/MM/yyyy", "Day,Month,Year")]
        [InlineData("yyyy-MM-dd", "Year,Month,Day")]
        [InlineData("MM/dd/yyyy", "Month,Day,Year")]
        [InlineData("dd.MM.yyyy", "Day,Month,Year")]
        [InlineData("M/d/yyyy", "Month,Day,Year")]
        public void Order_FollowsPatternTokens(string pattern, string expected)
            => Assert.Equal(expected, string.Join(",", DateSeg.Order(pattern)));

        [Fact]
        public void Step_DayRollsOverMonthAndYear()
        {
            Assert.Equal(new DateTime(2026, 2, 1),
                DateSeg.Step(new DateTime(2026, 1, 31), DateSegKind.Day, 1));
            Assert.Equal(new DateTime(2027, 1, 1),
                DateSeg.Step(new DateTime(2026, 12, 31), DateSegKind.Day, 1));
            Assert.Equal(new DateTime(2026, 1, 31),
                DateSeg.Step(new DateTime(2026, 2, 1), DateSegKind.Day, -1));
        }

        [Fact]
        public void Step_MonthAndYearClampToValidDay()
        {
            Assert.Equal(new DateTime(2026, 2, 28),
                DateSeg.Step(new DateTime(2026, 1, 31), DateSegKind.Month, 1));
            Assert.Equal(new DateTime(2028, 2, 29),
                DateSeg.Step(new DateTime(2028, 1, 31), DateSegKind.Month, 1));
            Assert.Equal(new DateTime(2029, 2, 28),
                DateSeg.Step(new DateTime(2028, 2, 29), DateSegKind.Year, 1));
        }

        [Fact]
        public void MoveIndex_MirrorsUnderRtlAndStopsAtEnds()
        {
            Assert.Equal(1, DateSeg.MoveIndex(0, 1, isRtl: false));
            Assert.Equal(1, DateSeg.MoveIndex(2, -1, isRtl: false));
            Assert.Equal(0, DateSeg.MoveIndex(1, 1, isRtl: true));
            Assert.Equal(2, DateSeg.MoveIndex(1, -1, isRtl: true));
            Assert.Equal(2, DateSeg.MoveIndex(2, 1, isRtl: false));
            Assert.Equal(0, DateSeg.MoveIndex(0, -1, isRtl: false));
        }

        [Fact]
        public void Caret_MapsToSegmentIncludingSeparators()
        {
            const string text = "02/12/2026";
            Assert.Equal(0, DateSeg.IndexAtCaret(text, 0, "dd/MM/yyyy"));
            Assert.Equal(0, DateSeg.IndexAtCaret(text, 2, "dd/MM/yyyy"));
            Assert.Equal(1, DateSeg.IndexAtCaret(text, 3, "dd/MM/yyyy"));
            Assert.Equal(2, DateSeg.IndexAtCaret(text, 10, "dd/MM/yyyy"));
        }

        [Fact]
        public void Parse_RoundTripsAndClampsInvalidTypedDates()
        {
            var date = new DateTime(2026, 12, 2);
            foreach (var pattern in new[] { "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "dd.MM.yyyy" })
            {
                Assert.True(DateSeg.TryParseDisplayed(DateSeg.Format(date, pattern), pattern, out var parsed));
                Assert.Equal(date, parsed);
            }
            Assert.False(DateSeg.TryParseDisplayed("31/02/2026", "dd/MM/yyyy", out _));
            Assert.Equal(new DateTime(2026, 2, 28),
                DateSeg.ParseOrClamp("31/02/2026", "dd/MM/yyyy", date));
        }
    }
}
