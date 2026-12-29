using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Vision {
    // The gold outline and the face can pulse independently. Re-segment
    // dim + bright paper as one face only in a confirmed response panel.
    internal void RecheckOfferFaces(Bitmap b,Frame f){
        if(f.Replay||!f.Valid||!f.Waiting||f.PossiblePrompt||
            !f.Buttons.Any(h=>h.Kind==Command.Pass)||
            !f.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Kan)||
            f.Buttons.Any(h=>h.Kind!=Command.Pass&&h.Kind!=Command.Chi&&h.Kind!=Command.Pon&&h.Kind!=Command.Kan)||
            f.Rivers.Any(t=>t.Seat!=0&&t.Highlighted))return;
        var view=ButtonReader.Viewport(b.Size);
        var areas=RiverAreas(view);int w=view.Width;
        var p=new Pixels(b);
        bool chi=f.Buttons.Any(h=>h.Kind==Command.Chi);
        var recovered=new List<RiverTile>();
        for(int seat=1;seat<=(chi?1:3);seat++){
            var faces=Surfaces(p,areas[seat],(int)(w*.019),(int)(w*.050),(int)(w*.013),(int)(w*.044),false,false,true);
            foreach(var face in faces){
                var box=face.Box;
                double ratio=(double)box.Width/box.Height;
                if(ratio<.70||ratio>2.65)continue;
                var spot=new RiverTile{Seat=seat,Id=-1,Position=new Point(
                    (box.Left+box.Width/2-view.Left)*10000/w,(box.Top+box.Height/2-view.Top)*10000/view.Height)};
                if(f.Rivers.Any(t=>RiverLedger.SamePlace(t,spot)))continue;
                var prior=f.UnreadRiverPlaces.Where(t=>RiverLedger.SamePlace(t,spot)).ToList();
                if(prior.Count>1)continue;
                spot.Highlighted=prior.Any(t=>t.Highlighted)||OfferGlow(p,box,w);
                if(!spot.Highlighted&&(prior.Count!=1||f.Rivers.Concat(f.UnreadRiverPlaces)
                    .Any(t=>t.Seat==seat&&RiverLedger.LaterPlace(t,spot))))continue;
                bool side=seat!=2,turned=side?ratio<1.4:ratio>1.48;
                var rotation=(RotateFlipType)(((4-seat)+(turned?1:0))%4);
                using(var flat=FlatFace(p,face,rotation))
                using(var normalized=new Bitmap(flat,48,64)){
                    var a=Match(flat,new Rectangle(Point.Empty,flat.Size),true,true,H,false,side,false,true);
                    var c=Match(normalized,new Rectangle(0,0,48,64),true,true,H,false,side,false,true);
                    if(!a.Accepted||!c.Accepted||a.Id!=c.Id||Math.Min(a.Error,c.Error)>.14){
                        f.RecordRecovery("河尾待定"+seat+"["+a.Id+","+c.Id+"]");
                        continue;
                    }
                    spot.Id=Tiles.Base(a.Id);
                }
                // Blank paper alone is insufficient evidence for an unmarked white dragon.
                if(spot.Id==31&&!spot.Highlighted||f.Known[spot.Id]>=4)continue;
                spot.RiichiOffer=turned&&spot.Highlighted&&OutlinedOffer(p,box);
                recovered.Add(spot);
            }
        }
        // A second pass must not introduce a competing highlight or two
        // new tiles at once. Only an observed slot can be promoted.
        var marked=recovered.Where(t=>t.Highlighted).ToList();
        if(marked.Count>1||marked.Count==0&&recovered.Count!=1)return;
        var one=marked.Count==1?marked[0]:recovered[0];
        if(f.UnreadRiverPlaces.Any(t=>t.Seat!=0&&t.Highlighted&&!RiverLedger.SamePlace(one,t)))return;
        f.UnreadRiverPlaces.RemoveAll(t=>RiverLedger.SamePlace(t,one));
        f.Rivers.Add(one);
        f.OfferReread=true;
        f.RecordRecovery("来牌复读"+one.Seat+"."+one.Id+(one.Highlighted?"高亮":"河尾"));
    }
}
}
