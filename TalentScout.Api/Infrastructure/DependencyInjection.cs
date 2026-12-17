using System.Text.Json.Serialization;
using Ardalis.Result.AspNetCore;
using FluentValidation;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TalentScout.Api.Features.Administration.Handlers;
using TalentScout.Api.Features.Audit.Handlers;
using TalentScout.Api.Features.Campaigns.Handlers;
using TalentScout.Api.Features.Campaigns.Requests;
using TalentScout.Api.Features.Campaigns.Validators;
using TalentScout.Api.Features.Candidates.Handlers;
using TalentScout.Api.Features.Candidates.Requests;
using TalentScout.Api.Features.Candidates.Validators;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Features.Conversations.Handlers;
using TalentScout.Api.Features.Conversations.Requests;
using TalentScout.Api.Features.Conversations.Validators;
using TalentScout.Api.Features.Interviews.Handlers;
using TalentScout.Api.Features.Interviews.Requests;
using TalentScout.Api.Features.Interviews.Validators;
using TalentScout.Api.Features.LinkedIn;
using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Features.LinkedIn.Requests;
using TalentScout.Api.Features.LinkedIn.Validators;
using TalentScout.Api.Features.Pipeline;
using TalentScout.Api.Features.Pipeline.Handlers;
using TalentScout.Api.Features.Pipeline.Requests;
using TalentScout.Api.Features.Pipeline.Validators;
using TalentScout.Api.Features.Realtime;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Api.Integrations.Ai;
using TalentScout.Api.Integrations.LinkedIn;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.Scheduling;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Api.Integrations.Scheduling.Validators;
using TalentScout.Api.Shared.Requests;
using TalentScout.Api.Shared.Validation;
using TalentScout.Data;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers(options => options.AddResultConvention(ResultConventionConfiguration.Configure)).AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
        services.AddProblemDetails();
        services.AddSignalR(options => options.EnableDetailedErrors = false);
        services.AddTalentScoutAuthentication(configuration);
        services.AddSingleton<WorkspaceEvents>();
        services.AddScoped<ISaveChangesInterceptor, WorkspaceChangeInterceptor>();
        services.AddSingleton<IWorkspaceChangePublisher>(provider => provider.GetRequiredService<WorkspaceEvents>());
        services.AddScoped<UpdateCampaignHandler>();
        services.AddScoped<LinkedInSynchronizationService>();
        services.AddScoped<ILinkedInAccountHealth, LinkedInAccountHealth>();
        services.AddScoped<LinkedInAccountContext>();
        services.AddScoped<ILinkedInAccount>(provider => provider.GetRequiredService<LinkedInAccountContext>());
        services.AddScoped<CalendlySession>();
        services.AddScoped<ICalendlyAccessTokenProvider>(provider => provider.GetRequiredService<CalendlySession>());
        services.AddScoped<CampaignConnections>();
        services.AddScoped<ConnectionService>();
        services.AddScoped<ConnectionStore>();
        services.AddScoped<CalendlyConnectionFlow>();
        services.AddOptions<PublicApiOptions>().BindConfiguration("PublicApi")
            .Validate(
                x => string.IsNullOrWhiteSpace(x.BaseUrl) || (Uri.TryCreate(x.BaseUrl, UriKind.Absolute, out var uri) &&
                                                              uri.Scheme == "https" && uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.UserInfo)),
                "PublicApi:BaseUrl must be a public HTTPS origin.").ValidateOnStart();
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddOpenApi(options => options.AddDocumentTransformer<ApiDocumentTransformer>());
        services.AddLinkedInIntegration(configuration);
        services.AddAiIntegration(configuration);
        services.AddSchedulingIntegration(configuration);
        services.AddOptions<PipelineOptions>().BindConfiguration("Pipeline")
            .Validate(x => x.SynchronizationIntervalMinutes is >= 1 and <= 1440, "Synchronization interval must be between 1 and 1440 minutes.")
            .Validate(x => x.PollIntervalSeconds >= 1 && x.BatchSize is >= 1 and <= 100 && x.MinimumSendIntervalSeconds >= 1 && x.MaximumDailyMessagesPerCampaign >= 1, "Invalid pipeline limits.")
            .Validate(x => !x.WorkerEnabled || (configuration["UnipileLinkedIn:Provider"] == "Unipile" && !string.IsNullOrWhiteSpace(configuration["UnipileLinkedIn:ApiKey"]) && !string.IsNullOrWhiteSpace(configuration["Ai:ApiKey"])), "Configure real adapters before enabling the worker.")
            .ValidateOnStart();
        services.AddData(configuration);
        services.AddScoped<IInterviewScheduler, ConfiguredInterviewScheduler>();
        services.AddScoped<CandidateImporter>();
        services.AddScoped<CandidateEnroller>();
        services.AddScoped<ProfileScreener>();
        services.AddScoped<ReplyAnalyzer>();
        services.AddScoped<IntroductionMessageFactory>();
        services.AddScoped<InterviewInvitationFactory>();
        services.AddScoped<SendPipelineMessagesHandler>();
        services.AddSingleton<PipelineExecutionService>();
        services.AddScoped<MessageDispatcher>();
        services.AddHostedService<LinkedInWebhookStartupService>();
        services.AddHostedService<ProfileScreeningWorker>();
        services.AddHostedService<MessageSendingWorker>();
        services.AddHostedService<ReplyAnalysisWorker>();

        services.AddScoped<IValidator<CreateCampaignRequest>, CreateCampaignValidator>();
        services.AddScoped<CreateCampaignHandler>();
        services.AddScoped<ChangeCampaignStatusHandler>();
        services.AddScoped<GetCampaignsHandler>();
        services.AddScoped<GetCampaignHandler>();
        services.AddScoped<ImportCandidateHandler>();
        services.AddScoped<GetCandidatesHandler>();
        services.AddScoped<GetCandidateHandler>();
        services.AddScoped<SearchCandidatesHandler>();
        services.AddScoped<SearchCandidatePageHandler>();
        services.AddScoped<EnrollCandidateHandler>();
        services.AddScoped<GetCampaignCandidatesHandler>();
        services.AddScoped<GetCampaignCandidatePageHandler>();
        services.AddScoped<GetEnrollmentStatusHandler>();
        services.AddScoped<ScreenProfileHandler>();
        services.AddScoped<SendIntroductionHandler>();
        services.AddScoped<AnalyzeReplyHandler>();
        services.AddScoped<SendInterviewInvitationHandler>();
        services.AddScoped<ReviewCandidateHandler>();
        services.AddScoped<ReceiveReplyHandler>();
        services.AddScoped<GetMessagesHandler>();
        services.AddScoped<ReconcileDeliveryHandler>();
        services.AddScoped<RecordBookingHandler>();
        services.AddScoped<CalendlyWebhookReceiver>();
        services.AddScoped<GetInterviewsHandler>();
        services.AddScoped<GetAuditEventsHandler>();
        services.AddScoped<GetAdminUsersHandler>();
        services.AddScoped<GetAdminUserHandler>();
        services.AddScoped<GetAdminActionsHandler>();
        services.AddScoped<SetUserAccessHandler>();
        services.AddScoped<AdminSignInHandler>();
        services.AddScoped<DisconnectUserConnectionHandler>();
        services.AddScoped<IValidator<PaginationRequest>, PaginationValidator<PaginationRequest>>();
        services.AddScoped<IValidator<ImportCandidateRequest>, ImportCandidateValidator>();
        services.AddScoped<IValidator<SearchCandidatesRequest>, SearchCandidatesValidator>();
        services.AddScoped<IValidator<ChangeStatusRequest>, ChangeStatusValidator>();
        services.AddScoped<IValidator<EnrollCandidateRequest>, EnrollCandidateValidator>();
        services.AddScoped<IValidator<ReviewCandidateRequest>, ReviewCandidateValidator>();
        services.AddScoped<IValidator<GetCampaignCandidatesRequest>, GetCampaignCandidatesValidator>();
        services.AddScoped<IValidator<GetInterviewsRequest>, GetInterviewsValidator>();
        services.AddScoped<IValidator<RecordBookingRequest>, RecordBookingValidator>();
        services.AddScoped<IValidator<ReceiveReplyRequest>, ReceiveReplyValidator>();
        services.AddScoped<IValidator<ReconcileDeliveryRequest>, ReconcileDeliveryValidator>();
        services.AddScoped<IValidator<Message>, MessageContentValidator>();
        services.AddSingleton<IValidator<string>, InterviewUrlValidator>();
        services.AddScoped<SetApprovalSettingsHandler>();
        services.AddScoped<SetCampaignAiSettingsHandler>();
        services.AddScoped<IValidator<SetCampaignAiSettingsRequest>, SetCampaignAiSettingsValidator>();
        services.AddScoped<GetSearchBatchesHandler>();
        services.AddScoped<StartOutreachHandler>();
        services.AddScoped<ExcludeCandidatesHandler>();
        services.AddScoped<IValidator<StartOutreachRequest>, StartOutreachValidator>();
        services.AddScoped<IValidator<ExcludeCandidatesRequest>, ExcludeCandidatesValidator>();
        services.AddScoped<IValidator<SetApprovalSettingsRequest>, SetApprovalSettingsValidator>();
        services.AddScoped<ApproveInterviewInvitationsHandler>();
        services.AddScoped<RejectInterviewInvitationsHandler>();
        services.AddScoped<IValidator<ApproveInterviewInvitationsRequest>, ApproveInterviewInvitationsValidator>();
        services.AddScoped<IValidator<RejectInterviewInvitationsRequest>, RejectInterviewInvitationsValidator>();
        services.AddScoped<GetLinkedInConversationHandler>();
        services.AddScoped<BindLinkedInConversationHandler>();
        services.AddScoped<SendConnectionRequestHandler>();
        services.AddScoped<StartFirstContact>();
        services.AddScoped<SynchronizeLinkedInHandler>();
        services.AddScoped<RetryLinkedInOutreachHandler>();
        services.AddHostedService<LinkedInSynchronizationWorker>();
        services.AddScoped<GetLinkedInContactStatusHandler>();
        services.AddScoped<ImportLinkedInProfileHandler>();
        services.AddScoped<ReceiveUnipileWebhookHandler>();
        services.AddScoped<ProcessUnipileWebhookHandler>();
        services.AddScoped<GetUnipileWebhookEventsHandler>();
        services.AddScoped<GetLinkedInIntegrationStatusHandler>();
        services.AddScoped<GetLinkedInAccountsHandler>();
        services.AddScoped<GetLinkedInLocationsHandler>();
        services.AddScoped<RegisterLinkedInWebhooksHandler>();
        services.AddScoped<IValidator<RegisterLinkedInWebhooksRequest>, RegisterLinkedInWebhooksValidator>();
        services.AddScoped<IValidator<BindLinkedInConversationRequest>, BindLinkedInConversationValidator>();
        services.AddScoped<IValidator<SendConnectionRequest>, SendConnectionValidator>();
        services.AddScoped<IValidator<ImportLinkedInProfileRequest>, ImportLinkedInProfileValidator>();
        services.AddScoped<IValidator<UnipileWebhookRequest>, UnipileWebhookValidator>();
        services.AddHostedService<UnipileWebhookWorker>();
        services.AddHealthChecks();

        return services;
    }
}