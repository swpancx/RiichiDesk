using System;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Frame {
    // These slots have clear suit evidence, not a confirmed tile identity.
    // They must stay unread for counting and for the model's input.
    internal List<RiverTile> NotPon=new List<RiverTile>();
    // Never added to Rivers. Only usable when two earlier whole-board
    // observations prove this was the single appended end.
    internal List<RiverTile> FaintPon=new List<RiverTile>();
    internal bool PonOnly {get{return Buttons.Count==2&&Buttons.Any(h=>h.Kind==Command.Pon)&&
        Buttons.Any(h=>h.Kind==Command.Pass);}}
}

public partial class TablePilot {
    sealed class EndView {
        internal Frame Table;
        internal RiverTile[] Ends;
        internal DateTime At;
    }
    readonly List<EndView> beforePon=new List<EndView>();
    RiverTile[] ponAnchors;
    void ClearPonHistory(){beforePon.Clear();ponAnchors=null;}

    // Snapshot only when writing a log entry. No screenshot or player data.
    internal string PonTrace(Frame f){
        if(!f.PonOnly)return "";
        string recent=recentDiscard==null?"无":OfferId(recentDiscard)+(recentDiscard.Highlighted?"*":"")+
            "@"+recentDiscard.Position.X+"."+recentDiscard.Position.Y+
            ((DateTime.UtcNow-discardAt).TotalSeconds>1.8?"过期":"有效");
        var history=beforePon.Select(v=>string.Join(",",v.Ends.Select(t=>OfferId(t)+"@"+
            t.Position.X+"."+t.Position.Y))).Distinct().Take(3);
        var past=f.PastPlaces.Where(t=>t.Seat!=0&&EndOfRiver(f,t)).Take(4);
        return " 最近来牌="+recent+" 提示前河尾="+beforePon.Count+"["+string.Join("|",history)+
            "] 旧河末端="+string.Join(",",past.Select(t=>OfferId(t)+"@"+t.Position.X+"."+t.Position.Y));
    }

    static RiverTile[] VisibleEnds(Frame f){
        var result=new RiverTile[3];
        for(int seat=1;seat<=3;seat++){
            var current=f.Rivers.Concat(f.UnreadRiverPlaces).Where(r=>r.Seat==seat).ToArray();
            var ends=current.Where(t=>!t.Position.IsEmpty&&current.All(r=>r==t||RiverLedger.LaterPlace(t,r))).ToArray();
            if(ends.Length!=1)return null;
            result[seat-1]=ends[0];
        }
        return result;
    }
    // Freeze observations taken BEFORE the buttons appeared. Re-reading
    // the same prompt cannot turn a new unread slot into an old one.
    void TrackPonHistory(Frame f,DateTime now){
        if(f.PossiblePrompt||f.Buttons.Count!=0&&!f.PonOnly){ClearPonHistory();return;}
        if(lastResponseView!=null&&lastResponseView.Buttons.Count!=0&&!SameMenu(lastResponseView,f))
            ClearPonHistory();
        if(f.PonOnly&&ponAnchors!=null){
            if(beforePon.Count>0&&!SameTurn(beforePon.Last().Table,f))beforePon.Clear();
            return;
        }
        beforePon.RemoveAll(v=>(now-v.At).TotalSeconds>2.8||!SameTurn(v.Table,f));
        var ends=VisibleEnds(f);
        if(f.PonOnly){ponAnchors=ends;return;}
        if(ends==null)return;
        if(beforePon.Count==12)beforePon.RemoveAt(0);
        beforePon.Add(new EndView{Table=f,Ends=ends,At=now});
    }

    RiverTile AdvancedEnd(Frame f,RiverTile[] ends){
        if(beforePon.Count<2||ponAnchors==null||!SameMenu(lastResponseView,f)||
           !ends.Zip(ponAnchors,RiverLedger.SamePlace).All(ok=>ok))return null;
        // Compare each observation as a whole. All other seats must have
        // kept their end, including any hole. A newly readable old place,
        // a slide backwards or two different advancing seats prove nothing.
        RiverTile chosen=null;
        int votes=0;
        foreach(var prior in beforePon){
            if(!SameTurn(prior.Table,f))continue;
            var changed=ends.Where(t=>!RiverLedger.SamePlace(t,prior.Ends[t.Seat-1])).ToArray();
            if(changed.Length==0)continue;
            if(changed.Length!=1)return null;
            var current=changed[0];var old=prior.Ends[current.Seat-1];
            if(!RiverLedger.LaterPlace(current,old)||Places(prior.Table).Any(r=>RiverLedger.SamePlace(r,current))||
                !Places(f).Any(r=>RiverLedger.SamePlace(r,old)))return null;
            if(chosen!=null&&chosen.Seat!=current.Seat)return null;
            chosen=current;votes++;
        }
        if(votes<2)return null;
        f.RecordRecovery("河尾前后对照"+chosen.Seat+"x"+votes);
        return chosen;
    }

    RiverTile UniquePonEnd(Frame f,out string evidence){
        evidence=null;
        if(!f.PonOnly||f.PastPlaces.Length!=f.PastRiver.Length||f.Known.Max()>4)return null;
        var ends=VisibleEnds(f);
        if(ends==null){f.RecordRecovery("碰牌河尾缺失或重叠");return null;}
        var counts=Tiles.Counts(f.Ids);
        var advanced=AdvancedEnd(f,ends);
        var candidates=new List<RiverTile>();
        foreach(var end in ends){
            if(advanced!=null&&end!=advanced)continue;
            if(f.PastPlaces.Any(r=>r.Seat==end.Seat&&RiverLedger.LaterPlace(r,end))){
                f.RecordRecovery("旧河位置在后"+end.Seat);return null;
            }
            if(end.Id<0){
                if(advanced==end&&!f.PastPlaces.Any(t=>RiverLedger.SamePlace(t,end))){
                    var hints=f.FaintPon.Where(t=>RiverLedger.SamePlace(t,end)).ToList();
                    if(hints.Count==1&&counts[hints[0].Id]>=2&&f.Known[hints[0].Id]<4){
                        candidates.Add(hints[0]);f.RecordRecovery("新增位置四次同读"+end.Seat+"."+hints[0].Id);
                        continue;
                    }
                }
                if(advanced==null&&f.NotPon.Any(r=>RiverLedger.SamePlace(r,end)))continue;
                f.RecordRecovery("碰牌河尾待确认"+end.Seat);return null;
            }
            if(counts[Tiles.Base(end.Id)]>=2)candidates.Add(end);
        }
        if(candidates.Count!=1){
            f.RecordRecovery("可碰河尾数"+candidates.Count);return null;
        }
        var match=candidates[0];
        if(recentDiscard!=null){
            // An unmarked position that has fallen behind the end or
            // disappeared is not a permanent veto. Never override a
            // competing new end or a changed face in the same slot.
            if((DateTime.UtcNow-discardAt).TotalSeconds<=1.8&&ends.Any(t=>RiverLedger.SamePlace(t,recentDiscard)&&
                (!RiverLedger.SamePlace(t,match)||recentDiscard.Id>=0&&match.Id!=recentDiscard.Id))){
                f.RecordRecovery("近期河尾读数变化"+OfferId(recentDiscard));return null;
            }
            f.RecordRecovery("复核无高亮记录"+OfferId(recentDiscard));
        }
        evidence=advanced!=null?"新增河尾复核":ends.Any(t=>t.Id<0)?"河尾花色复核":"三家河尾唯一可碰";
        return match;
    }
}
}
