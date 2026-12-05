using Microsoft.EntityFrameworkCore;
using Ouroboros.Identity.Application.Administrators;
using Ouroboros.Identity.Application.Parameters;
using Ouroboros.Identity.Domain.Administrators;

namespace Ouroboros.Identity.Infrastructure.Persistence;

// Leitura sem rastreamento: o vencimento da pendência é calculado na consulta e nada é gravado. A projeção nunca toca o
// hash do token.
internal sealed class AdminInvitationListReader(IdentityDbContext context) : IAdminInvitationListReader
{
    public async Task<IReadOnlyList<AdminInvitationRow>> ReadAsync(InvitationState? status, DateTimeOffset now, ParameterCursor.Cursor? after,
        int count, CancellationToken cancellationToken)
    {
        var query = context.AdminInvitations.AsNoTracking();
        query = status switch
        {
            null => query,
            InvitationState.PendingApproval => query.Where(row => row.State == InvitationState.PendingApproval && row.ApprovalExpiresAt > now),
            InvitationState.Expired => query.Where(row => row.State == InvitationState.Expired
                || (row.State == InvitationState.PendingApproval && row.ApprovalExpiresAt <= now)),
            { } state => query.Where(row => row.State == state),
        };
        if (after is not null)
        {
            query = query.Where(row => row.CreatedAt < after.ChangedAt
                || (row.CreatedAt == after.ChangedAt && row.ExternalId.CompareTo(after.Position) < 0));
        }
        return await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.ExternalId).Take(count)
            .Select(row => new AdminInvitationRow(row.ExternalId, row.Email,
                row.State == InvitationState.PendingApproval && row.ApprovalExpiresAt <= now ? InvitationState.Expired : row.State,
                row.InvitedBy, context.Users.Where(user => user.ExternalId == row.InvitedBy).Select(user => user.Email).FirstOrDefault(),
                row.CreatedAt, row.ApprovalExpiresAt, row.TokenExpiresAt,
                row.DecidedBy, context.Users.Where(user => user.ExternalId == row.DecidedBy).Select(user => user.Email).FirstOrDefault(),
                row.DecidedAt))
            .ToArrayAsync(cancellationToken);
    }
}
