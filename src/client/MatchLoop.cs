using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace RiichiDesk {
// No timers, capture or input in this class. Replays use the same transitions as Desk.
public sealed class MatchLoop {
    public enum Step { Off, Detecting, Rooms, Modes, Joining, Queued, Playing, Result, AfterPopup, Returning }
    public Step State {get;private set;}
    public int Completed {get;private set;}
    public bool Active {get{return State!=Step.Off;}}
    RoutePage candidate;
    bool stable;
    const int PopupLimit=3;
    public int PopupAttempts {get;private set;}
    public DateTime LastPopup {get;private set;}
    bool popupBlocked;
    DateTime due,retryAt,firstSeen,lastSeen;
    public void Debounce(){candidate=RoutePage.Unknown;stable=false;}
    void ResetPopup(){PopupAttempts=0;popupBlocked=false;retryAt=LastPopup=DateTime.MinValue;}
    public void Start(){Completed=0;State=Step.Detecting;due=DateTime.MinValue;ResetPopup();Debounce();}
    public void Stop(){State=Step.Off;ResetPopup();Debounce();}
    public bool CanReadTable {get{return State==Step.Detecting||State==Step.Playing||State==Step.Joining||State==Step.Queued;}}
    public bool Enter(Frame f){
        if(!Active||!CanReadTable||f.Replay)return false;
        if(State==Step.Playing)return true;
        if(f.Buttons.Any(h=>h.Kind==Command.Finish||h.Kind==Command.Ended))return false;
        // Round and reconnect dialogs have their own button templates and
        // still go through the pilot's fresh-frame verification.
        bool dialog=State==Step.Detecting&&!f.PossiblePrompt&&f.Buttons.Count==1&&
            (f.Buttons[0].Kind==Command.Round||f.Buttons[0].Kind==Command.Resume&&f.Buttons[0].Error<40);
        if(!dialog&&(!f.Valid||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Resume)))return false;
        State=Step.Playing;Debounce();return true;
    }
    bool Permitted(RoutePage p){
        bool start=State==Step.Detecting;
        switch(p){
            case RoutePage.Lobby:return start||State==Step.Rooms||State==Step.Returning||State==Step.Result||State==Step.AfterPopup;
            case RoutePage.Ranked:return start||State==Step.Rooms||State==Step.Modes;
            case RoutePage.Gold:return start||State==Step.Modes||State==Step.Joining;
            case RoutePage.RankResult:return start||State==Step.Playing||State==Step.Result||State==Step.AfterPopup;
            case RoutePage.RewardPopup:return PopupAttempts<PopupLimit&&
                (start||State==Step.Playing||State==Step.Result||State==Step.Returning||State==Step.AfterPopup);
            case RoutePage.Rewards:return start||State==Step.Playing||State==Step.Result||State==Step.AfterPopup||State==Step.Returning;
            default:return false;
        }
    }
    public bool Observe(RoutePage p,DateTime now){
        if(p==RoutePage.Waiting&&(State==Step.Detecting||State==Step.Joining||State==Step.Modes))State=Step.Queued;
        bool popup=p==RoutePage.RewardPopup;
        popupBlocked=popup&&PopupAttempts>=PopupLimit&&now>=due;
        // The longer retry delay applies only to the overlay. A genuine
        // confirmation or lobby page can progress on the normal schedule.
        if(!Permitted(p)||now<due||popup&&now<retryAt){Debounce();return false;}
        if(candidate!=p||popup&&(now<lastSeen||(now-lastSeen).TotalMilliseconds>600)){
            candidate=p;stable=false;firstSeen=lastSeen=now;return false;
        }
        lastSeen=now;
        // The text and frame can appear before the fade-in accepts clicks.
        if(popup&&(now-firstSeen).TotalMilliseconds<700)return false;
        stable=true;return true;
    }
    public bool Verified(RoutePage prior,RoutePage fresh){return stable&&prior==candidate&&prior==fresh&&Permitted(fresh);}
    public void Sent(RoutePage p,DateTime now){
        if(!Verified(p,p))return;
        Debounce();
        due=now.AddMilliseconds(p==RoutePage.Gold?4300:1050);
        switch(p){
            case RoutePage.Lobby:
                if(State==Step.Returning||State==Step.Result||State==Step.AfterPopup)Completed++;
                ResetPopup();State=Step.Rooms;break;
            case RoutePage.Ranked:State=Step.Modes;break;
            case RoutePage.Gold:State=Step.Joining;break;
            case RoutePage.RankResult:State=Step.Result;break;
            case RoutePage.RewardPopup:
                // A sent click is not evidence that the overlay closed.
                PopupAttempts++;LastPopup=now;
                retryAt=now.AddSeconds(PopupAttempts==1?2:4);
                State=Step.AfterPopup;break;
            case RoutePage.Rewards:State=Step.Returning;break;
        }
    }
    public static string PageText(RoutePage p){
        switch(p){
            case RoutePage.Lobby:return "大厅 · 段位场";
            case RoutePage.Ranked:return "段位场 · 金之间";
            case RoutePage.Gold:return "金之间 · 四人南";
            case RoutePage.Waiting:return "匹配中";
            case RoutePage.RankResult:return "段位结算 · 确认";
            case RoutePage.RewardPopup:return "获得奖励 · 点击空白处";
            case RoutePage.Rewards:return "终局奖励 · 确认";
            default:return "等待画面稳定";
        }
    }
    public string WaitingText {
        get{
            if(popupBlocked)return "奖励弹层仍在，已停止重试，请手动关闭弹层";
            if(candidate==RoutePage.RewardPopup&&PopupAttempts>0)return "正在复核奖励弹层，准备重试";
            if(candidate!=RoutePage.Unknown)return "正在核对"+PageText(candidate);
            switch(State){
                case Step.Detecting:return "正在识别当前阶段";
                case Step.Rooms:return "等待段位场「金之间」";
                case Step.Modes:return "等待金之间「四人南」";
                case Step.Joining:case Step.Queued:return "金之间 · 四人南匹配中，等待牌桌";
                case Step.Result:case Step.AfterPopup:return "等待终局奖励确认";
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
    DateTime nextRewardLog;
    bool rewardFocusLost;
    void RewardFocus(bool foreground){
        bool lost=!foreground;
        if(cycle.State!=MatchLoop.Step.AfterPopup||rewardFocusLost==lost)return;
        rewardFocusLost=lost;
        TraceEvent("连打",foreground?"奖励等待 · 已回到前台，重新核对":"奖励等待 · 已切到后台，暂停操作");
    }
    void ClearMatch(string text){
        tip.Hide();pilot.Reset();scenes.Reset();rivers.Reset();vision.ClearBoardCache();
        lastKey=shownSL=watchKey=recentOffer="";wasPanel=false;
        ShowFrame(new Frame(),text,null);
        headline.Text="自动连打 · 第 "+(cycle.Completed+1)+" 场";
        detail.Text="段位场   ›   金之间   ›   四人南       保持雀魂在前台，按 F8 停止。";
    }
    bool RouteFrame(Bitmap b,Rectangle bounds){
        RewardFocus(true);
        string evidence;
        var page=RouteReader.ReadRoute(b,out evidence);
        var before=cycle.State;
        DateTime now=DateTime.UtcNow;
        bool ready=cycle.Observe(page,now);
        if(before==MatchLoop.Step.AfterPopup&&now>=nextRewardLog){
            TraceEvent("连打","奖励等待 已发出="+cycle.PopupAttempts+" 距上次点击="+
                (int)(now-cycle.LastPopup).TotalSeconds+"秒 页面="+page+" "+evidence+" "+cycle.WaitingText);
            nextRewardLog=now.AddSeconds(60);
        }
        if(before!=cycle.State)TraceEvent("连打","已匹配排队，停止点选，等待牌桌");
        if(page==RoutePage.Unknown&&cycle.CanReadTable)return false;
        tip.Hide();
        if(cycle.State!=MatchLoop.Step.Playing||page!=RoutePage.Unknown)headline.Text=cycle.WaitingText;
        status.Text="自动连打 · "+cycle.WaitingText+"    F8 停止";
        if(!ready)return true;
        if(Desktop.GetForegroundWindow()!=target||Desktop.Bounds(target)!=bounds){cycle.Debounce();return true;}
        using(var check=Desktop.Capture(bounds)){
            if(!cycle.Verified(page,RouteReader.Read(check))){
                cycle.Debounce();TraceEvent("连打","页面变化，取消点击 "+page);return true;
            }
            var area=RouteReader.Target(page,check.Size);
            if(HotkeyPending())return true;
            string reason;
            if(!Desktop.Click(target,bounds,area,out reason)){
                cycle.Debounce();
                TraceEvent("点击失败","连打 "+page+" "+reason);status.Text=reason;return true;
            }
            cycle.Sent(page,DateTime.UtcNow);
            if(page==RoutePage.RewardPopup){
                rewardFocusLost=false;
                nextRewardLog=cycle.LastPopup.AddSeconds(2);
            }
            if(page==RoutePage.Lobby)ClearMatch("自动连打 · 已完成 "+cycle.Completed+" 场");
            string attempt=page==RoutePage.RewardPopup?" 第"+cycle.PopupAttempts+"次":"";
            TraceEvent("连打","已点击 "+MatchLoop.PageText(page)+attempt+" "+BoundsText(area)+" · "+cycle.WaitingText);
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
