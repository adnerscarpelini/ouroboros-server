extern alias backoffice;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using backoffice::Ouroboros.Backoffice;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ouroboros.ArchitectureTests;

// Backoffice real (WebApplicationFactory) diante de um AdminGateway simulado, comum aos testes de sessão (#134) e das
// telas. O login passa pelo formulário em SSR estático, como no navegador.
internal static class BackofficeTestHost
{
    public const string AdminEmail = "marina.alves@ouroboros.test";
    public const string Password = "senha-de-teste-123";
    public const string CookieName = "ouroboros-backoffice";

    public static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password, string path = "/login")
    {
        var page = await client.GetStringAsync(path, Cancellation);
        var fields = new Dictionary<string, string>
        {
            ["_handler"] = "login",
            ["__RequestVerificationToken"] = AntiforgeryToken(page),
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        };
        return await client.PostAsync(path, new FormUrlEncodedContent(fields), Cancellation);
    }

    // Cliente já autenticado como o administrador de teste.
    public static async Task<HttpClient> SignedInClientAsync(WebApplicationFactory<BackofficeEntryPoint> factory)
    {
        var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, AdminEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    // Caminho do redirecionamento, absoluto ou relativo, sem a origem.
    public static string RedirectPath(HttpResponseMessage response, bool withQuery = true)
    {
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!);
        return withQuery ? location.PathAndQuery : location.AbsolutePath;
    }

    public static FormUrlEncodedContent AntiforgeryForm(string page) =>
        new(new Dictionary<string, string> { ["__RequestVerificationToken"] = AntiforgeryToken(page) });

    public static string AntiforgeryToken(string page)
    {
        var match = Regex.Match(page, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
        Assert.True(match.Success, "Token antiforgery ausente da página.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    public static IEnumerable<string> SessionCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Where(value => value.StartsWith(CookieName + "=", StringComparison.Ordinal))
            : [];

    public static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=');

    public static HttpResponseMessage Problem(HttpStatusCode status, string title, string? traceId = null, string? type = null, string? detail = null)
    {
        var body = JsonSerializer.Serialize(new { type = type ?? "about:blank", title, status = (int)status, detail, traceId });
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/problem+json")),
        };
    }

    public static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json"),
    };

    public static HttpClient CreateClient(WebApplicationFactory<BackofficeEntryPoint> factory, Uri? baseAddress = null) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = baseAddress ?? new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

    public static WebApplicationFactory<BackofficeEntryPoint> CreateFactory(FakeAdminGateway gateway, string? environment = null) =>
        new WebApplicationFactory<BackofficeEntryPoint>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Backoffice:Gateway:BaseUrl", "http://gateway.test:5152");
            if (environment is not null)
            {
                builder.UseEnvironment(environment);
            }

            builder.ConfigureTestServices(services =>
                services.AddHttpClient("gateway").ConfigurePrimaryHttpMessageHandler(() => gateway));
        });
}

internal sealed record GatewayRequest(string Method, string Path, string Query, string? Authorization, string Body);

// AdminGateway simulado: emite pares numerados (access-1/refresh-1, access-2/refresh-2...) e responde /me com o
// administrador de teste. Cada rota de sessão pode ser substituída para simular recusa ou falha; as demais rotas
// (telas) respondem por Route, ou 404.
internal sealed class FakeAdminGateway : HttpMessageHandler
{
    private int _issued;

    public ConcurrentQueue<GatewayRequest> Requests { get; } = new();

    public TimeSpan AccessLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public Func<HttpRequestMessage, HttpResponseMessage>? Login { get; init; }

    public Func<HttpRequestMessage, HttpResponseMessage>? Refresh { get; init; }

    public Func<HttpRequestMessage, HttpResponseMessage>? Me { get; init; }

    public Func<HttpRequestMessage, string, HttpResponseMessage?>? Route { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.AbsolutePath;
        Requests.Enqueue(new GatewayRequest(request.Method.Method, path, request.RequestUri.Query, request.Headers.Authorization?.ToString(), body));

        return path switch
        {
            "/api/v1/admin/identity/sessions" => Login?.Invoke(request) ?? Tokens(),
            "/api/v1/admin/identity/sessions/refresh" => Refresh?.Invoke(request) ?? Tokens(),
            "/api/v1/admin/identity/sessions/logout" => new HttpResponseMessage(HttpStatusCode.NoContent),
            "/api/v1/admin/identity/me" => Me?.Invoke(request) ?? BackofficeTestHost.Json(new { id = "0199a3b2-7c4e-7d10-9f3a-5b6c7d8e9f01", email = BackofficeTestHost.AdminEmail, role = "Admin" }),
            _ => Route?.Invoke(request, body) ?? new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private HttpResponseMessage Tokens()
    {
        var number = Interlocked.Increment(ref _issued);
        var now = DateTimeOffset.UtcNow;
        return BackofficeTestHost.Json(new
        {
            accessToken = $"access-{number}",
            tokenType = "Bearer",
            accessTokenExpiresAt = now + AccessLifetime,
            refreshToken = $"refresh-{number}",
            refreshTokenExpiresAt = now.AddDays(7),
        });
    }
}
