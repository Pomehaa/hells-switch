#if CHARACTER_CHECKS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Orbit {
    sealed partial class Shell {
        internal int RenderedStage {get{return themeStage;}}
        internal int EarnedStage {get{return S.Character.Stage;}}
        internal void RefreshCharacterPreview(){updateCharacterXP();}
        internal void ShowLayoutNotice(string message){switchMessage=message;Draw();}
    }
    static partial class CharacterChecks {
        static void WeeklyStorage(string dir){
            long now=J.Now,week=7L*24*3600;
            string path=Path.Combine(dir,"run-"+Guid.NewGuid().ToString("N"));
            try{
                var store=new Store(path,path);Start.Mock(store);
                var s=store.S;
                Check(!s.WeeklyBanner && !store.TryBeginWeeklyBanner(now),"no weekly grant on a new installation");
                s.Character.PendingXP=CharacterProgress.Threshold(9);
                Check(s.WeeklyBanner && s.WeeklyBannerDue(now),"users with enough XP before their first choice also have the weekly cap");
                s.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(9)-1}.Choose(false);
                Check(!s.WeeklyBanner && !s.WeeklyBannerDue(now) && !store.TryBeginWeeklyBanner(now),
                    "stage VIII does not consume the weekly slot");
                s.Character.HellXP++;
                s.Options.CharacterForm=5;s.Options.ProgressStyle=false;store.Save();
                Check(s.WeeklyBannerDue(now) && s.Character.Stage==9,"stage IX uses weekly cadence even with ordinary colours and a lower form");
                using(var guard=File.Open(store.Db,FileMode.Open,FileAccess.Read,FileShare.None)){
                    Check(!store.TryBeginWeeklyBanner(now) && s.LastWeeklyBannerAt==0,
                        "failed weekly timestamp write cancels the ad and restores the timestamp");
                }
                Check(store.TryBeginWeeklyBanner(now) && !store.TryBeginWeeklyBanner(now),
                    "at most one presentation is admitted");
                var reopened=new Store(path,path);s=reopened.S;
                string original=s.Active;
                s.Options.ProgressStyle=true;s.Options.CharacterForm=0;s.Active=s.Previous;
                Check(original!=s.Active && s.LastWeeklyBannerAt==now && !s.WeeklyBannerDue(now-100000) &&
                    !s.WeeklyBannerDue(now+week-1) && s.WeeklyBannerDue(now+week),
                    "relaunch, clock rollback, theme, profile and exact 168-hour boundary");
                s.Character.HellXP=CharacterProgress.Threshold(10);
                reopened.StartOtherPath(s.Character);
                Check(s.Character.Angel && s.Character.Stage==1 && s.WeeklyBanner && !s.WeeklyBannerDue(now+1),
                    "starting a second path cannot reactivate the frequent schedule");
                s.Character.AngelXP=CharacterProgress.Threshold(10)+19;
                reopened.StartOtherPath(s.Character);reopened.StartOtherPath(s.Character);
                var again=new Store(path,path);
                Check(again.S.Character.BothCompleted && !again.S.WeeklyBannerDue(now+week-1) &&
                    again.TryBeginWeeklyBanner(now+week) && !again.TryBeginWeeklyBanner(now+week+1),
                    "both unlocked paths share one rolling seven-day interval");
            }finally{Operations.Purge(dir,path);}
            var sample=new Store(dir,dir,true);Start.Mock(sample);
            var data=sample.S;
            data.Options.AnimateCharacter=false;
            var shell=new Shell(sample);
            try{
                foreach(bool effects in new[]{true,false})foreach(int earned in new[]{1,2,3,4,8,9,10}){
                    data.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(earned)}.Choose(false);
                    data.Options.ProgressStyle=effects;data.Options.CharacterForm=0;
                    data.LastWeeklyBannerAt=0;shell.Draw();
                    bool available=ElementOrNull(Render(shell,1060),"SellerBanner")!=null;
                    data.LastWeeklyBannerAt=now;shell.Draw();
                    bool recent=ElementOrNull(Render(shell,1060),"SellerBanner")!=null;
                    Check(available==(earned>=3) && recent==(available && earned<9),
                        "ad eligibility and cooldown at stage "+earned+" effects="+effects);
                }
                data.Options.ProgressStyle=true;data.Options.CharacterForm=5;shell.Draw();
                Check(ElementOrNull(Render(shell,1060),"SellerBanner")==null,"classic ad cycle cannot be restored by selecting form V at X");
                data.Options.ProgressStyle=false;data.Options.CharacterForm=0;shell.Draw();
                Check(ElementOrNull(Render(shell,1060),"SellerBanner")==null,"turning progress theme off preserves the cooldown");
                data.LastWeeklyBannerAt=0;
                foreach(int tab in new[]{1,2,3}){
                    shell.Page=tab;shell.Draw();
                    Check(ElementOrNull(Render(shell,1060),"SellerBanner")==null && data.LastWeeklyBannerAt==0,
                        "no banner and no timestamp outside Profiles tab "+tab);
                }
            }finally{shell.Close();}
        }
        static void WeeklyCycle(string dir){
            Lang.Russian=true;
            var windows=new Shell[5];
            var states=new State[5];
            var positions=new Rect[5];
            var started=Stopwatch.StartNew();
            Action<int> at=target=>{int left=target-(int)started.ElapsedMilliseconds;if(left>0)PumpFor(left);};
            Func<int,Button> ad=i=>(Button)Element((FrameworkElement)windows[i].Content,"SellerBanner");
            Func<int,Rect> controls=i=>{
                var root=(FrameworkElement)windows[i].Content;
                return Area(Tree(root).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==Lang.T("Обновить все лимиты  ·  F5")),root);
            };
            try{
                for(int i=0;i<windows.Length;i++){
                    var db=new Store(dir,dir,true);Start.Mock(db);var s=states[i]=db.S;
                    s.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(i==1?9:10)}.Choose(i==1);
                    s.Options.ProgressStyle=i<2;s.Options.AutoHeight=false;s.Options.AnimateCharacter=false;
                    var w=windows[i]=new Shell(db){Width=i==1?830:1060,Height=i==4?475:740,
                        TestBannerActive=i!=3,TestBannerMotion=i!=1,ShowInTaskbar=false,ShowActivated=false,
                        Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
                    w.Show();w.UpdateLayout();
                }
                Tree(windows[4]).OfType<ScrollViewer>().Single().ScrollToEnd();
                PumpFor(120);
                started.Restart();
                for(int i=0;i<windows.Length;i++){
                    positions[i]=controls(i);
                    Check(!ad(i).IsVisible && !ad(i).IsHitTestVisible && states[i].LastWeeklyBannerAt==0,
                        "weekly banner is initially hidden and uncounted "+i);
                }
                at(3200);
                windows[0].Draw();windows[0].UpdateLayout();
                at(5300);
                Check(states.All(s=>s.LastWeeklyBannerAt==0),"no impressions before the visibility delay, including after redraw");
                at(8100);
                for(int i=0;i<3;i++){
                    var b=ad(i);var root=(FrameworkElement)windows[i].Content;
                    Check(states[i].LastWeeklyBannerAt>0 && b.IsVisible && b.IsHitTestVisible && b.Focusable &&
                        ((ShopBanner)b.Content).HasAnimatedProperties==(i!=1) && positions[i]==controls(i),
                        "weekly appearance after seven seconds, fixed actions and correct motion "+i);
                    var rect=Area(b,root);
                    if(i<2)Check(Area(Tree(root).OfType<CharacterPortrait>().Single(),root).Right+4<=rect.Left &&
                        rect.Right+4<=positions[i].Left && rect.Width>=180,"weekly banner clears the portrait and buttons "+i);
                    Render(windows[i],(int)windows[i].Width,Path.Combine(dir,"weekly-"+i+".png"));
                }
                Check(states[3].LastWeeklyBannerAt==0 && !ad(3).IsVisible,"a background window cannot consume the weekly impression");
                Check(states[4].LastWeeklyBannerAt==0 && !ad(4).IsVisible,"a scrolled-off header cannot consume the weekly impression");
                long timestamp=states[0].LastWeeklyBannerAt;
                windows[0].Draw();windows[0].UpdateLayout();PumpFor(100);
                Check(ad(0).IsVisible && states[0].LastWeeklyBannerAt==timestamp,"refresh preserves the original weekly slot");
                Click(windows[2],"Персонаж");Click(windows[2],"Профили");
                Check(ElementOrNull(Render(windows[2],1060),"SellerBanner")==null,"returning to Profiles never replays this week's banner");
                at(12800);
                Check(ad(0).IsVisible && ad(1).IsVisible,"weekly banner stays visible during its short presentation");
                at(15600);
                for(int i=0;i<2;i++){
                    var b=ad(i);
                    Check(!b.IsVisible && !b.IsHitTestVisible && !b.Focusable && !((ShopBanner)b.Content).HasAnimatedProperties &&
                        positions[i]==controls(i),"automatic hide after eight seconds including reduced motion "+i);
                    windows[i].Draw();
                    Check(ElementOrNull(Render(windows[i],(int)windows[i].Width),"SellerBanner")==null,
                        "cooldown redraw removes the banner and its timer "+i);
                }
            }finally{foreach(var w in windows)if(w!=null)w.Close();}
        }
        static void BannerCycle(string dir){
            Lang.Russian=true;
            var windows=new Shell[4];
            var refreshPosition=new Rect[windows.Length];
            var addPosition=new Rect[windows.Length];
            try{
                for(int i=0;i<windows.Length;i++){
                    var db=new Store(dir,dir,true);Start.Mock(db);
                    int level=i<2?3:8;
                    db.S.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(level)}.Choose(i==1);
                    db.S.Options.ProgressStyle=i%2==1;
                    db.S.Options.CharacterForm=level;
                    db.S.Options.AnimateCharacter=false;
                    db.S.Options.AutoHeight=false;
                    var w=windows[i]=new Shell(db){Width=1060,Height=740,ShowInTaskbar=false,ShowActivated=false,TestBannerMotion=i<2,
                        Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
                    w.Show();
                }
                var elapsed=Stopwatch.StartNew();
                Action<int,bool> inspect=(seconds,visible)=>{
                    int wait=seconds*1000-(int)elapsed.ElapsedMilliseconds;
                    if(wait>0)PumpFor(wait);
                    for(int i=0;i<windows.Length;i++){
                        var w=windows[i];w.UpdateLayout();
                        var root=(FrameworkElement)w.Content;
                        var banner=(Button)Element(root,"SellerBanner");
                        var art=(ShopBanner)banner.Content;
                        var slot=Tree(root).OfType<Viewbox>().Single(v=>v.Child==banner);
                        var controls=Tree(root).OfType<Button>().ToArray();
                        var refresh=controls.Single(b=>AutomationProperties.GetName(b)==Lang.T("Обновить все лимиты  ·  F5"));
                        var add=controls.Single(b=>AutomationProperties.GetName(b)==Lang.T("Добавить"));
                        if(seconds==1){refreshPosition[i]=Area(refresh,root);addPosition[i]=Area(add,root);}
                        bool motion=i<2;
                        bool on=visible;
                        Check(banner.IsVisible==on && banner.IsHitTestVisible==on && art.HasAnimatedProperties==(motion && on) &&
                            Math.Abs(slot.Opacity-(on?1:0))<.01 &&
                            Area(refresh,root)==refreshPosition[i] && Area(add,root)==addPosition[i],
                            (i%2==0?"regular":"evolved")+" banner at "+seconds+"s, visible="+on+", motion="+motion+", opacity="+slot.Opacity+", fixed actions");
                    }
                };
                inspect(1,false);inspect(6,false);inspect(8,true);inspect(16,true);inspect(19,false);
                foreach(var w in windows)w.Draw();
                inspect(40,false);inspect(43,true);inspect(51,true);inspect(53,false);
                foreach(var w in windows){Click(w,"Персонаж");Click(w,"Профили");}
                elapsed.Restart();inspect(1,false);inspect(8,true);
            }finally{foreach(var w in windows)if(w!=null)w.Close();}
        }
        static void ProfileCost(string dir){
            var db=new Store(dir,dir,true);
            Lang.Russian=true;Start.Mock(db);
            db.S.Character=new CharacterProgress{PendingXP=789}.Choose(false);
            db.S.Options.AutoHeight=false;
            var w=new Shell(db){ShowInTaskbar=false,ShowActivated=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            // WPF suspends scene composition when its entire surface is outside
            // the desktop. Keep the transparent frame corner inside the bounds.
            w.IsHitTestVisible=false;
            w.Left=SystemParameters.VirtualScreenLeft-w.Width+1;
            w.Top=SystemParameters.VirtualScreenTop-w.Height+1;
            w.Show();
            try{
                var actor=Tree(w).OfType<CharacterPortrait>().Single();
                var sky=Tree(w).OfType<EvolutionLandscape>().Single();
                var banner=Element(w,"SellerBanner");
                int frames=0;actor.FrameChanged+=index=>frames++;
                PumpUntil(()=>CharacterArt.Cached("hell06")!=null);PumpFor(400);
                Console.WriteLine("PERF render tier {0} cached {1}",RenderCapability.Tier>>16,CharacterArt.Cached("hell06")!=null);
                using(var proc=Process.GetCurrentProcess()){
                    Action<string> sample=label=>{
                        PumpFor(350);
                        var duration=Stopwatch.StartNew();
                        proc.Refresh();double start=proc.TotalProcessorTime.TotalSeconds;
                        frames=0;PumpFor(3000);duration.Stop();
                        proc.Refresh();
                        Console.WriteLine("PERF {0}: {1:F1}% core, {2:F1} fps, {3:F0} MiB",
                            label,(proc.TotalProcessorTime.TotalSeconds-start)*100/duration.Elapsed.TotalSeconds,
                            frames/duration.Elapsed.TotalSeconds,proc.WorkingSet64/1048576d);
                    };
                    sample("profile");
                    banner.Visibility=Visibility.Hidden;sample("without banner");
                    foreach(var plate in sky.Children.OfType<FrameworkElement>())plate.CacheMode=null;
                    sample("uncached scenery");
                    sky.Visibility=Visibility.Hidden;sample("without scenery");
                    actor.Visibility=Visibility.Hidden;sample("sparks and trail");
                    w.WindowState=WindowState.Minimized;sample("minimized");
                }
            }finally{w.Close();}
        }
        static Rect Area(FrameworkElement node,FrameworkElement root){
            return node.TransformToAncestor(root).TransformBounds(new Rect(node.RenderSize));
        }
        static FrameworkElement Element(FrameworkElement root,string id){
            return Tree(root).OfType<FrameworkElement>().Single(n=>AutomationProperties.GetAutomationId(n)==id);
        }
        static FrameworkElement ElementOrNull(FrameworkElement root,string id){
            return Tree(root).OfType<FrameworkElement>().FirstOrDefault(n=>AutomationProperties.GetAutomationId(n)==id);
        }
        static void CheckScene(Shell shell,int stage,string note){
            var root=(FrameworkElement)shell.Content;
            var landscape=Tree(root).OfType<EvolutionLandscape>().Single();
            bool ground=landscape.Children.OfType<FrameworkElement>().Any(x=>x.VerticalAlignment==VerticalAlignment.Bottom);
            string[] roman={"I","II","III","IV","V","VI","VII","VIII","IX","X"};
            var coins=Tree(root).OfType<TextBlock>().Where(t=>roman.Contains(t.Text)).ToArray();
            Check(shell.RenderedStage==stage && ground==(stage>=9) &&
                (shell.Page==3?coins.Length==0:coins.Length==1 && coins[0].Text==roman[stage-1]) &&
                (ElementOrNull(root,"SellerBanner")!=null)==(shell.Page==0 && shell.EarnedStage>=3),
                note+" · page "+shell.Page+", expected "+stage+", rendered "+shell.RenderedStage+", ground="+ground);
        }
        static string[] Commands(FrameworkElement root){
            var viewer=Tree(root).OfType<ScrollViewer>().Single();
            // The overlay preview creates fresh sample profiles on each draw.
            // Its multiline tooltip includes absolute times that can roll over
            // between renders. Compare command labels, including each sample name.
            return Tree(viewer).OfType<Button>().Where(b=>AutomationProperties.GetAutomationId(b)!="ProgressStyle")
                .Select(b=>AutomationProperties.GetName(b).Split('\n')[0]).ToArray();
        }
        static void CheckControl(FrameworkElement root,bool enabled){
            var button=Element(root,"ProgressStyle");
            var track=Area(Element(root,"ProgressTrack"),root);
            var ball=Area(Element(root,"ProgressKnob"),root);
            Check(track.Contains(ball) && Area(button,root).Contains(track) &&
                Math.Abs(ball.Top-track.Top-4)<1.1 && Math.Abs((enabled?track.Right-ball.Right:ball.Left-track.Left)-4)<1.1 &&
                AutomationProperties.GetItemStatus(button)==Lang.T(enabled?"Включено":"Выключено"),
                "the progress switch and knob stay within their bounds, active="+enabled);
        }
        static bool HitsButton(FrameworkElement root,Button button,double x,double y){
            var hit=VisualTreeHelper.HitTest(root,new Point(x,y));
            for(var item=hit==null?null:hit.VisualHit;item!=null;item=VisualTreeHelper.GetParent(item))
                if(item==button)return true;
            return false;
        }
        static Rect InspectCard(FrameworkElement root,bool enabled,string key){
            var card=Element(root,"CharacterCard");
            var detail=Element(card,"CharacterDetails");
            var toggle=(Button)Element(card,"ProgressStyle");
            var box=Area(card,root);
            var row=Area(toggle,root);
            var track=Area(Element(toggle,"ProgressTrack"),root);
            var body=Area(detail,root);
            var title=Tree(toggle).OfType<TextBlock>().Single();
            var gallery=Tree(root).OfType<TextBlock>().Single(x=>x.Text==Lang.T("Эволюции"));
            string label=Lang.T("Оформление по прогрессу");
            var extent=Tree(detail).OfType<FrameworkElement>()
                .Where(x=>x is Button || x is TextBlock || x is Grid).Select(x=>Area(x,root)).ToArray();
            bool inside=box.Contains(row) && row.Height>=44 && row.Top>=body.Bottom &&
                extent.All(r=>r.Top>=box.Top && r.Bottom<=row.Top) &&
                Math.Abs(row.Left-body.Left)<=1 && Math.Abs(track.Right-body.Right)<=1 &&
                row.Left>box.Left+box.Width*.45 && box.Bottom<Area(gallery,root).Top;
            bool single=title.Text==label && title.FontSize>=14 && title.ActualHeight<25 &&
                AutomationProperties.GetName(toggle)==label && AutomationProperties.GetHelpText(toggle).Length>12 &&
                AutomationProperties.GetItemStatus(toggle)==Lang.T(enabled?"Включено":"Выключено") &&
                Tree(root).OfType<Button>().Count(x=>AutomationProperties.GetAutomationId(x)=="ProgressStyle")==1;
            double y=row.Top+row.Height*.5;
            bool hits=HitsButton(root,toggle,row.Left+5,y) && HitsButton(root,toggle,track.Left-10,y) &&
                HitsButton(root,toggle,track.Left+track.Width*.5,y);
            if(!(inside && single && hits))
                Console.WriteLine("card {0} details {1} row {2} track {3} inside {4} label {5} hit {6}",box,body,row,track,inside,single,hits);
            Check(inside && single && hits,"single full-width progress toggle inside the card "+key);
            return track;
        }
        static void CardControls(string dir){
            var db=new Store(dir,dir,true);
            Start.Mock(db);
            var s=db.S;
            s.Options.AnimateCharacter=false;s.Options.Theme=0;s.Options.Night=false;s.Options.Graphite=true;
            s.Options.Background="#121417";s.Options.Surface="#202529";s.Options.Accent="#96EDCA";
            var shell=new Shell(db){Page=3};
            try{
                foreach(bool ru in new[]{true,false})foreach(bool angel in new[]{true,false}){
                    Lang.Russian=ru;
                    string key=(ru?"ru":"en")+(angel?"-angel":"-hell");
                    var c=s.Character=new CharacterProgress{BranchChosen=true,Angel=angel,HellXP=2305,AngelXP=2025};
                    foreach(int n in Enumerable.Range(1,10)){
                        int width=n==10?1060:830;
                        s.Options.CharacterForm=n==10?0:n;
                        s.Options.ProgressStyle=false;shell.Draw();
                        var classic=Render(shell,width,n==10?Path.Combine(dir,key+"-off.png"):null);
                        var off=InspectCard(classic,false,key+" off "+n);
                        Click(shell,"ProgressStyle");
                        var evolved=Render(shell,width,n==10?Path.Combine(dir,key+"-on.png"):null);
                        var on=InspectCard(evolved,true,key+" on "+n);
                        Check(Math.Abs(on.Left-off.Left)<=1 && Math.Abs(on.Top-off.Top)<=1 && on.Size==off.Size &&
                            shell.RenderedStage==n && c.AngelXP==2025 && c.HellXP==2305 && s.Character==c &&
                            s.Options.CharacterForm==(n==10?0:n) && s.Active=="1",
                            "theme change keeps track, XP, form and profile in place "+key+" "+n);
                    }
                    var oldButton=Element(Render(shell,1060),"ProgressStyle");
                    if(angel)c.AngelXP++;else c.HellXP++;
                    shell.RefreshCharacterPreview();
                    Check(Element(Render(shell,1060),"ProgressStyle")==oldButton,
                        "same-stage XP updates preserve the actual button "+key);
                    foreach(int width in new[]{830,1060,1320}){
                        var small=Render(shell,width,null,475);
                        var viewer=Tree(small).OfType<ScrollViewer>().Single();
                        viewer.ScrollToVerticalOffset(92);small.UpdateLayout();
                        var toggle=Area(Element(small,"ProgressStyle"),small);
                        Check(Area(viewer,small).Contains(toggle),"toggle reachable at minimum height "+key+" "+width);
                    }
                    s.Character=new CharacterProgress{PendingXP=26}.Choose(angel);
                    s.Options.CharacterForm=0;shell.Draw();Click(shell,"CharacterStage10");
                    var preview=Render(shell,830,ru?Path.Combine(dir,key+"-locked.png"):null);
                    InspectCard(preview,true,key+" locked");
                    Click(shell,"ProgressStyle");
                    var normal=Render(shell,830);
                    InspectCard(normal,false,key+" locked");
                    Check(!Tree(normal).OfType<CharacterPortrait>().Any() && s.Character.Stage==2 && s.Character.XP==26 &&
                        s.Options.CharacterForm==0,"a theme change on a locked preview reveals no artwork "+key);
                }
            }finally{shell.Close();Lang.Russian=true;}
        }
        static void LongDashboard(Shell shell,State s,string dir){
            var c=s.Character=new CharacterProgress{PendingXP=689}.Choose(false);
            s.Options.ProgressStyle=true;s.Options.CharacterForm=0;
            for(int i=4;i<=7;i++){
                s.Profiles.Add(new Profile{Id=i.ToString(),Name=i==5?"Основной профиль разработки":"Проект "+i,Plan="Plus",
                    Five=82-i,Week=46+i,FiveAt=J.Now+3600,WeekAt=J.Now+60900,Checked=J.Now});
            }
            s.Profiles[1].Name="illustration.box24";
            s.Profiles[6].Blocked=true;
            s.Active="5";s.Previous="1";shell.Page=0;shell.Draw();
            var root=Render(shell,1060,Path.Combine(dir,"profiles-7.png"),1000);
            var controls=Tree(root).OfType<Button>().Where(b=>AutomationProperties.GetName(b)==Lang.T("Параметры профиля")).ToArray();
            Check(controls.Length==7 && Tree(root).OfType<TickMeter>().Count()==14 &&
                Tree(root).OfType<Button>().Count(b=>AutomationProperties.GetName(b)==Lang.T("Вернуться"))==1,
                "seven rows retain both meters, the previous profile and every menu");
            CheckSummaryName(root,s.Profiles[1].Name);
            string note="Проверка расположения сообщения";
            shell.ShowLayoutNotice(note);
            root=Render(shell,830,Path.Combine(dir,"profiles-7-narrow.png"),600);
            var notice=Tree(root).OfType<TextBlock>().Single(t=>t.Text==note);
            var actor=Tree(root).OfType<CharacterPortrait>().Single();
            Check(Area(notice,root).Top>Area(actor,root).Bottom,"the summary portrait leaves notices readable");
            var pair=Tree(root).OfType<TextBlock>().Single(t=>t.Text==ProfileDisplay.Pair(s.Find(s.Active)));
            Check(pair.ActualWidth>=180,"both active percentages have room next to the return action");
            CheckSummaryName(root,s.Profiles[1].Name);
            var viewer=Tree(root).OfType<ScrollViewer>().Single();
            viewer.ScrollToEnd();root.UpdateLayout();
            var last=Tree(root).OfType<Button>().Last(b=>AutomationProperties.GetName(b)==Lang.T("Параметры профиля"));
            Check(viewer.ScrollableHeight>0 && Area(viewer,root).Contains(Area(last,root)),
                "the last profile menu is reachable on a short screen");
            var backdrop=Tree(root).OfType<EvolutionLandscape>().Single();
            Check(backdrop.ActualHeight>viewer.ActualHeight && backdrop.CacheMode==null &&
                backdrop.Children.OfType<FrameworkElement>().Where(el=>el.CacheMode!=null).Sum(el=>el.ActualHeight)==239,
                "the long list does not allocate a bitmap the height of all profiles");
            shell.ShowLayoutNotice("");s.Active="";shell.Draw();
            root=Render(shell,830,Path.Combine(dir,"profiles-unsaved.png"));
            var save=Tree(root).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==Lang.T("Сохранить текущий"));
            Check(save.ActualWidth>=((FrameworkElement)save.Content).DesiredSize.Width+save.Padding.Left+save.Padding.Right,
                "saving an unlisted profile remains accessible with the complete button label");
            shell.Page=3;shell.Draw();Click(shell,"CharacterStage3");Click(shell,"CharacterStage9");Click(shell,"К персонажу");
            root=Render(shell,1060);
            CheckScene(shell,3,"locked previews preserve the style");
            Check(s.Options.CharacterForm==3 && c.XP==689 &&
                AutomationProperties.GetName(Tree(root).OfType<CharacterPortrait>().Single())==Lang.T("@stage.hell.03.name.ru"),
                "return from a locked stage keeps the selected unlocked portrait");
            c.HellXP=CharacterProgress.Threshold(7);shell.RefreshCharacterPreview();Render(shell,1060);
            CheckScene(shell,3,"a new unlock keeps an explicit lower selection");
            Click(shell,"LatestCharacterForm");root=Render(shell,1060);
            CheckScene(shell,7,"returning to latest uses the new unlock");
            var before=Tree(root).OfType<CharacterPortrait>().Single();
            c.HellXP=901;shell.RefreshCharacterPreview();root=Render(shell,1060);
            Check(Tree(root).OfType<CharacterPortrait>().Single()==before &&
                Tree(root).OfType<TextBlock>().Any(x=>x.Text==String.Format(Lang.T("Всего {0} XP"),901)),
                "XP changes within a stage preserve the active portrait");
            c.HellXP=CharacterProgress.Threshold(8);shell.RefreshCharacterPreview();root=Render(shell,1060);
            Check(Tree(root).OfType<CharacterPortrait>().Single()!=before &&
                AutomationProperties.GetName(Tree(root).OfType<CharacterPortrait>().Single())==Lang.T("@stage.hell.08.name.ru") && shell.RenderedStage==8,
                "crossing an XP threshold rebuilds the scene for the new stage");
        }
        static void CheckSummaryName(FrameworkElement root,string value){
            var title=Tree(root).OfType<TextBlock>().First(t=>t.Text==value);
            var action=Tree(root).OfType<Button>().Single(t=>AutomationProperties.GetName(t)==Lang.T("Перейти"));
            var full=new TextBlock{Text=value,FontSize=title.FontSize,FontFamily=title.FontFamily,FontWeight=title.FontWeight};
            TextOptions.SetTextFormattingMode(full,TextFormattingMode.Ideal);
            full.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Check(title.FontSize>=18 && title.ActualWidth>=full.DesiredSize.Width &&
                !Area(title,root).IntersectsWith(Area(action,root)),
                "long recommended name fits without clipping at "+root.ActualWidth);
        }
        static void SummaryActions(string dir){
            foreach(bool russian in new[]{true,false}){
                Lang.Russian=russian;
                var db=new Store(dir,dir,true);Start.Mock(db);
                var s=db.S;s.Previous="3";s.Options.AnimateCharacter=false;s.Options.HideMail=true;
                s.Profiles[0].Name="studio-pixel+42";s.Profiles[1].Name="illustration.box24";
                var shell=new Shell(db);
                try{
                    foreach(bool angel in new[]{false,true}){
                        s.Character=new CharacterProgress{PendingXP=2047}.Choose(angel);
                        shell.Draw();
                        string key=(angel?"angel":"hell")+"-actions-"+(russian?"ru":"en");
                        foreach(int width in new[]{1060,830,1320,1060}){
                            string file=width>1060?null:Path.Combine(dir,key+"-"+width+".png");
                            var root=Render(shell,width,file);
                            var buttons=Tree(root).OfType<Button>().ToArray();
                            var back=buttons.Single(b=>AutomationProperties.GetName(b)==Lang.T("Вернуться"));
                            var go=buttons.Single(b=>AutomationProperties.GetName(b)==Lang.T("Перейти"));
                            var title=Tree(root).OfType<TextBlock>().First(t=>t.Text==s.Profiles[0].Name);
                            var actor=Area(Tree(root).OfType<CharacterPortrait>().Single(),root);
                            var limits=Area(Tree(root).OfType<TextBlock>().Single(t=>t.Text==ProfileDisplay.Pair(s.Profiles[0])),root);
                            var left=Area(back,root);var right=Area(go,root);
                            Check(left.Height==34 && right.Height==34 && Math.Abs(left.Top-right.Top)<=1 &&
                                Area(title,root).Right+8<=left.Left && left.Bottom<=limits.Top &&
                                left.Right<actor.Left && right.Left>actor.Right && ((string)back.ToolTip).Contains(s.Profiles[2].Name) &&
                                (width<1060 || ((TextBlock)back.Content).Text==Lang.T("Вернуться")),
                                key+" both actions share the name row with space for limits, width "+width);
                            CheckSummaryName(root,s.Profiles[1].Name);
                        }
                    }
                }finally{shell.Close();Lang.Russian=true;}
            }
        }
        static void EvolutionChecks(string dir){
            var db=new Store(dir,dir,true);
            Lang.Russian=true;Start.Mock(db);
            var s=db.S;
            s.Options.Theme=1;s.Options.HideMail=true;s.Options.AnimateCharacter=false;
            s.Options.Background="#12101A";s.Options.Accent="#FD7728";
            s.Options.OtherPalette=new SavedPalette{Index=2,Background="#FFF0EB",Ink="#250818"};
            var shell=new Shell(db);
            try{
                shell.Draw();
                var root=Render(shell,1060);
                Check(!Tree(root).OfType<EvolutionLandscape>().Any() && !Tree(root).OfType<CharacterPortrait>().Any(),
                    "no decorations before path confirmation");
                foreach(bool angel in new[]{false,true}){
                    string key=angel?"angel":"hell";
                    foreach(int n in new[]{10,6,1,2,3,4,5,7,8,9}){
                        var c=s.Character=new CharacterProgress{PendingXP=n==6?689:CharacterProgress.Threshold(n)}.Choose(angel);
                        shell.Page=0;shell.Draw();
                        root=Render(shell,1080,Path.Combine(dir,key+"-profiles-"+n+".png"));
                        var mascot=Tree(root).OfType<CharacterPortrait>().Single();
                        var banner=ElementOrNull(root,"SellerBanner");
                        var refresh=Tree(root).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==Lang.T("Обновить все лимиты  ·  F5"));
                        var panel=Tree(root).OfType<ScrollViewer>().Single();
                        Console.WriteLine("{0} {1}: actor {2} banner {3} refresh {4} scroll {5}",
                            key,n,Area(mascot,root),banner==null?"hidden":Area(banner,root).ToString(),Area(refresh,root),panel.ScrollableHeight);
                        Check((n<3?banner==null:banner!=null) &&
                            Math.Abs(Area(mascot,root).Left+mascot.ActualWidth*.5-540)<8 && panel.ScrollableHeight<=1 &&
                            Tree(root).OfType<TickMeter>().Count()==6 && Tree(root).OfType<EvolutionLandscape>().Count()==1,
                            key+" "+n+" uses the ad gate and keeps live stats");
                        if(banner!=null)
                            Check(Area(mascot,root).Right+4<=Area(banner,root).Left && Area(banner,root).Width>=190,
                                key+" "+n+" banner stays clear of the character in a regular window");
                        root=Render(shell,830,n==10?Path.Combine(dir,key+"-profiles-narrow.png"):
                            n==8?Path.Combine(dir,key+"-profiles-8-narrow.png"):null);
                        if(banner!=null)
                            Check(!Area(banner,root).IntersectsWith(Area(refresh,root)) &&
                                Area(mascot,root).Right+4<=Area(banner,root).Left && Area(banner,root).Width>=180 &&
                                Area(banner,root).Right+4<=Area(refresh,root).Left,
                                key+" "+n+" narrow banner fits between the character and the controls");
                        else Check(!Tree(root).OfType<FrameworkElement>().Any(x=>AutomationProperties.GetAutomationId(x)=="SellerBanner"),
                            key+" "+n+" keeps the banner out before stage three");
                        if(n!=10 && n!=6)continue;
                        shell.Page=3;shell.Draw();
                        root=Render(shell,1080,Path.Combine(dir,key+"-character-"+n+".png"));
                        CheckControl(root,true);
                        Check(c.Stage==n && Tree(root).OfType<TextBlock>().Any(x=>x.Text==String.Format(Lang.T("Активно эффектов · {0} из {1}"),n,10)),
                            "effect count follows earned stage "+key+"/"+n);
                        if(n==6)continue;
                        Click(shell,"CharacterStage3");
                        root=Render(shell,1060,Path.Combine(dir,key+"-earlier.png"));
                        Check(c.XP==2025 && c.Stage==10 && s.Options.CharacterForm==3,"earlier portrait keeps all XP and unlocks");
                        CheckScene(shell,3,key+" X -> III on the character page");
                        Check(Tree(root).OfType<TextBlock>().Any(t=>t.Text=="Активно эффектов · 3 из 10") &&
                            Tree(root).OfType<TextBlock>().Any(t=>t.Text=="Открыто 10 из 10") &&
                            AutomationProperties.GetItemStatus(Element(root,"CharacterStage3"))=="Выбрано" &&
                            AutomationProperties.GetItemStatus(Element(root,"CharacterStage10"))=="Открыта",
                            key+" active effect count and selected tile are independent of earned progress");
                        Click(shell,Lang.T("Профили"));
                        root=Render(shell,1060,Path.Combine(dir,key+"-profiles-earlier.png"));
                        CheckScene(shell,3,key+" X -> III on the profiles page");
                        Check(AutomationProperties.GetName(Tree(root).OfType<CharacterPortrait>().Single())==Lang.T(angel?"@stage.angel.03.name.ru":"@stage.hell.03.name.ru"),
                            "chosen portrait reaches the profile summary");
                        Click(shell,Lang.T("Настройки"));Render(shell,1060);
                        CheckScene(shell,3,key+" settings follow the selected portrait");
                        Click(shell,Lang.T("Оформление"));Render(shell,1060);
                        CheckScene(shell,3,key+" appearance follows the selected portrait");
                        Click(shell,"ProgressStyle");Click(shell,Lang.T("Персонаж"));
                        Click(shell,"CharacterStage4");Render(shell,830);
                        Check(shell.RenderedStage==0 && s.Options.CharacterForm==4 && !Tree((FrameworkElement)shell.Content).OfType<EvolutionLandscape>().Any(),
                            key+" the ordinary palette stays in place during selection");
                        Click(shell,"ProgressStyle");Render(shell,830);
                        CheckScene(shell,4,key+" enabling effects uses the selection made in ordinary mode");
                        foreach(int selected in new[]{8,9,10,7,6,5,4,3,2,1}){
                            Click(shell,"CharacterStage"+selected);Render(shell,830);
                            CheckScene(shell,selected,key+" direct selection with all stages unlocked");
                            Click(shell,Lang.T("Профили"));Render(shell,830);
                            CheckScene(shell,selected,key+" selected style on profiles");
                            Click(shell,Lang.T("Персонаж"));
                        }
                        Click(shell,"LatestCharacterForm");Render(shell,830);
                        CheckScene(shell,10,key+" restore all unlocked effects");
                        Check(s.Options.CharacterForm==0,"return to latest portrait");
                        root=Render(shell,830);
                        var enabledControl=Area(Element(root,"ProgressStyle"),root);
                        Click(shell,"ProgressStyle");
                        root=Render(shell,830,Path.Combine(dir,key+"-classic.png"));
                        CheckControl(root,false);
                        var disabledControl=Area(Element(root,"ProgressStyle"),root);
                        Check(Math.Abs(disabledControl.Left-enabledControl.Left)<=1 && Math.Abs(disabledControl.Top-enabledControl.Top)<=1,
                            "character progress control stays under the pointer after a theme change");
                        Check(!s.Options.ProgressStyle && !Tree(root).OfType<EvolutionLandscape>().Any() &&
                            ((SolidColorBrush)shell.Background).Color==Color.FromRgb(18,16,26) &&
                            Tree(root).OfType<CharacterPortrait>().Count()==1 &&
                            c.XP==2025 && s.Options.Accent=="#FD7728","regular colors, XP and the gallery survive disabling effects");
                        Click(shell,Lang.T("Оформление"));root=Render(shell,830);
                        var appearance=Commands(root);CheckControl(root,false);
                        Click(shell,Lang.T("Настройки"));root=Render(shell,830);
                        var settings=Commands(root);
                        int sliders=Tree(root).OfType<Slider>().Count();
                        Click(shell,Lang.T("Оформление"));Click(shell,"ProgressStyle");
                        root=Render(shell,1060,Path.Combine(dir,key+"-appearance.png"));
                        CheckControl(root,true);
                        var evolvedAppearance=Commands(root);
                        Check(appearance.OrderBy(x=>x).SequenceEqual(evolvedAppearance.OrderBy(x=>x)),"all regular appearance controls retained");
                        root=Render(shell,830,Path.Combine(dir,key+"-appearance-narrow.png"));CheckControl(root,true);
                        Click(shell,Lang.T("Настройки"));
                        root=Render(shell,1060,Path.Combine(dir,key+"-settings.png"));
                        Check(settings.SequenceEqual(Commands(root)) && Tree(root).OfType<Slider>().Count()==sliders &&
                            Tree(root).OfType<TextBlock>().Any(x=>x.Text==Lang.T("Хранение")),"full settings list, limits, storage and hotkeys retained");
                        Click(shell,Lang.T("Оформление"));Click(shell,Lang.T("Океан"));
                        Check(!s.Options.ProgressStyle && s.Options.Theme==4 && s.Character.XP==2025,"regular palette exits decoration without a reset");
                        Click(shell,Lang.T("Черника"));s.Options.Background="#12101A";s.Options.Accent="#FD7728";
                        Click(shell,"ProgressStyle");
                    }
                }
                LongDashboard(shell,s,dir);
                SummaryActions(dir);
            }finally{shell.Close();}
        }
    }
}
#endif
