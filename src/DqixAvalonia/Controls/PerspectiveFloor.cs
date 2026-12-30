using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DqixAvalonia.Controls;

/// <summary>Backdrop only: paints a restrained perspective floor grid behind the preview stage.</summary>
public sealed class PerspectiveFloor : Control
{
    private static readonly IBrush FloorGlow = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(0, 55, 96, 112), 0),
            new GradientStop(Color.FromArgb(95, 27, 54, 70), 0.55),
            new GradientStop(Color.FromArgb(30, 8, 14, 22), 1)
        }
    };

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 10 || h < 10) return;
        var horizon = h * 0.52;
        using (context.PushClip(new Rect(0, horizon, w, h - horizon)))
        {
            context.DrawRectangle(FloorGlow, null, new Rect(0, horizon, w, h - horizon));
            var vanishing = new Point(w * 0.5, horizon);
            for (var i = -9; i <= 9; i++)
            {
                var t = i / 9.0;
                var alpha = (byte)Math.Clamp((int)(34 - Math.Abs(t) * 16), 10, 36);
                var bottomX = w * 0.5 + t * w * 0.95;
                context.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(alpha, 108, 158, 182)), 1), vanishing, new Point(bottomX, h));
            }

            for (var i = 1; i <= 9; i++)
            {
                var f = i / 9.0;
                var y = horizon + (h - horizon) * Math.Pow(f, 1.9);
                var alpha = (byte)Math.Clamp((int)(16 + f * 34), 12, 56);
                context.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(alpha, 108, 158, 182)), 1), new Point(0, y), new Point(w, y));
            }
        }

        context.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(64, 112, 166, 190)), 1), new Point(0, horizon), new Point(w, horizon));
    }
}
