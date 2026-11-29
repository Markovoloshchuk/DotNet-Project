using Payments.Api.Services;
using Platform.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// Shared platform configuration, including JWT authentication.
builder.AddServiceDefaults();

// Time provider.
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

// Payment service.
builder.Services.AddSingleton<
    IPaymentService,
    InMemoryPaymentService>();

// Controllers.
builder.Services.AddControllers();

// ProblemDetails.
builder.Services.AddProblemDetails();

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Correlation ID middleware.
app.UseMiddleware<CorrelationIdMiddleware>();

// Exception handling.
app.UseExceptionHandler();

// Swagger UI.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Independent JWT validation.
app.UseAuthentication();
app.UseAuthorization();

// HTTP endpoints.
app.MapControllers();

// Aspire health endpoints.
app.MapDefaultEndpoints();

app.Run();