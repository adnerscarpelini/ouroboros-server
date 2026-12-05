using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Ouroboros.Backoffice.Infrastructure;

internal static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddBackofficeInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<BackofficeOptions>, BackofficeOptionsValidator>();
        services.AddOptions<BackofficeOptions>().BindConfiguration(BackofficeOptions.SectionName).ValidateOnStart();

        // O HttpClient propaga o traceparent da requisição atual, ligando a interface aos logs do gateway e dos serviços.
        services.AddHttpClient(GatewayClient.Name, (provider, client) =>
        {
            var gateway = provider.GetRequiredService<IOptions<BackofficeOptions>>().Value.Gateway;
            client.BaseAddress = new Uri(gateway.BaseUrl!);
            client.Timeout = gateway.Timeout;
        });
        services.AddSingleton<GatewayHttp>();

        services.AddHealthChecks().AddCheck<GatewayReadinessHealthCheck>("gateway", tags: [BackofficeHealthEndpoints.ReadyTag]);

        // As chaves protegem os cookies do backoffice; em container, ficam num volume para sobreviver a reinícios.
        var dataProtection = services.AddDataProtection().SetApplicationName("Ouroboros.Backoffice");
        var keysPath = configuration[$"{BackofficeOptions.SectionName}:DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        return services;
    }
}
