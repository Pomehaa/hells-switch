using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbit {
    enum CityView { Lane, Square, Roofs, Valley, Bridge, Rampart, Hill, Summit, Clouds }

    // Size is the drawing box, in a 300 DIP theatre. Base is the contact
    // line in 160ths of the original animation. No per-frame recentering:
    // jumps, squash, flight and the tiny towns retain their authored movement.
    sealed class ScenePose {
        internal readonly CityView View;
        internal readonly int Size,Base,Ground,Offset,Beat;
        internal readonly double Zoom,Kick;
        internal double Top {get{return Ground-Size*Base/160.0;}}
        internal bool Sky {get{return View==CityView.Clouds;}}
        ScenePose(CityView view,int size,int line,int ground,int x,double zoom,int beat,double kick){
            View=view;Size=size;Base=line;Ground=ground;Offset=x;Zoom=zoom;Beat=beat;Kick=kick;
        }
        // Beat numbers refer to the 20 fps tracks in each supplied HTML preview.
        static readonly ScenePose[] infernal={
            new ScenePose(CityView.Lane,101,150,253,4,1.14,80,0),
            new ScenePose(CityView.Lane,128,149,259,3,1.01,71,.65),
            new ScenePose(CityView.Roofs,157,137,199,0,1.06,87,0),
            new ScenePose(CityView.Square,193,142,255,-4,1.02,94,.85),
            new ScenePose(CityView.Bridge,207,150,267,7,1.02,102,1.5),
            new ScenePose(CityView.Rampart,227,152,278,1,1.02,105,1.6),
            new ScenePose(CityView.Hill,249,150,284,-3,1.09,103,2.4),
            new ScenePose(CityView.Hill,269,153,283,0,1.01,106,1.2),
            new ScenePose(CityView.Summit,287,152,282,0,1.01,104,3.2),
            new ScenePose(CityView.Clouds,300,150,281,0,1.04,112,0)
        };
        static readonly ScenePose[] celestial={
            new ScenePose(CityView.Lane,109,149,252,4,1.14,88,0),
            new ScenePose(CityView.Lane,133,152,258,5,1.01,97,0),
            new ScenePose(CityView.Roofs,163,136,196,1,1.03,99,0),
            new ScenePose(CityView.Square,201,141,256,2,1.03,78,.75),
            new ScenePose(CityView.Bridge,214,152,269,0,1.02,89,1.1),
            new ScenePose(CityView.Rampart,232,153,278,9,1.02,87,1.1),
            new ScenePose(CityView.Hill,251,149,283,0,1.06,112,2.5),
            new ScenePose(CityView.Valley,253,152,245,0,1.12,160,0),
            new ScenePose(CityView.Valley,266,152,255,0,1.01,117,0),
            new ScenePose(CityView.Clouds,300,151,283,0,1.02,141,0)
        };
        internal static ScenePose For(bool angel,int level){return (angel?celestial:infernal)[level-1];}
    }

    sealed class CityScene:FrameworkElement {
        static readonly BitmapSource[] plates=new BitmapSource[9];
        static BitmapSource Plate(CityView view){
            int index=(int)view;
            if(plates[index]!=null)return plates[index];
            string id=index<4?"Borough":index<8?"Ramparts":"Firmament";
            using(var src=typeof(CityScene).Assembly.GetManifestResourceStream("Hells.Scene."+id)){
                var art=BitmapFrame.Create(src,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                art.Freeze();
                if(view==CityView.Clouds)return plates[index]=art;
                // Separate the four full-bleed paintings at their common seam.
                int w=art.PixelWidth/2,h=art.PixelHeight/2;
                for(int slot=0;slot<4;slot++){
                    var plate=new CroppedBitmap(art,new Int32Rect(slot%2*w+5,slot/2*h+5,w-10,h-10));
                    plate.Freeze();plates[index/4*4+slot]=plate;
                }
                return plates[index];
            }
        }
        readonly bool angel;
        readonly int stage;
        readonly ScenePose pose;
        readonly BitmapSource painting;
        readonly RadialGradientBrush light,dim;
        readonly Pen birdPen;
        int frame;
        internal CityScene(bool celestial,int level){
            angel=celestial;stage=level;pose=ScenePose.For(angel,stage);
            IsHitTestVisible=false;ClipToBounds=true;
            painting=Plate(pose.View);
            light=new RadialGradientBrush(Colors.White,Color.FromArgb(0,255,255,255));
            dim=new RadialGradientBrush(Color.FromArgb(170,15,15,15),Color.FromArgb(0,15,15,15));
            light.Freeze();dim.Freeze();
            birdPen=new Pen(new SolidColorBrush(Color.FromArgb(165,36,36,36)),.9);
            birdPen.StartLineCap=birdPen.EndLineCap=PenLineCap.Round;
            birdPen.Freeze();
            // The backdrop pans and scales on every tick. Use linear filtering
            // on this layer only; character cels retain their full detail.
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
        }
        internal void SetFrame(int index){
            if(index==frame)return;
            frame=index;InvalidateVisual();
        }
        static double Pulse(double elapsed,double length){
            return elapsed<0 || elapsed>length?0:Math.Sin(Math.PI*elapsed/length);
        }
        // Flapping birds cross behind the sprite. They give a constant reference
        // for the increasingly high camera, shrinking with the distant rooftops.
        void Birds(DrawingContext dc,double w,double t){
            if(stage<3 || pose.Sky)return;
            double size=stage==3?6.5:stage<=6?4.8:3.1;
            for(int i=0;i<3;i++){
                double x=(w+100)*t-60-i*12,y=49+6*Math.Sin(t*4*Math.PI+i*.64)+i*5;
                double flap=Math.Cos(2*Math.PI*t*19+i*.71);
                dc.DrawLine(birdPen,new Point(x-size,y+size*.7*flap),new Point(x,y));
                dc.DrawLine(birdPen,new Point(x,y),new Point(x+size,y+size*.7*flap));
            }
        }
        void Dust(DrawingContext dc,double w,double time){
            // A few hand-inked motes spiral along the edges of the animated cel.
            for(int i=0;i<(pose.Sky?18:9);i++){
                double p=(time*(1+i%2)+i*.381966)%1;
                double x=w*(.16+.68*((.73*i+.2)%1))+10*Math.Sin(p*6.283+i);
                double y=(pose.Sky?276:236)-p*(pose.Sky?249:152);
                double r=(.85+.43*(i%3))*Math.Sin(p*Math.PI);
                dc.PushOpacity(.83*Math.Sin(p*Math.PI));
                dc.DrawEllipse(Brushes.White,null,new Point(x,y),r,r);
                if(pose.Sky && i%3==0){
                    dc.DrawEllipse(Brushes.White,null,new Point(x,y),.35*r,3.5*r);
                    dc.DrawEllipse(Brushes.White,null,new Point(x,y),2.6*r,.4*r);
                }
                dc.Pop();
            }
        }
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;
            if(w<=0 || h<=0)return;
            double t=frame/200.0,phase=2*Math.PI*t;
            double dt=frame-pose.Beat;
            if(!angel && stage==9 && frame<91)dt=frame-49;
            if(!angel && stage==2 && frame>=80)dt=frame-81;
            double impact=pose.Kick*Pulse(dt,13)*Math.Sin(dt*2.52);
            double swell=Pulse(dt+6,pose.Sky?33:15);
            // Overscan keeps the picture edge outside the rounded viewport.
            double zoom=pose.Zoom*(1+.012*(1-Math.Cos(phase)));
            double scale=Math.Max((w+12)/painting.PixelWidth,(h+12)/painting.PixelHeight)*zoom;
            double bw=painting.PixelWidth*scale,bh=painting.PixelHeight*scale;
            bool flying=pose.Sky || stage==3 || pose.View==CityView.Valley;
            double panX=(flying?5:.4)*Math.Sin(phase)+impact*.58;
            double panY=(flying?3:.25)*Math.Sin(phase*2)+impact;
            double anchor=pose.Sky?.70:pose.View==CityView.Valley?.9:.82;
            dc.DrawImage(painting,new Rect((w-bw)*.5+panX,(h-bh)*anchor+panY,bw,bh));
            if(!angel){
                dc.PushOpacity((pose.Sky?74+42*swell:36)/255.0);
                dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,w,h));
                dc.Pop();
            }
            Birds(dc,w,t);
            // The final town and its lamps are part of the animation. All scene
            // effects stay behind it; no duplicate foreground streets or silhouettes.
            dc.PushOpacity((angel?.16:.09)+swell*(pose.Sky?.55:.23));
            dc.DrawEllipse(light,null,new Point(w*.5,pose.Sky?212:153),pose.Size*.91,pose.Size*.78);
            dc.Pop();
            if(stage!=3 && pose.View!=CityView.Valley && !pose.Sky){
                dc.PushOpacity(stage<=2?.46:.59);
                dc.DrawEllipse(dim,null,new Point(w*.5+pose.Offset,pose.Ground),pose.Size*(stage==4?.55:.4),stage==4?11:8);
                dc.Pop();
            }
            Dust(dc,w,t);
        }
    }
}
