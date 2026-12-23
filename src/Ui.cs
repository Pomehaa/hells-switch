using System;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Reflection;
using Path=System.IO.Path;
using Forms=System.Windows.Forms;
[assembly:AssemblyTitle(Orbit.Art.Product+" • Codex profiles")]
[assembly:AssemblyProduct(Orbit.Art.Product)]
[assembly:AssemblyVersion("1.9.8.2")]
namespace Orbit {
    public sealed class ScrollTrack:System.Windows.Controls.Primitives.Track {
        public ScrollTrack(){
            var shape=new FrameworkElementFactory(typeof(Border));
            shape.SetValue(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(128,142,133,126)));
            shape.SetValue(Border.CornerRadiusProperty,new CornerRadius(3));
            shape.SetValue(Border.MarginProperty,new Thickness(2,3,3,3));
            Thumb=new System.Windows.Controls.Primitives.Thumb{Template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)){VisualTree=shape}};
        }
    }
    static class Start {
        public static void Mock(Store db) {
            db.S.Profiles.Add(new Profile{Id="1",Name=Lang.T("Основной"),Mail="alex@example.com",Plan="Pro",Five=73,Week=54,FiveAt=J.Now+7800,WeekAt=J.Now+194400,Checked=J.Now,Credits=2,Until="30.01.2027",Note=Lang.T("Разработка")});
            db.S.Profiles.Add(new Profile{Id="2",Name=Lang.T("Студия"),Mail="studio@example.com",Plan="Plus",Five=92,Week=86,FiveAt=J.Now+13300,WeekAt=J.Now+406800,Checked=J.Now,Credits=1,Until="15.01.2027",Color="#BAA6FF"});
            db.S.Profiles.Add(new Profile{Id="3",Name=Lang.T("Личный"),Mail="home@example.com",Plan="Plus",Five=48,Week=12,FiveAt=J.Now+3000,WeekAt=J.Now+51000,Checked=J.Now,Credits=0,Color="#FFB780"});
            db.S.Active="1";db.S.Previous="2";
        }
        [STAThread] public static void Main(string[] args){
            bool demo=args.Contains("--demo"),unique;
            if(!demo){
                try {
                    if(new DriveInfo(Path.GetPathRoot(Windows.Local)).AvailableFreeSpace<8L*1024*1024 ||
                       new DriveInfo(Path.GetPathRoot(Windows.Home())).AvailableFreeSpace<8L*1024*1024){
                        if(args.Contains("--tray"))return;
                        if(MessageBox.Show(Lang.T("На диске недостаточно места для файлов входа и резервной копии. Освободите место и перезапустите приложение.\n\nОткрыть демо с вымышленными профилями?"),Art.Product,MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
                        demo=true;
                    }
                }catch(Exception e){MessageBox.Show(J.Safe(e),Art.Product);return;}
            }
            using(var gate=new Mutex(true,@"Local\OrbitProfilesV1"+(demo?"Demo":""),out unique)){
                if(!unique){
                    if(!args.Contains("--tray")&&!SingleInstance.Reopen(demo))
                        MessageBox.Show(Lang.T("Окно предыдущей версии недоступно. В меню значка Hell’S Switch в трее выберите «Выйти», затем откройте приложение снова."),Art.Product);
                    return;
                }
                try{
                    using(var activation=new SingleInstance(demo)){
                    var app=new Application();
                    var db=new Store(Path.Combine(Windows.Local,"OrbitCodex"),demo?Path.GetTempPath():Windows.Home(),demo);
                    Lang.Apply(db.S.Options);
                    if(demo)Mock(db);
                    else new Operations(db).ClearSessions();
                    var shell=new Shell(db);
                    app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                    app.MainWindow=shell;
                    bool inTray=args.Contains("--tray") && !demo;
                    app.Startup+=delegate{
                        shell.PrepareWindow();
                        activation.Listen(shell);
                        if(!inTray)shell.Show();
                    };
                    // Run(window) implicitly shows it. A tray start must never present an empty frame.
                    app.Run();
                    }
                }catch(Exception e){MessageBox.Show(J.Safe(e),Art.Product,MessageBoxButton.OK,MessageBoxImage.Warning);}
                finally{gate.ReleaseMutex();}
            }
        }
    }
    sealed partial class Shell:Window {
        static readonly Version appVersion=typeof(Shell).Assembly.GetName().Version;
        static readonly string versionLabel="v"+appVersion.ToString(appVersion.Revision>0?4:3);
        Store db;Operations ops;State S{get{return db.S;}} Settings O{get{return S.Options;}}
        public int Page;
        bool busy,exit,other,ready;
        TextBlock footerText;
        Action afterRead;
        DateTime actionDeadline;
        CancellationTokenSource pending;
        string status="",conflicts="";
        string switchMessage="";
        bool switchPending;
        bool showWeeklyExhausted;
        int weeklyExhaustedCount;
        Button weeklyToggle;
        void SwitchStage(string step,CancellationToken token){
            Dispatcher.BeginInvoke(new Action(delegate{
                if(!switchPending || pending==null || pending.Token!=token || token.IsCancellationRequested)return;
                string message=(step==SwitchWait.Tray || step==SwitchWait.Cli)?Lang.T(step):"";
                status=message==""?Lang.T(step):Lang.T("Ожидаю выхода из Codex. Esc — отменить.");
                if(footerText!=null){footerText.Text=status;footerText.ToolTip=status;}
                if(switchMessage==message)return;
                switchMessage=message;
                if(message!=""){
                    if(!IsVisible || WindowState==WindowState.Minimized)Balloon(message);
                    ShowMain();Page=0;scroll=0;
                }
                Draw();
            }));
        }
        double scroll;
        ScrollViewer view;
        Brush bg,surface,raised,ink,muted,edge,accent,onAccent,shade,good,warn,bad;
        static readonly string[][] sets={
            new[]{"Hell’s Seller","#FCFAF6","#FFFDF9","#241F20","#6B6563","#DFDCD5","#D9341D"},
            new[]{"Черника","#131323","#1E1F35","#F3F4FF","#B5B8D5","#353958","#B6ACFF"},
            new[]{"Фарфор","#F4F5F7","#FFFFFF","#182337","#526178","#DCE1E9","#22634E"},
            new[]{"Кофе","#201B1A","#2D2523","#FBF2ED","#C7B5AA","#473C37","#FFB687"},
            new[]{"Океан","#0B1720","#122432","#F0F7FE","#9EB9CE","#2C4355","#75CFFF"},
            new[]{"Графит","#111317","#1A1D23","#F1F4F7","#A2B0C1","#30353E","#A4EDC5"},
            new[]{"Ночь","#0D0D0F","#201E22","#FAF8F5","#B3AFB3","#343135","#FF664B"}
        };
        static Brush B(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
        static string Hex(Brush b){return "#"+((SolidColorBrush)b).Color.ToString().Substring(3);}
        static double Light(Brush b){var c=((SolidColorBrush)b).Color;return .2126*c.ScR+.7152*c.ScG+.0722*c.ScB;}
        static Brush Mix(Brush a,Brush b,double t){
            var x=((SolidColorBrush)a).Color;var y=((SolidColorBrush)b).Color;
            return new SolidColorBrush(Color.FromRgb((byte)(x.R+(y.R-x.R)*t),(byte)(x.G+(y.G-x.G)*t),(byte)(x.B+(y.B-x.B)*t)));
        }
        static Brush Contrast(Brush b){return B(Light(b)>.2?"#10161B":"#FFFFFF");}
        static bool Valid(string x){return x!=null && Regex.IsMatch(x,@"^#[0-9A-Fa-f]{6}$");}
        void Theme(){
            // Use one selected form for the entire layout, including the header and scenery.
            themeStage=SelectedThemeStage;
            if(Evolved){ApplyBranchPalette();Background=bg;return;}
            var set=sets[SelectedStyle];
            bg=B(Valid(O.Background)?O.Background:set[1]); surface=B(Valid(O.Surface)?O.Surface:set[2]);
            ink=B(Valid(O.Ink)?O.Ink:set[3]);accent=B(Valid(O.Accent)?O.Accent:set[6]);
            muted=O.Surface!=""||O.Ink!=""?Mix(surface,ink,.68):B(set[4]);
            edge=O.Surface!=""?Mix(surface,ink,.16):B(set[5]);
            bool day=Light(surface)>.35;
            raised=Mix(surface,ink,.07);shade=Mix(surface,accent,.13);onAccent=Contrast(accent);
            good=B(day?"#167354":"#71D9AA");warn=B(day?"#98600B":"#FFBF73");bad=B(day?"#B83C48":"#FF8B90");
            if(Hells && day){
                if(!Valid(O.Accent))onAccent=Brushes.White;
                shade=Mix(surface,accent,.09);raised=Mix(surface,ink,.065);
                good=B("#296A55");warn=B("#B9741C");bad=B("#E03B22");
            }
            Background=bg;
        }
        internal void PrepareWindow(){
            if(ready)return;
            ready=true;other=!db.Demo && Windows.Other();
            if(!db.Demo && !other && (S.Profiles.Count>0||S.PendingNew!=""))RunSafe(delegate{db.Recover();db.Sync(false);db.Save();});
            Setup();
            ObserveStartup();
            Draw();
        }
        public Shell(Store data){
            db=data;ops=new Operations(db);UpdateCaption();
            confirmRemoval=ConfirmRemoval;
            confirmNextPath=ConfirmNextPath;
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{
                CaptionHeight=0,CornerRadius=new CornerRadius(10),GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(6),UseAeroCaptionButtons=false});
            Width=Math.Min(1060,SystemParameters.WorkArea.Width);Height=Math.Min(740,SystemParameters.WorkArea.Height);
            MinWidth=830;MinHeight=475;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            FontFamily=BodyFace;UseLayoutRounding=true;
            IsVisibleChanged+=delegate{if(ready && IsVisible)ScheduleHeight();};
            StateChanged+=delegate{if(ready && WindowState==WindowState.Normal)ScheduleHeight();};
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            Loaded+=delegate{PrepareWindow();ScheduleHeight();};
            Closing+=delegate(object sender,CancelEventArgs e){
                if(polling){
                    e.Cancel=true;
                    if(!exit && O.Minimize && tray!=null){afterRead=null;Hide();}
                    else RunSafe(Close);
                    return;
                }
                if(busy){e.Cancel=true;if(pending!=null)pending.Cancel();return;}
                if(!exit && !db.Demo && O.Minimize && tray!=null){e.Cancel=true;Hide();return;}
                Cleanup();
            };
            // Let clicks and scrolling finish before starting a background read.
            PreviewMouseDown+=delegate{DeferUsageRead();};
            PreviewMouseWheel+=delegate{DeferUsageRead();};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                DeferUsageRead();
                if(e.Key==Key.Escape && busy && pending!=null){afterRead=null;pending.Cancel();}
                else if(e.Key==Key.Escape && managingDirectory){e.Handled=true;Go(2);}
                else if(e.Key==Key.F5){e.Handled=true;if(!NeedsSide)RunSafe(()=>RefreshAll(false));}
                else if(e.Key==Key.OemComma && Keyboard.Modifiers==ModifierKeys.Control)RunLocal(()=>Navigate(2));
            };
        }
        static Thickness M(double x,double y=0,double r=0,double b=0){return new Thickness(x,y,r,b);}
        static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
        static Grid GridOf(params double[] sizes) {
            var g=new Grid();foreach(double n in sizes) g.ColumnDefinitions.Add(new ColumnDefinition{Width=n==0?GridLength.Auto:n<0?new GridLength(-n,GridUnitType.Star):new GridLength(n)});return g;
        }
        static T Put<T>(Panel host,T obj,int c=0) where T:UIElement {Grid.SetColumn(obj,c);host.Children.Add(obj);return obj;}
        TextBlock Text(string s,double size=14,Brush color=null,bool bold=false){
            return new TextBlock{Text=s,FontSize=size,FontFamily=BodyFace,FontWeight=bold?FontWeights.Bold:FontWeights.Medium,
                Foreground=color??ink,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        TextBlock IconText(string glyph,Brush brush,double size=16){var t=Text(glyph,size,brush);t.FontFamily=new FontFamily("Segoe MDL2 Assets");return t;}
        Border Box(UIElement content,Brush fill,double radius=12,double padding=0,Brush stroke=null){
            return new Border{Child=content,Background=fill,CornerRadius=new CornerRadius(radius),Padding=new Thickness(padding),
            BorderBrush=stroke??Brushes.Transparent,BorderThickness=new Thickness(stroke==null?0:1)};
        }
        static ControlTemplate buttonTemplate,shopTemplate,panelTemplate,wideTemplate;
        static ControlTemplate ButtonStyle(bool shop=false,bool panel=false,bool wide=false){
            var cached=wide?wideTemplate:panel?panelTemplate:shop?shopTemplate:buttonTemplate;
            if(cached!=null)return cached;
            var t=new ControlTemplate(typeof(Button));var root=new FrameworkElementFactory(typeof(Border));root.Name="frame";
            root.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            root.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Button.BorderBrushProperty));
            root.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Button.BorderThicknessProperty));
            root.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
            root.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Button.PaddingProperty));
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,wide?HorizontalAlignment.Stretch:HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
            root.AppendChild(cp); t.VisualTree=root;
            foreach(var pair in new[]{new {Prop=Button.IsMouseOverProperty,On=true,Alpha=.78},new {Prop=Button.IsPressedProperty,On=true,Alpha=.58},new {Prop=Button.IsEnabledProperty,On=false,Alpha=.42}}){
                if(shop && pair.Prop==Button.IsMouseOverProperty)continue;
                var opacity=shop && pair.Prop==Button.IsPressedProperty?.9:pair.Alpha;
                if(panel && pair.Prop==Button.IsEnabledProperty)opacity=.74;
                var tr=new Trigger{Property=pair.Prop,Value=pair.On};tr.Setters.Add(new Setter(OpacityProperty,opacity,"frame"));t.Triggers.Add(tr);
            }
            if(wide)wideTemplate=t;else if(panel)panelTemplate=t;else if(shop)shopTemplate=t;else buttonTemplate=t;
            return t;
        }
        Button Btn(string label,Action action,int style=0,string glyph="",double h=36,string hint="",bool local=false){
            Brush fg=style==1?onAccent:style==2?(Evolved||Hells?PrintAccent:accent):style==4?bad:style==3?muted:ink;
            var r=Row();
            if(glyph!="")Put(r,IconText(glyph,fg,label==""?15:14)).Margin=M(0,0,label==""?0:8);
            if(label!="")Put(r,Text(label,13.5,fg,true));
            var btn=new Button{Template=ButtonStyle(),Height=h,MinWidth=h,Padding=new Thickness(label==""?8:14,0,label==""?8:14,0),
                Foreground=fg,Content=r,Background=style==1?accent:style==2?shade:style==3?Brushes.Transparent:raised,BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
            if(style==0 && h>=30){
                btn.Background=surface;btn.BorderBrush=Mix(surface,ink,.27);btn.BorderThickness=new Thickness(1);
            }
            if(hint!="")btn.ToolTip=hint;
            System.Windows.Automation.AutomationProperties.SetName(btn,label==""?hint:label);
            btn.Click+=delegate{if(local)RunLocal(action);else RunSafe(action);};
            return btn;
        }
        FrameworkElement Logo(double size) {
            return Art.Mark(size,!IsDark);
        }
        void Navigate(int page){
            if(pathDialogOpen)return;
            // A pending store action still follows the normal cancellation rules.
            if(afterRead!=null){RunSafe(()=>Go(page));return;}
            Go(page);
        }
        void Go(int page){
            if(busy && !polling)return;
            if(page==3 && NeedsSide)page=0;
            scroll=managingDirectory && page==2?settingsOffset:0;
            managingDirectory=false;
            characterPreview=0;
            if(!db.Demo)directory=new DirectoryEntry[0];
            Page=page;Draw();
        }
        void ChangeSettings(Action edit,bool bindings=false){
            if(busy)return;
            var before=O.Snapshot();
            try{
                edit();
                db.Save();
            }catch{S.Options=before;throw;}
            // External effects are applied only after the preference is durably saved.
            if(!db.Demo && before.StartAtLogin!=O.StartAtLogin){
                try{Windows.Startup(O.StartAtLogin);}
                catch{S.Options=before;db.Save();throw;}
            }
            if(before.AutoPoll!=O.AutoPoll || before.Poll!=O.Poll){
                usageUpdates.Resume();
                nextCheck=DateTime.UtcNow.AddSeconds(2);
            }
            if(bindings && ready)Keys();
            RedrawInPlace();
        }
        void RedrawInPlace(){
            scroll=view==null?0:view.VerticalOffset;Draw();
        }
        void RunSafe(Action a){
            if(pathDialogOpen)return;
            // Foreground input preempts a background read. Only run it once the store is released.
            if(polling){
                afterRead=a;
                actionDeadline=DateTime.UtcNow.AddSeconds(4);
                pending.Cancel();
                return;
            }
            RunLocal(a);
        }
        // Local view changes do not touch the store and must not cancel an in-flight poll.
        void RunLocal(Action a){
            try{a();}catch(Exception e){Report(J.Safe(e));}
        }
        bool ResumeInput(){
            var action=afterRead;afterRead=null;
            if(action==null)return false;
            if(DateTime.UtcNow>actionDeadline){status=Lang.T("Проверка прервана. Повторите действие.");return false;}
            var previousView=view;
            RunSafe(action);
            return view!=previousView || busy || exit || sortMenu!=null || !IsLoaded;
        }
        void Report(string text){
            status=text;
            if(ready){Draw();if(!IsVisible && text!="")Balloon(text);}
        }
        bool Ask(string text){
            return (IsVisible?MessageBox.Show(this,text,Art.Product,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No):
                MessageBox.Show(text,Art.Product,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No))==MessageBoxResult.Yes;
        }
        async void Work(string progress,Func<CancellationToken,string> task,bool quiet=false,bool switching=false,bool adding=false,Action done=null) {
            if(busy || db.Demo)return;
            long previousCheck=FullCheckAt(S.Find(S.Active));
            string activeBefore=S.Active,healthBefore=quiet?SettingsHealth():null;
            bool otherBefore=other;
            switchPending=switching;
            if(!quiet)switchMessage="";
            string prior=status;
            busy=true;polling=quiet;pending=new CancellationTokenSource();status=progress;
            if(view!=null)scroll=view.VerticalOffset;
            try {
                if(adding && O.Overlay && !other)loginPanel=new LoginPanel(this);
                if(!quiet)Draw();
                else if(footerText!=null){footerText.Text=progress;footerText.ToolTip=progress;}
                var result=await Task.Run(()=>task(pending.Token));
                status=result;
                if(switching){switchMessage="";ObserveStartup();}
                if(!IsVisible && !quiet)Balloon(result);
                Notices();
            } catch(Exception e){
                status=e is OperationCanceledException?"":J.Safe(e);
                if(switching){
                    switchMessage=status;
                    if(IsVisible && WindowState!=WindowState.Minimized){Page=0;scroll=0;}
                    else Balloon(status);
                }
                if(!IsVisible && !quiet && !switching)Balloon(status);
            }finally{
                if(pending.IsCancellationRequested && quiet){
                    if(afterRead==null)usageUpdates.Pause(J.Now,O.Poll);
                    else status=prior;
                }
                bool showResult=done!=null && !pending.IsCancellationRequested;
                if(view!=null)scroll=view.VerticalOffset;
                loginPanel=null;
                pending.Dispose();pending=null;busy=false;polling=false;switchPending=false;
                if(previousCheck!=FullCheckAt(S.Find(S.Active)))nextSignal=DateTime.UtcNow;
                if(pendingForm.HasValue)RunLocal(CommitForm);
                ApplyPendingTheme();
                nextCheck=DateTime.UtcNow.AddSeconds(quiet?2:4);
                other=Windows.Other();
                if(!quiet || !ResumeInput()){
                    // Keep the page, focus and scroll position when a poll only
                    // changes data outside this view. The profile list shows quotas.
                    bool keepPage=quiet && activeBefore==S.Active && otherBefore==other &&
                        ((Page==3 && updateCharacterXP!=null) ||
                         (themeStage==SelectedThemeStage && (Page==1 || (Page==2 && healthBefore==SettingsHealth()))));
                    if(keepPage && footerText!=null){
                        footerText.Text=FooterNote();footerText.ToolTip=footerText.Text;
                        RefreshHealthHint();
                        if(ready){UpdateExtras();ScheduleHeight();}
                        if(Page==3 && displayedXP!=S.Character.XP){
                            displayedXP=S.Character.XP;
                            updateCharacterXP();
                        }
                    }else Draw();
                }
                if(showResult && IsVisible && !exit)RunLocal(done);
            }
        }
        void SaveCurrent(){
            if(busy)return;
            if(NeedsSide){Go(0);return;}
            if(db.Demo){Report(Lang.T("Демонстрация работает только с вымышленными профилями."));return;}
            Windows.CheckOther();other=false;db.Space();
            db.Recover();
            if(db.Sync(true)=="")throw new Notice(Lang.T("Текущего входа нет. Нажмите «Добавить» и войдите в браузере."));
            db.Save();var p=S.Find(S.Active);
            Work(Lang.T("Обновляю данные сохранённого профиля…"),ct=>{ops.Refresh(p,ct,false);return Lang.T("Вход сохранён. Лимиты обновлены.");});
        }
        void NewLogin(){
            if(NeedsSide){Go(0);return;}
            if(db.Demo){var p=new Profile{Name=Lang.T("Новый профиль"),Id=Guid.NewGuid().ToString(),Mail="demo@example.com"};S.Profiles.Add(p);Draw();Edit(p);return;}
            Work(Lang.T("Завершите вход в браузере. Для отмены нажмите Esc."),ct=>{
                var p=ops.Add(ct);
                Dispatcher.BeginInvoke(new Action(()=>LoginReceived(ct)));
                ops.Refresh(p,ct,false);return Lang.T("Добавлен профиль «")+p.Name+Lang.T("». Текущий вход сохранён.");
            },adding:true);
        }
        void RefreshAll(bool quiet,Profile one=null){
#if FLOW_CHECKS
            Work("fixture refresh",ct=>testRefresh(one),quiet);
            return;
#else
            if(busy)return;
            if(db.Demo){foreach(var p in S.Profiles)p.Checked=J.Now;Report(Lang.T("В демонстрации данные вымышлены."));return;}
            if(S.Profiles.Count==0){if(!quiet)Report(Lang.T("Сначала сохраните текущий вход."));return;}
            Work(quiet?Lang.T("Обновляю лимиты в фоне…"):Lang.T("Получаю лимиты из Codex…"),ct=>{
                Windows.CheckOther();
                // Only an explicit manual refresh can use an enabled reset credit.
                return usageUpdates.Refresh(S,one,quiet,ct,p=>ops.Refresh(p,ct,!quiet));
            },quiet);
#endif
        }
        void Switch(Profile p){
            if(p==null || busy || p.Id==S.Active)return;
            if(db.Demo){S.Previous=S.Active;S.Active=p.Id;Draw();return;}
            Windows.CheckOther();
            if(!O.Fast && !Ask(Lang.T("Переключиться на «")+p.Name+Lang.T("»?\n\nCodex Desktop будет закрыт и открыт заново. Дождитесь завершения активных задач. Локальная история останется общей.")))return;
            Work(Lang.T(O.Fast?SwitchWait.Closing:"Проверяю профиль перед закрытием Codex…"),ct=>ExecuteSwitch(p,ct),false,true);
        }
        string ExecuteSwitch(Profile p,CancellationToken ct){
#if FLOW_CHECKS
            return testSwitch(p,ct);
#else
            return ops.Switch(p,ct,step=>SwitchStage(step,ct));
#endif
        }
        string FooterNote(){
            return status!=""?status:db.Demo?Lang.T("Демонстрация   ·   Данные вымышлены"):conflicts!=""?conflicts:Lang.T("Локальное хранилище   ·   Защита Windows DPAPI");
        }
        void MainTabs(Grid top){
            var nav=Row();
            Put(top,new Viewbox{Child=nav,StretchDirection=StretchDirection.DownOnly,Margin=M(8,0,8)},1);
            string[] labels={Lang.T("Профили"),Lang.T("Оформление"),Lang.T("Настройки"),Lang.T("Персонаж")};
            foreach(int i in new[]{0,3,1,2}){
                int page=i;
                var link=Btn(labels[i],()=>Navigate(page),3,"",43,local:true);link.Padding=new Thickness(1,0,1,0);
                var txt=Text(labels[i],Evolved?16:14.5,Page==i?ink:muted,true);
                if(Page==i)txt.FontWeight=FontWeights.ExtraBold;
                link.Content=txt;
                double gap=Evolved?15:12;
                var item=Put(nav,new Grid{Height=47,Margin=M(gap,0,gap)});
                Put(item,link);
                if(Page==i){var sign=Put(item,Art.Stroke(Evolved?branchText:accent));sign.Margin=M(0,0,0,5);sign.VerticalAlignment=VerticalAlignment.Bottom;}
            }
        }
        public void Draw(){
            if(!busy && observedProfile!=S.Active)ObserveStartup();
            showCharacter=null;updateCharacterXP=null;
            if(Page!=0){shopSchedule.Reset();weeklyWait.Reset();weeklyDisplay.Reset();}
            Theme();
            var root=new DockPanel{Background=bg};
            var top=GridOf(0,-1,0);top.Height=Evolved?62:64;top.Margin=new Thickness(34,0,21,0);top.Background=Brushes.Transparent;
            top.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left){if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();}};
            var logo=Put(top,Row());
            BrandLockup(logo);
            bool welcome=Page==0 && NeedsSide;
            if(!welcome)MainTabs(top);
            var sys=Put(top,Row(),2);
            if(welcome)WelcomeLanguages(sys);
            if(Page==1)Put(sys,Modes()).Margin=M(0,0,16);
            Put(sys,new Border{Width=1,Height=20,Background=edge,Margin=M(0,0,11)});
            Put(sys,Btn("",()=>WindowState=WindowState.Minimized,3,"\uE921",32,Lang.T("Свернуть")));
            Put(sys,Btn("",Maximize,3,"\uE922",32,Lang.T("Развернуть")));
            Put(sys,Btn("",Close,3,"\uE8BB",32,O.Minimize?Lang.T("Свернуть в трей"):Lang.T("Закрыть")));
            var head=Box(top,Evolved?branchHeader:bg,0,0,themeStage>=7?branchLine:edge);
            head.BorderThickness=M(0,0,0,1);DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
            healthShortcut=null;chatBadge=null;
            if(welcome){
                ShowBody(root,InitialPathGate(),false);
                return;
            }
            var foot=GridOf(0,-1,0);foot.Margin=new Thickness(36,0,24,0);foot.Height=Evolved?33:44;
            // Navigation is local. Store mutations still go through RunSafe.
            bool blockInput=busy && !polling;
            if(blockInput)Put(foot,new Border{Background=accent,Width=14,Height=3,Margin=M(0,0,9)});
            string note=FooterNote();
            var noteBlock=Put(foot,Text(note,Evolved?12:12.5,blockInput?PrintAccent:muted),1);noteBlock.ToolTip=note;
            footerText=noteBlock;
            if(blockInput)Put(foot,Btn(Lang.T("Отменить"),()=>pending.Cancel(),3,"",31),2);
            else {
                var f=Put(foot,Row(),2);
                if(Evolved && Page==0 && !O.Dense && S.Profiles.Count>1 && !other){
                    var hint=Put(f,Text(Lang.T("При смене профиля Codex перезапустится."),11.5,muted));
                    hint.Margin=M(14,0,14);
                    if(O.Hotkeys){
                        var keys=Put(f,Box(Text(O.Keys+" + 1–9",11.5,ink,true),raised,4,0,edge));
                        keys.ToolTip=Lang.T("По ручному порядку");keys.Padding=new Thickness(6,1,6,1);keys.Margin=M(0,0,10);
                    }
                }
                var inspected=S.Find(S.Active)??S.Profiles.FirstOrDefault();
                if(inspected!=null){
                    healthShortcut=Put(f,Btn("",()=>OpenHealth(inspected),3,"\uE9D9",30,Lang.T("Диагностика")));
                    System.Windows.Automation.AutomationProperties.SetAutomationId(healthShortcut,"ProfileDiagnostics");
                    chatBadge=Put((StackPanel)healthShortcut.Content,Text("",12,warn,true));
                    chatBadge.Margin=M(6,0);
                    RefreshHealthHint();
                }
                Put(f,Text(versionLabel,12,muted)).Margin=M(8,0,16);Put(f,Btn(Lang.T("Выйти"),()=>{exit=true;Close();},3,"",30));
            }
            var bar=Box(foot,Evolved?branchHeader:bg,0,0,edge);bar.BorderThickness=M(0,1);DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
            bool illustrated=Evolved && !managingDirectory;
            double ground=themeStage>=9?(Page==3?87:101):themeStage>=5?60:22;
            if(Evolved && Page==0 && themeStage>=4)ground=Math.Max(0,ground-10);
            var body=new StackPanel{Margin=illustrated?M(40,0,40,ground):new Thickness(36,23,36,22),MaxWidth=1180,IsEnabled=!blockInput};
            if(Page==0)Profiles(body);else if(Page==1)Appearance(body);else if(Page==3)CharacterPage(body);else Preferences(body);
            ShowBody(root,illustrated?IllustratedPage(body):body,true);
        }
        void ShowBody(DockPanel root,FrameworkElement page,bool scrollable){
            view=new ScrollViewer{Content=page,VerticalScrollBarVisibility=scrollable?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=scrollable?PanningMode.VerticalOnly:PanningMode.None};
            root.Children.Add(view);Content=root;
            if(scrollable)SlimScroll(view);
            if(scrollable && scroll>0)view.ScrollToVerticalOffset(scroll);
            if(ready && !polling){UpdateExtras();ScheduleHeight();}
        }
        void SlimScroll(ScrollViewer viewer){
            var style=new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
            style.Setters.Add(new Setter(WidthProperty,10.0));
            var template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.ScrollBar));
            var track=new FrameworkElementFactory(typeof(ScrollTrack));
            track.Name="PART_Track";
            track.SetValue(System.Windows.Controls.Primitives.Track.IsDirectionReversedProperty,true);
            track.SetValue(System.Windows.Controls.Primitives.Track.OrientationProperty,Orientation.Vertical);
            template.VisualTree=track;
            style.Setters.Add(new Setter(Control.TemplateProperty,template));
            viewer.ApplyTemplate();
            var scrollBar=viewer.Template.FindName("PART_VerticalScrollBar",viewer) as System.Windows.Controls.Primitives.ScrollBar;
            if(scrollBar!=null)scrollBar.Style=style;
        }
        void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    }
}
