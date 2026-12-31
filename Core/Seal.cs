using System.Windows;
using System.Windows.Media;
using static Xiangqi.Ink;

namespace Xiangqi;

public static class Seal
{
    public static void Draw(DrawingContext d,double x,double y,double size)
    {
        d.PushTransform(new MatrixTransform(size/100,0,0,size/100,x,y));
        d.DrawRoundedRectangle(L(105,"BA4130","9E2C21","AE3727"),null,new Rect(1,1,98,98),13,13);
        d.DrawRoundedRectangle(null,P("FFF0CC",3),new Rect(7,7,86,86),8,8);
        Glyph(d,"弈",50,50,69,69,"FFF2D4",2.4);
        d.Pop();
    }
}
