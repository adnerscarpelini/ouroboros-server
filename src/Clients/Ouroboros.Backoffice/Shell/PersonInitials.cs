namespace Ouroboros.Backoffice.Shell;

// Iniciais de uma pessoa para avatares. Os contratos de Identity não têm nome de exibição: as iniciais vêm da parte
// local do e-mail (marina.alves → MA).
internal static class PersonInitials
{
    public static string Of(string email)
    {
        var local = email.Split('@')[0];
        var parts = local.Split(['.', '_', '-', '+'], StringSplitOptions.RemoveEmptyEntries);
        var initials = parts.Length >= 2
            ? $"{parts[0][0]}{parts[1][0]}"
            : local.Length >= 2 ? local[..2] : local;
        return initials.ToUpperInvariant();
    }
}
