using Ouroboros.Identity.Contracts.Parameters;

namespace Ouroboros.Identity.Contracts.Administrators;

// Caso de uso: convites de administrador, do mais novo para o mais antigo. Devolve null quando o ator (ExternalId do sub)
// não é mais um Admin ativo, mesmo com um access token ainda válido.
public interface IListAdminInvitations
{
    Task<CursorPage<AdminInvitationView>?> ExecuteAsync(ListAdminInvitationsRequest request, CancellationToken cancellationToken);
}

public sealed record ListAdminInvitationsRequest(Guid ActorId, AdminInvitationStatus? Status, PageRequest Page);

// Estado observado na leitura: uma pendência com prazo vencido aparece como Expired, ainda que o banco guarde PendingApproval.
public enum AdminInvitationStatus { PendingApproval, Approved, Rejected, Expired, Completed }

// Lista fechada de campos: nunca o Id interno, o token ou seu hash. Pessoas são identificadas pelo ExternalId; o e-mail é
// null se o usuário não existir mais. LinkExpiresAt é a validade do link emitido na aprovação.
public sealed record AdminInvitationView(Guid Id, string Email, string Status, AdminInvitationPerson RequestedBy, DateTimeOffset CreatedAt,
    DateTimeOffset ApprovalExpiresAt, DateTimeOffset? LinkExpiresAt, AdminInvitationPerson? DecidedBy, DateTimeOffset? DecidedAt, bool CanDecide);

public sealed record AdminInvitationPerson(Guid Id, string? Email);
