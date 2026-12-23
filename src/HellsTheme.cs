using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;

namespace Orbit {
    sealed partial class Shell {
        // Old theme numbers stay valid even if the user reopens 1.1.
        int SelectedStyle {get{return O.Theme==0&&O.Night?6:O.Theme==0&&O.Graphite?5:O.Theme<0||O.Theme>4?0:O.Theme;}}
        bool Hells {get{return SelectedStyle==0||SelectedStyle==6;}}
        bool BranchChosen {get{return S!=null&&S.Character!=null&&S.Character.BranchChosen;}}
        Brush PrintAccent {get{return Evolved?branchText:Ratio(accent,bg)>=4.5?accent:Mix(accent,ink,.24);}}
        Brush DarkPaper {get{return Evolved?surface:Light(bg)>.42?ink:Mix(surface,ink,.055);}}
        Brush PaperType {get{return Evolved?ink:Light(bg)>.42?bg:ink;}}
        Brush PaperHint {get{return Evolved?muted:Mix(DarkPaper,PaperType,.72);}}
        static readonly FontFamily DisplayFace=new FontFamily("Helvetica Now Display, Segoe UI");
        static readonly FontFamily BodyFace=new FontFamily("Vela Sans, Segoe UI");
        TextBlock Heavy(string title,double size,Brush color=null){
            var txt=Text(title,size,color??ink,true);
            txt.FontFamily=DisplayFace;txt.FontWeight=FontWeights.Black;
            TextOptions.SetTextFormattingMode(txt,TextFormattingMode.Ideal);
            return txt;
        }
        TextBlock Caps(string label,Brush color=null){
            var t=Text(label.ToUpperInvariant(),11.5,color??muted,true);
            t.FontWeight=FontWeights.ExtraBold;return t;
        }
        void Rule(Panel host,bool strong=false){
            Put(host,new Border{Background=strong?Mix(bg,ink,.48):edge,Height=1,SnapsToDevicePixels=true});
        }
        StackPanel PageTitle(Panel host,string title,FrameworkElement banner=null){
            if(Evolved && !managingDirectory)return BranchTitle(host,title,banner);
            var bar=Put(host,banner==null?GridOf(-1,0):GridOf(-1.4,-1,0));
            var heading=Row();
            Put(heading,Heavy(title,38));
            Put(heading,Art.Rays(accent)).Margin=M(5,0,0,22);
            if(banner==null){
                if(Page==3)bar.Height=56;
                bar.Margin=M(0,0,0,20);
                Put(bar,heading);
                return Put(bar,Row(),1);
            }
            bar.Height=78;bar.Margin=M(0,-11,0,10);
            bar.ColumnDefinitions[1].MaxWidth=288;
            Put(bar,new Viewbox{Child=heading,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center});
            var promo=Put(bar,new Viewbox{Child=banner,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=M(12,0,16)},1);
            CycleShop(promo,banner);
            return Put(bar,Row(),2);
        }
        void Section(Panel body,string label){
            Put(body,Heavy(label,22)).Margin=M(0,23,0,11);
        }
        Grid Paper(Panel host,double height){
            var panel=GridOf(-1,1,-1);
            var card=Put(host,Box(panel,DarkPaper,13));
            card.Height=height;card.Padding=new Thickness(25,0,25,0);
            card.Margin=M(0,0,0,20);
            Put(panel,new Border{Height=height*.55,Background=Mix(DarkPaper,PaperType,.23)},1);
            return panel;
        }
        TextBlock SummaryTitle(Panel parent,string value){
            var title=Heavy(value,Evolved?27:23,PaperType);
            if(!Evolved)return Put(parent,title);
            // Fit real account names, retaining the same baseline as short labels.
            // Extra-long strings keep an ellipsis and the full name in the tooltip.
            title.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double natural=Math.Max(1,title.DesiredSize.Width);
            var band=Put(parent,new Border{Child=title,Height=Math.Ceiling(title.DesiredSize.Height)});
            band.SizeChanged+=delegate{
                double size=Math.Max(18,Math.Min(27,Math.Floor(27*(band.ActualWidth-2)/natural)));
                if(title.FontSize!=size)title.FontSize=size;
            };
            return title;
        }
        void FitSummaryAction(Grid row,TextBlock name,Button action,bool forward){
            // Only the name shares a line with the button. The caption and both
            // limits keep the full width of their own lines at every window size.
            var label=action.Content;
            var padding=action.Padding;
            var arrow=IconText(forward?"\uE72A":"\uE72B",forward?onAccent:PaperType,16);
            action.VerticalAlignment=VerticalAlignment.Center;
            action.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double needed=action.DesiredSize.Width+Math.Ceiling(name.DesiredSize.Width*18/27)+3;
            row.SizeChanged+=delegate{
                bool compact=row.ActualWidth<needed;
                action.Padding=compact?new Thickness(0):padding;
                action.Content=compact?arrow:label;
            };
        }
        void ProfileSummary(Panel body,Profile active,Advice advice){
            var prev=S.Find(S.Previous);
            bool hasBack=!other && prev!=null && prev!=active && prev!=advice.Target && !prev.Blocked;
            var pane=Evolved?BranchPaper(body,!hasBack && active!=null && active.Name.Length<=12):Paper(body,O.Dense?98:112);
            var left=Put(pane,GridOf(-1,0));left.Margin=Evolved?M(28,0,12):M(0,0,20);
            var right=Put(pane,GridOf(-1,0),2);right.Margin=Evolved?M(28,0,24):M(20);
            var a=Put(left,new StackPanel{VerticalAlignment=VerticalAlignment.Center});
            Put(a,Caps(Lang.T("Сейчас в Codex"),PaperHint)).Margin=M(0,0,0,2);
            var currentRow=Evolved?Put(a,GridOf(-1,0)):null;
            var current=SummaryTitle((Panel)currentRow??a,active==null?Lang.T("Не сохранён"):active.Name);
            current.ToolTip=current.Text;
            if(Evolved && active==null && !other){
                var save=Put(a,Btn(Lang.T("Сохранить текущий"),SaveCurrent,0,"",32));
                save.HorizontalAlignment=HorizontalAlignment.Left;save.Margin=M(0,5);
            }else{
                var summary=Put(a,Text(other?Lang.T("Закройте другой переключатель"):ProfileDisplay.Pair(active),13,PaperHint,true));
                summary.Margin=M(0,3);summary.ToolTip=summary.Text;
            }
            if(hasBack){
                var back=Put(currentRow??left,Btn(Lang.T("Вернуться"),()=>Switch(prev),3,"",Evolved?34:32,Lang.T("Вернуться на «")+prev.Name+Lang.T("»")),1);
                back.BorderBrush=Mix(DarkPaper,PaperType,.39);back.BorderThickness=new Thickness(1);
                back.Content=Text(Lang.T("Вернуться"),13,PaperType,true);back.Margin=M(10);
                if(Evolved){
                    back.Padding=new Thickness(12,0,12,0);
                    FitSummaryAction(currentRow,current,back,false);
                }
            }
            var b=Put(right,new StackPanel{VerticalAlignment=VerticalAlignment.Center});
            var label=Put(b,Caps(advice.Label,PaperHint));label.Margin=M(0,0,0,2);
            var suggestedRow=Evolved?Put(b,GridOf(-1,0)):null;
            var suggested=SummaryTitle((Panel)suggestedRow??b,advice.Title);
            var reason=Put(b,Text(advice.Reason,13,PaperHint,true));reason.Margin=M(0,3);
            reason.TextWrapping=TextWrapping.Wrap;reason.MaxHeight=36;
            b.ToolTip=advice.Title+"\n"+advice.Details;
            if(!other && advice.Target!=null && advice.Target!=active){
                var target=advice.Target;
                var go=Put(suggestedRow??right,Btn(Lang.T("Перейти"),()=>{
                    if(S.Best()!=target){Report(Lang.T("Данные изменились. Проверьте рекомендацию ещё раз."));return;}
                    Switch(target);
                },1,"",34,Lang.T("Перейти на «")+target.Name+Lang.T("». Codex перезапустится.")),1);
                go.Margin=M(10);go.Padding=new Thickness(13,0,13,0);
                if(Evolved)FitSummaryAction(suggestedRow,suggested,go,true);
            }
        }
        Grid Columns(Panel body){
            var line=Put(body,GridOf(Evolved?-1.35:-1.48,-1,-1,100,38,34));line.Margin=M(1,0,0,0);return line;
        }
        void ListHead(Panel body,int count){
            var row=Columns(body);row.Margin=Evolved?M(5,0,5,8):M(0,-4,0,7);
            var total=Put(row,Row());Put(total,Caps(Lang.T("Все профили")));Put(total,Caps(count.ToString("00"),PrintAccent)).Margin=M(8);
            Put(row,Caps(Lang.T("5 часов")),1);Put(row,Caps(Lang.T("7 дней")),2);
            if(count>1)Grid.SetColumnSpan(Put(row,SortButton(),3),3);
            Rule(body,true);
        }
        // The empty track on Graphite is the reference colour for a spent week.
        static readonly SolidColorBrush WeeklyGray=(SolidColorBrush)B("#323438");
        Brush WeeklyRowInk(Grid row){
            // Keep the resting colour of the empty ticks, but make the fine print
            // easy to read on dark backgrounds with either mouse or keyboard.
            if(Ratio(WeeklyGray,bg)>=4.5)return WeeklyGray;
            var readable=(SolidColorBrush)B(Light(bg)<.095?"#BFC0C2":Light(bg)<.18?"#FFFFFF":"#111111");
            if(SystemParameters.HighContrast)return readable;
            var tone=WeeklyGray.Clone();
            row.Background=Brushes.Transparent;
            Action<bool> update=highlight=>tone.Color=highlight?readable.Color:WeeklyGray.Color;
            row.MouseEnter+=delegate{update(true);};
            row.MouseLeave+=delegate{update(row.IsKeyboardFocusWithin);};
            row.IsKeyboardFocusWithinChanged+=delegate{update(row.IsMouseOver || row.IsKeyboardFocusWithin);};
            return tone;
        }
        FrameworkElement Meter(Profile p,bool shortWindow,Brush weekly){
            var read=p.Reading(shortWindow);
            int left=read.Remaining;long at=read.Reset;
            bool current=p.Fresh() && (shortWindow?p.Five:p.Week)>=0;
            bool cached=!current && read.Known();
            bool subdued=left!=0 && (weekly!=null || p.Blocked || p.Score()==0);
            var fill=!current || subdued?muted:ScoreColor(left);
            var number=cached || (subdued && current)?muted:left==0 && current?bad:ink;
            if(weekly!=null && left==0){fill=WeeklyGray;number=weekly;}
            var meter=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,19)};
            var line=Put(meter,GridOf(0,-1));
            Put(line,Heavy(cached?"~"+Pct(left):Pct(left),Evolved && !O.Dense?22:19,number));
            long now=J.Now;
            var when=cached?ProfileDisplay.AsOf(read.Observed):ProfileDisplay.ResetAt(at,now);
            var wait=cached?when:ProfileDisplay.Countdown(at,now);
            var date=Put(line,Text(O.Dense?when:wait,12,muted),1);
            date.Margin=M(4,3);date.TextAlignment=TextAlignment.Right;
            Put(meter,new TickMeter(left,fill,Mix(bg,ink,.15)){Margin=M(0,5),Height=O.Dense?10:12});
            meter.ToolTip=(shortWindow?Lang.T("5 часов"):Lang.T("7 дней"))+"  ·  "+Pct(left)+"\n"+
                (cached?Lang.T("Последнее значение. Для проверки нажмите F5."):when+(wait!="" && at>now?"  ·  "+wait:""))+
                Lang.T("\nМестное время  ·  Данные на ")+J.Date(read.Observed);
            return meter;
        }
        FrameworkElement Initial(Profile p,bool current){
            int size=O.Dense?34:43;
            var disk=new Grid{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
            if(ProfileDisplay.WeeklyExhausted(p)){
                disk.Background=Brushes.Transparent;
                if(current)Put(disk,new Ellipse{Stroke=WeeklyGray,StrokeThickness=2,Margin=new Thickness(-2)});
                var badge=Put(disk,Evolved?EvolutionArt.Icon(Ornament.SleepingAvatar,AngelTheme,size):
                    EvolutionArt.Icon(Ornament.SleepingMoon,false,size));
                var hint=ProfileDisplay.WeeklyHint(p);
                disk.ToolTip=hint;
                System.Windows.Automation.AutomationProperties.SetName(badge,hint);
                return disk;
            }
            var tone=Valid(p.Color)?B(p.Color):ink;
            var fill=current?accent:Mix(surface,tone,Valid(p.Color)?.27:.088);
            Brush fg=current?onAccent:Ratio(fill,tone)>4.5?tone:Mix(ink,tone,.22);
            if(current && themeStage>=2)DressAvatar(disk,size);
            else {
                if(Evolved && !current){
                    fill=Valid(p.Color)?Mix(tone,Brushes.White,.52):B(S.Profiles.IndexOf(p)%2==1?"#DFCFEE":"#FFDFB8");
                    fg=Ratio(fill,B("#2D1F39"))>=4.5?B("#2D1F39"):Contrast(fill);
                }
                Put(disk,new Ellipse{Fill=fill});
            }
            var label=Put(disk,Heavy(p.Initials(),O.Dense?15:18,fg));label.HorizontalAlignment=HorizontalAlignment.Center;
            return disk;
        }
        void ProfileRow(Panel host,Profile p,bool current,int n){
            var row=Columns(host);
            var weekly=ProfileDisplay.WeeklyExhausted(p)?WeeklyRowInk(row):null;
            int space=O.Dense?11:Evolved?14:15;
            row.Margin=M(Evolved?5:0,space,Evolved?5:0,space);
            if(Evolved && !O.Dense)row.MinHeight=50;
            var identity=Put(row,GridOf(0,-1));
            Put(identity,Initial(p,current)).Margin=M(0,0,13);
            var who=Put(identity,new StackPanel{Margin=M(0,0,18),VerticalAlignment=VerticalAlignment.Center},1);
            var head=Put(who,GridOf(-1,0));head.HorizontalAlignment=HorizontalAlignment.Left;
            var name=Put(head,Heavy(p.Name,Evolved && !O.Dense?20:18,weekly??ink));name.ToolTip=p.Name;
            if(!String.IsNullOrEmpty(p.Plan)){
                var plan=Put(head,Box(Caps(p.Plan,muted),Mix(bg,ink,.058),4),1);
                plan.Padding=new Thickness(6,1,6,1);plan.VerticalAlignment=VerticalAlignment.Center;
                plan.Margin=M(9,1);plan.MaxWidth=72;
            }
            if(!O.Dense&&!O.HideMail&&p.Mail!="")Put(who,Text(p.Mail,13,muted)).Margin=M(0,1);
            var problem=ProfileDisplay.Status(p);
            var details=(p.Expiry()==""?"":Lang.T("До ")+Lang.Expiry(p.Expiry()))+(p.Credits<=0?"":(p.Expiry()==""?"":"  ·  ")+Lang.T("Сбросов ")+p.Credits);
            if(details!=""&&!O.Dense)Put(who,Text(details,12,muted)).Margin=M(0,2);
            if(problem!=""){
                var line=Put(who,GridOf(-1,0));line.Margin=M(0,2);
                var issue=Put(line,Text(problem,12,weekly??(p.Error!="" || p.Blocked || p.Score()==0?bad:warn),true));
                issue.ToolTip=problem+"\n"+ProfileDisplay.Guidance(p);
                if(!other && !p.Fresh() && (!busy || polling)){
                    var retry=Put(line,Btn("",()=>HealthCheck(p),3,"",19,Lang.T("Обновить лимиты профиля")),1);
                    retry.Padding=new Thickness(3,0,3,0);retry.Content=Art.Refresh(muted);
                }
            }
            who.ToolTip=Info(p)+(p.Note==""?"":"\n"+p.Note)+(O.Hotkeys && n<=9?"\n"+O.Keys+" + "+n:"");
            Put(row,Meter(p,true,weekly),1);Put(row,Meter(p,false,weekly),2);
            if(current){
                var status=Put(row,Text(Lang.T("Активен"),14,weekly??PrintAccent,true),3);
                status.FontWeight=FontWeights.ExtraBold;status.HorizontalAlignment=HorizontalAlignment.Center;
            }else if(!other && (!busy || polling)){
                var select=Put(row,Btn(Lang.T("Выбрать"),()=>Switch(p),0,"",34,O.Hotkeys&&n<=9?O.Keys+" + "+n:Lang.T("Сменить профиль")),3);
                select.Background=Evolved?B(AngelTheme?"#FFFDF9":"#201E22"):Brushes.Transparent;
            }
            if(S.Profiles.Count>1||p.Pinned)Put(row,PinButton(p,weekly??PrintAccent),4).Margin=M(6);
            var menu=Put(row,Btn("",()=>Edit(p),3,"",32,Lang.T("Параметры профиля")),5);
            menu.Margin=M(2);menu.Content=Text("•••",12,muted,true);menu.Padding=new Thickness(1);
            Rule(host);
        }
        Button WeeklyExhaustedToggle(int count){
            var title=Lang.T("Исчерпан лимит на 7 дней");
            var action=Lang.T(showWeeklyExhausted?"Скрыть":"Показать");
            var label=title+"  ·  "+count+"  ·  "+action;
            var button=Btn("",delegate{
                bool refocus=weeklyToggle!=null && weeklyToggle.IsKeyboardFocused;
                showWeeklyExhausted=!showWeeklyExhausted;
                RedrawInPlace();
                if(refocus && weeklyToggle!=null)weeklyToggle.Focus();
                if(showWeeklyExhausted && weeklyToggle!=null){
                    // If the header sits at the viewport edge, reveal the first row as well.
                    var anchor=weeklyToggle;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                        if(anchor!=weeklyToggle || !anchor.IsVisible || !showWeeklyExhausted || Page!=0)return;
                        var parent=anchor.Parent as Panel;
                        int index=parent==null?-1:parent.Children.IndexOf(anchor);
                        if(index>=0 && index+1<parent.Children.Count){
                            var first=parent.Children[index+1] as FrameworkElement;
                            if(first!=null)first.BringIntoView();
                        }
                    }));
                }
            },3,"",O.Dense?36:44,label,local:true);
            button.Template=ButtonStyle(wide:true);
            button.Margin=M(Evolved?5:0,O.Dense?8:12,Evolved?5:0,2);
            button.Background=Mix(bg,ink,.055);
            button.Padding=new Thickness(12,0,14,0);
            var row=GridOf(0,0,0,-1,0,0);
            Put(row,EvolutionArt.Icon(Ornament.SleepingMoon,false,O.Dense?22:26)).Margin=M(0,0,10);
            Put(row,Text(title,13.5,ink,true),1);
            var number=Put(row,Box(Text(count.ToString(),12,ink,true),Mix(bg,ink,.12),9),2);
            number.Padding=new Thickness(8,1,8,1);
            number.Margin=M(9);number.VerticalAlignment=VerticalAlignment.Center;
            Put(row,Text(action,13,muted,true),4);
            Put(row,IconText(showWeeklyExhausted?"\uE70E":"\uE70D",muted,12),5).Margin=M(9);
            button.Content=row;
            AutomationProperties.SetAutomationId(button,"WeeklyExhaustedToggle");
            AutomationProperties.SetItemStatus(button,showWeeklyExhausted?Lang.T("Развёрнуто"):Lang.T("Свёрнуто"));
            return button;
        }
        void Footnote(Panel body){
            var bottom=Put(body,GridOf(-1,0));bottom.Margin=M(0,16,0,4);
            Put(bottom,Text(Lang.T("При смене профиля Codex перезапустится."),12.5,muted));
            if(O.Hotkeys){
                var shortcut=Put(bottom,Row(),1);
                bool ordered=O.Order!=ProfileOrder.Manual||S.Profiles.Exists(p=>p.Pinned);
                Put(shortcut,Text(ordered?Lang.T("По ручному порядку"):Lang.T("Смена профиля"),12,muted)).Margin=M(0,0,8);
                var key=Put(shortcut,Box(Text(O.Keys+" + 1–9",11.5,ink,true),Brushes.Transparent,4,0,edge));
                key.Padding=new Thickness(7,2,7,2);
            }
        }
    }
}
