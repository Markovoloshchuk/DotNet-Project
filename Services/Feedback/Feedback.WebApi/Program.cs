using Feedback.Application;
using Feedback.Application.Common.Mappings;
using Feedback.Infrastructure;
using Feedback.Infrastructure.Settings;
using Feedback.WebApi.ExceptionHandling;
using Feedback.WebApi.Messaging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Messaging;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// RabbitMQ client.
// Aspire registers one IConnection for the application.
builder.AddRabbitMQClient("messaging");

// Automatically declare exchanges, queues and bindings.
builder.Services.AddHostedService<RabbitMqTopologyHostedService>();

// MongoDB connection from Aspire.
var feedbackConnectionString =
    builder.Configuration.GetConnectionString("FeedbackDb");

if (!string.IsNullOrWhiteSpace(feedbackConnectionString))
{
    builder.Configuration["FeedbackDatabase:ConnectionString"] =
        feedbackConnectionString;
}

// Controllers.
builder.Services.AddControllers();

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Application: MediatR, Behaviors, FluentValidation.
builder.Services.AddApplication(builder.Configuration);

// AutoMapper.
builder.Services.AddAutoMapper(cfg =>
{
    cfg.LicenseKey =
        builder.Configuration["LuckyPenny:LicenseKey"];

    cfg.AddMaps(typeof(PatientReviewProfile).Assembly);
});

// Infrastructure: MongoDB, repositories, seeders, indexes.
builder.Services.AddInfrastructure(builder.Configuration);

// Catalog event handler.
builder.Services.AddScoped<
    ProductReviewCatalogEventHandler>();

// RabbitMQ consumer.
// Registered after Infrastructure hosted services so that MongoDB
// indexes and existing seeders are initialized first.
builder.Services.AddHostedService<
    FeedbackCatalogConsumer>();

// MongoDB Health Check.
// MongoClient is registered as a singleton by AddInfrastructure.
builder.Services
    .AddHealthChecks()
    .AddMongoDb(
        databaseNameFactory: serviceProvider =>
            serviceProvider
                .GetRequiredService<IOptions<FeedbackDatabaseSettings>>()
                .Value.DatabaseName,
        name: "feedback-mongodb",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready", "database"],
        timeout: TimeSpan.FromSeconds(5));

// Global exception handling.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

// Correlation ID middleware.
app.UseMiddleware<CorrelationIdMiddleware>();

// Exception handling.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

// Shared health endpoints.
app.MapDefaultEndpoints();

app.Run();