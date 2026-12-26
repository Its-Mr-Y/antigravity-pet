# Antigravity CyberCat — Desktop Pet + Live Usage Meter

A lightweight native Windows desktop companion (cute grey cybernetic cat) + always-on-top Antigravity quota meter.

## How it works (0 token / 0 usage cost)
- **Quota Meter**: Runs the official Antigravity CLI command `agy usage --json` in the background every 60 seconds (configurable: 30s / 1m / 2m / 5m). Verified `0` tokens consumed.
- **Live Agent Reactions**: Uses official Antigravity global hooks (`~/.gemini/config/hooks.json` -> `pet-hook.exe`) to react immediately when Antigravity starts thinking, runs tools, waits for input, or completes a task.

## Controls
- **Click the cat**: Pet it for hearts & cyber-purrs!
- **Drag cat or card**: Move anywhere on your monitor(s) (position auto-saves).
- **Click `▾` / double-click card**: Toggle Compact vs. Expanded usage details (local reset clock times, account info, quick action pills).
- **Click `↻`**: Force-refresh usage immediately.
- **Right-click cat, card, or system tray icon**: Movement modes (`Perch & Pace`, `Free Roam`, `Still`), refresh interval, cat size, opacity, Always on Top, Launch on Windows Startup, Tuck Away / Show, and Quit.

## Rebuilding
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
