# Codex Usage Widget

**See how much quota you have left and when it resets, right from your desktop.**

[Download from GitHub Releases](https://github.com/kaveesha-neth/agent-usage/releases) · [Linux setup](#linux-gnome-extension) · [Windows setup](#windows) · [Privacy](#privacy-and-data)

## At a glance

<p align="center">
  <img src="docs/images/gnome-top-bar.png" alt="GNOME top-bar indicator with 5h and W quota rings and percentages" width="187"><br>
  <img src="docs/images/gnome-popover.png" alt="GNOME popover with five-hour and weekly quota bars, reset times, and countdowns" width="346"><br>
  <em>GNOME extension shown with sample quota data.</em>
</p>

- **Linux:** Choose Codex (ChatGPT) or Claude Code. See `5h` and `W` quota in the GNOME top bar. Click for progress bars, local reset times, and live countdowns.
- **Windows:** Keep a desktop widget in view, with an optional taskbar ring and hover details.
- **Both:** Show CLI-reported subscription quota and include a demo mode.

## Linux (GNOME extension)

**Desktop requirements:** x86‑64 Linux with GNOME Shell 46–50, including Ubuntu 24.04 LTS, Ubuntu 26.04 LTS, and Debian 13 with GNOME. The release includes the extension and its helper. You can install it as a regular user without Go or .NET.

### Install or upgrade

Download `codex-usage-linux-x64.tar.gz` from the [GitHub Releases page](https://github.com/kaveesha-neth/agent-usage/releases) (not the automatically generated source archive). Open a terminal in the download folder and run these commands as your regular desktop user:

```sh
tar -xzf codex-usage-linux-x64.tar.gz
cd codex-usage-linux-x64
./install.sh
```

The installer enables the extension for your user. Log out and back in if prompted, including after an upgrade. If it still doesn't appear, open the GNOME **Extensions** app and turn on **Codex Usage**. To upgrade, extract the newer archive and run the same installer.

### Connect your account or try demo mode

- **Codex (ChatGPT)** is the default. Use the official Codex CLI signed in with your ChatGPT account. If the extension can't find the CLI, set its executable path in **Preferences**.
- **Claude Code** uses your existing Claude.ai sign-in and requires a Pro, Max, or Ultra subscription. Open **Preferences → Usage source → Claude Code**, use **Copy setting**, and add the `statusLine` entry to your Claude Code settings. The widget shows quota after a regular interactive CLI turn supplies its first report. See the [Claude Code setup steps](Source/linux/README.md#set-up-claude-code).
- **Demo mode** shows sample quotas and works without a CLI.

### Uninstall

From the extracted `codex-usage-linux-x64` folder (re-extract the archive if needed), run:

```sh
./install.sh --uninstall
```

This removes the extension and its helper while retaining widget preferences and quota caches. If you configured the Claude status line, remove the recorder command from your Claude Code settings.

See the [Linux guide](Source/linux/README.md) for build and troubleshooting details.

## Windows

### Requirements

- Windows 10 or 11 on x64. The source also supports a Windows ARM64 build.
- The official [Codex CLI](https://developers.openai.com/codex/cli) installed and signed in with a managed ChatGPT account. API-key billing does not provide the subscription quota shown here.
- No separate .NET installation is needed for a self-contained release build. Building from source requires the .NET 8 SDK on Windows.

The Windows executable is unsigned.

### Run the widget

Once a Windows x64 ZIP is published on this project's GitHub **Releases** page, extract the whole ZIP to a permanent folder and run `CodexUsage.exe`. The executable is distributed as a release asset, not committed to the source repository. See [RELEASING.md](RELEASING.md) for packaging details.

The widget uses the Codex CLI's existing managed sign-in. If sign-in is needed, use **Sign in with ChatGPT** from the tray icon. If the CLI is not found, open **Settings**, select the native `codex.exe`, save, quit, and relaunch. A custom npm installation may need that path selected manually; the widget does not run `codex.cmd` or shell scripts.

Drag the desktop widget to position it. Its tray icon provides Settings, refresh, lock, click-through recovery, startup registration, and Quit. Only one widget instance runs per Windows session, so quit before switching between live and demo modes.

### Desktop and taskbar views

The desktop view shows every quota bucket and window returned by the CLI. It displays quota remaining, local reset time, a live countdown, and connection freshness. Values that the service does not return remain unavailable. The bar represents `max(0, 100 - usedPercent)` and is visually clamped to 0–100; it does not invent daily, weekly, or monthly counts.

Enable **Taskbar widget** in Settings to show a ring and percentage on the primary horizontal taskbar **while the desktop view remains visible**. The ring uses the first reported 300-minute window. If none is reported, it shows an empty ring and an unavailable mark. Hover anywhere over the ring, number, or space between them for a detail popover with all returned windows. The popover includes quota remaining, reset times, and ticking countdowns. Right-click the taskbar view to open Settings.

Use **Taskbar offset** to move the overlay left of the notification area and **Taskbar zoom** to scale it from 50% to 200%. These settings save immediately. The overlay does not reserve taskbar space, so other icons can overlap it. Vertical and automatically hidden taskbars are not supported by this placement mode.

The desktop view normally attaches to Explorer's desktop layer so ordinary windows appear above it. This uses undocumented Windows behavior and can vary with Explorer versions, wallpaper tools, and virtual desktops. Settings offers a non-topmost bottom-window fallback. **Recover widget** in the tray menu restores selection and placement if the desktop view becomes inaccessible. The fallback can be hidden by Show Desktop.

### Build and verify from source

From PowerShell on Windows, install the .NET 8 SDK and run:

```powershell
cd Source
dotnet build .\CodexUsage.sln -c Release
dotnet run --project .\tests\CodexUsage.Tests -c Release --no-build
dotnet run --project .\src\CodexUsage.Widget -c Release
```

For an isolated synthetic display, quit the live widget and run:

```powershell
dotnet run --project .\src\CodexUsage.Widget -c Release -- --mock
```

The mock is permanently marked **DEMO**, does not start the app server, and never reads or writes the live usage cache. To publish a self-contained single-file Windows build after the checks, run `.\scripts\Build.ps1` from `Source`. Use `.\scripts\Build.ps1 -Runtime win-arm64` for ARM64. The output is in `Source/artifacts/<runtime>/` and is ignored by Git. The tests are a standalone assertion runner; `dotnet test` is not its verification command.

`Source/schemas/` is a checked-in protocol snapshot generated from Codex CLI 0.159.2. To compare your installed CLI's schema without signing in, run `.\scripts\Verify-CodexSchema.ps1` from `Source`; its default `schemas-local/` output is ignored. Review protocol changes before changing the quota adapter. See [VERIFICATION.md](VERIFICATION.md) for completed checks and the remaining manual Windows checklist.

## Privacy and data

Codex uses its local app-server process for account and rate-limit data. Sign-in, cancel sign-in, and sign-out run only when selected. Sign-out affects the shared CLI session. Claude Code sends quota figures and reset times through its local status line. Both modes open the provider's usage dashboard when selected.

The local caches contain quota fields and the report time. The Codex cache also contains a one-way account fingerprint. Claude Code manages its own authentication. Windows stores settings and cache in `%LOCALAPPDATA%\CodexUsageWidget`. Linux stores settings in GNOME and the caches under `$XDG_CACHE_HOME/codex-usage-widget` (default `~/.cache/codex-usage-widget`).

This is an unofficial project. It is not made or endorsed by OpenAI. See the [license](LICENSE) and [third-party notices](Notices/).
