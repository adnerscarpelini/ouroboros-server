using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Features.Identity.Components;
using Ouroboros.Backoffice.Shell;

namespace Ouroboros.Backoffice.Features.Identity;

// Ponto de composição das telas de Identity, que falam com as rotas administrativas de Identity pelo AdminGateway. Cada
// funcionalidade registra aqui o próprio cliente HTTP (Client/<Funcionalidade>Client); a pasta não usa tipos de outro
// Features/<Serviço>. Contadores do menu entram como IMenuBadgeSource e pendências da visão geral como
// IPendingActionSource, com escopo da sessão que os lê; os cartões da visão geral, como IOverviewCard.
internal static class IdentityFeature
{
    public static IServiceCollection AddIdentityFeature(this IServiceCollection services)
    {
        services.AddSingleton<ParametersClient>();
        services.AddSingleton<AdminInvitationsClient>();
        services.AddSingleton<ApiClientsClient>();
        services.AddScoped<IMenuBadgeSource, PendingInvitationsBadge>();
        services.AddSingleton<IOverviewCard, PendingInvitationsOverviewCard>();
        services.AddSingleton<IOverviewCard, ApiClientsOverviewCard>();
        services.AddScoped<IPendingActionSource, DecidableInvitationsActions>();
        return services;
    }
}
