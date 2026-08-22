namespace Cogas.Models;

/// <summary>A non-store game the user added by hand (emulator, itch build, DRM-free exe...).</summary>
public sealed class CustomGame
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string? Args { get; set; }
    public string? CoverPath { get; set; }
}
