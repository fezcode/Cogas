using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class ReviewMatchTests
{
    [Theory]
    // Exact and case/punctuation-insensitive matches.
    [InlineData("Portal 2", "Portal 2")]
    [InlineData("WATCH_DOGS2", "Watch_Dogs® 2")]
    [InlineData("FarCry 4", "Far Cry® 4")]
    [InlineData("The Witcher 3: Wild Hunt", "The Witcher® 3: Wild Hunt")]
    // Storefronts append edition names to the same game.
    [InlineData("Hitman GO", "Hitman GO: Definitive Edition")]
    [InlineData("Age of Empires IV", "Age of Empires IV: Anniversary Edition")]
    [InlineData("Sea of Thieves", "Sea of Thieves: 2026 Edition")]
    [InlineData("Dishonored", "Dishonored - Game of the Year Edition")]
    public void AcceptsSameGame(string query, string candidate) =>
        Assert.True(ReviewService.IsSameGame(query, candidate));

    [Theory]
    // A sequel is a different game — this is what produced a wrong score before.
    [InlineData("Hades", "Hades II")]
    [InlineData("Portal", "Portal 2")]
    [InlineData("Fallout", "Fallout 76")]
    // A title that merely contains the query is not the same game.
    [InlineData("Alan Wake 2", "Beat Saber - Monstercat Mixtape 2 - Alan Walker - \"Wake Up\"")]
    [InlineData("Doom", "Doom Eternal")]
    // Unrelated results must never match.
    [InlineData("Forza Horizon 5", "Forza Motorsport")]
    [InlineData("Hades", "")]
    public void RejectsDifferentGame(string query, string candidate) =>
        Assert.False(ReviewService.IsSameGame(query, candidate));
}
