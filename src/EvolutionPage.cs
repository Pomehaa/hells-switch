using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Orbit {
    sealed partial class Shell {
        // Each entry describes the effect granted by one stage. The unlocked
        // count and XP always come from CharacterProgress, including in previews.
        static readonly string[][] descriptions={
            new[]{
                "@stage.hell.01.effect.ru","@stage.hell.01.copy.ru",
                "@stage.hell.02.effect.ru","@stage.hell.02.copy.ru",
                "@stage.hell.03.effect.ru","@stage.hell.03.copy.ru",
                "@stage.hell.04.effect.ru","@stage.hell.04.copy.ru",
                "@stage.hell.05.effect.ru","@stage.hell.05.copy.ru",
                "@stage.hell.06.effect.ru","@stage.hell.06.copy.ru",
                "@stage.hell.07.effect.ru","@stage.hell.07.copy.ru",
                "@stage.hell.08.effect.ru","@stage.hell.08.copy.ru",
                "@stage.hell.09.effect.ru","@stage.hell.09.copy.ru",
                "@stage.hell.10.effect.ru","@stage.hell.10.copy.ru"
            },
            new[]{
                "@stage.angel.01.effect.ru","@stage.angel.01.copy.ru",
                "@stage.angel.02.effect.ru","@stage.angel.02.copy.ru",
                "@stage.angel.03.effect.ru","@stage.angel.03.copy.ru",
                "@stage.angel.04.effect.ru","@stage.angel.04.copy.ru",
                "@stage.angel.05.effect.ru","@stage.angel.05.copy.ru",
                "@stage.hell.06.effect.ru","@stage.angel.06.copy.ru",
                "@stage.angel.07.effect.ru","@stage.angel.07.copy.ru",
                "@stage.angel.08.effect.ru","@stage.angel.08.copy.ru",
                "@stage.angel.09.effect.ru","@stage.angel.09.copy.ru",
                "@stage.angel.10.effect.ru","@stage.angel.10.copy.ru"
            }
        };
        static Path Star(Brush brush,double size){
            return new Path{Data=Geometry.Parse("M12 0C11 9 10 11 1 12C10 13 11 15 12 24C13 15 14 13 23 12C14 11 13 9 12 0Z"),
                Fill=brush,Stretch=Stretch.Uniform,Width=size,Height=size,IsHitTestVisible=false};
        }
        // The character card uses an inline row. Appearance retains its
        // longer explanation and the two views share the same saved setting.
        Button ProgressControl(bool inCard){
            bool enabled=O.ProgressStyle;
            Brush color=enabled?branchText:PrintAccent;
            string label=Lang.T("Оформление по прогрессу");
            string state=Lang.T(enabled?"Включено":"Выключено");
            string hint=enabled?Lang.T("Выключить и вернуть палитру «")+Lang.T(sets[SelectedStyle][0])+Lang.T("». Опыт и открытые формы сохранятся."):
                Lang.T("Применить оформление выбранной стадии ко всем вкладкам.");
            var button=Btn(label,()=>ChangeSettings(()=>O.ProgressStyle=!enabled),3,"",inCard?50:67,hint);
            button.Template=ButtonStyle(wide:true);
            var layout=inCard?GridOf(-1,0):GridOf(0,-1,0,0);
            if(inCard){
                button.Padding=new Thickness(0);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                var caption=Put(layout,Text(label,14.5,ink,true));
                caption.Margin=M(0,0,12);
                button.MouseEnter+=delegate{caption.Foreground=color;};
                button.MouseLeave+=delegate{caption.Foreground=ink;};
                button.GotKeyboardFocus+=delegate{button.Background=Mix(surface,color,.09);};
                button.LostKeyboardFocus+=delegate{button.Background=Brushes.Transparent;};
            }
            else{
                button.Padding=new Thickness(14,0,15,0);
                button.BorderThickness=new Thickness(1);
                Brush outline=enabled?Mix(edge,color,.65):Mix(surface,ink,.28);
                button.Background=Mix(surface,color,enabled?.095:.035);
                button.BorderBrush=outline;
                button.MouseEnter+=delegate{button.BorderBrush=color;};
                button.MouseLeave+=delegate{button.BorderBrush=outline;};
                var icon=Put(layout,Box(Star(color,17),Mix(surface,color,.18),7));
                icon.Height=icon.Width=33;
                icon.VerticalAlignment=VerticalAlignment.Center;
                icon.Margin=M(0,0,11);
                var copy=Put(layout,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
                var title=Text(label,15,ink,true);
                Put(copy,new Viewbox{Child=title,HorizontalAlignment=HorizontalAlignment.Left,StretchDirection=StretchDirection.DownOnly});
                var help=Put(copy,Text(hint,12.5,muted));
                help.TextWrapping=TextWrapping.Wrap;help.Margin=M(0,2,8);
                Put(layout,Text(state,13,enabled?color:muted,true),2).Margin=M(8,0,8);
            }
            // The ball is positioned by the track's own padding and alignment.
            // No translation can push it outside the rounded track at high DPI.
            double diameter=inCard?16:20;
            var ball=new Ellipse{Width=diameter,Height=diameter,Fill=Brushes.White,
                HorizontalAlignment=enabled?HorizontalAlignment.Right:HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Center};
            Brush off=Mix(surface,ink,inCard?.53:.42);
            var track=Put(layout,Box(ball,enabled?accent:off,15,4),inCard?1:3);
            track.Width=inCard?44:50;track.Height=diameter+8;track.Margin=M(inCard?0:8);
            track.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(button,"ProgressStyle");
            AutomationProperties.SetAutomationId(track,"ProgressTrack");
            AutomationProperties.SetAutomationId(ball,"ProgressKnob");
            AutomationProperties.SetItemStatus(button,state);
            AutomationProperties.SetHelpText(button,hint);
            button.Content=layout;
            return button;
        }
        void EffectDetails(StackPanel detail,int stage){
            var c=S.Character;
            var text=descriptions[c.Angel?1:0];
            bool earlier=stage<c.Stage,max=c.Stage==CharacterProgress.Stages;
            var head=Put(detail,GridOf(-1,0));
            string number=StageLabel(stage);
            if(earlier)number=Lang.T("Выбрано")+"   /   "+number;
            var label=Put(head,Caps(number,branchText));label.FontSize=13;
            var xp=Put(head,Text(String.Format(Lang.T("Всего {0} XP"),Points(c.XP)),14,muted,true),1);
            xp.ToolTip=Lang.T("За расход 1% пятичасового лимита вы получаете 1 XP. Учитываются все профили.");
            var title=Put(detail,new Viewbox{HorizontalAlignment=HorizontalAlignment.Left,StretchDirection=StretchDirection.DownOnly,Height=53,Margin=M(0,3,0,7)});
            title.Child=Heavy(FormName(stage),36);
            var name=Put(detail,Row());
            Put(name,Star(branchLine,15)).Margin=M(0,0,8);
            Put(name,Text(Lang.T(text[2*stage-2]),17,ink,true));
            var story=Put(detail,Text(Lang.T(text[2*stage-1]),15,muted));
            story.TextWrapping=TextWrapping.Wrap;story.LineHeight=20;story.MinHeight=42;story.Margin=M(0,5,0,earlier?8:17);
            var row=Put(detail,GridOf(-1,0));
            string count=String.Format(Lang.T("Активно эффектов · {0} из {1}"),stage,CharacterProgress.Stages);
            var stats=Row();
            Put(stats,Text(count,14,muted,true)).Margin=M(0,0,10);
            Put(row,new Viewbox{Child=stats,HorizontalAlignment=HorizontalAlignment.Left,StretchDirection=StretchDirection.DownOnly});
            if(earlier){
                Put(row,LatestFormButton(c.Stage),1);
            }else{
                string gain=max?Lang.T("Высшая форма"):String.Format(Lang.T("До стадии {0} ещё {1} XP"),
                    (stage+1).ToString("00"),Points(CharacterProgress.Threshold(stage+1)-c.XP));
                Put(row,Text(gain,14,branchText,true),1);
            }
            var track=Put(detail,new Grid{Height=8,Margin=M(0,10)});
            Put(track,Box(null,Mix(surface,ink,.12),5));
            var paint=c.Angel?EvolutionArt.Blend(0,"#18359E","#2963E4","#FFC437"):
                EvolutionArt.Blend(0,"#D42F1B","#FF6219","#FFC564");
            var fill=Put(track,Box(null,paint,5));
            fill.RenderTransform=new ScaleTransform((double)stage/CharacterProgress.Stages,1);
            AutomationProperties.SetName(track,count);
            track.ToolTip=earlier?count:max?Lang.T("Все стадии этой ветки открыты"):
                Lang.T("Опыт стадии")+" · "+Points(c.XP-CharacterProgress.Threshold(c.Stage))+" / "+
                Points(CharacterProgress.Threshold(c.Stage+1)-CharacterProgress.Threshold(c.Stage))+" XP";
        }
    }
}
