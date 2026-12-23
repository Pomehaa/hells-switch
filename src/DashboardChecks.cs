#if DASHBOARD_CHECKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Orbit {
    sealed partial class Shell {
        internal int TestWidth=1920;
        internal bool TestForeground=true;
        internal Window TestPanel {get{return overlay;}}
        internal ContextMenu TestProfileMenu {get{return profileMenu;}}
        internal bool TestBusy {get{return busy;}}
        internal void InitPanelTest(){
            O.AutoPoll=false;O.AutoHeight=false;O.Notify=false;O.OffsetY=240;ready=true;
            panelTarget=delegate(out Windows.Rect rect,out double dpi){
                rect=new Windows.Rect{L=-16000,T=-16000,R=-16000+TestWidth,B=-15000};
                dpi=1;return TestForeground;
            };
            Draw();Track();
        }
        internal void TestPanelTick(){Tick();}
        internal bool TestTrayReady {get{return ready && tray!=null && tray.Visible && clock.IsEnabled;}}
        internal bool TestNativeVisible {get{return host!=IntPtr.Zero && Windows.IsWindowVisible(host);}}
        internal bool TestMainContent {get{return IsVisible && TestNativeVisible && view!=null && view.IsVisible &&
            view.ActualWidth>0 && view.ActualHeight>0 && Content!=null;}}
        internal void TestNativeRestore(){
            // Recreate a shell-originated reveal of this test window without asking WPF to show it.
            if(host==IntPtr.Zero || IsVisible)throw new InvalidOperationException();
            Windows.SetWindowPos(host,IntPtr.Zero,0,0,0,0,0x0057);
        }
        internal void QuitTestWindow(){exit=true;Close();}
        internal void TestReceipt(){LoginReceived(pending.Token);}
        internal void TestCancel(){pending.Cancel();}
        internal void TestLogin(ManualResetEventSlim gate,bool fail){
            Work("fixture",ct=>{
                if(!gate.Wait(TimeSpan.FromSeconds(8),ct))throw new TimeoutException();
                if(fail)throw new Notice("fixture failed");
                return "fixture complete";
            },adding:true);
        }
        internal bool TestNativeBounds(){
            Windows.Rect actual;
            return Windows.GetWindowRect(oh,out actual) && actual.T==-15998 && actual.B==-15966 &&
                actual.L>=-16000+128 && actual.R<=-16000+TestWidth-150;
        }
        internal void TestConflict(bool flag){other=flag;Draw();}
        internal ContextMenu TestMenu(Button anchor){return MakeSortMenu(anchor);}
        internal double Overflow { get{return view.ScrollableHeight;} }
        internal void TestAppearance(){Go(1);}
        internal void TestProfiles(){Go(0);}
        internal void TestBannerTheme(int index,string accent){
            ApplyPalette(new SavedPalette{Index=index,Accent=accent});
            Draw();
        }
        internal void TestPin(Profile p){TogglePin(p);}
        internal void TestSort(ProfileOrder order){ChangeOrder(order);}
        internal FrameworkElement TestAvatar(Profile p,bool current){
            Theme();return Initial(p,current);
        }
        internal Grid TestProfileRow(Profile p){
            Theme();
            var host=new StackPanel();
            ProfileRow(host,p,p.Id==S.Active,1);
            return (Grid)host.Children[0];
        }
        internal bool TestMeter(Profile p,bool shortWindow){
            var meter=(StackPanel)Meter(p,shortWindow,ProfileDisplay.WeeklyExhausted(p)?WeeklyGray:null);
            var line=(Grid)meter.Children[0];
            var above=((TextBlock)line.Children[1]).Text;
            var when=ProfileDisplay.ResetAt(shortWindow?p.FiveAt:p.WeekAt,J.Now);
            return meter.Children.Count==2 && meter.Children[1] is TickMeter &&
                above!="" && above!=when && ((string)meter.ToolTip).Contains(when);
        }
        internal void BeginTestRead(){
            busy=polling=true;
            pending=new System.Threading.CancellationTokenSource();
        }
        internal bool EndTestRead(bool delayed){
            bool canceled=pending.IsCancellationRequested;
            busy=polling=false;
            pending.Dispose();pending=null;
            if(delayed)actionDeadline=DateTime.UtcNow.AddSeconds(-1);
            ResumeInput();
            return canceled && afterRead==null;
        }
    }
    static partial class DashboardChecks {
        static int passed;
        static void Check(bool success,string detail){
            if(!success)throw new Exception("FAIL "+detail);
            passed++;Console.WriteLine("OK "+detail);
        }
        static List<Button> Buttons(DependencyObject root){
            var result=new List<Button>();
            var b=root as Button;
            if(b!=null)result.Add(b);
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                result.AddRange(Buttons(VisualTreeHelper.GetChild(root,i)));
            return result;
        }
        static void Flush(Shell shell){
            shell.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            shell.UpdateLayout();
        }
        static Button[] Find(Shell shell,string name){
            Flush(shell);
            return Buttons((DependencyObject)shell.Content).Where(x=>AutomationProperties.GetName(x)==name).ToArray();
        }
        static Button[] FindId(Shell shell,string id){
            Flush(shell);
            return Buttons((DependencyObject)shell.Content).Where(x=>AutomationProperties.GetAutomationId(x)==id).ToArray();
        }
        static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static string Order(State s){return String.Join("",ProfileDisplay.Ordered(s).Select(x=>x.Id));}
        static Profile Sample(string id,string name,int a,int b){
            return new Profile{Id=id,Name=name,Five=a,Week=b,Checked=J.Now,FiveAt=J.Now+3600,WeekAt=J.Now+90000};
        }
        static bool ContainsText(DependencyObject root,string value){
            var label=root as TextBlock;
            if(label!=null && label.Text==value)return true;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                if(ContainsText(VisualTreeHelper.GetChild(root,i),value))return true;
            return false;
        }
        static void FinishLogin(Shell shell,ManualResetEventSlim gate){
            gate.Set();
            var until=DateTime.UtcNow.AddSeconds(3);
            while(shell.TestBusy && DateTime.UtcNow<until){Flush(shell);Thread.Sleep(5);}
            Flush(shell);
            Check(!shell.TestBusy,"sign-in panel returned from worker");
        }
        static void OverlayChecks(string dir){
            foreach(double dpi in new[]{1.0,1.25,1.5,1.75,2.0,2.25,2.5,3.0}){
                bool fits=true;
                foreach(int origin in new[]{-2450,0,240}){
                    var target=new Windows.Rect{L=origin,T=origin,R=origin+(int)(920*dpi),B=origin+840};
                    var slot=Shell.PanelSlot(target,dpi);
                    foreach(int position in new[]{0,1,2})foreach(int offset in new[]{Int32.MinValue,0,Int32.MaxValue}){
                        var p=Shell.AlignPanel(slot,(int)(460*dpi),(int)(32*dpi),position,offset);
                        fits&=p.T==origin+(int)(2*dpi) && p.B<=origin+34*dpi && p.L>=origin+128*dpi && p.R<=target.R-150*dpi;
                    }
                }
                Check(fits,"title bar bounds, three positions and extreme offsets at DPI "+dpi);
            }
            var original=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            Lang.Russian=true;
            var db=new Store(dir,dir);
            Start.Mock(db);
            for(int i=4;i<=9;i++)db.S.Profiles.Add(Sample("p"+i,"Long testing profile number "+i,80,40));
            var w=new Shell(db){ShowInTaskbar=false,ShowActivated=false};
            var o=db.S.Options;
            try{
                w.InitPanelTest();Flush(w);
                var panel=w.TestPanel;
                Check(panel.IsVisible && !panel.ShowActivated && Buttons(panel).Count==11,"nine profiles and two utility controls");
                foreach(int scale in new[]{75,100,145}){
                    o.Scale=scale;w.Draw();Flush(w);
                    Check(panel.ActualHeight==32 && panel.ActualWidth<=w.TestWidth-278,"fixed title bar height at panel scale "+scale);
                    w.TestWidth=560;w.TestPanelTick();Flush(w);
                    Check(panel.ActualHeight<=32 && panel.ActualWidth<=282 && Buttons(panel).Count==3,"compact title bar at panel scale "+scale);
                    w.TestWidth=1920;w.TestPanelTick();Flush(w);
                }
                o.Scale=100;w.Draw();Flush(w);
                if(VisualTreeHelper.GetDpi(panel).DpiScaleY==1)
                    Check(w.TestNativeBounds(),"native window stays 2 px inside the title bar despite old Y offset");
                foreach(string outcome in new[]{"success","error","cancel"}){
                    Lang.Russian=outcome!="error";
                    int count=db.S.Profiles.Count;
                    using(var gate=new ManualResetEventSlim()){
                        w.TestLogin(gate,outcome=="error");Flush(w);
                        Check(panel==w.TestPanel && panel.IsVisible && ContainsText(panel,Lang.T("Вход в браузере…")) &&
                            Buttons(panel).Count==count+1 && Buttons(panel).First().IsEnabled && Buttons(panel).Skip(1).All(x=>!x.IsEnabled),
                            "login overlay stays visible with only the logo enabled");
                        w.TestForeground=false;w.TestPanelTick();
                        Check(!panel.IsVisible,"login overlay hidden over browser");
                        w.TestForeground=true;w.TestWidth=620;w.TestPanelTick();Flush(w);
                        Check(panel.IsVisible && panel.ActualHeight<=32 && panel.ActualWidth<=342 && Buttons(panel).Count==2 &&
                            !Buttons(panel).Last().IsEnabled,"compact login overlay on foreground return");
                        if(outcome=="success"){
                            db.S.Profiles.Add(Sample("added","Another profile",90,85));w.TestReceipt();
                        }
                        w.TestWidth=1920;w.TestPanelTick();Flush(w);
                        Check(Buttons(panel).Count==count+1 && ContainsText(panel,Lang.T(outcome=="success"?"Проверка лимитов…":"Вход в браузере…")),
                            "login panel uses original list until the worker finishes");
                        if(outcome=="cancel")w.TestCancel();
                        FinishLogin(w,gate);
                        Check(panel==w.TestPanel && panel.IsVisible && panel.ActualHeight==32 && Buttons(panel).Count==db.S.Profiles.Count+2 &&
                            Buttons(panel).All(x=>x.IsEnabled) && db.S.Active=="1","unlocked panel after "+outcome);
                    }
                }
                o.Overlay=false;w.Draw();
                using(var gate=new ManualResetEventSlim()){
                    w.TestLogin(gate,false);w.TestPanelTick();
                    Check(!panel.IsVisible,"login panel respects disabled preference");
                    FinishLogin(w,gate);
                }
                db.S.Profiles.Clear();db.S.Active="";o.Overlay=true;w.Draw();
                using(var gate=new ManualResetEventSlim()){
                    w.TestLogin(gate,false);w.TestPanelTick();Flush(w);
                    Check(panel.IsVisible && Buttons(panel).Count==1 && ContainsText(panel,Lang.T("Вход в браузере…")),"first sign-in panel contains logo and status");
                    w.TestCancel();FinishLogin(w,gate);
                    Check(!panel.IsVisible,"first sign-in panel disappears after cancellation");
                }
            }finally{
                Lang.Russian=true;w.Close();SynchronizationContext.SetSynchronizationContext(original);
                if(File.Exists(db.Db))File.Delete(db.Db);
            }
        }
        static void WeeklyOrderChecks(){
            var s=new State();
            var week=Sample("1","Alpha",97,0);
            var shortOnly=Sample("2","Zulu",0,89);
            var both=Sample("3","Bravo",0,0);
            var ready=Sample("4","Gamma",35,1);
            var unknown=Sample("5","Delta",-1,-1);
            week.Pinned=ready.Pinned=true;
            week.WeekAt=J.Now+15;
            s.Profiles.AddRange(new[]{week,shortOnly,both,ready,unknown});
            s.Active=week.Id;
            foreach(ProfileOrder mode in Enum.GetValues(typeof(ProfileOrder))){
                s.Options.Order=mode;
                string order=Order(s);
                Check(order[0]=='4' && order.EndsWith("13") && order.Length==5,
                    "weekly zero below all other profiles, pins kept inside each group: "+mode);
                Check(s.Active=="1" && String.Join("",s.Profiles.Select(p=>p.Id))=="12345",
                    "weekly sorting preserves active profile and shortcut positions: "+mode);
            }
            s.Options.Order=ProfileOrder.Manual;
            Check(Order(s)=="42513","five-hour zero and unknown usage stay in the normal group");
            week.FiveAt=J.Now-1;week.Checked=J.Now-3600;week.Error=Health.LimitsDown;
            Check(Order(s)=="42513","short reset, age and failed refresh cannot restore a weekly zero");
            week.WeekAt=J.Now+86400;
            week.Quota(J.Read("{\"rateLimits\":{\"primary\":{\"windowDurationMins\":300,\"usedPercent\":1}}}"));
            Check(week.Week<0 && Order(s)=="42513" && s.Best()==ready,
                "partial response keeps a known weekly zero out of recommendations");
            week.LastWeek.Reset=J.Now-1;
            Check(Order(s)=="14253" && week.Week==-1,"an expired saved week does not hide an unknown new week or create quota");
            week.Quota(J.Read("{\"rateLimits\":{\"secondary\":{\"windowDurationMins\":10080,\"usedPercent\":100}}}"));
            Check(Order(s)=="42513","weekly zero without a short window or reset date");
            week.Quota(J.Read("{\"rateLimits\":{\"secondary\":{\"windowDurationMins\":10080,\"usedPercent\":99}}}"));
            Check(Order(s)=="14253" && week.Pinned && s.Active=="1","a positive weekly reading restores the pinned position");
        }
        static bool GrayDrawing(ImageSource source){
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())dc.DrawImage(source,new Rect(0,0,64,64));
            var frame=new RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
            frame.Render(visual);
            var pixels=new byte[64*64*4];frame.CopyPixels(pixels,64*4,0);
            int light=0,dark=0;
            for(int i=0;i<pixels.Length;i+=4){
                if(pixels[i]!=pixels[i+1] || pixels[i]!=pixels[i+2])return false;
                if(pixels[i+3]<245)continue;
                if(pixels[i]>175)light++;
                if(pixels[i]<65)dark++;
            }
            return light>50 && dark>200;
        }
        static void WeeklyColorChecks(Shell shell,State s,Profile p){
            var gray=Color.FromRgb(50,52,56);
            s.Options.ProgressStyle=false;s.Options.Graphite=true;s.Options.Night=false;s.Options.Theme=0;
            s.Options.Dense=false;Lang.Russian=true;
            p.Five=0;p.Week=0;p.Pinned=true;
            var row=shell.TestProfileRow(p);LayoutRoot(row);
            var labels=Nodes<TextBlock>(row).Where(t=>t.Text==p.Name || t.Text=="0%" || t.Text==ProfileDisplay.Status(p) || t.Text=="Активен").ToArray();
            var mark=Nodes<System.Windows.Shapes.Path>(row).Single(x=>x.Fill!=null);
            var ring=Nodes<System.Windows.Shapes.Ellipse>(row).Single();
            Func<TextBlock,Color> color=t=>((SolidColorBrush)t.Foreground).Color;
            Check(labels.Length==5 && ((SolidColorBrush)ring.Stroke).Color==gray &&
                (SystemParameters.HighContrast || labels.All(t=>color(t)==gray) && ((SolidColorBrush)mark.Fill).Color==gray),
                "nickname, both zero values, warning, active marker and pin use the empty Graphite track color");
            var tick=Nodes<TickMeter>(row).Last();
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())dc.DrawRectangle(new VisualBrush(tick),null,new Rect(0,0,tick.ActualWidth,12));
            var frame=new RenderTargetBitmap(12,12,96,96,PixelFormats.Pbgra32);
            frame.Render(visual);var pixels=new byte[12*12*4];frame.CopyPixels(pixels,48,0);
            Check(Enumerable.Range(0,144).Any(i=>pixels[4*i]==gray.B && pixels[4*i+1]==gray.G &&
                pixels[4*i+2]==gray.R && pixels[4*i+3]==255),"weekly gray matches the rendered empty track");
            Action<RoutedEvent> pointer=ev=>row.RaiseEvent(new System.Windows.Input.MouseEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=ev});
            pointer(UIElement.MouseEnterEvent);
            Check(labels.All(t=>color(t).R>=180),"weekly gray brightens for inspection");
            pointer(UIElement.MouseLeaveEvent);
            Check(SystemParameters.HighContrast || labels.All(t=>color(t)==gray),"weekly gray restored on pointer exit");
            p.Pinned=false;p.Week=50;
            var normal=shell.TestProfileRow(p);
            var restored=Nodes<TextBlock>(normal).Where(t=>t.Text=="0%" || t.Text==ProfileDisplay.Status(p)).ToArray();
            Check(restored.Length==2 && restored.All(t=>color(t).R>color(t).G) && ContainsText(normal,p.Initials()) &&
                color(Nodes<TextBlock>(normal).Single(t=>t.Text==p.Name))!=gray,
                "five-hour zero alone retains its warning, ordinary nickname and initials");
            p.Five=80;p.Week=0;
            s.Active="";
            foreach(bool dense in new[]{false,true}){
                s.Options.Dense=dense;
                var weekly=shell.TestProfileRow(p);
                var name=Nodes<TextBlock>(weekly).Single(t=>t.Text==p.Name);
                var zero=Nodes<TextBlock>(weekly).Single(t=>t.Text=="0%");
                Check(name.Foreground==zero.Foreground && (SystemParameters.HighContrast || color(name)==gray) &&
                    (string)name.ToolTip==p.Name,"inactive weekly nickname shares the zero tone and keeps its tooltip, dense="+dense);
            }
            s.Active=p.Id;
        }
        static void WeeklyAvatarChecks(string dir){
            var db=new Store(dir,dir,true);
            var s=db.S;
            var p=Sample("sleep","Blue Star",80,0);p.Color="#459BCD";
            s.Profiles.Add(p);s.Active=p.Id;
            var shell=new Shell(db);
            try{
                WeeklyColorChecks(shell,s,p);
                foreach(bool dense in new[]{false,true})foreach(bool angel in new[]{false,true})
                foreach(bool styled in new[]{true,false}){
                    s.Character=new CharacterProgress{BranchChosen=true,Angel=angel,HellXP=2025,AngelXP=2025};
                    s.Options.Dense=dense;s.Options.ProgressStyle=styled;
                    Lang.Russian=!angel;
                    int size=dense?34:43;
                    var disk=shell.TestAvatar(p,!dense);
                    var badge=Nodes<Image>(disk).Single();
                    var hint=AutomationProperties.GetName(badge);
                    var expected=styled?EvolutionArt.Icon(Ornament.SleepingAvatar,angel,size):EvolutionArt.Icon(Ornament.SleepingMoon,false,size);
                    Check(disk.Width==size && disk.Height==size && badge.Width==size && Math.Abs(badge.Height-size)<.01 &&
                        badge.Source==expected.Source && GrayDrawing(badge.Source) &&
                        !ContainsText(disk,p.Initials()) && hint==(string)disk.ToolTip &&
                        hint.Contains(Lang.T("Исчерпан лимит на 7 дней")) &&
                        hint.IndexOf(ProfileDisplay.ResetAt(p.WeekAt,J.Now),StringComparison.OrdinalIgnoreCase)>=0,
                        "weekly avatar, dimensions and localized reset: angel="+angel+" dense="+dense+" styled="+styled);
                }
                s.Character=new CharacterProgress();Lang.Russian=true;
                s.Options.ProgressStyle=true;
                p.Five=0;p.WeekAt=0;
                var neutral=shell.TestAvatar(p,false);
                Check(Nodes<Image>(neutral).Single().Source==EvolutionArt.Icon(Ornament.SleepingMoon,false,34).Source &&
                    (string)neutral.ToolTip==Lang.T("Исчерпан лимит на 7 дней"),"both limits exhausted before path selection, reset unknown");
                p.WeekAt=J.Now-5;
                Check(((string)shell.TestAvatar(p,false).ToolTip).Contains(Lang.T("Сброс не проверен")),
                    "a past reset time does not promise a restored weekly limit");
                p.LastWeek=new LimitReading(0,J.Now+86400,J.Now);p.Week=-1;
                Check(Nodes<Image>(shell.TestAvatar(p,true)).Any(),"unexpired saved weekly zero retains the sleeping avatar");
                p.LastWeek.Reset=J.Now-5;
                Check(ContainsText(shell.TestAvatar(p,true),"BS"),"expired saved reading and unknown week keep initials");
                p.Week=1;
                Check(ContainsText(shell.TestAvatar(p,false),"BS") && p.Color=="#459BCD" && s.Active==p.Id,
                    "weekly recovery restores the original avatar despite five-hour zero");
                p.Week=0;p.WeekAt=J.Now+86400;s.Options.AnimateCharacter=false;
                shell.Draw();
                Press(shell,"WeeklyExhaustedToggle");
                foreach(bool angel in new[]{false,true}){
                    s.Character=new CharacterProgress{BranchChosen=true,Angel=angel,HellXP=25,AngelXP=25};
                    shell.Draw();
                    foreach(bool styled in new[]{false,true}){
                        Press(shell,"Персонаж");Press(shell,"ProgressStyle");Press(shell,"Профили");
                        var expected=styled?EvolutionArt.Icon(Ornament.SleepingAvatar,angel,34):EvolutionArt.Icon(Ornament.SleepingMoon,false,34);
                        var editor=new Window();
                        try{
                            var list=LayoutRoot((FrameworkElement)shell.Content);
                            var form=LayoutRoot(shell.TestEditPanel(editor,p));
                            Check(s.Options.ProgressStyle==styled && s.Character.Angel==angel && s.Character.XP==25 &&
                                new[]{list,form}.All(root=>Nodes<Image>(root).Single(i=>AutomationProperties.GetName(i)==ProfileDisplay.WeeklyHint(p)).Source==expected.Source),
                                "progress toggle updates list and editor immediately: angel="+angel+" styled="+styled);
                        }finally{editor.Close();}
                    }
                }
            }finally{Lang.Russian=true;shell.Close();}
        }
        static void WeeklyPanelChecks(string dir){
            var db=new Store(dir,dir);
            var s=db.S;
            var week=Sample("weekly","WeeklyOnly",87,0);
            var five=Sample("short","ShortOnly",0,70);
            var both=Sample("both","BothEmpty",0,0);
            var available=Sample("ready","Available",100,1);
            s.Profiles.AddRange(new[]{week,five,both,available});
            s.Active=week.Id;week.Pinned=true;
            var shell=new Shell(db){ShowInTaskbar=false,ShowActivated=false};
            try{
                shell.InitPanelTest();Flush(shell);
                var panel=shell.TestPanel;
                Check(panel.IsVisible && Buttons(panel).Count==4 && ContainsText(panel,five.Name) &&
                    ContainsText(panel,available.Name) && !ContainsText(panel,week.Name) && !ContainsText(panel,both.Name),
                    "wide overlay removes weekly zeros including the active pin but keeps short zeros");
                foreach(bool russian in new[]{true,false}){
                    Lang.Russian=russian;
                    s.Options.Mode=2;shell.Draw();Flush(shell);
                    var picker=Buttons(panel)[1];
                    Check(Buttons(panel).Count==3 && ContainsText(panel,Lang.T("Профили")) &&
                        !ContainsText(panel,week.Name) && picker.ToolTip==null && s.Active==week.Id,
                        "compact overlay shows a neutral label without a hidden profile tooltip "+russian);
                    Click(picker);Flush(shell);
                    var menu=shell.TestProfileMenu;
                    var items=menu.Items.Cast<MenuItem>().ToArray();
                    Check(menu.IsOpen && items.Length==2 && items.All(x=>x.IsEnabled) &&
                        items[0].Header.ToString().StartsWith(five.Name) && items[1].Header.ToString().StartsWith(available.Name),
                        "compact picker removes exhausted accounts without disabling a replacement "+russian);
                    available.Week=0;shell.Draw();Flush(shell);
                    Check(!menu.IsOpen && panel.IsVisible,"a refresh retires the stale open picker "+russian);
                    five.Week=0;shell.Draw();Flush(shell);
                    Check(!panel.IsVisible && s.Options.Overlay && s.Profiles.Count==4 && s.Active==week.Id,
                        "all exhausted hides the entire overlay without touching preferences or profiles "+russian);
                    week.Week=1;shell.Draw();shell.TestTrack();Flush(shell);
                    Check(panel.IsVisible && ContainsText(panel,week.Name) && Buttons(panel)[1].ToolTip!=null,
                        "compact overlay returns with the actual active profile after weekly recovery "+russian);
                    five.Week=70;available.Week=1;week.Week=0;
                }
                s.Options.Mode=0;week.Week=100;shell.Draw();Flush(shell);
                Check(Buttons(panel).Count==5 && ContainsText(panel,week.Name) && !ContainsText(panel,both.Name),
                    "wide overlay recovers visible profiles without a restart");
            }finally{
                Lang.Russian=true;shell.Close();
                if(File.Exists(db.Db))File.Delete(db.Db);
            }
        }
        static void IndicatorChecks(){
            var p=Sample("indicator","Indicator",100,70);
            Check(ProfileDisplay.OverlayRemaining(p)==100 && ProfileDisplay.OverlayWindow(p)==Lang.T("5 часов"),
                "5-hour value controls the overlay even when weekly value is lower");
            p.Week=100;
            Check(ProfileDisplay.OverlayRemaining(p)==100 && ProfileDisplay.OverlayWindow(p)==Lang.T("5 часов"),
                "5-hour value controls the overlay when both windows are equal");
            p.Five=42;p.Week=-1;
            Check(ProfileDisplay.OverlayRemaining(p)==42 && ProfileDisplay.OverlayWindow(p)==Lang.T("5 часов"),
                "5-hour value remains visible when weekly data is missing");
            p.Five=-1;p.Week=88;
            Check(ProfileDisplay.OverlayRemaining(p)==88 && ProfileDisplay.OverlayWindow(p)==Lang.T("7 дней"),
                "weekly value is used when it is the only known window");
        }
        static void UsageChecks(){
            long now=J.Now;
            var settings=new Settings();
            Check(settings.AutoPoll && settings.Poll==5 && !settings.AutoCredit,"five-minute background checks by default, resets off");
            Check(!settings.AutoSwitchOnZero && !settings.AutoResumeAfterSwitch && settings.Continuation==0,"manual operation by default");
            Check(!J.Json().Deserialize<Settings>("{\"AutoPoll\":false}").AutoPoll,"explicit manual mode survives an upgrade");
            var queue=new UsageUpdates();
            var s=new State();
            var a=Sample("1","One",75,40);var b=Sample("2","Two",80,90);
            s.Profiles.AddRange(new[]{a,b});s.Active="2";
            a.Checked=b.Checked=now;
            Check(queue.Next(s,now+299,false)==null && queue.Next(s,now+300,false)==b,"polling respects the interval and checks the active profile first");
            Check(queue.Next(s,now+300,true)==null,"no polling while another switcher is running");
            s.Options.AutoPoll=false;
            Check(queue.Next(s,now+400,false)==null,"manual preference stops scheduled checks");
            s.Options.AutoPoll=true;
            queue.Completed(b,now+300,false);
            Check(queue.Next(s,now+301,false)==a,"one failed read does not block the rest");
            queue.Completed(a,now+301,false);
            Check(queue.Next(s,now+359,false)==null && queue.Next(s,now+360,false)==b,"retry after a one-minute delay");
            queue.Completed(b,now+360,false);
            Check(queue.Next(s,now+421,false)==a,"repeat failures back off");
            queue.Pause(now+430,5);
            Check(queue.Next(s,now+500,false)==null,"cancel pauses automatic retries");
            queue.Resume();
            b.Error="Нужен повторный вход";
            Check(queue.Next(s,now+600,false)==a && ProfileDisplay.Status(b)=="Нужен повторный вход","sign-in requirement remains visible without repeated attempts");
            b.Error="";b.FiveAt=now+15;
            Check(UsageUpdates.DueAt(b,5,now)==now+20,"recheck just after reset");
            Check(queue.Next(s,now+86400,false)==b,"wake from sleep catches up without switching profiles");
            a.Five=0;
            Check(s.Best()!=a && s.Active=="2","a depleted alternative cannot change the active profile");
            a.Five=75;
            a.Checked=now-2000;
            Check(!a.Fresh() && ProfileDisplay.Status(a)=="" && ProfileDisplay.ShortUsage(a)=="~40%" &&
                ProfileDisplay.ReadingText(a,true)=="~75%","old values are labeled and no longer replace the expiry line");
            a.Error="Время ожидания истекло";
            Check(a.Reading(true).Remaining==75 && a.Reading(false).Remaining==40 && s.Best()==null,
                "offline display keeps both limits separate from recommendations");
            a.Quota(J.Read("{\"rateLimits\":{\"primary\":{\"windowDurationMins\":300,\"usedPercent\":90}}}"));
            Check(a.Five==10 && a.Week<0 && a.Reading(false).Remaining==40 && a.Reading(false).Observed==now-2000 &&
                a.Score()==10 && a.Error=="","a partial response only replaces the window it contains");
            a.Quota(J.Read("{\"rateLimits\":{\"planType\":\"demo\"}}"));
            var saved=J.Json().Deserialize<Profile>(J.Json().Serialize(a));
            Check(saved.Reading(true).Remaining==10 && saved.Reading(false).Remaining==40 && !saved.Fresh(),
                "empty response and restart keep the last known limits");
            saved.Quota(J.Read("{\"rateLimits\":{\"primary\":{\"windowDurationMins\":300,\"usedPercent\":100},\"secondary\":{\"windowDurationMins\":10080,\"usedPercent\":0}}}"));
            Check(saved.Reading(true).Remaining==0 && saved.Reading(false).Remaining==100 && saved.LastFive==null && saved.LastWeek==null,
                "zero is genuine data and replaces old measurements");
            Check(s.Active=="2" && s.Profiles.Count==2 && s.Profiles[0].Name=="One","polling never changes selection or removes profiles");
            string method="account/rateLimits/read";
            var auth=Rpc.Failure(method,J.Read("{\"message\":\"401 Unauthorized private-user-info\"}"));
            Check(ProfileDisplay.RefreshError(auth)==Health.Challenge && !auth.Message.Contains("private-user-info"),"first HTTP 401 is retryable without diagnostic leakage");
            var token=Rpc.Failure(method,J.Read("{\"message\":\"unauthorized: refresh token expired\"}"));
            Check(ProfileDisplay.RefreshError(token)==Health.Expired,"expired token is visible as sign-in required");
            var revoked=Rpc.Failure(method,J.Read("{\"code\":\"refresh_token_revoked\"}"));
            Check(ProfileDisplay.RefreshError(revoked)==Health.Revoked,"explicit token revocation is terminal");
            var limits=Rpc.Failure("account/rateLimits/read",J.Read("{\"code\":-32603}"));
            Check(ProfileDisplay.RefreshError(limits)=="Лимиты временно недоступны" && ProfileDisplay.LimitsUnavailable(limits),
                "rate limit service errors remain distinct from sign-in failures");
            var deny=Rpc.Failure(method,J.Read("{\"data\":{\"statusCode\":403}}"));
            Check(ProfileDisplay.RefreshError(deny)=="Codex отклонил запрос (403)","access rejection is distinct from expired sign-in");
            var throttle=Rpc.Failure(method,J.Read("{\"message\":\"429 Too Many Requests\"}"));
            a.Error=ProfileDisplay.RefreshError(throttle);
            b.Error="Нужен повторный вход";
            queue.Completed(a,now,false);
            Check(a.Error=="Слишком частые запросы (429)" && queue.Next(s,now+899,false)==null && queue.Next(s,now+900,false)==a,"slow retries on throttling");
            var unknown=Rpc.Failure(method,J.Read("{\"message\":\"private-user-info\"}"));
            Check(ProfileDisplay.RefreshError(unknown)=="Лимиты временно недоступны" && ProfileDisplay.LimitsUnavailable(unknown) && !unknown.Message.Contains("private-user-info"),"unknown limit failure is retryable without exposing its contents");
            var account=Rpc.Failure("account/read",J.Read("{\"message\":\"private-user-info\"}"));
            Check(ProfileDisplay.RefreshError(account)==Health.Unverified && !account.Message.Contains("private-user-info"),"unknown account failure is retryable");
        }
        static void Model(){
            UsageChecks();
            var defaults=J.Json().Deserialize<Settings>("{\"Theme\":2}");
            Check(defaults.AutoHeight && defaults.Order==ProfileOrder.Manual,"1.4 settings upgrade");
            var s=new State();
            var a=Sample("1","Zulu",95,15);var b=Sample("2","Beta",75,70);var c=Sample("3","Alpha",40,50);
            s.Profiles.AddRange(new[]{a,b,c});s.Active="1";
            Check(s.Best()==b && ProfileDisplay.Suggest(s).Reason.Contains("70%"),"compare smaller remaining window, explain the choice");
            b.Pinned=true;c.FiveAt=J.Now+50;a.WeekAt=J.Now+25;
            Check(Order(s)=="213","pins first in manual order");
            s.Options.Order=ProfileOrder.Name;
            Check(Order(s)=="231","alphabetical inside pin groups");
            b.Pinned=false;
            Check(Order(s)=="321","alphabetical unpin");
            s.Options.Order=ProfileOrder.Reset;
            Check(Order(s)=="132","earliest future reset across both windows");
            s.Options.Order=ProfileOrder.Remaining;
            Check(Order(s)=="231" && s.Profiles[0]==a && s.Profiles[1]==b && s.Profiles[2]==c,"sorting leaves shortcut indexes intact");
            b.Error="Нет свежих данных";
            Check(s.Best()==c && Order(s)=="312","refresh failure excluded");
            b.Error="";b.Checked=J.Now-1900;
            Check(s.Best()==c,"ignore stale measurements");
            a.Blocked=true;
            Check(s.Best()==c && ProfileDisplay.Status(a).Contains("Codex"),"older cached restriction without a reason");
            a.Blocked=false;a.Five=50;a.Week=40;
            Check(s.Best()==null && ProfileDisplay.Suggest(s).Title.Contains("Равные"),"no arbitrary winner on exact tie");
            a.Five=51;Check(s.Best()==a,"second window resolves a tie");
            c.Five=-1;Check(s.Best()==null,"incomparable windows cannot win");
            c.Five=90;c.Week=0;a.Five=0;
            Check(s.Best()==null,"no suggestion if both profiles exhausted");
            Check(ProfileDisplay.Status(c).Contains("7 дней") && ProfileDisplay.Status(a).Contains("5 часов"),"explain exhausted window");
            a.Quota(J.Read("{\"rateLimits\":{\"spendControlReached\":true}}"));
            Check(a.Blocked && ProfileDisplay.Status(a).Contains("расходов"),"spending cap status");
            a.Quota(J.Read("{\"rateLimits\":{\"rateLimitReachedType\":\"test\"}}"));
            Check(ProfileDisplay.Status(a)=="Достигнут лимит Codex","quota flag");
            a.Quota(J.Read("{\"ordinaryUsageAllowed\":false,\"rateLimits\":{\"planType\":\"demo\"}}"));
            Check(ProfileDisplay.Status(a)=="Ограничение со стороны Codex","unspecified reason does not invent a cause");
            a.Quota(J.Read("{\"rateLimits\":{\"planType\":\"demo\"}}"));
            Check(!a.Blocked && a.BlockReason=="" && ProfileDisplay.Status(a)=="Лимиты не получены","clear old reason on refresh");
            Check(!ProfileDisplay.RefreshError(new Exception("private details")).Contains("private") &&
                ProfileDisplay.RefreshError(new TimeoutException()).Contains("ожидания"),"safe and specific error labels");
            var local=new DateTimeOffset(DateTime.Today.AddHours(12));
            long now=local.ToUnixTimeSeconds();
            Check(ProfileDisplay.ResetAt(now+5400,now)=="Сегодня в 13:30" &&
                  ProfileDisplay.ResetAt(now+86400,now).StartsWith("Завтра в "),"local clock and day boundary");
            Check(ProfileDisplay.ResetAt(0,now)=="Время неизвестно" && ProfileDisplay.Countdown(now-1,now)=="" &&
                  ProfileDisplay.Countdown(now+20,now)=="< 1 мин","missing, past and imminent reset");
            Check(Shell.ContentHeight(1230,110,720,true)==696 && Shell.ContentHeight(100,110,1080,true)==475,
                  "window floor and work area ceiling");
        }
        static void Persistence(string dir){
            var db=new Store(dir,dir);
            try{
                db.S.Profiles.Add(Sample("x","First",1,2));
                db.S.Profiles.Add(Sample("y","Second",3,4));
                db.S.Active="x";
                var shell=new Shell(db);
                shell.TestPin(db.S.Profiles[1]);
                shell.TestSort(ProfileOrder.Name);
                var after=new Store(dir,dir).S;
                Check(after.Active=="x" && after.Profiles[1].Pinned && after.Options.Order==ProfileOrder.Name &&
                    after.Profiles[0].Id=="x","pin and sort persist, original key assignments survive restart");
            }finally{if(File.Exists(db.Db))File.Delete(db.Db);}
        }
        static Rect Bounds(FrameworkElement element,FrameworkElement root){
            return element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        }
        static string FrameHash(ShopBanner drawing,double phase,double click,double progress=0,
            double elapsed=0,Point cursor=default(Point)){
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())drawing.RenderFrame(dc,phase,click,progress,elapsed,cursor);
            var frame=new RenderTargetBitmap(260,78,96,96,PixelFormats.Pbgra32);
            frame.Render(v);
            var bytes=new byte[260*78*4];frame.CopyPixels(bytes,260*4,0);
            return J.Hash(bytes);
        }
        static void HuntChecks(){
            var left=new Point(24,62);var right=new Point(240,8);
            var face=new ShopBanner.Hunt(1,180,left,left,0);
            var hit=new ShopBanner.Hunt(1,430,right,right,0);
            var click=new ShopBanner.Hunt(1,430,right,right,.22);
            Check(face.Surprise==1 && face.Thrust==0 && hit.Surprise==0 && hit.Thrust==1 && hit.Step==1 && hit.Spark>0,
                "surprise precedes the strike and impact");
            Check(click.Thrust==0 && click.Step==0 && click.Spark==0,"click takes priority over an ongoing poke");
            foreach(double x in new[]{1,130,178,179,210,259}){
                foreach(double y in new[]{1,39,77}){
                    var m=Matrix.Identity;
                    double scale=x>178?.4:.444;
                    m.Translate(-78,-131);m.Rotate(-46);m.Scale(x>178?-scale:scale,scale);m.Translate(x>178?131:221,55);
                    Vector extension;
                    var target=new Point(x,y);
                    var thrust=ShopBanner.AimFork(m,target,1,out extension);
                    var tip=thrust.Transform(new Point(17.5,50)+extension);
                    Check((tip-target).Length<.001 && (thrust.Transform(new Point(78,131))-m.Transform(new Point(78,131))).Length<.001,
                        "tine reaches pointer with fixed grip "+x+"/"+y);
                }
            }
            var draw=new ShopBanner(true,5,null,true);
            Check(draw.AimAt(0,left)==left && draw.AimAt(120,right)==right && draw.AimAt(280,right)==right &&
                draw.AimAt(430,left)==right && draw.AimAt(ShopBanner.CycleMs+50,left)==left,"track, commit, then reacquire pointer");
            var still=new ShopBanner(false,1,null,false);
            Check(FrameHash(still,0,0,1,160,left)==FrameHash(still,0,0,1,430,right) &&
                FrameHash(still,0,0,1,430,right)!=FrameHash(still,0,0) && !still.PlayClick(),"reduced motion retains only a static hover highlight");
            Check(FrameHash(draw,0,0,1,180,left)!=FrameHash(draw,0,0,1,180,right),"eyes follow cursor before the strike");
            Check(FrameHash(draw,0,0,0,430,left)==FrameHash(draw,0,0),"leaving at impact restores idle artwork");
        }
        static bool WaitForHover(Shell w,ShopBanner visual,double expected){
            var timer=System.Diagnostics.Stopwatch.StartNew();
            do{
                Flush(w);
                if(Math.Abs(visual.Hover-expected)<.001)return true;
                System.Threading.Thread.Sleep(8);
            }while(timer.ElapsedMilliseconds<1500);
            return false;
        }
        static void BannerTests(string dir){
            var db=new Store(dir,dir,true);
            Start.Mock(db);db.S.Options.AutoHeight=false;
            var w=new Shell(db){Width=1060,Height=550,Opacity=0,ShowInTaskbar=false,ShowActivated=false};
            var links=new List<string>();
            w.OpenShop=links.Add;
            try{
                w.Show();Flush(w);
                Check(!Buttons((FrameworkElement)w.Content).Any(x=>AutomationProperties.GetAutomationId(x)=="SellerBanner"),
                    "new users do not see the seller before stage three");
                db.S.Options.ProgressStyle=false;
                db.S.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(3)-1}.Choose(false);
                w.Draw();Flush(w);
                Check(!Buttons((FrameworkElement)w.Content).Any(x=>x.Content is ShopBanner),
                    "no seller at the last point of stage two in a standard theme");
                db.S.Character.HellXP++;w.Draw();Flush(w);
                Check(Buttons((FrameworkElement)w.Content).Any(x=>AutomationProperties.GetAutomationId(x)=="SellerBanner"),
                    "seller appears from stage three");
                HuntChecks();
                var art=BannerSource.Russian.Value;
                Check(art.Seconds==4.8 && art.Clips.Count==7 && art.Sample("float",18).X==-9 &&
                    art.Sample("wink",69).Alpha==0 && art.Sample("hit",18.5).Alpha==1,"source artwork and motion tracks loaded");
                foreach(bool ru in new[]{true,false}){
                    Lang.Russian=ru;
                    var hashes=new HashSet<string>();
                    for(int i=0;i<7;i++){
                        w.TestBannerTheme(i,"");Flush(w);
                        var root=(FrameworkElement)w.Content;
                        var banner=Buttons(root).Single(x=>AutomationProperties.GetAutomationId(x)=="SellerBanner");
                        var visual=(ShopBanner)banner.Content;
                        var label=AutomationProperties.GetName(banner);
                        var rect=Bounds(banner,root);
                        var refresh=Find(w,Lang.T("Обновить все лимиты  ·  F5")).Single();
                        Check(label.StartsWith(ru?"ChatGPT за 200 ₽":"ChatGPT for $2") && label.Contains("@hell_seller_bot") &&
                            Math.Abs(rect.Width-260)<1 && Math.Abs(rect.Height-78)<1 && rect.Right+15<=Bounds(refresh,root).Left,
                            "localized full-size banner before refresh "+ru+" / "+i);
                        hashes.Add(FrameHash(visual,0,0));
                        var hover=new ShopBanner(ru,i,null,true);
                        var cursor=new Point(109,55);
                        Check(new HashSet<string>{FrameHash(hover,0,0),FrameHash(hover,0,0,1,180,cursor),
                            FrameHash(hover,0,0,1,430,cursor),FrameHash(hover,0,.5,1,430,cursor)}.Count==4,
                            "distinct idle, surprise, poke and click "+ru+" / "+i);
                        if(i==5){
                            Check(FrameHash(visual,0,0)!=FrameHash(visual,18,0) && FrameHash(visual,18,0)!=FrameHash(visual,18,.5),
                                "independent idle and activation motion "+ru);
                            Check(!SystemParameters.ClientAreaAnimation || !banner.IsVisible || visual.HasAnimatedProperties,
                                "banner starts its animation when it becomes visible "+ru);
                        }
                    }
                    w.TestBannerTheme(0,"#CC3388");Flush(w);
                    var custom=Buttons((FrameworkElement)w.Content).Single(x=>x.Content is ShopBanner);
                    hashes.Add(FrameHash((ShopBanner)custom.Content,0,0));
                    Check(hashes.Count==8,"seven distinct palettes plus custom accent "+ru);
                    w.Width=830;
                    foreach(var id in new[]{"1",""}){
                        db.S.Active=id;w.Draw();Flush(w);
                        var root=(FrameworkElement)w.Content;
                        var banner=Buttons(root).Single(x=>x.Content is ShopBanner);
                        var rect=Bounds(banner,root);
                        var refresh=Find(w,Lang.T("Обновить все лимиты  ·  F5")).Single();
                        var add=Find(w,Lang.T("Добавить")).Single();
                        Check(rect.Width>=135 && rect.Right+15<=Bounds(refresh,root).Left && Bounds(add,root).Right<=root.ActualWidth,
                            "narrow layout fits actions with and without saved sign-in "+ru+" / "+id);
                        foreach(int percent in new[]{10,50,82}){
                            var hit=root.InputHitTest(new Point(rect.Left+rect.Width*percent/100,rect.Top+rect.Height*.5)) as DependencyObject;
                            while(hit!=null && hit!=banner)hit=VisualTreeHelper.GetParent(hit);
                            Check(banner.IsVisible?hit==banner:hit!=banner,
                                (banner.IsVisible?"clickable at ":"hidden banner blocks input at ")+percent+"% of banner width");
                        }
                    }
                    db.S.Active="1";w.Width=1060;
                }
                Lang.Russian=true;w.TestProfiles();Flush(w);
                var b=Buttons((FrameworkElement)w.Content).Single(x=>x.Content is ShopBanner);
                var artView=(ShopBanner)b.Content;
                var bounds=Bounds(b,(FrameworkElement)w.Content);
                artView.TrackMouse(new Point(4,4));artView.LeaveMouse();artView.TrackMouse(new Point(180,12));
                Check(WaitForHover(w,artView,1) && bounds==Bounds(b,(FrameworkElement)w.Content),"rapid hover reentry keeps layout fixed");
                artView.LeaveMouse();
                Check(WaitForHover(w,artView,0) && links.Count==0,"hover exit settles without opening Telegram");
                artView.TrackMouse(new Point(221,32));
                var context=System.Threading.SynchronizationContext.Current;
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                try{
                    w.BeginTestRead();
                    Click(b);Click(b);
                    Check(!w.EndTestRead(false),"banner does not cancel polling");
                    var until=DateTime.UtcNow.AddSeconds(2);
                    while(links.Count==0 && DateTime.UtcNow<until)Flush(w);
                    Check(links.SequenceEqual(new[]{"https://t.me/hell_seller_bot"}) && db.S.Active=="1","two quick clicks open exactly one fixed Telegram URL");
                    w.TestAppearance();Flush(w);
                    Check(!Buttons((FrameworkElement)w.Content).Any(x=>x.Content is ShopBanner),"appearance page has no shop banner");
                }finally{System.Threading.SynchronizationContext.SetSynchronizationContext(context);}
            }finally{Lang.Russian=true;w.Close();}
        }
        static void TrayWindowChecks(string dir){
            Check(SingleInstance.IsSwitcherProcess("HellsSwitch") && SingleInstance.IsSwitcherProcess("HELLSSWITCH") &&
                SingleInstance.IsSwitcherProcess("Orbit") && !SingleInstance.IsSwitcherProcess("HellsSwitchHelper") &&
                !SingleInstance.IsSwitcherProcess("Orbit.Tests"),"recognize only current and legacy switcher process names");
            var db=new Store(dir,dir);
            Start.Mock(db);
            db.S.Options.Minimize=true;db.S.Options.Notify=false;db.S.Options.AutoPoll=false;
            db.S.Options.Overlay=false;db.S.Options.Hotkeys=false;
            var w=new Shell(db){ShowInTaskbar=false,ShowActivated=false,
                WindowStartupLocation=WindowStartupLocation.Manual,Left=-15000,Top=-9000};
            try{
                w.PrepareWindow();Flush(w);
                var content=w.Content;
                Check(w.TestTrayReady && content!=null && !w.TestNativeVisible && !w.IsVisible,
                    "tray startup has a working icon and no exposed native surface");
                w.ReopenFromTray();Flush(w);
                Check(w.TestMainContent && w.Content==content && Find(w,"Настройки").Length==1,
                    "first open shows the prepared dashboard without repeating setup");
                w.Close();Flush(w);
                Check(w.TestTrayReady && !w.IsVisible && !w.TestNativeVisible,"close hides the native and WPF surfaces together");
                w.TestNativeRestore();
                Check(w.TestNativeVisible,"fixture exposes the native surface");
                w.TestPanelTick();Flush(w);
                Check(w.TestMainContent && Find(w,"Настройки").Length==1,"native restore repairs a hidden WPF visual tree");
                w.Close();Flush(w);w.ReopenFromTray();Flush(w);
                Check(w.TestMainContent && w.TestTrayReady && w.Content==content,"repeat tray reopen keeps a single dashboard and timer");
            }finally{
                w.QuitTestWindow();
                if(File.Exists(db.Db))File.Delete(db.Db);
            }
        }
        static bool SideHit(FrameworkElement root,Button expected,double x,double y){
            var point=new Point(root.ActualWidth*x,root.ActualHeight*y);
            for(var hit=root.InputHitTest(point) as DependencyObject;hit!=null;hit=VisualTreeHelper.GetParent(hit))
                if(hit==expected)return true;
            return false;
        }
        static void InitialPathChecks(string dir){
            foreach(bool angel in new[]{false,true}){
                var db=new Store(dir,dir);
                var state=db.S;
                state.Options.Hotkeys=state.Options.Overlay=state.Options.Notify=state.Options.AutoPoll=false;
                state.Options.AnimateCharacter=state.Options.AutoHeight=false;
                state.Options.Language=angel?"en":"ru";Lang.Apply(state.Options);
                if(angel){state.Options.ProgressStyle=false;state.Character.PendingXP=38;}
                var shell=new Shell(db){Width=angel?830:1060,Height=angel?475:740,ShowInTaskbar=false,ShowActivated=false,
                    Left=-11000,Top=-11000,WindowStartupLocation=WindowStartupLocation.Manual};
                try{
                    shell.Show();Flush(shell);
                    var root=(FrameworkElement)shell.Content;
                    var confirm=Buttons(root).Single(x=>AutomationProperties.GetAutomationId(x)=="ConfirmInitialPath");
                    Check(ContainsText(root,Lang.T("Выберите сторону")) && !confirm.IsEnabled &&
                        !Find(shell,Lang.T("Сохранить текущий")).Any() && !Find(shell,Lang.T("Войти в браузере")).Any() &&
                        !Buttons(root).Any(x=>x.Content is ShopBanner),"side required before adding the first profile "+angel);
                    var hell=Buttons(root).Single(x=>AutomationProperties.GetAutomationId(x)=="InitialPathHell");
                    var sky=Buttons(root).Single(x=>AutomationProperties.GetAutomationId(x)=="InitialPathAngel");
                    Check(ContainsText(root,Lang.T("Адская сторона")) && ContainsText(root,Lang.T("Райская сторона")) &&
                        shell.Overflow<1 && SideHit(root,hell,.25,.5) && SideHit(root,sky,.75,.5) &&
                        SideHit(root,hell,.25,.78) && SideHit(root,sky,.75,.78),"artwork and captions are clickable without scrolling "+angel);
                    var area=Bounds(hell,root);
                    Check(SideHit(root,hell,.501,(area.Top+area.Height*.31)/root.ActualHeight) &&
                        SideHit(root,sky,.499,(area.Top+area.Height*.69)/root.ActualHeight),
                        "points just across the center follow the angled ink line "+angel);
                    Click(confirm);Flush(shell);
                    Check(!state.Character.BranchChosen && !File.Exists(db.Db),"no implicit side before selection "+angel);
                    var choice=angel?sky:hell;
                    var other=angel?hell:sky;
                    Click(other);Click(choice);Flush(shell);
                    Check(confirm.IsEnabled && root==shell.Content && !File.Exists(db.Db) &&
                        AutomationProperties.GetItemStatus(choice)==Lang.T("Выбрано") &&
                        AutomationProperties.GetItemStatus(other)=="" && !state.Character.BranchChosen,
                        "selection can change without redrawing or saving "+angel);
                    Click(Find(shell,angel?"Русский":"English").Single());Flush(shell);
                    Check(Lang.Russian==angel && !new Store(dir,dir).S.Character.BranchChosen &&
                        ContainsText((FrameworkElement)shell.Content,Lang.T("Выберите сторону")) &&
                        Buttons((FrameworkElement)shell.Content).Single(x=>AutomationProperties.GetAutomationId(x)=="ConfirmInitialPath").IsEnabled,
                        "changing language keeps the preview without choosing "+angel);
                    using(var guard=File.Open(db.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                        Press(shell,"ConfirmInitialPath");Flush(shell);
                        Check(!state.Character.BranchChosen && ContainsText((FrameworkElement)shell.Content,Lang.T("Выберите сторону")),
                            "a failed save leaves the side unconfirmed "+angel);
                    }
                    Press(shell,"ConfirmInitialPath");Flush(shell);
                    var saved=new Store(dir,dir);
                    Check(saved.S.Character.BranchChosen && saved.S.Character.Angel==angel &&
                        saved.S.Character.XP==(angel?38:0) && saved.S.Options.ProgressStyle==!angel &&
                        !File.Exists(saved.Auth) && saved.S.Profiles.Count==0 && !shell.TestBusy &&
                        Find(shell,Lang.T("Сохранить текущий")).Length==1 && Find(shell,Lang.T("Войти в браузере")).Length==1 &&
                        !Buttons((FrameworkElement)shell.Content).Any(x=>x.Content is ShopBanner),
                        "confirmed side persists with XP and unlocks both sign-in actions only "+angel);
                    var reopened=new Shell(saved);
                    try{
                        reopened.Draw();
                        var next=LayoutRoot((FrameworkElement)reopened.Content);
                        Check(!ContainsText(next,Lang.T("Выберите сторону")) && ContainsText(next,Lang.T("Добавьте первый профиль")),
                            "restart before sign-in keeps the chosen side "+angel);
                    }finally{reopened.Close();}
                }finally{
                    shell.QuitTestWindow();Lang.Russian=true;
                    if(File.Exists(db.Db))File.Delete(db.Db);
                }
            }
        }
        static void WeeklyFoldChecks(string dir){
            var db=new Store(dir,dir,true);
            var s=db.S;
            var a=Sample("1","Zero week",90,0);
            var b=Sample("2","Short only",0,91);
            var c=Sample("3","Both spent",0,0);
            var d=Sample("4","Unknown week",-1,-1);
            s.Profiles.AddRange(new[]{a,b,c,d});s.Active=a.Id;a.Pinned=true;
            s.Options.AnimateCharacter=false;
            var shell=new Shell(db);
            try{
                foreach(bool ru in new[]{true,false})foreach(bool dense in new[]{false,true}){
                    Lang.Russian=ru;s.Options.Dense=dense;
                    s.Character=new CharacterProgress{BranchChosen=true,Angel=!ru,HellXP=2025,AngelXP=2025};
                    s.Options.ProgressStyle=!dense;
                    shell.Draw();
                    var root=LayoutRoot((FrameworkElement)shell.Content);
                    var fold=AuditButton(shell,"WeeklyExhaustedToggle");
                    var label=AutomationProperties.GetName(fold);
                    Check(Buttons(root).Count(x=>AutomationProperties.GetName(x)==Lang.T("Параметры профиля"))==2 &&
                        ContainsText(root,b.Name) && ContainsText(root,d.Name) && !ContainsText(root,c.Name) &&
                        label.Contains("2") && label.Contains(Lang.T("Показать")) && fold.ActualWidth>450,
                        "weekly group includes the current pin and both-zero row, short and unknown stay visible "+ru+"/"+dense);
                    shell.BeginTestRead();
                    Click(fold);
                    Check(!shell.EndTestRead(false),"weekly disclosure does not interrupt a scheduled read");
                    shell.Draw();
                    root=LayoutRoot((FrameworkElement)shell.Content);
                    var selected=Buttons(root).Where(x=>AutomationProperties.GetName(x)==Lang.T("Выбрать")).ToArray();
                    Check(ContainsText(root,c.Name) && selected.Length==3 && (string)selected.Last().ToolTip=="Ctrl + Alt + 3" &&
                        AutomationProperties.GetName(AuditButton(shell,"WeeklyExhaustedToggle")).Contains(Lang.T("Скрыть")) &&
                        s.Active=="1" && a.Pinned && String.Join("",s.Profiles.Select(p=>p.Id))=="1234",
                        "expanded state survives redraw and leaves pin, shortcuts, active profile and order unchanged "+ru+"/"+dense);
                    Press(shell,"WeeklyExhaustedToggle");
                }
                b.Week=d.Week=0;shell.Draw();
                var button=AuditButton(shell,"WeeklyExhaustedToggle");
                Check(AutomationProperties.GetName(button).Contains("4") && !ContainsText((FrameworkElement)shell.Content,c.Name),
                    "all exhausted still leaves one accessible group");
                Click(button);
                Check(ContainsText(LayoutRoot((FrameworkElement)shell.Content),c.Name),"all exhausted rows remain accessible on demand");
                foreach(var p in s.Profiles)p.Week=90;
                shell.Draw();
                Check(!Buttons(LayoutRoot((FrameworkElement)shell.Content)).Any(x=>AutomationProperties.GetAutomationId(x)=="WeeklyExhaustedToggle"),
                    "no stale disclosure after full recovery");
                c.Week=0;shell.Draw();
                Check(AutomationProperties.GetItemStatus(AuditButton(shell,"WeeklyExhaustedToggle"))==Lang.T("Свёрнуто"),
                    "a new exhausted group starts collapsed after a complete recovery");
            }finally{shell.Close();Lang.Russian=true;}
        }
        static void Layout(string dir){
            var db=new Store(dir,dir,true);
            Start.Mock(db);
            var s=db.S;
            var shell=new Shell(db){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
            try{
                shell.Show();Flush(shell);
                Check(shell.TestMeter(s.Profiles[0],true),"5-hour bar ends the meter, with countdown above and exact reset in tooltip");
                Check(shell.TestMeter(s.Profiles[0],false),"weekly bar ends the meter, with countdown above and exact reset in tooltip");
                Check(Find(shell,"Продолжить").Length==0 && Find(shell,"Убрать из очереди").Length==0 && s.Active=="1","no recovery controls on the dashboard");
                var exhausted=s.Profiles[2];
                exhausted.Week=0;exhausted.WeekAt=J.Now+51000;exhausted.Checked=J.Now;
                shell.Draw();Flush(shell);
                Check(!ContainsText((DependencyObject)shell.Content,exhausted.Name) && FindId(shell,"WeeklyExhaustedToggle").Length==1 &&
                    AutomationProperties.GetItemStatus(FindId(shell,"WeeklyExhaustedToggle").Single())==Lang.T("Свёрнуто"),
                    "weekly-exhausted profiles are collapsed by default");
                Click(FindId(shell,"WeeklyExhaustedToggle").Single());
                Flush(shell);
                Check(ContainsText((DependencyObject)shell.Content,exhausted.Name) &&
                    AutomationProperties.GetItemStatus(FindId(shell,"WeeklyExhaustedToggle").Single())==Lang.T("Развёрнуто"),
                    "weekly-exhausted profiles expand on demand");
                Click(FindId(shell,"WeeklyExhaustedToggle").Single());
                Flush(shell);
                Check(!ContainsText((DependencyObject)shell.Content,exhausted.Name),"weekly-exhausted profiles collapse again");
                exhausted.Week=12;exhausted.Checked=J.Now;shell.Draw();Flush(shell);
                Check(ContainsText((DependencyObject)shell.Content,exhausted.Name) &&
                    FindId(shell,"WeeklyExhaustedToggle").Length==0,"a restored weekly balance automatically returns the profile");
                double three=shell.ActualHeight;
                Console.WriteLine("Three / overflow: "+three+" / "+shell.Overflow);
                Check(three>475 && (shell.Overflow<=2 || three>=SystemParameters.WorkArea.Height-26),"fits three demo profiles");
                Check(Find(shell,"Сохранить текущий").Length==0 && Find(shell,"Перейти").Length==1 &&
                    Find(shell,"Вернуться").Length==0,"avoid duplicate actions in recommendation");
                Click(Find(shell,"Перейти").Single());
                Check(s.Active=="2" && Find(shell,"Перейти").Length==0 && Find(shell,"Вернуться").Length==1,"demo only: suggestion and active state");
                Click(Find(shell,"Вернуться").Single());
                Check(s.Active=="1","demo return");
                shell.BeginTestRead();
                var tab=Find(shell,"Настройки").Single();
                Check(tab.IsEnabled,"navigation stays enabled during scheduled reads");
                Click(tab);
                Check(shell.Page==2 && Find(shell,"Отменить").Length==0,"settings opens immediately during scheduled reads");
                Click(Find(shell,"Оформление").Single());
                Check(shell.Page==1 && !shell.EndTestRead(false),"tab navigation leaves the scheduled read running");
                shell.TestProfiles();Flush(shell);
                shell.BeginTestRead();
                Click(Find(shell,"Перейти").Single());
                Check(shell.EndTestRead(true) && s.Active=="1","expired switch action is discarded");
                var pin=Find(shell,"Закрепить профиль").Last();
                Click(pin);
                Check(Order(s)=="312" && Find(shell,"Открепить профиль").Length==1,"pin a row with one click");
                var sort=Find(shell,"Сортировка · Вручную").Single();
                var menu=shell.TestMenu(sort);
                menu.ApplyTemplate();
                menu.Measure(new Size(230,400));
                menu.Arrange(new Rect(menu.DesiredSize));menu.UpdateLayout();
                Check(menu.Items.Count==4 && menu.DesiredSize.Height>=110,"four layout-ready sort items");
                ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Order(s)=="321" && Find(shell,"Сортировка · По остатку").Length==1,"sort control updates the view");
                var choices=Find(shell,"Выбрать");
                Check(choices.Length==2 && (string)choices[0].ToolTip=="Ctrl + Alt + 3","sorted row still shows original shortcut");
                Click(Find(shell,"Открепить профиль").Single());
                Check(Order(s)=="213","unpin within sorted list");
                s.Profiles[1].Error="Нет свежих данных";shell.Draw();
                Check(Find(shell,"Обновить лимиты профиля").Length==1 && Find(shell,"Выбрать").Length==2,"retry is local and does not hide profile selection");
                shell.TestConflict(true);
                Check(Find(shell,"Выбрать").Length==0 && Find(shell,"Добавить").Length==0 &&
                    Find(shell,"Перейти").Length==0 && Find(shell,"Проверить").Length==1,"conflict hides unavailable actions");
                shell.TestConflict(false);
                s.Profiles.RemoveRange(1,2);shell.Draw();Flush(shell);
                Console.WriteLine("One / overflow: "+shell.ActualHeight+" / "+shell.Overflow);
                Check(shell.ActualHeight<three && shell.Overflow<=2,"shrinks for one profile");
                Check(Find(shell,"Закрепить профиль").Length==0 && !Find(shell,"Сортировка · По остатку").Any(),"hide sorting and pins for one row");
                shell.Height=550;Flush(shell);shell.Draw();Flush(shell);
                Check(Math.Abs(shell.ActualHeight-550)<2,"clock redraw respects manual height");
                s.Active="";shell.Draw();
                Check(Find(shell,"Сохранить текущий").Length==1,"save returns for an unsaved account");
                for(int i=1;i<=19;i++)s.Profiles.Add(Sample("n"+i,"Test profile "+i,80,40));
                shell.Draw();Flush(shell);
                Console.WriteLine("Twenty / overflow: "+shell.ActualHeight+" / "+shell.Overflow);
                Check(shell.ActualHeight<=SystemParameters.WorkArea.Height && shell.Overflow>0,"long list stays on screen and scrolls");
                shell.TestAppearance();Flush(shell);
                Check(Find(shell,"Высота по числу профилей").Length==1,"auto-height setting exists");
                Click(Find(shell,"Высота по числу профилей").Single());
                shell.Height=570;shell.TestProfiles();Flush(shell);
                Check(!s.Options.AutoHeight && Math.Abs(shell.ActualHeight-570)<2,"manual mode remains stable");
            }finally{shell.Close();}
        }
        [STAThread] public static int Main(string[] args){
            Lang.Russian=true;
            string dir=Path.Combine(Path.GetTempPath(),"dashboard-"+Guid.NewGuid().ToString("N"));
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Store.SecureDirectory(dir);
                Audit(dir);
                if(!args.Contains("--audit")){
                    Model();WeeklyOrderChecks();WeeklyAvatarChecks(dir);Persistence(dir);IndicatorChecks();OverlayChecks(dir);WeeklyPanelChecks(dir);
                    TrayWindowChecks(dir);InitialPathChecks(dir);WeeklyFoldChecks(dir);Layout(dir);BannerTests(dir);
                }
                app.Shutdown();
                Console.WriteLine("Passed "+passed);return 0;
            }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
            finally{if(Directory.Exists(dir))Directory.Delete(dir,false);}
        }
    }
}
#endif
