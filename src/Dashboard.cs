using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("SessionGauge")]
[assembly: AssemblyDescription("Independent local session monitor for Codex on Windows")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-rc.1")]

static class Entry
{
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [STAThread] public static void Main(string[] args){
        bool en=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="zh";
        if(args.Contains("--zh"))en=false;
        if(args.Contains("--en"))en=true;
        try{
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Dashboard(en,args.Contains("--demo")));
        }catch(Exception){
            MessageBox.Show(en?"Unable to open the dashboard. Check Windows x64, .NET Framework 4.8 and your local home directory.":"无法打开面板。请检查 Windows x64、.NET Framework 4.8 和本机用户目录。","SessionGauge",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }
}

sealed partial class Dashboard : Form
{
    readonly LocalMonitor monitor;
    internal Report Current;
    readonly bool demo;
    bool en,busy,failed;
    int tab,sort=0,hover=-1;
    bool descending=true;
    string selected="";
    List<Session> visible=new List<Session>();
    readonly Timer timer=new Timer{Interval=10000};
    readonly ToolTip hint=new ToolTip();
    readonly Button language=new Button(),reload=new Button(),reset=new Button(),help=new Button(),detail=new Button(),handoff=new Button();
    readonly CheckBox automatic=new CheckBox(),notify=new CheckBox(),missing=new CheckBox();
    readonly TextBox query=new TextBox();
    readonly VScrollBar scroll=new VScrollBar();
    readonly HashSet<string> alerted=new HashSet<string>();
    NotifyIcon tray;
    DateTime lastPopup=DateTime.MinValue;
    readonly float scale;
    readonly Font title,normal,strong,small,bold,big,number;
    readonly Color navy=C(0x102C3C),ink=C(0x153044),muted=C(0x566C7D),line=C(0xE2E9EC),teal=C(0x00766B),mint=C(0x82ECD1),light=C(0xF5F8F9);
    readonly Color[] level={C(0x627582),C(0x027569),C(0xA25600),C(0xB33F32)};
    readonly Color[] tint={C(0xE9EFF3),C(0xDDF5EE),C(0xFFF0D7),C(0xFCE7E3)};
    const int Head=70,Cards=80,Bar=150,Table=204,Body=239,Foot=65,Row=58;
    int S(int n){return (int)Math.Round(n*scale);}
    int W{get{return (int)Math.Floor(ClientSize.Width/scale);}}
    int H{get{return (int)Math.Floor(ClientSize.Height/scale);}}
    int Page{get{return Math.Max(1,(H-Body-Foot)/Row);}}
    int[] Columns{
        get{
            int available=W-44;
            int[] p={22,0,0,0,0,0,0,0,W-22};
            double[] span={0,.242,.356,.546,.612,.718,.807,.918};
            for(int i=1;i<8;i++)p[i]=22+(int)(span[i]*available);
            return p;
        }
    }
    int CardX(int n){return 20+n*(W-40)/4;}
    string L(string zh,string english){return en?english:zh;}
    static Color C(int rgb){return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
    Font FontAt(int size,bool b=false){return new Font("Microsoft YaHei UI",S(size),b?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    void Place(Control c,int x,int y,int w,int h){c.SetBounds(S(x),S(y),S(w),S(h));}
    void Style(Button b,Color fg,Color bg,Font f){
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.BackColor=bg;b.ForeColor=fg;b.Font=f;b.Cursor=Cursors.Hand;
        b.Margin=Padding.Empty;Controls.Add(b);
    }
    public Dashboard(bool english,bool demoMode){
        demo=demoMode;en=english;
        if(!demo)monitor=new LocalMonitor(LocalMonitor.Home());
        var area=Screen.PrimaryScreen.WorkingArea;
        using(var g=CreateGraphics())scale=(float)Math.Min(Math.Max(1f,g.DpiX/96f),Math.Min((area.Width-45)/970.0,(area.Height-90)/530.0));
        scale=Math.Max(.75f,scale);
        DoubleBuffered=true;ResizeRedraw=true;KeyPreview=true;BackColor=Color.White;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        title=FontAt(22,true);normal=FontAt(14);strong=FontAt(14,true);small=FontAt(12);bold=FontAt(12,true);
        big=FontAt(16,true);number=FontAt(24,true);Font=normal;
        Style(language,Color.White,C(0x254557),bold);Style(reload,navy,mint,strong);
        Style(reset,muted,Color.White,big);Style(help,teal,light,bold);
        Style(detail,teal,C(0xDFF1EF),bold);Style(handoff,Color.White,teal,bold);
        foreach(var c in new[]{automatic,notify,missing}){
            c.Font=small;c.ForeColor=c==missing?ink:Color.White;
            c.BackColor=c==missing?Color.White:navy;c.Cursor=Cursors.Hand;
            Controls.Add(c);
        }
        automatic.Checked=!demo;
        automatic.Visible=notify.Visible=!demo;
        notify.Checked=false;
        query.BorderStyle=BorderStyle.None;query.BackColor=Color.White;query.ForeColor=ink;query.Font=normal;
        Controls.Add(query);reset.Text="×";reset.Visible=false;
        scroll.Visible=false;Controls.Add(scroll);
        scroll.ValueChanged+=delegate{hover=-1;Invalidate();};
        reload.Click+=delegate{LoadData();};
        language.Click+=delegate{en=!en;Localize();if(demo)Current=Examples.Create(en);Filter(false);};
        query.TextChanged+=delegate{reset.Visible=query.Text.Length!=0;Filter(true);};
        missing.CheckedChanged+=delegate{Filter(true);};
        reset.Click+=delegate{query.Clear();query.Focus();};
        help.Click+=delegate{ShowInfo();};
        detail.Click+=delegate{ViewSelection(false);};
        handoff.Click+=delegate{ViewSelection(true);};
        notify.CheckedChanged+=delegate{if(!notify.Checked)DropTray();else ShowAlert();};
        timer.Tick+=delegate{if(automatic.Checked)LoadData();};
        MinimumSize=new Size(Math.Min(S(958),area.Width),Math.Min(S(510),area.Height));
        ClientSize=new Size(Math.Min(S(1180),area.Width-S(26)),Math.Min(S(Body+Foot+Row*8),area.Height-S(65)));
        Resize+=delegate{Arrange();};
        Localize();Arrange();Filter(true);
        Shown+=delegate{LoadData();if(!demo)timer.Start();};
        FormClosed+=delegate{timer.Dispose();hint.Dispose();DropTray();};
    }
    void Localize(){
        Text="SessionGauge   ·   "+L("会话哨兵","Local session monitor")+"   /   0.1.0-rc.1";
        language.Text=L("EN","中文");reload.Text=busy?L("读取中","Reading"):L("立即刷新","Refresh");
        automatic.Text=L("10 秒刷新","10s refresh");notify.Text=L("重试提醒","Notify retries");
        missing.Text=L("仅看无估算","No estimate");detail.Text=L("会话详情","Details");
        help.Text=L("统计说明","About");handoff.Text=L("交接提示词","Handoff");
        hint.SetToolTip(automatic,L("关闭后按 F5 手动刷新","Turn off to refresh manually with F5"));
        hint.SetToolTip(notify,L("只在本次运行中开启系统通知，不显示项目或会话名。","Opt in to anonymous Windows notifications for this run."));
        hint.SetToolTip(query,L("搜索项目、会话或编号","Search project, session or ID"));
        hint.SetToolTip(handoff,L("预览交接提示词，由你决定是否复制到原会话","Preview a prompt to copy into the original chat"));
        hint.SetToolTip(reload,L("刷新本机索引和最近的连接事件","Refresh the local index and connection events"));
        Invalidate();
    }
    void Arrange(){
        if(scale==0)return;
        Place(reload,W-119,17,98,36);Place(language,W-186,18,55,34);
        Place(automatic,W-408,18,105,35);Place(notify,W-298,18,110,35);
        Place(query,95,Bar+17,182,24);Place(reset,277,Bar+11,27,30);Place(missing,326,Bar+10,115,34);
        Place(scroll,W-18,Body,18,H-Foot-Body);
        Place(help,W-327,H-49,84,33);Place(detail,W-233,H-49,89,33);Place(handoff,W-134,H-49,112,33);
        ScrollTo(scroll.Value);
    }
    void DropTray(){
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        alerted.Clear();lastPopup=DateTime.MinValue;
    }
    void ShowAlert(){
        if(demo||!notify.Checked||Current==null||!Current.LinksOK||failed)return;
        var ids=Current.Rows.Where(r=>r.Alert).Select(r=>r.Chat.Id).ToList();
        alerted.IntersectWith(ids);
        if(!ids.Any(id=>!alerted.Contains(id))||DateTime.Now-lastPopup<TimeSpan.FromSeconds(60))return;
        try{
            if(tray==null){
                tray=new NotifyIcon{Icon=Icon,Text="SessionGauge",Visible=true};
                tray.BalloonTipClicked+=delegate{WindowState=FormWindowState.Normal;Activate();SelectTab(3);};
            }
            tray.ShowBalloonTip(7000,"SessionGauge",L("检测到连续请求失败或流重试。请检查任务是否仍在推进。","Repeated request failures or stream retries. Check progress."),ToolTipIcon.Warning);
            alerted.UnionWith(ids);lastPopup=DateTime.Now;
        }catch(Exception){notify.Checked=false;}
    }
    void LoadData(){
        if(demo){Current=Examples.Create(en);Filter(false);return;}
        if(busy)return;
        busy=true;reload.Enabled=false;reload.Text=L("读取中","Reading");Invalidate();
        Task.Factory.StartNew(()=>monitor.Refresh()).ContinueWith(result=>{
            if(IsDisposed||Disposing)return;
            failed=result.IsFaulted;
            if(failed){result.Exception.Handle(e=>true);}
            else{Current=result.Result;Filter(false);ShowAlert();}
            busy=false;reload.Enabled=true;reload.Text=L("立即刷新","Refresh");Invalidate();
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    void SelectTab(int n){
        tab=n;missing.Checked=false;Filter(true);
    }
    void ScrollTo(int target){
        int max=Math.Max(0,visible.Count-Page);
        scroll.Minimum=0;scroll.LargeChange=Page;scroll.SmallChange=1;
        scroll.Maximum=max+Page-1;scroll.Visible=max>0;scroll.Value=Math.Min(max,Math.Max(0,target));
        Invalidate();
    }
    static int Compare(Session a,Session b,int k){
        switch(k){
            case 1:return String.Compare(a.Chat.Project+a.Chat.Name,b.Chat.Project+b.Chat.Name,StringComparison.CurrentCultureIgnoreCase);
            case 2:return a.Running.CompareTo(b.Running);
            case 3:return a.Chat.Pct.CompareTo(b.Chat.Pct);
            case 4:return Nullable.Compare(a.Chat.Compactions,b.Chat.Compactions);
            case 5:return RetryScore(a).CompareTo(RetryScore(b));
            case 6:return (a.Link==null?-1:a.Link.Bytes).CompareTo(b.Link==null?-1:b.Link.Bytes);
            case 7:return a.SampleDate.CompareTo(b.SampleDate);
            case 8:return (a.Alert?4:a.Chat.Level).CompareTo(b.Alert?4:b.Chat.Level);
            default:return a.Alert.CompareTo(b.Alert);
        }
    }
    static long RetryScore(Session a){return a.Link==null?-1:(a.Alert?1000000000L:0L)+a.Link.Retries*10000L+a.Link.Failures;}
    internal void Filter(bool top){
        string find=query.Text.Trim();
        var rows=Current==null?new List<Session>():Current.Rows;
        visible=rows.Where(r=>(tab==0||(tab==1?r.Running:tab==2?r.Chat.Level>=2:r.RecentError))&&
            (!missing.Checked||!r.Chat.Known)&& (find.Length==0||(r.Chat.Project+" "+r.Chat.Name+" "+r.Chat.Id).IndexOf(find,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
        visible.Sort(delegate(Session a,Session b){
            if((sort==3||sort==7)&&a.Chat.Known!=b.Chat.Known)return a.Chat.Known?-1:1;
            int cmp=Compare(a,b,sort);
            if(cmp!=0)return descending?-cmp:cmp;
            return b.Chat.Updated.CompareTo(a.Chat.Updated);
        });
        if(top||!visible.Any(r=>r.Chat.Id==selected))selected=visible.Count==0?"":visible[0].Chat.Id;
        hover=-1;ScrollTo(top?0:scroll.Value);SyncButtons();
    }
    Session Selected{get{return visible.FirstOrDefault(r=>r.Chat.Id==selected);}}
    void SyncButtons(){detail.Enabled=Selected!=null;handoff.Enabled=Selected!=null&&!Selected.Unlisted;Invalidate();}
    protected override bool ProcessCmdKey(ref Message m,Keys keys){
        if(keys==Keys.F5){LoadData();return true;}
        if(keys==(Keys.Control|Keys.F)){query.Focus();query.SelectAll();return true;}
        if(keys==Keys.Escape){query.Clear();SelectTab(0);return true;}
        if(keys>=Keys.F1&&keys<=Keys.F4){SelectTab((int)keys-(int)Keys.F1);return true;}
        int ix=visible.FindIndex(r=>r.Chat.Id==selected);
        if(ix>=0 && keys==Keys.Enter){ViewSelection(false);return true;}
        if(ix>=0 && (keys==Keys.Up || keys==Keys.Down || keys==Keys.PageDown || keys==Keys.PageUp)){
            ix=Math.Min(visible.Count-1,Math.Max(0,ix+(keys==Keys.Up?-1:keys==Keys.Down?1:keys==Keys.PageDown?Page:-Page)));
            selected=visible[ix].Chat.Id;
            ScrollTo(Math.Min(ix,Math.Max(scroll.Value,ix-Page+1)));SyncButtons();return true;
        }
        return base.ProcessCmdKey(ref m,keys);
    }
    protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);ScrollTo(scroll.Value-Math.Sign(e.Delta)*3);}
    int At(int y){
        int n=(y-Body)/Row+scroll.Value;
        return y<Body || y>=H-Foot || n>=visible.Count?-1:n;
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        int y=(int)(e.Y/scale);
        int n=At(y);
        Cursor=(y>=Table&&y<Body)||(y>=Head&&y<Bar)?Cursors.Hand:Cursors.Default;
        if(n!=hover){hover=n;Invalidate();}
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        int y=(int)(e.Y/scale),x=(int)(e.X/scale);
        if(y>=Head&&y<Bar){for(int i=0;i<4;i++)if(x<CardX(i+1)){SelectTab(i);break;}return;}
        if(y>=Table && y<Body){
            int[] p=Columns;
            for(int i=1;i<=8;i++)if(x<p[i]){descending=sort==i?!descending:i!=1;sort=i;Filter(true);return;}
        }
        int n=At(y);
        if(n<0)return;
        selected=visible[n].Chat.Id;SyncButtons();
        if(e.Clicks==2)ViewSelection(false);
    }
}
