using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Orbit {
    static class Art {
        static Path Ink(Canvas host,string data,Brush fill,Brush line=null,double width=0){
            var d=Geometry.Parse(data);d.Freeze();
            var path=new Path{Data=d,Fill=fill,Stroke=line,StrokeThickness=width,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            host.Children.Add(path);return path;
        }
        static Viewbox Fit(Canvas sheet,double w,double h){
            return new Viewbox{Child=sheet,Width=w,Height=h,Stretch=Stretch.Uniform,IsHitTestVisible=false};
        }
        internal const string TitleLine="Hell’S";
        internal const string Product=TitleLine+" Switch";
        // The two supplied images stay intact. The UI displays only the emblem in each one.
        static readonly Lazy<Brush> emblem=new Lazy<Brush>(()=>ReadEmblem("Hells.Brand",13,24));
        static readonly Lazy<Brush> lightEmblem=new Lazy<Brush>(()=>ReadEmblem("Hells.Brand.Light",15,22));
        static Brush ReadEmblem(string resource,double x,double y){
            using(var src=typeof(Art).Assembly.GetManifestResourceStream(resource)){
                if(src==null)throw new InvalidOperationException(Lang.T("Не найден логотип ")+Product+".");
                var bitmap=BitmapFrame.Create(src,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                bitmap.Freeze();
                var paint=new ImageBrush(bitmap){
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect(x/bitmap.PixelWidth,y/bitmap.PixelHeight,50.0/bitmap.PixelWidth,50.0/bitmap.PixelHeight),
                    Stretch=Stretch.Fill
                };
                paint.Freeze();return paint;
            }
        }
        public static FrameworkElement Mark(double size,bool light=false){
            var logo=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.34),
                Background=light?lightEmblem.Value:emblem.Value,IsHitTestVisible=false};
            RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
            if(!light || size<25)return logo;
            // Put the shadow on its own layer. Softening the emblem itself blurs the fine lines.
            var group=new Grid{Width=size,Height=size,IsHitTestVisible=false};
            var backing=new Border{Background=Brushes.White,CornerRadius=logo.CornerRadius,Margin=new Thickness(1)};
            backing.Effect=new System.Windows.Media.Effects.DropShadowEffect{
                Color=Color.FromRgb(180,35,48),Opacity=.145,BlurRadius=12,Direction=270,ShadowDepth=2
            };
            group.Children.Add(backing);group.Children.Add(logo);return group;
        }
        public static FrameworkElement ModeIcon(bool moon,Brush tone){
            var c=new Canvas{Width=24,Height=24};
            if(moon)Ink(c,"M20.9 14.2 A9.2 9.2 0 0 1 9.8 3.1 A9.2 9.2 0 1 0 20.9 14.2 Z",null,tone,2.1);
            else{
                Ink(c,"M7.3 12 A4.7 4.7 0 1 1 16.7 12 A4.7 4.7 0 1 1 7.3 12Z",null,tone,2);
                Ink(c,"M12 1.5 V3.6 M12 20.4 V22.5 M1.5 12 H3.6 M20.4 12 H22.5 M4.55 4.55 L6 6 M18 18 L19.45 19.45 M4.55 19.45 L6 18 M18 6 L19.45 4.55",null,tone,2);
            }
            return Fit(c,18,18);
        }
        // Three independent, slightly tapered pen strokes at the end of a page title.
        public static FrameworkElement Rays(Brush color){
            var c=new Canvas{Width=31,Height=25};
            Ink(c,"M2 14 Q0 13 1 8 L3 2 Q5 -1 7 2 Q8 3 6 7 L3.7 14 Z "+
                "M8 16 Q8 14 17 4 Q21 1 22 5 Q23 7 11 17Z "+
                "M14 21 Q28 15 29 18 Q32 22 15 23Z",color);
            return Fit(c,25,21);
        }
        public static FrameworkElement Stroke(Brush color){
            var c=new Canvas{Width=100,Height=7};
            Ink(c,"M1 5 Q14 .4 48 1 C61 1 84 1 99 4 Q100 6 95 5.5 Q46 4 2 7Z",color);
            return new Viewbox{Child=c,Stretch=Stretch.Fill,Height=5,IsHitTestVisible=false};
        }
        public static FrameworkElement Refresh(Brush color){
            var c=new Canvas{Width=20,Height=20};
            Ink(c,"M17 7 A7.5 7.5 0 1 0 17 13 M17 2 V7 H12",null,color,1.9);
            return Fit(c,17,17);
        }
        public static FrameworkElement Pin(Brush color,bool pinned){
            var c=new Canvas{Width=24,Height=24};
            Ink(c,"M14.4 2.4 L21.6 9.6 L19 11 L15.6 14.4 Q16.2 17 14.1 19.1 L4.9 9.9 Q7 7.8 9.6 8.4 L13 5 Z",pinned?color:null,color,1.8);
            Ink(c,"M9.5 14.5 L3 21",null,color,1.9);
            return Fit(c,17,17);
        }
    }

    // One drawing per meter, including the fractional tick at the boundary.
    sealed class TickMeter:FrameworkElement {
        readonly int value; readonly Brush foreground,track;
        internal TickMeter(int percent,Brush filled,Brush empty){
            value=Math.Max(0,Math.Min(100,percent));foreground=filled;track=empty;
            SnapsToDevicePixels=true;Height=13;IsHitTestVisible=false;
        }
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;
            if(w<6||h<=0)return;
            int n=(int)Math.Max(8,Math.Min(48,Math.Floor(w/5.15)));
            double pitch=w/n,gap=Math.Max(1.6,pitch*.39),end=w*value/100.0;
            for(int i=0;i<n;++i){
                double x=Math.Round(i*pitch),r=Math.Round((i+1)*pitch-gap);
                Rect bar=new Rect(x,0,Math.Max(1,r-x),h);
                if(end>=r)dc.DrawRoundedRectangle(foreground,null,bar,1.1,1.1);
                else{
                    dc.DrawRoundedRectangle(track,null,bar,1.1,1.1);
                    if(end>x)dc.DrawRoundedRectangle(foreground,null,new Rect(x,0,end-x,h),.65,.65);
                }
            }
        }
    }
}
