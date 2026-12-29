using System;
using System.Drawing;
using System.Linq;

namespace RiichiDesk {
public partial class Vision {
    // Green ink occurs on bamboo and the green dragon in the supported
    // tile set. Absence of green proves nothing (notably on a red five).
    static bool GreenInk(Bitmap b){
        int n=0,green=0;
        for(int y=b.Height/8;y<b.Height*7/8;y++)for(int x=b.Width/8;x<b.Width*7/8;x++){
            var c=b.GetPixel(x,y);n++;
            if(c.G>50&&c.G-c.R>=32&&c.G-c.B>=15)green++;
        }
        return green>=Math.Max(16,n*.055);
    }
    // Estimate the background and the black level separately for each crop.
    // A darkened white face and a bright halo can both defeat fixed ink
    // thresholds. Keep the colour differences that distinguish bamboo and dots.
    static int Percentile(int[] histogram,int rank){
        for(int i=0;i<256;i++)if((rank-=histogram[i])<0)return i;
        return 255;
    }
    static int Channel(int value,int paper,double scale){
        return Math.Max(0,Math.Min(240,(int)Math.Round(223+(value-paper)*scale)));
    }
    static bool Balance(Bitmap image){
        var r=new int[256];var g=new int[256];var b=new int[256];var low=new int[256];
        int n=0;
        for(int y=2;y<image.Height-2;y++)for(int x=2;x<image.Width-2;x++){
            var c=image.GetPixel(x,y);r[c.R]++;g[c.G]++;b[c.B]++;low[Math.Min(c.R,Math.Min(c.G,c.B))]++;n++;
        }
        int rank=n*82/100,red=Percentile(r,rank),green=Percentile(g,rank),blue=Percentile(b,rank);
        int white=Math.Min(red,Math.Min(green,blue)),span=white-Percentile(low,n/14);
        if(n<240||white<102||span<54||Math.Max(red,Math.Max(green,blue))-white>68)return false;
        double scale=Math.Min(2.4,185.0/span);
        for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){
            var c=image.GetPixel(x,y);
            image.SetPixel(x,y,Color.FromArgb(Channel(c.R,red,scale),Channel(c.G,green,scale),Channel(c.B,blue,scale)));
        }
        return true;
    }
    int ContrastOffer(Pixels pixels,Surface face,RotateFlipType rotation,Frame f,RiverTile spot){
        if(!spot.Highlighted&&(!f.PonOnly||spot.Position.IsEmpty))return -1;
        using(var flat=FlatFace(pixels,face,rotation,.026))
        using(var inset=FlatFace(pixels,face,rotation,.081)){
            if(spot.Highlighted&&GreenInk(flat)&&GreenInk(inset)){
                f.GreenOffer=spot;f.RecordRecovery("两次复核有绿色牌纹"+spot.Seat);
            }
            if(!Balance(flat)||!Balance(inset)){
                f.RecordRecovery("牌纹对比不足"+spot.Seat+"["+flat.Width+"x"+flat.Height+"]");return -1;
            }
            using(var zoom=new Bitmap(inset,48,64)){
                var a=Match(flat,new Rectangle(Point.Empty,flat.Size),true,true,H,false,spot.Seat!=2,false,true);
                var b=Match(zoom,new Rectangle(Point.Empty,zoom.Size),true,true,H,false,spot.Seat!=2,false,true);
                f.RecordRecovery("明暗复核"+spot.Seat+"["+ScoreNote(a)+","+ScoreNote(b)+"]");
                int id=Tiles.Base(a.Id);
                if(id==31||id<0||a.Id!=b.Id||!FitsPrompt(f,spot.Seat,id)||f.Known[id]>=4||
                   f.GreenOffer!=null&&RiverLedger.SamePlace(f.GreenOffer,spot)&&!Frame.GreenKind(id)||
                   Math.Max(a.Error,b.Error)>.16||Math.Min(a.Margin,b.Margin)<.048||
                   Math.Min(a.Error,b.Error)>.115)return -1;
                if(id<9){
                    var digit=Match(zoom,new Rectangle(Point.Empty,zoom.Size),true,true,14,false,false,false,true);
                    if(Tiles.Base(digit.Id)!=id||!digit.Accepted||digit.Margin<.06)return -1;
                }
                if(!spot.Highlighted){
                    f.FaintPon.Add(new RiverTile{Seat=spot.Seat,Id=id,Position=spot.Position});return -1;
                }
                return id;
            }
        }
    }
}
}
