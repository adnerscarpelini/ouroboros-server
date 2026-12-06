namespace Ouroboros.Backoffice.Features.Identity.Models;

// Convite de administrador como a listagem de Identity o devolve (docs/identity/admin-invitations.md#listagem-administrativa).
// Status é o estado efetivo: pendência vencida já chega como Expired. Um convite Approved com o link vencido continua
// Approved; a tela usa LinkExpiresAt para indicá-lo. CanDecide é a decisão do serviço sobre o administrador atual.
internal sealed record AdminInvitation(
    Guid Id,
    string Email,
    AdminInvitationStatus Status,
    InvitationPerson RequestedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ApprovalExpiresAt,
    DateTimeOffset? LinkExpiresAt,
    InvitationPerson? DecidedBy,
    DateTimeOffset? DecidedAt,
    bool CanDecide);

// Administrador identificado pelo ExternalId; o e-mail é nulo se o usuário não existir mais.
internal sealed record InvitationPerson(Guid Id, string? Email);

// Os cinco estados do contrato, com os mesmos nomes usados no filtro status da listagem.
internal enum AdminInvitationStatus
{
    PendingApproval,
    Approved,
    Rejected,
    Expired,
    Completed,
}
