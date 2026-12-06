using Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.Backoffice.Features.Identity.Models;

// Página do contrato de paginação por cursor de Identity (docs/architecture/cursor-pagination.md): itens, se há mais e
// o cursor opaco da próxima página. As telas acumulam as páginas lidas com "Carregar mais".
internal sealed record CursorPage<T>(IReadOnlyList<T> Items, bool HasMore, string? NextCursor)
{
    public static CursorPage<T> Empty { get; } = new([], false, null);

    public CursorPage<T> Append(CursorPage<T> next) => new([.. Items, .. next.Items], next.HasMore, next.NextCursor);

    // Lê todas as páginas, seguindo o cursor, para quem precisa contar o conjunto inteiro: a listagem não tem total.
    // A primeira página com problema encerra a leitura com esse problema.
    public static async Task<GatewayResult<IReadOnlyList<T>>> ReadAllAsync(Func<string?, Task<GatewayResult<CursorPage<T>>>> readPage)
    {
        var items = new List<T>();
        string? after = null;
        do
        {
            var page = await readPage(after);
            if (page.Value is not { } current)
            {
                return GatewayResult<IReadOnlyList<T>>.Failure(page.Problem ?? GatewayProblem.Unavailable());
            }

            items.AddRange(current.Items);
            after = current.NextAfter(after);
        }
        while (after is not null);

        return GatewayResult<IReadOnlyList<T>>.Success(items);
    }

    // Cursor da próxima página; um cursor que não avança encerra a leitura em vez de repetir a mesma página.
    public string? NextAfter(string? after) => HasMore && NextCursor != after ? NextCursor : null;
}
