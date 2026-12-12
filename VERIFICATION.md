# Verification records

Verification is tracked separately for each platform so historical results are distinguishable from current checks.

| Platform | Recorded automated checks | Still requires manual validation |
| --- | --- | --- |
| [Windows](Source/windows/VERIFICATION.md) | Release build and 85 checks passed on 12 December 2026. Self-contained publish, executable replacement, Claude account settings, and configurable ring spacing verified; live Claude usage was also verified on 11 December. | Interactive account actions, Explorer attachment/recovery, full scaling and taskbar interaction checks, startup, and demo isolation. |
| [Linux / GNOME](Source/linux/VERIFICATION.md) | Previously recorded Go, GJS, fake-server, archive, and isolated GNOME session checks on Ubuntu 26.04.1 / GNOME 50.1. | Regular-desktop appearance, accessibility, scaling, live quota and account actions, and session recovery. |

The Linux checks were not rerun during the documentation update on 27 November 2026. Automated fake-server checks do not establish that live quotas match the official dashboard.

Use the [Windows checklist](Source/windows/VERIFICATION.md) and [Linux checklist](Source/linux/VERIFICATION.md) before releasing their respective builds. Record the environment, CLI version, source commit, date, and actual results when completing checks.

See [release preparation](RELEASING.md) and [source development](Source/README.md).
