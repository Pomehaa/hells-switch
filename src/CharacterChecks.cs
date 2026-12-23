#if CHARACTER_CHECKS
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        internal void PathConfirmation(Func<CharacterProgress,bool> decide){confirmNextPath=decide;}
    }
    static partial class CharacterChecks {
        static int passed;
        static void Check(bool success,string title){
            if(!success)throw new Exception("FAIL "+title);
            Console.WriteLine("OK "+title);passed++;
        }
        static void Experience(){
            var state=J.Json().Deserialize<State>("{\"Active\":\"a\",\"Profiles\":[{\"Id\":\"a\"},{\"Id\":\"b\"}]}");
            var a=state.Profiles[0];var b=state.Profiles[1];
            var c=state.Character;
            Check(c!=null && c.Stage==1 && c.XP==0 && !c.Angel,"upgrade starts at stage 1");
            long end=J.Now+10200;
            Action<Profile,int,int> sample=(p,f,w)=>state.ApplyQuota(p,J.Read(J.Json().Serialize(
                new {rateLimits=new {primary=new {usedPercent=f,windowDurationMins=300,resetsAt=end},
                    secondary=new {usedPercent=w,windowDurationMins=10080,resetsAt=end+200000}}})));
            sample(a,65,57);sample(b,22,93);sample(a,65,70);
            Check(c.XP==0,"existing usage, weekly changes and duplicates do not give XP");
            sample(a,78,80);sample(b,33,96);
            Check(c.XP==24 && c.Stage==1 && !c.BranchChosen && c.PendingXP==24,"independent profile deltas wait for an explicit choice");
            c=state.Character=c.Choose(false);
            Check(!c.Angel && c.HellXP==24 && c.PendingXP==0 && c.BranchChosen,"pending experience follows first choice");
            state.ApplyQuota(a,J.Read("{\"rateLimits\":{\"primary\":{\"windowDurationMins\":10080,\"usedPercent\":81}}}"));
            Check(c.XP==24 && a.CharacterWindow.Remaining==22,"partial response preserves five-hour baseline");
            sample(a,79,81);sample(a,78,82);sample(a,79,82);
            Check(c.XP==25 && c.Stage==2,"no double counting after a correction");
            c=state.Character=new CharacterProgress().Choose(true);sample(a,100,100);sample(b,43,98);
            Check(c.HellXP==0 && c.AngelXP==31 && c.Stage==2 && state.Active=="a","XP follows branch without switching profiles");
            var restored=J.Json().Deserialize<State>(J.Json().Serialize(state));
            restored.Character.Observe(restored.Find("a"),0,end,J.Now);
            Check(restored.Character.Angel && restored.Character.XP==31 && restored.Character.BranchChosen && restored.Character.HellXP==0,"persist counters, choice and observations across restart");
            c.Observe(a,100,end+18000,end+1);c.Observe(a,100,end+18000,end+1);
            Check(c.XP==31,"no XP for replenishment");
            c.Observe(a,95,end+18000,end+20);
            c.Observe(a,80,end+18000,end+15);
            c.Observe(a,-1,0,end+31);c.Observe(a,0,end,end+32);
            Check(c.XP==36,"reject stale, out-of-order and missing readings");
            c.Observe(a,80,end+36000,end+18001);c.Observe(a,80,end+36000,end+18003);
            Check(c.XP==56,"only reported usage in the new window is counted");
            var noClock=new Profile();
            c.Observe(noClock,5,0,end);c.Observe(noClock,0,0,end+1);
            c.Observe(noClock,100,0,end+100);c.Observe(noClock,90,0,end+200);
            Check(c.XP==71,"resume after refill even without reset time");
            int cost=0;
            for(int stage=2;stage<=10;stage++){
                int floor=CharacterProgress.Threshold(stage);
                c.AngelXP=floor-1;int before=c.Stage;c.AngelXP=floor;
                int nextCost=floor-CharacterProgress.Threshold(stage-1);
                Check(nextCost>cost && before==stage-1 && c.Stage==stage,"increasing cost and boundary "+stage);
                cost=nextCost;
            }
            c.AngelXP=Int64.MaxValue;c.Observe(a,0,end+36000,end+19000);
            Check(c.Stage==10 && c.XP==Int64.MaxValue,"final level and no counter overflow");
        }
        static IEnumerable<DependencyObject> Tree(DependencyObject item){
            yield return item;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
                foreach(var child in Tree(VisualTreeHelper.GetChild(item,i)))yield return child;
        }
        static FrameworkElement Render(Shell shell,int width,string path=null,int height=740){
            var root=(FrameworkElement)shell.Content;
            var size=new Size(width,height);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            if(path!=null){
                var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                image.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using(var output=File.Create(path))png.Save(output);
            }
            return root;
        }
        static void Click(Shell shell,string name){
            var b=Tree(Render(shell,1060)).OfType<Button>().Single(x=>AutomationProperties.GetName(x)==name || AutomationProperties.GetAutomationId(x)==name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void PathStorage(string dir){
            int goal=CharacterProgress.Threshold(CharacterProgress.Stages);
            Check(goal==2025,"stage 10 requires 2025 XP");
            var unchosen=new CharacterProgress{PendingXP=goal};
            bool rejected=false;
            try{unchosen.OtherPath();}catch(InvalidOperationException){rejected=true;}
            Check(rejected && !unchosen.CanChangePath && unchosen.XP==goal,"unassigned XP does not bypass path choice");
            var old=new CharacterProgress{AngelXP=goal,HellXP=goal+42};
            old.RestoreCompletedPaths();
            Check(!old.BothCompleted && !old.Choose(true).BothCompleted,"unassigned old XP does not grant two completed paths");
            foreach(bool angel in new[]{true,false}){
                string path=Path.Combine(dir,"run-"+Guid.NewGuid().ToString("N"));
                try{
                    var db=new Store(path,path);
                    var s=db.S;
                    Start.Mock(db);
                    s.Character=new CharacterProgress{PendingXP=goal-1}.Choose(angel);
                    var c=s.Character;s.Options.CharacterForm=3;s.Options.ProgressStyle=false;
                    string active=s.Active,previous=s.Previous;
                    long now=J.Now;
                    foreach(var p in s.Profiles)c.Observe(p,76,now+700,now-90);
                    db.Save();
                    rejected=false;
                    try{db.StartOtherPath(c);}catch(InvalidOperationException){rejected=true;}
                    Check(rejected && c==s.Character && c.XP==goal-1 && s.Options.CharacterForm==3,
                        "store rejects a path change at 2024 XP "+angel);
                    c.Observe(s.Profiles[0],75,now+700,now-30);
                    Check(c.Stage==10 && c.XP==goal && c.CanChangePath && !c.BothCompleted,"last XP unlocks first change "+angel);
                    db.Save();
                    string snapshot=J.Json().Serialize(s);
                    var windows=s.Profiles.Select(p=>p.CharacterWindow).ToArray();
                    bool failed=false;
                    using(var guard=File.Open(db.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                        try{db.StartOtherPath(c);}catch(IOException){failed=true;}
                    }
                    Check(failed && s.Character==c && J.Json().Serialize(s)==snapshot &&
                          s.Profiles.Select(p=>p.CharacterWindow).SequenceEqual(windows) &&
                          new Store(path,path).S.Character.XP==goal,"failed save restores progress, form and every quota baseline "+angel);
                    db.StartOtherPath(c);
                    var next=s.Character;
                    Check(next!=c && next.BranchChosen && next.Angel!=angel && next.XP==0 && next.Stage==1 &&
                        next.PendingXP==0 && next.CompletedXP(angel)==goal && !next.BothCompleted &&
                        s.Options.CharacterForm==0 && s.Options.OtherCharacterForm==3 &&
                        !s.Options.ProgressStyle && (angel?next.BestAngelXP:next.BestHellXP)==goal,
                        "fresh opposite path starts at zero while keeping the personal best "+angel);
                    rejected=false;
                    try{db.StartOtherPath(c);}catch(InvalidOperationException){rejected=true;}
                    Check(rejected && next==s.Character && !next.CanChangePath,"stale confirmation is rejected "+angel);
                    var reopened=new Store(path,path);
                    s=reopened.S;next=s.Character;
                    Check(next.Stage==1 && next.Angel!=angel && next.XP==0 && next.BranchChosen &&
                        (angel?next.BestAngelXP:next.BestHellXP)==goal && s.Active==active && s.Previous==previous &&
                        !s.Options.ProgressStyle && s.Options.CharacterForm==0 && s.Profiles.Count==3 &&
                        s.Profiles.All(p=>p.CharacterWindow==null) && s.Profiles[0].Five==73 && s.Profiles[1].Week==86,
                        "encrypted save reload preserves chosen path, profile order and actual limits "+angel);
                    next.Observe(s.Profiles[0],51,now+700,now);
                    next.Observe(s.Profiles[1],5,now+700,now);
                    next.Observe(s.Profiles[2],92,now+19000,now+701);
                    Check(next.XP==0,"no XP from earlier usage or old reset windows "+angel);
                    next.Observe(s.Profiles[0],48,now+700,now+1);
                    next.Observe(s.Profiles[0],48,now+700,now+2);
                    next.Observe(s.Profiles[1],2,now+700,now+2);
                    Check(next.XP==6 && (angel?next.HellXP:next.AngelXP)==6,
                        "only new profile deltas count toward the other path "+angel);
                    if(angel)next.HellXP=goal-1;else next.AngelXP=goal-1;
                    rejected=false;
                    try{reopened.StartOtherPath(next);}catch(InvalidOperationException){rejected=true;}
                    Check(rejected && !next.BothCompleted && !next.CanChangePath && next==s.Character,
                        "one finished path plus stage IX cannot bypass the second stage X "+angel);
                    next.Observe(s.Profiles[0],47,now+700,now+3);
                    Check(next.BothCompleted && next.CanChangePath && next.XP==goal,
                        "last delta on second path unlocks both immediately "+angel);
                    next.Observe(s.Profiles[0],2,now+700,now+4);
                    s.Options.CharacterForm=7;
                    reopened.Save();
                    snapshot=J.Json().Serialize(s);
                    windows=s.Profiles.Select(p=>p.CharacterWindow).ToArray();
                    failed=false;
                    using(var guard=File.Open(reopened.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                        try{reopened.StartOtherPath(next);}catch(IOException){failed=true;}
                    }
                    Check(failed && next==s.Character && J.Json().Serialize(s)==snapshot &&
                          s.Profiles.Select(p=>p.CharacterWindow).SequenceEqual(windows),
                          "failed free switch restores both forms, balances and XP baselines "+angel);
                    reopened.StartOtherPath(next);
                    Check(s.Profiles.Select(p=>p.CharacterWindow).SequenceEqual(windows) && s.Active==active && s.Previous==previous,
                        "free switch keeps quota windows, account and previous account "+angel);
                    var third=new Store(path,path);
                    var returned=third.S.Character;
                    Check(returned.Angel==angel && returned.Stage==10 && returned.XP==goal && returned.BothCompleted &&
                        third.S.Options.CharacterForm==3 && third.S.Options.OtherCharacterForm==7 && !third.S.Options.ProgressStyle &&
                        (angel?returned.BestAngelXP:returned.BestHellXP)==goal &&
                        (angel?returned.BestHellXP:returned.BestAngelXP)==goal+45,
                        "encrypted reload restores both scores, previous look and all unlocks "+angel);
                    returned.Observe(third.S.Profiles[0],1,now+700,now+5);
                    Check(returned.XP==goal+1 && returned.CompletedXP(!angel)==goal+45,
                        "first new delta credited only to the active path "+angel);
                    third.StartOtherPath(returned);
                    var again=third.S.Character;
                    again.Observe(third.S.Profiles[0],1,now+700,now+6);
                    Check(again.XP==goal+45 && third.S.Options.CharacterForm==7 &&
                        again.CompletedXP(angel)==goal+1,"same quota reading never counted twice across switches "+angel);
                    again.Observe(third.S.Profiles[1],0,now+700,now+7);
                    third.StartOtherPath(again);
                    for(int i=0;i<20;i++)third.StartOtherPath(third.S.Character);
                    var final=new Store(path,path).S.Character;
                    Check(final.Angel==angel && final.XP==goal+1 && final.CompletedXP(!angel)==goal+47 &&
                        final.BothCompleted && final.Stage==10,"20 switches preserve both scores exactly "+angel);
                    third.S.Character=new CharacterProgress{BranchChosen=true,Angel=angel,BestHellXP=goal+122,BestAngelXP=goal+94};
                    third.Save();
                    var legacy=new Store(path,path);
                    var recovered=legacy.S.Character;
                    Check(recovered.BothCompleted && recovered.Stage==10 && recovered.AngelXP==goal+94 && recovered.HellXP==goal+122,
                        "1.9.2 third run recovers both completed paths from records "+angel);
                    legacy.StartOtherPath(recovered);
                    var restored=new Store(path,path).S.Character;
                    Check(restored.BothCompleted && restored.Stage==10 && restored.Angel!=angel &&
                        restored.AngelXP==goal+94 && restored.HellXP==goal+122,"legacy restore is idempotent on reload "+angel);
                    third.S.Character=new CharacterProgress{BranchChosen=true,Angel=true,AngelXP=goal-1,BestHellXP=goal+10};
                    third.Save();
                    var partial=new Store(path,path).S.Character;
                    Check(!partial.BothCompleted && partial.AngelXP==goal-1 && partial.HellXP==goal+10,
                        "1.9.2 partial second path stays at its real XP "+angel);
                    third.S.Character=new CharacterProgress{BranchChosen=true,Angel=false,HellXP=goal+120,BestHellXP=goal,BestAngelXP=goal};
                    third.Save();
                    var over=new Store(path,path).S.Character;
                    Check(over.BothCompleted && over.XP==goal+120 && over.OtherPath().OtherPath().XP==goal+120,
                        "newer live XP wins over the previous record without addition "+angel);
                }finally{Operations.Purge(dir,path);}
            }
        }
        static void PathUI(string dir){
            foreach(bool ru in new[]{true,false})foreach(bool angel in new[]{true,false})foreach(bool effects in new[]{true,false}){
                Lang.Russian=ru;
                var store=new Store(dir,dir,true);
                Start.Mock(store);
                var s=store.S;
                s.Options.Theme=angel?0:1;s.Options.ProgressStyle=effects;s.Options.AnimateCharacter=false;
                var c=s.Character=new CharacterProgress{PendingXP=2024}.Choose(angel);
                string key=(angel?"angel":"hell")+(ru?"-ru":"-en")+(effects?"-effects":"-plain");
                var w=new Shell(store){Page=3};
                try{
                    w.Draw();Click(w,"CharacterStage10");
                    Func<FrameworkElement,Button> button=root=>Tree(root).OfType<Button>().SingleOrDefault(b=>AutomationProperties.GetAutomationId(b)=="StartOtherPath");
                    Check(button(Render(w,830))==null && c.Stage==9,"previewing locked stage X cannot unlock the restart "+key);
                    if(angel)c.AngelXP++;else c.HellXP++;
                    w.RefreshCharacterPreview();
                    var rootX=Render(w,830,Path.Combine(dir,"action-"+key+".png"));
                    var action=button(rootX);
                    Check(action!=null && action.IsEnabled && action.ActualHeight>=36 &&
                        Area(action,rootX).Right<=830 && Area(action,rootX).Left>350 &&
                        AutomationProperties.GetName(action)==Lang.T("Сменить ветку"),
                        "live unlock shows restart on the right at minimum width "+key);
                    Click(w,"CharacterStage3");
                    var previous=Render(w,1060);
                    Check(button(previous)!=null && s.Options.CharacterForm==3 && c.XP==2025,
                        "earned stage, not selected appearance, controls availability "+key);
                    string before=J.Json().Serialize(s);
                    int prompted=0;
                    w.PathConfirmation(current=>{prompted++;return false;});
                    Click(w,"StartOtherPath");
                    Check(prompted==1 && before==J.Json().Serialize(s) && previous==w.Content,
                        "cancel keeps current path, player, effects, XP and the selected form "+key);
                    bool accepted=false,back=false;
                    var preview=w.NextPathPanel(c,()=>back=true,()=>accepted=true);
                    var dialog=new Border{Child=preview,Background=w.Background,Width=490};
                    dialog.Measure(new Size(490,Double.PositiveInfinity));
                    int height=(int)Math.Ceiling(dialog.DesiredSize.Height);
                    dialog.Arrange(new Rect(0,0,490,height));dialog.UpdateLayout();
                    var png=new PngBitmapEncoder();
                    var shot=new RenderTargetBitmap(490,height,96,96,PixelFormats.Pbgra32);
                    shot.Render(dialog);png.Frames.Add(BitmapFrame.Create(shot));
                    using(var f=File.Create(Path.Combine(dir,"confirm-"+key+".png")))png.Save(f);
                    var elements=Tree(dialog).ToArray();
                    var cancel=elements.OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)=="CancelNextPath");
                    var go=elements.OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)=="ConfirmNextPath");
                    Check(height<440 && cancel.IsCancel && !go.IsDefault &&
                        AutomationProperties.GetName(elements.OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.hell.01.name.ru":"@stage.angel.01.name.ru") &&
                        elements.OfType<TextBlock>().Any(x=>x.Text.Contains("0 XP")) &&
                        (ru || !elements.OfType<TextBlock>().Any(x=>x.Text.Any(ch=>ch>='А' && ch<='я'))),
                        "confirmation shows target, consequences and a safe cancel action "+key);
                    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(back && !accepted,"cancel command never accepts "+key);
                    w.PathConfirmation(current=>{
                        prompted++;
                        go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return accepted;
                    });
                    var old=button(previous);
                    Click(w,"StartOtherPath");
                    old.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var first=Render(w,830,Path.Combine(dir,"first-"+key+".png"));
                    var nodes=Tree(first).ToArray();
                    Check(prompted==2 && accepted && button(first)==null &&
                        nodes.OfType<Button>().Count(b=>AutomationProperties.GetAutomationId(b).StartsWith("CharacterStage") && b.Background==Brushes.Black)==9 &&
                        AutomationProperties.GetName(nodes.OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.hell.01.name.ru":"@stage.angel.01.name.ru") &&
                        s.Options.CharacterForm==0 && s.Character.XP==0 && s.Character.Stage==1 && s.Character.Angel!=angel &&
                        s.Options.ProgressStyle==effects && w.RenderedStage==(effects?1:0) && s.Active=="1" && s.Previous=="2",
                        "one confirmation redraws the opposite first form and locks stages 2-10 "+key);
                    Click(w,Lang.T("Профили"));Render(w,1060);
                    Check(w.RenderedStage==(effects?1:0) && s.Character.XP==0 && s.Active=="1",
                        "dashboard follows the restarted path without switching accounts "+key);
                    Click(w,Lang.T("Персонаж"));
                    var second=s.Character;
                    if(angel)second.HellXP=2024;else second.AngelXP=2024;
                    w.RefreshCharacterPreview();
                    var almost=Render(w,830);
                    Check(ElementOrNull(almost,"SwitchPathHell")==null && ElementOrNull(almost,"SwitchPathAngel")==null &&
                        button(almost)==null,"no switch before earning the second stage X "+key);
                    if(angel)second.HellXP++;else second.AngelXP++;
                    w.RefreshCharacterPreview();
                    string origin=angel?"SwitchPathAngel":"SwitchPathHell", destination=angel?"SwitchPathHell":"SwitchPathAngel";
                    var free=Render(w,830,Path.Combine(dir,"both-"+key+".png"));
                    var firstButton=(Button)Element(free,origin);
                    var currentButton=(Button)Element(free,destination);
                    var left=Area(Element(free,"SwitchPathHell"),free);
                    var right=Area(Element(free,"SwitchPathAngel"),free);
                    Check(button(free)==null && left.Left>340 && right.Right<830 && left.Right<=right.Left &&
                        left.Height>=40 && right.Height==left.Height && firstButton.IsTabStop && !currentButton.IsTabStop &&
                        AutomationProperties.GetItemStatus(currentButton)==Lang.T("Выбрано") &&
                        (ru || !Tree(firstButton).OfType<TextBlock>().Any(x=>x.Text.Any(ch=>ch>='А' && ch<='я'))),
                        "second completion unlocks two localized targets at minimum width "+key);
                    Click(w,destination);
                    Check(s.Character==second && prompted==2 && w.Content==free,"current path does nothing "+key);
                    Click(w,"CharacterStage7");
                    if(angel)second.HellXP+=15;else second.AngelXP+=15;
                    w.RefreshCharacterPreview();
                    var updated=Render(w,1060);
                    Check(Tree(Element(updated,destination)).OfType<TextBlock>().Any(x=>x.Text==2040.ToString("N0",Lang.Culture)+" XP") &&
                        AutomationProperties.GetHelpText(Element(updated,destination)).Contains(2040.ToString("N0",Lang.Culture)),
                        "selected button and tooltip refresh after XP change "+key);
                    Click(w,origin);
                    firstButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var backHome=Render(w,1060,Path.Combine(dir,"return-"+key+".png"));
                    Check(prompted==2 && s.Character.Angel==angel && s.Character.XP==2025 &&
                        s.Character.CompletedXP(!angel)==2040 && s.Options.CharacterForm==3 && s.Options.OtherCharacterForm==7 &&
                        w.RenderedStage==(effects?3:0) && s.Active=="1" && s.Previous=="2" &&
                        AutomationProperties.GetName(Tree(backHome).OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.angel.03.name.ru":"@stage.hell.03.name.ru") &&
                        Tree(backHome).OfType<Button>().Count(b=>AutomationProperties.GetAutomationId(b).StartsWith("CharacterStage") && b.Background!=Brushes.Black)==10,
                        "one click restores first path, its form and all ten unlocks without confirmation "+key);
                    Click(w,destination);
                    var latest=Render(w,830);
                    Check(prompted==2 && s.Character.Angel!=angel && s.Character.XP==2040 &&
                        w.RenderedStage==(effects?7:0) && s.Options.CharacterForm==7 && s.Options.OtherCharacterForm==3 &&
                        AutomationProperties.GetName(Tree(latest).OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.hell.07.name.ru":"@stage.angel.07.name.ru"),
                        "reverse switch restores second appearance with independent score "+key);
                    Click(w,Lang.T("Профили"));var dash=Render(w,1060);
                    Check(w.RenderedStage==(effects?7:0) && s.Character.Stage==10 && s.Active=="1" &&
                        (!effects || AutomationProperties.GetName(Tree(dash).OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.hell.07.name.ru":"@stage.angel.07.name.ru")),
                        "dashboard follows the selected path and retains ordinary mode "+key);
                }finally{w.Close();}
            }
            Lang.Russian=true;
        }
        static void PathDialog(string dir){
            Lang.Russian=true;
            var db=new Store(dir,dir,true);
            Start.Mock(db);
            var s=db.S;
            var c=s.Character=new CharacterProgress{PendingXP=2047}.Choose(false);
            s.Options.AnimateCharacter=true;s.Options.CharacterForm=3;
            var w=new Shell(db){Page=3,ShowInTaskbar=false,ShowActivated=false,
                Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            try{
                w.Show();w.UpdateLayout();
                foreach(string action in new[]{"CancelNextPath","Close","ConfirmNextPath"}){
                    bool found=false,unchanged=false,fits=false;
                    Exception failure=null;
                    w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                        var modal=w.OwnedWindows.Cast<Window>().FirstOrDefault(d=>d.IsVisible);
                        if(modal==null)return;
                        try{
                            modal.UpdateLayout();
                            var views=Tree(modal).OfType<ScrollViewer>().ToArray();
                            fits=views.Length>0 && views.All(v=>v.ScrollableHeight==0);
                            unchanged=s.Character==c && c.XP==2047 && s.Options.CharacterForm==3;
                            if(action=="Close"){found=true;modal.Close();return;}
                            var button=Tree(modal).OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)==action);
                            found=button.IsEnabled;
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }catch(Exception e){failure=e;}
                        finally{if(modal.IsVisible)modal.Close();}
                    }));
                    Click(w,"StartOtherPath");
                    if(failure!=null)throw failure;
                    Check(found && unchanged && fits && (action=="ConfirmNextPath" ?
                        s.Character!=c && s.Character.Angel && s.Character.XP==0 && s.Options.CharacterForm==0 :
                        s.Character==c && c.XP==2047 && s.Options.CharacterForm==3),
                        "real WPF modal preserves progress until explicit confirmation "+action);
                }
                PumpUntil(()=>Tree(w).OfType<CharacterPortrait>().Any(p=>p.Running));
                Check(Tree(w).OfType<CharacterPortrait>().Single().Running && w.RenderedStage==1,
                    "animated first form plays after a real dialog restart");
                s.Character.AngelXP=2025;w.RefreshCharacterPreview();w.UpdateLayout();
                w.PathConfirmation(current=>{throw new Exception("Free switch opened a modal");});
                foreach(string id in new[]{"SwitchPathHell","SwitchPathAngel"}){
                    var before=Tree(w).OfType<CharacterPortrait>().Single();
                    Click(w,id);w.UpdateLayout();
                    var after=Tree(w).OfType<CharacterPortrait>().Single();
                    PumpUntil(()=>after.Running);
                    Check(before!=after && !before.Running && after.Running && s.Character.BothCompleted &&
                        s.Character.Angel==(id=="SwitchPathAngel") && w.OwnedWindows.Count==0,
                        "free switch replaces the animation without a dialog "+id);
                }
            }finally{w.Close();}
        }
        static void Sheets(){
            foreach(bool angel in new[]{false,true}){
                for(int i=1;i<=10;i++){
                    string key=CharacterArt.Key(angel,i);
                    var still=CharacterArt.Still(key,true);
                    var frames=CharacterArt.Decode(key,CancellationToken.None);
                    Check(still.IsFrozen && frames.Length==200 && frames.All(f=>f.IsFrozen && f.PixelWidth==f.PixelHeight && f.PixelWidth==(i<=3?160:320)) &&
                        !Pixels(frames[0]).SequenceEqual(Pixels(frames[47])),"atlas, still and animation "+key);
                }
            }
        }
        static byte[] Pixels(BitmapSource frame){
            var bytes=new byte[frame.PixelWidth*frame.PixelHeight*4];frame.CopyPixels(bytes,frame.PixelWidth*4,0);return bytes;
        }
        static void PumpUntil(Func<bool> done){
            var timer=Stopwatch.StartNew();
            while(!done() && timer.ElapsedMilliseconds<4000){
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                Thread.Sleep(12);
            }
        }
        static void MeasurePicker(Store db){
            db.S.Character=new CharacterProgress();
            var w=new Shell(db){Page=3,ShowInTaskbar=false,ShowActivated=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            var opening=Stopwatch.StartNew();
            w.Show();
            try{
                var forms=Tree(w).OfType<CharacterPortrait>().ToArray();
                PumpUntil(()=>forms.All(p=>p.Running));
                Check(forms.Length==2 && forms.All(p=>p.Running),"both first forms animate before choosing");
                Console.WriteLine("PERF picker open to both players running {0:F1} ms",opening.Elapsed.TotalMilliseconds);
                var picks=new[]{"PathHell","PathAngel"}.Select(id=>Tree(w).OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)==id)).ToArray();
                var handlers=new List<double>();var timings=new List<double>();
                var root=(FrameworkElement)w.Content;
                var bitmap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
                var pixel=new byte[4];
                var sample=new Stopwatch();
                for(int i=0;i<40;i++){
                    var pick=picks[i%2];
                    sample.Restart();
                    pick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    handlers.Add(sample.Elapsed.TotalMilliseconds);
                    root.UpdateLayout();bitmap.Render(root);
                    bitmap.CopyPixels(new Int32Rect(0,0,1,1),pixel,4,0);
                    timings.Add(sample.Elapsed.TotalMilliseconds);
                    if(AutomationProperties.GetItemStatus(pick)!=Lang.T("Выбрано"))
                        throw new Exception("Path selection not rendered");
                    Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                }
                handlers.Sort();timings.Sort();
                Console.WriteLine("PERF 40 alternating choices, handler p50 {0:F2} ms, click to full {4}x{5} bitmap p50 {1:F2} ms, p95 {2:F2} ms, max {3:F2} ms",
                    (handlers[19]+handlers[20])/2,(timings[19]+timings[20])/2,timings[37],timings[39],bitmap.PixelWidth,bitmap.PixelHeight);
                Check(!db.S.Character.BranchChosen && forms.SequenceEqual(Tree(w).OfType<CharacterPortrait>()) && forms.All(p=>p.Running),
                    "40 selections keep both players running without committing");
            }finally{w.Close();}
        }
        static void Playback(Store db,string dir){
            var w=new Shell(db){Page=3,ShowInTaskbar=false,ShowActivated=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            db.S.Character=new CharacterProgress().Choose(false);
            db.S.Options.AnimateCharacter=true;
            w.Show();
            try{
                var portrait=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>portrait.Running);
                var initial=portrait.CurrentFrame;
                var sizingImage=portrait.Source;
                PumpUntil(()=>portrait.CurrentFrame!=initial);
                Check(portrait.Running && portrait.CurrentFrame!=initial,"active window plays frames");
                Check(portrait.Source==sizingImage && portrait.IsMeasureValid,"playback keeps the portrait's sizing image stable");
                w.Hide();PumpUntil(()=>!portrait.Running);
                Check(!portrait.Running,"hidden window stops playback");
                w.Show();PumpUntil(()=>portrait.Running);
                Check(portrait.Running,"show restarts playback");
                db.S.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(10)}.Choose(true);w.Draw();
                Click(w,"CharacterStage3");Click(w,"CharacterStage8");
                var load=Stopwatch.StartNew();Click(w,"CharacterStage10");
                var target=Tree(Render(w,1060)).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>target.Running);
                Check(target.Running,"latest stage animation starts");
                Console.WriteLine("PERF stage 10 click to playback {0:F1} ms",load.Elapsed.TotalMilliseconds);
                var samples=new HashSet<int>();
                target.FrameChanged+=frame=>samples.Add(frame);
                var timer=Stopwatch.StartNew();
                var loop=new DispatcherFrame();
                var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
                timeout.Tick+=delegate{loop.Continue=false;};
                timeout.Start();Dispatcher.PushFrame(loop);timeout.Stop();timer.Stop();
                Console.WriteLine("PERF stage 10 distinct frames {0} in {1:F0} ms ({2:F1} fps)",samples.Count,timer.Elapsed.TotalMilliseconds,samples.Count/timer.Elapsed.TotalSeconds);
                Check(samples.Count>=30,"animated stage keeps advancing under load");
                Check(!portrait.Running,"previous stage animation stops");
                Check(AutomationProperties.GetName(target)=="@stage.angel.10.name.ru","latest stage keeps its form name");
                Render(w,1060,Path.Combine(dir,"playing.png"));
                portrait=target;
                Click(w,Lang.T("Профили"));PumpUntil(()=>!portrait.Running);
                Check(!portrait.Running,"leaving the page stops playback");
                db.S.Options.AnimateCharacter=false;
                Click(w,Lang.T("Персонаж"));w.UpdateLayout();
                var paused=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>paused.IsLoaded);
                Check(paused.IsLoaded && !paused.Running,"disabled animation stays off after returning to page");
            }finally{w.Close();}
        }
        static void PumpFor(int milliseconds){
            var loop=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
            timer.Tick+=delegate{loop.Continue=false;};
            timer.Start();
            try{Dispatcher.PushFrame(loop);}finally{timer.Stop();}
        }
        static void SampleMemory(string name){
            // Only the test process collects explicitly. Count surviving objects after the dispatcher drains.
            PumpFor(80);GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            using(var process=Process.GetCurrentProcess()){
                Console.WriteLine("MEM {0}: private {1:F1} MiB, working set {2:F1} MiB, handles {3}",
                    name,process.PrivateMemorySize64/1048576d,process.WorkingSet64/1048576d,process.HandleCount);
            }
        }
        static void CycleStages(Shell w,List<WeakReference> old){
            var times=new List<double>();
            for(int i=0;i<50;i++){
                var previous=Tree(w).OfType<CharacterPortrait>().Single();
                old.Add(new WeakReference(previous));
                var watch=Stopwatch.StartNew();
                Click(w,"CharacterStage"+(i%10+1));
                w.UpdateLayout();
                times.Add(watch.Elapsed.TotalMilliseconds);
                PumpFor(32);
                if(previous.Running)throw new Exception("Retired stage still running");
            }
            times.Sort();
            Console.WriteLine("PERF 50 stage changes to WPF layout: p50 {0:F1} ms, p95 {1:F1} ms, max {2:F1} ms",
                times[24],times[47],times[49]);
        }
        static void Stress(Store db){
            db.S.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(10)}.Choose(true);
            var w=new Shell(db){Page=3,ShowInTaskbar=false,ShowActivated=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            SampleMemory("base");w.Show();
            try{
                var portrait=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>portrait.Running);
                var indexes=new HashSet<int>();
                int last=-1,wraps=0,ticks=0;
                portrait.FrameChanged+=frame=>{
                    if(frame<last)wraps++;
                    if(frame!=last)ticks++;
                    indexes.Add(frame);last=frame;
                };
                var watch=Stopwatch.StartNew();
                for(int second=1;second<=10;second++){
                    PumpFor(1000);
                    Console.WriteLine("PERF {0:F2}s frame {1}, distinct {2}, loaded {3}, full cache {4}",
                        watch.Elapsed.TotalSeconds,last,indexes.Count,portrait.DecodedFrameCount,CharacterArt.Cached("angel10")!=null);
                }
                PumpFor(600);watch.Stop();
                Console.WriteLine("PERF full loop distinct {0}/200, changes {1}, wraps {2}, {3:F2} fps",
                    indexes.Count,ticks,wraps,ticks/watch.Elapsed.TotalSeconds);
                Check(wraps==1 && indexes.Count>=180 && portrait.Running,"last form plays a complete loop");
                SampleMemory("one complete loop");
                Click(w,"CharacterStage9");w.UpdateLayout();
                var ninth=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>ninth.Running);
                var loading=Stopwatch.StartNew();
                while(CharacterArt.Cached("angel09")==null && loading.ElapsedMilliseconds<15000)PumpFor(100);
                Check(ninth.Running && CharacterArt.Cached("angel09")!=null,"next large loop fully cached");
                SampleMemory("two complete loops");
                var old=new List<WeakReference>();
                for(int round=1;round<=3;round++){
                    CycleStages(w,old);PumpFor(220);SampleMemory("after round "+round);
                    Console.WriteLine("MEM retired portraits reachable {0}/{1}",old.Count(a=>a.IsAlive),old.Count);
                }
                var target=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>target.Running);
                Check(target.Running && !portrait.Running && !ninth.Running && old.Count(a=>a.IsAlive)<=4,
                    "150 changes leave one player running and release old portraits");
                w.WindowState=WindowState.Minimized;PumpFor(200);
                Check(!target.Running,"minimize suspends timer");
                w.WindowState=WindowState.Normal;PumpUntil(()=>target.Running);
                Check(target.Running,"restore resumes timer");
                Click(w,Lang.T("Профили"));PumpFor(200);
                var header=Tree(w).OfType<CharacterPortrait>().Single();
                if(SystemParameters.ClientAreaAnimation)PumpUntil(()=>header.Running);
                Check(!target.Running && header.Running==SystemParameters.ClientAreaAnimation,
                    "the profile header takes over playback and respects Windows motion preferences");
                Click(w,Lang.T("Персонаж"));Click(w,"ProgressStyle");Click(w,Lang.T("Профили"));
                PumpFor(240);
                Check(!header.Running && !Tree(w).OfType<CharacterPortrait>().Any() && !db.S.Options.ProgressStyle,
                    "turning off the theme releases the header player");
                SampleMemory("ordinary profiles");
                Check(CharacterArt.Cached("angel09")==null && CharacterArt.Cached("angel10")==null,
                    "retired large animations are collectible while the app stays open");
                Click(w,Lang.T("Персонаж"));w.UpdateLayout();
                var again=Tree(w).OfType<CharacterPortrait>().Single();
                PumpUntil(()=>again.Running);
                var first=again.CurrentFrame;PumpUntil(()=>again.CurrentFrame!=first);
                Check(again.Running && again.CurrentFrame!=first,"returning to a reclaimed animation starts playback again");
                Click(w,"ProgressStyle");PumpFor(120);
                Check(db.S.Options.ProgressStyle && !again.Running && Tree(w).OfType<CharacterPortrait>().Count()==1,
                    "enabling decoration replaces the ordinary player only once");
            }finally{w.Close();}
        }
        static void Interface(string dir){
            var db=new Store(dir,dir,true);
            Lang.Russian=true;Start.Mock(db);db.S.Options.Theme=1;
            var s=db.S;var c=s.Character;var shell=new Shell(db);
            shell.Draw();Click(shell,"Персонаж");
            var root=Render(shell,1060,Path.Combine(dir,"choose.png"));
            Check(shell.Page==3 && !c.BranchChosen && Tree(root).OfType<CharacterPortrait>().Count()==2 &&
                !Tree(root).OfType<Button>().Single(x=>AutomationProperties.GetAutomationId(x)=="ConfirmPath").IsEnabled &&
                s.Options.AnimateCharacter,"two paths and no default choice, playback on");
            Click(shell,"PathAngel");Click(shell,"PathHell");
            Check(!c.BranchChosen && Tree(root).OfType<Button>().Single(x=>AutomationProperties.GetAutomationId(x)=="ConfirmPath").IsEnabled,
                "preview is not a permanent choice");
            Render(shell,830,Path.Combine(dir,"selected.png"));
            Click(shell,"ConfirmPath");c=s.Character;
            root=Render(shell,1060,Path.Combine(dir,"hell.png"));
            Check(c.BranchChosen && !c.Angel && c.Stage==1 && s.Active=="1" && Tree(root).OfType<CharacterPortrait>().Count()==1,"choice leaves active account alone");
            var hellBackground=((SolidColorBrush)((Panel)root).Background).Color;
            Check(hellBackground.R==0x17 && hellBackground.G==0x15 && hellBackground.B==0x18,
                "hell branch applies its dark visual palette");
            Check(!Tree(root).OfType<TextBlock>().Any(x=>x.Text==Lang.T("Адская ветка") || x.Text==Lang.T("Ангельская ветка")),
                "character header omits the selected path badge");
            Check(!Tree(root).OfType<Button>().Any(b=>AutomationProperties.GetAutomationId(b).StartsWith("Path") ||
                AutomationProperties.GetAutomationId(b)=="ConfirmPath" || AutomationProperties.GetName(b).Contains("анима")),
                "no path switching or playback controls on character page");
            Click(shell,"CharacterStage10");
            var preview=Render(shell,830,Path.Combine(dir,"preview.png"));
            var hidden=Tree(preview).ToArray();
            Check(hidden.OfType<TextBlock>().Any(x=>x.Text=="Скрытая стадия") &&
                !hidden.OfType<CharacterPortrait>().Any() && !hidden.OfType<CityScene>().Any() &&
                !hidden.OfType<TextBlock>().Any(t=>t.Text.Contains("@stage.hell.10.name.ru")) &&
                hidden.OfType<Button>().Count(b=>AutomationProperties.GetAutomationId(b).StartsWith("CharacterStage") && b.Background==Brushes.Black)==9 &&
                c.Stage==1 && c.XP==0,"hidden preview contains no character, name or city, all locked tiles black");
            Click(shell,"К персонажу");
            Click(shell,"Настройки");Click(shell,"Анимация персонажа");
            Check(!s.Options.AnimateCharacter,"settings disable playback");
            Click(shell,"Анимация персонажа");Check(s.Options.AnimateCharacter,"settings re-enable playback");
            s.Character=new CharacterProgress{PendingXP=481};s.Options.Theme=0;Lang.Russian=false;shell.Page=3;shell.Draw();
            root=Render(shell,830,Path.Combine(dir,"choose-en.png"));
            Check(!Tree(root).OfType<TextBlock>().Any(t=>t.Text.Any(ch=>ch>='А' && ch<='я')),"narrow English picker");
            Click(shell,"PathAngel");Click(shell,"ConfirmPath");c=s.Character;
            Check(c.Angel && c.BranchChosen && c.XP==481 && c.AngelXP==481,"angel choice at existing XP");
            root=Render(shell,1060,Path.Combine(dir,"angel.png"));
            var angelBackground=((SolidColorBrush)((Panel)root).Background).Color;
            Check(angelBackground.R==0xFF && angelBackground.G==0xF9 && angelBackground.B==0xEF,
                "angel branch applies its stage five light palette");
            var sheet=new DrawingVisual();
            using(var board=sheet.RenderOpen()){
            board.DrawRectangle(new SolidColorBrush(Color.FromRgb(19,19,35)),null,new Rect(0,0,1548,748));
            foreach(bool ru in new[]{true,false}){
                Lang.Russian=ru;
                foreach(bool angel in new[]{true,false}){
                    c=s.Character=new CharacterProgress().Choose(angel);
                    for(int i=1;i<=10;i++){
                        if(angel)c.AngelXP=CharacterProgress.Threshold(i);else c.HellXP=CharacterProgress.Threshold(i);
                        shell.Draw();
                        root=Render(shell,830,!ru && angel && i==10?Path.Combine(dir,"max-en.png"):null);
                        var tree=Tree(root).ToArray();
                        var sprite=tree.OfType<CharacterPortrait>().Single();
                        var pose=ScenePose.For(angel,i);
                        Check(tree.OfType<CityScene>().Count()==1 && sprite.ActualHeight==pose.Size &&
                            (i==1 || pose.Size>ScenePose.For(angel,i-1).Size) && pose.Sky==(i==10),
                            "individual framing and single city "+ru+"/"+angel+"/"+i);
                        if(i==3 || pose.View==CityView.Valley)
                            Check(sprite.Clip!=null && sprite.Clip.Bounds.Height<sprite.Height &&
                                sprite.Clip.Bounds.Height>=sprite.Height*.89,"airborne floor "+ru+"/"+angel+"/"+i);
                        var tiles=tree.OfType<Button>().Where(b=>AutomationProperties.GetAutomationId(b).StartsWith("CharacterStage")).ToArray();
                        Check(tiles.Length==10 && tree.OfType<ScrollViewer>().Single().ScrollableHeight==0 &&
                            tiles.All(b=>b.ActualWidth>=60) && (ru || !tree.OfType<TextBlock>().Any(t=>t.Text.Any(ch=>ch>='А' && ch<='я'))),
                            "narrow layout and language "+ru+"/"+angel+"/"+i);
                        if(ru){
                            s.Options.Theme=angel?0:1;shell.Draw();
                            var full=Render(shell,1060,Path.Combine(dir,CharacterArt.Key(angel,i)+".png"));
                            int column=Array.IndexOf(new[]{1,5,10},i);
                            if(column>=0){
                                var scene=(Grid)Tree(full).OfType<CharacterPortrait>().Single().Parent;
                                foreach(var button in scene.Children.OfType<Button>())button.Opacity=0;
                                var shot=new RenderTargetBitmap(493,300,96,96,PixelFormats.Pbgra32);
                                shot.Render(scene);
                                double x=18+column*510,y=angel?426:56;
                                var label=new FormattedText(i.ToString("00")+"    "+AutomationProperties.GetName(Tree(full).OfType<CharacterPortrait>().Single()),Lang.Culture,
                                    FlowDirection.LeftToRight,new Typeface("Segoe UI Bold"),21,angel?Brushes.Wheat:Brushes.LightSalmon,1.0);
                                board.DrawText(label,new Point(x+1,y-39));
                                board.PushClip(new RectangleGeometry(new Rect(x,y,493,300),15,15));
                                board.DrawImage(shot,new Rect(x,y,493,300));board.Pop();
                            }
                        }
                    }
                }
            }
            }
            var comparison=new RenderTargetBitmap(1548,748,96,96,PixelFormats.Pbgra32);
            comparison.Render(sheet);
            var comparisonPng=new PngBitmapEncoder();comparisonPng.Frames.Add(BitmapFrame.Create(comparison));
            using(var output=File.Create(Path.Combine(dir,"stages.png")))comparisonPng.Save(output);
            Lang.Russian=true;
            c.AngelXP=0;c.HellXP=0;
            shell.Close();MeasurePicker(db);Playback(db,dir);
        }
        static void Persistence(string dir){
            var root=Path.Combine(dir,"run-"+Guid.NewGuid().ToString("N"));
            try{
                var store=new Store(root,root);
                var p=new Profile{Id="sample",Name="sample"};
                store.S.Profiles.Add(p);store.S.Active=p.Id;
                var c=store.S.Character;
                c.Observe(p,80,9000,1200);c.Observe(p,45,9000,1250);
                c.Angel=true;c.HellXP=60;c.AngelXP=8;c.Observe(p,35,9000,1300);
                store.Save();
                var next=new Store(root,root);
                c=next.S.Character;c.Observe(next.S.Find("sample"),35,9000,1400);
                Check(!c.BranchChosen && c.PendingXP==45 && c.XP==113 && next.S.Active=="sample","existing XP and new XP survive restart without locking a path");
                bool blocked=false;
                using(var guard=File.Open(next.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                    try{next.ChooseCharacter(false);}catch(IOException){blocked=true;}
                }
                Check(blocked && next.S.Character==c && !c.BranchChosen && c.XP==113,"failed save rolls back choice");
                next.S.Options.AnimateCharacter=false;
                next.ChooseCharacter(true);
                var loaded=new Store(root,root);
                var chosen=loaded.S.Character;
                Check(chosen.BranchChosen && chosen.Angel && chosen.AngelXP==113 && chosen.PendingXP==0 && chosen.HellXP==0 &&
                      !loaded.S.Options.AnimateCharacter,"choice, all XP and playback preference persist");
                bool refused=false;
                try{loaded.ChooseCharacter(false);}catch(InvalidOperationException){refused=true;}
                Check(refused && loaded.S.Character.Angel && loaded.S.Character.XP==113,"second choice rejected by store");
                loaded.S.Options.ProgressStyle=false;loaded.S.Options.CharacterForm=2;loaded.Save();
                var restored=new Store(root,root).S;
                Check(!restored.Options.ProgressStyle && restored.Options.CharacterForm==2 && !restored.Options.AnimateCharacter &&
                    restored.Character.XP==113 && restored.Character.Angel && restored.Active=="sample",
                    "decoration, selected portrait, playback and active profile persist independently");
                loaded.S.Options.ProgressStyle=true;loaded.S.Options.CharacterForm=0;
                loaded.S.Character.AngelXP=2047;
                var window=new Shell(loaded){Page=3};
                try {
                    window.Draw();Click(window,"CharacterStage3");Render(window,1060);
                    CheckScene(window,3,"choose stage III at 2047 XP");
                }finally{window.Close();}
                var reopened=new Store(root,root);
                var profiles=new Shell(reopened);
                try {
                    profiles.Draw();Render(profiles,1060);
                    CheckScene(profiles,3,"fresh store and shell restore stage III on launch");
                    Check(reopened.S.Options.CharacterForm==3 && reopened.S.Character.XP==2047 &&
                        reopened.S.Character.Stage==10 && reopened.S.Active=="sample","reload preserves XP, profile and all ten unlocks");
                    reopened.S.Options.CharacterForm=11;profiles.Draw();Render(profiles,1060);
                    CheckScene(profiles,10,"invalid saved choice falls back to the latest unlocked stage");
                }finally{profiles.Close();}
                var legacy=J.Json().Deserialize<State>("{\"Character\":{\"HellXP\":92,\"AngelXP\":8,\"Paused\":true},\"Options\":{}}");
                Check(legacy.Options.ProgressStyle && legacy.Options.CharacterForm==0,"older settings follow the latest unlocked stage by default");
                Check(legacy.Options.AnimateCharacter && !legacy.Character.BranchChosen && legacy.Character.XP==100 &&
                    legacy.Character.Choose(false).Stage==3,"legacy pause is reset and both old XP balances are retained");
            }finally{Operations.Purge(dir,root);}
        }
        [STAThread] public static int Main(string[] args){
            try{
                string dir=Path.GetFullPath(args[0]);Directory.CreateDirectory(dir);
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                if(args.Contains("--card")){CardControls(dir);app.Shutdown();Console.WriteLine("Passed "+passed);return 0;}
                if(args.Contains("--paths")){
                    PathStorage(dir);PathUI(dir);PathDialog(dir);app.Shutdown();Console.WriteLine("Passed "+passed);return 0;
                }
                if(args.Contains("--banner-cycle")){BannerCycle(dir);app.Shutdown();Console.WriteLine("Passed "+passed);return 0;}
                if(args.Contains("--weekly")){WeeklyStorage(dir);WeeklyCycle(dir);app.Shutdown();Console.WriteLine("Passed "+passed);return 0;}
                if(args.Contains("--profile-cost")){ProfileCost(dir);app.Shutdown();return 0;}
                if(args.Contains("--themes")){
                    EvolutionChecks(dir);app.Shutdown();Console.WriteLine("Passed "+passed);return 0;
                }
                if(args.Contains("--stress")){
                    Lang.Russian=true;var demo=new Store(dir,dir,true);Start.Mock(demo);
                    Stress(demo);app.Shutdown();return 0;
                }
                if(args.Contains("--timing")){
                    Lang.Russian=true;var demo=new Store(dir,dir,true);Start.Mock(demo);
                    MeasurePicker(demo);Playback(demo,dir);app.Shutdown();return 0;
                }
                if(args.Contains("--reel")){
                    CharacterReel.Export(dir,args[2]);app.Shutdown();return 0;
                }
                Experience();Persistence(dir);PathStorage(dir);PathUI(dir);PathDialog(dir);WeeklyStorage(dir);CardControls(dir);Interface(dir);EvolutionChecks(dir);if(!args.Contains("--layout"))Sheets();app.Shutdown();
                Console.WriteLine("Passed "+passed);return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
        }
    }
}
#endif
