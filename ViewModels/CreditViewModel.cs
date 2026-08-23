using System.Reactive;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One service or project Cogas leans on, credited in the About panel.</summary>
public sealed class CreditViewModel
{
    public string Name { get; }
    public string Role { get; }
    public bool HasLink { get; }
    public ReactiveCommand<Unit, Unit> OpenCommand { get; }

    public CreditViewModel(string name, string role, string? url)
    {
        Name = name;
        Role = role;
        HasLink = !string.IsNullOrEmpty(url);
        OpenCommand = ReactiveCommand.Create(() =>
        {
            if (url != null) Launcher.OpenUrl(url);
        });
    }

    public static List<CreditViewModel> All() => new()
    {
        new("IsThereAnyDeal", "Store prices, deals and wishlist tracking", "https://isthereanydeal.com"),
        new("Steam Web API", "Owned library sync and Metacritic scores", "https://steamcommunity.com/dev"),
        new("Wikidata", "Critic scores for games Steam does not sell", "https://www.wikidata.org"),
        new("Microsoft Store catalog", "Identifies installed Xbox and Store games", "https://www.microsoft.com/store/apps"),
        new("RAWG", "Optional extra critic score coverage", "https://rawg.io"),
        new("Simple Icons", "Platform marks, released under CC0", "https://simpleicons.org"),
        new("Avalonia UI", "The cross-platform interface toolkit", "https://avaloniaui.net"),
    };
}
