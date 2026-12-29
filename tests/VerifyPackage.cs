using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
class VerifyPackage {
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var desk=asm.GetType("RiichiDesk.Desk",true);
        string expected=args[1];
        if(expected.Split('.').Length!=3||asm.GetName().Version.ToString()!=expected+".0"||
           Path.GetFileName(args[0])!="RiichiDesk-v"+expected+".exe")return 1;
        var info=System.Diagnostics.FileVersionInfo.GetVersionInfo(args[0]);
        if(info.FileVersion!=expected+".0"||info.ProductVersion!=expected)return 7;
        using(var form=(Form)Activator.CreateInstance(desk)){
            var log=desk.GetField("journal",Flags).GetValue(form);
            var folder=(string)log.GetType().GetProperty("Folder").GetValue(log,null);
            if(!folder.EndsWith(Path.Combine("RiichiDesk",expected,"Diagnostics")))return 8;
            var selector=(ComboBox)form.Controls.Find("SLModel",true)[0];
            if(form.Controls.Find("Diagnostics",true).Length!=1)return 6;
            if(selector.Items.Count!=5||selector.SelectedIndex!=0||!selector.Text.StartsWith("SL-v2"))return 3;
            var paths=(System.Collections.Generic.List<string>)desk.GetField("modelPaths",Flags).GetValue(form);
            if(paths.Count!=5||Path.GetFileName(paths[0])!="SL-v2-E4.onnx"||
               Path.GetFileName(paths[1])!="sl_model.onnx")return 9;
            for(int rank=1;rank<=3;rank++){
                int epoch=5-rank;
                if(Path.GetFileName(paths[rank+1])!="Top"+rank+"-E"+epoch+".onnx"||
                    selector.Items[rank+1].ToString()!="SL-v1 · 18 万场 第 "+epoch+" 轮")return 10;
            }
            if((int)desk.GetField("loaded",Flags).GetValue(form)!=0)return 11;
            Console.WriteLine("Startup "+selector.SelectedItem+" | "+Path.GetFileName(paths[0]));
            var label=(Label)desk.GetField("engineState",Flags).GetValue(form);
            var title=(Label)desk.GetField("headline",Flags).GetValue(form);
            bool hasLoop=false;
            foreach(Control c in form.Controls){
                if(c.Text=="自动连打")hasLoop=true;
                if(c.Text=="只开自动和牌"||c.Text=="模拟摸牌"||c.Text=="九种九牌"||c is ComboBox&&c!=selector)return 12;
            }
            if(!hasLoop)return 13;
            foreach(int i in new[]{0,1,2,3,4,0}){
                selector.SelectedIndex=i;
                if(selector.SelectedIndex!=i)return 4;
                var pilot=desk.GetField("pilot",Flags).GetValue(form);
                var policy=pilot.GetType().GetField("policy",Flags).GetValue(pilot);
                if((bool)policy.GetType().GetProperty("UsesRiverOrder").GetValue(policy,null)!=(i==0))return 14;
                desk.GetMethod("ShowDemo",Flags).Invoke(form,null);
                desk.GetMethod("ShowOpenDemo",Flags).Invoke(form,null);
                Console.WriteLine(form.Text+" | "+selector.SelectedItem+" | "+label.Text+" | "+title.Text);
                if(!label.Text.StartsWith(i==0?"SL-v2":"SL-v1"))return 15;
                if(!label.Text.Contains("ms")||!title.Text.StartsWith("SL")||!form.Text.Contains(" "+expected+" 版"))return 2;
                desk.GetMethod("ResetTable",Flags).Invoke(form,null);
                if(selector.SelectedIndex!=i||(int)desk.GetField("loaded",Flags).GetValue(form)!=i)return 5;
            }
            desk.GetMethod("CloseSL",Flags).Invoke(form,null);
        }
        return 0;
    }
}
