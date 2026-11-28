using TalentScout.Api.Infrastructure.Security;

namespace TalentScout.Api.Features.Authentication;
public static class LinkedInOnboarding
{
    public const string RequiredCode = "linkedin_connection_required";

    public static bool IsAllowedBeforeConnection(HttpRequest request)
    {
        return RouteAccess.NormalizedPath(request).StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase) ||
               RouteAccess.Is(request, "GET", "/api/connections") ||
               RouteAccess.Is(request, "POST", "/api/connections/linkedin/connect") ||
               RouteAccess.Is(request, "POST", "/api/realtime/ticket");
    }
}