using Ouroboros.Identity.Contracts.Pagination;

namespace Ouroboros.Identity.Contracts.ApiClients;

// Caso de uso: integradores cadastrados, do mais novo para o mais antigo, com o mesmo resumo da consulta individual.
// Devolve null quando o ator (ExternalId do sub) não é mais um Admin ativo, mesmo com um access token ainda válido.
public interface IListApiClients
{
    Task<CursorPage<ApiClientModel>?> ExecuteAsync(ListApiClientsRequest request, CancellationToken cancellationToken);
}

// Active nulo lista ativos e desativados.
public sealed record ListApiClientsRequest(Guid ActorId, bool? Active, PageRequest Page);
