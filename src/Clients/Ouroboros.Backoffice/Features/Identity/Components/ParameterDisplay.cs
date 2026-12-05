using System.Globalization;
using Ouroboros.Backoffice.Features.Identity.Models;

namespace Ouroboros.Backoffice.Features.Identity.Components;

// Apresentação dos parâmetros: máscara de sensíveis, agrupamento pelo prefixo da chave, identificadores encurtados e
// datas. Só formata o que a API devolveu; não decide regra de parâmetro.
internal static class ParameterDisplay
{
    public const string Mask = "••••••";

    // Rótulos dos prefixos conhecidos de Identity. Um prefixo novo aparece com o próprio nome até ganhar rótulo.
    private static readonly Dictionary<string, string> GroupLabels = new(StringComparer.Ordinal)
    {
        ["Identity:Lockout"] = "Bloqueio de conta",
        ["Identity:Registration"] = "Cadastro",
        ["Identity:PasswordReset"] = "Recuperação de senha",
        ["Identity:AdminInvitations"] = "Convites de administrador",
    };

    // Grupos na ordem em que aparecem na listagem (ExternalId crescente), com os itens na mesma ordem.
    public static IEnumerable<ParameterGroup> Groups(IEnumerable<SystemParameter> parameters) =>
        parameters
            .GroupBy(parameter => PrefixOf(parameter.Key), StringComparer.Ordinal)
            .Select(group => new ParameterGroup(group.Key, GroupLabels.GetValueOrDefault(group.Key, group.Key), [.. group]));

    // Prefixo é a chave sem o último segmento: Identity:Lockout:MaxFailedAttempts pertence a Identity:Lockout.
    public static string PrefixOf(string key)
    {
        var separator = key.LastIndexOf(':');
        return separator > 0 ? key[..separator] : key;
    }

    // ExternalId encurtado no meio (0192f…7a0b), como no padrão visual; o completo vai no title.
    public static string ShortId(Guid id)
    {
        var text = id.ToString();
        return $"{text[..5]}…{text[^4..]}";
    }

    // O backoffice roda no servidor e não conhece o fuso do navegador: o instante é mostrado em UTC, explícito. O
    // formato é fixo e usa a cultura invariante, porque a imagem do container roda em modo de globalização invariante,
    // sem as culturas (pt-BR inclusive).
    public static string Instant(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("dd'/'MM'/'yyyy HH':'mm", CultureInfo.InvariantCulture) + " UTC";

    public static string InstantIso(DateTimeOffset instant) => instant.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
}

internal sealed record ParameterGroup(string Prefix, string Label, IReadOnlyList<SystemParameter> Items);
