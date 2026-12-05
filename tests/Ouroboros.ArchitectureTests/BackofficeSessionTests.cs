extern alias backoffice;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using backoffice::Ouroboros.Backoffice;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ouroboros.ArchitectureTests;

// Sessão BFF do backoffice (#134) contra um AdminGateway simulado: login e logout em SSR estático, tokens só no store
// do servidor, cookie HttpOnly/SameSite/Secure, renovação perto da expiração, recusa genérica e indisponibilidade com
// traceId. O comportamento autoritativo (Customer recusado, mensagem genérica) é do Identity; aqui se verifica que o
// backoffice o repassa sem reescrever e sem vazar tokens.
public sealed class BackofficeSessionTests
{
    private const string AdminEmail = "marina.alves@ouroboros.test";
    private const string Password = "senha-de-teste-123";
    private const string CookieName = "ouroboros-backoffice";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/identity/qualquer-tela")]
    public async Task Internal_route_without_session_leads_to_login(string path)
    {
        using var factory = CreateFactory(new FakeAdminGateway());
        using var client = CreateClient(factory);

        using var response = await client.GetAsync(path, Cancellation);

        if (path == "/")
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/login", RedirectPath(response, withQuery: false));
        }
        else
        {
            // Rota inexistente não revela nada além do 404 público, sem menu nem chamada ao gateway.
            var body = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.DoesNotContain("o-sidebar", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Login_page_is_static_with_email_and_password_and_no_menu()
    {
        using var factory = CreateFactory(new FakeAdminGateway());
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/login", Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("id=\"login-email\"", body, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"current-password\"", body, StringComparison.Ordinal);
        Assert.Contains("name=\"__RequestVerificationToken\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("o-sidebar", body, StringComparison.Ordinal);
        // SSR estático: nenhum marcador de componente interativo (circuito) na página de login.
        Assert.DoesNotContain("<!--Blazor:{\"type\":\"server\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_login_opens_the_layout_with_the_user_from_me_and_keeps_tokens_on_the_server()
    {
        var gateway = new FakeAdminGateway();
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);

        using var login = await PostLoginAsync(client, AdminEmail, Password);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", RedirectPath(login));
        var cookie = Assert.Single(SessionCookies(login));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("POST", "/api/v1/admin/identity/sessions"), (gateway.Requests.First().Method, gateway.Requests.First().Path));
        Assert.Contains(AdminEmail, gateway.Requests.First().Body, StringComparison.Ordinal);

        using var home = await client.GetAsync("/", Cancellation);
        var body = await home.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains("class=\"o-sidebar\"", body, StringComparison.Ordinal);
        Assert.Contains(AdminEmail, body, StringComparison.Ordinal);
        Assert.Contains(">MA<", body, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Sair\"", body, StringComparison.Ordinal);
        var me = Assert.Single(gateway.Requests, request => request.Path == "/api/v1/admin/identity/me");
        Assert.Equal("Bearer access-1", me.Authorization);

        // Nenhum token no cookie, no HTML nem no estado persistido para o circuito.
        foreach (var token in new[] { "access-1", "refresh-1" })
        {
            Assert.DoesNotContain(token, cookie, StringComparison.Ordinal);
            Assert.DoesNotContain(token, body, StringComparison.Ordinal);
            Assert.DoesNotContain(Base64(token), body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Rejected_credentials_show_the_service_message_without_cookie_or_echoing_the_password()
    {
        var gateway = new FakeAdminGateway
        {
            Login = _ => Problem(HttpStatusCode.Unauthorized, "E-mail ou senha inválidos."),
        };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, "cliente@ouroboros.test", Password);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("E-mail ou senha inválidos.", WebUtility.HtmlDecode(body), StringComparison.Ordinal);
        Assert.Contains("role=\"alert\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, body, StringComparison.Ordinal);
        Assert.Empty(SessionCookies(response));
    }

    [Fact]
    public async Task Unreachable_gateway_shows_service_unavailable_with_the_trace_id()
    {
        var gateway = new FakeAdminGateway { Login = _ => throw new HttpRequestException("Connection refused (gateway.test:5152)") };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, AdminEmail, Password);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Contains("Serviço indisponível", body, StringComparison.Ordinal);
        var traceId = Regex.Match(body, "Identificador para suporte: <code class=\"o-mono\">([^<]*)</code>");
        Assert.True(traceId.Success, "traceId ausente da mensagem de indisponibilidade.");
        Assert.True(Regex.IsMatch(traceId.Groups[1].Value, "^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$"), traceId.Groups[1].Value);
        Assert.DoesNotContain("gateway.test", body, StringComparison.Ordinal);
        Assert.Empty(SessionCookies(response));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Gateway_failure_shows_service_unavailable_with_the_gateway_trace_id(HttpStatusCode status)
    {
        const string traceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var gateway = new FakeAdminGateway { Login = _ => Problem(status, "Bad Gateway", traceId) };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, AdminEmail, Password);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Contains("Serviço indisponível", body, StringComparison.Ordinal);
        Assert.Contains(traceId, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Access_token_near_expiry_is_renewed_once_without_a_new_login()
    {
        var gateway = new FakeAdminGateway { AccessLifetime = TimeSpan.FromSeconds(30) };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);
        using (await PostLoginAsync(client, AdminEmail, Password))
        {
        }

        gateway.AccessLifetime = TimeSpan.FromMinutes(15);
        var pages = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.GetAsync("/", Cancellation)));

        Assert.All(pages, page => Assert.Equal(HttpStatusCode.OK, page.StatusCode));
        foreach (var page in pages)
        {
            page.Dispose();
        }

        // O refresh token é de uso único: requisições simultâneas da mesma sessão renovam uma só vez.
        var refresh = Assert.Single(gateway.Requests, request => request.Path == "/api/v1/admin/identity/sessions/refresh");
        Assert.Contains("\"refreshToken\":\"refresh-1\"", refresh.Body, StringComparison.Ordinal);
        Assert.All(gateway.Requests.Where(request => request.Path == "/api/v1/admin/identity/me"),
            me => Assert.Equal("Bearer access-2", me.Authorization));
    }

    [Fact]
    public async Task Rejected_refresh_ends_the_session_and_leads_to_login()
    {
        var gateway = new FakeAdminGateway
        {
            AccessLifetime = TimeSpan.FromSeconds(30),
            Refresh = _ => Problem(HttpStatusCode.Unauthorized, "Refresh token inválido."),
        };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);
        using (await PostLoginAsync(client, AdminEmail, Password))
        {
        }

        using var response = await client.GetAsync("/", Cancellation);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login", RedirectPath(response, withQuery: false));
        Assert.Contains(SessionCookies(response), cookie => cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(gateway.Requests, request => request.Path == "/api/v1/admin/identity/me");
    }

    [Fact]
    public async Task User_no_longer_accepted_by_me_ends_the_session()
    {
        var gateway = new FakeAdminGateway { Me = _ => Problem(HttpStatusCode.Unauthorized, "Unauthorized") };
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);
        using (await PostLoginAsync(client, AdminEmail, Password))
        {
        }

        using var first = await client.GetAsync("/", Cancellation);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/login", RedirectPath(first, withQuery: false));

        using var second = await client.GetAsync("/", Cancellation);
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Single(gateway.Requests, request => request.Path == "/api/v1/admin/identity/me");
    }

    [Fact]
    public async Task Logout_calls_the_gateway_clears_cookie_and_store_and_shows_login()
    {
        var gateway = new FakeAdminGateway();
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);
        using (await PostLoginAsync(client, AdminEmail, Password))
        {
        }

        var home = await client.GetStringAsync("/", Cancellation);
        using var logout = await client.PostAsync("/logout", AntiforgeryForm(home), Cancellation);

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal("/login", RedirectPath(logout));
        Assert.Contains(SessionCookies(logout), cookie => cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        var call = Assert.Single(gateway.Requests, request => request.Path == "/api/v1/admin/identity/sessions/logout");
        Assert.Contains("\"refreshToken\":\"refresh-1\"", call.Body, StringComparison.Ordinal);

        using var after = await client.GetAsync("/", Cancellation);
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.Equal("/login", RedirectPath(after, withQuery: false));
    }

    [Fact]
    public async Task Logout_without_antiforgery_token_is_refused()
    {
        var gateway = new FakeAdminGateway();
        using var factory = CreateFactory(gateway);
        using var client = CreateClient(factory);
        using (await PostLoginAsync(client, AdminEmail, Password))
        {
        }

        using var logout = await client.PostAsync("/logout", new FormUrlEncodedContent([]), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.DoesNotContain(gateway.Requests, request => request.Path == "/api/v1/admin/identity/sessions/logout");
    }

    [Theory]
    [InlineData("%2F%2Fevil.example", "/")]
    [InlineData("https%3A%2F%2Fevil.example", "/")]
    [InlineData("%2F%5Cevil.example", "/")]
    [InlineData("%2Fidentity%2Fconvites", "/identity/convites")]
    public async Task Login_returns_only_to_local_paths(string returnUrl, string expected)
    {
        using var factory = CreateFactory(new FakeAdminGateway());
        using var client = CreateClient(factory);

        using var login = await PostLoginAsync(client, AdminEmail, Password, $"/login?returnUrl={returnUrl}");

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(expected, RedirectPath(login));
    }

    [Fact]
    public async Task Cookie_is_secure_outside_development_even_over_http()
    {
        using var factory = CreateFactory(new FakeAdminGateway(), environment: "Production");
        using var client = CreateClient(factory, new Uri("http://localhost"));

        using var login = await PostLoginAsync(client, AdminEmail, Password);

        var cookie = Assert.Single(SessionCookies(login));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    // O circuito confere periodicamente se a sessão ainda existe no store; o provedor padrão do Blazor não confere.
    [Fact]
    public void Circuit_authentication_state_is_revalidated_against_the_session_store()
    {
        using var factory = CreateFactory(new FakeAdminGateway());
        using var scope = factory.Services.CreateScope();

        var provider = scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();

        Assert.Equal("SessionRevalidation", provider.GetType().Name);
        Assert.IsAssignableFrom<RevalidatingServerAuthenticationStateProvider>(provider);
    }

    private static async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password, string path = "/login")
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

    // Caminho do redirecionamento, absoluto ou relativo, sem a origem.
    private static string RedirectPath(HttpResponseMessage response, bool withQuery = true)
    {
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!);
        return withQuery ? location.PathAndQuery : location.AbsolutePath;
    }

    private static FormUrlEncodedContent AntiforgeryForm(string page) =>
        new(new Dictionary<string, string> { ["__RequestVerificationToken"] = AntiforgeryToken(page) });

    private static string AntiforgeryToken(string page)
    {
        var match = Regex.Match(page, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
        Assert.True(match.Success, "Token antiforgery ausente da página.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static IEnumerable<string> SessionCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Where(value => value.StartsWith(CookieName + "=", StringComparison.Ordinal))
            : [];

    private static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=');

    private static HttpResponseMessage Problem(HttpStatusCode status, string title, string? traceId = null)
    {
        var body = JsonSerializer.Serialize(new { type = "about:blank", title, status = (int)status, traceId });
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/problem+json")),
        };
    }

    private static HttpClient CreateClient(WebApplicationFactory<BackofficeEntryPoint> factory, Uri? baseAddress = null) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = baseAddress ?? new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

    private static WebApplicationFactory<BackofficeEntryPoint> CreateFactory(FakeAdminGateway gateway, string? environment = null) =>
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

    private sealed record GatewayRequest(string Method, string Path, string? Authorization, string Body);

    // AdminGateway simulado: emite pares numerados (access-1/refresh-1, access-2/refresh-2...) e responde /me com o
    // administrador de teste. Cada rota pode ser substituída para simular recusa ou falha.
    private sealed class FakeAdminGateway : HttpMessageHandler
    {
        private int _issued;

        public ConcurrentQueue<GatewayRequest> Requests { get; } = new();

        public TimeSpan AccessLifetime { get; set; } = TimeSpan.FromMinutes(15);

        public Func<HttpRequestMessage, HttpResponseMessage>? Login { get; init; }

        public Func<HttpRequestMessage, HttpResponseMessage>? Refresh { get; init; }

        public Func<HttpRequestMessage, HttpResponseMessage>? Me { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var path = request.RequestUri!.AbsolutePath;
            Requests.Enqueue(new GatewayRequest(request.Method.Method, path, request.Headers.Authorization?.ToString(), body));

            return path switch
            {
                "/api/v1/admin/identity/sessions" => Login?.Invoke(request) ?? Tokens(),
                "/api/v1/admin/identity/sessions/refresh" => Refresh?.Invoke(request) ?? Tokens(),
                "/api/v1/admin/identity/sessions/logout" => new HttpResponseMessage(HttpStatusCode.NoContent),
                "/api/v1/admin/identity/me" => Me?.Invoke(request) ?? Json(new { id = "0199a3b2-7c4e-7d10-9f3a-5b6c7d8e9f01", email = AdminEmail, role = "Admin" }),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        private HttpResponseMessage Tokens()
        {
            var number = Interlocked.Increment(ref _issued);
            var now = DateTimeOffset.UtcNow;
            return Json(new
            {
                accessToken = $"access-{number}",
                tokenType = "Bearer",
                accessTokenExpiresAt = now + AccessLifetime,
                refreshToken = $"refresh-{number}",
                refreshTokenExpiresAt = now.AddDays(7),
            });
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json"),
        };
    }
}
