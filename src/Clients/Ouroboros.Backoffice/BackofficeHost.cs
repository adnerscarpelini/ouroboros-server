using MudBlazor.Services;
using Ouroboros.Backoffice.Components;
using Ouroboros.Backoffice.Features.Identity;
using Ouroboros.Backoffice.Infrastructure;
using Ouroboros.Backoffice.Infrastructure.Session;
using Ouroboros.Backoffice.Shell;
using Ouroboros.Observability;

namespace Ouroboros.Backoffice;

// Composição do backoffice: infraestrutura de acesso ao gateway, sessão BFF, uma chamada Add<Serviço>Feature() por
// serviço do backend com telas, componentes MudBlazor e renderização Interactive Server.
internal static class BackofficeHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(BackofficeEntryPoint).Assembly.GetName().Name,
        });
        builder.AddOuroborosObservability("backoffice", typeof(BackofficeEntryPoint).Assembly);

        builder.Services.AddBackofficeInfrastructure(builder.Configuration);
        builder.Services.AddBackofficeSession(builder.Environment);
        builder.Services.AddScoped<MenuBadges>();
        builder.Services.AddIdentityFeature();
        builder.Services.AddMudServices();
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        return builder.Build();
    }

    public static WebApplication UsePipeline(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/error", createScopeForErrors: true);
        }

        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.MapBackofficeHealthChecks();
        app.MapBackofficeSession();
        app.MapStaticAssets();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        return app;
    }
}
