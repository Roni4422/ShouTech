using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ShouTech.App.Converters;
using ShouTech.App.Configuration;
using ShouTech.App.Services;
using ShouTech.Domain.Entities;
using ShouTech.Domain.Interfaces;
using ShouTech.Application.Services;
using Xunit;

namespace Kern.Tests
{
    public class UnitTest1
    {
        [Fact]
        public void NullToVisibilityConverter_WhenConvertBackIsCalled_ShouldReturnFalseWithoutThrowing()
        {
            var converter = new NullToVisibilityConverter();

            var result = converter.ConvertBack(null, typeof(bool), null, null!);

            Assert.False((bool)result);
        }

        [Fact]
        public void PwdHash_ShouldVerifyOnlyTheOriginalPassword()
        {
            var password = "Test-only developer password 2026!";
            var stored = PwdHash.Create(password, iterations: 100_000);

            Assert.StartsWith("v1$PBKDF2-SHA512$100000$", stored.Hash);
            Assert.True(PwdHash.Verify(password, stored.Hash, stored.Salt));
            Assert.False(PwdHash.Verify("wrong password", stored.Hash, stored.Salt));
            Assert.False(PwdHash.NeedsRehash(stored.Hash, desiredIterations: 100_000));
        }

        [Fact]
        public void JournalEntry_ShouldAcceptBalancedLines()
        {
            var entry = new JournalEntry(new DateOnly(2026, 8, 21), "Opening balance");
            entry.AddLine(Guid.NewGuid(), debit: 1_000m, credit: 0m);
            entry.AddLine(Guid.NewGuid(), debit: 0m, credit: 1_000m);

            entry.EnsureBalanced();
        }

        [Fact]
        public void JournalEntry_ShouldRejectUnbalancedLines()
        {
            var entry = new JournalEntry(new DateOnly(2026, 8, 21), "Unbalanced entry");
            entry.AddLine(Guid.NewGuid(), debit: 1_000m, credit: 0m);
            entry.AddLine(Guid.NewGuid(), debit: 0m, credit: 900m);

            Assert.Throws<InvalidOperationException>(() => entry.EnsureBalanced());
        }

        [Fact]
        public void JournalLine_ShouldRejectDebitAndCreditOnTheSameLine()
        {
            Assert.Throws<ArgumentException>(() =>
                new JournalLine(Guid.NewGuid(), debit: 10m, credit: 10m));
        }

        [Fact]
        public void JournalEntry_ShouldSupportPostingAndReversalOnlyOnce()
        {
            var entry = new JournalEntry(new DateOnly(2026, 8, 21), "Reversible entry");
            entry.AddLine(Guid.NewGuid(), debit: 100m, credit: 0m);
            entry.AddLine(Guid.NewGuid(), debit: 0m, credit: 100m);

            entry.Post();
            Assert.Equal(JournalEntryStatus.Posted, entry.Status);

            entry.Reverse();
            Assert.Equal(JournalEntryStatus.Reversed, entry.Status);
            Assert.Throws<InvalidOperationException>(() => entry.Post());
        }

        [Fact]
        public void UserPreferences_ShouldNormalizeRegionalAndWindowSettings()
        {
            var preferences = new UsrPref
            {
                Lang = "fr-FR",
                Theme = "unknown",
                CurrencyCode = "sar-random",
                DateFormat = "invalid",
                DecimalDigits = 9,
                WinW = 100,
                WinH = 500
            };

            preferences.Normalize();

            Assert.Equal(LangDirSv.DefaultLanguageCode, preferences.Lang);
            Assert.Equal("Dark", preferences.Theme);
            Assert.Equal("SAR", preferences.CurrencyCode);
            Assert.Equal("dd/MM/yyyy", preferences.DateFormat);
            Assert.Equal(4, preferences.DecimalDigits);
            Assert.Equal(800, preferences.WinW);
            Assert.Equal(600, preferences.WinH);
        }

        [Fact]
        public async Task JournalService_ShouldPersistOnlyBalancedDrafts()
        {
            var repository = new InMemoryJournalRepository();
            var service = new JournalService(repository);
            var debitAccount = Guid.NewGuid();
            var creditAccount = Guid.NewGuid();

            var id = await service.CreateDraftAsync(
                Guid.NewGuid(),
                new DateOnly(2026, 8, 21),
                "Sale transaction",
                "user-001",
                new[]
                {
                    new JournalLineRequest(debitAccount, 250m, 0m),
                    new JournalLineRequest(creditAccount, 0m, 250m)
                });

            Assert.Equal(id, repository.SavedEntry?.Id);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateDraftAsync(
                Guid.NewGuid(),
                new DateOnly(2026, 8, 21),
                "Invalid transaction",
                "user-001",
                new[] { new JournalLineRequest(debitAccount, 250m, 0m) }));
        }

        private sealed class InMemoryJournalRepository : IJournalRepository
        {
            public JournalEntry? SavedEntry { get; private set; }

            public Task SaveDraftAsync(Guid companyId, JournalEntry entry, string userId, CancellationToken cancellationToken = default)
            {
                SavedEntry = entry;
                return Task.CompletedTask;
            }

            public Task PostAsync(Guid journalEntryId, string userId, CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task ReverseAsync(Guid journalEntryId, string userId, string? details = null, CancellationToken cancellationToken = default) =>
                Task.CompletedTask;
        }
    }
}
