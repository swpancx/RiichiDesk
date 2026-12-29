using System;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
// A small residual preference model for alternatives near the existing
// policy. Inputs are public hand features, never replay annotations.
public static class DiscardPreference {
    static readonly double[] weights={
        -0.277066816598, 3.01276367289, 0.374010969292, 0.904347563967, -0.200689461227,
        0.537653763878, 0.0765971212954, -0.114421436676, 0.172699823779, 0.113716568333,
        0.984530575618, 1.12137350281, 0.363879086359, 1.08503487926, 0.676693240213,
        1.06339581008, -0.762834007387, 0.105056794374, 0.453171096996, 0.675199485732,
        -0.01160403252, 0.428196375135, 0.154323613363, -0.220301018969, 0.0994820305015,
        0, 0.206380572281, -0.856481293802, -0.0274454112189, -0.587813871171,
        0.404659237523, -0.399119970545, -0.166974095151, -0.0927382228115
    };
    const double PreferenceMargin=0.6;
    public static double[] Describe(Frame f,List<Choice> choices,Choice cut){
        var best=choices[0];int id=Tiles.Base(cut.Tile),index=choices.IndexOf(cut);
        int[] c=Tiles.Counts(f.Ids),known=f.Known;int copies=c[id];c[id]--;
        bool suited=id<27,terminal=suited&&(id%9==0||id%9==8);
        int adjacent=0,gap=0,runs=0;
        if(suited){
            for(int k=Math.Max(id-id%9,id-2);k<=Math.Min(id-id%9+8,id+2);k++){
                if(Math.Abs(k-id)==1)adjacent+=Math.Min(1,c[k]);
                if(Math.Abs(k-id)==2)gap+=Math.Min(1,c[k]);
            }
            for(int lo=Math.Max(id-id%9,id-2);lo<=Math.Min(id,id-id%9+6);lo++)
                if(Enumerable.Range(lo,3).All(t=>t==id||c[t]>0))runs++;
        }
        int live=Math.Max(0,4-known[id]);
        var threatened=Enumerable.Range(1,3).Where(seat=>f.Riichi[seat]).ToArray();
        var rivers=f.Rivers.Concat(f.EarlierDiscards);
        bool safe=threatened.Length>0&&threatened.All(seat=>rivers.Any(t=>t.Seat==seat&&Tiles.Base(t.Id)==id)||
            (f.PassedAfterRiichi[seat]&(1UL<<id))!=0);
        double scale=Math.Max(60,Math.Abs(best.Adjusted));
        // Count still-unseen neighbours that can connect a surviving copy.
        // Duplicate tiles in the hand do not create additional wall tiles.
        double closeLive=0,gapLive=0,doraLink=0;
        if(suited)for(int n=Math.Max(id-id%9,id-2);n<=Math.Min(id-id%9+8,id+2);n++){
            int delta=Math.Abs(n-id);if(delta==0)continue;
            int unseen=Math.Max(0,4-known[n]);
            if(delta==1)closeLive+=unseen;else gapLive+=unseen;
            if(f.Bonus(n)>0)doraLink+=unseen/(4.0*delta);
        }
        double early=Math.Min(1,f.EstimatedWall/68.0);
        return new[]{
            index==0?1.0:0,index==0&&!string.IsNullOrEmpty(best.Reason)?1.0:0,-Math.Log(1+index),
            Math.Max(-2,Math.Min(2,(cut.Adjusted-best.Adjusted)/scale)),
            -(double)(cut.Distance-best.Distance),Math.Log((1.0+cut.Outs)/(1.0+best.Outs)),
            (best.ExpectedLoss-cut.ExpectedLoss)/1000, safe?1.0:0,
            -(double)f.Bonus(cut.Tile),-Math.Max(0,copies-1),-runs,-adjacent/2.0,-gap/2.0,
            terminal?1.0:0,suited&&!terminal&&adjacent==0&&gap==0?1.0:0,
            id>=27&&f.HonorHan(id)==0?1.0:0,id>=27&&f.HonorHan(id)>0?live/3.0:0,
            threatened.Length==0?0:(copies-1)/3.0,
            f.Ids.Last()==cut.Tile?1.0:0,rivers.Any(t=>t.Seat==0&&Tiles.Base(t.Id)==id)?1.0:0,
            cut.KeepsSafeTile?1.0:0,
            suited&&c.Skip(id/9*9).Take(9).Sum()==0?1.0:0,
            suited?Math.Abs(id%9-4)/4.0:0,
            live/4.0, suited&&adjacent>0&&copies>1?1.0:0,
            threatened.Length>0&&f.Ids.Last()==cut.Tile?1.0:0,
            id>=27&&f.HonorHan(id)>0&&known[id]>=2?1.0:0,
            closeLive/8,gapLive/8,doraLink,
            id>=27&&copies==1?live*early/3:0,
            cut.Distance>=2&&suited&&adjacent==0?closeLive*early/8:0,
            threatened.Length>0&&safe?(1-early)*(1+Math.Min(1,copies-1)):0,
            cut.Distance==0?Math.Log(1+cut.WinningOuts)/3:0
        };
    }
    public static bool Eligible(Frame frame,List<Choice> choices,Choice cut){
        var best=choices[0];
        if(cut==best)return true;
        bool saferRetreat=frame.Riichi.Skip(1).Any(x=>x)&&cut.Distance==best.Distance+1&&
            cut.ExpectedLoss+120<best.ExpectedLoss;
        if(!saferRetreat&&(cut.Distance!=best.Distance||cut.YakuDistance>best.YakuDistance)||cut.Tile>=34&&best.Tile<34)return false;
        if(choices.IndexOf(cut)>5||cut.ExpectedLoss>best.ExpectedLoss+60)return false;
        if(cut.ExpectedLoss>best.ExpectedLoss&&cut.Adjusted<best.Adjusted&&
           cut.Distance==best.Distance&&cut.Outs==best.Outs&&
           Math.Abs(cut.WinPoints-best.WinPoints)<.01&&cut.WinChance<=best.WinChance)return false;
        return best.Adjusted-cut.Adjusted<=Math.Max(12,.16*Math.Abs(best.Adjusted));
    }
    public static void Apply(Frame f,List<Choice> choices){
        if(choices.Count<2)return;
        var ranked=choices.Where(c=>Eligible(f,choices,c)).Select(c=>new{
            Cut=c,Score=Describe(f,choices,c).Zip(weights,(a,b)=>a*b).Sum()
        }).OrderByDescending(x=>x.Score).ToList();
        var original=ranked.First(x=>x.Cut==choices[0]);
        if(ranked[0].Cut==original.Cut||ranked[0].Score<=original.Score+PreferenceMargin||ranked[0].Cut.BreaksAnchor)return;
        var next=ranked[0].Cut;
        choices.Remove(next);choices.Insert(0,next);
        next.Reason="收益相近，按已复盘牌例校准后的牌形与风险偏好选牌";
    }
}
}
