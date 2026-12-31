namespace CutPro.Desktop;

static class SampleData
{
    public static readonly (string Title, string Cap, int Score, int Hook, int Flow, int Value, string Dur, int Scene, string At)[] Clips =
    [
        ("When the storm doesn't stop", "THE STORM DOESN'T STOP", 92, 95, 88, 91, "0:52", 0, "12:31"),
        ("Peace isn't the absence of wind", "PEACE ISN'T THE ABSENCE", 87, 84, 90, 88, "0:41", 1, "12:52"),
        ("Mark 4:39: Peace, be still", "QUIET! BE STILL!", 84, 80, 86, 87, "0:34", 2, "13:05"),
        ("Your boat is not too small", "YOUR BOAT IS NOT TOO SMALL", 78, 76, 79, 80, "0:58", 3, "21:40"),
        ("He is in the boat with you", "HE IS IN THE BOAT", 74, 72, 77, 73, "0:45", 4, "30:12"),
        ("Rest is an act of faith", "REST IS AN ACT OF FAITH", 71, 70, 74, 69, "0:38", 5, "41:03"),
    ];

    public static readonly (string Name, string Meta, int Scene)[] Projects =
    [
        ("Grace in the Storm", "48:12 · Edited 2 h ago", 0),
        ("Youth Night recap", "3:40 · Yesterday", 1),
        ("Easter invite", "0:30 · Dec 20", 2),
        ("Baptism Sunday", "6:05 · Dec 13", 3),
    ];

    public static readonly (string Name, string Dur, int Scene)[] Media =
    [
        ("Grace in the Storm.mp4", "48:12", 0),
        ("B-roll sanctuary.mp4", "0:42", 1),
        ("Worship pad.wav", "3:10", 5),
        ("Baptism Sunday.mp4", "6:05", 3),
        ("Lower third: Pastor James", "0:06", 2),
        ("Logo sting.mov", "0:04", 4),
    ];

    public static readonly (string T, string[] Words)[] Lines =
    [
        ("12:31", ["When", "the", "storm", "doesn't", "stop,", "~um,", "you", "start", "to", "wonder", "if", "He's", "even", "in", "the", "boat."]),
        ("12:44", ["But", "Mark", "tells", "us", "Jesus", "was", "right", "there,", "asleep", "on", "a", "cushion."]),
        ("12:52", ["*Peace", "*isn't", "*the", "*absence", "*of", "*wind.", "*Peace", "*is", "*the", "*presence", "*of", "*the", "*One", "*who", "*speaks", "*to", "*it."]),
        ("13:05", ["He", "got", "up,", "rebuked", "the", "wind,", "~uh,", "and", "said", "to", "the", "waves,", "\"Quiet!", "Be", "still!\""]),
    ];

    public static readonly string[] Presets = ["Karaoke gold", "Karaoke pop", "Keyword punch", "Karaoke box", "Word bounce", "Outline viral"];
    public static readonly string[] Scene = ["#3B2A1A", "#1F2A3A", "#2E2236", "#1E3328", "#3A1F1F", "#2A2A2A"];
    public static readonly (string Name, int Pct, string Status)[] Queue =
    [
        ("When the storm doesn't stop · 9:16", 100, "Done"),
        ("Peace isn't the absence of wind · 9:16", 64, "64% · about 1 min left"),
        ("Grace in the Storm · full 16:9", 0, "Waiting"),
    ];
}
