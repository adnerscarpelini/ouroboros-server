using Microsoft.EntityFrameworkCore;
using Ouroboros.Identity.Application.ApiClients;
using Ouroboros.Identity.Application.Pagination;
using Ouroboros.Identity.Contracts.ApiClients;

namespace Ouroboros.Identity.Infrastructure.Persistence;

// Leitura sem rastreamento: a projeção lista os campos do resumo e nunca seleciona o hash do secret.
internal sealed class ApiClientListReader(IdentityDbContext context) : IApiClientListReader
{
    public async Task<IReadOnlyList<ApiClientModel>> ReadAsync(bool? active, PageCursor.Cursor? after, int count,
        CancellationToken cancellationToken)
    {
        var query = context.ApiClients.AsNoTracking();
        if (active is { } filter)
        {
            query = query.Where(client => client.IsActive == filter);
        }
        if (after is not null)
        {
            query = query.Where(client => client.CreatedAt < after.ChangedAt
                || (client.CreatedAt == after.ChangedAt && client.ExternalId.CompareTo(after.Position) < 0));
        }
        return await query.OrderByDescending(client => client.CreatedAt).ThenByDescending(client => client.ExternalId).Take(count)
            .Select(client => new ApiClientModel(client.ExternalId, client.Name, client.Description, client.IsActive,
                client.CreatedBy, client.CreatedAt, client.DeactivatedBy, client.DeactivatedAt))
            .ToArrayAsync(cancellationToken);
    }
}
