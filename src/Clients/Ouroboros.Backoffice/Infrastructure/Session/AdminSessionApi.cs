using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Rotas de sessão do canal administrativo de Identity, sempre pelo AdminGateway (docs/identity/login.md,
// refresh-session.md, logout.md e me.md). Os modelos são próprios do backoffice: espelham o contrato HTTP público,
// sem referenciar os assemblies do serviço.
internal sealed class AdminSessionApi(IHttpClientFactory clientFactory)
{
    private const string SessionsPath = "api/v1/admin/identity/sessions";
    private const string RefreshPath = "api/v1/admin/identity/sessions/refresh";
    private const string LogoutPath = "api/v1/admin/identity/sessions/logout";
    private const string MePath = "api/v1/admin/identity/me";

    public Task<GatewayResult<SessionTokens>> LoginAsync(string email, string password, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, SessionsPath) { Content = JsonContent.Create(new LoginBody(email, password)) },
            ReadTokensAsync,
            cancellationToken);

    public Task<GatewayResult<SessionTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, RefreshPath) { Content = JsonContent.Create(new RefreshBody(refreshToken)) },
            ReadTokensAsync,
            cancellationToken);

    public Task<GatewayResult<bool>> LogoutAsync(string refreshToken, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, LogoutPath) { Content = JsonContent.Create(new RefreshBody(refreshToken)) },
            static (_, _) => Task.FromResult(true),
            cancellationToken);

    public Task<GatewayResult<CurrentAdmin>> GetMeAsync(string accessToken, CancellationToken cancellationToken) =>
        SendAsync(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, MePath);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                return request;
            },
            static async (response, token) =>
            {
                var me = await response.Content.ReadFromJsonAsync<MeBody>(token);
                return me is { Email: not null, Role: not null } ? new CurrentAdmin(me.Email, me.Role) : null;
            },
            cancellationToken);

    private async Task<GatewayResult<T>> SendAsync<T>(
        Func<HttpRequestMessage> createRequest,
        Func<HttpResponseMessage, CancellationToken, Task<T?>> readSuccess,
        CancellationToken cancellationToken)
    {
        using var client = clientFactory.CreateClient(GatewayClient.Name);
        using var request = createRequest();
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var value = await readSuccess(response, cancellationToken);
                return value is null ? GatewayResult<T>.Failure(GatewayProblem.Unavailable()) : GatewayResult<T>.Success(value);
            }

            return GatewayResult<T>.Failure(await GatewayProblem.FromResponseAsync(response, cancellationToken));
        }
        catch (HttpRequestException)
        {
            return GatewayResult<T>.Failure(GatewayProblem.Unavailable());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Prazo do HttpClient (Backoffice:Gateway:Timeout) esgotado: o gateway não respondeu a tempo.
            return GatewayResult<T>.Failure(GatewayProblem.Unavailable());
        }
    }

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

// Resultado de uma chamada ao gateway: o valor em caso de sucesso ou o problema a mostrar.
internal sealed class GatewayResult<T>
{
    private GatewayResult(T? value, GatewayProblem? problem)
    {
        Value = value;
        Problem = problem;
    }

    public T? Value { get; }

    public GatewayProblem? Problem { get; }

    public bool IsUnauthorized => Problem?.Status == (int)HttpStatusCode.Unauthorized;

    public static GatewayResult<T> Success(T value) => new(value, null);

    public static GatewayResult<T> Failure(GatewayProblem problem) => new(default, problem);
}
