using System.Security.Claims;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Nomes e rotas da sessão do backoffice, usados pelo cookie, pelas telas de Shell e pelo endpoint de logout.
internal static class BackofficeSessionDefaults
{
    public const string CookieName = "ouroboros-backoffice";
    public const string SessionKeyClaim = "ouroboros:backoffice-session";
    public const string LoginPath = "/login";
    public const string LogoutPath = "/logout";
    public const string ReturnUrlParameter = "returnUrl";

    public static string? SessionKeyOf(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true ? user.FindFirst(SessionKeyClaim)?.Value : null;

    // Só caminhos locais: evita redirecionamento aberto pelo parâmetro returnUrl do login.
    public static string LocalPathOrHome(string? returnUrl) =>
        returnUrl is { Length: > 0 } path
        && path[0] == '/'
        && (path.Length == 1 || (path[1] != '/' && path[1] != '\\'))
        && !path.Any(char.IsControl)
        && !path.StartsWith(LoginPath, StringComparison.OrdinalIgnoreCase)
            ? path
            : "/";
}
