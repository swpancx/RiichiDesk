using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Text;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace RiichiDesk {
// One producer (the monitor thread). All file I/O runs on a bounded writer.
// The text writer sees only the local filename. StallImages owns PNG encoding.
internal sealed class MatchLog : IDisposable {
    const int Limit=1024*1024, Keep=10;
    readonly BlockingCollection<string> queue=new BlockingCollection<string>(256);
    readonly Queue<string> history=new Queue<string>();
    readonly object gate=new object();
    readonly string root;
    Thread worker;
    bool closed;
    volatile string failure="";
    int lost;
    public string Failure {get{return failure;}}
    public string Folder {get{return root;}}
    public MatchLog(string path=null){
        root=path??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                               "RiichiDesk",Release.Display,"Diagnostics");
    }
    public string Recent(){lock(gate)return string.Join(Environment.NewLine,history);}
    public void Write(string stage,string message){
        try{
            var text=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"\t"+stage+"\t"+
                (message??"").Replace("\r"," ").Replace("\n"," ");
            lock(gate){
                if(closed)return;
                if(history.Count>=180)history.Dequeue();
                history.Enqueue(text);
                if(worker==null){
                    worker=new Thread(Drain){IsBackground=true,Name="RiichiDesk local diagnostics"};
                    worker.Start();
                }
                if(!queue.TryAdd(text))Interlocked.Increment(ref lost);
            }
        }catch(Exception e){failure=e.GetType().Name;}
    }
    void Drain(){
        StreamWriter writer=null;
        try{
            foreach(string line in queue.GetConsumingEnumerable()){
                try{
                    if(writer==null||writer.BaseStream.Position>=Limit){
                        if(writer!=null){writer.Dispose();writer=null;}
                        Directory.CreateDirectory(root);
                        string name="desk-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".log";
                        writer=new StreamWriter(new FileStream(Path.Combine(root,name),FileMode.CreateNew,FileAccess.Write,FileShare.Read),
                            new UTF8Encoding(true)){AutoFlush=true};
                        writer.WriteLine("日麻手牌助手 "+Release.Version+"    本地诊断    牌面编号 0–33，赤五 34–36");
                        // Only rotate files produced by this writer. In-use files remain locked.
                        var files=new DirectoryInfo(root).EnumerateFiles("desk-*.log")
                            .Where(p=>System.Text.RegularExpressions.Regex.IsMatch(p.Name,@"^desk-\d{8}-\d{6}-\d{3}-[0-9a-f]{8}\.log$"))
                            .OrderByDescending(p=>p.LastWriteTimeUtc).Skip(Keep);
                        foreach(var file in files)try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                    int dropped=Interlocked.Exchange(ref lost,0);
                    if(dropped>0)writer.WriteLine("写入队列已满，省略 "+dropped+" 条");
                    writer.WriteLine(line);failure="";
                }catch(Exception e){
                    failure=e.GetType().Name;
                    try{if(writer!=null)writer.Dispose();}catch{}
                    writer=null;
                }
            }
        }catch(Exception e){failure=e.GetType().Name;}
        finally{try{if(writer!=null)writer.Dispose();}catch{}}
    }
    public void Dispose(){
        lock(gate){if(closed)return;closed=true;queue.CompleteAdding();}
        if(worker!=null&&worker.IsAlive)worker.Join(1300);
    }
}
public partial class Desk {
    readonly MatchLog journal=new MatchLog();
    readonly Button diagnosticButton=new Button();
    DateTime lastWatch;
    string watchKey="";
    int frameNo;
    bool wasPanel;
    void SetupDiagnostics(){
        captures=new StallImages(journal.Folder,text=>journal.Write("卡顿截图",text));
        diagnosticButton.Name="Diagnostics";
        StyleButton(diagnosticButton,"诊断日志",364,22,113,false);
        diagnosticButton.Click+=delegate{ShowLog();};
        Controls.Add(diagnosticButton);diagnosticButton.BringToFront();
        Disposed+=delegate{captures.Dispose();journal.Dispose();};
    }
    void ShowLog(){
        if(running)Stop("已暂停监控，可以查看诊断日志。");
        using(var dialog=new Form{Text="本地诊断日志 · "+Release.Display,ClientSize=new Size(895,520),
                                   StartPosition=FormStartPosition.CenterParent}){
            var note=new Label{Text="仅保存在本机。最多 10 份日志，卡顿截图在 Stalls 文件夹，保留最近 20 张。F7 不清空。"+
                (journal.Failure==""?"":"    写入失败 "+journal.Failure+"，可复制下方内容。"),AutoEllipsis=true};
            note.SetBounds(14,14,865,28);dialog.Controls.Add(note);
            var box=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,
                Font=F(10),Text=journal.Recent()};
            if(box.Text.Length==0)box.Text="本次还没有监控记录。可打开日志目录查看上次运行的文件。";
            box.SetBounds(14,45,867,402);dialog.Controls.Add(box);
            var path=new TextBox{Text=journal.Folder,ReadOnly=true};path.SetBounds(14,472,682,28);
            dialog.Controls.Add(path);
            var open=new Button{Text="打开日志目录"};open.SetBounds(707,462,174,40);
            open.Click+=delegate{
                try{
                    Directory.CreateDirectory(journal.Folder);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(journal.Folder){UseShellExecute=true});
                }catch(Exception e){note.Text="打开日志目录失败，仍可复制上方记录。"+e.GetType().Name;}
            };
            dialog.Controls.Add(open);
            dialog.Shown+=delegate{box.Select(box.TextLength,0);box.ScrollToCaret();};
            dialog.ShowDialog(this);
        }
    }
    void TraceEvent(string stage,string detail){
        journal.Write(stage,"#"+frameNo+" "+detail);
    }
    static string BoundsText(Rectangle a){return a.X+","+a.Y+","+a.Width+","+a.Height;}
    void TraceFrame(string stage,Frame f,Move m,TablePilot owner,string result,long elapsed,Size size){
        // Snapshot only value data before the next capture mutates the ledger.
        try{
            var now=DateTime.UtcNow;
            bool panel=f.PossiblePrompt||f.Buttons.Count>0||m!=null&&m.Kind==Command.Pair;
            string menu=string.Join("/",f.Buttons.Select(h=>Hit.Name(h.Kind)+"@"+BoundsText(h.Area)+
                "~"+(int)h.Error+(h.ContrastRecovered?"增强":"")));
            var pred=owner.prediction;
            string evidence=pred==null?"":pred.evidence;
            string why=pred==null?"":pred.reason;
            string details=f.DiagnosticDetails();
            if(f.Buttons.Any(h=>h.Kind==Command.Chi||h.Kind==Command.Pon||h.Kind==Command.Kan)){
                var places=f.Rivers.Concat(f.UnreadRiverPlaces).ToArray();
                var ends=places.Where(t=>t.Seat!=0&&!places.Any(r=>t.Seat==r.Seat&&RiverLedger.LaterPlace(r,t)));
                details+=" 河尾="+string.Join(",",ends.Take(6).Select(t=>t.Seat+"."+t.Id+(t.Highlighted?"*":"")+"@"+t.Position.X+"."+t.Position.Y))+
                    " 局风="+f.RoundWind+"/"+(f.Table==null?0:f.Table.HandNumber)+" 自风="+f.SeatWind+" 余牌="+f.ObservedWall+
                    owner.PonTrace(f);
            }
            string key=f.Signature+"|"+f.Valid+"|"+menu+"|"+result+"|"+why+"|"+owner.Hint+"|"+details+"|"+evidence;
            if(stage=="识别"){
                if(wasPanel&&!panel)TraceEvent("提示消失","手牌数="+f.Row.Count+" 副露="+f.Open);
                wasPanel=panel;
                if(key==watchKey&&(now-lastWatch).TotalMilliseconds<(panel?400:3000))return;
                lastWatch=now;watchKey=key;
            }
            string marks=string.Join(",",f.Rivers.Where(t=>t.Highlighted).Select(t=>t.Seat+"."+t.Id));
            string over=string.Join(",",f.Known.Select((count,i)=>count>4?i+"x"+count:"").Where(x=>x!=""));
            var chosen=m==null?"无":Hit.Name(m.Kind)+"@"+BoundsText(m.Area)+(m.Retry?" 重试":"");
            var ranks=pred==null?"":pred.head+" "+string.Join(",",pred.rank.Take(3));
            TraceEvent(stage,result+" 耗时="+elapsed+"ms 窗口="+size.Width+"x"+size.Height+
                " 手牌="+f.Signature+" 有效="+f.Valid+" 等待="+f.Waiting+" 立直="+f.Riichi[0]+
                " 牌河="+f.Rivers.Count+"+"+f.PastRiver.Length+" 未读="+f.UnreadRiverPlaces.Count+
                " 牌数冲突="+over+" 高亮="+marks+" 按钮="+menu+" 疑似遗漏="+f.PossiblePrompt+
                " 依据="+evidence+" SL="+ranks+" 动作="+chosen+" 原因="+why+" "+owner.Hint+
                (details==""?"":" 核对="+details)+
                (m!=null&&m.ResponseKey!=""?" 响应="+m.ResponseKey:""));
            diagnosticButton.Text=journal.Failure==""?"诊断日志":"日志写入异常";
        }catch(Exception e){TraceEvent("诊断异常",e.GetType().Name);}
    }
}
}
