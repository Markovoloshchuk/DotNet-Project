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

// Auth database.
var identityDb = sql.AddDatabase(
    "IdentityDb",
    "ClinicIdentityDb");

// Duende IdentityServer database.
var identityServerDb = sql.AddDatabase(
    "IdentityServerDb",
    "ClinicIdentityServerDB");

// Shared JWT signing key for Auth.Api and existing APIs.
var jwtSecretKey = builder.AddParameter(
    "jwt-secret-key",
    secret: true);

// Aggregator Client Credentials secret for Duende.
var aggregatorServiceSecret = builder.AddParameter(
    "identityserver-aggregator-client-secret",
    secret: true);

// Keycloak administrator credentials.
var keycloakAdminUsername = builder.AddParameter(
    "keycloak-admin-username",
    "admin");

var keycloakAdminPassword = builder.AddParameter(
    "keycloak-admin-password",
    secret: true);

// Keycloak.
var keycloak = builder.AddKeycloak(
    "keycloak",
    8080,
    keycloakAdminUsername,
    keycloakAdminPassword);

// MongoDB.
#pragma warning disable ASPIREMONGODB001
var mongodb = builder.AddMongoDB("mongodb")
    .WithDataVolume()
    .WithReplicaSet();
#pragma warning restore ASPIREMONGODB001

// Feedback database.
var feedbackDb = mongodb.AddDatabase(
    "FeedbackDb",
    "ClinicFeedbackDB");

// Redis distributed cache.
var redis = builder
    .AddRedis("redis")
    .WithDataVolume();

// RabbitMQ message broker.
var rabbitMq = builder
    .AddRabbitMQ("messaging")
    .WithDataVolume()
    .WithManagementPlugin(port: 15672);

// Appointments API.
var appointmentsApi = builder
    .AddProject<Projects.Appointments_Api>("appointments-api")
    .WithReference(appointmentsDb)
    .WithReference(rabbitMq)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "true")
    .WithHttpHealthCheck("/health")
    .WaitFor(appointmentsDb)
    .WaitFor(rabbitMq)
    .WaitFor(keycloak);

// Catalog API.
var catalogApi = builder
    .AddProject<Projects.Catalog_Api>("catalog-api")
    .WithReference(catalogDb)
    .WithReference(redis)
    .WithReference(rabbitMq)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "true")
    .WithHttpHealthCheck("/health")
    .WaitFor(catalogDb)
    .WaitFor(rabbitMq)
    .WaitFor(keycloak);

// Feedback API.
var feedbackApi = builder
    .AddProject<Projects.Feedback_WebApi>("feedback-api")
    .WithReference(feedbackDb)
    .WithReference(rabbitMq)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "true")
    .WithHttpHealthCheck("/health")
    .WaitFor(feedbackDb)
    .WaitFor(rabbitMq)
    .WaitFor(keycloak);

// Auth Service.
var authApi = builder
    .AddProject<Projects.Auth_Api>("auth-api")
    .WithReference(identityDb)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithHttpHealthCheck("/health")
    .WaitFor(identityDb)
    .WaitFor(keycloak);

// Payments API.
var paymentsApi = builder
    .AddProject<Projects.Payments_Api>("payments-api")
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "true")
    .WithHttpHealthCheck("/health")
    .WaitFor(keycloak);

// Duende IdentityServer.
var identityServer = builder
    .AddProject<Projects.Platform_IdentityServer>("identityserver")
    .WithReference(identityServerDb)
    .WithEnvironment(
        "IdentityServer__IssuerUri",
        "https://localhost:5001")
    .WithEnvironment(
        "IdentityServer__AggregatorServiceSecret",
        aggregatorServiceSecret)
    .WithHttpsEndpoint(
        port: 5001,
        name: "https")
    .WithHttpHealthCheck(
        "/health",
        endpointName: "https")
    .WithExternalHttpEndpoints()
    .WaitFor(identityServerDb);

// Aggregator.
var aggregator = builder
    .AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(appointmentsApi)
    .WithReference(catalogApi)
    .WithReference(feedbackApi)
    .WithReference(redis)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "true")
    .WithHttpHealthCheck("/health")
    .WaitFor(appointmentsApi)
    .WaitFor(catalogApi)
    .WaitFor(feedbackApi)
    .WaitFor(keycloak);

// API Gateway.
builder
    .AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithReference(appointmentsApi)
    .WithReference(catalogApi)
    .WithReference(feedbackApi)
    .WithReference(authApi)
    .WithReference(paymentsApi)
    .WithReference(identityServer)
    .WithReference(aggregator)
    .WithReference(keycloak)
    .WithEnvironment("Jwt__Issuer", "Arnika.Auth")
    .WithEnvironment("Jwt__Audience", "Arnika.Services")
    .WithEnvironment("Jwt__SecretKey", jwtSecretKey)
    .WithEnvironment("Jwt__UsePlatformAuthentication", "true")
    .WithEnvironment("Jwt__ProtectControllers", "false")
    .WithHttpHealthCheck("/health", endpointName: "http")
    .WaitFor(authApi)
    .WaitFor(paymentsApi)
    .WaitFor(identityServer)
    .WaitFor(aggregator)
    .WaitFor(keycloak)
    .WithHttpEndpoint(port: 5000, name: "http")
    .WithExternalHttpEndpoints();

builder.Build().Run();