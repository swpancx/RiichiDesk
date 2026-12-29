using System;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RiichiDesk {
public static class Desktop {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] struct Mouse {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint Type;public Mouse Mouse;}
    [DllImport("user32.dll",EntryPoint="SetProcessDPIAware")] static extern bool SystemDpiAware();
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int mode);
    [DllImport("user32.dll",EntryPoint="SetPhysicalCursorPos")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll",EntryPoint="GetPhysicalCursorPos")] static extern bool GetCursorPos(out Point p);
    public static void SetProcessDPIAware(){
        try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}catch(EntryPointNotFoundException){}
        try{if(SetProcessDpiAwareness(2)==0)return;}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        SystemDpiAware();
    }
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    delegate bool VisitWindow(IntPtr h,IntPtr context);
    [DllImport("user32.dll")] static extern bool EnumWindows(VisitWindow visit,IntPtr context);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int kind);
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
    public static string Title(IntPtr h){var s=new StringBuilder(512);GetWindowText(h,s,512);return s.ToString();}
    public static bool GameTitle(string title){
        var parts=title.Split(new[]{" - "," – "," — "," | "," · "},StringSplitOptions.None);
        string t=parts[0].Trim().ToLowerInvariant();
        return t=="雀魂"||t=="雀魂麻将"||t=="雀魂麻將"||t=="雀魂麻雀"||t=="雀魂-じゃんたま-"||
            t=="mahjong soul"||t=="mahjongsoul"||t=="jantama";
    }
    public static bool Game(IntPtr h){
        if(h==IntPtr.Zero||!IsWindowVisible(h))return false;
        string title=Title(h);
        if(string.IsNullOrWhiteSpace(title))return false;
        if(GameTitle(title))return true;
        int pid;GetWindowThreadProcessId(h,out pid);
        try{using(var process=Process.GetProcessById(pid)){
            string name=process.ProcessName.ToLowerInvariant();
            return name=="jantama_mahjongsoul"||name=="mahjongsoul"||name=="jantama";
        }}catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
        catch(System.ComponentModel.Win32Exception){return false;}
    }
    public static List<IntPtr> FindGames(){
        var games=new List<IntPtr>();
        EnumWindows(delegate(IntPtr h,IntPtr unused){
            if(Game(h))games.Add(h);
            return true;
        },IntPtr.Zero);
        return games;
    }
    public static void Activate(IntPtr h){
        if(!Game(h))return;
        if(IsIconic(h))ShowWindowAsync(h,9);
        SetForegroundWindow(h);
    }
    public static Rectangle Bounds(IntPtr h){
        Rect r;var p=new Point();if(!GetClientRect(h,out r)||!ClientToScreen(h,ref p))return Rectangle.Empty;
        return new Rectangle(p.X,p.Y,r.R-r.L,r.B-r.T);
    }
    public static Bitmap Capture(Rectangle r){
        if(r.Width<380||r.Height<210||!SystemInformation.VirtualScreen.Contains(r))throw new InvalidOperationException("请将完整的牌桌窗口移到可见屏幕内。");
        var b=new Bitmap(r.Width,r.Height);
        try {using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Location,Point.Empty,r.Size);return b;}
        catch{b.Dispose();throw;}
    }
    static bool MouseButton(uint flag){
        var input=new Input{Mouse=new Mouse{Flags=flag,Extra=(UIntPtr)0x5244434B}};
        return SendInput(1,new[]{input},Marshal.SizeOf(typeof(Input)))==1;
    }
    static Point? PhysicalPosition(){Point p;return GetCursorPos(out p)?(Point?)p:null;}
    public static bool WithPointer(Point target,Func<Point?> position,Func<Point,bool> move,Func<bool> click,Func<bool> focused){
        var previous=position();
        if(!previous.HasValue||!move(target))return false;
        try{return click();}
        finally{if(focused()&&position()==target)move(previous.Value);}
    }
    public static bool Click(IntPtr target,Rectangle capture,Rectangle tile,out string reason){
        reason="目标区域已改变";
        if(tile.IsEmpty||!new Rectangle(Point.Empty,capture.Size).Contains(tile))return false;
        var p=new Point(capture.X+tile.X+tile.Width/2,capture.Y+tile.Y+tile.Height/2);
        foreach(int key in new[]{1,2,16,17,18,91,92,118,119})if(GetAsyncKeyState(key)<0){reason="等待松开鼠标或快捷键";return false;}
        if(!Game(target)||GetForegroundWindow()!=target||Bounds(target)!=capture)return false;
        if(GetAncestor(WindowFromPoint(p),2)!=target){reason="点击点被其他窗口遮挡";return false;}
        string message="系统未能定位鼠标";
        bool sent=WithPointer(p,PhysicalPosition,pt=>SetCursorPos(pt.X,pt.Y),delegate{
            System.Threading.Thread.Sleep(34);
            var actual=PhysicalPosition();
            if(actual!=p){message="鼠标位置已改变，正在等待重新定位";return false;}
            message="目标区域已改变";
            if(Bounds(target)!=capture||GetForegroundWindow()!=target||GetAncestor(WindowFromPoint(p),2)!=target||
               GetAsyncKeyState(118)<0||GetAsyncKeyState(119)<0||GetAsyncKeyState(1)<0)return false;
            if(!MouseButton(2)){message="Windows 未接收按键";return false;}
            bool released;
            try{System.Threading.Thread.Sleep(45);}finally{released=MouseButton(4);if(!released)released=MouseButton(4);}
            System.Threading.Thread.Sleep(20);return released;
        },()=>GetForegroundWindow()==target);
        reason=sent?"":message;return sent;
    }
}
// Keep the pixels of the most recently classified client area. A static
// frame may still advance the pilot's confirmation timer on subsequent polls.
public sealed class SceneReader {
    [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int memcmp(IntPtr a,IntPtr b,UIntPtr length);
    byte[] previous;Size size;Frame frame;
    public void Reset(){previous=null;frame=null;size=Size.Empty;}
    public Frame Read(Bitmap b,Func<Bitmap,Frame> classify,out bool changed){
        var area=new Rectangle(Point.Empty,b.Size);
        int rowBytes=checked(b.Width*4);
        changed=frame==null||size!=b.Size;
        if(changed){size=b.Size;previous=new byte[checked(rowBytes*b.Height)];}
        var data=b.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            var pin=GCHandle.Alloc(previous,GCHandleType.Pinned);
            try{
                int rows=data.Stride==rowBytes?1:b.Height;
                int length=rows==1?previous.Length:rowBytes;
                for(int y=0;y<rows;y++){
                    var src=IntPtr.Add(data.Scan0,y*data.Stride);
                    int offset=y*rowBytes;
                    if(!changed&&memcmp(src,IntPtr.Add(pin.AddrOfPinnedObject(),offset),(UIntPtr)length)==0)continue;
                    Marshal.Copy(src,previous,offset,length);changed=true;
                }
            }finally{pin.Free();}
        }finally{b.UnlockBits(data);}
        if(changed){frame=null;frame=classify(b);}
        return frame;
    }
}
// Require a fresh, stable 13-tile state between two clicks, even if the
// previous click was ignored by the target or a transition duplicated a frame.
public class TurnGate {
    bool locked;int stable; string previous="";
    public void ResetFrames(){previous="";stable=0;}
    public bool Observe(Frame f,bool complete){
        if(!f.Valid||f.Replay||complete){previous="";stable=0;return false;}
        string state=f.Signature;
        stable=state==previous?Math.Min(3,stable+1):1; previous=state;
        if(f.Waiting&&stable>=2)locked=false;
        if(f.Waiting||stable<2||locked)return false;
        if(f.Open!=0){
            var last=f.Row[f.Row.Count-1].Face;
            if(last.Left-f.Row[f.Row.Count-2].Face.Right<last.Width*.15)return false;
        }
        return true;
    }
    public void Sent(){locked=true;}
}
}
