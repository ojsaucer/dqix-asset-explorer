using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DqixAvalonia.Controls;

/// <summary>Subtle dark checkerboard behind previews so transparent pixels stay visible.</summary>
public sealed class Checkerboard : Control
{
    private static readonly IBrush Dark = new SolidColorBrush(Color.Parse("#0C141C"));
    private static readonly IBrush Light = new SolidColorBrush(Color.Parse("#101A23"));
    private const double Cell = 12;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Dark, bounds);
        var columns = (int)Math.Ceiling(bounds.Width / Cell);
        var rows = (int)Math.Ceiling(bounds.Height / Cell);
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                if (((x + y) & 1) == 0)
                {
                    context.FillRectangle(Light, new Rect(x * Cell, y * Cell, Cell, Cell));
                }
            }
        }
    }
}
