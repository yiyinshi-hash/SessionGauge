using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// Use the Windows-supplied SQLite. Never create databases, journal settings or helper tables.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
sealed class ReadDb : IDisposable
{
    const string lib = "winsqlite3.dll";
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int size,out IntPtr stmt,IntPtr tail);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    IntPtr db;
    public ReadDb(string path)
    {
        if(!File.Exists(path)) throw new IOException("未找到 " + Path.GetFileName(path));
        int status = sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero); // SQLITE_OPEN_READONLY
        if(status!=0){ Dispose(); throw new IOException("无法只读打开 "+Path.GetFileName(path)); }
        sqlite3_busy_timeout(db,400);
    }
    public List<string[]> Query(string sql)
    {
        IntPtr stmt=IntPtr.Zero;
        var rows=new List<string[]>();
        try {
            int rc=sqlite3_prepare_v2(db,Encoding.UTF8.GetBytes(sql+"\0"),-1,out stmt,IntPtr.Zero);
            if(rc!=0) throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
            while((rc=sqlite3_step(stmt))==100){
                var row=new string[sqlite3_column_count(stmt)];
                for(int i=0;i<row.Length;i++) row[i]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i)) ?? "";
                rows.Add(row);
            }
            if(rc!=101) throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
        } finally { if(stmt!=IntPtr.Zero) sqlite3_finalize(stmt); }
        return rows;
    }
    public void Dispose(){ if(db!=IntPtr.Zero) sqlite3_close(db); db=IntPtr.Zero; }
}

sealed class Usage
{
    public long Tokens, Capacity, Ordinal=-1;
    public DateTime At;
}
sealed class Chat
{
    public string Id="", Project="", Name="", Model="", Reason="";
    public bool Compressed;
    public DateTime Updated, CompactAt;
    public Usage Sample;
    public int? Compactions;
    public bool Known {get{return Sample!=null;}}
    public double Pct {get{return Known ? (100.0 * Sample.Tokens / Sample.Capacity) : -1;}}
    public int Level {get{return !Known ? 0 : Pct>=85 ? 3 : Pct>=75 ? 2 : 1;}}
    public string ShortId {get{return Id.Substring(Math.Max(0,Id.Length-7));}}
}
sealed class Snapshot
{
    public List<Chat> Rows = new List<Chat>();
    public string Notice="";
    public DateTime At = DateTime.Now;
}
sealed class Collector
{
    readonly string home;
    public Collector(string h){home=Path.GetFullPath(h);}
    static readonly DateTime Epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static long Num(string s){long n;return Int64.TryParse(s,out n)?n:-1;}
    static DateTime Unix(string ms){
        long n=Num(ms); return n>0 && n<253402300799000L ? Epoch.AddMilliseconds(n).ToLocalTime() : DateTime.MinValue;
    }
    static string Clean(string s){
        s=Regex.Replace(s,@"\s+"," ").Trim();
        return s.Length>140 ? s.Substring(0,140)+"…" : s;
    }
    static string Normal(string p){return p.StartsWith(@"\\?\",StringComparison.Ordinal) ? p.Substring(4) : p;}
    static string FolderName(string p){
        string s=Normal(p).TrimEnd('\\','/');
        return s.Length==0 ? "未分组" : s.Substring(Math.Max(s.LastIndexOf('\\'),s.LastIndexOf('/'))+1);
    }
    internal string ResolveFile(string family){
        var opt=Directory.GetFiles(home,family+"_*.sqlite")
            .Where(s=>Num(Path.GetFileNameWithoutExtension(s).Substring(family.Length+1))>=0)
            .OrderByDescending(s=>Num(Path.GetFileNameWithoutExtension(s).Substring(family.Length+1))).FirstOrDefault();
        if(opt==null) throw new IOException("未找到本机 "+family+" 索引");
        return opt;
    }
    static HashSet<string> Fields(ReadDb db,string table){
        return new HashSet<string>(db.Query("PRAGMA table_info("+table+")").Select(x=>x[1]));
    }
    class Saved
    {
        public string Key,Error;
        public Usage Data;
        public bool Compressed;
    }
    readonly Dictionary<string,Saved> cache = new Dictionary<string,Saved>();
    // Keep just the aggregate per revision. Inactive projects need no re-scan of thread_items.
    readonly Dictionary<string,string[]> counts = new Dictionary<string,string[]>();
    static void SetCount(Chat c,string[] r){
        c.Compactions=(int)Num(r[1]);c.CompactAt=Unix(r[2]);
        if(c.Known && c.Compactions>0 && (c.Sample.Ordinal>=0 && Num(r[3])>=0
           ? c.Sample.Ordinal<=Num(r[3]) : c.Sample.At<=c.CompactAt)){
            c.Sample=null;c.Reason="刚发生压缩，等待新用量";
        }
    }
    // Extract the latest meter from the tail. No replay or JSON parsing of messages/images.
    static readonly Regex TokenEvent = new Regex(@"^\s*\{.{0,220}?""type""\s*:\s*""event_msg""\s*,\s*""payload""\s*:\s*\{\s*""type""\s*:\s*""token_count""",RegexOptions.CultureInvariant);
    static readonly Regex CompactEvent = new Regex(@"^\s*\{.{0,220}?""type""\s*:\s*""compacted""\s*,",RegexOptions.CultureInvariant);
    static readonly Regex Stamp = new Regex(@"""timestamp""\s*:\s*""([^""]+)""");
    static readonly Regex Last = new Regex(@"""last_token_usage""\s*:\s*\{([^{}]*)\}");
    static long ReadNumber(string s,string key){
        return Num(Regex.Match(s,@""""+key+@"""\s*:\s*(\d+)\s*(?=[,}]|$)").Groups[1].Value);
    }
    public static Usage Decode(string line){
        if(!TokenEvent.IsMatch(line)) return null;
        var last=Last.Match(line);
        DateTimeOffset when;
        if(!last.Success || !DateTimeOffset.TryParse(Stamp.Match(line).Groups[1].Value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out when))return null;
        long used=ReadNumber(last.Groups[1].Value,"total_tokens");
        long window=ReadNumber(line,"model_context_window");
        if(window<=0 || used<=0)return null;
        // last total already includes reused input and model output. Never sum cached tokens again.
        return new Usage{At=when.LocalDateTime,Tokens=used,Capacity=window,Ordinal=ReadNumber(line,"ordinal")};
    }
    static Usage ReadTail(Stream file,out string msg)
    {
        msg="近期记录中没有有效的用量和容量";
        const int block=64*1024,maxBytes=4*1024*1024;
        {
            long end=file.Length, floor=Math.Max(0,end-maxBytes);
            var b=new byte[block];
            string partial="";
            bool skipPartial=false,atEnd=true;
            while(end>floor){
                int n=(int)Math.Min(end-floor,block);
                end-=n;
                file.Position=end;
                int got=0;
                while(got<n){int count=file.Read(b,got,n-got);if(count<=0)throw new IOException();got+=count;}
                // Byte-preserving transfer for ASCII metadata; cap any line carried across blocks.
                string chunk=Encoding.ASCII.GetString(b,0,n);
                int right=n;
                while(right>0) {
                    int newline=chunk.LastIndexOf('\n',right-1);
                    int left=newline+1;
                    int len=right-left;
                    if(left==0 && end>0){
                        skipPartial=skipPartial || len+partial.Length>32768;
                        partial=skipPartial ? "" : chunk.Substring(0,right)+partial;
                        break;
                    }
                    string head=chunk.Substring(left,Math.Min(420,len));
                    if(len<420)head+=partial.Substring(0,Math.Min(420-len,partial.Length));
                    if(CompactEvent.IsMatch(head)){
                        msg="刚完成压缩，等待新用量";return null;
                    }
                    if(!skipPartial && len+partial.Length<=32768 && TokenEvent.IsMatch(head)){
                        string line=(chunk.Substring(left,len)+partial).TrimEnd();
                        if(line.EndsWith("}",StringComparison.Ordinal)){
                            Usage u=Decode(line);
                            if(u==null) msg="最新统计缺少用量或容量";
                            return u;
                        }
                        if(!atEnd)return null;
                    }
                    atEnd=false;skipPartial=false;partial="";
                    right=newline;
                    // If the chunk started with LF, there is no prefix to carry.
                }
            }
        }
        return null;
    }
    Saved Meter(string raw,string id,ref Zstandard decoder){
        try {
            string path=Normal(raw);
            if(!Regex.IsMatch(path,@"^[A-Za-z]:[\\/]"))return new Saved{Error="没有本地会话文件"};
            if(path.EndsWith(".jsonl.zst",StringComparison.OrdinalIgnoreCase)) path=path.Substring(0,path.Length-4);
            path=Path.GetFullPath(path);
            string baseDir=Path.Combine(home,"sessions")+Path.DirectorySeparatorChar;
            if(!path.StartsWith(baseDir,StringComparison.OrdinalIgnoreCase) || !path.EndsWith("-"+id+".jsonl",StringComparison.OrdinalIgnoreCase))
                return new Saved{Error="未找到匹配的本机会话记录"};
            bool packed=!File.Exists(path);
            if(packed)path+=".zst";
            var f=new FileInfo(path);
            if(!f.Exists)return new Saved{Error="本地会话文件缺失"};
            if((f.Attributes&FileAttributes.ReparsePoint)!=0)return new Saved{Error="未找到匹配的本机会话记录"};
            // Same-size rewrites can share a timestamp on Windows. Do not retain a
            // result from the timestamp's resolution window for later scans.
            bool stable=DateTime.UtcNow-f.LastWriteTimeUtc>=TimeSpan.FromSeconds(2);
            string key=path+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;
            Saved a;
            if(stable && cache.TryGetValue(id,out a) && a.Key==key)return a;
            cache.Remove(id);
            string msg;Usage u=null;
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,
                                         packed?FileOptions.SequentialScan:FileOptions.RandomAccess)){
                if(packed){
                    try{
                        if(decoder==null)decoder=new Zstandard();
                        using(var tail=decoder.ReadTail(file))u=ReadTail(tail,out msg);
                    }catch(InvalidDataException){msg="压缩日志损坏或超过上限";}
                    catch(Exception){return new Saved{Compressed=true,Error="解码器不可用"};}
                }else u=ReadTail(file,out msg);
            }
            a=new Saved{Key=key,Data=u,Error=u==null?msg:"",Compressed=packed};
            if(stable)cache[id]=a;
            return a;
        }catch(Exception){return new Saved{Error="会话文件暂不可读"};}
    }
    public Snapshot Scan(){
        Zstandard decoder=null;
        try {return ReadSnapshot(ref decoder);}
        finally {if(decoder!=null)decoder.Dispose();}
    }
    Snapshot ReadSnapshot(ref Zstandard decoder){
        var data=new Snapshot();
        if(!Directory.Exists(home))throw new IOException("未找到本机 .codex 文件夹，请先运行 Codex。");
        using(var db=new ReadDb(ResolveFile("state"))){
            var cols=Fields(db,"threads");
            if(!cols.Contains("thread_source"))throw new IOException("当前会话索引缺少主会话标识。");
            string label=cols.Contains("name")?"NULLIF(name,''),":"";
            string title=cols.Contains("title")?"substr(title,1,140),":"";
            string model=cols.Contains("model")?"model":"''";
            string sql="SELECT id,cwd,rollout_path,COALESCE("+label+title+"NULL,''),updated_at,"+model+
                " FROM threads WHERE archived=0 AND thread_source='user' ORDER BY updated_at DESC";
            foreach(var r in db.Query(sql)){
                var c=new Chat{Id=r[0],Project=FolderName(r[1]),Name=Clean(r[3]),Updated=Unix(r[4]+"000"),Model=Clean(r[5])};
                if(c.Name.Length==0)c.Name="未命名会话";
                var m=Meter(r[2],r[0],ref decoder);c.Reason=m.Error;c.Sample=m.Data;c.Compressed=m.Compressed;
                data.Rows.Add(c);
            }
        }
        if(data.Rows.Count==0){data.Notice="暂无未归档的本地主会话。未写入本机索引的聊天不会显示。";return data;}
        try {
            using(var db=new ReadDb(ResolveFile("thread_history"))){
                var cols=Fields(db,"thread_items");
                string time=cols.Contains("completed_at_ms")?"COALESCE(completed_at_ms,created_at_ms)":"created_at_ms";
                var byId=data.Rows.ToDictionary(c=>c.Id);
                bool revisions=Fields(db,"thread_history_projection_state").Contains("items_revision");
                var keys=byId.Keys.Where(k=>Regex.IsMatch(k,@"^[a-zA-Z0-9_-]{1,100}$")).ToList();
                for(int i=0;i<keys.Count;i+=100){
                    var missing=new HashSet<string>(keys.Skip(i).Take(100));
                    var ids=String.Join(",",missing.Select(x=>"'"+x+"'"));
                    var revs=new Dictionary<string,string>();
                    if(revisions)foreach(var row in db.Query("SELECT thread_id,items_revision FROM thread_history_projection_state WHERE thread_id IN ("+ids+")")){
                        if(row[1].Length==0)continue;
                        revs[row[0]]=row[1];
                        string[] old;
                        if(counts.TryGetValue(row[0],out old)&&old[4]==row[1]){
                            SetCount(byId[row[0]],old);missing.Remove(row[0]);
                        }
                    }
                    if(missing.Count==0)continue;
                    ids=String.Join(",",missing.Select(x=>"'"+x+"'"));
                    var q="SELECT thread_id,sum(CASE WHEN item_type='contextCompaction' THEN 1 ELSE 0 END),"+
                        "max(CASE WHEN item_type='contextCompaction' THEN "+time+" END),"+
                        "max(CASE WHEN item_type='contextCompaction' THEN rollout_ordinal END) "+
                        "FROM thread_items WHERE thread_id IN ("+ids+") GROUP BY thread_id";
                    foreach(var r in db.Query(q)){
                        SetCount(byId[r[0]],r);
                        string rev;
                        if(revs.TryGetValue(r[0],out rev))
                            counts[r[0]]=new string[]{r[0],r[1],r[2],r[3],rev};
                    }
                }
            }
        } catch(Exception){data.Notice="压缩索引暂不可用，次数显示为 —。";}
        var keep=new HashSet<string>(data.Rows.Select(c=>c.Id));
        foreach(string key in cache.Keys.Where(k=>!keep.Contains(k)).ToList())cache.Remove(key);
        foreach(string key in counts.Keys.Where(k=>!keep.Contains(k)).ToList())counts.Remove(key);
        data.At=DateTime.Now;
        return data;
    }
}
