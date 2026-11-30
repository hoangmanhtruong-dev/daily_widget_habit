# Changelog

All notable changes to HabitGrid are listed here. Versions follow the MSIX package version (`Major.Minor.Build.Revision`). Store release notes in each language live in [docs/store/](docs/store/).

## [6.0.1] — 2026-12-01 · "Graphite Teal Bento"

### Added
- Dynamic Island pinned flush to the top-center of the primary screen, with a right-click menu to switch between pinned and free-floating.
- Borderless bottom-right reminder cards with **Done**, **+1**, **30m** and **Skip** actions, including the 21:00 streak-rescue reminder. Falls back to Windows notifications when WidgetHost is closed.
- USD reference pricing (`$2.99/mo · $19.99/yr · $29.99 lifetime`) for English and global markets.
- Store screenshots for v6.0 in English, Vietnamese, Japanese and Korean.

### Changed
- Graphite Teal Bento redesign: Today Bento (12/8/4), Focus (7:5) with Flowmodoro and binaural beats, Planner (4:8) with daily rituals, Goals (6:6) with M/Q/Y/5Y horizons and protocols, Calendar Inspector and a sticky-name Matrix Board.
- Toasts, dialogs, crash prompts and error banners share one glass style across the app.
- Free plan expanded to 8 active habits, 4 goals, 5 time blocks per day and 5 areas.
- Store packaging and asset generation scripts updated; default MSIX version is now `6.0.1.0`.

### Fixed
- WidgetHost and WinUI now log window close and process exit.

## [5.0.0] · "Fluent Glass Studio"

- Liquid Glass UI with an adaptive 3-pane studio, sidebar filters (time of day, areas, routines) and Compact / Tile / Matrix view modes.
- In-app Focus Capsule with a multi-layer ambient mixer.
- Momentum score and curve, Quick To-Do inbox with rollover, habit sub-steps.
- Habit packs and free CSV / JSON export.
- Pro tools: evolving habits, deep analytics, offline Smart Local Coach, 30–365 day Matrix Board, AES-256-GCM encrypted backups, new desktop widgets.
- Journal PIN / Windows Hello lock, Discreet Mode, named-pipe widget sync.

## [4.0.0]

- Bento frosted-glass UI with spring animations and optional synthesized check-in sounds.
- Matrix Board and Streak Timeline.
- Mochi Living Room and custom rewards shop.
- Goal of the Day, Quick To-Do, dual (+/−) habits, no-weekend schedules, gentle streak repair.
- Guided journal prompts and habit stacking.
- Four languages: Vietnamese, English, Japanese, Korean.
- SQLite schema v5; snapshot backup covers v4 data and settings.

## [1.1.2]

- Stabilization fixes (later ported to v4).

## [1.1.0]

- Dynamic Island widget at the top edge of the screen.
- Calendar, Journal and Focus pages; customizable Today page.
- Icon library with 120+ icons.
- "Delete all my data" in Settings; HabitGrid Plus via the Microsoft Store.

[6.0.1]: https://github.com/hoangmanhtruong-dev/daily_widget_habit/releases/tag/v6.0.1
