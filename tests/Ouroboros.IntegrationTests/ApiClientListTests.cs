using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Ouroboros.Identity.Application.Security;
using Ouroboros.Identity.Domain.ApiClients;
using Ouroboros.Identity.Infrastructure.Persistence;

namespace Ouroboros.IntegrationTests;

public sealed class ApiClientListTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private const string Route = ApiClientRegistrationTests.Root;
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // Do mais novo para o mais antigo, como a listagem deve devolver; os de índice ímpar estão desativados.
    private static readonly string[] Newest = ["Cantina", "Frota", "Senado", "Templo", "Aliança"];

    [Fact]
    public async Task Lists_active_and_inactive_newest_first_by_cursor_with_the_single_query_summary()
    {
        var seed = await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);

        var items = new List<JsonElement>();
        var pages = 0;
        string? after = null;
        do
        {
            var page = await PageAsync(admin, Route + "?limit=2" + (after is null ? "" : "&after=" + after));
            pages++;
            Assert.Equal(new[] { "data", "hasMore", "nextCursor" }, page.EnumerateObject().Select(property => property.Name).Order());
            items.AddRange(page.GetProperty("data").EnumerateArray().Select(item => item.Clone()));
            var more = page.GetProperty("hasMore").GetBoolean();
            after = page.GetProperty("nextCursor").GetString();
            Assert.Equal(more, after is not null);
        }
        while (after is not null);

        Assert.Equal(3, pages);
        Assert.Equal(Newest, items.Select(item => item.GetProperty("name").GetString()));
        Assert.Equal([true, false, true, false, true], items.Select(item => item.GetProperty("isActive").GetBoolean()));
        foreach (var item in items)
        {
            Assert.Equal(new[] { "client_id", "createdAt", "createdBy", "deactivatedAt", "deactivatedBy", "description", "isActive", "name" },
                item.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
            Assert.Equal(seed.Actor, item.GetProperty("createdBy").GetGuid());
            // O item é o mesmo resumo da consulta individual.
            var single = await admin.GetFromJsonAsync<JsonElement>(Route + "/" + item.GetProperty("client_id").GetGuid(), Cancellation);
            Assert.True(JsonElement.DeepEquals(single, item), $"Listagem e consulta divergem: {item.GetRawText()} != {single.GetRawText()}");
        }
        Assert.Equal(seed.Actor, items[1].GetProperty("deactivatedBy").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, items[1].GetProperty("deactivatedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("deactivatedBy").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("deactivatedAt").ValueKind);
    }

    [Theory]
    [InlineData("true", new[] { "Cantina", "Senado", "Aliança" })]
    [InlineData("True", new[] { "Cantina", "Senado", "Aliança" })]
    [InlineData("false", new[] { "Frota", "Templo" })]
    public async Task Active_filter_returns_only_the_requested_state(string active, string[] expected)
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);
        var page = await PageAsync(admin, Route + "?active=" + active);
        Assert.Equal(expected, Names(page));
        Assert.False(page.GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Filtered_pages_continue_with_their_own_cursor_only()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);
        var first = await PageAsync(admin, Route + "?active=true&limit=2");
        Assert.Equal(["Cantina", "Senado"], Names(first));
        var cursor = first.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        // O tamanho da página não integra o cursor.
        var second = await PageAsync(admin, Route + "?active=true&limit=100&after=" + cursor);
        Assert.Equal(["Aliança"], Names(second));
        await AssertBadRequestAsync(admin, Route + "?after=" + cursor);
        await AssertBadRequestAsync(admin, Route + "?active=false&after=" + cursor);
    }

    [Fact]
    public async Task Response_never_contains_secret_hash_or_internal_id()
    {
        await ApiClientTestSupport.PrepareAsync(Api.Services);
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);
        using var created = await ApiClientRegistrationTests.RegisterAsync(admin);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var secret = (await created.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("client_secret").GetString()!;
        var hash = OpaqueTokens.Hash(secret);

        using var response = await admin.GetAsync(Route + "?limit=100", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexString(hash), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(hash), text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_'), text, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "secret", "hash", "\"id\"", "externalId" })
        { Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase); }
        var item = Assert.Single(JsonDocument.Parse(text).RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(7, item.GetProperty("client_id").GetGuid().Version);
        Assert.Equal(await QueryScalarAsync<Guid>("SELECT external_id FROM identity.api_clients"), item.GetProperty("client_id").GetGuid());
    }

    [Fact]
    public async Task Anonymous_public_listener_customer_demoted_and_inactive_admin_are_refused()
    {
        var seed = await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Route, Cancellation)).StatusCode);
        // A política padrão desafia chamadas anônimas inclusive em rotas ausentes no listener público.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync(Route, Cancellation)).StatusCode);

        using var customer = api.CreateClient();
        customer.DefaultRequestHeaders.Authorization = new("Bearer", ApiClientTestSupport.Token(seed.Actor, "Customer"));
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(Route, Cancellation)).StatusCode);

        // Mesma recusa da consulta individual: o estado do administrador é relido no proprietário.
        using var former = await AdminInvitationTests.AdminAsync(api, "oi@adnerscarpelini.com");
        Assert.Equal(HttpStatusCode.OK, (await former.GetAsync(Route, Cancellation)).StatusCode);
        await ExecuteAsync("UPDATE identity.users SET role = 'Customer' WHERE email = 'oi@adnerscarpelini.com'");
        Assert.Equal(HttpStatusCode.Forbidden, (await former.GetAsync(Route, Cancellation)).StatusCode);

        using var inactive = await AdminInvitationTests.AdminAsync(api);
        await ExecuteAsync("UPDATE identity.users SET is_active = false WHERE email = 'admin@adnerscarpelini.com'");
        using var refused = await inactive.GetAsync(Route, Cancellation);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.DoesNotContain("Cantina", await refused.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=-1")]
    [InlineData("?limit=abc")]
    [InlineData("?after=")]
    [InlineData("?after=invalid")]
    [InlineData("?after=eyJ2ZXJzaW9uIjoxfQ")]
    [InlineData("?active=")]
    [InlineData("?active=yes")]
    [InlineData("?active=1")]
    public async Task Invalid_limit_cursor_or_filter_returns_problem_details(string query)
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);
        await AssertBadRequestAsync(admin, Route + query);
    }

    [Fact]
    public async Task Empty_listing_and_limit_bounds_one_and_hundred_are_accepted()
    {
        await ApiClientTestSupport.PrepareAsync(Api.Services);
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);
        var empty = await PageAsync(admin, Route);
        Assert.Empty(Names(empty));
        Assert.False(empty.GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("nextCursor").ValueKind);

        // 101 cadastros: o padrão devolve 50 e o máximo devolve 100 com continuação.
        await AddAsync([.. Enumerable.Range(1, 101).Select(index => NewClient("Integrador " + index, Guid.CreateVersion7()))]);
        Assert.Equal(50, Names(await PageAsync(admin, Route)).Length);
        var one = await PageAsync(admin, Route + "?limit=1");
        Assert.Single(Names(one));
        Assert.True(one.GetProperty("hasMore").GetBoolean());
        var hundred = await PageAsync(admin, Route + "?limit=100");
        Assert.Equal(100, Names(hundred).Length);
        Assert.True(hundred.GetProperty("hasMore").GetBoolean());
        var last = await PageAsync(admin, Route + "?limit=100&after=" + hundred.GetProperty("nextCursor").GetString());
        Assert.Single(Names(last));
        Assert.False(last.GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task Clients_created_at_the_same_instant_are_paged_without_gaps_or_repeats()
    {
        await SeedAsync();
        await ExecuteAsync("UPDATE identity.api_clients SET created_at = '2026-01-01T00:00:00Z'");
        var expected = (await QueryScalarAsync<string>(
            "SELECT string_agg(external_id::text, ',' ORDER BY external_id DESC) FROM identity.api_clients"))!.Split(',');
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);

        var ids = new List<string>();
        string? after = null;
        do
        {
            var page = await PageAsync(admin, Route + "?limit=2" + (after is null ? "" : "&after=" + after));
            ids.AddRange(page.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("client_id").GetGuid().ToString()));
            after = page.GetProperty("nextCursor").GetString();
        }
        while (after is not null);

        Assert.Equal(expected, ids);
    }

    [Fact]
    public async Task Cursor_of_another_listing_or_forged_without_creation_instant_is_rejected()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var admin = await AdminInvitationTests.AdminAsync(api);

        var parameters = await PageAsync(admin, "/api/v1/admin/settings/parameters?limit=1");
        var parameterCursor = parameters.GetProperty("nextCursor").GetString();
        Assert.NotNull(parameterCursor);
        await AssertBadRequestAsync(admin, Route + "?after=" + parameterCursor);

        var clients = await PageAsync(admin, Route + "?limit=1");
        var clientCursor = clients.GetProperty("nextCursor").GetString();
        Assert.NotNull(clientCursor);
        await AssertBadRequestAsync(admin, "/api/v1/admin/settings/parameters?after=" + clientCursor);
        await AssertBadRequestAsync(admin, "/api/v1/admin/identity/admin-invitations?after=" + clientCursor);

        const string scope = "identity:api-clients:v1:created-at-desc:id-desc:all";
        var position = Guid.CreateVersion7();
        await AssertBadRequestAsync(admin, Route + "?after=" + Forge(new { Version = 1, Scope = scope, Position = position }));
        await AssertBadRequestAsync(admin, Route + "?after="
            + Forge(new { Version = 1, Scope = scope, Position = position, ChangedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(-3)) }));
        // O mesmo formato com instante em UTC é aceito: o cursor não é autorização, só posição.
        await PageAsync(admin, Route + "?after=" + Forge(new { Version = 1, Scope = scope, Position = position, ChangedAt = DateTimeOffset.UtcNow }));

        static string Forge(object cursor) => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(cursor))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private sealed record Seed(Guid Actor);

    private async Task<Seed> SeedAsync()
    {
        var actor = await ApiClientTestSupport.PrepareAsync(Api.Services);
        var clients = Newest.Select(name => NewClient(name, actor)).ToArray();
        for (var index = 1; index < clients.Length; index += 2)
        { clients[index].Deactivate(actor, DateTimeOffset.UtcNow); }
        await AddAsync(clients);
        for (var index = 0; index < Newest.Length; index++)
        {
            await ExecuteAsync($"UPDATE identity.api_clients SET created_at = now() - interval '{index + 1} minutes' WHERE name = '{Newest[index]}'");
        }
        return new(actor);
    }

    private static ApiClient NewClient(string name, Guid actor) =>
        ApiClient.Create(name, "Integração de teste", RandomNumberGenerator.GetBytes(32), actor);

    private async Task AddAsync(ApiClient[] clients)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.ApiClients.AddRange(clients);
        await db.SaveChangesAsync(Cancellation);
    }

    private static string?[] Names(JsonElement page) =>
        [.. page.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("name").GetString())];

    private static async Task<JsonElement> PageAsync(HttpClient client, string uri)
    {
        using var response = await client.GetAsync(uri, Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).Clone();
    }

    private static async Task AssertBadRequestAsync(HttpClient client, string uri)
    {
        using var response = await client.GetAsync(uri, Cancellation);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(400, (await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("status").GetInt32());
    }
}
