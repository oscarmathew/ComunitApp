using ComunitApp.Application.Communities;
using ComunitApp.Application.Properties;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Invitations;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComunitApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        services.AddSingleton<ComunitApp.Application.Banking.IWorkbookStatementParser, ComunitApp.Infrastructure.Banking.XlsxBankStatementParser>();
        services.AddSingleton<ComunitApp.Application.Banking.IBankStatementParser, ComunitApp.Infrastructure.Banking.CsvBankStatementParser>();
        services.AddSingleton<ComunitApp.Application.Collections.ISepaFileGenerator, ComunitApp.Infrastructure.Collections.SepaCoreFileGenerator>();
        services.AddSingleton<ComunitApp.Infrastructure.Collections.SepaIbanProtection>();
        services.AddScoped<ComunitApp.Application.Collections.ISepaMandateRepository, ComunitApp.Infrastructure.Collections.SepaMandateRepository>();
        services.AddScoped<ComunitApp.Application.Collections.SepaMandateService>();
        services.AddScoped<ComunitApp.Application.Collections.ISepaSettingsRepository, ComunitApp.Infrastructure.Collections.SepaSettingsRepository>();
        services.AddScoped<ComunitApp.Application.Collections.SepaSettingsService>();
        services.AddScoped<ComunitApp.Application.Collections.ISepaBatchPreviewRepository, ComunitApp.Infrastructure.Collections.SepaBatchPreviewRepository>();
        services.AddScoped<ComunitApp.Application.Collections.SepaBatchPreviewService>();
        services.AddScoped<ComunitApp.Application.Collections.ISepaBatchRepository, ComunitApp.Infrastructure.Collections.SepaBatchRepository>();
        services.AddScoped<ComunitApp.Application.Collections.SepaBatchService>();
        services.AddScoped<ComunitApp.Application.Collections.ISepaFileRepository, ComunitApp.Infrastructure.Collections.SepaFileRepository>();
        services.AddScoped<ComunitApp.Application.Collections.SepaFileService>();
        services.AddScoped<ComunitApp.Application.Collections.IReturnRecollectionRepository, ComunitApp.Infrastructure.Collections.ReturnRecollectionRepository>();
        services.AddScoped<ComunitApp.Application.Collections.ReturnRecollectionService>();
        services.AddScoped<ComunitApp.Application.Finance.IBankAccountRepository, ComunitApp.Infrastructure.Finance.BankAccountRepository>();
        services.AddScoped<ComunitApp.Application.Finance.ITreasuryRepository, ComunitApp.Infrastructure.Finance.TreasuryRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IYearEndRepository, ComunitApp.Infrastructure.Finance.YearEndRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IYearEndExportReader, ComunitApp.Infrastructure.Finance.YearEndRepository>();
        services.AddSingleton<ComunitApp.Application.Finance.IYearEndExportWriter, ComunitApp.Infrastructure.Finance.YearEndExportWriter>();
        services.AddScoped<ComunitApp.Application.Finance.IFinancialIndicatorReader, ComunitApp.Infrastructure.Finance.FinancialIndicatorReader>();
        services.AddScoped<ComunitApp.Application.Finance.IFinanceDashboardRepository, ComunitApp.Infrastructure.Finance.FinanceDashboardRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IExpenseRepository, ComunitApp.Infrastructure.Finance.ExpenseRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IExpenseCorrectionRepository, ComunitApp.Infrastructure.Finance.ExpenseCorrectionRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IStatementRepository, ComunitApp.Infrastructure.Finance.StatementRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IStatementGroupRepository, ComunitApp.Infrastructure.Finance.StatementGroupRepository>();
        services.AddScoped<ComunitApp.Application.Finance.ICollectionRepository, ComunitApp.Infrastructure.Finance.CollectionRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IOtherIncomeRepository, ComunitApp.Infrastructure.Finance.OtherIncomeRepository>();
        services.AddScoped<ComunitApp.Application.Finance.ISupplierCreditRepository, ComunitApp.Infrastructure.Finance.SupplierCreditRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IBankReturnRepository, ComunitApp.Infrastructure.Finance.BankReturnRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IReceiptRegisterRepository, ComunitApp.Infrastructure.Finance.ReceiptRegisterRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IOrdinaryChangeRepository, ComunitApp.Infrastructure.Finance.OrdinaryChangeRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IReceiptAccountRepository, ComunitApp.Infrastructure.Finance.ReceiptAccountRepository>();
        services.AddScoped<ComunitApp.Application.Collections.ICollectionScheduleRepository, ComunitApp.Infrastructure.Collections.CollectionScheduleRepository>();
        services.AddSingleton<ComunitApp.Application.Finance.IReceiptRegisterCsv, ComunitApp.Infrastructure.Finance.ReceiptRegisterCsv>();
        services.AddScoped<ComunitApp.Application.Finance.IExpensePaymentRepository, ComunitApp.Infrastructure.Finance.ExpensePaymentRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IStatementProfileRepository, ComunitApp.Infrastructure.Finance.StatementProfileRepository>();
        services.AddScoped<ComunitApp.Application.Finance.IExpenseReportReader, ComunitApp.Infrastructure.Finance.ExpenseReportReader>();
        services.AddSingleton<ComunitApp.Application.Finance.IExpenseCsvWriter, ComunitApp.Infrastructure.Finance.ExpenseCsvWriter>();
        services.AddSingleton<ComunitApp.Application.Finance.IOutstandingCsvWriter, ComunitApp.Infrastructure.Finance.OutstandingCsvWriter>();
        services.AddDbContext<CommunityDbContext>(options => options.UseNpgsql(connectionString));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
        {
            options.SignIn.RequireConfirmedEmail = true;
            options.User.RequireUniqueEmail = true;
        }).AddEntityFrameworkStores<CommunityDbContext>().AddDefaultTokenProviders();
        services.AddScoped<ICommunityUserRepository, CommunityUserRepository>();
        services.AddScoped<ComunitApp.Application.Governance.IBoardRepository, BoardRepository>();
        services.AddScoped<ICommunityAdministratorRepository, CommunityAdministratorRepository>();
        services.AddScoped<IAdministratorStore, AdministratorStore>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentAccount, CurrentAccount>();
        services.AddScoped<IAccountSessions, AccountSessions>();
        services.AddScoped<ITwoFactorAccounts, TwoFactorAccounts>();
        services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            IdentityConstants.TwoFactorUserIdScheme, options =>
            {
                options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            });
        services.AddScoped<ICommunityRepository, CommunityRepository>();
        services.AddScoped<ICommunitySetupRepository, CommunitySetupRepository>();
        services.AddScoped<ComunitApp.Application.Coefficients.ICoefficientReviewReader, CoefficientReviewReader>();
        services.AddScoped<ComunitApp.Application.Coefficients.IPropertyCoefficientRepository, PropertyCoefficientRepository>();
        services.AddScoped<ComunitApp.Application.Allocation.IAllocationRuleRepository, AllocationRuleRepository>();
        services.AddScoped<ComunitApp.Application.Budgets.IBudgetRepository, BudgetRepository>();
        services.AddScoped<ComunitApp.Application.Dues.IDuesSettingsRepository, DuesSettingsRepository>();
        services.AddScoped<ComunitApp.Application.Dues.IMonthlyDuesRepository, MonthlyDuesRepository>();
        services.AddScoped<ComunitApp.Application.Assessments.IReceiptRepository, ReceiptRepository>();
        services.AddScoped<ComunitApp.Application.Assessments.IAssessmentAgreementRepository, AssessmentAgreementRepository>();
        services.AddScoped<ComunitApp.Application.Coefficients.ICoefficientPolicyRepository, CoefficientPolicyRepository>();
        services.AddScoped<ComunitApp.Application.People.IPersonRepository, PersonRepository>();
        services.AddScoped<ComunitApp.Application.People.IPersonOwnershipReader, OwnershipRepository>();
        services.AddScoped<ComunitApp.Application.Ownerships.IOwnershipRepository, OwnershipRepository>();
        services.AddScoped<IPropertyRepository, PropertyRepository>();
        services.AddScoped<ComunitApp.Application.Contacts.IContactRepository, ContactRepository>();
        services.AddScoped<ComunitApp.Application.Expenses.IExpenseCategoryRepository, ExpenseCategoryRepository>();
        services.AddScoped<ComunitApp.Application.Expenses.ICategoryCatalog, CategoryCatalogRepository>();
        services.AddSingleton<ComunitApp.Application.Expenses.ICategoryFileReader, CategoryFileReader>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IInvitationAccounts, InvitationAccounts>();
        services.AddSingleton<IInvitationTokens, InvitationTokens>();
        return services;
    }
}
