using System;
using System.Collections.Generic;
using System.Linq;

namespace RiichiDesk {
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
                          int baseHan,int bonus,bool closed,bool tsumo,int seatWind,int outsideHan,ref int best){
        int i=Array.FindIndex(c,n=>n>0);
        if(i<0){
            if(waitFu<0)return; // the winning tile must belong to one concealed group or the pair
            int han=baseHan+(sets==4?2:0)+(concealedTriplets>=3?2:0);
            if(sets<4)han+=outsideHan;
            for(int k=0;k<7;k++)if(seq[k]>0&&seq[9+k]>0&&seq[18+k]>0){han+=closed?2:1;break;}
            for(int k=0;k<27;k+=9)if(seq[k]>0&&seq[k+3]>0&&seq[k+6]>0){han+=closed?2:1;break;}
            if(closed&&seq.Any(n=>n>=2))han++;
            bool pinfu=closed&&sets==0&&pair<27&&waitFu==0;
            if(pinfu)han++;
            int rounded=pinfu?(tsumo?20:30):Math.Max(30,10*((fu+waitFu+(tsumo?2:closed?10:0)+(pair>=31||pair==seatWind?2:0)+9)/10));
            if(han>0)best=Math.Max(best,Payment(han+bonus,rounded,tsumo,seatWind==27));
            return;
        }
        if(c[i]>=3){
            c[i]-=3;
            int tripletFu=Outside(i)?4:2,han=baseHan+(i>=31||i==seatWind?1:0),outside=Outside(i)?outsideHan:0;
            ScoreSets(c,seq,sets+1,concealedTriplets+1,fu+2*tripletFu,pair,last,waitFu,han,bonus,closed,tsumo,seatWind,outside,ref best);
            if(i==last&&waitFu<0)
                ScoreSets(c,seq,sets+1,concealedTriplets+(tsumo?1:0),fu+tripletFu*(tsumo?2:1),pair,last,0,han,bonus,closed,tsumo,seatWind,outside,ref best);
            c[i]+=3;
        }
        if(i<27&&i%9<=6&&c[i+1]>0&&c[i+2]>0){
            c[i]--;c[i+1]--;c[i+2]--;seq[i]++;
            int outside=i%9==0||i%9==6?outsideHan:0;
            ScoreSets(c,seq,sets,concealedTriplets,fu,pair,last,waitFu,baseHan,bonus,closed,tsumo,seatWind,outside,ref best);
            if(waitFu<0&&last>=i&&last<=i+2){
                bool narrow=last==i+1||i%9==0&&last==i+2||i%9==6&&last==i;
                ScoreSets(c,seq,sets,concealedTriplets,fu,pair,last,narrow?2:0,baseHan,bonus,closed,tsumo,seatWind,outside,ref best);
            }
            c[i]++;c[i+1]++;c[i+2]++;seq[i]--;
        }
    }
    static int WinValue(Frame f,int[] c,int last,int red,bool tsumo,bool replacement=false,bool riichi=true){
        int[] all=(int[])c.Clone();
        foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        bool closed=f.Closed;
        if(closed&&Ends.All(i=>c[i]>0)&&Ends.Sum(i=>c[i])==14)return Payment(13,30,tsumo,f.SeatWind==27);
        int yaku=(replacement?1:0)+(closed&&tsumo?1:0)+(closed&&riichi?1:0)+SuitHan(all,closed)+(Enumerable.Range(0,34).All(i=>all[i]==0||!Outside(i))?1:0);
        int bonus=red;
        for(int i=0;i<34;i++)if(all[i]>0)bonus+=all[i]*f.Bonus(i);
        int best=closed&&c.Count(n=>n==2)==7?Payment(yaku+2+bonus,25,tsumo,f.SeatWind==27):0;
        int sets=0,concealed=0,fu=20;var seq=new int[27];
        foreach(var group in f.Groups){
            int id=Tiles.Base(group.Ids[0]);
            if(group.Ids.Any(v=>Tiles.Base(v)!=id)){seq[group.Ids.Min(v=>Tiles.Base(v))]++;continue;}
            sets++;if(id>=31||id==f.SeatWind)yaku++;
            if(group.Called<0)concealed++;
            fu+=(Outside(id)?4:2)*(group.Ids.Length==4?4:1)*(group.Called<0?2:1);
        }
        int outsideHan=0;
        if(f.Groups.All(g=>g.Ids.Any(id=>Outside(Tiles.Base(id)))))
            outsideHan=(all.Skip(27).Any(n=>n>0)?1:2)+(closed?1:0);
        for(int i=0;i<34;i++)if(c[i]>=2){
            c[i]-=2;
            // The yaku gate is checked independently before adding bonus han.
            int outside=Outside(i)?outsideHan:0;
            ScoreSets(c,seq,sets,concealed,fu,i,last,-1,yaku,bonus,closed,tsumo,f.SeatWind,outside,ref best);
            if(i==last)ScoreSets(c,seq,sets,concealed,fu,i,last,2,yaku,bonus,closed,tsumo,f.SeatWind,outside,ref best);
            c[i]+=2;
        }
        return best;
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
    Return ReadyValue(Frame f,int[] c,int[] known,Choice waits,int pool,int turns,int red,HashSet<int> discarded,bool compareDeclaration=false){
        if(turns<=0||pool==0)return new Return();
        bool furiten=waits.Draws.Any(discarded.Contains);double ron=0,self=0,ronPoints=0,selfPoints=0;
        if(!furiten)foreach(int id in discarded.Where(d=>known[d]>=4&&c[d]<4)){
            c[id]++;furiten=Shanten(c,f.Open)<0;c[id]--;if(furiten)break;
        }
        bool canDeclare=f.Closed&&(f.Riichi[0]||f.MayDeclare);
        if(compareDeclaration&&canDeclare&&!f.Riichi[0]&&!furiten&&waits.Outs>0){
            int minimum=int.MaxValue;
            foreach(int w in waits.Draws){
                c[w]++;minimum=Math.Min(minimum,WinValue(f,c,w,red,false,false,false));c[w]--;
            }
            waits.MinimumDamaRon=minimum;
            waits.PreferDama=KeepDama(f,waits);
        }
        bool declare=canDeclare&&!waits.PreferDama;
        foreach(int w in waits.Draws){
            c[w]++;int copies=Math.Max(0,4-known[w]);
            int t=WinValue(f,c,w,red,true,false,declare),r=furiten?0:WinValue(f,c,w,red,false,false,declare);
            c[w]--;if(t>0){self+=copies;selfPoints+=copies*t;}if(r>0){ron+=copies;ronPoints+=copies*r;}
        }
        // Each cycle models one own draw and one effective random opponent
        // discard opportunity across the other three seats.
        double pr=ron/pool,per=pr+(1-pr)*self/pool;
        double chance=1-Math.Pow(1-per,turns);
        return new Return{Chance=chance,Points=per>0?chance*(ronPoints+(1-pr)*selfPoints)/(pool*per):0};
    }
    Return OneAway(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red,HashSet<int> discarded,int initialCut){
        var result=new Return();if(pool<2||turns<2||a.Outs==0)return result;
        foreach(int draw in a.Draws){
            int copies=4-known[draw];known[draw]++;c[draw]++;
            var best=new Return[turns];
            for(int cut=0;cut<34;cut++)if(c[cut]>0&&cut!=draw){
                c[cut]--;
                if(Shanten(c,f.Open)==0){
                    var waits=Evaluate13(c,known,f.Open);
                    bool added=discarded.Add(cut);
                    bool losesRed=cut<27&&cut%9==4&&c[cut]==0&&f.Ids.Count(id=>id>=34&&Tiles.Base(id)==cut)>(initialCut>=34&&Tiles.Base(initialCut)==cut?1:0);
                    int keptRed=red-(losesRed?1:0);
                    var one=ReadyValue(f,c,known,waits,pool-1,1,keptRed,discarded);
                    for(int t=1;t<turns&&one.Chance>0;t++){
                        var r=new Return();r.Add(one,(1-Math.Pow(1-one.Chance,t))/one.Chance);
                        if(r.Points>best[t].Points)best[t]=r;
                    }
                    if(added)discarded.Remove(cut);
                }
                c[cut]++;
            }
            c[draw]--;known[draw]--;
            for(int miss=0;miss<turns-1;miss++)result.Add(best[turns-1-miss],Math.Pow(1-(double)a.Outs/pool,miss)*copies/pool);
        }
        return result;
    }
    Return Distant(Frame f,int[] c,int[] known,Choice a,int pool,int turns,int red){
        if(turns<=a.Distance||a.Outs==0)return new Return();
        if(a.Distance==2){
            // Weight each surviving one-shanten shape by the remaining copies
            // of its improving draw. The later winning wait is still estimated.
            a.NextOuts=(double)TwoDrawWays(c,known,a,f.Open)/a.Outs;
        }
        var p=new double[a.Distance+2];p[0]=1;
        for(int t=0;t<turns;t++)for(int j=a.Distance;j>=0;j--){
            double outs=j==0?a.Outs:j==a.Distance?8:a.Distance==2?a.NextOuts:12;
            double rate=Math.Min(1,outs/Math.Max(1,pool-j));
            double next=p[j]*rate;p[j]-=next;p[j+1]+=next;
        }
        var all=(int[])c.Clone();foreach(int id in f.Meld)all[Tiles.Base(id)]++;
        int han=f.Closed?1:0;han+=SuitHan(all,f.Closed)+Enumerable.Range(31,3).Count(i=>all[i]>=3);
        if(f.SeatWind>=27&&all[f.SeatWind]>=3)han++;
        if(Enumerable.Range(0,34).All(i=>!Outside(i)||all[i]==0))han++;
        // Unresolved open yaku are discounted until the future shape is known.
        double chance=p.Last()*(han==0?.35:1);
        int bonus=red;for(int i=0;i<34;i++)bonus+=all[i]*f.Bonus(i);
        return new Return{Chance=chance,Points=chance*Payment(Math.Max(1,han)+bonus,30,false,f.SeatWind==27)};
    }
    void Estimate(Frame f,List<Choice> choices){
        int[] known=f.Known,c=Tiles.Counts(f.Ids);int pool=known.Sum(n=>Math.Max(0,4-n));
        int turns=Math.Min(6,Math.Max(0,(73-f.RiverIds.Length-f.ExposedIds.Length/3-f.Open)/4));
        bool lastDiscard=f.LastDiscard(known);
        if(lastDiscard)turns=0;
        var discarded=new HashSet<int>(f.EarlierDiscards.Concat(f.Rivers).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        foreach(var a in choices){
            int cut=Tiles.Base(a.Tile);c[cut]--;bool added=discarded.Add(cut);
            int red=f.Ids.Concat(f.Meld).Count(i=>i>=34)-(a.Tile>=34?1:0);
            var r=pool==0?new Return():a.Distance==0?ReadyValue(f,c,known,a,pool,turns,red,discarded,true):
                a.Distance==1?OneAway(f,c,known,a,pool,turns,red,discarded,a.Tile):Distant(f,c,known,a,pool,turns,red);
            // Keeping tenpai instead of noten swings at least 2500 points
            // conditional on an exhaustive draw, even if the waits are dead.
            if(lastDiscard&&a.Distance==0){
                var own=Tiles.Counts(f.Meld);
                bool legal=a.Outs>0;
                for(int i=0;i<34&&!legal;i++)if(own[i]+c[i]<4){
                    c[i]++;legal=Shanten(c,f.Open)<0;c[i]--;
                }
                if(legal)a.DrawTenpaiCredit=2500;
            }
            if(added)discarded.Remove(cut);c[cut]++;
            a.WinChance=r.Chance;a.Expected=r.Points;a.WinPoints=r.Chance>0?r.Points/r.Chance:0;
        }
    }
    public double WaitExpectation(Frame f,bool replacement=false){
        var known=f.Known;var c=Tiles.Counts(f.Ids);int pool=known.Sum(n=>Math.Max(0,4-n));
        if(pool==0)return 0;
        int turns=Math.Min(6,Math.Max(0,(73-f.RiverIds.Length-f.ExposedIds.Length/3-f.Open)/4));
        int red=f.Ids.Concat(f.Meld).Count(id=>id>=34);var a=Evaluate13(c,known,f.Open);
        var discards=new HashSet<int>(f.EarlierDiscards.Concat(f.Rivers).Where(t=>t.Seat==0).Select(t=>Tiles.Base(t.Id)));
        if(a.Distance==0){
            double ordinary=ReadyValue(f,c,known,a,pool,turns,red,discards,true).Points;
            if(!replacement)return ordinary;
            double points=0;int winners=0;
            foreach(int tile in a.Draws){
                c[tile]++;int value=WinValue(f,c,tile,red,true,true,f.Riichi[0]);c[tile]--;
                if(value<=0)continue;
                int copies=Math.Max(0,4-known[tile]);winners+=copies;points+=(double)copies*value/pool;
            }
            return points+(1.0-(double)winners/pool)*ordinary;
        }
        if(replacement)turns++;
        if(a.Distance==1)return OneAway(f,c,known,a,pool,turns,red,discards,-1).Points;
        return Distant(f,c,known,a,pool,turns,red).Points;
    }
}
}
