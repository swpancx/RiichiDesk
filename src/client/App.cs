using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyVersion(RiichiDesk.Release.Version)]
[assembly: AssemblyFileVersion(RiichiDesk.Release.Version)]
[assembly: AssemblyInformationalVersion(RiichiDesk.Release.Display)]
[assembly: AssemblyTitle("日麻手牌助手 " + RiichiDesk.Release.Display + " 版 · SL")]
[assembly: AssemblyProduct("RiichiDesk " + RiichiDesk.Release.Display)]

namespace RiichiDesk {
sealed class TableHint : Form {
    public TableHint(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        BackColor=Color.FromArgb(33,44,39);ForeColor=Color.White;Font=new Font("Microsoft YaHei UI",10);
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
    }
    public void Display(Rectangle game,string message){
        if(string.IsNullOrEmpty(message)){if(Visible)Hide();return;}
        Size size=TextRenderer.MeasureText(message,Font);
        int width=Math.Min(game.Width,Math.Max(180,size.Width+24)),height=size.Height+12;
        int top=game.Top-height;
        int left=game.Left+(game.Width-width)/2;
        var screen=Screen.FromRectangle(game).WorkingArea;
        if(top<screen.Top){
            // Stay clear of the response and combination rows during recapture.
            if(game.Bottom+height<=screen.Bottom)top=game.Bottom;
            else{
                width=Math.Min(width,Math.Max(120,game.Width/2));
                height=Math.Min(game.Height/8,TextRenderer.MeasureText(message,Font,new Size(width-12,int.MaxValue),TextFormatFlags.WordBreak).Height+12);
                left=game.Left+(game.Width-width)/2;top=game.Top;
            }
        }
        var bounds=new Rectangle(left,top,width,height);
        if(Bounds!=bounds)Bounds=bounds;
        if(Text!=message){Text=message;Invalidate();}
        if(!Visible)Show();
    }
}
public partial class Desk : Form {
    static readonly Color Paper=Color.FromArgb(247,247,241), Ink=Color.FromArgb(29,46,38),
        Green=Color.FromArgb(28,95,70), Muted=Color.FromArgb(80,99,87), Line=Color.FromArgb(217,224,214);
    readonly Vision vision=new Vision();readonly Strategy strategy=new Strategy();
    readonly ButtonReader buttonReader=new ButtonReader();
    readonly SceneReader scenes=new SceneReader();
    readonly RiverLedger rivers=new RiverLedger();
    readonly TablePilot pilot;
    readonly TableHint tip=new TableHint();
    readonly Label source=new Label(),headline=new Label(),detail=new Label(),status=new Label();
    readonly PictureBox strip=new PictureBox();
    readonly ListView table=new ListView();
    readonly Timer timer=new Timer();readonly Bitmap atlas=Vision.Asset("atlas.png");
    readonly Button simulate=new Button();
    readonly ComboBox pick=new ComboBox();
    Frame current=new Frame();List<Choice> choices=new List<Choice>();
    IntPtr target,lastOffered;DateTime nextSearch;bool running,automatic,binding,hotkey,switchOnly;
    string lastKey="",recentOffer="";Rectangle lastBounds;bool resetKey,interrupted,resumeAuto;
    public string LogFolder;DateTime lastSample,attachUntil;
    readonly Queue<string> decisions=new Queue<string>();
    void RecordDiscard(Frame f,Move sent){
        if(sent.Kind!=Command.Discard){
            if(decisions.Count>=128)decisions.Dequeue();
            decisions.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  "+Hit.Name(sent.Kind)+"    "+engineState.Text);
            return;
        }
        if(sent.Index<0||sent.Index>=f.Row.Count)return;
        string summary="当前未显示候选";
        if(choices.Count>0&&lastKey==f.AnalysisKey){
            summary=string.Join("，",choices.Take(3).Select(a=>Tiles.Name(a.Tile)+"（"+Distance(a.Distance)+
                "，进张 "+a.Outs+"，估值 "+a.Adjusted.ToString("F0")+"）"))+" "+choices[0].Reason;
        }
        string[] seats={"自己","上家","对家","下家"};
        var line=DateTime.Now.ToString("HH:mm:ss")+"  点击第 "+(sent.Index+1)+" 张 "+Tiles.Name(f.Row[sent.Index].Id)+
            "  "+sent.Area+"  余牌 "+f.EstimatedWall+"\r\n手牌  "+Names(f.Ids)+"    副露  "+Names(f.Meld)+
            "\r\n立直  "+string.Join(" ",seats.Where((s,i)=>f.Riichi[i]))+
            "    不可选  "+Names(f.Row.Where(t=>t.Disabled).Select(t=>t.Id))+
            "\r\n引擎  "+engineState.Text+"\r\n建议  "+summary+"\r\n公开牌面与本手编码  "+f.AnalysisKey;
        if(decisions.Count>=128)decisions.Dequeue();
        decisions.Enqueue(line);
    }
    void ShowDecisions(){
        using(var dialog=new Form{Text="出牌记录 v"+Release.Display,ClientSize=new Size(830,470),
            StartPosition=FormStartPosition.CenterParent}){
            var box=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Font=F(10),
                Text="最近 128 次自动操作，最新在前。点击不代表游戏已接受。关闭助手后清空。可按 Ctrl+A、Ctrl+C 复制。\r\n\r\n"+
                    (decisions.Count==0?"还没有自动切牌记录。":string.Join("\r\n\r\n",decisions.Reverse()))};
            dialog.Controls.Add(box);box.Select(0,0);dialog.ShowDialog(this);
        }
    }
    void Log(string s){if(LogFolder!=null)File.AppendAllText(Path.Combine(LogFolder,"session.txt"),DateTime.Now.ToString("HH:mm:ss")+" "+s+Environment.NewLine);}
    public void FollowCurrent(){
        WindowState=FormWindowState.Minimized;Arm(true);
        attachUntil=DateTime.UtcNow.AddSeconds(55);Log(running?"正在查找雀魂窗口":status.Text);
    }
    Font F(float n,bool bold=false){return new Font("Microsoft YaHei UI",n*1.4f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    public Desk() {
        pilot=new TablePilot(strategy);
        Text="日麻手牌助手 "+Release.Display+" 版 · SL";BackColor=Paper;ForeColor=Ink;Font=F(10);AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(980,680);MinimumSize=new Size(940,675);StartPosition=FormStartPosition.CenterScreen;
        var title=new Label();LabelAt(title,Text,26,15,334,45,19,true);
        SetupDiagnostics();
        AddButton("只开自动和牌",490,22,136,delegate{Arm(true,true);},false);
        AddButton("出牌记录",774,64,136,ShowDecisions,false);
        var policyLabel=new Label();LabelAt(policyLabel,"九种九牌",640,32,80,28,11,true);
        var policy=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};policy.SetBounds(726,30,184,29);
        policy.Items.AddRange(new object[]{"按起手选择","优先流局","优先做国士无双"});policy.SelectedIndex=0;Controls.Add(policy);
        policy.SelectedIndexChanged+=delegate{
            strategy.OpeningPolicy=(OpeningPreference)policy.SelectedIndex;
            if(current.Valid)ShowFrame(current,"九种九牌策略已更新",null);
        };
        SetupSL();
        AddButton("导入截图",28,108,105,delegate{OpenFile();},true);
        AddButton("观察窗口",142,108,105,delegate{Arm(false);},false);
        AddButton("自动打本场",256,108,105,delegate{Arm(true);},false);
        AddButton("停止  F8",370,108,105,delegate{Stop("已停止。");},false);
        AddButton("载入示例",484,108,105,delegate{ShowDemo();},false);
        AddButton("副露示例",598,108,105,delegate{
            Stop("");using(var b=Vision.Asset("open-demo.png"))ShowFrame(vision.Read(b),"实桌示例  ·  吃牌后摸入五万",b);
            status.Text="手牌和右下角副露取自同一帧。";
        },false);
        AddButton("查看牌河",712,108,105,delegate{
            string[] seats={"自己","上家","对家","下家"};
            var rows=seats.Select((seat,i)=>{
                var tiles=current.Rivers.Where(t=>t.Seat==i).Select(t=>t.Id).ToArray();
                var groups=i==0?current.Groups:current.OpponentGroups.Where(g=>g.Seat==i);
                return seat+(current.Riichi[i]?"（已立直）":"")+"　舍牌 "+tiles.Length+" 张　"+Names(tiles)+
                    (groups.Any()?"　面子　"+string.Join(" / ",groups.Select(g=>Names(g.Ids))):"");
            }).ToList();
            if(current.PastRiver.Length>0)rows.Add("先前已见、当前未显示　"+Names(current.PastRiver));
            MessageBox.Show(this,string.Join(Environment.NewLine,rows),"本局已识别的舍牌",MessageBoxButtons.OK,MessageBoxIcon.Information);
        },false);
        AddButton("重置  F7",826,108,92,delegate{
            ResetTable();
            // The click itself can take focus before the next monitor tick.
            if(running&&!binding&&Desktop.GetForegroundWindow()==Handle)Desktop.Activate(target);
        },false);
        LabelAt(source,"",29,169,884,25,10,true);
        strip.SetBounds(28,202,924,105);strip.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        strip.BackColor=Color.FromArgb(226,233,223);strip.SizeMode=PictureBoxSizeMode.Zoom;Controls.Add(strip);
        LabelAt(headline,"",28,323,540,43,20,true);headline.ForeColor=Green;
        LabelAt(detail,"",30,372,902,52,10,false);detail.ForeColor=Muted;
        pick.DropDownStyle=ComboBoxStyle.DropDownList;pick.SetBounds(644,332,76,30);pick.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        for(int i=0;i<37;i++)pick.Items.Add(Tiles.Name(i));pick.SelectedIndex=6;Controls.Add(pick);
        StyleButton(simulate,"模拟摸牌",730,327,108,false);simulate.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        simulate.Click+=delegate{Simulate();};
        table.View=View.Details;table.FullRowSelect=true;table.HeaderStyle=ColumnHeaderStyle.Nonclickable;table.ShowItemToolTips=true;
        table.BorderStyle=BorderStyle.FixedSingle;table.Font=F(10);table.Scrollable=true;
        table.SetBounds(28,437,924,175);table.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        table.Columns.Add("切牌",64);table.Columns.Add("切后向听",76);table.Columns.Add("有效进张",78);table.Columns.Add("估计和率",78);table.Columns.Add("平均打点",76);table.Columns.Add("进攻期望",77);table.Columns.Add("本切估损",77);table.Columns.Add("攻守估值",77);table.Columns.Add("进张牌种",300);
        table.BackColor=Color.White;table.ForeColor=Ink;Controls.Add(table);
        LabelAt(status,"",29,624,924,48,9,false);status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;status.ForeColor=Muted;
        timer.Interval=200;timer.Tick+=delegate{Tick();};
        FormClosed+=delegate{CloseSL();timer.Stop();timer.Dispose();tip.Dispose();if(hotkey)Desktop.UnregisterHotKey(Handle,1);if(resetKey)Desktop.UnregisterHotKey(Handle,2);atlas.Dispose();if(strip.Image!=null)strip.Image.Dispose();};
        ShowDemo();
    }
    void LabelAt(Label l,string t,int x,int y,int w,int h,float size,bool bold){
        l.SetBounds(x,y,w,h);l.Text=t;l.Font=F(size,bold);l.AutoEllipsis=true;Controls.Add(l);
    }
    void StyleButton(Button b,string t,int x,int y,int w,bool accent){
        b.SetBounds(x,y,w,39);b.Text=t;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=accent?Green:Line;
        b.BackColor=accent?Green:Color.White;b.ForeColor=accent?Color.White:Ink;b.Cursor=Cursors.Hand;Controls.Add(b);
    }
    void AddButton(string t,int x,int y,int w,Action click,bool accent){
        var b=new Button();StyleButton(b,t,x,y,w,accent);b.Click+=delegate{click();};
    }
    void Stop(string message){
        if(running)TraceEvent("停止",string.IsNullOrEmpty(message)?"监控结束":message);
        modelChoice.Enabled=true;
        interrupted=false;
        tip.Hide();running=false;binding=false;automatic=false;timer.Stop();target=lastOffered=IntPtr.Zero;scenes.Reset();rivers.Reset();vision.ClearBoardCache();
        if(hotkey){Desktop.UnregisterHotKey(Handle,1);hotkey=false;}
        if(resetKey){Desktop.UnregisterHotKey(Handle,2);resetKey=false;}
        simulate.Enabled=pick.Enabled=current.Valid&&current.Waiting;status.Text=message;
        if(message!="")Log(message);
        if(LogFolder!=null&&message!="")BeginInvoke(new Action(Close));
    }
    void ResetTable(){
        TraceEvent("重置","清空当前牌桌和待执行动作，保留日志及模型");
        wasPanel=false;watchKey="";
        bool reconnect=interrupted;
        tip.Hide();pilot.Reset();scenes.Reset();rivers.Reset();vision.ClearBoardCache();lastBounds=Rectangle.Empty;recentOffer="";
        shownSL="";

        ShowFrame(new Frame(),"已重置",null);status.Text=running?"已清除记牌和待执行动作，正在重新读取牌桌。":"已清除本局。选择观察窗口或自动打本场可重新连接。";
        if(reconnect)Arm(resumeAuto,switchOnly);
    }
    void ShowDemo(){
        Stop("");using(var b=Vision.Asset("demo.png"))ShowFrame(vision.Read(b),"示例手牌  ·  来自所附截图",b);
        status.Text="选择一张牌并点击「模拟摸牌」，可以查看摸牌后的切牌候选。";
    }
    void OpenFile(){
        Stop("");using(var dialog=new OpenFileDialog {Filter="截图文件|*.png;*.jpg;*.jpeg;*.bmp",Title="选择完整的牌桌截图"}){
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            try{using(var raw=new Bitmap(dialog.FileName))using(var b=new Bitmap(raw)){
                    var f=ReadTable(b);ShowFrame(f,"截图  ·  "+Path.GetFileName(dialog.FileName),b);
                    var review=new TablePilot(strategy);review.ChangePolicy(pilot.policy);review.Observe(f);
                    var plan=review.Plan(b,vision,f);if(!f.Replay)DisplaySL(review,f,b,plan);
                    frameNo++;TraceFrame("导入",f,plan,review,"仅分析",0,b.Size);
                    string prompt=DescribeOffer(f,plan,review);
                    status.Text=prompt!=""?prompt:"本地截图分析。进张已扣除手牌、各家已识别的面子和舍牌。";
                }
            }catch(Exception e){status.Text="截图读取失败。"+e.Message;}
        }
    }
    void Simulate(){
        if(running||!current.Valid||!current.Waiting)return;
        int id=pick.SelectedIndex;
        if(current.Known[Tiles.Base(id)]>=4){status.Text="已见四张同种牌，请选择其他摸牌。";return;}
        var f=new Frame{Table=current.Table,KokushiRoute=current.KokushiRoute,ObservedWall=current.ObservedWall<0?-1:Math.Max(0,current.ObservedWall-1),SeatWind=current.SeatWind,RoundWind=current.RoundWind,Meld=current.Meld,Groups=current.Groups,Rivers=current.Rivers,PastRiver=current.PastRiver,
            OpponentGroups=current.OpponentGroups,Riichi=current.Riichi,PassedAfterRiichi=current.PassedAfterRiichi,EarlierDiscards=current.EarlierDiscards,Indicators=current.Indicators,FlashDora=current.FlashDora,FullPanel=current.FullPanel};f.Row.AddRange(current.Row);f.Row.Add(new HandTile{Id=id,Margin=1});
        ShowFrame(f,"模拟摸牌  ·  摸入"+Tiles.Name(id),null);
        status.Text="模拟结果。点击「载入示例」或「导入截图」可重新选择摸牌。";
    }
    static string Distance(int n){return n==0?"听牌":n+" 向听";}
    static string Names(IEnumerable<int> ids){return string.Join("  ",ids.Select(Tiles.Name));}
    void ShowFrame(Frame f,string origin,Bitmap b){
        shownSL="";current=f;
        if(pilot.policy!=null)engineState.Text="SL 模型已加载 · 等待可决策画面";
        source.Text=origin+(f.Table.Scores==null?"":"  ·  "+(f.Table.HandNumber>0?Tiles.Name(f.RoundWind)+f.Table.HandNumber+"局  ":"")+"本家 "+f.Table.Scores[0]+" 点")+(f.Replay?"  ·  牌谱回放":"")+"     |     "+f.Row.Count+" 张";
        if(f.Open!=0)source.Text+="     |     副露 "+string.Join("  /  ",f.Groups.Select(g=>Names(g.Ids)));
        if(f.Valid&&f.Row.Any(t=>t.Disabled))source.Text+="     |     灰牌 "+f.Row.Count(t=>t.Disabled)+" 张";
        if(f.Valid)source.Text+="     |     舍牌 "+f.RiverIds.Length+" 张　对手面子 "+f.OpponentGroups.Count+" 组";
        if(f.Indicators.Length>0)source.Text+="　指示 "+Names(f.Indicators)+" → 宝牌 "+Names(f.Indicators.Select(Tiles.DoraAfter));
        if(!f.FullPanel&&f.FlashDora.Length>0)source.Text+="　闪光 "+Names(f.FlashDora);
        lastKey=f.Valid?f.AnalysisKey:"";choices.Clear();table.Items.Clear();
        simulate.Enabled=pick.Enabled=!running&&f.Valid&&f.Waiting;
        if(!f.Valid){
            headline.Text=f.Row.Count==0?"等待完整手牌":"手牌识别待确认";
            int expected=(14-f.Row.Count)/3;
            detail.Text=f.Row.Count==0?"请使用能看清底部整排手牌的完整窗口或截图。":
                f.Row.Any(t=>!t.Accepted)?"有 "+f.Row.Count(t=>!t.Accepted)+" 张手牌看不清，请移开遮挡。":
                expected>f.Open?"读到 "+f.Row.Count+" 张手牌，和右下角的副露数量不符。请检查遮挡或等待动画结束。":
                "请检查手牌和右下角的各组副露是否清晰。";
        }else{
            int[] c=Tiles.Counts(f.Ids);int n=strategy.Shanten(c,f.Open);
            if(Strategy.NineTerminalsOpening(f)&&!strategy.PursueOrphans(f)&&n>=0){
                headline.Text="九种九牌 · 建议流局";detail.Text="首巡有至少九种不同的幺九牌，等待流局按钮。";
            }else if(f.Waiting){
                var a=strategy.EvaluateWaiting(f);headline.Text=Distance(n)+"   ·   等待摸牌";
                detail.Text=Acceptance(a);
                if(!f.Closed){a.YakuDistance=strategy.OpenYakuDistance(f,c,f.Known);detail.Text+=YakuNote(a);}
                AddRow("待摸牌",a);
            }else if(n==-1&&(strategy.ScoringDraw(f)||f.Buttons.Any(h=>h.Kind==Command.Tsumo))){
                headline.Text="手牌已成和牌形";detail.Text="自动模式优先选择客户端显示的和牌按钮。";
            }else if(f.Riichi[0]){
                headline.Text="自己已立直";detail.Text="等待自摸或荣和。普通摸牌只可摸切。";
            }else{
                headline.Text=pilot.policy==null?"SL 模型未加载":"等待 SL 分析";
                detail.Text=pilot.policy==null?"请检查模型和运行库后重新启动。":"正在确认可以切出的手牌。";
            }
        }
        PaintTiles(f,b,-1);
        if(!running&&pilot.policy!=null&&f.Valid&&!f.Waiting&&!f.Riichi[0]&&
            !Strategy.NineTerminalsOpening(f)&&!f.Buttons.Any(h=>h.Kind==Command.Ron||h.Kind==Command.Tsumo))PreviewSL(f,b);
    }
    static string Acceptance(Choice a){
        if(a.TenpaiDraws!=null)return "可进有役听牌 "+a.TenpaiDraws.Count+" 种，按可见牌最多 "+a.TenpaiOuts+" 枚。";
        if(a.Distance!=0)return a.Draws.Count+" 种进张，按可见牌最多 "+a.Outs+" 枚。";
        return "通常可和 "+a.WinningDraws.Count()+" 种，按可见牌最多 "+a.WinningOuts+" 枚。"+
            "荣和 "+WaitNames(a.RonDraws)+"，自摸 "+WaitNames(a.TsumoDraws)+"。";
    }
    static string WaitNames(IEnumerable<int> ids){return ids.Any()?Names(ids):"无";}
    static string YakuNote(Choice a){
        if(a.Distance==0&&a.WinningOuts>0||a.TenpaiOuts>0)return "";
        if(a.YakuDistance>=13)return " 目前未找到常见副露役的和牌路线。";
        return a.YakuDistance>a.Distance?" 按常见副露役估算，有役路线仍为 "+a.YakuDistance+" 向听。":"";
    }
    void AddRow(string first,Choice a){
        bool estimate=first!="待摸牌";
        var row=new ListViewItem(new[]{first,Distance(a.Distance),(a.Distance==0?a.WinningOuts:a.TenpaiDraws!=null?a.TenpaiOuts:a.Outs)+" 枚",estimate?a.WinChance.ToString("P1"):"—",
            estimate&&a.WinChance>0?a.WinPoints.ToString("F0"):"—",estimate?a.Expected.ToString("F0"):"—",
            estimate&&(choices.Any(c=>c.ExpectedLoss>0)||current.Riichi.Skip(1).Any(r=>r))?a.ExpectedLoss.ToString("F0"):"—",estimate?a.Adjusted.ToString("F0"):"—",Names(a.Distance==0?a.WinningDraws:a.TenpaiDraws??a.Draws)});
        row.ToolTipText=(a.Distance==0?Acceptance(a)+" 流局听牌形 "+WaitNames(a.Draws):a.TenpaiDraws!=null?Acceptance(a)+Names(a.TenpaiDraws):Names(a.Draws))+YakuNote(a);
        if(estimate&&(a.ExpectedLoss>0||current.Riichi.Skip(1).Any(r=>r)))row.ToolTipText+="　本切估计放铳率 "+a.DealInChance.ToString("P1");
        if(a.FirstWinCredit>0)row.ToolTipText+="　抢先和牌可少付对手自摸，估值 +"+a.FirstWinCredit.ToString("F0")+" 点";
        if(a.DeclarationCost>0)row.ToolTipText+="　追立时的立直棒及后续摸切估损 "+a.DeclarationCost.ToString("F0")+" 点";
        if(!string.IsNullOrEmpty(a.Reason))row.ToolTipText+="　"+a.Reason;
        if(a.FollowUpLoss>0)row.ToolTipText+="　通过本切后，后续防守估损 "+a.FollowUpLoss.ToString("F0")+" 点";
        if(a.ExchangeGain>0)row.ToolTipText+="　同分比较用的换牌收益约 "+a.ExchangeGain.ToString("F0")+" 点";
        if(a.NextOuts>0)row.ToolTipText+="　一向听平均进张 "+a.NextOuts.ToString("F1")+" 枚";
        if(a.UpgradeOuts>0)row.ToolTipText+="　未进张时，改良后平均多 "+a.UpgradeOuts.ToString("F1")+" 枚有效牌";
        if(a.PreferDama)row.ToolTipText+="　默听最低荣和 "+a.MinimumDamaRon+" 点";
        if(a.DrawTenpaiCredit>0)row.ToolTipText+="　预计流局听牌收益 +"+a.DrawTenpaiCredit+" 点";
        if(table.Items.Count==0)row.BackColor=Color.FromArgb(235,245,235);table.Items.Add(row);
    }
    void PaintTiles(Frame f,Bitmap original,int selected){
        var view=new Bitmap(924,105);
        using(var g=Graphics.FromImage(view))using(var font=F(10,true)){
            g.Clear(Color.FromArgb(226,233,223));
            for(int i=0;i<f.Row.Count;i++){
                var t=f.Row[i];int x=12+i*64;var dest=new Rectangle(x,6,55,76);
                if(!t.Accepted){g.FillRectangle(Brushes.WhiteSmoke,dest);g.DrawString("待识别",font,Brushes.DimGray,x+4,36);continue;}
                if(original!=null&&!t.Face.IsEmpty)g.DrawImage(original,dest,t.Face,GraphicsUnit.Pixel);
                else g.DrawImage(atlas,dest,new Rectangle(t.Id%9*88+2,t.Id/9*142+15,84,125),GraphicsUnit.Pixel);
                if(i==selected)using(var pen=new Pen(Green,3))g.DrawRectangle(pen,dest);
                if(f.Bonus(t.Id)>0)g.FillRectangle(Brushes.Goldenrod,dest.Left,dest.Bottom-4,dest.Width,4);
                g.DrawString(t.Accepted?Tiles.Name(t.Id):"？",font,t.Accepted?Brushes.DarkSlateGray:Brushes.DarkRed,x,82);
            }
        }
        var old=strip.Image;strip.Image=view;if(old!=null)old.Dispose();
    }
    void Arm(bool click,bool onlyWin=false){
        if(click&&!onlyWin&&pilot.policy==null){
            status.Text="SL 模型未加载，无法开启自动打本场。请检查模型和运行库后重新启动。";return;
        }
        Stop("");hotkey=Desktop.RegisterHotKey(Handle,1,0,119);
        switchOnly=onlyWin;
        if(click&&!hotkey){status.Text="F8 已被占用。请释放该快捷键，再开启自动操作。";return;}
        resetKey=Desktop.RegisterHotKey(Handle,2,0x4000,118);
        running=true;automatic=click;binding=true;pilot.Reset();lastKey=recentOffer="";simulate.Enabled=pick.Enabled=modelChoice.Enabled=false;
        frameNo=0;wasPanel=false;watchKey="";
        TraceEvent("启动",(onlyWin?"仅自动和牌":click?"自动打本场":"仅观察")+" 模型="+modelChoice.Text);
        nextSearch=DateTime.MinValue;timer.Interval=200;status.Text="正在查找雀魂窗口…";timer.Start();
    }
    bool BindGame(){
        var front=Desktop.GetForegroundWindow();
        if(front!=Handle&&Desktop.Game(front)){
            target=front;binding=false;lastBounds=Rectangle.Empty;
            Log("已绑定 "+Desktop.Title(target));return true;
        }
        if(LogFolder!=null&&DateTime.UtcNow>=attachUntil){Stop("等待雀魂前台窗口超时。");return false;}
        if(DateTime.UtcNow<nextSearch)return false;
        nextSearch=DateTime.UtcNow.AddSeconds(1);
        var games=Desktop.FindGames();games.Remove(Handle);
        if(games.Count==1){
            status.Text="已找到 "+Desktop.Title(games[0])+"，等待游戏进入前台。";
            if(front==Handle&&lastOffered!=games[0]){
                lastOffered=games[0];Desktop.Activate(games[0]);
            }
        }else{
            lastOffered=IntPtr.Zero;
            status.Text=games.Count==0?"正在等待雀魂窗口打开。":"检测到多个雀魂窗口，请切到要使用的牌桌。";
        }
        return false;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312&&m.WParam.ToInt32()==2){ResetTable();return;}
        if(m.Msg==0x312 && m.WParam.ToInt32()==1){Stop("F8 已停止监控和自动切牌。");return;}base.WndProc(ref m);
    }
    Frame ReadTable(Bitmap b){
        var f=vision.Read(b);f.Buttons=buttonReader.Read(b,out f.PossiblePrompt,f);
        vision.RecheckSideRanks(b,f);
        vision.RecheckOfferFaces(b,f);
        vision.RecheckDrawCounts(b,f);
        return f;
    }
    Frame RepairTable(Bitmap image,Frame raw){
        var current=pilot.Repair(image,vision,raw);
        if(!raw.Valid&&current.Valid){
            // Initial vision skipped both reviews on a partial meld. Re-run
            // against this same capture without modifying the cached lists.
            current.Rivers=current.Rivers.ToList();
            current.UnreadRiverPlaces=current.UnreadRiverPlaces.ToList();
            vision.RecheckSideRanks(image,current);
            vision.RecheckOfferFaces(image,current);
            vision.RecheckDrawCounts(image,current);
        }
        return current;
    }
    public static string DescribeOffer(Frame f,Move move,TablePilot pilot){
        if(f.Replay)return "";
        string menu=string.Join(" / ",f.Buttons.Where(h=>h.Kind<=Command.Pass).OrderBy(h=>h.Area.Left).Select(h=>Hit.Name(h.Kind)));
        if(pilot.NeedsManual&&menu!="")return menu+"　·　按钮仍在，请手动选择";
        string hint=pilot.Hint;
        if(menu=="")return hint??"";
        return menu+"　·　"+(!string.IsNullOrEmpty(hint)?hint:move==null?"请手动选择":"建议"+Hit.Name(move.Kind));
    }
    void Tick(){
        try{
            timer.Interval=200;
            if(binding&&!BindGame())return;
            if(Desktop.GetForegroundWindow()!=target||!Desktop.Game(target)){
                resumeAuto=automatic;Stop("目标窗口已切换。点击重置可清空本局并重新连接。"+(recentOffer==""?"":Environment.NewLine+"上次操作　"+recentOffer));interrupted=true;return;
            }
            Rectangle bounds=Desktop.Bounds(target);
            frameNo++;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            if(bounds!=lastBounds){pilot.Moved();scenes.Reset();lastKey="";lastBounds=bounds;}
            using(var b=Desktop.Capture(bounds)){
                bool changed;
                Frame f=RepairTable(b,scenes.Read(b,ReadTable,out changed).ForTick());
                bool result=f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||h.Kind==Command.Ended);
                if(result){
                    rivers.Reset();scenes.Reset();vision.ClearBoardCache();
                    if(current.Row.Count!=0)ShowFrame(new Frame(),"本局结束",null);
                }else {rivers.Update(f);rivers.ObserveGlints(f,b);}
                if(LogFolder!=null&&(DateTime.Now-lastSample).TotalSeconds>=3){
                    lastSample=DateTime.Now;
                    Log("画面 "+f.Row.Count+" 张 / "+(f.Valid?"已识别":"待识别")+" / "+string.Join(",",f.Buttons.Select(h=>Hit.Name(h.Kind))));
                }
                string origin=switchOnly?"只开自动和牌":automatic?"自动打本场":"观察窗口";
                if(switchOnly&&f.Buttons.Any(h=>h.Kind==Command.Finish)){Stop("本场结束，请手动确认。");return;}
                if(f.Buttons.Any(h=>h.Kind==Command.Ended)){Stop("雀魂提示之前的对局已结束。");return;}
                pilot.Observe(f);
                if(!result&&(f.Valid!=current.Valid||f.Replay!=current.Replay||(f.Valid?f.AnalysisKey!=lastKey:changed)))ShowFrame(f,origin,b);
                if(f.Replay&&automatic){Stop("检测到牌谱回放，自动切牌已停止。");return;}
                var move=automatic?pilot.PlanAutomatic(b,vision,f,switchOnly):pilot.Plan(b,vision,f);
                DisplaySL(pilot,f,b,move);
                if(automatic&&pilot.AutoWinStatus!="")origin+="  ·  "+pilot.AutoWinStatus;
                string prompt=DescribeOffer(f,move,pilot);tip.Display(bounds,prompt);
                if(prompt!="")recentOffer=prompt;
                string action=move!=null?(move.Kind==Command.Discard?"切牌":Hit.Name(move.Kind)):
                    switchOnly?(pilot.AutoWinStatus==""?"等待开局并识别左侧「和」":"其他操作由你完成"):
                    f.Valid&&f.Waiting?"手牌已读，等待摸牌或鸣牌提示":"等待读到稳定的操作或手牌";
                bool ready=automatic&&pilot.Ready(move,f,true);
                string decision=!automatic?"仅观察":ready?"等待复核":move==null?"未执行":"等待稳定或防重复";
                TraceFrame("识别",f,move,pilot,decision,clock.ElapsedMilliseconds,b.Size);
                if(!ready){
                    status.Text=origin+"  ·  "+(prompt!=""?prompt:action)+"     F8 停止";return;
                }
                // Re-read the live geometry after strategy evaluation to account
                // for a moved window, a transition, or a click by the user.
                if(Desktop.Bounds(target)!=bounds||Desktop.GetForegroundWindow()!=target){
                    TraceEvent("取消","焦点或窗口位置改变");return;
                }
                using(var check=Desktop.Capture(bounds)){
                    Frame fresh=RepairTable(check,ReadTable(check));
                    rivers.Project(fresh);
                    var verify=pilot.PlanAutomatic(check,vision,fresh,switchOnly);
                    DisplaySL(pilot,fresh,check,verify);
                    string mismatch=TablePilot.Recheck(move,verify,switchOnly);
                    TraceFrame("复核",fresh,verify,pilot,mismatch==""?"通过":mismatch,clock.ElapsedMilliseconds,check.Size);
                    if(mismatch!=""){
                        if(prompt!="")tip.Display(bounds,"画面已变化，请确认当前选项");return;
                    }
                    string reason;
                    if(!Desktop.Click(target,bounds,verify.Area,out reason)){
                        TraceEvent("点击失败",Hit.Name(verify.Kind)+" "+reason);
                        status.Text=reason;Log(reason);if(prompt!=""){recentOffer="请手动"+Hit.Name(verify.Kind)+"　·　"+reason;tip.Display(bounds,recentOffer);}timer.Interval=100;return;
                    }
                    timer.Interval=200;
                    TraceEvent("点击已发出",Hit.Name(verify.Kind)+" "+BoundsText(verify.Area)+" 耗时="+clock.ElapsedMilliseconds+"ms，等待牌桌确认");
                    RecordDiscard(fresh,verify);
                    pilot.Sent(verify,fresh,check);
                    if(verify.Kind<=Command.Pass)recentOffer="已发送"+Hit.Name(verify.Kind)+"点击，等待牌桌响应。";
                    Log(engineState.Text+"  点击 "+Hit.Name(verify.Kind)+(verify.Kind==Command.Discard&&verify.Index>=0&&verify.Index<fresh.Row.Count?" "+Tiles.Name(fresh.Row[verify.Index].Id):"")+" "+verify.Area.Location);
                    if(verify.Kind==Command.Finish){Stop("已点击终局确认，本场自动操作结束。");return;}
                    status.Text="已点击"+Hit.Name(verify.Kind)+"。";
                }
            }
        }catch(Exception ex){
            TraceEvent("监控异常",ex.GetType().Name+" "+(ex.TargetSite==null?"":ex.TargetSite.Name));
            Stop("本次监控已停止。"+ex.Message);
        }
    }
}
static class Program {
    [STAThread] static void Main(string[] args){
        Desktop.SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var app=new Desk()){
            if(args.Length==2&&args[0]=="--test-current"){
                app.LogFolder=Path.GetFullPath(args[1]);Directory.CreateDirectory(app.LogFolder);
                app.WindowState=FormWindowState.Minimized;
                app.Shown+=delegate{app.FollowCurrent();};
            }
            Application.Run(app);
        }
    }
}
}
