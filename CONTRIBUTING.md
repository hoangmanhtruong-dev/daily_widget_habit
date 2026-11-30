# Contributing to HabitGrid

Thanks for taking the time to contribute.

## Reporting bugs and ideas

Open a [GitHub issue](https://github.com/hoangmanhtruong-dev/daily_widget_habit/issues) with:

- your Windows version and build (`winver`),
- the HabitGrid version,
- steps to reproduce, what you expected and what happened,
- relevant log lines from the HabitGrid folder under `%LOCALAPPDATA%` (remove anything personal first).

## Pull requests

1. Fork the repo and create a branch from `main` (`fix/...`, `feat/...`, `docs/...`).
2. Keep each pull request focused on one change.
3. Make sure it builds and the tests pass:

   ```powershell
   dotnet build HabitGrid.sln -c Release
   dotnet test HabitGrid.sln -c Release --no-build
   ```

4. Add or update tests for behavior changes.
5. If you change user-facing text, update all four languages (vi, en, ja, ko).
6. Describe what changed and why in the pull request; add screenshots for UI changes.

## Code style

- C# 12, nullable reference types enabled (see [Directory.Build.props](Directory.Build.props)).
- Follow the existing project boundaries: domain logic in `HabitGrid.Core`, storage in `HabitGrid.Data`, view models in `HabitGrid.Presentation`.

## License

By contributing, you agree that your contributions are licensed under the [Apache License 2.0](LICENSE).
