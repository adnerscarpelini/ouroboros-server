using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using static Ouroboros.ArchitectureTests.BackofficeTestHost;

namespace Ouroboros.ArchitectureTests;

// Tela de parâmetros de Identity (#135) na pré-renderização do backoffice real, contra um AdminGateway simulado: lista
// agrupada com valor, tipo e revisão, painel do parâmetro escolhido com histórico, máscara dos sensíveis (inclusive no
// estado persistido que vai no HTML) e problemas do gateway. A edição, que acontece no circuito, é verificada em
// ParametersClientTests e ParameterEditTests.
public sealed class BackofficeParametersTests
{
    private const string ListPath = "/api/v1/admin/settings/parameters";
    private const string AuthorId = "0192f3a4-5b6c-7d8e-9f01-23456789a7b0";
    private static readonly string[] Secrets = ["leia.organa@rebels.test", "mon.mothma@rebels.test", "old.approver@rebels.test", "rebels.test"];

    [Fact]
    public async Task Menu_shows_parameters_inside_the_identity_group()
    {
        using var factory = CreateFactory(ParametersGateway());
        using var client = await SignedInClientAsync(factory);

        var home = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));

        Assert.Contains("id=\"menu-identity\"", home, StringComparison.Ordinal);
        Assert.Matches("<a[^>]*href=\"identity/parameters\"[^>]*>[\\s\\S]*?<span>Parâmetros</span>", home);
    }

    [Fact]
    public async Task List_shows_key_value_type_and_revision_grouped_by_prefix()
    {
        var gateway = ParametersGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        using var response = await client.GetAsync("/identity/parameters", Cancellation);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Parâmetros do sistema", body, StringComparison.Ordinal);
        Assert.Contains(">Bloqueio de conta</h2>", body, StringComparison.Ordinal);
        Assert.Contains(">Convites de administrador</h2>", body, StringComparison.Ordinal);
        Assert.True(
            body.IndexOf("Identity:Lockout:MaxFailedAttempts", StringComparison.Ordinal) < body.IndexOf("Convites de administrador", StringComparison.Ordinal),
            "Os grupos seguem a ordem da listagem.");
        Assert.Contains("Identity:Lockout:DurationMinutes", body, StringComparison.Ordinal);
        Assert.Contains("<span class=\"o-chip\">Integer</span>", body, StringComparison.Ordinal);
        Assert.Contains("<span class=\"o-chip\">EmailList</span>", body, StringComparison.Ordinal);
        Assert.Contains("title=\"30\">30</span>", body, StringComparison.Ordinal);
        Assert.Contains("revisão 4", body, StringComparison.Ordinal);
        Assert.Contains("r4", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Carregar mais", body, StringComparison.Ordinal);

        var list = Assert.Single(gateway.Requests, request => request.Path == ListPath);
        Assert.Equal(("GET", "?limit=100", "Bearer access-1"), (list.Method, list.Query, list.Authorization));
    }

    [Fact]
    public async Task Sensitive_values_never_reach_the_list_html_or_the_persisted_state()
    {
        using var factory = CreateFactory(ParametersGateway());
        using var client = await SignedInClientAsync(factory);

        var html = await client.GetStringAsync("/identity/parameters", Cancellation);
        var body = WebUtility.HtmlDecode(html);

        Assert.Equal(2, Regex.Count(body, "valor sensível oculto</span>"));
        Assert.Contains("••••••", body, StringComparison.Ordinal);
        AssertNoSecrets(html);
    }

    [Fact]
    public async Task Load_more_is_offered_while_the_service_reports_more_pages()
    {
        var gateway = ParametersGateway(hasMore: true);
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = await client.GetStringAsync("/identity/parameters", Cancellation);

        Assert.Contains("Carregar mais", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Selected_parameter_shows_detail_form_and_history_with_previous_and_new_values()
    {
        var gateway = ParametersGateway();
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var html = await client.GetStringAsync("/identity/parameters?key=Identity%3ALockout%3ADurationMinutes", Cancellation);
        var body = WebUtility.HtmlDecode(html);

        Assert.Contains("<h2 id=\"parametro-chave\" class=\"o-detail__key o-mono\">Identity:Lockout:DurationMinutes</h2>", body, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"true\"", body, StringComparison.Ordinal);
        Assert.Matches("<input id=\"parametro-valor\"[^>]*name=\"Input.Value\"[^>]*value=\"30\"", html);
        Assert.Matches("<input id=\"parametro-senha\" type=\"password\" autocomplete=\"current-password\"[^>]*value=\"\"", html);
        Assert.Contains("Salva só se a revisão ainda for r4.", body, StringComparison.Ordinal);
        Assert.DoesNotContain(">Sensível</span>", body, StringComparison.Ordinal);

        // Histórico: anterior → novo, autor encurtado e instante em UTC; a criação veio de migration.
        Assert.Matches("<del class=\"o-history__old\">[\\s\\S]*?15</span></del>[\\s\\S]*?<ins class=\"o-history__new\">[\\s\\S]*?30</span></ins>", body);
        Assert.Contains("0192f…a7b0", body, StringComparison.Ordinal);
        Assert.Contains($"title=\"{AuthorId}\"", body, StringComparison.Ordinal);
        Assert.Contains("05/12/2026 09:41 UTC", body, StringComparison.Ordinal);
        Assert.Contains("Criação:", body, StringComparison.Ordinal);
        Assert.Contains("pelo sistema", body, StringComparison.Ordinal);

        var history = Assert.Single(gateway.Requests, request => request.Path.EndsWith("/history", StringComparison.Ordinal));
        Assert.Equal($"{ListPath}/Identity%3ALockout%3ADurationMinutes/history", history.Path);
        Assert.Equal(("?limit=100", "Bearer access-1"), (history.Query, history.Authorization));
    }

    [Fact]
    public async Task Sensitive_parameter_detail_and_history_never_show_values_in_clear_text()
    {
        using var factory = CreateFactory(ParametersGateway());
        using var client = await SignedInClientAsync(factory);

        var html = await client.GetStringAsync("/identity/parameters?key=Identity%3AAdminInvitations%3AApproverEmails", Cancellation);
        var body = WebUtility.HtmlDecode(html);

        Assert.Contains(">Sensível</span>", body, StringComparison.Ordinal);
        Assert.Contains("O valor atual não é exibido. Informe o valor completo.", body, StringComparison.Ordinal);
        Assert.Matches("<del class=\"o-history__old\">[\\s\\S]*?valor sensível oculto", body);
        Assert.Matches("<input id=\"parametro-valor\"[^>]*value=\"\"", html);
        AssertNoSecrets(html);
    }

    [Fact]
    public async Task Unavailable_gateway_shows_service_unavailable_with_the_trace_id()
    {
        const string traceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => Problem(HttpStatusCode.BadGateway, "Bad Gateway", traceId),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        var body = WebUtility.HtmlDecode(await client.GetStringAsync("/identity/parameters", Cancellation));

        Assert.Contains("Serviço indisponível", body, StringComparison.Ordinal);
        Assert.Contains(traceId, body, StringComparison.Ordinal);
        Assert.Contains("role=\"alert\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unauthorized_list_ends_the_session_and_leads_to_login()
    {
        var gateway = new FakeAdminGateway
        {
            Route = (request, _) => Problem(HttpStatusCode.Unauthorized, "Unauthorized", type: "https://tools.ietf.org/html/rfc9110#section-15.5.2"),
        };
        using var factory = CreateFactory(gateway);
        using var client = await SignedInClientAsync(factory);

        using var page = await client.GetAsync("/identity/parameters", Cancellation);
        using var next = await client.GetAsync("/", Cancellation);

        Assert.Equal(HttpStatusCode.Redirect, next.StatusCode);
        Assert.Equal("/login", RedirectPath(next, withQuery: false));
    }

    // Nenhum valor sensível no HTML, nem no estado persistido para o circuito (base64 de JSON nos comentários Blazor).
    private static void AssertNoSecrets(string html)
    {
        var decoded = WebUtility.HtmlDecode(html);
        var states = Regex.Matches(html, "<!--Blazor-Server-Component-State:([A-Za-z0-9+/=]+)-->")
            .Select(match => Encoding.UTF8.GetString(Convert.FromBase64String(match.Groups[1].Value)));
        foreach (var secret in Secrets)
        {
            Assert.DoesNotContain(secret, decoded, StringComparison.Ordinal);
            foreach (var state in states)
            {
                Assert.DoesNotContain(secret, state, StringComparison.Ordinal);
            }
        }
    }

    // Parâmetros e históricos no formato da API de Identity, com valores em texto claro também nos sensíveis: a API só
    // informa a classificação, e quem mascara é o backoffice.
    private static FakeAdminGateway ParametersGateway(bool hasMore = false) => new()
    {
        Route = (request, _) => request.RequestUri!.AbsolutePath switch
        {
            ListPath => Json(new
            {
                data = new object[]
                {
                    Parameter("0192f3a4-0000-7000-8000-000000000001", "Identity:Lockout:MaxFailedAttempts", "5", "Falhas de senha antes do bloqueio", "Integer", false, 2),
                    Parameter("0192f3a4-0000-7000-8000-000000000002", "Identity:Lockout:DurationMinutes", "30", "Duração do bloqueio, em minutos", "Integer", false, 4),
                    Parameter("0192f3a4-0000-7000-8000-000000000003", "Identity:AdminInvitations:AllowedEmailDomain", "rebels.test", "Domínio aceito", "Domain", true, 1),
                    Parameter("0192f3a4-0000-7000-8000-000000000004", "Identity:AdminInvitations:ApproverEmails", "leia.organa@rebels.test,mon.mothma@rebels.test", "Aprovadores designados", "EmailList", true, 3),
                },
                hasMore,
                nextCursor = hasMore ? "cursor-2" : null,
            }),
            $"{ListPath}/Identity%3ALockout%3ADurationMinutes/history" => Json(new
            {
                data = new object[]
                {
                    Revision(4, "15", "30", false, AuthorId, "2026-12-05T09:41:00Z"),
                    Revision(0, null, "15", false, null, "2026-10-25T14:28:48Z"),
                },
                hasMore = false,
                nextCursor = (string?)null,
            }),
            $"{ListPath}/Identity%3AAdminInvitations%3AApproverEmails/history" => Json(new
            {
                data = new object[]
                {
                    Revision(3, "old.approver@rebels.test", "leia.organa@rebels.test,mon.mothma@rebels.test", true, AuthorId, "2026-12-05T09:41:00Z"),
                    Revision(0, null, "old.approver@rebels.test", true, null, "2026-10-25T14:28:48Z"),
                },
                hasMore = false,
                nextCursor = (string?)null,
            }),
            _ => null,
        },
    };

    private static object Parameter(string id, string key, string value, string description, string dataType, bool isSensitive, int revision) => new
    {
        id,
        key,
        value,
        description,
        dataType,
        validationPattern = (string?)null,
        isSensitive,
        revision,
        updatedBy = AuthorId,
        updatedAt = "2026-12-05T09:41:00Z",
    };

    private static object Revision(int revision, string? previousValue, string newValue, bool isSensitive, string? changedBy, string changedAt) => new
    {
        id = $"0192f3a4-1111-7000-8000-00000000000{revision}",
        key = "ignorada",
        revision,
        previousValue,
        newValue,
        previousDescription = previousValue is null ? null : "Descrição",
        newDescription = "Descrição",
        dataType = "Integer",
        validationPattern = (string?)null,
        isSensitive,
        changedBy,
        changedAt,
    };
}
