using ComunitApp.Application.Identity;

namespace ComunitApp.Api;

public static class AdministratorSetup
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var input = new AdministratorInput(
            configuration["Setup:Email"] ?? throw new InvalidOperationException("Set Setup__Email to an existing confirmed account."),
            configuration["Setup:Scope"],
            Guid.TryParse(configuration["Setup:CommunityId"], out var id) ? id : null,
            configuration["Setup:CreateFirstAccount"] == "true",
            configuration["Setup:EmailOwnershipVerified"] == "true",
            configuration["Setup:Password"]);
        await scope.ServiceProvider.GetRequiredService<AdministratorService>().RunAsync(input, CancellationToken.None);
    }
}
