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
    readonly ComboBox modelChoice=new ComboBox{Name="SLModel",DropDownStyle=ComboBoxStyle.DropDownList};
    readonly System.Collections.Generic.List<string> modelPaths=new System.Collections.Generic.List<string>();
    int loaded=-1;
    string ModelName {get{return loaded==0?"SL-v2":loaded<0?"SL":"SL-v1";}}
    void SetupSL(){
        LabelAt(engineState,"",29,65,506,32,10,true);
        modelChoice.SetBounds(540,67,211,28);Controls.Add(modelChoice);
        var root=AppDomain.CurrentDomain.BaseDirectory;
        var models=Path.Combine(root,"models");
        // Keep the default slot even when the file is missing. Never silently
        // enable automatic play with a different policy after a failed load.
        modelChoice.Items.Add("SL-v2 · 18 万场 第 4 轮");
        modelPaths.Add(Path.Combine(models,"SL-v2-E4.onnx"));
        modelChoice.Items.Add("SL-v1 · 5 万场 对照");
        modelPaths.Add(Path.Combine(root,"sl_model.onnx"));
        for(int rank=1;rank<=3;rank++)for(int epoch=1;epoch<=4;epoch++){
            string file=Path.Combine(models,"Top"+rank+"-E"+epoch+".onnx");
            if(!File.Exists(file))continue;
            modelChoice.Items.Add("SL-v1 · 18 万场 第 "+epoch+" 轮");
            modelPaths.Add(file);
        }
        modelChoice.SelectedIndexChanged+=delegate{
            int next=modelChoice.SelectedIndex;
            if(next==loaded||next<0)return;
            if(running){modelChoice.SelectedIndex=loaded;return;}
            LoadSL(next);
        };
        modelChoice.SelectedIndex=0;
    }
    void LoadSL(int index){
        IPolicy next;
        try{
            next=OpenSL(modelPaths[index],index==0);
        }catch(Exception ex){
            modelChoice.SelectedIndex=loaded;
            engineState.ForeColor=Color.Firebrick;
            engineState.Text=loaded<0?"SL 模型加载失败，请检查模型和运行库。":"新模型加载失败，已保留原模型。";
            Log(ex.GetBaseException().Message);return;
        }
        var old=pilot.policy;pilot.Reset();pilot.ChangePolicy(next);loaded=index;
        if(old!=null)old.Dispose();
        shownSL=lastKey="";engineState.ForeColor=Green;engineState.Text=ModelName+" 模型已加载";
        if(current.Valid){
            ShowFrame(current,"模型已切换",null);
            if(current.Waiting&&current.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Kan)){
                var review=new TablePilot(strategy);review.ChangePolicy(next);review.Observe(current);
                var move=review.Suggest(current,Window.Response);
                DisplaySL(review,current,null,move);
                status.Text=DescribeOffer(current,move,review);
            }
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static IPolicy OpenSL(string path,bool temporal){
        return new OnnxPolicy(path,temporal);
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
            engineState.Text=ModelName+" 已加载 · "+(string.IsNullOrEmpty(reason)?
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
        engineState.Text=ModelName+" · "+title+" · "+result.ms.ToString("F2")+" ms · "+lead+" "+
            (result.probability.Length==0?result.evidence:result.probability[0].ToString("P1"));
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
