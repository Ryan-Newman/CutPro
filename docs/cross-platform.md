# Cross-platform builds (macOS / Linux)

**Status (2026-12-17):** scaffolding + portable Core. The **shipping editor remains Windows WPF** (`CutPro` / `CutPro.exe`). A full Avalonia/MAUI port of the timeline, preview, and export UI is out of scope for this first slice.

## What ships in this slice

| Piece | Target | Runs on |
|---|---|---|
| `CutPro.Core` | `net9.0` | Windows, macOS, Linux |
| `CutPro.Core.Check` | headless self-test | Windows, macOS, Linux |
| `CutPro.Desktop` | Avalonia 12 shell | Windows, macOS, Linux |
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

Avalonia 12 desktop app. Phase 0 upgrades the old 11.3.24 scaffold, adds platform interfaces (audio, secrets, native libraries, window effects), and proves PortAudio playback. Later phases grow the editor UI. Day-to-day Windows editing stays on WPF until the Avalonia app reaches parity.

Audio library: **PortAudioSharp2** (PortAudio). Chosen because it ships native binaries for Windows, macOS and Linux, uses a mixer callback like the current waveOut player, and exposes `Stream.Time` as the master clock. NAudio 3 still treats macOS playback as preview. OpenAL would need a separately installed runtime.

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

# Avalonia 12 desktop
dotnet run -c Release --project CutPro.Desktop
# or headless checks without a window:
dotnet run -c Release --project CutPro.Desktop -- --selftest

# Shipping Windows editor (Windows only)
dotnet run -c Release --project CutPro
```

Solution entry: `CutPro.sln` (Core, Check, Desktop, WPF).

## Phase 0 (Avalonia port)

- `CutPro.Desktop` is on Avalonia 12.2.2
- Platform interfaces: `IAudioOutput` / `IAudioInput`, `ISecretStore`, `INativeLibrary`, `IWindowEffects`
- Portable `PcmCache`, `CaptionIo`, `AutoClipPlan`
- WPF saved logins go through `ISecretStore` (DPAPI on Windows, same `accounts.dat`)
- WPF `AudioCache` reads `AppPaths.Local` (same folder on Windows)

## Still ahead

- VideoToolbox decode and CoreML speech on Mac
- Keychain for Mac logins; Mac VST3 bundles
- Moving `Models` / `Editor` / `Exporter` into Core (WPF-coupled today)
- Mac beta packaging lives in `packaging/macos/build-mac-beta.sh`. `Contents/MacOS` holds only Mach-O files. Managed assemblies and runtimeconfig stay in `Contents/MonoBundle`, and the native libraries the host loads beside that runtimeconfig are copied there too. The bundle name is V-Edit, and `CFBundleShortVersionString` is stamped from `AppInfo.Version`, the same source as the Windows editor. The Mac app bundles an LGPL ffmpeg and ffprobe in `Contents/MacOS` and looks there first, then on PATH, then in `/opt/homebrew/bin` and `/usr/local/bin`. The missing-ffmpeg prompt remains only if those copies are absent. Mac exports use `h264_videotoolbox`. After the DMG is stapled, `packaging/macos/smoke-mac-beta.sh` mounts it and runs `V-Edit.app/Contents/MacOS/CutPro.Desktop --selftest`. Signing needs `MACOS_CERTIFICATE_P12` and `MACOS_CERTIFICATE_PASSWORD`. Notarization needs `APPLE_ID`, `APPLE_TEAM_ID`, and `APPLE_APP_PASSWORD`, and skips when any of those are missing. The WPF version stays on the shipping Windows release.

## Next steps (when continuing the port)

1. Peel more pure logic into `CutPro.Core` (`TimeMap`, `Formula`, interchange, OCIO maths) behind interfaces that do not take WPF types.
2. Replace WPF-only surfaces on models (`Brush`, `ImageSource`) with portable DTOs + UI adapters.
3. Grow `CutPro.Desktop` panel-by-panel (project bin → timeline read-only → playback) with preview/export parity tests shared with Windows.
