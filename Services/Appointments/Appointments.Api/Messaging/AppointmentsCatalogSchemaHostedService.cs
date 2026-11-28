using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Appointments.Api.Messaging;

public sealed class AppointmentsCatalogSchemaHostedService
    : IHostedService
{
    private readonly string _connectionString;

    private readonly ILogger<AppointmentsCatalogSchemaHostedService> _logger;

    public AppointmentsCatalogSchemaHostedService(
        IConfiguration configuration,
        ILogger<AppointmentsCatalogSchemaHostedService> logger)
    {
        _connectionString =
            configuration.GetConnectionString("AppointmentsDb")
            ?? throw new InvalidOperationException(
                "Connection string 'AppointmentsDb' is missing.");

        _logger = logger;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        const string sql = """
            IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Products
                (
                    ProductId BIGINT NOT NULL
                        CONSTRAINT PK_Products PRIMARY KEY,

                    ProductName NVARCHAR(150) NOT NULL,

                    Price DECIMAL(10, 2) NOT NULL
                        CONSTRAINT CK_Products_Price
                        CHECK (Price >= 0),

                    LastCatalogEventAtUtc DATETIME2(7) NOT NULL,

                    UpdatedAtUtc DATETIME2(7) NOT NULL
                        CONSTRAINT DF_Products_UpdatedAtUtc
                        DEFAULT SYSUTCDATETIME()
                );
            END;

            IF OBJECT_ID(N'dbo.ProcessedEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ProcessedEvents
                (
                    EventId UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT PK_ProcessedEvents PRIMARY KEY,

                    EventType NVARCHAR(200) NOT NULL,

                    ProcessedAtUtc DATETIME2(7) NOT NULL
                        CONSTRAINT DF_ProcessedEvents_ProcessedAtUtc
                        DEFAULT SYSUTCDATETIME()
                );
            END;
            """;

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(ct);

        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.CommandTimeout = 30;

        await command.ExecuteNonQueryAsync(ct);

        _logger.LogInformation(
            "Appointments Catalog synchronization tables are ready.");
    }

    public Task StopAsync(CancellationToken ct)
    {
        return Task.CompletedTask;
    }
}