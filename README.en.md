<h1 align="center">LongShot</h1>

<p align="center"><strong>Turn any scrolling page into one complete long image.</strong></p>

<p align="center">Select a region, scroll normally, click once. LongShot aligns, stitches, and saves the rest.</p>

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <code>Windows 10 / 11</code>&nbsp;&nbsp;<code>x64</code>&nbsp;&nbsp;<code>Portable</code>&nbsp;&nbsp;<code>Self-contained .NET</code>
</p>

---

## Download

Open the repository's **Releases** page and download:

- `LongShot-v1.4.3-win-x64.zip`
- `LongShot-v1.4.3-win-x64.zip.sha256`

Unzip and run `LongShot.exe`. No .NET runtime is required. The first launch enables `Ctrl+Alt+L` by default.

> The EXE is not code-signed, so Windows SmartScreen may warn about an unknown publisher. Continue only if you trust the source.

## Usage

```text
1. Press the hotkey (Ctrl+Alt+L by default)
2. Drag to select the capture region
3. Scroll the target page, then left-click to finish
```

When finished, LongShot:

- saves the complete long image;
- copies it to the clipboard when enabled;
- opens it with the default Windows image viewer. There is no built-in preview window.

Scrolling up and down is supported; scrolling back over content already captured does not append duplicates.
Even if the hotkey is unset or taken by another app, captures can still be started from the settings window or tray menu.

## Features

| Feature | Description |
| --- | --- |
| **Complete or fail** | LongShot fails explicitly if initialization fails, the mouse hook is unavailable, wheel delivery fails, the target ignores scrolling, alignment is uncertain, the page never settles, capture geometry changes, replay throws, or the size limit is reached, instead of silently saving a partial image. |
| **Fast scrolling** | Wheel input is queued first; after one calibration step, small same-direction steps are replayed in safe-overlap batches, each verified for real movement before capture. Screen buffers are reused and decoded in one pass; delayed painting is retried. |
| **Steam / CEF** | Wheel input is posted to the actual `Chrome_RenderWidgetHostHWND` under the pointer instead of a composition-only D3D window, with a CEF browser-parent fallback. |
| **Verified finish** | Every finish path confirms a settled, non-moving final frame. Late movement is recaptured; an unstable page fails instead of exporting stale content. |
| **Usable HUD** | Both “Finish” and “Cancel” on the capture HUD work with the mouse; Cancel no longer triggers an export. |
| **DPI-aware HUD** | The HUD and its buttons are laid out from the current monitor DPI. Cancel is on the left and Finish is on the right, fully visible from 100% through 200% scaling. |
| **HUD lifecycle** | The HUD cannot be closed independently, preventing background capture from touching disposed controls. Overlap checks and on-screen fitting use actual DPI-scaled bounds. |
| **Pointer stays put** | `WM_MOUSEWHEEL` is posted directly to the target window inside the selection. The production path does not use `SetCursorPos`, `SendInput`, or `mouse_event`, and the Release application assembly contains none of those APIs. |
| **Atomic output** | The image is encoded to a temporary file and atomically renamed only after it is complete. A failure cannot leave a half-written final image. |
| **Compact UI** | Two settings pages, “General / Advanced”, with controls built on demand and an intentionally restrained Apple-like layout. At the minimum window size, neither page clips or shows scrollbars. |
| **Reliable hotkeys** | Reapplying the current hotkey no longer reports a false conflict. Clearing a hotkey removes both the main configuration and its `.bak` backup. |
| **Background tests** | The default regression suite does not show windows, read the screen, move the pointer, or inject system input; configuration, logs, and test output are isolated in temporary directories, and every case has a timeout. |

## Where captures are saved

The first writable directory is used:

1. Custom output directory, if configured
2. `Pictures\LongShot\`
3. `captures\` next to `LongShot.exe`
4. The system temporary directory

File names include milliseconds. Concurrent exports with the same timestamp receive a suffix instead of overwriting each other.

## Settings and logs

- Settings: `%APPDATA%\LongShot\settings.json`
- Hotkey: `%APPDATA%\LongShot\hotkey.json`
- Log: `%LOCALAPPDATA%\LongShot\LongShot-startup.log`

Settings and hotkey files use atomic writes and `.bak` backups. Clearing a hotkey also removes the backup, so an old combination cannot return after restart.

## Build from source

Requires the **.NET 10 SDK for Windows**. The project targets `net10.0-windows10.0.19041.0`.

```powershell
dotnet build src\LongShot\LongShot.csproj -c Debug
dotnet run --project src\LongShot\LongShot.csproj -c Debug
```

Create the self-contained single-file build:

```powershell
scripts\publish.cmd
```

Output is written under `dist\LongShot-<version>\`. The release uses ReadyToRun, a single file, and no compression to prioritize startup latency.

## Tests

Run the background-only regression suite:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\background-regression.ps1
```

It covers stitching, the stress matrix, data/export, headless capture, UI smoke tests, startup timing, and offscreen UI screenshots. `--headlesscapturetest` creates no windows, reads no screen pixels, moves no pointer, and compares successful output pixel by pixel, including frame decoding, long fast bursts, reverse scrolling, and “finish immediately after a fast burst”; the current suites pass `13/13` headless captures and `16/16` data/export checks. The offscreen UI regression also clicks the HUD Finish button and verifies button bounds at high DPI. Real user settings, hotkeys, logs, and image output remain unchanged before and after the suite.

Run the release gate before publishing:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-audit.ps1
```

It rebuilds both configurations, reruns the full regression suite, and verifies version fields, the previous rollback EXE, desktop and published EXEs, the EXE inside the ZIP, SHA-256 files, pointer-API isolation in the Release assembly, and lingering processes.

Tests that show windows, read the screen, or inject system input are skipped by default. Enable them only for explicit manual inspection:

```powershell
$env:LONGSHOT_ALLOW_VISUAL_TESTS = "1"
LongShot.exe --overlaytest
```

## Publish to GitHub

The repository includes a release helper:

```text
upload-to-github.cmd 07vvvv/LongShot v1.4.3
```

It builds, creates a ZIP containing only the EXE plus a SHA-256 file, commits source, pushes, and creates or updates the Release. `bin`, `obj`, `dist`, ZIP files, and logs are excluded by `.gitignore`.

## Known limits

- Strictly periodic, fully animated, or otherwise ambiguous content can make the scroll displacement mathematically impossible to identify. LongShot fails explicitly instead of guessing.
- Video, ads, or persistent animation may prevent reliable alignment. LongShot will not export using a frame that is still moving.
- Reaching the configured pixel limit fails immediately without saving a partial image. Raise the limit, reduce the selection, or capture in segments.

Release notes are available under **Releases**. Signing status is documented in `SIGNING.md`.
