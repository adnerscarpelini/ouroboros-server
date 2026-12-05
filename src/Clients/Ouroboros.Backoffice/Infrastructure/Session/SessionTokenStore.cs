using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Store em memória dos tokens, indexado pela chave aleatória que o cookie do backoffice carrega. Reiniciar o processo
// encerra todas as sessões (decisão aceita em docs/architecture/backoffice.md); várias réplicas exigiriam store
// distribuído. Sessões com refresh token vencido são descartadas ao criar uma nova, para o dicionário não crescer.
internal sealed class SessionTokenStore(TimeProvider time)
{
    private readonly ConcurrentDictionary<string, SessionEntry> _sessions = new(StringComparer.Ordinal);

    public string Create(SessionTokens tokens)
    {
        RemoveExpired();

        // 32 bytes aleatórios: a chave não deriva dos tokens e não permite chegar a eles.
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _sessions[key] = new SessionEntry(tokens);
        return key;
    }

    public bool TryGet(string key, [NotNullWhen(true)] out SessionEntry? entry)
    {
        if (_sessions.TryGetValue(key, out entry) && entry.Tokens.RefreshTokenExpiresAt > time.GetUtcNow())
        {
            return true;
        }

        Remove(key);
        entry = null;
        return false;
    }

    public bool Contains(string key) => TryGet(key, out _);

    public SessionTokens? Remove(string key) =>
        _sessions.TryRemove(key, out var entry) ? entry.Tokens : null;

    private void RemoveExpired()
    {
        var now = time.GetUtcNow();
        foreach (var (key, entry) in _sessions)
        {
            if (entry.Tokens.RefreshTokenExpiresAt <= now)
            {
                _sessions.TryRemove(key, out _);
            }
        }
    }
}

// Uma sessão do backoffice. O semáforo serializa a renovação: o refresh token é de uso único, e duas renovações
// simultâneas com o mesmo token fariam o Identity revogar a sessão inteira (docs/identity/refresh-token-reuse.md).
internal sealed class SessionEntry(SessionTokens tokens)
{
    private SessionTokens _tokens = tokens;

    public SemaphoreSlim RenewalGate { get; } = new(1, 1);

    public SessionTokens Tokens
    {
        get => Volatile.Read(ref _tokens);
        set => Volatile.Write(ref _tokens, value);
    }
}
