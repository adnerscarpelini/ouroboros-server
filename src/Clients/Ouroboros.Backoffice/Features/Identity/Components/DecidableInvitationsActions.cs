using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure.Session;
using Ouroboros.Backoffice.Shell;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Itens de Identity no bloco "Exige sua ação" da visão geral: convites que o administrador atual pode decidir, pela
// listagem de pendentes seguindo o cursor. Indisponibilidade aparece só como problema desta fonte.
internal sealed class DecidableInvitationsActions(BackofficeSession session, AdminInvitationsClient client, TimeProvider time) : IPendingActionSource
{
    public async Task<PendingActions?> ReadAsync(CancellationToken cancellationToken)
    {
        var result = await session.CallAsync(
            (token, cancellation) => client.ListAllAsync(token, AdminInvitationStatus.PendingApproval, cancellation),
            cancellationToken);
        if (result is null)
        {
            return null;
        }

        return result.Value is { } pending
            ? PendingActions.Of(IdentityOverview.DecidableInvitations(pending, time.GetUtcNow()))
            : PendingActions.Failed(result.Problem!);
    }
}
