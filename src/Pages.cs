using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using Forms=System.Windows.Forms;
namespace Orbit {
    sealed partial class Shell {
        Brush ScoreColor(int remaining){return remaining<0?muted:remaining<O.Low?bad:remaining<O.High?warn:good;}
        static string Pct(int left){return left<0?"—":left+"%";}
        string Desc(Profile p){
            return (p.Plan==""?"ChatGPT":p.Plan.ToUpperInvariant())+
              (p.Expiry()==""?"":Lang.T("  ·  до ")+Lang.Expiry(p.Expiry()))+
              (p.Credits<0?"":Lang.T("  ·  сбросов ")+p.Credits);
        }
        string Info(Profile p){
            var problem=ProfileDisplay.Status(p);
            return p.Name+"\n"+Desc(p)+Lang.T("\n5 часов    ")+ProfileDisplay.ReadingText(p,true)+"    "+J.Date(p.FiveAt)+Lang.T("\n7 дней     ")+ProfileDisplay.ReadingText(p,false)+"    "+J.Date(p.WeekAt)+
                Lang.T("\nОбновлено    ")+J.Date(p.Checked)+(p.CreditAt>0?Lang.T("\nСброс доступен до ")+J.Date(p.CreditAt):"")+
                (problem==""?"":"\n"+problem+"\n"+ProfileDisplay.Guidance(p))+
                "\n"+ProfileDisplay.AuthLabel(p)+"    "+Stamp(p.DiagnosticAt)+"\n"+ProfileDisplay.ModelLabel(p)+"    "+Stamp(p.ModelAt);
        }
        void Profiles(Panel body){
            int count=S.Profiles.Count;
            weeklyToggle=null;
            weeklyExhaustedCount=0;
            if(count==0)showWeeklyExhausted=false;
            var banner=ShopLink();
            var commands=PageTitle(body,Lang.T("Профили Codex"),banner);
            var active=S.Find(S.Active);
            // The portrait spans the title and the card. Keep notices below both.
            if(Evolved && count>0)ProfileSummary(body,active,ProfileDisplay.Suggest(S));
            if(switchMessage!=""){
                var line=GridOf(-1,0);
                var prompt=Put(line,Text(switchMessage,13.5,ink,true));
                prompt.TextWrapping=TextWrapping.Wrap;prompt.Margin=M(0,0,14);
                if(!switchPending)Put(line,Btn(Lang.T("Закрыть"),()=>{switchMessage="";Draw();},3,"",30),1);
                var notice=Put(body,Box(line,Mix(bg,accent,.075),6,12,accent));notice.BorderThickness=M(3);notice.Margin=M(0,0,0,14);
            }
            if(count>0 && !other){
                var refresh=Put(commands,Btn("",()=>RefreshAll(false),0,"",38,Lang.T("Обновить все лимиты  ·  F5")));
                refresh.Content=Art.Refresh(ink);refresh.Margin=M(0,0,9);
                if(active==null && !Evolved)Put(commands,Btn(Lang.T("Сохранить текущий"),SaveCurrent,0,"",38)).Margin=M(0,0,9);
                var add=Put(commands,Btn(Lang.T("Добавить"),NewLogin,1,"\uE710",38));
                if(Evolved && banner!=null)FitProfileCommands(commands,add);
            }
            if(other){
                var row=GridOf(-1,0);
                var txt=Put(row,Text(Lang.T("Чтобы управлять входами, закройте другой переключатель через трей."),13,ink));
                txt.TextWrapping=TextWrapping.Wrap;txt.Margin=M(0,0,12);
                Put(row,Btn(Lang.T("Проверить"),()=>{other=Windows.Other();Keys();if(!other && S.Profiles.Count>0){db.Recover();db.Sync(false);db.Save();}status="";Draw();},0,"",31),1);
                var notice=Put(body,Box(row,Mix(bg,accent,.064),5,10,accent));notice.BorderThickness=M(3);notice.Margin=M(0,0,0,14);
            }
            if(count==0){if(!other)Empty(body);return;}
            if(!Evolved)ProfileSummary(body,active,ProfileDisplay.Suggest(S));
            ListHead(body,count);
            var positions=S.Profiles.Select((p,i)=>new {p,i}).ToDictionary(x=>x.p,x=>x.i+1);
            var groups=ProfileDisplay.Ordered(S).ToLookup(ProfileDisplay.WeeklyExhausted);
            weeklyExhaustedCount=groups[true].Count();
            foreach(var p in groups[false])ProfileRow(body,p,p==active,positions[p]);
            if(weeklyExhaustedCount==0)showWeeklyExhausted=false;
            else {
                weeklyToggle=Put(body,WeeklyExhaustedToggle(weeklyExhaustedCount));
                if(showWeeklyExhausted)
                    foreach(var p in groups[true])ProfileRow(body,p,p==active,positions[p]);
            }
            if(!Evolved && !O.Dense && count>1 && !other)Footnote(body);
        }
        void Empty(Panel body){
            Rule(body);
            var empty=Put(body,new StackPanel{Margin=M(0,74,0,76),HorizontalAlignment=HorizontalAlignment.Center});
            Put(empty,Heavy(Lang.T("Добавьте первый профиль"),26)).HorizontalAlignment=HorizontalAlignment.Center;
            var caption=Put(empty,Text(Lang.T("Сохраните текущий вход в Codex или выберите аккаунт в браузере."),14,muted));
            caption.HorizontalAlignment=HorizontalAlignment.Center;caption.Margin=M(0,7,0,22);
            var buttons=Put(empty,Row());buttons.HorizontalAlignment=HorizontalAlignment.Center;
            Put(buttons,Btn(Lang.T("Сохранить текущий"),SaveCurrent,1,"",39)).Margin=M(0,0,10);
            Put(buttons,Btn(Lang.T("Войти в браузере"),NewLogin,0,"",39));
            if(!db.Demo){
                var guide=Put(empty,Btn(Lang.T("Посмотреть демо"),()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--demo"){UseShellExecute=false}),3,"",33));
                guide.HorizontalAlignment=HorizontalAlignment.Center;guide.Margin=M(0,14);
            }
            Rule(body);
        }

        TextBox Input(Panel panel,string title,string value,int max){
            Put(panel,Text(title,12,muted,true)).Margin=M(0,10,0,4);
            var t=Put(panel,new TextBox{Text=value,FontSize=14,FontFamily=BodyFace,Padding=new Thickness(10,6,10,6),MaxLength=max,Foreground=ink,CaretBrush=accent,Background=bg,BorderBrush=edge,BorderThickness=new Thickness(1)});
            return t;
        }
        void Edit(Profile p){
            if(busy)return;
            var w=new Window{Title=Lang.T("Профиль · ")+Art.Product,Width=474,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Owner=this,ResizeMode=ResizeMode.NoResize,Background=surface,Foreground=ink,ShowInTaskbar=false,FontFamily=FontFamily};
            w.Content=EditPanel(w,p);w.ShowDialog();
        }
        void ChangeProfile(Profile p,Action edit,Action undo){
            if(busy || !S.Profiles.Contains(p))throw new Notice(Lang.T("Профиль больше не доступен."));
            edit();
            try{db.Save();}catch{undo();throw;}
        }
        void RemoveProfile(Profile p){
            if(p.Id==S.Active || S.PendingNew!="")throw new Notice(Lang.T("Профиль больше не доступен."));
            int position=S.Profiles.IndexOf(p);
            string previous=S.Previous;
            ChangeProfile(p,delegate{
                S.Profiles.RemoveAt(position);
                if(S.Previous==p.Id)S.Previous="";
            },delegate{S.Profiles.Insert(position,p);S.Previous=previous;});
        }
        FrameworkElement EditPanel(Window w,Profile p){
            var panel=new StackPanel{Margin=new Thickness(24),Background=surface};
            var title=Put(panel,GridOf(0,-1,0));Put(title,Initial(p,p.Id==S.Active)).Margin=M(0,0,12);
            var heading=Put(title,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,10)},1);
            Put(heading,Heavy(p.Name,20)).ToolTip=p.Name;
            if(!O.HideMail&&p.Mail!="")Put(heading,Text(p.Mail,13,muted));
            if(!other)Put(title,Btn(Lang.T("Обновить"),()=>{w.Close();RefreshAll(false,p);},0,"",34),2);
            Put(panel,new Border{Background=edge,Height=1,Margin=M(0,16)});
            var diagnostics=Put(panel,GridOf(-1,0));
            var labels=Put(diagnostics,new StackPanel());
            Put(labels,Text(ProfileDisplay.AuthLabel(p),13,ProfileDisplay.DiagnosticLevel(p)==2?bad:ink,true));
            Put(labels,Text(ProfileDisplay.ModelLabel(p),12,muted)).ToolTip=Info(p);
            Put(diagnostics,Btn(Lang.T("Диагностика"),()=>{w.Close();OpenHealth(p);},0,"",32),1);
            Put(panel,Text(Desc(p),13,muted)).Margin=M(0,11);
            Put(panel,Text(Lang.T("Данные на ")+J.Date(p.Checked)+(p.CreditAt>0?Lang.T("   ·   Ближайший сброс до ")+J.Date(p.CreditAt):""),12,muted));
            var name=Input(panel,Lang.T("Название"),p.Name,42);var note=Input(panel,Lang.T("Заметка"),p.Note,100);
            var date=Input(panel,Lang.T("Подписка до, ДД.ММ.ГГГГ  ·  пусто — из данных входа"),p.ManualDate,10);
            var color=Input(panel,Lang.T("Цвет аватара вне активного профиля · #RRGGBB"),p.Color,7);
            var error=Put(panel,Text("",13,bad));
            error.Visibility=Visibility.Collapsed;error.TextWrapping=TextWrapping.Wrap;error.Margin=M(0,12);
            Action<Action> submit=save=>{
                try{save();}
                catch(Exception e){error.Text=J.Safe(e);error.Visibility=Visibility.Visible;return;}
                w.Close();RedrawInPlace();
            };
            var sort=Put(panel,GridOf(0,0,-1,0));sort.Margin=M(0,16,0,18);
            int pos=S.Profiles.IndexOf(p);
            Action<int> move=delta=>submit(delegate{
                int at=S.Profiles.IndexOf(p),to=at+delta;
                if(at<0 || to<0 || to>=S.Profiles.Count)return;
                var sibling=S.Profiles[to];
                ChangeProfile(p,delegate{S.Profiles[at]=sibling;S.Profiles[to]=p;},
                    delegate{S.Profiles[at]=p;S.Profiles[to]=sibling;});
            });
            if(S.Profiles.Count>1 && O.Order==ProfileOrder.Manual){
                Put(sort,Btn(Lang.T("Выше"),()=>move(-1),0,"",32)).IsEnabled=pos>0;
                var down=Put(sort,Btn(Lang.T("Ниже"),()=>move(1),0,"",32),1);down.IsEnabled=pos<S.Profiles.Count-1;down.Margin=M(8);
            }
            var del=Put(sort,Btn(Lang.T("Удалить"),()=>{
                if(MessageBox.Show(w,Lang.T("Удалить профиль «")+p.Name+Lang.T("» из локального хранилища? Вход в Codex не изменится."),Art.Product,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes){
                    submit(()=>RemoveProfile(p));
                }
            },4,"",32),3);del.IsEnabled=p.Id!=S.Active && S.PendingNew=="";
            var end=Put(panel,Row());end.HorizontalAlignment=HorizontalAlignment.Right;
            Put(end,Btn(Lang.T("Отмена"),w.Close,3)).Margin=M(0,0,8);
            var ok=Put(end,Btn(Lang.T("Сохранить"),()=>{
                DateTime dt;
                if(name.Text.Trim()==""||color.Text!=""&&!Valid(color.Text)||date.Text!=""&&!DateTime.TryParseExact(date.Text,"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt)){
                    MessageBox.Show(w,Lang.T("Проверьте название, дату и цвет."),Art.Product);return;
                }
                submit(delegate{
                    string oldName=p.Name,oldNote=p.Note,oldColor=p.Color,oldDate=p.ManualDate;
                    bool warned=p.DateWarned;
                    ChangeProfile(p,delegate{
                        p.Name=name.Text.Trim();p.Note=note.Text;p.Color=color.Text;p.ManualDate=date.Text;
                        if(p.ManualDate!=oldDate)p.DateWarned=false;
                    },delegate{
                        p.Name=oldName;p.Note=oldNote;p.Color=oldColor;p.ManualDate=oldDate;p.DateWarned=warned;
                    });
                });
            },1));ok.IsDefault=true;
            return panel;
        }

        Grid Setting(Panel body,string title,string note){
            var g=GridOf(-1,0);var col=Put(g,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,14)});
            Put(col,Text(title,15,ink,true)).FontWeight=FontWeights.Bold;
            if(note!=""){var d=Put(col,Text(note,12.5,muted));d.Margin=M(0,3);d.TextWrapping=TextWrapping.Wrap;}
            var b=Put(body,Box(g,Brushes.Transparent,0,0,edge));b.Padding=new Thickness(0,13,0,13);b.BorderThickness=M(0,0,0,1);return g;
        }
        void Toggle(Panel b,string label,string note,bool value,Action<bool> set,bool keys=false,string confirm=""){
            var row=Setting(b,label,note);
            var knob=new Ellipse{Width=15,Height=15,Fill=Brushes.White,HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left};
            var btn=Btn("",delegate{
                if(!value && confirm!="" && !Ask(confirm))return;
                ChangeSettings(()=>set(!value),keys);
            },3,"",32,label);
            System.Windows.Automation.AutomationProperties.SetItemStatus(btn,value?Lang.T("Включено"):Lang.T("Выключено"));
            btn.Padding=new Thickness(0);btn.Content=Box(knob,value?accent:Mix(bg,ink,.29),15,4);btn.Width=45;
            ((FrameworkElement)btn.Content).Width=42;Put(row,btn,1);
        }
        void Choice(Panel b,string label,string note,string[] values,int chosen,Action<int> set,bool keys=false){
            var row=Setting(b,label,note);var items=Put(row,Row(),1);
            for(int i=0;i<values.Length;i++){int j=i;var btn=Put(items,Btn(values[i],()=>ChangeSettings(()=>set(j),keys),i==chosen?2:3,"",32));btn.Padding=new Thickness(10,0,10,0);
                System.Windows.Automation.AutomationProperties.SetItemStatus(btn,i==chosen?Lang.T("Выбрано"):"");}
        }
        void Range(Panel b,string label,string note,int min,int max,int value,Action<int> set,string unit="",int step=1){
            var g=Setting(b,label,note);var line=Put(g,Row(),1);
            var slider=Put(line,new Slider{Width=172,Minimum=min,Maximum=max,TickFrequency=step,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Value=value,VerticalAlignment=VerticalAlignment.Center});
            var val=Put(line,Text(value+unit,13,accent,true));val.Width=64;val.TextAlignment=TextAlignment.Right;
            slider.ValueChanged+=delegate{val.Text=((int)slider.Value)+unit;};
            Action save=()=>{if((int)slider.Value==value)return;ChangeSettings(()=>set((int)slider.Value));};
            slider.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate{Dispatcher.BeginInvoke(new Action(()=>RunSafe(save)));}),true);
            slider.KeyUp+=delegate{RunSafe(save);};
        }
        void Appearance(Panel body){
            var header=PageTitle(body,Lang.T("Оформление"));
            Put(header,Btn(Lang.T("По умолчанию"),()=>ChangeSettings(delegate{
                if(BranchChosen)O.ProgressStyle=false;
                ApplyPalette(new SavedPalette());O.OtherPalette=null;O.Dense=false;O.AutoHeight=true;O.OffsetX=O.OffsetY=O.Mode=0;O.Scale=100;O.Opacity=96;O.Position=1;
            }),0,""));
            if(Evolved){
                body=OptionsFrame(body);
                Put(body,Heavy(Lang.T("Цветовой профиль"),22)).Margin=M(0,0,0,12);
            }
            var themes=Put(body,GridOf(-1,-1,-1,-1,-1,-1,-1));themes.Margin=M(0,0,0,10);
            for(int i=0;i<sets.Length;i++){
                int k=i==0?0:i==1?6:i-1;var set=sets[k];var group=new StackPanel();
                var preview=Put(group,Row());preview.HorizontalAlignment=HorizontalAlignment.Center;
                foreach(int n in new[]{3,6,5}){
                    Put(preview,new Ellipse{Width=17,Height=17,Fill=B(set[n]),Margin=M(3,0,3)});
                }
                var t=Put(group,Heavy(Lang.T(set[0]),14,B(set[3])));t.HorizontalAlignment=HorizontalAlignment.Center;t.Margin=M(0,7);
                var bt=Put(themes,Btn(Lang.T(set[0]),()=>ChoosePalette(new SavedPalette{Index=k}),0,"",81),i);
                bt.Background=B(set[2]);bt.Content=group;bt.Padding=new Thickness(2);
                bool selected=!Evolved && k==SelectedStyle;
                bt.BorderThickness=new Thickness(selected?2:1);bt.BorderBrush=selected?accent:B(set[5]);bt.Margin=M(0,0,i+1<sets.Length?8:0);
                if(Evolved)bt.ToolTip=Lang.T("Обычное оформление")+" · "+Lang.T(set[0]);
            }
            if(BranchChosen)Put(body,ProgressControl(false)).Margin=M(0,2,0,4);
            var custom=Setting(body,Lang.T("Свои цвета"),Lang.T("Выберите элемент, чтобы открыть палитру Windows."));
            var colors=Put(custom,Row(),1);
            string[] fields={Lang.T("Акцент"),Lang.T("Фон"),Lang.T("Панели"),Lang.T("Текст")};
            var regular=sets[SelectedStyle];
            Brush[] brushes={B(Valid(O.Accent)?O.Accent:regular[6]),B(Valid(O.Background)?O.Background:regular[1]),
                B(Valid(O.Surface)?O.Surface:regular[2]),B(Valid(O.Ink)?O.Ink:regular[3])};
            for(int i=0;i<fields.Length;i++){
                int k=i;
                var edit=Put(colors,Btn(fields[i],()=>{
                    using(var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(Hex(brushes[k]))}){
                        if(dlg.ShowDialog()!=Forms.DialogResult.OK)return;
                        var s=String.Format("#{0:X2}{1:X2}{2:X2}",dlg.Color.R,dlg.Color.G,dlg.Color.B);
                        var f=B(s);
                        if(k!=0){
                            var c1=k==3?f:brushes[3];var c2=k==2?f:brushes[2];var c3=k==1?f:brushes[1];
                            if(Ratio(c1,c2)<3.5 || Ratio(c1,c3)<3.5){
                                throw new Notice(Lang.T("Слишком низкий контраст текста. Выберите другой цвет."));
                            }
                        }
                        ChangeSettings(delegate{
                            if(BranchChosen)O.ProgressStyle=false;
                            if(k==0)O.Accent=s;
                            if(k==1)O.Background=s;
                            if(k==2)O.Surface=s;
                            if(k==3)O.Ink=s;
                        });
                    }
                },0,"",32,Hex(brushes[k])));
                var r=(StackPanel)edit.Content;r.Children.Insert(0,new Ellipse{Width=13,Height=13,Fill=brushes[k],Stroke=muted,StrokeThickness=.6,Margin=M(0,0,6)});edit.Margin=M(5);
            }
            Toggle(body,Lang.T("Высота по числу профилей"),Lang.T("Подстраивать окно под список. Длинные списки остаются с прокруткой."),O.AutoHeight,x=>O.AutoHeight=x);
            Toggle(body,Lang.T("Компактные строки"),Lang.T("Скрыть адреса и уменьшить высоту строк профилей."),O.Dense,x=>O.Dense=x);
            Section(body,Lang.T("Панель поверх Codex"));
            var previewRow=GridOf(0,-1);
            Put(previewRow,Text(Lang.T("Пример"),12,muted,true)).Margin=M(0,0,16);
            var panelDemo=Put(previewRow,PanelView(O.Mode==2,true),1);
            panelDemo.HorizontalAlignment=O.Position==0?HorizontalAlignment.Left:O.Position==1?HorizontalAlignment.Center:HorizontalAlignment.Right;
            var previewBox=Put(body,Box(previewRow,Mix(bg,ink,.05),8,14));previewBox.Margin=M(0,0,0,8);
            Toggle(body,Lang.T("Показывать панель"),Lang.T("В верхней строке активного окна Codex. Удерживайте Alt и тяните влево или вправо."),O.Overlay,x=>O.Overlay=x);
            Choice(body,Lang.T("Вид панели"),"",new[]{Lang.T("Авто"),Lang.T("Кнопки"),Lang.T("Список")},O.Mode,x=>O.Mode=x);
            Choice(body,Lang.T("Расположение"),Lang.T("Сбрасывает ручное смещение."),new[]{Lang.T("Слева"),Lang.T("По центру"),Lang.T("Справа")},O.Position,x=>{O.Position=x;O.OffsetX=O.OffsetY=0;});
            Range(body,Lang.T("Масштаб панели"),Lang.T("Меняет размер текста и значков. Высота панели фиксирована."),75,145,O.Scale,x=>O.Scale=x,"%",5);
            Range(body,Lang.T("Непрозрачность"),"",55,100,O.Opacity,x=>O.Opacity=x,"%",1);
        }
        static double Ratio(Brush x,Brush y){return (Math.Max(Light(x),Light(y))+.05)/(Math.Min(Light(x),Light(y))+.05);}
        void UpdateCaption(){
            Title=Art.Product+(db.Demo?Lang.T(" · Демонстрация"):Lang.T(" · Профили Codex"));
        }
        void SetLanguage(string code){
            if(busy || (code!="en" && code!="ru") || (code=="ru")==Lang.Russian)return;
            string prior=O.Language;
            O.Language=code;
            try{db.Save();}catch{O.Language=prior;throw;}
            Lang.Apply(O);
            UpdateCaption();
            status="";scroll=view==null?0:view.VerticalOffset;
            if(ready)Keys();
            Draw();
        }
        void LanguageSetting(Panel body){
            var group=Setting(body,Lang.T("Язык"),"");
            System.Windows.Automation.AutomationProperties.SetName(group,Lang.T("Язык интерфейса"));
            var options=Put(group,Row(),1);
            foreach(var code in new[]{"en","ru"}){
                bool selected=(code=="ru")==Lang.Russian;
                string text=code=="ru"?"Русский":"English";
                var button=Put(options,Btn(text,()=>SetLanguage(code),selected?2:3,"",32));
                button.Padding=new Thickness(14,0,14,0);
                button.Margin=M(3);
                System.Windows.Automation.AutomationProperties.SetItemStatus(button,selected?Lang.T("Выбрано"):"");
            }
        }
        string SettingsHealth(){
            var profile=S.Find(S.Active)??S.Profiles.FirstOrDefault();
            return profile==null?"":profile.Name+"  ·  "+ProfileDisplay.AuthLabel(profile)+"  ·  "+ProfileDisplay.ModelLabel(profile);
        }
        void Preferences(Panel body){
            if(managingDirectory){DrawDirectory(body);return;}
            PageTitle(body,Lang.T("Настройки"));
            if(Evolved)body=OptionsFrame(body);
            Rule(body);
            LanguageSetting(body);
            var inspected=S.Find(S.Active)??S.Profiles.FirstOrDefault();
            if(inspected!=null){
                var health=Setting(body,Lang.T("Диагностика"),SettingsHealth());
                Put(health,Btn(Lang.T("Открыть журнал"),()=>OpenHealth(inspected)),1);
            }
            Section(body,Lang.T("Управление"));
            Toggle(body,Lang.T("Анимация персонажа"),Lang.T("Анимировать персонажа и эффекты оформления на всех вкладках."),O.AnimateCharacter,x=>O.AnimateCharacter=x);
            Toggle(body,Lang.T("Глобальные клавиши"),Lang.T("Цифры 1–9 переключают аккаунт. Клавиша C скрывает или показывает панель."),O.Hotkeys,x=>O.Hotkeys=x,true);
            string[] keys={"Ctrl + Alt","Ctrl + Shift","Alt + Shift"};
            Choice(body,Lang.T("Сочетание клавиш"),Lang.T("Цифры соответствуют ручному порядку. Сортировка и закрепление их не меняют."),keys,Array.IndexOf(keys,O.Keys),x=>O.Keys=keys[x],true);
            Toggle(body,Lang.T("Переключать без подтверждения"),Lang.T("Сначала закрыть Codex, затем проверить профиль. Завершите задачи перед сменой."),O.Fast,x=>O.Fast=x,
                confirm:Lang.T("Разрешить перезапуск Codex без подтверждения? Это может прервать задачу."));
            Toggle(body,Lang.T("Скрывать почту"),Lang.T("В списке останутся названия профилей. Задайте их в меню «···»."),O.HideMail,x=>O.HideMail=x);
            Toggle(body,Lang.T("Сворачивать в трей при закрытии"),Lang.T("Для полного завершения используйте кнопку «Выйти»."),O.Minimize,x=>O.Minimize=x);
            Toggle(body,Lang.T("Запускать вместе с Windows"),Lang.T("Приложение запустится свёрнутым в трей."),O.StartAtLogin,x=>O.StartAtLogin=x);
            Section(body,Lang.T("Лимиты и подписка"));
            Toggle(body,Lang.T("Обновлять в фоне"),O.AutoPoll?String.Format(Lang.T("Каждые {0} мин, даже в трее. F5 — проверить все профили."),UsageUpdates.Minutes(O.Poll)):Lang.T("Автообновление выключено. F5 — проверить все."),O.AutoPoll,x=>O.AutoPoll=x);
            int[] polls={2,5,10,15};Choice(body,Lang.T("Период опроса"),Lang.T("В минутах"),new[]{"2","5","10","15"},Array.IndexOf(polls,UsageUpdates.Minutes(O.Poll)),x=>O.Poll=polls[x]);
            Choice(body,Lang.T("Индикатор в трее"),Lang.T("Остаток активного профиля"),new[]{Lang.T("Минимум"),Lang.T("5 часов"),Lang.T("7 дней"),Lang.T("Значок")},O.Tray,x=>O.Tray=x);
            Toggle(body,Lang.T("Уведомления Windows"),Lang.T("При низком остатке и за три дня до даты подписки."),O.Notify,x=>O.Notify=x);
            Range(body,Lang.T("Низкий остаток"),Lang.T("Красный индикатор ниже порога"),1,Math.Min(55,O.High-1),O.Low,x=>O.Low=x,"%");
            Range(body,Lang.T("Высокий остаток"),Lang.T("Зелёный индикатор от порога"),O.Low+1,100,O.High,x=>O.High=x,"%");
            Toggle(body,Lang.T("Использовать истекающие сбросы"),Lang.T("Только при ручном обновлении за 10 минут до истечения. Действие необратимо."),O.AutoCredit,x=>O.AutoCredit=x,
                confirm:Lang.T("Разрешить расходовать сбросы при ручном обновлении лимитов за последние 10 минут срока? F5 затронет все профили. Покупки не выполняются."));
            Section(body,Lang.T("Хранение"));
            DirectorySetting(body);
            if(!other && S.Find(S.Active)!=null){
                var current=Setting(body,Lang.T("Текущий вход в Codex"),Lang.T("После ручной смены аккаунта в Codex сохраните новый вход здесь."));
                Put(current,Btn(Lang.T("Сохранить текущий"),SaveCurrent),1);
            }
            var storage=Setting(body,Lang.T("Локальные данные"),Lang.T("Профили и настройки защищены Windows DPAPI. Сессии и история проектов остаются в Codex."));
            Put(storage,Btn(Lang.T("Проверить CLI"),()=>{status=db.Demo?Lang.T("Демонстрация не запускает CLI."):System.IO.File.Exists(Windows.Cli())?Lang.T("Подпись OpenAI проверена. Codex CLI найден."):Lang.T("CLI не найден");Draw();},0,""),1);
        }
    }
}
