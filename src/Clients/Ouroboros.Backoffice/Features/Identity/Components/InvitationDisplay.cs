using Ouroboros.Backoffice.Features.Identity.Models;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Apresentação dos convites: abas, selos, prazos e linha do tempo, derivados só dos campos da listagem e do instante
// atual. Não decide regra: quem pode decidir é o canDecide do serviço, e o estado efetivo vem pronto da API.
internal static class InvitationDisplay
{
    // Abas na ordem do fluxo, uma por estado do filtro status da listagem.
    public static IReadOnlyList<InvitationTab> Tabs { get; } =
    [
        new(AdminInvitationStatus.PendingApproval, "Aguardando aprovação"),
        new(AdminInvitationStatus.Approved, "Aguardando o convidado"),
        new(AdminInvitationStatus.Completed, "Concluídos"),
        new(AdminInvitationStatus.Rejected, "Recusados"),
        new(AdminInvitationStatus.Expired, "Expirados"),
    ];

    // Aba pedida na URL (?status=); nome desconhecido ou ausente abre a das pendências.
    public static AdminInvitationStatus TabOf(string? status) =>
        Enum.TryParse<AdminInvitationStatus>(status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(status, out _)
            ? parsed
            : AdminInvitationStatus.PendingApproval;

    // Domínio do convidado, que o serviço já conferiu contra o domínio permitido na criação.
    public static string Domain(string email)
    {
        var at = email.LastIndexOf('@');
        return at >= 0 ? email[at..] : email;
    }

    // Pessoa pelo e-mail ou, se o usuário não existir mais, pelo ExternalId encurtado.
    public static string Person(InvitationPerson person) => person.Email ?? ParameterDisplay.ShortId(person.Id);

    public static InvitationBadge Badge(AdminInvitation invitation, DateTimeOffset now) => invitation.Status switch
    {
        AdminInvitationStatus.PendingApproval when invitation.CanDecide => new("Aguardando você", BadgeTone.Accent),
        AdminInvitationStatus.PendingApproval => new("Aguardando aprovação", BadgeTone.Neutral),
        AdminInvitationStatus.Approved when IsLinkExpired(invitation, now) => new("Link vencido", BadgeTone.Warning),
        AdminInvitationStatus.Approved => new("Link enviado", BadgeTone.Neutral),
        AdminInvitationStatus.Completed => new("Concluído", BadgeTone.Success),
        AdminInvitationStatus.Rejected => new("Recusado", BadgeTone.Danger),
        _ => new("Expirado", BadgeTone.Danger),
    };

    // Um Approved continua Approved na API depois que o link vence; só a validade do link mostra que ele não serve mais.
    public static bool IsLinkExpired(AdminInvitation invitation, DateTimeOffset now) =>
        invitation.Status == AdminInvitationStatus.Approved && invitation.LinkExpiresAt is { } expires && expires <= now;

    // Prazo em curso: a aprovação, enquanto pendente, ou o link, enquanto o convidado não conclui. Os demais estados
    // não têm prazo correndo.
    public static Deadline? DeadlineOf(AdminInvitation invitation, DateTimeOffset now) => invitation.Status switch
    {
        AdminInvitationStatus.PendingApproval => Deadline.Between(invitation.CreatedAt, invitation.ApprovalExpiresAt, now),
        AdminInvitationStatus.Approved when invitation.LinkExpiresAt is { } link =>
            Deadline.Between(invitation.DecidedAt ?? invitation.CreatedAt, link, now),
        _ => null,
    };

    // Tempo restante curto e fixo, sem cultura: 5h 42m, 38 min; dias só acima de 24 horas (o prazo de aprovação começa
    // em 24h 00m), como 2d 4h.
    public static string Remaining(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "vencido";
        }

        var minutes = (int)Math.Ceiling(remaining.TotalMinutes);
        return minutes switch
        {
            < 60 => $"{minutes} min",
            <= 24 * 60 => $"{minutes / 60}h {minutes % 60:00}m",
            _ => $"{minutes / (24 * 60)}d {minutes / 60 % 24}h",
        };
    }

    // Linha do tempo pelos campos da listagem: criação, decisão (de outro administrador, automática ou por prazo) e
    // conclusão pelo convidado. A API não informa o instante da conclusão nem a entrega dos avisos, então não aparecem.
    public static IReadOnlyList<TimelineStep> Timeline(AdminInvitation invitation, DateTimeOffset now)
    {
        var steps = new List<TimelineStep>
        {
            new($"Convite criado por {Person(invitation.RequestedBy)}", invitation.CreatedAt, StepState.Done),
        };

        switch (invitation.Status)
        {
            case AdminInvitationStatus.PendingApproval:
                steps.Add(new("Decisão de outro administrador", null, StepState.Current, $"até {ParameterDisplay.Instant(invitation.ApprovalExpiresAt)}"));
                steps.Add(new("Convidado conclui o cadastro", null, StepState.Future));
                break;
            case AdminInvitationStatus.Rejected:
                steps.Add(new(Decided("Recusado", invitation), invitation.DecidedAt, StepState.Failed));
                break;
            case AdminInvitationStatus.Expired:
                steps.Add(new("Prazo de aprovação vencido sem decisão", invitation.ApprovalExpiresAt, StepState.Failed));
                break;
            case AdminInvitationStatus.Approved:
                steps.Add(new(Decided("Aprovado", invitation), invitation.DecidedAt, StepState.Done));
                steps.Add(IsLinkExpired(invitation, now)
                    ? new("Link vencido sem conclusão do cadastro", invitation.LinkExpiresAt, StepState.Failed)
                    : new("Convidado conclui o cadastro", null, StepState.Current, LinkNote(invitation)));
                break;
            case AdminInvitationStatus.Completed:
                steps.Add(new(Decided("Aprovado", invitation), invitation.DecidedAt, StepState.Done));
                steps.Add(new("Convidado concluiu o cadastro", null, StepState.Done));
                break;
        }

        return steps;
    }

    // Sem decisor, o convite foi aprovado na criação: havia um único administrador ativo.
    private static string Decided(string verb, AdminInvitation invitation) =>
        invitation.DecidedBy is { } decidedBy
            ? $"{verb} por {Person(decidedBy)}"
            : $"{verb} automaticamente (único administrador)";

    private static string? LinkNote(AdminInvitation invitation) =>
        invitation.LinkExpiresAt is { } expires ? $"link válido até {ParameterDisplay.Instant(expires)}" : null;
}

internal sealed record InvitationTab(AdminInvitationStatus Status, string Label);

internal sealed record InvitationBadge(string Text, BadgeTone Tone);

internal enum BadgeTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Danger,
}

// Prazo entre dois instantes: quanto falta e a fração já consumida, de 0 a 1, para a barra de tempo.
internal sealed record Deadline(DateTimeOffset Start, DateTimeOffset End, TimeSpan Remaining, double Elapsed)
{
    public bool IsOver => Remaining <= TimeSpan.Zero;

    public int ElapsedPercent => (int)Math.Round(Elapsed * 100, MidpointRounding.AwayFromZero);

    public static Deadline Between(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        var total = end - start;
        var elapsed = total <= TimeSpan.Zero ? 1 : Math.Clamp((now - start) / total, 0, 1);
        return new(start, end, end - now, elapsed);
    }
}

// Etapa da linha do tempo: feita (ponto cheio), em curso (vazado no acento), futura (cinza) ou encerrada sem sucesso.
internal sealed record TimelineStep(string Text, DateTimeOffset? At, StepState State, string? Note = null);

internal enum StepState
{
    Done,
    Current,
    Future,
    Failed,
}
