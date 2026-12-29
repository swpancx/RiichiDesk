using System;
using System.Linq;

namespace RiichiDesk {
public partial class Strategy {
    // Price an alternative to keeping the hand closed. Every planned set already
    // has at least two tiles in hand. A held tile can belong to only one block.
    sealed class PairBlockForecast {
        readonly Frame frame;
        readonly int[] left, used=new int[34], bonus=new int[34];
        readonly bool[] missing=new bool[34];
        readonly double[,] arrival=new double[3,34];
        readonly int turns, redMask;
        readonly bool[] ownDiscard=new bool[34];
        readonly bool dealer;
        Return best;

        PairBlockForecast(Frame f,int[] hand,int[] known,int pool,int horizon,int mask,int cut) {
            frame=f;left=(int[])hand.Clone();turns=horizon;redMask=mask;dealer=f.SeatWind==27;
            foreach(var t in f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0))ownDiscard[Tiles.Base(t.Id)]=true;
            if(cut>=0)ownDiscard[Tiles.Base(cut)]=true;
            for(int id=0;id<34;id++) {
                bonus[id]=f.Bonus(id);
                double live=Math.Max(0,4-known[id])/(double)pool;
                // Self-draw, self plus one possible chi, and self plus three
                // possible pons. Opponents can keep these tiles themselves.
                for(int kind=0;kind<3;kind++) {
                    double opportunities=kind==0?1:kind==1?1.5:2.5;
                    arrival[kind,id]=1-Math.Pow(1-live,turns*(ownDiscard[id]?1:opportunities));
                }
            }
            foreach(int id in f.Meld)used[Tiles.Base(id)]++;
        }

        public static Return Compare(Frame f,int[] hand,int[] known,Choice cut,int pool,int turns,int redMask,Return ordinary,int discardedTile) {
            if(cut.Distance<1||turns<2||pool==0||f.Riichi.Any(v=>v))return ordinary;
            int fixedTriplets=f.Groups.Count(Triplet);
            if(fixedTriplets+hand.Count(n=>n>=2)<3)return ordinary;
            var search=new PairBlockForecast(f,hand,known,pool,turns,redMask,discardedTile);
            int han=f.Groups.Where(Triplet).Sum(g=>f.HonorHan(Tiles.Base(g.Ids[0])));
            search.Sets(0,4-f.Open,fixedTriplets,han,0,1);
            if(search.best.Points+FirstWinCredit(f,search.best.Chance)<=ordinary.Points+FirstWinCredit(f,ordinary.Chance))return ordinary;
            cut.HasCallableRoute=true;
            return search.best;
        }

        void Sets(int first,int need,int triplets,int honorHan,int draws,double chance) {
            if(need==0) {
                if(triplets<2)return;
                for(int head=0;head<34;head++)if(left[head]>0) {
                    bool single=left[head]==1;
                    if(single&&(missing[head]||arrival[0,head]==0))continue;
                    int steps=draws+(single?1:0);
                    if(steps<2||steps>turns)continue;
                    used[head]+=2;
                    int han=honorHan+(triplets==4?2:0)+SuitHan(used,false);
                    if(Ends.All(i=>used[i]==0))han++;
                    if(han>0) {
                        int dora=frame.Meld.Count(id=>id>=34);
                        for(int id=0;id<34;id++)if(used[id]>0) {
                            dora+=used[id]*bonus[id];
                            if(id<27&&id%9==4&&(redMask&(1<<(id/9)))!=0&&
                                used[id]>(single&&id==head||missing[id]?1:0)+frame.Meld.Count(t=>Tiles.Base(t)==id))dora++;
                        }
                        double win=chance*(single?arrival[0,head]:1);
                        // A late final improvement leaves less time for the other
                        // blocks. Discount collisions in the finite turn budget.
                        for(int n=1;n<steps;n++)win*=1-n/(2.0*turns);
                        double points=win*Payment(han+dora,30,false,dealer);
                        if(points+FirstWinCredit(frame,win)>best.Points+FirstWinCredit(frame,best.Chance))
                            best=new Return{Chance=win,Points=points};
                    }
                    used[head]-=2;
                }
                return;
            }
            for(int index=first;index<55;index++) {
                bool pon=index<34;
                int tile=pon?index:(index-34)/7*9+(index-34)%7;
                int wait=-1,held=0;
                if(pon) {
                    held=Math.Min(3,left[tile]);
                    if(held<2)continue;
                    if(held==2)wait=tile;
                } else {
                    if(triplets<2)break;
                    for(int t=tile;t<=tile+2;t++){if(left[t]>0)held++;else wait=t;}
                    if(held<2)continue;
                }
                double next=chance;
                int other=-1;
                if(wait>=0) {
                    if(missing[wait]||draws>=turns)continue;
                    double rate=arrival[pon?2:1,wait];
                    if(!pon&&(wait==tile||wait==tile+2)){
                        int alt=wait==tile?tile+3:tile-1;
                        if(alt>=0&&alt<27&&alt/9==tile/9&&!missing[alt]&&
                           Outside(alt)==Outside(wait)&&bonus[alt]==bonus[wait]&&arrival[1,alt]>0){
                            // Both completions use the very same two held tiles.
                            // Pool only ends that preserve the projected yaku and dora.
                            other=alt;rate+= (1-rate)*arrival[1,alt];
                        }
                    }
                    next*=rate;if(next<=0)continue;
                    if(other>=0)missing[other]=true;
                    missing[wait]=true;
                }
                if(pon){left[tile]-=held;used[tile]+=3;}
                else for(int t=tile;t<=tile+2;t++){used[t]++;if(t!=wait)left[t]--;}
                Sets(pon?index+1:index,need-1,triplets+(pon?1:0),honorHan+(pon?frame.HonorHan(tile):0),
                    draws+(wait>=0?1:0),next);
                if(pon){left[tile]+=held;used[tile]-=3;}
                else for(int t=tile;t<=tile+2;t++){used[t]--;if(t!=wait)left[t]++;}
                if(other>=0)missing[other]=false;
                if(wait>=0)missing[wait]=false;
            }
        }
    }
}
}
