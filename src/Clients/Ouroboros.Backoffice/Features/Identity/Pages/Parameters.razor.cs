using Microsoft.AspNetCore.Components;
using Ouroboros.Backoffice.Features.Identity.Client;
using Ouroboros.Backoffice.Features.Identity.Components;
using Ouroboros.Backoffice.Features.Identity.Models;
using Ouroboros.Backoffice.Infrastructure;
using Ouroboros.Backoffice.Infrastructure.Session;

namespace Ouroboros.Backoffice.Features.Identity.Pages;

// Parâmetros de Identity (#135): lista agrupada pelo prefixo da chave, painel do parâmetro escolhido (?key=) com
// edição do valor e histórico. A seleção fica na URL, então cada linha é um link e o detalhe abre direto por endereço.
// Listagem e histórico lidos na pré-renderização seguem para o circuito pelo estado persistido, sem nova chamada; o
// estado persistido vai no HTML e por isso só contém o que a tela pode mostrar (sensíveis já sem valor). O estado usa
// PersistentComponentState diretamente porque [PersistentState] exige propriedade pública, e os modelos são internos.
public partial class Parameters : IDisposable
{
    private const string Route = "identity/parameters";
    private const string StateKey = "identity-parameters";

    private GatewayProblem? _listProblem;
    private GatewayProblem? _historyProblem;
    private GatewayProblem? _selectionProblem;
    private ParameterEdit? _edit;
    private bool _loadingMore;
    private bool _loadingMoreHistory;
    private PersistingComponentStateSubscription _persisting;

    [Inject]
    private BackofficeSession Session { get; set; } = default!;

    [Inject]
    private ParametersClient Client { get; set; } = default!;

    [Inject]
    private PersistentComponentState ApplicationState { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "key")]
    private string? Key { get; set; }

    private CursorPage<SystemParameter>? Loaded { get; set; }

    private CursorPage<ParameterRevision>? History { get; set; }

    private string? HistoryKey { get; set; }

    // Campos do formulário do parâmetro escolhido; só lidos com o painel aberto.
    private ParameterEditInput Input => _edit!.Input;

    private static string HrefFor(string key) => $"{Route}?key={Uri.EscapeDataString(key)}";

    protected override async Task OnInitializedAsync()
    {
        _persisting = ApplicationState.RegisterOnPersisting(() =>
        {
            ApplicationState.PersistAsJson(StateKey, new PrerenderedState(Loaded, History, HistoryKey));
            return Task.CompletedTask;
        });

        if (ApplicationState.TryTakeFromJson<PrerenderedState>(StateKey, out var restored) && restored is not null)
        {
            (Loaded, History, HistoryKey) = (restored.Loaded, restored.History, restored.HistoryKey);
        }

        if (Loaded is null)
        {
            var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, null, cancellation));
            Loaded = result?.Value;
            _listProblem = result?.Problem;
        }
    }

    // A cada troca de ?key=, o painel passa ao parâmetro escolhido e o histórico é lido de novo.
    protected override async Task OnParametersSetAsync()
    {
        if (Key is null)
        {
            _edit = null;
            _selectionProblem = null;
            return;
        }

        if (_edit?.Parameter.Key == Key)
        {
            return;
        }

        _selectionProblem = null;
        var parameter = Loaded?.Items.FirstOrDefault(item => item.Key == Key);
        if (parameter is null && Loaded is not null)
        {
            // Endereço direto para um parâmetro de uma página ainda não carregada.
            var found = await FindAsync(Key);
            parameter = found?.Value;
            _selectionProblem = found?.Problem;
        }

        _edit = parameter is null ? null : new ParameterEdit(parameter);
        if (_edit is not null && (HistoryKey != Key || History is null))
        {
            await LoadHistoryAsync(Key);
        }
    }

    private async Task LoadMoreAsync()
    {
        if (Loaded is not { HasMore: true, NextCursor: { } after })
        {
            return;
        }

        _loadingMore = true;
        var result = await Session.CallAsync((token, cancellation) => Client.ListAsync(token, after, cancellation));
        _loadingMore = false;
        if (result?.Value is { } next)
        {
            Loaded = Loaded.Append(next);
        }

        _listProblem = result?.Problem;
    }

    private async Task LoadHistoryAsync(string key)
    {
        History = null;
        HistoryKey = key;
        var result = await Session.CallAsync((token, cancellation) => Client.GetHistoryAsync(token, key, null, cancellation));
        if (HistoryKey == key)
        {
            History = result?.Value;
            _historyProblem = result?.Problem;
        }
    }

    private async Task LoadMoreHistoryAsync()
    {
        if (History is not { HasMore: true, NextCursor: { } after } || HistoryKey is not { } key)
        {
            return;
        }

        _loadingMoreHistory = true;
        var result = await Session.CallAsync((token, cancellation) => Client.GetHistoryAsync(token, key, after, cancellation));
        _loadingMoreHistory = false;
        if (HistoryKey == key && result?.Value is { } next)
        {
            History = History.Append(next);
        }

        _historyProblem = result?.Problem;
    }

    // Envia a revisão lida. Sucesso e conflito releem o parâmetro (nova revisão na lista e no painel) e o histórico;
    // recusas deixam tudo como está, com o valor digitado no campo.
    private async Task SaveAsync()
    {
        if (_edit is not { IsSaving: false } edit)
        {
            return;
        }

        var save = edit.BeginSave();
        var result = await Session.CallAsync((token, cancellation) =>
            Client.ChangeValueAsync(token, save.Key, save.Revision, save.Value, save.CurrentPassword, cancellation));
        if (result is null)
        {
            return;
        }

        if (result.Problem is { Status: not StatusCodes.Status409Conflict } refusal)
        {
            edit.Refused(refusal);
            return;
        }

        var current = await FindAsync(save.Key);
        if (current is null)
        {
            return;
        }

        if (current.Value is { } parameter)
        {
            Replace(parameter);
        }

        if (result.Problem is { } conflict)
        {
            edit.Conflicted(conflict, current.Value);
        }
        else
        {
            edit.Saved(current.Value, current.Problem);
        }

        if (_edit == edit)
        {
            await LoadHistoryAsync(save.Key);
        }
    }

    private Task<GatewayResult<SystemParameter>?> FindAsync(string key) =>
        Session.CallAsync((token, cancellation) => Client.FindAsync(token, key, cancellation));

    private void Replace(SystemParameter parameter)
    {
        if (Loaded is not null)
        {
            Loaded = Loaded with
            {
                Items = [.. Loaded.Items.Select(item => item.Key == parameter.Key ? parameter : item)],
            };
        }
    }

    public void Dispose() => _persisting.Dispose();

    private sealed record PrerenderedState(
        CursorPage<SystemParameter>? Loaded,
        CursorPage<ParameterRevision>? History,
        string? HistoryKey);
}
