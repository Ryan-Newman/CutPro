# V-Edit Mobile (iOS and Android)

First mobile MVP of V-Edit. The shipping desktop editor stays Windows WPF (`CutPro`). Mobile is a **.NET MAUI** app (`CutPro.Mobile`) that shares portable edit logic in `CutPro.Core`.

Default look: **Clip Feed 2.0** (Direction B) in **Black & Gold** dark. Studio Bar (A) and Gold Glass (C) stay selectable in Me and on first run. B's Timeline mode uses A's layered editor. Light mode is available for every layout. App version 0.3.0. V-Effects Studio opens from the timeline.

The app is free and local-first: media is copied into app storage, edits stay on the device, and Whisper captions (when used) run on-device after an optional model download.

## Why MAUI

Ryan already works in .NET. `CutPro.Core` is `net9.0` and is referenced by the MAUI project, so timeline trim/split/reorder, 9:16 reframe, captions SRT, and the export plan stay in C#.

Other stacks were set aside:

| Option | Why not for this slice |
|---|---|
| Native Swift + Kotlin | Two UIs, no shared Core |
| Flutter / React Native | Would rewrite Core in another language |
| Avalonia mobile | Desktop scaffold is Avalonia, but MAUI has first-party camera-roll, share sheet, and store packaging for iOS/Android |
| Port the whole WPF editor | Out of scope; mobile MVP is a phone timeline, not 32-track Premiere |

## Video decode, encode, and ffmpeg

Desktop V-Edit shells out to `ffmpeg` / `ffprobe`. Phones cannot rely on that:

- **iOS** does not allow spawning a bundled ffmpeg binary. App Store rules also conflict with GPL ffmpeg.
- **Android** can run a binary in some sideload setups, but Play Store packaging, 16 KB pages, and GPL copyleft make a bundled GPL ffmpeg a poor default.
- Official **ffmpeg-kit** was retired in January 2025 and its Maven/CocoaPods binaries were pulled. **FFmpegKitNext** is source-only and must be built locally. Community Android forks exist, but they do not cover iOS.

So the mobile MVP uses **platform media APIs**:

| Job | Android | iOS |
|---|---|---|
| Probe / thumbnail | `MediaMetadataRetriever` | `AVAsset` + `AVAssetImageGenerator` |
| Preview | Thumbnail of the frame under the playhead | Same (Mac build) |
| Decode PCM for Whisper | `MediaExtractor` + `MediaCodec` → 16 kHz mono | `AVAssetReader` → 16 kHz mono |
| Export | Jetpack **Media3 Transformer** (trim, concat, transcode H.264/AAC) | **AVMutableComposition** + loaded tracks + `AVAssetExportSession` |
| Save / share | MediaStore `Movies/V-Edit` + MAUI share sheet | Photos library + share sheet |

`CutPro.Core` still contains `MobileExportPlan` / `MobileFfmpeg`: an ffmpeg filter graph used by Core tests on a machine that already has ffmpeg (this Linux agent exported a 1080×1920 Short that way). The phone apps do **not** ship ffmpeg.

If ffmpeg is on PATH (developer machine), `PlatformExport` will use it so titles, captions, music mix, and 9:16 crop match the Core plan. Store builds use the platform exporters above.

### Licensing

- V-Edit stays under the freeware license in `LICENSE`. Mobile does not change that.
- Platform codecs (MediaCodec, VideoToolbox / AVFoundation) are used under Apple and Google OS terms. No ffmpeg binary is redistributed in the mobile apps.
- Do **not** drop a GPL `ffmpeg` `.so` / framework into a store build without a lawyer’s review. LGPL ffmpeg still needs source offer and relink rights; GPL ffmpeg is generally incompatible with the App Store.
- Whisper base ONNX (`onnx-community/whisper-base`) is MIT. Download is optional and on-device.
- ONNX Runtime is MIT. NuGet `Microsoft.ML.OnnxRuntime` 1.22.1 currently warns about 16 KB page alignment on Android 16; bump the package before Play production if the warning remains.
- Media3 is Apache-2.0. MAUI / AndroidX bindings are MIT.

## What this MVP does

- Import video or photo from the camera roll, or a file
- One video track: trim, split at the playhead, reorder, select clips
- Text titles
- Captions: type them, or generate with on-device Whisper base after download
- Music bed (mixed on the ffmpeg path; platform exporters currently keep clip audio — see stub list)
- 9:16 Shorts toggle with a cheap auto-reframe (subject columns from a sampled frame)
- Export MP4, save toward the camera roll, share to other apps
- Black & Gold UI

## What is stubbed or partial

- Title/caption burn-in on the platform exporters (preview draws karaoke overlays live)
- Burning titles/captions on the **platform** exporters (the Core ffmpeg plan does this; Media3 currently concat/trim; iOS composition applies 9:16/16:9 crop and can mix music)
- Multi-track, effects, Lumetri, masks, publishing uploads
- Store signing identities (placeholders only)

## Build on Linux (Android)

Microsoft’s distro packages often cannot install MAUI workloads. Use the Microsoft SDK install script, not only `apt`.

```bash
# .NET 9 SDK from Microsoft
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 9.0
export PATH="$HOME/.dotnet:$PATH"
dotnet workload install maui-android

# JDK 17 or 21
sudo apt-get install -y openjdk-21-jdk
export JAVA_HOME=/usr/lib/jvm/java-21-openjdk-amd64

# Android SDK (or let the MAUI target install it)
dotnet build CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-android \
  -t:InstallAndroidDependencies \
  -p:AndroidSdkDirectory="$HOME/android-sdk" \
  -p:JavaSdkDirectory="$JAVA_HOME" \
  -p:AcceptAndroidSDKLicenses=True

dotnet build CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-android -c Debug \
  -p:AndroidSdkDirectory="$HOME/android-sdk" \
  -p:JavaSdkDirectory="$JAVA_HOME"
```

Debug APK:

`CutPro.Mobile/bin/Debug/net9.0-android/app.vedit.mobile-Signed.apk`

Install on a device or emulator:

```bash
adb install -r CutPro.Mobile/bin/Debug/net9.0-android/app.vedit.mobile-Signed.apk
```

Core checks (any OS with .NET 9; ffmpeg optional but used for the export test):

```bash
dotnet run -c Release --project CutPro.Core.Check -- --mobile-export
```

This Linux Cloud Agent built the Debug APK. It has **no KVM**, so an emulator cannot boot here. Screenshots need a machine with nested virtualization or a physical phone.

## Build on a Mac (iOS)

iOS cannot be compiled on Linux or Windows. On a Mac:

1. Install Xcode from the Mac App Store and open it once to accept the license.
2. Install the .NET 9 SDK and the iOS workload: `dotnet workload install maui-ios`. A Mac that only has the iOS workload can build this project. On macOS, `CutPro.Mobile` defaults to `net9.0-ios` so restore does not require the Android workload (`NETSDK1147`). To build Android on that Mac, install `maui-android` and pass `-p:CutProMobileTargets=net9.0-android`. Do not pass `-p:TargetFrameworks=net9.0-ios`; that property is global and breaks `CutPro.Core`, which targets `net9.0`.
3. In Xcode, sign in with the Apple ID that has the paid Apple Developer Program.
4. Register bundle ID `app.vedit.mobile` (or change `<ApplicationId>` first) under Certificates, Identifiers & Profiles.
5. Create an Apple Development certificate and a development provisioning profile for that bundle ID (Xcode automatic signing is fine).
6. Build. Xcode 27.x is newer than the Xcode version .NET 9 / maui-ios 9.0.120 was validated against, so pass `-p:ValidateXcodeVersion=false` until the workload catches up:

```bash
dotnet build CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-ios -c Debug \
  -p:ValidateXcodeVersion=false
```

7. Boot the iPhone 15 Pro simulator (iOS 17.5) and run:

```bash
xcrun simctl list devices available
dotnet build CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-ios -t:Run -c Debug \
  -p:ValidateXcodeVersion=false \
  -p:_DeviceName=:v2:udid=<SIMULATOR_UDID>
```

8. Physical device (iPhone). Sign with your Apple Development certificate, then install:

```bash
dotnet build CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-ios -c Debug -r ios-arm64 \
  -p:ValidateXcodeVersion=false \
  -p:CodesignKey="Apple Development: <name>" \
  -p:CodesignProvision="iOS Team Provisioning Profile: *"

xcrun devicectl list devices
xcrun devicectl device install app --device <DEVICE_UDID> \
  CutPro.Mobile/bin/Debug/net9.0-ios/ios-arm64/CutPro.Mobile.app
```

iOS 27 requires the UIKit scene lifecycle for apps built with the iOS 27 SDK. `Platforms/iOS/Info.plist` declares `UIApplicationSceneManifest`, and `Platforms/iOS/SceneDelegate.cs` is the MAUI scene delegate. Without those, launch ends in `___UIApplicationEvaluateRuntimeIssueForNoSceneLifecycleAdoption` (signal 5).

The home-screen icon and splash use the same H6b V-Edit mark as the desktop `CutPro.ico` and `website/assets/logo-h6b.png`, on the Black & Gold `#0A0A0A` field. The iOS icon is opaque (no alpha).

Re-test export: import two camera-roll clips, trim each, tap Export, then Share. The MP4 should write and the share sheet should open. Captions → Generate with Whisper needs the model download and the ONNX Runtime xcframework linked by `Microsoft.ML.OnnxRuntime` 1.24.4.

`Platforms/iOS/Info.plist` already asks for photo library read/write. Title/caption burn-in on the AVFoundation exporter is still a follow-up; the on-screen title overlay is a single label.

## Android signing and Play Store

Debug builds use the auto-generated debug keystore. For Play:

1. Create an upload keystore (keep it offline; Play App Signing holds the app signing key):

```bash
keytool -genkeypair -v -keystore vedit-upload.keystore -alias vedit -keyalg RSA -keysize 2048 -validity 10000
```

2. Build a signed AAB (do not commit the keystore or passwords):

```bash
dotnet publish CutPro.Mobile/CutPro.Mobile.csproj -f net9.0-android -c Release \
  -p:AndroidPackageFormat=aab \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore=vedit-upload.keystore \
  -p:AndroidSigningKeyAlias=vedit \
  -p:AndroidSigningKeyPass=env:VEDIT_KEY_PASS \
  -p:AndroidSigningStorePass=env:VEDIT_STORE_PASS
```

3. [Google Play Console](https://play.google.com/console): create the app **V-Edit**, default language English.
4. Application ID: `app.vedit.mobile` (must stay stable after the first upload).
5. Store listing: short description, full description, screenshots (phone 9:16), feature graphic, category Video Players & Editors.
6. Content rating questionnaire, target audience, ads declaration (none).
7. **Data safety**: media stays on device; optional HTTPS download of the Whisper model from Hugging Face; no account. Declare photos/videos accessed for app functionality.
8. Privacy policy URL: `https://v-edit.app/privacy.html` (update the page to mention mobile).
9. Upload the AAB to internal testing first.

## iOS signing and App Store

1. Apple Developer Program membership (Ryan already has this).
2. Bundle ID: `app.vedit.mobile`.
3. App Store Connect: new iOS app, SKU `vedit-mobile`, bundle ID as above.
4. Distribution certificate + App Store provisioning profile, or Xcode automatic signing with the team.
5. Archive a Release build on the Mac (`dotnet publish -f net9.0-ios -c Release` or Xcode).
6. Upload with Transporter or Xcode Organizer.
7. Listing: name V-Edit, subtitle, description, keywords, 6.7" and 6.1" screenshots, support URL `https://v-edit.app`.
8. **Privacy nutrition labels**:
   - Photos or Videos: used for app functionality, not linked to identity, not used for tracking
   - Audio Data: same, if music import stays
   - No tracking, no third-party ads
   - Optional model download is not user content upload
9. Export compliance: HTTPS only for the optional Whisper download; standard encryption exemption usually applies — confirm in App Store Connect.
10. Age rating, privacy policy URL, review notes: “on-device editor, no account”.

## Permissions

Android (`AndroidManifest.xml`): Internet (Whisper download), `READ_MEDIA_VIDEO` / `AUDIO` / `IMAGES`, legacy storage on older APIs.

iOS: `NSPhotoLibraryUsageDescription`, `NSPhotoLibraryAddUsageDescription`.

## Recommended next steps

1. Finish iOS on a Mac: simulator run, `AVAssetReader` PCM, Core Animation titles/captions, 9:16 crop in the composition.
2. Media3 effects on Android: `Presentation` crop for 9:16, overlay titles/captions, mix a second audio sequence for music.
3. Keep the live preview players (iOS AVPlayer, Android Media3 ExoPlayer) in sync with multi-clip timelines.
4. Bump ONNX Runtime for 16 KB pages; add NNAPI/CoreML if captions feel slow.
5. Play internal testing + TestFlight.
6. Only then consider an LGPL ffmpeg build if platform exporters cannot match desktop titles.

## Project layout

| Path | Role |
|---|---|
| `CutPro.Core/Mobile/` | Timeline, reframe, captions, tokens, layout store, Auto Clip, transcript edits, view models, self-test |
| `CutPro.Mobile/` | MAUI UI (A/B/C), Whisper, Android Media3 / ExoPlayer, iOS AVFoundation / AVPlayer |
| `docs/mobile.md` | This file |
