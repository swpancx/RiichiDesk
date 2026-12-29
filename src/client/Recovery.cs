using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace RiichiDesk {
public partial class Frame {
    internal string RecoveryInfo="";
    internal Frame ForTick(){
        // SceneReader owns the raw recognition. A cached scene must never inherit
        // the previous tick's inferred groups, riichi flags or remembered river.
        var copy=(Frame)MemberwiseClone();
        copy.Riichi=(bool[])Riichi.Clone();
        copy.NotPon=NotPon.ToList();
        copy.FaintPon=FaintPon.ToList();
        return copy;
    }
    internal void RecordRecovery(string message){
        if(!RecoveryInfo.Contains(message))RecoveryInfo+=(RecoveryInfo.Length==0?"":"|")+message;
    }
    internal string Sources(int id){
        Func<int,bool> same=x=>Tiles.Base(x)==id;
        return "手"+Ids.Count(same)+"自副"+Meld.Count(same)+"现河"+Rivers.Count(t=>same(t.Id))+
            "旧河"+PastRiver.Count(same)+"对副"+ExposedIds.Count(same)+"指"+Indicators.Count(same);
    }
    internal string DiagnosticDetails(){
        string detail=RecoveryInfo;
        if(!Valid&&Row.Count!=0){
            var rejected=Row.Select((t,i)=>t.Accepted?"":(i+1).ToString()).Where(s=>s!="");
            detail+=" 副露组="+Open+" 未通过手牌位="+string.Join(",",rejected);
            if(!Row[0].Accepted)detail+=" 手牌起点="+string.Join(",",Row.Take(2).Select(t=>t.Face.X+"."+t.Face.Width));
        }
        var counts=Known;
        for(int i=0;i<counts.Length;i++)if(counts[i]>4){
            detail+=" "+i+"="+Sources(i);
            var spots=Rivers.Where(t=>Tiles.Base(t.Id)==i).Select(t=>t.Seat+"@"+t.Position.X+"."+t.Position.Y+
                "~"+(int)(1000*t.Error)+"/"+(int)(1000*t.Margin));
            detail+=" 现河位置="+string.Join(",",spots);
        }
        return detail;
    }
}

public partial class TablePilot {
    Frame lastOpen;
    int pendingCalled=-1;
    bool pendingUnknownPon;
    // The sidebar sometimes joins the left end of an otherwise regular
    // waiting hand. This cannot authorize a discard. Re-read every meld
    // from the current capture before accepting the shorter row.
    internal static Frame WaitingRow(Frame f,Size size){
        if(f.Open!=0||f.Row.Count<5||f.Row.Count>11||f.Row.Count%3!=2||
           f.Row[0].Accepted||f.Row.Skip(1).Any(t=>!t.Accepted||t.Disabled))return null;
        var v=ButtonReader.Viewport(size);
        var first=f.Row[1].Face;
        if(first.Width<16||f.Row[0].Face.Left-v.X>=v.Width*.091||
           first.Left-v.X<v.Width*.095||first.Left-v.X>v.Width*.136)return null;
        for(int i=2;i<f.Row.Count;i++){
            var a=f.Row[i-1];var b=f.Row[i];
            if(Math.Abs(b.Face.Left-a.Face.Right)>first.Width*.115||
               Math.Abs(b.Face.Bottom-first.Bottom)>first.Width*.12||
               Tiles.Base(a.Id)>Tiles.Base(b.Id))return null;
        }
        var shorter=f.ForTick();shorter.Row=f.Row.Skip(1).ToList();
        shorter.RecordRecovery("左侧边栏与手牌分离");
        return shorter;
    }
    static bool CompatibleTable(Frame a,Frame b){
        return a!=null&&a.Valid&&!a.Replay&&
            (a.ObservedWall<0||b.ObservedWall<0||b.ObservedWall<=a.ObservedWall)&&
            (a.Table.HandNumber<=0||b.Table.HandNumber<=0||a.Table.HandNumber==b.Table.HandNumber)&&
            (a.SeatWind<0||b.SeatWind<0||a.SeatWind==b.SeatWind);
    }
    // Only propose identities. The current screenshot must independently
    // corroborate the groups and supply every selectable tile rectangle.
    List<TileGroup> ExpectedGroups(Frame f,Size size){
        int needed=(14-f.Row.Count)/3;
        if(CompatibleTable(beforeCall,f)&&beforeCall.Waiting&&beforeCall.Open+1==needed&&
           pendingSLPair==null&&pendingCalled<0&&pendingUnknownPon&&
           DateTime.UtcNow<=pendingUntil&&size==pendingBounds.Size&&beforeCall.Row.Count==f.Row.Count+2){
            var removed=beforeCall.Ids.ToList();
            if(f.Ids.All(id=>removed.Remove(id))&&removed.Count==2&&Tiles.Base(removed[0])==Tiles.Base(removed[1])){
                int kind=Tiles.Base(removed[0]);
                // The third five may be red. Require a direct reading in that case.
                if(kind>=27||kind%9!=4||removed.Any(id=>id>=34))
                    return beforeCall.Groups.Concat(new[]{new TileGroup{Called=kind,Ids=removed.Concat(new[]{kind}).ToArray()}}).ToList();
            }
        }
        if(CompatibleTable(beforeCall,f)&&beforeCall.Waiting&&beforeCall.Open+1==needed&&
            pendingSLPair!=null&&pendingSLPair.Length==2&&pendingCalled>=0&&
            DateTime.UtcNow<=pendingUntil&&size==pendingBounds.Size){
            var left=beforeCall.Ids.ToList();
            if(pendingSLPair.All(id=>left.Remove(id))&&f.Ids.All(id=>left.Remove(id))&&left.Count<=1){
                var added=new TileGroup{Called=pendingCalled,Ids=pendingSLPair.Concat(new[]{pendingCalled}).ToArray()};
                if(left.Count==0||!added.Forbids(left[0]))return beforeCall.Groups.Concat(new[]{added}).ToList();
            }
        }
        if(CompatibleTable(lastOpen,f)&&lastOpen.Groups.Count==needed){
            var left=lastOpen.Ids.ToList();
            if(f.Ids.Count(id=>!left.Remove(id))<=1&&left.Count<=1)return lastOpen.Groups;
        }
        return null;
    }
}

public partial class Vision {
    static bool Supports(HandTile t,int id){
        if(t.Accepted)return t.Id==id;
        return t.Error<.30&&(t.Id==id||t.Scores!=null&&t.Scores[id]-t.Error<.035);
    }
    // After a reset, two matching upright faces rule out a sequence. Do
    // not infer the colour of a five, a missing tile or a stacked kan.
    static TileGroup ReadIndependent(HandTile[] upright,HandTile side){
        if(side.Accepted&&upright.All(t=>t.Accepted)){
            var ids=new[]{side.Id,upright[0].Id,upright[1].Id};
            if(LegalGroup(ids))return new TileGroup{Called=side.Id,Ids=ids};
        }
        int id=upright[0].Id;
        // Two dim but well-separated identical readings plus a clear
        // rotated tile. Never infer a red five from a normal five.
        if(side.Accepted&&side.Id==id&&id>=0&&id<34&&(id>=27||id%9!=4)&&
            upright.All(t=>t.Id==id&&t.Error<.215&&t.Margin>.050))
            return new TileGroup{Called=id,Ids=new[]{id,id,id}};
        if(!upright.All(t=>t.Accepted&&t.Id==id)||id>=34||id<27&&id%9==4||
            !Supports(side,id)||side.Error>.26)return null;
        return new TileGroup{Called=id,Ids=new[]{id,id,id}};
    }
    static int[] MatchSet(TileGroup group,HandTile[] upright,HandTile side,int turned){
        if(group.Ids.Length!=3||group.Called<0||!LegalGroup(group.Ids))return null;
        var pair=group.Ids.ToList();
        if(!pair.Remove(group.Called)||!Supports(side,group.Called))return null;
        if(turned!=0&&group.Ids.Select(Tiles.Base).Distinct().Count()>1)return null;
        if(Tiles.Base(group.Called)<27&&Tiles.Base(group.Called)%9==4&&!side.Accepted)return null;
        bool normal=Supports(upright[0],pair[0])&&Supports(upright[1],pair[1]);
        bool reverse=Supports(upright[0],pair[1])&&Supports(upright[1],pair[0]);
        if(!normal&&!reverse||normal&&reverse&&pair[0]!=pair[1])return null;
        var all=upright.Concat(new[]{side});
        if(!all.Any(t=>t.Accepted)&&!all.All(t=>t.Error<.20&&t.Margin>.012))return null;
        if(!normal)pair.Reverse();
        pair.Insert(turned,group.Called);
        return pair.ToArray();
    }
    internal Frame CheckExposed(Bitmap b,Frame f,List<TileGroup> expected){
        int count=(14-f.Row.Count)/3,w=f.Row[0].Face.Width;
        if(w<16||count<1||count>4||expected!=null&&expected.Count!=count)return null;
        var view=ButtonReader.Viewport(b.Size);
        int start=f.Row[0].Face.Left-view.Left;
        if(start<view.Width*.08||start>view.Width*.15||f.Row.Any(t=>Math.Abs(t.Face.Width-w)>w*.18))return null;
        var p=new Pixels(b);
        int bottom=f.Row.Select(t=>t.Face.Bottom).OrderBy(y=>y).ElementAt(f.Row.Count/2);
        var area=Area(view,.335,.77,.65,.225);
        var faces=Surfaces(p,area,(int)(w*.50),(int)(w*1.40),(int)(w*.40),(int)(w*1.10),true,true);
        var row=faces.Where(s=>s.Box.Left>f.Row.Last().Face.Right&&Math.Abs(s.Box.Bottom-(bottom-w*.50))<w*.41)
            .OrderByDescending(s=>s.Box.Right).ToList();
        // A concealed kan occupies four columns: back, face, face, back.
        // Count the two backs only as a pair. A stacked kan or an occluded
        // group cannot be reconstructed from the old hand alone.
        int backs=row.Count(s=>s.Back),wanted=3*count+backs/2;
        f.RecordRecovery("副露候选"+row.Count+"/"+wanted+(expected==null?"独立":"有记录"));
        if(backs%2!=0||row.Count!=wanted||Math.Abs(row[0].Box.Right-(view.Left+.947*view.Width))>w*.45)return null;
        var groups=new List<TileGroup>();
        int offset=0;
        for(int n=0;n<count;n++){
            if(offset>=row.Count)return null;
            int length=row[offset].Back?4:3;
            var trio=row.Skip(offset).Take(length).Reverse().ToList();
            if(trio.Count!=length)return null;
            offset+=length;
            if(trio.Max(s=>s.Box.Bottom)-trio.Min(s=>s.Box.Bottom)>w*.23||
                trio.Skip(1).Where((s,i)=>Math.Abs(s.Box.Left-trio[i].Box.Right)>w*.29).Any())return null;
            var turned=trio.Where(s=>s.Box.Width>1.36*s.Box.Height).ToList();
            if(length==4){
                if(turned.Count!=0||!trio[0].Back||trio[1].Back||trio[2].Back||!trio[3].Back)return null;
                var pair=trio.Skip(1).Take(2).Select(s=>SurfaceTile(p,s,RotateFlipType.RotateNoneFlipNone,true)).ToArray();
                int id=Tiles.Base(pair[0].Id);
                if(pair.Any(t=>!t.Accepted||Tiles.Base(t.Id)!=id)||id<27&&id%9==4&&pair.Count(t=>t.Id>=34)!=1)return null;
                var kan=new[]{id,pair[0].Id,pair[1].Id,id};
                if(expected!=null&&(expected[n].Called>=0||!expected[n].Ids.OrderBy(x=>x).SequenceEqual(kan.OrderBy(x=>x))))return null;
                groups.Add(new TileGroup{Ids=kan,Called=-1,Left=trio[0].Box.Left});
                f.RecordRecovery("暗杠复读"+id);
                continue;
            }
            if(trio.Any(s=>s.Back)||turned.Count!=1)return null;
            var side=turned[0];
            var raised=faces.Where(s=>!row.Contains(s)&&Above(s,side,w)).ToList();
            if(raised.Count>1)return null;
            var upright=trio.Where(t=>t!=side).Select(t=>SurfaceTile(p,t,RotateFlipType.RotateNoneFlipNone,true)).ToArray();
            var horizontal=SurfaceTile(p,side,RotateFlipType.Rotate90FlipNone,true);
            f.RecordRecovery("牌面"+n+"["+string.Join(",",upright.Concat(new[]{horizontal}).Select(t=>t.Id+(t.Accepted?"":"?")))+"]");
            var group=expected==null?ReadIndependent(upright,horizontal):expected[n];
            var ids=group==null?null:MatchSet(group,upright,horizontal,trio.IndexOf(side));
            if(raised.Count!=0||ids==null){
                var reviewed=ReviewOpenSet(p,trio,side,raised.FirstOrDefault(),f,expected==null?null:expected[n]);
                if(reviewed==null)return null;
                groups.Add(reviewed);continue;
            }
            groups.Add(new TileGroup{Ids=ids,Called=group.Called,Left=trio[0].Box.Left});
        }
        if(offset!=row.Count)return null;
        var copy=f.ForTick();
        copy.Groups=groups;copy.Meld=groups.SelectMany(g=>g.Ids).ToArray();
        if(!copy.Valid)return null;
        copy.RecordRecovery(expected==null?"副露独立复读":"副露与手牌变化吻合");
        return copy;
    }
}
}
