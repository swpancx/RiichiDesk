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
    public int YakuDistance=-1;
    public double WinChance,WinPoints,Expected,FirstWinCredit;
    public double NextOuts,DealInChance,ExpectedLoss,DeclarationCost;
    public double UpgradeOuts;
    public bool KeepsSafeTile;
    public double FollowUpLoss;
    public double ExchangeGain;
    public string Reason;
    internal bool HasCallableRoute,PairForecast;
    public bool PreferDama;
    public int MinimumDamaRon,DrawTenpaiCredit;
    public double Adjusted {get{return (1-DealInChance)*(Expected+FirstWinCredit+DrawTenpaiCredit-DeclarationCost-FollowUpLoss)-ExpectedLoss;}}
    public List<int> Draws=new List<int>();
    public List<int> RonDraws=new List<int>(),TsumoDraws=new List<int>();
    public int WinningOuts;
    public List<int> TenpaiDraws;
    public int TenpaiOuts;
    public IEnumerable<int> WinningDraws {get{return RonDraws.Union(TsumoDraws).OrderBy(i=>i);}}
}
public enum OpeningPreference { Automatic, Abort, Orphans }
public partial class Strategy {
    public OpeningPreference OpeningPolicy;
    // For every legal local completion retain its unary tile counts. Popcount of
    // the intersection gives exactly the number already present in the hand.
    readonly List<ulong>[,] suited=BuildShapes(9), honors=BuildShapes(7), outsideShapes=BuildShapes(9,true);
    readonly Dictionary<ulong,int[]> cache=new Dictionary<ulong,int[]>();
    static List<ulong>[,] BuildShapes(int size,bool outside=false) {
        var result=new List<ulong>[5,2];
        for(int m=0;m<=4;m++) for(int p=0;p<=1;p++) {
            var found=new HashSet<ulong>();
            var c=new int[size];
            if(p==0) AddMelds(c,0,m,found,outside);
            else for(int i=0;i<size;i++) {
                if(outside&&i!=0&&i!=8)continue;
                c[i]=2; AddMelds(c,0,m,found,outside); c[i]=0;
            }
            result[m,p]=found.ToList();
        }
        return result;
    }
    static ulong Pack(int[] c,int start,int n) {
        ulong mask=0; for(int i=0;i<n;i++) mask|=((1UL<<c[start+i])-1)<<(4*i); return mask;
    }
    static void AddMelds(int[] c,int first,int left,HashSet<ulong> result,bool outside) {
        if(left==0) {result.Add(Pack(c,0,c.Length));return;}
        int n=c.Length;
        for(int k=first;k<n+(n==9?7:0);k++) {
            if(outside&&k!=0&&k!=8&&k!=9&&k!=15)continue;
            if(k<n) {
                if(c[k]>1) continue;
                c[k]+=3; AddMelds(c,k,left-1,result,outside); c[k]-=3;
            } else {
                int i=k-n; if(c[i]>=4||c[i+1]>=4||c[i+2]>=4) continue;
                c[i]++;c[i+1]++;c[i+2]++; AddMelds(c,k,left-1,result,outside); c[i]--;c[i+1]--;c[i+2]--;
            }
        }
    }
    static int Pop(ulong x) {
        x-=((x>>1)&0x5555555555555555UL);
        x=(x&0x3333333333333333UL)+((x>>2)&0x3333333333333333UL);
        return (int)((((x+(x>>4))&0x0F0F0F0F0F0F0F0FUL)*0x0101010101010101UL)>>56);
    }
    int[] Local(int[] c,int group,bool outside=false) {
        bool honor=group==3;
        ulong mask=Pack(c,group*9,honor?7:9),key=mask|(honor?1UL<<40:outside?1UL<<41:0);
        int[] best;
        if(cache.TryGetValue(key,out best)) return best;
        var shapes=honor?honors:outside?outsideShapes:suited;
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
    int StandardShanten(int[] c,int open,bool outside=false) {
        int[] dp=Local(c,0,outside);
        for(int g=1;g<4;g++) {
            int[] loc=Local(c,g,outside), next=new int[10];
            for(int m=0;m<=4;m++) for(int k=0;k<=m;k++) {
                int a=2*k,b=2*(m-k);
                next[2*m]=Math.Max(next[2*m],dp[a]+loc[b]);
                next[2*m+1]=Math.Max(next[2*m+1],Math.Max(dp[a+1]+loc[b],dp[a]+loc[b+1]));
            }
            dp=next;
        }
        return 13-3*open-dp[2*(4-open)+1];
    }
    public int Shanten(int[] c,int open=0) {
        int standard=StandardShanten(c,open);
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
    // After a miss we can still change shape. Compare keeping that draw
    // with discarding it, using the same visible copies for both choices.
    double UpgradeAfterMiss(Frame f,int[] c,int[] known,Choice first,int pool,int redMask){
        int misses=pool-first.Outs;
        if(misses<=0)return 0;
        var bonus=Enumerable.Range(0,34).Select(f.Bonus).ToArray();
        var direct=new bool[34];foreach(int t in first.Draws)direct[t]=true;
        double weighted=0;
        for(int draw=0;draw<34;draw++){
            int copies=4-known[draw];
            if(copies<=0||direct[draw])continue;
            c[draw]++;known[draw]++;
            int best=first.Outs;
            for(int cut=0;cut<34;cut++)if(cut!=draw&&c[cut]>0){
                c[cut]--;
                int lost=bonus[cut]+(DropsRed(cut,c,redMask)?1:0);
                bool looseBonus=lost>bonus[draw]&&c[cut]==0&&
                    Retention(cut,c,known,pool,Math.Min(6,ForecastTurns(f,first.Distance)))<.5;
                if((lost<=bonus[draw]||looseBonus)&&Shanten(c,f.Open)==first.Distance)
                    best=Math.Max(best,Evaluate13(c,known,f.Open).Outs);
                c[cut]++;
            }
            c[draw]--;known[draw]--;
            weighted+=copies*(best-first.Outs);
        }
        return weighted/misses;
    }
    public static bool NineTerminalsOpening(Frame f){
        if(!f.Valid||f.Open!=0||f.Waiting||f.Riichi.Any(x=>x)||f.OpponentGroups.Count!=0)return false;
        if(f.PastRiver.Length>0||f.Rivers.Concat(f.UnreadRiverPlaces).Any(t=>t.Seat==0)||
           f.EarlierDiscards.Any(t=>t.Seat==0)||f.Rivers.Count+f.UnreadRiverPlaces.Count>3)return false;
        return f.EstimatedWall>=66&&f.EstimatedWall<=69&&f.Ids.Select(Tiles.Base).Distinct().Count(Outside)>=9;
    }
    static int OrphanDistance(int[] c){return 13-Ends.Count(i=>c[i]>0)-(Ends.Any(i=>c[i]>=2)?1:0);}
    public bool PursueOrphans(Frame f){
        if(f.Open!=0)return false;
        int[] c=Tiles.Counts(f.Ids);int kinds=Ends.Count(i=>c[i]>0);
        bool opening=kinds>=9&&NineTerminalsOpening(f);
        if(opening&&OpeningPolicy==OpeningPreference.Abort)return false;
        bool chosen=f.KokushiRoute||opening&&OpeningPolicy==OpeningPreference.Orphans;
        if(kinds<9||!chosen&&(kinds<10||kinds==10&&!Ends.Any(i=>c[i]>=2)))return false;
        var known=f.Known;
        return !Ends.Any(i=>c[i]==0&&known[i]>=4)&&
            (Ends.Any(i=>c[i]>=2)||Ends.Any(i=>c[i]+Math.Max(0,4-known[i])>=2));
    }
    static Choice OrphanProgress(int[] c,int[] known){
        var a=new Choice{Distance=OrphanDistance(c)};
        foreach(int id in Ends){
            if(known[id]>=4)continue;
            c[id]++;if(OrphanDistance(c)<a.Distance){a.Draws.Add(id);a.Outs+=4-known[id];}c[id]--;
        }
        return a;
    }
    static int ShapeLost(int tile,int[] hand,int[] known){
        if(tile>=27)return Math.Max(0,4-known[tile]);
        // Count live draws that make a sequence with this tile and another
        // held tile. An isolated tile cannot complete such a block in one draw.
        int ways=0;
        for(int lo=Math.Max(tile-tile%9,tile-2);lo<=Math.Min(tile-tile%9+6,tile);lo++){
            int a=tile==lo?lo+1:lo;
            int b=tile==lo+2?lo+1:lo+2;
            if(hand[a]>0)ways+=Math.Max(0,4-known[b]);
            if(hand[b]>0)ways+=Math.Max(0,4-known[a]);
        }
        return ways;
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
        if(tile>=27){
            if(seen==4&&Ends.Any(i=>i!=tile&&known[i]==4))return 0;
            return seen>=4?.001:seen==3?.012:seen==2?.025:.047;
        }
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
    static int OpenFlushSuit(TileGroup[] groups,IEnumerable<int> river){
        if(groups.Length<2)return -1;
        var suits=groups.SelectMany(g=>g.Ids).Select(Tiles.Base).Where(id=>id<27).Select(id=>id/9).Distinct().ToArray();
        if(suits.Length!=1)return -1;
        int suit=suits[0];
        var suited=river.Where(id=>id<27).ToArray();
        int inside=suited.Count(id=>id/9==suit);
        return (suited.Length-inside>=6||inside==0&&suited.Length>=5)&&inside<=2&&suited.Count(id=>id/9==suit&&!Outside(id))<=1?suit:-1;
    }
    static void AssessDiscards(Frame f,List<Choice> choices){
        int[] known=f.Known;
        int unseen=Math.Max(1,known.Sum(n=>Math.Max(0,4-n)));
        int lastDiscardHan=f.LastDiscard(known)?1:0;
        var discards=f.Rivers.Concat(f.EarlierDiscards).ToLookup(t=>t.Seat,t=>Tiles.Base(t.Id));
        for(int seat=1;seat<=3;seat++){
            var groups=f.OpponentGroups.Where(g=>g.Seat==seat&&g.Called>=0).ToArray();
            int shownBonus=groups.SelectMany(g=>g.Ids).Sum(id=>f.Bonus(id));
            int flush=OpenFlushSuit(groups,discards[seat]);
            double ready=f.Riichi[seat]?1:groups.Length==4?1:groups.Length==3?.55:
                flush>=0?(discards[seat].Count(t=>t<27&&t/9!=flush)<6?.32:.45):groups.Length==2&&shownBonus>=2?.3:0;
            if(ready==0&&groups.Length>0&&f.EstimatedWall>=0&&f.EstimatedWall<44&&discards[seat].Count()>=7){
                // An unconfirmed open hand can also be tenpai in mid/late play.
                // Retain the distinction between a possible threat and a declaration.
                ready=(groups.Length==1?.15:.25)*Math.Min(1,(44-f.EstimatedWall)/24.0);
            }
            if(ready==0)continue;
            // With two exposed sets, a valued kan and visible dora, a
            // constant mid-game prior understates late push risk.
            if(!f.Riichi[seat]&&groups.Length==2&&shownBonus>0&&groups.Any(g=>g.Ids.Length==4&&
                (Tiles.Base(g.Ids[0])>=31||Tiles.Base(g.Ids[0])==f.RoundWind))&&f.NearDraw)
                ready=Math.Max(ready,.4+.4*(16-f.EstimatedWall)/16.0);
            bool triplets=groups.Length==3&&groups.All(g=>g.Ids.Select(Tiles.Base).Distinct().Count()==1);
            var river=new bool[34];
            for(int tile=0;tile<34;tile++)river[tile]=(f.PassedAfterRiichi[seat]&(1UL<<tile))!=0;
            foreach(int tile in discards[seat])river[tile]=true;
            // Rounded reference losses for a riichi ron, in points. The
            // donor's red/indicator dora can raise the payment on this deal-in.
            double payment=f.SeatWind==27+seat?8400:5600;
            foreach(var choice in choices){
                int id=Tiles.Base(choice.Tile);
                // With four open sets only a single-tile pair wait remains.
                double risk=groups.Length==4?(river[id]?0:(double)Math.Max(0,4-known[id])/unseen):
                    ready*RonRisk(id,known,river);
                double cost=payment;
                // Three exposed triplets make another triplet worth two
                // extra han. A fresh honor is particularly risky, whereas
                // genbutsu and exhausted pair waits stay protected.
                if(triplets&&id>=27&&known[id]<=2)cost*=known[id]==1?1.75:1.35;
                if(flush>=0&&groups.Length<4){
                    bool relevant=id>=27||id/9==flush;
                    risk*=relevant?(id>=27?1.3:1.9):.4;
                    if(relevant)cost*=1.35;
                }
                choice.DealInChance+=(1-choice.DealInChance)*risk;
                choice.ExpectedLoss+=risk*cost*(1+.25*Math.Min(4,f.Bonus(choice.Tile)+shownBonus+lastDiscardHan));
            }
        }
    }
    // Model order is immutable. Descriptive statistics are computed after
    // inference and never participate in choosing a command or a slot.
    public List<Choice> Describe(Frame f,int[] order){
        var choices=new List<Choice>();
        var count=Tiles.Counts(f.Ids);var known=f.Known;
        foreach(int id in order){
            int index=f.Row.FindIndex(t=>t.Id==id&&!t.Disabled);
            if(index<0)continue;
            int tile=Tiles.Base(id);count[tile]--;
            var detail=Evaluate13(count,known,f.Open);
            count[tile]++;detail.Tile=id;detail.Index=index;
            choices.Add(detail);
        }
        if(choices.Count!=0){Estimate(f,choices,null);AssessDiscards(f,choices);}
        return choices;
    }
}
}
