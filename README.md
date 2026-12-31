# SessionGauge · 会话哨兵

[English](README.en.md) · [统计口径](docs/metrics.md) · [参与开发](CONTRIBUTING.md) · [安全与隐私](SECURITY.md)

同时开着几个 Codex 任务时，哪一个还在推进？哪一个在反复重试？哪些长会话值得准备交接？SessionGauge 把这几个问题放在一个 Windows 窗口里。

![SessionGauge 中文版。画面为虚构示例。](docs/demo-zh.png)

## 试用

此版本为 **0.1.0-rc.1**。在 Windows 10/11 x64 上解压便携包，双击 `SessionGauge.exe`。需要系统 SQLite 和 .NET Framework 4.8。无需安装 Python、Node、Git 或插件。这个候选版本尚未签名。

先想看效果，可以从程序所在目录运行以下命令。演示模式只使用虚构数据。

```powershell
.\SessionGauge.exe --demo --zh
```

正常启动按系统语言选择中英文，可在窗口内切换。也可加 `--zh` 或 `--en` 指定启动语言。程序优先使用本地 `CODEX_HOME`，否则使用当前用户目录的 `.codex`。

## 排查一次异常

1. **先看连接异常。** 点击顶部数字筛选最近 3 分钟有 HTTP 失败或流重试的任务。双击某一行，查看主任务与各直接子任务的来源尾号。红色提示“查子任务”时，主任务可能仍在正常推进。
2. **再看进度。** 同一轮连续 4 次 HTTP 失败或 3 次流重试才会触发连续异常提醒。收到进展后解除，过期也会消失。可勾选系统通知，默认关闭。是否需要暂停由你决定。
3. **决定是否交接。** 先核对上下文采样时间。75% 和 85% 是经验参考线。需要换窗时，预览交接提示词，复制到原会话，让原会话整理交接内容。工具不会发送消息。

表头可排序。Ctrl+F 搜索项目、标题或编号，Esc 清空筛选。F1 到 F4 对应上方四个筛选项。默认每 10 秒刷新，F5 可手动刷新。

## 能看到的范围

- 本机索引中的未归档 Codex 主会话、最近一轮的状态与耗时、直接子任务、压缩记录和最近一次上下文估算。未写入本机索引的聊天不会出现。
- 读取 JSONL 和 Zstandard 压缩日志。缺失或不兼容的记录显示未知。上下文百分比与订阅额度分别计算。
- 请求体来自部分日志里的压缩字节数，不能用来计算实际网络上传、资费或流量损失。HTTP 失败与流重试也可能重叠。
- 只读访问 Codex 数据。没有登录、后台服务、自动更新、模型调用、遥测或配置修改。窗口里可能出现私密的会话名与目录名，对外截图请用演示模式。

## 从源码构建

在仓库根目录的 Windows PowerShell 5.1 或更高版本中执行。

```powershell
powershell -NoProfile -File .\scripts\build.ps1 -Test
```

输出位于 `dist\SessionGauge.exe`。测试只用合成数据，包含离屏界面检查。`scripts\package.ps1` 先构建、测试，再按文件白名单生成 ZIP 与 SHA-256。请见 [贡献指南](CONTRIBUTING.md)。

## 声明

本项目独立开发，与 OpenAI 无隶属或背书关系。主程序使用 [MIT 许可](LICENSE)。内嵌 Zstandard 解码器的[来源和校验值](third_party/zstd/README.md)及 [BSD 许可](third_party/zstd/LICENSE)随项目提供。
