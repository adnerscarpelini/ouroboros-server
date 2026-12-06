extern alias backoffice;
using System.Globalization;
using System.Net;
using backoffice::Ouroboros.Backoffice.Features.Identity.Client;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Infrastructure;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Cliente HTTP dos integradores no backoffice (#139), contra um AdminGateway simulado: limite e cursor na listagem,
// leitura de todos os campos do resumo, nome, descrição e senha atual no cadastro, client_id e secret da resposta,
// desativação idempotente e recusas do serviço sem reescrever a mensagem.
public sealed class ApiClientsClientTests
{
    private const string ListPath = "/api/v1/admin/identity/api-clients";
    internal static readonly Guid ClientId = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11");
    internal static readonly Guid AdminId = Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d");
    private const string Secret = "q9X2-secret-de-teste-base64url_AbCdEfGh";
    private const string InvalidCredentialsType =
        "https://github.com/adnerscarpelini/ouroboros-server/blob/main/docs/errors/identity.md#invalid-credentials";

    [Fact]
    public async Task List_sends_limit_and_cursor_and_reads_every_field()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => Json(new
            {
                data = new[] { ApiClientJson(ClientId, "erp-legado", active: false, description: "ERP antigo") },
                hasMore = true,
                nextCursor = "cursor-2",
            }),
        };

        var page = (await CreateClient(gateway).ListAsync("access-1", null, "a/b+c", Cancellation)).Value!;

        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("GET", ListPath, "?limit=100&after=a%2Fb%2Bc", "Bearer access-1"), (request.Method, request.Path, request.Query, request.Authorization));
        Assert.Equal((true, "cursor-2"), (page.HasMore, page.NextCursor));
        Assert.Equal(
            new ApiClient(
                ClientId,
                "erp-legado",
                "ERP antigo",
                false,
                AdminId,
                DateTimeOffset.Parse("2026-12-05T13:00:00+00:00", CultureInfo.InvariantCulture),
                AdminId,
                DateTimeOffset.Parse("2026-12-05T15:00:00+00:00", CultureInfo.InvariantCulture)),
            Assert.Single(page.Items));
    }

    [Fact]
    public async Task List_without_cursor_sends_only_the_limit()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };

        await CreateClient(gateway).ListAsync("access-1", null, null, Cancellation);

        Assert.Equal("?limit=100", Assert.Single(gateway.Requests).Query);
    }

    [Theory]
    [InlineData(true, "?limit=100&active=true")]
    [InlineData(false, "?limit=100&active=false")]
    public async Task List_sends_the_active_filter(bool active, string query)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };

        await CreateClient(gateway).ListAsync("access-1", active, null, Cancellation);

        Assert.Equal(query, Assert.Single(gateway.Requests).Query);
    }

    [Fact]
    public async Task List_all_follows_the_cursor_with_the_filter_until_the_last_page()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=", StringComparison.Ordinal)
                ? Json(new { data = new[] { ApiClientJson(Guid.NewGuid(), "segunda") }, hasMore = false })
                : Json(new { data = new[] { ApiClientJson(ClientId, "primeira") }, hasMore = true, nextCursor = "cursor-2" }),
        };

        var all = (await CreateClient(gateway).ListAllAsync("access-1", true, Cancellation)).Value!;

        Assert.Equal(["primeira", "segunda"], all.Select(client => client.Name));
        Assert.Equal(["?limit=100&active=true", "?limit=100&active=true&after=cursor-2"], gateway.Requests.Select(request => request.Query));
    }

    [Fact]
    public async Task List_all_stops_at_the_first_problem()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=", StringComparison.Ordinal)
                ? Problem(HttpStatusCode.BadGateway, "Bad Gateway", "trace-1")
                : Json(new { data = new[] { ApiClientJson(ClientId, "primeira") }, hasMore = true, nextCursor = "cursor-2" }),
        };

        var result = await CreateClient(gateway).ListAllAsync("access-1", false, Cancellation);

        Assert.Null(result.Value);
        Assert.Equal((true, "trace-1"), (result.Problem!.IsUnavailable, result.Problem.TraceId));
    }

    [Fact]
    public async Task Register_posts_name_description_and_password_and_returns_the_credentials_once_issued()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Created(new { client_id = ClientId, client_secret = Secret }) };

        var result = await CreateClient(gateway).RegisterAsync("access-1", "app-mobile", "Aplicativo do cliente", Password, Cancellation);

        Assert.Equal(new IssuedCredentials(ClientId, Secret), result.Value);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("POST", ListPath, "", "Bearer access-1"), (request.Method, request.Path, request.Query, request.Authorization));
        Assert.Equal($"{{\"name\":\"app-mobile\",\"description\":\"Aplicativo do cliente\",\"currentPassword\":\"{Password}\"}}", request.Body);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Register_sends_a_blank_description_as_null(string? description)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Created(new { client_id = ClientId, client_secret = Secret }) };

        await CreateClient(gateway).RegisterAsync("access-1", "app-mobile", description, Password, Cancellation);

        Assert.Contains("\"description\":null", Assert.Single(gateway.Requests).Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Issued_credentials_never_print_the_secret()
    {
        var text = new IssuedCredentials(ClientId, Secret).ToString();

        Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
        Assert.Contains(ClientId.ToString(), text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "E-mail ou senha inválidos.", InvalidCredentialsType)]
    [InlineData(HttpStatusCode.BadRequest, "Dados do integrador inválidos.", "about:blank")]
    [InlineData(HttpStatusCode.Forbidden, "Ação não permitida.", "about:blank")]
    public async Task Register_refusals_keep_status_type_and_title(HttpStatusCode status, string title, string type)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(status, title, type: type) };

        var result = await CreateClient(gateway).RegisterAsync("access-1", "   ", null, "errada", Cancellation);

        Assert.Null(result.Value);
        Assert.Equal(((int)status, title, type, false), (result.Problem?.Status, result.Problem?.Title, result.Problem?.Type, result.Problem?.IsUnavailable));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"client_id\":\"0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11\"}")]
    [InlineData("{\"client_id\":\"0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11\",\"client_secret\":\"\"}")]
    public async Task Register_answer_without_both_credentials_is_a_problem(string body)
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") },
        };

        var result = await CreateClient(gateway).RegisterAsync("access-1", "app-mobile", null, Password, Cancellation);

        Assert.True(result.Problem?.IsUnavailable);
    }

    [Fact]
    public async Task Deactivation_posts_only_the_current_password_and_repeating_it_is_still_a_success()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent) };
        var client = CreateClient(gateway);

        var first = await client.DeactivateAsync("access-1", ClientId, Password, Cancellation);
        var second = await client.DeactivateAsync("access-1", ClientId, Password, Cancellation);

        Assert.True(first.Value);
        Assert.True(second.Value);
        Assert.All(gateway.Requests, request =>
        {
            Assert.Equal(("POST", $"{ListPath}/{ClientId}/deactivation", "Bearer access-1"), (request.Method, request.Path, request.Authorization));
            Assert.Equal($"{{\"currentPassword\":\"{Password}\"}}", request.Body);
        });
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "E-mail ou senha inválidos.", InvalidCredentialsType)]
    [InlineData(HttpStatusCode.NotFound, "Integrador não encontrado.", "about:blank")]
    [InlineData(HttpStatusCode.TooManyRequests, "Muitas requisições.", "about:blank")]
    public async Task Deactivation_refusals_keep_status_type_and_title(HttpStatusCode status, string title, string type)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(status, title, type: type) };

        var result = await CreateClient(gateway).DeactivateAsync("access-1", ClientId, "errada", Cancellation);

        Assert.Equal(((int)status, title, type), (result.Problem?.Status, result.Problem?.Title, result.Problem?.Type));
    }

    [Fact]
    public async Task Unreachable_gateway_is_a_problem_not_an_exception()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => throw new HttpRequestException("Connection refused") };

        var result = await CreateClient(gateway).RegisterAsync("access-1", "app-mobile", null, Password, Cancellation);

        Assert.True(result.Problem?.IsUnavailable);
    }

    // Integrador no formato do resumo de Identity: client_id em snake_case, os demais em camelCase.
    internal static object ApiClientJson(
        Guid id,
        string name,
        bool active = true,
        string description = "",
        string createdAt = "2026-12-05T13:00:00+00:00") => new Dictionary<string, object?>
        {
            ["client_id"] = id,
            ["name"] = name,
            ["description"] = description,
            ["isActive"] = active,
            ["createdBy"] = AdminId,
            ["createdAt"] = createdAt,
            ["deactivatedBy"] = active ? null : AdminId,
            ["deactivatedAt"] = active ? null : "2026-12-05T15:00:00+00:00",
        };

    private static HttpResponseMessage Created(object value) => new(HttpStatusCode.Created)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json"),
    };

    private static ApiClientsClient CreateClient(FakeAdminGateway gateway) =>
        new(new GatewayHttp(new SingleClientFactory(gateway)));

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("http://gateway.test:5152") };
    }
}
