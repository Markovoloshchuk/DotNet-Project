using Duende.IdentityServer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.IdentityServer.Data;
using Platform.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Database connection from Aspire.
var connectionString =
    builder.Configuration.GetConnectionString("IdentityServerDb")
    ?? throw new InvalidOperationException(
        "Connection string 'IdentityServerDb' is missing.");

var migrationsAssembly =
    typeof(Program).Assembly.GetName().Name!;

// Persist Data Protection keys across application restarts.
var dataProtectionDirectory = Path.Combine(
    builder.Environment.ContentRootPath,
    "DataProtectionKeys");

Directory.CreateDirectory(dataProtectionDirectory);

builder.Services
    .AddDataProtection()
    .PersistKeysToFileSystem(
        new DirectoryInfo(dataProtectionDirectory))
    .SetApplicationName("Arnika.IdentityServer");

// ASP.NET Identity database.
builder.Services.AddDbContext<ApplicationDbContext>(
    options =>
    {
        options.UseSqlServer(
            connectionString,
            sql =>
            {
                sql.MigrationsAssembly(migrationsAssembly);

                sql.MigrationsHistoryTable(
                    "__EFMigrationsHistory_Application",
                    "dbo");
            });
    });

// ASP.NET Core Identity.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;

        options.User.RequireUniqueEmail = true;

        // This IdentityServer has its own local registration UI.
        options.SignIn.RequireConfirmedEmail = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        options.ClaimsIdentity.RoleClaimType = "role";
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Configure Identity cookies.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "Arnika.IdentityServer";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
});

// MVC and Razor Pages.
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

builder.Services.AddAuthorization();

// Duende IdentityServer.
builder.Services
    .AddIdentityServer(options =>
    {
        options.IssuerUri =
            builder.Configuration["IdentityServer:IssuerUri"];

        options.UserInteraction.LoginUrl = "/account/login";
        options.UserInteraction.LogoutUrl = "/account/logout";
        options.UserInteraction.ConsentUrl = "/consent";
        options.UserInteraction.ErrorUrl = "/error";

        options.Events.RaiseErrorEvents = true;
        options.Events.RaiseInformationEvents = true;
        options.Events.RaiseFailureEvents = true;
        options.Events.RaiseSuccessEvents = true;

        // Use a temporary developer key for this local lab environment.
        options.KeyManagement.Enabled = false;
    })
    .AddAspNetIdentity<ApplicationUser>()

    // SQL Server Configuration Store.
    .AddConfigurationStore(options =>
    {
        options.ConfigureDbContext = db =>
        {
            db.UseSqlServer(
                connectionString,
                sql =>
                {
                    sql.MigrationsAssembly(migrationsAssembly);

                    sql.MigrationsHistoryTable(
                        "__EFMigrationsHistory_Configuration",
                        "dbo");
                });
        };
    })

    // SQL Server Operational Store.
    .AddOperationalStore(options =>
    {
        options.ConfigureDbContext = db =>
        {
            db.UseSqlServer(
                connectionString,
                sql =>
                {
                    sql.MigrationsAssembly(migrationsAssembly);

                    sql.MigrationsHistoryTable(
                        "__EFMigrationsHistory_Operational",
                        "dbo");
                });
        };

        options.EnableTokenCleanup = true;
        options.TokenCleanupInterval = 3600;
    })

    // Development-only signing credential.
    .AddDeveloperSigningCredential(persistKey: false);

var app = builder.Build();

// Apply database migrations and seed configuration in Development.
// SkipDatabaseInitialization is used only by EF Core design-time commands.
if (app.Environment.IsDevelopment() &&
    !builder.Configuration.GetValue<bool>(
        "SkipDatabaseInitialization"))
{
    await IdentityServerDbInitializer.InitializeAsync(
        app.Services,
        builder.Configuration);
}

app.UseMiddleware<CorrelationIdMiddleware>();

app.UseExceptionHandler();

app.UseStaticFiles();

app.UseRouting();

// Duende IdentityServer middleware.
// It also configures the authentication pipeline.
app.UseIdentityServer();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.MapDefaultEndpoints();

app.Run();