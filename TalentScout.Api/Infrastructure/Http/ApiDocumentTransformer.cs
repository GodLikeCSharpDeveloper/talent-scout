using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace TalentScout.Api.Infrastructure.Http;

public sealed class ApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        document.Info.Title = "TalentScout API";
        document.Info.Version = "v1";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["ApiKey"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            Name = "X-Api-Key",
            In = ParameterLocation.Header
        };
        document.Components.SecuritySchemes["UnipileWebhook"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, Name = "X-Unipile-Secret", In = ParameterLocation.Header
        };
        document.Components.SecuritySchemes["CalendlyWebhook"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, Name = "Calendly-Webhook-Signature", In = ParameterLocation.Header,
            Description = "Calendly HMAC signature over the timestamp and original request body."
        };
        if (document.Paths.TryGetValue("/api/webhooks/calendly", out var calendlyPath) && calendlyPath.Operations is not null)
        {
            foreach (var operation in calendlyPath.Operations.Values)
                operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("CalendlyWebhook", document)] = [] }];
        }

        foreach (var callback in new[] { "/api/connections/callback/calendly", "/api/connections/callback/unipile", "/api/connections/complete" })
        {
            if (document.Paths.TryGetValue(callback, out var callbackPath) && callbackPath.Operations is not null)
            {
                foreach (var operation in callbackPath.Operations.Values)
                {
                    operation.Security = [];
                    operation.Description = "Provider callback authenticates its expiring one-use login ticket; no X-Api-Key is sent by the provider. Completion returns static text only.";
                }
            }
        }

        if (document.Paths.TryGetValue("/api/webhooks/unipile", out var webhookPath) && webhookPath.Operations is not null)
        {
            foreach (var operation in webhookPath.Operations.Values)
                operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("UnipileWebhook", document)] = [] }];
        }

        document.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("ApiKey", document)] = []
            }
        ];

        return Task.CompletedTask;
    }
}