using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Ouroboros.Identity.Application.Security;
using Ouroboros.Identity.Domain.Administrators;
using Ouroboros.Identity.Domain.Users;
using Ouroboros.Identity.Infrastructure.Persistence;

namespace Ouroboros.IntegrationTests;

public sealed class AdminInvitationListTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private const string Route = "/api/v1/admin/identity/admin-invitations";
    private const string Password = AdminInvitationTests.Password;
    private const string Requester = "admin@adnerscarpelini.com";
    private const string Approver = "oi@adnerscarpelini.com";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // Do mais novo para o mais antigo, como a listagem deve devolver.
    private static readonly string[] Newest =
    [
        "pendente@adnerscarpelini.com", "vencido@adnerscarpelini.com", "aprovado@adnerscarpelini.com", "recusado@adnerscarpelini.com",
        "concluido@adnerscarpelini.com", "expirado@adnerscarpelini.com", "outro@adnerscarpelini.com",
    ];

    [Fact]
    public async Task Lists_every_state_newest_first_by_cursor_with_overdue_pending_read_as_expired_without_writes()
    {
        var seed = await SeedAsync();
        var before = await QueryScalarAsync<string>("SELECT state || ' ' || updated_at::text FROM identity.admin_invitations WHERE email = 'vencido@adnerscarpelini.com'");
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);

        var items = new List<JsonElement>();
        var pages = 0;
        string? after = null;
        do
        {
            var page = await PageAsync(client, Route + "?limit=3" + (after is null ? "" : "&after=" + after));
            pages++;
            Assert.Equal(new[] { "data", "hasMore", "nextCursor" }, page.EnumerateObject().Select(property => property.Name).Order());
            items.AddRange(page.GetProperty("data").EnumerateArray().Select(item => item.Clone()));
            var more = page.GetProperty("hasMore").GetBoolean();
            after = page.GetProperty("nextCursor").GetString();
            Assert.Equal(more, after is not null);
        }
        while (after is not null);

        Assert.Equal(3, pages);
        Assert.Equal(Newest, items.Select(item => item.GetProperty("email").GetString()));
        Assert.Equal(["PendingApproval", "Expired", "Approved", "Rejected", "Completed", "Expired", "PendingApproval"],
            items.Select(item => item.GetProperty("status").GetString()));
        Assert.Equal(before, await QueryScalarAsync<string>("SELECT state || ' ' || updated_at::text FROM identity.admin_invitations WHERE email = 'vencido@adnerscarpelini.com'"));
        Assert.Equal(PendingApprovalStoredCount, await QueryScalarAsync<long>("SELECT count(*) FROM identity.admin_invitations WHERE state = 'PendingApproval'"));

        var approved = items[2];
        Assert.Equal(await QueryScalarAsync<Guid>("SELECT external_id FROM identity.admin_invitations WHERE email = 'aprovado@adnerscarpelini.com'"),
            approved.GetProperty("id").GetGuid());
        Assert.Equal(new[] { "approvalExpiresAt", "canDecide", "createdAt", "decidedAt", "decidedBy", "email", "id", "linkExpiresAt", "requestedBy", "status" },
            approved.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(seed.RequesterId, approved.GetProperty("requestedBy").GetProperty("id").GetGuid());
        Assert.Equal(Requester, approved.GetProperty("requestedBy").GetProperty("email").GetString());
        Assert.Equal(seed.ApproverId, approved.GetProperty("decidedBy").GetProperty("id").GetGuid());
        Assert.Equal(Approver, approved.GetProperty("decidedBy").GetProperty("email").GetString());
        Assert.NotEqual(JsonValueKind.Null, approved.GetProperty("decidedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, approved.GetProperty("linkExpiresAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("decidedBy").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("decidedAt").ValueKind);
        // Conclusão de convite único: aprovada sem decisor.
        Assert.Equal(JsonValueKind.Null, items[4].GetProperty("decidedBy").ValueKind);
    }

    [Fact]
    public async Task Response_never_contains_token_hash_or_internal_id()
    {
        var seed = await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);
        using var response = await client.GetAsync(Route + "?limit=100", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.DoesNotContain(Convert.ToHexString(seed.TokenHash), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(seed.TokenHash), text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(seed.TokenHash).TrimEnd('=').Replace('+', '-').Replace('/', '_'), text, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "\"token", "\"tokenHash", "\"tokenExpiresAt", "\"invitedBy", "\"state" })
        { Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase); }
        var items = JsonDocument.Parse(text).RootElement.GetProperty("data").EnumerateArray().ToArray();
        var internalIds = await InternalIdsAsync();
        Assert.All(items, item =>
        {
            Assert.Equal(JsonValueKind.String, item.GetProperty("id").ValueKind);
            Assert.Equal(7, item.GetProperty("id").GetGuid().Version);
        });
        Assert.All(internalIds, id => Assert.DoesNotContain("\"id\":" + id, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PendingApproval", new[] { "pendente@adnerscarpelini.com", "outro@adnerscarpelini.com" })]
    [InlineData("pendingapproval", new[] { "pendente@adnerscarpelini.com", "outro@adnerscarpelini.com" })]
    [InlineData("Expired", new[] { "vencido@adnerscarpelini.com", "expirado@adnerscarpelini.com" })]
    [InlineData("Approved", new[] { "aprovado@adnerscarpelini.com" })]
    [InlineData("Rejected", new[] { "recusado@adnerscarpelini.com" })]
    [InlineData("Completed", new[] { "concluido@adnerscarpelini.com" })]
    public async Task Status_filter_uses_the_effective_state(string status, string[] expected)
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);
        var page = await PageAsync(client, Route + "?status=" + status);
        var data = page.GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(expected, data.Select(item => item.GetProperty("email").GetString()));
        Assert.All(data, item => Assert.Equal(status, item.GetProperty("status").GetString(), ignoreCase: true));
        Assert.False(page.GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task Filtered_pages_continue_with_their_own_cursor_only()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);
        var first = await PageAsync(client, Route + "?status=Expired&limit=1");
        var cursor = first.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        var second = await PageAsync(client, Route + "?status=Expired&limit=1&after=" + cursor);
        Assert.Equal("expirado@adnerscarpelini.com", second.GetProperty("data")[0].GetProperty("email").GetString());
        Assert.False(second.GetProperty("hasMore").GetBoolean());
        await AssertBadRequestAsync(client, Route + "?after=" + cursor);
        await AssertBadRequestAsync(client, Route + "?status=Approved&after=" + cursor);
    }

    [Fact]
    public async Task CanDecide_is_true_only_for_designated_approver_on_open_invitation_of_someone_else()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);

        using (var approver = await AdminInvitationTests.AdminAsync(api, Approver))
        { Assert.Equal(["pendente@adnerscarpelini.com"], await DecidableAsync(approver)); }
        using (var requester = await AdminInvitationTests.AdminAsync(api, Requester))
        { Assert.Empty(await DecidableAsync(requester)); }

        // Os dois designados: cada um decide só o convite do outro, nunca o próprio.
        await ExecuteAsync($"UPDATE identity.parameters SET value = '{Requester},{Approver}' WHERE key = 'Identity:AdminInvitations:ApproverEmails'");
        using (var requester = await AdminInvitationTests.AdminAsync(api, Requester))
        { Assert.Equal(["outro@adnerscarpelini.com"], await DecidableAsync(requester)); }
        using (var approver = await AdminInvitationTests.AdminAsync(api, Approver))
        { Assert.Equal(["pendente@adnerscarpelini.com"], await DecidableAsync(approver)); }
    }

    [Fact]
    public async Task Anonymous_public_listener_customer_and_former_admin_are_refused()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Route, Cancellation)).StatusCode);
        // A política padrão desafia chamadas anônimas inclusive em rotas ausentes no listener público.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync(Route, Cancellation)).StatusCode);

        using var customer = api.CreateClient();
        customer.DefaultRequestHeaders.Authorization = new("Bearer", CustomerAdminAudienceToken(Guid.CreateVersion7()));
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(Route, Cancellation)).StatusCode);

        using var former = await AdminInvitationTests.AdminAsync(api, Approver);
        Assert.Equal(HttpStatusCode.OK, (await former.GetAsync(Route, Cancellation)).StatusCode);
        await ExecuteAsync($"UPDATE identity.users SET role = 'Customer' WHERE email = '{Approver}'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await former.GetAsync(Route, Cancellation)).StatusCode);
        using var inactive = await AdminInvitationTests.AdminAsync(api, Requester);
        await ExecuteAsync($"UPDATE identity.users SET is_active = false WHERE email = '{Requester}'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await inactive.GetAsync(Route, Cancellation)).StatusCode);
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=-1")]
    [InlineData("?limit=abc")]
    [InlineData("?after=")]
    [InlineData("?after=invalid")]
    [InlineData("?after=eyJ2ZXJzaW9uIjoxfQ")]
    [InlineData("?status=")]
    [InlineData("?status=Unknown")]
    [InlineData("?status=1")]
    public async Task Invalid_limit_cursor_or_status_returns_problem_details(string query)
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);
        await AssertBadRequestAsync(client, Route + query);
    }

    [Fact]
    public async Task Limit_bounds_one_and_hundred_are_accepted()
    {
        await SeedAsync();
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);
        var one = await PageAsync(client, Route + "?limit=1");
        Assert.Single(one.GetProperty("data").EnumerateArray());
        Assert.True(one.GetProperty("hasMore").GetBoolean());
        var hundred = await PageAsync(client, Route + "?limit=100");
        Assert.Equal(Newest.Length, hundred.GetProperty("data").GetArrayLength());
        Assert.False(hundred.GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, hundred.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Invitations_created_at_the_same_instant_are_paged_without_gaps_or_repeats()
    {
        await SeedAsync();
        await ExecuteAsync("UPDATE identity.admin_invitations SET created_at = '2026-01-01T00:00:00Z'");
        var expected = (await QueryScalarAsync<string>(
            "SELECT string_agg(external_id::text, ',' ORDER BY external_id DESC) FROM identity.admin_invitations"))!.Split(',');
        await using var api = new BackofficeIntegrationApiFactory(ConnectionString);
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);

        var ids = new List<string>();
        string? after = null;
        do
        {
            var page = await PageAsync(client, Route + "?limit=2" + (after is null ? "" : "&after=" + after));
            ids.AddRange(page.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("id").GetGuid().ToString()));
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
        using var client = await AdminInvitationTests.AdminAsync(api, Requester);

        var parameters = await PageAsync(client, "/api/v1/admin/settings/parameters?limit=1");
        var parameterCursor = parameters.GetProperty("nextCursor").GetString();
        Assert.NotNull(parameterCursor);
        await AssertBadRequestAsync(client, Route + "?after=" + parameterCursor);

        var invitations = await PageAsync(client, Route + "?limit=1");
        var invitationCursor = invitations.GetProperty("nextCursor").GetString();
        Assert.NotNull(invitationCursor);
        await AssertBadRequestAsync(client, "/api/v1/admin/settings/parameters?after=" + invitationCursor);

        const string scope = "identity:admin-invitations:v1:created-at-desc:id-desc:all";
        var position = Guid.CreateVersion7();
        await AssertBadRequestAsync(client, Route + "?after=" + Forge(new { Version = 1, Scope = scope, Position = position }));
        await AssertBadRequestAsync(client, Route + "?after="
            + Forge(new { Version = 1, Scope = scope, Position = position, ChangedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(-3)) }));
        // O mesmo formato com instante em UTC é aceito: o cursor não é autorização, só posição.
        await PageAsync(client, Route + "?after=" + Forge(new { Version = 1, Scope = scope, Position = position, ChangedAt = DateTimeOffset.UtcNow }));

        static string Forge(object cursor) => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(cursor))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // Três registros ficam PendingApproval no banco: o pendente, o vencido (lido como Expired) e o do outro solicitante.
    private const long PendingApprovalStoredCount = 3;

    private sealed record Seed(Guid RequesterId, Guid ApproverId, byte[] TokenHash);

    private async Task<Seed> SeedAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(Password);
        var requester = User.Create(Requester, hash, UserRole.Admin);
        var approver = User.Create(Approver, hash, UserRole.Admin);
        db.Users.AddRange(requester, approver);
        await db.SaveChangesAsync(Cancellation);

        var now = DateTimeOffset.UtcNow;
        var tokenHash = RandomNumberGenerator.GetBytes(32);
        AdminInvitation Invite(string email, Guid by) => AdminInvitation.Create(email, by, now);
        var approved = Invite(Newest[2], requester.ExternalId);
        approved.Approve(tokenHash, now.AddHours(24), approver.ExternalId, now);
        var rejected = Invite(Newest[3], requester.ExternalId);
        rejected.Reject(approver.ExternalId, now);
        var completed = Invite(Newest[4], requester.ExternalId);
        completed.Approve(RandomNumberGenerator.GetBytes(32), now.AddHours(24), null, now);
        completed.Complete(now);
        var expired = Invite(Newest[5], requester.ExternalId);
        expired.Expire();
        db.AdminInvitations.AddRange(Invite(Newest[0], requester.ExternalId), Invite(Newest[1], requester.ExternalId), approved, rejected,
            completed, expired, Invite(Newest[6], approver.ExternalId));
        await db.SaveChangesAsync(Cancellation);

        for (var index = 0; index < Newest.Length; index++)
        {
            await ExecuteAsync($"UPDATE identity.admin_invitations SET created_at = now() - interval '{index + 1} minutes' WHERE email = '{Newest[index]}'");
        }
        await ExecuteAsync("UPDATE identity.admin_invitations SET approval_expires_at = now() - interval '1 second' WHERE email = 'vencido@adnerscarpelini.com'");
        return new(requester.ExternalId, approver.ExternalId, tokenHash);
    }

    private async Task<long[]> InternalIdsAsync()
    {
        var ids = new List<long>();
        for (var index = 0; index < Newest.Length; index++)
        { ids.Add(await QueryScalarAsync<long>($"SELECT id FROM identity.admin_invitations WHERE email = '{Newest[index]}'")); }
        return [.. ids];
    }

    private static async Task<string?[]> DecidableAsync(HttpClient client)
    {
        var page = await PageAsync(client, Route + "?limit=100");
        return [.. page.GetProperty("data").EnumerateArray().Where(item => item.GetProperty("canDecide").GetBoolean())
            .Select(item => item.GetProperty("email").GetString())];
    }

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

    private static string CustomerAdminAudienceToken(Guid subject) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = "ouroboros",
        Audience = "ouroboros-backoffice",
        Expires = DateTime.UtcNow.AddMinutes(5),
        Subject = new ClaimsIdentity([new Claim("sub", subject.ToString()), new Claim("role", "Customer"),
            new Claim("principal_type", "user"), new Claim("sid", Guid.CreateVersion7().ToString())]),
        SigningCredentials = new SigningCredentials(TestSigningKeys.Key, SecurityAlgorithms.RsaSha256),
    });
}
