using Ouroboros.Identity.Contracts.Pagination;

namespace Ouroboros.Identity.Contracts.Parameters;

public sealed record ParameterView(Guid Id, string Key, string Value, string Description, string DataType,
    string? ValidationPattern, bool IsSensitive, int Revision, Guid? UpdatedBy, DateTimeOffset UpdatedAt);

public interface IListParameters
{
    Task<CursorPage<ParameterView>> ExecuteAsync(PageRequest request, CancellationToken cancellationToken);
}
