# SessionGauge

[简体中文](README.md) · [How measurements work](docs/metrics.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

A small Windows monitor for people who run several Codex sessions. See which tasks are moving, which child is retrying, and which long conversations may be ready for a handoff.

![English dashboard showing synthetic sessions](docs/demo-en.png)

## Try the release candidate

Extract the Windows x64 archive and open `SessionGauge.exe`. Version **0.1.0-rc.1** is unsigned. It targets Windows 10/11 x64 with Windows SQLite and .NET Framework 4.8. No additional runtime, sign-in, plugin or administrator access is required.

For a preview with made-up sessions, run this from the extracted directory.

```powershell
.\SessionGauge.exe --demo --en
```

Use `--zh` or `--en` to set the initial language, or switch in the window. Local sessions come from `CODEX_HOME` or the current user's `.codex` directory.

## Investigate a retry

1. Click **Issues** to filter sessions with HTTP failures or stream retries over three minutes. Double-click a row to compare the parent with individual direct children. A child can retry while the main task still makes progress.
2. Check recent progress. Alerts require four consecutive HTTP failures or three stream retries in one turn. Progress and expiry can clear a warning. Windows notifications are optional and off by default. You decide whether to pause anything.
3. Check sample time before acting on context estimates. The 75% and 85% lines are suggestions. **Handoff** previews a generic prompt you can copy to the original chat. The app never sends it.

Click headings to sort, Ctrl+F to search and Esc to reset. F1–F4 select the four counters. Auto-refresh runs every ten seconds. Press F5 to refresh on demand.

## Coverage and privacy

- Local unarchived Codex main sessions, latest turn states, directly linked children, compaction counts and estimated context usage. Chats outside the local index are unavailable.
- Plain and Zstandard logs are supported. Missing measurements stay unknown. Context capacity is separate from subscription limits.
- Recorded compressed request body sizes cover only part of traffic. They cannot establish actual uploads, costs or waste. Failure and retry counts may overlap.
- The monitor opens Codex data read-only. No network service, automatic updates, model calls, telemetry or configuration edits. Session titles and project names can be private. Use demo mode for screenshots.

## Build and test

From a Windows PowerShell 5.1 or later prompt in the repository root, run

```powershell
powershell -NoProfile -File .\scripts\build.ps1 -Test
```

The executable is in `dist\SessionGauge.exe`. Tests use synthetic inputs and include an offscreen UI check. The packaging script builds, tests and creates a ZIP plus checksum from an explicit file list.

Independent community project, not affiliated with OpenAI. See the [MIT license](LICENSE), [Zstandard provenance](third_party/zstd/README.md) and [BSD license](third_party/zstd/LICENSE).
