using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace RiichiDesk {
// No timers, capture or input in this class. Replays use the same transitions as Desk.
public sealed class MatchLoop {
    public enum Step { Off, Home, Rooms, Modes, Joining, Queued, Playing, Result, Returning }
    public Step State {get;private set;}
    public int Completed {get;private set;}
    public bool Active {get{return State!=Step.Off;}}
    RoutePage candidate;
    DateTime due;
    public void Debounce(){candidate=RoutePage.Unknown;}
    public void Start(){Completed=0;State=Step.Home;due=DateTime.MinValue;Debounce();}
    public void Stop(){State=Step.Off;Debounce();}
    public bool CanReadTable {get{return State==Step.Playing||State==Step.Joining||State==Step.Queued;}}
    public bool Enter(Frame f){
        if(!Active||!CanReadTable||f.Replay)return false;
        if(State==Step.Playing)return true;
        if(!f.Valid||f.Buttons.Any(h=>h.Kind==Command.Finish||h.Kind==Command.Round||h.Kind==Command.Ended))return false;
        State=Step.Playing;Debounce();return true;
    }
    bool Permitted(RoutePage p){
        switch(p){
            case RoutePage.Lobby:return State==Step.Home||State==Step.Rooms||State==Step.Returning||State==Step.Result;
            case RoutePage.Ranked:return State==Step.Rooms||State==Step.Modes;
            case RoutePage.Gold:return State==Step.Modes||State==Step.Joining;
            case RoutePage.RankResult:return State==Step.Playing||State==Step.Result;
            case RoutePage.Rewards:return State==Step.Playing||State==Step.Result||State==Step.Returning;
            default:return false;
        }
    }
    public bool Observe(RoutePage p,DateTime now){
        if(p==RoutePage.Waiting&&(State==Step.Joining||State==Step.Modes))State=Step.Queued;
        if(!Permitted(p)||now<due){Debounce();return false;}
        if(candidate!=p){candidate=p;return false;}
        return true;
    }
    public bool Verified(RoutePage prior,RoutePage fresh){return prior==candidate&&prior==fresh&&Permitted(fresh);}
    public void Sent(RoutePage p,DateTime now){
        if(!Verified(p,p))return;
        Debounce();
        due=now.AddMilliseconds(p==RoutePage.Gold?4300:1050);
        switch(p){
            case RoutePage.Lobby:
                if(State==Step.Returning||State==Step.Result)Completed++;
                State=Step.Rooms;break;
            case RoutePage.Ranked:State=Step.Modes;break;
            case RoutePage.Gold:State=Step.Joining;break;
            case RoutePage.RankResult:State=Step.Result;break;
            case RoutePage.Rewards:State=Step.Returning;break;
        }
    }
    public string WaitingText {
        get{
            switch(State){
                case Step.Home:return "等待大厅「段位场」";
                case Step.Rooms:return "等待段位场「金之间」";
                case Step.Modes:return "等待金之间「四人南」";
                case Step.Joining:case Step.Queued:return "金之间 · 四人南匹配中，等待牌桌";
                case Step.Result:return "等待终局奖励确认";
                case Step.Returning:return "等待返回大厅";
                default:return "等待牌桌或终局确认";
            }
        }
    }
}
public partial class Desk {
    // WM_HOTKEY can already be in the form's queue even if F8 was
    // released while a prediction was running on the UI thread.
    [StructLayout(LayoutKind.Sequential)]
    struct HotkeyMessage {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public Point point;
        public uint reserved;
    }
    [DllImport("user32.dll",EntryPoint="PeekMessageW")]
    static extern bool PendingMessage(out HotkeyMessage msg,IntPtr window,uint first,uint last,uint flags);
    bool HotkeyPending(){
        HotkeyMessage msg;
        return !running||PendingMessage(out msg,Handle,0x312,0x312,0);
    }
    readonly MatchLoop cycle=new MatchLoop();
    void ClearMatch(string text){
        tip.Hide();pilot.Reset();scenes.Reset();rivers.Reset();vision.ClearBoardCache();
        lastKey=shownSL=watchKey=recentOffer="";wasPanel=false;
        ShowFrame(new Frame(),text,null);
        headline.Text="自动连打 · 第 "+(cycle.Completed+1)+" 场";
        detail.Text="段位场   ›   金之间   ›   四人南       保持雀魂在前台，按 F8 停止。";
    }
    bool RouteFrame(Bitmap b,Rectangle bounds){
        var page=RouteReader.Read(b);
        var before=cycle.State;
        bool ready=cycle.Observe(page,DateTime.UtcNow);
        if(before!=cycle.State)TraceEvent("连打","已匹配排队，停止点选，等待牌桌");
        if(page==RoutePage.Unknown&&cycle.CanReadTable)return false;
        tip.Hide();
        if(cycle.State!=MatchLoop.Step.Playing)headline.Text=cycle.WaitingText;
        status.Text="自动连打 · "+cycle.WaitingText+"    F8 停止";
        if(!ready||Desktop.GetForegroundWindow()!=target||Desktop.Bounds(target)!=bounds)return true;
        using(var check=Desktop.Capture(bounds)){
            if(!cycle.Verified(page,RouteReader.Read(check))){
                cycle.Debounce();TraceEvent("连打","页面变化，取消点击 "+page);return true;
            }
            var area=RouteReader.Target(page,check.Size);
            if(HotkeyPending())return true;
            string reason;
            if(!Desktop.Click(target,bounds,area,out reason)){
                TraceEvent("点击失败","连打 "+page+" "+reason);status.Text=reason;return true;
            }
            cycle.Sent(page,DateTime.UtcNow);
            if(page==RoutePage.Lobby)ClearMatch("自动连打 · 已完成 "+cycle.Completed+" 场");
            TraceEvent("连打","已点击 "+page+" "+BoundsText(area)+" · "+cycle.WaitingText);
            status.Text="自动连打 · "+cycle.WaitingText+"    F8 停止";
        }
        return true;
    }
    bool OnTable(Frame f){
        if(f.Replay){Stop("检测到牌谱回放，自动连打已停止。");return false;}
        // A yellow button alone is insufficient to end a match.
        if(f.Buttons.Any(h=>h.Kind==Command.Finish)){
            status.Text="连打 · 等待终局和确认同时出现    F8 停止";return false;
        }
        bool playing=cycle.State==MatchLoop.Step.Playing;
        if(!cycle.Enter(f)){status.Text="自动连打 · "+cycle.WaitingText+"    F8 停止";return false;}
        if(!playing)TraceEvent("连打","识别到牌桌，自动打本场 第"+(cycle.Completed+1)+"场");
        return true;
    }
}
}
