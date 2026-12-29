using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Vision {
    // A pulsing green border can fall below the bright-arrow threshold.
    // On chi, require the outline to follow BOTH exposed edges of the
    // upper player's last tile. Green ink inside the face is never sampled.
    static bool FaintLeftOutline(Pixels p,Rectangle box){
        bool Lime(int x,int y){
            if(x<0||x>=p.Width||y<0||y>=p.Height)return false;
            int k=y*p.Stride+x*3;
            int r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
            return g>85&&g-r>16&&g-b>35;
        }
        int h=box.Height,w=box.Width,rows=0;
        for(int y=box.Top+h/2;y<box.Bottom+h/2;y++){
            for(int x=box.Left-w/5;x<box.Left;x++)
                if(Lime(x,y)){rows++;break;}
        }
        if(rows<h*.55)return false;
        for(int y=box.Bottom+h/3;y<=box.Bottom+h;y++){
            int line=0;
            for(int i=1;i<=12;i++)if(Lime(box.Left+i*w/13,y))line++;
            if(line>=10)return true;
        }
        return false;
    }

    // Glyph removes a rim before finding ink. Some small, highly compressed
    // faces have ink at the very edge. Add a neutral paper rim instead of
    // using a dim crop that includes the tile's base or its neighbour.
    HandTile ReadWithRim(Pixels p,RiverTile spot){
        HandTile reference=null;
        foreach(double edge in new[]{0.0,.02}){
            using(var flat=FlatFace(p,spot.Shape,spot.Rotation,edge))
            using(var normal=new Bitmap(flat,48,64))
            using(var padded=new Bitmap(56,72)){
                using(var g=Graphics.FromImage(padded)){
                    g.Clear(Color.Gainsboro);
                    g.DrawImageUnscaled(normal,4,4);
                }
                var full=RankRead(padded,false);
                if(!full.Accepted||full.Error>.115||full.Margin<.045||full.Id==31)return null;
                if(reference==null){
                    var plain=RankRead(normal,false);
                    if(plain.Id!=full.Id||plain.Error>.15||plain.Margin<.02)return null;
                    reference=full;
                }else if(full.Id!=reference.Id)return null;
                if(Tiles.Base(full.Id)<9){
                    var numeral=RankRead(padded,true);
                    if(numeral.Id!=full.Id||numeral.Error>.16||numeral.Margin<.05)return null;
                }
            }
        }
        return reference;
    }

    // A pon + open-kan panel also fixes the hand count at exactly three.
    // If the original standing tile was already accepted, verify its figure
    // twice without changing the tile or reconstructing any missing face.
    HandTile VerifyCalledTriple(Pixels p,RiverTile spot){
        if(spot.Id<0||spot.Id==31)return null;
        HandTile result=null;
        foreach(double edge in new[]{0.0,.02}){
            using(var flat=FlatFace(p,spot.Shape,spot.Rotation,edge))
            using(var normal=new Bitmap(flat,48,64)){
                var read=RankRead(normal,false);
                if(Tiles.Base(read.Id)!=spot.Id||read.Error>.10||read.Margin<.09)return null;
                result=read;
            }
        }
        return result;
    }

    bool RecheckMarkedTail(Pixels p,Frame f){
        if(f.Buttons.Select(h=>h.Kind).Distinct().Count()!=f.Buttons.Count||
           f.UnreadRiverPlaces.Any(t=>t.Highlighted)||f.PastRiver.Length!=0)return false;
        bool chi=f.Buttons.Count==2&&f.Buttons.Any(h=>h.Kind==Command.Chi);
        bool ponKan=f.Buttons.Count==3&&f.Buttons.Any(h=>h.Kind==Command.Pon)&&
            f.Buttons.Any(h=>h.Kind==Command.Kan);
        if(!chi&&!f.PonOnly&&!ponKan)return false;
        var all=f.Rivers.Concat(f.UnreadRiverPlaces).Where(t=>t.Seat!=0).ToArray();
        var marked=new List<RiverTile>();
        foreach(var spot in all){
            if(spot.Shape==null||spot.Shape.Shade!=1||spot.Sideways||spot.Highlighted||
               all.Any(t=>t!=spot&&t.Seat==spot.Seat&&
                   (RiverLedger.SamePlace(t,spot)||RiverLedger.LaterPlace(t,spot))))continue;
            var box=spot.Shape.Box;
            bool outlined=spot.Seat==1?chi&&FaintLeftOutline(p,box):
                FarMarker(p,box,spot.Seat==3);
            if(outlined)marked.Add(spot);
        }
        if(marked.Count!=1)return false;
        var one=marked[0];
        if(chi&&one.Seat!=1)return false;
        // A strong reading from the ordinary path is never relabelled.
        var fresh=ponKan&&one.Id>=0?VerifyCalledTriple(p,one):ReadWithRim(p,one);
        if(fresh==null)return false;
        int id=Tiles.Base(fresh.Id);
        if(one.Id>=0&&one.Id!=id||!FitsPrompt(f,one.Seat,id)||
            f.Known.Max()>4||one.Id<0&&f.Known[id]>=4)return false;
        var tile=new RiverTile{Id=id,Seat=one.Seat,Highlighted=true,Position=one.Position,
            Shape=one.Shape,Rotation=one.Rotation,Error=fresh.Error,Margin=fresh.Margin};
        if(one.Id<0){
            if(!f.UnreadRiverPlaces.Remove(one))return false;
            f.Rivers.Add(tile);
        }else f.Rivers[f.Rivers.IndexOf(one)]=tile;
        f.OfferReread=true;
        f.RecordRecovery("河尾边框与牌面复核"+tile.Seat+"."+tile.Id+"["+ScoreNote(fresh)+"]");
        return true;
    }
}
}
