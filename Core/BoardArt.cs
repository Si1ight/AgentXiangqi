using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Xiangqi.Ink;

namespace Xiangqi;

// Same vector board for the native client and headless agent snapshots.
public static class BoardArt
{
    public const int Step=72, Pad=69, W=714, H=786;
    static readonly Dictionary<char,DrawingGroup> Tokens=new Dictionary<char,DrawingGroup>();
    static DrawingGroup surface;
    static BitmapSource grain;
    static BitmapSource Grain()
    {
        if(grain!=null) return grain;
        int w=W*2,h=H*2;
        var buf=new byte[w*h*4];
        var rng=new Random(3121);
        var noise=new double[h+500];
        for (int i=0;i<noise.Length;i++) noise[i]=rng.NextDouble()-.5;
        int k=0;
        for(int y=0;y<h;y++)
        {
            double y1=10*Math.Sin(y*.021),y2=7*Math.Cos(y*.034);
            for(int x=0;x<w;x++)
            {
                double v=y+60+4.2*Math.Sin(.008*x+y*.009)+2.2*Math.Cos(.019*x-y*.015)
                    +y1*Math.Sin(x*.003)+y2*Math.Sin(.003*x+2)+.6*Math.Sin(.047*x+y*.023);
                int i=(int)v;
                double rough=noise[i]*(1-v+i)+noise[i+1]*(v-i);
                double value=rough*25+noise[i/5]*8+noise[i/14]*5+(rng.NextDouble()-.5)*20;
                byte a=(byte)Math.Abs(value);
                buf[k++]=(byte)(value<0?5:183); buf[k++]=(byte)(value<0?21:230);
                buf[k++]=(byte)(value<0?74:255); buf[k++]=a;
            }
        }
        grain=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,buf,w*4);
        grain.Freeze();
        return grain;
    }
    static DrawingGroup Base()
    {
        if (surface!=null) return surface;
        var g=new DrawingGroup();
        using(var d=g.Open())
        {
            void Frame(double inset,double radius,Brush fill,string border=null,double weight=1)
            {
                var r=new Rect(inset,inset,W-inset*2,H-inset*2);
                d.DrawRoundedRectangle(fill,border==null?null:P(border,weight),r,radius,radius);
            }
            d.DrawRoundedRectangle(C("502B19"),null,new Rect(0,4,W,H),14,14);
            Frame(0,14,L(90,"B9804E","8F532B","63361D","87461E","4B2615"),"57311A",1);
            Frame(1.6,12,L(120,"D39356","955735","AD6C3C","7D401E","A76336"),"E6AB67",.95);
            Frame(5.5,10,null,"542914",1.6);
            Frame(7,9,null,"E6AF66",1.2);
            Frame(10,7,L(90,"57331A","64391C","BD874D"),"653817");
            Frame(13,5,R(.46,.25,"F6D9A7","F3D39E","EAC388","D4A363"),"442511",1.2);
            d.PushClip(new RectangleGeometry(new Rect(1,1,W-2,H-2),13,13));
            d.DrawImage(Grain(),new Rect(0,0,W,H));
            d.Pop();
            Frame(14,4,null,"BC713F1C",1.2);
            Frame(15.5,4,null,"78FFF1BA",1);
            Frame(31,1,null,"9F6A3B17",1.1);
            Frame(33.6,1,null,"9664391C",.65);
            // Recessed grid and river.
            var grid=P("74411F",1.4);
            var light=P("77FFF0BA",1.0);
            for (int y=0;y<=9;y++)
            {
                int v=Pad+y*Step;
                Line(d,light,Pad,v+1,W-Pad,v+1);
                Line(d,grid,Pad,v,W-Pad,v);
            }
            for (int x=0;x<=8;x++)
            {
                int u=Pad+x*Step;
                if(x==0||x==8) Line(d,grid,u,Pad,u,H-Pad);
                else
                {
                    Line(d,light,u+1,Pad,u+1,Pad+4*Step);
                    Line(d,light,u+1,H-Pad,u+1,H-Pad-4*Step);
                    Line(d,grid,u,Pad,u,Pad+4*Step);
                    Line(d,grid,u,H-Pad,u,H-Pad-4*Step);
                }
            }
            foreach(int j in new[]{0,7})
            {
                Line(d,grid,Pad+3*Step,Pad+j*Step,Pad+5*Step,Pad+(j+2)*Step);
                Line(d,grid,Pad+5*Step,Pad+j*Step,Pad+3*Step,Pad+(j+2)*Step);
            }
            foreach(int row in new[]{2,3,6,7})
            foreach(int col in (row==2||row==7)?new[]{1,7}:new[]{0,2,4,6,8})
            {
                int x=Pad+col*Step,y=Pad+row*Step;
                foreach(int sx in new[]{-1,1})
                foreach(int sy in new[]{-1,1})
                {
                    if ((sx<0 && col==0)||(sx>0 && col==8)) continue;
                    Line(d,grid,x+sx*4,y+sy*4,x+sx*12,y+sy*4);
                    Line(d,grid,x+sx*4,y+sy*4,x+sx*4,y+sy*12);
                }
            }
            foreach(int sx in new[]{1,-1}) foreach(int sy in new[]{1,-1})
            {
                d.PushTransform(new MatrixTransform(sx,0,0,sy,sx>0?0:W,sy>0?0:H));
                Shape(d,"M16,52 L16,16 52,16 52,20 42,20 42,25 47,25 47,23 49,23 49,28 39,28 39,20 31,20 31,31 20,31 20,39 28,39 28,49 23,49 23,47 25,47 25,42 20,42 20,52Z M20,20 L28,20 28,28 20,28Z","87522B");
                Shape(d,"M20,368 L20,377 24,382 28,377 28,368 M20,376 L20,384 24,388 28,384 28,376",null,"A7734420",1);
                d.Pop();
            }
            int river=H/2;
            int[] xs={147,225,W-225,W-147};
            int[] rotate={-6,2,-3,5};
            for(int i=0;i<4;i++)
            {
                int x=xs[i];
                d.PushTransform(new RotateTransform(rotate[i],x,river));
                string ch="楚河漢界"[i].ToString();
                Glyph(d,ch,x,river+1.4,45,41,"8CFFF0C1",.65);
                Glyph(d,ch,x,river,45,41,"70401F",.8);
                d.Pop();
            }
            d.PushTransform(new TranslateTransform(W/2,H/2));
            foreach(int sign in new[]{1,-1})
            {
                d.PushTransform(new ScaleTransform(sign,sign));
                Shape(d,"M-4,-2 C-16,-14 -20,7 -33,-4 C-25,9 -15,-3 -4,-2 M-1,-6 C-8,-16 -25,-4 -18,-15 C-17,-11 -5,-18 -1,-6","8A915626");
                d.Pop();
            }
            Shape(d,"M0,-3 L3,0 0,3 -3,0Z","935E33");
            d.Pop();
        }
        g.Freeze(); surface=g; return g;
    }

    public static Point PointOf(int i,bool flip)
    {
        int x=i%9, y=i/9;
        return new Point(Pad+Step*(flip?8-x:x),Pad+Step*(flip?y:9-y));
    }
    public static int Hit(Point p,bool flip)
    {
        int x=(int)Math.Round((p.X-Pad)/Step),y=(int)Math.Round((p.Y-Pad)/Step);
        if (x<0||x>8||y<0||y>9) return -1;
        return flip ? y*9+8-x : (9-y)*9+x;
    }

    public static void DrawBase(DrawingContext d,bool flip,int coords)
    {
        d.DrawDrawing(Base());
        foreach(int i in Enumerable.Range(0,9))
        {
            int x=Pad+i*Step,f=flip?8-i:i;
            string a=coords==1?((char)('a'+f)).ToString():(flip?"九八七六五四三二一"[f].ToString():(f+1).ToString());
            string b=coords==1?a:(!flip?"九八七六五四三二一"[f].ToString():(f+1).ToString());
            Label(d,a,x,23,coords==1?Mono:Kai,14.7,"643A1C",true);
            Label(d,b,x,H-23,coords==1?Mono:Kai,14.7,"643A1C",true);
        }
        if(coords==1) for(int i=0;i<10;i++)
        {
            int y=Pad+i*Step;
            string n=(flip?i:9-i).ToString();
            Label(d,n,23,y,Mono,14,"633919",true);
            Label(d,n,W-23,y,Mono,14,"633919",true);
        }
    }

    static DrawingGroup Token(char p)
    {
        if (Tokens.TryGetValue(p,out var cache)) return cache;
        bool red=Board.IsRed(p);
        var g=new DrawingGroup();
        using (var d=g.Open())
        {
            string text=Board.Han(p,true);
            string ink=red?"A82116":"23241E";
            string edge=red?"B12E1D":"343029";
            string bold=red?"7B180F":"160F0A";
            // Rounded polished side wall, cut double ring and engraved face.
            Circle(d,R(.5,.52,"96251106","99250F02","8E230C00","00250E00"),null,1.6,5.2,35.8);
            Circle(d,C("66341405"),null,.4,4.2,30.9);
            Circle(d,L(0,"693714","B37534","E3A866","B6793D","733716"),P("5E2C11",1),0,2.6,30.6);
            Circle(d,L(72,"FFF0BE","FFE0A5","D19A54","8B4F23"),P("7D441A",.95),0,-.9,30.6);
            Circle(d,R(.36,.2,"FFF5CD","FFE8AB","F6D395","E1AA62"),P("FDEAC0",.9),0,-1.4,29.1);
            Circle(d,null,P("855F3014",.65),0,-1.3,28.2);
            Circle(d,null,P("FFEEBC",1.5),0,-.35,26.5);
            Circle(d,null,P(edge,1.9),0,-1.35,26.5);
            Circle(d,R(.27,.1,"FFF4CE","FDE5B2","F3CD8E","EFC382"),P(edge,.8),0,-1.35,23.9);
            Circle(d,null,P("8DFFF6CC",.8),0,-.9,22.95);
            const double scale=34;
            Glyph(d,text,.3,-.2,scale,32.8,"FFEFC4",1.4);
            Glyph(d,text,0,-1.95,scale,32.8,bold,1.15);
            Glyph(d,text,0,-1.25,scale,32.8,ink,.85);
        }
        g.Freeze(); Tokens[p]=g; return g;
    }
    public static void Piece(DrawingContext d,char p,Point center,double scale=1)
    {
        d.PushTransform(new MatrixTransform(scale,0,0,scale,center.X,center.Y));
        d.DrawDrawing(Token(p));
        d.Pop();
    }
    public static void Corners(DrawingContext d,Point at,string color,double r,double width)
    {
        foreach(int x in new[]{-1,1}) foreach(int y in new[]{-1,1})
        {
            d.PushTransform(new MatrixTransform(x,0,0,y,at.X,at.Y));
            var pen=P(color,width);
            Line(d,pen,r-11,r,r,r); Line(d,pen,r,r-11,r,r);
            d.Pop();
        }
    }
    public static void Position(DrawingContext d, Board b, bool flip, Move? last, int selected,
        IList<Move> choices,int moving=-1,Point? center=null,double size=1,double flash=0)
    {
        Point At(int i)=>PointOf(i,flip);
        if(last.HasValue)
        {
            var m=last.Value;
            var a=At(m.From);var z=At(m.To);
            Circle(d,C("20375689"),P("97516A88",1.6),a.X,a.Y,15);
            Circle(d,C("BB34567F"),null,a.X,a.Y,4.5);
            Corners(d,z,"34517B",31.9,2.6);
        }
        if (b.Check(b.Red) && Array.IndexOf(b.Cells,b.Red?'K':'k')>=0)
        {
            int k=Array.IndexOf(b.Cells,b.Red?'K':'k');
            var q=At(k);
            Circle(d,R(.5,.5,"BCBF2414","96B82513","00A51E10"),null,q.X,q.Y,46);
            Corners(d,q,"B22212",32,3.5);
        }
        if (selected>=0)
        {
            Point p=At(selected);
            Circle(d,C("64396594"),P("26476C",3),p.X,p.Y,34);
        }
        for(int j=0;j<90;j++)
        {
            if(b.Cells[j]==0 || moving==j) continue;
            Piece(d,b.Cells[j],At(j),selected==j?1.035:1);
        }
        if (selected>=0 && choices!=null)
        {
            foreach(var m in choices)
            {
                if (m.From!=selected) continue;
                Point t=At(m.To);
                if (b.Cells[m.To]==0)
                {
                    Circle(d,C("4DECF1FF"),P("8F264670",1.5),t.X,t.Y,11);
                    Circle(d,C("304C77"),null,t.X,t.Y,6.2);
                }
                else
                {
                    Circle(d,null,P("FFFBDB",4.7),t.X,t.Y,32);
                    Circle(d,null,P("AF2A16",3.3),t.X,t.Y,32);
                    Corners(d,t,"A22412",32,3);
                }
            }
        }
        if (moving>=0 && center.HasValue && b.Cells[moving]!=0) Piece(d,b.Cells[moving],center.Value,size);
        if (flash>0 && last.HasValue)
        {
            var q=At(last.Value.To);
            d.PushOpacity(flash*.85);
            Circle(d,null,P("FFFCBE",2.6),q.X,q.Y,34+13*(1-flash));
            d.Pop();
        }
    }

    public static void Export(Match g,string path,int from,bool flip,string note=null)
    {
        var b=g.Position;
        const double scale=1.5;
        var bmp=Raster((int)(W*scale),(int)((H+64)*scale),d=>{
            d.PushTransform(new ScaleTransform(scale,scale));
            d.DrawRectangle(C("F8F1DF"),null,new Rect(0,0,W,H+64));
            var header=Text(g.Ended?g.ResultText():Match.SideCn(b.Side)+"走棋"+(b.Check(b.Red)?" · 将军":""),Sans,20,b.Red?"A33126":"232C39",true);
            d.DrawText(header,new Point(17,10));
            Label(d,"第 "+b.Round+" 回合    "+(g.Last==null?"开局":g.Last.han+"   "+g.Last.ucci),W/2,24,Sans,17,"483522");
            Label(d,(note==null?"":note+" · ")+(flip?"黑方在下":"红方在下"),W-79,24,Sans,15,note==null?"675840":"9F3320",note!=null);
            d.PushTransform(new TranslateTransform(0,48));
            DrawBase(d,flip,1);
            Position(d,b,flip,g.Last?.Mark,from,g.Ended?null:b.Legal());
            d.Pop();d.Pop();
        });
        File.WriteAllBytes(path,Png(bmp));
    }
}
