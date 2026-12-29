using System;
using System.Collections.Generic;
using System.Linq;

namespace RiichiDesk {
[Flags] public enum WinEvent { None=0, DoubleRiichi=1, Ippatsu=2, LastTile=4, RobbedKan=8, Replacement=16 }
public partial class Strategy {
    struct Return {
        public double Chance,Points;
        public void Add(Return r,double weight){Chance+=weight*r.Chance;Points+=weight*r.Points;}
    }
    static bool Outside(int i){return i>=27||i%9==0||i%9==8;}
    static int Payment(int han,int fu,bool tsumo,bool dealer){
        if(han<=0)return 0;
        int basic=han>=13?8000:han>=11?6000:han>=8?4000:han>=6?3000:han>=5?2000:Math.Min(2000,fu*(1<<(han+2)));
        if(dealer)return tsumo?300*((2*basic+99)/100):100*((6*basic+99)/100);
        return tsumo?100*((2*basic+99)/100+2*((basic+99)/100)):100*((4*basic+99)/100);
    }
    static int SuitHan(int[] all,bool closed){
        int suits=0;for(int s=0;s<3;s++)if(Enumerable.Range(9*s,9).Any(i=>all[i]>0))suits++;
        if(suits!=1)return 0;
        return all.Skip(27).Any(n=>n>0)?(closed?3:2):(closed?6:5);
    }
    // Find valid meld decompositions so e.g. three identical tiles used by
    // sequences aren't scored as a triplet. Choose the highest supported value.
    static void ScoreSets(int[] c,int[] seq,int sets,int concealedTriplets,int fu,int pair,int last,int waitFu,
                          int baseHan,int bonus,bool closed,bool tsumo,Frame f,int outsideHan,int triplets,int limits,ref int best){
        int i=Array.FindIndex(c,n=>n>0);
        if(i<0){
            if(waitFu<0)return; // the winning tile must belong to one concealed group or the pair
            if(concealedTriplets==4)limits+=pair==last?2:1;
            if(limits>0){best=Math.Max(best,limits*Payment(13,0,tsumo,f.SeatWind==27));return;}
            int han=baseHan+(sets==4?2:0)+(concealedTriplets>=3?2:0);
            if((triplets&(triplets>>9)&(triplets>>18))!=0)han+=2;
            if(sets<4)han+=outsideHan;
            for(int k=0;k<7;k++)if(seq[k]>0&&seq[9+k]>0&&seq[18+k]>0){han+=closed?2:1;break;}
            for(int k=0;k<27;k+=9)if(seq[k]>0&&seq[k+3]>0&&seq[k+6]>0){han+=closed?2:1;break;}
            if(closed&&sets<=2){
                int pairs=0;for(int k=0;k<27;k++)pairs+=seq[k]/2;
                han+=pairs==2?3:pairs;
            }
            bool pinfu=closed&&sets==0&&(pair<27||f.SeatWind>=27&&f.RoundWind>=27&&f.HonorHan(pair)==0)&&waitFu==0;
            if(pinfu)han++;
            int rounded=pinfu?(tsumo?20:30):Math.Max(30,10*((fu+waitFu+(tsumo?2:closed?10:0)+2*f.HonorHan(pair)+9)/10));
            if(han>0)best=Math.Max(best,Payment(han+bonus,rounded,tsumo,f.SeatWind==27));
            return;
        }
        if(c[i]>=3){
            c[i]-=3;
            int withTriplet=i<27?triplets|(1<<i):triplets;
            int tripletFu=Outside(i)?4:2,han=baseHan+f.HonorHan(i),outside=Outside(i)?outsideHan:0;
            ScoreSets(c,seq,sets+1,concealedTriplets+1,fu+2*tripletFu,pair,last,waitFu,han,bonus,closed,tsumo,f,outside,withTriplet,limits,ref best);
            if(i==last&&waitFu<0)
                ScoreSets(c,seq,sets+1,concealedTriplets+(tsumo?1:0),fu+tripletFu*(tsumo?2:1),pair,last,0,han,bonus,closed,tsumo,f,outside,withTriplet,limits,ref best);
            c[i]+=3;
        }
        if(i<27&&i%9<=6&&c[i+1]>0&&c[i+2]>0){
            c[i]--;c[i+1]--;c[i+2]--;seq[i]++;
            int outside=i%9==0||i%9==6?outsideHan:0;
            ScoreSets(c,seq,sets,concealedTriplets,fu,pair,last,waitFu,baseHan,bonus,closed,tsumo,f,outside,triplets,limits,ref best);
            if(waitFu<0&&last>=i&&last<=i+2){
                bool narrow=last==i+1||i%9==0&&last==i+2||i%9==6&&last==i;
                ScoreSets(c,seq,sets,concealedTriplets,fu,pair,last,narrow?2:0,baseHan,bonus,closed,tsumo,f,outside,triplets,limits,ref best);
            }
            c[i]++;c[i+1]++;c[i+2]++;seq[i]--;
        }
    }
    // Complete hand, winning tile last. Event flags require an observed event;
    // ordinary wait forecasts must not assume last tile, ippatsu or chankan.
    public int WinningPoints(Frame f,bool tsumo,WinEvent events=WinEvent.None){
        if(!f.Valid||f.Waiting||f.Groups.Count!=f.Open)return 0;
        bool replacement=(events&WinEvent.Replacement)!=0,rob=(events&WinEvent.RobbedKan)!=0;
        if(replacement&&(!tsumo||!f.Groups.Any(g=>g.Ids.Length==4))||rob&&tsumo||
           (replacement||rob)&&(events&WinEvent.LastTile)!=0)return 0;
        int extras=rob||(events&WinEvent.LastTile)!=0?1:0;
        if(f.Closed&&f.Riichi[0]){
            if((events&WinEvent.DoubleRiichi)!=0)extras++;
            if(!replacement&&(events&WinEvent.Ippatsu)!=0)extras++;
        }
        return WinValue(f,Tiles.Counts(f.Ids),Tiles.Base(f.Ids.Last()),f.Ids.Concat(f.Meld).Count(t=>t>=34),
                        tsumo,replacement,f.Riichi[0],extras);
    }
    static int WinValue(Frame f,int[] c,int last,int red,bool tsumo,bool replacement=false,bool riichi=true,int extras=0){
        int[] all=(int[])c.Clone();
        foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        bool closed=f.Closed;
        int unit=Payment(13,0,tsumo,f.SeatWind==27);
        if(f.Open==0&&Ends.All(i=>c[i]>0)&&Ends.Sum(i=>c[i])==14)return unit*(c[last]==2?2:1);
        int suit=SuitHan(all,closed),bonus=red,winds=0,dragons=0,pairs=0;
        bool windPair=false,dragonPair=false,green=true,number=false,honor=false,terminal=false,middle=false;
        for(int i=0;i<34;i++)if(all[i]>0){
            bonus+=all[i]*f.Bonus(i);
            if(all[i]==2)pairs++;
            if(i>=27){
                honor=true;
                if(i>=31){if(all[i]>=3)dragons++;else if(all[i]==2)dragonPair=true;}
                else {if(all[i]>=3)winds++;else if(all[i]==2)windPair=true;}
            }else{number=true;if(Outside(i))terminal=true;else middle=true;}
            if(i!=19&&i!=20&&i!=21&&i!=23&&i!=25&&i!=32)green=false;
        }
        int limits=(!number||!middle&&!honor||green?1:0)+(dragons==3?1:0)+(winds==4?2:winds==3&&windPair?1:0);
        if(suit==6&&f.Open==0){
            int start=last/9*9;bool gates=true;
            for(int k=start;k<start+9;k++)if(c[k]<(Outside(k)?3:1))gates=false;
            if(gates)limits+=c[last]>(Outside(last)?3:1)?2:1;
        }
        int yaku=extras+(replacement?1:0)+(closed&&tsumo?1:0)+(closed&&riichi?1:0)+suit+
            (!terminal&&!honor?1:!middle?2:0)+(dragons==2&&dragonPair?2:0);
        int best=f.Open==0&&pairs==7?(limits>0?unit*limits:Payment(yaku+2+bonus,25,tsumo,f.SeatWind==27)):0;
        int sets=0,concealed=0,fu=20,triplets=0;var seq=new int[27];
        foreach(var group in f.Groups){
            int id=Tiles.Base(group.Ids[0]);
            if(group.Ids.Any(v=>Tiles.Base(v)!=id)){seq[group.Ids.Min(v=>Tiles.Base(v))]++;continue;}
            sets++;yaku+=f.HonorHan(id);if(id<27)triplets|=1<<id;
            if(group.Called<0)concealed++;
            fu+=(Outside(id)?4:2)*(group.Ids.Length==4?4:1)*(group.Called<0?2:1);
        }
        int kans=f.Groups.Count(g=>g.Ids.Length==4);
        if(kans==4)limits++;
        if(kans==3)yaku+=2;
        int outsideHan=0;
        if(f.Groups.All(g=>g.Ids.Any(id=>Outside(Tiles.Base(id)))))
            outsideHan=(all.Skip(27).Any(n=>n>0)?1:2)+(closed?1:0);
        for(int i=0;i<34;i++)if(c[i]>=2){
            c[i]-=2;
            // The yaku gate is checked independently before adding bonus han.
            int outside=Outside(i)?outsideHan:0;
            ScoreSets(c,seq,sets,concealed,fu,i,last,-1,yaku,bonus,closed,tsumo,f,outside,triplets,limits,ref best);
            if(i==last)ScoreSets(c,seq,sets,concealed,fu,i,last,2,yaku,bonus,closed,tsumo,f,outside,triplets,limits,ref best);
            c[i]+=2;
        }
        return best;
    }
    void ClassifyWaits(Frame f,int[] c,int[] known,Choice waits,HashSet<int> discarded){
        if(waits.Distance!=0)return;
        bool furiten=Furiten(c,known,f.Open,waits,discarded);
        foreach(int id in waits.Draws){
            c[id]++;
            bool ron=!furiten&&WinValue(f,c,id,0,false,false,f.Riichi[0])>0;
            bool tsumo=WinValue(f,c,id,0,true,false,f.Riichi[0])>0;
            c[id]--;
            if(ron)waits.RonDraws.Add(id);
            if(tsumo)waits.TsumoDraws.Add(id);
            if(ron||tsumo)waits.WinningOuts+=Math.Max(0,4-known[id]);
        }
    }
    // After a draw that reduces shanten, check that at least one legal discard
    // leaves a live scoring wait. Keiten remains available for draw settlement.
    void ClassifyOpenAdvances(Frame f,int[] c,int[] known,Choice a){
        if(f.Closed||a.Distance!=1)return;
        a.TenpaiDraws=new List<int>();
        foreach(int draw in a.Draws){
            int live=4-known[draw];c[draw]++;known[draw]++;
            bool scores=false;
            for(int cut=0;cut<34&&!scores;cut++)if(c[cut]>0){
                c[cut]--;
                if(Shanten(c,f.Open)==0){
                    // For an open hand, an ordinary legal ron shape can also
                    // score on tsumo. Furiten affects only the ron side.
                    foreach(int winning in Evaluate13(c,known,f.Open).Draws){
                        c[winning]++;scores=WinValue(f,c,winning,0,true,false,false)>0;c[winning]--;
                        if(scores)break;
                    }
                }
                c[cut]++;
            }
            known[draw]--;c[draw]--;
            if(scores){a.TenpaiDraws.Add(draw);a.TenpaiOuts+=live;}
        }
    }
    public Choice EvaluateWaiting(Frame f){
        var c=Tiles.Counts(f.Ids);var known=f.Known;var waits=PursueOrphans(f)?OrphanProgress(c,known):Evaluate13(c,known,f.Open);
        var cuts=f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id));
        var river=new HashSet<int>(cuts);
        ClassifyWaits(f,c,known,waits,river);
        ClassifyOpenAdvances(f,c,known,waits);
        return waits;
    }
    public bool ScoringDraw(Frame f){
        if(!f.Valid||f.Waiting)return false;
        return WinValue(f,Tiles.Counts(f.Ids),Tiles.Base(f.Ids.Last()),0,true,false,f.Riichi[0])>0;
    }
    static bool KeepDama(Frame f,Choice waits){
        int mangan=f.SeatWind==27?12000:8000;
        if(waits.MinimumDamaRon>=mangan*3/2)return true;
        if(waits.MinimumDamaRon<mangan||f.Riichi.Skip(1).Any(r=>r))return false;
        int dealer=f.SeatWind-27;
        bool dealerDiscard=dealer>0&&f.Rivers.Concat(f.EarlierDiscards).Any(t=>t.Seat==dealer&&waits.Draws.Contains(Tiles.Base(t.Id)));
        int discards=f.RiverIds.Length;
        return dealerDiscard||waits.Outs<=4||discards>=(waits.Draws.Count>=3?40:24);
    }
    bool Furiten(int[] c,int[] known,int open,Choice waits,HashSet<int> discarded){
        if(waits.Draws.Any(discarded.Contains))return true;
        foreach(int id in discarded.Where(d=>known[d]>=4&&c[d]<4)){
            c[id]++;bool complete=Shanten(c,open)<0;c[id]--;
            if(complete)return true;
        }
        return false;
    }
    // Unseen neighbours estimate how often an opponent can use the tile.
    // A pair wait close to an exhausted neighbour competes with fewer runs.
    static double PairOffer(int tile,int[] known){
        if(tile>=27)return 1.65;
        double runs=0;
        for(int start=Math.Max(tile/9*9,tile-2);start<=Math.Min(tile,tile/9*9+6);start++){
            double live=1;
            for(int t=start;t<=start+2;t++)if(t!=tile)live*=Math.Max(0,4-known[t])*.25;
            runs+=.5+.5*live;
        }
        return 1.65-.28*runs;
    }
    // A scoring hand can take ron now and declare later on a wider wait,
    // or replace a poorly offered seven-pairs single with a live outside tile.
    Return[][] DamaImprovements(Frame f,int[] c,int[] known,Choice waits,HashSet<int> discarded,int red,int pool,int turns){
        int mangan=f.SeatWind==27?12000:8000;
        if(waits.Draws.Count!=1||waits.Outs>4||waits.MinimumDamaRon*4<mangan||
           waits.MinimumDamaRon>=mangan||f.EstimatedWall<32||turns<2||f.Riichi.Skip(1).Any(r=>r))return null;
        int single=waits.Draws.First();
        bool swapPair=f.Open==0&&c.Count(n=>n==2)==6&&c[single]==1&&
            !Outside(single)&&f.Bonus(single)==0&&2*waits.MinimumDamaRon>=mangan;
        var options=new Return[34][];
        int redMask=ConcealedReds(f,waits.Tile);
        int improvements=0;
        for(int draw=0;draw<34;draw++){
            int live=4-known[draw];
            if(live<=0||waits.Draws.Contains(draw))continue;
            c[draw]++;known[draw]++;
            for(int cut=0;cut<34;cut++){
                if(c[cut]==0||cut==draw)continue;
                c[cut]--;
                var next=Shanten(c,f.Open)==0?Evaluate13(c,known,f.Open):null;
                bool betterSingle=swapPair&&cut==single&&c[draw]==1&&Outside(draw)&&
                    next!=null&&next.Draws.Count==1&&next.Outs>=waits.Outs&&next.Outs>=2&&
                    PairOffer(draw,known)>=1.15*PairOffer(single,known);
                if(next!=null&&(betterSingle||next.Draws.Count>=2&&next.Outs>=Math.Max(6,2*waits.Outs))){
                    bool added=discarded.Add(cut);
                    var one=Furiten(c,known,f.Open,next,discarded)?new Return():
                        ReadyValue(f,c,known,next,pool-1,1,red-(DropsRed(cut,c,redMask)?1:0),discarded);
                    if(added)discarded.Remove(cut);
                    if(one.Chance>0){
                        if(options[draw]==null)options[draw]=new Return[turns];
                        for(int t=1;t<turns;t++){
                            double chance=1-Math.Pow(1-one.Chance,t);
                            double points=chance*one.Points/one.Chance-1000*(1-chance);
                            if(points>options[draw][t].Points)options[draw][t]=new Return{Chance=chance,Points=points};
                        }
                    }
                }
                c[cut]++;
            }
            c[draw]--;known[draw]--;
            if(options[draw]!=null&&options[draw][turns-1].Points>0)improvements+=live;
        }
        if(improvements<2*waits.Outs)return null;
        if(swapPair)waits.Reason="七对已有打点，先默听，保留换更容易荣和的单骑机会";
        return options;
    }
    Return ReadyValue(Frame f,int[] c,int[] known,Choice waits,int pool,int turns,int red,HashSet<int> discarded,bool compareDeclaration=false){
        waits.PreferDama=f.Closed&&!f.Riichi[0]&&f.LateDama;
        if(turns<=0||pool==0)return new Return();
        bool furiten=Furiten(c,known,f.Open,waits,discarded);
        bool canDeclare=f.Closed&&(f.Riichi[0]||f.MayDeclare);
        Return[][] upgrades=null;
        if(compareDeclaration&&canDeclare&&!f.Riichi[0]&&!furiten&&waits.Outs>0){
            int minimum=int.MaxValue;
            foreach(int w in waits.Draws){
                c[w]++;minimum=Math.Min(minimum,WinValue(f,c,w,red,false,false,false));c[w]--;
            }
            waits.MinimumDamaRon=minimum;
            if(!waits.PreferDama)upgrades=DamaImprovements(f,c,known,waits,discarded,red,pool,turns);
            waits.PreferDama=waits.PreferDama||KeepDama(f,waits)||upgrades!=null;
        }
        bool declare=canDeclare&&!waits.PreferDama;
        // Each cycle models one own draw and one effective random opponent
        // discard opportunity across the other three seats.
        double pr;
        // For a hand already worth mangan the existing value-hand policy in
        // KeepDama decides the declaration. Price marginal chases separately.
        bool chasing=compareDeclaration&&declare&&!f.Riichi[0]&&f.Riichi.Skip(1).Any(r=>r)&&
            waits.MinimumDamaRon<(f.SeatWind==27?12000:8000);
        Return immediate=ReadyCycle(f,c,known,waits,pool,red,declare,furiten,out pr,chasing);
        double per=immediate.Chance;
        if(upgrades!=null){
            var result=new Return();
            for(int t=0;t<turns;t++){
                var next=immediate;
                next.Add(result,1-per);
                for(int draw=0;draw<34;draw++)if(upgrades[draw]!=null&&upgrades[draw][t].Points>result.Points){
                    double weight=(1-pr)*(4-known[draw])/pool;
                    next.Add(upgrades[draw][t],weight);next.Add(result,-weight);
                }
                result=next;
            }
            return result;
        }
        var value=RepeatCycle(immediate,turns);
        if(chasing){
            // The player recovers their deposit on a win. Against an existing
            // declaration, a nonwinning draw also has to be discarded after riichi.
            double deposit=1000*(1-value.Chance);
            var costs=Enumerable.Range(0,34).Select(id=>new Choice{Tile=id}).ToList();
            AssessDiscards(f,costs);
            double exit=costs.Where(a=>c[a.Tile]>0).Min(a=>a.ExpectedLoss);
            double locked=costs.Where(a=>!waits.Draws.Contains(a.Tile)).Sum(a=>
                Math.Max(0,4-known[a.Tile])*Math.Max(0,a.ExpectedLoss-exit))/pool;
            double cost=deposit+(1-pr)*locked;
            if(!furiten&&waits.MinimumDamaRon>0){
                double damaRon;
                var silent=RepeatCycle(ReadyCycle(f,c,known,waits,pool,red,false,false,out damaRon),turns);
                if(silent.Points>=value.Points-cost){waits.PreferDama=true;return silent;}
            }
            waits.DeclarationCost=cost;
        }
        return value;
    }
    internal double RonBeforeNextDraw(Frame f,int[] retained,Choice cut){
        if(cut.Distance!=0||cut.WinningOuts==0||cut.RonDraws.Count==0)return 0;
        var own=new HashSet<int>(f.Rivers.Concat(f.EarlierDiscards).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        own.Add(Tiles.Base(cut.Tile));
        if(cut.Draws.Any(own.Contains))return 0;
        int[] known=f.Known;
        int pool=known.Sum(n=>Math.Max(0,4-n));
        if(pool==0)return 0;
        int reds=f.Ids.Concat(f.Meld).Count(t=>t>=34)-(cut.Tile>=34?1:0);
        double chance;
        var ron=ReadyCycle(f,retained,known,cut,pool,reds,false,false,out chance,false,true);
        // A win here replaces the remaining forecast and requires the
        // initial discard to pass. This interval contains no self draw.
        return (1-cut.DealInChance)*Math.Max(0,ron.Points-chance*cut.Expected);
    }
    Return ReadyCycle(Frame f,int[] c,int[] known,Choice waits,int pool,int red,bool declare,bool furiten,out double pr,bool priceUra=false,bool ronOnly=false){
        double ron=0,self=0,ronPoints=0,selfPoints=0,lockedRon=0,lockedPoints=0;
        int locked=f.Riichi.Skip(1).Count(r=>r);
        foreach(int w in waits.Draws){
            c[w]++;int copies=Math.Max(0,4-known[w]);
            double t=WinValue(f,c,w,red,true,false,declare),r=furiten?0:WinValue(f,c,w,red,false,false,declare);
            if(priceUra&&pool>1){
                // Marginalize one hidden indicator over the unseen copies,
                // removing the winning draw from that pool.
                var weight=new int[5];
                var all=Tiles.Counts(f.Meld);
                for(int indicator=0;indicator<34;indicator++){
                    int d=Tiles.DoraAfter(indicator);
                    weight[Math.Min(4,c[d]+all[d])]+=Math.Max(0,4-known[indicator]-(indicator==w?1:0));
                }
                double baseSelf=t,baseRon=r;
                for(int extra=1;extra<=4;extra++)if(weight[extra]>0){
                    double share=(double)weight[extra]/(pool-1);
                    t+=share*(WinValue(f,c,w,red+extra,true,false,true)-baseSelf);
                    if(!furiten)r+=share*(WinValue(f,c,w,red+extra,false,false,true)-baseRon);
                }
            }
            c[w]--;if(t>0){self+=copies;selfPoints+=copies*t;}if(r>0){
                double offered=copies/(1+.75*f.Bonus(w));
                if(f.Closed&&waits.Draws.Count==1&&c.Count(n=>n==2)==6){
                    // A seven-pairs tanki competes for other players' spare tiles.
                    // Middle tiles can fit three runs, an end tile one, honors none.
                    offered*=PairOffer(w,known);
                }
                ron+=offered;ronPoints+=offered*r;
                lockedRon+=copies;lockedPoints+=copies*r;
            }
        }
        // A declared opponent discards a nonwinning draw even when it is
        // dora. Only the remaining opponents choose which tile to release.
        double normalShare=(3-locked)/3.0;
        pr=normalShare*ron/pool;
        double income=normalShare*ronPoints/pool;
        for(int seat=0;seat<locked;seat++){
            income+=(1-pr)*lockedPoints/pool;
            pr+=(1-pr)*lockedRon/pool;
        }
        if(ronOnly)return new Return{Chance=pr,Points=income};
        return new Return{Chance=pr+(1-pr)*self/pool,Points=income+(1-pr)*selfPoints/pool};
    }
    static Return RepeatCycle(Return cycle,int turns){
        double chance=1-Math.Pow(1-cycle.Chance,turns);
        return new Return{Chance=chance,Points=cycle.Chance>0?chance*cycle.Points/cycle.Chance:0};
    }
    static int ConcealedReds(Frame f,int initialCut){
        int mask=0;foreach(int id in f.Ids)if(id>=34&&id!=initialCut)mask|=1<<(id-34);
        return mask;
    }
    static bool DropsRed(int cut,int[] remaining,int mask){
        return cut<27&&cut%9==4&&remaining[cut]==0&&(mask&(1<<(cut/9)))!=0;
    }
    // Price a real open-hand advance on a discard. The next wait must
    // survive a legal first discard and still have a scoring route.
    Return CalledWait(Frame f,int[] c,int[] known,int draw,int lo,bool pon,int red,int mask,int pool,HashSet<int> discarded,List<KeyValuePair<int,double>> optional){
        int[] used=pon?new[]{draw,draw}:Enumerable.Range(lo,3).Where(i=>i!=draw).ToArray();
        if(pon?c[draw]<2:used.Any(i=>c[i]==0))return new Return();
        var group=new TileGroup{Called=draw,Ids=used.Concat(new[]{draw}).ToArray()};
        var after=new Frame{SeatWind=f.SeatWind,RoundWind=f.RoundWind,ObservedWall=f.EstimatedWall,
            Indicators=f.Indicators,FullPanel=f.FullPanel,FlashDora=f.FlashDora,
            Meld=f.Meld.Concat(group.Ids).ToArray(),Groups=f.Groups.Concat(new[]{group}).ToList()};
        foreach(int i in used)c[i]--;
        foreach(int i in used)if(i<27&&i%9==4&&c[i]==0)mask&=~(1<<(i/9));
        var best=new Return();
        for(int cut=0;cut<34;cut++)if(c[cut]>0&&!group.Forbids(cut)){
            c[cut]--;
            if(Shanten(c,after.Open)==0){
                var waits=Evaluate13(c,known,after.Open);
                bool added=discarded.Add(cut);
                var value=ForecastWait(after,c,known,waits,pool-1,red-(DropsRed(cut,c,mask)?1:0),discarded,optional,mask);
                if(added)discarded.Remove(cut);
                if(value.Points>best.Points)best=value;
            }
            c[cut]++;
        }
        foreach(int i in used)c[i]++;
        return best;
    }
    // When a surplus single dora is the reason for a high-value forecast,
    // discount just its marginal han until a subsequent draw commits the tile.
    // Actual tenpai, winning payments and independent yaku use full value.
    Return ForecastWait(Frame f,int[] c,int[] known,Choice waits,int pool,int red,HashSet<int> discarded,
                        List<KeyValuePair<int,double>> optional,int redMask){
        var full=ReadyValue(f,c,known,waits,pool,1,red,discarded);
        if(full.Points==0||optional.Count==0)return full;
        double discount=0;
        foreach(var entry in optional){
            int id=entry.Key;
            if(c[id]==0)continue;
            int han=f.Bonus(id)+(id<27&&id%9==4&&(redMask&(1<<(id/9)))!=0?1:0);
            var ordinary=ReadyValue(f,c,known,waits,pool,1,red-han,discarded);
            discount+=(1-entry.Value)*Math.Max(0,full.Points-ordinary.Points);
        }
        full.Points=Math.Max(0,full.Points-discount);
        return full;
    }
    List<KeyValuePair<int,double>> OptionalBonus(Frame f,int[] c,int[] known,int pool,int turns,int mask,int distance){
        var result=new List<KeyValuePair<int,double>>();
        for(int id=0;id<34;id++){
            if(c[id]!=1||f.Bonus(id)==0&&!(id<27&&id%9==4&&(mask&(1<<(id/9)))!=0))continue;
            double keep=Retention(id,c,known,pool,turns);
            if(keep>=1)continue;
            c[id]--;bool spare=Shanten(c,f.Open)==distance;c[id]++;
            if(spare)result.Add(new KeyValuePair<int,double>(id,keep));
        }
        return result;
    }
    Return OneAway(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red,HashSet<int> discarded,int redMask,Return[] horizons=null){
        var result=new Return();if(pool<2||turns<2||a.Outs==0)return result;
        // One effective opponent discard per cycle, split equally by seat.
        // Chi is available only from the preceding seat. Pon is available from all three.
        var optional=OptionalBonus(f,c,known,pool,turns,redMask,a.Distance);
        bool simpleRoute=f.Meld.All(id=>!Outside(Tiles.Base(id)))&&Ends.Sum(id=>c[id])<=1;
        bool exposedThreat=f.OpponentGroups.Where(g=>g.Called>=0).GroupBy(g=>g.Seat).Any(g=>g.Count()>=2);
        bool allowCalls=f.Open<4&&!f.Riichi.Any(v=>v)&&!exposedThreat&&(EstablishedOpenYaku(f,c)||simpleRoute);
        var callSum=new Return();double callRate=0;
        if(allowCalls)foreach(int draw in a.Draws){
            int copies=4-known[draw];known[draw]++;
            var pon=CalledWait(f,c,known,draw,0,true,red,redMask,pool,discarded,optional);
            var previous=pon;
            if(draw<27)for(int lo=Math.Max(draw-draw%9,draw-2);lo<=Math.Min(draw-draw%9+6,draw);lo++){
                var chi=CalledWait(f,c,known,draw,lo,false,red,redMask,pool,discarded,optional);
                if(chi.Points>previous.Points)previous=chi;
            }
            known[draw]--;
            double weight=copies/(3.0*pool*(1+.75*f.Bonus(draw)));
            if(pon.Chance>0){callRate+=2*weight;callSum.Add(pon,2*weight);}
            if(previous.Chance>0){callRate+=weight;callSum.Add(previous,weight);}
        }
        var advances=a.TenpaiDraws??a.Draws;
        int outs=a.TenpaiDraws==null?a.Outs:a.TenpaiOuts;
        foreach(int draw in advances){
            int copies=4-known[draw];known[draw]++;c[draw]++;
            var best=new Return[turns];
            for(int cut=0;cut<34;cut++)if(c[cut]>0&&cut!=draw){
                c[cut]--;
                if(Shanten(c,f.Open)==0){
                    var waits=Evaluate13(c,known,f.Open);
                    bool added=discarded.Add(cut);
                    bool losesRed=DropsRed(cut,c,redMask);
                    int keptRed=red-(losesRed?1:0);
                    var one=ForecastWait(f,c,known,waits,pool-1,keptRed,discarded,optional,redMask);
                    for(int t=1;t<turns&&one.Chance>0;t++){
                        var r=new Return();r.Add(one,(1-Math.Pow(1-one.Chance,t))/one.Chance);
                        if(r.Points>best[t].Points)best[t]=r;
                    }
                    if(added)discarded.Remove(cut);
                }
                c[cut]++;
            }
            c[draw]--;known[draw]--;
            for(int h=horizons==null?turns:2;h<=turns;h++){
                double weight=(1-callRate)*copies/pool;
                for(int left=h-1;left>0;left--){
                    if(h==turns)result.Add(best[left],weight);
                    if(horizons!=null)horizons[h].Add(best[left],weight);
                    weight*=(1-callRate)*(1-(double)outs/pool);
                }
            }
        }
        if(callRate>0){
            // Discard opportunities and our own draw compete for the first advance.
            var cycle=new Return{Chance=callSum.Chance/callRate,Points=callSum.Points/callRate};
            for(int h=horizons==null?turns:2;h<=turns;h++){
                double weight=callRate;
                for(int left=h-1;left>0;left--){
                    var continuation=RepeatCycle(cycle,left);
                    if(h==turns)result.Add(continuation,weight);
                    if(horizons!=null)horizons[h].Add(continuation,weight);
                    weight*=(1-callRate)*(1-(double)outs/pool);
                }
            }
        }
        return result;
    }
    // A narrow one-shanten can widen on a non-advancing draw. Price
    // the first such exchange only, using actual tenpai payments and furiten.
    Return WidenNarrow(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red,HashSet<int> discarded,int mask,Return direct){
        if(a.Distance!=1||a.Outs>12||turns<4||pool<3||f.Riichi.Any(x=>x)||
            (!f.Closed&&!f.Groups.Any(g=>Triplet(g)&&f.HonorHan(Tiles.Base(g.Ids[0]))>0)))return direct;
        var baseline=new Return[turns];var gains=new Return[turns];
        OneAway(f,c,known,a,pool,turns-1,red,discarded,mask,baseline);
        int improved=0;
        for(int draw=0;draw<34;draw++){
            int live=4-known[draw];
            if(live<=0||a.Draws.Contains(draw))continue;
            known[draw]++;c[draw]++;
            var lanes=new List<Choice>();
            for(int cut=0;cut<34;cut++)if(c[cut]>0&&cut!=draw){
                c[cut]--;
                if(!DropsRed(cut,c,mask)&&f.Bonus(cut)<=f.Bonus(draw)&&Shanten(c,f.Open)==1){
                    var next=Evaluate13(c,known,f.Open);
                    if(next.Outs>=a.Outs+(f.Closed?1:3)||
                        f.Closed&&next.Outs==a.Outs&&!next.Draws.SequenceEqual(a.Draws)){
                        next.Tile=cut;lanes.Add(next);
                    }
                }
                c[cut]++;
            }
            var best=(Return[])baseline.Clone();
            foreach(var lane in lanes.OrderByDescending(l=>l.Outs).Take(2)){
                c[lane.Tile]--;bool added=discarded.Add(lane.Tile);
                var values=new Return[turns];
                OneAway(f,c,known,lane,pool-1,turns-1,red,discarded,mask,values);
                if(added)discarded.Remove(lane.Tile);c[lane.Tile]++;
                for(int t=2;t<turns;t++)if(values[t].Points>best[t].Points)best[t]=values[t];
            }
            if(best[turns-1].Points>baseline[turns-1].Points){
                improved+=live;
                for(int t=2;t<turns;t++){
                    gains[t].Add(best[t],(double)live/pool);gains[t].Add(baseline[t],-(double)live/pool);
                }
            }
            known[draw]--;c[draw]--;
        }
        // Upper bound on calls competes with drawing an upgrade.
        double noCall=1-(double)a.Outs/pool,weight=noCall;
        for(int t=turns-1;t>=2;t--){
            direct.Add(gains[t],weight);
            weight*=noCall*Math.Max(0,1-(double)(a.Outs+improved)/pool);
        }
        if(improved>0&&!f.Closed)a.Reason="副露已有役，计入换牌后扩大听牌进张的机会";
        return direct;
    }
    Return WithStandardRoute(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red,HashSet<int> discarded,int redMask,Return direct){
        if(!f.Closed)return WidenNarrow(f,c,known,a,pool,turns,red,discarded,redMask,direct);
        // Five pairs can be closer than the regular hand. On the first draw
        // that advances either route, credit a change of plan only for its
        // incremental value over keeping the pairs.
        if(pool<3||turns<3||f.Open!=0||c.Count(n=>n>=2)!=5||StandardShanten(c,0)!=2)return direct;
        var previous=new Return[turns];var delta=new Return[turns];
        OneAway(f,c,known,a,pool,turns-1,red,discarded,redMask,previous);
        int alternativeCopies=0;
        for(int draw=0;draw<34;draw++){
            int copies=4-known[draw];if(copies<=0||a.Draws.Contains(draw))continue;
            c[draw]++;
            if(StandardShanten(c,0)!=1){c[draw]--;continue;}
            alternativeCopies+=copies;
            known[draw]++;c[draw]--;
            bool added=discarded.Add(draw);
            var best=new Return[turns];
            OneAway(f,c,known,a,pool-1,turns-1,red,discarded,redMask,best);
            if(added)discarded.Remove(draw);
            c[draw]++;
            for(int cut=0;cut<34;cut++)if(cut!=draw&&c[cut]>0){
                c[cut]--;
                if(StandardShanten(c,0)==1){
                    var next=Evaluate13(c,known);
                    bool loses=DropsRed(cut,c,redMask);
                    added=discarded.Add(cut);
                    var values=new Return[turns];
                    OneAway(f,c,known,next,pool-1,turns-1,red-(loses?1:0),discarded,loses?redMask&~(1<<(cut/9)):redMask,values);
                    if(added)discarded.Remove(cut);
                    for(int t=2;t<turns;t++)if(values[t].Points>best[t].Points)best[t]=values[t];
                }
                c[cut]++;
            }
            for(int t=2;t<turns;t++){
                delta[t].Add(best[t],(double)copies/pool);
                delta[t].Add(previous[t],-(double)copies/pool);
            }
            c[draw]--;known[draw]--;
        }
        double blank=1-(double)(a.Outs+alternativeCopies)/pool,priorBlanks=1;
        for(int t=turns-1;t>=2;t--){direct.Add(delta[t],priorBlanks);priorBlanks*=blank;}
        return direct;
    }
    static readonly int[][] SequenceYaku=Enumerable.Range(0,7).Select(i=>new[]{i,i+9,i+18})
        .Concat(Enumerable.Range(0,3).Select(s=>new[]{9*s,9*s+3,9*s+6})).ToArray();
    static bool Triplet(TileGroup g){return g.Ids.All(id=>Tiles.Base(id)==Tiles.Base(g.Ids[0]));}
    static bool HasHonorSet(Frame f,int[] c){
        return Enumerable.Range(27,7).Any(i=>f.HonorHan(i)>0&&c[i]>=3)||
            f.Groups.Any(g=>Triplet(g)&&f.HonorHan(Tiles.Base(g.Ids[0]))>0);
    }
    public bool EstablishedOpenYaku(Frame f,int[] c){
        if(HasHonorSet(f,c))return true;
        var all=(int[])c.Clone();foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        return SuitHan(all,false)>0||Ends.All(i=>all[i]==0);
    }
    // Distance to an ordinary open winning hand with a named yaku. A route
    // requiring a dragon/wind triplet can only reserve copies still available.
    public int OpenYakuDistance(Frame f,int[] c,int[] known,bool requireAnchor=false){
        int honors=requireAnchor?HonorRoutes(c,2):127;
        return OpenYakuDistance(f,c,known,honors);
    }
    static int HonorRoutes(int[] c,int minimum){
        int mask=0;
        for(int i=27;i<34;i++)if(c[i]>=minimum)mask|=1<<(i-27);
        return mask;
    }
    int OpenYakuDistance(Frame f,int[] c,int[] known,int honors){
        int open=f.Open,ordinary=StandardShanten(c,open);
        if(f.Closed||HasHonorSet(f,c))return ordinary;
        int best=13;
        if(open<4)for(int i=27;i<34;i++){
            if(f.HonorHan(i)==0||(honors&(1<<(i-27)))==0)continue;
            int need=3-c[i];if(need>Math.Max(0,4-known[i]))continue;
            int held=c[i];c[i]=0;best=Math.Min(best,need+StandardShanten(c,open+1));c[i]=held;
        }
        if(f.Meld.All(id=>!Outside(Tiles.Base(id)))){
            var simple=(int[])c.Clone();foreach(int id in Ends)simple[id]=0;
            best=Math.Min(best,StandardShanten(simple,open));
        }
        if(f.Groups.All(g=>g.Ids.Any(id=>Outside(Tiles.Base(id)))))
            best=Math.Min(best,StandardShanten(c,open,true));
        for(int suit=0;suit<3;suit++)if(f.Meld.All(id=>Tiles.Base(id)>=27||Tiles.Base(id)/9==suit)){
            var flush=(int[])c.Clone();for(int i=0;i<27;i++)if(i/9!=suit)flush[i]=0;
            best=Math.Min(best,StandardShanten(flush,open));
        }
        if(f.Groups.All(Triplet)){
            var available=Enumerable.Range(0,34).Where(i=>c[i]+Math.Max(0,4-known[i])>=3)
                .OrderByDescending(i=>Math.Min(3,c[i])).ToArray();
            for(int pair=0;pair<34;pair++)if(c[pair]+Math.Max(0,4-known[pair])>=2){
                var sets=available.Where(i=>i!=pair).Take(4-open).ToArray();
                if(sets.Length==4-open)best=Math.Min(best,13-3*open-Math.Min(2,c[pair])-sets.Sum(i=>Math.Min(3,c[i])));
            }
        }
        var exposed=f.Groups.Where(g=>!Triplet(g)).Select(g=>g.Ids.Min(id=>Tiles.Base(id))).ToArray();
        foreach(var pattern in SequenceYaku){
            var missing=pattern.Where(lo=>!exposed.Contains(lo)).ToArray();
            if(open+missing.Length>4)continue;
            var left=(int[])c.Clone();int need=0;bool possible=true;
            foreach(int lo in missing)for(int i=lo;i<lo+3;i++){
                if(left[i]>0)left[i]--;else if(known[i]<4)need++;else possible=false;
            }
            if(possible)best=Math.Min(best,need+StandardShanten(left,open+missing.Length));
        }
        return Math.Max(ordinary,best);
    }
    // A dora earns its full han when used. On a distant route only a pair,
    // triplet or complete sequence can count on keeping it without another draw.
    static double Retention(int id,int[] hand,int[] known,int pool,int turns){
        if(hand[id]>=2)return 1;
        double pair=1-Math.Pow(1-(double)Math.Max(0,4-known[id])/pool,turns);
        if(id>=27)return pair;
        int start=id-id%9;
        double sequence=0;
        for(int lo=Math.Max(start,id-2);lo<=Math.Min(start+6,id);lo++){
            double chance=1;
            for(int t=lo;t<lo+3;t++)if(t!=id&&hand[t]==0)
                chance*=1-Math.Pow(1-(double)Math.Max(0,4-known[t])/pool,turns);
            sequence=Math.Max(sequence,chance);
        }
        return pair+(1-pair)*sequence;
    }
    // Follow a pair improvement, commit its discard, then choose the next
    // tanki with the remaining turns. A third or fourth copy is expendable
    // but cannot count as a second pair of that tile.
    Return[] PairDraws(Frame f,int[] c,int[] known,int pool,int turns,int redMask,HashSet<int> discarded){
        var result=new Return[turns+1];
        if(turns<=0)return result;
        if(c.Count(n=>n>=2)==6){
            var waits=Evaluate13(c,known);
            if(waits.Distance!=0)return result;
            int red=Enumerable.Range(0,3).Count(i=>(redMask&(1<<i))!=0);
            var one=ReadyValue(f,c,known,waits,pool,1,red,discarded);
            for(int h=1;h<=turns;h++)result[h]=RepeatCycle(one,h);
            return result;
        }
        double advances=0;
        for(int draw=0;draw<34;draw++)if(c[draw]==1&&known[draw]<4){
            double rate=(double)(4-known[draw])/pool;
            c[draw]++;known[draw]++;
            var best=new Return[turns];
            for(int cut=0;cut<34;cut++)if(c[cut]>0&&c[cut]!=2){
                c[cut]--;
                if(c.Count(n=>n>0)>=7){
                    bool added=discarded.Add(cut);
                    int mask=DropsRed(cut,c,redMask)?redMask&~(1<<(cut/9)):redMask;
                    var next=PairDraws(f,c,known,pool-1,turns-1,mask,discarded);
                    for(int t=1;t<turns;t++)if(next[t].Points>best[t].Points)best[t]=next[t];
                    if(added)discarded.Remove(cut);
                }
                c[cut]++;
            }
            c[draw]--;known[draw]--;
            advances+=rate;
            for(int t=2;t<=turns;t++)result[t].Add(best[t-1],rate);
        }
        for(int t=2;t<=turns;t++)result[t].Add(result[t-1],1-advances);
        return result;
    }
    Return ComparePairRoutes(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int mask,HashSet<int> discarded,Return ordinary,int cut){
        var best=PairBlockForecast.Compare(f,c,known,a,pool,turns,mask,ordinary,cut);
        if(f.Open==0&&a.Distance==2&&turns>=3&&c.Count(n=>n>=2)==4&&c.Count(n=>n>0)>=7){
            var pairs=PairDraws(f,c,known,pool,turns,mask,discarded)[turns];
            if(pairs.Points+FirstWinCredit(f,pairs.Chance)>best.Points+FirstWinCredit(f,best.Chance)){
                a.HasCallableRoute=false;a.PairForecast=true;return pairs;
            }
        }
        return best;
    }
    static double ProjectedPayment(int han,double bonus,bool dealer){
        int full=(int)bonus;double extra=bonus-full;
        return (1-extra)*Payment(han+full,30,false,dealer)+extra*Payment(han+full+1,30,false,dealer);
    }
    Return OpenDevelopment(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red,int redMask,HashSet<int> discarded,Return ordinary){
        if(f.Closed||HasHonorSet(f,c))return ordinary;
        int legal=OpenYakuDistance(f,c,known);
        a.YakuDistance=legal;
        if(turns<2||pool==0)return ordinary;
        if(legal<1||legal==a.Distance&&a.Distance<=1&&ordinary.Points>0)return ordinary;
        if(legal>=turns)return a.Distance<=1?ordinary:new Return();
        var route=new Choice{Distance=legal};
        for(int id=0;id<34;id++){
            int copies=4-known[id];if(copies<=0)continue;
            known[id]++;c[id]++;
            if(OpenYakuDistance(f,c,known)<legal){route.Outs+=copies;route.Draws.Add(id);}
            c[id]--;known[id]--;
        }
        int outs=route.Outs;
        if(outs==0)return a.Distance<=1?ordinary:new Return();
        if(legal==1){
            var scored=OneAway(f,c,known,route,pool,turns,red,discarded,redMask);
            return a.Distance<=1&&ordinary.Points>scored.Points?ordinary:scored;
        }
        // When a structurally fast hand has locked out riichi and tanyao,
        // count improvements to a scoring shape, including a change of wait.
        // A live pair of value honors can advance on an opponent's discard
        // as well as on a draw. Count one effective discard per cycle.
        int claimable=route.Draws.Where(id=>id>=27&&c[id]==2&&f.HonorHan(id)>0)
            .Sum(id=>Math.Max(0,4-known[id]));
        var progress=new double[legal+2];progress[0]=1;
        for(int t=0;t<turns;t++)for(int j=legal;j>=0;j--){
            double useful=j==0?outs:j==legal?6:Math.Min(14,outs);
            double chanceOfStep=Math.Min(1,useful/Math.Max(1,pool-j));
            if(j==0)chanceOfStep+=(1-chanceOfStep)*claimable/pool;
            double advance=progress[j]*chanceOfStep;
            progress[j]-=advance;progress[j+1]+=advance;
        }
        int fixedBonus=f.Meld.Sum(id=>f.Bonus(id)),han=1;
        var all=(int[])c.Clone();foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        han=Math.Max(han,SuitHan(all,false));
        double kept=0;
        for(int i=0;i<34;i++)if(c[i]>0){
            int bonus=c[i]*f.Bonus(i);
            if(i<27&&i%9==4&&(redMask&(1<<(i/9)))!=0)bonus++;
            if(bonus==0)continue;
            int held=c[i];c[i]=0;int useful=Math.Min(held,Math.Max(0,OpenYakuDistance(f,c,known)-legal));c[i]=held;
            double share=(double)useful/held;
            share*=Retention(i,c,known,pool,turns);
            kept+=bonus*share;
        }
        int low=(int)kept;double part=kept-low;
        double total=(1-part)*Payment(han+fixedBonus+low,30,false,f.SeatWind==27)+part*Payment(han+fixedBonus+low+1,30,false,f.SeatWind==27);
        double chance=progress[legal+1];
        var recovery=new Return{Chance=chance,Points=chance*total};
        return a.Distance<=1&&ordinary.Points>recovery.Points?ordinary:recovery;
    }
    static double DoraConnection(int[] c,int d,int[] known,int pool,int turns){
        if(c[d]>=2)return 1;
        double best=0;
        for(int lo=Math.Max(d-d%9,d-2);lo<=Math.Min(d-d%9+6,d);lo++){
            double way=1;bool connected=false;
            for(int i=lo;i<lo+3;i++)if(i!=d){
                if(c[i]>0)connected=true;
                else way*=1-Math.Pow(1-(double)Math.Max(0,4-known[i])/pool,turns);
            }
            if(connected)best=Math.Max(best,way);
        }
        return best;
    }
    // A surplus tile can still form a two-sided block on a later draw.
    // Weight that option by live neighbors, including dead central tiles.
    static int ConnectingCopies(int cut,int[] remaining,int[] known){
        if(cut>=27)return 0;
        int total=0;
        for(int i=Math.Max(cut-cut%9,cut-1);i<=Math.Min(cut-cut%9+8,cut+1);i++){
            if(i==cut)continue;
            int lo=Math.Min(cut,i)%9;
            total+=Math.Max(0,4-known[i])*(lo>0&&lo<7?2:1);
            if(remaining[i]>0)total+=2;
        }
        if(remaining[cut]>0)total+=Math.Max(0,4-known[cut]);
        return total;
    }
    // Count sets of live tiles that could complete a shortest path. Extra
    // tiles may be discarded later, so these are estimates of future width.
    // Ascending tile order counts each physical combination once.
    void CountImprovements(int[] c,int[] known,int first,int repeated,int depth,double weight,double[] ways){
        for(int tile=first;tile<34;tile++){
            int live=4-known[tile];
            if(live<=0)continue;
            c[tile]++;known[tile]++;
            if(Shanten(c)==3-depth){
                int count=tile==first?repeated+1:1;
                double next=weight*live/count;
                ways[depth]+=next;
                if(depth<4)CountImprovements(c,known,tile,count,depth+1,next,ways);
            }
            c[tile]--;known[tile]--;
        }
    }
    static bool DeepForecast(Frame f,int distance,int turns){
        return distance==3&&turns>6&&f.Open==0&&!f.Riichi.Skip(1).Any(r=>r);
    }
    Return Distant(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int initialCut){
        if(turns<=a.Distance||a.Outs==0)return new Return();
        bool modelThree=DeepForecast(f,a.Distance,turns);
        double third=12,winning=8;
        if(a.Distance==2||modelThree){
            a.NextOuts=(double)TwoDrawWays(c,known,a,f.Open)/a.Outs;
        }
        // Seven pairs has to release a singleton after each improvement.
        // Pooling all four future draws would let it choose that discard in
        // hindsight. Use the committed two-draw estimate on mixed routes.
        bool pairsRoute=modelThree&&6-c.Count(n=>n>=2)+Math.Max(0,7-c.Count(n=>n>0))==a.Distance;
        if(pairsRoute&&StandardShanten(c,0)>a.Distance){
            third=9;winning=3;
        }else if(modelThree&&!pairsRoute){
            var ways=new double[5];
            CountImprovements(c,known,0,0,1,1,ways);
            third=ways[2]>0?3*ways[3]/ways[2]:0;
            winning=ways[3]>0?4*ways[4]/ways[3]:0;
        }
        var p=new double[a.Distance+2];p[0]=1;
        for(int t=0;t<turns;t++)for(int j=a.Distance;j>=0;j--){
            double outs=j==0?a.Outs+(t>0?a.UpgradeOuts:0):j==a.Distance?winning:
                j==1&&(a.Distance==2||modelThree)?a.NextOuts:third;
            double rate=Math.Min(1,outs/Math.Max(1,pool-j));
            double next=p[j]*rate;p[j]-=next;p[j+1]+=next;
        }
        var all=(int[])c.Clone();foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        int han=f.Closed?1:0;han+=SuitHan(all,f.Closed)+Enumerable.Range(27,7).Where(i=>all[i]>=3).Sum(i=>f.HonorHan(i));

        if(Enumerable.Range(0,34).All(i=>!Outside(i)||all[i]==0))han++;
        int legal=f.Closed?a.Distance:OpenYakuDistance(f,c,known);
        double chance=p.Last()*(han==0?.70*Math.Pow(.22,Math.Max(0,legal-a.Distance)):1);
        int scoringHan=Math.Max(1,han);
        double bonus=f.Meld.Sum(id=>f.Bonus(id));
        int mask=ConcealedReds(f,initialCut);
        for(int i=0;i<34;i++)if(c[i]>0){
            int held=c[i]*f.Bonus(i)+(i<27&&i%9==4&&(mask&(1<<(i/9)))!=0?1:0);
            if(held==0)continue;
            double keep=Retention(i,c,known,pool,turns);
            // An interior dora in a live block is already contributing to the
            // distant route. Only discount it as surplus if that support is absent.
            if(i<27&&!Outside(i)&&ShapeLost(i,c,known)>0)keep=1;
            if(!f.Closed&&han==0&&Outside(i)){
                int count=c[i];c[i]=0;
                if(OpenYakuDistance(f,c,known)==legal)keep*=.20;
                c[i]=count;
            }
            bonus+=keep*held;
        }
        bool dealer=f.SeatWind==27;
        double basePoints=ProjectedPayment(scoringHan,bonus,dealer),points=basePoints;
        foreach(int draw in a.Draws.Where(i=>f.Bonus(i)>0))
            points+=(double)(4-known[draw])/a.Outs*(ProjectedPayment(scoringHan,bonus+f.Bonus(draw),dealer)-basePoints);
        for(int d=0;d<27;d++)if(f.Bonus(d)>0&&!a.Draws.Contains(d)&&known[d]<4){
            double pick=1-Math.Pow(1-(double)(4-known[d])/pool,turns);
            points+=pick*DoraConnection(c,d,known,pool,turns)*
                (ProjectedPayment(scoringHan,bonus+f.Bonus(d),dealer)-basePoints);
        }
        for(int i=27;i<34;i++)if(c[i]>0&&c[i]<3&&f.HonorHan(i)>0&&4-known[i]>=3-c[i]){
            // A singleton must first be paired on our own draw. Only then
            // can the remaining copies be claimed on an opponent's discard.
            int live=4-known[i];
            double pick=1-Math.Pow(1-(double)live/pool,3*turns);
            if(c[i]==1){
                pick=0;double miss=1,first=(double)live/pool;
                for(int t=1;t<turns;t++){
                    pick+=miss*first*(1-Math.Pow(1-(double)(live-1)/(pool-1),3*(turns-t)));
                    miss*=1-first;
                }
            }
            // Calling the third copy gives up riichi. Only a self-drawn
            // triplet can earn both that han and the closed route's riichi.
            double closedGain=ProjectedPayment(scoringHan+f.HonorHan(i),bonus,dealer)-basePoints;
            double openGain=f.Closed?Math.Max(0,ProjectedPayment(scoringHan-1+f.HonorHan(i),bonus,dealer)-basePoints):closedGain;
            points+=pick*(closedGain+2*openGain)/3;
        }
        int outside=Ends.Sum(i=>c[i]);
        if(a.Distance==2&&outside>0&&outside<=a.Distance&&f.Meld.All(id=>!Outside(Tiles.Base(id)))){
            var simple=(int[])c.Clone();foreach(int i in Ends)simple[i]=0;
            var route=Evaluate13(simple,known,f.Open);
            if(route.Distance==a.Distance){
                double share=(double)route.Draws.Where(i=>!Outside(i)&&a.Draws.Contains(i)).Sum(i=>4-known[i])/a.Outs;
                if(a.Distance==2&&a.NextOuts>0){
                    // After the first advance discard an outside tile. Count
                    // simple second draws that actually reach all-simple tenpai.
                    int paths=0;
                    foreach(int draw in route.Draws.Where(i=>!Outside(i)&&a.Draws.Contains(i))){
                        int copies=4-known[draw];simple[draw]++;known[draw]++;
                        paths+=copies*Evaluate13(simple,known,f.Open).Draws.Where(i=>!Outside(i)).Sum(i=>4-known[i]);
                        simple[draw]--;known[draw]--;
                    }
                    share=Math.Min(1,paths/(a.Outs*a.NextOuts));
                }
                double keptBonus=Math.Max(0,bonus-Ends.Where(i=>c[i]>0).Sum(i=>Retention(i,c,known,pool,turns)*c[i]*f.Bonus(i)));
                double tanyao=ProjectedPayment(han+1,keptBonus,dealer);
                points+=Math.Max(0,tanyao-points)*share;
            }
        }
        return new Return{Chance=chance,Points=chance*points};
    }
    internal static int ForecastTurns(Frame f,int distance){
        int remaining=f.ObservedWall>=0?Math.Max(0,(f.ObservedWall+(f.Waiting?3:0))/4):Math.Max(0,(73-f.RiverIds.Length-f.ExposedIds.Length/3-f.Open)/4);
        return Math.Min(f.Closed&&distance>=3?12:6,remaining);
    }
    // A quicker win also avoids a possible payment on another player's tsumo.
    // Budget half a mangan tsumo share, tapered away in the last four draws.
    static double FirstWinCredit(Frame f,double chance){
        if(f.SeatWind<27)return 0;
        return chance*(f.SeatWind==27?2000:1000)*Math.Min(1,Math.Max(0,f.EstimatedWall)/16.0);
    }
    int DrawCredit(Frame f,int[] c,Choice a,int[] known,int pool,int turns,double winChance){
        if(!f.NearDraw)return 0;
        int wall=f.EstimatedWall;
        if(wall==0&&!f.LastDiscard(known)&&!f.Waiting)return 0;
        double ready=0;
        if(a.Distance==0){
            bool legal=a.Outs>0;
            if(!legal){
                var exposed=Tiles.Counts(f.Meld);
                for(int id=0;id<34&&!legal;id++)if(c[id]+exposed[id]<4){
                    c[id]++;legal=Shanten(c,f.Open)<0;c[id]--;
                }
            }
            ready=legal?1:0;
        }else if(turns>=a.Distance&&pool>0&&a.Outs>0){
            // Estimate reaching tenpai by the draw, before pricing ron or tsumo.
            var progress=new double[a.Distance+1];progress[0]=1;
            for(int t=0;t<turns;t++)for(int step=a.Distance-1;step>=0;step--){
                double outs=step==0?a.Outs:step==1&&a.NextOuts>0?a.NextOuts:12;
                double advance=progress[step]*Math.Min(1,outs/Math.Max(1,pool-step));
                progress[step]-=advance;progress[step+1]+=advance;
            }
            ready=progress[a.Distance];
        }
        // Interpolate the late-round settlement objective. A win ends the hand.
        double settlement=Math.Pow(1-wall/20.0,2);
        return (int)Math.Round(2500*settlement*Math.Max(0,ready-winChance));
    }
    void Estimate(Frame f,List<Choice> choices,int? forecast){
        int[] known=f.Known,c=Tiles.Counts(f.Ids);int pool=known.Sum(n=>Math.Max(0,4-n));
        bool lastDiscard=f.LastDiscard(known);
        var discarded=new HashSet<int>(f.EarlierDiscards.Concat(f.Rivers).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        int nearest=choices.Min(a=>a.Distance);
        int turns=lastDiscard?0:forecast??ForecastTurns(f,nearest);
        foreach(var a in choices){
            int cut=Tiles.Base(a.Tile);c[cut]--;bool added=discarded.Add(cut);
            ClassifyWaits(f,c,known,a,discarded);
            ClassifyOpenAdvances(f,c,known,a);
            int red=f.Ids.Concat(f.Meld).Count(i=>i>=34)-(a.Tile>=34?1:0);
            if(a.Distance==nearest&&(nearest==2&&turns>2||DeepForecast(f,nearest,turns)))
                a.UpgradeOuts=UpgradeAfterMiss(f,c,known,a,pool,ConcealedReds(f,a.Tile));
            var r=pool==0?new Return():a.Distance==0?ReadyValue(f,c,known,a,pool,turns,red,discarded,true):
                a.Distance==1?OneAway(f,c,known,a,pool,turns,red,discarded,ConcealedReds(f,a.Tile)):Distant(f,c,known,a,pool,turns,a.Tile);
            if(a.Distance==1)r=WithStandardRoute(f,c,known,a,pool,turns,red,discarded,ConcealedReds(f,a.Tile),r);
            r=OpenDevelopment(f,c,known,a,pool,turns,red,ConcealedReds(f,a.Tile),discarded,r);
            // The deeper forecast already counts the suited connections
            // and potential pairs lost by cutting this tile.
            if(f.Closed&&a.Distance>=2&&r.Chance>0&&!DeepForecast(f,a.Distance,turns)){
                double option=(double)ConnectingCopies(cut,c,known)/Math.Max(1,pool);
                if(cut>=27&&f.HonorHan(cut)>0)option+=(double)Math.Max(0,4-known[cut])*f.HonorHan(cut)/pool;
                double keep=Math.Max(.80,1-option*.65);
                r.Points*=keep;r.Chance*=keep;
            }
            r=ComparePairRoutes(f,c,known,a,pool,turns,ConcealedReds(f,a.Tile),discarded,r,a.Tile);
            a.DrawTenpaiCredit=DrawCredit(f,c,a,known,pool,turns,r.Chance);
            if(added)discarded.Remove(cut);c[cut]++;
            a.FirstWinCredit=FirstWinCredit(f,r.Chance);a.WinChance=r.Chance;a.Expected=r.Points;a.WinPoints=r.Chance>0?r.Points/r.Chance:0;
        }
    }
    public double WaitExpectation(Frame f,bool replacement=false){return WaitExpectation(f,replacement,null);}
    internal double WaitExpectation(Frame f,bool replacement,int? forecast){
        var known=f.Known;var c=Tiles.Counts(f.Ids);int pool=known.Sum(n=>Math.Max(0,4-n));
        if(pool==0)return 0;
        int red=f.Ids.Concat(f.Meld).Count(id=>id>=34);var a=Evaluate13(c,known,f.Open);
        int turns=forecast??ForecastTurns(f,a.Distance);
        var discards=new HashSet<int>(f.EarlierDiscards.Concat(f.Rivers).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        if(a.Distance==0){
            var readyValue=ReadyValue(f,c,known,a,pool,turns,red,discards,true);
            double ordinary=readyValue.Points+FirstWinCredit(f,readyValue.Chance)-a.DeclarationCost+DrawCredit(f,c,a,known,pool,turns,readyValue.Chance);
            if(!replacement)return ordinary;
            double points=0;int winners=0;
            foreach(int tile in a.Draws){
                c[tile]++;int value=WinValue(f,c,tile,red,true,true,f.Riichi[0]);c[tile]--;
                if(value<=0)continue;
                int copies=Math.Max(0,4-known[tile]);winners+=copies;points+=(double)copies*value/pool;
            }
            return points+FirstWinCredit(f,(double)winners/pool)+(1.0-(double)winners/pool)*ordinary;
        }
        if(replacement)turns++;
        if(a.Distance==1){
            int mask=ConcealedReds(f,-1);
            var direct=OneAway(f,c,known,a,pool,turns,red,discards,mask);
            var result=WithStandardRoute(f,c,known,a,pool,turns,red,discards,mask,direct);
            result=OpenDevelopment(f,c,known,a,pool,turns,red,mask,discards,result);
            result=PairBlockForecast.Compare(f,c,known,a,pool,turns,mask,result,-1);
            return result.Points+FirstWinCredit(f,result.Chance)+DrawCredit(f,c,a,known,pool,turns,result.Chance);
        }
        if(a.Distance==2&&turns>2||DeepForecast(f,a.Distance,turns))
            a.UpgradeOuts=UpgradeAfterMiss(f,c,known,a,pool,ConcealedReds(f,-1));
        var distant=OpenDevelopment(f,c,known,a,pool,turns,red,ConcealedReds(f,-1),discards,Distant(f,c,known,a,pool,turns,-1));
        distant=ComparePairRoutes(f,c,known,a,pool,turns,ConcealedReds(f,-1),discards,distant,-1);
        return distant.Points+FirstWinCredit(f,distant.Chance)+DrawCredit(f,c,a,known,pool,turns,distant.Chance);
    }
}
}
