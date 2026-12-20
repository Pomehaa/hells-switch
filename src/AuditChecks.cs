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

namespace Orbit {
    sealed partial class Shell {
        internal void TestPathPrompt(Func<CharacterProgress,bool> decide){confirmNextPath=decide;}
        internal FrameworkElement TestEditPanel(Window owner,Profile p){return EditPanel(owner,p);}
        internal void TestRemove(Profile p){RemoveProfile(p);}
        internal void TestTrack(){Track();}
    }
    static partial class DashboardChecks {
        static FrameworkElement LayoutRoot(FrameworkElement root){
            var size=new Size(1060,740);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            return root;
        }
        static Button AuditButton(FrameworkElement ui,string key){
            return Buttons(LayoutRoot(ui)).Single(b=>AutomationProperties.GetAutomationId(b)==key || AutomationProperties.GetName(b)==key);
        }
        static Button AuditButton(Shell shell,string key){return AuditButton((FrameworkElement)shell.Content,key);}
        static void Press(Shell shell,string key){Click(AuditButton(shell,key));}
        static IEnumerable<T> Nodes<T>(DependencyObject item) where T:DependencyObject{
            if(item is T)yield return (T)item;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
                foreach(var child in Nodes<T>(VisualTreeHelper.GetChild(item,i)))yield return child;
        }
        // WPF fixtures use only synthetic data and a unique temporary store.
        static void Audit(string dir){
            var failures=new List<string>();
            Action<bool,string> expect=(ok,detail)=>{
                if(ok)Check(true,detail);
                else{Console.WriteLine("FAIL "+detail);failures.Add(detail);}
            };
            var db=new Store(dir,dir,true);
            Start.Mock(db);
            var s=db.S;
            s.Character.PendingXP=114;
            var shell=new Shell(db){Page=3};
            shell.Draw();
            try{
                Press(shell,"PathHell");
                shell.BeginTestRead();
                Press(shell,"ConfirmPath");
                var other=AuditButton(shell,"PathAngel");
                if(other.IsEnabled)Click(other);
                shell.EndTestRead(false);
                expect(!s.Character.BranchChosen || !s.Character.Angel,"a delayed confirmation never commits another path");
                s.Character=new CharacterProgress{PendingXP=114};
                shell.Draw();
                Press(shell,"PathAngel");shell.BeginTestRead();
                Press(shell,"ConfirmPath");
                s.Character.PendingXP+=7;
                shell.EndTestRead(false);
                expect(s.Character.BranchChosen && s.Character.Angel && s.Character.XP==121,"confirmed path includes XP received during the last read");
                shell.BeginTestRead();
                Press(shell,"CharacterStage1");
                bool immediate=Nodes<CharacterPortrait>(LayoutRoot((FrameworkElement)shell.Content))
                    .Any(p=>AutomationProperties.GetName(p)==Lang.T("@stage.angel.01.name.ru"));
                bool interrupted=shell.EndTestRead(false);
                expect(immediate && !interrupted,"stage preview is immediate and does not cancel quota polling");
                shell.BeginTestRead();
                Press(shell,"CharacterStage7");
                bool hidden=!Nodes<CharacterPortrait>(LayoutRoot((FrameworkElement)shell.Content)).Any();
                interrupted=shell.EndTestRead(false);
                expect(hidden && !interrupted && s.Character.XP==121,"locked stage previews are immediate and leave XP unchanged");
                shell.BeginTestRead();
                Press(shell,"К персонажу");
                interrupted=shell.EndTestRead(false);
                expect(!interrupted && Nodes<CharacterPortrait>(LayoutRoot((FrameworkElement)shell.Content)).Count()==1,"back to character does not interrupt a read");
                s.Character=new CharacterProgress{PendingXP=500};shell.Draw();
                Press(shell,"PathHell");shell.BeginTestRead();Press(shell,"ConfirmPath");shell.EndTestRead(true);
                expect(!s.Character.BranchChosen && s.Character.XP==500,"expired confirmation cannot commit any choice");
                int prompts=0;
                var finished=s.Character=new CharacterProgress{PendingXP=2047}.Choose(false);
                s.Options.CharacterForm=3;shell.Draw();
                shell.TestPathPrompt(c=>{prompts++;return true;});
                shell.BeginTestRead();Press(shell,"StartOtherPath");shell.EndTestRead(true);
                expect(prompts==0 && s.Character==finished && s.Options.CharacterForm==3,"expired path restart is dropped");
                shell.BeginTestRead();Press(shell,"StartOtherPath");
                s.Character=new CharacterProgress{PendingXP=2110}.Choose(true);
                shell.EndTestRead(false);
                expect(prompts==0 && s.Character.Angel && s.Character.XP==2110,"a queued path action cannot reset a different character");
                shell.Draw();
                shell.BeginTestRead();Press(shell,"StartOtherPath");
                s.Character.AngelXP+=4;
                shell.EndTestRead(false);
                expect(prompts==1 && !s.Character.Angel && s.Character.XP==0 && s.Options.CharacterForm==0 &&
                    s.Character.BestAngelXP==2114 && s.Active=="1","pending read commits the latest score before exactly one restart");
                s.Character.HellXP=2025;shell.Draw();
                shell.BeginTestRead();Press(shell,"SwitchPathHell");
                expect(!shell.EndTestRead(false) && !s.Character.Angel,"clicking selected path never interrupts a read");
                shell.BeginTestRead();Press(shell,"SwitchPathAngel");
                s.Character.HellXP+=5;
                shell.EndTestRead(false);
                expect(prompts==1 && s.Character.Angel && s.Character.XP==2114 && s.Character.HellXP==2030 &&
                    s.Active=="1","queued free switch keeps the last delta on the original path");
                shell.BeginTestRead();Press(shell,"SwitchPathHell");
                s.Character=new CharacterProgress{PendingXP=2100}.Choose(true);
                shell.EndTestRead(false);
                expect(prompts==1 && s.Character.Angel && s.Character.XP==2100 && !s.Character.BothCompleted,
                    "stale free switch can never trigger a restart");
            }finally{shell.Close();}

            foreach(bool russian in new[]{true,false}){
                Lang.Russian=russian;
                AuditRefresh(expect,russian);
                var p=Sample("one","One",100,0);
                expect(ProfileDisplay.OverlayRemaining(p)==0 && ProfileDisplay.OverlayWindow(p)==Lang.T("7 дней"),
                    "exhausted weekly allowance overrides a positive short indicator "+russian);
                p.Week=1;
                expect(ProfileDisplay.OverlayRemaining(p)==100 && ProfileDisplay.OverlayWindow(p)==Lang.T("5 часов"),
                    "positive weekly allowance leaves five-hour indicator unchanged "+russian);
                p.Blocked=true;p.BlockReason="budget";
                expect(ProfileDisplay.OverlayRemaining(p)==0 && ProfileDisplay.OverlayIndicator(p)==ProfileDisplay.Status(p),
                    "a budget block does not falsely label the short allowance as zero "+russian);
                p.Blocked=false;p.Error="Нужен повторный вход";p.Week=0;
                expect(ProfileDisplay.OverlayRemaining(p)<0 && ProfileDisplay.OverlayIndicator(p)==ProfileDisplay.Status(p),
                    "saved values cannot override an explicit sign-in error "+russian);
            }
            Lang.Russian=true;
            AuditFailedWrites(dir,expect);
            AuditReadings(expect);
            AuditPanelRestore(dir,expect);
            if(failures.Count>0)throw new Exception("Audit failures: "+failures.Count);
        }
        static void AuditRefresh(Action<bool,string> expect,bool russian){
            var updates=new UsageUpdates();
            var state=new State();
            var a=Sample("a","A",50,90);var b=Sample("b","B",50,90);
            state.Profiles.Add(a);state.Profiles.Add(b);
            var cancel=CancellationToken.None;
            string refreshed=Lang.T("Лимиты обновлены  ·  ");
            b.FiveAt=J.Now-1;
            var text=updates.Refresh(state,b,false,cancel,p=>{});
            expect(!text.StartsWith(refreshed) && text.Contains(Lang.T("Нет свежих данных")),"expired reply never reports manual success "+russian);
            text=updates.Refresh(state,null,false,cancel,p=>{
                if(p==a)throw new Notice(Lang.T("Нужен повторный вход"));
            });
            expect(text.Contains(Lang.T("Нужен повторный вход")) && text.Contains("0"+Lang.T(" из ")+"2"),
                "late stale reply cannot hide a prior error "+russian);
            b.FiveAt=J.Now+500;
            text=updates.Refresh(state,null,false,cancel,p=>{});
            expect(text.StartsWith(refreshed),"a complete refresh still reports success "+russian);
            b.Quota(J.Read("{\"rateLimits\":{\"primary\":{\"windowDurationMins\":300,\"usedPercent\":10}}}"));
            text=updates.Refresh(state,b,true,cancel,p=>{});
            expect(text==String.Format(Lang.T("У {0} из {1} профилей показаны сохранённые значения."),1,2),
                "mixed fresh and saved windows disclose cached values "+russian);
            int calls=0;
            using(var cts=new CancellationTokenSource()){
                bool canceled=false;
                try{updates.Refresh(state,null,false,cts.Token,p=>{calls++;cts.Cancel();});}
                catch(OperationCanceledException){canceled=true;}
                expect(calls==1 && canceled,"cancel prevents the next read "+russian);
            }
        }
        static void AuditReadings(Action<bool,string> expect){
            var p=new Profile();
            var c=new CharacterProgress().Choose(false);
            c.Observe(p,17,20000,19950);
            c.Observe(p,17,20004,20001);
            c.Observe(p,17,20009,20006);
            expect(c.XP==0,"a few seconds of reset drift cannot grant the same usage twice");
            c.Observe(p,16,20015,20010);
            expect(c.XP==1,"an extra point spent during reset drift counts once");
            c.Observe(p,98,38000,20016);c.Observe(p,98,38000,20017);
            expect(c.XP==3,"distinct new interval after reset drift credits only actual usage");
            p=new Profile();c=new CharacterProgress().Choose(true);
            c.Observe(p,10,30000,20000);c.Observe(p,10,30000,30000);
            c.Observe(p,100,48000,30002);c.Observe(p,92,48000,30004);
            expect(c.XP==8,"an expired snapshot is ignored and a real new interval accrues normally");
            p=new Profile();c=new CharacterProgress();
            c.Observe(p,100,20000,10000);
            c.Observe(p,90,0,11000);c.Observe(p,90,20000,12000);
            expect(c.XP==10 && !c.BranchChosen && p.CharacterWindow.Reset==20000,"temporary missing timer preserves the baseline");
            p=new Profile();c=new CharacterProgress().Choose(false);
            c.Observe(p,17,20000,19950);
            c.Observe(p,100,37998,19998);
            c.Observe(p,94,37998,20002);
            expect(c.XP==6,"slightly early replenishment cannot freeze the new XP counter");
        }
        static void AuditPanelRestore(string dir,Action<bool,string> expect){
            var store=new Store(dir,dir);
            Start.Mock(store);
            var shell=new Shell(store){ShowInTaskbar=false,ShowActivated=false};
            try{
                shell.InitPanelTest();Flush(shell);
                var previous=shell.TestPanel;
                previous.Close();Flush(shell);
                bool restored=false;
                try{
                    shell.TestTrack();Flush(shell);
                    var panel=shell.TestPanel;
                    restored=panel!=null && panel.IsVisible && Buttons(panel).Count==5;
                }catch(InvalidOperationException){}
                expect(restored,"title-bar panel can be recreated after its window is closed");
            }finally{
                shell.QuitTestWindow();
                if(File.Exists(store.Db))File.Delete(store.Db);
            }
        }
        static void AuditFailedWrites(string dir,Action<bool,string> expect){
            var store=new Store(dir,dir);
            Start.Mock(store);
            var s=store.S;
            s.Character=new CharacterProgress{PendingXP=110};
            store.Save();
            var shell=new Shell(store){Page=3};
            try{
                shell.Draw();
                using(var guard=File.Open(store.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                    Press(shell,"PathHell");Press(shell,"ConfirmPath");
                    expect(!s.Character.BranchChosen && s.Character.XP==110,"unwritable store leaves path and XP untouched");
                    shell.Page=2;shell.Draw();
                    Press(shell,"Анимация персонажа");
                    expect(s.Options.AnimateCharacter,"failed animation preference save rolls back in memory");
                    shell.Draw();Press(shell,"Скрывать почту");
                    expect(!s.Options.HideMail,"failed visibility toggle rolls back");
                    shell.Page=1;shell.Draw();
                    Press(shell,"Список");
                    expect(s.Options.Mode==0,"failed overlay choice rolls back");
                    var w=new Window();
                    var form=LayoutRoot(shell.TestEditPanel(w,s.Profiles[1]));
                    Click(AuditButton(form,"Выше"));
                    expect(s.Profiles[0].Id=="1" && s.Profiles[1].Id=="2","failed order change restores shortcut order");
                    w.Close();
                    var profile=s.Find("2");var name=profile.Name;
                    w=new Window();form=LayoutRoot(shell.TestEditPanel(w,profile));
                    Nodes<TextBox>(form).First().Text="Changed name";
                    Click(AuditButton(form,"Сохранить"));
                    expect(profile.Name==name,"failed profile edit restores original fields");
                    expect(Nodes<TextBox>(form).First().Text=="Changed name" && Nodes<TextBlock>(form)
                        .Any(t=>t.Text==J.Safe(new IOException())),"editor preserves draft and displays a failed save");
                    w.Close();
                    bool failed=false;
                    try{shell.TestRemove(profile);}catch(IOException){failed=true;}
                    expect(failed && s.Profiles[1]==profile && s.Previous==profile.Id,"failed deletion restores both position and previous selection");
                }
                store.Save();
                var reloaded=new Store(dir,dir).S;
                expect(!reloaded.Character.BranchChosen && reloaded.Character.XP==110 && reloaded.Options.AnimateCharacter &&
                    !reloaded.Options.HideMail && reloaded.Options.Mode==0 && reloaded.Profiles[0].Id=="1" && reloaded.Find("2").Name==Lang.T("Студия"),
                    "a later successful write cannot resurrect rejected edits");
                var target=s.Find("2");var retry=new Window();
                var edit=LayoutRoot(shell.TestEditPanel(retry,target));
                Nodes<TextBox>(edit).First().Text="Confirmed name";
                Click(AuditButton(edit,"Сохранить"));
                expect(new Store(dir,dir).S.Find("2").Name=="Confirmed name","a retried edit survives restart");
                shell.TestRemove(target);
                reloaded=new Store(dir,dir).S;
                expect(reloaded.Find("2")==null && reloaded.Previous=="" && reloaded.Active=="1","only a successful removal changes persisted selection");
            }finally{
                shell.QuitTestWindow();
                if(File.Exists(store.Db))File.Delete(store.Db);
            }
        }
    }
}
#endif
