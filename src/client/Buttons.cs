using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace RiichiDesk {
public enum Command { Ron, Tsumo, Riichi, Kan, Pon, Chi, Abort, Pass, Round, Finish, Pair, Discard, Resume, Ended, EnableWin }
public class Hit {
    public Command Kind;
    public Rectangle Area;
    public double Error;public bool ContrastRecovered;
    public string Key {get{return Kind+"@"+(Area.X+Area.Width/2)/8+","+(Area.Y+Area.Height/2)/8;}}
    public static string Name(Command c){return new[]{"和","自摸","立直","杠","碰","吃","九种九牌流局","跳过","局间确认","终局确认","选择组合","切牌","我回了","之前的对局已结束","开启自动和牌"}[(int)c];}
}
public enum WinSwitch { Unknown, Off, On }
public static class AutoWinReader {
    // Binary silhouette of the sidebar 和 at two-pixel spacing in a 1920x1080 view.
    static readonly int[] rows={0,0,0x200,0x780,0xfe0,0x1c0,0xc0,0x1c0,0x1f07c0,
        0x3fdff0,0x3ff9fc,0x3ff9fe,0x1e39fc,0x1e3fe0,0xe3fe0,0x1ff1f0,0xff1f0,
        0x7f1f8,0xcc,0x1c0,0x1c0,0x1c0,0xc0,0xc0,0,0};
    public static WinSwitch Read(Bitmap b,out Rectangle area){
        area=Rectangle.Empty;
        var v=ButtonReader.Viewport(b.Size);
        if(v.Width<640)return WinSwitch.Unknown;
        double s=v.Width/1920.0;
        var grid=new byte[40,46];
        for(int y=0;y<46;y++)for(int x=0;x<40;x++){
            Color c=b.GetPixel(v.Left+(int)((3+2*x)*s),v.Top+(int)((566+2*y)*s));
            if(c.G>=82&&c.G>c.R+32&&c.G>c.B+25)grid[x,y]=2;
            else if(c.G>=76&&c.G<=175&&c.B>=c.G+10&&c.B<=212&&c.G>=c.R+5)grid[x,y]=1;
            else if(Math.Max(c.G,Math.Max(c.R,c.B))>=118)grid[x,y]=3;
        }
        double best=.79;var result=WinSwitch.Unknown;
        for(int j=0;j<=20;j++)for(int i=0;i<=16;i++){
            int expected=0,ink=0,off=0,on=0,green=0;
            for(int y=0;y<26;y++)for(int x=0;x<24;x++){
                int color=grid[x+i,y+j];
                if(color!=0)ink++;
                if(color==2)green++;
                if((rows[y]&(1<<x))==0)continue;
                expected++;
                if(color==1)off++;
                if(color==2)on++;
            }
            double score=2.0*Math.Max(on,off)/(expected+ink);
            if(score<=best||off>on&&green!=0)continue;
            best=score;result=on>off?WinSwitch.On:WinSwitch.Off;
            int cx=v.Left+(int)((26+2*i)*s),cy=v.Top+(int)((591+2*j)*s);
            int r=(int)(15*s);
            area=new Rectangle(cx-r,cy-r,2*r,2*r);
        }
        return result;
    }
}
public class ButtonReader {
    const int W=640,H=360;
    struct Probe {public int Dx,Dy,R,G,B;}
    sealed class Pattern {
        public Command Kind; public int Width,Height; public Rectangle Region;public bool Glyph;
        public Probe[] Samples,InkSamples;public Probe Light,Color;public double Mean,Variance;
    }
    readonly List<Pattern> patterns=new List<Pattern>();
    readonly Rectangle[] dialogAreas={new Rectangle(201,152,215,22),new Rectangle(269,159,104,17)};
    readonly List<byte[]> dialogText=new List<byte[]>();
    public static Rectangle Viewport(Size size){
        int w=Math.Min(size.Width,(int)Math.Round(size.Height*16.0/9));
        int h=Math.Min(size.Height,(int)Math.Round(w*9.0/16));
        int pad=size.Height-h;
        return new Rectangle((size.Width-w)/2,pad<.065*size.Height?pad:pad/2,w,h);
    }
    public ButtonReader(){
        int[] widths={257,251,259,237,247,255,234,85,85,85,210,150,150,166};
        int[] heights={126,119,109,107,104,112,107,48,48,48,55,38,38,60};
        Command[] kinds={Command.Ron,Command.Tsumo,Command.Riichi,Command.Kan,Command.Pon,Command.Chi,Command.Pass,Command.Round,Command.Round,Command.Round,Command.Finish,Command.Pass,Command.Chi,Command.Resume};
        using(var atlas=Vision.Asset("action-atlas.png"))for(int i=0;i<dialogAreas.Length;i++){
            var box=dialogAreas[i];var values=new byte[box.Width*box.Height];
            for(int y=0;y<box.Height;y++)for(int x=0;x<box.Width;x++)
                values[y*box.Width+x]=Ink(atlas.GetPixel(x,(14+i)*130+y).G);
            dialogText.Add(values);
        }
        using(var atlas=Vision.Asset("action-atlas.png"))for(int i=0;i<kinds.Length;i++){
            bool result=i>=7&&i<=10;
            Rectangle region=result?new Rectangle(522,304,109,52):new Rectangle(7,149,633,173);
            if(kinds[i]==Command.Resume)region=new Rectangle(274,210,98,50);
            var scales=result||kinds[i]==Command.Resume?new[]{1.0,.94,1.07}:new[]{1.0,.94,1.07,.80,.87,1.16,1.25};
            foreach(double scale in scales){
                AddPattern(atlas,new Rectangle(0,i*130,widths[i],heights[i]),kinds[i],region,scale,result,false,i);
            }
        }
        using(var abort=Vision.Asset("abort-button.png"))
            foreach(double scale in new[]{.80,.90,1.0,1.07,1.16,1.25})
                AddPattern(abort,new Rectangle(Point.Empty,abort.Size),Command.Abort,new Rectangle(60,180,565,128),scale,false,false,44);
        int[] gw={108,170,97,132,98,151,160,169,101,102,159,158},gh={89,85,79,79,75,83,73,96,78,78,78,78};
        var actions=new[]{Command.Chi,Command.Pass,Command.Pon,Command.Riichi,Command.Pon,Command.Riichi,Command.Pass,Command.Tsumo,Command.Kan,Command.Pon,Command.Pass,Command.Pass};
        using(var glyphs=Vision.Asset("prompt-atlas.png"))for(int i=0;i<actions.Length;i++)
            foreach(double scale in new[]{.82,.92,1.0,1.04,1.08,1.16,1.24})
                AddPattern(glyphs,new Rectangle(0,96*i,gw[i],gh[i]),actions[i],new Rectangle(60,180,580,135),scale,false,true,i+20);
    }
    void AddPattern(Bitmap atlas,Rectangle crop,Command kind,Rectangle region,double scale,bool result,bool glyph,int seed){
        var size=new Size((int)Math.Round(crop.Width*scale/3),(int)Math.Round(crop.Height*scale/3));
        using(var img=new Bitmap(size.Width,size.Height))
        using(var g=Graphics.FromImage(img)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(atlas,new Rectangle(Point.Empty,size),crop,GraphicsUnit.Pixel);
            var samples=new List<Probe>();
            int step=Math.Max(1,Math.Min(size.Width,size.Height)/10);
            for(int y=1;y<size.Height-1;y+=step)for(int x=1;x<size.Width-1;x+=step){
                var p=img.GetPixel(x,y);
                if(glyph){
                    // Retain ink and its outline. The table behind each label is translucent.
                    bool nearLight=false;
                    for(int dy=-2;dy<=2&&!nearLight;dy++)for(int dx=-2;dx<=2;dx++){
                        var n=img.GetPixel(Math.Max(0,Math.Min(size.Width-1,x+dx)),Math.Max(0,Math.Min(size.Height-1,y+dy)));
                        if(n.R+n.G+n.B>480){nearLight=true;break;}
                    }
                    if(!nearLight)continue;
                }
                if(!glyph&&!result&&Math.Max(p.R,Math.Max(p.G,p.B))<47)continue;
                samples.Add(new Probe{Dx=x,Dy=y,R=p.R,G=p.G,B=p.B});
            }
            var rnd=new Random(552+seed);
            var samplesInOrder=samples.OrderBy(q=>rnd.Next()).ToArray();
            var light=samplesInOrder.OrderByDescending(q=>q.R+q.G+q.B).First();
            var color=samplesInOrder.Where(q=>Math.Abs(light.Dx-q.Dx)+Math.Abs(light.Dy-q.Dy)>size.Height/3)
                .OrderByDescending(q=>2*Math.Max(q.R,Math.Max(q.G,q.B))-Math.Min(q.R,Math.Min(q.G,q.B))).First();
            var ink=kind<=Command.Pass?samplesInOrder.Where(q=>q.R+q.G+q.B>=495).Take(32).ToArray():new Probe[0];
            double mean=samplesInOrder.Average(q=>q.R+q.G+q.B);
            double variance=samplesInOrder.Sum(q=>Math.Pow(q.R+q.G+q.B-mean,2));
            patterns.Add(new Pattern{Kind=kind,Region=region,Width=size.Width,Height=size.Height,Samples=samplesInOrder,InkSamples=ink,Light=light,Color=color,Glyph=glyph,Mean=mean,Variance=variance});
        }
    }
    static byte Ink(int green){return (byte)Math.Max(0,green-80);}
    bool HasDialog(byte[] data,int index){
        var box=dialogAreas[index];var expected=dialogText[index];
        for(int dy=-4;dy<=4;dy++)for(int dx=-4;dx<=4;dx++){
            long difference=0,total=0;
            for(int y=0;y<box.Height;y++)for(int x=0;x<box.Width;x++){
                int actual=Ink(data[3*((box.Top+y+dy)*W+box.Left+x+dx)+1]);
                int target=expected[y*box.Width+x];
                difference+=Math.Abs(actual-target);total+=actual+target;
            }
            if(total>0&&difference<total*.34)return true;
        }
        return false;
    }
    static int Error(byte[] data,int pos,Probe q){
        int k=pos+3*(q.Dy*W+q.Dx);
        return Math.Abs(data[k]-q.B)+Math.Abs(data[k+1]-q.G)+Math.Abs(data[k+2]-q.R);
    }
    static double Score(byte[] image,int x,int y,Pattern pat,int limit){
        int pos=3*(W*y+x),sum=0;Probe[] probes=pat.Samples;
        for(int j=0;j<probes.Length;j++){
            sum+=Error(image,pos,probes[j]);
            if((j==4&&sum>5*(limit+50))||(j==15&&sum>16*(limit+24))||
               (j==35&&sum>36*(limit+10))||sum>limit*probes.Length)return 1000;
        }
        if(pat.InkSamples.Length>=3){
            int lit=0;
            foreach(var point in pat.InkSamples){
                int k=pos+3*(point.Dy*W+point.Dx);
                if(image[k]+image[k+1]+image[k+2]>=point.R+point.G+point.B-100)lit++;
            }
            if(lit*2<pat.InkSamples.Length)return 1000;
        }
        if(pat.Kind<=Command.Pass){
            double total=0,squares=0,covariance=0;
            foreach(var point in probes){
                int k=pos+3*(point.Dy*W+point.Dx),light=image[k]+image[k+1]+image[k+2];
                total+=light;squares+=light*light;covariance+=light*(point.R+point.G+point.B-pat.Mean);
            }
            if(covariance<=.66*Math.Sqrt(pat.Variance*Math.Max(0,squares-total*total/probes.Length)))return 1000;
        }
        return (double)sum/probes.Length;
    }
    // The adjacent turn countdown remains visible even if a themed label is unreadable.
    static bool HasCountdown(byte[] data){
        const int left=434,top=249,width=137,height=52;
        var mask=new bool[width*height];var queue=new int[mask.Length];var digits=new List<Rectangle>();
        for(int y=1;y<height-1;y++)for(int x=1;x<width-1;x++){
            int k=3*((y+top)*W+x+left);
            mask[y*width+x]=data[k+1]>=137&&data[k+2]>=214&&data[k+1]<=data[k+2]+15;
        }
        int[] offsets={-1,1,-width,width};
        for(int i=0;i<mask.Length;i++)if(mask[i]){
            int n=1,lo=width,hi=0,a=height,b=0;mask[i]=false;queue[0]=i;
            for(int q=0;q<n;q++){
                int point=queue[q],x=point%width,y=point/width;
                lo=Math.Min(lo,x);hi=Math.Max(hi,x);a=Math.Min(a,y);b=Math.Max(b,y);
                foreach(int delta in offsets)if(mask[point+delta]){mask[point+delta]=false;queue[n++]=point+delta;}
            }
            var digit=Rectangle.FromLTRB(lo,a,hi+1,b+1);
            if(digit.Width>=6&&digit.Width<=25&&digit.Height>=20&&digit.Height<=40&&n>=38&&n<digit.Width*digit.Height*.9)digits.Add(digit);
        }
        return digits.Any(a=>digits.Any(b=>b.Left>a.Left&&b.Left-a.Right>=-4&&b.Left-a.Right<=10&&Math.Abs(a.Bottom-b.Bottom)<5));
    }
    static int PlateColor(byte[] data,int k){
        int b=data[k],g=data[k+1],r=data[k+2];
        if(g>r+23&&g>b+8)return 1;
        if(b>r+28&&b>=g-10)return 2;
        if(r>g+36&&b>g+18)return 3;
        if(r>g+40&&r>b+45)return 4;
        return 0;
    }
    static double KanGlyphScore(byte[] data,int pos,Pattern p){
        // Ink brightness and the translucent purple plate vary by skin.
        // Match the shape after removing the mean intensity of each patch.
        double sum=0,squares=0,cross=0;int n=p.Samples.Length;
        foreach(var q in p.Samples){
            int k=pos+3*(W*q.Dy+q.Dx),v=data[k]+data[k+1]+data[k+2];
            sum+=v;squares+=v*v;cross+=v*(q.R+q.G+q.B-p.Mean);
        }
        double variance=squares-sum*sum/n;
        if(variance<2500*n)return 1000;
        double correlation=cross/Math.Sqrt(variance*p.Variance);
        return correlation>=.70?60*(1-correlation)/.30:1000;
    }
    struct Plate {public int X,Y,Color;}
    static IEnumerable<Plate> UnlabelledPlates(byte[] data,List<Hit> labels,Rectangle view){
        for(int y=263;y<298;y+=2){
            int start=110,last=0;
            for(int x=start;x<=490;x++){
                int color=PlateColor(data,3*(W*y+x));
                if(color==last)continue;
                if(last!=0&&x-start>=19&&x-start<=83){
                    int cx=(start+x)/2,ink=0,edge=0;
                    for(int xx=cx-12;xx<=cx+12;xx+=2){
                        for(int yy=y-24;yy<y-3;yy+=2){
                            int k=3*(W*yy+xx);
                            if(data[k]+data[k+1]+data[k+2]>500&&data[k+1]>145)ink++;
                        }
                        if(PlateColor(data,3*(W*(y+6)+xx))!=last)edge++;
                    }
                    if(ink>=12&&edge>=9&&!labels.Any(h=>Math.Abs((h.Area.Left+h.Area.Width/2-view.Left)*W/view.Width-cx)<35&&
                        Math.Abs((h.Area.Top+h.Area.Height/2-view.Top)*H/view.Height-y)<33))
                        yield return new Plate{X=cx,Y=y,Color=last};
                }
                start=x;last=color;
            }
        }
    }
    // A closed hand can offer both kan and riichi. The extra button can
    // be offset from the normal grid. Use the observed plate to localize
    // the search, never synthesize a kan button from four tiles.
    Hit ReadDrawKan(byte[] data,Rectangle view,List<Hit> labels,Frame f,Plate[] plates){
        if(f.Replay||!f.Valid||f.Waiting||!f.Closed||f.Riichi[0]||labels.Count!=2||
           !labels.Any(h=>h.Kind==Command.Pass)||!labels.Any(h=>h.Kind==Command.Riichi)||
           Tiles.Counts(f.Ids).Count(c=>c==4)!=1)return null;
        var reach=labels.Single(h=>h.Kind==Command.Riichi).Area;
        int x0=(reach.Left+reach.Width/2-view.X)*W/view.Width;
        int y0=(reach.Top+reach.Height/2-view.Y)*H/view.Height;
        var region=plates.Where(p=>p.X<x0-45&&p.X>=x0-156&&Math.Abs(p.Y-y0)<=32).ToArray();
        // A dim glyph may miss the bright-ink test entirely. Still require
        // the purple plate and positive glyph match together on this row.
        if(region.Length==0&&plates.Length>0)return null;
        int xMin=region.Length==0?x0-146:region.Min(q=>q.X)-29;
        int xMax=region.Length==0?x0-60:region.Max(q=>q.X)+29;
        double best=1000;
        Hit answer=null;
        foreach(var p in patterns.Where(p=>p.Glyph&&p.Kind==Command.Kan)){
            int left=Math.Max(0,xMin-p.Width/2);
            int right=Math.Min(W-p.Width,xMax-p.Width/2);
            for(int x=left;x<=right;x++){
                int cx=x+p.Width/2;
                if(x0-cx<60||x0-cx>146)continue;
                for(int y=Math.Max(0,y0-p.Height/2-11);y<=Math.Min(H-p.Height-6,y0-p.Height/2+11);y++){
                    int pos=3*(W*y+x);
                    double score=KanGlyphScore(data,pos,p);
                    if(score>=best)continue;
                    int purple=0;
                    for(int dy=p.Height*3/4;dy<p.Height+5;dy+=2)for(int dx=0;dx<p.Width;dx+=2){
                        int k=pos+3*(W*dy+dx);
                        if(data[k]>data[k+1]+18&&data[k+2]>data[k+1]+26)purple++;
                    }
                    if(purple<18)continue;
                    best=score;
                    answer=new Hit{Kind=Command.Kan,ContrastRecovered=true,Error=score,
                        Area=new Rectangle(view.X+x*view.Width/W,view.Y+y*view.Height/H,
                            p.Width*view.Width/W,p.Height*view.Height/H)};
                }
            }
        }
        f.RecordRecovery("暗杠字形"+(answer==null?"待定":("通过~"+(int)best)));
        return answer;
    }
    void RecoverCalls(byte[] data,Rectangle view,Hit pass,Dictionary<Command,Hit> seen){
        int px=(pass.Area.Left+pass.Area.Width/2-view.X)*W/view.Width;
        int py=(pass.Area.Top+pass.Area.Height/2-view.Y)*H/view.Height;
        if(py<185||py>305)return;
        var lifted=new byte[data.Length];
        for(int k=0;k<data.Length;k++)lifted[k]=(byte)Math.Min(255,data[k]*5/4);
        foreach(var kind in new[]{Command.Chi,Command.Pon,Command.Kan}){
            if(seen.ContainsKey(kind))continue;
            foreach(var p in patterns.Where(t=>t.Glyph&&t.Kind==kind)){
                foreach(int offset in new[]{94,-94,188,-188,282,-282}){
                    int cx=px-offset-p.Width/2,cy=py-p.Height/2;
                    for(int y=Math.Max(0,cy-8);y<=Math.Min(H-p.Height-6,cy+8);y++)
                    for(int x=Math.Max(0,cx-15);x<=Math.Min(W-p.Width,cx+15);x++){
                        int pos=3*(W*y+x);
                        double score;
                        if(kind==Command.Kan)score=KanGlyphScore(data,pos,p);
                        else{
                            if(Error(lifted,pos,p.Light)>135)continue;
                            score=Score(lifted,x,y,p,62);
                        }
                        Hit old;if(score>62||(seen.TryGetValue(kind,out old)&&old.Error<=score))continue;
                        int votes=0;
                        for(int dy=p.Height*3/4;dy<p.Height+5;dy+=2)for(int dx=0;dx<p.Width;dx+=2)
                            if(PlateColor(lifted,pos+3*(W*dy+dx))==(kind==Command.Chi?1:kind==Command.Pon?2:3))votes++;
                        if(votes<(kind==Command.Kan?18:10))continue;
                        seen[kind]=new Hit{Kind=kind,Error=score,ContrastRecovered=true,Area=new Rectangle(view.X+x*view.Width/W,view.Y+y*view.Height/H,
                            Math.Max(1,p.Width*view.Width/W),Math.Max(1,p.Height*view.Height/H))};
                    }
                }
            }
        }
    }
    // A dim menu can lose every white label at once. Look for a coloured
    // plate with a long horizontal run, then require two independent labels.
    static int DimPlate(byte[] data){
        int best=18,row=-1;
        for(int y=214;y<=299;y+=2){
            int prev=0,run=0;
            for(int x=65;x<610;x++){
                int k=3*(W*y+x),color=PlateColor(data,k);
                if(color==0||color==4||data[k]+data[k+1]+data[k+2]<90)run=0;
                else run=color==prev?run+1:1;
                if(run>best&&run<81){best=run;row=y-8;}
                prev=color;
            }
        }
        return row;
    }
    // A neighbouring label or a plate only narrows the search. Click areas
    // always come from the current screenshot and a complete template match.
    void RecoverPromptRow(byte[] image,Rectangle view,Dictionary<Command,Hit> seen){
        var row=seen.Values.Where(h=>h.Kind==Command.Pass||h.Kind==Command.Chi||
            h.Kind==Command.Pon||h.Kind==Command.Kan).ToArray();
        if(seen.Count!=row.Length)return;
        int y0=row.Length==0?DimPlate(image):(int)row.Average(h=>(h.Area.Top+h.Area.Height/2-view.Y)*H/view.Height);
        if(y0<188||y0>300)return;
        var centers=row.Select(h=>(h.Area.Left+h.Area.Width/2-view.X)*W/view.Width).ToArray();
        int low=Math.Max(0,y0-38),high=Math.Min(H,y0+39);
        var lit=new byte[image.Length];
        foreach(int scale in new[]{125,148}){
            for(int i=3*W*low;i<3*W*high;i++)lit[i]=(byte)Math.Min(255,(image[i]*scale+50)/100);
            foreach(var p in patterns){
                if(p.Kind!=Command.Pass&&p.Kind!=Command.Chi&&p.Kind!=Command.Pon&&p.Kind!=Command.Kan&&p.Kind!=Command.Ron)continue;
                Hit old;
                if(seen.TryGetValue(p.Kind,out old)&&!old.ContrastRecovered)continue;
                int limit=p.Glyph?68:61;
                int top=Math.Max(low,y0-p.Height/2-10),bottom=Math.Min(high-p.Height,y0-p.Height/2+10);
                for(int x=Math.Max(0,p.Region.Left);x<=Math.Min(W,p.Region.Right)-p.Width;x++){
                    int center=x+p.Width/2;
                    if(centers.Length!=0&&(centers.Any(c=>Math.Abs(center-c)<60)||centers.All(c=>Math.Abs(center-c)>326)))continue;
                    for(int y=top;y<=bottom;y++){
                        int pos=3*(W*y+x);
                        if(Error(lit,pos,p.Light)>145&&Error(lit,pos,p.Color)>145)continue;
                        double error=Score(lit,x,y,p,limit+15);
                        if(error>limit||seen.TryGetValue(p.Kind,out old)&&error>=old.Error)continue;
                        seen[p.Kind]=new Hit{Kind=p.Kind,Error=error,ContrastRecovered=true,
                            Area=new Rectangle(view.X+x*view.Width/W,view.Y+y*view.Height/H,
                                Math.Max(1,p.Width*view.Width/W),Math.Max(1,p.Height*view.Height/H))};
                    }
                }
            }
        }
        if(row.Length==0&&(!seen.ContainsKey(Command.Pass)||seen.Count<2||seen.ContainsKey(Command.Ron)))seen.Clear();
    }
    public List<Hit> Read(Bitmap b){bool possible;return Read(b,out possible);}
    public List<Hit> Read(Bitmap b,out bool possible){return Read(b,out possible,null);}
    public List<Hit> Read(Bitmap b,out bool possible,Frame context){
        var view=Viewport(b.Size);var seen=new Dictionary<Command,Hit>();
        byte[] data=new byte[W*H*3];
        using(var thumb=new Bitmap(W,H,PixelFormat.Format24bppRgb))
        using(var g=Graphics.FromImage(thumb)){
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(b,new Rectangle(0,0,W,H),view,GraphicsUnit.Pixel);
            var l=thumb.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{Marshal.Copy(l.Scan0,data,0,data.Length);}finally{thumb.UnlockBits(l);}
        }
        bool countdown=HasCountdown(data);possible=false;
        bool opening=context!=null&&Strategy.NineTerminalsOpening(context);
        // Search templates separately. Reduce in the original template order
        // so ties and confidence gates remain identical on different CPUs.
        var matches=new Hit[patterns.Count];
        var possibleMatch=new bool[patterns.Count];
        System.Threading.Tasks.Parallel.For(0,patterns.Count,
          new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=4},index=>{
            var p=patterns[index];
            if(p.Kind==Command.Abort&&!opening)return;
            bool result=p.Kind==Command.Round||p.Kind==Command.Finish;
            var region=p.Region;
            double best=1000;int bx=0,by=0;
            int threshold=result?53:p.Glyph?68:61;
            for(int y=region.Top;y<=region.Bottom-p.Height;y++)for(int x=region.Left;x<=region.Right-p.Width;x++){
                int pos=3*(y*W+x);
                if(Error(data,pos,p.Light)>145&&Error(data,pos,p.Color)>145)continue;
                double score=Score(data,x,y,p,threshold+15);
                if(score<best){best=score;bx=x;by=y;}
            }
            if(best>threshold+15)return;
            int cx=bx,cy=by;
            for(int y=Math.Max(0,cy-1);y<=Math.Min(H-p.Height,cy+1);y++)for(int x=Math.Max(0,cx-1);x<=Math.Min(W-p.Width,cx+1);x++){
                double score=Score(data,x,y,p,threshold);
                if(score<best){best=score;bx=x;by=y;}
            }
            possibleMatch[index]=countdown&&p.Kind<=Command.Pass&&by>=H*.65&&best<=threshold+15;
            if(best>threshold)return;
            matches[index]=new Hit{Kind=p.Kind,Error=best,Area=new Rectangle(view.X+bx*view.Width/W,view.Y+by*view.Height/H,
                Math.Max(1,p.Width*view.Width/W),Math.Max(1,p.Height*view.Height/H))};
        });
        possible=possibleMatch.Any(v=>v);
        foreach(var h in matches){
            Hit prior;
            if(h!=null&&(!seen.TryGetValue(h.Kind,out prior)||h.Error<prior.Error))seen[h.Kind]=h;
        }
        if(HasDialog(data,1))return new List<Hit>{new Hit{Kind=Command.Ended}};
        if(seen.ContainsKey(Command.Resume)&&!HasDialog(data,0))seen.Remove(Command.Resume);
        Hit pass;
        if(seen.TryGetValue(Command.Pass,out pass))RecoverCalls(data,view,pass,seen);
        if(context!=null&&context.Valid&&context.Waiting&&
           (!seen.ContainsKey(Command.Pass)||seen.Count==1||UnlabelledPlates(data,seen.Values.ToList(),view).Any()))
            RecoverPromptRow(data,view,seen);
        // Variants from the same source rectangle must agree on its meaning.
        var distinct=new List<Hit>();
        foreach(var hit in seen.Values.OrderBy(h=>h.Error)){
            var point=new Point(hit.Area.X+hit.Area.Width/2,hit.Area.Y+hit.Area.Height/2);
            if(!distinct.Any(h=>h.Area.Contains(point)))distinct.Add(hit);
        }
        possible=countdown&&possible&&distinct.Count==0;
        if(countdown||distinct.Any(h=>h.Kind==Command.Pass)){
            var unknown=UnlabelledPlates(data,distinct,view).ToArray();
            if(context!=null){
                var kan=ReadDrawKan(data,view,distinct,context,unknown);
                if(kan!=null){
                    distinct.Add(kan);
                    unknown=UnlabelledPlates(data,distinct,view).ToArray();
                }
                if(unknown.Length>0)context.RecordRecovery("按钮待定[640x360]"+
                    string.Join(",",unknown.GroupBy(p=>new{X=p.X/20,p.Color}).Take(4)
                        .Select(g=>g.First().X+"."+g.First().Y+"#"+g.Key.Color)));
            }
            possible|=unknown.Length>0;
        }
        return distinct;
    }
}
}
