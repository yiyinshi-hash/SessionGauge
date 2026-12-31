using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

static class ConnectionTests
{
    const long Now = 1800000000;
    const string A = "00000000-0000-0000-0000-000000000001";
    const string B = "00000000-0000-0000-0000-000000000002";
    const string Http = "codex_http_client::client", Stream = "codex_core::responses_retry";
    const string PathSpan = "api.path=\"/responses\"";
    const string Completed = "Request completed method=POST status=";
    const string Retry = "retrying response stream";
    const string Output = "codex_core::stream_events_utils";
    const string Request = "codex_http_client::request";
    const string Usage = "codex_core::session::turn";

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("Connection monitor test failed - " + name);
    }

    static string[] Event(int age, string target, string message, string turn = A, string thread = "main")
    {
        return new[] { (Now - age).ToString(CultureInfo.InvariantCulture), thread, target,
            "sampling{turn_id=" + turn + "}:transport{" + PathSpan + "}: " + message };
    }

    static ConnectionScan Scan(params string[][] events)
    {
        // Test cases list events oldest first, SQLite returns newest first.
        var rows = new List<string[]>(events);
        rows.Reverse();
        return Connections.Summarize(rows, Now);
    }

    public static void Run()
    {
        var first = Event(8, Http, Completed + "408");
        var second = Event(6, Http, Completed + "429");
        var third = Event(4, Http, Completed + "503");
        var fourth = Event(2, Http, "Request failed method=POST error=unavailable");
        var accepted = Event(1, Http, Completed + "200 headers={ status=500 }");
        var output = Event(0, Output, "Output item item_type=\"message\"");
        var one = Event(5, Stream, Retry);
        var two = Event(3, Stream, Retry);
        var three = Event(2, Stream, Retry);

        var c = Scan(first, second, third).ByThread["main"];
        Check(c.HttpStreak == 3 && !c.Alert, "HTTP below threshold");
        c = Scan(first, second, third, fourth).ByThread["main"];
        Check(c.HttpStreak == 4 && c.Alert && c.Failures == 4, "HTTP threshold");
        c = Scan(first, second, third, fourth, accepted).ByThread["main"];
        Check(c.HttpStreak == 0 && !c.Alert && c.Failures == 4, "HTTP recovery keeps totals");
        c = Scan(first, second, one, third, two, fourth, three, accepted).ByThread["main"];
        Check(c.Alert && c.HttpStreak == 0 && c.RetryStreak == 3, "headers alone do not repair stream");
        c = Scan(first, one, two, three, output).ByThread["main"];
        Check(!c.Alert && c.HttpStreak == 0 && c.RetryStreak == 0 && c.Retries == 3,
              "output clears both streaks");
        c = Scan(one, two, three, Event(2, Usage, "post sampling token usage")).ByThread["main"];
        Check(!c.Alert && c.RetryStreak == 0, "progress later in same second");
        var done = Event(0, Output, "");
        done[3] = "span{turn.id=\"" + A + "\" event=\"output_item_done\"}:task: finished";
        Check(!Scan(one, two, three, done).ByThread["main"].Alert, "output span and alternate ID");

        var flat = Event(0, Stream, "");
        flat[3] = "turn.id=\"" + A + "\" " + Retry;
        Check(Scan(one, two, flat).ByThread["main"].Alert, "alternate ID in unscoped event");
        var nested = Event(2, Stream, Retry + " turn_id=" + B);
        var scan = Scan(one, two, nested, Event(0, Stream, Retry, A, "worker"));
        c = scan.ByThread["main"];
        Check(scan.ByThread.Count == 2 && !c.Alert && c.Retries == 3 && c.RetryStreak == 2 &&
              scan.ByThread["worker"].RetryStreak == 1, "last turn ID and worker isolation");
        Check(Scan(one, two, three, Event(0, Usage, "post sampling token usage", B)).ByThread["main"].Alert,
              "other turn cannot clear alert");
        c = Scan(first, second, third, Event(0, Http, Completed + "500", B)).ByThread["main"];
        Check(!c.Alert && c.HttpStreak == 3 && c.Failures == 4, "no cross-turn HTTP alert");
        var unknown = Event(1, Stream, Retry, "");
        c = Scan(unknown, unknown, unknown).ByThread["main"];
        Check(!c.Alert && c.RetryStreak == 0 && c.Retries == 3, "missing ID contributes totals only");

        var aged = Event(71, Stream, Retry);
        c = Scan(aged, aged, aged, first).ByThread["main"];
        Check(!c.Alert && c.Retries == 3 && c.RetryStreak == 0 && c.HttpStreak == 1, "independent expiry");
        var edge = Event(70, Stream, Retry);
        Check(Scan(edge, edge, edge).ByThread["main"].Alert, "expiry boundary");
        c = Scan(aged, aged, Event(0, Stream, Retry)).ByThread["main"];
        Check(c.RetryStreak == 1 && !c.Alert, "restart after a long gap");
        c = Scan(Event(180, Stream, Retry), Event(179, Stream, Retry), Event(-1, Stream, Retry)).ByThread["main"];
        Check(c.Retries == 1 && c.LastEvent == DateTimeOffset.FromUnixTimeSeconds(Now - 179).LocalDateTime,
              "rolling window and local time");

        var size = Event(2, Request, "Compressed request body with zstd pre_compression_bytes=800 post_compression_bytes=125");
        var fallback = Event(0, "codex_core::client", "falling back to HTTP reason=\"stream\"");
        c = Scan(size, size, fallback).ByThread["main"];
        Check(c.Requests == 2 && c.Bytes == 250 && c.Fallbacks == 1 && !c.Alert, "compressed body totals");
        var other = Event(2, Http, Completed + "503");
        other[3] = other[3].Replace("/responses", "/models");
        scan = Scan(other, accepted, Event(0, Http, Completed + "404"), Event(0, Http, Completed + "5000"),
            Event(0, Http, "Request failed method=GET"), Event(0, Http, "Request completed method=POST headers={ status=503 }"),
            Event(0, Http, "payload=\"quoted: Request failed method=POST \""), Event(0, Stream, "text=" + Retry),
            Event(0, Http, "Request completed method=POST note=\"quoted status=503 example\""),
            Event(0, Request, "Compressed request body payload= post_compression_bytes=9999"),
            Event(0, Request, "Compressed request body note=\"quoted post_compression_bytes=9999 example\""),
            Event(0, Request, "Compressed request body post_compression_bytes=9999999999999999999999"),
            Event(0, "unrelated", Retry));
        Check(scan.Available && !scan.Truncated && scan.ByThread.Count == 0, "ignore unrelated or untrusted fields");
        c = Scan(one, two, three, Event(0, Output, "payload=\"output_item_done\"")).ByThread["main"];
        Check(c.Alert, "payload cannot fabricate progress");
        var rows = new List<string[]>();
        for (int i = 0; i < Connections.Limit; ++i) rows.Add(fallback);
        rows.Add(first);
        scan = Connections.Summarize(rows, Now);
        Check(scan.Available && scan.Truncated && scan.ByThread["main"].Failures == 0 &&
              scan.ByThread["main"].Fallbacks == Connections.Limit, "bound newest rows");
        scan = Connections.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), DateTime.Now);
        Check(!scan.Available && scan.ByThread.Count == 0, "missing log database");
    }
}
