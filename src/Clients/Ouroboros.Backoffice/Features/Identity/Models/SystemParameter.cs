namespace Ouroboros.Backoffice.Features.Identity.Models;

// Parâmetro de Identity como a tela o usa (docs/identity/parameters.md#listagem-administrativa). Value é nulo quando o
// parâmetro é sensível: a API devolve o valor em texto e só informa a classificação, então o cliente o descarta ao ler
// a resposta, e nenhum componente, estado persistido ou HTML chega a recebê-lo.
internal sealed record SystemParameter(
    Guid Id,
    string Key,
    string? Value,
    string Description,
    string DataType,
    string? ValidationPattern,
    bool IsSensitive,
    int Revision,
    Guid? UpdatedBy,
    DateTimeOffset UpdatedAt);

// Uma revisão do histórico do parâmetro (docs/identity/parameters.md#histórico-administrativo). Valores nulos quando a
// revisão é sensível, pelo mesmo motivo; o valor anterior também é nulo na criação (revisão 0).
internal sealed record ParameterRevision(
    Guid Id,
    int Revision,
    string? PreviousValue,
    string? NewValue,
    string? PreviousDescription,
    string NewDescription,
    bool IsSensitive,
    Guid? ChangedBy,
    DateTimeOffset ChangedAt);

