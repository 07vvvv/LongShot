<h1 align="center">LongShot</h1>

<p align="center"><strong>Turn any scrolling page into one long image.</strong></p>

<p align="center">Select a region, scroll, click once. LongShot handles the rest.</p>

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <code>Windows 10 / 11</code>&nbsp;&nbsp;<code>x64</code>&nbsp;&nbsp;<code>Portable</code>&nbsp;&nbsp;<code>Self-contained .NET</code>
</p>

---

## The problem it solves

A regular screenshot only captures what fits on screen. Web pages, chat logs, source files, and order lists are usually much longer.

LongShot keeps it simple: you scroll as you normally would, and it aligns and stitches each frame into one clean, top-to-bottom image. No stitching app, no manual screenshots, no .NET runtime to install.

## Three steps

```text
1. Press the hotkey (Ctrl+Alt+L by default)
2. Drag to select a region
3. Scroll the wheel, then left-click to finish
```

When you finish, the long image is automatically:

- saved to disk (see "Where captures are saved")
- copied to the clipboard
- opened in your default image viewer

## Features

| Feature | What it does |
| --- | --- |
| **Bidirectional scrolling** | Works downward and upward; scrolling back over captured content won't append duplicates. |
| **DPI-aware** | At 125% / 150% scaling, the selected region and the captured pixels match exactly. |
| **Doesn't get in your way** | Once the region is set, the overlay becomes transparent and click-through, so you can keep using the real app; the left click is reserved for finishing. |
| **Custom hotkeys** | Any Ctrl / Alt / Shift / Win combination; conflicts are detected when you set it. |
| **Graceful failures** | Errors are logged with a plain-language message instead of a crash dialog. |

## Download and install

1. Open this repository's **Releases** page.
2. Download the latest `LongShot-<version>-win-x64.zip`.
3. Unzip it and double-click `LongShot.exe`.

No .NET or other runtime is required. On first launch, `Ctrl+Alt+L` is enabled automatically; you can change it in Settings at any time.

> The exe is not code-signed, so Windows SmartScreen may warn you. If you trust the source, choose "More info → Run anyway".

## Where captures are saved

LongShot picks the first directory it can actually write to:

1. `Pictures\LongShot\`
2. `captures\` next to `LongShot.exe`
3. The system temp directory

File names look like `longshot_20261015_231045_123.png` and are precise to the millisecond, so consecutive captures won't overwrite each other.

To see which directory your machine ends up using:

```powershell
LongShot.exe --pathtest
```

## Hotkey configuration

Settings are written to `%APPDATA%\LongShot\hotkey.json`; if that fails, LongShot falls back to the folder containing the exe. If both fail, the UI tells you explicitly, so a hotkey never silently disappears after a restart.

## Self-tests

The app ships with a set of repeatable self-tests that need no supervision:

| Command | What it checks |
| --- | --- |
| `--stitchtest` | Registration algorithm: bidirectional offsets, step changes, no-scroll frames, fixed UI, periodic content, accumulated model, end-to-end up/down scrolling, first-frame fallback, performance |
| `--aligntest` | Whether selection coordinates and captured-frame coordinates agree |
| `--overlaytest` | Overlay hit-testing, click-through, self-pollution of frame grabs, hook behavior |
| `--grabtest` | Whether screen capture actually returns pixels on this machine |
| `--uitest` | Settings-window construction, hotkey manager, clearing a hotkey |
| `--pathtest` | Writability of capture output directories |
| `--logprobe` | Where startup logging lands, and why each candidate failed |
| `--startuptest` | Startup time |
| `--probe` | Whether a set of common key combinations is already taken |
| `--makeicon` | Regenerate `app.ico` |
| `--uishot` | Capture screenshots of the Settings window and overlay |

Self-test output is mirrored to `%LOCALAPPDATA%\LongShot\diag.log` (stdout is not attached in a GUI subsystem).

<details>
<summary><strong>Startup log and "it won't open" troubleshooting</strong></summary>

The startup log lives at `%LOCALAPPDATA%\LongShot\LongShot-startup.log` and is never written next to the exe. Each launch appends about a dozen lines — the most direct evidence when the app won't start or seems stuck:

- how long each startup phase took
- how this launch was triggered: exe path, base directory, working directory, command-line arguments, show mode
- single-instance check (brought an existing window forward / started normally)
- config load and hotkey registration results
- whether the window eventually appeared

The log location is probed in order: `%LOCALAPPDATA%\LongShot\` → `%APPDATA%\LongShot\` → next to the exe → `%TEMP%`. A normal machine stops at the first one.

To see the final location and why each candidate failed:

```powershell
LongShot.exe --logprobe
```

The result is written to `_logprobe.txt` next to the exe.

### Launches from a shortcut but not from Explorer?

Check the "startup environment" line in the log:

| Log clue | Meaning |
| --- | --- |
| `Show mode=SW_SHOWMINNOACTIVE (minimized…)` | The shortcut is set to "Run: Minimized". LongShot restores the window and adds a line about it. |
| `Working directory=` is not the exe folder | Normal. All resources are resolved from the exe path, not the working directory. |
| `Args=[…]` contains something like `--probe` | The app runs the self-test and exits without showing a window. |
| Not even `=== Startup` | The app never started: broken shortcut target, blocked by SmartScreen, or the single-file temp folder is locked by security software. |

**If the temp folder is unwritable**, the app logs one line and falls back to the classic visual style; functionality is unaffected and it won't crash.

</details>

## Build from source

You need the **.NET 10 SDK (Windows)**; the project targets `net10.0-windows`.

```powershell
dotnet build -c Release
dotnet run -c Release

# Package as a self-contained single-file exe
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -o publish
```

## Publish to GitHub

The repository includes a release script that does it all: build → package → commit source → push → create or update a Release.

Double-click `upload-to-github.cmd`, or specify a repository and tag:

```text
upload-to-github.cmd your-name/LongShot v1.3.6
```

- Source goes into the repository; `bin/obj/publish/zip/startup logs` are excluded by `.gitignore`.
- Release assets are `LongShot-<Tag>-win-x64.zip` (exe only) plus a matching `.sha256`.

> Double-clicking the `.ps1` directly may be blocked by the `RemoteSigned` policy; the `.cmd` wrapper already passes `-ExecutionPolicy Bypass`.

## FAQ

**SmartScreen blocks the first launch?**  
The exe is not code-signed. If you trust the source, choose "More info → Run anyway".

**The hotkey does nothing?**  
- Another app may own it; Settings will say "cannot set".
- A `Win` combination may register successfully but never fire; Settings asks you to test it.
- With multiple instances, the old instance owns the hotkey — close the extra one.

**A section is missing from the long image?**  
See "Known limitations": scrolling too fast (no frame overlap), strictly periodic content, and animated regions can all cause frames to be skipped.

<details>
<summary><strong>Known limitations</strong></summary>

- **Sticky headers / fixed sidebars** are captured in every frame and repeat in the long image. Registration excludes rows that don't move with scrolling, but they still appear in the output; removing them needs separate fixed-region detection, which isn't implemented yet.
- **Strictly periodic content** across the whole screen can't be resolved from a single frame: candidates one period apart score identically, so frames may be skipped repeatedly and the image may contain only the first screen. Shrink the selection so it contains non-repeating content to recover. The trade-off is deliberate: better to lose content than to append earlier page content to the bottom.
- **Scrolling more than 7/8 of the selection height in one frame** (dragging the scrollbar, fast trackpad flicks) leaves adjacent frames with no overlap — registration is impossible and that segment is lost. The app falls back to aligning with the first frame; order stays correct, but a gap may remain.
- **Scrolling exactly one content period** (two pixel-identical frames) is treated as "no scroll"; that segment is not included.
- **Animated or video regions** make registration unreliable; those frames are skipped and the image may miss a small section (the overlay reports "skipped N frames").
- **Total output is capped at 30 megapixels** (about 120 MB of memory); when the cap is reached, the overlay asks you to finish and capture the next part.
- **Rapid repeated launches may open a second window**: Windows only grants foreground rights to the current foreground process, so if bringing the existing window forward is denied, LongShot opens a new one. The new instance's hotkey is then owned by the old one; the status bar says so — close one of them.
- The exe is not code-signed, so SmartScreen or security software may block the first run.

</details>

## Version history

Release notes and downloadable builds are on this repository's **Releases** page.
