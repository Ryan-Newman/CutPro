# Cross-platform builds (macOS / Linux)

**Status (2026-12-17):** scaffolding + portable Core. The **shipping editor remains Windows WPF** (`CutPro` / `CutPro.exe`). A full Avalonia/MAUI port of the timeline, preview, and export UI is out of scope for this first slice.

## What ships in this slice

| Piece | Target | Runs on |
|---|---|---|
| `CutPro.Core` | `net9.0` | Windows, macOS, Linux |
| `CutPro.Core.Check` | headless self-test | Windows, macOS, Linux |
| `CutPro.Desktop` | Avalonia 11 scaffold | Windows, macOS, Linux (UI shell only) |
| `CutPro` | `net9.0-windows` + WPF | Windows (shipping editor) |
| `CutPro.Mobile` | .NET MAUI `net9.0-android` / `net9.0-ios` | Android (Linux/macOS/Windows SDK); iOS (Mac + Xcode). See [`mobile.md`](mobile.md). |

### Extracted into Core (shared with WPF)

- `AppInfo` / `SupportDonate` — product constants
- `Loudness` — BS.1770 / EBU R128 meter (uses `AudioRates`)
- Keyframe stack — `AnimProp`, `KeyType`, `Keyframe`, `PropTrack`, `Curve`
- `AppPaths` — roaming / local data dirs (Windows APPDATA, macOS Application Support / Caches, Linux XDG)
- `FfmpegLocator` / `RuntimeHost` — PATH discovery and OS diagnostics
- `CoreSelfTest` — portable checks used by CI

### Avalonia Desktop (`CutPro.Desktop`)

A thin shell that shows brand, OS, ffmpeg discovery, and Core check results. It does **not** open projects, play timelines, or export. Use it to verify the cross-platform build; day-to-day editing stays on Windows WPF.

## Build matrix (CI)

Workflow: [`.github/workflows/cross-platform.yml`](../.github/workflows/cross-platform.yml)

| Job | OS | Builds | Tests |
|---|---|---|---|
| Core + Desktop | `ubuntu-latest`, `macos-latest`, `windows-latest` | Core, Check, Desktop | `CutPro.Core.Check` |
| WPF CutPro | `windows-latest` | `CutPro` (WPF) | (existing `test.ps1` on a Windows machine) |

Azure Static Web Apps CI for `website/` is unchanged.

## Local commands

```bash
# Portable core + self-test (any OS with .NET 9)
dotnet build CutPro.Core/CutPro.Core.csproj -c Release
dotnet run -c Release --project CutPro.Core.Check

# Avalonia scaffold
dotnet run -c Release --project CutPro.Desktop
# or headless checks without a window:
dotnet run -c Release --project CutPro.Desktop -- --selftest

# Shipping Windows editor (Windows only)
dotnet run -c Release --project CutPro
```

Solution entry: `CutPro.sln` (Core, Check, Desktop, WPF).

## Intentionally not in this PR

- Port of `MainWindow` / timeline / preview / export to Avalonia or MAUI
- Non-Windows audio output (waveOut), GPU decode (D3D11 / DirectML), VST3 host UI
- Moving `Models` / `Editor` / ffmpeg pipeline into Core (still WPF-coupled or Windows-leaning)
- macOS / Linux installers or store packages

## Next steps (when continuing the port)

1. Peel more pure logic into `CutPro.Core` (`TimeMap`, `Formula`, interchange, OCIO maths) behind interfaces that do not take WPF types.
2. Replace WPF-only surfaces on models (`Brush`, `ImageSource`) with portable DTOs + UI adapters.
3. Grow `CutPro.Desktop` panel-by-panel (project bin → timeline read-only → playback) with preview/export parity tests shared with Windows.
