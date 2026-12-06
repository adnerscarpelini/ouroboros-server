using System.ComponentModel.DataAnnotations;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Estado do painel do convite selecionado, sem acesso a rede: a página faz as chamadas e informa o resultado aqui.
// Regras da tela (#137): a senha atual sai do estado a cada tentativa; uma recusa do serviço (senha incorreta, prazo
// vencido, decisão concorrente) fica visível junto do convite relido, que pode já não permitir decisão.
internal sealed class InvitationDecision(AdminInvitation invitation)
{
    public AdminInvitation Invitation { get; private set; } = invitation;

    public PasswordInput Input { get; } = new();

    public GatewayProblem? Problem { get; private set; }

    public bool IsSending { get; private set; }

    // Começa uma decisão: devolve o que vai ao serviço e limpa a senha do estado, decidido ou recusado.
    public DecisionRequest Begin(bool approve)
    {
        var request = new DecisionRequest(Invitation.Id, approve, Input.CurrentPassword);
        Input.CurrentPassword = string.Empty;
        IsSending = true;
        Problem = null;
        return request;
    }

    // Recusa do serviço. O convite relido (quando encontrado) substitui o lido antes, com o estado e o canDecide atuais.
    public void Refused(GatewayProblem problem, AdminInvitation? current)
    {
        IsSending = false;
        Problem = problem;
        if (current is not null)
        {
            Invitation = current;
        }
    }
}

// Dados de uma decisão enviada.
internal sealed record DecisionRequest(Guid InvitationId, bool Approve, string CurrentPassword)
{
    // Sem ToString com a senha: um log ou exceção que imprima o record não a vaza.
    public override string ToString() => $"{nameof(DecisionRequest)} {{ InvitationId = {InvitationId}, Approve = {Approve} }}";
}

// Estado do formulário "Novo convite": a senha sai do estado a cada tentativa, e o e-mail digitado fica numa recusa.
internal sealed class NewInvitation
{
    public NewInvitationInput Input { get; } = new();

    public GatewayProblem? Problem { get; private set; }

    public bool IsSending { get; private set; }

    public InviteRequest Begin()
    {
        var request = new InviteRequest(Input.Email.Trim(), Input.CurrentPassword);
        Input.CurrentPassword = string.Empty;
        IsSending = true;
        Problem = null;
        return request;
    }

    public void Refused(GatewayProblem problem)
    {
        IsSending = false;
        Problem = problem;
    }
}

internal sealed record InviteRequest(string Email, string CurrentPassword)
{
    public override string ToString() => $"{nameof(InviteRequest)} {{ Email = {Email} }}";
}

// Validação de conveniência, nos limites dos contratos; domínio, duplicidade e demais regras são do serviço, e a tela
// mostra a recusa dele.
internal sealed class PasswordInput
{
    [Required(ErrorMessage = "Informe sua senha atual.")]
    [MaxLength(1024, ErrorMessage = "A senha tem no máximo 1024 caracteres.")]
    public string CurrentPassword { get; set; } = string.Empty;
}

internal sealed class NewInvitationInput
{
    [Required(ErrorMessage = "Informe o e-mail do convidado.")]
    [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
    [MaxLength(254, ErrorMessage = "O e-mail tem no máximo 254 caracteres.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe sua senha atual.")]
    [MaxLength(1024, ErrorMessage = "A senha tem no máximo 1024 caracteres.")]
    public string CurrentPassword { get; set; } = string.Empty;
}
