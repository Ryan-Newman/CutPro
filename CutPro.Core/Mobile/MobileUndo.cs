namespace CutPro;

/// <summary>Snapshot undo/redo for the mobile project. Each edit records one step.</summary>
public sealed class MobileUndo
{
    readonly List<string> undo = new();
    readonly List<string> redo = new();
    public int UndoCount => undo.Count;
    public int RedoCount => redo.Count;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public void Capture(MobileProject project)
    {
        undo.Add(project.ToJson());
        redo.Clear();
        if (undo.Count > 80) undo.RemoveAt(0);
    }

    public bool Undo(MobileProject project)
    {
        if (undo.Count == 0) return false;
        redo.Add(project.ToJson());
        Restore(project, undo[^1]);
        undo.RemoveAt(undo.Count - 1);
        return true;
    }

    public bool Redo(MobileProject project)
    {
        if (redo.Count == 0) return false;
        undo.Add(project.ToJson());
        Restore(project, redo[^1]);
        redo.RemoveAt(redo.Count - 1);
        return true;
    }

    static void Restore(MobileProject target, string json)
    {
        var src = MobileProject.FromJson(json);
        target.Name = src.Name;
        target.Vertical = src.Vertical;
        target.AutoReframe = src.AutoReframe;
        target.Fps = src.Fps;
        target.CaptionPreset = src.CaptionPreset;
        target.CaptionHighlight = src.CaptionHighlight;
        target.BurnCaptions = src.BurnCaptions;
        target.Media = src.Media;
        target.Clips = src.Clips;
        target.Titles = src.Titles;
        target.Captions = src.Captions;
        target.Music = src.Music;
        target.Words = src.Words;
        target.Shorts = src.Shorts;
        target.StruckWordIds = src.StruckWordIds;
    }
}
