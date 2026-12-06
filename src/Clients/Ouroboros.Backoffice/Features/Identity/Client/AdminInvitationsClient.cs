using System.Net.Http.Json;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Client;

// Convites de administrador de Identity pelo AdminGateway (docs/identity/admin-invitations.md): listagem por cursor com
// filtro de estado, criação e decisão, as duas com a senha atual. O access token vem da sessão (BackofficeSession.CallAsync).
// Criação e decisão não são repetidas: uma segunda tentativa cega poderia registrar outra ação.
internal sealed class AdminInvitationsClient(GatewayHttp gateway)
{
    // Máximo aceito pelo contrato de paginação: menos idas ao gateway ao procurar um convite ou contar pendências.
    public const int PageLimit = 100;
    private const string InvitationsPath = "api/v1/admin/identity/admin-invitations";

    public Task<GatewayResult<CursorPage<AdminInvitation>>> ListAsync(
        string accessToken,
        AdminInvitationStatus? status,
        string? after,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Get, PagePath(status, after), accessToken),
            static async (response, token) =>
                await response.Content.ReadFromJsonAsync<PageBody>(token) is { Data: { } data } page
                    ? new CursorPage<AdminInvitation>([.. data.Select(ToInvitation)], page.HasMore, page.NextCursor)
                    : null,
            cancellationToken);

    // 202 com o ExternalId do convite. Com um único administrador ativo, o convite já nasce aprovado; com dois ou mais,
    // fica pendente de outro aprovador designado.
    public async Task<GatewayResult<Guid>> InviteAsync(string accessToken, string email, string currentPassword, CancellationToken cancellationToken)
    {
        var result = await gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Post, InvitationsPath, accessToken, JsonContent.Create(new InviteBody(email, currentPassword))),
            static (response, token) => response.Content.ReadFromJsonAsync<CreatedBody>(token),
            cancellationToken);
        return result.Value is { Id: var id } && id != Guid.Empty
            ? GatewayResult<Guid>.Success(id)
            : GatewayResult<Guid>.Failure(result.Problem ?? GatewayProblem.Unavailable());
    }

    // Aprovação ou recusa. Senha incorreta (401 invalid-credentials), prazo vencido (400) e decisão já registrada (409)
    // voltam como problema do serviço, sem reescrever a mensagem.
    public Task<GatewayResult<bool>> DecideAsync(
        string accessToken,
        Guid invitationId,
        bool approve,
        string currentPassword,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(
                HttpMethod.Post,
                $"{InvitationsPath}/{invitationId}/{(approve ? "approval" : "rejection")}",
                accessToken,
                JsonContent.Create(new DecisionBody(currentPassword))),
            static (_, _) => Task.FromResult(true),
            cancellationToken);

    // Procura um convite pelo ExternalId percorrendo a listagem sem filtro, que é o único contrato de leitura do convite.
    public async Task<GatewayResult<AdminInvitation>> FindAsync(string accessToken, Guid invitationId, CancellationToken cancellationToken)
    {
        string? after = null;
        do
        {
            var page = await ListAsync(accessToken, null, after, cancellationToken);
            if (page.Value is not { } current)
            {
                return GatewayResult<AdminInvitation>.Failure(page.Problem!);
            }

            if (current.Items.FirstOrDefault(invitation => invitation.Id == invitationId) is { } found)
            {
                return GatewayResult<AdminInvitation>.Success(found);
            }

            after = NextAfter(current, after);
        }
        while (after is not null);

        return GatewayResult<AdminInvitation>.Failure(new GatewayProblem(StatusCodes.Status404NotFound, "Convite não encontrado.", null, false));
    }

    // Pendências que o administrador atual pode decidir: pendentes dentro do prazo com canDecide, como o serviço decide.
    public async Task<GatewayResult<int>> CountDecidableAsync(string accessToken, CancellationToken cancellationToken)
    {
        var count = 0;
        string? after = null;
        do
        {
            var page = await ListAsync(accessToken, AdminInvitationStatus.PendingApproval, after, cancellationToken);
            if (page.Value is not { } current)
            {
                return GatewayResult<int>.Failure(page.Problem!);
            }

            count += current.Items.Count(invitation => invitation.CanDecide);
            after = NextAfter(current, after);
        }
        while (after is not null);

        return GatewayResult<int>.Success(count);
    }

    // Cursor da próxima página; um cursor que não avança encerra a leitura em vez de repetir a mesma página.
    private static string? NextAfter(CursorPage<AdminInvitation> page, string? after) =>
        page.HasMore && page.NextCursor != after ? page.NextCursor : null;

    private static string PagePath(AdminInvitationStatus? status, string? after)
    {
        var path = $"{InvitationsPath}?limit={PageLimit}";
        if (status is { } filter)
        {
            path += $"&status={filter}";
        }

        return after is null ? path : $"{path}&after={Uri.EscapeDataString(after)}";
    }

    private static AdminInvitation ToInvitation(InvitationBody body) => new(
        body.Id,
        body.Email,
        Enum.Parse<AdminInvitationStatus>(body.Status, ignoreCase: false),
        new InvitationPerson(body.RequestedBy.Id, body.RequestedBy.Email),
        body.CreatedAt,
        body.ApprovalExpiresAt,
        body.LinkExpiresAt,
        body.DecidedBy is { } decidedBy ? new InvitationPerson(decidedBy.Id, decidedBy.Email) : null,
        body.DecidedAt,
        body.CanDecide);

    private sealed record PageBody(IReadOnlyList<InvitationBody>? Data, bool HasMore, string? NextCursor);

    private sealed record InvitationBody(
        Guid Id,
        string Email,
        string Status,
        PersonBody RequestedBy,
        DateTimeOffset CreatedAt,
        DateTimeOffset ApprovalExpiresAt,
        DateTimeOffset? LinkExpiresAt,
        PersonBody? DecidedBy,
        DateTimeOffset? DecidedAt,
        bool CanDecide);

    private sealed record PersonBody(Guid Id, string? Email);

    private sealed record CreatedBody(Guid Id);

    private sealed record InviteBody(string Email, string CurrentPassword);

    private sealed record DecisionBody(string CurrentPassword);
}
