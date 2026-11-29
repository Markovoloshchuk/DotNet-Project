using System.Text;
using Auth.Api.Configuration;
using Auth.Api.Data;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Platform.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// Shared platform configuration.
builder.AddServiceDefaults();

// Identity database connection from Aspire.
var connectionString =
    builder.Configuration.GetConnectionString("IdentityDb")
    ?? throw new InvalidOperationException(
        "Connection string 'IdentityDb' is missing.");

// JWT configuration.
var jwtOptions =
    builder.Configuration
        .GetSection(JwtOptions.SectionName)
        .Get<JwtOptions>()
    ?? throw new InvalidOperationException(
        "JWT configuration is missing.");

if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
    string.IsNullOrWhiteSpace(jwtOptions.Audience))
{
    throw new InvalidOperationException(
        "JWT issuer and audience must be configured.");
}

var signingKeyBytes = Encoding.UTF8.GetBytes(
    jwtOptions.SecretKey);

if (signingKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "JWT secret key must contain at least 32 bytes.");
}

// Validate and bind JWT options.
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(
        options => options.AccessTokenMinutes > 0,
        "Access token lifetime must be positive.")
    .Validate(
        options => options.RefreshTokenDays > 0,
        "Refresh token lifetime must be positive.")
    .Validate(
        options => options.SecretKey.Length >= 32,
        "JWT secret key must contain at least 32 characters.")
    .ValidateOnStart();

// Email configuration.
builder.Services
    .AddOptions<EmailOptions>()
    .Bind(builder.Configuration.GetSection(EmailOptions.SectionName))
    .Validate(
        options =>
            Uri.TryCreate(
                options.PublicBaseUrl,
                UriKind.Absolute,
                out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps ||
             uri.Scheme == Uri.UriSchemeHttp),
        "Email PublicBaseUrl must be an absolute HTTP or HTTPS URL.")
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.ConfirmationPath),
        "Email confirmation path must be configured.")
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.PasswordResetPath),
        "Password reset path must be configured.")
    .ValidateOnStart();

// Entity Framework Core.
builder.Services.AddDbContext<AuthDbContext>(options =>
{
    options.UseSqlServer(
        connectionString,
        sqlOptions =>
        {
            sqlOptions.EnableRetryOnFailure();
        });
});

// ASP.NET Core Identity.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Password policy.
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;

        // Account lockout.
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        // User settings.
        options.User.RequireUniqueEmail = true;

        // Email confirmation.
        options.SignIn.RequireConfirmedEmail = true;
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddDefaultTokenProviders();

// Identity tokens are valid for one hour.
builder.Services.Configure<DataProtectionTokenProviderOptions>(
    options =>
    {
        options.TokenLifespan = TimeSpan.FromHours(1);
    });

// JWT Bearer Authentication.
var signingKey = new SymmetricSecurityKey(signingKeyBytes);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.SaveToken = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,

                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,

                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,

                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,

                ValidAlgorithms =
                [
                    SecurityAlgorithms.HmacSha256
                ],

                ClockSkew = TimeSpan.Zero,

                NameClaimType = "username",
                RoleClaimType = "role"
            };
    });

// Authorization.
builder.Services.AddAuthorization();

// Token service.
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

builder.Services.AddScoped<
    IJwtTokenService,
    JwtTokenService>();

// Email service.
builder.Services.AddScoped<
    IAppEmailSender,
    SmtpEmailSender>();

// Controllers.
builder.Services.AddControllers();

// ProblemDetails.
builder.Services.AddProblemDetails();

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Apply migrations and initialize default roles in Development.
if (app.Environment.IsDevelopment())
{
    await AuthDbInitializer.InitializeAsync(app.Services);
}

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

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Aspire health endpoints.
app.MapDefaultEndpoints();

app.Run();