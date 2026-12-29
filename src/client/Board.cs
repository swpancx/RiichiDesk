using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace RiichiDesk {
public sealed class RiverTile {
    public int Seat,Id; // self, left, opposite, right
    public bool Highlighted;
    public bool RiichiOffer;
    public bool Sideways;
    internal bool NumeralRecovered;
    public Point Position; // hundredths of one percent of the viewport
    internal Vision.Surface Shape;
    internal RotateFlipType Rotation;
    internal double Error,Margin;
}
public sealed class RiverLedger {
    sealed class Slot {
        public RiverTile Tile;public int Missing,PendingRiichi;public bool InMeld;
    }
    sealed class Claim {public int Id,Seat,Frames;}
    readonly List<Claim> claims=new List<Claim>();
    readonly List<Slot> slots=new List<Slot>();
    readonly Dictionary<int,RiverTile> discardsBySeat=new Dictionary<int,RiverTile>();
    readonly int[] stickFrames=new int[4];
    readonly ulong[] passedAfterRiichi=new ulong[4];
    readonly RiverTile[] riverEnds=new RiverTile[4];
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
    int previousWall=-1,previousRound=-1,previousSeat=-1,previousHonba=-1;
    readonly List<TileGroup> publicGroups=new List<TileGroup>();
    public void Reset(){
        slots.Clear();claims.Clear();publicGroups.Clear();discardsBySeat.Clear();
        Array.Clear(stickFrames,0,4);Array.Clear(passedAfterRiichi,0,4);Array.Clear(riverEnds,0,4);
        earlierCalls=new int[136];priorHand=null;previousWall=previousRound=previousSeat=previousHonba=-1;indicators=new int[0];glints.Clear();flashing.Clear();
    }
    public static bool SamePlace(RiverTile a,RiverTile b){
        return a.Seat==b.Seat&&Math.Abs(a.Position.X-b.Position.X)<95&&Math.Abs(a.Position.Y-b.Position.Y)<115;
    }
    // Compare places in one river, allowing for camera drift and perspective.
    // The rows of the side players extend vertically on screen.
    internal static bool LaterPlace(RiverTile tile,RiverTile old){
        int dx=tile.Position.X-old.Position.X,dy=tile.Position.Y-old.Position.Y;
        if(tile.Seat==0||tile.Seat==2){
            int sign=tile.Seat==0?1:-1;
            return Math.Abs(dy)>250?sign*dy>0:sign*dx>145;
        }
        int side=tile.Seat==1?1:-1;
        return Math.Abs(dx)>225?side*dx<0:side*dy>160;
    }
    public void Update(Frame f){
        if(!f.Valid)return;
        if(f.Replay){Reset();return;}
        var hand=Tiles.Counts(f.Ids);
        // A fresh deal can arrive before the result panel was sampled.
        if(priorHand!=null){
            bool wallRestart=previousWall>=0&&f.ObservedWall>=previousWall+4;
            bool rotated=f.Table.HandNumber>0&&previousRound>0&&f.Table.HandNumber!=previousRound&&
                f.SeatWind>=27&&previousSeat>=27&&f.SeatWind!=previousSeat;
            bool repeat=previousHonba>=0&&f.Table.Honba>=0&&previousHonba!=f.Table.Honba;
            bool changedHand=priorHand.Zip(hand,(a,b)=>Math.Max(0,b-a)).Sum()>=5;
            if(rotated||wallRestart&&repeat||changedHand&&(wallRestart||f.Open==0&&f.Rivers.Count<=4))Reset();
        }
        if(f.ObservedWall>=0)previousWall=f.ObservedWall;
        if(f.Table.HandNumber>0)previousRound=f.Table.HandNumber;
        if(f.Table.Honba>=0)previousHonba=f.Table.Honba;
        if(f.SeatWind>=27)previousSeat=f.SeatWind;
        bool following=priorHand!=null;priorHand=hand;
        if(f.Indicators.Length>=indicators.Length)indicators=f.Indicators;
        int declaredBeforeFrame=0;
        for(int seat=0;seat<4;seat++){
            if(stickFrames[seat]>=2)declaredBeforeFrame|=1<<seat;
            else stickFrames[seat]=f.Riichi[seat]?stickFrames[seat]+1:0;
        }
        foreach(var slot in slots)slot.Missing=Math.Min(99,slot.Missing+1);
        foreach(var tile in f.Rivers){
            discardsBySeat[tile.Seat*34+Tiles.Base(tile.Id)]=tile;
            var slot=slots.FirstOrDefault(s=>SamePlace(s.Tile,tile));
            if(slot==null){
                var end=riverEnds[tile.Seat];
                bool appended=declaredBeforeFrame!=0&&(end==null||LaterPlace(tile,end));
                slots.Add(new Slot{Tile=tile,PendingRiichi=appended?declaredBeforeFrame:0});
                continue;
            }
            // Require a second consecutive reading of this physical discard.
            // A reclassified face or a newly readable hole in an older row
            // cannot establish when that tile was discarded.
            if(slot.Missing!=1||slot.Tile.Id!=tile.Id||slot.InMeld)slot.PendingRiichi=0;
            if(slot.PendingRiichi!=0&&!tile.Highlighted){
                for(int seat=1;seat<4;seat++)if((slot.PendingRiichi&(1<<seat))!=0)
                    passedAfterRiichi[seat]|=1UL<<Tiles.Base(tile.Id);
                slot.PendingRiichi=0;
            }
            // A reclassified or reused position owns only one visible tile.
            // Keep discard history separately for safety analysis.
            slot.InMeld=false;
            slot.Tile=tile;slot.Missing=0;
        }
        // A face that is present but unreadable still occupies a place in
        // the river. Reading its ID later must not give it a new timestamp.
        foreach(var tile in f.Rivers.Concat(f.UnreadRiverPlaces)){
            var end=riverEnds[tile.Seat];
            if(end==null||LaterPlace(tile,end)||SamePlace(tile,end))riverEnds[tile.Seat]=tile;
        }
        ProjectGroups(f);publicGroups.Clear();publicGroups.AddRange(f.OpponentGroups);
        var calls=new int[136];
        foreach(var g in f.Groups.Concat(f.OpponentGroups))if(g.Called>=0)calls[g.Seat*34+Tiles.Base(g.Called)]++;
        if(following)for(int id=0;id<calls.Length;id++)for(int k=earlierCalls[id];k<calls[id];k++)
            claims.Add(new Claim{Id=id%34,Seat=id/34,Frames=4});
        foreach(var claim in claims.ToArray()){
            var taken=slots.Where(s=>!s.InMeld&&s.Missing>0&&s.Missing<=4&&s.Tile.Seat!=claim.Seat&&Tiles.Base(s.Tile.Id)==claim.Id)
                .OrderBy(s=>s.Missing).FirstOrDefault();
            if(taken!=null)taken.InMeld=true;
            if(taken!=null||--claim.Frames==0)claims.Remove(claim);
        }
        earlierCalls=calls;Project(f);
    }
    public void Project(Frame f){
        if(f.Replay)return;
        f.PassedAfterRiichi=(ulong[])passedAfterRiichi.Clone();
        ProjectGroups(f);
        if(f.Indicators.Length<indicators.Length){
            if(indicators.Take(f.Indicators.Length).SequenceEqual(f.Indicators)
                &&Fits(f,indicators.Skip(f.Indicators.Length))){
                f.Indicators=indicators;f.FullPanel=false;
            }else f.RecordRecovery("忽略旧指示牌["+string.Join(",",indicators)+"]");
        }
        f.FlashDora=flashing.OrderBy(x=>x).ToArray();
        for(int seat=0;seat<4;seat++)if(stickFrames[seat]>=2)f.Riichi[seat]=true;
        var absent=slots.Where(s=>!s.InMeld&&!f.Rivers.Any(t=>SamePlace(t,s.Tile))).Select(s=>s.Tile).ToArray();
        // Reject the ambiguous history for this face, never a current observation.
        // Project also runs against a fresh screenshot before a click, without Update.
        f.PastRiver=Array.Empty<int>();
        f.PastPlaces=Array.Empty<RiverTile>();
        if(absent.Length!=0){
            var visible=f.Known;
            var cached=Tiles.Counts(absent.Select(t=>t.Id));
            for(int i=0;i<cached.Length;i++)if(cached[i]>0&&visible[i]+cached[i]>4)
                f.RecordRecovery("忽略旧河"+i+"x"+cached[i]+"("+f.Sources(i)+")");
            f.PastPlaces=absent.Where(t=>visible[Tiles.Base(t.Id)]+cached[Tiles.Base(t.Id)]<=4).ToArray();
            f.PastRiver=f.PastPlaces.Select(t=>t.Id).ToArray();
        }
        f.EarlierDiscards=discardsBySeat.Values.ToList();
    }
    static bool Fits(Frame f,IEnumerable<int> extra){
        return Tiles.Counts(f.Ids.Concat(f.Meld).Concat(f.Rivers.Select(t=>t.Id))
            .Concat(f.ExposedIds).Concat(f.Indicators).Concat(extra)).Max()<=4;
    }
    void ProjectGroups(Frame f){
        for(int seat=1;seat<4;seat++){
            var previous=publicGroups.Where(g=>g.Seat==seat).ToList();
            if(previous.Count==0)continue;
            var current=f.OpponentGroups.Where(g=>g.Seat==seat).ToList();
            if(previous.Sum(g=>g.Ids.Length)<=current.Sum(g=>g.Ids.Length))continue;
            var missing=previous.ToList();
            foreach(var group in current){
                var match=missing.FirstOrDefault(g=>g.Called==group.Called&&
                    g.Ids.OrderBy(i=>i).SequenceEqual(group.Ids.OrderBy(i=>i)));
                if(match==null){missing.Clear();break;}
                missing.Remove(match);
            }
            if(missing.Count==0||!Fits(f,missing.SelectMany(g=>g.Ids))){
                f.RecordRecovery("忽略旧副露"+seat+"["+string.Join(",",previous.SelectMany(g=>g.Ids))+"]");
                continue;
            }
            f.OpponentGroups=f.OpponentGroups.Where(g=>g.Seat!=seat).Concat(previous).ToList();
        }
    }
}
public partial class Vision {
    readonly Dictionary<ulong,HandTile> surfaceCache=new Dictionary<ulong,HandTile>();
    public void ClearBoardCache(){surfaceCache.Clear();}
    internal sealed class Surface {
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
    static List<Surface> Surfaces(Pixels p,Rectangle region,int minW,int maxW,int minH,int maxH,bool backs=false,bool tinted=false,bool muted=false){
        int w=region.Width,h=region.Height;
        var mask=new byte[w*h];var queue=new int[mask.Length];
        var result=new List<Surface>();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int k=(region.Y+y)*p.Stride+3*(region.X+x);
            int blue=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
            int low=Math.Min(r,Math.Min(g,blue)),high=Math.Max(r,Math.Max(g,blue));
            if(muted&&low>=158&&high-low<29)mask[y*w+x]=3;
            else if(low>=202&&high-low<29)mask[y*w+x]=1;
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
    static Bitmap FlatFace(Pixels p,Surface face,RotateFlipType orientation,double edge=.045){
        var box=face.Box;
        var flat=new Bitmap(box.Width,box.Height);
        double fraction=1-2*edge;
        for(int y=0;y<flat.Height;y++){
            int row=Math.Min(box.Height-1,(int)((edge+fraction*(y+.5)/flat.Height)*box.Height));
            int left=face.Left[row],width=face.Right[row]-left+1;
            for(int x=0;x<flat.Width;x++){
                int px=width<box.Width*.72?box.Left+(int)(box.Width*(.08+.84*(x+.5)/flat.Width)):
                    left+(int)(width*(edge+fraction*(x+.5)/flat.Width));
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
    // Require three separate strokes across adjacent columns. A skewed
    // side discard can score nearly equally as two and three characters.
    static bool ThreeBars(Pixels p,Surface face,RotateFlipType rotation){
        using(var flat=FlatFace(p,face,rotation)){
            if(flat.Width<24||flat.Height<42)return false;
            int streak=0;
            for(int x=flat.Width/3;x<=flat.Width*2/3;x++){
                int runs=0,start=0,last=-flat.Height;
                bool valid=true;
                for(int y=1;y<flat.Height/2;y++){
                    var pixel=flat.GetPixel(x,y);
                    if(Math.Max(pixel.R,Math.Max(pixel.G,pixel.B))<110){
                        if(start==0)start=y;
                    }else if(start!=0){
                        if(y-start<2||y-start>flat.Height*.09||start-last<2)valid=false;
                        runs++;last=y;start=0;
                    }
                }
                streak=valid&&runs==3&&start==0?streak+1:0;
                if(streak>=Math.Max(4,flat.Width*.10))return true;
            }
        }
        return false;
    }
    static Rectangle[] RiverAreas(Rectangle view){
        return new[]{Area(view,.36,.49,.34,.28),Area(view,.18,.25,.23,.27),
            Area(view,.36,.065,.26,.22),Area(view,.585,.25,.23,.27)};
    }
    List<RiverTile> ReadRivers(Bitmap b,Pixels p,bool[] declarations,List<RiverTile> unread=null){
        var result=new List<RiverTile>();var view=ButtonReader.Viewport(b.Size);int w=view.Width;
        var areas=RiverAreas(view);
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
                if((side||seat==2)&&(!tile.Accepted||tile.Error>.018)){
                    using(var flat=FlatFace(p,surface,rot))
                    using(var normal=new Bitmap(flat,48,64)){
                        var candidate=Match(normal,new Rectangle(Point.Empty,normal.Size),true,true,H,false,true);
                        bool familiar=candidate.Id==1||candidate.Id==3;
                        bool additional=candidate.Id==4||candidate.Id==7;
                        bool extraRank=candidate.Id==1||candidate.Id==6;
                        if(candidate.Accepted&&(side&&(familiar&&candidate.Error<.12||additional&&candidate.Error<.075)||
                            extraRank&&candidate.Error<.065)&&
                           (!tile.Accepted||candidate.Error+.025<tile.Error))tile=candidate;
                        else if(side&&tile.Accepted&&tile.Id<9&&candidate.Id<9&&tile.Margin<.045&&
                            candidate.Margin<.015&&tile.Error>.09)tile=candidate;
                    }
                }
                if(sideways&&!tile.Accepted&&side&&tile.Id<9&&tile.Error<.13&&OutlinedOffer(p,box)){
                    // The lower character is shared by all nine ranks. Check
                    // the numeral independently on a turned declaration tile.
                    using(var flat=FlatFace(p,surface,rot))using(var normalized=new Bitmap(flat,48,64)){
                        var numeral=Match(normalized,new Rectangle(Point.Empty,normalized.Size),true,true,14);
                        if(numeral.Accepted&&numeral.Id==tile.Id&&numeral.Margin>.08)tile=numeral;
                    }
                }
                var readRotation=rot;
                if(sideways&&!tile.Accepted){
                    readRotation=(RotateFlipType)(((int)rot+2)%4);
                    tile=SurfaceTile(p,surface,readRotation);
                }
                // A turned river tile locates the declaring seat even when
                // the customized deposit stick has a thin, coloured body.
                if(sideways&&surface.Shade==1&&(tile.Accepted||tile.Error<.28)&&
                   (side?ratio<1.34:ratio>1.55))declarations[seat]=true;
                var place=new Point((box.Left+box.Width/2-view.Left)*10000/w,(box.Top+box.Height/2-view.Top)*10000/view.Height);
                if(!tile.Accepted&&seat==2&&tile.Id==23&&tile.Error<.26&&tile.Margin>.065&&
                    BambooGrid(p,surface,rot,false))tile=new HandTile{Id=23,Error=.16,Margin=.05};
                if(!tile.Accepted&&tile.Id==11&&tile.Error<.25&&tile.Margin>.08&&
                   ThreeCircles(p,surface,rot))tile=new HandTile{Id=11,Error=.15,Margin=.08};
                if(side&&!sideways&&!tile.Accepted&&tile.Id==2&&tile.Error<.12&&
                   tile.Margin>=.01&&ThreeBars(p,surface,rot))tile=new HandTile{Id=2,Error=tile.Error,Margin=.04};
                bool highlighted=OfferGlow(p,box,w);
                bool recovered=false;
                if(seat==2&&!sideways&&surface.Shade==1&&
                    (!tile.Accepted||tile.Id==5&&tile.Margin<.05)){
                    var corrected=ReviewFarSeven(p,surface,rot);
                    if(corrected!=null){tile=corrected;recovered=true;}
                }
                if(!tile.Accepted){
                    if(unread!=null)unread.Add(new RiverTile{Seat=seat,Id=-1,Position=place,Highlighted=highlighted,
                        Sideways=sideways,Shape=surface,Rotation=rot});
                    continue;
                }
                if(highlighted&&side&&tile.Id<9){
                    using(var flat=FlatFace(p,surface,rot))using(var normalized=new Bitmap(flat,48,64)){
                        var offer=Match(normalized,new Rectangle(Point.Empty,normalized.Size),true,true,H,false,true,false,true);
                        if(offer.Id<9&&offer.Error<.045&&offer.Margin>.05&&offer.Error+.015<tile.Error)tile=offer;
                    }
                }
                bool declaring=highlighted&&surface.Shade==1&&sideways&&tile.Accepted&&
                    (side?ratio<1.30:ratio>1.60)&&OutlinedOffer(p,box);
                result.Add(new RiverTile{Seat=seat,Id=Tiles.Base(tile.Id),Highlighted=highlighted,RiichiOffer=declaring,Sideways=sideways,
                    Position=place,Shape=surface,Rotation=readRotation,Error=tile.Error,Margin=tile.Margin,NumeralRecovered=recovered});
            }
        }
        return result;
    }
    static bool OfferGlow(Pixels p,Rectangle box,int w){
        for(int dy=0;dy<=w/55;dy+=Math.Max(1,w/1000)){
            int line=0;
            for(int dx=1;dx<=7;dx++){
                int x=box.Left+dx*box.Width/8,y=box.Bottom+dy,k=y*p.Stride+x*3;
                if(p.Data[k+1]>145&&p.Data[k+1]-p.Data[k]>80&&p.Data[k+1]-p.Data[k+2]>18)line++;
            }
            if(line>=5)return true;
        }
        return OutlinedOffer(p,box);
    }
    static bool OutlinedOffer(Pixels p,Rectangle box){
        int both=0,left=0,span=Math.Max(2,box.Width/9);
        for(int row=1;row<=9;row++){
            int found=0,y=box.Top+row*box.Height/10;
            for(int side=0;side<2;side++)for(int d=-span;d<=span;d++){
                int x=(side==0?box.Left:box.Right)+d,i=y*p.Stride+3*x;
                int r=p.Data[i+2],g=p.Data[i+1],b=p.Data[i];
                if(r>=205&&g>=175&&r>=g-15&&g-b>=105){found++;if(side==0)left++;break;}
            }
            if(found==2)both++;
        }
        if(both>=7)return true;
        // Adjacent river tiles may hide the right edge. Require continuous
        // gold across both the top of the face and the bottom of the base.
        if(left<8)return false;
        for(int side=0;side<2;side++){
            bool edge=false;
            for(int dy=0;dy<=(side==0?span:box.Width/2);dy++){
                int y=side==0?box.Top-dy:box.Bottom+dy,lit=0;
                for(int col=2;col<=8;col++){
                    int i=y*p.Stride+3*(box.Left+col*box.Width/10);
                    if(i>=0&&i+2<p.Data.Length&&p.Data[i+2]>=215&&p.Data[i+1]>=185&&p.Data[i+1]-p.Data[i]>=110)lit++;
                }
                if(lit>=6){edge=true;break;}
            }
            if(!edge)return false;
        }
        return true;
    }
    // Independently check ink positions on a foreshortened 6s or 5s.
    static bool BambooGrid(Pixels p,Surface face,RotateFlipType rot,bool five){
        using(var b=FlatFace(p,face,rot)){
            int[] green=new int[6];int red=0,stray=0;
            for(int y=0;y<32;y++)for(int x=0;x<30;x++){
                var c=b.GetPixel(x*b.Width/30,y*b.Height/32);
                int col=x/10;
                if(c.G-c.R>32&&c.G-c.B>18)green[col+3*(y/16)]++;
                if(c.R-c.G>65&&c.R-c.B>50){
                    if(col==1&&y>=6&&y<26)red++;else stray++;
                }
            }
            if(stray>4||green[0]<10||green[2]<10||green[3]<10||green[5]<10)return false;
            return five?red>=14&&green[1]+green[4]<10:red==0&&green[1]>=10&&green[4]>=10;
        }
    }
    // A projected far-row 3p can be cropped vertically. Require three
    // separated diagonal clusters and the red centre before accepting it.
    static bool ThreeCircles(Pixels p,Surface face,RotateFlipType rot){
        using(var b=FlatFace(p,face,rot)){
            int[] density=new int[3];int red=0,stray=0;
            for(int y=0;y<24;y++)for(int x=0;x<24;x++){
                var c=b.GetPixel(x*b.Width/24,y*b.Height/24);
                if(c.G>145)continue;
                if(Math.Abs(x-y*.74-3)>6)stray++;
                density[y/8]++;
                if(c.R>c.G+35&&y>=8&&y<=17)red++;
            }
            return stray<=8&&red>=8&&density.All(n=>n>=15&&n<=85);
        }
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
            if(vertical&&(DecoratedSideDeposit(view,pixels,seat)||PurpleDeposit(view,pixels,seat)||GreenDeposit(view,pixels,seat)))seen[seat]=true;
            if(seat==2&&ThinWhiteDeposit(view,pixels))seen[seat]=true;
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
    static bool GreenDeposit(Rectangle v,Pixels p,int seat){
        // The green top and narrow white base share the deposit lane.
        double lane=seat==1?.428:.572;
        for(int shift=-3;shift<=3;shift++){
            int green=0,white=0,edges=0;
            int x=v.Left+(int)(v.Width*(lane+shift*.0015));
            for(int i=0;i<14;i++){
                int y=v.Top+(int)(v.Height*(.358+.006*i)),k=y*p.Stride+3*x;
                int r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
                if(i<7&&g>125&&g>r+55&&g>b+55)green++;
                if(i>=8&&Math.Min(r,Math.Min(g,b))>190&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<48)white++;
                if(!StickWhite(p,x-v.Width/96,y)&&!StickWhite(p,x+v.Width/96,y))edges++;
            }
            if(green>=5&&white>=4&&edges>=11)return true;
        }
        return false;
    }
    static bool ThinWhiteDeposit(Rectangle v,Pixels p){
        // Far stick: the red pip between two long white arms distinguishes
        // a very thin white body from the turn lamp and nearby river.
        for(int dy=-12;dy<=12;dy++){
            int y=v.Top+(int)(v.Height*(.310+dy*.001));
            int left=0,right=0,red=0;
            for(int i=-34;i<=34;i++){
                int x=v.Left+(int)(v.Width*(.502+i*.001));
                if(Math.Abs(i)<=8){
                    int k=y*p.Stride+x*3;
                    if(p.Data[k+2]>190&&p.Data[k]<85&&p.Data[k+1]<85)red++;
                }else if(StickWhite(p,x,y)){if(i<0)left++;else right++;}
            }
            if(red>=2&&left>=23&&right>=23)return true;
        }
        return false;
    }
    static bool PurpleDeposit(Rectangle v,Pixels p,int seat){
        int violet=0,gold=0,head=0,tail=0;
        for(int j=-22;j<=22;j++){
            bool purple=false,trim=false;
            for(int i=-8;i<=8;i++){
                int x=v.Left+(int)(v.Width*((seat==1?.425:.575)+.001*i));
                int y=v.Top+(int)(v.Height*.39+v.Width*.001*j);
                int k=y*p.Stride+3*x,r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
                if(b>110&&b>g+45&&r>g+17&&b>r+12)purple=true;
                if(r>140&&g>95&&r-g>=10&&g>b+22)trim=true;
            }
            if(trim)gold++;
            if(purple){violet++;if(j<-7)head++;if(j>5)tail++;}
        }
        return violet>=15&&gold>=8&&head>=3&&tail>=4;
    }
    // A narrow patterned deposit can miss the white-body probes. Check a
    // continuous strip outside the turn light, with dark clearance on both sides.
    static bool DecoratedSideDeposit(Rectangle view,Pixels p,int seat){
        double center=seat==1?.429:.572;
        for(int shift=-3;shift<=3;shift++){
            int pale=0,gold=0,edges=0,bright=0,amber=0,lemon=0;
            for(int y=0;y<22;y++){
                int a=0,b=0;
                for(int x=-3;x<=3;x++){
                    double offset=Math.Abs(x)==3?Math.Sign(x)*.009:x*.0013;
                    int px=view.Left+(int)(view.Width*(center+.0015*shift+offset));
                    int py=view.Top+(int)(view.Height*(.354+.00255*y));
                    int i=p.Stride*py+px*3,r=p.Data[i+2],g=p.Data[i+1],blue=p.Data[i];
                    if(Math.Abs(x)==3){if(r<125&&g<125&&blue<145)edges++;continue;}
                    if(r>150&&Math.Abs(r-g)<25&&Math.Abs(r-blue)<35){a++;if(r>223)bright++;}
                    if(r>185&&g>95&&g<222&&r-g>22&&g-blue>40){b++;if(r-g>64)amber++;}
                    else if(r>235&&g>218&&blue<150&&g-blue>85){b++;lemon++;}
                }
                if(a>=3)pale++;
                if(b>=3)gold++;
            }
            if(edges>=30&&(pale>=18&&bright>=18||gold>=19&&(amber>=20||lemon>=45)))return true;
        }
        return false;
    }
    // This animated deposit has a red cap and base around a white centre.
    // Its position is outside the score display and the active-turn light.
    static bool RedWhiteDeposit(Rectangle view,Pixels p,int seat){
        double[] cx={.500,.423,.500,.578},cy={.485,.395,.299,.395};
        int x=view.Left+(int)(view.Width*cx[seat]),y=view.Top+(int)(view.Height*cy[seat]);
        int[] bands={-12,-4,0,9,12},counts=new int[bands.Length];
        for(int row=0;row<bands.Length;row++)for(int col=-5;col<=5;col++){
            int u=(int)Math.Round(view.Width*col*.0015),v=(int)Math.Round(view.Width*bands[row]*.001);
            int k=(y+v)*p.Stride+3*(x+u),b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
            bool white=Math.Min(r,Math.Min(g,b))>165&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<60;
            bool red=r>120&&r>g+70&&g<b+50&&r>b+65;
            if(row==1||row==2?white:red)counts[row]++;
        }
        return counts[0]>=6&&counts[1]+counts[2]>=12&&counts[3]>=6&&counts[4]>=7;
    }
    static bool ScrollDeposit(Rectangle view,Pixels p,int seat){
        // Two black-and-white scroll ends surround a peach coloured centre.
        double[] cx={.50,.428,.50,.575},cy={.48,.39,.31,.39};
        int unit=Math.Max(1,(int)Math.Round(view.Width/680.0));
        int midX=view.Left+(int)(cx[seat]*view.Width),midY=view.Top+(int)(cy[seat]*view.Height);
        for(int dy=-7;dy<=7;dy+=2)for(int dx=-4;dx<=4;dx+=2){
            int x=midX+unit*dx,y=midY+unit*dy,skin=0;
            for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){
                int k=(y+j*unit)*p.Stride+3*(x+i*unit);
                int b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
                if(r>155&&g>96&&r-g>25&&r-g<93&&g-b>=4&&g-b<56)skin++;
            }
            if(skin<6)continue;
            bool both=true;
            foreach(int end in new[]{-1,1}){
                int ink=0,paper=0;
                for(int j=5;j<=10;j++)for(int i=-5;i<=5;i++){
                    int k=(y+end*j*unit)*p.Stride+3*(x+i*unit);
                    int b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
                    if(Math.Min(r,Math.Min(g,b))>157&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<35)paper++;
                    if(Math.Max(r,Math.Max(g,b))<59)ink++;
                }
                if(ink<4||paper<15){both=false;break;}
            }
            if(both)return true;
        }
        return false;
    }
    static bool ColoredStick(Rectangle view,Pixels p,int seat){
        double[] cx={.498,.428,.498,.569},cy={.477,.400,.314,.402};
        bool vertical=seat%2==1;
        int span=(int)(view.Width*.047),width=(int)(view.Width*.024);
        int x0=view.X+(int)(cx[seat]*view.Width),y0=view.Y+(int)(cy[seat]*view.Height);
          int warm=0,pale=0,rows=0,pinkRows=0,pinkHead=0,pinkTail=0;
          int greenRows=0,whiteRows=0,blueWhiteRows=0;
        for(int i=-span*2/3;i<=span/2;i+=Math.Max(1,span/28)){
              int red=0,gold=0,pink=0,green=0,white=0,blue=0;
            for(int j=-width/2;j<=width/2;j++){
                int x=x0+(vertical?j:i),y=y0+(vertical?i:j),k=y*p.Stride+3*x;
                int r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
                if(g>135&&g-r>45&&g-b>50)green++;
                if(r>160&&b>160&&g>175)white++;
                if(b>140&&b-r>23&&g-r>13)blue++;
                  if(r>180&&r-g>30&&r-b>15&&Math.Abs(g-b)<40)pink++;
                  if(r>180&&r-g>61&&g>b+12)red++;
                else if(r>194&&g>=151&&r-g>=13&&r-g<=74&&g>b+33)gold++;
            }
              if(green>=width*.10&&green<=width*.60)greenRows++;
              if(white>=width*.10&&white<=width*.65)whiteRows++;
              if(white>=width*.15&&blue>=width*.08)blueWhiteRows++;
              if(pink>=width*.10&&pink<=width*.72){
                  pinkRows++;if(i< -span/4)pinkHead++;if(i>0)pinkTail++;
              }
              if(red+gold<1||red+gold>width*.45)continue;
            rows++;if(red>=2)warm++;if(gold>=2)pale++;
        }
          return rows>=13&&warm>=4&&pale>=4||pinkRows>=14&&pinkHead>=3&&pinkTail>=3||
              greenRows>=10&&whiteRows>=4||blueWhiteRows>=7&&whiteRows>=12;
    }
    // Normalized cyan strokes of the first character of the round label.
    static readonly int[][] windGlyphs={
        new[]{96,2032,2044,2024,1662,2022,2028,1020,344,620,1654,3169},
        new[]{2016,4095,63,1016,1788,3791,3835,3643,4083,3647,3699,3619}
    };
    static bool Cyan(Pixels p,int x,int y){
        int k=y*p.Stride+x*3,r=p.Data[k+2],g=p.Data[k+1],b=p.Data[k];
        return g>110&&g-r>48&&b-r>48;
    }
    // Ten binary sample rows per glyph, grouped by digit. Multiple profiles
    // account for antialiasing at different client-window sizes.
    static readonly string[][] wallPatterns={
        new[]{"0781fc18610630330310218618c078","0781ce1861833033031821860fc030","0781fc1863063033033031061860fc","0300fc18e1863033031021861cc078","0781ce18618318338318318218607c","0780fc18e1863073031861860fc000","07c0fc38338330330330318218607c","0301fe1ce3833033031031861ce030","0781ce18e3823023023021861860fc"},
        new[]{"3c03fe3cf3c03c03c0380380380380","3c03ff3c73c03c03c03c03c03c03c0","3803f83ff380380380380380380380","3f83ff0e70e0080080080080080080","3c03fe3ff3c03c03c03c03c03c03c0","0803f80ff080080080080080080080","0f03ff0f30c00c00c00c00c00c00c0","3c03f83ff3c73c0380380380380380","3c03ff3c73c03c0380380380380380"},
        new[]{"0781fe3063031801c007800c0063ff","0781ce3873831800e007800e0063ff","0fc38e30330018018007000c0063ff","0301fe3873831801c007000c0063ff","0701fc3063063801c003000c00e3ff","0703ce3063071801c003800e00e3fe","1fc3cf3073031800e003800e0073ff","0301fe1863871800e003800c0063ff","0fc1fe3833833800c00700060073ff"},
        new[]{"0781fe1871800f01803003031c6078","0f81ce1861800f01803001861fe030","0301fe3873031800f03003031870fc","0fc1c61831800f01c0300103186030","0fc1ff3831800f00f01803001031ce","07c1fe3873801c01803003831ce038","0f83fe3073001f018030030318e078","07c1871831800f018018018318707c","0001fe1871801f00f018018318707c"},
        new[]{"0c00e00f00d80cc0c21c33ff0c00c0","0e00e00f00d80cc0c23ff1c00c0080","0c00f00d80d80c60c33ff3ff0c00c0","1c01e01f01d81cc0823ff3ff080080","0c01e00f00c80cc0c60c30c00c0080","1c01e01f019818c18c1823ff180080","1c01f01b81b81861833ff180180180","0e00e00d80cc0c60860831c0080080","0e00f00d80d80c40c33ff0c00c00c0"},
        new[]{"1fe0060030731ef1803003031c6078","1fe1fe0020fe1ff1003001830fe030","1ff0030730731ff3003001831830fe","1fe1ff0030231ff1833003011c707c","3ff1ff0030ff1c73803001870fe010","1fe0060060761ee1803001831c6078","1fe1fe0060771ff1803001831c6038","1fe0030030331ff3003003011c6038","1fe1fe0030630ff3003003000ee07c"},
        new[]{"0781fc1860731ff1873033021860fc","0f81cc1860721ff1873061861dc020","0f81fe3060031ff30730330218e078","0701fc1860021fe18f302186186078","1fc38e3070731ff3073033021860fc","0701cc3060031ff3873033023060fc","0fc1fe1030731ff1ff3033031031ce","0201fc38e30607330730330638e0f8","0f01fc18e0060fe3063061860fc000"},
        new[]{"3ff3801c01c00c0060030030018018","3ff3fe1801800c0060060030038018","0023ff1801c00c0060060030030018"},
        new[]{"07c1ce1831860fc0fe1833031860fc","0781fe3873031863863033033860fc","0781ce1861860fc1863033071ce030","0781c61831830fe0fe3033011830fc","0301fe1821820fc0fc18338318207c","0781fe1861860fc0fc1863033031ce","0301fe1863061ce1fc3022033031fe","0fc1873031861fe1fe3033033031fe","0781fc38338218c1863033031fe078"},
        new[]{"0780ee1871833863ce1381800c607c","0781ce18738338637c1001860ee010","0780fc10630330638c37c1000840fc","0fe18738338338738733c10018307c","0301fe18630738638e3301001860fc","0fc1ce3863873863fc3101801ce078","0380fe18738330337c3001820c607c","07c1c61873033863ce1001821c6030","0780fe1871833863861fc1001860ec"},
    };
    static readonly int[][][] wallDigits=wallPatterns.Select(bank=>bank.Select(pattern=>
        Enumerable.Range(0,10).Select(y=>Convert.ToInt32(pattern.Substring(3*y,3),16)).ToArray()).ToArray()).ToArray();
    static readonly int[] bitCounts=Enumerable.Range(0,1024).Select(mask=>
        Enumerable.Range(0,10).Count(bit=>(mask&(1<<bit))!=0)).ToArray();
    static int ReadWall(Rectangle view,Pixels p){
        var area=Area(view,.466,.399,.066,.033);
        int original=ReadWallArea(view,p,area);
        if(original>=0)return original;
        // Window borders and cropped title bars can shift the intact digits.
        // Accept only a complete pair, agreed on by two neighboring offsets.
        int previous=-1;
        foreach(int step in new[]{-3,-2,-1,0,1,2,3}){
            var probe=area;probe.Offset(0,step*Math.Max(1,view.Height/240));
            int candidate=ReadWallArea(view,p,probe);
            if(candidate>=0&&candidate==previous)return candidate;
            previous=candidate;
        }
        return -1;
    }
    static int ReadWallArea(Rectangle view,Pixels p,Rectangle area){
        var glyphs=new List<Rectangle>();
        int left=-1,top=area.Bottom,bottom=area.Top;
        for(int x=area.Left;x<=area.Right;x++){
            bool any=false;
            if(x<area.Right)for(int y=area.Top;y<area.Bottom;y++)if(Cyan(p,x,y)){
                top=Math.Min(top,y);bottom=Math.Max(bottom,y);any=true;
            }
            if(any){if(left<0)left=x;continue;}
            if(left<0)continue;
            glyphs.Add(new Rectangle(left,top,x-left,bottom-top+1));
            left=-1;top=area.Bottom;bottom=area.Top;
        }
        if(glyphs.Count!=3||glyphs[0].Width<view.Width*.009)return -1;
        int value=0;
        foreach(var box in glyphs.Skip(1)){
            if(box.Height<view.Width*.006||box.Height>view.Width*.015)return -1;
            var rows=new int[10];
            for(int y=0;y<10;y++)for(int x=0;x<10;x++)
                if(Cyan(p,box.Left+(2*x+1)*box.Width/20,box.Top+(2*y+1)*box.Height/20))rows[y]|=1<<x;
            double aspect=(double)box.Width/box.Height;
            var errors=new int[10];
            for(int d=0;d<10;d++){
                errors[d]=wallDigits[d].Min(pattern=>Enumerable.Range(0,10).Sum(y=>bitCounts[pattern[y]^rows[y]]));
                if(d==1&&aspect>.8||d!=1&&aspect<.65)errors[d]+=20;
            }
            var order=Enumerable.Range(0,10).OrderBy(d=>errors[d]).ToArray();
            if(errors[order[0]]>23||errors[order[1]]-errors[order[0]]<4)return -1;
            value=10*value+order[0];
        }
        return value<=69?value:-1;
    }
    static int ReadRoundWind(Rectangle view,Pixels p){
        var area=Area(view,.461,.345,.068,.057);
        bool foundLine=false;
        for(int y=area.Top;y<area.Bottom;y++){
            int ink=0;for(int x=area.Left;x<area.Right;x++)if(Cyan(p,x,y))ink++;
            if(ink>0)foundLine=true;
            else if(foundLine){area.Height=y-area.Top;break;}
        }
        int left=-1,right=-1,top=area.Bottom,bottom=area.Top;
        for(int x=area.Left;x<area.Right;x++){
            bool ink=false;
            for(int y=area.Top;y<area.Bottom;y++)if(Cyan(p,x,y)){ink=true;top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
            if(!ink&&left>=0)break;
            if(ink){if(left<0)left=x;right=x;}
        }
        if(left<0||right-left<view.Width*.008||right-left>view.Width*.022||bottom-top<view.Width*.007)return -1;
        var error=new int[2];
        for(int y=0;y<12;y++)for(int x=0;x<12;x++){
            bool ink=Cyan(p,left+(2*x+1)*(right-left+1)/24,top+(2*y+1)*(bottom-top+1)/24);
            for(int i=0;i<2;i++)if(ink!=((windGlyphs[i][y]&(1<<x))!=0))error[i]++;
        }
        return error.Min()<=32&&Math.Abs(error[0]-error[1])>=12?27+Array.IndexOf(error,error.Min()):-1;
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
        if(seat==2){
            double aspect=(double)s.Box.Width/s.Box.Height;
            if(tiles.Count==4&&tiles[0].Back&&tiles[3].Back)
                return s.Box.Width>1.22*Math.Max(tiles[0].Box.Width,tiles[3].Box.Width);
            double narrowest=tiles.Select(t=>(double)t.Box.Width/t.Box.Height).OrderBy(a=>a).ElementAt(tiles.Count==3?1:0);
            return aspect>1.48&&aspect>narrowest*1.22;
        }
        if(Crosswise(s,seat))return true;
        if(s.Back||tiles.Any(t=>t.Back))return false;
        double ratio=(double)s.Box.Width/s.Box.Height;
        return ratio<1.80&&tiles.Where(t=>t!=s).All(t=>ratio<.76*t.Box.Width/t.Box.Height);
    }
    TileGroup OtherSet(Pixels p,List<Surface> tiles,int seat){
        var upright=(RotateFlipType)(seat==1?3:seat==2?2:1);
        if(seat==2){
            var faces=new List<int>();int calledFar=-1;
            foreach(var t in tiles){
                if(t.Back){faces.Add(-1);continue;}
                bool side=CrosswiseInSet(t,tiles,seat);
                using(var flat=FlatFace(p,t,side?RotateFlipType.Rotate270FlipNone:upright))
                using(var sample=new Bitmap(flat,48,64)){
                    var hit=Match(sample,new Rectangle(Point.Empty,sample.Size),true,true,H,true,false,true);
                    if(!hit.Accepted||hit.Error>.10){faces.Clear();break;}
                    faces.Add(hit.Id);if(side)calledFar=hit.Id;
                }
            }
            if(faces.Count==4&&faces[0]<0&&faces[3]<0&&faces[1]>=0&&faces[1]==faces[2]&&faces[1]%9!=4)
                faces[0]=faces[3]=faces[1];
            if(faces.Count>=3&&faces.All(t=>t>=0)&&LegalGroup(faces))
                return new TileGroup{Seat=seat,Called=calledFar,Ids=faces.ToArray(),Left=tiles[0].Box.Left};
        }
        if(tiles.Count==3&&tiles.All(t=>!t.Back)){
            var side=tiles.Single(t=>CrosswiseInSet(t,tiles,seat));
            var turned=SurfaceTile(p,side,(RotateFlipType)(((int)upright+1)%4),true);
            if(turned.Accepted&&turned.Id==3&&seat!=2){
                // For 3m+4m, legal partners are 2m, 5m or red 5m.
                // A skewed 伍 can resemble 六. Verify 三 separately and
                // require a tall continuous dark stroke, impossible for 二.
                foreach(var three in tiles.Where(t=>t!=side)){
                    var a=SurfaceTile(p,three,upright,true);
                    if(a.Id!=2||a.Error>=.12||a.Margin<.01||!ThreeBars(p,three,upright))continue;
                    var five=tiles.Single(t=>t!=side&&t!=three);
                    var b=SurfaceTile(p,five,upright,true);
                    if(b.Accepted||b.Id>=9||b.Scores[4]>.24)continue;
                    using(var glyph=FlatFace(p,five,upright)){
                        int tall=0,red=0;
                        for(int x=glyph.Width/6;x<5*glyph.Width/6;x++){
                            int run=0,longest=0;
                            for(int y=0;y<glyph.Height/2;y++){
                                var c=glyph.GetPixel(x,y);
                                if(c.R-c.G>60&&y<glyph.Height*.4)red++;
                                run=Math.Max(c.R,Math.Max(c.G,c.B))<118?run+1:0;
                                longest=Math.Max(longest,run);
                            }
                            if(longest>=glyph.Height*.16)tall++;
                        }
                        if(tall>=3&&red==0)return new TileGroup{Seat=seat,Called=3,
                            Ids=tiles.Select(t=>t==three?2:t==side?3:4).ToArray(),Left=Along(tiles[0],false)};
                    }
                }
            }
            if(turned.Accepted&&turned.Id>=27&&turned.Id<=33&&turned.Id!=31&&turned.Margin>.12&&
               tiles.Where(t=>t!=side).All(t=>new[]{upright,(RotateFlipType)(((int)upright+2)%4)}
                   .Select(rot=>SurfaceTile(p,t,rot,true)).Any(h=>h.Id==turned.Id&&h.Error<.35&&h.Margin>.015)))
                return new TileGroup{Seat=seat,Ids=new[]{turned.Id,turned.Id,turned.Id},Called=turned.Id,Left=Along(tiles[0],seat==2)};
        }
        int called=-1,sides=0,backs=0,strong=0;var ids=new List<int>();
        foreach(var s in tiles){
            if(s.Back){ids.Add(-1);backs++;continue;}
            bool cross=CrosswiseInSet(s,tiles,seat);
            var angle=cross?(RotateFlipType)(((int)upright+1)%4):upright;
            var value=SurfaceTile(p,s,angle,true);
            if(!cross&&!value.Accepted&&tiles.Count==3&&tiles.All(t=>!t.Back)){
                var rest=tiles.Where(t=>t!=s).Select(t=>SurfaceTile(p,t,
                    CrosswiseInSet(t,tiles,seat)?(RotateFlipType)(((int)upright+1)%4):upright,true)).ToArray();
                int id=UniqueChiTile(value,rest[0],rest[1]);
                if(id<0&&rest.All(t=>t.Accepted&&t.Id>=19&&t.Id<=25)&&
                   LegalGroup(new[]{rest[0].Id,rest[1].Id,22})&&BambooGrid(p,s,angle,true))id=22;
                if(id>=0){ids.Add(id);continue;}
            }
            if(cross&&!value.Accepted&&tiles.Count==3&&tiles.All(t=>!t.Back)){
                var otherTiles=tiles.Where(t=>t!=s).Select(t=>SurfaceTile(p,t,upright,true)).ToArray();
                int inferred=UniqueChiTile(value,otherTiles[0],otherTiles[1]);
                if(inferred>=0){ids.Add(inferred);sides++;called=inferred;continue;}
                int same=otherTiles[0].Id;
                if(seat==2&&same<9&&same!=4&&value.Id<9&&
                   otherTiles.All(h=>h.Accepted&&h.Id==same&&h.Margin>.07)&&
                   value.Scores[same]<.18&&value.Scores[same]-value.Error<.032){
                    ids.Add(same);sides++;called=same;continue;
                }
                // Two identical upright faces only admit a pon. Require the
                // crosswise face to prefer that same rank by a clear margin.
                // Fives need independent confirmation of their red markings.
                if(otherTiles.All(t=>t.Accepted&&t.Id==value.Id)&&value.Id<34&&
                    (value.Id>=27||value.Id%9!=4)&&value.Error<.29&&value.Margin>.12){
                    ids.Add(value.Id);sides++;called=value.Id;continue;
                }
            }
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
    static List<Surface> ConnectedRows(List<Surface> sorted,bool horizontal){
        var remaining=new HashSet<Surface>(sorted);
        var rows=new List<Surface>();
        foreach(var start in sorted){
            if(!remaining.Remove(start))continue;
            var group=new List<Surface>{start};
            for(int i=0;i<group.Count;i++){
                var tile=group[i];
                foreach(var other in sorted){
                    if(!remaining.Contains(other))continue;
                    if(!Touching(tile,other,horizontal)&&!Touching(other,tile,horizontal)&&!Stacked(tile,other,horizontal))continue;
                    remaining.Remove(other);group.Add(other);
                }
            }
            if(group.Count>=3)rows.AddRange(group.OrderBy(s=>Along(s,horizontal)));
        }
        return rows;
    }
    List<TileGroup> ReadOpponents(Bitmap b,Pixels p){
        var view=ButtonReader.Viewport(b.Size);int w=view.Width;
        var zones=new[]{Rectangle.Empty,Area(view,.012,.10,.275,.825),Area(view,.16,.00,.64,.127),Area(view,.70,.00,.285,.84)};
        var result=new List<TileGroup>();
        for(int seat=1;seat<=3;seat++){
            bool horizontal=seat==2;
            var surfaces=Surfaces(p,zones[seat],(int)(w*.015),(int)(w*.066),(int)(w*.011),(int)(w*.049),true,true)
                .Where(t=>t.Shade!=3).ToList();
            var faces=surfaces.Where(s=>{
                double x=(s.Box.Left+s.Box.Width*.5-view.Left)/w;
                double y=(s.Box.Top+s.Box.Height*.5-view.Top)/view.Height;
                if(horizontal)return y<.11;
                return Math.Abs(x-(seat==1?.255-.24*y:.755+.23*y))<.071;
            }).OrderBy(s=>Along(s,horizontal)).ToList();
            // Portrait details can share a scanline with a meld. An isolated
            // surface cannot belong to any of the adjacent or stacked sets.
            faces=ConnectedRows(faces,horizontal);
            for(int i=0,groups=0;i<faces.Count&&groups<4;i++){
                foreach(int n in new[]{4,3}){
                    if(i+n>faces.Count)continue;
                    var group=faces.GetRange(i,n);
                    var cross=group.Where(s=>!s.Back&&CrosswiseInSet(s,group,seat)).ToList();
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
    void ReadVisibleGroups(Bitmap b,Pixels p,Frame f,List<Rectangle> row,out List<Surface> baseline){
        int needed=(14-row.Count)/3,w=row[0].Width;
        var view=ButtonReader.Viewport(b.Size);
        var area=Area(view,.335,.77,.65,.225);
        var faces=Surfaces(p,area,(int)(w*.55),(int)(w*1.33),(int)(w*.43),(int)(w*1.05),true);
        baseline=faces.Where(s=>Math.Abs(s.Box.Bottom-(row[0].Bottom-w*.50))<w*.36)
            .OrderByDescending(s=>s.Box.Right).ToList();
        // In replay only, the next-difference button can split the last face.
        // Two matching tiles with the middle one turned cannot be a chi.
        if(f.Replay&&needed==1&&baseline.Count==2&&faces.Count==2){
            var mid=baseline[0];var left=baseline[1];
            if(!left.Back&&!mid.Back&&left.Box.Left>view.Left+.80*view.Width&&
                mid.Box.Right>view.Left+.90*view.Width&&mid.Box.Right<view.Left+.93*view.Width&&
                left.Box.Width<=1.24*left.Box.Height&&mid.Box.Width>1.4*mid.Box.Height&&
                Math.Abs(mid.Box.Left-left.Box.Right)<.20*w&&Math.Abs(mid.Box.Bottom-left.Box.Bottom)<.10*w){
                var a=SurfaceTile(p,left,RotateFlipType.RotateNoneFlipNone,true);
                var bMid=SurfaceTile(p,mid,RotateFlipType.Rotate90FlipNone,true);
                // Require the uncovered paper at the lower edge of tile three.
                int paper=0;
                for(int i=1;i<=6;i++)
                    if(StickWhite(p,mid.Box.Right+w*i/10,mid.Box.Bottom-w/16))paper++;
                if(paper>=4&&a.Accepted&&a.Id<27&&a.Id%9!=4&&a.Error<.09&&a.Margin>.09&&
                    a.Id==bMid.Id&&bMid.Error<.19&&bMid.Margin>.06){
                    f.Meld=new[]{a.Id,a.Id,a.Id};
                    f.Groups.Add(new TileGroup{Ids=f.Meld,Called=a.Id,Left=left.Box.Left});
                }
            }
        }
        if(baseline.Count<needed*3||baseline.Count>needed*4)return;
        var baseTiles=baseline;
        if(!f.Replay&&baseTiles.Any(t=>t.Box.Width>1.36*t.Box.Height&&
            faces.Any(u=>!baseTiles.Contains(u)&&Above(u,t,w)))&&ReviewLayout(b,f,true))return;
        var groups=new List<TileGroup>();
        if(!ParseGroups(p,baseline,faces,0,needed,w,groups)){
            if(!f.Replay&&ReviewLayout(b,f,false))return;
            if(!f.Replay||baseline.Count<3)return;
            var edge=ReplayEdgeGroup(p,view,baseline.Take(3).ToList(),faces,w);
            if(edge==null)return;
            groups.Add(edge);
            if(!ParseGroups(p,baseline,faces,3,needed-1,w,groups))return;
        }
        f.Groups=groups;f.Meld=groups.SelectMany(g=>g.Ids).ToArray();
    }
    TileGroup ReplayEdgeGroup(Pixels p,Rectangle view,List<Surface> row,List<Surface> faces,int w){
        // The navigator covers the right edge. Infer a hidden face only
        // when the two visible faces give a unique legal chi or pon.
        var right=row[0];var middle=row[1];var left=row[2];
        // Honors cannot form a chi. Require the normal three-face geometry
        // and a high-confidence left face outside the replay controls.
        if(row.All(t=>!t.Back)&&left.Box.Left>view.Left+.80*view.Width&&
           left.Box.Width<=1.24*left.Box.Height&&row.Count(t=>t.Box.Width>1.40*t.Box.Height)==1&&
           row.Max(t=>t.Box.Bottom)-row.Min(t=>t.Box.Bottom)<w*.10&&
           Math.Abs(middle.Box.Left-left.Box.Right)<w*.20&&Math.Abs(right.Box.Left-middle.Box.Right)<w*.20&&
           !faces.Except(row).Any(t=>row.Any(u=>Stacked(t,u,true)))){
            var first=SurfaceTile(p,left,RotateFlipType.RotateNoneFlipNone,true);
            if(first.Id>=27&&first.Id<=33&&first.Id!=31&&first.Error<.09&&first.Margin>.13&&
               row.Take(2).Select(t=>SurfaceTile(p,t,t.Box.Width>1.40*t.Box.Height?
                   RotateFlipType.Rotate90FlipNone:RotateFlipType.RotateNoneFlipNone,true)).All(h=>!h.Accepted||h.Id==first.Id))
                return new TileGroup{Ids=new[]{first.Id,first.Id,first.Id},Called=first.Id,Left=left.Box.Left};
        }
        if(row.Any(s=>s.Back)||right.Box.Left<view.Left+.88*view.Width||
           middle.Box.Width>1.24*middle.Box.Height||
           row.Max(s=>s.Box.Bottom)-row.Min(s=>s.Box.Bottom)>w*.12||
           Math.Abs(middle.Box.Left-left.Box.Right)>w*.20||Math.Abs(right.Box.Left-middle.Box.Right)>w*.20)return null;
        var upright=SurfaceTile(p,middle,RotateFlipType.RotateNoneFlipNone,true);
        if(right.Box.Width>=1.40*right.Box.Height&&left.Box.Width<=1.24*left.Box.Height){
            if(faces.Any(s=>s!=right&&Math.Abs(s.Box.Left-right.Box.Left)<w*.4&&Math.Abs(s.Box.Bottom-right.Box.Top)<w*.30))return null;
            var first=SurfaceTile(p,left,RotateFlipType.RotateNoneFlipNone,true);
            bool matchingDots=first.Id>=9&&first.Id<18&&first.Margin>.13&&upright.Error<.30&&upright.Margin>.07;
            if(!first.Accepted||first.Id!=upright.Id||!matchingDots&&(upright.Error>.24||upright.Margin<.02)||
               first.Id>=34||first.Id<27&&first.Id%9==4)return null;
            return new TileGroup{Ids=new[]{first.Id,first.Id,first.Id},Called=first.Id,Left=left.Box.Left};
        }
        if(left.Box.Width<1.40*left.Box.Height||right.Box.Width>1.24*right.Box.Height||upright.Error>.235||upright.Margin<.065)return null;
        var called=SurfaceTile(p,left,RotateFlipType.Rotate90FlipNone,true);
        if(!called.Accepted||called.Id==upright.Id)return null;
        var completions=Enumerable.Range(0,27).Where(id=>LegalGroup(new List<int>{called.Id,upright.Id,id})).ToList();
        if(completions.Count!=1||completions[0]%9==4)return null;
        var last=SurfaceTile(p,right,RotateFlipType.RotateNoneFlipNone,true);
        if(last.Accepted&&last.Id!=completions[0])return null;
        return new TileGroup{Ids=new[]{called.Id,upright.Id,completions[0]},Called=called.Id,Left=left.Box.Left};
    }
    // A chi from the preceding player has its called tile on the left.
    // Two confident upright reads can disambiguate a foreshortened glyph.
    int CalledChi(Pixels p,List<Surface> faces,HandTile side){
        if(faces.Count!=3||faces.Any(s=>s.Back)||faces.Skip(1).Any(s=>s.Box.Width>1.36*s.Box.Height))return -1;
        var a=SurfaceTile(p,faces[1],RotateFlipType.RotateNoneFlipNone,true);
        var b=SurfaceTile(p,faces[2],RotateFlipType.RotateNoneFlipNone,true);
        return UniqueChiTile(side,a,b);
    }
    static int UniqueChiTile(HandTile side,HandTile a,HandTile b){
        if(!a.Accepted||!b.Accepted||Tiles.Base(a.Id)==Tiles.Base(b.Id))return -1;
        var candidates=Enumerable.Range(0,37).Where(i=>side.Scores[i]<.15&&
            side.Scores[i]-side.Error<.032&&LegalGroup(new[]{i,a.Id,b.Id})).ToArray();
        return candidates.Length==1?candidates[0]:-1;
    }
    // Wan glyphs share most strokes. Require the three independent best
    // matches to agree on a legal set and reject every close legal rival.
    static bool JointWan(HandTile[] read){
        if(read.Any(v=>v.Id>=9||v.Error>.12)||!read.Any(v=>v.Accepted))return false;
        int[] best=read.Select(v=>v.Id).ToArray();
        if(!LegalGroup(best))return false;
        var near=read.Select(v=>Enumerable.Range(0,37).Where(i=>v.Scores[i]-v.Error<.025).ToArray()).ToArray();
        foreach(int a in near[0])foreach(int b in near[1])foreach(int c in near[2]){
            if(a==best[0]&&b==best[1]&&c==best[2])continue;
            if(LegalGroup(new[]{a,b,c})&&read[0].Scores[a]+read[1].Scores[b]+read[2].Scores[c]-read.Sum(v=>v.Error)<.025)return false;
        }
        return true;
    }
    TileGroup CorroboratedSet(Pixels p,List<Surface> tiles){
        if(tiles.Count==4&&tiles[0].Back&&tiles[3].Back&&tiles.All(t=>t.Box.Width<=1.36*t.Box.Height)&&
            !tiles[1].Back&&!tiles[2].Back){
            var pair=tiles.Skip(1).Take(2).Select(t=>SurfaceTile(p,t,RotateFlipType.RotateNoneFlipNone,true)).ToArray();
            int id=pair[0].Id;
            if(id<27&&id%9!=4&&pair[1].Id==id&&pair.All(v=>v.Error<=.24&&v.Margin>=.035)&&pair.Sum(v=>v.Margin)>=.115)
                return new TileGroup{Ids=new[]{id,id,id,id},Called=-1,Left=tiles[0].Box.Left};
        }
        if(tiles.Count==3&&tiles.All(t=>!t.Back&&(t.Box.Width>1.36*t.Box.Height)==(t==tiles[0]))){
            var read=tiles.Select((t,i)=>SurfaceTile(p,t,(RotateFlipType)(i==0?1:0),true)).ToArray();
            if(read[0].Id!=read[1].Id&&JointWan(read))
                return new TileGroup{Ids=read.Select(v=>v.Id).ToArray(),Called=read[0].Id,Left=tiles[0].Box.Left};
        }
        return null;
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
                if(horizontal&&tile==tiles[0]&&!value.Accepted){
                    int inferred=CalledChi(p,tiles,value);
                    if(inferred>=0){ids.Add(inferred);sideCount++;side=tile;called=inferred;continue;}
                }
                if(horizontal&&!value.Accepted){
                    var other=SurfaceTile(p,tile,RotateFlipType.Rotate270FlipNone,true);
                    bool agreed=value.Id==other.Id&&Math.Min(value.Error,other.Error)<.32&&Math.Max(value.Margin,other.Margin)>.075;
                    if(other.Error<value.Error)value=other;
                    weakSide=agreed&&!value.Accepted&&(value.Error>.255||value.Margin<.065);
                }
                if(!horizontal&&!value.Accepted&&count==3&&side==tiles[0]&&tile!=tiles[0]&&value.Error<.14){
                    // The two other faces must be confident, including the called face.
                    var neighbor=tiles.First(t=>t!=tile&&t!=side);
                    var other=SurfaceTile(p,neighbor,RotateFlipType.RotateNoneFlipNone,true);
                    var rotated=SurfaceTile(p,side,RotateFlipType.Rotate90FlipNone,true);
                    if(rotated.Accepted&&other.Accepted&&UniqueChiTile(value,rotated,other)==value.Id){
                        ids.Add(value.Id);supported++;continue;
                    }
                }
                if(value.Accepted)strong++;
                else if((!horizontal||!weakSide)&&(value.Error>.255||value.Margin<.065))break;
                if(!horizontal&&(value.Accepted||value.Error<.235&&value.Margin>.065))supported++;
                ids.Add(value.Id);
                if(horizontal){sideCount++;side=tile;called=value.Id;}
            }
            if(ids.Count!=count||strong==0||(weakSide&&supported<count-1)){
                var checkedSet=CorroboratedSet(p,tiles);
                if(checkedSet==null)continue;
                groups.Add(checkedSet);
                if(ParseGroups(p,baseline,all,at+count,remaining-1,w,groups))return true;
                groups.RemoveAt(groups.Count-1);
                continue;
            }
            if(ids.Contains(-1)){
                var shown=ids.Where(t=>t>=0).Select(Tiles.Base).ToArray();
                if(count!=4||sideCount!=0||!tiles[0].Back||!tiles[3].Back||shown.Length!=2||shown[0]!=shown[1])continue;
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
