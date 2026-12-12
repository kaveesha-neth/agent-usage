# Windows verification

## Claude account settings — 12 December 2026

- Added separate Appearance, Claude Code, and Codex tabs. Claude has sign-in, sign-out, cancellation, refresh, installation checking/help, usage dashboard, executable selection, configuration-folder selection, and diagnostics. Saved Claude paths reconnect without a widget restart; account commands use the same configuration folder as the usage monitor.
- Inspected the installed Claude Code 2.1.23 with `--version` and `--help`. Its help does not list `auth`, so account actions select interactive `/login` or `/logout`. Newer CLIs advertising `auth` use `auth login` or `auth logout` instead. No live login/logout was executed during verification.
- Release solution build: zero warnings/errors. Assertion/integration runner: **85 checks passed**, including synthetic CLI inspection, modern/legacy account arguments, configuration propagation, owned-process cancellation, and clearing old quota when the account/configuration changes.
- Self-contained x64 publish succeeded; installed executable matches staged SHA-256 `21e022adbcd2161ee6ab4b13d8cd3acb055627feaa5f9e105dd53f5aa4c609ce`. Restarted the installed widget; retained `Windows-x64/CodexUsage.before-claude-settings.exe`.
- Windows UI Automation and a screenshot confirmed all three tabs, Claude diagnostics, account controls, executable/configuration selectors, enabled login/logout after CLI inspection, and disabled cancellation when no account action is running. Claude credentials were unchanged across installation and startup inspection.
- The live Claude usage service returned HTTP 429 during this check. Settings correctly displayed the rate-limit cooldown and automatic retry guidance. Full browser login/logout and cancellation of a live account action still need interactive validation; process handling was exercised with a synthetic CLI to preserve the user's current account.

## Ring spacing update — 12 December 2026

- Removed the Cx/Cl labels from ring centers and replaced fixed provider widths with measured content widths.
- Added an immediately applied, saved spacing slider from 0 to 200 px, defaulting to 12 px. Spacing scales with taskbar zoom.
- Release build passed with zero warnings/errors; self-contained x64 publish succeeded. Installed and restarted the updated widget, retaining `Windows-x64/CodexUsage.before-spacing.exe`.
- Windows UI Automation verified the new Settings slider, persistence of 0 px, and absence of both ring labels. At the existing 70% zoom and display scale, overlay width shrank from 134 to 123 physical pixels when spacing changed from 12 to 0. Restored the default 12 px after verification.
- Installed/staged SHA-256 matched: `1651133c372aa09ce8d8d921f62d8990fc812f0aceafad324d703ed9cf706455`. Updated the installed checksum file.

## Claude integration verification — 11 December 2026

- Release solution build: zero warnings and errors; assertion/integration runner: 66 checks passed.
- New checks cover Claude quota parsing, fractional utilization, ISO reset timestamps, model-specific windows, null/malformed values, exclusion of billing/breakdown data, authenticated read-only GET requests, 401/403 handling, 429 cooldown, server failures, repeated-refresh suppression, missing credentials, and unchanged credential files.
- Live usage endpoint read succeeded with the installed Claude Code subscription sign-in. Credentials were not printed or changed.
- Self-contained Windows x64 publish succeeded using the locally available .NET 8.0.31 runtime packages. The normal restore initially stalled; the offline feed and downloaded matching host package completed publishing. Reproduction command:

  ```powershell
  dotnet publish Source/src/CodexUsage.Widget -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=8.0.31 -p:NuGetAudit=false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true --source Source/offline-feed -o Source/artifacts/win-x64
  ```

- Installed executable SHA-256 matches the staged publish: `378af3c733426e83713cb42fb87f108c9dca7cffed3aa91f1ed7785894f7dbd4`. Updated `Windows-x64/SHA256.txt`; preserved the prior installed executable as `Windows-x64/CodexUsage.before-claude.exe`.
- Restarted the installed app successfully. Screen inspection confirmed green Codex and terracotta Claude rings at the existing 70% taskbar zoom. Windows UI Automation confirmed live desktop text: Codex 94% session remaining; Claude 100% session and 98% weekly remaining, with a weekly reset countdown. Claude's session reset was null and displayed as unavailable. The session had reset after the initial endpoint probe reported 68% remaining.
- Not exercised in this change: Explorer restart, sleep/resume, all zoom/display configurations, live sign-out/renewal, or manual demo isolation. Synthetic demo mode includes both providers; its startup branch does not start either monitor.

Historical publish checks: 25 October 2026 on Windows x64.

## Historical completed checks

| Check | Result |
| --- | --- |
| Release solution build | Succeeded with zero warnings and errors |
| Assertion and integration runner | 34 checks passed |
| Windows x64 self-contained publish | Succeeded; single-file `CodexUsage.exe` produced |
| Local executable replacement | SHA-256 matched the staged build; the replacement process started and remained running |

The automated runner covers quota parsing, null and changed fields, reset timestamps and time zones, stale data, reconnects, app-server JSONL exchange, and blocked methods. It uses synthetic fixtures and a fake subprocess server. These checks do not establish that the live account display matches the official dashboard.

## Manual Windows checks still needed

- [ ] Compare a signed-in account's buckets, percentages, and reset times with the official usage dashboard.
- [ ] Check managed sign-in, cancellation, sign-out, and API-key-only behavior.
- [ ] Confirm the desktop view appears behind ordinary windows and survives Explorer restart, display changes, and sleep/resume.
- [ ] Confirm the fallback, Recover widget, click-through, and Start with Windows controls.
- [ ] Enable the taskbar view and verify both views stay visible together.
- [ ] Hover over the ring, percentage, and gap; confirm the popover appears above a bottom taskbar and its countdown updates.
- [ ] Try taskbar zoom at 50%, 100%, and 200%, adjust the offset, change display scaling, and restart Explorer; confirm the overlay returns and remains visible.
- [ ] Run `--mock` separately and confirm permanent DEMO markings and no live app-server or cache use.

Explorer desktop attachment and taskbar overlay placement depend on Windows shell behavior. Vertical and automatically hidden taskbars are outside the supported taskbar placement mode. The executable is unsigned, and the Codex CLI is a separate prerequisite.

## Latest automated checks

On 27 November 2026, the Windows Release solution build succeeded with zero warnings and errors, and all 34 assertion and integration checks passed. Publishing, live-account validation, and desktop/taskbar interaction were not repeated in that run. The manual checklist above remains open.

See the [Windows guide](README.md), [release guide](RELEASING.md), and [verification index](../../VERIFICATION.md).
