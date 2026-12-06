using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Client;

// Integradores de Identity pelo AdminGateway (docs/identity/api-clients.md): listagem por cursor, cadastro e
// desativação, os dois com a senha atual. O access token vem da sessão (BackofficeSession.CallAsync). Cadastro e
// desativação não são repetidos: uma segunda tentativa cega do cadastro geraria outro integrador.
internal sealed class ApiClientsClient(GatewayHttp gateway)
{
    // Máximo aceito pelo contrato de paginação: o filtro da tela age sobre a página carregada, então ela vem cheia.
    public const int PageLimit = 100;
    private const string ApiClientsPath = "api/v1/admin/identity/api-clients";

    // active=true traz só os ativos, active=false só os desativados e nulo, todos.
    public Task<GatewayResult<CursorPage<ApiClient>>> ListAsync(
        string accessToken,
        bool? active,
        string? after,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Get, PagePath(active, after), accessToken),
            static async (response, token) =>
                await response.Content.ReadFromJsonAsync<PageBody>(token) is { Data: { } data } page
                    ? new CursorPage<ApiClient>([.. data.Select(ToApiClient)], page.HasMore, page.NextCursor)
                    : null,
            cancellationToken);

    // Todos os integradores do filtro, seguindo o cursor: a listagem não informa total.
    public Task<GatewayResult<IReadOnlyList<ApiClient>>> ListAllAsync(string accessToken, bool active, CancellationToken cancellationToken) =>
        CursorPage<ApiClient>.ReadAllAsync(after => ListAsync(accessToken, active, after, cancellationToken));

    // 201 com client_id e client_secret, a única resposta que traz o secret. Ele segue direto para a tela: este cliente
    // não o guarda nem o registra. Descrição em branco vai nula, e o serviço a grava como texto vazio.
    public async Task<GatewayResult<IssuedCredentials>> RegisterAsync(
        string accessToken,
        string name,
        string? description,
        string currentPassword,
        CancellationToken cancellationToken)
    {
        var body = new RegisterBody(name, string.IsNullOrWhiteSpace(description) ? null : description, currentPassword);
        var result = await gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Post, ApiClientsPath, accessToken, JsonContent.Create(body)),
            static (response, token) => response.Content.ReadFromJsonAsync<RegisteredBody>(token),
            cancellationToken);
        return result.Value is { ClientId: var clientId, ClientSecret: { Length: > 0 } secret } && clientId != Guid.Empty
            ? GatewayResult<IssuedCredentials>.Success(new IssuedCredentials(clientId, secret))
            : GatewayResult<IssuedCredentials>.Failure(result.Problem ?? GatewayProblem.Unavailable());
    }

    // 204 idempotente: desativar um integrador já desativado também é sucesso, sem sobrescrever a autoria original.
    // Senha incorreta (401 invalid-credentials) e integrador inexistente (404) voltam como problema do serviço.
    public Task<GatewayResult<bool>> DeactivateAsync(
        string accessToken,
        Guid clientId,
        string currentPassword,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(
                HttpMethod.Post,
                $"{ApiClientsPath}/{clientId}/deactivation",
                accessToken,
                JsonContent.Create(new DeactivationBody(currentPassword))),
            static (_, _) => Task.FromResult(true),
            cancellationToken);

    private static string PagePath(bool? active, string? after)
    {
        var path = $"{ApiClientsPath}?limit={PageLimit}";
        if (active is { } filter)
        {
            path += filter ? "&active=true" : "&active=false";
        }

        return after is null ? path : $"{path}&after={Uri.EscapeDataString(after)}";
    }

    private static ApiClient ToApiClient(ApiClientBody body) => new(
        body.ClientId,
        body.Name,
        body.Description ?? string.Empty,
        body.IsActive,
        body.CreatedBy,
        body.CreatedAt,
        body.DeactivatedBy,
        body.DeactivatedAt);

    private sealed record PageBody(IReadOnlyList<ApiClientBody>? Data, bool HasMore, string? NextCursor);

    private sealed record ApiClientBody(
        [property: JsonPropertyName("client_id")] Guid ClientId,
        string Name,
        string? Description,
        bool IsActive,
        Guid CreatedBy,
        DateTimeOffset CreatedAt,
        Guid? DeactivatedBy,
        DateTimeOffset? DeactivatedAt);

    private sealed record RegisteredBody(
        [property: JsonPropertyName("client_id")] Guid ClientId,
        [property: JsonPropertyName("client_secret")] string? ClientSecret)
    {
        public override string ToString() => $"{nameof(RegisteredBody)} {{ ClientId = {ClientId} }}";
    }

    private sealed record RegisterBody(string Name, string? Description, string CurrentPassword)
    {
        public override string ToString() => $"{nameof(RegisterBody)} {{ Name = {Name} }}";
    }

    private sealed record DeactivationBody(string CurrentPassword)
    {
        public override string ToString() => nameof(DeactivationBody);
    }
}
