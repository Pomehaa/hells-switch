#if LANGUAGE_CHECKS
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.RegularExpressions;

namespace Orbit {
    sealed partial class Shell {
        internal void RenderLanguagePage(int page){Go(page);}
        internal string[] LanguageSortMenu(){
            return MakeSortMenu(new Button()).Items.OfType<MenuItem>().Select(i=>AutomationProperties.GetName(i)).ToArray();
        }
    }
    static class LanguageChecks {
        static int passed;
        static void Check(bool ok,string name){
            if(!ok)throw new Exception(name);
            Console.WriteLine("OK "+name);passed++;
        }
        static IEnumerable<DependencyObject> Tree(DependencyObject item){
            yield return item;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
                foreach(var child in Tree(VisualTreeHelper.GetChild(item,i)))yield return child;
        }
        static DependencyObject[] Render(Shell shell){
            var root=(FrameworkElement)shell.Content;
            root.Measure(new Size(830,740));
            root.Arrange(new Rect(0,0,830,740));root.UpdateLayout();
            return Tree(root).ToArray();
        }
        static string[] Names(Shell shell){
            return Render(shell).OfType<Button>().Select(b=>AutomationProperties.GetName(b)).ToArray();
        }
        static void Pick(Shell shell,string name){
            var button=Render(shell).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        [STAThread] public static int Main(){
            string root=Path.Combine(Path.GetTempPath(),"language-"+Guid.NewGuid().ToString("N"));
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var db=new Store(root,root);
                Check(db.S.Options.Language=="en" && !Lang.Russian,"default English on clean install");
                db.S.Options=J.Json().Deserialize<Settings>("{\"Theme\":2,\"Order\":1,\"Night\":false}");
                Lang.Apply(db.S.Options);
                Check(!Lang.Russian && db.S.Options.Order==ProfileOrder.Remaining,"older settings without language keep current preferences and use English");
                Lang.Apply(new Settings{Language="other"});
                Check(!Lang.Russian,"unknown language falls back to English");
                Start.Mock(db);db.Save();
                var shell=new Shell(db);
                try {
                    for(int i=0;i<=2;i++){
                        shell.RenderLanguagePage(i);
                        var texts=Render(shell).OfType<TextBlock>().Select(t=>t.Text).Where(s=>s!="Русский");
                        Check(!texts.Any(x=>Regex.IsMatch(x,"[А-Яа-яЁё]")),"English page "+i+" contains no Russian labels");
                    }
                    Check(Names(shell).Contains("English") && Names(shell).Contains("Русский"),"both language options remain discoverable");
                    Check(!Names(shell).Any(s=>s=="Show queues for other profiles" || s.StartsWith("Testing mode for automatic")) &&
                        !Render(shell).OfType<TextBlock>().Any(x=>x.Text=="Resume tasks"),"no English automation controls");
                    shell.RenderLanguagePage(2);
                    Check(shell.LanguageSortMenu().SequenceEqual(new[]{"Manual","Remaining","Next reset","Name"}),"English sort menu");
                    db.S.Profiles[0].Name="Настройки";db.S.Profiles[0].Note="Личный";
                    db.S.Profiles[1].Error=ProfileDisplay.RefreshError(new Notice("Codex timed out. Check your connection and try again."));
                    Check(ProfileDisplay.Status(db.S.Profiles[1])=="Request timed out" && ProfileDisplay.Guidance(db.S.Profiles[1]).Contains("connection"),"English error and matching action");
                    Pick(shell,"Русский");
                    Check(!Names(shell).Any(s=>s=="Показывать очередь других профилей" || s.StartsWith("Режим тестирования")) &&
                        !Render(shell).OfType<TextBlock>().Any(x=>x.Text=="Продолжение задач"),"no Russian automation controls");
                    Check(shell.Title.EndsWith("Профили Codex") && Names(shell).Contains("Выйти") && Names(shell).Contains("Настройки"),"Russian title and navigation immediately");
                    Check(shell.LanguageSortMenu()[1]=="По остатку" && ProfileDisplay.Status(db.S.Profiles[1])=="Время ожидания истекло","live localization of menus and cached errors");
                    var restored=new Store(root,root);
                    Lang.Russian=false;Lang.Apply(restored.S.Options);
                    Check(Lang.Russian && restored.S.Options.Language=="ru","Russian survives restart");
                    Check(!restored.S.Options.AutoSwitchOnZero && !restored.S.Options.AutoResumeAfterSwitch && restored.S.Options.Continuation==0,"changing language and restarting leaves automation off");
                    var again=new Shell(restored);again.RenderLanguagePage(2);
                    Pick(again,"English");
                    Check(!Lang.Russian && Names(again).Contains("Settings") && again.Title.EndsWith("Codex profiles"),"English without restart");
                    var saved=new Store(root,root);
                    Check(saved.S.Options.Language=="en" && saved.S.Options.Theme==2 && saved.S.Options.Order==ProfileOrder.Remaining,"English persists without changing theme or order");
                    Check(saved.S.Active=="1" && saved.S.Profiles[0].Name=="Настройки" && saved.S.Profiles[0].Note=="Личный","preserve names and notes matching translation keys");
                    Check(ProfileDisplay.Status(saved.S.Profiles[1])=="Request timed out","pre-existing status relocalizes on load");
                    Check(ProfileDisplay.ResetAt(J.Now+60,J.Now).Contains(" at ") && ProfileDisplay.Countdown(7200,0)=="2h","English clock and intervals");
                    Check(ProfileDisplay.Status(new Profile{Error="Нет свежих данных"})=="Refresh failed","legacy error works in English");
                    Check(ProfileDisplay.RefreshError(new Notice("Истекло время ожидания Codex."))==ProfileDisplay.RefreshError(new Notice("Codex timed out.")),"same error category for either language");
                    Console.WriteLine("Passed "+passed);
                } finally{if(File.Exists(db.Db)) File.Delete(db.Db);}
                app.Shutdown();
                return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{if(Directory.Exists(root))Directory.Delete(root,false);}
        }
    }
}
#endif
