using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Sessão do usuário atual para telas e layout, no circuito interativo ou na pré-renderização. A chave vem do estado de
// autenticação (o cookie lido na abertura do circuito), e o token, do store; as telas chamam o gateway por CallAsync.
// Quando a sessão acaba (refresh recusado, store limpo ou 401 numa chamada autenticada), leva ao login recarregando a
// página, que é quem apaga o cookie.
internal sealed class BackofficeSession(
    AuthenticationStateProvider authentication,
    SessionRenewal renewal,
    SessionTokenStore store,
    AdminSessionApi api,
    NavigationManager navigation)
{
    private const string InvalidCredentialsType =
        "https://github.com/adnerscarpelini/ouroboros-server/blob/main/docs/errors/identity.md#invalid-credentials";

    // Garante a sessão ao navegar: renova o access token perto de expirar e leva ao login se a sessão acabou.
    public async Task<GatewayProblem?> EnsureActiveAsync(CancellationToken cancellationToken = default)
    {
        var access = await GetAccessAsync(cancellationToken);
        if (access.IsEnded)
        {
            EndSession();
        }

        return access.Problem;
    }

    // /me com o access token da sessão. 401 significa que o Identity não aceita mais o usuário (inativo, sem o papel
    // Admin ou sessão revogada): a sessão acaba e o resultado é nulo.
    public Task<GatewayResult<CurrentAdmin>?> GetCurrentAdminAsync(CancellationToken cancellationToken = default) =>
        CallAsync(api.GetMeAsync, cancellationToken);

    // Chamada autenticada de uma tela: entrega o access token do store (renovado se estiver perto de expirar) e devolve
    // o resultado. Devolve nulo quando a sessão acabou, já a caminho do login: refresh recusado, store limpo ou 401 do
    // serviço. A exceção é o 401 de reautenticação (senha atual recusada numa ação protegida, type invalid-credentials
    // de docs/errors/identity.md): é recusa da ação, mostrada na tela, e a sessão continua.
    public async Task<GatewayResult<T>?> CallAsync<T>(
        Func<string, CancellationToken, Task<GatewayResult<T>>> call,
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessAsync(cancellationToken);
        if (access.IsEnded)
        {
            EndSession();
            return null;
        }

        if (access.Problem is { } problem)
        {
            return GatewayResult<T>.Failure(problem);
        }

        var result = await call(access.AccessToken!, cancellationToken);
        if (result.Problem is { Status: StatusCodes.Status401Unauthorized, Type: not InvalidCredentialsType })
        {
            await EndSessionAsync();
            return null;
        }

        return result;
    }

    private async Task<SessionAccess> GetAccessAsync(CancellationToken cancellationToken)
    {
        var state = await authentication.GetAuthenticationStateAsync();
        return BackofficeSessionDefaults.SessionKeyOf(state.User) is { } sessionKey
            ? await renewal.GetAccessAsync(sessionKey, cancellationToken)
            : SessionAccess.Ended;
    }

    private async Task EndSessionAsync()
    {
        var state = await authentication.GetAuthenticationStateAsync();
        if (BackofficeSessionDefaults.SessionKeyOf(state.User) is { } sessionKey)
        {
            store.Remove(sessionKey);
        }

        EndSession();
    }

    private void EndSession() =>
        navigation.NavigateTo(BackofficeSessionDefaults.LoginPath, forceLoad: true);
}
