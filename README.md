<div align="center">

# HabitGrid

**A local-first habit tracker, planner and focus timer for Windows, with desktop widgets.**

[![CI](https://github.com/hoangmanhtruong-dev/daily_widget_habit/actions/workflows/ci.yml/badge.svg)](https://github.com/hoangmanhtruong-dev/daily_widget_habit/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/hoangmanhtruong-dev/daily_widget_habit?include_prereleases&sort=semver)](https://github.com/hoangmanhtruong-dev/daily_widget_habit/releases)
[![License](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?logo=windows)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)

[Features](#features) · [Screenshots](#screenshots) · [Getting started](#getting-started) · [Architecture](#architecture) · [Changelog](CHANGELOG.md) · [Tiếng Việt](#tiếng-việt)

<img src="docs/store/screenshots/v6.0/en/01-today-bento.png" alt="HabitGrid Today view" width="860">

</div>

---

HabitGrid helps you build habits, plan your day and stay focused without handing your data to anyone. Habits, check-ins, journal entries and settings live in a SQLite database on your PC. Optional integrations only connect to outside services when you configure them.

## Features

| Area | What you get |
| --- | --- |
| **Habit tracking** | Check-ins by status, count or duration; dual (+/−) habits, no-weekend schedules, sub-steps, habit stacking and gentle streak repair ("never miss twice"). |
| **Today & views** | Bento-style Today dashboard, Calendar with day inspector, heatmaps, Streak Timeline and a Matrix Board (habits × days). |
| **Planning** | Time-blocking Planner with daily rituals, Goals with month/quarter/year/5-year horizons and protocols, Quick To-Do inbox with rollover. |
| **Focus** | Pomodoro, Flowmodoro, countdown and stopwatch, with ambient sounds; focus minutes count toward your habits. |
| **Desktop widgets** | A Dynamic Island pill pinned to the top of the screen (or floating), plus desktop widgets for quick +1 check-ins, Goal of the Day and reminders. |
| **Insights** | Momentum score, analytics and multi-habit comparison. |
| **Journal** | Daily notes with mood tracking, guided prompts, search and an optional PIN / Windows Hello lock. |
| **Your data** | CSV / JSON export, snapshot backup and restore, encrypted backups, and a one-click "delete all my data". |
| **Languages** | Vietnamese, English, Japanese and Korean. |

## Screenshots

| Planner & rituals | Focus & Dynamic Island |
| :---: | :---: |
| <img src="docs/store/screenshots/v6.0/en/02-planner-rituals.png" alt="Planner" width="420"> | <img src="docs/store/screenshots/v6.0/en/03-focus-island-toast.png" alt="Focus" width="420"> |
| **Goals & protocols** | **Insights** |
| <img src="docs/store/screenshots/v6.0/en/04-goals-protocols.png" alt="Goals" width="420"> | <img src="docs/store/screenshots/v6.0/en/05-insights-analytics.png" alt="Insights" width="420"> |

## Getting started

### Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11, x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows SDK with `makeappx.exe` (only needed for MSIX packaging)

### Build and run

Run these from the repository root:

```powershell
dotnet restore HabitGrid.sln
dotnet build HabitGrid.sln -c Release --no-restore
dotnet run --project src/HabitGrid.WinUI/HabitGrid.WinUI.csproj -c Release -p:Platform=x64
```

To run only the widget process after a build:

```powershell
pwsh -File tools/run-widgets.ps1   # restarts WidgetHost if it is already running
```

### Tests

```powershell
dotnet test HabitGrid.sln -c Release --no-build
```

CI also launches the WinUI app with `--smoke` and the WidgetHost with `--selftest`; see [.github/workflows/ci.yml](.github/workflows/ci.yml).

### Packaging (MSIX)

`build/package-store.ps1` produces an unsigned MSIX in `artifacts/store/`. Before packaging a release, read the [versioning rules](.agents/rules/release-versioning.md) and the [Store submission guide](docs/store/GUIDE-SUBMISSION.md).

```powershell
pwsh -File build/package-store.ps1 -Version 6.0.1.0
```

## Architecture

```
HabitGrid.WinUI ───────┐                   ┌── HabitGrid.WidgetHost (WPF)
  (main app, WinUI 3)  │                   │     Dynamic Island & widgets
                       ▼                   ▼
            HabitGrid.Presentation    HabitGrid.UI
             (view models, logic)     (shared controls)
                       │                   │
                       ▼                   ▼
   HabitGrid.Platform (Windows integration) · HabitGrid.Core (domain)
                       │
                       ▼
            HabitGrid.Data (SQLite, migrations, backup)
```

| Project | Responsibility |
| --- | --- |
| `src/HabitGrid.WinUI` | Main WinUI 3 application |
| `src/HabitGrid.WidgetHost` | Separate WPF process for the Dynamic Island and desktop widgets, synced with the app over a named pipe |
| `src/HabitGrid.UI` | Shared widget controls |
| `src/HabitGrid.Presentation` | View models and presentation logic |
| `src/HabitGrid.Core` | Domain model and business rules |
| `src/HabitGrid.Data` | SQLite storage, schema migrations, backup and restore |
| `src/HabitGrid.Platform` | Windows integration: notifications, startup task, Store licensing |
| `src/HabitGrid.Package`, `build/` | MSIX manifest, assets and packaging scripts |
| `tests/` | Unit and UI test projects |
| `docs/` | Specs, design plans, Store listing and policies |

## Releases

Releases are listed on the [Releases page](https://github.com/hoangmanhtruong-dev/daily_widget_habit/releases), and the full history is in [CHANGELOG.md](CHANGELOG.md). The app is distributed through the Microsoft Store; Store builds include an optional HabitGrid Plus subscription.

## Contributing

Bug reports and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and report security issues privately as described in [SECURITY.md](SECURITY.md).

## Privacy and support

- [Privacy policy](docs/store/privacy-policy.md)
- [Terms of use](docs/store/terms-of-use.md) (apply to the Microsoft Store build)
- Support: `developerhoangtruong@gmail.com`

## License

The source code is licensed under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE) for attribution and third-party notices.

The license does not grant rights to the HabitGrid name, logo or Store listing (Apache 2.0, section 6). Buddy character artwork comes from [Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji) under the [MIT License](docs/third-party/FLUENT-EMOJI-LICENSE.txt).

---

## Tiếng Việt

HabitGrid là ứng dụng Windows để theo dõi thói quen, lên kế hoạch trong ngày và tập trung. Dữ liệu (thói quen, check-in, nhật ký) lưu trong SQLite trên máy bạn.

- **Tính năng chính:** check-in theo trạng thái, số lần hoặc thời lượng; Today Bento, Lịch, Matrix Board; Planner và Goals; Pomodoro / Flowmodoro; widget Dynamic Island trên desktop; nhật ký và tâm trạng; xuất dữ liệu và sao lưu.
- **Ngôn ngữ:** tiếng Việt, tiếng Anh, tiếng Nhật, tiếng Hàn.
- **Build:** cần Windows 10 (19041+) hoặc Windows 11 x64 và .NET 10 SDK; chạy các lệnh ở mục [Build and run](#build-and-run).
- **Đóng gói Store:** xem [quy tắc phiên bản](.agents/rules/release-versioning.md) và [hướng dẫn điền hồ sơ](docs/store/HUONG-DAN-DIEN-HO-SO.md).
- **Giấy phép:** mã nguồn phát hành theo [Apache License 2.0](LICENSE).
