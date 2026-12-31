# 安全与隐私 · Security and privacy

## 报告漏洞 / Reporting a vulnerability

请勿在公开的议题或拉取请求中披露漏洞细节。如果仓库已启用私密报告，请在 **Security** 页选择 **Report a vulnerability**，说明受影响的版本、可能的影响，以及如何用虚构数据复现。如果没有该入口，可以公开请求维护者启用私密报告，暂时保留漏洞细节。

Keep vulnerability details out of public issues and pull requests. If this repository enables private reporting, choose **Report a vulnerability** on the **Security** tab. Include the affected version, potential impact and steps to reproduce with synthetic data. If the option is unavailable, you can ask maintainers to enable it without disclosing details.

即使是私密报告，也请勿附上真实的会话日志、数据库、提示词、密钥、路径或其他个人信息。截图仅限 `--demo` 模式下的应用窗口。

Even in private reports, omit real session logs, databases, prompts, credentials, paths and other personal data. Share screenshots only of the app window running with `--demo`.

## 本地数据 / Local data

会话哨兵（SessionGauge）是一款独立的 Windows 工具，以只读方式查看本机 Codex 会话。解压时，程序只将内嵌的原生解码器写入临时 DLL，加载前会核对预设的 SHA-256 值。日志在内存中解压，不保存解压后的日志文件。

SessionGauge is an independent Windows monitor with read-only access to local Codex sessions. During decompression, the only file it writes is a temporary copy of the embedded native decoder DLL. It checks the DLL against a pinned SHA-256 hash before loading it. Decoded logs stay in memory.
