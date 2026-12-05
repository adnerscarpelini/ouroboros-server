using System.Net.Http.Json;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Rotas de sessão do canal administrativo de Identity, sempre pelo AdminGateway (docs/identity/login.md,
// refresh-session.md, logout.md e me.md). Os modelos são próprios do backoffice: espelham o contrato HTTP público,
// sem referenciar os assemblies do serviço.
internal sealed class AdminSessionApi(GatewayHttp gateway)
{
    private const string SessionsPath = "api/v1/admin/identity/sessions";
    private const string RefreshPath = "api/v1/admin/identity/sessions/refresh";
    private const string LogoutPath = "api/v1/admin/identity/sessions/logout";
    private const string MePath = "api/v1/admin/identity/me";

    public Task<GatewayResult<SessionTokens>> LoginAsync(string email, string password, CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, SessionsPath) { Content = JsonContent.Create(new LoginBody(email, password)) },
            ReadTokensAsync,
            cancellationToken);

    public Task<GatewayResult<SessionTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, RefreshPath) { Content = JsonContent.Create(new RefreshBody(refreshToken)) },
            ReadTokensAsync,
            cancellationToken);

    public Task<GatewayResult<bool>> LogoutAsync(string refreshToken, CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, LogoutPath) { Content = JsonContent.Create(new RefreshBody(refreshToken)) },
            static (_, _) => Task.FromResult(true),
            cancellationToken);

    public Task<GatewayResult<CurrentAdmin>> GetMeAsync(string accessToken, CancellationToken cancellationToken) =>
        gateway.SendAsync(
            () => GatewayHttp.Authorized(HttpMethod.Get, MePath, accessToken),
            static async (response, token) =>
            {
                var me = await response.Content.ReadFromJsonAsync<MeBody>(token);
                return me is { Email: not null, Role: not null } ? new CurrentAdmin(me.Email, me.Role) : null;
            },
            cancellationToken);

    private static async Task<SessionTokens?> ReadTokensAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadFromJsonAsync<TokensBody>(cancellationToken);
        return body is { AccessToken: { Length: > 0 } access, RefreshToken: { Length: > 0 } refresh }
            ? new SessionTokens(access, body.AccessTokenExpiresAt, refresh, body.RefreshTokenExpiresAt)
            : null;
    }

    private sealed record LoginBody(string Email, string Password);

    private sealed record RefreshBody(string RefreshToken);

    private sealed record TokensBody(
        string? AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string? RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt);

    private sealed record MeBody(string? Email, string? Role);
}

// Usuário da sessão, como devolvido por GET /api/v1/admin/identity/me. O contrato não tem nome de exibição: a
// identificação do administrador é o e-mail.
internal sealed record CurrentAdmin(string Email, string Role);
