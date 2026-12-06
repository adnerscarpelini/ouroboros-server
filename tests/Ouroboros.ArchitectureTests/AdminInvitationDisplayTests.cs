extern alias backoffice;
using backoffice::Ouroboros.Backoffice.Features.Identity.Components;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.ArchitectureTests;

// Apresentação e estado dos formulários da tela de convites (#137): prazo restante e barra de tempo, selo do link
// vencido num convite ainda Approved, linha do tempo por estado, aba pela URL e senha fora do estado a cada tentativa.
public sealed class AdminInvitationDisplayTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly InvitationPerson Leia = new(Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d"), "leia.organa@rebels.test");

    [Theory]
    [InlineData(5 * 60 + 42, "5h 42m")]
    [InlineData(60, "1h 00m")]
    [InlineData(24 * 60, "24h 00m")]
    [InlineData(24 * 60 + 1, "1d 0h")]
    [InlineData(38, "38 min")]
    [InlineData(2 * 24 * 60 + 4 * 60, "2d 4h")]
    [InlineData(0, "vencido")]
    [InlineData(-5, "vencido")]
    public void Remaining_time_has_a_fixed_short_format(int minutes, string expected) =>
        Assert.Equal(expected, InvitationDisplay.Remaining(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Remaining_time_rounds_partial_minutes_up()
    {
        Assert.Equal("1 min", InvitationDisplay.Remaining(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Pending_deadline_is_the_approval_window_with_the_elapsed_fraction()
    {
        var now = Created.AddHours(18);

        var deadline = InvitationDisplay.DeadlineOf(Invitation(AdminInvitationStatus.PendingApproval), now)!;

        Assert.Equal((TimeSpan.FromHours(6), 75, false), (deadline.Remaining, deadline.ElapsedPercent, deadline.IsOver));
    }

    [Fact]
    public void Deadline_bar_is_full_once_the_window_is_over()
    {
        var deadline = InvitationDisplay.DeadlineOf(Invitation(AdminInvitationStatus.PendingApproval), Created.AddHours(30))!;

        Assert.Equal((100, true), (deadline.ElapsedPercent, deadline.IsOver));
    }

    [Fact]
    public void Approved_invitation_with_an_expired_link_stays_approved_but_is_flagged()
    {
        var approved = Invitation(AdminInvitationStatus.Approved) with
        {
            DecidedBy = Leia,
            DecidedAt = Created.AddHours(1),
            LinkExpiresAt = Created.AddHours(25),
        };

        Assert.Equal(new InvitationBadge("Link enviado", BadgeTone.Neutral), InvitationDisplay.Badge(approved, Created.AddHours(2)));
        Assert.Equal(new InvitationBadge("Link vencido", BadgeTone.Warning), InvitationDisplay.Badge(approved, Created.AddHours(25)));
        Assert.True(InvitationDisplay.DeadlineOf(approved, Created.AddHours(26))!.IsOver);
        Assert.Equal(
            ["Convite criado por leia.organa@rebels.test", "Aprovado por leia.organa@rebels.test", "Link vencido sem conclusão do cadastro"],
            InvitationDisplay.Timeline(approved, Created.AddHours(26)).Select(step => step.Text));
    }

    [Fact]
    public void Badge_tells_the_admin_which_pending_invitations_wait_for_them()
    {
        var pending = Invitation(AdminInvitationStatus.PendingApproval);

        Assert.Equal("Aguardando você", InvitationDisplay.Badge(pending with { CanDecide = true }, Created).Text);
        Assert.Equal("Aguardando aprovação", InvitationDisplay.Badge(pending, Created).Text);
    }

    [Fact]
    public void Pending_timeline_has_the_decision_in_progress_and_the_completion_ahead()
    {
        var steps = InvitationDisplay.Timeline(Invitation(AdminInvitationStatus.PendingApproval), Created.AddHours(1));

        Assert.Equal(
            [
                new TimelineStep("Convite criado por leia.organa@rebels.test", Created, StepState.Done),
                new TimelineStep("Decisão de outro administrador", null, StepState.Current, "até 06/12/2026 09:00 UTC"),
                new TimelineStep("Convidado conclui o cadastro", null, StepState.Future),
            ],
            steps);
    }

    // Estados como texto: os tipos do backoffice são internos e não podem ser parâmetros de um teste público.
    [Theory]
    [InlineData("Rejected", "Recusado por leia.organa@rebels.test", "Failed")]
    [InlineData("Expired", "Prazo de aprovação vencido sem decisão", "Failed")]
    [InlineData("Completed", "Convidado concluiu o cadastro", "Done")]
    public void Timeline_ends_with_the_outcome_of_the_invitation(string statusName, string last, string stateName)
    {
        var status = Enum.Parse<AdminInvitationStatus>(statusName);
        var state = Enum.Parse<StepState>(stateName);
        var invitation = Invitation(status) with
        {
            DecidedBy = status == AdminInvitationStatus.Expired ? null : Leia,
            DecidedAt = status == AdminInvitationStatus.Expired ? null : Created.AddHours(1),
        };

        var step = InvitationDisplay.Timeline(invitation, Created.AddHours(30))[^1];

        Assert.Equal((last, state), (step.Text, step.State));
    }

    [Fact]
    public void Invitation_without_decider_was_approved_automatically()
    {
        var approved = Invitation(AdminInvitationStatus.Approved) with { LinkExpiresAt = Created.AddHours(24) };

        Assert.Equal("Aprovado automaticamente (único administrador)", InvitationDisplay.Timeline(approved, Created)[1].Text);
    }

    [Theory]
    [InlineData(null, "PendingApproval")]
    [InlineData("approved", "Approved")]
    [InlineData("Expired", "Expired")]
    [InlineData("1", "PendingApproval")]
    [InlineData("Foo", "PendingApproval")]
    public void Tab_comes_from_the_status_in_the_url(string? status, string expected) =>
        Assert.Equal(expected, InvitationDisplay.TabOf(status).ToString());

    [Fact]
    public void Person_without_email_is_shown_by_the_short_external_id()
    {
        Assert.Equal("0193b…9c0d", InvitationDisplay.Person(Leia with { Email = null }));
        Assert.Equal("@rebels.test", InvitationDisplay.Domain("ahsoka.tano@rebels.test"));
    }

    [Fact]
    public void Decision_sends_the_password_once_and_clears_it_from_the_state()
    {
        var decision = new InvitationDecision(Invitation(AdminInvitationStatus.PendingApproval) with { CanDecide = true });
        decision.Input.CurrentPassword = "senha-atual";

        var request = decision.Begin(approve: false);

        Assert.Equal(new DecisionRequest(decision.Invitation.Id, false, "senha-atual"), request);
        Assert.Equal("", decision.Input.CurrentPassword);
        Assert.True(decision.IsSending);
        Assert.DoesNotContain("senha-atual", request.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Refused_decision_shows_the_problem_with_the_invitation_read_again()
    {
        var decision = new InvitationDecision(Invitation(AdminInvitationStatus.PendingApproval) with { CanDecide = true });
        decision.Begin(approve: true);
        var problem = new GatewayProblem(409, "Convite já decidido.", null, false);
        var current = decision.Invitation with { Status = AdminInvitationStatus.Approved, CanDecide = false, DecidedBy = Leia };

        decision.Refused(problem, current);

        Assert.Equal((problem, current, false), (decision.Problem, decision.Invitation, decision.IsSending));
    }

    [Fact]
    public void Refused_decision_without_a_new_reading_keeps_the_invitation()
    {
        var original = Invitation(AdminInvitationStatus.PendingApproval) with { CanDecide = true };
        var decision = new InvitationDecision(original);
        decision.Begin(approve: true);

        decision.Refused(GatewayProblem.Unavailable(), null);

        Assert.Same(original, decision.Invitation);
    }

    [Fact]
    public void New_invitation_keeps_the_email_and_clears_the_password_on_refusal()
    {
        var form = new NewInvitation();
        form.Input.Email = "  rex@imperio.test ";
        form.Input.CurrentPassword = "senha-atual";

        var request = form.Begin();
        form.Refused(new GatewayProblem(400, "Convite inválido.", null, false));

        Assert.Equal(new InviteRequest("rex@imperio.test", "senha-atual"), request);
        Assert.DoesNotContain("senha-atual", request.ToString(), StringComparison.Ordinal);
        Assert.Equal(("  rex@imperio.test ", "", false), (form.Input.Email, form.Input.CurrentPassword, form.IsSending));
        Assert.Equal("Convite inválido.", form.Problem?.Title);
    }

    private static AdminInvitation Invitation(AdminInvitationStatus status) => new(
        Guid.Parse("0193b0e4-6f1a-7c2e-9a51-3f0d2b8c4e11"),
        "ahsoka.tano@rebels.test",
        status,
        Leia,
        Created,
        Created.AddHours(24),
        null,
        null,
        null,
        false);
}
