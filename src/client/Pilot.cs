using System;
using System.Linq;
using RiichiDesk.SL;
using System.Drawing;
using System.Collections.Generic;

namespace RiichiDesk {
public class Move {
    public Command Kind;public Rectangle Area;public string State;public int Index=-1;
    public bool Retry; internal int[] SLPair; internal bool SLPass;
    internal int CalledId=-1;
    internal string ResponseKey="",DrawReview="";
    internal RiverTile ReviewedPlace;
    internal bool NeedsConfirmation;
    public string Key {get{return Kind+"|"+Index+"|"+State+(SLPair==null?"":"|"+string.Join(",",SLPair))+"|"+ResponseKey+(DrawReview==""?"":"|"+DrawReview);}}
}
public partial class TablePilot {
    RiverTile stableReview;
    static bool SameReview(RiverTile a,RiverTile b){
        return a==null?b==null:b!=null&&a.Id==b.Id&&RiverLedger.SamePlace(a,b);
    }
    readonly Strategy strategy;
    Frame beforeCall,riichiHand,lastWaiting,orphanOpening,pendingDeal;
    int observedOpen;
    bool tableSeen,discardLocked,declared,won;
    bool autoWinSent,autoWinConfirmed;
    int[] previousAutoHand;
    public string AutoWinStatus {get{return autoWinConfirmed?"自动和牌已亮起":autoWinSent?"请确认左侧「和」已亮起":"";}}
    void ResetAutoWin(){autoWinSent=autoWinConfirmed=false;previousAutoHand=null;}
    static bool EarlyTable(Frame f){
        return f.Valid&&!f.Replay&&f.Open==0&&f.EstimatedWall>=62&&f.EstimatedWall<=70
            &&f.Rivers.Count+f.PastRiver.Length<=7;
    }
    string chosenPair="";DateTime pairRetryAt;bool pairRetried;int pairObservations;
    string passedReachHand="";
    int[] lastHand=new int[0],commitHand=new int[0];
    DateTime resultTime;
    int[] resultColors;
    int waitFrames,settling;string waitingKey="",lastSent="",stableKey="";int stable;Rectangle stableArea;
    DateTime pendingUntil;Rectangle pendingBounds;
    Move lastOffer;string offerLayout;DateTime retryAfter;bool retried;int missingOfferFrames,lastResponseRiverSize;
    public string Hint {get;private set;}
    public bool NeedsManual {get{return lastOffer!=null&&retried;}}
    public TablePilot(Strategy s){strategy=s;}
    public void Reset(){ClearSL();ResetAutoWin();pendingDeal=null;orphanOpening=null;beforeCall=null;riichiHand=null;declared=false;won=false;tableSeen=false;discardLocked=false;chosenPair="";
        passedReachHand="";lastHand=commitHand=new int[0];resultColors=null;lastWaiting=null;observedOpen=0;lastOffer=null;
        pendingUntil=retryAfter=pairRetryAt=DateTime.MinValue;pendingBounds=stableArea=Rectangle.Empty;
        pairRetried=retried=false;pairObservations=missingOfferFrames=0;offerLayout="";
        waitFrames=stable=settling=0;stableKey=lastSent=waitingKey="";Hint="";}
    public void Moved(){ClearSL();stableKey=chosenPair=passedReachHand="";stable=0;pendingDeal=beforeCall=riichiHand=lastWaiting=null;lastOffer=null;}
    void ProjectOrphans(Frame f){
        if(orphanOpening==null||!f.Valid||f.Replay)return;
        bool same=f.Open==0&&f.SeatWind==orphanOpening.SeatWind&&f.RoundWind==orphanOpening.RoundWind&&
            !orphanOpening.Ids.Where(id=>!Simple(Tiles.Base(id))).Except(f.Ids).Any()&&
            (f.Signature==orphanOpening.Signature||!Strategy.NineTerminalsOpening(f));
        if(!same)orphanOpening=null;
        f.KokushiRoute=same;
    }
    // A dealer can start on 14 tiles without ever showing a waiting hand.
    // Keep the previous round intact during a single unreadable animation.
    bool CheckDeal(Frame f){
        var previous=(declared||won)&&commitHand.Length==34?commitHand:previousAutoHand??lastHand;
        if(previous.Length!=34||!EarlyTable(f)||f.Riichi[0]||f.PossiblePrompt||
           f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||h.Kind==Command.Ended||
                            h.Kind==Command.Tsumo||h.Kind==Command.Ron)||
           Tiles.Counts(f.Ids).Zip(previous,(a,b)=>Math.Max(0,a-b)).Sum()<5){
            pendingDeal=null;
            return true;
        }
        if(!SameTurn(pendingDeal,f)){
            pendingDeal=f;
            stable=0;stableKey="";
            f.RecordRecovery("新局待确认");
            return false;
        }
        f.RecordRecovery("新局已确认[上局立直="+declared+",和牌="+won+",切牌锁="+discardLocked+"]");
        Reset(); // clears transient decisions; leaves the selected SL policy loaded
        return true;
    }
    public void Observe(Frame f){
        if(!CheckDeal(f))return;
        TrackResponse(f);
        if(f.Valid&&(f.Waiting||passForDiscard!=f.Signature))passForDiscard="";
        if(f.Replay||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||h.Kind==Command.Ended)){
            ResetAutoWin();lastOpen=null;beforeCall=null;lastWaiting=null;
        }
        else if(f.Valid&&!f.Replay){
            lastOpen=f.Open>0?f:null;
            previousAutoHand=Tiles.Counts(f.Ids.Concat(f.Meld));
        }
        if(chosenPair!="")pairObservations++;
        ProjectOrphans(f);
        if(f.Valid&&(f.Waiting||passedReachHand!=f.Signature))passedReachHand="";
        if(lastOffer!=null){
            if(f.Buttons.Any(h=>h.Kind==lastOffer.Kind))missingOfferFrames=0;else missingOfferFrames++;
            if(f.Valid&&f.Signature!=lastOffer.State||missingOfferFrames>=3||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish)){
                lastOffer=null;
            }
        }
        if(f.Valid&&!f.Replay){
            if(f.Open!=observedOpen){chosenPair="";discardLocked=false;lastSent="";}observedOpen=f.Open;
            if(beforeCall!=null&&!f.Waiting&&f.Open==beforeCall.Open){beforeCall=null;chosenPair="";}
            if(f.Waiting)lastWaiting=f;
        }
        if(f.Valid&&!f.Replay){tableSeen=true;lastHand=Tiles.Counts(f.Ids);}
        if(DateTime.UtcNow>pendingUntil)beforeCall=null;
        if(riichiHand!=null&&f.Valid&&f.Waiting){riichiHand=null;}
        if(f.Valid&&f.Waiting&&!f.Replay){
            waitFrames=waitingKey==f.Signature?waitFrames+1:1;waitingKey=f.Signature;
            if(waitFrames>=2){
                discardLocked=false;if(lastSent.StartsWith("Discard|"))lastSent="";
                // The user or the client may have made the first cut while the
                // animation obscured it. The old call cannot own the next offer.
                if(beforeCall!=null&&f.Open>beforeCall.Open){
                    beforeCall=null;chosenPair="";pendingSLPair=null;
                }
                if((declared||won)&&commitHand.Length==34&&lastHand.Zip(commitHand,(a,b)=>Math.Max(0,a-b)).Sum()>=4){
                    won=declared=false;beforeCall=riichiHand=null;
                }
            }
        }else waitFrames=0;
        if(f.Buttons.Count==0){if(++settling>=2&&!lastSent.StartsWith("Discard|")){lastSent="";resultColors=null;}}else settling=0;
    }
    public Frame Repair(Bitmap b,Vision vision,Frame f){
        if(f.Replay||f.Valid||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||h.Kind==Command.Ended))return f;
        if(f.Open==0&&f.Row.Count>0&&f.Row.Count<=11&&f.Row.Count%3!=0&&f.Row.All(t=>t.Accepted)){
            var proof=ExpectedGroups(f,b.Size);
            var recovered=vision.CheckExposed(b,f,proof);
            if(recovered!=null)return recovered;
        }
        var prior=beforeCall??lastWaiting;
        if(prior==null)return f;
        if(beforeCall==null&&f.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon)){
            var checkedHand=vision.RepairAfterCall(b,prior,prior.Row.Count);
            if(checkedHand.Valid&&checkedHand.Waiting&&checkedHand.Ids.SequenceEqual(prior.Ids)&&checkedHand.Meld.SequenceEqual(prior.Meld))
                return WithTable(checkedHand,f);
        }
        if(prior.Open>=4)return f;
        if(beforeCall!=null&&(DateTime.UtcNow>pendingUntil||b.Size!=pendingBounds.Size))return f;
        if(beforeCall==null&&f.Row.Count>prior.Row.Count-2)return f;
        foreach(int wanted in new[]{prior.Row.Count-2,prior.Row.Count-3}){
            if(wanted<1)continue;
            var repaired=vision.RepairAfterCall(b,prior,wanted);
            if(!repaired.Valid||repaired.Open!=prior.Open+1)continue;
            return WithTable(repaired,f);
        }
        return f;
    }
    static Frame WithTable(Frame repaired,Frame f){
        repaired.Table=f.Table;repaired.Buttons=f.Buttons;repaired.Rivers=f.Rivers;repaired.OpponentGroups=f.OpponentGroups;repaired.Riichi=f.Riichi;
        repaired.PassedAfterRiichi=f.PassedAfterRiichi;repaired.PastRiver=f.PastRiver;repaired.EarlierDiscards=f.EarlierDiscards;
        repaired.UnreadRiverPlaces=f.UnreadRiverPlaces;
        repaired.ObservedWall=f.ObservedWall;repaired.SeatWind=f.SeatWind;repaired.RoundWind=f.RoundWind;repaired.Indicators=f.Indicators;repaired.FullPanel=f.FullPanel;repaired.FlashDora=f.FlashDora;repaired.PossiblePrompt=f.PossiblePrompt;return repaired;
    }
    static bool Simple(int i){return i<27&&i%9!=0&&i%9!=8;}
    static Move Button(Hit hit,Frame f){return new Move{Kind=hit.Kind,Area=hit.Area,State=f.Valid?f.Signature:"panel"};}
    static Move Tile(Frame f,int index){return new Move{Kind=Command.Discard,Area=f.Row[index].Face,Index=index,State=f.Signature};}
    bool Combination(Bitmap b,Vision vision,Frame f,out Move move){
        move=null;
        var hand=beforeCall??f;
        if(!hand.Valid||!hand.Waiting||hand.Replay||f.Valid&&hand.Open!=f.Open)return false;
        if(f.Pairs==null)f.Pairs=vision.OptionPairs(b);
        var pairs=f.Pairs;
        if(pairs.Count<(beforeCall==null?2:1))return false;
        if(pairs.Any(p=>p.Any(t=>!t.Accepted)||p.GroupBy(t=>t.Id).Any(g=>hand.Ids.Count(id=>id==g.Key)<g.Count()))){
            Hint="吃碰候选牌未读全，请手动选择组合。";return true;
        }
        if(beforeCall==null||pendingSLPair==null||policy==null){
            Hint="未记录本次吃碰的组合，请手动选择。";return true;
        }
        int a=pendingSLPair[0],bId=pendingSLPair[1];
        var selected=pairs.Where(p=>p[0].Id==a&&p[1].Id==bId||p[0].Id==bId&&p[1].Id==a).ToList();
        if(selected.Count!=1){Hint="组合与已选吃碰不符，请手动确认。";return true;}
        var pair=selected[0];
        string state=hand.Signature+"|"+string.Join("/",pairs.Select(p=>p[0].Id+","+p[1].Id))+"|"+pair[0].Id+","+pair[1].Id;
        Hint="建议选择"+Tiles.Name(pair[0].Id)+"、"+Tiles.Name(pair[1].Id);
        if(chosenPair==state&&(pairRetried||pairObservations<4||DateTime.UtcNow<pairRetryAt)){
            if(pairRetried)Hint+="，组合仍在，请手动选择。";return true;
        }
        move=new Move{Kind=Command.Pair,Area=pair[0].Face,State=state,Retry=chosenPair==state};return true;
    }
    public Move PlanAutomatic(Bitmap b,Vision vision,Frame f,bool switchOnly=false){prediction=null;
        Hint="";
        if(pendingDeal!=null){Hint="正在确认新局手牌";return null;}
        // Read the sidebar directly, even when the table analysis was cached.
        if(!autoWinConfirmed&&EarlyTable(f)&&f.Buttons.Count==0&&!f.PossiblePrompt
            &&!won&&!declared&&beforeCall==null&&riichiHand==null&&chosenPair==""){
            Rectangle area;
            var state=AutoWinReader.Read(b,out area);
            if(state==WinSwitch.On)autoWinConfirmed=true;
            if(!autoWinSent&&state==WinSwitch.Off){
                Hint="";
                return new Move{Kind=Command.EnableWin,Area=area,State=f.Signature};
            }
        }
        return switchOnly?null:Plan(b,vision,f);
    }
    public Move Plan(Bitmap b,Vision vision,Frame f){prediction=null;
        Hint="";
        if(pendingDeal!=null){Hint="正在确认新局手牌";return null;}
        if(f.Replay)return null;
        var buttons=f.Buttons;
        if(buttons.Any(h=>h.Kind==Command.Ended))return null;
        var win=buttons.FirstOrDefault(h=>h.Kind==Command.Tsumo||h.Kind==Command.Ron);
        if(win!=null){
            var take=Button(win,f);
            take.Retry=lastOffer!=null&&lastOffer.Key==take.Key&&!retried&&DateTime.UtcNow>=retryAfter;
            return take;
        }
        bool opening=Strategy.NineTerminalsOpening(f);
        ProjectOrphans(f);
        bool orphans=f.Valid&&strategy.PursueOrphans(f);
        if(!won&&!declared&&opening&&strategy.Shanten(Tiles.Counts(f.Ids))>=0){
            var target=buttons.FirstOrDefault(h=>h.Kind==(orphans?Command.Pass:Command.Abort));
            Hint=orphans?"九种九牌，跳过流局，继续国士无双。":"九种九牌，建议流局。";
            if(target!=null){
                var action=Button(target,f);
                action.SLPass=target.Kind==Command.Pass;
                action.Retry=lastOffer!=null&&lastOffer.Key==action.Key&&!retried&&DateTime.UtcNow>=retryAfter;
                return action;
            }
            if(!orphans||buttons.Count!=0||f.PossiblePrompt)return null;
        }
        if(orphans&&(opening||f.KokushiRoute)&&!declared&&!f.Riichi[0]&&buttons.Any(h=>h.Kind==Command.Kan||h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Riichi)){
            var skip=buttons.FirstOrDefault(h=>h.Kind==Command.Pass);
            Hint="保持门清，继续国士无双。";
            if(skip==null||f.PossiblePrompt)return null;
            var action=Button(skip,f);
            action.SLPass=!f.Waiting;
            action.Retry=lastOffer!=null&&lastOffer.Key==action.Key&&!retried&&DateTime.UtcNow>=retryAfter;
            return action;
        }
        Move combo;
        if(!won&&buttons.All(h=>h.Kind==Command.Pass)&&Combination(b,vision,f,out combo))return combo;
        if(f.PossiblePrompt&&buttons.All(h=>h.Kind<=Command.Pass)){
            Hint="还有操作按钮待确认，请手动选择。";return null;
        }
        bool reached=declared||f.Riichi[0];
        if(lastOffer!=null&&lastOffer.ResponseKey==""&&lastOffer.DrawReview==f.DrawReview&&SameReview(lastOffer.ReviewedPlace,f.ReviewedPlace)&&
           !retried&&DateTime.UtcNow>=retryAfter&&f.Signature==lastOffer.State&&
           string.Join(",",buttons.Select(h=>h.Kind).OrderBy(k=>k))==offerLayout){
            var again=buttons.FirstOrDefault(h=>h.Kind==lastOffer.Kind&&lastOffer.Area.Contains(h.Area.X+h.Area.Width/2,h.Area.Y+h.Area.Height/2));
            if(again!=null){
                if(buttons.Any(h=>h.Kind==Command.Riichi)){
                    if(!f.Valid||f.Waiting||reached||f.PossiblePrompt)return null;
                    var reviewed=Suggest(f,Window.Draw);
                    if(reviewed==null||reviewed.Key!=lastOffer.Key)return null;
                    reviewed.Retry=true;return reviewed;
                }
                var retry=Button(again,f);retry.SLPair=lastOffer.SLPair;retry.SLPass=lastOffer.SLPass;retry.Retry=true;
                return retry;
            }
        }
        var resume=buttons.FirstOrDefault(h=>h.Kind==Command.Resume&&h.Error<40);
        if(resume!=null)return Button(resume,f);
        if(!tableSeen&&!f.Valid&&buttons.Count==0)return null;
        foreach(var kind in new[]{Command.Finish,Command.Round}){
            var hit=buttons.FirstOrDefault(h=>h.Kind==kind);
            if(hit!=null){
                if(kind==Command.Round&&resultColors!=null){
                    int changed=PanelColors(b).Zip(resultColors,(x,y)=>Math.Abs(x-y)>24?1:0).Sum();
                    if(changed<12||(DateTime.UtcNow-resultTime).TotalMilliseconds<650)return null;
                }
                var cmd=Button(hit,f);
                if(kind==Command.Round)cmd.State="result"+resultTime.Ticks;
                return cmd;
            }
        }
        if(won)return null;
        if(riichiHand!=null){
            Hint="立直已点，请确认宣言牌。";
            if(buttons.Any(h=>h.Kind==Command.Riichi))return null;
            if(b.Size!=pendingBounds.Size)return null;
            var expected=riichiHand;
            // Non-tenpai discards can turn gray. Verify every slot against the
            // prior hand before requesting a legal declaration from SL.
            var now=new List<HandTile>();
            foreach(var old in expected.Row){
                var tile=vision.At(b,old.Face);
                if(tile==null||tile.Id!=old.Id)return null;
                if(!tile.Accepted&&!(tile.Disabled&&tile.Error<.10&&tile.Margin>.018))return null;
                now.Add(tile);
            }
            return Declaration(expected,f,now);
        }
        if(f.Waiting&&buttons.Any(h=>CallButton(h.Kind))&&f.Valid&&!reached){
            if(!buttons.Any(h=>h.Kind==Command.Pass)){Hint="已读到吃碰，等待确认过牌按钮。";return null;}
            var reply=Suggest(f,Window.Response);
            if(reply==null)return null;
            if(lastOffer!=null&&lastOffer.ResponseKey!=""){
                if(reply.ResponseKey==lastOffer.ResponseKey){
                    if(lastOffer.Key!=reply.Key||!SameReview(lastOffer.ReviewedPlace,reply.ReviewedPlace)||retried||DateTime.UtcNow<retryAfter||
                       !lastOffer.Area.Contains(reply.Area.X+reply.Area.Width/2,reply.Area.Y+reply.Area.Height/2))return null;
                    reply.Retry=true;
                }else if(f.Rivers.Count+f.PastRiver.Length<=lastResponseRiverSize){
                    Hint="已发送响应，等待牌桌更新。";return null;
                }
            }
            return reply;
        }
        if(beforeCall!=null&&(f.Open==beforeCall.Open||!f.Valid)){
            if(buttons.Count>0&&buttons.All(h=>h.Kind==Command.Pass)){Hint="吃碰组合尚未确认，请手动选择。";return null;}
            if(lastOffer!=null||buttons.Count==0){
                if(buttons.Count==0&&DateTime.UtcNow>retryAfter)Hint="等待鸣牌结果。若组合仍在，牌面待确认。";
                return null;
            }
            // A fresh offer can replace the combination chooser after a
            // missed click. Re-evaluate it instead of waiting out the timeout.
            beforeCall=null;
        }
        if(buttons.Count>0){
            if(reached||!f.Valid){Hint="等待确认手牌和操作按钮。";return null;}
            if(!f.Waiting&&passForDiscard==f.Signature){Hint="已跳过，等待操作按钮消失。";return null;}
            return Suggest(f,f.Waiting?Window.Response:Window.Draw);
        }
        if(!f.Valid||f.Waiting||discardLocked)return null;
        // A missing declaration prompt must never silently turn into a normal discard.
        if(!reached&&f.Closed&&!opening&&riichiHand==null&&passedReachHand!=f.Signature&&
           passForDiscard!=f.Signature&&f.MayDeclare&&!f.LateDama&&strategy.Shanten(Tiles.Counts(f.Ids),f.Open)==0){
            Hint="可听牌，未确认立直按钮，请手动确认。";return null;
        }
        if(strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0&&f.Open==0)return null;
        if(reached){
            var draw=f.Row.Last();
            if(declared&&!f.Riichi[0]&&commitHand.Length==34&&
               Tiles.Counts(f.Ids).Zip(commitHand,(a,b)=>Math.Max(0,a-b)).Sum()>=5){
                Hint="手牌与立直时不符，等待确认新局";return null;
            }
            if(f.Row.Count>1&&draw.Face.Left-f.Row[f.Row.Count-2].Face.Right<draw.Face.Width*.12)return null;
            return draw.Disabled?null:Tile(f,f.Row.Count-1);
        }
        var forbidden=new List<TileGroup>();
        if(f.Open>0&&f.Row.Count>=2){
            var last=f.Row.Last().Face;
            if(last.Left-f.Row[f.Row.Count-2].Face.Right<last.Width*.15){
                // Groups are read from right to left, oldest to newest.
                forbidden.Add(f.Groups.Last());
                if(beforeCall!=null){
                    var existing=beforeCall.Groups.ToList();var added=new List<TileGroup>();
                    foreach(var g in f.Groups){
                        var old=existing.FirstOrDefault(o=>o.Ids.SequenceEqual(g.Ids));
                        if(old==null)added.Add(g);else existing.Remove(old);
                    }
                    if(added.Count==1)forbidden=added;
                }
            }
        }
        return CutSL(f,forbidden);
    }
    public static string Recheck(Move initial,Move fresh,bool onlyWin){
        if(initial==null||fresh==null)return "复核时已无动作";
        if(onlyWin&&fresh.Kind!=Command.EnableWin)return "仅允许自动和牌开关";
        if(initial.Key!=fresh.Key)return "手牌、按钮、来牌或模型选择已变化";
        if(!SameReview(initial.ReviewedPlace,fresh.ReviewedPlace))return "复读的牌河位置已变化";
        if(!initial.Area.Contains(fresh.Area.X+fresh.Area.Width/2,fresh.Area.Y+fresh.Area.Height/2))
            return "目标位置已变化";
        return "";
    }
    public bool Ready(Move m,Frame f){return Ready(m,f,false);}
    public bool Ready(Move m,Frame f,bool recapture){
        if(m==null){stable=0;stableKey="";return false;}
        bool same=stableKey==m.Key&&SameReview(stableReview,m.ReviewedPlace)&&stableArea.Contains(m.Area.X+m.Area.Width/2,m.Area.Y+m.Area.Height/2);
        if(!same)stableReview=m.ReviewedPlace;
        stable=same?stable+1:1;stableKey=m.Key;stableArea=m.Area;
        // Give the client's win button time to appear before cutting a
        // structurally complete but possibly yaku-less open hand.
        int required=m.Kind==Command.Discard&&f.Valid&&strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0?5:2;
        if(recapture&&!m.NeedsConfirmation&&m.Kind<=Command.Pass&&f.Buttons.Any(h=>h.Kind==m.Kind&&h.Error<58))required=1;
        return stable>=required&&(m.Key!=lastSent||m.Retry&&(m.Kind==Command.Pair?!pairRetried:!retried));
    }
    static int[] PanelColors(Bitmap b){
        var colors=new List<int>();
        for(int y=2;y<9;y++)for(int x=2;x<14;x++){
            var c=b.GetPixel(b.Width*x/16,b.Height*y/11);colors.Add((c.R*2+c.G*5+c.B)/8);
        }
        return colors.ToArray();
    }
    public void Sent(Move m,Frame f,Bitmap b){
        // Never retry a toggle or change the pending discard / offer state.
        if(m.Kind==Command.EnableWin){autoWinSent=true;stable=0;stableKey="";return;}
        if(m.Retry){if(m.Kind==Command.Pair)pairRetried=true;else retried=true;stable=0;stableKey="";return;}
        lastOffer=null;
        if(f.Valid&&m.Kind<=Command.Pass){
            lastResponseRiverSize=f.Rivers.Count+f.PastRiver.Length;
            lastOffer=m;offerLayout=string.Join(",",f.Buttons.Select(h=>h.Kind).OrderBy(k=>k));
            retryAfter=DateTime.UtcNow.AddMilliseconds(950);retried=false;missingOfferFrames=0;
        }
        if((m.Kind==Command.Pass||m.Kind==Command.Discard)&&Strategy.NineTerminalsOpening(f)&&strategy.PursueOrphans(f))
            orphanOpening=f;
        lastSent=m.Key;stable=0;stableKey="";settling=0;
        pendingBounds=new Rectangle(Point.Empty,b.Size);pendingUntil=DateTime.UtcNow.AddSeconds(12);
        if(m.Kind!=Command.Pair)pendingSLPair=m.SLPair;
        passForDiscard=m.SLPass?f.Signature:"";
        switch(m.Kind){
            case Command.Riichi:riichiHand=f;break;
            case Command.Chi:case Command.Pon:beforeCall=f;pendingCalled=m.CalledId;discardLocked=false;chosenPair="";break;
            case Command.Pair:chosenPair=m.State;pairObservations=0;pairRetryAt=DateTime.UtcNow.AddMilliseconds(950);pairRetried=false;break;
            case Command.Discard:if(riichiHand!=null){declared=true;commitHand=Tiles.Counts(riichiHand.Ids);}riichiHand=null;beforeCall=null;passedReachHand="";discardLocked=true;break;
            case Command.Pass:beforeCall=null;if(f.Buttons.Any(h=>h.Kind==Command.Riichi))passedReachHand=f.Signature;break;
            case Command.Kan:discardLocked=false;break;
            case Command.Ron:case Command.Tsumo:won=true;commitHand=lastHand;break;
            case Command.Round:case Command.Finish:
                ResetAutoWin();
                orphanOpening=null;lastWaiting=null;lastOpen=null;observedOpen=0;
                resultColors=PanelColors(b);resultTime=DateTime.UtcNow;
                beforeCall=riichiHand=null;won=declared=discardLocked=false;passedReachHand="";break;
        }
    }
}
}
