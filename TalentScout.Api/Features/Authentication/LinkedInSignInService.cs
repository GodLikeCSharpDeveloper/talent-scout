using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Api.Integrations.LinkedIn.Authentication;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Authentication;

public sealed partial class LinkedInSignInService(
    IIdentityRepository identities,
    IUnitOfWork unitOfWork,
    SessionService sessions,
    AccountService accounts,
    IOptions<LinkedInAuthOptions> options,
    IOptions<PublicApiOptions> connections,
    IOptions<UnipileLinkedInOptions> unipile,
    LinkedInOpenIdClient linkedIn,
    ILogger<LinkedInSignInService> logger)
{
    private const string ReturnPath = "/signin-complete";
    private static readonly TimeSpan AttemptLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ExchangeWindow = TimeSpan.FromMinutes(1);

    private string RedirectUri => connections.Value.BaseUrl.TrimEnd('/') + "/api/auth/callback/linkedin";
    private bool Configured => options.Value.IsConfigured && !string.IsNullOrWhiteSpace(connections.Value.BaseUrl) && unipile.Value.IsConfigured;

    public async Task<SignInStart> StartAsync(SignInRequest request, CancellationToken ct)
    {
        if (!Configured)
            throw new ApiException(503, "Configure the LinkedIn sign-in application and Unipile on the server.");

        ExtensionReturnUrl.Validate(request.ReturnUrl, ReturnPath);

        if (!PkceChallengePattern().IsMatch(request.ProofChallenge))
            throw new ApiException(400, "Invalid sign-in proof.");

        var state = Secrets.NewToken();
        identities.AddSignInAttempt(
            new SignInAttempt
            {
                StateHash = Secrets.Hash(state), ReturnUrl = request.ReturnUrl,
                ProofChallenge = request.ProofChallenge, ExpiresAt = DateTimeOffset.UtcNow.Add(AttemptLifetime)
            });
        await identities.DeleteExpiredSignInAttemptsAsync(DateTimeOffset.UtcNow, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new SignInStart(AuthorizationUrl(state), state);
    }

    public async Task<string> CompleteAsync(string state, string? code, string? error, CancellationToken ct)
    {
        if (state.Length is < 32 or > 128)
            throw new ApiException(401, "Invalid or expired sign-in attempt.");

        var stateHash = Secrets.Hash(state);
        var attempt = await identities.FindSignInAttemptAsync(stateHash, ct);

        if (attempt is null)
            throw new ApiException(401, "Invalid or expired sign-in attempt.");

        ExtensionReturnUrl.Validate(attempt.ReturnUrl, ReturnPath);
        var claimed = await identities.ClaimCallbackAsync(stateHash, ct);

        if (!claimed)
            throw new ApiException(409, "Sign-in link already used.");

        var completed = false;
        try
        {
            if (error is not null || string.IsNullOrWhiteSpace(code))
                return ResultUrl(attempt, state, null, "Sign-in was not completed. You can try again.");

            var identity = await linkedIn.AuthenticateAsync(code, RedirectUri, ct);
            if (!identity.IsSuccess)
            {
                var reason = string.Join(" ", identity.Errors);
                logger.LogRejection("LinkedIn sign-in", reason);

                return ResultUrl(attempt, state, null, reason);
            }

            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            var user = await accounts.SignInAsync(identity.Value, ct);
            if (user.DisabledAt is not null)
                return ResultUrl(attempt, state, null, "This TalentScout account is disabled. Contact your administrator.");

            var completion = Secrets.NewToken();
            attempt.UserId = user.Id;
            attempt.CompletionCodeHash = Secrets.Hash(completion);
            attempt.CompletedAt = DateTimeOffset.UtcNow;
            attempt.ExpiresAt = DateTimeOffset.UtcNow.Add(ExchangeWindow);
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            completed = true;

            return ResultUrl(attempt, state, completion);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogFailure(exception, "LinkedIn sign-in", ct: ct);

            return ResultUrl(attempt, state, null, "Sign-in failed. Check the server logs for details.");
        }
        finally
        {
            if (!completed)
                await RemoveAttemptAsync(stateHash);
        }
    }

    private async Task RemoveAttemptAsync(string stateHash)
    {
        try
        {
            unitOfWork.Clear();
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await identities.DeleteSignInAttemptAsync(stateHash, cleanup.Token);
        }
        catch (Exception exception)
        {
            logger.LogFailure(exception, "Clean up sign-in attempt");
        }
    }

    public async Task<SignInSession> ExchangeAsync(ExchangeSignInRequest request, CancellationToken ct)
    {
        if (request.Code.Length is < 32 or > 128 || request.Verifier.Length is < 43 or > 128)
            throw new ApiException(401, "Invalid sign-in code.");

        var codeHash = Secrets.Hash(request.Code);
        var challenge = Secrets.PkceChallenge(request.Verifier);
        var earliestCompletion = DateTimeOffset.UtcNow - ExchangeWindow;

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var attempt = await identities.FindExchangeAsync(codeHash, challenge, earliestCompletion, ct) ?? throw new ApiException(401, "Invalid or expired sign-in code.");
        var claimed = await identities.ClaimExchangeAsync(attempt.StateHash, ct);

        if (!claimed)
            throw new ApiException(401, "Sign-in code already used.");

        var (token, session) = await sessions.CreateAsync(attempt.UserId!.Value, ct);
        var account = await accounts.GetAsync(session.UserId, ct);
        await identities.DeleteSignInAttemptAsync(attempt.StateHash, ct);
        await transaction.CommitAsync(ct);

        return new SignInSession(
            token,
            session.ExpiresAt,
            new SignedInUser(account.Id, account.Name, account.Email),
            account.LinkedInConnected,
            account.LinkedInConnectionRequired);
    }

    private string AuthorizationUrl(string state)
    {
        return QueryHelpers.AddQueryString(
            "https://www.linkedin.com/oauth/v2/authorization",
            new Dictionary<string, string?>
            {
                ["response_type"] = "code", ["client_id"] = options.Value.ClientId, ["redirect_uri"] = RedirectUri,
                ["scope"] = "openid profile email", ["state"] = state
            });
    }

    private static string ResultUrl(SignInAttempt attempt, string state, string? code, string? message = null)
    {
        return QueryHelpers.AddQueryString(
            attempt.ReturnUrl,
            new Dictionary<string, string?> { ["state"] = state, ["code"] = code, ["status"] = code is null ? "error" : "signed-in", ["message"] = message });
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex PkceChallengePattern();
}