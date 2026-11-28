using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using TalentScout.Api.Features.Connections;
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
    IOptions<AuthenticationOptions> options,
    IOptions<ConnectionOptions> connections,
    IOptions<LinkedInOptions> unipile,
    LinkedInOpenIdClient linkedIn,
    ILogger<LinkedInSignInService> logger)
{
    private const string ReturnPath = "/signin-complete";
    private static readonly TimeSpan AttemptLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ExchangeWindow = TimeSpan.FromMinutes(1);

    private string RedirectUri => connections.Value.PublicBaseUrl.TrimEnd('/') + "/api/auth/callback/linkedin";
    private bool Configured => options.Value.IsConfigured && !string.IsNullOrWhiteSpace(connections.Value.PublicBaseUrl) && unipile.Value.IsConfigured;

    public async Task<SignInStart> StartAsync(SignInRequest request, CancellationToken ct)
    {
        if (!Configured)
            throw new ApiException(503, "Configure the LinkedIn sign-in application and Unipile on the server.");

        ExtensionReturnUrl.Validate(request.ReturnUrl, ReturnPath);

        if (!PkceChallengePattern().IsMatch(request.ProofChallenge))
            throw new ApiException(400, "Invalid sign-in proof.");

        var state = Secrets.NewToken();
        var nonce = Secrets.NewToken();
        identities.AddSignInAttempt(
            new SignInAttempt
            {
                StateHash = Secrets.Hash(state), NonceHash = Secrets.Hash(nonce), ReturnUrl = request.ReturnUrl,
                ProofChallenge = request.ProofChallenge, ExpiresAt = DateTimeOffset.UtcNow.Add(AttemptLifetime)
            });
        await identities.DeleteExpiredSignInAttemptsAsync(DateTimeOffset.UtcNow.AddDays(-1), ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new SignInStart(AuthorizationUrl(state, nonce), state);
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

        if (error is not null || string.IsNullOrWhiteSpace(code))
            return ResultUrl(attempt, state, null);

        try
        {
            var identity = await linkedIn.AuthenticateAsync(code, RedirectUri, attempt.NonceHash, ct);
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            var user = await accounts.SignInAsync(identity, ct);
            var completion = Secrets.NewToken();
            attempt.UserId = user.Id;
            attempt.CompletionCodeHash = Secrets.Hash(completion);
            attempt.CompletedAt = DateTimeOffset.UtcNow;
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return ResultUrl(attempt, state, completion);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("LinkedIn sign-in failed: {ExceptionType}", exception.GetType().Name);

            return ResultUrl(attempt, state, null);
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
        await transaction.CommitAsync(ct);

        var account = await accounts.GetAsync(session.UserId, ct);

        return new SignInSession(
            token,
            session.ExpiresAt,
            new SignedInUser(account.Id, account.Name, account.Email),
            account.LinkedInConnected,
            account.LinkedInConnectionRequired);
    }

    private string AuthorizationUrl(string state, string nonce)
    {
        return QueryHelpers.AddQueryString(
            "https://www.linkedin.com/oauth/v2/authorization",
            new Dictionary<string, string?>
            {
                ["response_type"] = "code", ["client_id"] = options.Value.LinkedInClientId, ["redirect_uri"] = RedirectUri,
                ["scope"] = "openid profile email", ["state"] = state, ["nonce"] = nonce
            });
    }

    private static string ResultUrl(SignInAttempt attempt, string state, string? code)
    {
        return QueryHelpers.AddQueryString(
            attempt.ReturnUrl,
            new Dictionary<string, string?> { ["state"] = state, ["code"] = code, ["status"] = code is null ? "error" : "signed-in" });
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex PkceChallengePattern();
}