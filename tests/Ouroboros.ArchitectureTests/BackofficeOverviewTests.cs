using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using static Ouroboros.ArchitectureTests.AdminInvitationsClientTests;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Visão geral (#152) na pré-renderização do backoffice real, contra um AdminGateway simulado: item do menu, cartões de
// convites pendentes e de integradores ativos seguindo o cursor, "Exige sua ação" ordenado por prazo com o link para o
// convite, estado vazio e falha isolada de um cartão. Os cálculos ficam em IdentityOverviewTests.
public sealed class BackofficeOverviewTests
{
    private const string InvitationsPath = "/api/v1/admin/identity/admin-invitations";
    private const string ApiClientsPath = "/api/v1/admin/identity/api-clients";
    private const string TraceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
    private static readonly Guid Ahsoka = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11");
    private static readonly Guid Rex = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e12");
    private static readonly Guid Hera = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e13");

    [Fact]
    public async Task Menu_opens_with_the_overview_item_active_at_the_root()
    {
        using var factory = CreateFactory(OverviewGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Contains("<title>Visão geral · Ouroboros Backoffice</title>", body, StringComparison.Ordinal);
        Assert.Contains("<h1 class=\"o-page-header__title\">Visão geral</h1>", body, StringComparison.Ordinal);
        Assert.Matches("<a href=\"\" class=\"o-sidenav__item is-active\" aria-current=\"page\">[\\s\\S]*?<span>Visão geral</span>", body);
        Assert.DoesNotContain("Início", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invitations_card_shows_pending_within_deadline_those_awaiting_me_and_those_expiring_soon()
    {
        var gateway = OverviewGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        var card = Card(body, "Convites pendentes");
        Assert.Contains("<p class=\"o-stat__value\">3</p>", card, StringComparison.Ordinal);
        Assert.Contains("2 aguardam sua decisão", card, StringComparison.Ordinal);
        Assert.Matches("class=\"o-stat__warning\">\\s*1 expira em menos de 6 h", card);
        Assert.Contains(gateway.Requests, request => request.Path == InvitationsPath && request.Query == "?limit=100&status=PendingApproval");
    }

    [Fact]
    public async Task Api_clients_card_counts_active_and_recently_deactivated_across_pages()
    {
        var gateway = OverviewGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        var card = Card(body, "Integradores ativos");
        Assert.Contains("<p class=\"o-stat__value\">3</p>", card, StringComparison.Ordinal);
        Assert.Contains("1 desativado nos últimos 7 dias", card, StringComparison.Ordinal);
        Assert.Contains(gateway.Requests, request => request.Path == ApiClientsPath && request.Query == "?limit=100&active=true&after=ativos-2");
        Assert.Contains(gateway.Requests, request => request.Path == ApiClientsPath && request.Query == "?limit=100&active=false&after=desativados-2");
    }

    [Fact]
    public async Task Cards_follow_their_order_with_invitations_before_api_clients()
    {
        using var factory = CreateFactory(OverviewGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Matches("o-stat__label[^>]*>Convites pendentes</h2>[\\s\\S]*o-stat__label[^>]*>Integradores ativos</h2>", body);
    }

    [Fact]
    public async Task Pending_actions_list_decidable_invitations_from_the_nearest_deadline_with_a_review_link()
    {
        using var factory = CreateFactory(OverviewGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        var actions = Section(body, "Exige sua ação");
        Assert.Contains("2 pendências", actions, StringComparison.Ordinal);
        Assert.Matches("Aprovar convite de rex@rebels.test[\\s\\S]*?expira em 5h \\d\\dm[\\s\\S]*?Aprovar convite de ahsoka.tano@rebels.test[\\s\\S]*?expira em 20h \\d\\dm", actions);
        Assert.Contains($"href=\"identity/admin-invitations?id={Rex}\"", actions, StringComparison.Ordinal);
        Assert.Contains($"href=\"identity/admin-invitations?id={Ahsoka}\"", actions, StringComparison.Ordinal);
        Assert.Contains("Solicitado por leia.organa@rebels.test", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("hera.syndulla@rebels.test", actions, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(actions, ">\\s*Revisar<span class=\"o-sr-only\">").Count);
    }

    [Fact]
    public async Task Without_pending_actions_the_block_says_there_is_nothing_to_do()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        var actions = Section(body, "Exige sua ação");
        Assert.Contains("Nenhuma pendência exige sua ação agora.", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("o-actions__count", actions, StringComparison.Ordinal);
        Assert.Contains("<p class=\"o-stat__value\">0</p>", Card(body, "Convites pendentes"), StringComparison.Ordinal);
        Assert.Contains("nenhum desativado nos últimos 7 dias", Card(body, "Integradores ativos"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unavailable_api_clients_listing_affects_only_its_own_card()
    {
        var invitations = OverviewGateway().Route!;
        var gateway = new FakeAdminGateway
        {
            Route = (request, body) => request.RequestUri!.AbsolutePath == ApiClientsPath
                ? Problem(HttpStatusCode.BadGateway, "Bad Gateway", TraceId)
                : invitations(request, body),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        var apiClients = Card(body, "Integradores ativos");
        Assert.Contains("Serviço indisponível", apiClients, StringComparison.Ordinal);
        Assert.Contains(TraceId, apiClients, StringComparison.Ordinal);
        Assert.DoesNotContain("o-stat__value", apiClients, StringComparison.Ordinal);
        Assert.Contains("<p class=\"o-stat__value\">3</p>", Card(body, "Convites pendentes"), StringComparison.Ordinal);
        Assert.Contains("Aprovar convite de rex@rebels.test", Section(body, "Exige sua ação"), StringComparison.Ordinal);
        Assert.Single(Regex.Matches(body, "Serviço indisponível"));
    }

    [Fact]
    public async Task Unavailable_invitations_listing_affects_its_card_and_pending_actions_but_not_api_clients()
    {
        var apiClients = OverviewGateway().Route!;
        var gateway = new FakeAdminGateway
        {
            Route = (request, body) => request.RequestUri!.AbsolutePath == InvitationsPath
                ? Problem(HttpStatusCode.ServiceUnavailable, "Service Unavailable", TraceId)
                : apiClients(request, body),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Contains(TraceId, Card(body, "Convites pendentes"), StringComparison.Ordinal);
        var actions = Section(body, "Exige sua ação");
        Assert.Contains(TraceId, actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhuma pendência", actions, StringComparison.Ordinal);
        Assert.Contains("<p class=\"o-stat__value\">3</p>", Card(body, "Integradores ativos"), StringComparison.Ordinal);
    }

    // Três pendentes dentro do prazo (Rex expira em 5h30, decidível; Ahsoka em 20h, decidível; Hera em 8h, de outro
    // aprovador) e, para integradores, duas páginas de ativos (3) e duas de desativados (um há 2 dias e um há 10).
    private static FakeAdminGateway OverviewGateway()
    {
        var now = DateTimeOffset.UtcNow;
        var created = Iso(now.AddHours(-4));
        object[] pending =
        [
            Invitation(Ahsoka, "PendingApproval", canDecide: true, createdAt: created, approvalExpiresAt: Iso(now.AddHours(20))),
            Invitation(Rex, "PendingApproval", canDecide: true, email: "rex@rebels.test", createdAt: created, approvalExpiresAt: Iso(now.AddHours(5.5))),
            Invitation(Hera, "PendingApproval", canDecide: false, email: "hera.syndulla@rebels.test", createdAt: created, approvalExpiresAt: Iso(now.AddHours(8))),
        ];

        return new FakeAdminGateway
        {
            Route = (request, _) => (request.RequestUri!.AbsolutePath, request.RequestUri.Query) switch
            {
                (InvitationsPath, "?limit=100&status=PendingApproval") => Json(new { data = pending, hasMore = false }),
                (ApiClientsPath, "?limit=100&active=true") =>
                    Json(new { data = new[] { ApiClient("app-mobile"), ApiClient("app-web") }, hasMore = true, nextCursor = "ativos-2" }),
                (ApiClientsPath, "?limit=100&active=true&after=ativos-2") => Json(new { data = new[] { ApiClient("conciliacao") }, hasMore = false }),
                (ApiClientsPath, "?limit=100&active=false") =>
                    Json(new { data = new[] { ApiClient("erp-legado", deactivatedAt: now.AddDays(-2)) }, hasMore = true, nextCursor = "desativados-2" }),
                (ApiClientsPath, "?limit=100&active=false&after=desativados-2") =>
                    Json(new { data = new[] { ApiClient("piloto-antigo", deactivatedAt: now.AddDays(-10)) }, hasMore = false }),
                _ => null,
            },
        };
    }

    private static Dictionary<string, object?> ApiClient(string name, DateTimeOffset? deactivatedAt = null) => new()
    {
        ["client_id"] = Guid.CreateVersion7(),
        ["name"] = name,
        ["description"] = "",
        ["isActive"] = deactivatedAt is null,
        ["createdBy"] = ApiClientsClientTests.AdminId,
        ["createdAt"] = Iso(DateTimeOffset.UtcNow.AddDays(-30)),
        ["deactivatedBy"] = deactivatedAt is null ? null : ApiClientsClientTests.AdminId,
        ["deactivatedAt"] = deactivatedAt is { } at ? Iso(at) : null,
    };

    private static string Iso(DateTimeOffset instant) => instant.ToString("O", CultureInfo.InvariantCulture);

    // Trecho do HTML de um cartão, do título até o fim da seção.
    private static string Card(string body, string title)
    {
        var match = Regex.Match(body, $"<section class=\"o-stat\"[^>]*>\\s*<h2[^>]*>{Regex.Escape(title)}</h2>([\\s\\S]*?)</section>");
        Assert.True(match.Success, $"Cartão {title} ausente.");
        return match.Groups[1].Value;
    }

    private static string Section(string body, string title)
    {
        var match = Regex.Match(body, $"<h2[^>]*>{Regex.Escape(title)}</h2>([\\s\\S]*?)</section>");
        Assert.True(match.Success, $"Seção {title} ausente.");
        return match.Groups[1].Value;
    }
}
