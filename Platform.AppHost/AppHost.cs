var builder = DistributedApplication.CreateBuilder(args);

// SQL initialization scripts for Appointments.
var scriptsDirectory = Path.Combine(
    AppContext.BaseDirectory,
    "db",
    "p1");

var appointmentsCreationScript = string.Join(
    Environment.NewLine,
    File.ReadAllText(
        Path.Combine(scriptsDirectory, "schema.sql")),
    File.ReadAllText(
        Path.Combine(scriptsDirectory, "procedures.sql")),
    File.ReadAllText(
        Path.Combine(scriptsDirectory, "seed.sql")));

// SQL Server.
var sqlPassword = builder.AddParameter(
    "sql-password",
    secret: true);

var sql = builder.AddSqlServer(
        "sql",
        password: sqlPassword)
    .WithDataVolume();

// Appointments database.
var appointmentsDb = sql
    .AddDatabase("AppointmentsDb", "ClinicAppointmentsDB")
    .WithCreationScript(appointmentsCreationScript);

// Catalog database.
var catalogDb = sql.AddDatabase("CatalogDb");

// MongoDB.
var mongodb = builder.AddMongoDB("mongodb")
    .WithDataVolume();

// Feedback database.
var feedbackDb = mongodb.AddDatabase(
    "FeedbackDb",
    "ClinicFeedbackDB");

// Redis distributed cache.
// Redis is optional: dependent services must be able
// to start and operate even when the cache is unavailable.
var redis = builder
    .AddRedis("redis")
    .WithDataVolume();

// Appointments API.
var appointmentsApi = builder
    .AddProject<Projects.Appointments_Api>("appointments-api")
    .WithReference(appointmentsDb)
    .WithHttpHealthCheck("/health")
    .WaitFor(appointmentsDb);

// Catalog API.
// Redis is referenced but is not a startup dependency.
var catalogApi = builder
    .AddProject<Projects.Catalog_Api>("catalog-api")
    .WithReference(catalogDb)
    .WithReference(redis)
    .WithHttpHealthCheck("/health")
    .WaitFor(catalogDb);

// Feedback API.
var feedbackApi = builder
    .AddProject<Projects.Feedback_WebApi>("feedback-api")
    .WithReference(feedbackDb)
    .WithHttpHealthCheck("/health")
    .WaitFor(feedbackDb);

// Aggregator.
// Redis is optional and does not block application startup.
var aggregator = builder
    .AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(appointmentsApi)
    .WithReference(catalogApi)
    .WithReference(feedbackApi)
    .WithReference(redis)
    .WithHttpHealthCheck("/health")
    .WaitFor(appointmentsApi)
    .WaitFor(catalogApi)
    .WaitFor(feedbackApi);

// API Gateway.
builder
    .AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithReference(appointmentsApi)
    .WithReference(catalogApi)
    .WithReference(feedbackApi)
    .WithReference(aggregator)
    .WithHttpHealthCheck("/health", endpointName: "http")
    .WaitFor(aggregator)
    .WithHttpEndpoint(port: 5000, name: "http")
    .WithExternalHttpEndpoints();

builder.Build().Run();