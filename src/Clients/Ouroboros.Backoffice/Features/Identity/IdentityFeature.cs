using Ouroboros.Backoffice.Features.Identity.Client;

namespace Ouroboros.Backoffice.Features.Identity;

// Ponto de composição das telas de Identity, que falam com as rotas administrativas de Identity pelo AdminGateway. Cada
// funcionalidade registra aqui o próprio cliente HTTP (Client/<Funcionalidade>Client); a pasta não usa tipos de outro
// Features/<Serviço>.
internal static class IdentityFeature
{
    public static IServiceCollection AddIdentityFeature(this IServiceCollection services)
    {
        services.AddSingleton<ParametersClient>();
        return services;
    }
}
