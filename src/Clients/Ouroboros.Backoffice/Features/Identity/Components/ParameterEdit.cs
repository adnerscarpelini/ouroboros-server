using System.ComponentModel.DataAnnotations;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Estado do painel de edição de um parâmetro, sem acesso a rede: a página faz as chamadas e informa o resultado aqui.
// Regras da tela (#135): a alteração envia a revisão lida; a senha atual sai do estado a cada tentativa; uma recusa do
// serviço preserva o valor digitado; um conflito de revisão traz o parâmetro atual (nova revisão) e mantém o valor
// digitado, para o administrador decidir se salva de novo. Parâmetro sensível começa com o campo vazio, porque o valor
// atual nunca chega à tela.
internal sealed class ParameterEdit(SystemParameter parameter)
{
    public SystemParameter Parameter { get; private set; } = parameter;

    public ParameterEditInput Input { get; } = new() { Value = parameter.Value ?? string.Empty };

    public GatewayProblem? Problem { get; private set; }

    // Conflito de revisão: outro administrador alterou o parâmetro depois da leitura.
    public bool IsConflict { get; private set; }

    // Revisão confirmada pelo último salvamento bem-sucedido, para o aviso de sucesso.
    public int? SavedRevision { get; private set; }

    public bool IsSaving { get; private set; }

    // Começa um salvamento: devolve o que vai ao serviço e limpa a senha do estado, salvo ou recusado.
    public ParameterSave BeginSave()
    {
        var save = new ParameterSave(Parameter.Key, Parameter.Revision, Input.Value, Input.CurrentPassword);
        Input.CurrentPassword = string.Empty;
        IsSaving = true;
        Problem = null;
        IsConflict = false;
        SavedRevision = null;
        return save;
    }

    // Alteração confirmada. O parâmetro relido traz a nova revisão; sem ele (leitura indisponível), o painel mantém a
    // revisão antiga e mostra o problema da releitura, e um novo salvamento cairia em conflito, nunca em escrita cega.
    public void Saved(SystemParameter? current, GatewayProblem? reloadProblem)
    {
        IsSaving = false;
        if (current is not null)
        {
            Parameter = current;
            Input.Value = current.Value ?? string.Empty;
            SavedRevision = current.Revision;
        }

        Problem = reloadProblem;
    }

    // Recusa do serviço (validação, senha atual, indisponibilidade): nada muda e o valor digitado fica no campo.
    public void Refused(GatewayProblem problem)
    {
        IsSaving = false;
        Problem = problem;
    }

    // Revisão divergente: o painel passa a mostrar o parâmetro atual, e o próximo salvamento usa a revisão nova.
    public void Conflicted(GatewayProblem problem, SystemParameter? current)
    {
        IsSaving = false;
        Problem = problem;
        IsConflict = true;
        if (current is not null)
        {
            Parameter = current;
        }
    }
}

// Dados enviados num salvamento.
internal sealed record ParameterSave(string Key, int Revision, string Value, string CurrentPassword)
{
    // Sem ToString com a senha: um log ou exceção que imprima o record não a vaza.
    public override string ToString() => $"{nameof(ParameterSave)} {{ Key = {Key}, Revision = {Revision} }}";
}

// Campos do formulário. Validação de conveniência, nos limites do contrato do PUT; tipo, padrão e demais regras do
// valor são decididos pelo serviço, e a tela mostra a recusa dele.
internal sealed class ParameterEditInput
{
    [Required(ErrorMessage = "Informe o novo valor.")]
    public string Value { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe sua senha atual.")]
    [MaxLength(1024, ErrorMessage = "A senha tem no máximo 1024 caracteres.")]
    public string CurrentPassword { get; set; } = string.Empty;
}
