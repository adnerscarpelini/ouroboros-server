extern alias backoffice;
using System.Net;
using backoffice::Ouroboros.Backoffice.Features.Identity.Client;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Infrastructure;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Cliente HTTP dos convites de administrador no backoffice (#137), contra um AdminGateway simulado: filtro de estado e
// cursor na listagem, senha atual no corpo da criação e da decisão, rota de aprovação ou recusa, leitura de todos os
// campos do contrato, contagem das pendências decidíveis e recusas do serviço sem reescrever a mensagem.
public sealed class AdminInvitationsClientTests
{
    private const string ListPath = "/api/v1/admin/identity/admin-invitations";
    private static readonly Guid InvitationId = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11");
    private const string InvalidCredentialsType =
        "https://github.com/adnerscarpelini/ouroboros-server/blob/main/docs/errors/identity.md#invalid-credentials";

    [Fact]
    public async Task List_sends_status_limit_and_cursor_and_reads_every_field()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => Json(new
            {
                data = new[]
                {
                    Invitation(InvitationId, "Approved", canDecide: false, decided: true, linkExpiresAt: "2026-12-06T10:00:00+00:00"),
                },
                hasMore = true,
                nextCursor = "cursor-2",
            }),
        };

        var page = (await CreateClient(gateway).ListAsync("access-1", AdminInvitationStatus.Approved, "a/b+c", Cancellation)).Value!;

        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("GET", ListPath, "?limit=100&status=Approved&after=a%2Fb%2Bc", "Bearer access-1"), (request.Method, request.Path, request.Query, request.Authorization));
        Assert.Equal((true, "cursor-2"), (page.HasMore, page.NextCursor));
        var invitation = Assert.Single(page.Items);
        Assert.Equal(
            new AdminInvitation(
                InvitationId,
                "ahsoka.tano@rebels.test",
                AdminInvitationStatus.Approved,
                new InvitationPerson(Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d"), "leia.organa@rebels.test"),
                DateTimeOffset.Parse("2026-12-05T09:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture),
                DateTimeOffset.Parse("2026-12-06T09:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture),
                DateTimeOffset.Parse("2026-12-06T10:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture),
                new InvitationPerson(Guid.Parse("0193b0e0-22bb-7b10-8c3d-5e6f7a8b9c0d"), null),
                DateTimeOffset.Parse("2026-12-05T10:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture),
                false),
            invitation);
    }

    [Fact]
    public async Task List_without_filter_or_cursor_sends_only_the_limit()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };

        await CreateClient(gateway).ListAsync("access-1", null, null, Cancellation);

        Assert.Equal("?limit=100", Assert.Single(gateway.Requests).Query);
    }

    [Theory]
    [InlineData(true, "approval")]
    [InlineData(false, "rejection")]
    public async Task Decision_posts_only_the_current_password_to_the_approval_or_rejection_route(bool approve, string segment)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent) };

        var result = await CreateClient(gateway).DecideAsync("access-1", InvitationId, approve, Password, Cancellation);

        Assert.True(result.Value);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("POST", $"{ListPath}/{InvitationId}/{segment}", "Bearer access-1"), (request.Method, request.Path, request.Authorization));
        Assert.Equal($"{{\"currentPassword\":\"{Password}\"}}", request.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "E-mail ou senha inválidos.", InvalidCredentialsType)]
    [InlineData(HttpStatusCode.BadRequest, "Convite expirado ou inválido.", "about:blank")]
    [InlineData(HttpStatusCode.Conflict, "Convite já decidido.", "about:blank")]
    [InlineData(HttpStatusCode.Forbidden, "Aprovador não autorizado.", "about:blank")]
    public async Task Decision_refusals_keep_status_type_and_title(HttpStatusCode status, string title, string type)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(status, title, type: type) };

        var result = await CreateClient(gateway).DecideAsync("access-1", InvitationId, true, "errada", Cancellation);

        Assert.Equal(((int)status, title, type, false), (result.Problem?.Status, result.Problem?.Title, result.Problem?.Type, result.Problem?.IsUnavailable));
    }

    [Fact]
    public async Task Invite_posts_email_and_current_password_and_returns_the_created_id()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => new HttpResponseMessage(HttpStatusCode.Accepted) { Content = JsonContent(new { id = InvitationId }) },
        };

        var result = await CreateClient(gateway).InviteAsync("access-1", "rex@rebels.test", Password, Cancellation);

        Assert.Equal(InvitationId, result.Value);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal(("POST", ListPath, "Bearer access-1"), (request.Method, request.Path, request.Authorization));
        Assert.Equal($"{{\"email\":\"rex@rebels.test\",\"currentPassword\":\"{Password}\"}}", request.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Convite inválido.", "o e-mail deve pertencer ao domínio permitido")]
    [InlineData(HttpStatusCode.Conflict, "E-mail já cadastrado ou com convite pendente.", null)]
    public async Task Invite_refusals_keep_the_service_title_and_rule(HttpStatusCode status, string title, string? detail)
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(status, title, detail: detail) };

        var result = await CreateClient(gateway).InviteAsync("access-1", "rex@imperio.test", Password, Cancellation);

        Assert.Equal(((int)status, title, detail), (result.Problem?.Status, result.Problem?.Title, result.Problem?.Detail));
    }

    [Fact]
    public async Task Invite_without_an_id_in_the_answer_is_a_problem()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => new HttpResponseMessage(HttpStatusCode.Accepted) { Content = JsonContent(new { }) },
        };

        var result = await CreateClient(gateway).InviteAsync("access-1", "rex@rebels.test", Password, Cancellation);

        Assert.True(result.Problem?.IsUnavailable);
    }

    [Fact]
    public async Task Count_follows_every_pending_page_and_counts_only_decidable_invitations()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=cursor-2", StringComparison.Ordinal)
                ? Json(new { data = new[] { Invitation(Guid.NewGuid(), "PendingApproval", canDecide: true) }, hasMore = false })
                : Json(new
                {
                    data = new[]
                    {
                        Invitation(Guid.NewGuid(), "PendingApproval", canDecide: true),
                        Invitation(Guid.NewGuid(), "PendingApproval", canDecide: false),
                    },
                    hasMore = true,
                    nextCursor = "cursor-2",
                }),
        };

        var result = await CreateClient(gateway).CountDecidableAsync("access-1", Cancellation);

        Assert.Equal(2, result.Value);
        Assert.Equal(["?limit=100&status=PendingApproval", "?limit=100&status=PendingApproval&after=cursor-2"], gateway.Requests.Select(request => request.Query));
    }

    [Fact]
    public async Task Find_follows_the_unfiltered_listing_until_the_invitation_appears()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=cursor-2", StringComparison.Ordinal)
                ? Json(new { data = new[] { Invitation(InvitationId, "Rejected", canDecide: false, decided: true) }, hasMore = false })
                : Json(new { data = new[] { Invitation(Guid.NewGuid(), "PendingApproval", canDecide: true) }, hasMore = true, nextCursor = "cursor-2" }),
        };

        var result = await CreateClient(gateway).FindAsync("access-1", InvitationId, Cancellation);

        Assert.Equal((InvitationId, AdminInvitationStatus.Rejected), (result.Value?.Id, result.Value?.Status));
        Assert.Equal(["?limit=100", "?limit=100&after=cursor-2"], gateway.Requests.Select(request => request.Query));
    }

    [Fact]
    public async Task Find_of_an_unknown_invitation_is_not_found()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };

        var result = await CreateClient(gateway).FindAsync("access-1", InvitationId, Cancellation);

        Assert.Equal((404, "Convite não encontrado."), (result.Problem?.Status, result.Problem?.Title));
    }

    [Fact]
    public async Task Cursor_that_does_not_advance_ends_the_reading()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (_, _) => Json(new { data = new[] { Invitation(Guid.NewGuid(), "PendingApproval", canDecide: true) }, hasMore = true, nextCursor = "cursor-2" }),
        };

        var result = await CreateClient(gateway).CountDecidableAsync("access-1", Cancellation);

        Assert.Equal(2, result.Value);
        Assert.Equal(2, gateway.Requests.Count);
    }

    [Fact]
    public async Task Unreachable_gateway_is_a_problem_not_an_exception()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => throw new HttpRequestException("Connection refused") };

        var result = await CreateClient(gateway).CountDecidableAsync("access-1", Cancellation);

        Assert.True(result.Problem?.IsUnavailable);
    }

    // Convite no formato da API de Identity.
    internal static object Invitation(
        Guid id,
        string status,
        bool canDecide,
        bool decided = false,
        string? linkExpiresAt = null,
        string email = "ahsoka.tano@rebels.test",
        string createdAt = "2026-12-05T09:00:00+00:00",
        string approvalExpiresAt = "2026-12-06T09:00:00+00:00") => new
        {
            id,
            email,
            status,
            requestedBy = new { id = "0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d", email = "leia.organa@rebels.test" },
            createdAt,
            approvalExpiresAt,
            linkExpiresAt,
            decidedBy = decided ? new { id = "0193b0e0-22bb-7b10-8c3d-5e6f7a8b9c0d", email = (string?)null } : null,
            decidedAt = decided ? "2026-12-05T10:00:00+00:00" : null,
            canDecide,
        };

    private static StringContent JsonContent(object value) =>
        new(System.Text.Json.JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json");

    private static AdminInvitationsClient CreateClient(FakeAdminGateway gateway) =>
        new(new GatewayHttp(new SingleClientFactory(gateway)));

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("http://gateway.test:5152") };
    }
}
