using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// O circuito interativo guarda o usuário lido do cookie na abertura. A revalidação periódica confere se a sessão ainda
// existe no store (logout em outra aba, refresh recusado, reinício do processo); se não existir, o usuário passa a
// anônimo e o roteador leva ao login.
internal sealed class SessionRevalidation(ILoggerFactory loggerFactory, SessionTokenStore store)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken) =>
        Task.FromResult(BackofficeSessionDefaults.SessionKeyOf(authenticationState.User) is { } key && store.Contains(key));
}

// A cada requisição HTTP com o cookie, a sessão precisa existir no store, e o access token é renovado se estiver perto
// de expirar. Sessão encerrada apaga o cookie, e a autorização leva ao login.
internal static class SessionCookieValidation
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var renewal = context.HttpContext.RequestServices.GetRequiredService<SessionRenewal>();
        var access = BackofficeSessionDefaults.SessionKeyOf(context.Principal) is { } sessionKey
            ? await renewal.GetAccessAsync(sessionKey, context.HttpContext.RequestAborted)
            : SessionAccess.Ended;

        if (access.IsEnded)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
