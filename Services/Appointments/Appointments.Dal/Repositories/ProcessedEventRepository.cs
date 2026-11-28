using Dapper;
using Microsoft.Data.SqlClient;
using Appointments.Dal.Interfaces;

namespace Appointments.Dal.Repositories;

public sealed class ProcessedEventRepository
    : RepositoryBase, IProcessedEventRepository
{
    public ProcessedEventRepository(
        SqlConnection connection,
        Func<SqlTransaction?> currentTransaction)
        : base(connection, currentTransaction)
    {
    }

    public async Task<bool> ExistsAsync(
        Guid eventId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        const string sql = """
            SELECT CAST(
                CASE WHEN EXISTS
                (
                    SELECT 1
                    FROM dbo.ProcessedEvents WITH (UPDLOCK, HOLDLOCK)
                    WHERE EventId = @EventId
                )
                THEN 1
                ELSE 0
                END
            AS bit);
            """;

        return await Connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                sql,
                new { EventId = eventId },
                Transaction,
                cancellationToken: ct));
    }

    public async Task AddAsync(
        Guid eventId,
        string eventType,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        const string sql = """
            INSERT INTO dbo.ProcessedEvents
            (
                EventId,
                EventType
            )
            VALUES
            (
                @EventId,
                @EventType
            );
            """;

        await Connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    EventId = eventId,
                    EventType = eventType
                },
                Transaction,
                cancellationToken: ct));
    }
}