namespace DqixAvalonia.Models;

public sealed class AppPreferences
{
    public double NavWidth { get; set; } = 220;
    public double BrowserWidth { get; set; } = 300;
    public bool NavCollapsed { get; set; }
    public bool BrowserCollapsed { get; set; }
    public int MonsterGridColumns { get; set; } = 3;
    public string LastCategory { get; set; } = "monsters";
    public string? LastWorkspace { get; set; }
    public string? LastSelectedAssetId { get; set; }
    public List<string> FavoriteIds { get; set; } = new();
    public List<string> RecentIds { get; set; } = new();
}
