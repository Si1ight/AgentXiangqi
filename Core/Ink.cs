using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xiangqi;

public static class Ink
{
    public const string Kai="KaiTi, STKaiti, Noto Serif SC, SimSun";
    public const string Song="Noto Serif SC, SimSun, KaiTi";
    public const string Sans="Microsoft YaHei UI, Microsoft YaHei, Segoe UI";
    public const string UI="Segoe UI, Microsoft YaHei UI";
    public const string Mono="Consolas, Microsoft YaHei UI";
    static readonly Dictionary<string,SolidColorBrush> ColorsByHex=new Dictionary<string,SolidColorBrush>();
    static readonly Dictionary<string,Geometry> Glyphs=new Dictionary<string,Geometry>();
    public static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString("#"+hex);
    public static SolidColorBrush C(string hex)
    {
        if (!ColorsByHex.TryGetValue(hex,out var b)) { b=new SolidColorBrush(ColorOf(hex)); b.Freeze(); ColorsByHex[hex]=b; }
        return b;
    }
    public static Pen P(string color,double size=1)
    {
        var p=new Pen(C(color),size) {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round};
        p.Freeze(); return p;
    }
    public static LinearGradientBrush L(double degrees,params string[] colors)
    {
        var b=new LinearGradientBrush { StartPoint=new Point(.5-.5*Math.Cos(degrees*Math.PI/180),.5-.5*Math.Sin(degrees*Math.PI/180)),
            EndPoint=new Point(.5+.5*Math.Cos(degrees*Math.PI/180),.5+.5*Math.Sin(degrees*Math.PI/180))};
        for(int i=0;i<colors.Length;i++) b.GradientStops.Add(new GradientStop(ColorOf(colors[i]),i/(colors.Length-1.0)));
        b.Freeze(); return b;
    }
    public static RadialGradientBrush R(double x,double y,params string[] colors)
    {
        var b=new RadialGradientBrush { GradientOrigin=new Point(x,y) };
        for(int i=0;i<colors.Length;i++) b.GradientStops.Add(new GradientStop(ColorOf(colors[i]),i/(colors.Length-1.0)));
        b.Freeze(); return b;
    }

    public static FormattedText Text(string s,string font,double size,string color,bool bold=false) =>
        new FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,
            new Typeface(new FontFamily(font),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
            size,C(color),1.0);
    public static void Label(DrawingContext d,string s,double x,double y,string font,double size,string color,bool bold=false)
    {
        var t=Text(s,font,size,color,bold);
        d.DrawText(t,new Point(x-t.Width/2,y-t.Height/2));
    }
    public static void Glyph(DrawingContext d,string s,double x,double y,double w,double h,string color,double weight=0,string font=Kai)
    {
        string key=font+s;
        if (!Glyphs.TryGetValue(key,out var g))
        {
            g=Text(s,font,80,"111111").BuildGeometry(new Point(0,0));
            g.Freeze(); Glyphs.Add(key,g);
        }
        var r=g.Bounds;
        if (r.IsEmpty || r.Width<=0 || r.Height<=0) return;
        double sx=w/r.Width, sy=h/r.Height;
        d.PushTransform(new MatrixTransform(sx,0,0,sy,x-w/2-r.X*sx,y-h/2-r.Y*sy));
        d.DrawGeometry(C(color),weight>0?P(color,weight/sx):null,g);
        d.Pop();
    }
    public static void Line(DrawingContext d,Pen pen,double x,double y,double a,double b)
        => d.DrawLine(pen,new Point(x,y),new Point(a,b));
    public static void Shape(DrawingContext d,string path,string fill,string line=null,double thickness=1)
        => d.DrawGeometry(fill==null?null:C(fill),line==null?null:P(line,thickness),Geometry.Parse(path));
    public static void Circle(DrawingContext d,Brush fill,Pen stroke,double x,double y,double r)
        => d.DrawEllipse(fill,stroke,new Point(x,y),r,r);
    public static BitmapSource Raster(int w,int h,Action<DrawingContext> draw)
    {
        var v=new DrawingVisual();
        using(var d=v.RenderOpen()) draw(d);
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(v); bmp.Freeze(); return bmp;
    }
    public static byte[] Png(BitmapSource b)
    {
        using var f=new System.IO.MemoryStream();
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(b)); encoder.Save(f);
        return f.ToArray();
    }
}
