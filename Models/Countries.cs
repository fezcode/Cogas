namespace Cogas.Models;

public sealed record CountryOption(string Code, string Name)
{
    public override string ToString() => $"{Code}  ·  {Name}";
}

/// <summary>Regions IsThereAnyDeal serves prices for (ISO 3166-1 alpha-2).</summary>
public static class Countries
{
    public static readonly IReadOnlyList<CountryOption> All = new List<CountryOption>
    {
        new("AR", "Argentina"),
        new("AU", "Australia"),
        new("AT", "Austria"),
        new("AZ", "Azerbaijan"),
        new("BE", "Belgium"),
        new("BR", "Brazil"),
        new("BG", "Bulgaria"),
        new("CA", "Canada"),
        new("CL", "Chile"),
        new("CN", "China"),
        new("CO", "Colombia"),
        new("HR", "Croatia"),
        new("CZ", "Czechia"),
        new("DK", "Denmark"),
        new("EG", "Egypt"),
        new("EE", "Estonia"),
        new("FI", "Finland"),
        new("FR", "France"),
        new("GE", "Georgia"),
        new("DE", "Germany"),
        new("GR", "Greece"),
        new("HK", "Hong Kong"),
        new("HU", "Hungary"),
        new("IN", "India"),
        new("ID", "Indonesia"),
        new("IE", "Ireland"),
        new("IL", "Israel"),
        new("IT", "Italy"),
        new("JP", "Japan"),
        new("KZ", "Kazakhstan"),
        new("KR", "Korea"),
        new("LV", "Latvia"),
        new("LT", "Lithuania"),
        new("MY", "Malaysia"),
        new("MX", "Mexico"),
        new("NL", "Netherlands"),
        new("NZ", "New Zealand"),
        new("NO", "Norway"),
        new("PK", "Pakistan"),
        new("PE", "Peru"),
        new("PH", "Philippines"),
        new("PL", "Poland"),
        new("PT", "Portugal"),
        new("RO", "Romania"),
        new("RU", "Russia"),
        new("SA", "Saudi Arabia"),
        new("RS", "Serbia"),
        new("SG", "Singapore"),
        new("SK", "Slovakia"),
        new("SI", "Slovenia"),
        new("ZA", "South Africa"),
        new("ES", "Spain"),
        new("SE", "Sweden"),
        new("CH", "Switzerland"),
        new("TW", "Taiwan"),
        new("TH", "Thailand"),
        new("TR", "Türkiye"),
        new("UA", "Ukraine"),
        new("AE", "United Arab Emirates"),
        new("GB", "United Kingdom"),
        new("US", "United States"),
        new("VN", "Vietnam"),
    };

    public static CountryOption Find(string code) =>
        All.FirstOrDefault(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? All.First(c => c.Code == "US");
}
