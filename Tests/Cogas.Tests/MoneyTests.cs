using System.Globalization;
using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData("GBP", "£")]
    [InlineData("usd", "$")]
    [InlineData("EUR", "€")]
    [InlineData("TRY", "₺")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void MapsKnownCurrencyCodes(string? code, string expected) =>
        Assert.Equal(expected, Money.Symbol(code));

    [Fact]
    public void UnmappedCodeFallsBackToTheCodeItself() =>
        Assert.Equal("PLN 39.99", Money.Format(39.99m, "PLN"));

    [Fact]
    public void FormatsWithTwoDecimals() =>
        Assert.Equal("$5.79", Money.Format(5.79m, "USD"));

    [Fact]
    public void NoPriceIsEmptyNotFree()
    {
        // A game Steam gave no price_overview for is unknown, not a giveaway.
        Assert.Equal("", Money.Format(null, "USD"));
    }

    [Fact]
    public void FreeIsExplicit() =>
        Assert.Equal("Free", Money.Format(null, "USD", freeWhenNull: true));

    [Fact]
    public void DecimalSeparatorDoesNotFollowTheMachineCulture()
    {
        // Steam reports a currency code, not a locale. On a comma-decimal machine
        // "5,79" beside a "$" would be wrong.
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("$5.79", Money.Format(5.79m, "USD"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
