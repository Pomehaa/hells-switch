#if DIRECTORY_CHECKS
using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace Orbit {
    sealed partial class Shell {
        internal void TestMode(bool night){Theme();SetMode(night);}
        internal bool TestThemeBusy {get{return busy;}}
        internal bool TestThemeCanceled {get{return pending!=null && pending.IsCancellationRequested;}}
        internal void TestThemeWork(bool background,ManualResetEventSlim done){
            Work("Theme test",ct=>{done.Wait(TimeSpan.FromSeconds(5),ct);return "Finished";},background);
        }
        internal void RenderTest(bool masked,DirectoryEntry[] demoEntries=null){
            if(db.Demo)directory=demoEntries;
            S.Options.HideMail=masked;
            Go(2);
            LayoutTest((FrameworkElement)Content);
            DirectoryChecks.Click((FrameworkElement)Content,"Открыть список");
            LayoutTest((FrameworkElement)Content);
        }
        internal void TestHome(){
            Go(0);
            LayoutTest((FrameworkElement)Content);
        }
        internal static void LayoutTest(FrameworkElement root){
            root.Measure(new Size(830,540));
            root.Arrange(new Rect(0,0,830,540));
            root.UpdateLayout();
        }
        internal DirectoryEntry[] TestRows {get{return directory;}}
        internal string TestStatus {get{return status;}}
        internal FrameworkElement TestPrompt(DirectoryEntry entry,Action<bool> respond){
            var prompt=RemovalPrompt(entry,respond);
            LayoutTest(prompt);
            return prompt;
        }
        internal void TestClick(string name,Func<DirectoryEntry,bool> answer){
            confirmRemoval=answer;
            try{
                var root=(FrameworkElement)Content;
                LayoutTest(root);
                DirectoryChecks.Click(root,name);
            }finally{confirmRemoval=ConfirmRemoval;}
        }
    }
    static class DirectoryChecks{
        static void Check(bool ok,string name){
            if(!ok)throw new Exception(name);
            Console.WriteLine("OK "+name);
        }
        static IEnumerable<string> Labels(DependencyObject node){
            if(node is TextBlock)yield return ((TextBlock)node).Text;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
                foreach(string text in Labels(VisualTreeHelper.GetChild(node,i)))yield return text;
            }
        }
        static IEnumerable<Button> Buttons(DependencyObject node){
            if(node is Button)yield return (Button)node;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var button in Buttons(VisualTreeHelper.GetChild(node,i)))yield return button;
        }
        internal static void Click(FrameworkElement root,string name){
            var button=Buttons(root).Single(b=>AutomationProperties.GetName(b)==name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void ClickId(Shell shell,string id){
            var button=Buttons((FrameworkElement)shell.Content).Single(b=>AutomationProperties.GetAutomationId(b)==id);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static bool HasButton(Shell shell,string name){
            return Buttons((FrameworkElement)shell.Content).Any(b=>AutomationProperties.GetName(b)==name);
        }
        static Button ThemeButton(Shell shell,string name){
            var root=(FrameworkElement)shell.Content;
            Shell.LayoutTest(root);
            return Buttons(root).Single(b=>AutomationProperties.GetName(b)==name);
        }
        static bool HitsButton(Shell shell,Button button,double x){
            // This test uses an offscreen visual tree, without an input source.
            var root=(FrameworkElement)shell.Content;
            var point=button.TranslatePoint(new Point(x,button.ActualHeight/2),root);
            var result=VisualTreeHelper.HitTest(root,point);
            var hit=result==null?null:result.VisualHit;
            while(hit!=null && hit!=button)hit=VisualTreeHelper.GetParent(hit);
            return hit==button;
        }
        static void ThemeWhileBusy(Store fixture,bool background){
            const string sun="Светлая тема",moon="Тёмная тема";
            var shell=new Shell(fixture);
            shell.TestHome();
            // Theme controls live on the Appearance page. The title bar no
            // longer duplicates them on every page.
            shell.Page=1;shell.Draw();
            var title=background?"background":"foreground";
            using(var done=new ManualResetEventSlim()){
                shell.TestThemeWork(background,done);
                try{
                    var target=ThemeButton(shell,sun);
                    Check(shell.TestThemeBusy && target.IsEnabled && ThemeButton(shell,moon).IsEnabled,
                        title+" keeps theme buttons enabled");
                    Check(HitsButton(shell,target,2) && HitsButton(shell,target,target.ActualWidth/2) && HitsButton(shell,target,target.ActualWidth-2),
                        title+" accepts clicks across the entire sun button");
                    target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(!shell.TestThemeCanceled && AutomationProperties.GetItemStatus(target).Contains("Тема сменится"),
                        title+" acknowledges the click without cancelling the active operation");
                    Check(fixture.S.Options.Night && new Store(fixture.Root,fixture.Root).S.Options.Night,
                        title+" leaves saved theme untouched while busy");
                    ThemeButton(shell,moon).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(AutomationProperties.GetItemStatus(ThemeButton(shell,moon))=="Выбрана",title+" can cancel pending theme");
                    ThemeButton(shell,sun).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }finally{
                    done.Set();
                    var until=DateTime.UtcNow.AddSeconds(6);
                    while(shell.TestThemeBusy && DateTime.UtcNow<until)
                        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));
                }
                Check(!shell.TestThemeBusy && !fixture.S.Options.Night && fixture.S.Options.Theme==2 &&
                    AutomationProperties.GetItemStatus(ThemeButton(shell,sun))=="Выбрана",title+" applies last theme request");
                var saved=new Store(fixture.Root,fixture.Root).S.Options;
                Check(!saved.Night && saved.Theme==2 && saved.Background=="#FFF0EB",title+" saves the selected custom light palette");
                ThemeButton(shell,moon).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(fixture.S.Options.Night && fixture.S.Options.Background=="#12101A",title+" keeps the custom dark palette");
            }
        }
        static bool HomeIsClean(Shell shell){
            return !Labels((FrameworkElement)shell.Content).Any(t=>t.Contains("Account Switcher") ||
                t.Contains("Импортированные адреса") || t.Contains("Пример ") || t=="Нужен вход") &&
                !HasButton(shell,"Открыть список") && !HasButton(shell,"Очистить список") &&
                !HasButton(shell,"Удалить запись № 1 из списка");
        }
        static void CheckRemoval(string test,DirectoryEntry[] entries){
            const string first="Удалить запись № 1 из списка",third="Удалить запись № 3 из списка",all="Очистить список";
            var file=Path.Combine(test,ProfileDirectory.FileName);
            var original=File.ReadAllBytes(file);
            var store=new Store(test,test);
            try{
                var shell=new Shell(store);
                shell.TestHome();
                Check(shell.TestRows.Length==0 && HomeIsClean(shell) &&
                    !HasButton(shell,"Сохранить текущий") && !HasButton(shell,"Войти в браузере") &&
                    Labels((FrameworkElement)shell.Content).Contains("Выберите сторону"),
                    "empty home asks for a side before sign-in without loading the old address book");
                ClickId(shell,"InitialPathHell");
                ClickId(shell,"ConfirmInitialPath");
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(HasButton(shell,"Сохранить текущий") && HasButton(shell,"Войти в браузере"),
                    "choosing a side reveals the sign-in actions");
                Click((FrameworkElement)shell.Content,"Настройки");
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(shell.TestRows.Length==0 && HasButton(shell,"Открыть список") && !HasButton(shell,all),
                    "settings show a single entry point without loading addresses");
                Click((FrameworkElement)shell.Content,"Открыть список");
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(Buttons((FrameworkElement)shell.Content).Count(b=>AutomationProperties.GetName(b).StartsWith("Удалить запись №"))==7,"one trash button per row without saved profiles");
                bool asked=false;
                shell.TestClick(all,entry=>{asked=entry==null;return false;});
                Check(asked && File.ReadAllBytes(file).SequenceEqual(original),"cancel clear leaves address book unchanged");
                Click((FrameworkElement)shell.Content,"К настройкам");
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(shell.TestRows.Length==0 && HasButton(shell,"Открыть список") && !HasButton(shell,all),"back closes list and releases imported addresses");
                store.S.Profiles.Add(new Profile{Id="1",Name="Test",Mail=entries[0].Mail});
                store.S.Active="1";
                store.Save();
                var profiles=File.ReadAllBytes(store.Db);
                shell.RenderTest(false);
                Click((FrameworkElement)shell.Content,"Профили");
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(HomeIsClean(shell) && HasButton(shell,"Добавить") && shell.TestRows.Length==0 &&
                      Labels((FrameworkElement)shell.Content).Count(l=>l==entries[0].Mail)==1,
                      "saved profile appears once after leaving imported addresses");
                shell.RenderTest(true);
                bool? reply=null;
                var prompt=shell.TestPrompt(shell.TestRows[2],yes=>reply=yes);
                var labels=Labels(prompt).ToArray();
                Check(labels.Contains("Профиль 3") && !labels.Any(l=>l.Contains("@")||l.Contains("Пример")),"masked confirmation hides imported details");
                Check(Buttons(prompt).Single(b=>b.IsDefault).IsCancel,"cancel is the default in the confirmation");
                Click(prompt,"Отмена");
                Check(reply==false,"cancel button rejects the removal");
                Click(prompt,"Удалить запись");
                Check(reply==true,"row confirmation button accepts the removal");
                reply=null;
                var clearPrompt=shell.TestPrompt(null,yes=>reply=yes);
                Click(clearPrompt,all);
                Check(reply==true && Labels(clearPrompt).Any(l=>l.Contains("(7)")),"clear prompt includes the size of the list");
                asked=false;
                shell.TestClick(third,entry=>{asked=entry.Mail==entries[2].Mail;return false;});
                Check(asked && shell.TestRows.Length==7 && File.ReadAllBytes(file).SequenceEqual(original),"cancel third row leaves bytes and view unchanged");
                using(var guard=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    shell.TestClick(third,entry=>true);
                    Check(shell.TestRows.Length==7 && shell.TestStatus!="" && File.ReadAllBytes(file).SequenceEqual(original),"locked file cannot cause a partial removal");
                    shell.TestClick(all,entry=>true);
                    Check(shell.TestRows.Length==7 && File.Exists(file),"locked file cannot cause a partial clear");
                }
                var stale=new Shell(store);
                stale.RenderTest(false);
                shell.TestClick(third,entry=>entry.Mail==entries[2].Mail);
                var fresh=new Shell(new Store(test,test));
                fresh.RenderTest(false);
                Check(fresh.TestRows.Select(r=>r.Mail).SequenceEqual(entries.Where((r,i)=>i!=2).Select(r=>r.Mail)),"remove one, keep order across restart");
                Check(!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains(entries[0].Mail),"updated address book stays encrypted");
                stale.TestClick(all,entry=>true);
                Check(stale.TestStatus.Contains("изменился") && ProfileDirectory.Read(test).Length==6,"stale window cannot discard later changes");
                shell.TestClick(first,entry=>entry.Mail==entries[0].Mail);
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(Labels((FrameworkElement)shell.Content).Contains("0 из 5 добавлено") && store.S.Profiles.Count==1 && store.S.Active=="1","remove matched row and refresh counter, keep active profile");
                shell.TestClick(all,entry=>entry==null);
                Shell.LayoutTest((FrameworkElement)shell.Content);
                Check(!File.Exists(file) && shell.Page==2 && !HasButton(shell,"Открыть список") && !HasButton(shell,all) &&
                      Labels((FrameworkElement)shell.Content).Contains("Хранение"),"clear returns to settings and removes obsolete controls");
                var restart=new Shell(new Store(test,test));
                restart.TestHome();
                Check(HomeIsClean(restart) && HasButton(restart,"Добавить"),"after restart the saved profile is still on the clean home page");
                Check(File.ReadAllBytes(store.Db).SequenceEqual(profiles),"saved profile file remains byte-identical");
                File.WriteAllBytes(file,original);
                var empty=new Shell(new Store(test,test,true));
                empty.RenderTest(false,entries);
                empty.TestClick(all,entry=>true);
                Check(empty.TestRows.Length==0 && File.ReadAllBytes(file).SequenceEqual(original),"demo actions never touch disk");
                var one=entries.Take(1).ToArray();
                ProfileDirectory.CommitRemoval(test,entries,one);
                var last=new Shell(store);
                last.RenderTest(false);
                last.TestClick(first,entry=>true);
                Check(!File.Exists(file) && last.TestRows.Length==0 && File.ReadAllBytes(store.Db).SequenceEqual(profiles),"last row removal clears only the imported list");
            }finally{if(File.Exists(store.Db))File.Delete(store.Db);}
        }
        [STAThread] public static int Main(string[] args){
            Lang.Russian=true;
            try{
                if(args.Length==1 && args[0]=="--count"){
                    Console.WriteLine("Directory entries: "+ProfileDirectory.Read(Path.Combine(Windows.Local,"OrbitCodex")).Length);
                    return 0;
                }
                var test=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
                Store.SecureDirectory(test);
                var file=Path.Combine(test,ProfileDirectory.FileName);
                try{
                    var entries=Enumerable.Range(1,7).Select(i=>new DirectoryEntry{Name="Пример "+i,Mail="demo"+i+"@example.org"}).ToArray();
                    var clear=Encoding.UTF8.GetBytes(J.Json().Serialize(entries));
                    File.WriteAllBytes(file,ProtectedData.Protect(clear,Encoding.UTF8.GetBytes("Orbit.ProfileDirectory.v1"),DataProtectionScope.CurrentUser));
                    Check(J.Json().Serialize(ProfileDirectory.Read(test))==J.Json().Serialize(entries),"round trip, order, Cyrillic");
                    bool rejected=false;
                    try{ProfileDirectory.Validate(new[]{entries[0],new DirectoryEntry{Name="Alt",Mail="DEMO1@EXAMPLE.ORG"}});}
                    catch(FormatException){rejected=true;}
                    Check(rejected,"duplicate addresses rejected");
                    CheckRemoval(test,entries);
                    File.WriteAllBytes(file,new byte[]{1,2,3});
                    rejected=false;
                    try{ProfileDirectory.Read(test);}catch(CryptographicException){rejected=true;}
                    Check(rejected,"invalid encrypted file rejected");
                    var broken=new Shell(new Store(test,test));
                    broken.TestHome();
                    Check(HomeIsClean(broken) && broken.TestStatus=="","damaged imported address book has no impact on home");
                    broken.RenderTest(false);
                    Check(broken.TestStatus.Contains("Не удалось открыть список") && !HasButton(broken,"Очистить список"),"unreadable list is reported only when opened");
                    var store=new Store(test,test,true);
                    var shell=new Shell(store);
                    shell.RenderTest(false,entries);
                    var labels=Labels((DependencyObject)shell.Content).ToList();
                    Check(labels.Count(l=>l=="Нужен вход")==7 && entries.All(x=>labels.Contains(x.Mail) && labels.Contains(x.Name)),"seven pending rows");
                    Check(store.S.Profiles.Count==0,"no active profiles created");
                    store.S.Profiles.Add(new Profile{Id="1",Name="Test",Mail="DEMO1@EXAMPLE.ORG"});
                    shell.RenderTest(true,entries);
                    labels=Labels((DependencyObject)shell.Content).ToList();
                    Check(labels.Count(l=>l=="Нужен вход")==6 && labels.Count(l=>l=="Добавлен")==1,"one address matched");
                    Check(!labels.Any(l=>l.Contains("@")||l.Contains("Пример")),"privacy setting hides names and emails");
                    // This store has no profiles. Exercise persistence inside the isolated test directory only.
                    var fixture=new Store(test,test);
                    try{
                        fixture.S.Options=J.Json().Deserialize<Settings>("{\"Theme\":2,\"Accent\":\"#C90030\",\"Background\":\"#FFF0EB\",\"Ink\":\"#250818\",\"Surface\":\"#FFFDFD\"}");
                        new Shell(fixture).TestMode(true);
                        var again=new Store(test,test);
                        Check(again.S.Options.Night && again.S.Options.OtherPalette.Index==2,"restart keeps the dark selection and light preset");
                        again.S.Options.Accent="#FD7728";
                        again.S.Options.Background="#12101A";
                        new Shell(again).TestMode(false);
                        var day=new Store(test,test);
                        var current=day.S.Options;
                        Check(current.Theme==2 && !current.Night && current.Accent=="#C90030" && current.Background=="#FFF0EB" &&
                              current.Surface=="#FFFDFD" && current.Ink=="#250818","restored all customised light colours");
                        new Shell(day).TestMode(true);
                        var night=new Store(test,test).S.Options;
                        Check(night.Night && night.Accent=="#FD7728" && night.Background=="#12101A","restored customised dark colours");
                        var context=SynchronizationContext.Current;
                        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                        try{
                            ThemeWhileBusy(new Store(test,test),false);
                            ThemeWhileBusy(new Store(test,test),true);
                        }finally{SynchronizationContext.SetSynchronizationContext(context);}
                    }finally{if(File.Exists(fixture.Db))File.Delete(fixture.Db);}
                }finally{
                    if(File.Exists(file))File.Delete(file);
                    Directory.Delete(test,false);
                }
                return 0;
            }catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message);return 1;}
        }
    }
}
#endif
