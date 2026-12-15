# VEdiT installer

1. From the repo root, publish a self-contained build:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/publish.ps1
   ```

2. Install [Inno Setup 6](https://jrsoftware.org/isinfo.php).

3. Open `vedit.iss` and compile. Output lands in `artifacts/installer/`.

4. Sign `VEdiT-Setup-*.exe` (and ideally `CutPro.exe`) with Authenticode before publishing the download link.

ffmpeg stays separate unless counsel clears bundling a GPL build — see `FFMPEG.txt` in the publish folder.
