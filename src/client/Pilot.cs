using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;

namespace RiichiDesk {
public class CallLine {
    public int A,B,Called,Distance,Value,Outs;
    public int FirstCut=-1;
    public double Expected;
    public bool UnclearYaku;
    public bool WeakChi;
    public bool BreaksRun;
    public bool Matches(int a,int b){return (A==a&&B==b)||(A==b&&B==a);}
}
public class Move {
    public Command Kind;public Rectangle Area;public string State;public int Index=-1;
    public bool Retry;
    public string Key {get{return Kind+"|"+Index+"|"+State;}}
}
public class TablePilot {
    readonly Strategy strategy;
    readonly Dictionary<string,List<CallLine>> callCache=new Dictionary<string,List<CallLine>>();
    Frame beforeCall,riichiHand,lastWaiting,orphanOpening;
    List<RiverTile> previousRiver;int offered=-1,observedOpen;DateTime offerSeen;
    List<CallLine> lines=new List<CallLine>();
    string cachedChoices="";List<Choice> ranked=new List<Choice>();
    bool tableSeen,discardLocked,declared,won;
    bool autoWinSent,autoWinConfirmed;
    int[] previousAutoHand;
    public string AutoWinStatus {get{return autoWinConfirmed?"自动和牌已亮起":autoWinSent?"请确认左侧「和」已亮起":"";}}
    void ResetAutoWin(){autoWinSent=autoWinConfirmed=false;previousAutoHand=null;}
    static bool EarlyTable(Frame f){
        return f.Valid&&!f.Replay&&f.Open==0&&f.EstimatedWall>=62&&f.EstimatedWall<=70
            &&f.Rivers.Count+f.PastRiver.Length<=7;
    }
    string chosenPair="";DateTime pairRetryAt;bool pairRetried;int pairObservations;
    string passedReachHand="";
    int[] lastHand=new int[0],commitHand=new int[0];
    DateTime resultTime;
    int[] resultColors;
    int waitFrames,settling;string waitingKey="",lastSent="",stableKey="";int stable;Rectangle stableArea;
    DateTime pendingUntil;Rectangle pendingBounds;
    Move lastOffer;string offerLayout;DateTime retryAfter;bool retried;int missingOfferFrames;
    public string Hint {get;private set;}
    public bool NeedsManual {get{return lastOffer!=null&&retried;}}
    public TablePilot(Strategy s){strategy=s;}
    public void Reset(){ResetAutoWin();orphanOpening=null;beforeCall=null;riichiHand=null;declared=false;won=false;tableSeen=false;discardLocked=false;chosenPair="";
        passedReachHand="";lastHand=commitHand=new int[0];resultColors=null;lastWaiting=null;previousRiver=null;offered=-1;observedOpen=0;lastOffer=null;
        waitFrames=stable=settling=0;stableKey=lastSent=cachedChoices=waitingKey="";lines=new List<CallLine>();callCache.Clear();Hint="";}
    public void Moved(){stableKey=chosenPair=passedReachHand="";stable=0;beforeCall=riichiHand=lastWaiting=null;previousRiver=null;offered=-1;lastOffer=null;}
    void ProjectOrphans(Frame f){
        if(orphanOpening==null||!f.Valid||f.Replay)return;
        bool same=f.Open==0&&f.SeatWind==orphanOpening.SeatWind&&f.RoundWind==orphanOpening.RoundWind&&
            !orphanOpening.Ids.Where(id=>!Simple(Tiles.Base(id))).Except(f.Ids).Any()&&
            (f.Signature==orphanOpening.Signature||!Strategy.NineTerminalsOpening(f));
        if(!same)orphanOpening=null;
        f.KokushiRoute=same;
    }
    public void Observe(Frame f){
        if(f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||h.Kind==Command.Ended))ResetAutoWin();
        else if(f.Valid&&!f.Replay){
            var hand=Tiles.Counts(f.Ids.Concat(f.Meld));
            // A new deal can arrive without an observed result dialog, including a repeat deal.
            if(previousAutoHand!=null&&EarlyTable(f)&&hand.Zip(previousAutoHand,(a,b)=>Math.Max(0,a-b)).Sum()>=5)
                ResetAutoWin();
            previousAutoHand=hand;
        }
        if(chosenPair!="")pairObservations++;
        ProjectOrphans(f);
        if(f.Valid&&(f.Waiting||passedReachHand!=f.Signature))passedReachHand="";
        if(lastOffer!=null){
            if(f.Buttons.Any(h=>h.Kind==lastOffer.Kind))missingOfferFrames=0;else missingOfferFrames++;
            if(f.Valid&&f.Signature!=lastOffer.State||missingOfferFrames>=3||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish)){
                lastOffer=null;
            }
        }
        if(f.Valid&&!f.Replay){
            if(f.Open!=observedOpen){chosenPair="";discardLocked=false;lastSent="";}observedOpen=f.Open;
            if(beforeCall!=null&&!f.Waiting&&f.Open==beforeCall.Open){beforeCall=null;chosenPair="";}
            if(f.Waiting)lastWaiting=f;
            bool call=f.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Kan);
            var added=previousRiver==null?new List<RiverTile>():f.Rivers.Where(t=>t.Seat!=0&&!previousRiver.Any(old=>old.Id==t.Id&&RiverLedger.SamePlace(old,t))).ToList();
            var marked=f.Rivers.Where(t=>t.Seat!=0&&t.Highlighted).ToList();
            if(call&&marked.Count==1){offered=marked[0].Id;offerSeen=DateTime.UtcNow;}
            else if(added.Count==1){offered=added[0].Id;offerSeen=DateTime.UtcNow;}
            else if(!f.Waiting||added.Count>1||(!call&&(DateTime.UtcNow-offerSeen).TotalSeconds>1.5))offered=-1;
            previousRiver=f.Rivers;
        }
        if(f.Valid&&!f.Replay){tableSeen=true;lastHand=Tiles.Counts(f.Ids);}
        if(DateTime.UtcNow>pendingUntil)beforeCall=null;
        if(riichiHand!=null&&f.Valid&&f.Waiting){riichiHand=null;}
        if(f.Valid&&f.Waiting&&!f.Replay){
            waitFrames=waitingKey==f.Signature?waitFrames+1:1;waitingKey=f.Signature;
            if(waitFrames>=2){
                discardLocked=false;if(lastSent.StartsWith("Discard|"))lastSent="";
                if((declared||won)&&commitHand.Length==34&&lastHand.Zip(commitHand,(a,b)=>Math.Max(0,a-b)).Sum()>=4){
                    won=declared=false;beforeCall=riichiHand=null;
                }
            }
        }else waitFrames=0;
        if(f.Buttons.Count==0){if(++settling>=2&&!lastSent.StartsWith("Discard|")){lastSent="";resultColors=null;}}else settling=0;
    }
    public Frame Repair(Bitmap b,Vision vision,Frame f){
        if(f.Replay)return f;
        var prior=beforeCall??lastWaiting;
        if(prior==null||f.Valid)return f;
        if(beforeCall==null&&f.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon)){
            var checkedHand=vision.RepairAfterCall(b,prior,prior.Row.Count);
            if(checkedHand.Valid&&checkedHand.Waiting&&checkedHand.Ids.SequenceEqual(prior.Ids)&&checkedHand.Meld.SequenceEqual(prior.Meld))
                return WithTable(checkedHand,f);
        }
        if(prior.Open>=4)return f;
        if(beforeCall!=null&&(DateTime.UtcNow>pendingUntil||b.Size!=pendingBounds.Size))return f;
        if(beforeCall==null&&f.Row.Count>prior.Row.Count-2)return f;
        foreach(int wanted in new[]{prior.Row.Count-2,prior.Row.Count-3}){
            if(wanted<1)continue;
            var repaired=vision.RepairAfterCall(b,prior,wanted);
            if(!repaired.Valid||repaired.Open!=prior.Open+1)continue;
            return WithTable(repaired,f);
        }
        return f;
    }
    static Frame WithTable(Frame repaired,Frame f){
        repaired.Table=f.Table;repaired.Buttons=f.Buttons;repaired.Rivers=f.Rivers;repaired.OpponentGroups=f.OpponentGroups;repaired.Riichi=f.Riichi;
        repaired.PassedAfterRiichi=f.PassedAfterRiichi;repaired.PastRiver=f.PastRiver;repaired.EarlierDiscards=f.EarlierDiscards;
        repaired.UnreadRiverPlaces=f.UnreadRiverPlaces;
        repaired.ObservedWall=f.ObservedWall;repaired.SeatWind=f.SeatWind;repaired.RoundWind=f.RoundWind;repaired.Indicators=f.Indicators;repaired.FullPanel=f.FullPanel;repaired.FlashDora=f.FlashDora;repaired.PossiblePrompt=f.PossiblePrompt;return repaired;
    }
    static bool Simple(int i){return i<27&&i%9!=0&&i%9!=8;}
    int Incoming(Frame f){
        var marked=f.Rivers.Where(t=>t.Seat!=0&&t.Highlighted).ToList();
        int seen=marked.Count==1?marked[0].Id:offered;
        if(f.Waiting&&f.Buttons.Any(h=>h.Kind==Command.Pon)&&f.Buttons.Any(h=>h.Kind==Command.Kan)){
            int[] counts=Tiles.Counts(f.Ids);
            var triples=Enumerable.Range(0,34).Where(i=>counts[i]==3).ToArray();
            if(triples.Contains(seen))return seen;
            return triples.Length==1?triples[0]:-1;
        }
        return seen;
    }
    List<CallLine> Calls(Frame f,Command kind,int incoming){
        var offeredDiscard=f.Rivers.FirstOrDefault(t=>t.Highlighted&&t.Seat!=0&&t.Id==incoming);
        bool declaration=offeredDiscard!=null&&offeredDiscard.RiichiOffer;
        if(declaration&&!f.Riichi[offeredDiscard.Seat])f=f.WithPendingRiichi(offeredDiscard.Seat);
        string key=f.AnalysisKey+"|"+incoming+"|"+kind+"|"+(offeredDiscard==null?-1:offeredDiscard.Seat)+"|"+declaration;List<CallLine> cached;
        if(callCache.TryGetValue(key,out cached))return cached;
        int[] c=Tiles.Counts(f.Ids),known=f.Known;
        int start=strategy.Shanten(c,f.Open);var options=new List<CallLine>();
        int beforeYaku=f.Closed?start:strategy.OpenYakuDistance(f,c,known,true);
        for(int called=0;called<34;called++){
            if(incoming>=0&&called!=incoming)continue;
            if(incoming<0&&known[called]>=4)continue;
            var combinations=new List<int[]>();
            if(kind==Command.Kan&&c[called]==3&&incoming==called){
                options.Add(new CallLine{A=called,B=called,Called=called});continue;
            }
            if(kind==Command.Pon&&c[called]>=2)combinations.Add(new[]{called,called});
            if(kind==Command.Chi&&called<27)for(int lo=called-2;lo<=called;lo++){
                if(lo<0||lo+2>=27||lo/9!=(lo+2)/9)continue;
                var pair=Enumerable.Range(lo,3).Where(x=>x!=called).ToArray();
                if(c[pair[0]]>0&&c[pair[1]]>0)combinations.Add(pair);
            }
            foreach(var pair in combinations){
                if(incoming>=0){
                    options.Add(new CallLine{A=pair[0],B=pair[1],Called=called});continue;
                }
                var group=new TileGroup{Called=called,Ids=new[]{pair[0],pair[1],called}};
                var projection=new Frame{Groups=f.Groups.Concat(new[]{group}).ToList(),Meld=f.Meld.Concat(group.Ids).ToArray(),
                    SeatWind=f.SeatWind,RoundWind=f.RoundWind};
                c[pair[0]]--;c[pair[1]]--;
                int best=9,outs=0;
                known[called]++;
                for(int d=0;d<34;d++)if(c[d]>0&&!group.Forbids(d)){
                    c[d]--;int distance=strategy.Shanten(c,f.Open+1);
                    if(distance<=best&&strategy.OpenYakuDistance(projection,c,known,true)==distance){
                        int available=strategy.Evaluate13(c,known,f.Open+1).Outs;
                        outs=distance<best?available:Math.Max(outs,available);best=distance;
                    }
                    c[d]++;
                }
                known[called]--;
                c[pair[0]]++;c[pair[1]]++;
                bool valueHonor=kind==Command.Pon&&f.HonorHan(called)>0;
                bool simple=group.Ids.All(Simple)&&f.Meld.All(x=>Simple(Tiles.Base(x)))&&f.Ids.Count(x=>!Simple(Tiles.Base(x)))<=1;
                bool supported=f.Groups.Any(g=>g.Ids.All(x=>Tiles.Base(x)==Tiles.Base(g.Ids[0]))&&f.HonorHan(Tiles.Base(g.Ids[0]))>0);
                int gain=(beforeYaku-best)*4+(valueHonor?4:0)+(simple||supported?2:0);
                if(best>=beforeYaku&&!valueHonor)gain=0;
                if(f.Closed&&!valueHonor&&!simple&&!supported)gain=0;
                options.Add(new CallLine{A=pair[0],B=pair[1],Called=called,Distance=best,Value=outs==0?0:gain,Outs=outs});
            }
        }
        if(incoming>=0&&options.Count>0){
            int turns=Strategy.ForecastTurns(f,start);
            if(f.NearDraw&&offeredDiscard!=null)
                turns=Math.Min(turns,(f.EstimatedWall+4-offeredDiscard.Seat)/4);
            double pass=strategy.WaitExpectation(f,false,turns);
            double? nextDiscardCost=null;
            if(kind!=Command.Kan){
                var variants=new List<CallLine>();
                foreach(var line in options)
                foreach(int a in f.Ids.Where(id=>Tiles.Base(id)==line.A).Distinct())
                foreach(int b in f.Ids.Where(id=>Tiles.Base(id)==line.B).Distinct()){
                    if(line.A==line.B&&(a>b||a==b&&f.Ids.Count(id=>id==a)<2))continue;
                    variants.Add(new CallLine{A=a,B=b,Called=incoming,Distance=line.Distance,Outs=line.Outs});
                }
                options=variants;
            }
            foreach(var line in options){
                var hand=f.Row.ToList();var used=new List<int>();
                foreach(int id in kind==Command.Kan?new[]{incoming,incoming,incoming}:new[]{line.A,line.B}){
                    var tile=hand.First(t=>kind==Command.Kan?Tiles.Base(t.Id)==incoming:t.Id==id);
                    used.Add(tile.Id);hand.Remove(tile);
                }
                used.Add(incoming);
                var group=new TileGroup{Called=incoming,Ids=used.ToArray()};
                var remove=offeredDiscard??f.Rivers.FirstOrDefault(t=>t.Seat!=0&&t.Id==incoming);
                var after=new Frame{Table=f.Table,Row=hand,Groups=f.Groups.Concat(new[]{group}).ToList(),Meld=f.Meld.Concat(used).ToArray(),
                    ObservedWall=f.EstimatedWall,SeatWind=f.SeatWind,RoundWind=f.RoundWind,Indicators=f.Indicators,FullPanel=f.FullPanel,FlashDora=f.FlashDora,OpponentGroups=f.OpponentGroups,
                    Rivers=f.Rivers.Where(t=>t!=remove).ToList(),PastRiver=f.PastRiver,EarlierDiscards=f.EarlierDiscards,Riichi=f.Riichi,PassedAfterRiichi=f.PassedAfterRiichi};
                if(!after.Valid){line.Value=0;continue;}
                int[] retained=Tiles.Counts(after.Ids);
                int[] visible=after.Known;
                Choice firstCut=null;
                if(kind==Command.Kan){
                    line.Distance=strategy.Shanten(retained,after.Open);
                    // A new indicator helps opponents too. A third or fourth
                    // exposed set also leaves fewer concealed tiles to defend.
                    double exposure=(f.SeatWind==27?1.5:1)*(1+f.Riichi.Skip(1).Count(r=>r));
                    // A kan on the preceding player's discard replaces our
                    // imminent draw. Count the rinshan draw only once when
                    // comparing it with passing for the same number of turns.
                    bool replacesDraw=offeredDiscard!=null&&offeredDiscard.Seat==1;
                    int ordinaryTurns=replacesDraw?Math.Max(0,turns-1):turns;
                    line.Expected=strategy.WaitExpectation(after,true,ordinaryTurns)-100*exposure*(1+Math.Max(0,after.Open-2));
                }
                else{
                    int afterTurns=f.NearDraw?Math.Min(turns,f.EstimatedWall/4):turns;
                    if(kind==Command.Chi&&!f.NearDraw&&f.EstimatedWall<=32)
                        afterTurns=Math.Max(0,turns-1);
                    var cuts=strategy.Rank(after,afterTurns).Where(a=>!group.Forbids(a.Tile)).ToList();
                    var best=cuts.FirstOrDefault();
                    if(best==null){line.Value=0;continue;}
                    foreach(var cut in cuts.Where(a=>a.Adjusted>pass&&!a.BreaksAnchor)){
                        int id=Tiles.Base(cut.Tile);retained[id]--;
                        bool ok=after.NearDraw&&cut.Distance<=1&&cut.Distance<start&&cut.DrawTenpaiCredit>0||CallHasRoute(after,retained,visible,cut.Distance,beforeYaku,f.Closed,cut);
                        retained[id]++;
                        if(ok){best=cut;break;}
                    }
                    firstCut=best;line.FirstCut=best.Tile;
                    line.Expected=best.Adjusted;
                    retained[Tiles.Base(best.Tile)]--;line.Distance=best.Distance;line.Outs=best.Outs;
                    if(kind==Command.Chi&&!f.NearDraw&&afterTurns<turns)
                        line.Expected+=strategy.RonBeforeNextDraw(after,retained,best);
                }
                bool drawRoute=kind!=Command.Kan&&after.NearDraw&&line.Distance<start&&(line.Distance==0||line.Distance==1&&line.Outs>0&&after.EstimatedWall>=4);
                line.UnclearYaku=!drawRoute&&!CallHasRoute(after,retained,visible,line.Distance,beforeYaku,f.Closed,firstCut);
                if(kind==Command.Chi&&f.Closed&&!drawRoute){
                    bool liveValuePair=Enumerable.Range(27,7).Any(t=>retained[t]==2&&visible[t]<4&&f.HonorHan(t)>0);
                    if(liveValuePair&&line.Distance==1&&line.Distance<start&&used.Sum(t=>f.Bonus(t))>0&&
                       strategy.OpenYakuDistance(after,retained,visible,true)<=2)
                        line.UnclearYaku=false;
                    if(start>=3&&line.Distance>=2&&!strategy.EstablishedOpenYaku(after,retained)){
                        // Opening an existing run to take a different one can
                        // leave the scoring pair as the only route to a yaku.
                        int suit=incoming/9*9,lo=Tiles.Base(line.A),hi=Tiles.Base(line.B);
                        line.BreaksRun=Enumerable.Range(suit,7).Any(t=>c[t]>0&&c[t+1]>0&&c[t+2]>0&&
                            ((lo>=t&&lo<=t+2&&c[lo]==1)||(hi>=t&&hi<=t+2&&c[hi]==1))&&
                            (retained[t]==0||retained[t+1]==0||retained[t+2]==0));
                    }
                }
                if(kind==Command.Chi&&line.Distance>0&&!drawRoute&&f.EstimatedWall<=32&&
                   f.OpponentGroups.GroupBy(g=>g.Seat).Any(g=>g.Count()>=2&&g.Any(t=>t.Ids.Length==4||t.Ids.Any(id=>f.Bonus(id)>0)))){
                    // Don't open a cheap distant hand for no gain. When
                    // reusing a completed sequence, check the remaining
                    // two-sided block for self-discarded winning tiles.
                    line.WeakChi=f.Closed&&line.Distance>=start&&firstCut.WinPoints<3900;
                    int lo=Math.Min(Tiles.Base(line.A),Tiles.Base(line.B));
                    int hi=Math.Max(Tiles.Base(line.A),Tiles.Base(line.B));
                    if(hi==lo+1&&firstCut.ExpectedLoss>0&&firstCut.WinPoints<5200){
                        int other=incoming<lo?hi+1:lo-1;
                        int end=Math.Min(other,incoming<lo?hi:lo);
                        if(other>=0&&other/9==lo/9&&end%9>=1&&end%9<=6&&
                           retained[end]>0&&retained[end+1]>0&&
                           f.Rivers.Concat(f.EarlierDiscards).Any(t=>t.Seat==0&&(Tiles.Base(t.Id)==end-1||Tiles.Base(t.Id)==end+2)))
                            line.WeakChi=true;
                    }
                }
                if(firstCut!=null)
                    line.Expected-=strategy.FormalTenpaiExposure(after,retained,firstCut);
                double passValue=pass;
                // Calling the declaration tile cancels ippatsu. Estimate just
                // our extra tsumo payment over the declarer's next draw.
                if(declaration&&f.EstimatedWall>=4){
                    int unseen=f.Known.Sum(count=>Math.Max(0,4-count));
                    bool dealer=f.SeatWind==27||(f.SeatWind-27+4-offeredDiscard.Seat)%4==0;
                    if(unseen>0)passValue-=(dealer?1400:700)*Math.Min(1,3.0/unseen);
                }
                if(kind==Command.Chi&&start==1&&line.Distance==0&&firstCut!=null&&
                   firstCut.RonDraws.Count>0&&turns>0&&f.Riichi.Skip(1).Any(x=>x)){
                    if(!nextDiscardCost.HasValue)nextDiscardCost=strategy.NextDrawDiscardCost(f,pass);
                    passValue-=nextDiscardCost.Value;
                }
                line.Value=line.Expected>passValue&&!line.UnclearYaku&&!line.WeakChi&&!line.BreaksRun?1:0;
            }
        }
        if(callCache.Count>=12)callCache.Clear();callCache[key]=options;return options;
    }
    bool CallHasRoute(Frame after,int[] retained,int[] visible,int distance,int beforeYaku,bool wasClosed,Choice cut){
        if(cut!=null&&distance==0)return cut.WinningOuts>0;
        if(cut!=null&&cut.TenpaiDraws!=null&&cut.TenpaiOuts==0)return false;
        if(cut!=null&&cut.HasCallableRoute)return true;
        if(strategy.EstablishedOpenYaku(after,retained))return true;
        int legal=strategy.OpenYakuDistance(after,retained,visible,true);
        if(distance==0&&legal==0)return true;
        bool livePair=Enumerable.Range(27,7).Any(i=>retained[i]==2&&after.HonorHan(i)>0&&visible[i]<4);
        return legal<beforeYaku&&legal==distance&&(!wasClosed||legal<=1||livePair);
    }
    List<Choice> Choices(Frame f){
        if(cachedChoices!=f.AnalysisKey){ranked=strategy.Rank(f);cachedChoices=f.AnalysisKey;}
        return ranked;
    }
    static Move Button(Hit hit,Frame f){return new Move{Kind=hit.Kind,Area=hit.Area,State=f.Valid?f.Signature:"panel"};}
    static Move Tile(Frame f,int index){return new Move{Kind=Command.Discard,Area=f.Row[index].Face,Index=index,State=f.Signature};}
    bool PreferSelfKan(Frame f,int id,TileGroup pon,out string reason){
        var group=new TileGroup{Ids=f.Ids.Where(t=>Tiles.Base(t)==id).ToArray(),Called=-1};
        if(pon!=null){group.Ids=pon.Ids.Concat(group.Ids).ToArray();group.Called=pon.Called;}
        var groups=f.Groups.Where(g=>g!=pon).Concat(new[]{group}).ToList();
        var after=WithTable(new Frame{Row=f.Row.Where(t=>Tiles.Base(t.Id)!=id).ToList(),
            Groups=groups,Meld=groups.SelectMany(g=>g.Ids).ToArray()},f);
        var advance=strategy.Evaluate13(Tiles.Counts(after.Ids),after.Known,after.Open);
        var discard=Choices(f)[0];
        if(advance.Distance>discard.Distance){
            reason="建议跳过杠，保留更接近听牌的牌形。";return false;
        }
        bool threat=f.Riichi.Skip(1).Any(r=>r);
        if(pon==null&&f.Open==0&&!f.Riichi[0]&&discard.Distance>=2&&advance.Distance==discard.Distance&&
           Tiles.Base(discard.Tile)!=id&&Strategy.FlexibleQuad(id,Tiles.Counts(f.Ids),f.Known)){
            reason="建议暂缓暗杠，四枚同牌仍可拆成雀头和搭子。";return false;
        }
        if(threat&&(advance.Distance>0||pon!=null)){
            reason="建议跳过杠。已有对手立直，"+(pon!=null?"加杠还有被抢杠的风险。":"这手杠后仍未听牌。");return false;
        }
        double points=strategy.WaitExpectation(after,true,Strategy.ForecastTurns(f,Choices(f).Min(c=>c.Distance)));
        // A fresh indicator can add han to an opponent's already exposed
        // triplet. Price that risk if keeping our triplet already has value.
        if(pon==null&&advance.Distance>0&&f.EstimatedWall<=32&&Tiles.Base(discard.Tile)==id&&
           discard.WinPoints>=(f.SeatWind==27?11600:7700)){
            var visible=f.Known;
            int pool=visible.Sum(k=>Math.Max(0,4-k));
            var rival=f.OpponentGroups.Where(g=>g.Called>=0).GroupBy(g=>g.Seat);
            double risk=rival.Sum(seat=>Enumerable.Range(0,34).Sum(ind=>
                Math.Max(0,4-visible[ind])*seat.Sum(g=>g.Ids.Count(t=>Tiles.Base(t)==Tiles.DoraAfter(ind)))))/
                (double)Math.Max(1,pool);
            points-=risk*2000;
        }
        if(advance.Outs==0||points<discard.Adjusted){
            reason="建议跳过杠，保留当前进张和打点。";return false;
        }
        reason="建议"+(pon==null?"暗杠":"加杠")+Tiles.Name(id)+"，再摸岭上牌。";return true;
    }
    static bool CanRuleOutOtherCalls(Frame f,int incoming){
        if(incoming<0||!f.Buttons.Any(h=>h.Kind==Command.Pass))return false;
        var counts=Tiles.Counts(f.Ids);
        if(counts[incoming]>=2&&!f.Buttons.Any(h=>h.Kind==Command.Pon))return false;
        if(counts[incoming]==3&&!f.Buttons.Any(h=>h.Kind==Command.Kan))return false;
        if(incoming>=27||f.Buttons.Any(h=>h.Kind==Command.Chi))return true;
        if(f.Rivers.Any(t=>t.Highlighted&&t.Id==incoming&&t.Seat>1))return true;
        for(int lo=Math.Max(incoming/9*9,incoming-2);lo<=Math.Min(incoming,incoming/9*9+6);lo++)
            if(Enumerable.Range(lo,3).All(id=>id==incoming||counts[id]>0))return false;
        return true;
    }
    bool Combination(Bitmap b,Vision vision,Frame f,out Move move){
        move=null;
        var hand=beforeCall??f;
        if(!hand.Valid||!hand.Waiting||hand.Replay||f.Valid&&hand.Open!=f.Open)return false;
        if(f.Pairs==null)f.Pairs=vision.OptionPairs(b);
        var pairs=f.Pairs;
        if(pairs.Count<(beforeCall==null?2:1))return false;
        if(pairs.Any(p=>p.Any(t=>!t.Accepted)||p.GroupBy(t=>t.Id).Any(g=>hand.Ids.Count(id=>id==g.Key)<g.Count()))){
            Hint="吃碰候选牌未读全，请手动选择组合。";return true;
        }
        var candidates=lines;
        bool pon=pairs.All(p=>Tiles.Base(p[0].Id)==Tiles.Base(p[1].Id));
        if(pon){
            int triplet=Tiles.Base(pairs[0][0].Id);
            candidates=Calls(hand,Command.Pon,triplet);
        }
        else if(beforeCall==null||lines.Count==0||lines.Select(l=>l.Called).Distinct().Count()>1){
            // Two alternative sequences determine the common incoming tile,
            // even when the user clicked Chi before observation began.
            var shared=Enumerable.Range(0,27).Where(i=>pairs.All(p=>{
                var ids=p.Select(t=>Tiles.Base(t.Id)).Concat(new[]{i}).OrderBy(x=>x).ToArray();
                return ids[0]/9==ids[2]/9&&ids[1]==ids[0]+1&&ids[2]==ids[1]+1;
            })).ToList();
            int incoming=Incoming(f);
            if(shared.Contains(incoming))shared=new List<int>{incoming};
            if(shared.Count==1)candidates=Calls(hand,Command.Chi,shared[0]);
            else if(beforeCall==null){Hint="两种吃法的来牌待确认，请手动选择。";return true;}
        }
        else candidates=Calls(hand,Command.Chi,lines[0].Called);
        if(pairs.Any(p=>!candidates.Any(l=>l.Matches(p[0].Id,p[1].Id)))){
            Hint="候选组合与已读手牌不一致，请手动选择。";return true;
        }
        foreach(var line in candidates.OrderByDescending(l=>l.Value>0).ThenByDescending(l=>l.Expected).ThenByDescending(l=>l.Value).ThenBy(l=>l.Distance).ThenByDescending(l=>l.Outs)){
            var pair=pairs.FirstOrDefault(p=>line.Matches(p[0].Id,p[1].Id));
            if(pair==null)continue;
            string state=hand.Signature+"|"+string.Join("/",pairs.Select(p=>p[0].Id+","+p[1].Id))+"|"+pair[0].Id+","+pair[1].Id;
            Hint="建议选择"+Tiles.Name(pair[0].Id)+"、"+Tiles.Name(pair[1].Id);
            if(chosenPair==state&&(pairRetried||pairObservations<4||DateTime.UtcNow<pairRetryAt)){
                if(pairRetried)Hint+="，组合仍在，请手动选择。";return true;
            }
            move=new Move{Kind=Command.Pair,Area=pair[0].Face,State=state,Retry=chosenPair==state};return true;
        }
        return true;
    }
    public Move PlanAutomatic(Bitmap b,Vision vision,Frame f,bool switchOnly=false){
        Hint="";
        // Read the sidebar directly, even when the table analysis was cached.
        if(!autoWinConfirmed&&EarlyTable(f)&&f.Buttons.Count==0&&!f.PossiblePrompt
            &&!won&&!declared&&beforeCall==null&&riichiHand==null&&chosenPair==""){
            Rectangle area;
            var state=AutoWinReader.Read(b,out area);
            if(state==WinSwitch.On)autoWinConfirmed=true;
            if(!autoWinSent&&state==WinSwitch.Off){
                Hint="";
                return new Move{Kind=Command.EnableWin,Area=area,State=f.Signature};
            }
        }
        return switchOnly?null:Plan(b,vision,f);
    }
    public Move Plan(Bitmap b,Vision vision,Frame f){
        Hint="";
        if(f.Replay)return null;
        var buttons=f.Buttons;
        if(buttons.Any(h=>h.Kind==Command.Ended))return null;
        var win=buttons.FirstOrDefault(h=>h.Kind==Command.Tsumo||h.Kind==Command.Ron);
        if(win!=null){
            var take=Button(win,f);
            take.Retry=lastOffer!=null&&lastOffer.Key==take.Key&&!retried&&DateTime.UtcNow>=retryAfter;
            return take;
        }
        bool opening=Strategy.NineTerminalsOpening(f);
        ProjectOrphans(f);
        bool orphans=f.Valid&&strategy.PursueOrphans(f);
        if(!won&&!declared&&opening&&strategy.Shanten(Tiles.Counts(f.Ids))>=0){
            var target=buttons.FirstOrDefault(h=>h.Kind==(orphans?Command.Pass:Command.Abort));
            Hint=orphans?"九种九牌，跳过流局，继续国士无双。":"九种九牌，建议流局。";
            if(target!=null){
                var action=Button(target,f);
                action.Retry=lastOffer!=null&&lastOffer.Key==action.Key&&!retried&&DateTime.UtcNow>=retryAfter;
                return action;
            }
            if(!orphans||buttons.Count!=0||f.PossiblePrompt)return null;
        }
        if(orphans&&!declared&&!f.Riichi[0]&&buttons.Any(h=>h.Kind==Command.Kan||h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Riichi)){
            var skip=buttons.FirstOrDefault(h=>h.Kind==Command.Pass);
            Hint="保持门清，继续国士无双。";
            if(skip==null||f.PossiblePrompt)return null;
            var action=Button(skip,f);
            action.Retry=lastOffer!=null&&lastOffer.Key==action.Key&&!retried&&DateTime.UtcNow>=retryAfter;
            return action;
        }
        Move combo;
        if(!won&&buttons.All(h=>h.Kind==Command.Pass)&&Combination(b,vision,f,out combo))return combo;
        int incoming=Incoming(f);
        bool canConfirmCall=f.Valid&&f.Waiting&&incoming>=0&&buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon);
        if(f.PossiblePrompt&&canConfirmCall){
            int[] hand=Tiles.Counts(f.Ids);hand[incoming]++;
            canConfirmCall=hand[incoming]<=4&&strategy.Shanten(hand,f.Open)>=0;
        }
        if(f.PossiblePrompt&&buttons.All(h=>h.Kind<=Command.Pass)&&!canConfirmCall){
            Hint=buttons.Count==1&&buttons[0].Kind==Command.Pass?"只读到跳过，请确认旁边的选项。":"还有操作按钮待确认，请手动选择。";return null;
        }
        bool reached=declared||f.Riichi[0];
        var reach=buttons.FirstOrDefault(h=>h.Kind==Command.Riichi);
        bool eligible=f.Valid&&!f.Waiting&&f.Closed&&!reached;
        bool fold=eligible&&riichiHand==null&&f.Riichi.Skip(1).Any(r=>r)&&
            strategy.Shanten(Tiles.Counts(f.Ids),f.Open)==0&&Choices(f)[0].Distance>0;
        bool unclearReach=eligible&&!orphans&&riichiHand==null&&passedReachHand!=f.Signature&&f.MayDeclare&&!f.LateDama&&(buttons.Count==0||buttons.All(h=>h.Kind==Command.Pass))&&
            strategy.Shanten(Tiles.Counts(f.Ids),f.Open)==0;
        if(unclearReach&&!discardLocked&&!fold){
            Hint="可切"+Tiles.Name(Choices(f).First(c=>c.Distance==0).Tile)+"听牌，未确认立直按钮，请手动确认。";return null;
        }
        if(lastOffer!=null&&(reach==null||lastOffer.Kind==Command.Riichi||(fold||passedReachHand==f.Signature)&&lastOffer.Kind==Command.Pass)&&!retried&&DateTime.UtcNow>=retryAfter&&f.Signature==lastOffer.State&&
           string.Join(",",buttons.Select(h=>h.Kind).OrderBy(k=>k))==offerLayout){
            var again=buttons.FirstOrDefault(h=>h.Kind==lastOffer.Kind&&lastOffer.Area.Contains(h.Area.X+h.Area.Width/2,h.Area.Y+h.Area.Height/2));
            if(again!=null){var move=Button(again,f);move.Retry=true;return move;}
        }
        var resume=buttons.FirstOrDefault(h=>h.Kind==Command.Resume&&h.Error<40);
        if(resume!=null)return Button(resume,f);
        if(!tableSeen&&!f.Valid&&buttons.Count==0)return null;
        foreach(var kind in new[]{Command.Finish,Command.Round}){
            var hit=buttons.FirstOrDefault(h=>h.Kind==kind);
            if(hit!=null){
                if(kind==Command.Round&&resultColors!=null){
                    int changed=PanelColors(b).Zip(resultColors,(x,y)=>Math.Abs(x-y)>24?1:0).Sum();
                    if(changed<12||(DateTime.UtcNow-resultTime).TotalMilliseconds<650)return null;
                }
                var cmd=Button(hit,f);
                if(kind==Command.Round)cmd.State="result"+resultTime.Ticks;
                return cmd;
            }
        }
        if(won)return null;
        if(riichiHand!=null){
            Hint="立直已点，请确认宣言牌。";
            if(buttons.Any(h=>h.Kind==Command.Riichi))return null;
            if(b.Size!=pendingBounds.Size)return null;
            var expected=riichiHand;
            // Non-tenpai discards can turn gray. Verify every slot against the
            // prior hand before using its ranked list to select a bright tile.
            var now=new List<HandTile>();
            foreach(var old in expected.Row){
                var tile=vision.At(b,old.Face);
                if(tile==null||tile.Id!=old.Id)return null;
                if(!tile.Accepted&&!(tile.Disabled&&tile.Error<.10&&tile.Margin>.018))return null;
                now.Add(tile);
            }
            foreach(var choice in Choices(expected).Where(c=>c.Distance==0)){
                int slot=now.FindIndex(t=>t.Id==choice.Tile&&!t.Disabled);
                if(slot>=0){Hint="建议切"+Tiles.Name(choice.Tile)+"宣言立直";return Tile(expected,slot);}
            }
            return null;
        }
        if(beforeCall!=null&&(f.Open==beforeCall.Open||!f.Valid)){
            if(buttons.Count>0&&buttons.All(h=>h.Kind==Command.Pass))return Button(buttons[0],f);
            if(lastOffer!=null||buttons.Count==0){
                if(buttons.Count==0&&DateTime.UtcNow>retryAfter)Hint="等待鸣牌结果。若组合仍在，牌面待确认。";
                return null;
            }
            // A fresh offer can replace the combination chooser after a
            // missed click. Re-evaluate it instead of waiting out the timeout.
            beforeCall=null;
        }
        if(buttons.Count>0){
            var pass=buttons.FirstOrDefault(h=>h.Kind==Command.Pass);
            if(reach!=null){
                if(fold){
                    Hint="建议保留安全切牌路线，跳过立直。";
                    return pass==null?null:Button(pass,f);
                }
                if(eligible){
                    var choices=Choices(f);
                    var choice=choices.FirstOrDefault(c=>c.Distance==0);
                    if(choice!=null){
                        if(choices[0].Distance>0&&choices[0].Adjusted>choice.Adjusted){
                            Hint="建议跳过立直，切"+Tiles.Name(choices[0].Tile)+"继续改良。";
                            return pass==null?null:Button(pass,f);
                        }
                        if(f.LateDama){Hint="余牌 "+f.EstimatedWall+" 张，建议切"+Tiles.Name(choice.Tile)+"保留听牌，跳过立直。";return pass==null?null:Button(pass,f);}
                        if(!choice.PreferDama)return Button(reach,f);
                        Hint="建议默听，切"+Tiles.Name(choice.Tile)+"，估计最低荣和 "+choice.MinimumDamaRon+" 点。";
                        if(pass==null)Hint+="请确认跳过按钮。";
                        return pass==null?null:Button(pass,f);
                    }
                }
                Hint="立直按钮可见，手牌状态待确认，请手动选择。";return null;
            }
            if(!f.Valid){
                Hint="手牌待确认，请手动选择。";return null;
            }
            if(buttons.All(h=>h.Kind==Command.Pass)&&!f.Waiting&&strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0){
                Hint="只读到跳过，请确认旁边的选项。";return null;
            }
            var kan=buttons.FirstOrDefault(h=>h.Kind==Command.Kan);
            var counts=Tiles.Counts(f.Ids);
            if(kan!=null&&!reached&&!f.Waiting){
                var added=f.Groups.Where(g=>g.Ids.Length==3&&g.Ids.All(x=>Tiles.Base(x)==Tiles.Base(g.Ids[0]))&&counts[Tiles.Base(g.Ids[0])]==1).ToList();
                if(counts.Count(n=>n==4)+added.Count==1){
                    var pon=added.FirstOrDefault();int id=pon==null?Array.IndexOf(counts,4):Tiles.Base(pon.Ids[0]);
                    string reason;bool take=PreferSelfKan(f,id,pon,out reason);Hint=reason;
                    if(take)return Button(kan,f);
                    return pass==null?null:Button(pass,f);
                }
            }
            Hit call=null;double value=double.NegativeInfinity;bool unclearYaku=false;
            if(f.Waiting&&!reached&&f.Open<4)foreach(var kind in new[]{Command.Pon,Command.Chi,Command.Kan}){
                var hit=buttons.FirstOrDefault(h=>h.Kind==kind);if(hit==null)continue;
                var options=Calls(f,kind,incoming);
                if(options.Any(l=>l.WeakChi))Hint="建议跳过。对手副露有打点，吃牌未提速或留下振听风险。";
                if(options.Count>0&&options.All(l=>l.BreaksRun))Hint="建议跳过。这次吃牌拆掉已有顺子，离听牌较远，副露后仍要另找役。";
                if(options.Count>0&&options.All(l=>l.UnclearYaku))unclearYaku=true;
                // The button does not identify the offered tile. Commit only
                // when every plausible incoming value has a useful legal call.
                if(options.Count>0&&options.GroupBy(l=>l.Called).All(g=>g.Any(l=>l.Value>0))){
                    double best=options.Where(l=>l.Value>0).Max(l=>l.Expected);
                    if(best>value){value=best;call=hit;}
                }
            }
            if(call!=null){Hint="";return Button(call,f);}
            if(f.PossiblePrompt&&!(canConfirmCall&&CanRuleOutOtherCalls(f,incoming))){
                Hint="还有选项待确认，请手动选择。";return null;}
            if(pass==null){Hint="已读到鸣牌，建议跳过。请确认跳过按钮。";return null;}
            if(unclearYaku)Hint="建议跳过，鸣牌后缺少明确的有役进张。";
            return Button(pass,f);
        }
        if(!f.Valid||f.Waiting||discardLocked)return null;
        if(strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0&&f.Open==0)return null;
        if(reached){
            var draw=f.Row.Last();
            if(f.Row.Count>1&&draw.Face.Left-f.Row[f.Row.Count-2].Face.Right<draw.Face.Width*.12)return null;
            return draw.Disabled?null:Tile(f,f.Row.Count-1);
        }
        var forbidden=new List<TileGroup>();
        if(f.Open>0&&f.Row.Count>=2){
            var last=f.Row.Last().Face;
            if(last.Left-f.Row[f.Row.Count-2].Face.Right<last.Width*.15){
                // Groups are read from right to left, oldest to newest.
                forbidden.Add(f.Groups.Last());
                if(beforeCall!=null){
                    var existing=beforeCall.Groups.ToList();var added=new List<TileGroup>();
                    foreach(var g in f.Groups){
                        var old=existing.FirstOrDefault(o=>o.Ids.SequenceEqual(g.Ids));
                        if(old==null)added.Add(g);else existing.Remove(old);
                    }
                    if(added.Count==1)forbidden=added;
                }
            }
        }
        // Reuse the evaluated first discard only if the observed hand matches
        // exactly what remains after consuming the two tiles of that call.
        if(beforeCall!=null&&forbidden.Count==1&&f.Open==beforeCall.Open+1&&beforeCall.Riichi.SequenceEqual(f.Riichi)){
            var meld=forbidden[0];var sorted=f.Ids.OrderBy(i=>i).ToArray();
            foreach(var line in lines.Where(l=>l.Value>0&&l.Called==Tiles.Base(meld.Called)&&l.FirstCut>=0)){
                var expected=beforeCall.Ids.ToList();
                if(!expected.Remove(line.A)||!expected.Remove(line.B)||!expected.OrderBy(i=>i).SequenceEqual(sorted))continue;
                int slot=f.Row.FindIndex(t=>t.Id==line.FirstCut&&!t.Disabled);
                if(slot>=0&&!meld.Forbids(line.FirstCut)&&
                    !Choices(f).Any(c=>c.Tile==line.FirstCut&&c.BreaksAnchor))return Tile(f,slot);
            }
        }
        foreach(var c in Choices(f)){
            if(forbidden.Any(g=>g.Forbids(c.Tile)))continue;
            if(c.BreaksAnchor&&Choices(f).Any(a=>!a.BreaksAnchor&&!forbidden.Any(g=>g.Forbids(a.Tile)))){
                Hint="保留可碰成役的对子，等待可选牌确认";
                continue;
            }
            for(int i=0;i<f.Row.Count;i++)if(f.Row[i].Id==c.Tile&&!f.Row[i].Disabled){
                if(passedReachHand==f.Signature&&c.PreferDama)Hint="建议切"+Tiles.Name(c.Tile)+"默听";
                return Tile(f,i);
            }
        }
        return null;
    }
    public bool Ready(Move m,Frame f){return Ready(m,f,false);}
    public bool Ready(Move m,Frame f,bool recapture){
        if(m==null){stable=0;stableKey="";return false;}
        bool same=stableKey==m.Key&&stableArea.Contains(m.Area.X+m.Area.Width/2,m.Area.Y+m.Area.Height/2);
        stable=same?stable+1:1;stableKey=m.Key;stableArea=m.Area;
        // Give the client's win button time to appear before cutting a
        // structurally complete but possibly yaku-less open hand.
        int required=m.Kind==Command.Discard&&f.Valid&&strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0?5:2;
        if(recapture&&m.Kind<=Command.Pass&&f.Buttons.Any(h=>h.Kind==m.Kind&&h.Error<58))required=1;
        return stable>=required&&(m.Key!=lastSent||m.Retry&&(m.Kind==Command.Pair?!pairRetried:!retried));
    }
    static int[] PanelColors(Bitmap b){
        var colors=new List<int>();
        for(int y=2;y<9;y++)for(int x=2;x<14;x++){
            var c=b.GetPixel(b.Width*x/16,b.Height*y/11);colors.Add((c.R*2+c.G*5+c.B)/8);
        }
        return colors.ToArray();
    }
    public void Sent(Move m,Frame f,Bitmap b){
        // Never retry a toggle or change the pending discard / offer state.
        if(m.Kind==Command.EnableWin){autoWinSent=true;stable=0;stableKey="";return;}
        if(m.Retry){if(m.Kind==Command.Pair)pairRetried=true;else retried=true;stable=0;stableKey="";return;}
        lastOffer=null;
        if(f.Valid&&m.Kind<=Command.Pass){
            lastOffer=m;offerLayout=string.Join(",",f.Buttons.Select(h=>h.Kind).OrderBy(k=>k));
            retryAfter=DateTime.UtcNow.AddMilliseconds(950);retried=false;missingOfferFrames=0;
        }
        if((m.Kind==Command.Pass||m.Kind==Command.Discard)&&Strategy.NineTerminalsOpening(f)&&strategy.PursueOrphans(f))
            orphanOpening=f;
        lastSent=m.Key;stable=0;stableKey="";settling=0;
        pendingBounds=new Rectangle(Point.Empty,b.Size);pendingUntil=DateTime.UtcNow.AddSeconds(12);
        switch(m.Kind){
            case Command.Riichi:riichiHand=f;break;
            case Command.Chi:case Command.Pon:beforeCall=f;lines=Calls(f,m.Kind,Incoming(f));discardLocked=false;chosenPair="";break;
            case Command.Pair:chosenPair=m.State;pairObservations=0;pairRetryAt=DateTime.UtcNow.AddMilliseconds(950);pairRetried=false;break;
            case Command.Discard:if(riichiHand!=null){declared=true;commitHand=Tiles.Counts(riichiHand.Ids);}riichiHand=null;beforeCall=null;passedReachHand="";discardLocked=true;break;
            case Command.Pass:beforeCall=null;if(f.Buttons.Any(h=>h.Kind==Command.Riichi))passedReachHand=f.Signature;break;
            case Command.Kan:discardLocked=false;break;
            case Command.Ron:case Command.Tsumo:won=true;commitHand=lastHand;break;
            case Command.Round:case Command.Finish:
                ResetAutoWin();
                orphanOpening=null;lastWaiting=null;previousRiver=null;offered=-1;observedOpen=0;
                resultColors=PanelColors(b);resultTime=DateTime.UtcNow;
                beforeCall=riichiHand=null;won=declared=discardLocked=false;cachedChoices=passedReachHand="";break;
        }
    }
}
}
