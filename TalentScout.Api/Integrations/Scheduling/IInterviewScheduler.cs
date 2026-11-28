using FluentValidation;
using Microsoft.AspNetCore.WebUtilities;
using TalentScout.Api.Features.Connections;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Integrations.Scheduling;

public sealed class SchedulingOptions
{
    public string WebhookSigningKey { get; set; } = "";
    public string WebhookUrl { get; set; } = "";
}

public interface IInterviewScheduler
{
    Task<string> GetBookingUrlAsync(Campaign campaign, Enrollment enrollment, CancellationToken ct);
}

public sealed class ConfiguredInterviewScheduler(CalendlySession session, IValidator<string> validator, IUnitOfWork unitOfWork) : IInterviewScheduler
{
    public async Task<string> GetBookingUrlAsync(Campaign campaign, Enrollment enrollment, CancellationToken ct)
    {
        session.ConnectionId = campaign.CalendlyConnectionId;
        var connection = await session.GetConnectionAsync(ct);
        campaign.CalendlyConnectionId ??= connection.Id;
        var url = string.IsNullOrWhiteSpace(campaign.InterviewUrl) ? connection.SchedulingUrl ?? "" : campaign.InterviewUrl;

        if (!(await validator.ValidateAsync(url, ct)).IsValid)
            throw new ApiException(503, "An interview booking URL is not configured.");

        var uri = new Uri(url.Trim());

        if (uri.Host != "calendly.com" && !uri.Host.EndsWith(".calendly.com", StringComparison.OrdinalIgnoreCase))
            return uri.AbsoluteUri;

        if (enrollment.InterviewBookingToken is null)
        {
            enrollment.InterviewBookingToken = Guid.NewGuid();
            await unitOfWork.SaveChangesAsync(ct);
        }

        var query = QueryHelpers.ParseQuery(uri.Query);
        query["utm_content"] = enrollment.InterviewBookingToken.Value.ToString("N");
        if (!query.ContainsKey("utm_source"))
            query["utm_source"] = "talentscout";

        return new UriBuilder(uri) { Query = QueryString.Create(query).ToString().TrimStart('?') }.Uri.AbsoluteUri;
    }
}