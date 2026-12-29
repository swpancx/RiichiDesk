using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
namespace RiichiDesk {
public class HandTile {
    public int Id; public double Error,Margin; public Rectangle Face; public bool Disabled;
    internal double[] Scores;
    public bool Accepted {get { return Error<0.17 && Margin>0.032; }}
}
public class TileGroup {
    public int[] Ids;public int Called;public int Left,Seat;
    public bool Forbids(int tile){
        if(Ids.Length==4||Called<0)return false;
        int id=Tiles.Base(tile),c=Tiles.Base(Called);
        if(id==c)return true;
        var sorted=Ids.Select(Tiles.Base).OrderBy(x=>x).ToArray();
        if(sorted[0]==sorted[2]||id>=27||id/9!=c/9)return false;
        return (c==sorted[0]&&id==c+3)||(c==sorted[2]&&id==c-3);
    }
}
public partial class Frame {
    public TableState Table=new TableState();
    public List<HandTile> Row=new List<HandTile>(); public bool Replay,PossiblePrompt;
    internal List<HandTile[]> Pairs;
    public int[] Meld=new int[0];
    public int[] Indicators=new int[0],FlashDora=new int[0];
    public bool FullPanel,KokushiRoute;
    public int SeatWind=-1,RoundWind=-1,ObservedWall=-1;
    public int HonorHan(int id){return id>=31?1:id>=27?(id==SeatWind?1:0)+(id==RoundWind?1:0):0;}
    public int Bonus(int id){
        int baseId=Tiles.Base(id),n=Indicators.Count(ind=>Tiles.DoraAfter(ind)==baseId);
        if(!FullPanel&&n==0&&FlashDora.Contains(baseId))n=1;
        return n+(id>=34?1:0);
    }
    public List<TileGroup> Groups=new List<TileGroup>();
    public List<TileGroup> OpponentGroups=new List<TileGroup>();
    public bool[] Riichi=new bool[4];
    public ulong[] PassedAfterRiichi=new ulong[4];
    public bool Closed {get{return Groups.All(g=>g.Called<0);}}
    public int[] ExposedIds {get{return OpponentGroups.SelectMany(g=>g.Ids).ToArray();}}
    public List<Hit> Buttons=new List<Hit>();
    public List<RiverTile> Rivers=new List<RiverTile>();
    public List<RiverTile> UnreadRiverPlaces=new List<RiverTile>();
    public int[] PastRiver=new int[0];
    public List<RiverTile> EarlierDiscards=new List<RiverTile>();
    public int[] RiverIds {get{return Rivers.Select(t=>t.Id).Concat(PastRiver).ToArray();}}
    // Before our discard, 69 live tiles remained at the dealer's first turn.
    // A claimed discard leaves the river and replaces a normal draw. Each kan
    // consumes one additional live tile through the dead-wall replenishment.
    public int EstimatedWall {get{return ObservedWall>=0?ObservedWall:69-Rivers.Count-PastRiver.Length-Groups.Concat(OpponentGroups).Count(g=>g.Ids.Length==4);}}
    public bool LastDiscard(int[] known){return EstimatedWall==0&&!Waiting&&known.All(n=>n<=4)&&!Buttons.Any(h=>h.Kind==Command.Riichi);}
    public bool NearDraw {get{return EstimatedWall>=0&&EstimatedWall<=16;}}
    public bool LateDama {get{return EstimatedWall>=0&&EstimatedWall<=8;}}
    public bool MayDeclare {get{int left=EstimatedWall;return (Table.Scores==null||Table.Scores[0]>=1000)&&
        (left<0||left>=4||Buttons.Any(h=>h.Kind==Command.Riichi));}}
    public string AnalysisKey {get{return Signature+"|"+RiverSequenceKey+"|"+Table.Key+"|"+KokushiRoute+"|"+SeatWind+"|"+RoundWind+"|"+Closed+"|"+EstimatedWall+"|"+MayDeclare+"|"+string.Join(",",Indicators)+"|"+FullPanel+"|"+string.Join(",",FlashDora)+"|"+string.Join(",",RiverIds.OrderBy(x=>x))+"|"+string.Join("/",OpponentGroups.Select(g=>g.Seat+"."+g.Called+"."+string.Join(",",g.Ids)))+"|"+string.Join(",",Riichi)+"|"+string.Join(",",PassedAfterRiichi)+"|"+string.Join(",",Rivers.Concat(EarlierDiscards).Select(t=>t.Seat*34+Tiles.Base(t.Id)).Distinct().OrderBy(i=>i));}}
    // Keep cached scores in sync with inputs even for unchanged hand and river counts.
    string RiverSequenceKey {
        get {
            // Mixed coordinates are invalid for inference but must never crash
            // the display or diagnostic writer before Decide can reject them.
            if(Rivers.Any(r=>r.Position.IsEmpty) && Rivers.GroupBy(r=>r.Seat)
                    .Any(group=>group.Any(r=>r.Position.IsEmpty)&&group.Any(r=>!r.Position.IsEmpty)))
                return "invalid-river";
            return string.Join("/",Enumerable.Range(0,4).Select(s=>string.Join(",",
                SL.V2.FeatureEncoder.OrderedRiver(Rivers,s)
                    .Select(t=>t.Id+(t.Sideways?64:0)+(t.Highlighted?128:0)))));
        }
    }
    public int[] Known {get{return Tiles.Counts(Ids.Concat(Meld).Concat(RiverIds).Concat(ExposedIds).Concat(Indicators));}}
    public int Open {get{return Groups.Count>0?Groups.Count:Meld.Length/3;}}
    public bool Waiting {get{return Row.Count==13-3*Open;}}
    public int[] Ids {get {return Row.Select(t=>t.Id).ToArray();}}
    internal Frame WithPendingRiichi(int seat){
        var copy=(Frame)MemberwiseClone();
        copy.Riichi=(bool[])Riichi.Clone();
        copy.Riichi[seat]=true;
        return copy;
    }
    public bool Valid {get{return (Waiting||Row.Count==14-3*Open)&&Row.All(t=>t.Accepted)&&Tiles.Counts(Ids.Concat(Meld)).Max()<=4;}}
    public string Signature {get{return string.Join(",",Ids)+"/"+string.Join(",",Meld)+"/"+string.Join(",",Row.Where(t=>t.Disabled).Select(t=>t.Face.X));}}
}
public partial class Vision {
    const int W=20,H=30;
    readonly double[][] library=new double[41][];
    readonly double[][] exposedLibrary=new double[41][];
    readonly List<KeyValuePair<int,double[]>> offers=new List<KeyValuePair<int,double[]>>();
    readonly List<KeyValuePair<int,double[]>> riverMan=new List<KeyValuePair<int,double[]>>();
    readonly List<KeyValuePair<int,double[]>> flatLibrary=new List<KeyValuePair<int,double[]>>();
    readonly List<KeyValuePair<int,double[]>> meldMan=new List<KeyValuePair<int,double[]>>();
    readonly List<KeyValuePair<int,double[]>> farMeld=new List<KeyValuePair<int,double[]>>();
    static readonly int[] Extra={31,34,35,36};
    public static Bitmap Asset(string name){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var b=new Bitmap(s)) return new Bitmap(b);
    }
    public Vision() {
        using(var atlas=Asset("atlas.png")) for(int i=0;i<library.Length;i++){
            var box=new Rectangle(i%9*88+2,i/9*142+15,84,125);
            library[i]=Features(atlas,box);
            exposedLibrary[i]=Glyph(atlas,box,true);
        }
        using(var atlas=Asset("flat-atlas.png"))for(int id=0;id<37;id++)for(int x=0;x<atlas.Width;x+=48){
            if(atlas.GetPixel(x+24,id*64+32).A==0)continue;
            flatLibrary.Add(new KeyValuePair<int,double[]>(id,Glyph(atlas,new Rectangle(x,id*64,48,64),false)));
        }
        using(var atlas=Asset("river-man.png"))for(int y=0;y<2;y++)for(int x=0;x<atlas.Width;x+=48)
            riverMan.Add(new KeyValuePair<int,double[]>(2*y+1,Glyph(atlas,new Rectangle(x,y*64,48,64),false)));
        using(var atlas=Asset("river-extra.png"))foreach(int id in new[]{4,7})
            riverMan.Add(new KeyValuePair<int,double[]>(id,Glyph(atlas,new Rectangle(0,id==4?0:64,48,64),false)));
        using(var atlas=Asset("river-ranks.png"))for(int row=0;row<3;row++)
            riverMan.Add(new KeyValuePair<int,double[]>(row==2?6:1,Glyph(atlas,new Rectangle(0,64*row,48,64),false)));
        using(var atlas=Asset("river-characters.png"))for(int id=0;id<9;id++)for(int x=0;x<atlas.Width;x+=48)
            if(atlas.GetPixel(x+24,id*64+32).A!=0)
                offers.Add(new KeyValuePair<int,double[]>(id,Glyph(atlas,new Rectangle(x,id*64,48,64),false)));
        using(var atlas=Asset("meld-man.png"))for(int id=0;id<9;id++)for(int y=0;y<atlas.Height;y+=64){
            if(atlas.GetPixel(id*48+24,y+32).A!=0)
                meldMan.Add(new KeyValuePair<int,double[]>(id,Glyph(atlas,new Rectangle(id*48,y,48,64),false)));
        }
        using(var atlas=Asset("far-meld.png"))for(int id=0;id<34;id++)for(int x=0;x<atlas.Width;x+=48){
            if(atlas.GetPixel(x+24,id*64+32).A!=0)
                farMeld.Add(new KeyValuePair<int,double[]>(id,Glyph(atlas,new Rectangle(x,id*64,48,64),false)));
        }
    }
    static double Level(double n){return Math.Max(0,Math.Min(1,n));}
    static double[] Features(Bitmap image,Rectangle face) {
        var features=new double[W*H*3];
        using(var tile=new Bitmap(W,H))
        using(var g=Graphics.FromImage(tile)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(image,new Rectangle(0,0,W,H),face,GraphicsUnit.Pixel);
            for(int y=1;y<H-1;y++) for(int x=1;x<W-1;x++) {
                // Foreign-language tile indices occupy the upper right corner.
                if(x>=W*0.76 && y<H*.22) continue;
                var p=tile.GetPixel(x,y);int k=3*(y*W+x);
                features[k]=Level((217-Math.Min(p.R,Math.Min(p.G,p.B)))/180.0);
                features[k+1]=Level((p.R-p.G-5)/95.0);
                features[k+2]=Level((p.G-p.R-5)/70.0);
            }
        }
        return features;
    }
    // Flat exposed faces use different artwork margins from standing tiles.
    // Trim the ink bounding box on both sides of this comparison.
    static double[] Glyph(Bitmap b,Rectangle box,bool indexed){
        using(var clean=new Bitmap(box.Width,box.Height))
        using(var g=Graphics.FromImage(clean)){
            g.DrawImage(b,new Rectangle(Point.Empty,box.Size),box,GraphicsUnit.Pixel);
            int w=clean.Width,h=clean.Height;
            if(indexed)using(var bg=new SolidBrush(Color.FromArgb(223,223,220))){
                g.FillRectangle(bg,(int)(w*.75),0,w,(int)(h*.19));
            }
            int left=w,top=h,right=0,bottom=0;
            int[] cols=new int[w],rows=new int[h];
            for(int y=Math.Max(2,h/25);y<h-Math.Max(2,h/25);y++)
            for(int x=Math.Max(3,w/15);x<w-Math.Max(3,w/15);x++){
                var px=clean.GetPixel(x,y);
                if(Math.Min(px.R,Math.Min(px.G,px.B))<137){cols[x]++;rows[y]++;}
            }
            for(int x=0;x<w;x++)if(cols[x]>=Math.Max(2,h/27)){left=Math.Min(left,x);right=x;}
            for(int y=0;y<h;y++)if(rows[y]>=Math.Max(2,w/27)){top=Math.Min(top,y);bottom=y;}
            if(right-left<2||bottom-top<2)return new double[W*H*3];
            return Features(clean,Rectangle.FromLTRB(left,top,right+1,bottom+1));
        }
    }
    static double Difference(double[] f,double[] t,int length){
        double error=0,power=0;
        for(int k=0;k<length;k++){double a=f[k],v=t[k];error+=(a-v)*(a-v);power+=a*a+v*v;}
        return error/(power+1.4);
    }
    HandTile Match(Bitmap b,Rectangle box,bool exposed=false,bool board=false,int rows=H,bool meld=false,bool sideRiver=false,bool far=false,bool offer=false) {
        var f=exposed?Glyph(b,box,false):Features(b,box);
        var refs=exposed?exposedLibrary:library;
        double best=2,second=2;int which=-1;
        var distances=Enumerable.Repeat(2.0,37).ToArray();
        for(int i=0;i<library.Length;i++) {
            int id=i<37?i:Extra[i-37];
            distances[id]=Math.Min(distances[id],Difference(f,refs[i],rows*W*3));
        }
        if(board)foreach(var reference in flatLibrary)
            distances[reference.Key]=Math.Min(distances[reference.Key],Difference(f,reference.Value,rows*W*3));
        if(offer)foreach(var reference in offers)
            distances[reference.Key]=Math.Min(distances[reference.Key],Difference(f,reference.Value,rows*W*3));
        if(sideRiver)foreach(var reference in riverMan)
            distances[reference.Key]=Math.Min(distances[reference.Key],Difference(f,reference.Value,rows*W*3));
        if(meld)foreach(var reference in meldMan)
            distances[reference.Key]=Math.Min(distances[reference.Key],Difference(f,reference.Value,rows*W*3));
        if(far)foreach(var reference in farMeld)
            distances[reference.Key]=Math.Min(distances[reference.Key],Difference(f,reference.Value,rows*W*3));
        for(int id=0;id<distances.Length;id++){
            double d=distances[id];
            if(d<best){second=best;best=d;which=id;}else if(d<second)second=d;
        }
        return new HandTile {Id=which,Face=box,Error=best,Margin=second-best,Scores=exposed?distances:null};
    }
    HandTile Standing(Bitmap b,Rectangle box){
        // The desktop capture can end inside the glyph. Keep the normal
        // proportions and compare only rows with physical pixels in both images.
        int height=(int)Math.Round(box.Width*125.0/84);
        if(box.Bottom>=b.Height-1&&box.Height<height*.96&&box.Height>=height*.78){
            var full=new Rectangle(box.X,box.Y,box.Width,height);
            var partial=Match(b,full,false,false,H*box.Height/height-1);
            partial.Face=box;
            if(partial.Accepted)return partial;
        }
        var first=Match(b,box);
        if(first.Accepted||first.Error>.15||first.Margin<.015)return first;
        // A rescaled one-pixel border can skew the two nearest rank scores.
        // Require a confident match to the same rank after a small crop change.
        foreach(var dy in new[]{-1,1,0})foreach(var dx in new[]{-1,1}){
            var sample=box;sample.Offset(dx,dy);
            if(!new Rectangle(Point.Empty,b.Size).Contains(sample))continue;
            var other=Match(b,sample);
            if(other.Accepted&&other.Id==first.Id){other.Face=box;return other;}
        }
        return first;
    }
    sealed class Pixels {
        public int Width,Height,Stride; public byte[] Data;
        public bool ReplayHand;
        public Pixels(Bitmap b) {
            Width=b.Width;Height=b.Height;
            var l=b.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{Stride=l.Stride;Data=new byte[Stride*Height];Marshal.Copy(l.Scan0,Data,0,Data.Length);}
            finally{b.UnlockBits(l);}
        }
        public bool Face(int x,int y) {
            int k=y*Stride+3*x,b=Data[k],g=Data[k+1],r=Data[k+2];
            return Math.Min(r,Math.Min(g,b))>=185&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<29||
                ReplayHand&&y>Height*.82&&r>=207&&r<=239&&g>=155&&g<=193&&r-g>=30&&Math.Abs(g-b)<9;
        }
        // Classify the two paper levels separately so a shaded edge cannot
        // join its bright neighbour into one double-width face.
        public int Paper(int x,int y,bool includeDim){
            if(Face(x,y))return 1;
            if(!includeDim)return 0;
            int k=y*Stride+3*x,b=Data[k],g=Data[k+1],r=Data[k+2];
            int low=Math.Min(r,Math.Min(g,b));
            return low>=80&&low<185&&Math.Max(r,Math.Max(g,b))-low<22?2:0;
        }
        public bool Gold(int x,int y) {
            int k=y*Stride+3*x;return Data[k+2]>190&&Data[k+1]>105&&Data[k+1]<211&&Data[k]<132&&Data[k+2]-Data[k+1]>39;
        }
        public bool Back(int x,int y){
            int k=y*Stride+3*x,b=Data[k],g=Data[k+1],r=Data[k+2];
            return r>190&&g>118&&r-g>18&&r-g<95&&g-b>26&&g-b<116;
        }
    }
    static bool HasReplayBar(Pixels p){
        // Three orange selector buttons in the screenshot's lower playback strip.
        int rows=0;
        for(int y=(int)(p.Height*.71);y<p.Height*.83;y+=2){
            bool aligned=true;
            foreach(double cx in new[]{.344,.464,.632}){
                int n=0;for(int i=-5;i<=5;i++)if(p.Gold((int)(p.Width*(cx+i*.003)),y))n++;
                if(n<9){aligned=false;break;}
            }
            if(aligned&&++rows>=Math.Max(3,p.Height/200))return true;
        }
        return false;
    }
    static List<Rectangle> FindRow(Pixels p,bool includeDim=false){
        var best=new List<Rectangle>();double high=-1;
        int min=Math.Max(16,(int)(p.Width*.029)),max=(int)(p.Width*.068);
        for(int y=(int)(p.Height*.76);y<p.Height-2;y+=Math.Max(1,p.Height/600)){
            var group=new List<Rectangle>();
            for(int x=0;x<p.Width;){
                int paper=p.Paper(x,y,includeDim);
                if(paper==0){x++;continue;}
                int start=x;while(x<p.Width&&p.Paper(x,y,includeDim)==paper)x++;
                int w=x-start;if(w<min||w>max)continue;
                if(p.ReplayHand&&group.Count==1&&group[0].X<p.Width*.091&&start>=p.Width*.095&&start<=p.Width*.136&&start-group[0].Right>w*.3)group.Clear();
                if(group.Count>0) {
                    var last=group[group.Count-1];
                    if(start-last.Right>w*.85||Math.Abs(last.Width-w)>w*.13)group.Clear();
                }
                group.Add(new Rectangle(start,y,w,1));
                if(group.Count>14||group.Count%3==0)continue;
                if((includeDim||group.Count<10)&&(group[0].X<p.Width*.095||group[0].X>p.Width*.136||w<p.Width*.043))continue;
                if(includeDim&&(group.Count%3!=2||group.Count>11||
                    !group.Any(r=>p.Paper(r.X,y,true)==2)||!group.Any(r=>p.Face(r.X,y))))continue;
                if(group[0].X>p.Width*.3||group[0].X<p.Width*.013)continue;
                double avg=group.Average(r=>r.Width);
                double score=group.Count*1000+avg-group.Average(r=>Math.Abs(r.Width-avg))*4;
                if(score>high){high=score;best=new List<Rectangle>(group);}
            }
        }
        var faces=new List<Rectangle>();
        if(best.Count==0)return faces;
        // A shaded tile's border has nearly the same luminance as its paper.
        // Only bright faces supply the vertical baseline and hover offsets.
        var anchors=includeDim?best.Where(r=>p.Face(r.X,r.Y)).ToList():best;
        int top=anchors.Select(r=>Edge(p,r,-1)).OrderBy(v=>v).ElementAt(anchors.Count/2);
        int bottom=anchors.Select(r=>Edge(p,r,1)).OrderBy(v=>v).ElementAt(anchors.Count/2);
        foreach(var r in best){
            int h=bottom-top+1;
            if(h<r.Width*1.17||h>r.Width*1.8)return new List<Rectangle>();
            int localTop=Edge(p,r,-1),localBottom=Edge(p,r,1);
            bool raised=(!includeDim||p.Face(r.X,r.Y))&&localTop<top-r.Width*.08&&top-localTop<r.Width*.46&&
                Math.Abs((localBottom-localTop+1)-h)<r.Width*.13;
            faces.Add(new Rectangle(r.X,raised?localTop:top,r.Width,raised?localBottom-localTop+1:h));
        }
        return faces;
    }
    static int Edge(Pixels p,Rectangle r,int dy){
        int last=r.Y,gap=0;
        for(int y=r.Y;y>=0&&y<p.Height&&Math.Abs(y-r.Y)<r.Width*1.83;y+=dy) {
            int hits=0;
            foreach(double fraction in new[]{.045,.08,.12,.88,.92,.955})
                if(p.Face(r.X+(int)(fraction*r.Width),y))hits++;
            if(hits>=2){last=y;gap=0;}
            else if(++gap>Math.Max(1,r.Width/45))break;
        }
        return last;
    }
    // Use the aligned bottom edges of two upright faces and one called
    // (sideways) face. A short hand alone is not evidence of a meld.
    TileGroup ReadGroup(Bitmap b,Pixels p,Rectangle hand,int right,int tolerance,List<Surface> support=null){
        int w=hand.Width;
        var best=new Dictionary<int,List<Rectangle>>();var quality=new Dictionary<int,double>();
        for(int y=hand.Bottom-(int)(w*.77);y<hand.Bottom-(int)(w*.38);y++){
            var runs=new List<Rectangle>();
            int end=Math.Min(p.Width,right+tolerance+1);
            for(int x=Math.Max(0,right-5*w);x<end;){
                bool back=p.Back(x,y);
                if(!back&&!p.Face(x,y)){x++;continue;}
                int start=x;while(x<end&&(back?p.Back(x,y):p.Face(x,y)))x++;
                if(x-start<w*.59 || x-start>w*1.12)continue;
                if(runs.Count>0 && start-runs.Last().Right>w*.18)runs.Clear();
                runs.Add(new Rectangle(start,y,x-start,1));
                if(Math.Abs(x-right)>tolerance)continue;
                foreach(int count in new[]{3,4}){
                    if(runs.Count<count)continue;
                    var part=runs.Skip(runs.Count-count).ToList();
                    int sideways=part.Count(t=>t.Width>w*.87);
                    if(sideways!=1&&!(count==4&&sideways==0))continue;
                    double s=part.Sum(t=>t.Width)+y*.025-.12*Math.Abs(right-x);
                    if(!best.ContainsKey(count)||s>quality[count]){quality[count]=s;best[count]=part;}
                }
            }
        }
        foreach(int count in new[]{4,3}){
          if(!best.ContainsKey(count))continue;
          var ids=new List<int>();int called=-1;Rectangle sidewaysFace=Rectangle.Empty;
          HandTile uncertain=null;int uncertainSlot=-1;
          foreach(var r in best[count]){
            bool side=r.Width>w*.87;int h=(int)Math.Round(w*(side?.59:.82));
            if(!side&&count==4&&p.Back(r.X+r.Width/2,r.Y)&&
                p.Back(r.X+r.Width/3,r.Y-h/3)&&p.Back(r.X+r.Width/2,r.Y-h/2)){ids.Add(-1);continue;}
            var t=ReadFlat(b,r,h,side);
            if(!t.Accepted&&t.Margin>.015&&t.Error<.14){
                foreach(int dx in new[]{1,-1}){
                    var offset=r;offset.Offset(dx,0);var alt=ReadFlat(b,offset,h,side);
                    if(alt.Accepted&&alt.Id==t.Id){t=alt;break;}
                }
            }
            // At small scales a one-pixel edge can make a rank ambiguous.
            // Corroborate it with the independent contour crop of this same
            // face. Never substitute a different tile or infer a missing one.
            if(support!=null&&!t.Accepted&&t.Error<.14&&count==3){
                var same=support.Where(s=>!s.Back&&(s.Box.Width>s.Box.Height*1.36)==side&&
                    Math.Abs(s.Box.Bottom-1-r.Y)<w*.12&&Math.Abs(s.Box.Height-h)<w*.15&&
                    Math.Abs(s.Box.Left+s.Box.Width*.5-(r.Left+r.Width*.5-.115*h))<w*.15).ToList();
                if(same.Count==1){
                    var other=SurfaceTile(p,same[0],side?RotateFlipType.Rotate90FlipNone:RotateFlipType.RotateNoneFlipNone,true);
                    if(other.Accepted&&other.Id!=t.Id)break;
                    if(other.Accepted)t=other;
                }
            }
            if(!t.Accepted){
                if(count!=3||uncertain!=null||t.Error>=.14||t.Margin<.015)break;
                uncertain=t;uncertainSlot=ids.Count;
            }
            ids.Add(t.Id);if(side){called=t.Id;sidewaysFace=r;}
          }
          if(ids.Count!=count)continue;
          if(called<0){
              var visible=ids.Where(id=>id>=0).ToArray();
              if(count!=4||visible.Length!=2||Tiles.Base(visible[0])!=Tiles.Base(visible[1]))continue;
              ids=ids.Select(id=>id<0?Tiles.Base(visible[0]):id).ToList();
          }else if(ids.Any(id=>id<0))continue;
          if(uncertain!=null){
              bool ambiguous=false;
              for(int other=0;other<37;other++){
                  if(other==uncertain.Id||uncertain.Scores[other]-uncertain.Error>=.032)continue;
                  var candidate=ids.ToArray();candidate[uncertainSlot]=other;
                  if(LegalGroup(candidate)){ambiguous=true;break;}
              }
              if(ambiguous)continue;
          }
          int[] k=ids.Select(Tiles.Base).OrderBy(id=>id).ToArray();
          if(LegalGroup(ids)){
              if(count==3&&k[0]==k[2]&&called>=0){
                  int h=(int)Math.Round(w*.59);
                  for(int dy=h;dy<=h+w*.15;dy+=2){
                      var r=sidewaysFace;r.Offset(-(int)Math.Round(.23*dy),-dy);
                      if(!p.Face(r.X+3,r.Y-1)||!p.Face(r.Right-4,r.Y-1))continue;
                      var extra=ReadFlat(b,r,h,true);
                      if(extra.Accepted&&Tiles.Base(extra.Id)==k[0]){ids.Add(extra.Id);break;}
                  }
              }
              return new TileGroup{Ids=ids.ToArray(),Called=called,Left=best[count][0].X};
          }
        }
        return null;
    }
    static bool LegalGroup(IEnumerable<int> ids){
        int[] k=ids.Select(Tiles.Base).OrderBy(id=>id).ToArray();
        return k[0]==k[k.Length-1] || (k.Length==3&&k[2]<27&&k[0]/9==k[2]/9&&k[1]==k[0]+1&&k[2]==k[1]+1);
    }
    HandTile ReadFlat(Bitmap b,Rectangle baseline,int h,bool sideways){
        using(var face=new Bitmap(baseline.Width,h)){
            using(var g=Graphics.FromImage(face)){
                float x=-baseline.X+.23f*baseline.Y,y=h-1-baseline.Y;
                var points=new[]{new PointF(x,y),new PointF(x+b.Width,y),new PointF(x-.23f*b.Height,y+b.Height)};
                g.DrawImage(b,points);
            }
            if(sideways)face.RotateFlip(RotateFlipType.Rotate90FlipNone);
            return Match(face,new Rectangle(Point.Empty,face.Size),true);
        }
    }
    void ReadGroups(Bitmap b,Pixels p,Frame f,List<Rectangle> row){
        if(row.Count==0)return;
        int expected=(14-row.Count)/3;
        if(expected<=0||expected>4||row[0].X<p.Width*.08||row[0].X>p.Width*.15)return;
        List<Surface> baseline;
        ReadVisibleGroups(b,p,f,row,out baseline);
        if(f.CheckedLayout)return;
        // Blank upright and sideways faces can pick up a dark edge when a
        // baseline crop is resized. Their measured face silhouettes are stronger evidence.
        if(f.Groups.Any(g=>g.Ids.All(id=>id==31)))return;
        int w=row[0].Width,right=(int)(p.Width*.947),tolerance=(int)(p.Width*.012);
        var groups=new List<TileGroup>();
        for(int i=0;i<expected;i++){
            var group=ReadGroup(b,p,row[0],right,tolerance);
            if(group==null&&!f.Replay&&f.Groups.Count==0){
                var anchor=row[0];
                anchor.Y=row.Select(r=>r.Bottom).OrderBy(y=>y).ElementAt(row.Count/2)-anchor.Height;
                group=ReadGroup(b,p,anchor,right,tolerance,baseline);
            }
            if(group==null)return;
            groups.Add(group);right=group.Left-(int)(w*.14);tolerance=(int)(w*.34);
        }
        f.Groups=groups;f.Meld=groups.SelectMany(g=>g.Ids).ToArray();
    }
    public HandTile At(Bitmap b,Rectangle box){
        if(box.Width<5||!new Rectangle(Point.Empty,b.Size).Contains(box))return null;
        var backgrounds=new List<int>();
        for(int n=1;n<10;n++){
            var p=b.GetPixel(box.X+box.Width*n/10,box.Y+Math.Max(1,box.Height/22));
            backgrounds.Add(Math.Min(p.R,Math.Min(p.G,p.B)));
        }
        int level=backgrounds.OrderBy(x=>x).ElementAt(6);
        if(level<66)return null;
        if(level>=180)return Standing(b,box);
        using(var patch=b.Clone(box,PixelFormat.Format24bppRgb)){
            using(var clean=new Bitmap(patch.Width,patch.Height))
            using(var g=Graphics.FromImage(clean))
            using(var attr=new ImageAttributes()){
                float gain=222f/level;var matrix=new ColorMatrix();
                matrix.Matrix00=matrix.Matrix11=matrix.Matrix22=gain;attr.SetColorMatrix(matrix);
                var r=new Rectangle(Point.Empty,box.Size);g.DrawImage(patch,r,0,0,box.Width,box.Height,GraphicsUnit.Pixel,attr);
                var t=Match(clean,r);t.Face=box;t.Disabled=true;return t;
            }
        }
    }
    public Frame RepairAfterCall(Bitmap b,Frame previous,int length){
        var f=new Frame();if(length<1||length>previous.Row.Count)return f;
        var row=previous.Row.Take(length).Select(t=>t.Face).ToList();
        var p=new Pixels(b);f.Replay=HasReplayBar(p);
        foreach(var r in row){if(!new Rectangle(Point.Empty,b.Size).Contains(r))return f;var t=CurrentFace(b,p,r,true);if(t==null)return f;f.Row.Add(t);}
        ReadGroups(b,p,f,row);return f;
    }
    HandTile OptionFace(Bitmap b,Rectangle box){
        var tile=Match(b,box);
        return tile.Accepted?tile:Match(b,box,true,true);
    }
    public List<HandTile[]> OptionPairs(Bitmap b){
        var v=ButtonReader.Viewport(b.Size);var p=new Pixels(b);
        var area=new Rectangle(v.X+v.Width/6,v.Y+(int)(v.Height*.57),v.Width*2/3,(int)(v.Height*.275));
        int w=area.Width,h=area.Height;var visited=new bool[w*h];var queue=new int[w*h];
        var found=new List<HandTile>();
        for(int sy=0;sy<h;sy++)for(int sx=0;sx<w;sx++){
            int start=sy*w+sx;if(visited[start]||!p.Face(area.X+sx,area.Y+sy))continue;
            int n=1,read=0,l=sx,r=sx,t=sy,d=sy;queue[0]=start;visited[start]=true;
            while(read<n){
                int i=queue[read++],x=i%w,y=i/w;
                l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);d=Math.Max(d,y);
                for(int k=0;k<4;k++){
                    int xx=x+(k==0?-1:k==1?1:0),yy=y+(k==2?-1:k==3?1:0);
                    if(xx<0||yy<0||xx>=w||yy>=h)continue;
                    int next=yy*w+xx;if(visited[next])continue;
                    visited[next]=true;if(p.Face(area.X+xx,area.Y+yy))queue[n++]=next;
                }
            }
            var box=Rectangle.FromLTRB(area.X+l,area.Y+t,area.X+r+1,area.Y+d+1);
            // At small scales antialiasing can join the paper of two adjacent
            // cards. Both halves must independently match real tile faces.
            int half=box.Width/2;
            if(half>=v.Width*.019&&half<=v.Width*.054&&box.Height>=half*1.16&&box.Height<=half*1.72&&
               n>=box.Width*box.Height*.40){
                var left=OptionFace(b,new Rectangle(box.X,box.Y,half,box.Height));
                var right=OptionFace(b,new Rectangle(box.X+half,box.Y,box.Width-half,box.Height));
                if(left.Accepted&&right.Accepted&&!(left.Id==31&&right.Id==31)){
                    found.Add(left);found.Add(right);continue;
                }
            }
            if(box.Width<v.Width*.019||box.Width>v.Width*.055||box.Height<box.Width*1.05||
               box.Height>box.Width*1.85||n<box.Width*box.Height*.30)continue;
            found.Add(OptionFace(b,box));
        }
        var pairs=new List<HandTile[]>();
        while(found.Count>0){
            var first=found.OrderBy(t=>t.Face.Top).First();
            var row=found.Where(t=>Math.Abs(t.Face.Top-first.Face.Top)<=first.Face.Height*.16&&
                Math.Abs(t.Face.Width-first.Face.Width)<=first.Face.Width*.22).OrderBy(t=>t.Face.Left).ToList();
            foreach(var t in row)found.Remove(t);
            for(int i=0;i<row.Count;){
                int end=i+1;
                while(end<row.Count&&row[end].Face.Left-row[end-1].Face.Right<=first.Face.Width*.36)end++;
                if(end-i==2)pairs.Add(new[]{row[i],row[i+1]});
                i=end;
            }
        }
        return pairs;
    }
    HandTile CurrentFace(Bitmap b,Pixels pixels,Rectangle r,bool allowDim){
        var tile=allowDim?At(b,r):Standing(b,r);
        if(tile==null||!tile.Accepted){
            // Hovering and call animations can lift a face clear of the common baseline.
            for(int y=Math.Max(0,r.Top-r.Height);y<r.Top;y+=Math.Max(1,r.Width/9)){
                var line=new Rectangle(r.Left,y,r.Width,1);
                if(!pixels.Face(r.Left+r.Width/12,y)||!pixels.Face(r.Right-1-r.Width/12,y))continue;
                int top=Edge(pixels,line,-1),bottom=Edge(pixels,line,1);
                if(Math.Abs(bottom-top+1-r.Height)>r.Height*.13)continue;
                var actual=Standing(b,new Rectangle(r.Left,top,r.Width,bottom-top+1));
                if(actual.Accepted){tile=actual;break;}
            }
        }
        return tile;
    }
    HandTile ReplayFace(Bitmap b,Rectangle box,int rows){
        var first=Match(b,box,false,false,rows);
        if(first.Accepted||first.Margin<.08)return first;
        // A moving shine can bleach a stripe of any glyph. Both the full
        // face and the pixels outside that stripe must identify the same tile.
        using(var small=new Bitmap(W,H))
        using(var g=Graphics.FromImage(small)){
            g.DrawImage(b,new Rectangle(0,0,W,H),box,GraphicsUnit.Pixel);
            var observed=Features(b,box);var mask=new bool[W*H];int bright=0;
            for(int y=1;y<rows-1;y++)for(int x=1;x<W-1;x++){
                var p=small.GetPixel(x,y);
                mask[y*W+x]=p.R>229&&p.G>228&&p.B>228;
                if(mask[y*W+x])bright++;
            }
            if(bright<W||bright>W*rows*.45)return first;
            var scores=Enumerable.Repeat(2.0,37).ToArray();
            for(int i=0;i<library.Length;i++){
                double error=0,power=0;var pattern=library[i];
                for(int k=0;k<rows*W*3;k++)if(!mask[k/3]){
                    double a=observed[k],v=pattern[k];error+=(a-v)*(a-v);power+=a*a+v*v;
                }
                int id=i<37?i:Extra[i-37];
                scores[id]=Math.Min(scores[id],error/(power+1.4));
            }
            double best=scores[first.Id],margin=scores.Where((d,i)=>i!=first.Id).Min()-best;
            if(best<.15&&margin>.07)return new HandTile{Id=first.Id,Face=box,Error=best,Margin=margin};
            return first;
        }
    }
    HandTile ReplayTile(Bitmap b,Rectangle box){
        // MAKA's orange played-tile label covers the bottom of the glyph.
        int rows=H;
        for(int y=box.Top+box.Height/2;y<box.Bottom;y+=Math.Max(1,box.Height/64)){
            int orange=0;
            for(int n=1;n<10;n++){
                var p=b.GetPixel(box.X+box.Width*n/10,y);
                if(p.R>195&&p.G>55&&p.G<165&&p.R-p.G>80&&p.G-p.B>35)orange++;
            }
            if(orange>=6){rows=(y-box.Top)*H/box.Height-1;break;}
        }
        var paper=b.GetPixel(box.X+box.Width/10,box.Top+box.Height/12);
        bool tinted=paper.R>200&&paper.R-paper.G>30&&Math.Abs(paper.G-paper.B)<10;
        if(rows==H&&!tinted){
            var normal=Standing(b,box);
            return normal.Accepted?normal:ReplayFace(b,box,rows);
        }
        if(!tinted)return Match(b,box,false,false,rows);
        using(var patch=b.Clone(box,PixelFormat.Format24bppRgb))
        using(var clean=new Bitmap(box.Width,box.Height))
        using(var g=Graphics.FromImage(clean))
        using(var attr=new ImageAttributes()){
            var matrix=new ColorMatrix();matrix.Matrix11=(float)paper.R/Math.Max(1,(int)paper.G);
            matrix.Matrix22=(float)paper.R/Math.Max(1,(int)paper.B);attr.SetColorMatrix(matrix);
            var area=new Rectangle(Point.Empty,box.Size);
            g.DrawImage(patch,area,0,0,box.Width,box.Height,GraphicsUnit.Pixel,attr);
            var t=ReplayFace(clean,area,rows);t.Face=box;return t;
        }
    }
    void ReplayDraw(Bitmap b,Pixels p,List<Rectangle> row){
        if(row.Count!=13)return;
        var last=row.Last();int w=last.Width,begin=last.Right+w/4,end=last.Right+2*w;
        if(end>=p.Width)return;
        for(int y=last.Top+2;y<last.Bottom-2;y+=Math.Max(1,w/20)){
            int x=begin;
            while(x<end){
                while(x<end&&!p.Face(x,y))x++;
                int left=x;
                while(x<end&&p.Face(x,y))x++;
                if(Math.Abs(x-left-w)>w*.09||left-last.Right>w*.68)continue;
                var face=new Rectangle(left,last.Y,x-left,last.Height);
                if(!ReplayTile(b,face).Accepted)continue;
                int top=Edge(p,new Rectangle(left,y,x-left,1),-1),bottom=Edge(p,new Rectangle(left,y,x-left,1),1);
                if(Math.Abs(top-last.Top)>w*.12||Math.Abs(bottom-last.Bottom)>w*.12)continue;
                row.Add(face);return;
            }
        }
    }
    // A kuikae restriction may dim even the very first or last slot. A
    // bright-only prefix of 10/7/4/1 tiles can itself look like a valid wait.
    // Reconstruct strictly from this capture, including after a reset.
    Frame ReadDimCall(Bitmap b,Pixels pixels,Frame original){
        var row=FindRow(pixels,true);
        if(row.Count==0)return original;
        if(original.Valid&&row.Count!=original.Row.Count+1)return original;
        var candidate=new Frame();
        for(int i=0;i<row.Count;i++){
            var r=row[i];
            if(i>0&&r.Left-row[i-1].Right>=r.Width*.15)return original;
            var tile=CurrentFace(b,pixels,r,true);
            if(tile==null||!tile.Accepted)return original;
            candidate.Row.Add(tile);
        }
        if(!candidate.Row.Any(t=>t.Disabled)||candidate.Row.All(t=>t.Disabled))return original;
        if(original.Valid&&(!candidate.Row.Last().Disabled||
            !candidate.Ids.Take(original.Row.Count).SequenceEqual(original.Ids)))return original;
        ReadGroups(b,pixels,candidate,row);
        if(!candidate.Valid||candidate.Waiting||candidate.Groups.Last().Ids.Length!=3)return original;
        if(original.Valid&&(!candidate.Meld.SequenceEqual(original.Meld)||
            !candidate.Groups.Select(g=>g.Called).SequenceEqual(original.Groups.Select(g=>g.Called))))return original;
        return candidate;
    }
    public Frame Read(Bitmap b) {
        var f=new Frame();if(b.Width<380||b.Height<210)return f;
        var pixels=new Pixels(b);f.Replay=HasReplayBar(pixels);
        pixels.ReplayHand=f.Replay;
        var row=FindRow(pixels);
        if(f.Replay)ReplayDraw(b,pixels,row);
        foreach(var r in row){
            var t=f.Replay?ReplayTile(b,r):null;
            f.Row.Add(t!=null&&t.Accepted?t:CurrentFace(b,pixels,r,false));
        }
        pixels.ReplayHand=false;
        // A toolbar edge can extend the detected row by one at the left.
        // Drop it only when the remaining row starts at the real hand anchor
        // and independently agrees with every visible meld.
        if(row.Count>=2&&!f.Row[0].Accepted&&row[0].X<b.Width*.091&&row[1].X>=b.Width*.095&&row[1].X<=b.Width*.136){
            var shorter=new Frame();shorter.Row.AddRange(f.Row.Skip(1));ReadGroups(b,pixels,shorter,row.Skip(1).ToList());
            if(shorter.Valid&&(shorter.Waiting||shorter.Groups.Count>0)){f.Row=shorter.Row;row.RemoveAt(0);}
        }
        ReadGroups(b,pixels,f,row);
        if(!f.Replay&&(!f.Valid||f.Waiting&&f.Open>0))f=ReadDimCall(b,pixels,f);
        if(f.Row.Count>0){
            var view=ButtonReader.Viewport(b.Size);var sideways=new bool[4];
            f.Rivers=ReadRivers(b,pixels,sideways,f.UnreadRiverPlaces);
            f.OpponentGroups=ReadOpponents(b,pixels);
            f.Riichi=ReadSticks(view,pixels);
            for(int seat=0;seat<4;seat++)if(RedWhiteDeposit(view,pixels,seat)||ScrollDeposit(view,pixels,seat)||sideways[seat]&&ColoredStick(view,pixels,seat))f.Riichi[seat]=true;
            f.SeatWind=ReadSeatWind(view,pixels);f.RoundWind=ReadRoundWind(view,pixels);f.ObservedWall=ReadWall(view,pixels);
            ReadIndicators(b,pixels,f);f.Table=ReadTableState(view,pixels);
        }
        return f;
    }
}
}

