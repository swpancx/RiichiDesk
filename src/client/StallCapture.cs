using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace RiichiDesk {
// One capture per persistent incident. This observes the same frame that
// was classified, including failed validations. It never captures the desktop.
internal sealed class StallWatch {
    string previous="";
    DateTime since,last;
    bool reported;
    public bool UnresolvedHand {get{return reported&&previous=="手牌或副露";}}
    int frames;
    public void Reset(){previous="";frames=0;reported=false;}
    public string Observe(Frame f,DateTime now){
        if(f==null||f.Replay||f.Buttons.Any(h=>h.Kind==Command.Round||h.Kind==Command.Finish||
           h.Kind==Command.Ended||h.Kind==Command.Resume)){Reset();return null;}
        bool panel=f.PossiblePrompt||f.Buttons.Any(h=>h.Kind<=Command.Pass);
        bool table=f.Row.Count>=1&&(f.Rivers.Count>0||f.Indicators.Length>0||f.ObservedWall>0);
        bool broken=!f.Valid&&table&&f.Row.Any(t=>t.Accepted)&&f.Row.Count<=14;
        string key=panel&&table?"操作提示":broken?"手牌或副露":f.Valid&&!f.Waiting&&table?"等待切牌":"";
        if(key==""){Reset();return null;}
        if(key!=previous||now<last||(now-last).TotalSeconds>2.5){
            previous=key;since=now;frames=0;reported=false;
        }
        last=now;
        if(++frames<3||reported||(now-since).TotalSeconds<2)return null;
        reported=true;
        return key;
    }
}

internal sealed class StallImages : IDisposable {
    const int Limit=20;
    static readonly Regex Own=new Regex(@"^stall-\d{8}-\d{6}-\d{3}-[0-9a-f]{12}\.png$");
    readonly string folder;
    readonly Action<string> log;
    Thread active;
    public StallImages(string root,Action<string> report){
        folder=Path.Combine(root,"Stalls");log=report;
    }
    public void Queue(Bitmap source,string label){
        if(active!=null&&active.IsAlive){log(label+" 上一张仍在写入");return;}
        Bitmap copy=null;
        try{
            copy=source.Clone(new Rectangle(Point.Empty,source.Size),PixelFormat.Format32bppArgb);
            active=new Thread(()=>Save(copy,label)){IsBackground=true,Name="RiichiDesk stall image"};
            active.Start();
        }catch(Exception ex){if(copy!=null)copy.Dispose();log(label+" 截图失败 "+ex.GetType().Name);}
    }
    void Save(Bitmap copy,string label){
        using(copy){
            try{
                var dir=Directory.CreateDirectory(folder);
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0){log(label+" 跳过链接目录");return;}
                string name="stall-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,12)+".png";
                using(var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    copy.Save(file,ImageFormat.Png);
                log(label+" 已保存 Stalls/"+name);
                foreach(var file in dir.EnumerateFiles("stall-*.png").Where(p=>Own.IsMatch(p.Name)&&
                    (p.Attributes&FileAttributes.ReparsePoint)==0).OrderByDescending(p=>p.Name,StringComparer.Ordinal).Skip(Limit)){
                    try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }catch(Exception ex){log(label+" 截图写入异常 "+ex.GetType().Name);}
        }
    }
    public void Dispose(){if(active!=null&&active.IsAlive)active.Join(1800);}
}

public partial class Desk {
    readonly StallWatch stalled=new StallWatch();
    StallImages captures;
    void CheckStall(Bitmap image,Rectangle bounds,Frame f){
        if(!automatic||!running||binding||target==IntPtr.Zero){stalled.Reset();return;}
        string reason=stalled.Observe(f,DateTime.UtcNow);
        if(reason==null)return;
        if(HotkeyPending()||Desktop.GetForegroundWindow()!=target||!Desktop.Game(target)||
           Desktop.Bounds(target)!=bounds||bounds.Size!=image.Size){stalled.Reset();return;}
        captures.Queue(image,"#"+frameNo+" "+reason+"持续未完成");
    }
}
}
