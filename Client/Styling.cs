using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Xiangqi.Ink;

namespace Xiangqi;

static class StyleKit
{
    public const string Dark="2F312B", Muted="776C59", Fine="CFB994", Red="A43324", Indigo="30496E";
    public static readonly BitmapImage Mist=Picture("Mist.png");
    public static Stream Resource(string name)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    static BitmapImage Picture(string name)
    {
        using var file=Resource(name);
        var b=new BitmapImage();
        b.BeginInit(); b.StreamSource=file; b.CacheOption=BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
        return b;
    }
    static readonly Dictionary<string,SoundPlayer> Sounds=new Dictionary<string,SoundPlayer>();
    public static void PlaySound(string name)
    {
        try
        {
            if (!Sounds.TryGetValue(name,out var sound))
            {
                sound=new SoundPlayer(Resource(name+".wav")); sound.Load(); Sounds[name]=sound;
            }
            sound.Play();
        }
        catch { /* The board remains usable without an audio device. */ }
    }
    public static T Put<T>(this Canvas c,T element,double left,double top,double w,double h) where T:FrameworkElement
    {
        element.Width=w; element.Height=h;
        Canvas.SetLeft(element,left);Canvas.SetTop(element,top);
        c.Children.Add(element); return element;
    }
    public static Art Art(this Canvas c,double x,double y,double w,double h,Action<DrawingContext> draw)
        => c.Put(new Art { Paint=draw, IsHitTestVisible=false },x,y,w,h);
    public static TextBlock Write(this Canvas c,string s,double x,double y,double w,double h,double size=16,string ink=Dark,
        bool bold=false,string font=Sans,TextAlignment align=TextAlignment.Left)
    {
        var t=new TextBlock { Text=s,Foreground=C(ink),FontFamily=new FontFamily(font),FontSize=size,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextAlignment=align,
            TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,
            IsHitTestVisible=false };
        return c.Put(t,x,y,w,h);
    }
    public static Btn Button(this Canvas c,double x,double y,double w,double h,string label,Action click,string icon=null,
        string kind="plain",double size=16,string tip=null)
    {
        var b=new Btn { Caption=label,Mark=icon,Kind=kind,Size=size };
        b.Click+=(_,__)=>click();
        if(tip!=null) b.ToolTip=tip;
        AutomationProperties.SetName(b,tip??label??icon??"按钮");
        return c.Put(b,x,y,w,h);
    }
    public static void Divider(DrawingContext d,double x,double y,double w,string color="CBB58E")
    {
        d.DrawRectangle(L(0,"00"+color,color,color,"00"+color),null,new Rect(x,y,w,1));
    }
    public static void Sheet(DrawingContext d,double w,double h,bool detail=false)
    {
        for(int i=10;i>=1;i--) d.DrawRoundedRectangle(C("05251505"),null,new Rect(0-i*.6,3-i*.5,w+i*1.2,h+i*1.3),10+i*.5,10+i*.5);
        d.DrawRoundedRectangle(L(74,"FFFDF7E9","FEFFF9ED","FCF9EFDD"),P("BD9D6D",1),new Rect(0,0,w,h),10,10);
        d.DrawRoundedRectangle(null,P("FFFDF6",1.5),new Rect(1.6,1.6,w-3.2,h-3.2),9,9);
        if(detail)
        {
            d.DrawRoundedRectangle(null,P("85BEA272",1),new Rect(6,6,w-12,h-12),5,5);
            foreach(int sx in new[]{1,-1}) foreach(int sy in new[]{1,-1})
            {
                d.PushTransform(new MatrixTransform(sx,0,0,sy,sx>0?0:w,sy>0?0:h));
                Shape(d,"M6,37 L6,20 12,20 12,12 20,12 20,6 37,6 M6,27 L18,27 18,18 27,18 27,6",null,"B89B67",1.25);
                d.Pop();
            }
        }
    }

    static readonly Dictionary<string,string> Paths=new Dictionary<string,string> {
        ["cup"]="M6,3 L18,3 18,9 Q18,15 12,15 Q6,15 6,9Z M6,5 L2,5 Q2,11 7,11 M18,5 L22,5 Q22,11 17,11 M12,15 L12,19 M8,21 L16,21 M10,19 L14,19",
        ["api"]="M8,6 L16,6 Q19,6 19,9 L19,15 Q19,18 16,18 L8,18 Q5,18 5,15 L5,9 Q5,6 8,6 Z M9,3 L9,6 M15,3 L15,6 M9,18 L9,21 M15,18 L15,21 M2,10 L5,10 M2,14 L5,14 M19,10 L22,10 M19,14 L22,14 M9,10 L15,10 15,14 9,14Z",
        ["pause"]="M8,5 L8,19 M16,5 L16,19",
        ["play"]="M7,4 L20,12 7,20Z",
        ["speaker"]="M3,9 L7,9 12,5 12,19 7,15 3,15Z M15.8,8.5 Q19,12 15.8,15.5 M18.7,5.8 Q24.5,12 18.7,18.2",
        ["muted"]="M3,9 L7,9 12,5 12,19 7,15 3,15Z M16,9 L22,15 M16,15 L22,9",
        ["flip"]="M4,7 L19,7 15,3 M20,17 L5,17 9,21 M20,7 L20,11 M4,17 L4,13",
        ["axis"]="M5,4 L5,19 20,19 M9,4 L20,4 20,15 M10,4 L10,19 M15,4 L15,19 M5,9 L20,9 M5,14 L20,14",
        ["help"]="M12,2.5 A9.5,9.5 0 1 1 11.99,2.5 M9.2,9 A2.9,2.7 0 1 1 14,11.1 Q12,12 12,13.7 M12,17 L12,17.35",
        ["undo"]="M9,5 L3,11 9,17 M4,11 L13,11 Q20.5,11 20.5,19",
        ["draw"]="M3,7 L9,4 15,7 21,6 22,14 18,15 M3,7 L2,14 6,16 11,20 13,19 15,18 18,15 12,10 9,12 Q6,13 7,10 L12,5 15,7 M14,18 L11,15 M16,16 L13,13",
        ["flag"]="M5,21 L5,4 M5,5 C9,1 15,8 20,4 L20,14 C14,17 10,11 5,15",
        ["new"]="M3,12 A9,9 0 1 1 21,12 A9,9 0 1 1 3,12 M7.5,12 L16.5,12 M12,7.5 L12,16.5",
        ["close"]="M5,5 L19,19 M19,5 L5,19",["min"]="M4,12 L20,12",["max"]="M5,5 L19,5 19,19 5,19Z",
        ["restore"]="M4,8 L16,8 16,20 4,20Z M8,8 L8,4 20,4 20,16 16,16",
        ["message"]="M6,4 L18,4 Q21,4 21,7 L21,15 Q21,18 18,18 L11,18 6,21 6,18 Q3,18 3,15 L3,7 Q3,4 6,4Z M8,9 L16,9 M8,13 L13,13",
        ["scroll"]="M5,4 L19,4 Q22,4 22,7 L22,9 17,9 M17,19 L17,7 Q17,4 20,4 M5,4 Q3,4 3,7 L3,16 M2,16 L13,16 Q13,20 16,20 L6,20 Q2,20 2,16 M17,18 Q17,20 15,20 M7,8 L13,8 M7,12 L12,12",
        ["save"]="M12,3 L12,15 M7,10 L12,15 17,10 M4,15 L4,20 20,20 20,15",
        ["open"]="M3,18 L3,5 10,5 12,8 21,8 21,10 M3,19 L6,11 22,11 19,19Z",
        ["copy"]="M8,8 L20,8 20,21 8,21Z M4,16 L4,4 15,4",
        ["send"]="M3,4 L22,12 3,20 6,12Z M6,12 L14,12",
        ["terminal"]="M4,4 L20,4 Q22,4 22,6 L22,18 Q22,20 20,20 L4,20 Q2,20 2,18 L2,6 Q2,4 4,4Z M6,8 L10,12 6,16 M13,16 L17,16",
        ["left"]="M15,5 L8,12 15,19",["right"]="M9,5 L16,12 9,19",
        ["first"]="M17,5 L10,12 17,19 M6,5 L6,19",["last"]="M7,5 L14,12 7,19 M18,5 L18,19",
        ["arrow"]="M3,12 L20,12 M14,6 L20,12 14,18",["tick"]="M4,13 L9,18 20,6",
        ["redo"]="M5,10 A8,8 0 1 1 5,16 M5,4 L5,10 11,10",
        ["more"]="M5,12 L5.1,12 M12,12 L12.1,12 M19,12 L19.1,12",
        ["edit"]="M5,15 L16,4 Q18,2 20,4 Q22,6 20,8 L9,19 4,20Z M14,6 L18,10 M13,20 L21,20"
    };
    public static void Icon(DrawingContext d,string key,double x,double y,double size,string col,double stroke=1.85)
    {
        if(key==null || !Paths.TryGetValue(key,out string path)) return;
        d.PushTransform(new MatrixTransform(size/24,0,0,size/24,x-size/2,y-size/2));
        Shape(d,path,null,col,key=="more"?3.6:stroke);
        d.Pop();
    }
}

sealed class Art : FrameworkElement
{
    public Action<DrawingContext> Paint;
    protected override void OnRender(DrawingContext d) => Paint?.Invoke(d);
}

sealed class Btn : Button
{
    string caption;
    public string Caption
    {
        get=>caption;
        set
        {
            if(caption==value)return;
            string previous=caption;
            caption=value;
            if(!string.IsNullOrEmpty(caption)&&(string.IsNullOrEmpty(AutomationProperties.GetName(this))||
                AutomationProperties.GetName(this)==previous))AutomationProperties.SetName(this,caption);
            InvalidateVisual();
        }
    }
    public string Mark,Kind,ColorOverride,FontOverride;
    public double Size;
    public bool Chosen;
    public Btn()
    {
        Cursor=Cursors.Hand; FocusVisualStyle=null;
        Template=new ControlTemplate(typeof(Button)); Focusable=true;
        IsEnabledChanged+=(_,__)=>InvalidateVisual();
    }
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property==IsPressedProperty || e.Property==IsMouseOverProperty || e.Property==IsKeyboardFocusedProperty) InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        var r=new Rect(.5,.5,Math.Max(0,w-1),Math.Max(0,h-1));
        bool hover=IsMouseOver && IsEnabled,pressed=IsPressed;
        bool primary=Kind=="primary",indigo=Kind=="indigo",panel=Kind=="outline"||Kind=="option";
        bool active=Chosen || (Kind=="tab"&&Chosen);
        string color=ColorOverride??(primary||indigo?"FFF6DB":active?StyleKit.Red:StyleKit.Dark);
        double radius=Kind=="window" || Kind=="close"?0:7;
        Brush bg=Brushes.Transparent;
        Pen edge=null;
        if (primary)
        {
            bg=hover?L(90,"C34630","A83121"):L(90,"B63E2B","9D3020");edge=P("852516");
        }
        else if (indigo) { bg=hover?C("415E85"):C("30496E");edge=P("253B59"); }
        else if (panel)
        {
            bg=active?C("F7E7D4"):C("F9FFF8E8");
            edge=P(active||hover?StyleKit.Red:"BEA27A",active?1.65:1.2);
        }
        else if(Kind=="link") { bg=hover?C("F4EBD7"):C("F2FFFAED"); edge=P("C6AA79"); }
        else if(Kind=="item" && active) bg=C("EEDCC0");
        else if(hover) { bg=Kind=="close"?C("B63725"):C("16764E20");if (Kind=="close") color="FFFFFF"; }
        if (!IsEnabled) { color="988E7D"; if(panel) bg=C("BAFBF1DD"); }
        d.DrawRoundedRectangle(bg,edge,r,radius,radius);
        if (primary || indigo) d.DrawRoundedRectangle(null,P(primary?"8FF5B574":"76DBDAAF"),new Rect(4,4,w-8,h-8),4,4);
        if (pressed) d.DrawRoundedRectangle(C("23220C00"),null,r,radius,radius);
        if (IsKeyboardFocused && KeyboardNavigation.GetIsTabStop(this) && !hover) d.DrawRoundedRectangle(null,P("AC526890",1.6),r,radius,radius);
        if (Kind=="tab" && active) Line(d,P(StyleKit.Red,2.8),w/2-22,h-.5,w/2+22,h-.5);
        var t=string.IsNullOrEmpty(Caption)?null:Text(Caption,FontOverride??(primary?Kai:Sans),Size,color,primary || indigo || (Kind=="tab"&&Chosen));
        double icon=Mark==null?0:Math.Max(17,Math.Min(25,Size+4)),gap=t!=null&&icon>0?7:0;
        double total=(t?.Width??0)+icon+gap;
        double y=h/2+(pressed?1:0);
        if (icon>0) StyleKit.Icon(d,Mark,(w-total+icon)/2,y,icon,color,Kind=="window"||Kind=="close"?1.55:1.85);
        if (t!=null) d.DrawText(t,new Point((w-total)/2+icon+gap,y-t.Height/2));
    }
}
