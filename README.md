# Antigravity CyberCat — Anime Desktop Pet + Usage Meter

A lightweight native Windows desktop companion (anime cyberpunk grey cat) + live Antigravity quota meter.

## How it works (0 token / 0 usage cost)
- **Quota Meter**: Runs the official Antigravity CLI command `agy usage --json` in the background every 60 seconds (configurable: 30s / 1m / 2m / 5m). Verified `0` tokens consumed.
- **Live Agent Reactions**: Uses official Antigravity global hooks (`~/.gemini/config/hooks.json` -> `pet-hook.exe`) to switch poses automatically when Antigravity thinks, runs tools (holo-laptop coding pose!), needs input, or finishes a task.

## Meter Styles
- **Ultra-Minimal (Default)**: Tiny frosted circular progress ring for **Gemini Weekly** tucked beside the cat — minimum screen footprint. Click the ring to sync, hover for reset time, double-click to switch to Compact bars.
- **Compact**: Sleek frosted glass card showing Gemini 5h, Gemini Weekly, and Claude/GPT bars (click the little circle icon in the header to jump right back to Ultra-Minimal).
- **Expanded**: Full breakdown with local reset clock times, account info, and quick action pills.

## Controls
- **Click the cat**: Pet it for anime hearts, sparkles, and bounce!
- **Drag cat or ring/card**: Move anywhere on your monitor(s) (position auto-saves).
- **Right-click cat, ring, card, or system tray icon**: Switch **Meter Style** (`Ultra-Minimal`, `Compact`, `Expanded`), **Cat Size** (`Small`, `Medium`, `Large`), **Cat Movement** (`Still`, `Perch & Pace`, `Free Roam`), refresh interval, opacity, Always on Top, Launch on Windows Startup, Tuck Away, and Quit.

## Rebuilding
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
