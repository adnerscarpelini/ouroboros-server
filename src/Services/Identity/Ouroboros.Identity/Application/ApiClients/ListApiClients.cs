using Ouroboros.Identity.Application.Pagination;
using Ouroboros.Identity.Application.Sessions;
using Ouroboros.Identity.Contracts.ApiClients;
using Ouroboros.Identity.Contracts.Pagination;
using Ouroboros.Identity.Domain.Users;

namespace Ouroboros.Identity.Application.ApiClients;

internal interface IApiClientListReader
{
    Task<IReadOnlyList<ApiClientModel>> ReadAsync(bool? active, PageCursor.Cursor? after, int count, CancellationToken cancellationToken);
}

internal sealed class ListApiClients(ISessionStore sessions, IApiClientListReader reader) : IListApiClients
{
    private const string ScopePrefix = "identity:api-clients:v1:created-at-desc:id-desc:";

    public async Task<CursorPage<ApiClientModel>?> ExecuteAsync(ListApiClientsRequest request, CancellationToken cancellationToken)
    {
        var actor = await sessions.FindUserAsync(request.ActorId, cancellationToken);
        if (actor is null || !actor.IsActive || actor.Role != UserRole.Admin) { return null; }

        // O filtro integra o escopo: um cursor só continua a mesma consulta.
        var scope = ScopePrefix + request.Active switch { true => "active", false => "inactive", null => "all" };
        var after = PageCursor.DecodePosition(request.Page, scope);
        if (after is not null && after.ChangedAt is null) { throw new InvalidPageException(); }

        var rows = await reader.ReadAsync(request.Active, after, request.Page.Limit + 1, cancellationToken);
        var more = rows.Count > request.Page.Limit;
        var data = rows.Take(request.Page.Limit).ToArray();
        return new(data, more, more ? PageCursor.Encode(scope, data[^1].ClientId, data[^1].CreatedAt) : null);
    }
}
