using MudBlazor;

namespace Ouroboros.Backoffice.Shell;

// Itens do menu lateral, com as rotas em texto (Shell não usa tipos de Features). Um grupo por serviço do backend, na
// ordem de Features/<Serviço>. Só entram telas entregues; um grupo sem itens não aparece. As próximas telas de Identity
// (convites e integradores) acrescentam seus itens aqui quando chegarem; Notifications só terá grupo quando expuser API
// de negócio.
internal static class BackofficeMenu
{
    public static BackofficeMenuItem Home { get; } = new("Início", "", Icons.Material.Rounded.SpaceDashboard);

    public static IReadOnlyList<BackofficeMenuGroup> Groups { get; } =
    [
        new("Identity",
        [
            new("Parâmetros", "identity/parameters", Icons.Material.Rounded.Tune),
        ]),
    ];
}

internal sealed record BackofficeMenuGroup(string Service, IReadOnlyList<BackofficeMenuItem> Items);

internal sealed record BackofficeMenuItem(string Title, string Href, string Icon);
