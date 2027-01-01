using System.Globalization;

namespace CutPro;

/// <summary>Portable Phase 3 helpers for the Avalonia shell: caption cues, speech cleanup, 9:16 reframe, and the posting calendar.</summary>
public static class DesktopFeatures
{
    public static IReadOnlyList<CleanWord> SampleWords() =>
    [
        new("When", 0.0, 0.35), new("the", 0.35, 0.5), new("storm", 0.5, 0.9), new("doesn't", 0.9, 1.3), new("stop", 1.3, 1.7),
        new("um", 1.85, 2.15),
        new("you", 2.3, 2.5), new("start", 2.5, 2.85), new("to", 2.85, 3.0), new("wonder", 3.0, 3.45),
        new("Peace", 5.2, 5.6), new("isn't", 5.6, 6.0), new("the", 6.0, 6.15), new("absence", 6.15, 6.6), new("of", 6.6, 6.75), new("wind", 6.75, 7.2),
    ];

    public static List<CaptionCue> CuesFromWords(IReadOnlyList<CleanWord> words, int maxChars = 42)
    {
        var cues = new List<CaptionCue>();
        if (words.Count == 0) return cues;
        int i = 0;
        while (i < words.Count)
        {
            int start = i;
            var text = words[i].Text;
            double a = words[i].Start, b = words[i].End;
            i++;
            while (i < words.Count && text.Length + 1 + words[i].Text.Length <= maxChars && words[i].Start - b < 0.8)
            {
                text += " " + words[i].Text;
                b = words[i].End;
                i++;
            }
            if (b - a < 0.4) b = a + 0.4;
            cues.Add(new CaptionCue(a, b, text));
            if (i == start) i++;
        }
        return cues;
    }

    public static List<CleanupCut> PlanCleanup(IReadOnlyList<CleanWord>? words = null) =>
        SpeechCleanup.Plan(words ?? SampleWords(), minPause: 0.8, padding: 0.08, flagRepeats: true);

    /// <summary>Left edge of a 9:16 crop inside a 16:9 frame, following the face centre (0…1).</summary>
    public static double CropX(double faceX, int frameW, int frameH)
    {
        int cropW = Math.Max(2, frameH * 9 / 16);
        if (cropW >= frameW) return 0;
        double cx = Math.Clamp(faceX, 0, 1) * frameW;
        return Math.Clamp(cx - cropW / 2.0, 0, frameW - cropW);
    }

    public static IReadOnlyList<CalendarPost> SamplePosts(int year, int month)
    {
        DateTime Day(int d, int h) => new(year, month, Math.Clamp(d, 1, DateTime.DaysInMonth(year, month)), h, 0, 0);
        return
        [
            new("p1", "youtube", "YouTube", "When the storm doesn't stop", Day(3, 9), "Scheduled"),
            new("p2", "facebook", "Facebook", "Peace, be still", Day(3, 18), "Scheduled"),
            new("p3", "youtube", "YouTube", "Your boat is not too small", Day(10, 9), "Draft"),
        ];
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var cues = CuesFromWords(SampleWords());
        One("caption cues cover the sample sermon", cues.Count >= 2 && cues[0].Text.Contains("storm"), $"n={cues.Count}");
        One("caption cues stay in order", cues.Zip(cues.Skip(1)).All(p => p.First.End <= p.Second.Start + 0.05));
        var cuts = PlanCleanup();
        One("speech cleanup finds the filler", cuts.Any(c => c.Reason.Contains("filler")), string.Join(" | ", cuts.Select(c => c.Reason)));
        One("speech cleanup finds the pause", cuts.Any(c => c.Reason.Contains("pause")));
        double x = CropX(0.5, 1280, 720);
        One("9:16 crop of a centred face stays inside the frame", x >= 0 && x + 720 * 9 / 16 <= 1280 + 0.5, $"x={x:0.0}");
        double left = CropX(0.05, 1280, 720);
        One("9:16 crop clamps to the left edge", left == 0, $"x={left:0.0}");
        var posts = SamplePosts(2027, 1);
        var cells = PostCalendar.MonthCells(2027, 1);
        One("calendar month grid is six weeks", cells.Count == 42);
        One("calendar lists the posts on January 3", PostCalendar.OnDay(posts, new DateTime(2027, 1, 3)).Count == 2);
        One("YouTube posts can be scheduled", PostCalendar.CanSchedule("youtube"));
        return fail;
    }

    public static string FormatDay(DateTime day) => day.ToString("ddd d", CultureInfo.CurrentCulture);
}
