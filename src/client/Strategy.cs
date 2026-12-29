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
    public double WinChance,WinPoints,Expected;
    public double NextOuts,DealInChance,ExpectedLoss;
    public double UpgradeOuts;
    public bool KeepsSafeTile;
    public bool PreferDama;
    public int MinimumDamaRon,DrawTenpaiCredit;
    public double Adjusted {get{return (1-DealInChance)*(Expected+DrawTenpaiCredit)-ExpectedLoss;}}
    public List<int> Draws=new List<int>();
}
public partial class Strategy {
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
                bool looseTerminal=lost>bonus[draw]&&cut<27&&Outside(cut)&&c[cut]==0&&
                    RetainedTerminal(cut,c,known,pool,6)<.5;
                if((lost<=bonus[draw]||looseTerminal)&&Shanten(c,f.Open)==first.Distance)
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
    public List<Choice> Rank(Frame f){return Rank(f,null);}
    internal List<Choice> Rank(Frame f,int? forecast){
        var ordered=RankKnown(f.Ids,f.Known,false);
        Estimate(f,ordered,forecast);
        bool threat=f.Riichi.Skip(1).Any(r=>r);
        if(threat)AssessDiscards(f,ordered);
        var ranked=ordered.OrderByDescending(c=>c.Adjusted).ThenBy(c=>c.ExpectedLoss)
            .ThenBy(c=>f.Closed?f.Bonus(c.Tile):0).ToList();
        var lead=ranked[0];
        if(lead.Expected>0&&DeepForecast(f,lead.Distance,forecast??ForecastTurns(f,lead.Distance))){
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
        if(!threat&&!f.Closed&&ranked.All(c=>c.YakuDistance>=0)&&ranked[0].DrawTenpaiCredit==0&&
            (ranked[0].Expected<1||ranked[0].YakuDistance>ranked.Min(c=>c.Distance)))
            RankOpenAlternatives(f,ranked);
        if(ranked[0].Distance>=2&&!threat&&f.OpponentGroups.Any(g=>g.Called>=0))
            KeepSafetyReserve(f,ranked);
        return ranked;
    }
    static void RankDefensiveAlternatives(Frame f,List<Choice> ranked){
        if(f.EstimatedWall<4)return;
        var copies=f.Ids.ToLookup(id=>id);var known=f.Known;
        var scores=ranked.ToDictionary(c=>c,c=>c.Adjusted);
        var discards=f.Rivers.Concat(f.EarlierDiscards).ToLookup(t=>t.Seat);
        for(int seat=1;seat<=3;seat++){
            if(f.Riichi[seat])continue;
            var river=new bool[34];foreach(var t in discards[seat])river[Tiles.Base(t.Id)]=true;
            int sets=f.OpponentGroups.Count(g=>g.Seat==seat&&g.Called>=0);
            double payment=f.SeatWind==27+seat?8400:5600;
            var loss=ranked.ToDictionary(c=>c,c=>payment*RonRisk(Tiles.Base(c.Tile),known,river));
            foreach(var cut in ranked){
                // Account for a second open threat now, or the chance of a
                // new declaration before we need our next safe discard.
                if(sets>=2)scores[cut]-=.05*sets*loss[cut];
                if(sets==0){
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
            for(int tile=0;tile<34;tile++)river[tile]=(f.PassedAfterRiichi[seat]&(1UL<<tile))!=0;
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
