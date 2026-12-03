# Usage widget for Linux

Codex Usage puts two matching quota rings and percentages in the GNOME top
bar. Choose Codex (ChatGPT) or Claude Code in Preferences. `5h` and `W`
show the five-hour and weekly windows for the selected provider. An
unavailable window shows a dash.
Click the indicator to see linear bars for the quota remaining in each window,
along with local reset times and live countdowns. An unavailable quota is
labeled and has no bar. Stale data is marked in the panel and details.

## Requirements

- x86-64 Linux with GNOME Shell 46–50, including Ubuntu 24.04 LTS,
  Ubuntu 26.04 LTS, and Debian 13 with GNOME.
- The official CLI for your chosen provider, signed in with a subscription.
  Demo mode works without a CLI. The prebuilt release runs as a regular
  desktop user without a separate language runtime.

## Install

Extract `codex-usage-linux-x64.tar.gz`. From the extracted folder, as your
regular desktop user, run:

```sh
./install.sh
```

The installer enables the extension for your user. When GNOME needs to discover
or reload it, log out and back in as directed. If your session blocks user
extensions, check the Extensions app. Run the same command to upgrade.

Choose **Preferences** from the top-bar menu or run
`gnome-extensions prefs codex-usage@agent-usage`. Enable **Demo mode** there to
try the indicator with sample data for either provider.

### Set up Codex

Select **Codex (ChatGPT)**, the default usage source. If the CLI is undetected,
set its absolute executable path and apply it. Detection checks the graphical
session's `PATH`, `~/.local/bin`, and `~/.cargo/bin`. **Refresh** requests
updated quotas. Sign-in and cancel appear when relevant.
**Account → Sign out of shared Codex session** also affects the CLI and other
clients using that account. API-key login uses separate billing.

### Set up Claude Code

1. Sign in to the installed `claude` CLI with a Claude.ai Pro, Max, or Ultra
   account. Use `claude auth login` if needed.
2. In GNOME **Preferences**, select **Claude Code** under **Usage source**, then
   click **Copy setting**.
3. Add the copied `statusLine` property to your Claude Code user settings
   (usually `~/.claude/settings.json`). Merge the property into any existing
   settings. If you already have a status-line script, keep it and pass the
   same stdin JSON to the copied command from that script as well.
4. In a trusted project, use Claude Code interactively. When the CLI receives
   a response that carries subscription rate limits, the widget updates
   within five seconds.

Claude Code sends updates as part of its documented status line. The widget
only saves the two quota windows and the report time. **Refresh** rereads the
latest local report. Reports older than six minutes show as stale, and each
window disappears at its reset time until the CLI sends a fresh value.
The CLI and desktop must use the same `XDG_CACHE_HOME` if you customize it.
[Claude Code status-line reference](https://code.claude.com/docs/en/statusline)

The widget stores separate provider snapshots under
`${XDG_CACHE_HOME:-$HOME/.cache}/codex-usage-widget`. The Codex cache includes
an account fingerprint. GNOME stores the provider, demo toggle, and Codex path
in GSettings.

## Build and verify

On the build machine, install Go 1.26 or newer and Node.js in addition to the
GNOME command-line tools (`gnome-extensions`, `gjs`, `glib-compile-schemas`).
From the repository root:

```sh
bash Source/scripts/Build-Linux.sh
```

The script runs Linux tests, builds the precompiled Go helper,
and writes the archive and `SHA256.txt` to `Source/artifacts/linux-x64/`.
Run `sha256sum -c SHA256.txt` beside the archive to check the release download.
The fake-server tests exercise the actual quota transport without a live
account. See the repository verification record for the live-account checklist.

## Uninstall

Run from the extracted archive:

```sh
./install.sh --uninstall
```

GNOME configuration and quota caches are retained for a future reinstall.
If you configured a Claude status line, remove the recorder command from
your Claude Code settings or script.
