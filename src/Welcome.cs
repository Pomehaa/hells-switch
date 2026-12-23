using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Orbit {
    sealed partial class Shell {
        // Existing profiles keep their dashboard. A confirmed choice survives even
        // if the user quits before signing in or removes the last profile.
        bool NeedsSide {get{return !db.Demo && !BranchChosen && S.Profiles.Count==0;}}
        void WelcomeLanguages(Panel parent){
            var controls=Row();
            foreach(string code in new[]{"en","ru"}){
                bool selected=(code=="ru")==Lang.Russian;
                var pick=Put(controls,Btn(code=="ru"?"Русский":"English",()=>SetLanguage(code),selected?2:3,"",31));
                pick.Padding=M(12,0,12);
                AutomationProperties.SetItemStatus(pick,selected?Lang.T("Выбрано"):"");
            }
            Put(parent,Box(controls,surface,10,2,edge)).Margin=M(0,0,17);
        }
        void ConfirmInitialPath(){
            if(!candidatePath.HasValue || Page!=0 || !NeedsSide || busy)return;
            db.ChooseCharacter(candidatePath.Value==1);
            candidatePath=null;choiceRevision++;characterPreview=0;scroll=0;status="";
            Draw();
        }
        static readonly Brush cartoonInk=B("#27131A"),parchment=B("#FFF0C6");
        static Path InkShape(string path,Brush color,Brush outline=null,double width=0){
            return new Path{Data=Geometry.Parse(path),Fill=color,Stroke=outline,StrokeThickness=width,
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        }
        // The typography remains live text so both locales work with Windows fonts.
        FrameworkElement WelcomeRibbon(){
            var panel=new Grid{Width=612,Height=118};
            var scroll=Put(panel,new Canvas());
            Put(scroll,InkShape("M85 41 L6 49 32 78 13 111 122 95 122 50 Z M527 41 L606 49 580 78 599 111 490 95 490 50 Z",
                B("#EB9D45"),cartoonInk,5));
            Put(scroll,InkShape("M19 54 L66 49 68 89 27 101 44 78Z M593 54 L546 49 544 89 585 101 568 78Z",B("#FFCF75")));
            Put(scroll,InkShape("M64 89 L121 98 118 68 Z M548 89 L491 98 494 68 Z",B("#A14425"),cartoonInk,4));
            const string paper="M62 26 Q306 -4 550 26 L548 89 Q306 67 64 89 Z";
            Put(scroll,InkShape(paper,cartoonInk,cartoonInk,6)).RenderTransform=new TranslateTransform(0,4);
            Put(scroll,InkShape(paper,EvolutionArt.Blend(90,"#FFF9DB","#FFE7AD"),cartoonInk,5));
            Put(scroll,InkShape("M71 32 Q306 4 541 32 M72 82 Q306 61 540 82",null,B("#C47335"),1.7));
            foreach(int x in new[]{96,516}){
                var star=Put(scroll,InkShape("M0 -13 Q2 -2 12 0 Q2 2 0 13 Q-2 2 -12 0 Q-2 -2 0 -13Z",B("#C13820")));
                Canvas.SetLeft(star,x);Canvas.SetTop(star,54);
            }
            var title=Heavy(Lang.T("Выберите сторону"),41,cartoonInk);
            Put(panel,new Viewbox{Child=title,StretchDirection=StretchDirection.DownOnly,Margin=M(117,19,117,43)});
            panel.RenderTransformOrigin=new Point(.5,.4);
            if(Motion){
                var rise=new TranslateTransform();
                panel.RenderTransform=rise;
                panel.Loaded+=delegate{
                    rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-93,0,TimeSpan.FromMilliseconds(560)){
                        EasingFunction=new BackEase{Amplitude=.42,EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                };
            }
            return new Viewbox{Child=panel,MaxWidth=745,Margin=M(12,2,12,-16),IsHitTestVisible=false};
        }
        FrameworkElement EitherSide(){
            var coin=new Grid{Width=76,Height=76};
            Put(coin,new Ellipse{Fill=cartoonInk,Margin=M(1,5,1,0)});
            Put(coin,new Ellipse{Fill=EvolutionArt.Blend(75,"#FFF3BA","#F5AD43","#FFEBA0"),Stroke=cartoonInk,StrokeThickness=4,Margin=M(1,0,1,3)});
            Put(coin,new Ellipse{Stroke=B("#9C531D"),StrokeThickness=1.6,Margin=M(8,7,8,10)});
            var either=Put(coin,Heavy(Lang.T("или").ToUpperInvariant(),17,cartoonInk));
            either.HorizontalAlignment=HorizontalAlignment.Center;either.Margin=M(0,0,0,4);
            return new Viewbox{Child=coin,MaxWidth=88,MaxHeight=88,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        }
        // A short response on the current visual, including when a pointer reverses
        // direction mid-transition. The two character clocks never need to restart.
        void Respond(Animatable target,DependencyProperty property,double value,int ms){
            double current=(double)target.GetValue(property);
            target.SetValue(property,value);
            if(!Motion || current==value){target.BeginAnimation(property,null);return;}
            var change=new DoubleAnimation(current,value,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            target.BeginAnimation(property,change);
        }
        void WelcomeSparks(Grid host,bool sky){
            for(int i=0;i<13;i++){
                double x=(i*37+7)%97,y=(i*23+11)%94;
                var dust=Put(host,GridOf(-x,-(100-x)));
                dust.RowDefinitions.Add(new RowDefinition{Height=new GridLength(y,GridUnitType.Star)});
                dust.RowDefinitions.Add(new RowDefinition{Height=new GridLength(100-y,GridUnitType.Star)});
                var spark=Put(dust,EvolutionArt.Icon(Ornament.Spark,sky,9+i*7%14),1);
                Grid.SetRow(spark,1);spark.HorizontalAlignment=HorizontalAlignment.Left;spark.VerticalAlignment=VerticalAlignment.Top;
                spark.Opacity=.7;
                if(!Motion)continue;
                double period=1.1+i%5*.26;
                var drift=new TranslateTransform();
                spark.RenderTransform=drift;
                if(sky)EvolutionArt.Animate(spark,drift,TranslateTransform.YProperty,-6,9,period,true,i*.37);
                else EvolutionArt.Animate(spark,drift,TranslateTransform.YProperty,41,-85,period*2,false,i*.37);
                EvolutionArt.Animate(spark,spark,OpacityProperty,.02,.99,period,true,i*.37);
            }
        }
        Action SidePicture(Grid stage,Button pick,bool sky){
            int side=sky?1:0;
            string name=Lang.T(sky?"Райская сторона":"Адская сторона");
            var paint=B(sky?"#204496":"#AD261A");
            var highlight=B(sky?"#326EDC":"#D5341B");
            var group=Put(stage,new Grid{IsHitTestVisible=false},side);
            Grid.SetRowSpan(group,3);
            // Keep the artwork behind the crest and the selection badge at every size.
            foreach(var row in stage.RowDefinitions)group.RowDefinitions.Add(new RowDefinition{Height=row.Height,MaxHeight=row.MaxHeight});
            var shade=new SolidColorBrush(Color.FromRgb(25,11,26)){Opacity=0};
            var halo=Put(group,new Border{Background=EvolutionArt.Light(sky?"#BFFFFBDD":"#A7FFB933",.5,.5,.5,.5)});
            Grid.SetRow(halo,1);
            var effects=Put(group,new Grid{Margin=M(12,30,18,16),ClipToBounds=true});
            Grid.SetRowSpan(effects,3);
            WelcomeSparks(effects,sky);
            var actor=new CharacterPortrait(CharacterArt.Key(sky,1),Motion,welcome:true){Width=290,Height=290};
            AutomationProperties.SetName(actor,Lang.T(forms[side][0]));
            var hero=Put(group,new Viewbox{Child=actor,MaxWidth=390,MaxHeight=390,Margin=M(32,0,32,0),
                RenderTransformOrigin=new Point(.5,.82)});
            Grid.SetRow(hero,1);
            var zoom=new ScaleTransform();
            var intro=new TranslateTransform();
            var transform=new TransformGroup();transform.Children.Add(zoom);transform.Children.Add(intro);
            hero.RenderTransform=transform;
            if(Motion){
                hero.Loaded+=delegate{
                    intro.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(sky?200:-200,0,TimeSpan.FromMilliseconds(550)){
                        EasingFunction=new BackEase{Amplitude=.52,EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                };
            }
            // The input surface and the dimmed side follow the same ink line.
            pick.Background=shade;
            pick.Margin=sky?M(-32):M(0,0,-32);
            pick.SizeChanged+=delegate{
                double w=pick.ActualWidth,h=pick.ActualHeight;
                pick.Clip=SplitScenery.Slice(sky?32:w-32,h,(w-32)*2,sky?w+8:-8);
            };
            var label=new Grid{Width=316,Height=75};
            var control=Put(group,new Viewbox{Child=label,MaxWidth=342,MaxHeight=94,Margin=M(20,1,20,13),RenderTransformOrigin=new Point(.5,.5)});
            Grid.SetRow(control,2);
            var lift=new TranslateTransform();control.RenderTransform=lift;
            Put(label,Box(null,cartoonInk,31)).Margin=M(0,6,0,0);
            var outline=Put(label,Box(null,parchment,31,0,cartoonInk));
            outline.BorderThickness=new Thickness(4);outline.Margin=M(0,0,0,6);
            var plate=Put(label,Box(null,paint,23));plate.Margin=M(8,8,8,14);
            var words=Put(label,Row());
            words.HorizontalAlignment=HorizontalAlignment.Center;words.Margin=M(0,0,0,6);
            var seal=Put(words,new Grid{Width=29,Height=30,Margin=M(0,0,11)});
            var symbol=Put(seal,PathMark(sky,parchment));symbol.Width=symbol.Height=25;
            var tick=Put(seal,InkShape("M2 14 L10 22 27 5",null,parchment,5));
            Put(words,Heavy(name,25,parchment));
            AutomationProperties.SetName(pick,name);
            AutomationProperties.SetHelpText(pick,Lang.T("Сменить сторону можно на 10-й стадии."));
            AutomationProperties.SetAutomationId(pick,sky?"InitialPathAngel":"InitialPathHell");
            Action feedback=delegate{
                bool chosen=candidatePath==side;
                bool active=pick.IsMouseOver || pick.IsKeyboardFocused;
                bool hot=active || chosen;
                AutomationProperties.SetItemStatus(pick,chosen?Lang.T("Выбрано"):"");
                tick.Visibility=chosen?Visibility.Visible:Visibility.Hidden;
                symbol.Visibility=chosen?Visibility.Hidden:Visibility.Visible;
                plate.Background=hot?highlight:paint;
                outline.Background=chosen?B("#FFD354"):active?Brushes.White:parchment;
                outline.BorderBrush=pick.IsKeyboardFocused?Brushes.White:cartoonInk;
                double amount=chosen?1.09:active?1.05:1;
                Respond(zoom,ScaleTransform.ScaleXProperty,amount,235);
                Respond(zoom,ScaleTransform.ScaleYProperty,amount,235);
                Respond(lift,TranslateTransform.YProperty,hot?-5:0,175);
                Respond(shade,Brush.OpacityProperty,candidatePath.HasValue && !hot?.24:0,210);
            };
            pick.MouseEnter+=delegate{feedback();};pick.MouseLeave+=delegate{feedback();};
            pick.GotKeyboardFocus+=delegate{feedback();};pick.LostKeyboardFocus+=delegate{feedback();};
            return feedback;
        }
        FrameworkElement InitialPathGate(){
            var panel=new DockPanel();
            var foot=GridOf(-1,0);foot.Margin=M(32,0,32);foot.Height=81;
            DockPanel.SetDock(foot,Dock.Bottom);panel.Children.Add(foot);
            var notes=Put(foot,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,18)});
            Put(notes,Text(Lang.T("Сторона определяет персонажа и оформление."),15,ink,true));
            string hint=Lang.T("Сменить сторону можно на 10-й стадии.");
            footerText=Put(notes,Text(status==""?hint:status,13.5,status==""?muted:bad));
            footerText.Margin=M(0,3);footerText.ToolTip=footerText.Text;
            string label=Lang.T("Подтвердить выбор");
            var confirm=Put(foot,Btn(label,ConfirmInitialPath,1,"",45),1);
            confirm.Content=Text(label,14,Brushes.White,true);
            confirm.MinWidth=215;
            AutomationProperties.SetAutomationId(confirm,"ConfirmInitialPath");
            var stage=Put(panel,GridOf(-1,-1));
            stage.ClipToBounds=true;
            stage.RowDefinitions.Add(new RowDefinition{Height=new GridLength(20,GridUnitType.Star),MaxHeight=155});
            stage.RowDefinitions.Add(new RowDefinition{Height=new GridLength(60,GridUnitType.Star)});
            stage.RowDefinitions.Add(new RowDefinition{Height=new GridLength(20,GridUnitType.Star),MaxHeight=164});
            var field=Put(stage,new SplitScenery{IsHitTestVisible=false});
            Grid.SetColumnSpan(field,2);Grid.SetRowSpan(field,3);
            var choices=new Button[2];
            Action update=delegate{
                confirm.IsEnabled=candidatePath.HasValue;
                confirm.Background=candidatePath==1?B("#214BAF"):candidatePath==0?B("#C8341F"):B("#433942");
            };
            for(int i=0;i<2;i++){
                int side=i;
                var pick=choices[side]=new Button{Template=ButtonStyle(),Background=Brushes.Transparent,
                    BorderThickness=new Thickness(0),Cursor=Cursors.Hand,FocusVisualStyle=null};
                update+=SidePicture(stage,pick,side==1);
                Put(stage,pick,side);Grid.SetRowSpan(pick,3);
                KeyboardNavigation.SetTabIndex(pick,i);
                pick.Click+=delegate{
                    if(!NeedsSide || Page!=0 || candidatePath==side)return;
                    candidatePath=side;choiceRevision++;update();
                };
                pick.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.Key!=Key.Left && e.Key!=Key.Right)return;
                    e.Handled=true;
                    choices[e.Key==Key.Right?1:0].Focus();
                };
            }
            var title=Put(stage,WelcomeRibbon());Grid.SetColumnSpan(title,2);
            var center=Put(stage,EitherSide());Grid.SetColumnSpan(center,2);Grid.SetRow(center,1);
            KeyboardNavigation.SetTabIndex(confirm,2);
            update();
            return panel;
        }
    }

    // Draw the two existing panoramas once per resize. Only the original portrait
    // loops and the small foreground elements animate.
    sealed class SplitScenery:FrameworkElement {
        static void Panorama(DrawingContext dc,bool sky,double width,double height){
            // Preserve the outer castle in each half as the viewport gets taller.
            double w=Math.Max(width*.95,height*3),h=w/3;
            double offset=Math.Min(w*.115,Math.Max(0,w*.155-width*.055));
            var bounds=new Rect(sky?width-w+offset:-offset,(height-h)*.5,w,h);
            dc.DrawImage(EvolutionArt.Painting(sky?"heaven":"inferno"),bounds);
        }
        static double Scale(double w,double h){return Math.Max(0,Math.Min(1.3,Math.Min(w/1000,h/545)));}
        internal static StreamGeometry Slice(double m,double h,double width,double edge){
            double k=Scale(width,h);
            var cut=new Point[]{new Point(m+23*k,-6),new Point(m-8*k,h*.29),
                new Point(m+9*k,h*.27),new Point(m-20*k,h*.53),
                new Point(m+20*k,h*.47),new Point(m-9*k,h*.73),
                new Point(m+8*k,h*.71),new Point(m-23*k,h+6)};
            var seam=new StreamGeometry();
            using(var g=seam.Open()){
                g.BeginFigure(new Point(edge,-8),true,true);
                g.PolyLineTo(cut,true,false);
                g.LineTo(new Point(edge,h+8),true,false);
            }
            seam.Freeze();
            return seam;
        }
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;
            if(w<=0 || h<=0)return;
            double k=Scale(w,h);
            var seam=Slice(w/2,h,w,-8);
            Panorama(dc,true,w,h);
            dc.PushClip(seam);
            Panorama(dc,false,w,h);
            dc.Pop();
            foreach(var p in new[]{new Pen(new SolidColorBrush(Color.FromRgb(43,19,21)),11*k),
                    new Pen(new SolidColorBrush(Color.FromRgb(255,230,161)),5*k)}){
                p.LineJoin=PenLineJoin.Round;
                dc.DrawGeometry(null,p,seam);
            }
        }
    }
}
