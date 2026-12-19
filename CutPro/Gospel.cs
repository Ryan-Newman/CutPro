using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>A short public-domain (KJV) verse for graphics and the Bible Page Turn overlay.</summary>
public readonly record struct Verse(string Ref, string Text);

/// <summary>Gospel / Bible graphics: verses, a parchment page bitmap (preview = export), and the turning-page overlay.</summary>
public static class Gospel
{
    public static readonly Verse[] Verses =
    {
        new("John 3:16", "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish, but have everlasting life."),
        new("John 14:6", "I am the way, the truth, and the life: no man cometh unto the Father, but by me."),
        new("John 1:1", "In the beginning was the Word, and the Word was with God, and the Word was God."),
        new("Romans 10:9", "If thou shalt confess with thy mouth the Lord Jesus, and shalt believe in thine heart that God hath raised him from the dead, thou shalt be saved."),
        new("Romans 8:28", "And we know that all things work together for good to them that love God, to them who are the called according to his purpose."),
        new("Ephesians 2:8", "For by grace are ye saved through faith; and that not of yourselves: it is the gift of God."),
        new("Matthew 11:28", "Come unto me, all ye that labour and are heavy laden, and I will give you rest."),
        new("Philippians 4:13", "I can do all things through Christ which strengtheneth me."),
        new("Psalm 23:1", "The Lord is my shepherd; I shall not want."),
        new("Isaiah 40:31", "They that wait upon the Lord shall renew their strength; they shall mount up with wings as eagles."),
        new("Isaiah 53:5", "But he was wounded for our transgressions, he was bruised for our iniquities: the chastisement of our peace was upon him; and with his stripes we are healed."),
        new("Genesis 1:1", "In the beginning God created the heaven and the earth."),
        new("2 Timothy 3:16", "All scripture is given by inspiration of God, and is profitable for doctrine, for reproof, for correction, for instruction in righteousness."),
        new("Proverbs 3:5", "Trust in the Lord with all thine heart; and lean not unto thine own understanding."),
        new("Joshua 1:9", "Be strong and of a good courage; be not afraid, neither be thou dismayed: for the Lord thy God is with thee whithersoever thou goest."),
        new("Psalm 46:10", "Be still, and know that I am God: I will be exalted among the heathen, I will be exalted in the earth."),
        new("Matthew 5:16", "Let your light so shine before men, that they may see your good works, and glorify your Father which is in heaven."),
        new("Galatians 5:22", "But the fruit of the Spirit is love, joy, peace, longsuffering, gentleness, goodness, faith."),
        new("Hebrews 11:1", "Now faith is the substance of things hoped for, the evidence of things not seen."),
        new("1 Corinthians 13:4", "Charity suffereth long, and is kind; charity envieth not; charity vaunteth not itself, is not puffed up."),
        new("Psalm 119:105", "Thy word is a lamp unto my feet, and a light unto my path."),
        new("Jeremiah 29:11", "For I know the thoughts that I think toward you, saith the Lord, thoughts of peace, and not of evil, to give you an expected end."),
        new("Colossians 3:23", "And whatsoever ye do, do it heartily, as to the Lord, and not unto men."),
        new("1 John 4:19", "We love him, because he first loved us."),
        new("Psalm 27:1", "The Lord is my light and my salvation; whom shall I fear? the Lord is the strength of my life; of whom shall I be afraid?"),
        new("Isaiah 41:10", "Fear thou not; for I am with thee: be not dismayed; for I am thy God: I will strengthen thee; yea, I will help thee."),
        new("Matthew 6:33", "But seek ye first the kingdom of God, and his righteousness; and all these things shall be added unto you."),
        new("Acts 1:8", "But ye shall receive power, after that the Holy Ghost is come upon you: and ye shall be witnesses unto me."),
        new("Revelation 21:4", "And God shall wipe away all tears from their eyes; and there shall be no more death, neither sorrow, nor crying, neither shall there be any more pain."),
        new("Luke 6:31", "And as ye would that men should do to you, do ye also to them likewise."),
        new("James 1:17", "Every good gift and every perfect gift is from above, and cometh down from the Father of lights."),
        new("Psalm 100:1", "Make a joyful noise unto the Lord, all ye lands."),
    };

    /// <summary>Today's verse (stable for the calendar day in local time) — for the status-bar scripture strip.</summary>
    public static Verse Daily(DateTime? day = null)
    {
        var d = day ?? DateTime.Today;
        int i = Math.Abs(HashCode.Combine(d.Year, d.Month, d.Day)) % Verses.Length;
        return Verses[i];
    }

    public static Verse Of(string reference) => Verses.FirstOrDefault(v => v.Ref.Equals(reference, StringComparison.OrdinalIgnoreCase), Verses[0]);

    /// <summary>John 3:16 unless the timeline already names another verse from <see cref="Verses"/> (a title, a graphic, the publishing scripture).</summary>
    public static Verse For(Editor? ed)
    {
        if (ed != null)
            foreach (var c in ed.Clips)
            {
                foreach (var s in new[] { c.Text }.Concat(c.Shapes?.Select(x => x.Text) ?? Array.Empty<string>()))
                    if (!string.IsNullOrWhiteSpace(s))
                        foreach (var v in Verses)
                            if (s.Contains(v.Ref, StringComparison.OrdinalIgnoreCase)) return v;
            }
        return Verses[0];
    }

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

    /// <summary>A parchment page with the verse, logical canvas size. Frozen; reused while the verse and size stay the same.</summary>
    public static BitmapSource PageBitmap(int w, int h, Verse verse)
    {
        lock (pageGate)
        {
            if (pageBmp != null && pageW == w && pageH == h && pageRef == verse.Ref) return pageBmp;
            pageBmp = DrawPage(w, h, verse); pageW = w; pageH = h; pageRef = verse.Ref;
            return pageBmp;
        }
    }
    static readonly object pageGate = new();
    static BitmapSource? pageBmp; static int pageW, pageH; static string pageRef = "";

    static BitmapSource DrawPage(int w, int h, Verse verse)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(B("#FF1A140C"), null, new Rect(0, 0, w, h));
            double m = Math.Min(w, h) * 0.08, pw = w - 2 * m, ph = h - 2 * m;
            var page = new RectangleGeometry(new Rect(m, m, pw, ph), 10, 10);
            var fill = new LinearGradientBrush(C("#FFF6E4C1"), C("#FFE8C98A"), new Point(0, 0), new Point(1, 1)); fill.Freeze();
            dc.DrawGeometry(fill, new Pen(B("#FF8A6A32"), 2), page);
            dc.PushClip(page);
            for (int i = 0; i < 9; i++)
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(28, 90, 60, 20)), 1), new Point(m + pw * 0.08, m + ph * (0.18 + i * 0.08)), new Point(m + pw * 0.92, m + ph * (0.18 + i * 0.08)));
            var gold = B("#FFB8860B");
            dc.DrawGeometry(gold, null, new CombinedGeometry(GeometryCombineMode.Union,
                new RectangleGeometry(new Rect(w / 2 - 7, m + ph * 0.08, 14, ph * 0.12), 2, 2),
                new RectangleGeometry(new Rect(w / 2 - 22, m + ph * 0.11, 44, 12), 2, 2)));
            var type = new Typeface(new FontFamily("Georgia"), FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);
            var body = new FormattedText(verse.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, Math.Max(18, h * 0.038), B("#FF3A2410"), 1.0)
            { MaxTextWidth = pw * 0.78, MaxTextHeight = ph * 0.55, Trimming = TextTrimming.WordEllipsis, TextAlignment = TextAlignment.Center };
            dc.DrawText(body, new Point(m + pw * 0.11, m + ph * 0.28));
            var refType = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var rf = new FormattedText(verse.Ref, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, refType, Math.Max(16, h * 0.032), gold, 1.0)
            { MaxTextWidth = pw * 0.8, TextAlignment = TextAlignment.Center };
            dc.DrawText(rf, new Point(m + pw * 0.1, m + ph * 0.82));
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv); rtb.Freeze();
        return rtb;
    }

    /// <summary>Writes the page PNG the exporter overlays during Bible Page Turn (output pixels).</summary>
    public static string WritePagePng(int w, int h, Verse verse, List<string> temps)
    {
        string file = Path.Combine(Path.GetTempPath(), $"vedit_biblepage_{Guid.NewGuid().ToString("N")[..8]}.png");
        temps.Add(file);
        Exporter.Sta(() =>
        {
            var bmp = DrawPage(w, h, verse);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(file); enc.Save(fs);
        });
        return file;
    }
}
