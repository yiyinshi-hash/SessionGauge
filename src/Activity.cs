using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

enum RunState { Unknown, Running, Quiet, Completed, Failed, Interrupted }

sealed class Activity
{
    public RunState State;
    public DateTime Started, Finished;
    public int Children, RunningChildren;
}

sealed class ActivityScan
{
    public Dictionary<string,Activity> ByThread = new Dictionary<string,Activity>();
    public Dictionary<string,string> ParentByChild = new Dictionary<string,string>();
    public bool Available, ChildrenKnown;
}

static class Activities
{
    const int BatchSize = 100, MaxParents = 4096, MaxChildren = 8192;
    const long FreshMs = 10 * 60 * 1000;
    static readonly DateTime Epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static readonly Regex SafeId = new Regex(@"\A[a-zA-Z0-9_-]{1,100}\z",RegexOptions.CultureInvariant);

    // Only IDs that passed SafeId may reach either query.
    static IEnumerable<string> Batches(List<string> ids,string separator)
    {
        for(int i=0;i<ids.Count;i+=BatchSize)
            yield return String.Join(separator,ids.Skip(i).Take(BatchSize).Select(id=>"'"+id+"'"));
    }

    static Dictionary<string,string> ReadChildren(Collector files,List<string> parents)
    {
        var edges = new Dictionary<string,string>();
        var visible = new HashSet<string>(parents);
        using(var db=new ReadDb(files.ResolveFile("state"))){
            // An "open" edge can outlive a finished turn. Never use it to infer activity.
            // CROSS JOIN keeps the parent index first instead of scanning all unarchived chats.
            foreach(string ids in Batches(parents,",")){
                string sql="SELECT e.child_thread_id,e.parent_thread_id FROM thread_spawn_edges e "+
                    "CROSS JOIN threads c ON c.id=e.child_thread_id WHERE c.archived=0 AND c.thread_source='subagent' "+
                    "AND e.parent_thread_id IN ("+ids+") LIMIT "+(MaxChildren+1-edges.Count);
                foreach(string[] row in db.Query(sql)){
                    string child=row[0], parent=row[1];
                    if(edges.Count>=MaxChildren || !SafeId.IsMatch(child) || !visible.Contains(parent) ||
                       visible.Contains(child) || edges.ContainsKey(child))
                        throw new IOException("Incomplete or inconsistent spawn records.");
                    edges.Add(child,parent);
                }
            }
        }
        return edges;
    }

    static long Milliseconds(string value,int scale)
    {
        long n;
        return Int64.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n)
            && n>0 && n<=253402300799999L/scale ? n*scale : 0;
    }

    static DateTime Local(long ms)
    {
        return ms>0 ? Epoch.AddMilliseconds(ms).ToLocalTime() : DateTime.MinValue;
    }

    static Activity Decode(string[] row,long nowMs)
    {
        // Turn timestamps are seconds. The timestamp of an item is in milliseconds.
        long start=Milliseconds(row[2],1000), end=Milliseconds(row[3],1000);
        var result=new Activity{Started=Local(start),Finished=Local(end)};
        switch(row[1]){
            case "completed": result.State=RunState.Completed; break;
            case "failed": result.State=RunState.Failed; break;
            case "interrupted": result.State=RunState.Interrupted; break;
            case "inProgress":
                long latest=Math.Max(start,Milliseconds(row[4],1));
                // Allow a write between capturing now and reading the SQLite snapshot.
                if(row[3].Length==0 && latest>0 && latest<=nowMs+5000)
                    result.State=nowMs-latest<=FreshMs ? RunState.Running : RunState.Quiet;
                break;
        }
        return result;
    }

    static Dictionary<string,Activity> ReadTurns(Collector files,List<string> ids,DateTime now)
    {
        var turns = new Dictionary<string,Activity>();
        long nowMs=(now.ToUniversalTime()-Epoch).Ticks/TimeSpan.TicksPerMillisecond;
        using(var db=new ReadDb(files.ResolveFile("thread_history"))){
            var t=new HashSet<string>(db.Query("PRAGMA table_info(thread_turns)").Select(r=>r[1]));
            var i=new HashSet<string>(db.Query("PRAGMA table_info(thread_items)").Select(r=>r[1]));
            string start=t.Contains("started_at") ? "t.started_at" : "NULL";
            string end=t.Contains("completed_at") ? "t.completed_at" : "NULL";
            string item="NULL";
            if(t.Contains("turn_id") && i.IsSupersetOf(new[]{"thread_id","turn_id","created_at_ms","rollout_ordinal"})){
                string stamp=i.Contains("completed_at_ms") ? "COALESCE(NULLIF(i.completed_at_ms,0),i.created_at_ms)" : "i.created_at_ms";
                string order=i.Contains("updated_at_ordinal") ? "i.updated_at_ordinal" : "i.rollout_ordinal";
                item="CASE WHEN t.status='inProgress' THEN (SELECT "+stamp+" FROM thread_items i "+
                    "WHERE i.thread_id=t.thread_id AND i.turn_id=t.turn_id ORDER BY "+order+" DESC LIMIT 1) END";
            }
            // One indexed seek per requested ID, then at most one same-turn item.
            // A newer turn supersedes even an older turn left marked inProgress.
            foreach(string batch in Batches(ids,"),(")){
                string sql="WITH wanted(id) AS (VALUES ("+batch+")) "+
                    "SELECT t.thread_id,t.status,"+start+","+end+","+item+" FROM wanted "+
                    "JOIN thread_turns t ON t.rowid=(SELECT x.rowid FROM thread_turns x "+
                    "WHERE x.thread_id=wanted.id ORDER BY x.rollout_ordinal DESC LIMIT 1)";
                foreach(string[] row in db.Query(sql)) turns[row[0]]=Decode(row,nowMs);
            }
        }
        return turns;
    }

    public static ActivityScan Read(string home,DateTime now,List<Chat> chats)
    {
        var scan=new ActivityScan();
        var parents=new List<string>();
        bool truncated=false;
        foreach(Chat chat in chats){
            if(chat==null || chat.Id==null || scan.ByThread.ContainsKey(chat.Id)) continue;
            scan.ByThread.Add(chat.Id,new Activity());
            if(!SafeId.IsMatch(chat.Id)) continue;
            if(parents.Count<MaxParents) parents.Add(chat.Id);
            else truncated=true;
        }
        if(parents.Count==0 || !Directory.Exists(home)) return scan;
        var files=new Collector(home);
        try {
            scan.ParentByChild=ReadChildren(files,parents);
            scan.ChildrenKnown=!truncated;
        } catch(IOException){} catch(UnauthorizedAccessException){}

        try {
            var turns=ReadTurns(files,parents.Concat(scan.ParentByChild.Keys).ToList(),now);
            scan.Available=true;
            Activity turn;
            foreach(string id in parents)
                if(turns.TryGetValue(id,out turn)) scan.ByThread[id]=turn;
            foreach(var edge in scan.ParentByChild)
                if(turns.TryGetValue(edge.Key,out turn) && turn.State==RunState.Running)
                    scan.ByThread[edge.Value].RunningChildren++;
        } catch(IOException){} catch(UnauthorizedAccessException){}

        foreach(string parent in scan.ParentByChild.Values) scan.ByThread[parent].Children++;
        return scan;
    }
}
