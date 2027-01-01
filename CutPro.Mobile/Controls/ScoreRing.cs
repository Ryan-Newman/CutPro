using Microsoft.Maui.Graphics;

namespace CutPro.Mobile;

/// <summary>Spec score ring: track, progress arc, and the number centered in the ring.</summary>
public sealed class ScoreRing : GraphicsView
{
    readonly double fraction;
    readonly string label;
    readonly Color color;
    readonly Color track;
    readonly Color text;
    readonly float stroke;

    public ScoreRing(double fraction, double size, string label, Color color, Color track, Color text, float stroke = 4)
    {
        this.fraction = Math.Clamp(fraction, 0, 1);
        this.label = label;
        this.color = color;
        this.track = track;
        this.text = text;
        this.stroke = stroke;
        WidthRequest = size;
        HeightRequest = size;
        Drawable = new RingDrawable(this);
        BackgroundColor = Colors.Transparent;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
    }

    sealed class RingDrawable : IDrawable
    {
        readonly ScoreRing ring;
        public RingDrawable(ScoreRing ring) => this.ring = ring;

        public void Draw(ICanvas canvas, RectF dirty)
        {
            float size = Math.Min(dirty.Width, dirty.Height);
            float sw = ring.stroke;
            float r = (size - sw) / 2f;
            float cx = dirty.X + dirty.Width / 2f;
            float cy = dirty.Y + dirty.Height / 2f;
            canvas.StrokeSize = sw;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeColor = ring.track;
            canvas.DrawCircle(cx, cy, r);
            canvas.StrokeColor = ring.color;
            float sweep = (float)(360 * ring.fraction);
            if (sweep > 0.5f)
                canvas.DrawArc(cx - r, cy - r, r * 2, r * 2, 90, 90 - sweep, false, false);
            canvas.FontColor = ring.text;
            canvas.FontSize = size * 0.32f;
            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            canvas.DrawString(ring.label, dirty.X, dirty.Y, dirty.Width, dirty.Height, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
