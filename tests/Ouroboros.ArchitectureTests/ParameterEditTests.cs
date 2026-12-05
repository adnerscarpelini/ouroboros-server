extern alias backoffice;
using backoffice::Ouroboros.Backoffice.Features.Identity.Components;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.ArchitectureTests;

// Regras do painel de edição de parâmetro (#135): revisão lida no envio, senha fora do estado a cada tentativa, valor
// digitado preservado numa recusa, conflito com o parâmetro atual e o valor digitado mantido, sensível sem valor.
public sealed class ParameterEditTests
{
    private static readonly SystemParameter Duration = Parameter("Identity:Lockout:DurationMinutes", "30", revision: 4);

    [Fact]
    public void Panel_starts_with_the_current_value_or_empty_when_sensitive()
    {
        Assert.Equal("30", new ParameterEdit(Duration).Input.Value);
        Assert.Equal("", new ParameterEdit(Parameter("Identity:AdminInvitations:ApproverEmails", null, revision: 3, sensitive: true)).Input.Value);
    }

    [Fact]
    public void Save_sends_the_read_revision_and_clears_the_password_from_the_state()
    {
        var edit = new ParameterEdit(Duration);
        edit.Input.Value = "45";
        edit.Input.CurrentPassword = "senha-atual";

        var save = edit.BeginSave();

        Assert.Equal(new ParameterSave(Duration.Key, 4, "45", "senha-atual"), save);
        Assert.Equal("", edit.Input.CurrentPassword);
        Assert.True(edit.IsSaving);
        Assert.DoesNotContain("senha-atual", save.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Refusal_keeps_the_typed_value_and_the_read_revision()
    {
        var edit = new ParameterEdit(Duration);
        edit.Input.Value = "abc";
        edit.Input.CurrentPassword = "senha-atual";
        edit.BeginSave();

        edit.Refused(new GatewayProblem(400, "Parâmetro inválido.", null, false, Detail: "deve ser um número inteiro"));

        Assert.Equal("abc", edit.Input.Value);
        Assert.Equal(4, edit.Parameter.Revision);
        Assert.Equal("deve ser um número inteiro", edit.Problem?.Detail);
        Assert.False(edit.IsConflict);
        Assert.False(edit.IsSaving);
    }

    [Fact]
    public void Conflict_shows_the_current_parameter_keeps_the_typed_value_and_next_save_uses_the_new_revision()
    {
        var edit = new ParameterEdit(Duration);
        edit.Input.Value = "45";
        edit.Input.CurrentPassword = "senha-atual";
        edit.BeginSave();

        edit.Conflicted(new GatewayProblem(409, "O parâmetro foi alterado. Consulte a revisão atual.", null, false), Duration with { Value = "60", Revision = 5 });

        Assert.True(edit.IsConflict);
        Assert.Equal(("60", 5), (edit.Parameter.Value, edit.Parameter.Revision));
        Assert.Equal("45", edit.Input.Value);

        edit.Input.CurrentPassword = "senha-atual";
        Assert.Equal(5, edit.BeginSave().Revision);
        Assert.False(edit.IsConflict);
    }

    [Fact]
    public void Success_shows_the_new_revision_and_its_value()
    {
        var edit = new ParameterEdit(Duration);
        edit.Input.Value = "45";
        edit.Input.CurrentPassword = "senha-atual";
        edit.BeginSave();

        edit.Saved(Duration with { Value = "45", Revision = 5 }, null);

        Assert.Equal((5, "45", 5), (edit.Parameter.Revision, edit.Input.Value, edit.SavedRevision));
        Assert.Null(edit.Problem);
        Assert.False(edit.IsSaving);
    }

    private static SystemParameter Parameter(string key, string? value, int revision, bool sensitive = false) =>
        new(Guid.NewGuid(), key, value, "Descrição", "Integer", null, sensitive, revision, null, DateTimeOffset.UtcNow);
}
