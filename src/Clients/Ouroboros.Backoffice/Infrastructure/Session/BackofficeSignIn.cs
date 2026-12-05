using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Login e logout em SSR estático: só uma resposta HTTP pode emitir ou apagar o cookie, e o circuito interativo não tem
// uma. O cookie carrega apenas a chave da sessão; os tokens ficam no SessionTokenStore.
internal sealed class BackofficeSignIn(SessionTokenStore store, AdminSessionApi api, TimeProvider time, ILogger<BackofficeSignIn> logger)
{
    public async Task<GatewayProblem?> SignInAsync(HttpContext context, string email, string password)
    {
        var result = await api.LoginAsync(email, password, context.RequestAborted);
        if (result.Value is not { } tokens)
        {
            return result.Problem;
        }

        var sessionKey = store.Create(tokens);
        var identity = new ClaimsIdentity(
            [new Claim(BackofficeSessionDefaults.SessionKeyClaim, sessionKey)],
            CookieAuthenticationDefaults.AuthenticationScheme);

        // Cookie de sessão do navegador (não persistente), limitado à validade do refresh token.
        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = false,
                IssuedUtc = time.GetUtcNow(),
                ExpiresUtc = tokens.RefreshTokenExpiresAt,
            });
        return null;
    }

    // Encerra a sessão no Identity (revoga o refresh token) e localmente: store e cookie. A falha do logout remoto não
    // mantém a sessão local; o access token já emitido vale até expirar, conforme o contrato de Identity.
    public async Task SignOutAsync(HttpContext context)
    {
        if (BackofficeSessionDefaults.SessionKeyOf(context.User) is { } sessionKey && store.Remove(sessionKey) is { } tokens)
        {
            var result = await api.LogoutAsync(tokens.RefreshToken, CancellationToken.None);
            if (result.Problem is { } problem)
            {
                logger.LogWarning("Logout no Identity não confirmado ({Status}, traceId {TraceId}); sessão local encerrada.", problem.Status, problem.TraceId);
            }
        }

        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
