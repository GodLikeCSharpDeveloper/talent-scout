using System.Text.RegularExpressions;

namespace TalentScout.Api.Infrastructure.Security;

public static class ExtensionReturnUrl
{
    public static void Validate(string? value, string path)
    {
        if (value is null || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort ||
            !Regex.IsMatch(uri.Host, "^[a-p]{32}\\.chromiumapp\\.org$") ||
            uri.AbsolutePath != path || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ApiException(400, "Invalid extension return URL.");
    }
}