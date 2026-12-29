using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Vision {
    // Reject an apparent rank that cannot produce the observed buttons.
    // The policy still checks the full move mask, including kuikae.
    static bool FitsPrompt(Frame f,int seat,int id){
        var counts=Tiles.Counts(f.Ids);
        if(f.Buttons.Any(h=>h.Kind==Command.Pon)&&counts[id]<2)return false;
        if(f.Buttons.Any(h=>h.Kind==Command.Kan)&&counts[id]!=3)return false;
        if(!f.Buttons.Any(h=>h.Kind==Command.Chi))return true;
        if(seat!=1||id>=27)return false;
        for(int first=Math.Max(id-2,id/9*9);first<=id&&first+2<(id/9+1)*9;first++)
            if(Enumerable.Range(first,3).All(t=>t==id||counts[t]>0))return true;
        return false;
    }
    static string ScoreNote(HandTile tile){
        return tile.Id+"~"+(int)(tile.Error*1000)+"/"+(int)(tile.Margin*1000);
    }
    // Two interpolations can agree on the suit while disagreeing on the
    // numeral. Keep every plausible rank, and never choose between suits.
    int CheckCharacterOffer(Pixels pixels,Surface face,RotateFlipType rotation,
                            HandTile a,HandTile b,Frame f,RiverTile spot){
        int x=Tiles.Base(a.Id),y=Tiles.Base(b.Id);
        if(!spot.Highlighted||spot.Seat!=1||!f.Buttons.Any(h=>h.Kind==Command.Chi)||
            x<0||y<0||x>=9||y>=9||Math.Max(a.Error,b.Error)>.125)return -1;
        bool legalX=FitsPrompt(f,1,x),legalY=FitsPrompt(f,1,y);
        if(!legalX&&!legalY||x!=y&&legalX&&legalY)return -1;
        int id=legalX?x:y;
        if(f.Known[id]>=4)return -1;
        var rejected=x==id?b:a;
        if(x!=y&&rejected.Accepted&&rejected.Margin>.05)return -1;
        using(var wide=FlatFace(pixels,face,rotation,.025))
        using(var tight=FlatFace(pixels,face,rotation,.065))
        using(var normal=new Bitmap(tight,48,64)){
            var top=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,14,false,true,false,true);
            var zoom=Match(normal,new Rectangle(Point.Empty,normal.Size),true,true,14,false,false,false,true);
            f.RecordRecovery("来牌数字["+ScoreNote(top)+","+ScoreNote(zoom)+"]");
            if(top.Accepted&&Tiles.Base(top.Id)!=id||zoom.Accepted&&Tiles.Base(zoom.Id)!=id)return -1;
            bool digit=top.Accepted&&Tiles.Base(top.Id)==id||zoom.Accepted&&Tiles.Base(zoom.Id)==id;
            if(x==y){
                // The full-face winners agree but were too close to the
                // runner-up. Require additional evidence from the numeral.
                bool confirmed=new[]{top,zoom}.Any(t=>Tiles.Base(t.Id)==id&&t.Error<.12&&t.Margin>.075);
                return confirmed&&(Tiles.Base(top.Id)==id&&Tiles.Base(zoom.Id)==id||
                    id==2&&ThreeBars(pixels,face,rotation))?id:-1;
            }
            if(digit&&(Tiles.Base(top.Id)==id&&Tiles.Base(zoom.Id)==id||
                id==2&&ThreeBars(pixels,face,rotation)))return id;
            // When the numeral alone is weak, accept only a unique legal
            // character rank, independently clear suit and no close alternative.
            if(Enumerable.Range(0,9).Count(rank=>FitsPrompt(f,1,rank))!=1)return -1;
            var otherSuits=Enumerable.Range(0,37).Where(k=>Tiles.Base(k)>=9).ToArray();
            if(new[]{a,b}.Any(t=>t.Scores==null||otherSuits.Min(k=>t.Scores[k])-t.Error<.05))return -1;
            if(Tiles.Base(top.Id)!=id&&Tiles.Base(zoom.Id)!=id&&!(id==2&&ThreeBars(pixels,face,rotation)))return -1;
            return id;
        }
    }
    // A pulsing highlight can whiten dark strokes or tint the paper. Compare the
    // five ink positions and a fresh, colour-normalised crop before using the rank.
    int CheckBambooOffer(Pixels pixels,Surface face,RotateFlipType rotation,
                         HandTile a,HandTile b,Frame f,RiverTile spot){
        if(!spot.Highlighted||Tiles.Base(a.Id)!=22||Tiles.Base(b.Id)!=22||
           Math.Max(a.Error,b.Error)>.50||Math.Min(a.Margin,b.Margin)<.04||
           !FitsPrompt(f,spot.Seat,22)||f.Known[22]>=4)return -1;
        using(var flat=FlatFace(pixels,face,rotation,.022))
        using(var ink=new Bitmap(flat.Width,flat.Height)){
            int[] red=new int[5],green=new int[5];
            int stray=0;
            for(int y=0;y<flat.Height;y++)for(int x=0;x<flat.Width;x++){
                var c=flat.GetPixel(x,y);
                bool r=c.R-c.G>30&&c.R-c.B>30&&c.G-c.B<45;
                bool g=c.G-c.R>22&&c.G-c.B>10;
                ink.SetPixel(x,y,r?Color.FromArgb(165,22,22):g?Color.FromArgb(12,88,50):Color.Gainsboro);
                if(!r&&!g)continue;
                int col=x*3/flat.Width;
                if(col==1&&(y*5<flat.Height||y*5>=flat.Height*4)){stray++;continue;}
                int zone=col==1?4:col/2+(y*2<flat.Height?0:2);
                if(r)red[zone]++;else green[zone]++;
            }
            int area=flat.Width*flat.Height;
            int min=Math.Max(5,area/80);
            if(red[4]<min||stray>area/38)return -1;
            bool outerRed=red.Take(4).All(n=>n>=min)&&green.Sum()<min;
            bool outerGreen=green.Take(4).All(n=>n>=min)&&red.Take(4).Sum()<min;
            if(!outerRed&&!outerGreen)return -1;
            var shape=Match(ink,new Rectangle(Point.Empty,ink.Size),true,true,H,false,false,false,true);
            f.RecordRecovery("五索图案["+ScoreNote(shape)+"]");
            return shape.Id==(outerRed?36:22)&&shape.Error<.21&&shape.Margin>.05?22:-1;
        }
    }
    static bool FourFives(HandTile a,HandTile b,HandTile c,HandTile d){
        return new[]{a,b,c,d}.All(t=>t.Id==22)&&Math.Max(a.Error,b.Error)<.20&&
            Math.Min(a.Margin,b.Margin)>.12&&c.Error<.23&&c.Margin>.10&&d.Error<.30&&d.Margin>.07;
    }
    static int ReadPonDigit(Frame f,RiverTile spot,HandTile a,HandTile b,HandTile c,HandTile d,bool numeralOnly){
        if(!f.PonOnly||!spot.Highlighted||a.Accepted||b.Accepted||a.Id!=b.Id||
            a.Id<0||a.Id>=9||c.Id!=d.Id||c.Id<0||c.Id>=9||c.Id==4||
            FitsPrompt(f,spot.Seat,a.Id)||!FitsPrompt(f,spot.Seat,c.Id)||f.Known[c.Id]>=4)return -1;
        // Require high separation in both independently extracted numerals.
        // On the far river the first extra reading covers the entire face.
        if(numeralOnly){
            if(Math.Max(c.Error,d.Error)>=.095||Math.Min(c.Margin,d.Margin)<=.13)return -1;
        }else if(spot.Seat!=2||c.Error>=.11||c.Margin<=.04||d.Error>=.17||d.Margin<=.11)return -1;
        f.RecordRecovery("碰牌数字与按钮一致"+spot.Seat+"."+c.Id);
        return c.Id;
    }
    int VerifyFaint(Pixels pixels,Surface face,RotateFlipType rotation,HandTile a,HandTile b,Frame f,RiverTile spot){
        // Two resizes of one crop are correlated. Require agreement from
        // a different crop, including the numeral alone on characters.
        if(a.Id!=b.Id||a.Id==31||Math.Max(a.Error,b.Error)>.24||Math.Min(a.Margin,b.Margin)<.012)return -1;
        using(var wide=FlatFace(pixels,face,rotation,.018))
        using(var tight=FlatFace(pixels,face,rotation,.075)){
            var c=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,H,false,false,false,true);
            var d=Match(tight,new Rectangle(Point.Empty,tight.Size),true,true,Tiles.Base(a.Id)<9?14:H,false,true,false,true);
            f.RecordRecovery("河尾重检["+ScoreNote(c)+","+ScoreNote(d)+"]");
            if(!spot.Highlighted&&f.PonOnly&&FourFives(a,b,c,d)&&FitsPrompt(f,spot.Seat,22))
                f.FaintPon.Add(new RiverTile{Seat=spot.Seat,Id=22,Position=spot.Position});
            if(c.Id==a.Id&&d.Id==a.Id&&(c.Accepted||d.Accepted)&&
                Math.Max(c.Error,d.Error)<.21&&Math.Min(c.Margin,d.Margin)>.025&&
                Math.Max(c.Margin,d.Margin)>.05)return Tiles.Base(a.Id);
            return ReadPonDigit(f,spot,a,b,c,d,false);
        }
    }
    // Two whole-face matches can disagree on a character rank because
    // they share the large lower glyph. Don't infer a rank from the pair.
    // Match the numeral in two independent paper crops, even without glow.
    int CheckPonCharacter(Pixels pixels,Surface face,RotateFlipType rotation,
                          HandTile a,HandTile b,Frame f,RiverTile spot){
        int x=Tiles.Base(a.Id),y=Tiles.Base(b.Id);
        if(!f.PonOnly||x<0||y<0||x>=9||y>=9||Math.Max(a.Error,b.Error)>.19||
            Math.Min(a.Error,b.Error)>.145)return -1;
        var counts=Tiles.Counts(f.Ids);
        using(var wide=FlatFace(pixels,face,rotation,.025))
        using(var tight=FlatFace(pixels,face,rotation,.07))
        using(var normal=new Bitmap(tight,48,64)){
            var top=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,14,false,spot.Seat!=2,false,true);
            var zoom=Match(normal,new Rectangle(Point.Empty,normal.Size),true,true,14,false,false,false,true);
            f.RecordRecovery("碰牌数字"+spot.Seat+"["+ScoreNote(top)+","+ScoreNote(zoom)+"]");
            int id=Tiles.Base(top.Id);
            int corrected=ReadPonDigit(f,spot,a,b,top,zoom,true);
            if(corrected>=0)return corrected;
            if(id>=0&&id<9&&id==Tiles.Base(zoom.Id)&&(x==id||y==id)&&
                top.Accepted&&zoom.Accepted&&Math.Max(top.Error,zoom.Error)<.135&&
                Math.Min(top.Margin,zoom.Margin)>.06&&
                !(x!=id&&a.Accepted||y!=id&&b.Accepted)){
                if(counts[id]>=2)return id;
                if(!spot.Highlighted){
                    f.NotPon.Add(spot);
                    f.RecordRecovery("河尾数字排除"+spot.Seat+"."+id);
                }
                return -1;
            }
            // If no pair is in this suit, do not guess the exact rank.
            // Require a large gap to every eligible pair (including red
            // fives) in four reads. Never mark an outlined offer as old.
            if(spot.Highlighted||counts.Take(9).Any(n=>n>=2))return -1;
            var c=Match(wide,new Rectangle(Point.Empty,wide.Size),true,true,H,false,false,false,true);
            var d=Match(tight,new Rectangle(Point.Empty,tight.Size),true,true,H,false,true,false,true);
            int[] possible=Enumerable.Range(0,37).Where(t=>counts[Tiles.Base(t)]>=2).ToArray();
            if(possible.Length>0&&new[]{a,b,c,d}.All(t=>Tiles.Base(t.Id)>=0&&Tiles.Base(t.Id)<9&&
                t.Error<.23&&t.Scores!=null&&possible.Min(k=>t.Scores[k])-t.Error>.05)){
                f.NotPon.Add(spot);
                f.RecordRecovery("河尾花色排除"+spot.Seat+"["+ScoreNote(c)+","+ScoreNote(d)+"]");
            }
            return -1;
        }
    }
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
        if(f.PonOnly&&MarkFarTail(p,f))return;
        if(RecheckMarkedTail(p,f))return;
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
                        spot.Id=VerifyFaint(p,face,rotation,a,c,f,spot);
                        if(spot.Id<0)spot.Id=f.PonOnly?CheckPonCharacter(p,face,rotation,a,c,f,spot):
                            CheckCharacterOffer(p,face,rotation,a,c,f,spot);
                        if(spot.Id<0)spot.Id=CheckBambooOffer(p,face,rotation,a,c,f,spot);
                        if(spot.Id<0&&!a.Accepted&&!c.Accepted&&!f.FaintPon.Any(t=>RiverLedger.SamePlace(t,spot))&&
                            Math.Min(a.Error,c.Error)>.19)
                            spot.Id=ContrastOffer(p,face,rotation,f,spot);
                        if(spot.Id<0){
                            f.RecordRecovery("河尾待定"+seat+"["+ScoreNote(a)+","+ScoreNote(c)+"]");
                            continue;
                        }
                        f.RecordRecovery("花色及按钮复核"+seat+"["+ScoreNote(a)+","+ScoreNote(c)+"]>"+spot.Id);
                    }else spot.Id=Tiles.Base(a.Id);
                    if(!FitsPrompt(f,seat,spot.Id)){
                        if(f.PonOnly&&!spot.Highlighted&&spot.Id<9)
                            CheckPonCharacter(p,face,rotation,a,c,f,spot);
                        if(f.PonOnly&&!spot.Highlighted&&a.Accepted&&c.Accepted&&a.Id==c.Id&&
                            Math.Max(a.Error,c.Error)<.13&&Math.Min(a.Margin,c.Margin)>.055&&
                            Tiles.Base(a.Id)>=9&&a.Id!=31)f.NotPon.Add(spot);
                        f.RecordRecovery("复读与按钮不符"+seat+"."+spot.Id);
                        continue;
                    }
                }
                // Blank paper alone is insufficient evidence for an unmarked white dragon.
                if(spot.Id==31&&!spot.Highlighted||f.Known[spot.Id]>=4)continue;
                spot.RiichiOffer=turned&&spot.Highlighted&&OutlinedOffer(p,box);
                spot.Sideways=turned;
                recovered.Add(spot);
            }
        }
        // The previous unresolved end and a freshly discarded face can
        // both come into focus. Preserve both positions; the pilot still
        // needs independent timing evidence to choose between two pairs.
        var marked=recovered.Where(t=>t.Highlighted).ToList();
        if(f.PonOnly&&marked.Count==0&&recovered.Count>1&&
           !f.UnreadRiverPlaces.Any(t=>t.Highlighted)&&
           recovered.Select(r=>r.Seat).Distinct().Count()==recovered.Count&&
           recovered.GroupBy(t=>t.Id).All(g=>f.Known[g.Key]+g.Count()<=4)){
            foreach(var t in recovered){
                f.UnreadRiverPlaces.RemoveAll(r=>RiverLedger.SamePlace(t,r));
                f.Rivers.Add(t);f.RecordRecovery("多家河尾复读"+t.Seat+"."+t.Id);
            }
            f.OfferReread=true;return;
        }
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
