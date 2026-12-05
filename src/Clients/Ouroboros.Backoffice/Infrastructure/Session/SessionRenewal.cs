namespace Ouroboros.Backoffice.Infrastructure.Session;

// Entrega um access token válido para a sessão, renovando-o pelo AdminGateway quando falta pouco para expirar, conforme
// o accessTokenExpiresAt devolvido pelo Identity. Refresh token recusado encerra a sessão local; indisponibilidade do
// gateway não encerra: enquanto o access token atual valer, ele continua em uso.
internal sealed class SessionRenewal(SessionTokenStore store, AdminSessionApi api, TimeProvider time, ILogger<SessionRenewal> logger)
{
    // Antecedência da renovação. Cobre a latência da chamada seguinte e pequenas diferenças de relógio.
    public static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(1);

    public async Task<SessionAccess> GetAccessAsync(string sessionKey, CancellationToken cancellationToken)
    {
        if (!store.TryGet(sessionKey, out var entry))
        {
            return SessionAccess.Ended;
        }

        if (!NeedsRenewal(entry.Tokens))
        {
            return SessionAccess.Active(entry.Tokens.AccessToken);
        }

        await entry.RenewalGate.WaitAsync(cancellationToken);
        try
        {
            // Outra requisição da mesma sessão pode ter renovado enquanto esta esperava: o token é de uso único.
            if (!store.TryGet(sessionKey, out _))
            {
                return SessionAccess.Ended;
            }

            var current = entry.Tokens;
            if (!NeedsRenewal(current))
            {
                return SessionAccess.Active(current.AccessToken);
            }

            var renewed = await api.RefreshAsync(current.RefreshToken, cancellationToken);
            if (renewed.Value is { } tokens)
            {
                entry.Tokens = tokens;
                return SessionAccess.Active(tokens.AccessToken);
            }

            if (renewed.Problem is { IsUnavailable: true } problem)
            {
                logger.LogWarning("Renovação da sessão do backoffice indisponível no gateway (traceId {TraceId}).", problem.TraceId);
                return current.AccessTokenExpiresAt > time.GetUtcNow()
                    ? SessionAccess.Active(current.AccessToken)
                    : SessionAccess.Unavailable(problem);
            }

            logger.LogInformation("Refresh token recusado pelo Identity ({Status}); sessão do backoffice encerrada.", renewed.Problem?.Status);
            store.Remove(sessionKey);
            return SessionAccess.Ended;
        }
        finally
        {
            entry.RenewalGate.Release();
        }
    }

    private bool NeedsRenewal(SessionTokens tokens) => tokens.AccessTokenExpiresAt - time.GetUtcNow() <= RenewalMargin;
}

// Situação da sessão para uma chamada autenticada ao gateway.
internal sealed record SessionAccess(string? AccessToken, GatewayProblem? Problem)
{
    public static SessionAccess Ended { get; } = new(null, null);

    public bool IsEnded => AccessToken is null && Problem is null;

    public static SessionAccess Active(string accessToken) => new(accessToken, null);

    public static SessionAccess Unavailable(GatewayProblem problem) => new(null, problem);

    public override string ToString() => IsEnded ? "Ended" : Problem is null ? "Active" : "Unavailable";
}
