using System.Net.Http.Headers;

namespace Ouroboros.Backoffice.Infrastructure;

// Envio de uma requisição ao gateway, comum às rotas de sessão e aos clientes de cada Feature: sucesso lido pelo
// chamador, recusa traduzida do ProblemDetails e indisponibilidade (conexão recusada ou prazo esgotado) como problema,
// nunca como exceção para a tela. Chamadas que alteram estado não são repetidas (docs/architecture/backoffice.md).
internal sealed class GatewayHttp(IHttpClientFactory clientFactory)
{
    public async Task<GatewayResult<T>> SendAsync<T>(
        Func<HttpRequestMessage> createRequest,
        Func<HttpResponseMessage, CancellationToken, Task<T?>> readSuccess,
        CancellationToken cancellationToken)
    {
        using var client = clientFactory.CreateClient(GatewayClient.Name);
        using var request = createRequest();
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var value = await readSuccess(response, cancellationToken);
                return value is null ? GatewayResult<T>.Failure(GatewayProblem.Unavailable()) : GatewayResult<T>.Success(value);
            }

            return GatewayResult<T>.Failure(await GatewayProblem.FromResponseAsync(response, cancellationToken));
        }
        catch (HttpRequestException)
        {
            return GatewayResult<T>.Failure(GatewayProblem.Unavailable());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Prazo do HttpClient (Backoffice:Gateway:Timeout) esgotado: o gateway não respondeu a tempo.
            return GatewayResult<T>.Failure(GatewayProblem.Unavailable());
        }
    }

    // Requisição autenticada com o access token do store do servidor; o token não sai do backoffice por outro caminho.
    public static HttpRequestMessage Authorized(HttpMethod method, string path, string accessToken, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }
}
