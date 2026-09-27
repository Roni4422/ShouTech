using Microsoft.Data.SqlClient;
using ShouTech.Domain.Entities;
using ShouTech.Domain.Interfaces;

namespace ShouTech.Infrastructure;

public sealed class SqlJournalRepository : IJournalRepository
{
	private readonly string _connectionString;

	public SqlJournalRepository(string connectionString)
	{
		if (string.IsNullOrWhiteSpace(connectionString))
			throw new ArgumentException("A database connection string is required.", nameof(connectionString));

		_connectionString = connectionString;
	}

	public async Task SaveDraftAsync(Guid companyId, JournalEntry entry, string userId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(entry);
		if (companyId == Guid.Empty)
			throw new ArgumentException("Company is required.", nameof(companyId));
		if (string.IsNullOrWhiteSpace(userId))
			throw new ArgumentException("User is required.", nameof(userId));
		if (entry.Status != JournalEntryStatus.Draft)
			throw new InvalidOperationException("Only draft journal entries can be saved.");

		await using var connection = new SqlConnection(_connectionString);
		await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			const string insertEntry = """
				INSERT INTO dbo.JournalEntries
					(JournalEntryId, CompanyId, EntryDate, Description, Status, CreatedBy)
				VALUES
					(@Id, @CompanyId, @EntryDate, @Description, 0, @CreatedBy);
				""";
			await using (var command = new SqlCommand(insertEntry, connection, transaction))
			{
				command.Parameters.AddWithValue("@Id", entry.Id);
				command.Parameters.AddWithValue("@CompanyId", companyId);
				command.Parameters.AddWithValue("@EntryDate", entry.EntryDate.ToDateTime(TimeOnly.MinValue));
				command.Parameters.AddWithValue("@Description", entry.Description);
				command.Parameters.AddWithValue("@CreatedBy", userId.Trim());
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			const string insertLine = """
				INSERT INTO dbo.JournalEntryLines
					(JournalEntryId, LineNumber, AccountId, Debit, Credit, Note)
				VALUES
					(@JournalEntryId, @LineNumber, @AccountId, @Debit, @Credit, @Note);
				""";
			var lineNumber = 1;
			foreach (var line in entry.Lines)
			{
				await using var command = new SqlCommand(insertLine, connection, transaction);
				command.Parameters.AddWithValue("@JournalEntryId", entry.Id);
				command.Parameters.AddWithValue("@LineNumber", lineNumber++);
				command.Parameters.AddWithValue("@AccountId", line.AccountId);
				command.Parameters.AddWithValue("@Debit", line.Debit);
				command.Parameters.AddWithValue("@Credit", line.Credit);
				command.Parameters.AddWithValue("@Note", (object?)line.Note ?? DBNull.Value);
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
			throw;
		}
	}

	public async Task PostAsync(Guid journalEntryId, string userId, CancellationToken cancellationToken = default)
	{
		if (journalEntryId == Guid.Empty)
			throw new ArgumentException("Journal entry is required.", nameof(journalEntryId));
		if (string.IsNullOrWhiteSpace(userId))
			throw new ArgumentException("User is required.", nameof(userId));

		await using var connection = new SqlConnection(_connectionString);
		await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		await using var command = new SqlCommand("dbo.PostJournalEntry", connection)
		{
			CommandType = System.Data.CommandType.StoredProcedure
		};
		command.Parameters.AddWithValue("@JournalEntryId", journalEntryId);
		command.Parameters.AddWithValue("@PostedBy", userId.Trim());
		await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
	}

	public async Task ReverseAsync(Guid journalEntryId, string userId, string? details = null, CancellationToken cancellationToken = default)
	{
		if (journalEntryId == Guid.Empty)
			throw new ArgumentException("Journal entry is required.", nameof(journalEntryId));
		if (string.IsNullOrWhiteSpace(userId))
			throw new ArgumentException("User is required.", nameof(userId));

		await using var connection = new SqlConnection(_connectionString);
		await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		await using var command = new SqlCommand("dbo.ReverseJournalEntry", connection)
		{
			CommandType = System.Data.CommandType.StoredProcedure
		};
		command.Parameters.AddWithValue("@JournalEntryId", journalEntryId);
		command.Parameters.AddWithValue("@ReversedBy", userId.Trim());
		command.Parameters.AddWithValue("@Details", (object?)details ?? DBNull.Value);
		await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
	}
}
