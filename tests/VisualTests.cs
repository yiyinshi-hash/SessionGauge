using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Collections.Generic;

static class VisualTests
{
    static T Field<T>(Dashboard d,string name){
        return (T)typeof(Dashboard).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(d);
    }
    static void Check(bool test){if(!test)throw new Exception("Demo UI regression");}
    static void Capture(Dashboard f,string path){
        if(!Directory.Exists("docs"))throw new DirectoryNotFoundException("docs");
        Application.DoEvents();
        using(var screenshot=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(screenshot,new Rectangle(0,0,f.Width,f.Height));
            Point top=f.PointToScreen(Point.Empty);
            var view=new Rectangle(top.X-f.Left,top.Y-f.Top,f.ClientSize.Width,f.ClientSize.Height);
            using(var client=screenshot.Clone(view,screenshot.PixelFormat))
                client.Save(Path.Combine("docs",path),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    internal static void Run(bool images){
        Entry.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using(var f=new Dashboard(false,true)){
            f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.ShowInTaskbar=false;
            f.Show();Application.DoEvents();
            Check(f.Current!=null && f.Current.MainCount==9 && f.Current.Alerts==1);
            if(images)Capture(f,"demo-zh.png");
            Field<Button>(f,"language").PerformClick();
            if(images)Capture(f,"demo-en.png");
            var q=Field<TextBox>(f,"query");
            q.Text="atlas";
            Check(Field<List<Session>>(f,"visible").Count==2);
            q.Clear();
            Action<int> select=n=>typeof(Dashboard).GetMethod("SelectTab",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,new object[]{n});
            select(1);Check(Field<List<Session>>(f,"visible").Count==3);
            select(2);Check(Field<List<Session>>(f,"visible").Count==2);
            select(3);Check(Field<List<Session>>(f,"visible").Count==1);
            select(0);Field<CheckBox>(f,"missing").Checked=true;
            Check(Field<List<Session>>(f,"visible").Count==1);
            Field<CheckBox>(f,"missing").Checked=false;
            f.ClientSize=new Size(942,478);
            f.Current=new Report();f.Filter(true);
            Check(!Field<VScrollBar>(f,"scroll").Visible);
            Check(!Field<Button>(f,"handoff").Enabled);
            f.Close();
        }
    }
}
