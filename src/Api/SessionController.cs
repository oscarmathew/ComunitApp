using ComunitApp.Application.Communities;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ComunitApp.Api;

[Route("api/session")]
public sealed class SessionController(SessionService sessions, CommunityService communities,
    PasswordRecoveryService recovery, TwoFactorService twoFactor, ICurrentAccount current, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("csrf")]
    public IResult Csrf() =>
        TypedResults.Ok(new CsrfToken(CsrfService.GetAndStoreTokens(HttpContext).RequestToken!));

    [Authorize]
    [HttpGet("capabilities")]
    public async Task<IResult> CapabilitiesAsync(CancellationToken cancellationToken)
    {
        var account = await current.GetAsync(cancellationToken);
        var status = (await twoFactor.StatusAsync(cancellationToken)).Value;
        return TypedResults.Ok(new
        {
            canCreateCommunity = account?.IsGlobalAdministrator == true,
            twoFactorSetupRequired = status is { Required: true, Enabled: false },
        });
    }

    [Authorize]
    [HttpGet("communities")]
    public async Task<IResult> CommunitiesAsync(CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false) =>
        RespondPage(await communities.ListAsync(cancellationToken, new PageQuery(page, pageSize, search, sortBy, descending, window)), window, page, pageSize);

    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public Task<IResult> LoginAsync(LoginRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => sessions.LoginAsync(input.Email, input.Password, cancellationToken),
            result => result.TwoFactorRequired ? (IResult)TypedResults.Ok(new { twoFactorRequired = true }) : TypedResults.NoContent());

    [HttpPost("two-factor")]
    [EnableRateLimiting("login")]
    public Task<IResult> CompleteTwoFactorAsync(TwoFactorLoginRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => sessions.CompleteTwoFactorAsync(input.Code, input.RecoveryCode, cancellationToken),
            _ => TypedResults.NoContent());

    [Authorize]
    [HttpGet("two-factor/status")]
    public async Task<IResult> TwoFactorStatusAsync(CancellationToken cancellationToken) =>
        Respond(await twoFactor.StatusAsync(cancellationToken));

    [Authorize]
    [HttpPost("two-factor/setup")]
    public Task<IResult> BeginTwoFactorSetupAsync(CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => twoFactor.BeginSetupAsync(cancellationToken));

    [Authorize]
    [HttpPost("two-factor/enable")]
    [EnableRateLimiting("login")]
    public Task<IResult> EnableTwoFactorAsync(TwoFactorCodeRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => twoFactor.EnableAsync(input.Code, cancellationToken));

    [Authorize]
    [HttpPost("two-factor/recovery-codes")]
    [EnableRateLimiting("login")]
    public Task<IResult> RegenerateRecoveryCodesAsync(TwoFactorCodeRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => twoFactor.RegenerateRecoveryCodesAsync(input.Code, cancellationToken));

    [Authorize]
    [HttpPost("two-factor/disable")]
    [EnableRateLimiting("login")]
    public Task<IResult> DisableTwoFactorAsync(TwoFactorDisableRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => twoFactor.DisableAsync(input.Password, cancellationToken), _ => TypedResults.NoContent());

    [Authorize]
    [HttpPost("logout")]
    public async Task<IResult> LogoutAsync(CancellationToken cancellationToken)
    {
        if (!await IsCsrfValidAsync())
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);
        await sessions.LogoutAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    [HttpPost("password-reset/request")]
    [EnableRateLimiting("login")]
    public Task<IResult> RequestPasswordResetAsync(PasswordResetRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => recovery.RequestAsync(input.Email, cancellationToken), _ => TypedResults.NoContent());

    [HttpPost("password-reset/confirm")]
    [EnableRateLimiting("login")]
    public Task<IResult> ConfirmPasswordResetAsync(PasswordResetConfirmation input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => recovery.ResetAsync(input.Email, input.Token, input.Password, cancellationToken),
            _ => TypedResults.NoContent());

    public sealed record LoginRequest(string Email, string Password);
    public sealed record PasswordResetRequest(string? Email);
    public sealed record PasswordResetConfirmation(string? Email, string? Token, string? Password);
    public sealed record CsrfToken(string Token);
    public sealed record TwoFactorLoginRequest(string? Code, string? RecoveryCode);
    public sealed record TwoFactorCodeRequest(string? Code);
    public sealed record TwoFactorDisableRequest(string? Password);
}
