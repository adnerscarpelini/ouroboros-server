namespace Ouroboros.Backoffice.Shell;

// Contador de um item do menu lateral, identificado pela rota do item. Shell não usa tipos de Features: a Feature dona
// da tela implementa esta interface e a registra no próprio Add<Serviço>Feature(), e o menu só conhece a rota.
internal interface IMenuBadgeSource
{
    string Href { get; }

    // Quantidade a mostrar, ou nulo quando a contagem não está disponível (o menu então não mostra contador).
    Task<int?> CountAsync(CancellationToken cancellationToken);
}

// Contadores do menu para o circuito atual (escopo por circuito). As telas avisam por Invalidate quando uma ação delas
// pode ter mudado uma contagem, e o menu lê de novo; fora disso, a contagem é a da abertura da página.
internal sealed class MenuBadges(IEnumerable<IMenuBadgeSource> sources)
{
    public event Func<Task>? Changed;

    public async Task<Dictionary<string, int>> ReadAsync(CancellationToken cancellationToken = default)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            if (await source.CountAsync(cancellationToken) is { } count)
            {
                counts[source.Href] = count;
            }
        }

        return counts;
    }

    public Task InvalidateAsync() => Changed?.Invoke() ?? Task.CompletedTask;
}
