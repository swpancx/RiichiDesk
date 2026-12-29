using System;
using System.Collections.Generic;
using System.Linq;

namespace RiichiDesk {
public partial class TablePilot {
    // A client overlay can resemble a deposit. A previously verified, unchanged
    // non-tenpai waiting hand cannot have declared riichi between observations.
    internal void CheckOwnStick(Frame f){
        if(!f.Riichi[0]||declared||riichiHand!=null||won||f.Replay||!f.Valid||lastWaiting==null||
           lastWaiting.Riichi[0]||!CompatibleTable(lastWaiting,f)||!lastWaiting.Waiting||
           !lastWaiting.Meld.SequenceEqual(f.Meld)||!f.Ids.Take(lastWaiting.Row.Count).SequenceEqual(lastWaiting.Ids)||
           !f.Buttons.Any(h=>h.Kind==Command.Pass)||!f.Buttons.All(h=>h.Kind==Command.Kan||h.Kind==Command.Pass)||
           strategy.Shanten(Tiles.Counts(lastWaiting.Ids),lastWaiting.Open)<=0)return;
        f.Riichi[0]=false;f.RecordRecovery("原手未听，排除立直棒误报");
    }
    IEnumerable<int> WaitSet(int[] hand,int open){
        var c=(int[])hand.Clone();
        for(int k=0;k<34;k++){
            if(c[k]>=4)continue;
            c[k]++;
            bool win=strategy.Shanten(c,open)<0;
            c[k]--;
            if(win)yield return k;
        }
    }
    Move LockedKan(Frame f){
        if(won||!f.Valid||f.Waiting||!f.Closed||f.PossiblePrompt||f.Replay||f.Known.Max()>4||
           f.Buttons.Count!=2||!f.Buttons.Any(h=>h.Kind==Command.Pass)||!f.Buttons.Any(h=>h.Kind==Command.Kan)||
           f.Row.Count<5||f.Row.Last().Disabled)return null;
        var draw=f.Row.Last();
        int id=Tiles.Base(draw.Id);
        var counts=Tiles.Counts(f.Ids);
        if(counts[id]!=4||counts.Count(x=>x==4)!=1||draw.Face.Width<=0||
           draw.Face.Left-f.Row[f.Row.Count-2].Face.Right<draw.Face.Width*.12)return null;
        counts[id]--;
        var prior=WaitSet(counts,f.Open).ToArray();
        if(prior.Length==0)return null;
        counts[id]-=3;
        if(!prior.SequenceEqual(WaitSet(counts,f.Open+1)))return null;
        f.RecordRecovery("立直暗杠听口不变"+id);
        Hint="立直后摸到第四张"+Tiles.Name(id)+"，听牌不变，暗杠";
        var move=Button(f.Buttons.Single(h=>h.Kind==Command.Kan),f);
        move.NeedsConfirmation=true;
        return move;
    }
}
}
