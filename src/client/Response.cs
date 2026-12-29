using System;
using System.Linq;
using System.Collections.Generic;
using RiichiDesk.SL;

namespace RiichiDesk {
public partial class Frame {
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
    Frame lastResponseView;
    RiverTile recentDiscard;
    DateTime lastResponseAt,discardAt;
    static bool CallButton(Command k){return k==Command.Chi||k==Command.Pon||k==Command.Kan;}
    static bool CallPanel(Frame f){
        return f.Valid&&f.Waiting&&!f.Replay&&!f.Riichi[0]&&f.Buttons.Any(h=>CallButton(h.Kind))&&
            f.Buttons.Count(h=>h.Kind==Command.Pass)==1&&f.Buttons.All(h=>CallButton(h.Kind)||h.Kind==Command.Pass)&&
            f.Buttons.Select(h=>h.Kind).Distinct().Count()==f.Buttons.Count;
    }
    static bool SameTurn(Frame a,Frame b){
        if(a==null||a.Signature!=b.Signature||a.SeatWind!=b.SeatWind||a.RoundWind!=b.RoundWind)return false;
        if(a.ObservedWall>=0&&b.ObservedWall>=0&&(a.ObservedWall<b.ObservedWall||a.ObservedWall-b.ObservedWall>1))return false;
        return a.Table==null||b.Table==null||a.Table.HandNumber==b.Table.HandNumber;
    }
    static bool EndOfRiver(Frame f,RiverTile t){
        return !f.Rivers.Concat(f.UnreadRiverPlaces).Any(r=>r.Seat==t.Seat&&RiverLedger.LaterPlace(r,t));
    }
    void ClearResponse(){lastResponseView=null;recentDiscard=null;}
    // Only Observed frames advance time. The independent recapture can check, never train, this state.
    void TrackResponse(Frame f){
        var now=DateTime.UtcNow;
        if(f.Replay||!f.Valid||!f.Waiting||f.Riichi[0]||f.Buttons.Any(h=>h.Kind>Command.Pass)){
            ClearResponse();return;
        }
        if(!SameTurn(lastResponseView,f)||(now-lastResponseAt).TotalSeconds>1.6)ClearResponse();
        var marked=f.Rivers.Where(t=>t.Highlighted&&t.Seat!=0).ToArray();
        if(marked.Length!=0){
            recentDiscard=marked.Length==1?marked[0]:null;discardAt=now;
        }else if(lastResponseView!=null){
            var prev=lastResponseView.Rivers.Concat(lastResponseView.UnreadRiverPlaces).ToList();
            var added=f.Rivers.Concat(f.UnreadRiverPlaces).Where(t=>!prev.Any(p=>RiverLedger.SamePlace(t,p))).ToArray();
            // Reappearing faces already accounted for in the ledger are not new
            // discards. Do not refresh their age or replace the pending offer.
            bool rediscovered=added.Length>0&&lastResponseView.PastRiver.Length>0&&
                lastResponseView.RiverIds.OrderBy(id=>id).SequenceEqual(f.RiverIds.OrderBy(id=>id));
            if(added.Length!=0&&!rediscovered){
                var t=added[0];
                bool clean=added.Length==1&&t.Seat!=0&&t.Id>=0&&EndOfRiver(f,t)&&
                    prev.All(p=>f.Rivers.Concat(f.UnreadRiverPlaces).Any(r=>RiverLedger.SamePlace(p,r)));
                recentDiscard=clean?t:null;discardAt=now;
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
    Prediction ReadResponse(Frame f){
        if(!CallPanel(f)||f.PossiblePrompt)return Prediction.Skip("ui");
        if(policy==null)return Prediction.Skip("model");
        var marked=f.Rivers.Where(t=>t.Seat!=0&&t.Highlighted).ToArray();
        if(marked.Length>1)return Prediction.Skip("offer_conflict");
        RiverTile target=marked.FirstOrDefault();
        if(target==null&&recentDiscard!=null&&SameTurn(lastResponseView,f)&&
                (DateTime.UtcNow-discardAt).TotalSeconds<=1.8){
            var same=f.Rivers.Where(t=>t.Id==recentDiscard.Id&&RiverLedger.SamePlace(t,recentDiscard)&&EndOfRiver(f,t)).ToArray();
            if(same.Length==1)target=same[0];
        }
        if(target!=null){
            var result=Decide.Run(policy,strategy,target.Highlighted?f:f.WithOffer(target),Window.Response);
            result.offerKey=PanelKey(f)+"|"+OfferId(target);
            result.evidence=(target.Highlighted?"来牌高亮":"牌河新增")+" "+Tiles.Name(target.Id);
            return result;
        }
        return Consensus(f);
    }
    // Average seat probabilities only for one unambiguous tile. Different possible
    // tiles must all agree on the action AND the physical hand tiles to use.
    Prediction Consensus(Frame f){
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
                var same=f.Rivers.FirstOrDefault(r=>r.Seat==seat&&Tiles.Base(r.Id)==tile&&EndOfRiver(f,r));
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
        if(hypotheses.Count==0)return Prediction.Skip("offer");
        var common=hypotheses[0];
        if(identities.Count==1){
            if(hypotheses.Any(h=>!h.rank.OrderBy(i=>i).SequenceEqual(common.rank.OrderBy(i=>i))))
                return Prediction.Skip("offer_split");
            var scores=common.rank.ToDictionary(i=>i,i=>hypotheses.Average(h=>h.probability[Array.IndexOf(h.rank,i)]));
            common.rank=common.rank.OrderByDescending(i=>scores[i]).ThenBy(i=>i).ToArray();
            common.probability=common.rank.Select(i=>scores[i]).ToArray();
            common.evidence="唯一来牌 "+Tiles.Name(identities.Single())+(keys.Count>1?" · 按可能座位平均":"");
        }else{
            int first=common.rank[0];
            if(hypotheses.Any(h=>h.rank[0]!=first||first!=0&&
               !h.candidates.Single(c=>c[0]==first).SequenceEqual(common.candidates.Single(c=>c[0]==first))))
                return Prediction.Skip("offer_split");
            common.evidence=identities.Count+" 种来牌判断一致";
            common.probability=new double[0];
        }
        common.offerKey=PanelKey(f)+"|"+string.Join(",",keys);
        common.ms=elapsed;
        return common;
    }
}
}
