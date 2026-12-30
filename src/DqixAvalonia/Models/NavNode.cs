namespace DqixAvalonia.Models;

public sealed class NavNode : ObservableObject
{
    private bool _isSelected;
    private string _countText = "";

    public required string Id { get; init; }
    public required string Label { get; init; }
    public string Group { get; init; } = "Library";
    public string Glyph { get; init; } = "";
    public string IconKey { get; init; } = "";
    public string AutomationId => "Nav_" + Id;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string CountText
    {
        get => _countText;
        set => SetProperty(ref _countText, value);
    }
}

public sealed class NavGroup
{
    public required string Title { get; init; }
    public List<NavNode> Items { get; init; } = new();
}
