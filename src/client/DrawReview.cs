using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Frame {
    internal string DrawReview="";
    internal bool RankReviewed;
    internal RiverTile ReviewedPlace;
}
public partial class Vision {
    // Side rivers can share a very good match on the bottom 萬 even when
    // the numeral is wrong. Check each face before the ledger sees it.
    // Do not depend on a fifth copy appearing or on an active call.
    internal void RecheckSideRanks(Bitmap image,Frame f){
        if(!f.Valid||f.Replay||f.PastRiver.Length!=0)return;
        Pixels pixels=null;
        var changes=new Dictionary<int,RiverTile>();
        for(int i=0;i<f.Rivers.Count;i++){
            var slot=f.Rivers[i];
            if(slot.NumeralRecovered){
                f.RankReviewed=true;
                f.RecordRecovery("对家数字复核"+slot.Id+"@"+slot.Position.X+"."+slot.Position.Y);
            }
            if(slot.Seat!=1&&slot.Seat!=3||slot.Shape==null||slot.Id<0||slot.Id>=9||
               slot.Shape.Box.Width<1.4*slot.Shape.Box.Height)continue;
            if(pixels==null)pixels=new Pixels(image);
            var alt=ReviewSideTwo(pixels,slot)??ReviewFace(pixels,slot,f,true);
            if(alt!=null)changes.Add(i,alt);
        }
        if(changes.Count==0)return;
        var counts=f.Known;
        foreach(var group in changes.GroupBy(pair=>pair.Value.Id)){
            if(counts[group.Key]+group.Count()>4){
                f.RecordRecovery("侧河数字冲突"+group.Key);continue;
            }
            foreach(var pair in group){
                var old=f.Rivers[pair.Key];var tile=pair.Value;
                if(f.Rivers.Any(t=>t!=old&&RiverLedger.SamePlace(t,old)))continue;
                f.Rivers[pair.Key]=tile;
                f.RankReviewed=true;
                f.RecordRecovery("侧河数字"+tile.Seat+"@"+tile.Position.X+"."+tile.Position.Y+
                    "["+old.Id+"→"+tile.Id+"~"+(int)(tile.Error*1000)+"/"+(int)(tile.Margin*1000)+"]");
            }
        }
    }
    // Reread from this capture before any remembered river is projected.
    // Never change hand identities or remove tiles to satisfy a count.
    internal void RecheckDrawCounts(Bitmap image,Frame f){
        if(f.Replay||f.PossiblePrompt||!f.Valid||f.Riichi[0]||f.PastRiver.Length!=0)return;
        if(f.Waiting){
            // Review an old discard during a live call only with a complete
            // panel. Never re-label the offer itself to balance tile counts.
            if(f.Buttons.Count<2||f.Buttons.Count(h=>h.Kind==Command.Pass)!=1||
               f.Buttons.Any(h=>h.Kind!=Command.Pass&&h.Kind!=Command.Chi&&h.Kind!=Command.Pon&&h.Kind!=Command.Kan)||
               f.Buttons.Select(h=>h.Kind).Distinct().Count()!=f.Buttons.Count||
               f.Rivers.Count(t=>t.Seat!=0&&t.Highlighted)!=1||f.UnreadRiverPlaces.Any(t=>t.Highlighted))return;
        }else if(f.Buttons.Count!=0&&(!f.Closed||f.Buttons.Count!=2||
            !f.Buttons.Any(h=>h.Kind==Command.Riichi)||!f.Buttons.Any(h=>h.Kind==Command.Pass)))return;
        int[] known=f.Known;
        int id=Array.FindIndex(known,n=>n>4);
        if(id<0||known[id]!=5||known.Count(n=>n>4)!=1)return;
        var slots=f.Rivers.Where(t=>Tiles.Base(t.Id)==id).ToArray();
        var hand=f.Row.Where(t=>Tiles.Base(t.Id)==id).ToArray();
        if(slots.Length==0||hand.Length+slots.Length!=5||slots.Any(t=>t.Shape==null||t.Highlighted))return;
        foreach(var tile in hand){
            var seen=At(image,tile.Face);
            if(seen==null||!seen.Accepted||seen.Id!=tile.Id){
                f.RecordRecovery("冲突手牌复读不一致"+id);
                return;
            }
        }
        var pixels=new Pixels(image);
        var candidates=new List<RiverTile>();
        foreach(var slot in slots){
            var read=ReviewFace(pixels,slot,f);
            if(read==null)continue;
            if(known[read.Id]>=4)return;
            candidates.Add(read);
        }
        if(candidates.Count!=1)return;
        var replacement=candidates[0];
        int index=f.Rivers.FindIndex(t=>t.Shape==replacement.Shape);
        if(index<0)return;
        f.Rivers[index]=replacement;
        f.ReviewedPlace=replacement;
        f.DrawReview=id+">"+replacement.Id+"@"+replacement.Seat;
        f.RecordRecovery("当前河复核"+f.DrawReview+"."+replacement.Position.X+"."+replacement.Position.Y);
    }

    RiverTile ReviewFace(Pixels pixels,RiverTile slot,Frame f,bool verifyRank=false){
        // A different paper crop and a separate bank of exposed glyphs
        // help distinguish small ranks that share the same bottom half.
        using(var wide=FlatFace(pixels,slot.Shape,slot.Rotation,.025))
        using(var tight=FlatFace(pixels,slot.Shape,slot.Rotation,.07))
        using(var resized=new Bitmap(tight,48,64)){
            bool side=slot.Seat==1||slot.Seat==3;
            HandTile numeral=null;
            if(verifyRank){
                numeral=Match(resized,new Rectangle(Point.Empty,resized.Size),true,true,14,false,false,false,true);
                if(numeral.Id>=9||numeral.Id==slot.Id||numeral.Error>=.125||numeral.Margin<=.07)return null;
            }
            var a=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,H,false,side,false,true);
            var b=Match(resized,new Rectangle(Point.Empty,resized.Size),true,true,H,false,false,false,true);
            if(verifyRank&&(a.Id!=numeral.Id||b.Id!=numeral.Id||!a.Accepted&&!b.Accepted||
                Math.Min(a.Margin,b.Margin)<.015||Math.Max(a.Error,b.Error)>.135))return null;
            int original=Tiles.Base(slot.Id),other=Tiles.Base(a.Id);
            var tag=slot.Seat+"@"+slot.Position.X+"."+slot.Position.Y;
            if(!verifyRank)f.RecordRecovery("复读"+tag+"["+original+"→"+ScoreNote(a)+","+ScoreNote(b)+"]");
            // The bottom glyph is identical on all character ranks. A bad
            // whole-face match can survive both crops. Require two strong
            // numeral reads plus support from the full glyphs.
            if(original<9&&other<9&&Tiles.Base(b.Id)<9){
                var top=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,14,false,side,false,true);
                var zoom=numeral??Match(resized,new Rectangle(Point.Empty,resized.Size),true,true,14,false,false,false,true);
                if(!verifyRank)f.RecordRecovery("数字对照"+tag+"["+ScoreNote(top)+","+ScoreNote(zoom)+"]");
                int rankId=top.Id;
                if(rankId>=0&&rankId<9&&rankId!=original&&rankId==zoom.Id&&top.Accepted&&zoom.Accepted&&
                   Math.Max(top.Error,zoom.Error)<.125&&Math.Min(top.Margin,zoom.Margin)>.07&&
                   Math.Max(a.Scores[rankId],b.Scores[rankId])<.16&&
                   (a.Id==rankId||b.Id==rankId||rankId==2&&ThreeBars(pixels,slot.Shape,slot.Rotation))){
                    return new RiverTile{Seat=slot.Seat,Id=rankId,Position=slot.Position,Shape=slot.Shape,Highlighted=slot.Highlighted,
                        Rotation=slot.Rotation,RiichiOffer=slot.RiichiOffer,Sideways=slot.Sideways,Margin=Math.Min(top.Margin,zoom.Margin),
                        Error=Math.Max(top.Error,zoom.Error)};
                }
                if(verifyRank||top.Accepted&&top.Id!=a.Id||zoom.Accepted&&zoom.Id!=a.Id)return null;
            }
            if(a.Id!=b.Id||original==other||other==31||a.Error>.135||b.Error>.135||
                Math.Max(a.Margin,b.Margin)<.045||Math.Min(a.Margin,b.Margin)<.015)return null;
            // A suit change needs more evidence than a different rank.
            // Keep unrelated suits and honours blocked.
            if(original>=27||other>=27||original/9!=other/9)return null;
            if(original<9){
                var rank=Match(resized,new Rectangle(Point.Empty,resized.Size),true,true,14,false,side,false,true);
                f.RecordRecovery("数字复读"+tag+"["+ScoreNote(rank)+"]");
                if(!rank.Accepted||rank.Id!=a.Id||rank.Margin<.055)return null;
            }else if(!a.Accepted||!b.Accepted)return null;
            return new RiverTile{Seat=slot.Seat,Id=other,Position=slot.Position,Shape=slot.Shape,
                Rotation=slot.Rotation,RiichiOffer=slot.RiichiOffer,Sideways=slot.Sideways,Highlighted=slot.Highlighted,Margin=Math.Min(a.Margin,b.Margin),
                Error=Math.Max(a.Error,b.Error)};
        }
    }
}
}
