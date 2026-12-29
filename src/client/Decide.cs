using System;
using System.Linq;
using System.Diagnostics;

namespace RiichiDesk.SL {
public sealed class Prediction {
    public string head="skip", reason="", offerKey="", evidence="";
    public int[] rank=new int[0];
    public double[] probability=new double[0];
    public int[][] candidates=new int[0][];
    public double ms;
    public static Prediction Skip(string key){return new Prediction{reason=key};}
    public string Action(int code){
        if(code==0)return "Pass";
        if(code==4)return "Pon";
        if(code==5)return "Kan";
        if(code==6)return "Riichi";
        var c=candidates.Single(x=>x[0]==code);
        return "Chi:"+c[2]+","+c[3];
    }
}
public static class Decide {
    public static int LastIndex(Frame f, Frame prior=null){
        if(f.Waiting||!f.Valid||f.Groups.Count==0||f.Row.Count<2)return -1;
        var last=f.Row.Last().Face;
        if(prior!=null&&prior.Open+1==f.Open){
            var old=prior.Groups.ToList();int added=-1;
            for(int i=0;i<f.Groups.Count;i++){
                int j=old.FindIndex(g=>g.Ids.SequenceEqual(f.Groups[i].Ids));
                if(j>=0)old.RemoveAt(j);
                else if(added==-1)added=i;
                else return -2;
            }
            if(old.Count>0 || added<0)return -2;
            if(f.Groups[added].Ids.Length==3)return added;
            return -1;
        }
        if(last.Width>0&&last.Left-f.Row[f.Row.Count-2].Face.Right<last.Width*.15 &&
            f.Groups.Last().Ids.Length==3)return f.Groups.Count-1;
        return -1;
    }
    public static Prediction Run(IPolicy model,Strategy strategy,Frame f,Window window,int index=-1){
        if(model==null)return Prediction.Skip("model");
        try {
            if(f.Replay||f.PossiblePrompt)return Prediction.Skip("guard");
            if(f.Buttons.Any(h=>h.Kind==Command.Ron||h.Kind==Command.Tsumo))return Prediction.Skip("win");
            if(f.Buttons.Any(h=>h.Kind==Command.Abort)||Strategy.NineTerminalsOpening(f)&&window!=Window.DrawDiscard)
                return Prediction.Skip("opening");
            if(f.Riichi[0])return Prediction.Skip("locked");
            if(!f.Valid)return Prediction.Skip("vision");
            if(window==Window.AfterCall && f.Buttons.Count!=0 ||
                window==Window.RiichiDiscard && f.Buttons.Count!=0)return Prediction.Skip("ui");
            if(!f.Waiting&&window!=Window.AfterCall&&strategy.Shanten(Tiles.Counts(f.Ids),f.Open)<0)return Prediction.Skip("complete");
            var decision=new Decision(window,index,true);
            var m=LegalMask.Build(f,decision,strategy);
            if(m.Head=="skip")return Prediction.Skip(m.Reason);
            // SL encodes chi direction and pon, not the colour of the physical five.
            // Keep the red in the meld when a single action has both variants.
            var physical=m.Candidates.GroupBy(c=>c[0]).Select(group=>group
                .OrderByDescending(c=>c.Skip(2).Count(t=>t>=34)).First()).ToArray();
            if(window==Window.Response && f.Buttons.Any(h=>
                h.Kind==Command.Chi && !(m.A[1]||m.A[2]||m.A[3]) ||
                h.Kind==Command.Pon && !m.A[4] || h.Kind==Command.Kan && !m.A[5]))
                return Prediction.Skip("ui");
            var temporal=model as ITemporalPolicy;
            bool ordered=temporal!=null && temporal.UsesRiverOrder;
            var sequence=ordered ? V2.FeatureEncoder.Encode(f,decision) : null;
            var features=ordered ? null : FeatureEncoder.Encode(f,decision);
            var sw=Stopwatch.StartNew();
            var logits=(ordered ? temporal.Run(sequence) : model.Run(features))[m.Head=="A"?1:0];
            sw.Stop();
            var mask=m.Head=="A"?m.A:m.Head=="R"?m.R:m.D;
            var rank=LegalMask.TopK(logits,mask,mask.Length);
            var weights=rank.Select(i=>Math.Exp((double)logits[i]-logits[rank[0]])).ToArray();
            var sum=weights.Sum();
            return new Prediction{head=m.Head,rank=rank,probability=weights.Select(v=>v/sum).ToArray(),
                candidates=physical,ms=sw.Elapsed.TotalMilliseconds};
        } catch(ArgumentException){return Prediction.Skip("invalid");}
          catch(Exception){return Prediction.Skip("inference");}
    }
}
}
