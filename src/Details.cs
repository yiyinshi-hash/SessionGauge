using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

// The handoff template is static. No user text, IDs, paths, or commands are interpolated.
sealed partial class Dashboard
{
    internal static string HandoffPrompt(bool english){
        return english?
        "Please prepare a short handoff for a new conversation. Do not edit files or commit anything.\r\n\r\n"+
        "Summarize the current objective, what I explicitly approved or rejected and why, and any unconfirmed suggestions. Point to the few files or decisions the new session needs. Distinguish implemented and tested changes from plans. Where relevant, verify the current working tree, including uncommitted changes, without overwriting it.\r\n\r\n"+
        "List open issues, what remains unverified, the next concrete step and how to check the result. Mark uncertainty. Omit credentials, raw logs, images and repeated code. Finish with a brief prompt I can paste into the next conversation.":
        "请为这个任务整理一份简短的换窗交接说明。本轮不修改文件，不执行 Git 提交。\r\n\r\n"+
        "先说明当前目标、我明确认可或否定过的决定及原因，把尚未确认的建议单独列出。指出新窗口优先阅读的少量资料或关键文件。请区分已实现、已验证和仍在设想的内容。涉及研发时，只读核实当前工作区，尤其注意尚未提交的本地修改。\r\n\r\n"+
        "列出待解决的问题、尚未核实的事实、下一步最具体的行动及验收方式。不确定的地方请标明。省略密钥、完整日志、历史图片和重复代码。最后给出一段可以直接发给新窗口的接手提示词。";
    }
    void Dialog(string titleText,string content,bool copy){
        using(var panel=new Form()){
            panel.Text=titleText;panel.StartPosition=FormStartPosition.CenterParent;
            panel.ShowInTaskbar=false;panel.MinimizeBox=false;panel.MaximizeBox=false;
            panel.FormBorderStyle=FormBorderStyle.FixedDialog;panel.BackColor=Color.White;panel.Font=normal;
            panel.ClientSize=new Size(S(632),S(copy?385:479));
            var area=new TextBox{Multiline=true,ReadOnly=true,Text=content,BackColor=Color.White,Font=normal,
                ForeColor=ink,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,TabStop=false};
            Place(area,23,20,590,copy?286:383);
            area.Select(0,0);panel.Controls.Add(area);
            var ok=new Button{Text=L("关闭","Close"),FlatStyle=FlatStyle.Flat,ForeColor=teal,BackColor=light,DialogResult=DialogResult.Cancel};
            ok.FlatAppearance.BorderSize=0;Place(ok,513,copy?323:420,92,34);
            panel.Controls.Add(ok);panel.CancelButton=ok;
            if(copy){
                var button=new Button{Text=L("复制提示词","Copy prompt"),FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=teal};
                button.FlatAppearance.BorderSize=0;Place(button,23,323,179,34);
                button.Click+=delegate{
                    try{Clipboard.SetText(HandoffPrompt(en));button.Text=L("已复制","Copied");}
                    catch(Exception){button.Text=L("剪贴板忙，请重试","Clipboard busy");}
                };
                panel.Controls.Add(button);
            }
            panel.ShowDialog(this);
        }
    }
    string Stamp(DateTime t){return t==DateTime.MinValue?"—":t.ToString("yyyy-MM-dd HH:mm:ss");}
    string SourceInfo(Session row){
        if(row.Sources.Count==0)return "";
        var lines=row.Sources.OrderByDescending(p=>p.Value.Alert).ThenByDescending(p=>p.Value.Bytes).Select(p=>{
            var link=p.Value;
            string kind=row.Unlisted?L("未关联","Unassigned"):p.Key==row.Chat.Id?L("主任务","Main"):L("子任务","Child");
            string suffix=p.Key.Substring(Math.Max(0,p.Key.Length-7));
            return (link.Alert?"[!] ":"")+kind+"  "+suffix+"     "+link.Failures+" / "+link.Retries+
                "     "+SizeText(link.Bytes)+"     "+link.LastEvent.ToString("HH:mm:ss");
        });
        return "\r\n\r\n"+L("来源尾号     HTTP 失败 / 流重试     请求体     最后事件","Source ID suffix    Fail / retry    Bodies    Last event")+
            "\r\n"+String.Join("\r\n",lines);
    }
    void ViewSelection(bool copy){
        Session r=Selected;
        if(r==null)return;
        var c=r.Chat;
        if(copy){
            if(r.Unlisted)return;
            Dialog(L("交接提示词","Handoff prompt"),L("请粘贴到原会话中。只复制下方通用提示词，不包含会话数据。","Paste in the original chat. Only the generic prompt below is copied.")+
                "\r\n"+Project(r)+"  /  "+RowName(r)+"\r\n\r\n"+HandoffPrompt(en),true);return;
        }
        var link=r.Link;
        var a=r.Task;
        string meta=link==null?L("暂无可用记录","Unavailable"):
            String.Format(L("HTTP 失败 {0}    流重试 {1}    回退 {2}\r\n记录的请求体 {3} 个，合计 {4} 字节\r\n近期最大连续数（HTTP / 流重试）  {5} / {6}    最后事件 {7}",
            "HTTP failures {0}    Stream retries {1}    Fallbacks {2}\r\n{3} logged bodies, {4} bytes\r\nMax active streak (HTTP / stream)  {5} / {6}    Last event {7}"),
            link.Failures,link.Retries,link.Fallbacks,link.Requests,Quantity(link.Bytes),link.HttpStreak,link.RetryStreak,Stamp(link.LastEvent));
        string children=Current.ChildrenOK&&a!=null?(Current.ActivityOK?a.RunningChildren.ToString():"—")+" / "+a.Children:"—";
        Dialog(L("会话详情","Session details"),Project(r)+"  /  "+RowName(r)+"\r\nID   "+c.Id+
            "\r\n"+L("模型   ","Model   ")+c.Model+"     "+L("最近活动   ","Activity   ")+Stamp(c.Updated)+
            "\r\n"+Status(r)+"    "+Duration(r)+"    "+L("子任务（活跃 / 直接）  ","Children (active / total)  ")+children+
            "\r\n\r\n"+L("上下文估算   ","Context estimate   ")+(c.Known?Tokens(c)+"   "+Percent(c):Reason(c))+
            "\r\n"+L("采样时间   ","Sample   ")+Stamp(r.SampleDate)+(c.Compressed?"   ·   Zstandard":"")+
            "\r\n"+L("压缩记录   ","Compactions   ")+(c.Compactions.HasValue?c.Compactions.ToString():"—")+
            "      "+L("最近压缩   ","Latest   ")+Stamp(c.CompactAt)+
            "\r\n\r\n"+L("连接记录 · 近 3 分钟，含已关联的直接子任务","Last 3 min, including linked direct children")+
            "\r\n"+meta+SourceInfo(r)+"\r\n"+Warning()+"\r\n"+L("两类事件可能重叠。请求体合计不能代表实传流量。","Failure types may overlap. Body bytes are not measured traffic."),false);
    }
    void ShowInfo(){
        string zh="数据范围\r\n本机未归档的 Codex 主会话。状态取最近一轮，运行标记超过 10 分钟未见进展时显示“近期无记录”，不据此判断卡死。直接子任务只计未归档的一层。\r\n\r\n"+
            "占用与压缩\r\n最近一次用量的总 token ÷ 当次记录的容量。历史压缩事件按本机索引计数，— 表示未知。75% 和 85% 是换窗参考，任务进展顺利时可以继续使用。\r\n\r\n"+
            "连接与流量\r\n按最近 180 秒窗口统计。某轮连续 HTTP 失败达到 4 次或流重试达到 3 次，最近 70 秒内仍有对应异常时预警。收到进展后解除。请求体是部分日志中的压缩字节数，0 仅表示未观察到。\r\n\r\n"+
            "仅本机读取，关闭后停止。点击上方卡片筛选，F5 刷新，Esc 清空筛选，双击看详情。可选提醒可能受 Windows 通知设置影响。";
        string eng="Scope\r\nUnarchived local Codex main sessions. Status comes from the latest turn. Quiet means no recent evidence of progress for 10 minutes, not necessarily a stall. Only unarchived direct children count.\r\n\r\n"+
            "Context\r\nLast reported total tokens divided by reported window size. Compactions come from the history index. A dash means unknown. The 75% and 85% hints are heuristics, not mandatory limits.\r\n\r\n"+
            "Connections\r\nOver 180 seconds, an alert needs 4 consecutive HTTP failures or 3 stream retries within one turn, with the last matching event within 70 seconds. Progress clears alerts. Body bytes cover some compressed requests only; zero means none observed.\r\n\r\n"+
            "Local reads only. Click cards to filter. F5 refreshes, Esc resets, double-click for details. Optional alerts depend on Windows settings. Close the window to stop.";
        Dialog(L("统计说明","About")+"  /  SessionGauge 0.1.0-rc.1",L(zh,eng),false);
    }
}
