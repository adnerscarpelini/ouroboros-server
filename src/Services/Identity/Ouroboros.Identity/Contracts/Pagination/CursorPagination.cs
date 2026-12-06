namespace Ouroboros.Identity.Contracts.Pagination;

// Envelope das consultas paginadas por cursor, comum às listagens do serviço.
public sealed record PageRequest(int Limit = 50, string? After = null);
public sealed record CursorPage<T>(IReadOnlyList<T> Data, bool HasMore, string? NextCursor);
public sealed class InvalidPageException() : Exception("Limite ou cursor inválido para esta consulta.");
