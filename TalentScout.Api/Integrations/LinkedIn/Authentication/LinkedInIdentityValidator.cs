using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ardalis.Result;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using TalentScout.Api.Features.Authentication;

namespace TalentScout.Api.Integrations.LinkedIn.Authentication;

public sealed class LinkedInIdentityValidator(IHttpClientFactory clients, IOptions<LinkedInAuthOptions> options)
{
    private static readonly string[] TrustedIssuers = ["https://www.linkedin.com", "https://www.linkedin.com/oauth"];

    private readonly ConfigurationManager<OpenIdConnectConfiguration> metadata = new(
        "https://www.linkedin.com/oauth/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever(clients.CreateClient(nameof(LinkedInOpenIdClient))) { RequireHttps = true });

    public async Task<Result<ClaimsPrincipal>> ValidateAsync(string token, CancellationToken ct)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false, MaximumTokenSizeInBytes = 32768 };
        var configuration = await metadata.GetConfigurationAsync(ct);

        if (!TrustedIssuers.Contains(configuration.Issuer, StringComparer.Ordinal))
            return Result<ClaimsPrincipal>.Error("LinkedIn discovery returned an unexpected issuer.");

        ClaimsPrincipal principal;
        try
        {
            principal = handler.ValidateToken(
                token,
                new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuers = TrustedIssuers, ValidateAudience = true, ValidAudience = options.Value.ClientId,
                    ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true, ValidateIssuerSigningKey = true,
                    IssuerSigningKeys = configuration.SigningKeys, ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ClockSkew = TimeSpan.FromSeconds(30)
                },
                out _);
        }
        catch (SecurityTokenException exception)
        {
            if (exception is SecurityTokenInvalidSignatureException or SecurityTokenSignatureKeyNotFoundException)
                metadata.RequestRefresh();
            var reason = exception switch
            {
                SecurityTokenExpiredException => "LinkedIn identity token expired. Start sign-in again.",
                SecurityTokenNotYetValidException => "LinkedIn identity token is not valid yet. Check the server clock.",
                SecurityTokenInvalidAudienceException => "LinkedIn identity token audience does not match LINKEDIN_AUTH_CLIENT_ID.",
                SecurityTokenInvalidIssuerException => "LinkedIn identity token has an unexpected issuer.",
                SecurityTokenSignatureKeyNotFoundException => "LinkedIn identity token signing key was not found. Start sign-in again.",
                SecurityTokenInvalidSignatureException => "LinkedIn identity token signature validation failed.",
                _ => $"LinkedIn identity token validation failed ({exception.GetType().Name})."
            };

            return Result<ClaimsPrincipal>.Error(reason);
        }

        var subject = principal.FindFirstValue("sub");

        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 255)
            return Result<ClaimsPrincipal>.Error("LinkedIn identity token has a missing or invalid subject.");

        return Result<ClaimsPrincipal>.Success(principal);
    }
}