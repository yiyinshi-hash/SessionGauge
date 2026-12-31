# 统计口径 / Measurement notes

这些字段来自本机文件，客户端可能更改格式。面板不会请求服务端核准。时间按本机时区显示。

| 指标 | 来源 | 解释 |
| --- | --- | --- |
| 主会话 | state 索引 | 仅列出未归档且来源为 user 的任务。会话标题可能由用户输入生成。 |
| 任务状态 | thread_history | 最近一轮及同一轮最新事件。进行中但 10 分钟没有新证据显示“近期无记录”，不能证明任务已停。 |
| 上下文 | 最近的 token_count | last_token_usage.total_tokens ÷ model_context_window。缓存不重复计入。表格按一位小数截断显示，剩余值最低为 0。 |
| 压缩 | contextCompaction 事件 | 累计数可能包含手动压缩。刚压缩完时隐藏压缩前的旧占用。日志文件的 ZST 存储压缩与模型上下文压缩无关。 |
| 连接 | logs 索引 | 最近 180 秒内可识别的 HTTP 发送失败、部分失败状态码、流重试、回退和模型进展。只统计有会话编号的记录。 |
| 请求体 | post_compression_bytes | 只累计能识别的 /responses 压缩请求体。上方合计覆盖表中会话及已关联子任务，不随搜索改变。 |

单轮同时触发两类计数时不相加。HTTP 成功清除 HTTP 连败，模型输出或采样进度清除该轮两个连续计数。两次同类异常间隔超过 70 秒则重新起算。当前轮次缺失时只做统计。无法归属的连续异常单列。提醒需要连续 HTTP 失败达到 4 次，或流重试达到 3 次。解除预警可能仅仅是因为样本过期。

日志读取范围有限。面板反向检查普通文件的最后 4 MiB，跳过过大的事件行。Zstandard 解码逐块进行，最多接受 512 MiB 压缩文件、1 GiB 解压内容和 64 MiB 解码窗口，只保留尾部 4 MiB 作统计。上限之外会显示缺失。首次读取大量归档可能较慢，文件未改变时复用内存中的测量值。历史索引按本机修订号缓存。

连接查询最多取 4,096 条候选事件，每条最多 4,096 个元数据字符，已知截断时显示提示。任务状态查询最多处理 4,096 个主会话，直接子任务映射上限为 8,192。读取不到时保留未知。通知默认关闭，同一次运行中有新预警时最多每分钟弹出一次。预警只提示检查，永远不会主动干预运行。

## English

Values come from local files, whose format can change. Timestamps are local. Each column has a different scope.

- **Main sessions** are unarchived user threads. Titles may contain user-supplied text. Status is based on the latest turn. An in-progress turn is marked quiet after 10 minutes without recent evidence. This does not establish a stall.
- **Context** uses the latest recorded `last_token_usage.total_tokens / model_context_window`. The numerator already includes reused tokens. Percentages truncate to one decimal place. A later indexed compaction invalidates an older measurement. File compression and context compaction are unrelated.
- **Compactions** count local history events, potentially including manual compaction. A dash means the history is unavailable.
- **Connections** cover the last 180 seconds. Four consecutive HTTP failures or three stream retries in a single turn trigger a warning. A successful HTTP response clears that HTTP streak. Model output or sampling progress clears both streaks. Each expires after 70 seconds. Events without turn IDs cannot trigger alerts. Counts across children are aggregated only after classifying each turn. Alert expiry does not imply success.
- **Body bytes** sum observed compressed sizes for some Responses requests. The toolbar total spans the unfiltered table. It cannot measure transport retries, total network traffic, or waste.
- **Bounds** include 4 MiB of session tail, 512 MiB compressed input, 1 GiB decoded, 64 MiB decoder window, 4,096 recent log candidates and 4,096 metadata characters per candidate. Turn status is capped at 4,096 main sessions and 8,192 direct child mappings. The native decoder is checked and loaded from a temporary file. No decompressed copy is written.
- **Notifications** are opt-in per launch, rate-limited to once a minute and contain no project names. They never stop a task.
