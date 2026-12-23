using System.Windows.Media;

namespace Contrax;

// Both the live display and the editor use the same coordinates and silhouettes.
internal static class ControllerArt
{
    public static FontFamily Font { get; } = new(new Uri("pack://application:,,,/"), "./Fonts/#Giphurs, Segoe UI Symbol");
    public static Geometry Xbox { get; } = Geometry.Parse(
        "M5 3.6A11 11 0 0 1 19 3.6 Q16 2.5 12 5.3 Q8 2.5 5 3.6 M4.1 4.5 Q6 4.5 9.3 8.3 Q3 16 3.6 19 A11 11 0 0 1 4.1 4.5 M19.9 4.5 A11 11 0 0 1 20.4 19 Q21 16 14.7 8.3 Q18 4.5 19.9 4.5 M4.5 20 Q4 17 12 10 Q20 17 19.5 20 A11 11 0 0 1 4.5 20");
    public static Geometry Shell { get; } = Geometry.Parse(
        "M210 50 C138 50 86 43 67 88 C46 140 20 221 20 253 C20 278 33 301 58 306 " +
        "L118 243 Q130 230 151 230 H269 Q290 230 302 243 L362 306 " +
        "C387 301 400 278 400 253 C400 221 374 140 353 88 C334 43 282 50 210 50 Z");
    internal readonly record struct Control(int Id,string Label,int X,int Y,int Width,int Height,bool Round);
    internal static IEnumerable<Control> Layout(bool ps,bool share,bool touch)
    {
        static Control Circle(int id,string text,int x,int y,int r=14) => new(id,text,x,y,2*r,2*r,true);
        for (int side=0;side<2;side++)
        {
            int x = side == 0 ? 112 : 308;
            string prefix = side == 0 ? "L" : "R";
            yield return new(26+side,prefix+(ps?"2":"T"),x,12,48,21,false);
            yield return new(9+side,prefix+(ps?"1":"B"),x,36,74,21,false);
        }
        if (ps && touch) yield return new(20,"Touchpad",210,92,96,46,false);
        yield return Circle(4,"−",ps?147:182,ps?87:115,10);
        yield return Circle(6,"≡",ps?273:238,ps?87:115,10);
        yield return Circle(5,ps?"PS":"",210,ps?139:77,16);
        if (!ps && share) yield return new(15,"↑",210,136,25,16,false);
        yield return Circle(0,ps?"×":"A",308,143);
        yield return Circle(1,ps?"○":"B",336,115);
        yield return Circle(2,ps?"□":"X",280,115);
        yield return Circle(3,ps?"△":"Y",308,87);
        int cx = ps ? 112 : 160, cy = ps ? 115 : 176;
        yield return Circle(11,"▲",cx,cy-21,11);
        yield return Circle(12,"▼",cx,cy+21,11);
        yield return Circle(13,"◀",cx-21,cy,11);
        yield return Circle(14,"▶",cx+21,cy,11);
        for (int side=0;side<2;side++)
        {
            int x = side == 1 ? 260 : ps ? 160 : 112;
            int y = side == 1 || ps ? 176 : 115;
            yield return Circle(28+side,"",x,y,29);
            yield return Circle(7+side,side == 0 ? ps?"L3":"LS" : ps?"R3":"RS",x,y,17);
        }
    }

    internal static Control[] Layout(Pad pad) =>
        Layout(pad.Sony,pad.Controls.Contains(15),pad.Controls.Contains(20)).ToArray();
}
