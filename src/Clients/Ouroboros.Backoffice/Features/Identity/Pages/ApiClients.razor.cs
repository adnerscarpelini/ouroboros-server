using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;
using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Features.Identity.Components;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;
using Ouroboros.Backoffice.Infrastructure.Session;

namespace Ouroboros.Backoffice.Features.Identity.Pages;

// Integradores (#139): tabela paginada por cursor com filtro local por nome ou client_id, cadastro e desativação no
// painel lateral, os dois com a senha atual. O cadastro aceito mostra client_id e secret uma única vez.
//
// O secret existe só no campo _issued deste componente, no circuito: não vai à URL, à sessão, a cache, a log, a cookie
// nem ao armazenamento do navegador, e fica fora do estado persistido (PrerenderedState leva só a lista), que é o que o
// Blazor guarda na pré-renderização e ao pausar um circuito. Fechar o painel, sair da página ou encerrar o circuito
// solta a referência; recarregar abre outro circuito, que nunca o recebeu.
public partial class ApiClients : IDisposable
{
    private const string StateKey = "identity-api-clients";
    private const string ClientIdLabel = "client_id";
    private const string SecretLabel = "secret";

    private GatewayProblem? _listProblem;
    private string? _filter;
    private string? _notice;
    private bool _loadingMore;
    private NewApiClient? _new;
    private ApiClientDeactivation? _deactivation;
    private EditContext? _deactivationContext;
    private IssuedSecret? _issued;
    private ElementReference _clientIdElement;
    private ElementReference _secretElement;
    private PersistingComponentStateSubscription _persisting;

    [Inject]
    private BackofficeSession Session { get; set; } = default!;

    [Inject]
    private ApiClientsClient Client { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private PersistentComponentState ApplicationState { get; set; } = default!;

    private CursorPage<ApiClient>? Loaded { get; set; }

    protected override async Task OnInitializedAsync()
    {
        // Só a lista: o secret nunca entra aqui.
        _persisting = ApplicationState.RegisterOnPersisting(() =>
        {
            ApplicationState.PersistAsJson(StateKey, new PrerenderedState(Loaded));
            return Task.CompletedTask;
        });

        if (ApplicationState.TryTakeFromJson<PrerenderedState>(StateKey, out var restored) && restored?.Loaded is { } loaded)
        {
            Loaded = loaded;
            return;
        }

        await LoadListAsync();
    }

    private async Task LoadListAsync()
    {
        Loaded = null;
        _listProblem = null;
        var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, null, null, cancellation));
        Loaded = result?.Value;
        _listProblem = result?.Problem;
    }

    private async Task LoadMoreAsync()
    {
        if (Loaded is not { HasMore: true, NextCursor: { } after })
        {
            return;
        }

        _loadingMore = true;
        var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, null, after, cancellation));
        _loadingMore = false;
        if (result?.Value is { } next)
        {
            Loaded = Loaded.Append(next);
        }

        _listProblem = result?.Problem;
    }

    private void OpenNew()
    {
        _new = new NewApiClient();
        _deactivation = null;
        _notice = null;
    }

    private void CloseNew() => _new = null;

    // Cadastro com a senha atual. Aceito, o formulário dá lugar ao painel do secret e a lista é relida (o novo integrador
    // vem primeiro); recusado, mostra a mensagem do serviço e mantém nome e descrição.
    private async Task RegisterAsync()
    {
        if (_new is not { IsSending: false } form)
        {
            return;
        }

        var request = form.Begin();
        var result = await Session.CallAsync((token, cancellation) =>
            Client.RegisterAsync(token, request.Name, request.Description, request.CurrentPassword, cancellation));
        if (result is null)
        {
            return;
        }

        if (result.Value is not { } credentials)
        {
            form.Refused(result.Problem ?? GatewayProblem.Unavailable());
            return;
        }

        _new = null;
        _issued = new IssuedSecret(request.Name.Trim(), credentials);
        await LoadListAsync();
    }

    // Copia o valor do elemento já exibido: o JS lê o texto do próprio DOM, então o secret não vai de novo pelo circuito.
    private async Task CopyAsync(string what, ElementReference element)
    {
        if (_issued is null)
        {
            return;
        }

        bool copied;
        try
        {
            copied = await JS.InvokeAsync<bool>("ouroboros.clipboard.copyText", element);
        }
        catch (JSException)
        {
            copied = false;
        }

        _issued?.CopyFinished(what, copied);
    }

    private void CloseIssued()
    {
        _issued?.Close();
        _issued = null;
    }

    // Navegação interna com o secret ainda na tela pede confirmação; confirmada, Dispose solta o secret.
    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (_issued is null)
        {
            return;
        }

        if (!await JS.InvokeAsync<bool>("confirm", "O secret não será exibido de novo. Sair mesmo assim?"))
        {
            context.PreventNavigation();
        }
    }

    private void OpenDeactivation(ApiClient client)
    {
        if (_issued is not null)
        {
            return;
        }

        _new = null;
        _notice = null;
        _deactivation = new ApiClientDeactivation(client);
        _deactivationContext = new EditContext(_deactivation.Input);
    }

    private void CloseDeactivation() => _deactivation = null;

    // Desativação com a senha atual. Aceita (inclusive sobre um integrador já desativado, que o serviço trata como
    // sucesso), fecha o painel, avisa e relê a lista; recusada, mostra a mensagem do serviço junto do integrador relido.
    private async Task DeactivateAsync()
    {
        if (_deactivation is not { IsSending: false } deactivation)
        {
            return;
        }

        var request = deactivation.Begin();
        var result = await Session.CallAsync((token, cancellation) =>
            Client.DeactivateAsync(token, request.ClientId, request.CurrentPassword, cancellation));
        if (result is null)
        {
            return;
        }

        await LoadListAsync();
        if (result.Problem is { } problem)
        {
            deactivation.Refused(problem, Loaded?.Items.FirstOrDefault(client => client.ClientId == request.ClientId));
            return;
        }

        _deactivation = null;
        _notice = $"Integrador {deactivation.Client.Name} desativado. Ele não emite novos tokens.";
    }

    public void Dispose()
    {
        _issued?.Close();
        _issued = null;
        _persisting.Dispose();
    }

    private sealed record PrerenderedState(CursorPage<ApiClient>? Loaded);
}
