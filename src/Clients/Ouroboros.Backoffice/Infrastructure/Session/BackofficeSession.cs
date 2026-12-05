using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Sessão do usuário atual para telas e layout, no circuito interativo ou na pré-renderização. A chave vem do estado de
// autenticação (o cookie lido na abertura do circuito), e o token, do store. Quando a sessão acaba (refresh recusado,
// store limpo ou 401 numa chamada autenticada), leva ao login recarregando a página, que é quem apaga o cookie.
internal sealed class BackofficeSession(
    AuthenticationStateProvider authentication,
    SessionRenewal renewal,
    SessionTokenStore store,
    AdminSessionApi api,
    NavigationManager navigation)
{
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

    public async Task<GatewayResult<CurrentAdmin>?> GetCurrentAdminAsync(CancellationToken cancellationToken = default)
    {
        var access = await GetAccessAsync(cancellationToken);
        if (access.IsEnded)
        {
            EndSession();
            return null;
        }

        if (access.Problem is { } problem)
        {
            return GatewayResult<CurrentAdmin>.Failure(problem);
        }

        var result = await api.GetMeAsync(access.AccessToken!, cancellationToken);
        if (result.IsUnauthorized)
        {
            // O Identity não aceita mais o usuário (inativo, sem o papel Admin ou sessão revogada): a sessão acaba aqui.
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
