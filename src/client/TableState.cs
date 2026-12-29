using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Collections.Generic;

namespace RiichiDesk {
public sealed class TableState {
    public int[] Scores;
    public int HandNumber=-1,Honba=-1,Deposits=-1;
    public bool EastMatch;
    public string Key {get{return HandNumber+"/"+Honba+"/"+Deposits+"/"+EastMatch+"/"+(Scores==null?"?":string.Join(",",Scores));}}
    public bool LastEast(int wind){return EastMatch&&wind==27&&HandNumber==4;}
    public double PlacementWeight(int wind){
        if(Scores==null||!LastEast(wind))return 1;
        var others=Scores.Skip(1).OrderBy(x=>x).ToArray();
        double lead=Scores[0]-others[2],deficit=others[0]-Scores[0];
        return 1+Math.Min(.20,Math.Max(0,lead)/40000)-Math.Min(.15,Math.Max(0,deficit)/40000);
    }
}
public partial class Vision {
    sealed class NumberPattern { public int Id;public byte[] Rows; }
    static readonly List<NumberPattern>[] numberPatterns=LoadNumbers();
    static List<NumberPattern>[] LoadNumbers(){
        var banks=Enumerable.Range(0,4).Select(i=>new List<NumberPattern>()).ToArray();
        using(var stream=typeof(Vision).Assembly.GetManifestResourceStream("score-glyphs.txt"))
        using(var reader=new StreamReader(stream)){
            int bank=0;string line;
            while((line=reader.ReadLine())!=null){
                if(line=="next"){bank++;continue;}
                if(line.Length==0)continue;
                var parts=line.Split(' ');
                banks[bank].Add(new NumberPattern{Id=int.Parse(parts[0]),Rows=Enumerable.Range(0,12)
                    .Select(i=>Convert.ToByte(parts[1].Substring(2*i,2),16)).ToArray()});
            }
        }
        return banks;
    }
    static readonly double[,] numberAreas={
        {.465,.435,.535,.466},{.445,.349,.464,.430},{.465,.322,.535,.355},{.538,.349,.558,.430},
        {.49,.358,.510,.396},{.061,.130,.083,.164},{.128,.130,.150,.164},{.12,.185,.151,.215}
    };
    static int PublicNumber(Rectangle v,Pixels p,int field){
        int x0=v.X+(int)(v.Width*numberAreas[field,0]),y0=v.Y+(int)(v.Height*numberAreas[field,1]);
        int w=v.X+(int)(v.Width*numberAreas[field,2])-x0,h=v.Y+(int)(v.Height*numberAreas[field,3])-y0;
        bool side=field==1||field==3;
        int width=side?h:w,height=side?w:h;
        var mask=new bool[width,height];var columns=new bool[width];
        for(int y=0;y<height;y++){
            int streak=0,longest=0;
            for(int x=0;x<width;x++){
                int u=field==1?w-1-y:field==2?w-1-x:field==3?y:x;
                int z=field==1?x:field==2?h-1-y:field==3?h-1-x:y;
                int k=(y0+z)*p.Stride+(x0+u)*3,b=p.Data[k],g=p.Data[k+1],r=p.Data[k+2];
                bool ink=field<4||field==7?r>=180&&g>=115&&r-b>=60&&g-b>=30:field==4?
                    g>110&&g-r>48&&b-r>48:Math.Min(r,Math.Min(g,b))>205&&Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<32;
                mask[x,y]=ink;streak=ink?streak+1:0;longest=Math.Max(streak,longest);
            }
            if(field<4&&longest>v.Width*.009){for(int x=0;x<width;x++)mask[x,y]=false;}
            else for(int x=0;x<width;x++)columns[x]|=mask[x,y];
        }
        bool centeredZero=false;
        int value=0,count=0,bank=field<4?0:field==4?1:field<7?2:3;
        for(int x=0;x<width;){
            if(!columns[x]){x++;continue;}
            int left=x;while(x<width&&columns[x])x++;
            int glyphWidth=x-left,top=height,bottom=-1;
            for(int col=left;col<x;col++)for(int y=0;y<height;y++)if(mask[col,y]){top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
            int glyphHeight=bottom-top+1;
            if(glyphWidth<2||glyphHeight<6||field<4&&glyphWidth>glyphHeight*1.15||
                field>=4&&(left==0||x==width))continue;
            var rows=new byte[12];
            for(int i=0;i<12;i++)for(int j=0;j<8;j++)
                if(mask[left+(2*j+1)*glyphWidth/16,top+(2*i+1)*glyphHeight/24])rows[i]|=(byte)(1<<j);
            var errors=Enumerable.Repeat(100,10).ToArray();
            foreach(var pattern in numberPatterns[bank]){
                int error=0;for(int i=0;i<12;i++)error+=bitCounts[rows[i]^pattern.Rows[i]];
                errors[pattern.Id]=Math.Min(errors[pattern.Id],error);
            }
            int best=errors.Min(),id=Array.IndexOf(errors,best);
            if(best>(field==7?7:16)||errors.Where((e,i)=>i!=id).Min()-best<3||count>=6)return -1;
            // Zero points is displayed as one centred digit. A missing or
            // clipped score must stay unknown, even if the other scores add up.
            if(field<4&&count==0&&id==0)
                centeredZero=Math.Abs(left+x-width)<=width*.20&&glyphHeight>=height*.35&&
                    glyphWidth>=glyphHeight*.40&&top>0&&bottom<height-1;
            value=10*value+id;count++;
        }
        if(field<4){
            if(count==1&&centeredZero)return 0;
            return count>=3&&value>=100&&value%100==0?value:-1;
        }
        return count==1?value:-1;
    }
    static TableState ReadTableState(Rectangle v,Pixels p){
        var state=new TableState{HandNumber=PublicNumber(v,p,4),Honba=PublicNumber(v,p,6),Deposits=PublicNumber(v,p,5),
            EastMatch=PublicNumber(v,p,7)==1};
        var scores=Enumerable.Range(0,4).Select(i=>PublicNumber(v,p,i)).ToArray();
        if(scores.All(n=>n>=0)&&state.Deposits>=0&&scores.Sum()+1000*state.Deposits==100000)state.Scores=scores;
        return state;
    }
}
}
