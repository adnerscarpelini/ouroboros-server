using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Shell;

// Contratos de apresentação da visão geral (docs/architecture/backoffice.md#visão-geral). Shell não usa tipos de
// Features: cada Feature implementa estes contratos e os registra no próprio Add<Serviço>Feature(), como faz com
// IMenuBadgeSource, e a página só recebe um Type e textos.

// Cartão de indicador. O componente é da Feature e chama só o serviço dela: carrega e falha sozinho, mostrando a
// indisponibilidade dentro do próprio cartão. A página põe o título e renderiza o componente por DynamicComponent.
internal interface IOverviewCard
{
    string Title { get; }

    // Posição do cartão na grade, da menor para a maior.
    int Order { get; }

    Type Component { get; }
}

// Fonte de itens do bloco "Exige sua ação". A página junta as fontes e ordena os itens por prazo.
internal interface IPendingActionSource
{
    // Itens desta fonte, ou o problema que impediu a leitura; nulo quando a sessão acabou (a caminho do login).
    Task<PendingActions?> ReadAsync(CancellationToken cancellationToken);
}

// Pendência do administrador atual: o que fazer, um contexto curto, o prazo e a rota da tela que resolve.
internal sealed record PendingAction(string Text, string Context, DateTimeOffset Deadline, string Href, string ActionLabel);

internal sealed record PendingActions(IReadOnlyList<PendingAction> Items, GatewayProblem? Problem)
{
    public static PendingActions Of(IReadOnlyList<PendingAction> items) => new(items, null);

    public static PendingActions Failed(GatewayProblem problem) => new([], problem);
}
