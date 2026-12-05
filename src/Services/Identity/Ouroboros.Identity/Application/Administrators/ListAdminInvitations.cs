using Ouroboros.Identity.Application.Parameters;
using Ouroboros.Identity.Contracts.Administrators;
using Ouroboros.Identity.Contracts.Parameters;
using Ouroboros.Identity.Domain.Administrators;

namespace Ouroboros.Identity.Application.Administrators;

// Linha lida do banco com o estado já efetivo (pendência vencida como Expired), sem token nem hash.
internal sealed record AdminInvitationRow(Guid Id, string Email, InvitationState Status, Guid RequestedBy, string? RequestedByEmail,
    DateTimeOffset CreatedAt, DateTimeOffset ApprovalExpiresAt, DateTimeOffset? LinkExpiresAt, Guid? DecidedBy, string? DecidedByEmail, DateTimeOffset? DecidedAt);

internal interface IAdminInvitationListReader
{
    Task<IReadOnlyList<AdminInvitationRow>> ReadAsync(InvitationState? status, DateTimeOffset now, ParameterCursor.Cursor? after, int count,
        CancellationToken cancellationToken);
}

internal sealed class ListAdminInvitations(IAdminDirectory directory, InvitationApprovers approvers, IAdminInvitationListReader reader,
    TimeProvider clock) : IListAdminInvitations
{
    private const string ScopePrefix = "identity:admin-invitations:v1:created-at-desc:id-desc:";

    public async Task<CursorPage<AdminInvitationView>?> ExecuteAsync(ListAdminInvitationsRequest request, CancellationToken cancellationToken)
    {
        var admins = await directory.ActiveAdminsAsync(cancellationToken);
        var actor = admins.FirstOrDefault(admin => admin.Id == request.ActorId);
        if (actor is null) { return null; }

        // O filtro integra o escopo: um cursor só continua a mesma consulta.
        var scope = ScopePrefix + (request.Status?.ToString() ?? "all");
        var after = ParameterCursor.DecodePosition(request.Page, scope);
        if (after is not null && after.ChangedAt is null) { throw new InvalidPageException(); }

        // Mesma regra da decisão: aprovador designado, ativo, no domínio permitido e diferente do solicitante. A lista e o
        // domínio são lidos a cada chamada, como na decisão.
        var designated = (await approvers.ReadAsync([actor], Guid.Empty, cancellationToken)).Count > 0;
        var status = request.Status is { } filter ? Enum.Parse<InvitationState>(filter.ToString()) : (InvitationState?)null;
        var rows = await reader.ReadAsync(status, clock.GetUtcNow(), after, request.Page.Limit + 1, cancellationToken);
        var more = rows.Count > request.Page.Limit;
        var data = rows.Take(request.Page.Limit).Select(row => new AdminInvitationView(row.Id, row.Email, row.Status.ToString(),
            new(row.RequestedBy, row.RequestedByEmail), row.CreatedAt, row.ApprovalExpiresAt, row.LinkExpiresAt,
            row.DecidedBy is { } decider ? new(decider, row.DecidedByEmail) : null, row.DecidedAt,
            designated && row.Status == InvitationState.PendingApproval && row.RequestedBy != actor.Id)).ToArray();
        return new(data, more, more ? ParameterCursor.Encode(scope, data[^1].Id, data[^1].CreatedAt) : null);
    }
}
