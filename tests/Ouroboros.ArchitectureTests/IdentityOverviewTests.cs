extern alias backoffice;
using backoffice::Ouroboros.Backoffice.Features.Identity.Components;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Shared;

namespace Ouroboros.ArchitectureTests;

// Cálculos da visão geral de Identity (#152) a partir das listagens: convites dentro do prazo, decidíveis e perto de
// expirar; integradores ativos e desativados na janela de 7 dias; pendências decidíveis do menor prazo para o maior.
// E os formatos fixos de contagem e quantidade usados nos cartões.
public sealed class IdentityOverviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly InvitationPerson Leia = new(Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d"), "leia.organa@rebels.test");

    [Fact]
    public void Invitations_summary_counts_pending_within_deadline_awaiting_me_and_expiring_in_less_than_six_hours()
    {
        AdminInvitation[] pending =
        [
            Invitation("a@rebels.test", Now.AddHours(20), canDecide: true),
            Invitation("b@rebels.test", Now.AddHours(5).AddMinutes(59), canDecide: true),
            Invitation("c@rebels.test", Now.AddHours(6), canDecide: false),
            Invitation("d@rebels.test", Now.AddMinutes(-1), canDecide: false),
        ];

        var summary = IdentityOverview.SummarizeInvitations(pending, Now);

        Assert.Equal(new PendingInvitationsSummary(3, 2, 1), summary);
    }

    [Fact]
    public void Api_clients_summary_counts_active_and_deactivations_of_the_last_seven_days()
    {
        ApiClient[] active = [Client(null), Client(null)];
        ApiClient[] deactivated = [Client(Now.AddDays(-1)), Client(Now.AddDays(-7).AddMinutes(1)), Client(Now.AddDays(-7)), Client(Now.AddDays(-30))];

        var summary = IdentityOverview.SummarizeApiClients(active, deactivated, Now);

        Assert.Equal(new ApiClientsSummary(2, 2), summary);
    }

    [Fact]
    public void Pending_actions_are_the_decidable_invitations_from_the_nearest_deadline()
    {
        var later = Invitation("later@rebels.test", Now.AddHours(20), canDecide: true);
        var sooner = Invitation("sooner@rebels.test", Now.AddHours(2), canDecide: true);
        var others = Invitation("others@rebels.test", Now.AddHours(1), canDecide: false);

        var actions = IdentityOverview.DecidableInvitations([later, others, sooner], Now);

        Assert.Collection(
            actions,
            first =>
            {
                Assert.Equal("Aprovar convite de sooner@rebels.test", first.Text);
                Assert.Equal("Solicitado por leia.organa@rebels.test · você é aprovador designado", first.Context);
                Assert.Equal(sooner.ApprovalExpiresAt, first.Deadline);
                Assert.Equal($"identity/admin-invitations?id={sooner.Id}", first.Href);
                Assert.Equal("Revisar", first.ActionLabel);
            },
            second => Assert.Equal("Aprovar convite de later@rebels.test", second.Text));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(7, "7")]
    [InlineData(12480, "12.480")]
    [InlineData(1234567, "1.234.567")]
    public void Count_uses_a_dot_as_thousands_separator(int value, string expected) =>
        Assert.Equal(expected, DisplayFormat.Count(value));

    [Theory]
    [InlineData(0, "nenhum expira")]
    [InlineData(1, "1 expira")]
    [InlineData(1500, "1.500 expiram")]
    public void Quantity_picks_none_singular_or_plural(int value, string expected) =>
        Assert.Equal(expected, DisplayFormat.Quantity(value, "nenhum expira", "expira", "expiram"));

    private static AdminInvitation Invitation(string email, DateTimeOffset expires, bool canDecide) =>
        new(Guid.CreateVersion7(), email, AdminInvitationStatus.PendingApproval, Leia, expires.AddHours(-24), expires, null, null, null, canDecide);

    private static ApiClient Client(DateTimeOffset? deactivatedAt) =>
        new(Guid.CreateVersion7(), "app", "", deactivatedAt is null, Leia.Id, Now.AddDays(-60), deactivatedAt is null ? null : Leia.Id, deactivatedAt);
}
