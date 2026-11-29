using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Pipeline;

public sealed class LinkedInSynchronizationWorker(
    IServiceScopeFactory scopes,
    IOptions<PipelineOptions> options,
    IOptions<UnipileLinkedInOptions> linkedIn,
    ILogger<LinkedInSynchronizationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!options.Value.WorkerEnabled || !linkedIn.Value.IsConfigured)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.SynchronizationIntervalMinutes));
        do
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    using var scope = scopes.CreateScope();
                    var ids = await scope.ServiceProvider.GetRequiredService<ILinkedInConversationRepository>()
                        .GetSynchronizationIdsAsync(null, options.Value.BatchSize, ct);

                    if (ids.Count == 0)
                        break;

                    foreach (var id in ids)
                    {
                        using var itemScope = scopes.CreateScope();
                        try
                        {
                            await itemScope.ServiceProvider.GetRequiredService<SynchronizeLinkedInHandler>().HandleAsync(id, ct);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception exception)
                        {
                            var reason = FailureLogging.Describe(exception);
                            logger.LogFailure(exception, "LinkedIn synchronization", id, ct);
                            var next = DateTimeOffset.UtcNow.AddMinutes(options.Value.SynchronizationIntervalMinutes);
                            if (exception is ApiException { RetryAt: not null } provider && provider.RetryAt > next)
                                next = provider.RetryAt.Value;
                            using var recovery = scopes.CreateScope();
                            await recovery.ServiceProvider.GetRequiredService<ILinkedInConversationRepository>()
                                .DeferSynchronizationAsync(id, next, reason, ct);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogFailure(exception, "LinkedIn synchronization batch", ct: ct);
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}