<p align="center"><img src="docs/daylight.png" width="92" height="92" alt="Daylight sunrise icon"></p>
<h1 align="center">Daylight for Windows</h1>
<p align="center">Pin the widgets you use every day. Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>W</kbd> to bring the whole dashboard back.</p>
<p align="center"><a href="https://github.com/avarexis-glitch/Daylight/releases/latest"><strong>Download for Windows</strong></a> · <a href="#optional-data-feed">Set up a feed</a> · <a href="#build-from-source">Build from source</a> · <a href="https://github.com/avarexis-glitch/Daylight/issues">Report a problem</a></p>

Daylight is a native C# and WPF app for Windows 11. Run it from a folder, choose the widgets you want, and move them around your desktop. Each widget remembers its size and position. You can snap widgets together, lock their positions, fade them behind other apps, or let clicks pass through.

## Get started

1. Download **Daylight-v1.0.0-Windows.zip** from [Releases](https://github.com/avarexis-glitch/Daylight/releases/latest), extract it and open **Daylight.exe**. The build is unsigned. The full source is included.
2. Select **+** on a card to put it on your desktop. Choose **Alerts → Add to desktop** for the square notification tile. Previews may be visible to anyone looking at the screen.
3. Drag a widget by its title. Right-click for sizes, locking, always-on-top and removal. Hold **Ctrl** while dragging to bypass snapping.
4. Click the sunrise in the system tray to reopen the dashboard. Right-click it for settings or **Quit Daylight**. Starting with Windows is optional.

Run the offline tests below to generate dashboard and widget previews with fictional data.

## Widgets

| Widget | How it works |
| --- | --- |
| Batteries | Shows the laptop, a paired iPhone when Windows reports its level, and the active audio output. Yellow below 20%, red below 10%, green with a bolt while charging. |
| Alerts | Shows two recent notifications from Windows. Open it for up to 20, including phone alerts mirrored by Phone Link. Windows permission may be required. |
| Weather | Choose a preset city. The default is London. Forecasts come from [Open-Meteo](https://open-meteo.com/) with [wttr.in](https://wttr.in/) as a fallback. |
| Music | Controls the current Windows media session. Player support varies. |
| Reminders | Create local tasks and timed alerts. Keep Daylight running to receive them. |
| Calendar and University | Read upcoming events, exams and revision sessions from an optional feed. |
| Mail and ChatGPT | Display message summaries and a briefing supplied by that feed. |

Bluetooth battery support depends on what the device and driver report. Daylight can use recent MagicPods service log entries for the active device when available. It can estimate charging from a rising level. The direct JBL Go 4 battery request is experimental. A dash means no reading is available.

## Optional data feed

Daylight does not sign in to your email, calendar or ChatGPT account. To try the four feed-based widgets, select **Settings → Select synced file** and choose a copy of [docs/feed.example.json](docs/feed.example.json). Change the example dates to upcoming dates. A local script or an automation you control can update the same file in a private synced folder.

- Use version `1`. Set `updated` to a newer ISO 8601 timestamp on every change. Daylight checks the file every 30 seconds and caches the last valid update.
- Include `events`, `mail` and `brief` arrays, even when empty. Keep the file under 1.5 MB. Use timestamps with an explicit UTC offset.
- Use `School`, `Personal` or `iCloud` for mail accounts. Include `exam` in exam titles and start study events with `Revision:` for the University widget.
- Keep account credentials and access tokens out of the feed. Keep your real feed outside the repository.

## Privacy

Daylight stores settings, reminders, a local feed copy and forecast data in `%LOCALAPPDATA%\Daylight`. These files are plain text. Notification previews stay in memory. Daylight reads device status and output levels locally. It does not record audio or send your messages to the weather providers. Weather requests include the coordinates of the selected city.

To remove Daylight, turn off **Start Daylight when I sign in**, quit from the tray and remove the extracted app folder. Back up any reminders you need before removing the local data folder.

## Build from source

Use Windows 11 with the .NET Framework 4.x compiler and Windows Runtime metadata. Tested on Windows 11 ARM64. The build targets AnyCPU and uses no NuGet dependencies. In PowerShell, from the project root, run

```powershell
.\Build.cmd test
.\Build.cmd
```

Tests use sample data in `test-output`. The second command produces `Daylight.exe` with its icon embedded. Close the app before replacing the EXE. Software rendering is the default. Launch with `--hardware` to use WPF's automatic rendering mode.

When reporting a problem, include your Windows version, processor architecture and steps to reproduce it. Redact personal content from screenshots and logs.

## License

[MIT](LICENSE.txt). Daylight is an independent project. Product names and trademarks belong to their respective owners.
