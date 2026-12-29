using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace RiichiDesk {
public sealed class RiverTile {
    public int Seat,Id; // self, left, opposite, right
    public bool Highlighted;
    public Point Position; // hundredths of one percent of the viewport
}
public sealed class RiverLedger {
    sealed class Slot {
        public RiverTile Tile;public int Missing;public bool InMeld;
    }
    sealed class Claim {public int Id,Seat,Frames;}
    readonly List<Claim> claims=new List<Claim>();
    readonly List<Slot> slots=new List<Slot>();
    readonly List<RiverTile> retired=new List<RiverTile>();
    readonly Dictionary<int,RiverTile> discardsBySeat=new Dictionary<int,RiverTile>();
    readonly int[] stickFrames=new int[4];
    sealed class Glint { public int Id;public int[] Baseline;public bool Raised; }
    readonly Dictionary<Rectangle,Glint> glints=new Dictionary<Rectangle,Glint>();
    readonly HashSet<int> flashing=new HashSet<int>();
    int[] indicators=new int[0];
    public void ObserveGlints(Frame f,Bitmap image){
        if(f.Row.Count==0){glints.Clear();return;}
        var present=new HashSet<Rectangle>();
        foreach(var tile in f.Row){
            Rectangle r=tile.Face;if(r.IsEmpty||tile.Disabled||(tile.Accepted&&tile.Id>=34))continue;
            present.Add(r);var sample=new int[48];
            for(int i=0;i<48;i++){
                var c=image.GetPixel(r.X+(2+i%6)*r.Width/9,r.Y+(2+i/6)*r.Height/11);
                sample[i]=c.ToArgb();
            }
            Glint entry;
            if(!glints.TryGetValue(r,out entry)||(tile.Accepted&&entry.Id!=tile.Id)){
                if(f.Valid&&tile.Accepted)glints[r]=new Glint{Id=tile.Id,Baseline=sample};continue;
            }
            int same=0,bright=0,dark=0;
            for(int i=0;i<48;i++){
                var a=Color.FromArgb(entry.Baseline[i]);var c=Color.FromArgb(sample[i]);
                int delta=c.R+c.G+c.B-a.R-a.G-a.B;
                if(Math.Abs(c.R-a.R)+Math.Abs(c.G-a.G)+Math.Abs(c.B-a.B)<42)same++;
                if(delta>150&&c.R>=218&&c.G>=190&&c.B>=95)bright++;
                if(delta< -150)dark++;
            }
            if(same>=26&&bright>=3&&bright<=17&&dark<=1)entry.Raised=true;
            else if(f.Valid&&tile.Accepted&&same>=44&&entry.Raised){flashing.Add(entry.Id);entry.Raised=false;}
            else if(tile.Accepted&&(same<20||dark>=3)){entry.Baseline=sample;entry.Raised=false;}
        }
        foreach(var k in glints.Keys.Where(k=>!present.Contains(k)).ToList())glints.Remove(k);
        f.FlashDora=flashing.OrderBy(i=>i).ToArray();
    }
    int[] earlierCalls=new int[136],priorHand;
    readonly List<TileGroup> publicGroups=new List<TileGroup>();
    public void Reset(){slots.Clear();retired.Clear();claims.Clear();publicGroups.Clear();discardsBySeat.Clear();Array.Clear(stickFrames,0,4);earlierCalls=new int[136];priorHand=null;indicators=new int[0];glints.Clear();flashing.Clear();}
    public static bool SamePlace(RiverTile a,RiverTile b){
        return a.Seat==b.Seat&&Math.Abs(a.Position.X-b.Position.X)<95&&Math.Abs(a.Position.Y-b.Position.Y)<115;
    }
    public void Update(Frame f){
        if(!f.Valid)return;
        var hand=Tiles.Counts(f.Ids);
        // A fresh deal can arrive before the result panel was sampled.
        if(priorHand!=null&&f.Open==0&&f.Rivers.Count<=4&&
           priorHand.Zip(hand,(a,b)=>Math.Max(0,b-a)).Sum()>=5)Reset();
        bool following=priorHand!=null;priorHand=hand;
        if(f.Indicators.Length>=indicators.Length)indicators=f.Indicators;
        for(int seat=0;seat<4;seat++)if(stickFrames[seat]<2)stickFrames[seat]=f.Riichi[seat]?stickFrames[seat]+1:0;
        foreach(var slot in slots)slot.Missing=Math.Min(99,slot.Missing+1);
        foreach(var tile in f.Rivers){
            discardsBySeat[tile.Seat*34+tile.Id]=tile;
            var slot=slots.FirstOrDefault(s=>SamePlace(s.Tile,tile));
            if(slot==null){slots.Add(new Slot{Tile=tile});continue;}
            if(slot.Tile.Id!=tile.Id||slot.InMeld){
                if(slot.Missing>=3&&!slot.InMeld&&slot.Tile.Id!=tile.Id)retired.Add(slot.Tile);
                slot.InMeld=false;
            }
            slot.Tile=tile;slot.Missing=0;
        }
        ProjectGroups(f);publicGroups.Clear();publicGroups.AddRange(f.OpponentGroups);
        var calls=new int[136];
        foreach(var g in f.Groups.Concat(f.OpponentGroups))if(g.Called>=0)calls[g.Seat*34+Tiles.Base(g.Called)]++;
        if(following)for(int id=0;id<calls.Length;id++)for(int k=earlierCalls[id];k<calls[id];k++)
            claims.Add(new Claim{Id=id%34,Seat=id/34,Frames=4});
        foreach(var claim in claims.ToArray()){
            var taken=slots.Where(s=>!s.InMeld&&s.Missing>0&&s.Missing<=4&&s.Tile.Seat!=claim.Seat&&s.Tile.Id==claim.Id)
                .OrderBy(s=>s.Missing).FirstOrDefault();
            if(taken!=null)taken.InMeld=true;
            if(taken!=null||--claim.Frames==0)claims.Remove(claim);
        }
        earlierCalls=calls;Project(f);
    }
    public void Project(Frame f){
        ProjectGroups(f);
        if(f.Indicators.Length<indicators.Length){f.Indicators=indicators;f.FullPanel=false;}
        f.FlashDora=flashing.OrderBy(x=>x).ToArray();
        for(int seat=0;seat<4;seat++)if(stickFrames[seat]>=2)f.Riichi[seat]=true;
        var absent=slots.Where(s=>!s.InMeld&&!f.Rivers.Any(t=>SamePlace(t,s.Tile))).Select(s=>s.Tile.Id);
        f.PastRiver=absent.Concat(retired.Select(t=>t.Id)).ToArray();
        f.EarlierDiscards=discardsBySeat.Values.ToList();
    }
    void ProjectGroups(Frame f){
        for(int seat=1;seat<4;seat++){
            var previous=publicGroups.Where(g=>g.Seat==seat).ToList();
            if(previous.Sum(g=>g.Ids.Length)<=f.OpponentGroups.Where(g=>g.Seat==seat).Sum(g=>g.Ids.Length))continue;
            f.OpponentGroups=f.OpponentGroups.Where(g=>g.Seat!=seat).Concat(previous).ToList();
        }
    }
}
public partial class Vision {
    readonly Dictionary<ulong,HandTile> surfaceCache=new Dictionary<ulong,HandTile>();
    public void ClearBoardCache(){surfaceCache.Clear();}
    sealed class Surface {
        public Rectangle Box;
        public int[] Left,Right;
        public bool Back;public byte Shade;
    }
    static Rectangle Area(Rectangle view,double x,double y,double w,double h){
        return new Rectangle(view.X+(int)(view.Width*x),view.Y+(int)(view.Height*y),
            (int)(view.Width*w),(int)(view.Height*h));
    }
    void ReadIndicators(Bitmap b,Pixels p,Frame f){
        var view=ButtonReader.Viewport(b.Size);int w=view.Width;
        var faces=Surfaces(p,Area(view,.001,.015,.17,.132),(int)(w*.021),(int)(w*.034),(int)(w*.027),(int)(w*.049),true);
        var ids=new List<int>();bool backs=false;
        for(int i=0;i<5;i++){
            double cx=view.Left+(.026+i*.0295)*w;
            var face=faces.Where(s=>Math.Abs(s.Box.Left+s.Box.Width*.5-cx)<w*.008&&s.Box.Height>s.Box.Width*1.1)
                .OrderBy(s=>Math.Abs(s.Box.Left+s.Box.Width*.5-cx)).FirstOrDefault();
            if(face==null)break;
            if(face.Back)backs=true;
            else{
                if(backs)break;
                var t=SurfaceTile(p,face,RotateFlipType.RotateNoneFlipNone);
                if(!t.Accepted)t=Standing(b,face.Box);
                if(!t.Accepted)break;
                ids.Add(t.Id);
            }
            if(i==4&&ids.Count>0)f.FullPanel=true;
        }
        f.Indicators=ids.ToArray();
    }
    // Each connected light face supplies its own scanline extents. Normalize
    // these before matching so oblique edges do not become ink on a white tile.
    static List<Surface> Surfaces(Pixels p,Rectangle region,int minW,int maxW,int minH,int maxH,bool backs=false,bool tinted=false){
        int w=region.Width,h=region.Height;
        var mask=new byte[w*h];var queue=new int[mask.Length];
        var result=new List<Surface>();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int k=(region.Y+y)*p.Stride+3*(region.X+x);
            int blue=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
            int low=Math.Min(r,Math.Min(g,blue)),high=Math.Max(r,Math.Max(g,blue));
            if(low>=202&&high-low<29)mask[y*w+x]=1;
            else if(backs&&p.Back(region.X+x,region.Y+y))mask[y*w+x]=2;
            else if(tinted&&low>=168&&high<=187&&high-low<=7)mask[y*w+x]=3;
            else if(tinted&&r>=207&&r<=236&&g>=158&&g<=188&&r-g>=32&&Math.Abs(g-blue)<=7)mask[y*w+x]=4;
        }
        for(int start=0;start<mask.Length;start++){
            byte color=mask[start];if(color==0)continue;
            int n=1,read=0,l=w,r=0,t=h,d=0;queue[0]=start;mask[start]=0;
            while(read<n){
                int at=queue[read++],x=at%w,y=at/w;
                l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);d=Math.Max(d,y);
                if(x>0&&mask[at-1]==color){mask[at-1]=0;queue[n++]=at-1;}
                if(x+1<w&&mask[at+1]==color){mask[at+1]=0;queue[n++]=at+1;}
                if(y>0&&mask[at-w]==color){mask[at-w]=0;queue[n++]=at-w;}
                if(y+1<h&&mask[at+w]==color){mask[at+w]=0;queue[n++]=at+w;}
            }
            int width=r-l+1,height=d-t+1;
            if(width<minW||width>maxW||height<minH||height>maxH||n<width*height*.29||
               l==0||t==0||r==w-1||d==h-1)continue;
            var face=new Surface{Box=new Rectangle(l+region.X,t+region.Y,width,height),
                Left=Enumerable.Repeat(r+1,height).ToArray(),Right=new int[height],Back=color==2,Shade=color};
            for(int i=0;i<n;i++){
                int y=queue[i]/w-t,x=queue[i]%w+region.X;
                if(face.Right[y]==0)face.Left[y]=x;
                face.Left[y]=Math.Min(face.Left[y],x);face.Right[y]=Math.Max(face.Right[y],x);
            }
            result.Add(face);
        }
        return result;
    }
    HandTile SurfaceTile(Pixels p,Surface face,RotateFlipType orientation,bool meld=false){
        var box=face.Box;
        ulong hash=(ulong)((int)orientation+1+8*face.Shade+(meld?64:0));
        unchecked{
            hash=(hash*1099511628211UL)^(uint)box.Width;
            hash=(hash*1099511628211UL)^(uint)box.Height;
            for(int y=0;y<box.Height;y++){
                hash=(hash*1099511628211UL)^(uint)(face.Right[y]-face.Left[y]+1);
                int k=(box.Y+y)*p.Stride+3*box.X,end=k+3*box.Width;
                for(;k<end;k+=3)hash=(hash*1099511628211UL)^((uint)p.Data[k]<<16|(uint)p.Data[k+1]<<8|p.Data[k+2]);
            }
        }
        HandTile hit;
        if(surfaceCache.TryGetValue(hash,out hit))return hit;
        hit=ClassifySurface(p,face,orientation,meld);
        if(surfaceCache.Count>=768)surfaceCache.Clear();
        surfaceCache[hash]=hit;return hit;
    }
    static Bitmap FlatFace(Pixels p,Surface face,RotateFlipType orientation){
        var box=face.Box;
        var flat=new Bitmap(box.Width,box.Height);
        for(int y=0;y<flat.Height;y++){
            int row=Math.Min(box.Height-1,(int)((.045+.91*(y+.5)/flat.Height)*box.Height));
            int left=face.Left[row],width=face.Right[row]-left+1;
            for(int x=0;x<flat.Width;x++){
                int px=width<box.Width*.72?box.Left+(int)(box.Width*(.08+.84*(x+.5)/flat.Width)):
                    left+(int)(width*(.045+.91*(x+.5)/flat.Width));
                int k=(box.Y+row)*p.Stride+3*px;
                int r=p.Data[k+2],g=p.Data[k+1],blue=p.Data[k];
                if(face.Shade==3){r=Math.Min(255,r*5/4);g=Math.Min(255,g*5/4);blue=Math.Min(255,blue*5/4);}
                if(face.Shade==4){g=Math.Min(255,g*223/174);blue=Math.Min(255,blue*221/172);}
                flat.SetPixel(x,y,Color.FromArgb(r,g,blue));
            }
        }
        flat.RotateFlip(orientation);
        return flat;
    }
    HandTile ClassifySurface(Pixels p,Surface face,RotateFlipType orientation,bool meld){
        using(var flat=FlatFace(p,face,orientation)){
            var first=Match(flat,new Rectangle(Point.Empty,flat.Size),true,true,H,meld);
            if(first.Accepted)return first;
            using(var normalized=new Bitmap(flat,48,64)){
                var alternate=Match(normalized,new Rectangle(Point.Empty,normalized.Size),true,true,H,meld);
                if(alternate.Accepted&&(alternate.Id==first.Id||alternate.Error+.045<first.Error))return alternate;
            }
            return first;
        }
    }
    List<RiverTile> ReadRivers(Bitmap b,Pixels p,bool[] declarations){
        var result=new List<RiverTile>();var view=ButtonReader.Viewport(b.Size);int w=view.Width;
        var areas=new[]{Area(view,.36,.49,.34,.28),Area(view,.18,.25,.23,.27),
            Area(view,.36,.065,.26,.22),Area(view,.585,.25,.23,.27)};
        var orientations=new[]{RotateFlipType.RotateNoneFlipNone,RotateFlipType.Rotate270FlipNone,
            RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate90FlipNone};
        for(int seat=0;seat<4;seat++){
            var surfaces=Surfaces(p,areas[seat],(int)(w*.019),(int)(w*.050),(int)(w*.013),(int)(w*.044),false,true);
            foreach(var surface in surfaces){
                var box=surface.Box;
                if(surface.Shade==3&&surfaces.Any(s=>s.Shade!=3&&Overlap(s.Box,box)>.35))continue;
                bool side=seat==1||seat==3;
                double ratio=(double)box.Width/box.Height;
                bool sideways=side?ratio<1.4:ratio>1.48;
                if(ratio<.70||ratio>2.65)continue;
                var rot=orientations[seat];
                if(sideways)rot=(RotateFlipType)(((int)rot+1)%4);
                var tile=SurfaceTile(p,surface,rot);
                if(sideways&&!tile.Accepted)tile=SurfaceTile(p,surface,(RotateFlipType)(((int)rot+2)%4));
                // A turned river tile locates the declaring seat even when
                // the customized deposit stick has a thin, coloured body.
                if(sideways&&surface.Shade==1&&(tile.Accepted||tile.Error<.28)&&
                   (side?ratio<1.34:ratio>1.55))declarations[seat]=true;
                if(!tile.Accepted)continue;
                int glow=0;
                for(int dy=0;dy<=w/55;dy+=Math.Max(1,w/1000)){
                    int line=0;
                    for(int dx=1;dx<=7;dx++){
                        int x=box.Left+dx*box.Width/8,y=box.Bottom+dy,k=y*p.Stride+x*3;
                        if(p.Data[k+1]>145&&p.Data[k+1]-p.Data[k]>80&&p.Data[k+1]-p.Data[k+2]>18)line++;
                    }
                    glow=Math.Max(glow,line);
                }
                result.Add(new RiverTile{Seat=seat,Id=Tiles.Base(tile.Id),Highlighted=glow>=5,Position=new Point(
                    (box.Left+box.Width/2-view.Left)*10000/w,(box.Top+box.Height/2-view.Top)*10000/view.Height)});
            }
        }
        return result;
    }
    static double Overlap(Rectangle a,Rectangle b){
        var common=Rectangle.Intersect(a,b);
        return (double)common.Width*common.Height/(b.Width*b.Height);
    }
    static bool[] ReadSticks(Rectangle view,Pixels pixels){
        // Check the light body, not the turn indicator, the point total, or
        // the centre decoration (which changes with the player's stick skin).
        double[] cx={.498,.428,.498,.569},cy={.477,.400,.314,.402};
        var seen=new bool[4];
        for(int seat=0;seat<4;seat++){
            bool vertical=(seat%2==1);
            for(int dx=-1;dx<=1&&!seen[seat];dx++)for(int dy=-1;dy<=1&&!seen[seat];dy++){
                int body=0,edge=0,start=0,end=0;
                for(int along=-4;along<=4;along++)for(int across=-1;across<=1;across++){
                    double u=along*.0039,v=across*.0027;
                    int x=view.X+(int)((cx[seat]+dx*.002+(vertical?v:u))*view.Width);
                    int y=view.Y+(int)((cy[seat]+dy*.003)*view.Height+(vertical?u:v)*view.Width);
                    if(StickWhite(pixels,x,y)){body++;if(along<=-3)start++;if(along>=3)end++;}
                    if(across!=0&&StickWhite(pixels,x+(vertical?across*view.Width/113:0),y+(vertical?0:across*view.Width/113)))edge++;
                }
                seen[seat]=body>=17&&edge<=6&&start>=3&&end>=3;
            }
        }
        return seen;
    }
    static bool ColoredStick(Rectangle view,Pixels p,int seat){
        double[] cx={.498,.428,.498,.569},cy={.477,.400,.314,.402};
        bool vertical=seat%2==1;
        int span=(int)(view.Width*.047),width=(int)(view.Width*.024);
        int x0=view.X+(int)(cx[seat]*view.Width),y0=view.Y+(int)(cy[seat]*view.Height);
        int warm=0,pale=0,rows=0;
        for(int i=-span*2/3;i<=span/2;i+=Math.Max(1,span/28)){
            int red=0,gold=0;
            for(int j=-width/2;j<=width/2;j++){
                int x=x0+(vertical?j:i),y=y0+(vertical?i:j),k=y*p.Stride+3*x;
                int r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
                if(r>180&&r-g>61&&g>b+12)red++;
                else if(r>194&&g>=151&&r-g>=13&&r-g<=74&&g>b+33)gold++;
            }
            if(red+gold<1||red+gold>width*.45)continue;
            rows++;if(red>=2)warm++;if(gold>=2)pale++;
        }
        return rows>=13&&warm>=4&&pale>=4;
    }
    static int ReadSeatWind(Rectangle view,Pixels p){
        double[] cx={.428,.431,.569,.573},cy={.488,.318,.318,.488};
        int dealer=-1,bluePlates=0;
        for(int seat=0;seat<4;seat++){
            int red=0,blue=0;
            for(int dx=-3;dx<=3;dx++)for(int dy=-2;dy<=2;dy++){
                int x=view.X+(int)(view.Width*(cx[seat]+dx*.0035));
                int y=view.Y+(int)(view.Height*(cy[seat]+dy*.0045));
                int k=y*p.Stride+x*3,b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
                if(r>=105&&r>g+65&&r>b+55)red++;
                if(b>g+9&&b>r+15)blue++;
            }
            if(red>=6){if(dealer>=0)return -1;dealer=seat;}
            else if(blue>=5)bluePlates++;
        }
        return dealer>=0&&bluePlates==3?27+dealer:-1;
    }
    static bool StickWhite(Pixels p,int x,int y){
        int k=y*p.Stride+x*3;
        int r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
        return Math.Min(r,Math.Min(g,b))>145&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<60;
    }
    static int Along(Surface s,bool horizontal){return horizontal?s.Box.Left:s.Box.Top;}
    static int Span(Surface s,bool horizontal){return horizontal?s.Box.Width:s.Box.Height;}
    static bool Touching(Surface a,Surface b,bool horizontal){
        int gap=Along(b,horizontal)-Along(a,horizontal)-Span(a,horizontal);
        int size=Math.Max(Span(a,horizontal),Span(b,horizontal));
        double cross=horizontal?Math.Abs(a.Box.Bottom-b.Box.Bottom):Math.Abs(a.Box.Left+a.Box.Width/2-b.Box.Left-b.Box.Width/2);
        return gap>=-size*.30&&gap<=size*.40&&cross<=size*.78;
    }
    static bool Crosswise(Surface s,int seat){
        double ratio=(double)s.Box.Width/s.Box.Height;
        return seat==2?ratio>1.48:ratio<1.49;
    }
    static bool CrosswiseInSet(Surface s,List<Surface> tiles,int seat){
        if(Crosswise(s,seat))return true;
        if(seat==2||s.Back||tiles.Any(t=>t.Back))return false;
        double ratio=(double)s.Box.Width/s.Box.Height;
        return ratio<1.80&&tiles.Where(t=>t!=s).All(t=>ratio<.76*t.Box.Width/t.Box.Height);
    }
    TileGroup OtherSet(Pixels p,List<Surface> tiles,int seat){
        var upright=(RotateFlipType)(seat==1?3:seat==2?2:1);
        int called=-1,sides=0,backs=0,strong=0;var ids=new List<int>();
        foreach(var s in tiles){
            if(s.Back){ids.Add(-1);backs++;continue;}
            bool cross=CrosswiseInSet(s,tiles,seat);
            var angle=cross?(RotateFlipType)(((int)upright+1)%4):upright;
            var value=SurfaceTile(p,s,angle,true);
            if(!cross&&!value.Accepted&&value.Id>=9&&value.Id<18){
                var opposite=SurfaceTile(p,s,(RotateFlipType)(((int)angle+2)%4));
                if(opposite.Id==value.Id&&opposite.Error<value.Error)value=opposite;
            }
            if(cross&&!value.Accepted){
                var alt=SurfaceTile(p,s,(RotateFlipType)(((int)angle+2)%4),true);
                if(alt.Error<value.Error)value=alt;
            }
            if(value.Accepted)strong++;
            else if(value.Error>.24||value.Margin<.07)return null;
            ids.Add(value.Id);if(cross){sides++;called=value.Id;}
        }
        if(strong==0)return null;
        if(backs!=0){
            var pair=ids.Where(i=>i>=0).Select(Tiles.Base).ToList();
            if(tiles.Count!=4||sides!=0||backs!=2||!tiles.First().Back||!tiles.Last().Back||pair.Count!=2||pair[0]!=pair[1])return null;
            ids=ids.Select(i=>i<0?pair[0]:i).ToList();
        }else if(sides!=1)return null;
        return LegalGroup(ids)?new TileGroup{Seat=seat,Ids=ids.ToArray(),Called=called,Left=Along(tiles[0],seat==2)}:null;
    }
    static bool Stacked(Surface a,Surface b,bool horizontal){
        int delta=Math.Abs(Along(a,!horizontal)-Along(b,!horizontal));
        return Math.Abs(Along(a,horizontal)-Along(b,horizontal))<Span(a,horizontal)*.45&&
            delta>Span(a,!horizontal)*.55&&delta<Span(a,!horizontal)*1.40;
    }
    List<TileGroup> ReadOpponents(Bitmap b,Pixels p){
        var view=ButtonReader.Viewport(b.Size);int w=view.Width;
        var zones=new[]{Rectangle.Empty,Area(view,.012,.10,.275,.825),Area(view,.16,.00,.64,.127),Area(view,.70,.00,.285,.84)};
        var result=new List<TileGroup>();
        for(int seat=1;seat<=3;seat++){
            bool horizontal=seat==2;
            var surfaces=Surfaces(p,zones[seat],(int)(w*.015),(int)(w*.066),(int)(w*.011),(int)(w*.049),true);
            var faces=surfaces.Where(s=>{
                double x=(s.Box.Left+s.Box.Width*.5-view.Left)/w;
                double y=(s.Box.Top+s.Box.Height*.5-view.Top)/view.Height;
                if(horizontal)return y<.11;
                return Math.Abs(x-(seat==1?.255-.24*y:.755+.23*y))<.071;
            }).OrderBy(s=>Along(s,horizontal)).ToList();
            // Portrait details can share a scanline with a meld. An isolated
            // surface cannot belong to any of the adjacent or stacked sets.
            faces=faces.Where(s=>faces.Any(o=>o!=s&&(Touching(s,o,horizontal)||Touching(o,s,horizontal)||Stacked(s,o,horizontal)))).ToList();
            for(int i=0,groups=0;i<faces.Count&&groups<4;i++){
                foreach(int n in new[]{4,3}){
                    if(i+n>faces.Count)continue;
                    var group=faces.GetRange(i,n);
                    var cross=group.Where(s=>!s.Back&&Crosswise(s,seat)).ToList();
                    Surface stacked=null;
                    if(n==4&&cross.Count==2&&Stacked(cross[0],cross[1],horizontal)){
                        stacked=cross.FirstOrDefault(s=>{
                            var other=group.Where(t=>t!=s).ToList();
                            return other.Zip(other.Skip(1),(a,c)=>Touching(a,c,horizontal)).All(ok=>ok);
                        });
                        if(stacked!=null)group.Remove(stacked);
                    }
                    if(!group.Zip(group.Skip(1),(a,c)=>Touching(a,c,horizontal)).All(ok=>ok))continue;
                    int crossCount=group.Count(s=>!s.Back&&CrosswiseInSet(s,group,seat));
                    if(crossCount!=1&&!(n==4&&group.Count(s=>s.Back)==2&&crossCount==0))continue;
                    var set=OtherSet(p,group,seat);if(set==null)continue;
                    // A stacked fourth tile sits beside the rotated face, on
                    // the axis perpendicular to the line of exposed tiles.
                    if(stacked!=null&&set.Ids.Select(Tiles.Base).Distinct().Count()!=1)continue;
                    if(group.Count==3&&set.Ids.Select(Tiles.Base).Distinct().Count()==1){
                        var side=group.First(s=>CrosswiseInSet(s,group,seat));
                        var extra=stacked??surfaces.FirstOrDefault(s=>!group.Contains(s)&&!s.Back&&Crosswise(s,seat)&&Stacked(side,s,horizontal));
                        if(extra!=null){
                            var t=SurfaceTile(p,extra,(RotateFlipType)(seat==1?0:seat==2?3:2));
                            if(t.Accepted&&Tiles.Base(t.Id)==Tiles.Base(set.Called))set.Ids=set.Ids.Concat(new[]{t.Id}).ToArray();
                        }
                        if(stacked!=null&&set.Ids.Length!=4)continue;
                    }
                    result.Add(set);i+=n-1;groups++;break;
                }
            }
        }
        return result;
    }
    void ReadVisibleGroups(Bitmap b,Pixels p,Frame f,List<Rectangle> row){
        int needed=(14-row.Count)/3,w=row[0].Width;
        var view=ButtonReader.Viewport(b.Size);
        var area=Area(view,.335,.77,.65,.225);
        var faces=Surfaces(p,area,(int)(w*.55),(int)(w*1.33),(int)(w*.43),(int)(w*1.05),true);
        var baseline=faces.Where(s=>Math.Abs(s.Box.Bottom-(row[0].Bottom-w*.50))<w*.36)
            .OrderByDescending(s=>s.Box.Right).ToList();
        if(baseline.Count<needed*3||baseline.Count>needed*4)return;
        var groups=new List<TileGroup>();
        if(!ParseGroups(p,baseline,faces,0,needed,w,groups))return;
        f.Groups=groups;f.Meld=groups.SelectMany(g=>g.Ids).ToArray();
    }
    bool ParseGroups(Pixels p,List<Surface> baseline,List<Surface> all,int at,int remaining,int w,List<TileGroup> groups){
        if(remaining==0)return at==baseline.Count;
        foreach(int count in new[]{4,3}){
            int rest=baseline.Count-at-count;
            if(rest<3*(remaining-1)||rest>4*(remaining-1))continue;
            var tiles=baseline.Skip(at).Take(count).Reverse().ToList();
            if(tiles.Max(t=>t.Box.Bottom)-tiles.Min(t=>t.Box.Bottom)>w*.23)continue;
            if(tiles.Skip(1).Where((t,i)=>t.Box.Left-tiles[i].Box.Right>w*.22).Any())continue;
            var ids=new List<int>();int called=-1,sideCount=0,strong=0,supported=0;bool weakSide=false;Surface side=null;
            foreach(var tile in tiles){
                if(tile.Back){ids.Add(-1);continue;}
                bool horizontal=tile.Box.Width>tile.Box.Height*1.36;
                var value=SurfaceTile(p,tile,horizontal?RotateFlipType.Rotate90FlipNone:RotateFlipType.RotateNoneFlipNone,true);
                if(horizontal&&!value.Accepted){
                    var other=SurfaceTile(p,tile,RotateFlipType.Rotate270FlipNone,true);
                    bool agreed=value.Id==other.Id&&Math.Min(value.Error,other.Error)<.32&&Math.Max(value.Margin,other.Margin)>.075;
                    if(other.Error<value.Error)value=other;
                    weakSide=agreed&&!value.Accepted&&(value.Error>.255||value.Margin<.065);
                }
                if(value.Accepted)strong++;
                else if((!horizontal||!weakSide)&&(value.Error>.255||value.Margin<.065))break;
                if(!horizontal&&(value.Accepted||value.Error<.235&&value.Margin>.065))supported++;
                ids.Add(value.Id);
                if(horizontal){sideCount++;side=tile;called=value.Id;}
            }
            if(ids.Count!=count||strong==0||(weakSide&&supported<count-1))continue;
            if(ids.Contains(-1)){
                var shown=ids.Where(t=>t>=0).Select(Tiles.Base).ToArray();
                if(count!=4||sideCount!=0||shown.Length!=2||shown[0]!=shown[1])continue;
                ids=ids.Select(t=>t<0?shown[0]:t).ToList();
            }else if(sideCount!=1)continue;
            if(!LegalGroup(ids))continue;
            if(count==3&&side!=null&&ids.Select(Tiles.Base).Distinct().Count()==1){
                foreach(var extra in all.Where(s=>!s.Back&&!baseline.Contains(s)&&
                    Math.Abs(s.Box.Left-side.Box.Left)<w*.4&&Math.Abs(s.Box.Bottom-side.Box.Top)<w*.30)){
                    var v=SurfaceTile(p,extra,RotateFlipType.Rotate90FlipNone);
                    if(v.Accepted&&Tiles.Base(v.Id)==Tiles.Base(called)){ids.Add(v.Id);break;}
                }
            }
            groups.Add(new TileGroup{Ids=ids.ToArray(),Called=called,Left=tiles[0].Box.Left});
            if(ParseGroups(p,baseline,all,at+count,remaining-1,w,groups))return true;
            groups.RemoveAt(groups.Count-1);
        }
        return false;
    }
}
}
