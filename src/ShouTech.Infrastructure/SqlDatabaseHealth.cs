using System.Diagnostics;
using Microsoft.Data.SqlClient;
using ShouTech.Domain.Interfaces;

namespace ShouTech.Infrastructure;

public sealed class SqlDatabaseHealth : IDatabaseHealth
{
    private readonly string _connectionString;
    private readonly TimeSpan _timeout;

    public SqlDatabaseHealth(string connectionString, TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("A database connection string is required.", nameof(connectionString));

        _connectionString = connectionString;
        _timeout = timeout ?? TimeSpan.FromSeconds(5);
    }

    public async Task<DatabaseHealthResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await using var connection = new SqlConnection(_connectionString);
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(_timeout);
            await connection.OpenAsync(timeoutSource.Token).ConfigureAwait(false);
            await using var command = new SqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(timeoutSource.Token).ConfigureAwait(false);
            stopwatch.Stop();
            return new DatabaseHealthResult(true, "SqlServer", "Database connection is healthy.", stopwatch.Elapsed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return new DatabaseHealthResult(false, "SqlServer", "Database connection timed out.", stopwatch.Elapsed);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new DatabaseHealthResult(false, "SqlServer", ex.Message, stopwatch.Elapsed);
        }
    }
}
