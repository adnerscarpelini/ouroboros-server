using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Shell;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Contribuições de Identity para a visão geral (#152), calculadas só com os campos das listagens de convites e de
// integradores e o instante atual. Não decide regra: quem pode decidir é o canDecide do serviço, e a listagem de
// pendentes já traz só os que estão dentro do prazo.
internal static class IdentityOverview
{
    // Cartões de Clientes e Sessões (#153) vêm antes, nas posições 10 e 20, como no mockup.
    public const int InvitationsOrder = 30;
    public const int ApiClientsOrder = 40;

    // Convites que expiram em menos que isto aparecem em destaque no cartão.
    public static readonly TimeSpan ExpiringSoon = TimeSpan.FromHours(6);

    // Janela das desativações recentes de integradores.
    public static readonly TimeSpan RecentDeactivation = TimeSpan.FromDays(7);

    public static PendingInvitationsSummary SummarizeInvitations(IReadOnlyList<AdminInvitation> pending, DateTimeOffset now)
    {
        var current = pending.Where(invitation => invitation.Status == AdminInvitationStatus.PendingApproval && invitation.ApprovalExpiresAt > now).ToArray();
        return new(
            current.Length,
            current.Count(invitation => invitation.CanDecide),
            current.Count(invitation => invitation.ApprovalExpiresAt - now < ExpiringSoon));
    }

    public static ApiClientsSummary SummarizeApiClients(IReadOnlyList<ApiClient> active, IReadOnlyList<ApiClient> deactivated, DateTimeOffset now) =>
        new(
            active.Count(client => client.IsActive),
            deactivated.Count(client => !client.IsActive && client.DeactivatedAt is { } at && at > now - RecentDeactivation));

    // "Exige sua ação": os convites que o administrador atual pode decidir, abertos na tela de convites.
    public static IReadOnlyList<PendingAction> DecidableInvitations(IReadOnlyList<AdminInvitation> pending, DateTimeOffset now) =>
    [
        .. pending
            .Where(invitation => invitation.CanDecide && invitation.ApprovalExpiresAt > now)
            .OrderBy(invitation => invitation.ApprovalExpiresAt)
            .Select(invitation => new PendingAction(
                $"Aprovar convite de {invitation.Email}",
                $"Solicitado por {InvitationDisplay.Person(invitation.RequestedBy)} · você é aprovador designado",
                invitation.ApprovalExpiresAt,
                $"{PendingInvitationsBadge.Route}?id={invitation.Id}",
                "Revisar")),
    ];
}

internal sealed record PendingInvitationsSummary(int Total, int AwaitingYou, int ExpiringSoon);

internal sealed record ApiClientsSummary(int Active, int RecentlyDeactivated);

internal sealed class PendingInvitationsOverviewCard : IOverviewCard
{
    public string Title => "Convites pendentes";

    public int Order => IdentityOverview.InvitationsOrder;

    public Type Component => typeof(PendingInvitationsCard);
}

internal sealed class ApiClientsOverviewCard : IOverviewCard
{
    public string Title => "Integradores ativos";

    public int Order => IdentityOverview.ApiClientsOrder;

    public Type Component => typeof(ActiveApiClientsCard);
}
