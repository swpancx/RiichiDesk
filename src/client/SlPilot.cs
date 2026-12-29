using System;
using System.Linq;
using System.Collections.Generic;
using RiichiDesk.SL;
namespace RiichiDesk {
public partial class TablePilot {
    internal IPolicy policy;
    internal Prediction prediction;
    int[] pendingSLPair;
    string passForDiscard="";
    internal void ChangePolicy(IPolicy value){
        policy=value;prediction=null;stableKey="";stable=0;
    }
    void ClearSL(){prediction=null;pendingSLPair=null;pendingCalled=-1;pendingUnknownPon=false;lastOpen=null;passForDiscard="";ClearResponse();}
    internal static string Explain(string reason){
        switch(reason){
            case "model":return "SL 模型未加载";
            case "inference":return "SL 推理失败";
            case "invalid":return "可见牌数或牌局信息不一致";
            case "vision":return "手牌或副露未读全";
            case "offer":return "未能确认对手打出的牌";
            case "offer_conflict":return "多张舍牌同时高亮，等待画面稳定";
            case "offer_split":return "来牌不清，不同来牌的 SL 选择不一致";
            case "no_call":return "来牌和可用吃碰按钮不匹配";
            case "multiple_kan":return "存在多种杠法";
            case "last_call":return "未能确认最新副露";
            case "complete":return "等待确认和牌";
            case "ui":case "guard":return "操作按钮尚未确认";
            case "no_discard":case "slot":return "未找到可选手牌";
            case "no_riichi":return "未确认合法的立直宣言牌";
            default:return "当前操作未能确认";
        }
    }
    Move Hold(string reason){
        prediction=Prediction.Skip(reason);Hint=Explain(reason)+"，请手动确认。";return null;
    }
    internal Move Suggest(Frame f,Window window,int index=-1){
        if(won||declared||discardLocked&&!f.Waiting||f.Replay)return null;
        prediction=window==Window.Response?ReadResponse(f):Decide.Run(policy,strategy,f,window,index);
        if(prediction.head=="skip"){
            if(prediction.reason=="invalid"&&f.Known.Max()>4){
                var known=f.Known;
                int conflict=Array.FindIndex(known,n=>n>4);
                Hint=Tiles.Name(conflict)+"共读到"+known[conflict]+"张，牌面复核未通过，请手动确认。";
                return null;
            }
            Hint=Explain(prediction.reason)+"，请手动确认。";
            return null;
        }
        int best=prediction.rank[0];
        if(prediction.head=="A"){
            var command=best==0?Command.Pass:best==4?Command.Pon:best==5?Command.Kan:
                        best==6?Command.Riichi:Command.Chi;
            var matches=f.Buttons.Where(h=>h.Kind==command).ToList();
            if(matches.Count!=1)return Hold("ui");
            var move=Button(matches[0],f);
            move.ResponseKey=prediction.offerKey;
            move.DrawReview=f.DrawReview;
            move.ReviewedPlace=f.ReviewedPlace;
            move.NeedsConfirmation=f.DrawReview!=""||f.RankReviewed||f.Buttons.Any(h=>h.ContrastRecovered)||
                window==Window.Response&&(f.OfferReread||!f.Rivers.Any(t=>t.Seat!=0&&t.Highlighted));
            if(command==Command.Pon&&prediction.candidates.Length==0){
                move.NeedsConfirmation=true;
                Hint="SL 一致建议碰，碰后核对实际牌组";
            }else if(command==Command.Chi||command==Command.Pon){
                var selected=prediction.candidates.Single(c=>c[0]==best);
                move.CalledId=selected[1];
                move.SLPair=new[]{selected[2],selected[3]};
                Hint="SL 建议"+Hit.Name(command)+"，使用"+Tiles.Name(selected[2])+"、"+Tiles.Name(selected[3]);
            }else Hint="SL 建议"+Hit.Name(command);
            if(prediction.evidence!="")Hint+=" · "+prediction.evidence;
            if(f.DrawReview!="")Hint+=" · 已复核牌河";
            move.SLPass=command==Command.Pass&&!f.Waiting;
            return move;
        }
        int slot=f.Row.FindIndex(t=>!t.Disabled&&t.Id==best);
        if(slot<0||window==Window.AfterCall&&f.Groups[index].Forbids(best)){
            return Hold("slot");
        }
        Hint="SL 建议切"+Tiles.Name(best)+(prediction.head=="R"?"宣言立直":"");
        var discard=Tile(f,slot);
        discard.DrawReview=f.DrawReview;
        discard.ReviewedPlace=f.ReviewedPlace;
        if(f.DrawReview!="")Hint+=" · 已复核牌河";
        return discard;
    }

    Move Declaration(Frame expected,Frame current,List<HandTile> observed){
        if(policy==null||current.PossiblePrompt||current.Riichi[0]||current.Buttons.Count!=0)return null;
        // Keep the checked pre-click snapshot. Refresh disabled flags only after Vision.At
        // has verified every identity, rectangle and brightness on the new screenshot.
        var snapshot=expected.SLDeclaration(observed);
        var move=Suggest(snapshot,Window.RiichiDiscard);
        if(move!=null)move.State=expected.Signature;
        return move;
    }

    Move CutSL(Frame f,List<TileGroup> forbidden){
        int last=Decide.LastIndex(f,beforeCall);
        if(last==-2||last>=0&&forbidden.Any(g=>g!=f.Groups[last])||
            last<0&&forbidden.Any(g=>g.Ids.Length==3))return Hold("last_call");
        Window window=last>=0?Window.AfterCall:
            (passForDiscard==f.Signature||passedReachHand==f.Signature)?Window.DrawDiscard:Window.Draw;
        return Suggest(f,window,last);
    }
}
public partial class Frame {
    internal Frame ForReview(){
        var clone=(Frame)MemberwiseClone();
        clone.Replay=false;
        return clone;
    }
    internal Frame SLDeclaration(List<HandTile> now){
        var clone=(Frame)MemberwiseClone();
        clone.Buttons=new List<Hit>();
        clone.Row=Row.Select((t,i)=>new HandTile{Id=t.Id,Face=t.Face,Margin=t.Margin,Error=t.Error,
                                                Disabled=t.Disabled||now[i].Disabled}).ToList();
        return clone;
    }
}
}
