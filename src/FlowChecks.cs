#if FLOW_CHECKS
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Orbit {
    sealed partial class Shell {
        internal Func<Profile,CancellationToken,string> testSwitch;
        internal Func<Profile,string> testRefresh;
        internal bool FlowIdle {get{return !busy;}}
        internal void FlowTick(bool poll=false){
            nextDetect=DateTime.MaxValue;
            if(poll)nextCheck=DateTime.MinValue;
            Tick();
        }
        internal void FlowRead(Profile p){RefreshAll(false,p);}
        internal void FlowBackground(Profile p){RefreshAll(true,p);}
        internal void FlowSelect(Profile p){Switch(p);}
    }

    static class FlowChecks {
        static int passed;
        static void Check(bool ok,string name){
            if(!ok)throw new Exception("FAIL "+name);
            Console.WriteLine("OK "+name);passed++;
        }
        static void Drain(Shell w){
            var until=DateTime.UtcNow.AddSeconds(5);
            do{
                w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                if(w.FlowIdle)return;
                Thread.Sleep(5);
            }while(DateTime.UtcNow<until);
            throw new TimeoutException("Fixture did not become idle");
        }
        static bool Manual(Settings s){
            return s.Continuation==0 && !s.ResumeOnReturn && !s.ResumeOnReset && !s.TestAutoResume &&
                !s.AutoResumeAfterSwitch && !s.AutoSwitchOnZero && !s.TestAutoSwitchOnZero && !s.ShowQueuedCounts;
        }
        static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject obj) where T:DependencyObject{
            if(obj is T)yield return (T)obj;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
                foreach(var child in Descendants<T>(VisualTreeHelper.GetChild(obj,i)))yield return child;
        }
        static FrameworkElement Paint(Shell w){
            var root=(FrameworkElement)w.Content;
            var size=new Size(1060,740);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            return root;
        }
        static void Press(Shell w,string id){
            var b=Descendants<Button>(Paint(w)).Single(item=>AutomationProperties.GetAutomationId(item)==id);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void CharacterReads(Shell w,State s,Profile a){
            Lang.Russian=true;
            s.Options.AnimateCharacter=false;
            s.Character=new CharacterProgress{PendingXP=22};
            w.Page=3;w.Draw();
            var picker=Paint(w);
            Press(w,"PathAngel");
            w.testRefresh=profile=>{s.Character.PendingXP++;return "fixture increment";};
            w.FlowBackground(a);Drain(w);
            Check(picker==Paint(w) && Descendants<TextBlock>(picker).Any(t=>t.Text=="Всего 23 XP") &&
                Descendants<Button>(picker).Any(b=>AutomationProperties.GetAutomationId(b)=="PathAngel" && AutomationProperties.GetItemStatus(b)=="Выбрано"),
                "quiet XP refresh preserves the unconfirmed selection and both live controls");
            Press(w,"ConfirmPath");
            var hero=Descendants<CharacterPortrait>(Paint(w)).Single();
            w.testRefresh=profile=>{s.Character.AngelXP++;return "fixture increment";};
            w.FlowBackground(a);Drain(w);
            Check(Descendants<CharacterPortrait>(Paint(w)).Single()==hero &&
                Descendants<TextBlock>(Paint(w)).Any(t=>t.Text=="Всего 24 XP"),"ordinary XP update keeps the same player");
            Press(w,"CharacterStage2");
            Check(!Descendants<CharacterPortrait>(Paint(w)).Any(),"unearned form is hidden before threshold");
            w.FlowBackground(a);Drain(w);
            Check(s.Character.Stage==2 && Descendants<CharacterPortrait>(Paint(w)).Count()==1 &&
                Descendants<TextBlock>(Paint(w)).Any(t=>t.Text=="@stage.angel.02.name.ru"),"crossing threshold reveals the selected stage after a background read");
            Press(w,"CharacterStage1");
            var preview=Descendants<CharacterPortrait>(Paint(w)).Single();
            w.FlowBackground(a);Drain(w);
            Check(preview==Descendants<CharacterPortrait>(Paint(w)).Single() && s.Character.XP==26 &&
                Descendants<TextBlock>(Paint(w)).Any(t=>t.Text=="Всего 26 XP"),"earlier form preview and total XP stay in sync");
            w.testRefresh=profile=>{throw new OperationCanceledException();};
            w.FlowBackground(a);Drain(w);
            Check(preview==Descendants<CharacterPortrait>(Paint(w)).Single() && s.Character.XP==26 && s.Active=="A",
                "canceling an update cannot change the path or preview");
            s.Character.AngelXP=2047;s.Options.CharacterForm=0;w.Draw();
            using(var release=new ManualResetEventSlim(false)){
                w.testRefresh=profile=>{
                    if(!release.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();
                    return "fixture finished";
                };
                w.FlowBackground(a);
                try{
                    Press(w,"CharacterStage6");Press(w,"CharacterStage3");
                    var page=Paint(w);
                    Check(!w.FlowIdle && s.Options.CharacterForm==0 &&
                        Descendants<TextBlock>(page).Any(t=>t.Text=="Активно эффектов · 3 из 10") &&
                        Descendants<Button>(page).Single(b=>AutomationProperties.GetAutomationId(b)=="CharacterStage1").IsEnabled &&
                        Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Выйти"),
                        "rapid changes repaint the entire theme and keep controls active during polling");
                }finally{release.Set();Drain(w);}
            }
            Check(s.Options.CharacterForm==3 && s.Character.XP==2047 &&
                Descendants<Button>(Paint(w)).All(b=>AutomationProperties.GetName(b)!="Отменить") &&
                Descendants<Button>(Paint(w)).Single(b=>AutomationProperties.GetAutomationId(b)=="CharacterStage2").IsEnabled,
                "the last selection commits without leaving a stale cancel action or frozen gallery");
            foreach(int page in new[]{2,1}){
                FrameworkElement opened=null;
                using(var release=new ManualResetEventSlim(false)){
                    w.testRefresh=profile=>{
                        if(!release.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();
                        return "fixture navigation";
                    };
                    w.FlowBackground(a);
                    try{
                        var tab=Descendants<Button>(Paint(w)).Single(b=>AutomationProperties.GetName(b)==(page==2?"Настройки":"Оформление"));
                        tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        opened=Paint(w);
                        Check(!w.FlowIdle && w.Page==page && Descendants<Button>(opened).All(b=>AutomationProperties.GetName(b)!="Отменить"),
                            "tab opens while the background request is still waiting");
                    }finally{release.Set();Drain(w);}
                }
                Check(opened==Paint(w) && Descendants<TextBlock>(opened).Any(t=>t.Text=="fixture navigation"),
                    "quiet completion updates the status without rebuilding an unchanged tab");
            }
        }
        [STAThread] static int Main(){
            string root=Path.Combine(Path.GetTempPath(),"manual-"+Guid.NewGuid().ToString("N"));
            string file=Path.Combine(root,"profiles.dpapi");
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                Store.SecureDirectory(root);
                var old=new {
                    Active="A",Previous="B",
                    Options=new {
                        Continuation=2, ResumeOnReturn=true, ResumeOnReset=true, TestAutoResume=true,
                        AutoResumeAfterSwitch=true, AutoSwitchOnZero=true, TestAutoSwitchOnZero=true,
                        ShowQueuedCounts=true, AutoPoll=true, Fast=true, Notify=false, Theme=4, Language="ru"
                    },
                    Profiles=new object[]{
                        new {Id="A", Name="Alpha", Five=0, Week=80, Checked=J.Now, Pinned=true,
                            Recovery=new {WaitFive=true, Pending=new[]{new {Thread="test",Turn="stopped"}}}},
                        new {Id="B", Name="Beta", Five=90, Week=95, Checked=J.Now}
                    }
                };
                var purpose=Encoding.UTF8.GetBytes("Orbit.Windows.v1");
                Store.Atomic(file,ProtectedData.Protect(Encoding.UTF8.GetBytes(J.Json().Serialize(old)),purpose,DataProtectionScope.CurrentUser));
                var db=new Store(root,root);
                var s=db.S;
                Check(Manual(new Settings()) && Manual(s.Options),"clean and legacy stores are manual-only");
                Check(s.Profiles.Count==2 && s.Active=="A" && s.Previous=="B" && s.Profiles[0].Pinned &&
                    s.Options.Theme==4 && s.Options.Language=="ru" && s.Options.AutoPoll,"keep profiles, selection, pin and display settings");
                db.Save();
                var saved=J.Read(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),purpose,DataProtectionScope.CurrentUser)));
                var options=saved.Obj("Options");
                Check(options.Num("Continuation",-1)==0 && new[]{"AutoSwitchOnZero","AutoResumeAfterSwitch","ResumeOnReset",
                    "ResumeOnReturn","TestAutoSwitchOnZero","TestAutoResume","ShowQueuedCounts"}.All(k=>object.Equals(false,options.Get(k))),
                    "explicitly save all old automatic settings as off");
                Check(!J.Json().Serialize(saved.Get("Profiles")).Contains("Recovery") && Manual(new Store(root,root).S.Options),
                    "remove obsolete queue metadata and stay manual after restart");
                var assembly=typeof(Shell).Assembly;
                Check(new[]{"Recovery","EntryRecovery","RecoveryQueue","ChatClicker","WindowsChatSurface"}.All(n=>assembly.GetType("Orbit."+n)==null),
                    "no recovery or clicker implementations in the build");
                var a=s.Find("A");var b=s.Find("B");
                var w=new Shell(db);
                int switches=0,reads=0;
                w.testSwitch=(p,ct)=>{
                    switches++;s.Previous=s.Active;s.Active=p.Id;
                    return "fixture selection";
                };
                w.testRefresh=p=>{reads++;p.Checked=J.Now;return "fixture usage";};
                w.Draw();
                for(int i=0;i<10;i++)w.FlowTick();
                Check(s.Best()==b && s.Active=="A" && switches==0 && w.FlowIdle,"five-hour zero recommends B but keeps A");
                Check(new UsageUpdates().Next(s,J.Now+20,false)==null,"no fast polling at zero");
                a.Five=60;a.Week=0;a.Checked=J.Now-400;
                w.FlowTick(true);Drain(w);
                Check(reads==1 && switches==0 && s.Active=="A","weekly zero after background refresh keeps A");
                a.Five=0;
                w.FlowRead(a);Drain(w);
                Check(reads==2 && switches==0 && s.Active=="A","both limits at zero after foreground refresh keep A");
                w.FlowSelect(b);Drain(w);
                for(int i=0;i<10;i++)w.FlowTick();
                Check(s.Active=="B" && s.Previous=="A" && switches==1 && reads==2,"manual selection runs exactly once");
                b.Five=0;w.FlowRead(b);Drain(w);
                b.Five=95;a.Week=90;a.Five=99;w.FlowRead(b);Drain(w);
                w.FlowTick();
                Check(s.Active=="B" && switches==1 && reads==4 && w.FlowIdle,"usage reset never triggers a switch or extra work");
                w.FlowSelect(a);Drain(w);w.FlowTick();
                Check(s.Active=="A" && switches==2 && reads==4 && w.FlowIdle,"returning to the previous account does not queue work");
                CharacterReads(w,s,a);
                Check(switches==2 && s.Active=="A","character views never trigger profile actions");
                app.Shutdown();
                Console.WriteLine("Passed "+passed);return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{
                if(File.Exists(file))File.Delete(file);
                if(Directory.Exists(root))Directory.Delete(root,false);
            }
        }
    }
}
#endif
