using System.Globalization;

namespace CutPro;

/// <summary>A posting slot on the calendar (one upload job).</summary>
public sealed record CalendarPost(string Id, string PlatformId, string PlatformName, string Title, DateTime When, string Status);

/// <summary>Month calendar over the upload queue. YouTube and Facebook can schedule; other platforms post when uploaded.</summary>
public static class PostCalendar
{
    public static readonly string[] Schedulable = { "youtube", "facebook" };

    public static bool CanSchedule(string platformId) =>
        Schedulable.Contains(platformId, StringComparer.OrdinalIgnoreCase);

    /// <summary>The schedule field id for a platform, or null when the API cannot schedule.</summary>
    public static string? ScheduleField(string platformId) => platformId.ToLowerInvariant() switch
    {
        "youtube" => "publishAt",
        "facebook" => "scheduleAt",
        _ => null,
    };

    public static DateTime? ParseWhen(IReadOnlyDictionary<string, string> values, string platformId)
    {
        string? key = ScheduleField(platformId);
        if (key == null) return null;
        if (!values.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return null;
        if (DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var local)) return local;
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out local)) return local;
        return null;
    }

    public static string FormatWhen(DateTime when) => when.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);

    /// <summary>YouTube scheduled videos must stay private until they publish.</summary>
    public static void ApplySchedule(IDictionary<string, string> values, string platformId, DateTime when)
    {
        if (!CanSchedule(platformId)) return;
        if (platformId.Equals("youtube", StringComparison.OrdinalIgnoreCase))
        {
            values["privacy"] = "private";
            values["publishAt"] = FormatWhen(when);
        }
        else if (platformId.Equals("facebook", StringComparison.OrdinalIgnoreCase))
        {
            values["publish"] = "schedule";
            values["scheduleAt"] = FormatWhen(when);
        }
    }

    public static List<CalendarPost> OnDay(IEnumerable<CalendarPost> posts, DateTime day) =>
        posts.Where(p => p.When.Date == day.Date).OrderBy(p => p.When).ToList();

    /// <summary>Days of a month grid (always 6 weeks, Monday-first).</summary>
    public static List<DateTime> MonthCells(int year, int month)
    {
        var first = new DateTime(year, month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7; // Monday = 0
        var start = first.AddDays(-offset);
        return Enumerable.Range(0, 42).Select(i => start.AddDays(i)).ToList();
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        C("PostCalendar YouTube can schedule", CanSchedule("youtube") && ScheduleField("youtube") == "publishAt");
        C("PostCalendar Facebook can schedule", CanSchedule("facebook") && ScheduleField("facebook") == "scheduleAt");
        C("PostCalendar TikTok cannot schedule here", !CanSchedule("tiktok") && ScheduleField("tiktok") == null);
        var yt = new Dictionary<string, string> { ["publishAt"] = "2026-12-24 18:00", ["privacy"] = "public" };
        ApplySchedule(yt, "youtube", new DateTime(2026, 12, 25, 9, 30, 0));
        C("PostCalendar YouTube schedule forces private + publishAt", yt["privacy"] == "private" && yt["publishAt"].Contains("2026-12-25"));
        C("PostCalendar parses YouTube publishAt", ParseWhen(yt, "youtube") is { } t && t.Day == 25);
        var fb = new Dictionary<string, string>();
        ApplySchedule(fb, "facebook", new DateTime(2026, 12, 26, 12, 0, 0));
        C("PostCalendar Facebook schedule sets schedule + scheduleAt", fb["publish"] == "schedule" && ParseWhen(fb, "facebook")?.Day == 26);
        var cells = MonthCells(2026, 12);
        C("PostCalendar month grid is 42 days", cells.Count == 42);
        C("PostCalendar December 2026 starts on Monday-first grid", cells[0].DayOfWeek == DayOfWeek.Monday);
        var posts = new[]
        {
            new CalendarPost("1", "youtube", "YouTube", "Short A", new DateTime(2026, 12, 25, 9, 0, 0), "Queued"),
            new CalendarPost("2", "facebook", "Facebook", "Short B", new DateTime(2026, 12, 25, 18, 0, 0), "Queued"),
            new CalendarPost("3", "youtube", "YouTube", "Short C", new DateTime(2026, 12, 26, 9, 0, 0), "Done"),
        };
        C("PostCalendar day filter keeps Christmas posts", OnDay(posts, new DateTime(2026, 12, 25)).Count == 2);
        C("PostCalendar day filter is ordered by time", OnDay(posts, new DateTime(2026, 12, 25))[0].Title == "Short A");
        return fail;
    }
}
