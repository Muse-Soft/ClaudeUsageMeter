# ClaudeUsageMeter

English · [Tiếng Việt](README.md)

A small, transparent, always-on-top Windows widget that shows how much of your Claude subscription limit you have used in the **5-hour** and **7-day** windows, and whether you are burning it **faster or slower than an even pace**.

![Two accounts](docs/screenshot-2-accounts.png)

Each window is two nested rings:

- **Outer ring** = % used (green: on/under pace · amber: ahead of pace · red: far ahead or ≥ 90%).
- **Inner ring** (blue) = % of the window's time that has elapsed.
- **White tick** on the outer ring = the "even pace" position.

Below the rings: time left and `▲ fast / ▼ slow / ● on pace`. Hover for the reset time and the projected % at reset.

## Features

- **Multiple accounts**, one block per account.
- **Alerts**: Windows notifications when usage crosses thresholds (default 75% and 90%) and when a window resets; each threshold fires once per cycle.
- **Auto-hides for full-screen apps** (games, video, presentations) on the monitor the widget is on.
- **Languages**: English, Tiếng Việt, 简体中文, 日本語, 한국어, Español, plus your own via JSON files. Follows Windows by default.
- Optional monthly **billing-day** line, per account.
- Refresh button, auto-refresh every 10 min, drag to position, adjustable background opacity, tray icon, start with Windows.

## How it gets data, and privacy

It runs `claude -p "/usage" --no-session-persistence` and parses the `Current session` / `Current week (all models)` lines.

- This is handled locally by the CLI: **zero model turns, zero tokens** (checked with `--output-format json`) and no stray sessions.
- The app **does not read your tokens or credentials**; it only calls the `claude` CLI.
- No paths, emails or personal data are in the source. Everything personal lives in local config (git-ignored).
- The account email (from `claude auth status`) is stored only in your local `settings.json`, to label accounts.

## Configuration

File: `%LOCALAPPDATA%\AI-Tools\ClaudeUsage\settings.json` (created automatically; see [settings.example.json](settings.example.json)).

| Key | Meaning | Default |
|---|---|---|
| `RefreshMinutes` | How often the CLI is called | `10` |
| `Language` | `auto`, `vi`, `en`, `zh`, `ja`, `ko`, `es`, or the code of your own language file | `auto` |
| `AutoHideFullscreen` | Hide for full-screen apps | `true` |
| `AlertsEnabled` / `AlertOnReset` / `AlertThresholds` | Usage alerts, reset alerts, % thresholds | `true` / `true` / `[75, 90]` |
| `Topmost`, `BackgroundOpacity` | Always on top, background opacity (0..1) | `true`, `0.55` |
| `ClaudePath` | Path to `claude.exe` if auto-detection fails | `null` |
| `Accounts[]` | `Name`, `ConfigDir`, `BillingDay` per account | one default account |

**Where the claude CLI is** (never hard-coded in source). Priority:

1. `ClaudePath` in `settings.json`.
2. Environment variable `CLAUDE_USAGE_CLAUDE_PATH`, set in Windows or in a `.env` file (next to the exe or in the config folder above; only `CLAUDE_USAGE_*` variables are read; see [.env.example](.env.example)).
3. Auto-detect: `PATH` → `~\.local\bin` → the CLI bundled with the Claude desktop app (`%LOCALAPPDATA%\Claude-Data\...`, newest version) → npm.

## Multiple accounts

Each account is a separate, signed-in Claude config folder (`CLAUDE_CONFIG_DIR`).

1. Sign in to another account: point `CLAUDE_CONFIG_DIR` at a folder, run `claude`, then `/login`.
2. Right-click the widget → **Accounts → Add account…** → pick that folder (checked with `claude auth status`).
3. With 2+ accounts each block shows a name (from the email, or set `Name`). Remove accounts from the same menu.

## Adding a language

Create `%LOCALAPPDATA%\AI-Tools\ClaudeUsage\lang\<code>.json`, e.g. `fr.json`, as `{ "key": "text" }`. Missing keys fall back to English. All keys are in [Languages.cs](Languages.cs) (`"lang.name"` is the menu label). Then pick it under **Language**.

## Build

Needs the .NET 9 SDK (running needs the .NET 9 Desktop Runtime).

```powershell
.\build.ps1           # publish to .\dist and run
.\build.ps1 -NoRun
```

Checks: `dist\ClaudeUsageMeter.exe --selftest out.txt` (parser, languages, alerts, live CLI). Demo screenshot with fake data: `dist\ClaudeUsageMeter.exe --snapshot out.png [lang] [accounts] [bgOpacity]`.

## Assets

`Assets/logo.png` and `Assets/app.ico` are the author's (M-Software) logo. If you fork, replace them with your own.

## License

[MIT](LICENSE). The license covers the source code; the logo in `Assets/` is M-Software branding and is not included in the grant.
