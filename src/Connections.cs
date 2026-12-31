using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

sealed class Connection
{
    public int Failures, Retries, Fallbacks, Requests, HttpStreak, RetryStreak;
    public long Bytes;
    public bool Alert;
    public DateTime LastEvent;
}

sealed class ConnectionScan
{
    public Dictionary<string,Connection> ByThread = new Dictionary<string,Connection>(StringComparer.OrdinalIgnoreCase);
    public bool Available, Truncated;
}

static class Connections
{
    const int Window = 180, Expiry = 70;
    internal const int Limit = 4096;
    const string Retry = "codex_core::responses_retry", Request = "codex_http_client::request",
        Client = "codex_http_client::client", Fallback = "codex_core::client",
        Usage = "codex_core::session::turn", Output = "codex_core::stream_events_utils";

    public static ConnectionScan Read(string home, DateTime now)
    {
        try {
            long end = new DateTimeOffset(now).ToUnixTimeSeconds();
            // Traverse idx_logs_ts newest first. Bound both the row count and the
            // amount of each message copied out of SQLite. Drop response headers.
            string query = String.Format(CultureInfo.InvariantCulture, @"
                SELECT ts, substr(thread_id, 1, 101), target, substr(feedback_log_body, 1,
                    CASE WHEN instr(feedback_log_body, ' headers=') > 0
                         THEN min(4097, instr(feedback_log_body, ' headers=') - 1)
                         ELSE 4097 END)
                FROM logs
                WHERE ts > {0} AND ts <= {1} AND thread_id IS NOT NULL
                  AND target IN ('{2}', '{3}', '{4}', '{5}', '{6}', '{7}')
                ORDER BY ts DESC, ts_nanos DESC, id DESC LIMIT {8}",
                end - Window, end, Retry, Request, Client, Fallback, Usage, Output, Limit + 1);
            using (var db = new ReadDb(new Collector(home).ResolveFile("logs")))
                return Summarize(db.Query(query), end);
        } catch (Exception) {
            // A missing, locked or incompatible log database should not stop the
            // context meter, expose log contents or imply a healthy connection.
            return new ConnectionScan();
        }
    }

    enum Signal { Ignore, Failure, Accepted, Retry, Request, Fallback, Progress }

    static readonly Regex ThreadId = new Regex(@"\A[a-zA-Z0-9_-]{1,100}\z");
    const string Uuid = @"""?([A-Fa-f0-9]{8}(?:-[A-Fa-f0-9]{4}){3}-[A-Fa-f0-9]{12})""?(?=$|[\s}])";
    static readonly Regex TurnId = new Regex(@"(?:^|[\s{])turn_id=" + Uuid, RegexOptions.RightToLeft);
    static readonly Regex TurnScope = new Regex(@"(?:^|[\s{])turn\.id=" + Uuid, RegexOptions.RightToLeft);
    static readonly Regex ApiPath = new Regex(@"(?:^|[\s{])api\.path=""([^""\s]+)""(?=$|[\s}])", RegexOptions.RightToLeft);
    // Keep the numeric fields tied to their event schema. Even a token with
    // correct spelling in the middle of an arbitrary quoted value is not a field.
    static readonly Regex Status = new Regex(
        @"^Request completed method=POST (?:api\.path=""/responses"" )?(?:url=\S+ )?status=([0-9]{3})(?=\s|$)");
    static readonly Regex Size = new Regex(
        @"^(?:Compressed request body(?: with [a-zA-Z0-9_-]+)? )?(?:pre_compression_bytes=[0-9]+ )?post_compression_bytes=([0-9]+)(?=\s|$)");
    static readonly Regex Done = new Regex(@"(?:^|[\s{])[a-zA-Z0-9_.]+=""output_item_done""(?=$|[\s}])");
    static readonly Regex Data = new Regex(@"[\r\n]|(?:^|[\s{])(?:headers?|payload|body|input|prompt|content|text|data|error|message|response_body|request_body)=",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex FlatFields = new Regex(@"^(?:(?:turn_id|turn\.id|api\.path)=[^\s]+\s+)*");

    static bool Starts(string message, string marker)
    {
        return message.StartsWith(marker, StringComparison.Ordinal) &&
            (message.Length == marker.Length || Char.IsWhiteSpace(message[marker.Length]));
    }

    static Signal Classify(string target, string metadata, out long bytes)
    {
        bytes = 0;
        // Tracing writes the span stack, then ": " and the event name. Only
        // recognize events there, never inside a logged argument or URL.
        int split = metadata.IndexOf(": ", StringComparison.Ordinal);
        string message = metadata.Substring(split < 0 ? FlatFields.Match(metadata).Length : split + 2);
        switch (target) {
            case Retry:
                return Starts(message, "retrying response stream") ? Signal.Retry : Signal.Ignore;
            case Fallback:
                return Starts(message, "falling back to HTTP") ? Signal.Fallback : Signal.Ignore;
            case Usage:
                return Starts(message, "post sampling token usage") ? Signal.Progress : Signal.Ignore;
            case Output:
                if (message.StartsWith("Output item item_type=", StringComparison.Ordinal) ||
                    Starts(message, "output_item_done") || (split >= 0 && Done.IsMatch(metadata.Substring(0, split))))
                    return Signal.Progress;
                break;
            case Client:
                if (ApiPath.Match(metadata).Groups[1].Value != "/responses") break;
                if (Starts(message, "Request failed method=POST")) return Signal.Failure;
                int status;
                if (!Int32.TryParse(Status.Match(message).Groups[1].Value, out status)) break;
                if (status == 408 || status == 429 || (status >= 500 && status < 600)) return Signal.Failure;
                if (status >= 200 && status < 300) return Signal.Accepted;
                break;
            case Request:
                if (ApiPath.Match(metadata).Groups[1].Value != "/responses") break;
                if (Int64.TryParse(Size.Match(message).Groups[1].Value, out bytes)) return Signal.Request;
                break;
        }
        return Signal.Ignore;
    }

    sealed class Turn
    {
        public Connection Total;
        public long LastHttp, LastRetry;
        public int Http, Retries;
    }

    // Input order is (ts, ts_nanos, id) descending. Replay only the newest
    // bounded suffix in chronological order so recovery always wins a later tie.
    internal static ConnectionScan Summarize(List<string[]> rows, long now)
    {
        var result = new ConnectionScan { Available = true, Truncated = rows.Count > Limit };
        var turns = new Dictionary<string,Turn>(StringComparer.OrdinalIgnoreCase);
        for (int i = Math.Min(Limit, rows.Count) - 1; i >= 0; --i) {
            string[] row = rows[i];
            long ts;
            if (!Int64.TryParse(row[0], out ts) || ts <= now - Window || ts > now || !ThreadId.IsMatch(row[1])) continue;
            string metadata = row[3];
            Match cut = Data.Match(metadata);
            if (cut.Success) metadata = metadata.Substring(0, cut.Index);
            if (metadata.Length > 4096) { result.Truncated = true; continue; }
            long bytes;
            Signal signal = Classify(row[2], metadata, out bytes);
            if (signal == Signal.Ignore) continue;

            Connection total;
            if (!result.ByThread.TryGetValue(row[1], out total)) {
                if (signal == Signal.Accepted || signal == Signal.Progress) continue;
                result.ByThread.Add(row[1], total = new Connection());
            }
            total.LastEvent = DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime;
            if (signal == Signal.Request) {
                if (bytes > Int64.MaxValue - total.Bytes) { result.Truncated = true; continue; }
                total.Requests++;
                total.Bytes += bytes;
                continue;
            }
            if (signal == Signal.Fallback) { total.Fallbacks++; continue; }
            if (signal == Signal.Failure) total.Failures++;
            if (signal == Signal.Retry) total.Retries++;

            // A nested tool can carry a parent turn before its own sampling span.
            // Events without a valid turn contribute totals but can never alert.
            Match id = TurnId.Match(metadata);
            if (!id.Success) id = TurnScope.Match(metadata);
            if (!id.Success) continue;
            string key = row[1] + "/" + id.Groups[1].Value;
            Turn turn;
            if (!turns.TryGetValue(key, out turn)) turns.Add(key, turn = new Turn { Total = total });
            switch (signal) {
                case Signal.Failure:
                    turn.Http = ts - turn.LastHttp > Expiry ? 1 : turn.Http + 1;
                    turn.LastHttp = ts;
                    break;
                case Signal.Retry:
                    turn.Retries = ts - turn.LastRetry > Expiry ? 1 : turn.Retries + 1;
                    turn.LastRetry = ts;
                    break;
                case Signal.Accepted:
                    turn.Http = 0; // A 2xx alone does not establish that the stream recovered.
                    break;
                case Signal.Progress:
                    turn.Http = turn.Retries = 0;
                    break;
            }
        }
        foreach (Turn turn in turns.Values) {
            Connection total = turn.Total;
            if (now - turn.LastHttp <= Expiry) total.HttpStreak = Math.Max(total.HttpStreak, turn.Http);
            if (now - turn.LastRetry <= Expiry) total.RetryStreak = Math.Max(total.RetryStreak, turn.Retries);
            total.Alert = total.HttpStreak >= 4 || total.RetryStreak >= 3;
        }
        return result;
    }
}
