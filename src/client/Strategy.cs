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
    internal bool BreaksAnchor;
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
    public List<Choice> Rank(int[] ids,params int[] meld) {
        return RankKnown(ids,Tiles.Counts(ids.Concat(meld)));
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
    static double Combinations(int n,int k){
        if(k<0||k>n)return 0;
        double ways=1;
        for(int i=1;i<=Math.Min(k,n-k);i++)ways=ways*(n-i+1)/i;
        return ways;
    }
    static double OrphanDrawChance(int[] hand,int[] known,int draws){
        int pool=known.Sum(n=>Math.Max(0,4-n));draws=Math.Min(pool,Math.Max(0,draws));
        if(draws<=OrphanDistance(hand))return 0;
        var ways=new double[draws+1,2];ways[0,0]=1;int other=pool;
        foreach(int id in Ends){
            int live=Math.Max(0,4-known[id]);other-=live;
            var next=new double[draws+1,2];
            for(int used=0;used<=draws;used++)for(int pair=0;pair<=1;pair++)if(ways[used,pair]>0)
                for(int take=hand[id]==0?1:0;take<=live&&used+take<=draws;take++){
                    int hasPair=hand[id]+take>=2?1:pair;
                    next[used+take,hasPair]+=ways[used,pair]*Combinations(live,take);
                }
            ways=next;
        }
        double wins=0;
        for(int used=0;used<=draws;used++)wins+=ways[used,1]*Combinations(other,draws-used);
        return Math.Min(1,wins/Combinations(pool,draws));
    }
    List<Choice> OrphanDiscards(Frame f){
        var c=Tiles.Counts(f.Ids);var known=f.Known;var cuts=new List<Choice>();
        var river=new HashSet<int>(f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        foreach(int tile in f.Ids.Distinct()){
            int id=Tiles.Base(tile);c[id]--;var a=OrphanProgress(c,known);
            bool added=river.Add(id);ClassifyWaits(f,c,known,a,river);if(added)river.Remove(id);
            a.WinChance=OrphanDrawChance(c,known,f.EstimatedWall/4);
            a.WinPoints=Payment(13,30,true,f.SeatWind==27)*(Ends.All(t=>c[t]==1)?2:1);a.Expected=a.WinPoints*a.WinChance;
            a.Index=Array.IndexOf(f.Ids,tile);a.Tile=tile;cuts.Add(a);c[id]++;
        }
        AssessDiscards(f,cuts);
        return cuts.OrderBy(a=>a.Distance).ThenByDescending(a=>a.Adjusted).ThenByDescending(a=>a.Outs).ThenBy(a=>a.ExpectedLoss)
            .ThenBy(a=>Outside(Tiles.Base(a.Tile))).ThenBy(a=>a.Tile>=34).ThenByDescending(a=>a.Index).ToList();
    }
    public List<Choice> Rank(Frame f){return Rank(f,null);}
    internal List<Choice> Rank(Frame f,int? forecast){
        if(PursueOrphans(f))return OrphanDiscards(f);
        var ordered=RankKnown(f.Ids,f.Known,false);
        Estimate(f,ordered,forecast);
        bool threat=f.Riichi.Skip(1).Any(r=>r);
        AssessDiscards(f,ordered);
        var ranked=ordered.OrderByDescending(c=>c.Adjusted).ThenBy(c=>c.ExpectedLoss)
            .ThenBy(c=>f.Closed?f.Bonus(c.Tile):0).ToList();
        var lead=ranked[0];
        if(lead.Expected>0&&lead.Adjusted>0&&DeepForecast(f,lead.Distance,forecast??ForecastTurns(f,lead.Distance))){
            // A small difference in the projected third or fourth draw is
            // less reliable than the visible count of immediate improvements.
            var close=ranked.TakeWhile(c=>c.Adjusted>=lead.Adjusted*.99)
                .Where(c=>c.Distance==lead.Distance&&f.Bonus(c.Tile)<=f.Bonus(lead.Tile));
            var wider=close.OrderByDescending(c=>c.Outs).First();
            ranked.Remove(wider);ranked.Insert(0,wider);
        }
        if(threat&&ranked[0].DrawTenpaiCredit==0&&(ranked[0].Adjusted<0||
                ranked[0].Distance>=2&&ranked[0].Expected<100))
            RankDefensiveAlternatives(f,ranked);
        bool unthreatened=!threat&&ranked.All(c=>c.DealInChance==0);
        if(!unthreatened&&ranked[0].Adjusted>0){
            var first=ranked[0];
            var close=ranked.Where(c=>c.Adjusted>=first.Adjusted*(threat&&c.ExpectedLoss==0&&c.Distance<=first.Distance?.98:.99)&&
                f.Bonus(c.Tile)<=f.Bonus(first.Tile));
            var safer=close.OrderBy(c=>c.ExpectedLoss).ThenBy(c=>f.Bonus(c.Tile)).First();
            ranked.Remove(safer);ranked.Insert(0,safer);
        }
        if(unthreatened&&!f.Closed&&ranked.All(c=>c.YakuDistance>=0)&&ranked[0].DrawTenpaiCredit==0&&
            (ranked[0].Expected<1||ranked[0].YakuDistance>ranked.Min(c=>c.Distance)))
            RankOpenAlternatives(f,ranked);
        if(unthreatened&&f.Closed&&ranked[0].Expected>0){
            // Direct tenpai paths often tie. On an unproductive draw the
            // spare tile can still be exchanged to widen the next acceptance.
            var first=ranked[0];
            // Respect a wider line explicitly promoted by the multi-draw forecast.
            int minOuts=first==lead?first.Outs-2:first.Outs;
            var tied=ranked.Where(c=>c.Distance==first.Distance&&(first.Distance==1||f.Bonus(c.Tile)<=f.Bonus(first.Tile))&&
                (first.Distance==1?Math.Abs(c.Adjusted-first.Adjusted)<.001&&c.Outs==first.Outs:
                 first.Distance>=3&&c.Adjusted>=first.Adjusted*.95&&c.Outs>=minOuts)).ToList();
            if(tied.Count>1){
                var hand=Tiles.Counts(f.Ids);var known=f.Known;
                int pool=known.Sum(n=>Math.Max(0,4-n));
                if(first.Distance==1)foreach(var c in tied){
                    int id=Tiles.Base(c.Tile);hand[id]--;
                    c.UpgradeOuts=UpgradeAfterMiss(f,hand,known,c,pool,ConcealedReds(f,c.Tile));
                    if(f.EstimatedWall>=32&&c.Outs<=12&&hand.Count(n=>n>=2)<5){
                        var own=new HashSet<int>(f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
                        own.Add(id);
                        int red=f.Ids.Concat(f.Meld).Count(t=>t>=34)-(c.Tile>=34?1:0);
                        c.ExchangeGain=WidenNarrow(f,hand,known,c,pool,forecast??ForecastTurns(f,1),
                            red,own,ConcealedReds(f,c.Tile),new Return()).Points;
                    }
                    hand[id]++;
                }
                // For a slow hand, prefer to release a spare tile before
                // opponents declare, keeping a safer exit of similar utility.
                // Require actual discards before pricing reserve safety.
                var risk=new double[34];
                var candidates=tied.Select(c=>Tiles.Base(c.Tile)).Distinct().ToArray();
                for(int seat=1;seat<=3;seat++){
                    var river=new bool[34];
                    foreach(var t in f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==seat))river[Tiles.Base(t.Id)]=true;
                    if(!river.Any(v=>v))continue;
                    foreach(int id in candidates)risk[id]+=RonRisk(id,known,river)/3;
                }
                var best=tied.OrderBy(c=>first.Distance==1&&f.EstimatedWall>=32?f.Bonus(c.Tile):0)
                    .ThenByDescending(c=>Math.Round(c.ExchangeGain))
                    .ThenByDescending(c=>first.Distance==1?c.UpgradeOuts+3*risk[Tiles.Base(c.Tile)]:
                    -SpareTilePotential(f,Tiles.Base(c.Tile),hand,known)+risk[Tiles.Base(c.Tile)])
                    .ThenBy(c=>SpareTilePotential(f,Tiles.Base(c.Tile),hand,known)).First();
                if(first.Distance==1&&tied.Any(x=>f.Bonus(x.Tile)>f.Bonus(best.Tile)))
                    best.Reason="直接听牌收益相同，保留宝牌等改良";
                else if(best.ExchangeGain>0)best.Reason="直接进张同分，比较换牌后的听牌形、振听与打点";
                if(first.Distance==1&&best.ExchangeGain>0&&f.EstimatedWall>=44)
                    best=ReserveAgainstSingleCall(f,tied,best,hand,known);
                ranked.Remove(best);ranked.Insert(0,best);
            }
        }
        if(threat&&ranked[0].Distance>=2&&ranked[0].ExpectedLoss>0&&ranked[0].DrawTenpaiCredit==0){
            // A small projected advantage at two shanten rarely justifies
            // exposing a tile when a documented genbutsu keeps the same distance.
            var first=ranked[0];
            var safe=ranked.FirstOrDefault(a=>a.Distance<=first.Distance&&a.ExpectedLoss==0&&
                first.Adjusted-a.Adjusted<=first.ExpectedLoss&&
                Enumerable.Range(1,3).Where(seat=>f.Riichi[seat]).All(seat=>
                    (f.PassedAfterRiichi[seat]&(1UL<<Tiles.Base(a.Tile)))!=0||
                    f.Rivers.Concat(f.EarlierDiscards).Any(t=>t.Seat==seat&&Tiles.Base(t.Id)==Tiles.Base(a.Tile))));
            if(safe!=null){ranked.Remove(safe);ranked.Insert(0,safe);}
        }
        if(ranked[0].Distance>=2&&unthreatened&&f.OpponentGroups.Any(g=>g.Called>=0))
            KeepSafetyReserve(f,ranked);
        var leader=ranked[0];
        if(unthreatened&&leader.Distance==1&&leader.Adjusted>0&&leader.DrawTenpaiCredit==0){
            // The forecast is approximate. Prefer visibly wider acceptance
            // when the estimated return differs by at most two percent.
            int live=leader.TenpaiDraws==null?leader.Outs:leader.TenpaiOuts;
            var wider=ranked.Where(a=>a.Distance==1&&a.Adjusted>=leader.Adjusted*.98&&
                (a.TenpaiDraws==null?a.Outs:a.TenpaiOuts)>=live+Math.Max(2,live/4))
                .OrderByDescending(a=>a.TenpaiDraws==null?a.Outs:a.TenpaiOuts).FirstOrDefault();
            if(wider!=null){ranked.Remove(wider);ranked.Insert(0,wider);}
        }
        if(unthreatened&&f.Closed)CompareBackupShapes(f,ranked);
        if(unthreatened)CompareSurplus(f,ranked);
        if(unthreatened&&f.EstimatedWall>=24&&ranked[0].Distance>=2){
            if(!f.Closed)ProtectScoringPair(f,ranked);
            else KeepConnectedPairs(f,ranked);
        }
        if(f.Open==0&&unthreatened&&f.EstimatedWall>=36)KeepFlexibleRoutes(f,ranked);
        if(!unthreatened&&!threat&&f.Open==0&&f.EstimatedWall>16&&f.EstimatedWall<=40&&
           f.OpponentGroups.Where(g=>g.Called>=0).Select(g=>g.Seat).Distinct().Count()>=2)
            CompareOpenRisks(f,ranked);
        if(!threat&&f.EstimatedWall>=24&&ranked[0].Distance>0)
            CompareRoutes(f,ranked);
        if(!threat&&ranked[0].Distance>0)
            CompareRetainedTiles(f,ranked);
        if(!f.Closed&&f.NearDraw&&f.EstimatedWall>=4&&ranked[0].Distance==0&&
           ranked[0].RonDraws.Count==0&&ranked[0].ExpectedLoss>0){
            var locked=ranked[0];
            var exit=ranked.FirstOrDefault(a=>a.ExpectedLoss==0&&a.Distance==1&&a.Outs>=16&&
                a.Adjusted>0&&locked.Adjusted-a.Adjusted<=.15*locked.ExpectedLoss);
            Promote(ranked,exit,"末巡没有可荣和的进张，先切风险较低的牌，保留回听机会");
        }
        DiscardPreference.Apply(f,ranked);
        return ranked;
    }
    // Break close model ties using retained blocks. Never spend a red/dora,
    // lose shanten or push a large extra risk for this positional preference.
    static void CompareRoutes(Frame f,List<Choice> cuts){
        var first=cuts[0];
        if(first.Adjusted<0)return;
        var c=Tiles.Counts(f.Ids);var known=f.Known;int id=Tiles.Base(first.Tile);
        var spare=cuts.Where(a=>a.Tile<27&&c[a.Tile]==1&&a.Distance==first.Distance&&
            !a.BreaksAnchor&&f.Bonus(a.Tile)==0&&a.ExpectedLoss<=first.ExpectedLoss+15&&
            a.Adjusted>=first.Adjusted*.88-1).ToList();
        if(spare.Count==0)return;
        var counts=new int[3];
        foreach(int t in f.Ids.Concat(f.Meld).Select(Tiles.Base))if(t<27)counts[t/9]++;
        int main=Array.IndexOf(counts,counts.Max());
        int honors=c.Skip(27).Sum();
        bool anchor=Enumerable.Range(27,7).Any(t=>c[t]>=2&&known[t]<4&&f.HonorHan(t)>0);
        if(f.EstimatedWall>=36&&counts[main]>=7&&counts.Sum()-counts[main]<=3&&anchor&&
           f.Meld.All(t=>Tiles.Base(t)>=27||Tiles.Base(t)/9==main)){
            var outside=spare.Where(a=>a.Tile/9!=main&&a.Outs>=.89*first.Outs);
            var best=outside.OrderBy(a=>ShapeLost(a.Tile,c,known))
                .ThenBy(a=>counts[a.Tile/9]).ThenBy(a=>f.Closed?-Math.Abs(a.Tile%9-4):Math.Abs(a.Tile%9-4)).FirstOrDefault();
            if(best!=null){Promote(cuts,best,"主花色集中且有活役牌对子，先清杂色，保留混一色");return;}
        }
        if(f.Open!=0)return;
        int pairs=c.Count(n=>n>=2);
        if(f.EstimatedWall>=36&&first.Distance>=2&&
            (honors>=4&&first.Distance>=4||honors>=2&&counts[main]>=6&&pairs>=2||
             pairs>=4&&!anchor&&f.Ids.Any(t=>t>=34))){
            var edge=spare.Where(a=>Math.Abs(4-a.Tile%9)>=3&&ShapeLost(a.Tile,c,known)==0&&
                (a.Outs+1>=first.Outs*.90||first.Distance>=5))
                .OrderByDescending(a=>Math.Abs(4-a.Tile%9)).ThenBy(a=>counts[main]>=6&&a.Tile/9==main)
                .ThenBy(a=>SpareTilePotential(f,a.Tile,c,known))
                .ThenByDescending(a=>a.Adjusted).FirstOrDefault();
            if(edge!=null){Promote(cuts,edge,"先切缺少连接的边缘数牌，兼顾字牌成对和普通手");return;}
        }
        if(anchor&&pairs>=3&&f.Ids.Sum(t=>f.Bonus(t))>=2&&f.EstimatedWall>=32){
            // A tile two ranks from a pair or a two-sided block often
            // competes for the same draw. Keep the independent two-sided block.
            var redundant=spare.Where(a=>a.Outs+1>=first.Outs&&a.Adjusted>=.92*first.Adjusted&&
                !Neighbours(a.Tile,c,1)&&new[]{-1,1}.Any(dir=>{
                    int mate=a.Tile+2*dir,other=mate+dir;
                    return mate>=0&&mate/9==a.Tile/9&&c[mate]>0&&
                        (c[mate]>=2||other>=0&&other/9==mate/9&&c[other]>0);
                })).OrderByDescending(a=>a.Outs).FirstOrDefault();
            if(id<27&&Neighbours(id,c,1)&&redundant!=null){
                Promote(cuts,redundant,"保留独立的顺子和两面，先切与对子或搭子重复进张的牌");return;
            }
            if(id>=27&&f.HonorHan(id)>0&&known[id]<=2){
                var edge=spare.FirstOrDefault(a=>Outside(a.Tile)&&a.Outs>first.Outs&&a.Adjusted>=first.Adjusted);
                Promote(cuts,edge,"役牌可碰且宝牌多，保留活役牌，拆窄边张");
            }
        }
        if(id<27&&Outside(id)&&c[id]==1&&first.Distance>=2&&f.EstimatedWall<40&&
           f.OpponentGroups.Any(g=>g.Ids.Length==4)){
            // Both end tiles already passed against the exposed hand.
            // Save the terminal as an exit against the other two players.
            int inner=id+(id%9==0?1:-1);
            var next=spare.FirstOrDefault(a=>a.Tile==inner&&a.Outs==first.Outs&&a.ExpectedLoss==0&&
                first.ExpectedLoss==0&&a.Expected>=first.Expected*.90&&
                f.OpponentGroups.All(g=>new[]{id,inner}.All(t=>f.Rivers.Any(r=>r.Seat==g.Seat&&r.Id==t))));
            Promote(cuts,next,"两张都是副露家的现物，先放内侧，保留幺九牌");
        }
    }
    static bool Neighbours(int id,int[] c,int step){
        return id%9>=step&&c[id-step]>0||id%9+step<9&&c[id+step]>0;
    }
    // Compare positional choices the short-horizon return does not resolve.
    // Each promotion keeps a legal discard and caps any extra immediate risk.
    void CompareRetainedTiles(Frame f,List<Choice> cuts){
        var first=cuts[0];int id=Tiles.Base(first.Tile);
        var c=Tiles.Counts(f.Ids);var known=f.Known;
        var own=f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)).ToArray();
        var same=cuts.Where(a=>a.Distance==first.Distance&&a.YakuDistance<=first.YakuDistance&&
            !a.BreaksAnchor&&f.Bonus(a.Tile)==0&&a.ExpectedLoss<=first.ExpectedLoss+18).ToList();
        // Do not give up a red five solely because a coarse value forecast
        // puts both discards at the same capped win value.
        if(first.Tile>=34&&first.Distance==1){
            var ordinary=cuts.Where(a=>a.Distance==1&&f.Bonus(a.Tile)==0&&a.Outs>=first.Outs&&
                a.ExpectedLoss<=first.ExpectedLoss+.015*first.WinPoints&&a.Adjusted>=.9*first.Adjusted)
                .OrderByDescending(a=>a.Adjusted).FirstOrDefault();
            Promote(cuts,ordinary,"进张相同，保留赤五及其打点");
            if(ordinary!=null)return;
        }
        if(f.EstimatedWall<32||first.Adjusted<=0)return;
        bool livePair=Enumerable.Range(27,7).Any(t=>c[t]==2&&known[t]<4&&f.HonorHan(t)>0);
        if(f.Open>0){
            if(!f.Closed&&first.Distance>=2&&livePair&&id>=27&&c[id]==1&&f.HonorHan(id)>0&&known[id]<=2){
                var edge=same.Where(a=>a.Tile<27&&Outside(a.Tile)&&Lone(a.Tile,c)&&
                    a.Outs>=first.Outs*.85&&a.Adjusted>=.80*first.Adjusted)
                    .OrderBy(a=>a.Tile/9==f.Meld.Where(t=>t<27).Select(t=>t/9).DefaultIfEmpty(-1).First())
                    .ThenByDescending(a=>a.Adjusted).FirstOrDefault();
                Promote(cuts,edge,"副露后保留第二种役牌，先清没有连接的幺九");
            }
            return;
        }
        int[] suits=Enumerable.Range(0,3).Select(s=>c.Skip(9*s).Take(9).Sum()).ToArray();
        int main=Array.IndexOf(suits,suits.Max()),pairs=c.Count(n=>n>=2);
        if(first.Distance>=4&&f.OpponentGroups.Count>=2&&first.WinPoints<3900){
            var faster=cuts.Where(a=>a.Distance<first.Distance&&a.Outs>=first.Outs*.60&&
                a.WinPoints>=first.WinPoints*.90&&a.ExpectedLoss<=first.ExpectedLoss+10&&f.Bonus(a.Tile)==0)
                .OrderBy(a=>a.Distance).ThenByDescending(a=>a.Outs).ThenByDescending(a=>a.Adjusted).FirstOrDefault();
            if(faster!=null){Promote(cuts,faster,"对手已鸣牌，保留原向听数，比较下一步进张");return;}
        }
        if(livePair&&suits[main]+c.Skip(27).Sum()>=11&&suits[main]>=7&&first.Distance>=2){
            if(id>=27&&f.HonorHan(id)>0&&c[id]==1&&known[id]<=2){
                var outside=same.Where(a=>a.Tile<27&&a.Tile/9!=main&&Lone(a.Tile,c)&&
                    a.Adjusted>=.90*first.Adjusted&&a.Outs>=.78*first.Outs).OrderByDescending(a=>a.Adjusted).FirstOrDefault();
                if(outside!=null){Promote(cuts,outside,"主花色和役牌集中，先切杂色孤张");return;}
            }
            if(id<27&&id/9!=main&&f.OpponentGroups.Select(g=>g.Seat).Distinct().Count()>=2){
                var exhausted=same.FirstOrDefault(a=>a.Tile>=27&&known[a.Tile]>=3&&own.Contains(a.Tile)&&
                    a.Outs>=first.Outs&&a.Adjusted>=.70*first.Adjusted);
                if(exhausted!=null){Promote(cuts,exhausted,"两家已鸣牌，先切自己打过且至多剩一枚的字牌");return;}
            }
        }
        if(pairs>=4&&first.Distance==6-pairs&&first.Distance<=2){
            c[id]--;int regular=StandardShanten(c,0);c[id]++;
            if(regular>=first.Distance+2){
                // When regular blocks are much further away, live honors
                // and ends are good future tanki. A neighbouring pair does
                // not by itself justify keeping a hard-to-win middle tile.
                var candidates=same.Where(a=>a.Tile<27&&c[a.Tile]==1&&a.Outs>=first.Outs&&
                    a.Adjusted>=.96*first.Adjusted).ToList();
                var middle=candidates.Where(a=>!Outside(a.Tile)&&Enumerable.Range(0,27).Any(t=>
                    t/9==a.Tile/9&&Math.Abs(t-a.Tile)==1&&c[t]==2))
                    .OrderBy(a=>PairOffer(a.Tile,known)).FirstOrDefault();
                if(first.Distance==1&&Outside(id)&&middle!=null){Promote(cuts,middle,"七对子比普通手快两步，保留易作单骑的幺九和字牌");return;}
                if(first.Distance==1&&id<27&&Neighbours(id,c,1)&&suits.Count(count=>count>=5)==2){
                    var floating=same.FirstOrDefault(a=>a.Tile<27&&Outside(a.Tile)&&suits[a.Tile/9]==1&&
                        a.Outs+1>=first.Outs&&a.Adjusted>=.84*first.Adjusted);
                    if(floating!=null){Promote(cuts,floating,"先清第三门孤张，五对之外仍保留连续牌形");return;}
                }
                if(first.Distance==2&&id>=27&&f.HonorHan(id)>0){
                    var edges=candidates.Where(a=>Outside(a.Tile)&&Lone(a.Tile,c))
                        .OrderBy(a=>SpareTilePotential(f,a.Tile,c,known)).ThenByDescending(a=>a.Adjusted).ToList();
                    if(edges.Count>0){
                        foreach(var edge in edges.AsEnumerable().Reverse())Promote(cuts,edge,"七对子路线较快，活役牌可成对，也能转碰");
                        return;
                    }
                }
            }
        }
        if(first.Distance>=2&&id<27&&f.Ids.Sum(t=>f.Bonus(t))>=2){
            if(c[id]==2&&id%9>=2&&id%9<=6&&c[id-2]>0&&c[id+2]>0){
                var edge=same.FirstOrDefault(a=>a.Tile<27&&Outside(a.Tile)&&c[a.Tile]==1&&
                    c[a.Tile+(a.Tile%9==0?1:-1)]==1&&a.Outs>=1.25*first.Outs&&a.Adjusted>=.78*first.Adjusted);
                if(edge!=null){Promote(cuts,edge,"保留对子两侧的嵌张变化，拆边搭可增加直接进张");return;}
            }
            if(c[id]==1&&TwoSidedConnection(id,c,known)){
                var side=same.FirstOrDefault(a=>a.Tile<27&&(a.Tile%9==1||a.Tile%9==7)&&c[a.Tile]==1&&
                    c[a.Tile+(a.Tile%9==1?-1:1)]==2&&c[a.Tile+(a.Tile%9==1?1:-1)]==0&&
                    a.Outs+1>=first.Outs&&a.Adjusted>=.95*first.Adjusted);
                if(side!=null){Promote(cuts,side,"保留独立两面和幺九对子，先切重叠的边搭");return;}
            }
        }
        if(f.OpponentGroups.Count==0&&first.Distance>=2){
            if(id>=27&&f.HonorHan(id)>0&&Lone(id,c)&&known[id]==1&&livePair){
                var isolated=same.Where(a=>a.Tile<27&&Lone(a.Tile,c)&&a.Outs>=first.Outs&&a.Adjusted>=.88*first.Adjusted)
                    .OrderBy(a=>DoraConnections(f,a.Tile)).ThenBy(a=>SpareTilePotential(f,a.Tile,c,known)).FirstOrDefault();
                if(isolated!=null){Promote(cuts,isolated,"保留活役牌和靠近宝牌的数牌，先打独立浮牌");return;}
            }
            if(first.Distance>=3&&((id<27&&Lone(id,c))||(id>=27&&f.HonorHan(id)==0))&&c.Skip(27).Sum()<=3){
                var guest=same.Where(a=>a.Tile>=27&&c[a.Tile]==1&&f.HonorHan(a.Tile)==0&&
                    a.Outs>=first.Outs&&a.Adjusted>=.97*first.Adjusted&&a.ExpectedLoss<=first.ExpectedLoss)
                    .OrderByDescending(a=>a.Tile==f.Ids.Last()).ThenByDescending(a=>a.Adjusted).FirstOrDefault();
                if(guest!=null){Promote(cuts,guest,"孤张客风难以进张，巡目尚早，保留数牌连接");return;}
            }
            if(id<27&&Outside(id)&&Lone(id,c)&&DoraConnections(f,id)>0){
                var other=same.FirstOrDefault(a=>a.Tile<27&&Outside(a.Tile)&&Lone(a.Tile,c)&&
                    DoraConnections(f,a.Tile)==0&&a.Outs>=first.Outs&&a.Adjusted>=.98*first.Adjusted);
                Promote(cuts,other,"两张幺九同进张，留下能靠近宝牌的一张");
            }
        }
    }
    static int DoraConnections(Frame f,int tile){
        return f.Indicators.Select(Tiles.DoraAfter).Count(d=>d<27&&d/9==tile/9&&Math.Abs(d-tile)<=2);
    }
    // Two open hands may both advance before the next turn. For a cheap
    // hand, account for the second tile we may need to discard as well.
    static void CompareOpenRisks(Frame f,List<Choice> cuts){
        var lead=cuts[0];int id=Tiles.Base(lead.Tile);
        if(lead.Distance<1||lead.Adjusted<=0||lead.WinPoints>=4000)return;
        var c=Tiles.Counts(f.Ids);var known=f.Known;
        if(c[id]!=1)return;
        var options=cuts.Where(a=>a.Distance==lead.Distance&&a.Tile<27&&c[a.Tile]==1&&
            Outside(a.Tile)&&f.Bonus(a.Tile)==0&&a.WinPoints>=lead.WinPoints*.95);
        if(lead.Distance>=2&&id>=27&&known[id]>=3){
            // An exhausted terminal already in our river can only connect
            // through a run. Keep the low-risk honor as an exit if cheap.
            var spare=options.FirstOrDefault(a=>known[a.Tile]==4&&a.Outs>=lead.Outs&&
                a.Adjusted>0&&lead.Adjusted-a.Adjusted<=25&&
                f.Rivers.Concat(f.EarlierDiscards).Any(t=>t.Seat==0&&Tiles.Base(t.Id)==a.Tile));
            Promote(cuts,spare,"两家已副露，先处理自家切过的绝张幺九，留熟字牌防守");
        }
        if(lead.Distance!=1||id>=27||lead.ExpectedLoss<=0)return;
        var neighbors=cuts.Where(a=>a.Tile<27&&a.Tile/9==id/9&&a.Tile!=id&&Math.Abs(a.Tile-id)<=2).ToArray();
        if(neighbors.Length!=1)return;
        var mate=neighbors[0];
        if(Math.Abs(mate.Tile-id)!=2||c[mate.Tile]!=1||known[(mate.Tile+id)/2]>=3)return;
        c[id]--;bool isolated=Lone(mate.Tile,c);c[id]++;
        if(!isolated)return;
        var edge=options.FirstOrDefault(a=>a.Tile/9!=id/9&&a.Outs+1>=lead.Outs&&a.Adjusted>0&&
            a.ExpectedLoss<=.55*Math.Min(lead.ExpectedLoss,mate.ExpectedLoss)&&
            a.Adjusted+mate.ExpectedLoss>=lead.Adjusted);
        Promote(cuts,edge,"两家已副露，保留有进张的嵌张，避免连续切出两枚危险数牌");
    }
    // Estimate opportunities to form a new two-sided wait. Ignore waits
    // already in our own river and count remaining copies at both ends.
    static double NewSides(int tile,int[] known,HashSet<int> river){
        if(tile>=27)return 0;
        double value=0;
        for(int lo=tile-1;lo<=tile;lo++){
            if(lo%9<1||lo%9>6||river.Contains(lo-1)||river.Contains(lo+2))continue;
            int neighbor=lo==tile?lo+1:lo;
            value+=Math.Max(0,4-known[neighbor])*(Math.Max(0,4-known[lo-1])+Math.Max(0,4-known[lo+2]));
        }
        return value;
    }
    internal static bool FlexibleQuad(int id,int[] hand,int[] known){
        return id<27&&hand[id]==4&&hand.Count(n=>n>=2)==1&&ShapeLost(id,hand,known)>0;
    }
    void KeepFlexibleRoutes(Frame f,List<Choice> cuts){
        var first=cuts[0];int distance=first.Distance;
        if(distance<1||distance>3||first.Adjusted<=0)return;
        var c=Tiles.Counts(f.Ids);var known=f.Known;
        var river=new HashSet<int>(f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        int pairs=c.Count(n=>n>=2),id=Tiles.Base(first.Tile);
        var spares=cuts.Where(a=>a.Distance==distance&&a.Tile<34&&c[a.Tile]==1&&f.Bonus(a.Tile)==0).ToList();
        if(pairs==4&&distance==2&&first.PairForecast&&id<27&&
            Enumerable.Range(27,7).Any(t=>c[t]>=2&&f.HonorHan(t)>0&&known[t]<4)){
            var guest=spares.FirstOrDefault(a=>a.Tile>=27&&f.HonorHan(a.Tile)==0&&
                a.Outs>=first.Outs&&a.Adjusted>=.95*first.Adjusted);
            Promote(cuts,guest,"四对有役牌可碰，先切客风，保留数牌发展普通手");
        }
        if(pairs==5&&distance==1){
            // A third copy buys a completed set, and a red five adds a han
            // even on a non-pairs route. Only trade a few outs if a regular
            // route remains at least as close after releasing a spare.
            c[id]--;int backup=StandardShanten(c,0);c[id]++;
            bool valuable=c[id]==3||f.Bonus(first.Tile)>0;
            var spare=spares.Where(a=>a.Tile<27&&a.Adjusted>=first.Adjusted*(valuable?.89:.985)&&
                a.Outs+(valuable?3:0)>=first.Outs&&ShapeLost(a.Tile,c,known)==0).Where(a=>{
                    c[a.Tile]--;int d=StandardShanten(c,0);c[a.Tile]++;
                    return d<=backup;
                }).OrderBy(a=>NewSides(a.Tile,known,river)).ThenByDescending(a=>a.Adjusted).FirstOrDefault();
            if(valuable||id<27&&ShapeLost(id,c,known)>0)
                Promote(cuts,spare,"七对一向听，保留宝牌、刻子和搭子，兼顾普通手");
        }
        if(pairs==1&&distance>=2){
            int quad=Array.FindIndex(c,n=>n==4);
            if(quad<0||!FlexibleQuad(quad,c,known))return;
            var edge=spares.FirstOrDefault(a=>a.Tile<27&&Outside(a.Tile)&&
                (a.Tile/9!=quad/9||Math.Abs(a.Tile-quad)>2)&&a.Adjusted>=.92*first.Adjusted&&a.Outs+4>=first.Outs);
            Promote(cuts,edge,"四枚同牌可拆出雀头，先处理边张，保留相邻数牌");
        }
        if(distance==2&&pairs==3&&id<27&&c[id]==1&&f.Bonus(first.Tile)==0){
            var spare=spares.Where(a=>a.Tile<27&&ShapeLost(a.Tile,c,known)==0&&
                a.Outs>=first.Outs&&a.Adjusted>=.91*first.Adjusted)
                .OrderBy(a=>NewSides(a.Tile,known,river)).FirstOrDefault();
            if(spare!=null&&(ShapeLost(id,c,known)>0||NewSides(spare.Tile,known,river)<NewSides(id,known,river)))
                Promote(cuts,spare,"进张相近，按已见牌和自家牌河保留两面变化");
        }
    }
    // The ordinary shanten can stay unchanged after throwing a dragon.
    // Measure the cost of completing *this* scoring triplet and the other
    // blocks, instead of treating a potential new pair as an existing one.
    void ProtectScoringPair(Frame f,List<Choice> cuts){
        int[] c=Tiles.Counts(f.Ids),known=f.Known;
        if(EstablishedOpenYaku(f,c))return;
        var pairs=Enumerable.Range(27,7).Where(i=>c[i]==2&&known[i]<4&&f.HonorHan(i)>0).ToList();
        if(pairs.Count!=1)return;
        int anchor=pairs[0];
        var split=cuts.FirstOrDefault(a=>a.Tile==anchor);
        if(split==null||split.Distance<2)return;
        var options=new List<Choice>();
        c[anchor]=0;
        foreach(var keep in cuts){
            int t=Tiles.Base(keep.Tile);
            if(t==anchor||keep.Distance>split.Distance||f.Bonus(keep.Tile)>f.Bonus(anchor))continue;
            c[t]--;
            int toScore=1+StandardShanten(c,f.Open+1);
            c[t]++;
            if(toScore>split.YakuDistance||keep.YakuDistance>split.YakuDistance)continue;
            // A genuinely faster competing yaku or a substantial return
            // advantage can justify releasing the pair.
            if(keep.Adjusted+Math.Max(4,.15*split.Adjusted)<split.Adjusted&&
                toScore>=split.YakuDistance)continue;
            options.Add(keep);
        }
        if(options.Count==0)return;
        split.BreaksAnchor=true;
        split.Reason="拆掉手中唯一还能碰成役的对子";
        if(cuts[0]==split)Promote(cuts,options[0],"");
        // The short forecast can price a floating dora at zero before it
        // joins a block. Do not discard it in an otherwise equivalent line.
        var lead=cuts[0];
        if(f.Bonus(lead.Tile)>0){
            var spare=options.Where(a=>a.Distance<=lead.Distance&&a.YakuDistance<=lead.YakuDistance&&
                a.Outs>=lead.Outs&&a.Adjusted>=.98*lead.Adjusted&&f.Bonus(a.Tile)<f.Bonus(lead.Tile))
                .OrderByDescending(a=>a.Adjusted).ThenBy(a=>SpareTilePotential(f,Tiles.Base(a.Tile),c,known)).FirstOrDefault();
            Promote(cuts,spare,"进张相近，保留宝牌");
        }
        string note="保留"+Tiles.Name(anchor)+"对子，尚有"+(4-known[anchor])+"张未见，可碰成役";
        cuts[0].Reason=string.IsNullOrEmpty(cuts[0].Reason)?note:cuts[0].Reason+"。"+note;
    }
    static void KeepConnectedPairs(Frame f,List<Choice> cuts){
        var lead=cuts[0];int first=Tiles.Base(lead.Tile);
        if(first>=27)return;
        var c=Tiles.Counts(f.Ids);var known=f.Known;
        if(lead.Distance>=3&&f.EstimatedWall>=36&&!Outside(first)&&Lone(first,c)&&
            f.OpponentGroups.Count==0&&c.Count(n=>n>=2)>=2){
            var wind=cuts.FirstOrDefault(a=>a.Tile>=27&&a.Tile<=30&&c[a.Tile]==1&&
                f.HonorHan(a.Tile)==0&&f.Bonus(a.Tile)==0&&a.Outs>=lead.Outs&&
                a.Distance==lead.Distance&&a.Adjusted>=lead.Adjusted);
            Promote(cuts,wind,"进张和估值不减，先打客风，保留能连成两面的数牌");
            return;
        }
        if(lead.Distance!=2||!lead.PairForecast)return;
        if(c[first]!=1||c.Count(x=>x>=2)!=4||ShapeLost(first,c,known)==0)return;
        // Four pairs need not commit to chiitoitsu. Preserve a live sequence
        // connection when the alternative singleton costs at most one draw.
        var spare=cuts.FirstOrDefault(a=>a.Tile>=27&&a.Tile<=33&&c[a.Tile]==1&&
            f.Bonus(a.Tile)==0&&a.Distance==lead.Distance&&a.Outs+1>=lead.Outs&&a.Adjusted>=.80*lead.Adjusted);
        Promote(cuts,spare,"四对仍可走普通手，先打孤张字牌，保留搭子");
        if(spare==null&&TwoSidedConnection(first,c,known)){
            var weak=cuts.FirstOrDefault(a=>a.Tile<27&&c[a.Tile]==1&&!TwoSidedConnection(a.Tile,c,known)&&
                ShapeLost(a.Tile,c,known)<ShapeLost(first,c,known)&&f.Bonus(a.Tile)==0&&
                a.Distance==lead.Distance&&a.Outs+1>=lead.Outs&&a.Adjusted>=.78*lead.Adjusted);
            Promote(cuts,weak,"七对进张相近，兼顾普通手，保留活两面");
        }
    }
    static bool TwoSidedConnection(int t,int[] c,int[] known){
        foreach(int s in new[]{-1,1}){
            int lo=Math.Min(t,t+s);
            if(lo>=0&&lo%9>=1&&lo%9<=6&&c[t+s]>0&&known[lo-1]<4&&known[lo+2]<4)return true;
        }
        return false;
    }
    static Choice ReserveAgainstSingleCall(Frame f,List<Choice> tied,Choice best,int[] hand,int[] known){
        // Only price reserve safety before the open-threat window. Once
        // any seat poses a priced threat this tie-break is never called.
        if(f.OpponentGroups.Count!=1)return best;
        var group=f.OpponentGroups[0];int id=Tiles.Base(group.Ids[0]);
        int wind=f.SeatWind>=27?27+(f.SeatWind-27+4-group.Seat)%4:-1;
        if(group.Called<0||!Triplet(group)||id<27||id<31&&id!=f.RoundWind&&id!=wind||
           group.Ids.Any(t=>f.Bonus(t)>0))return best;
        var river=new bool[34];
        foreach(var t in f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==group.Seat))
            river[Tiles.Base(t.Id)]=true;
        // Exchange estimates within 1% of the common direct utility are
        // indistinguishable at this horizon. Preserve flexible exits against
        // this particular seat if a genbutsu is among the spare tiles.
        var near=tied.Where(x=>hand[Tiles.Base(x.Tile)]==1&&f.Bonus(x.Tile)==f.Bonus(best.Tile)
            &&x.ExchangeGain>0&&Math.Abs(best.ExchangeGain-x.ExchangeGain)<=best.Adjusted*.01).ToList();
        if(!near.Contains(best)||!near.Any(x=>river[Tiles.Base(x.Tile)]))return best;
        var release=near.OrderByDescending(x=>RonRisk(Tiles.Base(x.Tile),known,river))
                        .ThenByDescending(x=>x.ExchangeGain).First();
        if(RonRisk(Tiles.Base(release.Tile),known,river)<=RonRisk(Tiles.Base(best.Tile),known,river))return best;
        release.Reason="改良收益接近，对手已碰役牌，保留现物和较易防守的牌";
        return release;
    }
    static bool Lone(int t,int[] c){
        if(c[t]!=1)return false;
        if(t>=27)return true;
        for(int d=-2;d<=2;d++)if(d!=0&&t%9+d>=0&&t%9+d<9&&c[t+d]>0)return false;
        return true;
    }
    static void Promote(List<Choice> cuts,Choice best,string reason){
        if(best==null||best==cuts[0])return;
        best.Reason=reason;cuts.Remove(best);cuts.Insert(0,best);
    }
    static void CompareSurplus(Frame f,List<Choice> cuts){
        var lead=cuts[0];if(lead.Adjusted<=0||f.EstimatedWall<32)return;
        var c=Tiles.Counts(f.Ids);var known=f.Known;int first=Tiles.Base(lead.Tile);
        bool multiPair=c.Count(n=>n>=2)>=2;
        if(f.Closed&&(lead.Distance>=4||lead.Distance==3&&multiPair)&&f.EstimatedWall>=52&&
           (first>=27&&f.HonorHan(first)>0&&known[first]<=2||lead.Distance==3&&multiPair&&first<27&&Outside(first))&&Lone(first,c)){
            // At four shanten the later draws use generic rates. Improving
            // to a weak edge block is not equivalent to pairing a live yaku.
            var close=cuts.Where(x=>x.Distance==lead.Distance&&x.Adjusted>=.82*lead.Adjusted&&
                x.Outs>=.78*lead.Outs&&f.Bonus(x.Tile)==0&&Lone(Tiles.Base(x.Tile),c)).ToList();
            if(close.Count<2)return;
            var suits=Enumerable.Range(0,3).Select(s=>c.Skip(9*s).Take(9).Sum()).ToArray();
            int honors=c.Skip(27).Sum();
            var best=close.OrderBy(x=>{
                int t=Tiles.Base(x.Tile),live=Math.Max(0,4-known[t]);
                // A singleton yaku needs TWO remaining copies to form a triplet.
                if(t>=27)return live+.5*live*(live-1)*f.HonorHan(t)+
                    (multiPair&&live>=2&&t==f.SeatWind?1:0)+
                    (live>=2&&honors+suits.Max()>=9?1:0);
                double width=0;
                for(int d=-2;d<=2;d++){
                    int r=t%9+d;if(d==0||r<0||r>8)continue;
                    int lo=Math.Min(r,t%9);
                    double quality=Math.Abs(d)==1&&lo>0&&lo<7?1:.38;
                    // A draw already connecting to another tile is less scarce.
                    int overlap=t+Math.Sign(d)*3;
                    bool covered=overlap>=0&&overlap/9==t/9&&c[overlap]>0;
                    width+=quality*Math.Max(0,4-known[t+d])*(covered?.65:1);
                }
                return width+.22*live+(suits[t/9]+honors>=8&&suits[t/9]>=5?2:0);
            }).ThenByDescending(x=>x.Adjusted).ThenBy(x=>x.Index).First();
            Promote(cuts,best,"起手较慢，比较孤张的有效连接和役牌成对机会");
        }
        if(!f.Closed&&lead.Distance>=1&&lead.Distance<=2&&HasHonorSet(f,c)){
            bool spareHonor=first>=27&&c[first]==1&&known[first]>=2;
            bool livePair=c[first]==2&&known[first]<4;
            if(!spareHonor&&!livePair)return;
            var spare=cuts.Where(x=>x.Tile<27&&Outside(x.Tile)&&Lone(x.Tile,c)&&f.Bonus(x.Tile)==0&&
                x.Distance==lead.Distance&&x.Adjusted>=lead.Adjusted*(spareHonor?.95:.99)&&
                (spareHonor||x.Outs>=lead.Outs)).OrderByDescending(x=>x.Adjusted).FirstOrDefault();
            Promote(cuts,spare,spareHonor?"保留已见字牌作防守，先打孤张幺九":"进张相近，保留可碰的对子");
        }
    }
    void CompareBackupShapes(Frame f,List<Choice> ranked){
        var lead=ranked[0];
        if(!lead.PairForecast&&!DeepForecast(f,lead.Distance,ForecastTurns(f,lead.Distance)))return;
        var hand=Tiles.Counts(f.Ids);var known=f.Known;
        var close=ranked.Where(a=>a.Distance==lead.Distance&&a.PairForecast==lead.PairForecast&&
            a.Adjusted>=lead.Adjusted-Math.Abs(lead.Adjusted)*.015&&f.Bonus(a.Tile)<=f.Bonus(lead.Tile)&&
            (lead.PairForecast||a.Outs==lead.Outs)).ToList();
        if(close.Count<2)return;
        var options=close.Select(a=>{
            int tile=Tiles.Base(a.Tile);hand[tile]--;
            int distance=StandardShanten(hand,0),outs=0;
            for(int i=0;i<34;i++)if(known[i]<4){
                hand[i]++;if(StandardShanten(hand,0)<distance)outs+=4-known[i];hand[i]--;
            }
            // Isolated interior tiles have two ways to start a two-sided
            // block. A neighbor already serving another block has less value.
            double extra=0;
            if(tile<27)for(int neighbor=tile-1;neighbor<=tile+1;neighbor+=2){
                if(neighbor<0||neighbor>=27||neighbor/9!=tile/9)continue;
                int lo=Math.Min(tile,neighbor)%9;
                if(lo>0&&lo<7&&hand[neighbor]==0){
                    extra+=Math.Max(0,4-known[neighbor])/(1.0+ShapeLost(neighbor,hand,known));
                }
            }
            hand[tile]++;
            return new {Cut=a,Distance=distance,Outs=outs,Spare=extra};
        }).OrderBy(v=>v.Distance).ThenByDescending(v=>v.Outs).ThenBy(v=>v.Spare).Select(v=>v.Cut).ToList();
        // Keep the display order consistent with the same comparison for all
        // candidates in this small EV band, preserving the other positions.
        int next=0;
        for(int i=0;i<ranked.Count;i++)if(close.Contains(ranked[i]))ranked[i]=options[next++];
    }
    static void RankDefensiveAlternatives(Frame f,List<Choice> ranked){
        if(f.EstimatedWall<4&&ranked.Any(c=>c.Distance==0))return;
        var copies=f.Ids.ToLookup(id=>id);var known=f.Known;
        // In a full fold with no safe tile, passing the first copy against
        // locked riichi hands creates safe exits for the remaining copies.
        if(f.EstimatedWall>=12&&ranked.All(a=>a.Distance>=2&&a.Adjusted<0)&&
            f.OpponentGroups.Count==0){
            var count=Tiles.Counts(f.Ids);
            foreach(var cut in ranked){
                int t=Tiles.Base(cut.Tile);
                double next=ranked.Where(x=>Tiles.Base(x.Tile)!=t).Select(x=>x.ExpectedLoss).DefaultIfEmpty(0).Min();
                // Discount each turn for new genbutsu or the round ending.
                cut.FollowUpLoss=next*(count[t]==1?.65:count[t]==2?.20:0);
                cut.Reason="没有现物，按同牌通过后可连续防守的巡数比较";
            }
        }
        var scores=ranked.ToDictionary(c=>c,c=>c.Adjusted);
        var discards=f.Rivers.Concat(f.EarlierDiscards).ToLookup(t=>t.Seat);
        for(int seat=1;seat<=3;seat++){
            if(f.Riichi[seat])continue;
            var river=new bool[34];foreach(var t in discards[seat])river[Tiles.Base(t.Id)]=true;
            var groups=f.OpponentGroups.Where(g=>g.Seat==seat&&g.Called>=0).ToArray();
            int sets=groups.Length;
            if(sets>=3||sets==2&&(groups.SelectMany(g=>g.Ids).Sum(id=>f.Bonus(id))>=2||
                OpenFlushSuit(groups,discards[seat].Select(t=>Tiles.Base(t.Id)))>=0))continue;
            double payment=f.SeatWind==27+seat?8400:5600;
            var loss=ranked.ToDictionary(c=>c,c=>payment*RonRisk(Tiles.Base(c.Tile),known,river));
            foreach(var cut in ranked){
                // Account for a second open threat now, or the chance of a
                // new declaration before we need our next safe discard.
                if(sets>=2)scores[cut]-=.05*sets*loss[cut];
                if(sets==0&&(cut.ExpectedLoss==0&&cut.Distance>=2||f.EstimatedWall<4)){
                    double late=Math.Max(0,Math.Min(1,(36-f.EstimatedWall)/24.0));
                    scores[cut]-=.05*late*loss[cut];
                }
                if(sets==0&&f.EstimatedWall>=4){
                    var remaining=ranked.Where(c=>c!=cut||copies[cut.Tile].Count()>1);
                    scores[cut]-=.05*remaining.Select(c=>c.ExpectedLoss+loss[c]).DefaultIfEmpty(0).Min();
                }
            }
        }
        var sorted=ranked.OrderByDescending(c=>scores[c]).ToArray();
        ranked.Clear();ranked.AddRange(sorted);
    }
    void RankOpenAlternatives(Frame f,List<Choice> ranked){
        // Inside a small EV band the approximate distant waits don't reliably
        // distinguish discards. Keep legal routes, bonus tiles and live blocks.
        double best=ranked[0].Expected;
        var close=ranked.TakeWhile(c=>best-c.Expected<=2).ToList();
        if(close.Count<2)return;
        int[] known=f.Known,hand=Tiles.Counts(f.Ids);
        var viable=new Dictionary<Choice,int>();
        var simpleDistance=new Dictionary<Choice,int>();
        var simpleOuts=new Dictionary<Choice,int>();
        bool canTanyao=f.Meld.All(id=>!Outside(Tiles.Base(id)));
        foreach(var cut in close){
            var left=(int[])hand.Clone();left[Tiles.Base(cut.Tile)]--;
            // In a close comparison, prefer a route already represented in
            // hand over drawing an entire triplet of an absent value honor.
            viable[cut]=canTanyao?OpenYakuDistance(f,left,known,HonorRoutes(left,1)):cut.YakuDistance;
            simpleDistance[cut]=13;simpleOuts[cut]=0;
            if(!canTanyao)continue;
            foreach(int id in Ends)left[id]=0;
            int target=StandardShanten(left,f.Open);
            if(target>viable[cut]+1)continue;
            simpleDistance[cut]=target;
            for(int i=0;i<27;i++)if(!Outside(i)&&known[i]<4){
                left[i]++;
                if(StandardShanten(left,f.Open)<target)simpleOuts[cut]+=4-known[i];
                left[i]--;
            }
        }
        bool nearingDraw=f.EstimatedWall<=32;
        bool dead=best<.001&&close.All(c=>c.YakuDistance>=Math.Max(0,(f.EstimatedWall+3)/4)||c.YakuDistance>=13);
        var safety=new double[34];
        if(dead)for(int seat=1;seat<4;seat++){
            var river=new bool[34];
            foreach(var t in f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==seat))river[Tiles.Base(t.Id)]=true;
            for(int tile=0;tile<34;tile++)safety[tile]+=RonRisk(tile,known,river);
        }
        var better=close.OrderBy(c=>dead?0:viable[c]).ThenBy(c=>f.Bonus(c.Tile)).ThenBy(c=>safety[Tiles.Base(c.Tile)])
            .ThenBy(c=>nearingDraw?c.Distance:0)
            .ThenBy(c=>simpleDistance[c])
            .ThenByDescending(c=>simpleOuts[c]).ThenBy(c=>c.Distance).ThenByDescending(c=>c.Expected)
            .ThenByDescending(c=>c.Outs)
            .ThenBy(c=>ShapeLost(Tiles.Base(c.Tile),hand,known)).ToList();
        ranked.RemoveRange(0,close.Count);ranked.InsertRange(0,better);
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
    static double SpareTilePotential(Frame f,int tile,int[] hand,int[] known){
        if(tile>=27)return Math.Max(0,4-known[tile])*(1+f.HonorHan(tile));
        double value=ShapeLost(tile,hand,known);
        for(int adjacent=tile-1;adjacent<=tile+1;adjacent+=2){
            if(adjacent<0||adjacent>=27||adjacent/9!=tile/9)continue;
            int low=Math.Min(tile,adjacent)%9;
            value+=.12*Math.Max(0,4-known[adjacent])*(low>0&&low<7?2:1)*(1+f.Bonus(adjacent));
        }
        return value;
    }
    static void KeepSafetyReserve(Frame f,List<Choice> ranked){
        var first=ranked[0];
        // Within the resolution of the offensive model, keep an exit against
        // an open opponent. A spare copy of the same safe tile is sufficient.
        var close=ranked.Where(c=>c.Distance==first.Distance&&c.Outs==first.Outs&&
            c.Adjusted>=first.Adjusted*.97).ToList();
        if(close.Count<2)return;
        var hand=Tiles.Counts(f.Ids);
        var singleExits=new List<int>();
        foreach(int seat in f.OpponentGroups.Where(g=>g.Called>=0).Select(g=>g.Seat).Distinct()){
            var safe=f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==seat)
                .Select(t=>Tiles.Base(t.Id)).Distinct().Where(i=>hand[i]>0).ToArray();
            if(safe.Length==1&&hand[safe[0]]==1)singleExits.Add(safe[0]);
        }
        var best=close.OrderBy(c=>singleExits.Count(i=>i==Tiles.Base(c.Tile))).First();
        if(best==first)return;
        best.KeepsSafeTile=true;ranked.Remove(best);ranked.Insert(0,best);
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
    // A formal tenpai with no legal winning tile earns settlement only
    // if it survives the next draw. Compare each tsumogiri risk with the
    // option to abandon tenpai; free swaps can keep the shape instead.
    internal double FormalTenpaiExposure(Frame f,int[] hand,Choice cut){
        if(!f.NearDraw||f.EstimatedWall<4||cut.Distance!=0||cut.WinningOuts>0||
            !f.Riichi.Skip(1).Any(x=>x)||cut.DrawTenpaiCredit<=0)return 0;
        var known=f.Known;var risks=Enumerable.Range(0,34).Select(id=>new Choice{Tile=id}).ToList();
        AssessDiscards(f,risks);double sum=0;int pool=0;
        for(int draw=0;draw<34;draw++){
            int copies=Math.Max(0,4-known[draw]);if(copies==0)continue;
            pool+=copies;double loss=Math.Min(cut.DrawTenpaiCredit,risks[draw].ExpectedLoss);
            hand[draw]++;
            for(int d=0;d<34&&loss>0;d++)if(d!=draw&&hand[d]>0&&risks[d].ExpectedLoss<loss){
                hand[d]--;if(Shanten(hand,f.Open)==0)loss=risks[d].ExpectedLoss;hand[d]++;
            }
            hand[draw]--;sum+=copies*loss;
        }
        return pool==0?0:sum/pool;
    }
    // Passing a chi leaves an immediate draw followed by a discard. Estimate
    // the cheapest discard at the best attainable shanten for that draw.
    internal double NextDrawDiscardCost(Frame f,double continuation){
        if(continuation<=0||!f.Riichi.Skip(1).Any(x=>x))return 0;
        int[] hand=Tiles.Counts(f.Ids),known=f.Known;
        var risk=Enumerable.Range(0,34).Select(id=>new Choice{Tile=id}).ToList();
        AssessDiscards(f,risk);double cost=0;int pool=0;
        for(int draw=0;draw<34;draw++){
            int copies=Math.Max(0,4-known[draw]);if(copies==0)continue;
            hand[draw]++;int distance=2;double cheapest=continuation;
            for(int discard=0;discard<34;discard++)if(hand[discard]>0){
                hand[discard]--;int shanten=Shanten(hand,f.Open);hand[discard]++;
                if(shanten<distance){distance=shanten;cheapest=continuation;}
                if(shanten==distance)cheapest=Math.Min(cheapest,risk[discard].ExpectedLoss);
            }
            hand[draw]--;pool+=copies;cost+=copies*cheapest;
        }
        return pool==0?0:cost/pool;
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
