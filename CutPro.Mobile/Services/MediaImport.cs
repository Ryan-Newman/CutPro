namespace CutPro.Mobile;

public static class MediaImport
{
    public static async Task<List<string>> PickAsync(Page page, bool imagesAndVideo)
    {
        var result = new List<string>();
        if (imagesAndVideo)
        {
            string action = await page.DisplayActionSheet("Import", "Cancel", null, "Video from camera roll", "Photo from camera roll", "File");
            FileResult? file = null;
            if (action == "Video from camera roll")
                file = await MediaPicker.Default.PickVideoAsync();
            else if (action == "Photo from camera roll")
                file = await MediaPicker.Default.PickPhotoAsync();
            else if (action == "File")
                file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Import video, photo or audio" });
            var path = file == null ? null : await CopyPick(file);
            if (path != null) result.Add(path);
        }
        else
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Import music",
                FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    [DevicePlatform.Android] = new[] { "audio/*" },
                    [DevicePlatform.iOS] = new[] { "public.audio" },
                    [DevicePlatform.WinUI] = new[] { ".mp3", ".wav", ".m4a", ".aac" },
                }),
            });
            var path = file == null ? null : await CopyPick(file);
            if (path != null) result.Add(path);
        }
        return result;
    }

    static async Task<string?> CopyPick(FileResult file)
    {
        string dest = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(file.FileName));
        await using var src = await file.OpenReadAsync();
        await using var dst = File.Create(dest);
        await src.CopyToAsync(dst);
        return dest;
    }
}
