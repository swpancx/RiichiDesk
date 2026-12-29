using System;
using System.Linq;
using System.Collections.Generic;
using RiichiDesk.SL;

namespace RiichiDesk {
public partial class Frame {
    // Position and identity stay paired with PastRiver; old highlights are
    // never considered fresh evidence on their own.
    internal RiverTile[] PastPlaces=Array.Empty<RiverTile>();
    internal bool OfferReread;
    internal Frame WithoutPastSlot(int index){
        var copy=(Frame)MemberwiseClone();
        copy.PastRiver=PastRiver.Where((t,i)=>i!=index).ToArray();
        copy.PastPlaces=PastPlaces.Where((t,i)=>i!=index).ToArray();
        return copy;
    }
    internal Frame WithRecoveredOffer(int index){
        return WithoutPastSlot(index).WithOffer(PastPlaces[index]);
    }
    // Use an isolated copy for the response window. Never write inferred tiles to the ledger.
    internal Frame WithOffer(RiverTile t){
        var copy=(Frame)MemberwiseClone();
        copy.Rivers=Rivers.ToList();
        var visible=copy.Rivers.FirstOrDefault(r=>r==t);
        var offered=new RiverTile{Id=t.Id,Seat=t.Seat,Position=t.Position,Highlighted=true,RiichiOffer=t.RiichiOffer};
        if(visible!=null)copy.Rivers[copy.Rivers.IndexOf(visible)]=offered;
        else copy.Rivers.Add(offered);
        return copy;
    }
}
public partial class TablePilot {
    Frame lastResponseView,markedView;
    bool interruptedPanel;
    RiverTile recentDiscard;
    DateTime lastResponseAt,discardAt;
    static bool CallButton(Command k){return k==Command.Chi||k==Command.Pon||k==Command.Kan;}
    static bool CallPanel(Frame f){
        return f.Valid&&f.Waiting&&!f.Replay&&!f.Riichi[0]&&f.Buttons.Any(h=>CallButton(h.Kind))&&
            f.Buttons.Count(h=>h.Kind==Command.Pass)==1&&f.Buttons.All(h=>CallButton(h.Kind)||h.Kind==Command.Pass)&&
            f.Buttons.Select(h=>h.Kind).Distinct().Count()==f.Buttons.Count;
    }
    static bool SameTurn(Frame a,Frame b){
        if(a==null||a.Signature!=b.Signature)return false;
        if(a.SeatWind>=27&&b.SeatWind>=27&&a.SeatWind!=b.SeatWind||
           a.RoundWind>=27&&b.RoundWind>=27&&a.RoundWind!=b.RoundWind)return false;
        if(a.ObservedWall>=0&&b.ObservedWall>=0&&(a.ObservedWall<b.ObservedWall||a.ObservedWall-b.ObservedWall>1))return false;
        return a.Table==null||b.Table==null||a.Table.HandNumber<=0||b.Table.HandNumber<=0||
            a.Table.HandNumber==b.Table.HandNumber;
    }
    static bool EndOfRiver(Frame f,RiverTile t){
        return !f.Rivers.Concat(f.UnreadRiverPlaces).Any(r=>r.Seat==t.Seat&&RiverLedger.LaterPlace(r,t));
    }
    void ClearResponse(){lastResponseView=markedView=null;recentDiscard=null;interruptedPanel=false;}
    static IEnumerable<RiverTile> Places(Frame f){
        return f.Rivers.Concat(f.UnreadRiverPlaces).Concat(f.PastPlaces);
    }
    static bool SameMenu(Frame a,Frame b){
        return CallPanel(b)&&AlignedMenu(a,b);
    }
    static bool AlignedMenu(Frame a,Frame b){
        if(!SameTurn(a,b)||!CallPanel(a)||a.PossiblePrompt||b.PossiblePrompt||
           a.Buttons.Count!=b.Buttons.Count)return false;
        return a.Buttons.All(h=>b.Buttons.Any(k=>h.Kind==k.Kind&&
            h.Area.Contains(k.Area.X+k.Area.Width/2,k.Area.Y+k.Area.Height/2)));
    }
    // Only Observed frames advance time. The independent recapture can check, never train, this state.
    void TrackResponse(Frame f){
        var now=DateTime.UtcNow;
        if(f.Replay||!f.Valid||!f.Waiting||f.Riichi[0]||f.Buttons.Any(h=>h.Kind>Command.Pass)){
            // A low-confidence hand frame must never authorize a click.
            // Keep the earlier evidence through one such frame only when
            // the same button row and physical discard are still visible.
            if(!interruptedPanel&&!f.Valid&&!f.Replay&&f.Waiting&&!f.Riichi[0]&&
                recentDiscard!=null&&recentDiscard.Id>=0&&(now-lastResponseAt).TotalSeconds<=1.6&&
                AlignedMenu(lastResponseView,f)&&f.Row.Count(t=>!t.Accepted)==1&&
                f.Rivers.Count(t=>t.Id==recentDiscard.Id&&RiverLedger.SamePlace(t,recentDiscard))==1&&
                EndOfRiver(f,recentDiscard)&&!f.Rivers.Concat(f.UnreadRiverPlaces).Any(t=>t.Highlighted&&
                    !RiverLedger.SamePlace(t,recentDiscard))&&
                f.Rivers.All(t=>Places(lastResponseView).Any(p=>RiverLedger.SamePlace(t,p)&&(p.Id<0||t.Id==p.Id)))){
                interruptedPanel=true;f.RecordRecovery("手牌单帧待复核");return;
            }
            // A brief low-confidence glyph between a stable waiting hand
            // and a new prompt must not erase the pre-discard position map.
            // Never keep the offer itself, and never advance the clock here.
            if(!f.Valid&&!f.Replay&&f.Waiting&&!f.Riichi[0]&&f.Buttons.Count==0&&
                SameTurn(lastResponseView,f)&&lastResponseView.Buttons.Count==0&&
                (now-lastResponseAt).TotalSeconds<=1.6){
                recentDiscard=null;markedView=null;return;
            }
            ClearResponse();return;
        }
        interruptedPanel=false;
        if(!SameTurn(lastResponseView,f)||(now-lastResponseAt).TotalSeconds>1.6)ClearResponse();
        if(lastResponseView!=null&&CallPanel(lastResponseView)&&(!CallPanel(f)||f.PossiblePrompt||
            !lastResponseView.Buttons.Select(h=>h.Kind).OrderBy(t=>t).SequenceEqual(f.Buttons.Select(h=>h.Kind).OrderBy(t=>t)))){
            recentDiscard=null;markedView=null;
        }
        var marked=f.Rivers.Concat(f.UnreadRiverPlaces).Where(t=>t.Highlighted&&t.Seat!=0).ToArray();
        if(marked.Length!=0){
            bool partial=marked.Length==1&&marked[0].Id<0&&recentDiscard!=null&&recentDiscard.Id>=0&&
                RiverLedger.SamePlace(marked[0],recentDiscard)&&SameMenu(markedView,f);
            if(!partial){
                // Keep the original anchor while animation jitters within a
                // physical slot. Do not let consecutive small drifts walk it.
                bool same=marked.Length==1&&recentDiscard!=null&&recentDiscard.Highlighted&&
                    recentDiscard.Id==marked[0].Id&&RiverLedger.SamePlace(marked[0],recentDiscard)&&
                    SameMenu(markedView,f);
                if(!same)recentDiscard=marked.Length==1?marked[0]:null;
                discardAt=now;
                markedView=marked.Length==1&&marked[0].Id>=0&&CallPanel(f)&&!f.PossiblePrompt?f:null;
            }
        }else if(lastResponseView!=null){
            var prev=Places(lastResponseView).ToList();
            var added=f.Rivers.Concat(f.UnreadRiverPlaces).Where(t=>!prev.Any(p=>RiverLedger.SamePlace(t,p))).ToArray();
            // Reappearing faces already accounted for in the ledger are not new
            // discards. Do not refresh their age or replace the pending offer.
            bool rediscovered=added.Length>0&&lastResponseView.PastRiver.Length>0&&
                lastResponseView.RiverIds.OrderBy(id=>id).SequenceEqual(f.RiverIds.OrderBy(id=>id));
            if(added.Length!=0&&!rediscovered){
                var t=added[0];
                bool clean=added.Length==1&&t.Seat!=0&&(t.Id>=0||CallPanel(f))&&EndOfRiver(f,t)&&
                    prev.Where(p=>p.Id>=0).All(p=>Places(f).Any(r=>RiverLedger.SamePlace(p,r)));
                recentDiscard=clean?t:null;discardAt=now;markedView=null;
            }else if(recentDiscard!=null&&recentDiscard.Id<0&&SameMenu(lastResponseView,f)){
                // A new end slot first appeared during this prompt. A hole
                // already present before the prompt is never a new offer.
                var revealed=f.Rivers.Where(r=>RiverLedger.SamePlace(recentDiscard,r)&&EndOfRiver(f,r)).ToArray();
                if(revealed.Length==1){recentDiscard=revealed[0];discardAt=now;}
            }else if(!CallPanel(f)&&CallPanel(lastResponseView))recentDiscard=null;
        }
        lastResponseView=f;lastResponseAt=now;
    }
    static string OfferId(RiverTile r){return r.Seat+"."+Tiles.Base(r.Id);}
    static string PanelKey(Frame f){
        // Ledger.Project moves a temporarily unreadable tile from Rivers to PastRiver.
        // Canonicalise the full multiset, not its frame-dependent partition.
        return string.Join(",",f.Buttons.Select(h=>h.Kind).OrderBy(k=>k))+"|"+
            string.Join(",",f.RiverIds.OrderBy(id=>id));
    }
    Frame RecoverMarked(Frame f){
        if(recentDiscard==null||!recentDiscard.Highlighted||!SameMenu(markedView,f)||
            PanelKey(markedView)!=PanelKey(f)||f.PastPlaces.Length!=f.PastRiver.Length||
            f.Rivers.Any(t=>RiverLedger.SamePlace(t,recentDiscard))||!EndOfRiver(f,recentDiscard))return null;
        if(!f.UnreadRiverPlaces.Any(t=>RiverLedger.SamePlace(t,recentDiscard))&&
            !f.Rivers.Any(t=>t.Seat==recentDiscard.Seat&&markedView.Rivers.Any(p=>
                p.Id==t.Id&&RiverLedger.SamePlace(p,t))))return null;
        // A blink during independent recapture is admissible only if the
        // ledger contains that exact slot, and no new place appeared.
        if(f.Rivers.Concat(f.UnreadRiverPlaces).Any(t=>!Places(markedView).Any(p=>
            RiverLedger.SamePlace(t,p)&&(p.Id<0||t.Id<0||t.Id==p.Id))))return null;
        var slots=Enumerable.Range(0,f.PastPlaces.Length).Where(i=>f.PastRiver[i]==recentDiscard.Id&&
            f.PastPlaces[i].Id==recentDiscard.Id&&RiverLedger.SamePlace(f.PastPlaces[i],recentDiscard)).ToArray();
        return slots.Length==1?f.WithRecoveredOffer(slots[0]):null;
    }
    // If the glow was never seen (including a reset mid-panel), a pon
    // can only concern a current end, never another pair in our hand.
    // Require a single readable end for ALL opponents. A missing, later
    // or overlapping slot makes this evidence insufficient.
    static RiverTile UniquePonEnd(Frame f){
        if(f.Buttons.Count!=2||!f.Buttons.Any(h=>h.Kind==Command.Pon)||
            f.PastPlaces.Length!=f.PastRiver.Length||f.Known.Max()>4)return null;
        var counts=Tiles.Counts(f.Ids);
        RiverTile match=null;
        for(int seat=1;seat<=3;seat++){
            var places=Places(f).Where(t=>t.Seat==seat).ToArray();
            var ends=f.Rivers.Where(t=>t.Seat==seat&&t.Id>=0&&!t.Position.IsEmpty&&
                places.All(r=>r==t||RiverLedger.LaterPlace(t,r))).ToArray();
            if(ends.Length!=1)return null;
            var end=ends[0];
            if(counts[Tiles.Base(end.Id)]<2)continue;
            if(match!=null)return null;
            match=end;
        }
        return match;
    }
    Prediction ReadResponse(Frame f){
        if(!CallPanel(f)||f.PossiblePrompt)return Prediction.Skip("ui");
        if(policy==null)return Prediction.Skip("model");
        var marked=f.Rivers.Where(t=>t.Seat!=0&&t.Highlighted).ToArray();
        var incomplete=f.UnreadRiverPlaces.Where(t=>t.Seat!=0&&t.Highlighted).ToArray();
        if(marked.Length+incomplete.Length>1)return Prediction.Skip("offer_conflict");
        RiverTile target=marked.FirstOrDefault();
        Frame recovered=null;
        if(target==null&&recentDiscard!=null&&recentDiscard.Id>=0&&SameTurn(lastResponseView,f)&&
                (incomplete.Length==0||RiverLedger.SamePlace(incomplete[0],recentDiscard))&&
                (DateTime.UtcNow-discardAt).TotalSeconds<=1.8){
            var same=f.Rivers.Where(t=>t.Id==recentDiscard.Id&&RiverLedger.SamePlace(t,recentDiscard)&&EndOfRiver(f,t)).ToArray();
            if(same.Length==1)target=same[0];
            else if((recovered=RecoverMarked(f))!=null)target=recentDiscard;
        }
        bool byEnds=false;
        if(target==null&&incomplete.Length==0&&recentDiscard==null&&
            !f.Rivers.Concat(f.UnreadRiverPlaces).Any(t=>t.Highlighted)){
            target=UniquePonEnd(f);byEnds=target!=null;
        }
        if(target!=null){
            var result=Decide.Run(policy,strategy,recovered??(target.Highlighted?f:f.WithOffer(target)),Window.Response);
            var anchor=recentDiscard!=null&&recentDiscard.Id==target.Id&&RiverLedger.SamePlace(recentDiscard,target)
                ?recentDiscard:target;
            result.offerKey=PanelKey(f)+"|"+OfferId(target)+"@"+anchor.Position.X+"."+anchor.Position.Y;
            result.evidence=(byEnds?"三家河尾唯一可碰":recovered!=null?"同位置高亮复核":target.Highlighted?"来牌高亮":"牌河新增")+" "+Tiles.Name(target.Id);
            return result;
        }
        // An outline supplies a seat and a slot, even when the glyph is
        // unreadable. Keep this same constraint through a blink in the glow.
        var unresolved=incomplete.FirstOrDefault();
        if(unresolved==null&&recentDiscard!=null&&recentDiscard.Id<0&&SameMenu(lastResponseView,f)){
            var same=f.UnreadRiverPlaces.Where(t=>RiverLedger.SamePlace(t,recentDiscard)).ToArray();
            if(same.Length==1)unresolved=same[0];
        }
        if(unresolved!=null){
            if(f.Rivers.Any(t=>RiverLedger.SamePlace(t,unresolved))){
                f.RecordRecovery("来牌位置重叠");return Prediction.Skip("offer");
            }
            var matches=Enumerable.Range(0,f.PastPlaces.Length)
                .Where(i=>RiverLedger.SamePlace(f.PastPlaces[i],unresolved)).ToArray();
            if(matches.Length!=0){
                // A discard can be logged just before its gold outline hides
                // the face. Replace that one slot in each hypothetical hand,
                // never add a second copy or assume the old tile was right.
                bool blink=recentDiscard!=null&&recentDiscard.Highlighted&&recentDiscard.Id<0&&
                    RiverLedger.SamePlace(recentDiscard,unresolved)&&SameMenu(lastResponseView,f)&&
                    (DateTime.UtcNow-discardAt).TotalSeconds<=1.8;
                int i=matches[0];
                f.RecordRecovery("来牌同格"+unresolved.Seat+"@"+unresolved.Position.X+"."+unresolved.Position.Y+
                    "旧读["+string.Join(",",matches.Select(k=>f.PastPlaces[k].Id))+"]");
                if(matches.Length!=1||f.PastPlaces.Length!=f.PastRiver.Length||
                   f.PastRiver[i]!=f.PastPlaces[i].Id||(!unresolved.Highlighted&&!blink)||
                   f.UnreadRiverPlaces.Count(t=>RiverLedger.SamePlace(t,unresolved))!=1||
                   !EndOfRiver(f,unresolved)||f.PastPlaces.Any(t=>t.Seat==unresolved.Seat&&RiverLedger.LaterPlace(t,unresolved))||
                   f.Known.Max()>4)return Prediction.Skip("offer");
                var trial=f.WithoutPastSlot(i);
                var answer=Consensus(trial,unresolved);
                if(answer.head=="A"){
                    answer.offerKey+="|slot="+f.PastRiver[i];
                    answer.evidence="同格复核 · "+answer.evidence;
                }
                return answer;
            }
        }
        return Consensus(f,unresolved);
    }
    // Average seat probabilities only for one unambiguous tile. Different possible
    // tiles must all agree on the action AND the physical hand tiles to use.
    Prediction Consensus(Frame f,RiverTile unresolved){
        if(f.Known.Max()>4)return Prediction.Skip("invalid");
        bool chi=f.Buttons.Any(h=>h.Kind==Command.Chi);
        bool pon=f.Buttons.Any(h=>h.Kind==Command.Pon);
        bool kan=f.Buttons.Any(h=>h.Kind==Command.Kan);
        var counts=Tiles.Counts(f.Ids);
        var keys=new List<string>();
        var hypotheses=new List<Prediction>();
        var identities=new HashSet<int>();
        double elapsed=0;
        for(int tile=0;tile<34;tile++){
            if(pon&&counts[tile]<2||kan&&counts[tile]!=3||chi&&tile>=27)continue;
            for(int seat=1;seat<=(chi?1:3);seat++){
                if(unresolved!=null&&unresolved.Seat!=seat)continue;
                var same=unresolved==null?f.Rivers.FirstOrDefault(r=>r.Seat==seat&&Tiles.Base(r.Id)==tile&&EndOfRiver(f,r)):null;
                if(same==null&&f.Known[tile]>=4)continue;
                var offer=same??new RiverTile{Seat=seat,Id=tile};
                var trial=f.WithOffer(offer);
                var answer=Decide.Run(policy,strategy,trial,Window.Response);
                if(answer.head=="skip"){
                    if(answer.reason=="no_call"||answer.reason=="ui")continue;
                    return answer;
                }
                if(answer.head!="A"||answer.rank.Length==0)return Prediction.Skip("invalid");
                hypotheses.Add(answer);identities.Add(tile);
                keys.Add(OfferId(offer));elapsed+=answer.ms;
            }
        }
        if(hypotheses.Count==0){f.RecordRecovery("未找到合法来牌");return Prediction.Skip("offer");}
        Func<Prediction> split=()=>{
            var r=Prediction.Skip("offer_split");
            r.evidence="分歧["+string.Join(",",hypotheses.Select((h,i)=>keys[i]+"="+h.Action(h.rank[0])))+"]";
            return r;
        };
        var common=hypotheses[0];
        if(identities.Count==1){
            if(hypotheses.Any(h=>!h.rank.OrderBy(i=>i).SequenceEqual(common.rank.OrderBy(i=>i))))
                return split();
            var scores=common.rank.ToDictionary(i=>i,i=>hypotheses.Average(h=>h.probability[Array.IndexOf(h.rank,i)]));
            common.rank=common.rank.OrderByDescending(i=>scores[i]).ThenBy(i=>i).ToArray();
            common.probability=common.rank.Select(i=>scores[i]).ToArray();
            common.evidence="唯一来牌 "+Tiles.Name(identities.Single())+(keys.Count>1?" · 按可能座位平均":"");
        }else{
            int first=common.rank[0];
            if(hypotheses.Any(h=>h.rank[0]!=first||first!=0&&
               !h.candidates.Single(c=>c[0]==first).SequenceEqual(common.candidates.Single(c=>c[0]==first))))
                return split();
            common.evidence=identities.Count+" 种来牌判断一致";
            common.probability=new double[0];
        }
        common.offerKey=PanelKey(f)+"|"+string.Join(",",keys);
        if(unresolved!=null){
            var anchor=recentDiscard!=null&&recentDiscard.Id<0&&RiverLedger.SamePlace(recentDiscard,unresolved)
                ?recentDiscard:unresolved;
            common.offerKey+="@"+anchor.Position.X+"."+anchor.Position.Y;
            common.evidence="已定位舍牌 · "+common.evidence;
        }
        common.ms=elapsed;
        return common;
    }
}
}
