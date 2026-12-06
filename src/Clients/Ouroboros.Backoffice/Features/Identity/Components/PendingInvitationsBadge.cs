using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Infrastructure.Session;
using Ouroboros.Backoffice.Shell;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Contador do item Convites no menu: pendências que o administrador atual pode decidir (canDecide da listagem). Sem
// contagem (gateway indisponível ou sessão encerrada), o menu fica sem contador; a tela mostra o problema.
internal sealed class PendingInvitationsBadge(BackofficeSession session, AdminInvitationsClient client) : IMenuBadgeSource
{
    public const string Route = "identity/admin-invitations";

    public string Href => Route;

    public async Task<int?> CountAsync(CancellationToken cancellationToken)
    {
        var result = await session.CallAsync(client.CountDecidableAsync, cancellationToken);
        return result?.Value is { } count && result.Problem is null ? count : null;
    }
}
