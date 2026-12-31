using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed partial class Dashboard
{
    void Box(Graphics g,Color c,int x,int y,int w,int h,int radius=0){
        if(w<=0||h<=0)return;
        var r=new Rectangle(S(x),S(y),S(x+w)-S(x),S(y+h)-S(y));
        using(var b=new SolidBrush(c)){
            int d=Math.Min(Math.Min(r.Width,r.Height),S(radius*2));
            if(d<=1){g.FillRectangle(b,r);return;}
            using(var path=new GraphicsPath()){
                path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
                path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                path.CloseFigure();g.FillPath(b,path);
            }
        }
    }
    void LabelAt(Graphics g,string value,Font face,Color color,int x,int y,int w,int h,bool center=false){
        if(w<1||value==null)return;
        TextRenderer.DrawText(g,value,face,new Rectangle(S(x),S(y),S(w),S(h)),color,
            TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
            TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    string RowName(Session row){
        if(row.Unlisted)return L("未关联的异常记录","Unassigned alert");
        if(row.Chat.Name=="未命名会话")return L("未命名会话","Untitled");
        return row.Chat.Name;
    }
    string Project(Session r){return (r.Unlisted||r.Chat.Project=="未分组")?L("未分组","Unassigned"):r.Chat.Project;}
    static string Percent(Chat c){
        double v=Math.Floor(c.Pct*10)/10;
        return (v==0&&c.Pct>0?"<0.1":v.ToString("0.#",CultureInfo.InvariantCulture))+"%";
    }
    static string Quantity(long n){return n.ToString("N0",CultureInfo.InvariantCulture);}
    static string Tokens(Chat c){return c.Known?Quantity(c.Sample.Tokens)+" / "+Quantity(c.Sample.Capacity):"—";}
    static string SizeText(long n){
        if(n<1000)return n+" B";
        double step=n<1000000?1e3:n<1000000000?1e6:1e9;
        return (n/step).ToString("0.##",CultureInfo.InvariantCulture)+(step==1e3?" kB":step==1e6?" MB":" GB");
    }
    string Status(Session r){
        switch(r.Task==null?RunState.Unknown:r.Task.State){
            case RunState.Running:return L("运行中","Running");
            case RunState.Quiet:return L("近期无记录","Quiet");
            case RunState.Completed:return L("已完成","Complete");
            case RunState.Failed:return L("失败","Failed");
            case RunState.Interrupted:return L("已中断","Interrupted");
            default:return L("未知","Unknown");
        }
    }
    string Duration(Session r){
        if(r.Task==null || r.Task.Started==DateTime.MinValue)return "—";
        DateTime end=r.Running?Current.At:r.Task.Finished;
        if(end<r.Task.Started)return "—";
        var d=end-r.Task.Started;
        if(d.TotalHours>=1)return ((long)d.TotalHours)+"h "+d.Minutes+"m";
        return d.TotalMinutes>=1?d.Minutes+"m "+d.Seconds+"s":d.Seconds+"s";
    }
    string Advice(Session r){
        if(r.ChildAlert&&!r.MainAlert)return L("查子任务","Child alert");
        if(r.Alert)return L("查连接","Inspect");
        switch(r.Chat.Level){
            case 3:return L("建议交接","Handoff");
            case 2:return L("准备交接","Prepare");
            case 1:return L("可继续","Continue");
            default:return L("待采样","No sample");
        }
    }
    string Reason(Chat c){
        if(!en)return c.Reason.Length>0?c.Reason:"暂无估算";
        switch(c.Reason){
            case "解码器不可用":return "Decoder unavailable";
            case "压缩日志损坏或超过上限":return "Invalid or oversized archive";
            case "刚发生压缩，等待新用量":
            case "刚完成压缩，等待新用量":return "Waiting after compaction";
            case "本地会话文件缺失":return "Missing log";
            case "未找到匹配的本机会话记录":
            case "没有本地会话文件":return "No matching local log";
            case "会话文件暂不可读":return "Log unavailable";
            default:return "No valid sample";
        }
    }
    void Header(Graphics g){
        Box(g,navy,0,0,W+1,Head);
        using(var pen=new Pen(mint,S(4))){
            pen.StartCap=pen.EndCap=LineCap.Round;
            g.DrawArc(pen,S(24),S(18),S(34),S(34),135,270);
            pen.Color=Color.White;g.DrawLine(pen,S(41),S(36),S(49),S(28));
            g.FillEllipse(Brushes.White,S(38),S(33),S(6),S(6));
        }
        LabelAt(g,"SessionGauge",title,Color.White,72,8,186,31);
        LabelAt(g,demo?L("演示数据   /   未读取本机","SAMPLE DATA    /    NO LOCAL ACCESS"):L("会话哨兵   /   Codex 本机只读监测","LOCAL MONITOR FOR CODEX    /    READ ONLY"),small,demo?mint:C(0xB9D2DC),73,36,W-620,23);
        LabelAt(g,busy?L("读取中…","Reading…"):Current==null?"—":Current.At.ToString("HH:mm:ss")+"  "+L("更新","sync"),small,C(0xC4DAE4),W-542,20,121,30,true);
        if(demo)LabelAt(g,L("自动刷新与通知已暂停","Refresh & alerts paused"),small,mint,W-418,20,220,30,true);
        var all=Current==null?new List<Session>():Current.Rows;
        int alerts=Current==null?0:Current.Alerts;
        bool linked=Current!=null&&Current.LinksOK;
        string[] labels={L("主会话","Sessions"),L("运行中","Running"),L("窗口占用 ≥ 75%","Context ≥ 75%"),L("连接异常 · 3 分钟","Issues · 3 min")};
        string[] digits={Current==null?"—":Current.MainCount.ToString(),Current==null||!Current.ActivityOK?"—":all.Count(r=>r.Running).ToString(),
            Current==null?"—":all.Count(r=>r.Chat.Level>=2).ToString(),linked?all.Count(r=>r.RecentError).ToString():"—"};
        bool child=Current!=null&&Current.ChildrenOK&&Current.ActivityOK;
        string[] second={
            L("已采样 ","Measured  ")+all.Count(r=>r.Chat.Known),
            L("活跃子任务 ","Active children  ")+(child?all.Where(r=>r.Task!=null).Sum(r=>r.Task.RunningChildren).ToString():"—"),
            L("其中 ≥ 85%   ","Of which ≥ 85%   ")+all.Count(r=>r.Chat.Level>=3),
            linked?L("连续重试预警 ","Active alerts  ")+alerts:L("日志不可用","No log data")};
        Box(g,Color.White,0,Head,W,Bar-Head);Box(g,line,0,Bar-1,W,1);
        for(int i=0;i<4;i++){
            int x=CardX(i),w=CardX(i+1)-x;
            Color color=i==3&&alerts>0?level[3]:i==2&&digits[i]!="0"?level[2]:i==tab?teal:ink;
            if(i==tab){Box(g,C(0xEDF8F5),x,Head,w,Bar-Head-1);Box(g,teal,x,Bar-3,w,3);}
            int pad=digits[i].Length>3?81:66;
            LabelAt(g,digits[i],number,color,x+4,Head+17,pad-6,43,true);
            LabelAt(g,labels[i],strong,ink,x+pad,Head+13,w-pad,27);
            LabelAt(g,second[i],small,muted,x+pad,Head+38,w-pad-5,25);
        }
        Box(g,C(0xC8D6DE),22,Bar+10,286,34,6);Box(g,Color.White,23,Bar+11,284,32,5);
        LabelAt(g,L("搜索","Search"),bold,muted,26,Bar+10,57,34,true);
        Box(g,line,85,Bar+18,1,18);
        long total=all.Where(r=>r.Link!=null).Sum(r=>r.Link.Bytes);
        string info=L("显示 ","Showing ")+visible.Count+L(" 项    ·    近 3 分钟请求体 "," rows    ·    Bodies / 3m  ")+(linked?SizeText(total):"—");
        if(Current!=null&&Current.Partial)info+=L("（不完整）"," (partial)");
        LabelAt(g,info,small,muted,W-421,Bar+8,399,38,true);
        string[] labels2={L("会话 / 项目","Session / project"),L("任务状态","Status"),L("上下文估算","Context estimate"),
            L("压缩","Comp."),L("失败 / 重试","Fail / retry"),L("请求体","Bodies"),L("最近采样","Sample"),L("建议","Hint")};
        Box(g,light,0,Table,W+1,Body-Table);Box(g,line,0,Body-1,W,1);
        var p=Columns;
        for(int j=0;j<8;j++)LabelAt(g,labels2[j]+(sort==j+1?(descending?" ↓":" ↑"):""),bold,
            sort==j+1?teal:muted,p[j],Table,p[j+1]-p[j],Body-Table-1,j>=3);
    }
    void DrawRow(Graphics g,Session r,int y,int i,int[] p){
        Chat c=r.Chat;
        bool sel=c.Id==selected;
        if(sel||i==hover||r.Alert)Box(g,sel?C(0xEDF8F6):i==hover?light:C(0xFFF9F7),0,y,W,Row);
        if(sel||r.Alert)Box(g,r.Alert?level[3]:teal,0,y,4,Row);
        Box(g,line,22,y+Row-1,W-44,1);
        LabelAt(g,RowName(r),strong,ink,p[0],y+5,p[1]-p[0]-15,24);
        LabelAt(g,Project(r)+"   /   "+c.ShortId,small,muted,p[0],y+28,p[1]-p[0]-14,22);
        Color state=r.Running?teal:r.Task!=null&&r.Task.State==RunState.Failed?level[3]:muted;
        Box(g,state,p[1],y+15,7,7,4);
        LabelAt(g,Status(r),bold,state,p[1]+13,y+6,p[2]-p[1]-13,24);
        LabelAt(g,Duration(r),small,muted,p[1],y+29,p[2]-p[1]-3,21);
        if(c.Known){
            int width=p[3]-p[2]-13;
            LabelAt(g,Percent(c),big,level[c.Level],p[2],y+6,64,23);
            string measure=width>=184?Tokens(c):Quantity(c.Sample.Tokens);
            LabelAt(g,measure,small,muted,p[2]+64,y+7,width-58,23);
            Box(g,C(0xDFE8ED),p[2],y+36,width,6,3);
            Box(g,level[c.Level],p[2],y+36,Math.Min(width,Math.Max(3,(int)(Math.Min(100,c.Pct)*width/100))),6,3);
        }else LabelAt(g,Reason(c),small,muted,p[2],y+4,p[3]-p[2]-6,Row-8);
        LabelAt(g,c.Compactions.HasValue?c.Compactions.Value.ToString():"—",strong,ink,p[3],y,p[4]-p[3],Row,true);
        var link=r.Link;
        LabelAt(g,link==null?"—":link.Failures+" / "+link.Retries,strong,r.Alert?level[3]:r.RecentError?level[2]:muted,p[4],y,p[5]-p[4],Row,true);
        LabelAt(g,link==null?"—":SizeText(link.Bytes),small,ink,p[5],y,p[6]-p[5],Row,true);
        if(c.Known){
            LabelAt(g,c.Sample.At.ToString("HH:mm:ss"),normal,ink,p[6],y+6,p[7]-p[6],24,true);
            string stamp=c.Sample.At.Date==Current.At.Date?L("今天","Today"):c.Sample.At.ToString("MM-dd");
            LabelAt(g,stamp+(c.Compressed?" · ZST":""),small,muted,p[6],y+29,p[7]-p[6],22,true);
        }else LabelAt(g,"—",normal,muted,p[6],y,p[7]-p[6],Row,true);
        int a=r.Alert?3:c.Level;
        int w=Math.Min(85,p[8]-p[7]-4),bx=(p[7]+p[8]-w)/2;
        Box(g,tint[a],bx,y+16,w,26,6);
        LabelAt(g,Advice(r),bold,level[a],bx,y+15,w,27,true);
    }
string Warning(){
        if(failed)return L("读取失败，请检查 .codex 索引。已有读数未刷新。","Read failed. Check local indexes. Existing readings are stale.");
        if(Current==null)return "";
        var notes=new List<string>();
        if(!Current.ActivityOK)notes.Add(L("状态未知","No status"));
        if(!Current.ChildrenOK)notes.Add(L("子任务未关联","Children unlinked"));
        if(!Current.CountsOK)notes.Add(L("压缩次数未知","No compaction counts"));
        if(!Current.LinksOK)notes.Add(L("连接日志不可用","No network logs"));
        if(Current.Partial)notes.Add(L("仅部分日志","Partial logs"));
        if(Current.WithoutMain!=0)notes.Add(L("未关联记录组 ","Unlinked groups ")+Current.WithoutMain);
        return String.Join("   ·   ",notes);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(scale==0||title==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        Header(g);
        var p=Columns;
        var state=g.Save();
        g.SetClip(new Rectangle(0,S(Body),S(W),S(H-Body-Foot)));
        if(visible.Count==0){
            string msg=failed?Warning():busy?L("正在读取本机统计…","Reading local data…"):
                Current!=null&&Current.Rows.Count==0?L("未发现本机未归档的主会话。","No indexed main sessions."):
                L("没有符合条件的会话。按 Esc 清除筛选。","No matching sessions. Press Esc to clear filters.");
            LabelAt(g,msg,normal,muted,26,(Body+H-Foot)/2-18,W-52,36,true);
        }
        for(int i=scroll.Value;i<visible.Count;i++){
            int y=Body+(i-scroll.Value)*Row;if(y>=H-Foot)break;
            DrawRow(g,visible[i],y,i,p);
        }
        g.Restore(state);
        Box(g,light,0,H-Foot,W+1,Foot+1);Box(g,line,0,H-Foot,W,1);
        var r=Selected;
        string first=L("点上方数字筛选会话，单击列标题排序。","Filter with the counters above. Click a heading to sort.");
        if(r!=null){
            string remaining=r.Chat.Known?Quantity(Math.Max(0,r.Chat.Sample.Capacity-r.Chat.Sample.Tokens)):"—";
            string kids=Current.ChildrenOK&&r.Task!=null?(Current.ActivityOK?r.Task.RunningChildren.ToString():"—")+" / "+r.Task.Children:"—";
            first=L("估计剩余 ","Est. free  ")+remaining+" tokens     ·     "+L("子任务（活跃 / 直接） ","Children (active / total)  ")+kids;
        }
        string warning=Warning();
        string second=L("占用按最近样本估算。请求体是日志记录值，不能代表实际上传或浪费流量。","Last-sample estimates. Body sizes do not measure actual or wasted uploads.");
        LabelAt(g,first,bold,ink,22,H-57,W-358,23);
        LabelAt(g,warning!=""?warning:second,small,warning!=""?level[3]:muted,22,H-33,W-358,23);
    }
}
