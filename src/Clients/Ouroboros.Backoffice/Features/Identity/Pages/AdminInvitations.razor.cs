using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Features.Identity.Components;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;
using Ouroboros.Backoffice.Infrastructure.Session;
using Ouroboros.Backoffice.Shell;

namespace Ouroboros.Backoffice.Features.Identity.Pages;

// Convites de administrador (#137): abas por estado (?status=), lista paginada por cursor e painel do convite escolhido
// (?id=) com prazo, linha do tempo e, quando o serviço permite (canDecide), aprovação ou recusa com a senha atual. "Novo
// convite" abre o formulário no mesmo painel. Uma decisão aceita leva à aba do novo estado com o convite selecionado;
// uma recusa mostra a mensagem do serviço e relê a lista e o convite. Lista e convite lidos na pré-renderização seguem
// para o circuito pelo estado persistido, como na tela de parâmetros.
public partial class AdminInvitations : IDisposable
{
    private const string Route = "identity/admin-invitations";
    private const string StateKey = "identity-admin-invitations";

    private GatewayProblem? _listProblem;
    private GatewayProblem? _selectionProblem;
    private InvitationDecision? _decision;
    private EditContext? _decisionContext;
    private NewInvitation? _new;
    private (Guid Id, string Text)? _notice;
    private bool _loadingMore;
    private PersistingComponentStateSubscription _persisting;

    [Inject]
    private BackofficeSession Session { get; set; } = default!;

    [Inject]
    private AdminInvitationsClient Client { get; set; } = default!;

    [Inject]
    private MenuBadges MenuBadges { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private TimeProvider Time { get; set; } = default!;

    [Inject]
    private PersistentComponentState ApplicationState { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "status")]
    private string? Status { get; set; }

    [SupplyParameterFromQuery(Name = "id")]
    private Guid? Id { get; set; }

    private AdminInvitationStatus Tab => InvitationDisplay.TabOf(Status);

    private CursorPage<AdminInvitation>? Loaded { get; set; }

    // Aba da lista carregada; nula força a releitura na próxima troca de parâmetros.
    private AdminInvitationStatus? LoadedTab { get; set; }

    private DateTimeOffset Now => Time.GetUtcNow();

    private static string HrefFor(AdminInvitationStatus tab, Guid? id = null) =>
        id is { } selected ? $"{Route}?status={tab}&id={selected}" : $"{Route}?status={tab}";

    protected override void OnInitialized()
    {
        _persisting = ApplicationState.RegisterOnPersisting(() =>
        {
            ApplicationState.PersistAsJson(StateKey, new PrerenderedState(Loaded, LoadedTab, _decision?.Invitation));
            return Task.CompletedTask;
        });

        if (ApplicationState.TryTakeFromJson<PrerenderedState>(StateKey, out var restored) && restored is not null)
        {
            (Loaded, LoadedTab) = (restored.Loaded, restored.LoadedTab);
            if (restored.Selected is { } selected)
            {
                Select(selected);
            }
        }
    }

    // A cada troca de ?status= a lista da aba é lida; a cada troca de ?id=, o painel passa ao convite escolhido.
    protected override async Task OnParametersSetAsync()
    {
        if (LoadedTab != Tab || Loaded is null)
        {
            await LoadListAsync(Tab);
        }

        if (Id is not { } id)
        {
            _decision = null;
            _selectionProblem = null;
            return;
        }

        if (_decision?.Invitation.Id == id)
        {
            return;
        }

        _new = null;
        _selectionProblem = null;
        var found = await FindAsync(id);
        _selectionProblem = found?.Problem;
        if (found?.Value is { } invitation)
        {
            Select(invitation);
        }
        else
        {
            _decision = null;
        }
    }

    private async Task LoadListAsync(AdminInvitationStatus tab)
    {
        var reloading = Loaded is not null;
        LoadedTab = tab;
        Loaded = null;
        _listProblem = null;
        var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, tab, null, cancellation));
        if (LoadedTab == tab)
        {
            Loaded = result?.Value;
            _listProblem = result?.Problem;
        }

        // Ao reler (outra aba ou depois de uma ação), o contador do menu também é relido. Na primeira leitura não: o
        // menu acabou de contar.
        if (reloading)
        {
            await MenuBadges.InvalidateAsync();
        }
    }

    private async Task LoadMoreAsync()
    {
        if (Loaded is not { HasMore: true, NextCursor: { } after } || LoadedTab is not { } tab)
        {
            return;
        }

        _loadingMore = true;
        var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, tab, after, cancellation));
        _loadingMore = false;
        if (LoadedTab == tab && result?.Value is { } next)
        {
            Loaded = Loaded.Append(next);
        }

        _listProblem = result?.Problem;
    }

    // Convite da lista carregada ou, por endereço direto ou depois de mudar de estado, procurado na listagem completa.
    private async Task<GatewayResult<AdminInvitation>?> FindAsync(Guid id) =>
        Loaded?.Items.FirstOrDefault(item => item.Id == id) is { } loaded
            ? GatewayResult<AdminInvitation>.Success(loaded)
            : await Session.CallAsync((token, cancellation) => Client.FindAsync(token, id, cancellation));

    private void Select(AdminInvitation invitation)
    {
        _decision = new InvitationDecision(invitation);
        _decisionContext = new EditContext(_decision.Input);
    }

    // Decisão com a senha atual. Aceita, leva à aba do novo estado com o convite selecionado e o aviso; recusada,
    // mostra a mensagem do serviço, relê a lista e o convite (que pode ter mudado de estado) e o contador do menu.
    private async Task DecideAsync(bool approve)
    {
        if (_decision is not { IsSending: false } decision || _decisionContext?.Validate() != true)
        {
            return;
        }

        var request = decision.Begin(approve);
        var result = await Session.CallAsync((token, cancellation) =>
            Client.DecideAsync(token, request.InvitationId, request.Approve, request.CurrentPassword, cancellation));
        if (result is null)
        {
            return;
        }

        if (result.Problem is { } problem)
        {
            await LoadListAsync(Tab);
            var current = await FindAsync(request.InvitationId);
            decision.Refused(problem, current?.Value);
            return;
        }

        _notice = (request.InvitationId, approve ? "Convite aprovado. O convidado recebe o link por e-mail." : "Convite recusado. O convidado não recebe link.");
        LoadedTab = null;
        _decision = null;
        Navigation.NavigateTo(HrefFor(approve ? AdminInvitationStatus.Approved : AdminInvitationStatus.Rejected, request.InvitationId));
    }

    private void OpenNew()
    {
        _new = new NewInvitation();
        _notice = null;
    }

    private void CloseNew() => _new = null;

    // Criação com a senha atual. Aceita, leva à aba do estado inicial do convite (pendente ou, com um único
    // administrador, já aprovado) com ele selecionado; recusada, mostra a mensagem do serviço e mantém o e-mail.
    private async Task InviteAsync()
    {
        if (_new is not { IsSending: false } form)
        {
            return;
        }

        var request = form.Begin();
        var result = await Session.CallAsync((token, cancellation) =>
            Client.InviteAsync(token, request.Email, request.CurrentPassword, cancellation));
        if (result is null)
        {
            return;
        }

        if (result.Problem is { } problem)
        {
            form.Refused(problem);
            return;
        }

        var id = result.Value;
        var created = await Session.CallAsync((token, cancellation) => Client.FindAsync(token, id, cancellation));
        _new = null;
        _notice = (id, $"Convite criado para {request.Email}.");
        LoadedTab = null;
        Navigation.NavigateTo(HrefFor(created?.Value?.Status ?? AdminInvitationStatus.PendingApproval, id));
    }

    public void Dispose() => _persisting.Dispose();

    private sealed record PrerenderedState(
        CursorPage<AdminInvitation>? Loaded,
        AdminInvitationStatus? LoadedTab,
        AdminInvitation? Selected);
}
