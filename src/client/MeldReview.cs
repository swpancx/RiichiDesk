using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;

namespace RiichiDesk {
public partial class Frame {
    internal bool CheckedLayout;
}
public partial class Vision {
    static bool Above(Surface upper,Surface side,int w){
        return !upper.Back&&upper!=side&&Math.Abs(upper.Box.Left-side.Box.Left)<w*.40&&
            Math.Abs(upper.Box.Bottom-side.Box.Top)<w*.30;
    }
    // Re-read the rank on the upper portion of the rectified face. A
    // horizontal face is rotated BEFORE slicing, as the bottom 万 character
    // otherwise dominates the comparison. Never change a confident reading.
    int ReadRank(Pixels p,Surface tile,bool sideways,HandTile full,Frame f,bool stackMate){
        if(full.Accepted)return full.Id;
        if(full.Id<0||Tiles.Base(full.Id)>8||full.Scores==null)return -1;
        var rot=sideways?RotateFlipType.Rotate90FlipNone:RotateFlipType.RotateNoneFlipNone;
        var reads=new List<HandTile>();
        foreach(double inset in new[]{.018,.038,.052}){
            using(var patch=FlatFace(p,tile,rot,inset)){
                reads.Add(Match(patch,new Rectangle(Point.Empty,patch.Size),true,true,14,true,false,false,true));
            }
        }
        f.RecordRecovery("副露数字@"+tile.Box.Left+"["+string.Join(",",reads.Select(ScoreNote))+"]");
        int id=reads[0].Id;
        if(id<0||Tiles.Base(id)>8||reads.Count(x=>x.Id==id)<2||
            reads.Any(x=>x.Id!=id&&x.Accepted))return -1;
        var same=reads.Where(x=>x.Id==id).OrderBy(x=>x.Error).ToArray();
        // The red five can flash white. Require all three ranks, the
        // full-face red reading and strong colour separation.
        if(id==34){
            return full.Id==34&&full.Error<.33&&full.Margin>.09&&same.Length==3&&
                same[0].Error<.26&&same.All(x=>x.Margin>.10)?id:-1;
        }
        if(full.Id==34||full.Error>.17||full.Scores[34]<full.Error+.04)return -1;
        if(same.Count(x=>x.Error<.245&&x.Margin>.027)>=2&&
           same.Any(x=>x.Error<.18&&x.Margin>.065))return id;
        // An upper added-kan tile is slightly smaller. It can contribute
        // only if every numeral agrees and the other three prove the rank.
        if(stackMate&&same.Length==3&&same.Any(x=>x.Error<.185&&x.Margin>.032)&&
           same.All(x=>x.Error<.265&&x.Margin>.01))return id;
        return -1;
    }
    TileGroup ReviewOpenSet(Pixels p,List<Surface> trio,Surface side,Surface upper,Frame f,TileGroup prior){
        int turned=trio.IndexOf(side);
        var ids=new List<int>();int clear=0;
        foreach(var tile in trio){
            bool horizontal=tile==side;
            var face=SurfaceTile(p,tile,horizontal?RotateFlipType.Rotate90FlipNone:RotateFlipType.RotateNoneFlipNone,true);
            int id=ReadRank(p,tile,horizontal,face,f,false);
            if(id<0)return null;
            if(face.Accepted)clear++;
            ids.Add(id);
        }
        if(!LegalGroup(ids)||ids.Count(x=>x>=34)>1)return null;
        bool same=ids.Select(Tiles.Base).Distinct().Count()==1;
        if(!same&&(turned!=0||Tiles.Base(ids[1])>=Tiles.Base(ids[2])))return null;
        if(clear==0&&(!same||upper==null))return null;
        int called=ids[turned];
        if(prior!=null&&(prior.Called<0||Tiles.Base(prior.Called)!=Tiles.Base(called)||
           prior.Ids.Length==3&&!prior.Ids.OrderBy(x=>x).SequenceEqual(ids.OrderBy(x=>x))))return null;
        if(upper!=null){
            if(!same||upper.Box.Width<=upper.Box.Height*1.36||
               Math.Abs(upper.Box.Width-side.Box.Width)>side.Box.Width*.18||
               Math.Abs(upper.Box.Height-side.Box.Height)>side.Box.Height*.19)return null;
            var face=SurfaceTile(p,upper,RotateFlipType.Rotate90FlipNone,true);
            int fourth=ReadRank(p,upper,true,face,f,true);
            if(fourth<0||Tiles.Base(fourth)!=Tiles.Base(called))return null;
            ids.Add(fourth);
            int rank=Tiles.Base(called);
            if(rank<27&&rank%9==4&&ids.Count(x=>x>=34)!=1)return null;
            f.RecordRecovery("加杠四张复核"+rank);
        }
        if(prior!=null&&prior.Ids.Length==4&&!prior.Ids.OrderBy(x=>x).SequenceEqual(ids.OrderBy(x=>x)))return null;
        return new TileGroup{Ids=ids.ToArray(),Called=called,Left=trio[0].Box.Left};
    }

    // Reuse the same cold path for live capture, F7 and importing an image.
    // If there is a fourth tile above a sideways one, no three-tile
    // fallback may silently turn it back into a pon.
    bool ReviewLayout(Bitmap b,Frame f,bool raised){
        if(f.Replay||f.Row.Count==0||f.Row.Any(t=>!t.Accepted))return false;
        var trial=f.ForTick();
        var result=CheckExposed(b,trial,null);
        if(result!=null&&(!raised||result.Groups.Any(g=>g.Called>=0&&g.Ids.Length==4))){
            f.Meld=result.Meld;f.Groups=result.Groups;f.RecoveryInfo=result.RecoveryInfo;f.CheckedLayout=true;return true;
        }
        if(raised){f.CheckedLayout=true;f.RecordRecovery("叠放副露待复核");return true;}
        return false;
    }
}
}
