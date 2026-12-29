using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace RiichiDesk {
public enum RoutePage { Unknown, Lobby, Ranked, Gold, Waiting, RankResult, Rewards, RewardPopup, Transition }

public static class RouteReader {
    // Normalized luminance descriptors only. No user IDs, portraits or counters.
    sealed class Label {
        internal int X,Y,W,H,N,M;
        internal double[] reference;
        internal Label(BinaryReader input) {
            X=input.ReadInt32(); Y=input.ReadInt32(); W=input.ReadInt32(); H=input.ReadInt32();
            N=input.ReadInt32(); M=input.ReadInt32(); reference=new double[N*M];
            double sum=0,ss=0;
            for(int i=0;i<reference.Length;i++){
                double v=reference[i]=input.ReadByte();sum+=v;ss+=v*v;
            }
            double norm=Math.Sqrt(ss-sum*sum/reference.Length);
            for(int i=0;i<reference.Length;i++)reference[i]=(reference[i]-sum/reference.Length)/norm;
        }
        internal double Score(Bitmap b,Rectangle view,int dx,int dy) {
            double sum=0,ss=0,product=0;
            int k=0;
            for(int j=0;j<M;j++){
                int y=view.Y+(int)((Y+dy+(j+.5)*H/M)*view.Height/1080);
                for(int i=0;i<N;i++){
                    int x=view.X+(int)((X+dx+(i+.5)*W/N)*view.Width/1920);
                    var c=b.GetPixel(x,y);
                    double v=(c.R*3+c.G*6+c.B)/10.0;
                    sum+=v;ss+=v*v;product+=reference[k++]*v;
                }
            }
            double variance=ss-sum*sum/k;
            return variance<k*20*20?0:product/Math.Sqrt(variance);
        }
        internal bool Matches(Bitmap b,Rectangle view,double threshold) {
            foreach(int dy in new[]{0,3,-3,6,-6})
                foreach(int dx in new[]{0,-3,3})
                    if(Score(b,view,dx,dy)>=threshold)return true;
            return false;
        }
    }
    static readonly Dictionary<string,Label> labels=Load();
    static Dictionary<string,Label> Load(){
        var map=new Dictionary<string,Label>();
        using(var br=new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("RiichiDesk.route.dat"))){
            while(br.BaseStream.Position<br.BaseStream.Length)map.Add(br.ReadString(),new Label(br));
        }
        return map;
    }
    static double Coverage(Bitmap b,Rectangle v,int x,int y,int w,int h,Func<Color,bool> test) {
        int count=0;
        for(int j=0;j<12;j++)for(int i=0;i<24;i++)
            if(test(b.GetPixel(v.X+(int)((x+(i+.5)*w/24)*v.Width/1920),
                               v.Y+(int)((y+(j+.5)*h/12)*v.Height/1080))))count++;
        return count/288.0;
    }
    static bool Gold(Color c){return c.R>185&&c.G>126&&c.G>c.B+42;}
    static bool Blue(Color c){return c.B>50&&c.B>c.R+25&&c.R<100;}
    static bool Green(Color c){return c.G>145&&c.G>c.R+40&&c.G>c.B+24;}
    // This is the empty right end of the translucent strip, away from
    // reward icons, labels, progress bars, and both bottom buttons.
    const int BlankX=1520,BlankY=445;
    static bool Divider(Bitmap b,Rectangle v,int y){
        int middle=v.Top+y*v.Height/1080;
        int range=Math.Max(3,v.Height/135);
        for(int row=middle-range;row<=middle+range;row++){
            int hits=0;
            for(int i=1;i<16;i++){
                var c=b.GetPixel(v.Left+v.Width*i/16,row);
                if(c.R>103&&c.G>92&&c.R>=c.G&&c.R-c.G<32&&c.G-c.B>23)hits++;
            }
            if(hits>=12)return true;
        }
        return false;
    }
    static bool Blank(Bitmap b,Rectangle v){
        return Coverage(b,v,BlankX-30,BlankY-20,60,40,
            c=>c.R<70&&c.G<70&&c.B<86&&c.B>=c.R)==1;
    }
    public static RoutePage Read(Bitmap b) {
        string evidence;
        return ReadRoute(b,out evidence);
    }
    internal static RoutePage ReadRoute(Bitmap b,out string evidence) {
        evidence="";
        var v=ButtonReader.Viewport(b.Size);
        if(v.Width<750){evidence="窗口过小";return RoutePage.Unknown;}
        bool button=Coverage(b,v,1628,957,229,64,Gold)>.54;
        bool title=Coverage(b,v,810,209,329,82,Gold)>.08&&labels["gain"].Matches(b,v,.70);
        if((button||title)&&labels["end"].Matches(b,v,.72)){
            if(title){
                // Do not click through a fading overlay into a new page.
                if(button)evidence="弹层与确认按钮重叠";
                else if(!Divider(b,v,329)||!Divider(b,v,733))evidence="分隔线不清";
                else if(!Blank(b,v))evidence="空白区域被遮挡";
                if(evidence!="")return RoutePage.Transition;
                evidence="终局、获得奖励、分隔线及空白处已核对";
                return RoutePage.RewardPopup;
            }
            if(!labels["ok"].Matches(b,v,.73)){evidence="确认字样不清";return RoutePage.Transition;}
            bool other=Coverage(b,v,1344,960,236,60,Blue)>.46&&labels["again"].Matches(b,v,.70);
            return other||labels["reward"].Matches(b,v,.69)?RoutePage.Rewards:RoutePage.RankResult;
        }
        bool queue=Coverage(b,v,1158,556,91,40,Green)>.043||Coverage(b,v,42,1012,111,38,Green)>.048;
        if(queue&&(labels["reserved"].Matches(b,v,.64)||labels["queue"].Matches(b,v,.65)))return RoutePage.Waiting;
        if(Coverage(b,v,1170,253,446,103,Blue)>.32&&labels["rank"].Matches(b,v,.72)&&
           labels["contest"].Matches(b,v,.68))return RoutePage.Lobby;
        if(Coverage(b,v,1160,525,417,86,Blue)<.41)return RoutePage.Unknown;
        if(coverageGoldRoom(b,v)&&labels["rankTitle"].Matches(b,v,.68)&&labels["gold"].Matches(b,v,.73))
            return RoutePage.Ranked;
        if(!queue&&labels["goldTitle"].Matches(b,v,.73)&&labels["south"].Matches(b,v,.78)&&
           labels["southGlyph"].Matches(b,v,.72))return RoutePage.Gold;
        return RoutePage.Unknown;
    }
    static bool coverageGoldRoom(Bitmap b,Rectangle v){
        return Coverage(b,v,1257,700,253,71,Gold)>.072;
    }
    public static Rectangle Target(RoutePage page,Size size) {
        int x=1392,y;
        switch(page){
            case RoutePage.Lobby:y=316;break;
            case RoutePage.Ranked:y=731;break;
            case RoutePage.Gold:y=563;break;
            case RoutePage.RewardPopup:x=BlankX;y=BlankY;break;
            case RoutePage.RankResult:case RoutePage.Rewards:x=1743;y=990;break;
            default:return Rectangle.Empty;
        }
        var v=ButtonReader.Viewport(size);
        return new Rectangle(v.X+x*v.Width/1920-8,v.Y+y*v.Height/1080-6,16,12);
    }
}
}
