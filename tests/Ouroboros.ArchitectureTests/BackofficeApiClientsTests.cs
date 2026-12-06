using System.Net;
using System.Text.RegularExpressions;
using static Ouroboros.ArchitectureTests.ApiClientsClientTests;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Tela de integradores (#139) na pré-renderização do backoffice real, contra um AdminGateway simulado: item no menu,
// tabela com nome, descrição, client_id, estado e criação, contagem da página carregada, ação só nos ativos, painel
// "Como funciona", "Carregar mais" e problemas do gateway. Cadastro, secret e desativação, que acontecem no circuito,
// são verificados em ApiClientsClientTests e ApiClientDisplayTests, e no sandbox.
public sealed class BackofficeApiClientsTests
{
    private const string ListPath = "/api/v1/admin/identity/api-clients";
    private static readonly Guid Mobile = Guid.Parse("0192e0b4-0000-7000-8000-00000000c1d7");
    private static readonly Guid Erp = Guid.Parse("0192f9c0-0000-7000-8000-000000007a0b");

    [Fact]
    public async Task Menu_lists_api_clients_in_the_identity_group_after_invitations()
    {
        using var factory = CreateFactory(ApiClientsGateway());
        using var client = await SignedInClientAsync(factory);

        var home = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Matches("href=\"identity/admin-invitations\"[\\s\\S]*?href=\"identity/api-clients\"[^>]*>[\\s\\S]*?<span>Integradores</span>[\\s\\S]*?href=\"identity/parameters\"", home);
    }

    [Fact]
    public async Task Table_shows_name_description_client_id_state_and_creation_of_each_api_client()
    {
        var gateway = ApiClientsGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        using var response = await client.GetAsync("/identity/api-clients", Cancellation);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(gateway.Requests, request => request.Path == ListPath && request.Query == "?limit=100");
        Assert.Contains("<h1 class=\"o-page-header__title\">Integradores</h1>", body, StringComparison.Ordinal);
        Assert.Contains("<a href=\"identity/api-clients\" class=\"o-sidenav__item is-active\" aria-current=\"page\">", body, StringComparison.Ordinal);
        foreach (var header in new[] { "Integrador", "client_id", "Estado", "Criado" })
        {
            Assert.Contains($"<th scope=\"col\">{header}</th>", body, StringComparison.Ordinal);
        }

        Assert.Contains("<span class=\"o-table__name\">app-mobile</span>", body, StringComparison.Ordinal);
        Assert.Contains("<span class=\"o-table__sub\">Aplicativo do cliente</span>", body, StringComparison.Ordinal);
        Assert.Contains($"title=\"{Mobile}\"", body, StringComparison.Ordinal);
        Assert.Contains("0192e…c1d7", body, StringComparison.Ordinal);
        Assert.Contains(">13/11/2026 09:30 UTC</time>", body, StringComparison.Ordinal);
        Assert.Contains(">Ativo</span>", body, StringComparison.Ordinal);
        Assert.Contains("Sem descrição", body, StringComparison.Ordinal);
        Assert.Contains(">Desativado</span>", body, StringComparison.Ordinal);
        Assert.Contains("1 ativo · 1 desativado", body, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"Filtrar por nome ou client_id\"", body, StringComparison.Ordinal);
        Assert.Contains("Como funciona", body, StringComparison.Ordinal);
        Assert.Contains("Novo integrador", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_active_api_clients_offer_deactivation()
    {
        using var factory = CreateFactory(ApiClientsGateway());
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/api-clients", Cancellation));

        Assert.Single(Regex.Matches(body, "aria-label=\"Desativar [^\"]+\""));
        Assert.Contains("aria-label=\"Desativar app-mobile\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Desativar erp-legado\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prerendered_page_never_carries_a_secret_field()
    {
        using var factory = CreateFactory(ApiClientsGateway());
        using var client = await SignedInClientAsync(factory);

        var body = await client.GetStringAsync("/identity/api-clients", Cancellation);

        Assert.DoesNotContain("client_secret", body, StringComparison.Ordinal);
        Assert.DoesNotContain("o-secret__value", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_listing_says_there_is_no_api_client()
    {
        var gateway = new FakeAdminGateway { Route = (_, _) => Json(new { data = Array.Empty<object>(), hasMore = false }) };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = await client.GetStringAsync("/identity/api-clients", Cancellation);

        Assert.Contains("Nenhum integrador cadastrado.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_more_is_offered_and_the_summary_refers_to_the_loaded_page_while_there_are_more_pages()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.AbsolutePath == ListPath
                ? Json(new { data = new[] { ApiClientJson(Mobile, "app-mobile") }, hasMore = true, nextCursor = "cursor-2" })
                : Json(new { data = Array.Empty<object>(), hasMore = false }),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/api-clients", Cancellation));

        Assert.Contains("Carregar mais", body, StringComparison.Ordinal);
        Assert.Contains("1 ativo · 0 desativados carregados", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unavailable_gateway_shows_service_unavailable_with_the_trace_id()
    {
        const string traceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.AbsolutePath == ListPath ? Problem(HttpStatusCode.BadGateway, "Bad Gateway", traceId) : null,
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/api-clients", Cancellation));

        Assert.Contains("Serviço indisponível", body, StringComparison.Ordinal);
        Assert.Contains(traceId, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_refusal_of_the_listing_is_shown_as_returned()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => request.RequestUri!.AbsolutePath == ListPath ? Problem(HttpStatusCode.Forbidden, "Ação não permitida.") : null,
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/api-clients", Cancellation));

        Assert.Contains("Ação não permitida.", body, StringComparison.Ordinal);
    }

    // Um integrador ativo com descrição e um desativado sem descrição, no formato da API de Identity. As demais rotas de
    // tela (contador de convites) respondem lista vazia.
    private static FakeAdminGateway ApiClientsGateway() => new()
    {
        Route = (request, _) => request.RequestUri!.AbsolutePath == ListPath
            ? Json(new
            {
                data = new[]
                {
                    ApiClientJson(Mobile, "app-mobile", description: "Aplicativo do cliente", createdAt: "2026-11-13T09:30:00+00:00"),
                    ApiClientJson(Erp, "erp-legado", active: false),
                },
                hasMore = false,
                nextCursor = (string?)null,
            })
            : Json(new { data = Array.Empty<object>(), hasMore = false }),
    };
}
