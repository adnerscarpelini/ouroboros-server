using System.Globalization;

namespace Ouroboros.Backoffice.Shared;

// Formatos fixos, sem cultura (o backoffice não procura culturas nomeadas), comuns ao Shell e às Features.
internal static class DisplayFormat
{
    // Tempo restante curto: 5h 42m, 38 min; dias só acima de 24 horas (o prazo de aprovação de um convite começa em
    // 24h 00m), como 2d 4h.
    public static string Remaining(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "vencido";
        }

        var minutes = (int)Math.Ceiling(remaining.TotalMinutes);
        return minutes switch
        {
            < 60 => $"{minutes} min",
            <= 24 * 60 => $"{minutes / 60}h {minutes % 60:00}m",
            _ => $"{minutes / (24 * 60)}d {minutes / 60 % 24}h",
        };
    }

    // Contagem com ponto como separador de milhar, como no português: 12.480.
    public static string Count(int value) =>
        value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    // Singular para 1 e plural para os demais, com o número na frente; zero vira o texto de "nenhum".
    public static string Quantity(int value, string none, string singular, string plural) => value switch
    {
        0 => none,
        1 => $"1 {singular}",
        _ => $"{Count(value)} {plural}",
    };
}
