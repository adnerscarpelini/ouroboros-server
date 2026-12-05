using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ouroboros.Backoffice.Infrastructure;

// Recusa ou falha de uma chamada ao gateway, pronta para a tela. O título é o do ProblemDetails do serviço, que é a
// resposta autoritativa (docs/architecture/backoffice.md); o backoffice não reescreve a mensagem nem infere o motivo.
// Indisponibilidade (502, 504, conexão recusada ou prazo esgotado) aparece como serviço indisponível, com o traceId.
internal sealed record GatewayProblem(int? Status, string Title, string? TraceId, bool IsUnavailable)
{
    public const string UnavailableTitle = "Serviço indisponível. Tente novamente em instantes.";
    private const string FallbackTitle = "Não foi possível concluir a solicitação.";

    public static GatewayProblem Unavailable(string? traceId = null) =>
        new(null, UnavailableTitle, traceId ?? CurrentTraceId(), IsUnavailable: true);

    public static async Task<GatewayProblem> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await ReadProblemAsync(response, cancellationToken);
        var traceId = string.IsNullOrWhiteSpace(body?.TraceId) ? CurrentTraceId() : body.TraceId;
        if (response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout or HttpStatusCode.ServiceUnavailable)
        {
            return Unavailable(traceId);
        }

        var title = string.IsNullOrWhiteSpace(body?.Title) ? FallbackTitle : body.Title;
        return new GatewayProblem((int)response.StatusCode, title, traceId, IsUnavailable: false);
    }

    // O traceId da requisição atual é o mesmo propagado ao gateway pelo traceparent, então serve para achar os logs
    // mesmo quando o gateway não respondeu.
    private static string? CurrentTraceId() => Activity.Current?.Id;

    private static async Task<ProblemBody?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentType?.MediaType is not ("application/problem+json" or "application/json"))
        {
            return null;
        }

        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemBody>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record ProblemBody(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("traceId")] string? TraceId);
}
