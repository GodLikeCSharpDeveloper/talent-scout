using System.Text.Json.Serialization;

namespace TalentScout.Api.Shared;

public sealed class ApiException(int status, string message, DateTimeOffset? retryAt = null, Exception? innerException = null, string? diagnosticDetails = null) : Exception(message, innerException)
{
    public int Status { get; } = status;

    [JsonIgnore]
    public string? DiagnosticDetails { get; } = diagnosticDetails;

    public DateTimeOffset? RetryAt { get; } = retryAt;

    public static ApiException NotFound(string name)
    {
        return new ApiException(404, $"{name} was not found.");
    }

    public static ApiException Conflict(string message)
    {
        return new ApiException(409, message);
    }
}