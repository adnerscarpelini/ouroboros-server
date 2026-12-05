extern alias backoffice;
using System.Net;
using backoffice::Ouroboros.Backoffice.Features.Identity.Client;
using backoffice::Ouroboros.Backoffice.Infrastructure;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Cliente HTTP dos parâmetros de Identity no backoffice (#135), contra um AdminGateway simulado: forma das requisições
// (revisão lida e senha atual no PUT, chave codificada, token no Authorization), descarte do valor sensível ao ler a
// resposta e tradução das recusas do serviço sem reescrever a mensagem.
public sealed class ParametersClientTests
{
    private const string Key = "Identity:Lockout:DurationMinutes";
    private const string KeyPath = "/api/v1/admin/settings/parameters/Identity%3ALockout%3ADurationMinutes";
    private const string InvalidCredentialsType =
        "https://github.com/adnerscarpelini/ouroboros-server/blob/main/docs/errors/identity.md#invalid-credentials";

    [Fact]
    public async Task Change_sends_the_read_revision_the_value_and_the_current_password_only()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent) };

        var result = await CreateClient(gateway).ChangeValueAsync("access-1", Key, 4, "45", Password, Cancellation);

        Assert.True(result.Value);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("PUT", KeyPath, "Bearer access-1"), (request.Method, request.Path, request.Authorization));
        Assert.Equal($"{{\"revision\":4,\"currentPassword\":\"{Password}\",\"value\":\"45\"}}", request.Body);
    }

    [Fact]
    public async Task Rejected_value_keeps_the_service_title_and_rule()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => Problem(HttpStatusCode.BadRequest, "Parâmetro inválido.", detail: "deve ser um número inteiro"),
        };

        var result = await CreateClient(gateway).ChangeValueAsync("access-1", Key, 4, "abc", Password, Cancellation);

        var problem = Assert.IsType<GatewayProblem>(result.Problem);
        Assert.Equal((400, "Parâmetro inválido.", "deve ser um número inteiro", false), (problem.Status, problem.Title, problem.Detail, problem.IsUnavailable));
    }

    [Fact]
    public async Task Input_validation_errors_become_the_problem_detail()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => ValidationProblem() };

        var result = await CreateClient(gateway).ChangeValueAsync("access-1", Key, 4, "45", Password, Cancellation);

        Assert.Equal("The CurrentPassword field is required.", result.Problem?.Detail);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "E-mail ou senha inválidos.", InvalidCredentialsType)]
    [InlineData(HttpStatusCode.Conflict, "O parâmetro foi alterado. Consulte a revisão atual.", "about:blank")]
    public async Task Refusals_keep_status_type_and_title(HttpStatusCode status, string title, string type)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(status, title, type: type) };

        var result = await CreateClient(gateway).ChangeValueAsync("access-1", Key, 4, "45", "errada", Cancellation);

        Assert.Equal(((int)status, title, type), (result.Problem?.Status, result.Problem?.Title, result.Problem?.Type));
    }

    [Fact]
    public async Task Sensitive_values_are_discarded_when_reading_the_list_and_the_history()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.AbsolutePath.EndsWith("/history", StringComparison.Ordinal)
                ? Json(new
                {
                    data = new[]
                    {
                        new { id = Guid.NewGuid(), revision = 1, previousValue = "a@rebels.test", newValue = "b@rebels.test", previousDescription = "d", newDescription = "d", isSensitive = true, changedBy = (Guid?)null, changedAt = DateTimeOffset.UtcNow },
                        new { id = Guid.NewGuid(), revision = 1, previousValue = "15", newValue = "30", previousDescription = "d", newDescription = "d", isSensitive = false, changedBy = (Guid?)null, changedAt = DateTimeOffset.UtcNow },
                    },
                    hasMore = false,
                })
                : Json(new
                {
                    data = new[]
                    {
                        new { id = Guid.NewGuid(), key = "Identity:AdminInvitations:ApproverEmails", value = "b@rebels.test", description = "d", dataType = "EmailList", isSensitive = true, revision = 1, updatedAt = DateTimeOffset.UtcNow },
                        new { id = Guid.NewGuid(), key = Key, value = "30", description = "d", dataType = "Integer", isSensitive = false, revision = 1, updatedAt = DateTimeOffset.UtcNow },
                    },
                    hasMore = false,
                }),
        };
        var client = CreateClient(gateway);

        var list = (await client.ListAsync("access-1", null, Cancellation)).Value!;
        var history = (await client.GetHistoryAsync("access-1", Key, null, Cancellation)).Value!;

        Assert.Equal([null, "30"], list.Items.Select(parameter => parameter.Value));
        Assert.Equal([true, false], list.Items.Select(parameter => parameter.IsSensitive));
        Assert.Equal([(null, null), ("15", "30")], history.Items.Select(revision => (revision.PreviousValue, revision.NewValue)));
    }

    [Fact]
    public async Task Find_follows_the_cursor_until_the_key_appears()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=cursor-2", StringComparison.Ordinal)
                ? Json(new { data = new[] { Item(Key, 5) }, hasMore = false })
                : Json(new { data = new[] { Item("Identity:Lockout:MaxFailedAttempts", 2) }, hasMore = true, nextCursor = "cursor-2" }),
        };

        var result = await CreateClient(gateway).FindAsync("access-1", Key, Cancellation);

        Assert.Equal((Key, 5), (result.Value?.Key, result.Value?.Revision));
        Assert.Equal(["?limit=100", "?limit=100&after=cursor-2"], gateway.Requests.Select(request => request.Query));
    }

    [Fact]
    public async Task Unreachable_gateway_is_a_problem_not_an_exception()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => throw new HttpRequestException("Connection refused") };

        var result = await CreateClient(gateway).ListAsync("access-1", null, Cancellation);

        Assert.True(result.Problem?.IsUnavailable);
    }

    private static object Item(string key, int revision) =>
        new { id = Guid.NewGuid(), key, value = "1", description = "d", dataType = "Integer", isSensitive = false, revision, updatedAt = DateTimeOffset.UtcNow };

    // ValidationProblemDetails do ASP.NET Core: as mensagens vêm em errors, sem detail.
    private static HttpResponseMessage ValidationProblem() => new(HttpStatusCode.BadRequest)
    {
        Content = new StringContent(
            "{\"type\":\"https://tools.ietf.org/html/rfc9110#section-15.5.1\",\"title\":\"One or more validation errors occurred.\",\"status\":400,"
            + "\"errors\":{\"CurrentPassword\":[\"The CurrentPassword field is required.\"]}}",
            System.Text.Encoding.UTF8,
            "application/problem+json"),
    };

    private static ParametersClient CreateClient(FakeAdminGateway gateway) =>
        new(new GatewayHttp(new SingleClientFactory(gateway)));

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("http://gateway.test:5152") };
    }
}
