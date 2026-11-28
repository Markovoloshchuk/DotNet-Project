using Dapper;
using Microsoft.Data.SqlClient;
using Appointments.Dal.Interfaces;

namespace Appointments.Dal.Repositories;

public sealed class CatalogProductRepository
    : RepositoryBase, IProductRepository
{
    public CatalogProductRepository(
        SqlConnection connection,
        Func<SqlTransaction?> currentTransaction)
        : base(connection, currentTransaction)
    {
    }

    public async Task UpsertFromCatalogAsync(
        long productId,
        string productName,
        decimal price,
        DateTime occurredAtUtc,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        const string sql = """
            MERGE dbo.Products WITH (HOLDLOCK) AS target
            USING
            (
                VALUES
                (
                    @ProductId,
                    @ProductName,
                    @Price,
                    @OccurredAtUtc
                )
            ) AS source
            (
                ProductId,
                ProductName,
                Price,
                OccurredAtUtc
            )
            ON target.ProductId = source.ProductId

            WHEN MATCHED
                 AND target.LastCatalogEventAtUtc <= source.OccurredAtUtc
            THEN
                UPDATE SET
                    ProductName = source.ProductName,
                    Price = source.Price,
                    LastCatalogEventAtUtc = source.OccurredAtUtc,
                    UpdatedAtUtc = SYSUTCDATETIME()

            WHEN NOT MATCHED BY TARGET
            THEN
                INSERT
                (
                    ProductId,
                    ProductName,
                    Price,
                    LastCatalogEventAtUtc,
                    UpdatedAtUtc
                )
                VALUES
                (
                    source.ProductId,
                    source.ProductName,
                    source.Price,
                    source.OccurredAtUtc,
                    SYSUTCDATETIME()
                );

            """;

        await Connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProductId = productId,
                    ProductName = productName,
                    Price = price,
                    OccurredAtUtc = occurredAtUtc
                },
                Transaction,
                cancellationToken: ct));
    }
}