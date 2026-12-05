namespace Ouroboros.Backoffice.Features.Identity.Models;

// Página do contrato de paginação por cursor de Identity (docs/architecture/cursor-pagination.md): itens, se há mais e
// o cursor opaco da próxima página. As telas acumulam as páginas lidas com "Carregar mais".
internal sealed record CursorPage<T>(IReadOnlyList<T> Items, bool HasMore, string? NextCursor)
{
    public static CursorPage<T> Empty { get; } = new([], false, null);

    public CursorPage<T> Append(CursorPage<T> next) => new([.. Items, .. next.Items], next.HasMore, next.NextCursor);
}
