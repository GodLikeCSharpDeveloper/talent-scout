using System.ClientModel;
using System.Diagnostics;
using System.Text.Json;
using FluentValidation;
using TalentScout.Data.Exceptions;

namespace TalentScout.Api.Shared;

public static class FailureLogging
{
    public static void LogFailure(this ILogger logger, Exception exception, string operation, object? resourceId = null, CancellationToken ct = default, string? traceId = null)
    {
        if (exception is OperationCanceledException && ct.IsCancellationRequested)
            return;

        var cause = exception;
        while (cause is ApiException { InnerException: { } inner })
            cause = inner;
        var expected = exception is ApiException or ValidationException or PersistenceConflictException or UnauthorizedAccessException or BadHttpRequestException;
        if (exception is ApiException && cause != exception)
            expected = cause is ApiException or ValidationException or PersistenceConflictException or HttpRequestException or OperationCanceledException or JsonException or ClientResultException;
        var status = exception switch
        {
            ApiException api => api.Status,
            ValidationException => 400,
            PersistenceConflictException => 409,
            UnauthorizedAccessException => 401,
            BadHttpRequestException bad => bad.StatusCode,
            _ => 500
        };
        var level = !expected || status == 500 ? LogLevel.Error : status >= 500 ? LogLevel.Warning : LogLevel.Information;
        using var scope = logger.BeginScope(
            new Dictionary<string, object?>
            {
                ["Operation"] = operation,
                ["ResourceId"] = resourceId,
                ["TraceId"] = traceId ?? Activity.Current?.TraceId.ToString()
            });
        logger.Log(
            level,
            new EventId(expected ? 1001 : 1002, expected ? "OperationRejected" : "OperationFailed"),
            level == LogLevel.Error || (status >= 500 && exception.InnerException is not null) ? exception : null,
            "{Operation} failed for {ResourceId}: {Reason} (status {StatusCode}, exception {ExceptionType}, trace {TraceId}). Provider details: {ProviderDetails}",
            operation,
            resourceId,
            Describe(exception),
            status,
            exception.GetType().Name,
            traceId ?? Activity.Current?.TraceId.ToString(),
            Diagnostics(exception));
    }

    public static void LogRejection(this ILogger logger, string operation, string reason, object? resourceId = null)
    {
        logger.LogInformation(
            new EventId(1001, "OperationRejected"),
            "{Operation} rejected for {ResourceId}: {Reason} (trace {TraceId})",
            operation,
            resourceId,
            reason,
            Activity.Current?.TraceId.ToString());
    }

    private static string? Diagnostics(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is ApiException { DiagnosticDetails: { } details })
                return details;
        }

        return null;
    }

    public static string Describe(Exception exception)
    {
        return exception switch
        {
            ApiException api => api.Message,
            ValidationException => "Request validation failed.",
            PersistenceConflictException => "Concurrent change or duplicate record.",
            UnauthorizedAccessException => "Sign in to TalentScout.",
            BadHttpRequestException bad => $"Invalid HTTP request (status {bad.StatusCode}).",
            _ => exception.GetType().Name
        };
    }
}