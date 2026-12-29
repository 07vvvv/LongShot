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

Open the [v1.4.57 release](https://github.com/07vvvv/LongShot/releases/tag/v1.4.57) to download the standalone EXE or these files.

- `LongShot-v1.4.57-win-x64.zip`
- `LongShot-v1.4.57-win-x64.zip.sha256`

Exit any earlier version from the system tray before upgrading. Unzip and run `LongShot.exe`. No .NET runtime is required. The first launch enables `Ctrl+Alt+L` by default.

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
A click-through range guide is shown just outside the selection while scrolling, so the capture boundary stays visible; the guide is outside the capture area and never appears in the long image.

## Scrolling with a fixed sidebar and input area

Version 1.4.57 checks the moving text separately from the sidebar, floating controls and input area. It uses text visible through faint shadows when a narrow capture crosses a blank part of a conversation. To recover after a large jump, scroll back slowly until some previously captured text is visible, then continue.

The **Advanced** page and tray menu offer fixed-area settings. Zero enables automatic detection for each edge. When keeping fixed panels, a full-height sidebar appears once at the original screen position.

## Features

| Feature | Description |
| --- | --- |
| **Partial output** | If alignment is lost, you can save the verified rows or cancel. Check files marked `_部分` for missing content. |
| **Fast scrolling** | Real wheel input goes straight to the page, so scrolling speed matches the mouse wheel. Capture, alignment, and stitching continue in the background. A fixed frame-buffer pool avoids large per-frame allocations and GC stalls; the capture loop also has a hard timeout and cannot wait forever on persistent animation. |
| **Memory preflight** | Before capture, LongShot estimates both the multi-frame capture buffers and the maximum long-image output, so low memory is reported early instead of failing during export. |
| **Steam / CEF** | Native wheel input passes through to the page under the selection, and focus is returned to the target window when capture starts, covering Steam/CEF clients without cross-integrity posting to CEF child windows. |
| **Verified finish** | Finish, Enter, left-click, and the HUD button all confirm the final frame. If the page keeps changing but remains continuous, LongShot keeps the confirmed portion and reports a warning; if continuity cannot be confirmed, it fails. |
| **Usable HUD** | Both “Finish” and “Cancel” on the capture HUD work with the mouse; Cancel no longer triggers an export. |
| **DPI-aware HUD** | The HUD and its buttons are laid out from the current monitor DPI. Cancel is on the left and Finish is on the right, fully visible from 100% through 200% scaling. |
| **HUD lifecycle** | The HUD cannot be closed independently, preventing background capture from touching disposed controls. Overlap checks and on-screen fitting use actual DPI-scaled bounds. |
| **Pointer stays put** | Wheel input is delivered natively by Windows. The production path does not use `SetCursorPos`, `SendInput`, or `mouse_event`, and the Release application assembly contains none of those APIs. |
| **Range guide** | A click-through rounded frame, corner marks, and edge guides are drawn just outside the selection. The guide uses four thin edge windows instead of one full-size bitmap, so even large selections add only a small amount of memory. It never enters the long image, steals focus, or blocks the mouse. |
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

It covers stitching, the stress matrix, data/export, headless capture, UI smoke tests, startup timing, and offscreen UI screenshots. `--headlesscapturetest` creates no windows, reads no screen pixels, moves no pointer, and compares successful output pixel by pixel, including frame decoding, long fast bursts, native wheel following, native wheel pass-through, persistent-animation timeout, repeated capture failure, native frame-buffer reuse, reverse scrolling, and finishing immediately after a fast burst, shaded whitespace and a tooltip crossing a sidebar divider. The offscreen UI regression also clicks the HUD Finish button, verifies button bounds at high DPI, and checks that the range guide renders offscreen. Real user settings, hotkeys, logs, and image output remain unchanged before and after the suite.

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

Review the working tree before running the release helper. The default tag comes from the project version.

```text
upload-to-github.cmd 07vvvv/LongShot
```

It builds, creates a ZIP containing only the EXE plus a SHA-256 file, commits source, pushes, and creates or updates the Release. `bin`, `obj`, `dist`, ZIP files, and logs are excluded by `.gitignore`.

## Known limits

- Strictly periodic, fully animated, or otherwise ambiguous content can make the scroll displacement mathematically impossible to identify. LongShot fails explicitly instead of guessing.
- Video, ads, or persistent animation may prevent reliable alignment. LongShot preserves the confirmed continuous content with a warning when possible, and fails when continuity cannot be confirmed.
- At the configured pixel limit, LongShot preserves the confirmed portion and warns that the output is incomplete. Raise the limit, reduce the selection, or capture in segments.

Release notes are available under **Releases**. Signing status is documented in `SIGNING.md`.
