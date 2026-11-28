# Contributing to MacClipboardMonitor

Thanks for helping. This project is a macOS clipboard history manager (Avalonia + .NET 8).

## Before you start

1. Read [AGENTS.md](AGENTS.md) — architecture, MVVM rules, and file responsibilities.
2. Use macOS 13+ and .NET 8 SDK.
3. Keep UI logic in `MainWindowViewModel`; XAML is presentation only.

## Setup

```bash
dotnet restore MacClipboardMonitor.sln
dotnet build MacClipboardMonitor.sln -c Release
dotnet run --project MacClipboardMonitor
```

Packaged app (no Terminal window):

```bash
./MacClipboardMonitor/run_app.sh
# or
./MacClipboardMonitor/build_installer.sh
```

## Pull requests

- Prefer small, focused PRs.
- Explain *why* in the description.
- Run a Release build before opening the PR.
- Do not commit `bin/`, `obj/`, `InstallerBuild/`, or `.dmg` artifacts.

## Code style

- Comments and UI strings are currently in Spanish (see AGENTS.md).
- Use Fluent `DynamicResource` brushes for light/dark mode.
- Preserve `#RootWindow` bindings inside DataTemplates.
- Retention, pin, pause, and paths live in config / repository — avoid hardcoding TTLs.

## Security

Clipboard data is sensitive. See [SECURITY.md](SECURITY.md) for private disclosure.
