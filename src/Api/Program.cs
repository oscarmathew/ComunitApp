using ComunitApp.Api;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using System.Threading.RateLimiting;
using ComunitApp.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["Secrets:Directory"] is { Length: > 0 } secretsDirectory)
    builder.Configuration.AddKeyPerFile(secretsDirectory, optional: false, reloadOnChange: false);

builder.Services.AddTrustedReverseProxy(builder.Configuration);

builder.Services.AddSerilog((_, logger) => logger.WriteTo.Console());
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions.TryAdd("code", context.ProblemDetails.Status switch
    {
        400 => "request.invalid",
        401 => "authentication.required",
        403 => "access.denied",
        404 => "resource.notFound",
        409 => "resource.conflict",
        429 => "request.rateLimited",
        _ => "request.failed",
    });
});
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState.Where(entry => entry.Value?.Errors.Count > 0)
            .ToDictionary(entry => entry.Key, _ => new[] { "request.field.invalid" });
        var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
        };
        problem.Extensions["code"] = "request.invalid";
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem);
    };
});
builder.Services.AddOpenApi();
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Postgres"));
builder.Services.AddSharedDataProtection(builder.Configuration);
builder.Services.AddEmailDelivery(builder.Configuration);
builder.Services.AddScoped<ComunitApp.Application.Identity.PasswordRecoveryService>();
builder.Services.AddScoped<ComunitApp.Application.Identity.AdministratorService>();
builder.Services.AddScoped<ComunitApp.Application.Identity.CommunityUserService>();
builder.Services.AddScoped<ComunitApp.Application.Governance.BoardService>();
builder.Services.AddScoped<ComunitApp.Application.Identity.CommunityAdministratorService>();
builder.Services.AddScoped<ComunitApp.Application.Communities.CommunityService>();
builder.Services.AddScoped<ComunitApp.Application.Communities.CommunitySetupService>();
builder.Services.AddScoped<ComunitApp.Application.Communities.ICommunityAccessPolicy,
    ComunitApp.Application.Communities.CommunityAccessPolicy>();
builder.Services.AddScoped<ComunitApp.Application.Properties.PropertyService>();
builder.Services.AddScoped<ComunitApp.Application.Contacts.ContactService>();
builder.Services.AddScoped<ComunitApp.Application.People.PersonService>();
builder.Services.AddScoped<ComunitApp.Application.Coefficients.CoefficientPolicyService>();
builder.Services.AddScoped<ComunitApp.Application.Coefficients.PropertyCoefficientService>();
builder.Services.AddScoped<ComunitApp.Application.Coefficients.CoefficientReviewService>();
builder.Services.AddScoped<ComunitApp.Application.Expenses.ExpenseCategoryService>();
builder.Services.AddScoped<ComunitApp.Application.Expenses.CategoryCatalogService>();
builder.Services.AddScoped<ComunitApp.Application.Allocation.AllocationRuleService>();
builder.Services.AddScoped<ComunitApp.Application.Budgets.BudgetService>();
builder.Services.AddScoped<ComunitApp.Application.Dues.DuesPreviewService>();
builder.Services.AddScoped<ComunitApp.Application.Dues.DuesSettingsService>();
builder.Services.AddScoped<ComunitApp.Application.Dues.MonthlyDuesService>();
builder.Services.AddScoped<ComunitApp.Application.Assessments.AssessmentPreviewService>();
builder.Services.AddScoped<ComunitApp.Application.Assessments.AssessmentAgreementService>();
builder.Services.AddScoped<ComunitApp.Application.Assessments.ReceiptService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.BankAccountService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.TreasuryService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.YearEndService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.YearEndExportService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.FinancialIndicatorService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.FinanceDashboardService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ExpenseReportService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.StatementProfileService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ExpenseService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ExpenseCorrectionService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.StatementGroupService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.StatementImportService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.CollectionService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.SupplierCreditService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.OtherIncomeService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.BankReturnService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ReceiptRegisterService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.OrdinaryChangeService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ReceiptAccountService>();
builder.Services.AddScoped<ComunitApp.Application.Collections.CollectionScheduleService>();
builder.Services.AddScoped<ComunitApp.Application.Finance.ExpensePaymentService>();
builder.Services.AddScoped<ComunitApp.Application.People.PersonOwnershipService>();
builder.Services.AddScoped<ComunitApp.Application.Ownerships.OwnershipService>();
builder.Services.AddScoped<ComunitApp.Application.Identity.SessionService>();
builder.Services.AddScoped<ComunitApp.Application.Identity.TwoFactorService>();
builder.Services.Configure<TwoFactorOptions>(options =>
    options.RequireGlobalAdministratorTwoFactor = builder.Configuration.GetValue(
        "Security:RequireGlobalAdministratorTwoFactor", !builder.Environment.IsDevelopment()));
builder.Services.AddScoped<ComunitApp.Application.Invitations.InvitationService>();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.HeaderName = "X-CSRF-TOKEN";
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
        }));
});
builder.Services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"]);
builder.Services.AddExceptionHandler<SepaKeyExceptionHandler>();

var app = builder.Build();

var migrateOnly = args.Contains("--migrate-only", StringComparer.Ordinal);
if (migrateOnly || app.Configuration.GetValue(DatabaseMigrations.StartupSetting, false))
{
    await DatabaseMigrations.ApplyPendingAsync(app.Services,
        app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ComunitApp.DatabaseMigrations"),
        app.Lifetime.ApplicationStopping);
}

if (migrateOnly) return;

if (args.Contains("--setup-administrator"))
{
    await AdministratorSetup.RunAsync(app.Services, app.Configuration);
    return;
}

app.UseTrustedReverseProxy();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (Exception error) when (!context.Response.HasStarted &&
        error.GetBaseException() is Npgsql.PostgresException { SqlState: "P4701" })
    {
        await Results.Problem(statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["code"] = "yearEnd.closed" }).ExecuteAsync(context);
    }
});
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseTwoFactorEnforcement();
app.UseRateLimiter();
app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
});

app.Run();

public partial class Program
{
}
