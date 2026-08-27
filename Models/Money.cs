using System.Globalization;

namespace Cogas.Models;

/// <summary>
/// Formats the prices Steam reports. Steam sends an ISO currency code rather than a
/// locale, so the symbol is mapped explicitly: formatting 5.79 USD with the machine's
/// own culture would render it in the local currency's symbol and be simply wrong.
/// </summary>
public static class Money
{
    public static string Symbol(string? code) => (code ?? "").ToUpperInvariant() switch
    {
        "GBP" => "£",
        "USD" => "$",
        "EUR" => "€",
        "JPY" => "¥",
        "TRY" => "₺",
        "RUB" => "₽",
        "BRL" => "R$",
        "CAD" => "CA$",
        "AUD" => "A$",
        "" => "",
        // An unmapped code still reads correctly as "PLN 39.99".
        _ => code!.ToUpperInvariant() + " ",
    };

    /// <summary>
    /// Empty when there is no price to show, which is not the same as free — a game
    /// Steam gave no price_overview for is unknown, not a giveaway.
    /// </summary>
    public static string Format(decimal? price, string? currency, bool freeWhenNull = false)
    {
        if (freeWhenNull) return "Free";
        if (price == null) return "";
        return Symbol(currency) + price.Value.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
