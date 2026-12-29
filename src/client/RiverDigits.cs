using System;
using System.Drawing;
using System.Linq;

namespace RiichiDesk {
public partial class Vision {
    // The lower 萬 dominates the full-face match. Check both crops of the
    // number independently, then require the full faces to support that suit.
    HandTile RankRead(Bitmap image,bool numeral,bool side=false){
        return Match(image,new Rectangle(Point.Empty,image.Size),true,true,numeral?14:H,false,side,false,true);
    }
    RiverTile ReviewSideTwo(Pixels p,RiverTile slot){
        if(slot.Id!=7||slot.Sideways)return null;
        using(var face=FlatFace(p,slot.Shape,slot.Rotation))
        using(var normal=new Bitmap(face,48,64)){
            var rank=RankRead(face,true,true);
            if(rank.Id!=1||rank.Error>.10||rank.Margin<.12)return null;
            var zoom=RankRead(normal,true);
            if(zoom.Id!=1||zoom.Error>.10||zoom.Margin<.12)return null;
            var full=RankRead(normal,false);
            if(full.Id!=1||full.Error>.08)return null;
            if(full.Margin<.015){
                // Only a sharply separated second whole-face reading with
                // matching rank can resolve a near tie on the lower glyph.
                using(var tight=FlatFace(p,slot.Shape,slot.Rotation,.07)){
                    var whole=RankRead(tight,false,true);
                    var top=RankRead(tight,true,true);
                    if(whole.Id!=1||whole.Error>.075||whole.Margin<.05||
                       top.Id!=1||top.Error>.08||top.Margin<.14)return null;
                }
            }
            using(var wide=FlatFace(p,slot.Shape,slot.Rotation,.025))
            using(var scaled=new Bitmap(wide,48,64)){
                var alt=RankRead(scaled,false);
                var otherRank=RankRead(scaled,true);
                if(alt.Id!=1||alt.Error>.09||alt.Margin<.02||
                    otherRank.Id!=1||otherRank.Error>.10||otherRank.Margin<.12)return null;
            }
            return new RiverTile{Seat=slot.Seat,Position=slot.Position,Id=1,Shape=slot.Shape,
                Sideways=slot.Sideways,Highlighted=slot.Highlighted,RiichiOffer=slot.RiichiOffer,
                Rotation=slot.Rotation,Error=Math.Max(rank.Error,zoom.Error),Margin=Math.Min(rank.Margin,zoom.Margin)};
        }
    }
    // Perspective compresses the far upright tiles. A weak 六 match can
    // obscure 七. Do not infer a rank from a pair in hand or a call button.
    HandTile ReviewFarSeven(Pixels p,Surface surface,RotateFlipType rotation){
        using(var flat=FlatFace(p,surface,rotation))
        using(var normal=new Bitmap(flat,48,64)){
            var rank=RankRead(normal,true);
            if(rank.Id!=6||!rank.Accepted||rank.Margin<.07)return null;
            using(var wide=FlatFace(p,surface,rotation,.025))
            using(var scaled=new Bitmap(wide,48,64)){
                var second=RankRead(scaled,true);
                if(second.Id!=6||!second.Accepted||second.Margin<.05)return null;
                var full=RankRead(scaled,false);
                if(full.Id!=6||full.Error>.09||full.Margin<.01)return null;
                return rank.Error>=second.Error?rank:second;
            }
        }
    }
    // A preceding row can occlude the lower glow. Require a centred,
    // downward-pointing lime marker and the lit side of the same face.
    static bool FarMarker(Pixels p,Rectangle box,bool right=false){
        bool Lit(int x,int y){
            int k=y*p.Stride+3*x;
            if(y<0||x<0||3*x+2>=p.Stride||k+2>=p.Data.Length)return false;
            int b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
            return g>210&&g-b>105&&g-r>15&&r>125;
        }
        int w=box.Width,h=box.Height,cx=box.Left+w/2;
        int lit=0;
        for(int y=box.Top+h/3;y<box.Bottom;y++){
            int start=right?box.Right:box.Left-w/3;
            for(int x=start;x<start+w/3;x++){
                if(Lit(x,y)){lit++;break;}
            }
        }
        if(lit<h/3)return false;
        int wide=0,narrow=0;
        if(right)w=Math.Min(w,h*5/4);
        for(int y=box.Top-(right?h:h*4/5);y<box.Top-h/8;y++){
            int length=0;
            for(int x=cx-w/3;x<=cx+w/3;x++)if(Lit(x,y))length++;
            if(length>=w*.37&&Lit(cx,y))wide++;
            else if(wide>=2&&length>=w*.08&&length<=w*.29&&
                (Lit(cx,y)||right&&(Lit(cx+w/8,y)||Lit(cx-w/8,y))))narrow++;
        }
        return wide>=Math.Max(2,h/12)&&narrow>=Math.Max(2,h/16);
    }
    static bool MarkFarTail(Pixels pixels,Frame f){
        if(f.UnreadRiverPlaces.Any(t=>t.Highlighted))return false;
        var places=f.Rivers.Concat(f.UnreadRiverPlaces).Where(t=>t.Seat==2).ToArray();
        var tail=places.Where(t=>!places.Any(r=>RiverLedger.LaterPlace(r,t))).ToArray();
        if(tail.Length!=1)return false;
        var one=tail[0];
        if(one.Id<0||one.Shape==null||one.Sideways||one.Shape.Shade!=1||
            !FitsPrompt(f,2,one.Id)||!FarMarker(pixels,one.Shape.Box))return false;
        one.Highlighted=true;
        f.OfferReread=true;
        f.RecordRecovery("对家河尾箭头复核"+one.Id);
        return true;
    }
}
}
