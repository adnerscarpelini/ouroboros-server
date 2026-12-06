using System.ComponentModel.DataAnnotations;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Estado do formulário "Novo integrador", sem acesso a rede: a página faz a chamada e informa o resultado aqui. A senha
// sai do estado a cada tentativa; nome e descrição ficam numa recusa, para corrigir e reenviar.
internal sealed class NewApiClient
{
    public NewApiClientInput Input { get; } = new();

    public GatewayProblem? Problem { get; private set; }

    public bool IsSending { get; private set; }

    public RegisterApiClientRequest Begin()
    {
        var request = new RegisterApiClientRequest(Input.Name, Input.Description, Input.CurrentPassword);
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

// Sem ToString com a senha: um log ou exceção que imprima o record não a vaza.
internal sealed record RegisterApiClientRequest(string Name, string? Description, string CurrentPassword)
{
    public override string ToString() => $"{nameof(RegisterApiClientRequest)} {{ Name = {Name} }}";
}

// Estado do painel "Desativar": o integrador escolhido e a senha atual, que sai do estado a cada tentativa.
internal sealed class ApiClientDeactivation(ApiClient client)
{
    public ApiClient Client { get; private set; } = client;

    public PasswordInput Input { get; } = new();

    public GatewayProblem? Problem { get; private set; }

    public bool IsSending { get; private set; }

    public DeactivationRequest Begin()
    {
        var request = new DeactivationRequest(Client.ClientId, Input.CurrentPassword);
        Input.CurrentPassword = string.Empty;
        IsSending = true;
        Problem = null;
        return request;
    }

    // Recusa do serviço. O integrador relido (quando encontrado) substitui o lido antes.
    public void Refused(GatewayProblem problem, ApiClient? current)
    {
        IsSending = false;
        Problem = problem;
        if (current is not null)
        {
            Client = current;
        }
    }
}

internal sealed record DeactivationRequest(Guid ClientId, string CurrentPassword)
{
    public override string ToString() => $"{nameof(DeactivationRequest)} {{ ClientId = {ClientId} }}";
}

// Credenciais recém-emitidas, mostradas uma única vez. Close solta a referência ao secret: o painel some e nada mais
// na tela o alcança. (Strings do .NET são imutáveis; a memória é liberada pelo coletor, sem garantia de quando.)
internal sealed class IssuedSecret(string name, IssuedCredentials credentials)
{
    public string Name { get; } = name;

    public IssuedCredentials? Credentials { get; private set; } = credentials;

    // Último valor copiado ("client_id" ou "secret"), ou falha ao copiar, para o aviso ao lado dos botões.
    public CopyOutcome? Copied { get; private set; }

    public void CopyFinished(string what, bool succeeded) => Copied = new(what, succeeded);

    public void Close()
    {
        Credentials = null;
        Copied = null;
    }
}

internal sealed record CopyOutcome(string What, bool Succeeded);

// Validação de conveniência, nos limites de tamanho do contrato (docs/identity/api-clients.md), que o serviço recusaria
// com mensagens genéricas de modelo. Nome só com espaços ou com caracteres de controle é regra do serviço: o campo
// vazio é barrado aqui, e o resto vai ao serviço, cuja recusa a tela mostra.
internal sealed class NewApiClientInput
{
    [MinLength(1, ErrorMessage = "Informe o nome do integrador.")]
    [MaxLength(100, ErrorMessage = "O nome tem no máximo 100 caracteres.")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000, ErrorMessage = "A descrição tem no máximo 1000 caracteres.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Informe sua senha atual.")]
    [MaxLength(1024, ErrorMessage = "A senha tem no máximo 1024 caracteres.")]
    public string CurrentPassword { get; set; } = string.Empty;
}
