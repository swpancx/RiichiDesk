using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using RiichiDesk.SL;

namespace RiichiDesk {
public partial class Desk {
    readonly Label engineState=new Label{Name="EngineState"};
    string shownSL="";
    void SetupSL(){
        LabelAt(engineState,"",29,65,710,32,11,true);
        try{
            pilot.ChangePolicy(OpenSL());
            engineState.ForeColor=Green;
        }catch(Exception ex){
            engineState.ForeColor=Color.Firebrick;
            engineState.Text="SL 模型加载失败，请检查 sl_model.onnx 和运行库后重新启动。";
            Log(ex.GetBaseException().Message);
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static IPolicy OpenSL(){
        return new OnnxPolicy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sl_model.onnx"));
    }
    void CloseSL(){
        var model=pilot.policy;pilot.ChangePolicy(null);
        if(model!=null)model.Dispose();
    }
    void PreviewSL(Frame f,Bitmap image){
        // The review copy never enters the live monitor or the click path.
        var preview=new TablePilot(strategy);
        preview.ChangePolicy(pilot.policy);
        var copy=f.ForReview();
        int index=Decide.LastIndex(copy);
        preview.prediction=Decide.Run(pilot.policy,strategy,copy,index>=0?Window.AfterCall:Window.Draw,index);
        DisplaySL(preview,f,image,null);
    }
    void DisplaySL(TablePilot owner,Frame f,Bitmap image,Move move){
        if(owner.policy==null)return;
        var result=owner.prediction;
        if(result==null||result.head=="skip"){
            string reason=result!=null?TablePilot.Explain(result.reason):owner.Hint;
            engineState.Text="SL 模型已加载 · "+(string.IsNullOrEmpty(reason)?
                (move!=null?Hit.Name(move.Kind):"等待可决策画面"):reason);
            if(shownSL!=""){
                choices.Clear();table.Items.Clear();shownSL="";lastKey="";
                PaintTiles(f,image,-1);
            }
            if(f.Valid&&!f.Waiting&&!f.Riichi[0]&&(result!=null||headline.Text.StartsWith("SL 建议")||headline.Text=="等待 SL 分析")){
                headline.Text=result==null?"等待牌桌确认":"本次未出牌";
                detail.Text=string.IsNullOrEmpty(reason)?"等待新的操作或手牌。":reason+(result==null?"":"，请手动确认。");
            }
            return;
        }
        bool action=result.head=="A";
        string title=action?(f.Waiting?"鸣牌响应":"自摸选择"):result.head=="R"?"立直宣言":"弃牌";
        string lead=action?new[]{"过","吃（来牌最小）","吃（来牌居中）","吃（来牌最大）","碰","杠","立直"}[result.rank[0]]:Tiles.Name(result.rank[0]);
        engineState.Text="SL 模型 · "+title+" · "+result.ms.ToString("F2")+" ms · "+lead+" "+result.probability[0].ToString("P1");
        if(!f.Valid)return;
        if(action){
            if(!f.Waiting){
                choices.Clear();table.Items.Clear();shownSL="";
                headline.Text="SL 建议"+lead;
                detail.Text="操作确认后，再根据当前手牌选择切牌。";
                PaintTiles(f,image,-1);
            }
            return;
        }
        if(f.Waiting)return;
        string key=f.AnalysisKey+"|"+result.head+"|"+string.Join(",",result.rank);
        if(shownSL==key&&lastKey==f.AnalysisKey)return;
        shownSL=key;
        headline.Text=(result.head=="R"?"立直宣言 · 切 ":"SL 建议切 ")+lead;
        detail.Text=string.Join("     ",result.rank.Take(3).Select((t,i)=>Tiles.Name(t)+" "+result.probability[i].ToString("P1")))+
            "     ·     按 SL 概率排序，点数和进张为辅助估算";
        choices=strategy.Describe(f,result.rank);
        table.Items.Clear();
        foreach(var choice in choices)AddRow(Tiles.Name(choice.Tile),choice);
        int slot=move!=null&&move.Kind==Command.Discard?move.Index:f.Row.FindIndex(t=>t.Id==result.rank[0]&&!t.Disabled);
        PaintTiles(f,image,slot);
    }
}
}
