namespace Ouroboros.Backoffice.Infrastructure.Session;

// Par de tokens devolvido pelo login ou pela renovação do canal administrativo. Fica só no store do servidor: nunca vai
// para cookie, storage do navegador, HTML ou log. O access token é opaco para o backoffice, que não o decodifica.
internal sealed record SessionTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt)
{
    // Sem ToString com os valores: um log ou exceção que imprima o record não vaza os tokens.
    public override string ToString() =>
        $"{nameof(SessionTokens)} {{ AccessTokenExpiresAt = {AccessTokenExpiresAt:O}, RefreshTokenExpiresAt = {RefreshTokenExpiresAt:O} }}";
}
