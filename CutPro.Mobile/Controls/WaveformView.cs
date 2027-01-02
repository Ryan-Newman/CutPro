using CutPro;

namespace CutPro.Mobile;

/// <summary>Draws a real peak envelope. Peaks come from the sample file or a decoded import.</summary>
public sealed class WaveformView : GraphicsView
{
    public WaveformView(float[] peaks, Color color, double height = 16)
    {
        HeightRequest = height;
        Drawable = new WaveDrawable(peaks, color);
        BackgroundColor = Colors.Transparent;
    }

    sealed class WaveDrawable : IDrawable
    {
        readonly float[] peaks;
        readonly Color color;
        public WaveDrawable(float[] peaks, Color color) { this.peaks = peaks; this.color = color; }

        public void Draw(ICanvas canvas, RectF dirty)
        {
            if (peaks.Length == 0 || dirty.Width < 2) return;
            canvas.FillColor = color;
            float bw = dirty.Width / peaks.Length;
            for (int i = 0; i < peaks.Length; i++)
            {
                float h = Math.Max(2, peaks[i] * dirty.Height);
                float x = dirty.X + i * bw + bw * 0.2f;
                canvas.FillRoundedRectangle(x, dirty.Y + (dirty.Height - h) / 2, Math.Max(1, bw * 0.6f), h, bw * 0.3f);
            }
        }
    }
}
