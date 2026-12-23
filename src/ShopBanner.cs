using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Orbit {
    sealed partial class Shell {
        readonly Stopwatch shopCooldown=new Stopwatch();
        readonly Stopwatch shopSchedule=new Stopwatch();
        readonly Stopwatch weeklyWait=new Stopwatch(),weeklyDisplay=new Stopwatch();
        const int BannerDelay=7000,WeeklyDuration=8000,BannerFade=420;
        bool WeeklyShowing {get{return weeklyDisplay.IsRunning && weeklyDisplay.ElapsedMilliseconds<WeeklyDuration;}}
#if CHARACTER_CHECKS
        // Off-screen fixtures must never activate a window on the user's desktop.
        internal bool? TestBannerActive,TestBannerMotion;
        bool BannerForeground {get{return TestBannerActive??IsActive;}}
        bool BannerMotion {get{return TestBannerMotion??SystemParameters.ClientAreaAnimation;}}
#else
        bool BannerForeground {get{return IsActive;}}
        bool BannerMotion {get{return SystemParameters.ClientAreaAnimation;}}
#endif
        void CycleShop(FrameworkElement slot,FrameworkElement link){
            // Turning Windows animations off must not turn a timed banner into
            // a permanent one. Only the transitions depend on this preference.
            int fade=BannerMotion?BannerFade:0;
            bool besidePortrait=Evolved;
            var lift=new TranslateTransform();
            var size=new ScaleTransform();
            var motion=new TransformGroup();motion.Children.Add(size);motion.Children.Add(lift);
            slot.RenderTransformOrigin=new Point(.5,.5);slot.RenderTransform=motion;
            Action<bool,int> paint=(visible,remaining)=>{
                link.IsHitTestVisible=visible;
                link.Focusable=visible;
                // Hidden keeps the measured slot intact and stops ShopBanner.RunLoop.
                link.Visibility=visible || remaining>0?Visibility.Visible:Visibility.Hidden;
                if(remaining>0){
                    Action<IAnimatable,DependencyProperty,double,double> slide=(target,property,on,off)=>{
                        double end=visible?on:off;
                        double start=end+((visible?off:on)-end)*remaining/fade;
                        var change=new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(remaining)){
                            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
                        Timeline.SetDesiredFrameRate(change,30);
                        target.BeginAnimation(property,change);
                    };
                    slide(slot,OpacityProperty,1,0);
                    slide(lift,besidePortrait?TranslateTransform.YProperty:TranslateTransform.XProperty,0,besidePortrait?7:-22);
                    slide(size,ScaleTransform.ScaleXProperty,1,.96);
                    slide(size,ScaleTransform.ScaleYProperty,1,.96);
                }else{
                    // Clearing the animation restores the old base value. Explicitly
                    // set the resting opacity so a visible slot stays visible.
                    slot.BeginAnimation(OpacityProperty,null);slot.Opacity=visible?1:0;
                    lift.BeginAnimation(besidePortrait?TranslateTransform.YProperty:TranslateTransform.XProperty,null);
                    size.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    size.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                }
            };
            paint(false,0);
            if(S.WeeklyBanner){CycleWeeklyShop(slot,paint,fade);return;}
            const int first=BannerDelay,hide=17000,show=42000,period=52000;
            var timer=new DispatcherTimer(DispatcherPriority.Background,slot.Dispatcher);
            Action sync=delegate{
                timer.Stop();
                if(S.WeeklyBanner){paint(false,0);return;}
                long total=shopSchedule.ElapsedMilliseconds;
                int now=(int)(total%period);
                bool visible=(now>=first && now<hide) || now>=show;
                int elapsed=now<first?now:now<hide?now-first:now<show?now-hide:now-show;
                int remaining=total<first?0:Math.Max(0,fade-elapsed);
                paint(visible,remaining);
                int next=remaining>0?now+remaining:now<first?first:now<hide?hide:now<show?show:period;
                timer.Interval=TimeSpan.FromMilliseconds(next-now);
                timer.Start();
            };
            timer.Tick+=delegate{sync();};
            EvolutionArt.WhileVisible(slot,play=>{
                if(play){shopSchedule.Start();sync();}
                else timer.Stop();
            });
        }
        void CycleWeeklyShop(FrameworkElement slot,Action<bool,int> paint,int fade){
            var timer=new DispatcherTimer(DispatcherPriority.Background,slot.Dispatcher);
            Action<int> wake=ms=>{timer.Interval=TimeSpan.FromMilliseconds(Math.Max(1,ms));timer.Start();};
            ScrollViewer viewer=null;
            Action stop=delegate{timer.Stop();weeklyWait.Reset();weeklyDisplay.Reset();paint(false,0);};
            Action sync=delegate{
                timer.Stop();
                if(viewer==null || view!=viewer || Page!=0 || exit || !slot.IsVisible)return;
                if(!BannerForeground || !IsEnabled || WindowState==WindowState.Minimized ||
                    viewer.VerticalOffset>1 || switchPending || switchMessage!="" || other){
                    stop();return;
                }
                if(!weeklyDisplay.IsRunning){
                    if(!S.WeeklyBannerDue(J.Now))return;
                    weeklyWait.Start();
                    long delay=BannerDelay-weeklyWait.ElapsedMilliseconds;
                    if(delay>0){wake((int)delay);return;}
                    // A background quota read owns the store. Wait for it to
                    // finish without interrupting the user or competing to save.
                    if(busy || dragging || sortMenu!=null || slot.ActualWidth<100){wake(500);return;}
                    weeklyWait.Reset();
                    if(!db.TryBeginWeeklyBanner(J.Now))return;
                    weeklyDisplay.Restart();
                }
                long elapsed=weeklyDisplay.ElapsedMilliseconds;
                if(elapsed>=WeeklyDuration){stop();return;}
                int left=WeeklyDuration-(int)elapsed;
                if(left<=fade){paint(false,left);wake(left);return;}
                int enter=Math.Max(0,fade-(int)elapsed);
                paint(true,enter);
                wake(enter>0?enter:left-fade);
            };
            EventHandler focus=delegate{sync();};
            ScrollChangedEventHandler scrolled=delegate(object sender,ScrollChangedEventArgs e){
                if(e.VerticalChange!=0)sync();
            };
            timer.Tick+=delegate{sync();};
            EvolutionArt.WhileVisible(slot,play=>{
                if(play){
                    viewer=view;
                    Activated+=focus;Deactivated+=focus;
                    if(viewer!=null)viewer.ScrollChanged+=scrolled;
                    sync();
                }else{
                    timer.Stop();Activated-=focus;Deactivated-=focus;
                    if(viewer!=null)viewer.ScrollChanged-=scrolled;
                    // Keep the original deadline on a redraw of the same list.
                    if(!IsVisible || WindowState==WindowState.Minimized || Page!=0)stop();
                    viewer=null;
                }
            });
        }
        Button ShopLink(){
            // Eligibility follows earned XP, independently of the equipped form or palette.
            if(!BranchChosen || S.Character.Stage<3)return null;
            if(S.WeeklyBanner && !WeeklyShowing && !S.WeeklyBannerDue(J.Now))return null;
            var visual=new ShopBanner(Lang.Russian,Evolved?(AngelTheme?8:7):SelectedStyle,!Evolved && Valid(O.Accent)?Hex(accent):null,BannerMotion);
            var tip=Lang.T("Открыть @hell_seller_bot в Telegram");
            var button=new Button{Width=260,Height=78,Background=Brushes.Transparent,Template=ButtonStyle(shop:true),
                Cursor=Cursors.Hand,Content=visual,ToolTip=tip,Padding=new Thickness(0),BorderThickness=new Thickness(0)};
            AutomationProperties.SetName(button,visual.Description+" · "+tip);
            AutomationProperties.SetAutomationId(button,"SellerBanner");
            AutomationProperties.SetHelpText(button,ShopBanner.Link);
            ToolTipService.SetPlacement(button,System.Windows.Controls.Primitives.PlacementMode.Bottom);
            ToolTipService.SetInitialShowDelay(button,1200);
            MouseEventHandler track=(sender,e)=>{
                if(e.StylusDevice==null && button.IsMouseOver)visual.TrackMouse(e.GetPosition(visual));
            };
            button.MouseEnter+=track;
            button.MouseMove+=track;
            button.MouseLeave+=delegate{visual.LeaveMouse();};
            button.Click+=delegate{ActivateShop(visual);};
            return button;
        }
        internal Action<string> OpenShop=address=>{
            using(Process.Start(new ProcessStartInfo(address){UseShellExecute=true})){}
        };
        async void ActivateShop(ShopBanner visual){
            if(shopCooldown.IsRunning && shopCooldown.ElapsedMilliseconds<850)return;
            shopCooldown.Restart();
            if(visual.PlayClick())await Task.Delay(320);
            if(exit || !IsLoaded)return;
            try{OpenShop(ShopBanner.Link);}
            catch(Exception){Report(Lang.T("Не удалось открыть Telegram. Ссылка — https://t.me/hell_seller_bot"));}
        }
    }

    // Both HTML files are embedded as data. Only the supplied artwork, copy and
    // keyframes are read. No web view, external content or script execution.
    sealed class BannerSource {
        internal readonly string Description,Title,Prefix,Price;
        internal readonly BitmapImage Image;
        internal readonly Dictionary<string,Geometry> Clips=new Dictionary<string,Geometry>();
        readonly Dictionary<string,Pose[]> tracks=new Dictionary<string,Pose[]>();
        internal readonly double Seconds;
        internal static readonly Lazy<BannerSource> Russian=new Lazy<BannerSource>(()=>new BannerSource("Ru"));
        internal static readonly Lazy<BannerSource> English=new Lazy<BannerSource>(()=>new BannerSource("En"));

        static double Number(string s){return double.Parse(s,CultureInfo.InvariantCulture);}
        static string ReadField(string html,string pattern){
            var field=Regex.Match(html,pattern);
            if(!field.Success)throw new InvalidDataException("Missing banner field: "+pattern);
            return field.Groups[1].Value;
        }
        BannerSource(string language){
            string html;
            using(var stream=typeof(BannerSource).Assembly.GetManifestResourceStream("Hells.Banner."+language))
            using(var reader=new StreamReader(stream))html=reader.ReadToEnd();
            Description=ReadField(html,"aria-label=\"([^\"]+)\"");
            Title=ReadField(html,"hell-shop__title\">([^<]+)<");
            Prefix=ReadField(html,"hell-shop__for\">([^<]+)<");
            Price=ReadField(html,"hell-shop__price\">([^<]+)<");
            Seconds=Number(ReadField(html,@"--hell-cycle:\s*([\d.]+)s"));
            string data=ReadField(html,"data:image/png;base64,([A-Za-z0-9+/=]+)");
            using(var png=new MemoryStream(Convert.FromBase64String(data))){
                Image=new BitmapImage();
                Image.BeginInit();Image.CacheOption=BitmapCacheOption.OnLoad;
                Image.StreamSource=png;Image.EndInit();Image.Freeze();
            }
            foreach(Match m in Regex.Matches(html,"<clipPath id=\"hs-..-(\\w+)\"><path d=\"([^\"]+)\"")){
                var shape=Geometry.Parse(m.Groups[2].Value);
                shape.Freeze();Clips.Add(m.Groups[1].Value,shape);
            }
            foreach(Match track in Regex.Matches(html,@"@keyframes hell-(\w+)\s*\{((?:[^{}]|\{[^{}]*\})*)\}")){
                var frames=new SortedDictionary<double,Pose>();
                frames[0]=new Pose{Alpha=1,Scale=1};
                frames[100]=new Pose{At=100,Alpha=1,Scale=1};
                foreach(Match line in Regex.Matches(track.Groups[2].Value,@"([\d.,%\s]+|to)\s*\{([^}]+)\}")){
                    var value=Pose.Parse(line.Groups[2].Value);
                    foreach(var key in line.Groups[1].Value.Split(',')){
                        var tag=key.Trim();
                        value.At=tag=="to"?100:Number(tag.TrimEnd('%'));
                        frames[value.At]=value;
                    }
                }
                tracks[track.Groups[1].Value]=frames.Values.ToArray();
            }
        }
        internal struct Pose {
            public double At,X,Y,Angle,Scale,Alpha;
            internal static Pose Parse(string css){
                var p=new Pose{Alpha=1,Scale=1};
                foreach(Match m in Regex.Matches(css,@"(translate[XY]?|rotate|scaleY?|opacity)\s*[(\:]\s*(-?[\d.]+)(?:px,\s*(-?[\d.]+))?")){
                    double n=Number(m.Groups[2].Value);
                    switch(m.Groups[1].Value){
                        case "translate":p.X=n;p.Y=Number(m.Groups[3].Value);break;
                        case "translateX":p.X=n;break;
                        case "translateY":p.Y=n;break;
                        case "rotate":p.Angle=n;break;
                        case "opacity":p.Alpha=n;break;
                        default:p.Scale=n;break;
                    }
                }
                return p;
            }
            internal MatrixTransform Transform(double cx,double cy){
                var matrix=Matrix.Identity;
                if(Scale!=1)matrix.ScaleAt(Scale,Scale,cx,cy);
                if(Angle!=0)matrix.RotateAt(Angle,cx,cy);
                matrix.Translate(X,Y);
                return new MatrixTransform(matrix);
            }
        }
        internal Pose Sample(string name,double phase){
            var keys=tracks[name];
            int i=1;
            while(i<keys.Length-1 && phase>keys[i].At)i++;
            var a=keys[i-1];var b=keys[i];
            double t=(phase-a.At)/(b.At-a.At);
            if(name!="drift" && name!="ripple")t=t*t*(3-2*t);
            return new Pose{X=a.X+(b.X-a.X)*t,Y=a.Y+(b.Y-a.Y)*t,Angle=a.Angle+(b.Angle-a.Angle)*t,
                Alpha=a.Alpha+(b.Alpha-a.Alpha)*t,Scale=a.Scale+(b.Scale-a.Scale)*t};
        }
    }

    sealed class ShopBanner:FrameworkElement {
        internal const string Link="https://t.me/hell_seller_bot";
        internal string Description {get{return art.Description;}}
        readonly BannerSource art;
        readonly bool russian;
        readonly DrawingGroup panel=new DrawingGroup(),tag=new DrawingGroup(),heading=new DrawingGroup();
        readonly Brush light,dark,shine;
        readonly Geometry prongs,grip,shortGrip;
        readonly Geometry tagShape=new RectangleGeometry(new Rect(11,37,134,29),7,7);
        readonly Geometry border=new RectangleGeometry(new Rect(4,6,196,67),12,12);
        static readonly Geometry bannerBounds=new RectangleGeometry(new Rect(0,0,260,78));
        readonly SkewTransform tilt=new SkewTransform(-7,0,102,39.5),lean=new SkewTransform(-8,0,78,51.5);
        readonly DrawingBrush dots;
        readonly Brush sweep;
        readonly Pen arrow;
        readonly bool animate;
        static readonly DependencyProperty Phase=DependencyProperty.Register("Phase",typeof(double),typeof(ShopBanner),
            new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
        static readonly DependencyProperty Burst=DependencyProperty.Register("Burst",typeof(double),typeof(ShopBanner),
            new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
        static readonly DependencyProperty HoverProgress=DependencyProperty.Register("HoverProgress",typeof(double),typeof(ShopBanner),
            new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
        static readonly KeySpline HoverEase=new KeySpline(.25,.1,.25,1);
        internal const double HoverMs=160;
        internal double Hover {get{return (double)GetValue(HoverProgress);}}
        readonly Stopwatch chase=new Stopwatch();
        Point pointer,aim;
        int aimedCycle=-1;
        static readonly string[][] swatches={
            // panel, second stop, halo, light tag, saturated tag, type
            new[]{"#421720","#842621","#F0492E","#FFE1CE","#FF9476","#381014"},
            new[]{"#211B43","#4C3683","#9176F3","#EBE4FF","#B7A7FF","#21193B"},
            new[]{"#0D2B26","#1B5143","#319776","#D6FFEA","#88DFBC","#10332A"},
            new[]{"#382326","#713D2A","#CC7944","#FFEACC","#FFB579","#381C12"},
            new[]{"#09213A","#144D72","#32ACE2","#D1F6FF","#78D5FF","#082A41"},
            new[]{"#102522","#184D41","#52C69D","#C0FFDB","#83F4BD","#0C2925"},
            new[]{"#361726","#76232F","#FA523C","#FFE5CA","#FF9462","#39151A"},
            new[]{"#68131A","#BA2B1D","#FF6C24","#FFAE4D","#FFE0A6","#3A0B14"},
            new[]{"#1A4F9A","#3D91D7","#F1B83D","#FFF0AE","#FFFAF0","#11285E"}
        };
        static Color ColorOf(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
        static Color Mix(Color a,Color b,double factor){
            return Color.FromRgb((byte)(a.R+(b.R-a.R)*factor),(byte)(a.G+(b.G-a.G)*factor),(byte)(a.B+(b.B-a.B)*factor));
        }
        static Color[] Palette(int index,string accent){
            if(accent==null)return swatches[index].Select(ColorOf).ToArray();
            var c=ColorOf(accent);
            var black=ColorOf("#090B13");
            return new[]{Mix(black,c,.13),Mix(black,c,.32),Mix(c,Colors.White,.12),
                Mix(c,Colors.White,.81),Mix(c,Colors.White,.49),Mix(black,c,.12)};
        }
        static Pen Stroke(Brush b,double width){
            return new Pen(b,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        }
        static Geometry Type(string text,double size,Rect bounds){
            var face=new Typeface(new FontFamily("Segoe UI"),FontStyles.Italic,FontWeights.Black,FontStretches.Normal);
            var g=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,size,Brushes.White,1.0).BuildGeometry(new Point());
            var r=g.Bounds;
            var m=Matrix.Identity;
            m.Translate(-r.X,-r.Y);m.Scale(bounds.Width/r.Width,bounds.Height/r.Height);m.Translate(bounds.X,bounds.Y);
            g.Transform=new MatrixTransform(m);
            return g;
        }
        internal ShopBanner(bool ru,int style,string accent,bool? motion=null){
            Width=260;Height=78;IsHitTestVisible=false;UseLayoutRounding=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            russian=ru;art=(ru?BannerSource.Russian:BannerSource.English).Value;
            var c=Palette(style,accent);
            dark=new SolidColorBrush(c[5]);light=new SolidColorBrush(c[3]);shine=new SolidColorBrush(ColorOf("#FFF9CD"));
            arrow=Stroke(light,2.2);
            // Split the original sprite across the straight section of the shaft.
            var split=Geometry.Parse("M0 0H171L0 171Z");
            prongs=Geometry.Combine(art.Clips["fork"],split,GeometryCombineMode.Intersect,null);
            grip=Geometry.Combine(art.Clips["fork"],split,GeometryCombineMode.Exclude,null);
            shortGrip=Geometry.Combine(grip,Geometry.Parse("M0 0H238L0 238Z"),GeometryCombineMode.Intersect,null);
            prongs.Freeze();grip.Freeze();shortGrip.Freeze();
            dots=Pattern();
            var clear=c[3];clear.A=0;
            var band=new LinearGradientBrush(clear,clear,18);
            band.GradientStops.Add(new GradientStop(c[3],.5));band.Freeze();sweep=band;
            MakePanel(c);MakeTag(c);
            animate=motion??SystemParameters.ClientAreaAnimation;
            Loaded+=OnLoad;Unloaded+=OnUnload;IsVisibleChanged+=delegate{RunLoop();};
        }
        Window owner;
        void OnLoad(object sender,RoutedEventArgs e){
            owner=Window.GetWindow(this);
            if(owner!=null)owner.StateChanged+=OwnerChanged;
            RunLoop();
        }
        void OnUnload(object sender,RoutedEventArgs e){
            if(owner!=null)owner.StateChanged-=OwnerChanged;
            owner=null;RunLoop();
        }
        void OwnerChanged(object sender,EventArgs e){RunLoop();}
        void RunLoop(){
            if(owner==null || !IsVisible || owner.WindowState==WindowState.Minimized){
                BeginAnimation(Phase,null);BeginAnimation(Burst,null);
                BeginAnimation(HoverProgress,null);ClearValue(HoverProgress);
                chase.Reset();aimedCycle=-1;
                return;
            }
            if(!animate)return;
            var motion=new DoubleAnimation(0,100,TimeSpan.FromSeconds(art.Seconds)){RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(motion,30);
            BeginAnimation(Phase,motion);
        }
        internal void TrackMouse(Point position){
            // The phase clock already redraws the eyes. Moving the pointer must
            // not restart the entrance or allocate an animation per mouse event.
            pointer=new Point(Math.Max(0,Math.Min(Width,position.X)),Math.Max(0,Math.Min(Height,position.Y)));
            if(animate && !chase.IsRunning){
                if(Hover==0){chase.Restart();aimedCycle=-1;}
                else chase.Start();
            }
            SetHover(1);
        }
        internal void LeaveMouse(){chase.Stop();SetHover(0);}
        void SetHover(double target){
            if((double)GetAnimationBaseValue(HoverProgress)==target)return;
            double from=Hover;
            SetValue(HoverProgress,target);
            double duration=HoverMs*Math.Abs(target-from);
            if(!animate || duration<1){BeginAnimation(HoverProgress,null);return;}
            // Retarget the linear playhead. The same spline runs backwards on exit.
            BeginAnimation(HoverProgress,new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(duration)){
                FillBehavior=FillBehavior.Stop
            });
        }
        internal bool PlayClick(){
            if(!animate)return false;
            BeginAnimation(Burst,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(490)){FillBehavior=FillBehavior.Stop});
            return true;
        }
        static DrawingBrush Pattern(){
            var mark=new GeometryDrawing(Brushes.Black,null,new EllipseGeometry(new Point(2.5,2.5),1.1,1.1));
            var pattern=new DrawingBrush(mark){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
                ViewboxUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,5,5),Viewbox=new Rect(0,0,5,5)};
            pattern.Freeze();return pattern;
        }
        void MakePanel(Color[] c){
            using(var d=panel.Open()){
                d.PushTransform(tilt);
                d.PushClip(border);
                var area=border.Bounds;
                d.DrawRectangle(new LinearGradientBrush(c[0],c[1],20),null,area);
                var halo=new RadialGradientBrush{MappingMode=BrushMappingMode.Absolute,Center=new Point(196,47),
                    GradientOrigin=new Point(196,47),RadiusX=104,RadiusY=89};
                halo.GradientStops.Add(new GradientStop(c[2],0));
                halo.GradientStops.Add(new GradientStop(Mix(c[1],c[2],.41),.44));
                var clear=c[2];clear.A=0;
                halo.GradientStops.Add(new GradientStop(clear,.92));
                d.DrawRectangle(halo,null,area);
                d.PushTransform(new TranslateTransform(4,0));
                d.PushOpacity(.14);
                d.DrawGeometry(light,null,Geometry.Parse("M143 52 172 0H190ZM143 52 218 0H256ZM143 52 260 15V37ZM143 52 260 53V74ZM143 52 215 78H177Z"));
                d.Pop();
                d.DrawGeometry(light,null,Geometry.Parse("M159 14q1 7 7 7-6 1-7 7-1-6-7-7 6 0 7-7M170 11q.5 4 4 4.5-3.5 .5-4 4.5-.5-4-4-4.5 3.5-.5 4-4.5"));
                d.Pop();
                d.PushOpacity(.35);d.DrawGeometry(null,Stroke(light,2),border);d.Pop();
                d.Pop();d.Pop();
            }
            using(var d=heading.Open()){
                var title=Type(art.Title,30,new Rect(15.8,11.4,128.2,22.1));
                d.PushTransform(new TranslateTransform(-1,2));d.PushOpacity(.65);
                d.DrawGeometry(Brushes.Black,null,title);d.Pop();d.Pop();
                d.DrawGeometry(Brushes.White,null,title);
            }
            panel.Freeze();heading.Freeze();
        }
        void MakeTag(Color[] c){
            using(var d=tag.Open()){
                d.PushTransform(lean);
                d.PushTransform(new TranslateTransform(0,3));d.DrawGeometry(dark,null,tagShape);d.Pop();
                d.PushTransform(new TranslateTransform(0,2));d.DrawGeometry(new SolidColorBrush(Mix(c[1],c[2],.7)),null,tagShape);d.Pop();
                d.DrawGeometry(new LinearGradientBrush(c[3],c[4],65),null,tagShape);
                d.Pop();
                var prefix=russian?new Rect(18.5,49,20,10.5):new Rect(27,44,31,16);
                d.DrawGeometry(dark,null,Type(art.Prefix,20,prefix));
                var parts=art.Price.Split('\u2009');
                if(russian && parts.Length==2){
                    d.DrawGeometry(dark,null,Type(parts[0],27,new Rect(42.4,41.5,50,19.5)));
                    d.DrawGeometry(dark,null,Type(parts[1],27,new Rect(92.6,41.5,17.4,19.5)));
                }else d.DrawGeometry(dark,null,Type(art.Price,27,new Rect(66.5,40,30,24)));
                d.DrawEllipse(dark,null,new Point(russian?126.5:118.5,51.5),10.5,10.5);
            }
            tag.Freeze();
        }
        static readonly Geometry ArrowPath=Geometry.Parse("M-4 4L4-4M-3.5-4H4V3.5");
        static readonly Geometry Flash=Geometry.Parse("M143 40L140 35M148 40L151 34M142 63L139 68M147 63L150 68");
        static readonly Geometry Star=Geometry.Parse("M0-9Q1-1 7 0Q1 1 0 9Q-1 1-7 0Q-1-1 0-9Z");
        static readonly Geometry Lid=Geometry.Parse("M-6.2 1Q0-4 6.2 1");
        static readonly Geometry Alert=Geometry.Parse("M-2 -7 Q-2.4 -10 1 -10 Q4 -10 3 -7 L1.5 .5 Q1 2 -1 1 Z M-1.8 5 A2 2 0 1 1 2.2 5 A2 2 0 1 1 -1.8 5 Z");
        static readonly Geometry Contact=Geometry.Parse("M-12 0L-4 -2 -6 -9 0 -4 5 -11 4 -3 12 -4 6 1 10 7 2 4 -1 11 -3 4 -11 6 -6 1Z");
        static readonly Brush Plum=new SolidColorBrush(ColorOf("#351624"));
        static readonly Pen WhiteEdge=Stroke(Brushes.White,10.6),Shaft=Stroke(Plum,6.9),Outline=Stroke(Plum,2.4);
        static readonly Brush EyeRed=new SolidColorBrush(ColorOf("#EE3926"));
        static readonly Pen Eyelid=Stroke(new SolidColorBrush(ColorOf("#351624")),2.7);
        static readonly Brush Fade=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(72,0,0,0),0);
        static readonly MatrixTransform Body=Coordinates(78,131,-46,.444,199,55.6);
        static readonly MatrixTransform Head=Coordinates(117,131,34,1.04,111,147);
        static MatrixTransform Coordinates(double x,double y,double angle,double scale,double left,double top){
            var m=Matrix.Identity;
            m.Translate(-x,-y);m.Rotate(angle);m.Scale(scale,scale);m.Translate(left,top);
            var t=new MatrixTransform(m);t.Freeze();return t;
        }
        void Piece(DrawingContext d,string id){
            Piece(d,art.Clips[id]);
        }
        void Piece(DrawingContext d,Geometry clip){
            d.PushClip(clip);
            d.DrawImage(art.Image,new Rect(0,0,188,237));
            d.Pop();
        }
        // Three pokes per 4.8 s cycle. The first gets the strongest reaction.
        internal const double CycleMs=1600,LaunchMs=320,ContactMs=420,ReturnMs=460,RestMs=660;
        const double TurnAt=178;
        static double Ramp(double ms,double start,double end){
            double p=Math.Max(0,Math.Min(1,(ms-start)/(end-start)));
            return p*p*(3-2*p);
        }
        internal struct Hunt {
            public double Watch,Surprise,Windup,Thrust,Spark,Step;
            public Point Cursor,Target;
            public Hunt(double hover,double elapsed,Point cursor,Point target,double click){
                double t=elapsed%CycleMs;
                Cursor=cursor;Target=target;
                Watch=hover*(1-Ramp(click,0,.2)+Ramp(click,.65,1));
                Surprise=Watch*(elapsed<CycleMs?1:.65)*Ramp(t,0,HoverMs)*(1-Ramp(t,LaunchMs,ContactMs));
                Windup=Watch*Ramp(t,160,LaunchMs)*(1-Ramp(t,LaunchMs,ContactMs));
                Thrust=Watch*Ramp(t,LaunchMs,ContactMs)*(1-Ramp(t,ReturnMs,RestMs));
                Spark=Watch*Ramp(t,ContactMs-20,ContactMs)*(1-Ramp(t,ContactMs,ContactMs+160));
                bool right=target.X>TurnAt;
                Step=right?Watch*Ramp(t,160,LaunchMs)*(1-Ramp(t,540,740)):0;
                if(right)Thrust*=Ramp(Step,.5,.95);
            }
        }
        void Eye(DrawingContext d,double phase,bool right,double wink,Hunt hunt,Vector look){
            double x=right?126:104,y=right?95:96.8;
            var blink=art.Sample(right?"wink":"blink",phase);
            double focus=Math.Max(hunt.Surprise,Math.Max(hunt.Windup,hunt.Thrust));
            double open=(blink.Scale+(1-blink.Scale)*focus)*(right?1-wink:1);
            d.PushTransform(new TranslateTransform(x,y));
            d.PushTransform(new ScaleTransform(1+.22*hunt.Surprise,1+.32*hunt.Surprise));
            d.DrawEllipse(EyeRed,null,new Point(),8.5,7.9);
            d.DrawGeometry(null,Eyelid,Lid);
            if(open>.06){
                d.PushOpacity(blink.Alpha+(1-blink.Alpha)*focus);d.PushTransform(new ScaleTransform(1,open));
                d.DrawEllipse(Brushes.White,null,new Point(),7.4,7.3);
                var gaze=art.Sample("gaze",phase);
                // In the supplied sprite each pupil is centred 3 px right of its eye.
                gaze.X+=(look.X-3-gaze.X)*hunt.Watch;
                gaze.Y+=(look.Y-gaze.Y)*hunt.Watch;
                d.PushTransform(Coordinates(x+3,y,0,1-.42*hunt.Surprise,3+gaze.X,gaze.Y));
                Piece(d,right?"pupilB":"pupilA");
                d.Pop();d.Pop();d.Pop();
            }
            d.Pop();d.Pop();
        }
        static readonly Point Hand=new Point(78,131),MiddleTine=new Point(17.5,50),Neck=new Point(61,110);
        internal static Matrix AimFork(Matrix pose,Point target,double amount,out Vector extension){
            Point hand=pose.Transform(Hand);
            Vector fork=pose.Transform(MiddleTine)-hand,to=target-hand;
            extension=new Vector();
            if(amount<=0 || to.Length<.01)return pose;
            double turn=Vector.AngleBetween(fork,to);
            pose.RotateAt(turn*amount,hand.X,hand.Y);
            extension=(MiddleTine-Hand)*((to.Length/fork.Length-1)*amount);
            return pose;
        }
        void DrawFork(DrawingContext d,Matrix pose,Hunt hunt){
            Vector extension;
            pose=AimFork(pose,hunt.Target,hunt.Thrust,out extension);
            d.PushTransform(new MatrixTransform(pose));
            if(extension.LengthSquared<.01)Piece(d,"fork");
            else{
                // Move both original ends rigidly. Only the wooden shaft telescopes.
                if(extension.X<0){
                    Point end=Neck+extension;
                    d.DrawLine(WhiteEdge,Neck,end);d.DrawLine(Shaft,Neck,end);
                }
                var butt=pose.Transform(new Point(158,215));
                if(butt.Y>75 || butt.X>257){
                    // Finish the handle behind the first hand on steep upward shots.
                    var end=new Point(108,162);
                    d.DrawLine(WhiteEdge,Hand,end);d.DrawLine(Shaft,Hand,end);
                    Piece(d,shortGrip);
                }else Piece(d,grip);
                d.PushTransform(new TranslateTransform(extension.X,extension.Y));
                Piece(d,prongs);d.Pop();
            }
            d.Pop();
        }
        void Character(DrawingContext d,double phase,double hit,double bounce,double wink,Hunt hunt){
            var fly=art.Sample("float",phase);
            fly.X+=(1-fly.X)*hunt.Watch*.8+3*hunt.Windup;
            fly.Y-=4*hunt.Surprise;
            fly.Angle+=4*hunt.Surprise;
            // Hop past a nearby pointer and turn at the apex. Mirroring the whole
            // pose keeps both hands on the shaft, clear of the face.
            double step=hunt.Step,jab=hunt.Thrust;
            fly.Scale*=1-.1*Math.Max(step,jab*Ramp(hunt.Target.X,150,TurnAt));
            double handX=Math.Min(211,Math.Max(175,hunt.Target.X+44));
            fly.X+=(handX-199-fly.X)*jab;
            fly.X+=(Math.Min(201,hunt.Target.X-42)-229-fly.X-14*hunt.Windup)*step;
            fly.Y+=((hunt.Target.Y-50)*.1-fly.Y)*jab;
            fly.Angle*=1-jab;
            // Pull back and strike from a consistent pose, even mid-loop.
            fly.X+=(-10-fly.X)*hit+2*bounce;
            fly.Y+=-3*bounce;fly.Angle+=-4*hit+2*bounce;
            var flight=fly.Transform(215,46);
            var body=Body.Value*flight.Value;
            if(step>.5)body.ScaleAt(-1,1,215+fly.X,0);
            d.PushTransform(new MatrixTransform(body));
            d.PushTransform(art.Sample("tail",phase).Transform(143,169));Piece(d,"tail");d.Pop();
            d.PushTransform(art.Sample("foot",phase).Transform(95,156));Piece(d,"foot");d.Pop();
            Piece(d,"coat");
            d.Pop();
            var fork=art.Sample("fork",phase);
            fork.X+=(4*hunt.Windup-fork.X)*hunt.Watch;
            fork.Y+=(4*hunt.Windup-fork.Y)*hunt.Watch;
            fork.Angle+=(-9*hunt.Windup-fork.Angle)*hunt.Watch;
            fork.X+=(-8-fork.X)*hit;fork.Y+=(-8-fork.Y)*hit;fork.Angle*=1-hit;
            var weapon=fork.Transform(114,157).Value*body;
            DrawFork(d,weapon,hunt);
            var head=art.Sample("head",phase);
            head.Angle+=(9*hunt.Surprise-head.Angle*.7)*hunt.Watch;
            head.Angle+=6*bounce-6*hit;
            var face=head.Transform(117,127).Value*Head.Value*body;
            d.PushTransform(new MatrixTransform(face));Piece(d,"face");
            if(hunt.Surprise>.32){
                d.DrawEllipse(Brushes.White,null,new Point(115,114),16,9.5);
                d.DrawEllipse(Plum,null,new Point(115,113),5.2,6.6);
                d.DrawEllipse(EyeRed,null,new Point(115,116),3,2);
            }
            face.Invert();
            var look=face.Transform(hunt.Cursor)-new Point(115,96);
            look*=3.1/Math.Max(32,look.Length);
            Eye(d,phase,false,wink,hunt,look);Eye(d,phase,true,wink,hunt,look);
            d.Pop();
            if(hunt.Surprise>0){
                d.PushOpacity(hunt.Surprise);
                double signX=step>.5?249:181;
                d.PushTransform(Coordinates(0,0,step>.5?13:-13,1,signX+fly.X,24-6*hunt.Surprise));
                d.DrawGeometry(shine,Outline,Alert);d.Pop();d.Pop();
            }
            if(hunt.Spark>0){
                d.PushOpacity(hunt.Spark);
                d.PushTransform(Coordinates(0,0,20*(1-hunt.Spark),1.25-.35*hunt.Spark,hunt.Target.X,hunt.Target.Y));
                d.DrawGeometry(shine,Outline,Contact);d.Pop();d.Pop();
            }
            var glint=art.Sample("glint",phase);
            if(glint.Alpha>0){
                d.PushOpacity(glint.Alpha);d.PushTransform(glint.Transform(247,23));
                d.PushTransform(new TranslateTransform(247,23));d.DrawGeometry(shine,null,Star);
                d.PushTransform(Coordinates(0,0,0,.54,7,-8));d.DrawGeometry(light,null,Star);
                d.Pop();d.Pop();d.Pop();d.Pop();
            }
        }
        static double Pulse(double progress,double at,double radius){
            var linear=Math.Max(0,1-Math.Abs(progress-at)/radius);
            return linear*linear*(3-2*linear);
        }
        protected override void OnRender(DrawingContext d){
            base.OnRender(d);
            RenderFrame(d,(double)GetValue(Phase),(double)GetValue(Burst),Hover,chase.Elapsed.TotalMilliseconds,pointer);
        }
        internal Point AimAt(double elapsed,Point cursor){
            int cycle=(int)(elapsed/CycleMs);
            double t=elapsed%CycleMs;
            // Choose the facing at the apex of the hop and commit to the jab on launch.
            if(cycle!=aimedCycle || t<240 || (t<LaunchMs && (aim.X>TurnAt)==(cursor.X>TurnAt))){
                aim=cursor;aimedCycle=cycle;
            }
            return aim;
        }
        internal void RenderFrame(DrawingContext d,double phase,double click,double progress=0,double elapsed=0,
            Point cursor=default(Point)){
            double hover=HoverEase.GetSplineProgress(progress);
            var hunt=new Hunt(animate?hover:0,elapsed,cursor,AimAt(elapsed,cursor),click);
            double hit=Pulse(click,.22,.22),bounce=Pulse(click,.56,.4);
            d.DrawDrawing(panel);
            d.PushTransform(tilt);d.PushClip(border);
            d.PushTransform(new TranslateTransform(0,art.Sample("drift",phase).Y));
            d.PushOpacityMask(dots);
            d.DrawRectangle(Fade,null,new Rect(110,6,94,79));
            var ripple=art.Sample("ripple",phase);
            if(ripple.Alpha>0){
                d.PushOpacity(ripple.Alpha);d.DrawRectangle(sweep,null,new Rect(120+ripple.X,6,42,79));d.Pop();
            }
            d.Pop();d.Pop();
            d.Pop();d.Pop();
            d.DrawDrawing(heading);
            if(click>0){
                d.PushTransform(tilt);d.PushClip(border);
                d.PushOpacity(.62*Pulse(click,.53,.45));
                d.DrawRectangle(sweep,null,new Rect(-55+315*click,6,68,67));d.Pop();
                d.Pop();d.Pop();
            }
            double offset=art.Sample("press",phase).X*(1-hunt.Watch)-3*hit+1.6*bounce;
            d.PushTransform(new TranslateTransform(offset,2*hit-1.6*bounce));
            double scale=1-.065*hit+.035*bounce;
            d.PushTransform(new ScaleTransform(scale,scale,78,52));
            d.DrawDrawing(tag);
            if(hover>0 || hit>0){
                d.PushTransform(lean);d.PushOpacity(hit>0?.14*hit:.1*hover);
                d.DrawGeometry(hit>0?Brushes.Black:Brushes.White,null,tagShape);
                d.Pop();d.Pop();
            }
            double nudge=Pulse(click,.45,.28)*2+.7*hunt.Watch;
            d.PushTransform(new TranslateTransform((russian?126.5:118.5)+nudge,51.5-nudge));
            d.DrawGeometry(null,arrow,ArrowPath);
            d.Pop();d.Pop();d.Pop();
            d.PushClip(bannerBounds);
            Character(d,phase,hit,bounce,Pulse(click,.46,.24),hunt);
            d.Pop();
            var spark=art.Sample("hit",phase);
            spark.Alpha*=1-hunt.Watch;
            if(spark.Alpha>0){
                d.PushOpacity(spark.Alpha);d.PushTransform(spark.Transform(144,52));
                d.DrawGeometry(null,Stroke(shine,2.4),Flash);d.Pop();d.Pop();
            }
            if(click>.13 && click<.95){
                double f=(click-.13)/.82,travel=1-(1-f)*(1-f);
                d.PushOpacity(Math.Min(1,6*f)*(1-f));
                d.DrawEllipse(null,Stroke(light,2.6-2*f),new Point(145,51),6+22*travel,6+17*travel);
                for(int i=0;i<8;i++){
                    double angle=i*Math.PI/4+.22;
                    double size=(i%2==0?.9:.55)*(1-.55*f);
                    d.PushTransform(Coordinates(0,0,35*f,size,145+Math.Cos(angle)*(9+27*travel),51+Math.Sin(angle)*(7+15*travel)));
                    d.DrawGeometry(i%2==0?shine:light,null,Star);d.Pop();
                }
                d.Pop();
            }
        }
    }
}
