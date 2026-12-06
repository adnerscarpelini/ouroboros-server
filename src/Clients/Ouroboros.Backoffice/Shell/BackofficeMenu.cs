using MudBlazor;

namespace Ouroboros.Backoffice.Shell;

// Itens do menu lateral, com as rotas em texto (Shell não usa tipos de Features). Um grupo por serviço do backend, na
// ordem de Features/<Serviço>. Só entram telas entregues; um grupo sem itens não aparece. Notifications só terá grupo
// quando expuser API de negócio. O contador de um item vem de um
// IMenuBadgeSource com a mesma rota, registrado pela Feature dona da tela.
internal static class BackofficeMenu
{
    public static BackofficeMenuItem Overview { get; } = new("Visão geral", "", Icons.Material.Rounded.SpaceDashboard);

    public static IReadOnlyList<BackofficeMenuGroup> Groups { get; } =
    [
        new("Identity",
        [
            new("Convites", "identity/admin-invitations", Icons.Material.Rounded.PersonAddAlt),
            new("Integradores", "identity/api-clients", Icons.Material.Rounded.Hub),
            new("Parâmetros", "identity/parameters", Icons.Material.Rounded.Tune),
        ]),
    ];
}

internal sealed record BackofficeMenuGroup(string Service, IReadOnlyList<BackofficeMenuItem> Items);

internal sealed record BackofficeMenuItem(string Title, string Href, string Icon);
