namespace TalentScout.Api.Infrastructure.Security;

public enum Access
{
    Authenticated,
    Anonymous,
    ProviderCallback,
    UnipileWebhook,
    RealtimeHub
}

public static class RouteAccess
{
    private static readonly (string Method, string Path, Access Access)[] Routes =
    [
        ("GET", "/api/auth/callback/linkedin", Access.Anonymous),
        ("POST", "/api/auth/linkedin/start", Access.Anonymous),
        ("POST", "/api/auth/session/exchange", Access.Anonymous),
        ("GET", "/api/connections/callback/calendly", Access.ProviderCallback),
        ("GET", "/api/connections/complete", Access.ProviderCallback),
        ("POST", "/api/connections/callback/unipile", Access.ProviderCallback),
        ("POST", "/api/webhooks/calendly", Access.ProviderCallback),
        ("POST", "/api/webhooks/unipile", Access.UnipileWebhook)
    ];

    public static Access Classify(HttpRequest request)
    {
        if (request.Path.StartsWithSegments("/health"))
            return Access.Anonymous;
        if (request.Path.StartsWithSegments("/hubs/workspace"))
            return Access.RealtimeHub;

        return Routes.FirstOrDefault(route => Is(request, route.Method, route.Path)).Access;
    }

    public static bool Is(HttpRequest request, string method, string path)
    {
        return HttpMethods.Equals(request.Method, method) && NormalizedPath(request).Equals(path, StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizedPath(HttpRequest request)
    {
        return (request.Path.Value ?? "").TrimEnd('/');
    }
}
