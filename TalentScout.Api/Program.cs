using TalentScout.Api.Features.Administration;
using TalentScout.Api.Features.Realtime;
using TalentScout.Api.Infrastructure;
using TalentScout.Data;

namespace TalentScout.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args.FirstOrDefault() == HashPasswordCommand.Name)
        {
            Environment.ExitCode = HashPasswordCommand.Run(Console.In, Console.Out, Console.Error, !Console.IsInputRedirected);
            return;
        }

        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddApplication(builder.Configuration);

        var app = builder.Build();
        await app.Services.MigrateDataAsync();

        app.UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => true });
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHealthChecks("/health").AllowAnonymous();
        app.MapOpenApi();
        app.MapControllers();
        app.MapHub<WorkspaceHub>("/hubs/workspace");
        await app.RunAsync();
    }
}