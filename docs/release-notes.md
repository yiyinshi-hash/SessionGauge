# SessionGauge 0.1.0-rc.1

## 会话哨兵 · Windows x64 预览版

当多个 Codex 任务同时运行时，用一张表核对上次上下文占用、压缩次数和最近 3 分钟的连接异常。双击任务能看到主任务与各子任务分别发生了什么。

- 下载文件名含 `win-x64` 的 ZIP，完整解压后运行 `SessionGauge.exe`。
- 使用 `--demo --zh` 试用虚构数据。公开反馈请只使用演示截图。
- 本版未签名。需要 Windows 10/11 x64、.NET Framework 4.8 和系统 SQLite。
- 仅适用于本机有记录的会话。日志不完整时部分读数可能缺失。请求体合计不能确定流量损失。
- 面板只读。不会更改 Codex 设置，不会触发重试、暂停任务或自动发送交接信息。

## Windows x64 preview

See context estimates, compaction counts and connection issues across local Codex sessions. Double-click to distinguish a child retry from a problem with the main task.

Extract the `win-x64` ZIP and run `SessionGauge.exe`. For screenshots, run `SessionGauge.exe --demo --en`. The build is unsigned. It requires Windows 10/11 x64, .NET Framework 4.8 and Windows SQLite.

Missing logs can leave gaps. Body sizes cannot establish lost traffic. The application never changes Codex settings, retries requests, stops tasks or sends messages.
