using Ouroboros.Backoffice.Features.Identity.Models;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Apresentação dos integradores: filtro e contagem sobre a página carregada e selo de estado. A listagem não tem busca
// nem contagem total (docs/identity/api-clients.md#listagem-administrativa), então os dois valem só para o que a tela
// já leu.
internal static class ApiClientDisplay
{
    // Nome ou client_id contendo o texto, sem diferenciar maiúsculas; filtro em branco devolve tudo, na mesma ordem.
    public static IReadOnlyList<ApiClient> Filter(IReadOnlyList<ApiClient> clients, string? filter)
    {
        var text = filter?.Trim();
        return string.IsNullOrEmpty(text)
            ? clients
            : [.. clients.Where(client =>
                client.Name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                client.ClientId.ToString().Contains(text, StringComparison.OrdinalIgnoreCase))];
    }

    // "4 ativos · 1 desativado", com singular e plural fixos (sem cultura).
    public static string Summary(IReadOnlyList<ApiClient> clients)
    {
        var active = clients.Count(client => client.IsActive);
        var inactive = clients.Count - active;
        return $"{active} {(active == 1 ? "ativo" : "ativos")} · {inactive} {(inactive == 1 ? "desativado" : "desativados")}";
    }

    public static InvitationBadge Badge(ApiClient client) =>
        client.IsActive ? new("Ativo", BadgeTone.Success) : new("Desativado", BadgeTone.Neutral);
}
