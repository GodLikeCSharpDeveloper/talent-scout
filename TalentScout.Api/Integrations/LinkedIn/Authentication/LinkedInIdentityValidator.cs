using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Infrastructure.Security;

namespace TalentScout.Api.Integrations.LinkedIn.Authentication;
public sealed class LinkedInIdentityValidator(IHttpClientFactory clients, IOptions<AuthenticationOptions> options)
{
    private readonly ConfigurationManager<OpenIdConnectConfiguration> metadata = new(
        "https://www.linkedin.com/oauth/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever(clients.CreateClient(nameof(LinkedInOpenIdClient))) { RequireHttps = true });

    public async Task<ClaimsPrincipal> ValidateAsync(string token, string expectedNonceHash, CancellationToken ct)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false, MaximumTokenSizeInBytes = 32768 };
        ClaimsPrincipal principal;
        try
        {
            var configuration = await metadata.GetConfigurationAsync(ct);

            if (configuration.Issuer != "https://www.linkedin.com")
                throw new SecurityTokenInvalidIssuerException();

            principal = handler.ValidateToken(
                token,
                new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = "https://www.linkedin.com", ValidateAudience = true, ValidAudience = options.Value.LinkedInClientId,
                    ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true, ValidateIssuerSigningKey = true,
                    IssuerSigningKeys = configuration.SigningKeys, ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ClockSkew = TimeSpan.FromSeconds(30)
                },
                out _);
        }
        catch (SecurityTokenException)
        {
            metadata.RequestRefresh();

            throw new ApiException(401, "Invalid LinkedIn identity token. Start sign-in again.");
        }

        var nonce = principal.FindFirstValue("nonce");
        var subject = principal.FindFirstValue("sub");

        if (string.IsNullOrEmpty(nonce) || Secrets.Hash(nonce) != expectedNonceHash || string.IsNullOrWhiteSpace(subject) || subject.Length > 255)
            throw new ApiException(401, "LinkedIn identity does not match this sign-in attempt.");

        return principal;
    }
}
