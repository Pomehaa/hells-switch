using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Orbit {
    // All measurements are device-independent. The drawings are cached, but each
    // placement has its own transform and animation lifetime.
    enum Ornament { Crown, Avatar, Trail, Scratch, Crest, Side, Corner, Feather, Seal, Imprint, Spark, SleepingAvatar, SleepingMoon }
    static class EvolutionArt {
        internal static Color ColorOf(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
        static Brush Paint(string hex){return new SolidColorBrush(ColorOf(hex));}
        internal static LinearGradientBrush Blend(double angle,params string[] colors){
            var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(
                Math.Cos(angle*Math.PI/180),Math.Sin(angle*Math.PI/180))};
            for(int i=0;i<colors.Length;i++)brush.GradientStops.Add(new GradientStop(ColorOf(colors[i]),(double)i/(colors.Length-1)));
            return brush;
        }
        internal static RadialGradientBrush Light(string color,double x=.5,double y=.5,double rx=.5,double ry=.5){
            var center=ColorOf(color);
            var clear=center;clear.A=0;
            return new RadialGradientBrush(center,clear){Center=new Point(x,y),GradientOrigin=new Point(x,y),RadiusX=rx,RadiusY=ry};
        }
        static readonly Brush gold=Blend(55,"#FFF5A9","#F8AE22","#FFF1A3","#E38B10","#FFE261");
        static readonly Brush ember=Blend(82,"#FFDC70","#FF6336","#DD2F1E","#66212D");
        static readonly Brush flame=Blend(90,"#E82C18","#FF6926","#FFC438");
        static readonly Brush column=Blend(0,"#8F530D","#F7B621","#FFF4CC","#FFFDF7","#CE8623");
        static Pen Line(Brush ink,double width){
            return new Pen(ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        }
        static void Path(DrawingContext dc,string path,Brush fill,Brush line=null,double width=1){
            dc.DrawGeometry(fill,line==null?null:Line(line,width),Geometry.Parse(path));
        }
        static readonly Dictionary<int,DrawingImage> icons=new Dictionary<int,DrawingImage>();
        internal static Image Icon(Ornament part,bool angel,double width,bool mirror=false){
            int code=2*(int)part+(angel?1:0);
            DrawingImage source;
            if(!icons.TryGetValue(code,out source)){
                var group=new DrawingGroup();
                using(var dc=group.Open())Draw(dc,part,angel);
                source=new DrawingImage(group);source.Freeze();icons.Add(code,source);
            }
            var image=new Image{Source=source,Width=width,Height=width*source.Height/source.Width,
                IsHitTestVisible=false,Stretch=Stretch.Fill,RenderTransformOrigin=new Point(.5,.5)};
            if(mirror)image.RenderTransform=new ScaleTransform(-1,1);
            return image;
        }
        static void Bounds(DrawingContext dc,double w,double h){dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));}
        // Original pen-and-ink badges. All three share the same 64-unit silhouette
        // and a grayscale palette, including the highlights and the sleep mark.
        static void SleepingAvatar(DrawingContext d,bool angel,bool moon){
            Bounds(d,64,64);
            var black=Paint("#141414");
            var paper=Paint("#E4E4E4");
            var mid=Paint("#939393");
            d.DrawEllipse(Paint("#333333"),Line(mid,1.8),new Point(31,33),29.5,29.5);
            if(moon){
                // A crescent in profile with a striped nightcap, a curled lash and a round nose.
                const string crescent="M35 10C18 6 5 20 6 35C8 56 39 69 55 39C43 48 29 42 29 29Q27 18 35 10Z";
                Path(d,crescent,paper,black,2.8);
                Path(d,"M9 33Q17 57 48 46C34 62 9 52 9 33Z",mid);
                Path(d,"M8 24C9 9 23 5 32 7Q41 7 42 16L35 11L31 16Z",mid,black,2.6);
                Path(d,"M12 18Q16 10 23 10L18 17M25 14Q28 9 31 9L29 14",paper);
                Path(d,"M7 22Q20 11 34 14L32 20Q20 19 8 29Z",paper,black,2.4);
                d.DrawEllipse(paper,Line(black,2),new Point(42,17),4.6,4.6);
                Path(d,"M13 29Q20 36 26 27Q25 37 15 34L11 31L16 32Z",black,black,1.2);
                Path(d,"M16 26Q19 22 23 24",null,black,1.8);
                d.DrawEllipse(black,null,new Point(31,32),5.5,4.6);
                d.DrawEllipse(Brushes.White,null,new Point(32,30.5),2,1.2);
                Path(d,"M18 40Q22 37 24 39M21 39Q25 47 33 41",null,black,2.5);
                Path(d,"M45 23Q46 29 52 30Q46 31 45 37Q44 31 38 30Q44 29 45 23Z",paper);
            }else{
                if(angel){
                    d.PushTransform(new RotateTransform(-10,27,11));
                    d.DrawEllipse(null,Line(black,7),new Point(27,11),15,4.5);
                    d.DrawEllipse(null,Line(paper,4),new Point(27,11),15,4.5);
                    d.Pop();
                    Path(d,"M16 45Q6 48 6 41L9 40Q3 39 3 28L17 34M46 45Q56 48 56 41L53 40Q59 39 59 28L45 34",
                        paper,black,2.4);
                }else{
                    Path(d,"M19 30C8 28 4 16 11 5Q12 17 24 18L26 25M36 25L37 18Q47 15 46 5C53 13 54 26 42 30",
                        black,paper,2.5);
                    Path(d,"M11 16Q12 20 15 21M47 16Q46 20 43 21",null,mid,1.8);
                    Path(d,"M17 33L3 28Q5 43 17 45M45 33L59 28Q57 43 45 45",mid,black,2.5);
                }
                Path(d,"M10 41C10 27 19 19 31 19S52 27 52 41C52 54 40 57 31 57S10 54 10 41Z",
                    angel?paper:Paint("#BDBDBD"),black,3);
                Path(d,"M13 43Q19 54 31 53Q44 53 49 43C47 60 15 60 13 43Z",mid);
                if(angel){
                    Path(d,"M11 35C8 29 12 20 20 21C22 14 33 13 37 19Q51 17 51 35Q43 33 39 26Q33 35 26 27Q23 33 11 35Z",
                        mid,black,2.5);
                    Path(d,"M28 25Q29 19 34 22Q36 26 32 26",null,paper,2);
                }else{
                    Path(d,"M20 26Q22 20 28 16L28 21L37 15Q37 22 34 25",Paint("#BDBDBD"),black,2.5);
                }
                Path(d,"M15 35Q22 42 27 35Q25 44 17 40ZM47 35Q40 42 35 35Q37 44 45 40Z",black,black,1.5);
                d.DrawEllipse(black,null,new Point(31,40.5),4.5,3.3);
                d.DrawEllipse(Brushes.White,null,new Point(30,39.5),1.6,1);
                if(angel)d.DrawEllipse(black,null,new Point(31,48.5),2.8,3.4);
                else {
                    Path(d,"M33 47L36 53L40 45Z",Brushes.White,black,1.5);
                    Path(d,"M22 44Q31 51 40 44",null,black,2.7);
                }
            }
            const string z="M48 7L58 5L50 18L60 16";
            Path(d,z,null,black,7);
            Path(d,z,null,paper,3.8);
        }
        static void Draw(DrawingContext d,Ornament part,bool angel){
            var warm=Paint(angel?"#E8A41D":"#FF7333");
            var ivory=Paint("#FFF6B4");
            switch(part){
                case Ornament.SleepingAvatar:
                case Ornament.SleepingMoon:
                    SleepingAvatar(d,angel,part==Ornament.SleepingMoon);
                    break;
                case Ornament.Crown:
                    Bounds(d,55,34);
                    Path(d,"M5 10 18 18 27 3 37 18 50 9 44 30Q27 34 11 30Z",gold,Paint("#4D2819"),2.4);
                    Path(d,"M14 26H41",null,ivory,2);
                    Path(d,"M27 13 31 18 27 23 23 18Z",Paint(angel?"#163DB0":"#D9341D"));
                    foreach(var p in new[]{new Point(5,9),new Point(50,9),new Point(27,4)})
                        d.DrawEllipse(Paint("#FFD46A"),Line(Paint("#663119"),1.4),p,3,3);
                    break;
                case Ornament.Avatar:
                    Bounds(d,74,60);
                    if(angel){
                        d.DrawEllipse(null,Line(Paint("#A56009"),5),new Point(37,8),18,4);
                        d.DrawEllipse(null,Line(Paint("#FFD932"),3),new Point(37,7),18,4);
                        Path(d,"M22 7Q38 2 52 7",null,Brushes.White,1.6);
                    }else{
                        Path(d,"M22 18Q4 19 9 2Q12 10 23 10Z M52 18Q70 19 65 2Q62 10 51 10Z",ember,Paint("#49101B"),2);
                        Path(d,"M12 9Q14 12 18 12M62 9Q60 12 56 12",null,ivory,2);
                    }
                    break;
                case Ornament.Trail:
                    Bounds(d,252,18);
                    Path(d,"M1 7Q48 5 102 6L126 11H174L183 7H224",null,warm,1.45);
                    Path(d,"M1 7Q36 3 98 6Q36 9 1 7Z",warm);
                    Path(d,angel?"M228 7Q235 7 236 0Q237 7 245 7Q237 8 236 16Q235 8 228 7M245 12L248 9L251 12L248 15Z":
                        "M221 8Q226 2 234 5Q240 7 246 1Q242 12 226 10Z M224 13Q233 14 238 11Q235 17 224 13",warm);
                    break;
                case Ornament.Scratch:
                    Bounds(d,64,88);
                    if(angel){
                        Path(d,"M50 4Q10 30 37 83",null,Paint("#B37A25"),2.6);
                        var xs=new[]{33,26,25,30};
                        for(int i=0;i<4;i++){
                            d.PushTransform(new TranslateTransform(xs[i],22+i*16));d.PushTransform(new RotateTransform(i*13-16));
                            Path(d,"M0 0Q-16 -5 -13 -19Q-1 -12 0 0 M2 5Q17 5 19 -9Q6 -6 2 5",gold,Paint("#B67A23"),1.1);
                            d.Pop();d.Pop();
                        }
                    }else{
                        Path(d,"M9 55Q17 24 44 5Q25 23 20 38L17 39Z M15 72Q24 35 57 9Q34 34 31 45L27 46Z M25 82Q35 53 60 33L44 53L40 55Z",Paint("#FF8035"));
                        Path(d,"M13 44 19 33M24 50 33 34M32 66 40 55",null,ivory,2);
                    }
                    break;
                case Ornament.Crest:
                    Bounds(d,64,64);
                    if(angel){
                        Path(d,"M32 4Q20 12 8 10Q7 46 32 60Q57 46 56 10Q44 12 32 4Z",Paint("#2244AE"),gold,4);
                        Path(d,"M32 12 36 23 45 18 41 28 51 31 41 34 45 44 36 39 32 49 28 39 19 44 23 34 13 31 23 28 19 18 28 23Z",gold);
                        d.DrawEllipse(Brushes.White,null,new Point(32,31),5,5);
                    }else Path(d,"M31 2 22 17h6v17H16V21h6l-9-13-9 13h6v20h18v20h7V41h18V21h6L50 8l-9 13h6v13H35V17h6Z",gold,Paint("#441125"),1.5);
                    break;
                case Ornament.Side:
                    if(angel){
                        Bounds(d,128,520);
                        Path(d,"M-3 513V93Q0 14 67 5Q97 1 126 36L124 58Q77 -5 37 49Q17 70 17 106V513Z",column,Paint("#B47720"),2);
                        Path(d,"M8 512V100Q12 18 70 18Q104 18 128 53",null,Paint("#BF8022"),2);
                        Path(d,"M14 520V100Q17 34 63 23",null,ivory,3);
                        Path(d,"M0 98H25L24 105H19V114H0M0 447H20V454H24V462H0",gold,Paint("#AF7222"),1.8);
                        Path(d,"M12 78 19 95 12 106 5 95Z",ivory,Paint("#B9760F"),1.6);
                    }else{
                        Bounds(d,40,520);
                        Path(d,"M-1 0 17 12 9 52 22 104 17 131 26 165 12 191 17 238 8 253 24 298 11 323 21 348 16 399 32 423 13 458 38 482 0 519Z",Paint("#24171F"),Paint("#743222"),1.4);
                        Path(d,"M2 31 11 46 9 57 20 105 3 81 7 103 1 98ZM1 122 22 165 9 158 15 173ZM0 237 12 242 7 252 21 297 0 279ZM0 359 14 393 10 424 28 421 13 456 0 439Z",Paint("#4A2024"));
                        Path(d,"M1 29 9 57 4 62 12 107 3 90M24 165 6 149 14 177 1 192M2 234 9 241 6 254 18 277 2 269M4 333 17 346 10 352 12 374M0 392 12 419 7 441 25 427 17 463",null,ember,2.5);
                        Path(d,"M3 36 8 54M7 153 13 171M6 254 10 263M8 441 20 431",null,ivory,1.8);
                    }
                    break;
                case Ornament.Corner:
                    if(angel){
                        Bounds(d,62,112);
                        const string chain="M31 1V36M31 37 5 84M31 37 57 84M31 37V84";
                        Path(d,chain,null,Paint("#7D4514"),3);Path(d,chain,null,Paint("#FFDC73"),1.5);
                        d.DrawEllipse(gold,Line(Paint("#8F5413"),1.6),new Point(31,34),5.5,5.5);
                        Path(d,"M3 82Q31 87 59 82Q53 105 31 105Q9 105 3 82Z",gold,Paint("#935719"),2.2);
                        Path(d,"M15 89Q21 99 30 98",null,ivory,3);
                    }else{
                        Bounds(d,150,185);
                        Path(d,"M0 182Q48 176 27 121Q11 85 48 52Q38 91 61 95Q93 105 73 66Q57 30 93 6Q78 38 104 66Q137 105 103 134Q129 130 134 107Q162 161 112 182Z",flame,Paint("#A22E1A"),2);
                        Path(d,"M27 180Q64 172 49 130Q39 113 44 99Q86 146 84 92Q85 79 87 73Q117 102 93 144Q86 162 122 143Q113 166 87 182Z",Paint("#FFCB32"));
                        Path(d,"M52 181Q87 162 67 134Q93 154 87 166L113 159Q100 176 83 181Z",ivory);
                        Path(d,"M35 41Q25 30 41 10Q37 34 46 37Z M126 79Q121 60 135 50Q126 68 139 71Z",flame);
                    }
                    break;
                case Ornament.Feather:
                    Bounds(d,52,26);
                    Path(d,"M3 23Q17 2 50 2Q42 22 22 20L25 16L13 22H9",Brushes.Ivory,Paint("#AD650E"),1.5);
                    Path(d,"M1 25Q25 17 42 7",null,warm,1.5);
                    break;
                case Ornament.Seal:
                    Bounds(d,300,300);
                    var center=new Point(150,150);
                    var pen=Line(angel?Paint("#E09810"):Paint("#FF8143"),2.5);
                    foreach(int r in angel?new[]{135,127}:new[]{145,138})d.DrawEllipse(null,pen,center,r,r);
                    if(angel){
                        foreach(int angle in new[]{57,-57}){
                            d.PushTransform(new RotateTransform(angle,150,150));d.DrawEllipse(null,pen,center,100,145);d.Pop();
                        }
                        for(int i=0;i<36;i++){
                            d.PushTransform(new RotateTransform(i*10,150,150));
                            Path(d,"M150 0 154 52 146 52Z",ivory);
                            if(i%3==0)Path(d,"M150 0Q151 13 162 15Q151 17 150 31Q149 17 138 15Q149 13 150 0",ivory,warm,1.5);
                            d.Pop();
                        }
                    }else{
                        Point prev=new Point(150,288);
                        for(int i=1;i<=5;i++){
                            double a=i*Math.PI*.8;
                            var p=new Point(150+138*Math.Sin(a),150+138*Math.Cos(a));
                            d.DrawLine(pen,prev,p);d.DrawEllipse(Brushes.Wheat,pen,p,5,5);prev=p;
                        }
                    }
                    break;
                case Ornament.Imprint:
                    Bounds(d,100,100);
                    var sealLine=Line(warm,2.1);
                    foreach(int r in angel?new[]{29,34}:new[]{47,42})d.DrawEllipse(null,sealLine,new Point(50,50),r,r);
                    if(angel){
                        Path(d,"M50 27Q53 47 73 50 53 53 50 73 47 53 27 50 47 47 50 27Z",warm);
                        for(int i=0;i<16;i++){
                            d.PushTransform(new RotateTransform(i*22.5,50,50));
                            Path(d,"M47 13 50 2 53 13Z",warm);d.Pop();
                        }
                    }else Path(d,"M50 92 25 16 90 63 10 63 75 16Z",null,warm,2.1);
                    break;
                case Ornament.Spark:
                    Bounds(d,24,24);
                    if(angel)Path(d,"M12 0Q13 11 23 12Q13 13 12 24Q11 13 1 12Q11 11 12 0",Paint("#FFBF27"));
                    else {
                        d.DrawEllipse(Light("#FFFF4B0C"),null,new Point(12,12),12,12);
                        Path(d,"M7 18Q7 11 17 6Q17 14 7 18Z",Paint("#FFD27B"));
                    }
                    break;
            }
        }

        // Source strips contain only the landscape below the last profile row.
        static readonly Dictionary<string,BitmapSource> paintings=new Dictionary<string,BitmapSource>();
        internal static BitmapSource Painting(string name){
            BitmapSource art;
            if(paintings.TryGetValue(name,out art))return art;
            using(var stream=typeof(EvolutionArt).Assembly.GetManifestResourceStream("Hells.Scene."+name)){
                art=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                art.Freeze();paintings.Add(name,art);return art;
            }
        }
        // The lifetime of every decorative clock follows its visual. Unloaded
        // controls and minimized windows should neither tick nor hold the owner.
        internal static void WhileVisible(FrameworkElement element,Action<bool> run){
            Window owner=null;
            bool active=false;
            Action refresh=delegate{
                bool visible=owner!=null && element.IsVisible && owner.WindowState!=WindowState.Minimized;
                if(active!=visible){active=visible;run(active);}
            };
            EventHandler change=delegate{refresh();};
            element.Loaded+=delegate{
                owner=Window.GetWindow(element);
                if(owner!=null)owner.StateChanged+=change;
                refresh();
            };
            element.IsVisibleChanged+=delegate{refresh();};
            element.Unloaded+=delegate{
                if(owner!=null)owner.StateChanged-=change;
                owner=null;refresh();
            };
        }
        internal static void Animate(FrameworkElement visual,IAnimatable target,DependencyProperty property,
            double from,double to,double seconds,bool reverse=true,double offset=0){
            var anim=new DoubleAnimation(from,to,TimeSpan.FromSeconds(seconds)){
                AutoReverse=reverse,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromSeconds(-offset)
            };
            Timeline.SetDesiredFrameRate(anim,20);
            anim.Freeze();
            WhileVisible(visual,play=>target.BeginAnimation(property,play?anim:null));
        }
    }

    /// <summary>Only the two fixed-height paintings are cached. Their surfaces stay
    /// the same size even when the profile list spans many screens.</summary>
    sealed class EvolutionLandscape:Grid {
        sealed class Strip:FrameworkElement {
            readonly Action<DrawingContext,double> paint;
            internal Strip(double height,VerticalAlignment edge,Action<DrawingContext,double> draw){
                Height=height;VerticalAlignment=edge;paint=draw;
                CacheMode=new BitmapCache{SnapsToDevicePixels=true};
                RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            }
            protected override void OnRender(DrawingContext dc){
                if(ActualWidth>0)paint(dc,ActualWidth);
            }
        }
        readonly int stage;
        readonly bool angel;
        readonly Color paper;
        internal EvolutionLandscape(int level,bool celestial,Brush background){
            stage=level;angel=celestial;paper=((SolidColorBrush)background).Color;
            IsHitTestVisible=false;ClipToBounds=true;
            Children.Add(new Strip(239,VerticalAlignment.Top,Sky));
            if(stage>=9)Children.Add(new Strip(angel?106:125,VerticalAlignment.Bottom,Ground));
            if(stage>=7){
                var edge=new SolidColorBrush(EvolutionArt.ColorOf(angel?"#DDC3892E":"#62FB6723"));
                Children.Add(new Border{BorderBrush=edge,BorderThickness=new Thickness(1)});
            }
        }
        LinearGradientBrush Fade(double start,double end,bool reverse=false){
            var clear=paper;clear.A=0;
            var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            b.GradientStops.Add(new GradientStop(reverse?paper:clear,start));
            b.GradientStops.Add(new GradientStop(reverse?clear:paper,end));
            return b;
        }
        void Sky(DrawingContext dc,double w){
            var sky=new Rect(0,0,w,239);
            dc.PushClip(new RectangleGeometry(sky));
            dc.DrawRectangle(EvolutionArt.Light(angel?"#89FFE4A2":"#29F53A1A",.5,.65,.29,.72),null,sky);
            if(stage>=6){
                dc.PushOpacity(stage>=9?1:.66);
                var b=new ImageBrush(EvolutionArt.Painting(angel?"heaven":"inferno")){Stretch=Stretch.UniformToFill};
                dc.DrawRectangle(b,null,sky);
                dc.DrawRectangle(EvolutionArt.Light(angel?"#FFFFF9ED":"#FF1D0E17",.17,.23,.33,.6),null,sky);
                dc.DrawRectangle(EvolutionArt.Light(angel?"#4BFFF9ED":"#B8270914",.88,.18,.28,.59),null,sky);
                dc.Pop();
                if(stage==10){
                    var center=new Point(w/2,125);
                    var ray=new SolidColorBrush(EvolutionArt.ColorOf(angel?"#62FFF5BA":"#3DFFB343"));
                    var thin=new Pen(ray,angel?3:.9);
                    for(int i=0;i<32;i++){
                        double a=i*Math.PI/16+.04;
                        var v=new Vector(Math.Cos(a),Math.Sin(a));
                        dc.DrawLine(thin,center+v*33,center+v*(140+50*(i%4)));
                    }
                    dc.DrawRectangle(EvolutionArt.Light(angel?"#ACFFFFE4":"#5BFF8D18",.5,.53,.27,.68),null,sky);
                }
            }
            dc.DrawRectangle(Fade(stage>=9?.55:.44,.96),null,sky);
            dc.Pop();
        }
        void Ground(DrawingContext dc,double w){
            var area=new Rect(0,0,w,angel?106:125);
            dc.DrawImage(EvolutionArt.Painting(angel?"AngelFloor":"HellFloor"),area);
            dc.DrawRectangle(Fade(0,.27,true),null,area);
        }
    }
}
