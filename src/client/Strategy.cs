using System;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk {
public static class Tiles {
    public static int DoraAfter(int indicator){
        int id=Base(indicator);
        if(id<27)return id/9*9+(id%9+1)%9;
        if(id<31)return 27+(id-27+1)%4;
        return 31+(id-31+1)%3;
    }
    public static int Base(int id) { return id < 34 ? id : 4 + (id-34)*9; }
    public static string Name(int id) {
        if (id < 0) return "？";
        if (id >= 34) return "赤" + Name(Base(id));
        return id < 27 ? (id%9+1).ToString() + "万筒索"[id/9] : "东南西北白发中"[id-27].ToString();
    }
    public static int[] Counts(IEnumerable<int> ids) {
        var c=new int[34]; foreach(int id in ids) c[Base(id)]++; return c;
    }
}
public class Choice {
    public int Index, Tile, Distance, Outs, TwoDraw;
    public double WinChance,WinPoints,Expected;
    public double NextOuts,DealInChance,ExpectedLoss;
    public bool PreferDama;
    public int MinimumDamaRon,DrawTenpaiCredit;
    public double Adjusted {get{return (1-DealInChance)*(Expected+DrawTenpaiCredit)-ExpectedLoss;}}
    public List<int> Draws=new List<int>();
}
public partial class Strategy {
    // For every legal local completion retain its unary tile counts. Popcount of
    // the intersection gives exactly the number already present in the hand.
    readonly List<ulong>[,] suited=BuildShapes(9), honors=BuildShapes(7);
    readonly Dictionary<ulong,int[]> cache=new Dictionary<ulong,int[]>();
    static List<ulong>[,] BuildShapes(int size) {
        var result=new List<ulong>[5,2];
        for(int m=0;m<=4;m++) for(int p=0;p<=1;p++) {
            var found=new HashSet<ulong>();
            var c=new int[size];
            if(p==0) AddMelds(c,0,m,found);
            else for(int i=0;i<size;i++) { c[i]=2; AddMelds(c,0,m,found); c[i]=0; }
            result[m,p]=found.ToList();
        }
        return result;
    }
    static ulong Pack(int[] c,int start,int n) {
        ulong mask=0; for(int i=0;i<n;i++) mask|=((1UL<<c[start+i])-1)<<(4*i); return mask;
    }
    static void AddMelds(int[] c,int first,int left,HashSet<ulong> result) {
        if(left==0) {result.Add(Pack(c,0,c.Length));return;}
        int n=c.Length;
        for(int k=first;k<n+(n==9?7:0);k++) {
            if(k<n) {
                if(c[k]>1) continue;
                c[k]+=3; AddMelds(c,k,left-1,result); c[k]-=3;
            } else {
                int i=k-n; if(c[i]>=4||c[i+1]>=4||c[i+2]>=4) continue;
                c[i]++;c[i+1]++;c[i+2]++; AddMelds(c,k,left-1,result); c[i]--;c[i+1]--;c[i+2]--;
            }
        }
    }
    static int Pop(ulong x) {
        x-=((x>>1)&0x5555555555555555UL);
        x=(x&0x3333333333333333UL)+((x>>2)&0x3333333333333333UL);
        return (int)((((x+(x>>4))&0x0F0F0F0F0F0F0F0FUL)*0x0101010101010101UL)>>56);
    }
    int[] Local(int[] c,int group) {
        bool honor=group==3;
        ulong mask=Pack(c,group*9,honor?7:9),key=mask|(honor?1UL<<40:0);
        int[] best;
        if(cache.TryGetValue(key,out best)) return best;
        var shapes=honor?honors:suited;
        best=new int[10];
        for(int m=0;m<=4;m++) for(int p=0;p<=1;p++){
            int score=0,limit=Math.Min(Pop(mask),3*m+2*p);
            if(limit>0) foreach(ulong goal in shapes[m,p]){
                score=Math.Max(score,Pop(goal&mask)); if(score==limit) break;
            }
            best[2*m+p]=score;
        }
        cache[key]=best; return best;
    }
    static readonly int[] Ends={0,8,9,17,18,26,27,28,29,30,31,32,33};
    public int Shanten(int[] c,int open=0) {
        int[] dp=Local(c,0);
        for(int g=1;g<4;g++) {
            int[] loc=Local(c,g), next=new int[10];
            for(int m=0;m<=4;m++) for(int k=0;k<=m;k++) {
                int a=2*k,b=2*(m-k);
                next[2*m]=Math.Max(next[2*m],dp[a]+loc[b]);
                next[2*m+1]=Math.Max(next[2*m+1],Math.Max(dp[a+1]+loc[b],dp[a]+loc[b+1]));
            }
            dp=next;
        }
        int standard=13-3*open-dp[2*(4-open)+1];
        if(open>0)return standard;
        int pairs=0,distinct=0,ends=0,endPair=0;
        foreach(int n in c){if(n>0) distinct++; if(n>=2) pairs++;}
        foreach(int i in Ends){if(c[i]>0) ends++; if(c[i]>=2) endPair=1;}
        return Math.Min(standard,Math.Min(6-pairs+Math.Max(0,7-distinct),13-ends-endPair));
    }
    public Choice Evaluate13(int[] c,int[] known,int open=0) {
        var a=new Choice {Distance=Shanten(c,open)};
        for(int i=0;i<34;i++){
            if(known[i]>=4) continue;
            c[i]++; bool improves=Shanten(c,open)<a.Distance; c[i]--;
            if(improves){a.Draws.Add(i);a.Outs+=4-known[i];}
        }
        return a;
    }
    int TwoDrawWays(int[] c,int[] known,Choice first,int open) {
        int ways=0;
        foreach(int draw in first.Draws) {
            int copies=4-known[draw],best=0;
            c[draw]++;known[draw]++;
            for(int d=0;d<34;d++) if(c[d]>0 && d!=draw){
                c[d]--;
                if(Shanten(c,open)==first.Distance-1)best=Math.Max(best,Evaluate13(c,known,open).Outs);
                c[d]++;
            }
            c[draw]--;known[draw]--;ways+=copies*best;
        }
        return ways;
    }
    public List<Choice> Rank(int[] ids,params int[] meld) {
        return RankKnown(ids,Tiles.Counts(ids.Concat(meld)));
    }
    public List<Choice> Rank(Frame f){
        var ordered=RankKnown(f.Ids,f.Known,false);
        Estimate(f,ordered);
        if(f.Riichi.Skip(1).Any(r=>r))AssessDiscards(f,ordered);
        return ordered.OrderByDescending(c=>c.Adjusted).ThenBy(c=>c.ExpectedLoss).ToList();
    }
    // A ryanmen route needs both middle tiles and both ends free of furiten.
    // Three visible copies weaken it. Four make this particular route impossible.
    static double Route(int a,int b,int[] known){
        int seen=Math.Max(known[a],known[b]);
        if(seen>=4)return 0;
        return seen==3?.5:1;
    }
    static double RonRisk(int tile,int[] known,bool[] river){
        if(river[tile])return 0;
        int seen=Math.Min(4,known[tile]);
        // Pair and single waits survive a suji or a wall. The small residual
        // on exhausted honors/terminals accounts for exceptional kokushi waits.
        if(tile>=27)return seen>=4?.001:seen==3?.012:seen==2?.025:.047;
        int rank=tile%9;
        bool terminal=rank==0||rank==8;
        double risk=seen>=4?(terminal?.001:0):seen==3?.008:terminal?.019:.022;
        if(rank<=5&&!river[tile+3])risk+=.066*Route(tile+1,tile+2,known);
        if(rank>=3&&!river[tile-3])risk+=.066*Route(tile-1,tile-2,known);
        if(!terminal)risk+=.020*Route(tile-1,tile+1,known);
        if(rank==2)risk+=.021*Route(tile-1,tile-2,known);
        if(rank==6)risk+=.021*Route(tile+1,tile+2,known);
        return risk;
    }
    static void AssessDiscards(Frame f,List<Choice> choices){
        int[] known=f.Known;
        int lastDiscardHan=f.LastDiscard(known)?1:0;
        var discards=f.Rivers.Concat(f.EarlierDiscards).ToLookup(t=>t.Seat,t=>Tiles.Base(t.Id));
        for(int seat=1;seat<=3;seat++){
            if(!f.Riichi[seat])continue;
            var river=new bool[34];
            foreach(int tile in discards[seat])river[tile]=true;
            // Rounded reference losses for a riichi ron, in points. The
            // donor's red/indicator dora can raise the payment on this deal-in.
            double payment=f.SeatWind==27+seat?8400:5600;
            foreach(var choice in choices){
                double risk=RonRisk(Tiles.Base(choice.Tile),known,river);
                choice.DealInChance+=(1-choice.DealInChance)*risk;
                choice.ExpectedLoss+=risk*payment*(1+.25*Math.Min(4,f.Bonus(choice.Tile)+lastDiscardHan));
            }
        }
    }
    List<Choice> RankKnown(int[] ids,int[] known,bool twoDraw=true){
        if(cache.Count>45000) cache.Clear();
        int open=(14-ids.Length)/3;
        int[] c=Tiles.Counts(ids);
        var all=new List<Choice>();var tried=new HashSet<int>();
        for(int k=0;k<ids.Length;k++) {
            int id=ids[k],d=Tiles.Base(id); if(!tried.Add(id)) continue;
            c[d]--;var a=Evaluate13(c,known,open); a.Index=k;a.Tile=id;all.Add(a);c[d]++;
        }
        int minimum=all.Min(a=>a.Distance);
        if(twoDraw&&minimum==1) foreach(var a in all.Where(v=>v.Distance==1)){
            int d=Tiles.Base(a.Tile);c[d]--;a.TwoDraw=TwoDrawWays(c,known,a,open);c[d]++;
        }
        return all.OrderBy(a=>a.Distance).ThenByDescending(a=>a.TwoDraw).ThenByDescending(a=>a.Outs)
            .ThenBy(a=>a.Tile>=34?1:0).ThenByDescending(a=>a.Tile>=27?5:Math.Abs(a.Tile%9-4)).ThenBy(a=>a.Index).ToList();
    }
}
}
