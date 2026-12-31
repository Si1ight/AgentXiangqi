using System;
using System.IO;
using System.Linq;
using System.Text;
using static Xiangqi.Ink;

namespace Xiangqi;

class Maker
{
    [STAThread] static void Main()
    {
        var sizes=new[]{16,24,32,48,64,128,256};
        var pngs=sizes.Select(n=>Png(Raster(n,n,d=>Seal.Draw(d,0,0,n)))).ToArray();
        using(var w=new BinaryWriter(File.Create("Art/Seal.ico")))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int pos=6+16*sizes.Length;
            for (int i=0;i<sizes.Length;i++)
            {
                w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0);
                w.Write((short)1); w.Write((short)32); w.Write(pngs[i].Length); w.Write(pos);
                pos+=pngs[i].Length;
            }
            foreach(var png in pngs) w.Write(png);
        }
        Knock("Drop",1,1);
        Knock("Take",.78,1.15);
        Knock("Check",1.24,1.23);
        Knock("Pick",1.6,.48);
    }

    // Transient impact noise with independently damped wood resonances.
    static void Knock(string name,double ratio,double volume)
    {
        const int hz=44100, count=11025;
        using var w=new BinaryWriter(File.Create("Art/"+name+".wav"));
        void Tag(string tag) => w.Write(Encoding.ASCII.GetBytes(tag));
        Tag("RIFF");w.Write(36+count*2);Tag("WAVEfmt ");w.Write(16);w.Write((short)1);
        w.Write((short)1);w.Write(hz);w.Write(hz*2);w.Write((short)2);w.Write((short)16);Tag("data");w.Write(count*2);
        var random=new Random(65);
        double last=0;
        for(int i=0;i<count;i++)
        {
            double t=(double)i/hz;
            double Hit(double s)
            {
                if(s<0) return 0;
                double f=s*2*Math.PI*ratio;
                last=last*.48+.52*(random.NextDouble()*2-1);
                return (1-Math.Exp(-3200*s))*(.29*Math.Sin(f*816)*Math.Exp(-74*s)+.19*Math.Sin(f*1407+.23)*Math.Exp(-89*s)
                    +.14*Math.Sin(f*2390)*Math.Exp(-135*s)+.21*Math.Sin(f*294)*Math.Exp(-71*s)
                    +.13*Math.Sin(f*485)*Math.Exp(-43*s)+.63*last*Math.Exp(-186*s));
            }
            double v=Hit(t)+.19*Hit(t-.016)+.085*Hit(t-.043);
            if(name=="Take") v+=.52*Hit(t-.071);
            if(name=="Check") v+=.46*Hit(t-.093);
            w.Write((short)(Math.Tanh(v*volume)*22000));
        }
    }
}
