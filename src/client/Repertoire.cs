using System;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
// A small residual preference model for alternatives near the existing
// policy. Inputs are public hand features, never replay annotations.
public static class DiscardPreference {
    static readonly double[] weights={
        -0.726446356742, 3.42005352399, 0.716948971849, 1.34276053702, -0.300171881901,
        1.17678188942, 0.0798367128766, -0.246595801526, 0.723561844411, 0.494073963968,
        0.426393329547, 1.90304724374, -0.574690783199, 1.13171333985, 0.734132272018,
        1.15363454495, -0.739353197682, 0.163109827151, 0.384120142006, 1.3967069736,
        -0.0203300261312, 0.323361081492, 0.240025763678, -0.463806625714, 0.287812534878,
        0, -0.239729622691, -0.852663124905, 0.528106078356, -1.58247462083,
        1.23399608587, -1.01851373629, -0.365426505535, -0.138708862415, 1.15918974379,
        -0.675521770507, -0.239581405773, -0.0453167704713, 0.580472984199, 0.274718977319,
        0.00833034624363, -0.123154563394, 0.345678919083, -0.0103084216393, -0.80676835592,
        0.13830028067, -0.0383005841189, -0.0574976871925
    };
    const double PreferenceMargin=0.7;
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
        int pairs=c.Count(n=>n>=2)+(copies==2?1:0);
        bool pairHand=f.Open==0&&pairs>=4;
        double valueHonor=id>=27?f.HonorHan(id):0;
        double lonely=suited&&adjacent==0&&gap==0&&copies==1?1:0;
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
            cut.Distance==0?Math.Log(1+cut.WinningOuts)/3:0,
            pairHand&&copies==2?1.0:0,pairHand&&copies==1?live/3.0:0,
            copies>=3?1.0:0,pairHand?runs:0.0,
            lonely*early,lonely*closeLive/8,
            valueHonor*live*early/3,valueHonor*(1-early),
            id>=27&&copies==1&&live==1?1.0:0,
            id>=27&&copies==1&&live==0?1.0:0,
            suited&&copies==1&&runs==0?adjacent*early/2:0,
            best.Distance==1?Math.Log((1.0+cut.TenpaiOuts)/(1.0+best.TenpaiOuts)):0,
            (1-early)*Math.Min(2,Math.Max(-2,(best.ExpectedLoss-cut.ExpectedLoss)/150)),
            threatened.Length>0&&safe&&copies>1?1.0:0
        };
    }
    public static bool Eligible(Frame frame,List<Choice> choices,Choice cut){
        var best=choices[0];
        if(cut==best)return true;
        bool saferRetreat=frame.Riichi.Skip(1).Any(x=>x)&&cut.Distance==best.Distance+1&&
            cut.ExpectedLoss+120<best.ExpectedLoss;
        if(!saferRetreat&&(cut.Distance!=best.Distance||cut.YakuDistance>best.YakuDistance)||cut.Tile>=34&&best.Tile<34)return false;
        if(choices.IndexOf(cut)>5||cut.BreaksAnchor||cut.ExpectedLoss>best.ExpectedLoss+60)return false;
        if(cut.ExpectedLoss>best.ExpectedLoss&&cut.Adjusted<best.Adjusted&&
           cut.Distance==best.Distance&&cut.Outs==best.Outs&&
           Math.Abs(cut.WinPoints-best.WinPoints)<.01&&cut.WinChance<=best.WinChance)return false;
        if(cut.Tile!=best.Tile&&cut.Distance==1&&cut.Outs==best.Outs&&
           Math.Abs(cut.Adjusted-best.Adjusted)<.001&&LeavesIsolatedAlternative(frame,best.Tile,cut.Tile))return false;
        bool developing=best.Distance>=1&&!frame.Riichi.Skip(1).Any(x=>x)&&cut.ExpectedLoss<=best.ExpectedLoss+15;
        double tolerance=developing?Math.Max(20,.25*Math.Abs(best.Adjusted)):Math.Max(12,.16*Math.Abs(best.Adjusted));
        return best.Adjusted-cut.Adjusted<=tolerance;
    }
    // Compare the two surviving tiles against the same remainder of the hand.
    // At equal one-away EV, retain a live connection to an existing pair
    // when the alternative would keep a completely isolated singleton.
    static bool LeavesIsolatedAlternative(Frame frame,int original,int challenger){
        int first=Tiles.Base(original),other=Tiles.Base(challenger);
        if(first>=27||other>=27||first/9!=other/9||first==other)return false;
        var counts=Tiles.Counts(frame.Ids);
        if(counts[first]!=1||counts[other]!=1)return false;
        counts[first]--;counts[other]--;
        bool linkedPair=false;
        for(int id=first/9*9;id<first/9*9+9;id++){
            if(counts[id]==0)continue;
            if(Math.Abs(id-first)<=2)return false;
            if(counts[id]<2||Math.Abs(id-other)>2)continue;
            for(int lo=Math.Max(id-id%9,Math.Max(id,other)-2);lo<=Math.Min(id-id%9+6,Math.Min(id,other));lo++)
                if(frame.Known[3*lo+3-id-other]<4)linkedPair=true;
        }
        return linkedPair;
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
