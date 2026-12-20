using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Orbit {
    sealed partial class Shell {
        int themeStage;
        // Only an unlocked selection can style the shell. A locked preview is local.
        int SelectedThemeStage {get{return BranchChosen && O.ProgressStyle?DisplayedForm:0;}}
        bool Evolved {get{return themeStage>0;}}
        bool AngelTheme {get{return S.Character.Angel;}}
        bool Motion {get{return O.AnimateCharacter && SystemParameters.ClientAreaAnimation;}}
        Brush branchText,branchHeader,branchLine;

        // Evolved colours are presentation only. The saved regular palettes retain
        // their exact values, including manually edited colours and opposite mode.
        void ApplyBranchPalette(){
            bool late=themeStage>=9,rich=themeStage>=5;
            if(AngelTheme){
                bg=B(late?"#FFF8EE":rich?"#FFF9EF":"#FBF9F4");
                surface=B(late?"#FFF7E8":rich?"#FFF6E3":"#ECECF6");
                ink=B(late?"#110E38":rich?"#141237":"#171536");
                muted=B(late?"#27224B":rich?"#352F51":"#3F3C55");
                edge=B(late?"#D5B584":rich?"#D8B98E":"#CEC7BD");
                accent=B("#163DB0");branchText=B(late?"#1842AE":rich?"#173799":"#1C409F");
                branchHeader=themeStage>=7?EvolutionArt.Blend(90,"#FFFBF3","#FFEBCA"):B(rich?"#FFFBF3":"#FFFDFA");
                branchLine=B("#CF891C");
                good=B("#087052");warn=B("#AD5E00");bad=B("#C83216");
            }else{
                bg=B(late?"#211218":rich?"#1E151B":"#171518");
                surface=B(late?"#2A121B":rich?"#311A1F":"#292529");
                ink=B(late?"#FFECC9":rich?"#FFF0D9":"#FFF8EE");
                muted=B(late?"#F4DDC9":rich?"#EAD3C2":"#D7CACE");
                edge=B(rich?"#714B41":"#55464A");
                accent=B("#D9341D");branchText=B(late?"#FF704A":rich?"#FF7954":"#FF704F");
                branchHeader=B(late?"#27141A":rich?"#21161A":"#121113");
                branchLine=B("#FF9549");
                good=B(late?"#78D672":"#72DC9C");warn=B("#FFB24C");bad=B("#FF785B");
            }
            raised=Mix(surface,ink,.07);shade=Mix(surface,branchText,.12);onAccent=Brushes.White;
        }
        static DropShadowEffect Glow(string hex,double blur,double opacity){
            return new DropShadowEffect{Color=EvolutionArt.ColorOf(hex),BlurRadius=blur,ShadowDepth=0,Opacity=opacity};
        }
        FrameworkElement BranchLogo(){
            var host=new Grid{Width=50,Height=50,IsHitTestVisible=false};
            Put(host,Logo(50));
            if(themeStage>=6){
                var crown=Put(host,EvolutionArt.Icon(Ornament.Crown,AngelTheme,31));
                crown.HorizontalAlignment=HorizontalAlignment.Left;crown.VerticalAlignment=VerticalAlignment.Top;
                crown.Margin=M(-6,-4);crown.RenderTransform=new RotateTransform(-24);
                crown.Effect=Glow("#502210",4,.45);
            }
            return host;
        }
        void DressAvatar(Grid disk,int size){
            bool sky=AngelTheme;
            var tone=sky?EvolutionArt.Blend(75,"#3371E2","#18299B"):EvolutionArt.Blend(75,"#FE6026","#BF210E");
            var ring=Put(disk,new Ellipse{Fill=tone,Stroke=B(sky?"#FFDC74":"#FFB05F"),StrokeThickness=1.5});
            ring.Effect=Glow(sky?"#CB890E":"#FF4710",5,.53);
            var icon=Put(disk,EvolutionArt.Icon(Ornament.Avatar,sky,size*1.52));
            icon.Margin=new Thickness(-size*.3,-size*.27,-size*.3,0);
            icon.VerticalAlignment=VerticalAlignment.Top;
            if(sky && Motion){
                var drift=new TranslateTransform();icon.RenderTransform=drift;
                EvolutionArt.Animate(icon,drift,TranslateTransform.YProperty,-1,1.4,1.6);
            }
        }
        FrameworkElement Trail(){
            var track=new Grid{Width=222,Height=16,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left};
            Put(track,EvolutionArt.Icon(Ornament.Trail,AngelTheme,222));
            var tip=Put(track,EvolutionArt.Icon(Ornament.Spark,AngelTheme,AngelTheme?11:16));
            tip.HorizontalAlignment=HorizontalAlignment.Left;tip.Margin=M(-4,-2);
            if(Motion){
                var drift=new TranslateTransform();tip.RenderTransform=drift;
                EvolutionArt.Animate(tip,drift,TranslateTransform.XProperty,0,205,3.8,false);
            }
            return track;
        }
        StackPanel BranchTitle(Panel host,string title,FrameworkElement banner){
            bool options=Page==1 || Page==2,character=Page==3;
            var bar=Put(host,GridOf(-.367,-.266,-.367));
            bar.Height=character?98:options?131:116;
            Panel.SetZIndex(bar,1);
            var heading=new StackPanel();
            var line=Put(heading,Row());
            var name=Put(line,Heavy(title,39));
            if(themeStage>=6)name.Effect=Glow(AngelTheme?"#FFFFFF":"#260915",9,.95);
            Put(line,Art.Rays(themeStage>=6?B(AngelTheme?"#EA9A17":"#FF5A26"):branchText)).Margin=M(5,0,0,24);
            if(themeStage>=3)Put(heading,Trail()).Margin=M(0,-2);
            var box=Put(bar,new Viewbox{Child=heading,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Center,Margin=M(0,themeStage>=3?13:0,5)});
            if(character)Grid.SetColumnSpan(box,2);
            var tools=Put(bar,GridOf(-1,0),2);
            tools.VerticalAlignment=VerticalAlignment.Center;
            if(banner!=null){
                // Use the free space up to the portrait's right edge. The actor
                // scales with the middle column of the summary on narrow screens.
                double half=heroSizes[themeStage-1]*(S.Profiles.Count==0?.58:1)*.5;
                bar.SizeChanged+=delegate{
                    double center=bar.ColumnDefinitions[1].ActualWidth;
                    double actor=half*Math.Min(1,center/268);
                    tools.Margin=M(actor+7-center*.5);
                };
                var promo=Put(tools,new Viewbox{Child=banner,StretchDirection=StretchDirection.DownOnly,
                    MaxWidth=260,MaxHeight=78,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,9,0)},0);
                CycleShop(promo,banner);
            }
            var commands=Put(tools,Row(),1);
            commands.VerticalAlignment=VerticalAlignment.Center;
            commands.HorizontalAlignment=HorizontalAlignment.Right;
            if(options)Put(bar,StageEmblem(true),1);
            else if(Page==0 && S.Profiles.Count==0)Put(bar,StageEmblem(true),1);
            return commands;
        }
        void FitProfileCommands(StackPanel commands,Button add){
            var available=(Grid)commands.Parent;
            var label=add.Content;
            var padding=add.Padding;
            var plus=IconText("\uE710",onAccent,16);
            commands.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double needed=commands.DesiredSize.Width+9+190;
            available.SizeChanged+=delegate{
                bool compact=available.ActualWidth<needed;
                add.Content=compact?plus:label;
                add.Padding=compact?new Thickness(0):padding;
                add.ToolTip=compact?Lang.T("Добавить профиль"):null;
            };
        }
        static readonly string[] numerals={"I","II","III","IV","V","VI","VII","VIII","IX","X"};
        FrameworkElement LevelCoin(bool small){
            bool rich=themeStage>=5,sky=AngelTheme;
            var group=new Grid{Height=44,Width=small?180:rich?257:200,IsHitTestVisible=false};
            foreach(bool right in new[]{false,true}){
                var blade=Put(group,new Path{Data=Geometry.Parse("M0 5L84 3 92 0 106 5 92 10 84 7Z"),
                    Fill=EvolutionArt.Blend(0,sky?"#00C47716":"#00FF4B19",sky?"#FFDC74":"#FFBE57",sky?"#D9981F":"#FF783C"),
                    Width=small?68:rich?105:78,Height=10,Stretch=Stretch.Fill,
                    HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left,
                    VerticalAlignment=VerticalAlignment.Center});
                if(right){blade.RenderTransformOrigin=new Point(.5,.5);blade.RenderTransform=new ScaleTransform(-1,1);}
            }
            var center=Put(group,new Grid{Width=rich?40:36,Height=rich?40:36});
            Brush ring=rich?B(sky?"#AF731C":"#FFAA42"):branchText;
            if(rich){
                Put(center,new Ellipse{Stroke=ring,StrokeThickness=1.6,Fill=B(sky?"#FFE795":"#581714")}).Effect=Glow(sky?"#CB8A15":"#AC260B",8,.72);
            }
            Brush fill=branchHeader;
            if(rich)fill=sky?EvolutionArt.Blend(90,"#FFFFFF","#FFE9A7"):EvolutionArt.Blend(90,"#B93A12","#55111A");
            Put(center,new Ellipse{Fill=fill,Stroke=rich?B(sky?"#E3A130":"#FFCC69"):ring,StrokeThickness=2,Margin=new Thickness(rich?3:0)});
            var mark=Put(center,Text(numerals[themeStage-1],themeStage==8?14:18,ink,true));
            mark.HorizontalAlignment=HorizontalAlignment.Center;mark.FontFamily=new FontFamily("Georgia, Cambria");
            return group;
        }
        void AddSeal(Grid scene,double size){
            bool sky=AngelTheme;
            var light=Put(scene,new Ellipse{Width=size*.68,Height=size*.68,
                Stroke=B(sky?"#F0B736":"#FFCB73"),StrokeThickness=3,Opacity=.88,
                Fill=B(sky?"#FFF7AC":"#1A0C15"),Effect=Glow(sky?"#FFD947":"#FF390E",27,.94)});
            light.Margin=M(0,0,0,size*.09);
            var orbit=Put(scene,EvolutionArt.Icon(Ornament.Seal,sky,size));
            orbit.Effect=Glow(sky?"#FFD34A":"#FF5B20",5,.8);
            if(Motion){
                orbit.CacheMode=new BitmapCache();
                var rotate=new RotateTransform();orbit.RenderTransform=rotate;
                EvolutionArt.Animate(orbit,rotate,RotateTransform.AngleProperty,0,360,85,false);
            }
        }
        static readonly double[] heroSizes={113,124,141,153,167,184,199,210,224,242};
        FrameworkElement StageEmblem(bool small){
            int stage=themeStage;
            double size=heroSizes[stage-1]*(small?.58:1);
            var board=new Grid{Width=small?184:268,Height=small?154:257,IsHitTestVisible=false};
            if(themeStage==10){
                var field=Put(board,new Grid{Margin=M(0,0,0,small?8:7)});
                AddSeal(field,small?159:AngelTheme?266:248);
            }
            var actor=Put(board,new CharacterPortrait(CharacterArt.Key(AngelTheme,stage),Motion){
                Width=size,Height=size,VerticalAlignment=VerticalAlignment.Bottom,Margin=M(0,0,0,small?22:25)
            });
            AutomationProperties.SetName(actor,FormName(stage));
            Put(board,LevelCoin(small)).VerticalAlignment=VerticalAlignment.Bottom;
            return new Viewbox{Child=board,StretchDirection=StretchDirection.DownOnly,VerticalAlignment=VerticalAlignment.Bottom,
                Margin=M(0,small?-1:-116,0,-22),IsHitTestVisible=false};
        }
        Grid IllustratedFrame(Panel host,FrameworkElement content,bool summary=false,bool showImprint=false){
            var box=Put(host,new Grid());
            bool sky=AngelTheme,strong=themeStage>=7;
            Brush border=strong?B(sky?"#D59018":"#FFAF50"):themeStage>=5?branchLine:themeStage>=4?Mix(surface,ink,.42):edge;
            Brush fill=surface;
            if(summary && strong){
                fill=sky?EvolutionArt.Blend(0,"#FFF9F0","#FFF3D9","#FFEDC4","#FFF6E8","#FFFAF1"):
                    (Brush)EvolutionArt.Blend(0,"#39191F","#29141D","#54201A","#29141B","#34191E");
            }
            if(strong){
                var glow=Put(box,Box(null,Brushes.Transparent,17,0,B(sky?"#AF6F18":"#E4460E")));
                glow.Margin=new Thickness(-1);glow.BorderThickness=new Thickness(2);
                glow.Effect=Glow(sky?"#DEAC54":"#FF410E",10,.68);glow.IsHitTestVisible=false;
            }
            var face=Put(box,Box(null,fill,16,0,border));
            face.BorderThickness=new Thickness(1,1,1,strong?3:1);
            if(showImprint && themeStage==10){
                var mark=Put(box,EvolutionArt.Icon(Ornament.Imprint,sky,88));
                mark.HorizontalAlignment=HorizontalAlignment.Center;mark.Margin=M(0,0,421);
                mark.RenderTransform=new RotateTransform(-8);
                mark.Effect=Glow(sky?"#EAB934":"#EE450D",6,.55);
                box.SizeChanged+=delegate{mark.Opacity=box.ActualWidth>=935?.7:0;};
            }
            Put(box,content).Margin=new Thickness(1);
            if(themeStage>=4){
                foreach(bool right in new[]{false,true}){
                    var ornament=Put(box,EvolutionArt.Icon(Ornament.Scratch,sky,sky?42:37,right));
                    ornament.Margin=new Thickness(sky?-18:-13,0,sky?-18:-13,0);
                    ornament.HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left;
                    ornament.Effect=Glow(sky?"#9F651A":"#FD4A18",5,.52);
                }
            }
            return box;
        }
        Grid BranchPaper(Panel body,bool showImprint){
            var panel=GridOf(-.367,-.266,-.367);
            var card=IllustratedFrame(body,panel,true,showImprint);
            card.Height=119;card.Margin=M(0,0,0,27);
            Put(panel,StageEmblem(false),1);
            return panel;
        }
        StackPanel OptionsFrame(Panel host){
            var panel=new StackPanel();
            var card=IllustratedFrame(host,panel);
            panel.Margin=M(27,25,27,19);
            card.Margin=M(0,0,0,12);
            return panel;
        }
        void AddGutters(Grid layer){
            foreach(bool right in new[]{false,true}){
                var side=right?HorizontalAlignment.Right:HorizontalAlignment.Left;
                if(themeStage>=7){
                    var picture=EvolutionArt.Icon(Ornament.Side,AngelTheme,1).Source;
                    var rail=Put(layer,new Border{Background=new ImageBrush(picture){Stretch=Stretch.Fill},
                        Width=AngelTheme?130:41,Margin=M(0,AngelTheme?91:100,0,themeStage>=9?28:0),HorizontalAlignment=side});
                    if(right){rail.RenderTransformOrigin=new Point(.5,.5);rail.RenderTransform=new ScaleTransform(-1,1);}
                }
                if(themeStage>=8){
                    var icon=Put(layer,EvolutionArt.Icon(Ornament.Corner,AngelTheme,AngelTheme?32:themeStage>=9?78:85,right));
                    icon.HorizontalAlignment=side;
                    icon.VerticalAlignment=AngelTheme?VerticalAlignment.Top:VerticalAlignment.Bottom;
                    icon.Margin=AngelTheme?M(4,0,4):M(-16,0,-16,-2);
                    if(Motion){
                        if(AngelTheme){
                            icon.RenderTransformOrigin=new Point(.5,0);
                            var swing=new RotateTransform();icon.RenderTransform=swing;
                            EvolutionArt.Animate(icon,swing,RotateTransform.AngleProperty,-4.5,4.5,2.1,true,right?1:0);
                        }else{
                            icon.RenderTransformOrigin=new Point(.5,1);
                            var rise=new ScaleTransform(right?-1:1,1);icon.RenderTransform=rise;
                            EvolutionArt.Animate(icon,rise,ScaleTransform.ScaleYProperty,.88,1.05,1.6,true,right?.52:0);
                        }
                    }
                    if(AngelTheme){
                        for(int i=0;i<2;i++){
                            var feather=Put(layer,EvolutionArt.Icon(Ornament.Feather,true,37,right));
                            feather.HorizontalAlignment=side;feather.VerticalAlignment=VerticalAlignment.Bottom;
                            double pad=i==0?92:259;
                            feather.Margin=M(pad,0,pad,i==0?51:31);
                            if(Motion){
                                var drift=new TranslateTransform();
                                var transforms=new TransformGroup();transforms.Children.Add(feather.RenderTransform);
                                transforms.Children.Add(drift);feather.RenderTransform=transforms;
                                EvolutionArt.Animate(feather,drift,TranslateTransform.YProperty,-8,8,2.5,true,i+1.5);
                            }
                        }
                    }
                }
            }
        }
        void AddSparks(Grid layer){
            bool sky=AngelTheme;
            int count=themeStage==10?32:themeStage>=8?19:6;
            for(int i=0;i<count;i++){
                bool gutter=i%12>=6;
                bool right=i%2==1;
                double x=gutter?7+(i*19)%20:66+(i*31)%48;
                double y=gutter?119+(i*79)%365:37+(i*41)%(Page==0?134:61);
                var dot=Put(layer,EvolutionArt.Icon(Ornament.Spark,sky,(sky?6:9)+(i*7)%9));
                dot.HorizontalAlignment=gutter?(right?HorizontalAlignment.Right:HorizontalAlignment.Left):HorizontalAlignment.Center;
                dot.VerticalAlignment=VerticalAlignment.Top;
                dot.Margin=M(gutter?x:0,y,gutter?x:0);
                var travel=new TranslateTransform(gutter?0:right?x:-x,0);
                dot.RenderTransform=travel;dot.Opacity=sky?.92:.84;
                if(Motion){
                    double duration=2.2+i%8*.41,offset=(17*i%37)/8d;
                    EvolutionArt.Animate(dot,dot,OpacityProperty,.1,1,duration*.5,true,offset);
                    EvolutionArt.Animate(dot,travel,TranslateTransform.YProperty,0,sky?-8:-33,duration,false,offset);
                }
            }
        }
        void AddCrest(Grid layer){
            var group=Put(layer,GridOf(-1,60,-1));
            group.VerticalAlignment=VerticalAlignment.Bottom;
            group.Width=themeStage>=9?311:456;
            group.Margin=M(0,0,0,themeStage>=9?64:12);
            for(int i=0;i<=2;i+=2){
                var line=Put(group,new Grid{Height=8},i);
                Put(line,new Border{Height=2,Background=EvolutionArt.Blend(0,"#00FFB855",AngelTheme?"#DF9B24":"#EF914E")});
                Put(line,new Border{Width=7,Height=7,Background=branchLine,HorizontalAlignment=HorizontalAlignment.Right,
                    RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(45)});
                if(i==2){line.RenderTransformOrigin=new Point(.5,.5);line.RenderTransform=new ScaleTransform(-1,1);}
            }
            var crest=Put(group,EvolutionArt.Icon(Ornament.Crest,AngelTheme,themeStage>=9?33:39),1);
            crest.Effect=Glow(AngelTheme?"#BB812B":"#73250F",5,.6);
        }
        FrameworkElement IllustratedPage(StackPanel body){
            // Scenery scrolls with the content. The ground is always below the last
            // interactive row regardless of the account count or window height.
            var page=new Grid{ClipToBounds=true};
            Put(page,new EvolutionLandscape(themeStage,AngelTheme,bg));
            var art=Put(page,new Grid{IsHitTestVisible=false});
            AddGutters(art);
            AddSparks(art);
            if(themeStage>=5)AddCrest(art);
            Put(page,body);
            return page;
        }
    }
}
