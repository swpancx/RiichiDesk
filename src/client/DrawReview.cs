using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Frame {
    internal string DrawReview="";
}
public partial class Vision {
    // Reread from this capture before any remembered river is projected.
    // Never change hand identities or remove tiles to satisfy a count.
    internal void RecheckDrawCounts(Bitmap image,Frame f){
        if(f.Replay||f.PossiblePrompt||!f.Valid||!f.Closed||f.Waiting||f.Riichi[0]||
            f.PastRiver.Length!=0||f.Buttons.Count!=0&&
            (f.Buttons.Count!=2||!f.Buttons.Any(h=>h.Kind==Command.Riichi)||!f.Buttons.Any(h=>h.Kind==Command.Pass)))return;
        int[] known=f.Known;
        int id=Array.FindIndex(known,n=>n>4);
        if(id<0||known[id]!=5||known.Count(n=>n>4)!=1)return;
        var slots=f.Rivers.Where(t=>Tiles.Base(t.Id)==id).ToArray();
        var hand=f.Row.Where(t=>Tiles.Base(t.Id)==id).ToArray();
        if(slots.Length==0||hand.Length==0||hand.Length+slots.Length!=5||slots.Any(t=>t.Shape==null||t.Highlighted))return;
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
        f.DrawReview=id+">"+replacement.Id+"@"+replacement.Seat+"."+replacement.Position.X+"."+replacement.Position.Y;
        f.RecordRecovery("当前河复核"+f.DrawReview);
    }

    RiverTile ReviewFace(Pixels pixels,RiverTile slot,Frame f){
        // A different paper crop and a separate bank of exposed glyphs
        // help distinguish small ranks that share the same bottom half.
        using(var wide=FlatFace(pixels,slot.Shape,slot.Rotation,.025))
        using(var tight=FlatFace(pixels,slot.Shape,slot.Rotation,.07))
        using(var resized=new Bitmap(tight,48,64)){
            bool side=slot.Seat==1||slot.Seat==3;
            var a=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,H,false,side,false,true);
            var b=Match(resized,new Rectangle(Point.Empty,resized.Size),true,true,H,false,false,false,true);
            int original=Tiles.Base(slot.Id),other=Tiles.Base(a.Id);
            var tag=slot.Seat+"@"+slot.Position.X+"."+slot.Position.Y;
            f.RecordRecovery("复读"+tag+"["+original+"→"+ScoreNote(a)+","+ScoreNote(b)+"]");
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
                Rotation=slot.Rotation,RiichiOffer=slot.RiichiOffer,Margin=Math.Min(a.Margin,b.Margin),
                Error=Math.Max(a.Error,b.Error)};
        }
    }
}
}
