# 参与会话哨兵开发 · Contributing to SessionGauge

## 构建和测试 / Build and test

在 64 位 Windows 上准备 PowerShell 5.1 或更高版本、.NET Framework 4.8。项目已包含专用的 Zstandard 解码器，构建时会检查其 SHA-256。在仓库根目录运行以下命令。

Use Windows x64, PowerShell 5.1 or later, .NET Framework 4.8 and the bundled Zstandard decoder. The build verifies its SHA-256 digest. Run this command from the repository root.

```powershell
powershell -NoProfile -File .\scripts\build.ps1 -Test
```

源码中的测试数据只含合成样本。使用 `-Screenshots` 参数可重新生成中英文演示截图。可选的 `scripts/fixtures.py` 仅用于重新生成合成压缩帧，需 Python 和 zstandard 模块。

Use `-Screenshots` to regenerate the two demo screenshots. The optional fixture generator requires Python with zstandard only if you regenerate the synthetic frames.

## 提交改动 / Submitting changes

- 源码使用 UTF-8。每次提交聚焦一个问题，在拉取请求中说明改动原因和测试结果。

  Save source files as UTF-8. Keep each change focused and explain the reason and test results in your pull request.

- 用虚构数据编写测试。请勿提交真实的 Codex 日志、数据库、会话内容、密钥、路径或其他个人信息。截图仅限 `--demo` 模式下的应用窗口。

  Use synthetic test fixtures. Keep real Codex logs, databases, session content, credentials, paths and other personal data out of submissions. Only share screenshots of the app window running with `--demo`.

- 保持对本机 Codex 数据的只读访问。若发现安全问题，请先阅读[安全报告指引](SECURITY.md)。

  Preserve read-only access to local Codex data. For security concerns, follow the [security reporting guidance](SECURITY.md).
