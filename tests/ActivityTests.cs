using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class ActivityTests
{
    // Fixture creation is confined to this test assembly and a new temporary directory.
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr callback,IntPtr arg,IntPtr error);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);

    static void Check(bool ok,string name)
    {
        if(!ok) throw new Exception("Activity test failed: "+name);
    }

    internal static void Create(string path,string sql)
    {
        IntPtr db;
        int rc=sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,6,IntPtr.Zero);
        try {
            Check(rc==0,"open fixture");
            Check(sqlite3_exec(db,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,"populate fixture");
        } finally { if(db!=IntPtr.Zero) sqlite3_close(db); }
    }

    public static void Run()
    {
        string home=Path.Combine(Path.GetTempPath(),"SessionGauge-activity-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        try {
            DateTime now=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(1700000000).ToLocalTime();
            var chats=new List<Chat>();
            foreach(string id in new[]{"main","quiet","live","unknown","future","failed","interrupted","conflict","main","x'--","empty"})
                chats.Add(new Chat{Id=id,Updated=now});
            for(int i=0;i<101;i++) chats.Add(new Chat{Id="test_"+i});
            Func<ActivityScan> read=()=>Activities.Read(home,now,chats);
            ActivityScan scan=read();
            Check(!scan.Available && !scan.ChildrenKnown && scan.ByThread["main"].State==RunState.Unknown,"missing databases");
            Check(Directory.GetFiles(home).Length==0,"reader creates no files");
            Create(Path.Combine(home,"state_5.sqlite"),@"
                CREATE TABLE threads(id TEXT PRIMARY KEY, archived INTEGER, thread_source TEXT);
                CREATE TABLE thread_spawn_edges(parent_thread_id TEXT, child_thread_id TEXT PRIMARY KEY, status TEXT);
                INSERT INTO threads VALUES ('agent',0,'subagent'),('old',0,'subagent'),('review',0,'guardian_review'),
                    ('archived',1,'subagent'),('nested',0,'subagent'),('external',0,'subagent');
                INSERT INTO thread_spawn_edges VALUES ('main','agent','open'),('main','old','open'),('main','review','open'),
                    ('main','archived','open'),('agent','nested','open'),('hidden','external','open');");
            scan=read();
            Check(!scan.Available && scan.ChildrenKnown && scan.ByThread["main"].Children==2,"edges independent of history");
            Create(Path.Combine(home,"thread_history_1.sqlite"),@"
                CREATE TABLE thread_turns(thread_id TEXT, turn_id TEXT, rollout_ordinal INTEGER, status TEXT, started_at INTEGER, completed_at INTEGER);
                CREATE UNIQUE INDEX turn_page ON thread_turns(thread_id,rollout_ordinal);
                INSERT INTO thread_turns VALUES
                    ('main','new',20,'completed',1699999800,1699999900),('main','previous',5,'inProgress',1700000000,NULL),
                    ('agent','a',1,'inProgress',1699995000,NULL),('old','b',1,'inProgress',1699900000,NULL),
                    ('quiet','q',4,'inProgress',1699999399,NULL),('live','r',1,'inProgress',1699999400,NULL),
                    ('unknown','u',1,'custom',1700000000,NULL),('future','f',1,'inProgress',1900000000,NULL),
                    ('failed','f',1,'failed',1699999990,1699999991),('interrupted','i',1,'interrupted',1699999980,NULL),
                    ('conflict','c',1,'inProgress',1699999999,1700000000),('test_100','x',1,'completed',1700000000,NULL);
                CREATE TABLE thread_items(thread_id TEXT, turn_id TEXT, rollout_ordinal INTEGER, updated_at_ordinal INTEGER,
                    created_at_ms INTEGER, completed_at_ms INTEGER);
                INSERT INTO thread_items VALUES ('agent','a',3,9,1699995000000,1699999999000),
                    ('agent','a',5,5,1699995005000,NULL),('quiet','other',7,8,1700000000000,NULL);");
            scan=read();
            var rows=scan.ByThread;
            Check(scan.Available && scan.ChildrenKnown,"both sources available");
            Check(rows["main"].State==RunState.Completed && rows["main"].Started==now.AddSeconds(-200)
                && rows["main"].Finished==now.AddSeconds(-100),"latest ordinal wins, Unix seconds");
            Check(rows["main"].Children==2 && rows["main"].RunningChildren==1,"same-turn item freshness and stale child");
            Check(scan.ParentByChild.Count==2 && scan.ParentByChild["agent"]=="main" && !rows.ContainsKey("agent"),"direct visible subagents only");
            Check(rows["quiet"].State==RunState.Quiet && rows["live"].State==RunState.Running,"ten-minute boundary, unrelated activity ignored");
            Check(rows["failed"].State==RunState.Failed && rows["interrupted"].State==RunState.Interrupted,"terminal flags");
            Check(rows["test_100"].State==RunState.Completed,"second batch and missing finish time");
            foreach(string id in new[]{"empty","unknown","future","conflict","x'--"})
                Check(rows[id].State==RunState.Unknown,"untrusted or absent evidence");
            Create(Path.Combine(home,"state_6.sqlite"),"CREATE TABLE threads(id TEXT);");
            Create(Path.Combine(home,"thread_history_2.sqlite"),@"
                CREATE TABLE thread_turns(thread_id TEXT,rollout_ordinal INTEGER,status TEXT);
                INSERT INTO thread_turns VALUES ('main',1,'completed'),('live',1,'inProgress');");
            scan=read();
            Check(scan.Available && !scan.ChildrenKnown && scan.ParentByChild.Count==0,"older schema without edges");
            Check(scan.ByThread["main"].State==RunState.Completed && scan.ByThread["live"].State==RunState.Unknown,
                "missing timestamps cannot prove activity");
            Create(Path.Combine(home,"thread_history_3.sqlite"),@"
                CREATE TABLE thread_turns(thread_id TEXT,status TEXT);
                INSERT INTO thread_turns VALUES ('main','completed');");
            scan=read();
            Check(!scan.Available && scan.ByThread["main"].State==RunState.Unknown,"no guess when turn order is absent");
        } finally {
            foreach(string name in new[]{"state_5.sqlite","state_6.sqlite","thread_history_1.sqlite","thread_history_2.sqlite","thread_history_3.sqlite"})
                File.Delete(Path.Combine(home,name));
            Directory.Delete(home);
        }
    }
}
