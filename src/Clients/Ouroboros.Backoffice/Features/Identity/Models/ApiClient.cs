namespace Ouroboros.Backoffice.Features.Identity.Models;

// Integrador como a listagem de Identity o devolve (docs/identity/api-clients.md#listagem-administrativa): o resumo,
// nunca o secret nem o hash. CreatedBy e DeactivatedBy são ExternalIds de administradores, sem e-mail; os campos de
// desativação são nulos enquanto o integrador está ativo.
internal sealed record ApiClient(
    Guid ClientId,
    string Name,
    string Description,
    bool IsActive,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    Guid? DeactivatedBy,
    DateTimeOffset? DeactivatedAt);

// Par devolvido pelo cadastro, a única resposta que traz o secret. Vive só no estado da tela até o painel fechar: não
// entra no estado persistido, na sessão, em cache nem em log, e o ToString não o imprime.
internal sealed record IssuedCredentials(Guid ClientId, string Secret)
{
    public override string ToString() => $"{nameof(IssuedCredentials)} {{ ClientId = {ClientId} }}";
}
