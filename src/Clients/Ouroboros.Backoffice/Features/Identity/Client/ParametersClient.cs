using System.Net.Http.Json;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Client;

// Parâmetros de Identity pelo AdminGateway (docs/identity/parameters.md): listagem e histórico por cursor e alteração
// de valor com a revisão lida e a senha atual. O access token vem da sessão (BackofficeSession.CallAsync). O segmento
// settings é o da rota v1 compatível, não outro serviço. Os modelos de resposta espelham o contrato HTTP público.
internal sealed class ParametersClient(GatewayHttp gateway)
{
    // Máximo aceito pelo contrato de paginação: menos idas ao gateway para achar um parâmetro pela chave.
    public const int PageLimit = 100;
    private const string ParametersPath = "api/v1/admin/settings/parameters";

    public Task<GatewayResult<CursorPage<SystemParameter>>> ListAsync(string accessToken, string? after, CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Get, PagePath(ParametersPath, after), accessToken),
            static async (response, token) =>
                await response.Content.ReadFromJsonAsync<PageBody<ParameterBody>>(token) is { Data: { } data } page
                    ? new CursorPage<SystemParameter>([.. data.Select(ToParameter)], page.HasMore, page.NextCursor)
                    : null,
            cancellationToken);

    public Task<GatewayResult<CursorPage<ParameterRevision>>> GetHistoryAsync(
        string accessToken,
        string key,
        string? after,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Get, PagePath($"{KeyPath(key)}/history", after), accessToken),
            static async (response, token) =>
                await response.Content.ReadFromJsonAsync<PageBody<RevisionBody>>(token) is { Data: { } data } page
                    ? new CursorPage<ParameterRevision>([.. data.Select(ToRevision)], page.HasMore, page.NextCursor)
                    : null,
            cancellationToken);

    // Só o valor muda: a descrição segue a vigente (campo omitido). A revisão é a lida pela tela; se outro administrador
    // alterou antes, o serviço responde 409 e nada é gravado.
    public Task<GatewayResult<bool>> ChangeValueAsync(
        string accessToken,
        string key,
        int revision,
        string value,
        string currentPassword,
        CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(
                HttpMethod.Put,
                KeyPath(key),
                accessToken,
                JsonContent.Create(new ChangeBody(revision, currentPassword, value))),
            static (_, _) => Task.FromResult(true),
            cancellationToken);

    // Procura um parâmetro pela chave percorrendo a listagem, que é o único contrato de leitura do parâmetro atual.
    public async Task<GatewayResult<SystemParameter>> FindAsync(string accessToken, string key, CancellationToken cancellationToken)
    {
        string? after = null;
        do
        {
            var page = await ListAsync(accessToken, after, cancellationToken);
            if (page.Value is not { } current)
            {
                return GatewayResult<SystemParameter>.Failure(page.Problem!);
            }

            if (current.Items.FirstOrDefault(parameter => parameter.Key == key) is { } found)
            {
                return GatewayResult<SystemParameter>.Success(found);
            }

            after = current.HasMore ? current.NextCursor : null;
        }
        while (after is not null);

        return GatewayResult<SystemParameter>.Failure(new GatewayProblem(StatusCodes.Status404NotFound, "Parâmetro não encontrado.", null, false));
    }

    // A chave vai como segmento de URL codificado, como pede o contrato do histórico e da edição.
    private static string KeyPath(string key) => $"{ParametersPath}/{Uri.EscapeDataString(key)}";

    private static string PagePath(string path, string? after) =>
        after is null ? $"{path}?limit={PageLimit}" : $"{path}?limit={PageLimit}&after={Uri.EscapeDataString(after)}";

    // O valor de um parâmetro sensível é descartado aqui, na leitura da resposta.
    private static SystemParameter ToParameter(ParameterBody body) => new(
        body.Id,
        body.Key,
        body.IsSensitive ? null : body.Value,
        body.Description,
        body.DataType,
        body.ValidationPattern,
        body.IsSensitive,
        body.Revision,
        body.UpdatedBy,
        body.UpdatedAt);

    private static ParameterRevision ToRevision(RevisionBody body) => new(
        body.Id,
        body.Revision,
        body.IsSensitive ? null : body.PreviousValue,
        body.IsSensitive ? null : body.NewValue,
        body.PreviousDescription,
        body.NewDescription,
        body.IsSensitive,
        body.ChangedBy,
        body.ChangedAt);

    private sealed record PageBody<T>(IReadOnlyList<T>? Data, bool HasMore, string? NextCursor);

    private sealed record ParameterBody(
        Guid Id,
        string Key,
        string? Value,
        string Description,
        string DataType,
        string? ValidationPattern,
        bool IsSensitive,
        int Revision,
        Guid? UpdatedBy,
        DateTimeOffset UpdatedAt);

    private sealed record RevisionBody(
        Guid Id,
        int Revision,
        string? PreviousValue,
        string? NewValue,
        string? PreviousDescription,
        string NewDescription,
        bool IsSensitive,
        Guid? ChangedBy,
        DateTimeOffset ChangedAt);

    private sealed record ChangeBody(int Revision, string CurrentPassword, string Value);
}
