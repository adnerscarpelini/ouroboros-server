using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using static Ouroboros.ArchitectureTests.AdminInvitationsClientTests;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Tela de convites de administrador (#137) na pré-renderização do backoffice real, contra um AdminGateway simulado:
// contador do menu com as pendências decidíveis, abas por estado, lista com prazo restante, painel com linha do tempo e
// barra de prazo, decisão só com canDecide, link vencido de convite aprovado, endereço direto para convite de outra aba
// e problemas do gateway. Decisão e criação, que acontecem no circuito, são verificadas em AdminInvitationsClientTests
// e AdminInvitationDisplayTests.
public sealed class BackofficeAdminInvitationsTests
{
    private const string ListPath = "/api/v1/admin/identity/admin-invitations";
    private static readonly Guid Ahsoka = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11");
    private static readonly Guid Rex = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e12");
    private static readonly Guid Hera = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e13");
    private static readonly Guid Kanan = Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e14");

    [Fact]
    public async Task Menu_shows_invitations_with_the_count_of_pending_decisions_for_the_current_admin()
    {
        var gateway = InvitationsGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var home = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Matches("<a[^>]*href=\"identity/admin-invitations\"[^>]*>[\\s\\S]*?<span>Convites</span>[\\s\\S]*?<span class=\"o-badge\" title=\"1 para você decidir\">", home);
        Assert.Contains(gateway.Requests, request => request.Path == ListPath && request.Query == "?limit=100&status=PendingApproval");
    }

    [Fact]
    public async Task Menu_has_no_counter_without_pending_decisions_or_when_the_count_is_unavailable()
    {
        var empty = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };
        var unavailable = new FakeAdminGateway { Route = (_, _) => Problem(HttpStatusCode.BadGateway, "Bad Gateway") };

        foreach (var gateway in new[] { empty, unavailable })
        {
            using var factory = CreateFactory(gateway);
            using var client = await SignedInClientAsync(factory);

            var home = await client.GetStringAsync("/", Cancellation);

            Assert.Contains("href=\"identity/admin-invitations\"", home, StringComparison.Ordinal);
            Assert.DoesNotContain("o-badge", home, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Pending_tab_opens_by_default_with_the_remaining_time_of_each_invitation()
    {
        var gateway = InvitationsGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        using var response = await client.GetAsync("/identity/admin-invitations", Cancellation);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Convites de administrador", body, StringComparison.Ordinal);
        Assert.Matches("<a class=\"o-tabs__item is-active\" href=\"identity/admin-invitations\\?status=PendingApproval\" aria-current=\"page\">Aguardando aprovação</a>", body);
        foreach (var label in new[] { "Aguardando o convidado", "Concluídos", "Recusados", "Expirados" })
        {
            Assert.Contains($">{label}</a>", body, StringComparison.Ordinal);
        }

        Assert.Contains("ahsoka.tano@rebels.test", body, StringComparison.Ordinal);
        Assert.Contains("rex@rebels.test", body, StringComparison.Ordinal);
        Assert.DoesNotContain("hera.syndulla@rebels.test", body, StringComparison.Ordinal);
        Assert.Contains("Solicitado por leia.organa@rebels.test", body, StringComparison.Ordinal);
        Assert.Contains(">Aguardando você</span>", body, StringComparison.Ordinal);
        Assert.Contains(">Aguardando aprovação</span>", body, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(body, "expira em (5h [0-5][0-9]m|6h 00m)"));
        Assert.Contains("Selecione um convite", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decidable_invitation_shows_deadline_bar_password_and_both_decisions()
    {
        using var factory = CreateFactory(InvitationsGateway());
        using var client = await SignedInClientAsync(factory);

        var html = await client.GetStringAsync($"/identity/admin-invitations?status=PendingApproval&id={Ahsoka}", Cancellation);
        var body = WebUtility.HtmlDecode(html);

        Assert.Contains("<h2 id=\"convite-email-selecionado\" class=\"o-detail__title\">ahsoka.tano@rebels.test</h2>", body, StringComparison.Ordinal);
        Assert.Contains(Ahsoka.ToString(), body, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"true\"", body, StringComparison.Ordinal);
        Assert.Contains("@rebels.test", body, StringComparison.Ordinal);
        Assert.Matches("role=\"progressbar\" aria-label=\"Prazo de aprovação consumido\"[^>]*aria-valuenow=\"(7[4-6])\"", body);
        Assert.Matches("<input id=\"decisao-senha\" type=\"password\" autocomplete=\"current-password\"[^>]*value=\"\"", html);
        Assert.Contains(">Recusar</button>", body, StringComparison.Ordinal);
        Assert.Contains("Aprovar convite", body, StringComparison.Ordinal);
        Assert.Contains("Abrir o link do aviso não decide nada.", body, StringComparison.Ordinal);

        // Linha do tempo: criação feita, decisão em curso com o prazo, conclusão futura.
        Assert.Matches("o-timeline__step--done[\\s\\S]*?Convite criado por leia.organa@rebels.test", body);
        Assert.Matches("o-timeline__step--current[\\s\\S]*?Decisão de outro administrador[\\s\\S]*?até \\d{2}/\\d{2}/\\d{4} \\d{2}:\\d{2} UTC", body);
        Assert.Matches("o-timeline__step--future[\\s\\S]*?Convidado conclui o cadastro", body);
    }

    [Fact]
    public async Task Own_or_undesignated_pending_invitation_has_no_decision_buttons()
    {
        using var factory = CreateFactory(InvitationsGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync($"/identity/admin-invitations?id={Rex}", Cancellation));

        Assert.Contains(">rex@rebels.test</h2>", body, StringComparison.Ordinal);
        Assert.DoesNotContain("decisao-senha", body, StringComparison.Ordinal);
        Assert.DoesNotContain(">Recusar</button>", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Aprovar convite", body, StringComparison.Ordinal);
        Assert.Contains("Só um aprovador designado, diferente de quem pediu o convite, pode decidir.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approved_invitation_with_expired_link_is_flagged_while_its_status_stays_approved()
    {
        var gateway = InvitationsGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync($"/identity/admin-invitations?status=Approved&id={Hera}", Cancellation));

        Assert.Contains("aria-current=\"page\">Aguardando o convidado</a>", body, StringComparison.Ordinal);
        Assert.Contains(">Link vencido</span>", body, StringComparison.Ordinal);
        Assert.Contains("vencido em", body, StringComparison.Ordinal);
        Assert.Contains("Link vencido sem conclusão do cadastro", body, StringComparison.Ordinal);
        Assert.Contains("Aprovado por mon.mothma@rebels.test", body, StringComparison.Ordinal);
        Assert.Contains(gateway.Requests, request => request.Query == "?limit=100&status=Approved");
    }

    [Fact]
    public async Task Direct_address_to_an_invitation_of_another_tab_is_found_in_the_full_listing()
    {
        var gateway = InvitationsGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync($"/identity/admin-invitations?id={Kanan}", Cancellation));

        Assert.Contains(">kanan.jarrus@rebels.test</h2>", body, StringComparison.Ordinal);
        Assert.Contains(">Recusado</span>", body, StringComparison.Ordinal);
        Assert.Contains("Recusado por mon.mothma@rebels.test", body, StringComparison.Ordinal);
        Assert.Contains(gateway.Requests, request => request.Path == ListPath && request.Query == "?limit=100");
    }

    [Fact]
    public async Task Unknown_invitation_address_shows_the_not_found_problem()
    {
        using var factory = CreateFactory(InvitationsGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync($"/identity/admin-invitations?id={Guid.NewGuid()}", Cancellation));

        Assert.Contains("Convite não encontrado.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unavailable_gateway_shows_service_unavailable_with_the_trace_id()
    {
        const string traceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var gateway = new FakeAdminGateway { Route = (_, _) => Problem(HttpStatusCode.BadGateway, "Bad Gateway", traceId) };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/admin-invitations", Cancellation));

        Assert.Contains("Serviço indisponível", body, StringComparison.Ordinal);
        Assert.Contains(traceId, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_more_is_offered_while_the_service_reports_more_pages()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.Query.Contains("after=", StringComparison.Ordinal)
                ? Json(new { data = Array.Empty<object>(), hasMore = false })
                : Json(new { data = new[] { Invitation(Ahsoka, "PendingApproval", canDecide: true) }, hasMore = true, nextCursor = "cursor-2" }),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = await client.GetStringAsync("/identity/admin-invitations", Cancellation);

        Assert.Contains("Carregar mais", body, StringComparison.Ordinal);
    }

    // Convites no formato da API de Identity, por filtro de estado: duas pendências (uma decidível por quem está logado),
    // um aprovado com link vencido e um recusado, que só aparece na listagem sem filtro.
    private static FakeAdminGateway InvitationsGateway()
    {
        var now = DateTimeOffset.UtcNow;
        var created = Iso(now.AddHours(-18));
        var expires = Iso(now.AddHours(6));
        var pending = new[]
        {
            Invitation(Ahsoka, "PendingApproval", canDecide: true, createdAt: created, approvalExpiresAt: expires),
            Invitation(Rex, "PendingApproval", canDecide: false, email: "rex@rebels.test", createdAt: created, approvalExpiresAt: expires),
        };
        var approved = WithDecider(Invitation(Hera, "Approved", canDecide: false, decided: true, linkExpiresAt: Iso(now.AddHours(-1)), email: "hera.syndulla@rebels.test"));
        var rejected = WithDecider(Invitation(Kanan, "Rejected", canDecide: false, decided: true, email: "kanan.jarrus@rebels.test"));

        return new FakeAdminGateway
        {
            Route = (request, _) =>
            {
                if (request.RequestUri!.AbsolutePath != ListPath)
                {
                    return null;
                }

                var query = request.RequestUri.Query;
                object[] data = query.Contains("status=PendingApproval", StringComparison.Ordinal) ? pending
                    : query.Contains("status=Approved", StringComparison.Ordinal) ? [approved]
                    : query.Contains("status=", StringComparison.Ordinal) ? []
                    : [.. pending, approved, rejected];
                return Json(new { data, hasMore = false, nextCursor = (string?)null });
            },
        };
    }

    // Decisor com e-mail, para a linha do tempo nomeá-lo.
    private static object WithDecider(object invitation)
    {
        var json = System.Text.Json.JsonSerializer.SerializeToNode(invitation)!;
        json["decidedBy"]!["email"] = "mon.mothma@rebels.test";
        return json;
    }

    private static string Iso(DateTimeOffset instant) => instant.ToString("O", CultureInfo.InvariantCulture);
}
