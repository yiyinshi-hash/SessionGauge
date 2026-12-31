using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

sealed class Session
{
    internal readonly Dictionary<string,Connection> Sources=new Dictionary<string,Connection>();
    internal bool ChildAlert {get{return Sources.Any(p=>p.Key!=Chat.Id&&p.Value.Alert);}}
    internal bool MainAlert {get{return Sources.Any(p=>p.Key==Chat.Id&&p.Value.Alert);}}
    internal Chat Chat;
    internal Activity Task;
    internal Connection Link;
    internal bool Unlisted;
    internal bool Running {get {return Task!=null&&Task.State==RunState.Running;}}
    internal bool RecentError {get {return Link!=null&&(Link.Failures>0||Link.Retries>0||Link.Alert);}}
    internal bool Alert {get {return Link!=null&&Link.Alert;}}
    internal DateTime SampleDate {get{return Chat.Known?Chat.Sample.At:DateTime.MinValue;}}
}

sealed class Report
{
    internal readonly List<Session> Rows=new List<Session>();
    internal DateTime At;
    internal bool CountsOK=true, LinksOK=true, ActivityOK=true, ChildrenOK=true, Partial;
    internal int WithoutMain;
    internal int MainCount {get{return Rows.Count(r=>!r.Unlisted);}}
    internal int Alerts {get{return Rows.Count(r=>r.Alert);}}

    // Combine already classified rows. Never add streaks across turns or workers.
    static void Add(Connection a,Connection b){
        a.Failures+=b.Failures; a.Retries+=b.Retries;
        a.Bytes+=b.Bytes; a.Requests+=b.Requests; a.Fallbacks+=b.Fallbacks;
        a.Alert |= b.Alert;
        if(b.LastEvent>a.LastEvent)a.LastEvent=b.LastEvent;
        a.HttpStreak=Math.Max(a.HttpStreak,b.HttpStreak);
        a.RetryStreak=Math.Max(a.RetryStreak,b.RetryStreak);
    }
    internal static Report Merge(Snapshot data,ActivityScan activity,ConnectionScan links,DateTime now){
        var report=new Report{
            At=now,ActivityOK=activity.Available, ChildrenOK=activity.ChildrenKnown,
            CountsOK=data.Notice.Length==0||data.Rows.Count==0, LinksOK=links.Available,Partial=links.Truncated};
        var index=new Dictionary<string,Session>();
        foreach(var c in data.Rows){
            Activity task=null;
            if(activity.Available)activity.ByThread.TryGetValue(c.Id,out task);
            var row=new Session{Chat=c,Task=task,Link=links.Available&&!links.Truncated?new Connection():null};
            report.Rows.Add(row);index[c.Id]=row;
        }
        if(links.Available)foreach(var pair in links.ByThread){
            Session parent;
            if(!index.TryGetValue(pair.Key,out parent)){
                string id;
                if(!activity.ChildrenKnown || !activity.ParentByChild.TryGetValue(pair.Key,out id)
                   || !index.TryGetValue(id,out parent)){
                    report.WithoutMain++;
                    // Keep warnings visible even when the thread has no verified owner.
                    if(!pair.Value.Alert)continue;
                    parent=new Session{Unlisted=true,Chat=new Chat{Id=pair.Key,Updated=pair.Value.LastEvent}};
                    report.Rows.Add(parent);
                }
            }
            if(parent.Link==null)parent.Link=new Connection();
            parent.Sources[pair.Key]=pair.Value;
            Add(parent.Link,pair.Value);
        }
        return report;
    }
}

sealed class LocalMonitor
{
    readonly string home;
    readonly Collector collector;
    internal LocalMonitor(string path){
        if(String.IsNullOrWhiteSpace(path))throw new DirectoryNotFoundException();
        home=Path.GetFullPath(path);
        if(home.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(home)).DriveType==DriveType.Network)
            throw new IOException("Local drives only");
        collector=new Collector(home);
    }
    internal static string Home(){
        string home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(!String.IsNullOrWhiteSpace(home))return home;
        string profile=Environment.GetEnvironmentVariable("USERPROFILE");
        if(String.IsNullOrWhiteSpace(profile))profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(String.IsNullOrWhiteSpace(profile))throw new DirectoryNotFoundException();
        return Path.Combine(profile,".codex");
    }
    internal Report Refresh(){
        Snapshot snapshot=collector.Scan();
        DateTime now=DateTime.Now;
        ActivityScan a;
        ConnectionScan b;
        try{a=Activities.Read(home,now,snapshot.Rows);}catch(Exception){a=new ActivityScan();}
        try{b=Connections.Read(home,now);}catch(Exception){b=new ConnectionScan();}
        return Report.Merge(snapshot,a,b,now);
    }
}

// Deterministic UI fixtures. This branch is chosen before constructing any real collector.
static class Examples
{
    internal static Report Create(bool en){
        string[] names=en
           ? new[]{"Review renderer changes","Sync worker investigation","Test dialogue branches","Mobile build","Polish map labels","Update loading screen","Replay older events","Check article layout","Benchmark query planner"}
           : new[]{"复核渲染管线","排查同步任务","检查剧情分支","移动端构建","地图标注优化","改进加载界面","回放历史事件","文章排版检查","查询性能测试"};
        string[] projects={"Atlas","Paper Crane","Orchard","Moonbase","Atlas","Moonbase","Northwind","Typeset","Northwind"};
        int[] used={166510,223432,199645,102267,67190,32718,188510,0,54102};
        int[] ages={5,17,52,280,620,9300,321120,400000,510000};
        RunState[] states={RunState.Running,RunState.Running,RunState.Completed,RunState.Running,RunState.Completed,
                           RunState.Interrupted,RunState.Completed,RunState.Unknown,RunState.Completed};
        var report=new Report{At=new DateTime(2026,12,30,15,28,40)};
        for(int i=0;i<names.Length;i++){
            DateTime stamp=report.At.AddSeconds(-ages[i]);
            var c=new Chat{Project=projects[i],Name=names[i],Id="EX-000"+(i+1),Model="Demo",
                Updated=stamp,Compactions=new int?[]{1,4,3,0,1,0,2,null,0}[i],Compressed=i==6};
            if(c.Compactions>0)c.CompactAt=stamp.AddMinutes(-42);
            if(used[i]!=0)c.Sample=new Usage{Tokens=used[i],Capacity=258400,At=stamp};
            var a=new Activity{State=states[i],Started=stamp.AddMinutes(-9-i*2),Children=i%3,RunningChildren=i==1?1:0};
            if(states[i]!=RunState.Running&&states[i]!=RunState.Unknown)a.Finished=stamp;
            var link=new Connection();
            if(i<3){link.Bytes=new long[]{1420000,8423500,142000}[i];link.Requests=6-i;link.LastEvent=stamp;}
            if(i==1){link.Retries=5;link.RetryStreak=4;link.Failures=2;link.Alert=true;}
            var row=new Session{Chat=c,Task=a,Link=link};
            if(link.Requests>0)row.Sources[i==1?"CW-0001":c.Id]=link;
            report.Rows.Add(row);
        }
        return report;
    }
}
