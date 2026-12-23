#if HEALTH_CHECKS
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Linq;
using System.Text.RegularExpressions;

namespace Orbit {
    sealed partial class CodexSignals {
        internal static int Replay(string home,CodexSignals history){
            // Replay the observer ten seconds after each error. Use timestamps
            // and the same fixed categories as production, no chat identifiers.
            IntPtr db=IntPtr.Zero;
            string path=Path.Combine(home,"logs_2.sqlite");
            Store.RejectLink(home);
            foreach(string suffix in new[]{"","-wal","-shm","-journal"})Store.RejectLink(path+suffix);
            try{
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException();
                int count=0;
                foreach(var e in history.Errors){
                    var snapshot=new CodexSignals();
                    var culture=System.Globalization.CultureInfo.InvariantCulture;
                    ReadActivity(db,snapshot,(e.At-2).ToString(culture),(e.At+10).ToString(culture));
                    if(snapshot.Chats.Any(c=>c.At==e.At && c.Error==e.Kind))count++;
                }
                return count;
            }finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
        }
        internal static void Fixture(string home,long at,Action<Action<int,string,string,string>> scenario=null){
            var file=Path.Combine(home,"logs_2.sqlite");
            if(File.Exists(file))throw new IOException();
            IntPtr db;
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out db,6,IntPtr.Zero)!=0)throw new IOException();
            try{
                Action<string> sql=q=>Query(db,q,delegate{});
                sql("CREATE TABLE logs(ts INTEGER, ts_nanos INTEGER, target TEXT, thread_id TEXT, process_uuid TEXT, feedback_log_body TEXT)");
                int nanos=0;
                Action<int,string,string,string> insert=(delta,chat,kind,body)=>{
                    var parts=chat.Split('/');
                    sql("INSERT INTO logs VALUES("+(at+delta)+","+(++nanos)+",'codex_core::"+kind+"','"+parts[0]+"','"+
                        (parts.Length>1?parts[1]:"pc")+"','meta model=gpt-6.3-astra "+body.Replace("'","''")+"')");
                };
                if(scenario!=null){scenario(insert);return;}
                insert(-15,"A","history_item_count","history_items=30 input_items=28 covered_items=30");
                insert(-5,"B","history_item_count","history_items=50 input_items=49 covered_items=50");
                insert(2,"A","history_item_count","history_items=40 input_items=38 covered_items=40");
                insert(3,"B","session::turn","model.reasoning_effort=xhigh}:turn Turn error: Audio input is not supported by this model. total_usage_tokens=110 private-data");
                insert(4,"A","session::turn","Turn error: unexpected status 403 Forbidden total_usage_tokens=120 secret-value");
                insert(5,"C","session::turn","Turn error: 401 Unauthorized total_usage_tokens=130");
                insert(6,"B","session::turn","Turn error: Failed to resume thread total_usage_tokens=140");
                insert(7,"B","session::turn","Turn error: unknown private-error total_usage_tokens=145");
                insert(8,"B","session::turn","total_usage_tokens=150 no error");
                insert(-86400,"B","session::turn","Turn error: oldest ignored");
            }finally{sqlite3_close(db);}
        }
    }

    sealed partial class Shell {
        internal string TestBadge(CodexSignals data){
            observedProfile=S.Active;
            signals=data;
            RefreshHealthHint();
            return chatBadge!=null && chatBadge.Visibility==Visibility.Visible?chatBadge.Text:"";
        }
        internal string TestPanel(Profile p,CodexSignals data){
            return String.Join("\n",((StackPanel)ChatPanel(p,data)).Children.OfType<TextBlock>().Select(t=>t.Text));
        }
        internal string TestOverlayHint(){return OverlayHealthHint();}
        internal bool BadgeFits(double width){
            var root=(FrameworkElement)Content;
            root.Measure(new Size(width,720));
            root.Arrange(new Rect(0,0,width,720));root.UpdateLayout();
            var box=healthShortcut.TransformToAncestor(root).TransformBounds(new Rect(healthShortcut.RenderSize));
            return box.Left>=0 && box.Right<=width && box.Height>=26 &&
                chatBadge.ActualWidth+1>=chatBadge.DesiredSize.Width-chatBadge.Margin.Left;
        }
    }

    static class HealthChecks {
        static int passed;
        static void Check(bool success,string detail){
            if(!success)throw new Exception("FAIL "+detail);
            passed++;Console.WriteLine("OK "+detail);
        }
        static void Accounts(string folder){
            string home=Directory.CreateDirectory(Path.Combine(folder,"fake-home")).FullName;
            var db=new Store(Path.Combine(folder,"vault"),home);
            var p=db.S.Remember(Tests.Fake("demo","workspace","1"));
            p.Five=85;p.Week=95;p.Checked=J.Now;p.Error=Health.SignIn;
            db.Save();db.Load();p=db.S.Profiles[0];
            Check(p.Error==Health.Unverified && !p.VerifiedForSwitch && p.Five==85 && p.Week==95 &&
                new UsageUpdates().Next(db.S,J.Now,false)==p,"legacy login flag becomes retryable and preserves last limits");
            var original=p.Data;
            foreach(bool ru in new[]{true,false}){
                Lang.Russian=ru;
                Func<string,string> failure=message=>ProfileDisplay.RefreshError(Rpc.Failure("account/read",J.Read("{\"message\":\""+message+"\"}")));
                Check(failure("401 Unauthorized")==Health.Challenge && failure("unknown private-error")==Health.Unverified &&
                    failure("403 Forbidden unauthorized")==Health.Denied && failure("refresh_token_reused")==Health.SignIn,
                    "account errors are classified in both languages "+ru);
                Health.Failed(p,Health.Challenge,true);
                Check(p.Error==Health.Challenge && ProfileDisplay.DiagnosticLevel(p)==1 &&
                    UsageUpdates.DueAt(p,5,J.Now)>J.Now,"single 401 remains retryable "+ru);
                p.DiagnosticAt-=60;
                Health.Failed(p,Health.Challenge,false);
                Check(p.Error==Health.Challenge && ProfileDisplay.DiagnosticLevel(p)==1 &&
                    UsageUpdates.DueAt(p,5,J.Now)>J.Now,"repeated challenge remains retryable "+ru);
                db.Save();db.Load();p=db.S.Profiles[0];
                Check(p.Error==Health.Challenge && p.AuthState=="challenge" && p.Data==original,"challenge state survives restart "+ru);
                Health.Failed(p,Health.Denied,false);
                Check(p.Error==Health.Denied && ProfileDisplay.AuthLabel(p)==Lang.T(Health.Denied) &&
                    p.Data==original && !p.VerifiedForSwitch,"403 cannot sign out or erase profile "+ru);
                Health.Success(p,new ModelCapability{Id="gpt-6.3-astra",State="audio"});
                Check(p.Fresh() && ProfileDisplay.DiagnosticLevel(p)==0 && p.Data==original &&
                    p.VerifiedForSwitch,"successful retry clears transient failure "+ru);
                Health.Success(p,new ModelCapability{Id="gpt-6.2-astra",State="no-audio"});
                Check(p.Fresh() && ProfileDisplay.OverlayRemaining(p)==85 && ProfileDisplay.DiagnosticLevel(p)==1 &&
                    ProfileDisplay.ModelLabel(p).Contains("gpt-6.2-astra"),"model warning preserves sign-in and quota "+ru);
            }
            Health.Failed(p,Health.SignIn,true);
            p.Update(Tests.Fake("demo","workspace","2"));
            Check(p.AuthState=="" && p.ModelAt==0 && p.Error=="" && !p.VerifiedForSwitch,"new sign-in invalidates stale diagnostic status");
            for(int i=0;i<45;i++)Health.Record(p,i%2==0?Health.Denied:"private-data","secret-value@example.invalid");
            var rows=J.Json().Serialize(p.Issues);
            Check(p.Issues.Count==32 && !rows.Contains("private-data") && !rows.Contains("secret-value"),"bounded journal contains allowlisted events only");
            string catalog=@"{""data"":[{""id"":""gpt-6.2-astra"",""isDefault"":true,""inputModalities"":[""text"",""image""]},{""id"":""gpt-6.3-astra"",""inputModalities"":[""text"",""image"",""audio""]}]}";
            Check(ModelCapability.Read(J.Read(catalog),"gpt-6.3-astra").State=="audio" &&
                  ModelCapability.Read(J.Read(catalog),"").State=="no-audio","configured model takes priority over default");
            Check(ModelCapability.Read(J.Read(catalog),"gpt-5.0").State=="missing" &&
                ModelCapability.Read(J.Read(@"{""data"":[{""id"":""gpt-6""}],""nextCursor"":""more""}"),"gpt-5.0").State=="unknown",
                "incomplete catalog does not prove a missing model");
            Check(ModelCapability.Read(J.Read(@"{""data"":[{""id"":""gpt-6""}]}"),"").State=="unknown" &&
                  ModelCapability.Read(J.Read(@"{""data"":[{""id"":""gpt-6""}]}"),"gpt-6").State=="listed",
                "missing modality metadata does not prove audio unavailable");
        }
        static CodexSignals Scenario(string root,Action<Action<int,string,string,string>> insert){
            var home=Path.Combine(root,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(home);
            long now=J.Now;
            CodexSignals.Fixture(home,now,insert);
            return CodexSignals.Read(home,now-900,false);
        }
        static void ChatCases(string root,CodexSignals data){
            long now=J.Now;
            const string turn="session::turn",input="session::handlers",op="op=TurnInput";
            var current=data.Latest(now);
            Check(current!=null && current.Stage==ChatStage.Reported &&
                Shell.UsageLine(data)==Lang.T("Codex получил статистику токенов."),
                "current chat reports statistics, no inferred account or charge");
            Check(data.Chats.Count==3 && data.Warning(now).Error==Health.Challenge &&
                data.Chats.Count(e=>e.Stage==ChatStage.Failed)==2,
                "two other chat errors survive a parallel success, resolved chat warning clears");
            Check(data.Errors.Single(e=>e.Kind==Health.AudioFailure).Effort=="xhigh" &&
                !J.Json().Serialize(data.Errors).Contains("xhigh"),"effort is available for diagnostics only and stays out of stored history");
            var oldAudio=Scenario(root,add=>{
                add(-13,"old",turn,"model.reasoning_effort=xhigh}:turn Turn error: Audio input is not supported by this model. private-data");
                add(-9,"new",turn,"reasoning_effort=medium total_usage_tokens=65");
            });
            Check(oldAudio.Latest(J.Now).Effort=="medium" && oldAudio.Warning(J.Now).Effort=="xhigh" &&
                oldAudio.Warning(J.Now).Model=="gpt-6.3-astra" && oldAudio.Warning(J.Now).Error==Health.AudioFailure,
                "audio rejection keeps its own request metadata across an unrelated successful chat");
            var recovery=Scenario(root,add=>{
                add(-13,"old",turn,"reasoning_effort=xhigh Turn error: Audio input is not supported by this model.");
                add(-7,"old",turn,"reasoning_effort=xhigh total_usage_tokens=131");
            });
            Check(recovery.Warning(J.Now)==null && recovery.Latest(J.Now).Stage==ChatStage.Reported &&
                recovery.Latest(J.Now).Effort=="xhigh","same-chat response retires an audio alarm without claiming audio worked");
            var injected=Scenario(root,add=>add(-2,"A",turn,"other_reasoning_effort=high Turn error: unknown reasoning_effort=low model=gpt-1"));
            Check(injected.Warning(J.Now).Effort=="" && CodexSignals.EffortOf("high-secret")=="" &&
                CodexSignals.EffortOf("custom")=="" && CodexSignals.EffortOf("persistent} ok")=="persistent",
                "only well-formed reasoning metadata before an error can reach the interface");
            var equal=Scenario(root,add=>{
                add(-15,"A",turn,"total_usage_tokens=123");
                add(-10,"A",turn,"total_usage_tokens=123");
            });
            Check(equal.Latest(J.Now).Stage==ChatStage.Reported && equal.Warning(J.Now)==null,
                "equal token counters cannot diagnose a failed login");
            var compact=Scenario(root,add=>{
                add(-12,"A",turn,"total_usage_tokens=245075");
                add(-10,"A",turn,"total_usage_tokens=51776");
                add(-9,"B",turn,"total_usage_tokens=35");
            });
            Check(compact.Chats.Count==2 && compact.Warning(J.Now)==null &&
                compact.Chats.All(e=>e.Stage==ChatStage.Reported),
                "context compaction and smaller second chat do not resemble a stuck account");
            var unknown=Scenario(root,add=>{
                add(-10,"A",turn,"total_usage_tokens=200");
                add(-9,"A",turn,"total_usage_tokens=invalid");
                add(-8,"B",turn,"total_usage_tokens=0");
                add(-7,"C",turn,"no statistics");
            });
            Check(unknown.Chats.Count==3 && unknown.Chats.All(e=>e.Stage==ChatStage.Unknown),
                "missing, zero and malformed readings cannot reuse an older successful step");
            var failure=Scenario(root,add=>{
                add(-15,"A",turn,"total_usage_tokens=204");
                add(-10,"A",turn,"Turn error: unknown private-error total_usage_tokens=222");
            });
            Check(failure.Latest(J.Now).Error==Health.OtherFailure &&
                !Shell.UsageLine(failure).Contains("private"),"unclassified error wins over a number without exposing raw message");
            var wait=Scenario(root,add=>{
                add(-30,"A",turn,"total_usage_tokens=123");
                add(-20,"A",input,op);
            });
            var started=wait.Latest(J.Now);
            Check(started.Stage==ChatStage.Waiting && wait.Warning(started.At+89)==null &&
                wait.Warning(started.At+90)==started && wait.Warning(started.At+300)==started &&
                wait.Warning(started.At+301)==null && wait.Latest(started.At-1)==null,
                "waiting, 90-second warning and 5-minute expiry have exact boundaries");
            var live=Scenario(root,add=>{
                add(-160,"A",input,op);
                add(-155,"A","history_item_count"," input_items=20 ");
                add(-20,"A","stream_events_utils","activity");
            });
            Check(live.Latest(J.Now).Stage==ChatStage.Streaming && live.Warning(J.Now)==null,
                "a streaming response clears a pending request even before final accounting");
            var incoming=live.Latest(J.Now);
            Check(live.Warning(incoming.At+89)==null && live.Warning(incoming.At+90)==incoming &&
                incoming.State(incoming.At+90)==ChatStage.Quiet && live.Warning(incoming.At+301)==null,
                "a silent partial response does not look active for five minutes");
            var resumed=Scenario(root,add=>{
                add(-140,"A","stream_events_utils","partial");
                add(-10,"A",turn,"total_usage_tokens=45");
            });
            Check(resumed.Warning(J.Now)==null && resumed.Latest(J.Now).Stage==ChatStage.Reported,
                "a later model step clears the stream pause without a new login");
            var stopped=Scenario(root,add=>{
                add(-130,"A",input,op);add(-110,"A",input,"op=Interrupt");
                add(-125,"B",input,op);add(-115,"B",input,"op=Shutdown");
                add(-100,"C",input,"op=ThreadSettings");
                add(-110,"",input,op);add(-130,"D/",input,op);
                add(-400,"D",turn,"Turn error: 401 Unauthorized");
                add(60,"E",turn,"total_usage_tokens=111");
            });
            Check(stopped.Chats.Count==0,"cancelled, stopped, unrelated, unscoped, stale and future events cannot alarm");
            var concurrent=Scenario(root,add=>{
                add(-145,"A/old",input,op);
                add(-10,"A/new",turn,"total_usage_tokens=25");
                add(-9,"B",input,op);add(-9,"B",turn,"Turn error: 403 Forbidden");
            });
            Check(concurrent.Chats.Count==3 && concurrent.Latest(J.Now).Error==Health.Denied &&
                concurrent.Chats.Any(e=>e.State(J.Now)==ChatStage.Delayed),
                "process boundaries and nanosecond order are respected");
            var boundary=CodexSignals.Read(root,now,true);
            Check(boundary.Chats.Count==0 && boundary.Errors.Count==5 &&
                Shell.UsageLine(boundary)==Lang.T("За последние 5 минут запросов в журнале нет."),
                "24-hour error history cannot confirm activity in a fresh Codex window");
            Check(CodexSignals.Read(root,now-120,true,current.At).Chats.Count==0 &&
                  CodexSignals.Read(root,now-120,false,current.At).Chats.Count==0,
                  "same-second or previous login events never enter either live view");
            var noWindow=CodexSignals.Read(root,0,true);
            Check(noWindow.Chats.Count==0 && noWindow.Errors.Count==5 &&
                Shell.UsageLine(noWindow)==Lang.T(Health.NoWindow),"no running window means no live activity claim");
            var p=new Profile{Id="fixture",Five=100,Week=80,Checked=J.Now,AuthState="ok",VerifiedForSwitch=true};
            var snapshot=J.Json().Serialize(p);
            Check(Shell.ChatAdvice(current,p,J.Now).Contains("100%") && Shell.ChatAdvice(data.Warning(J.Now),p,J.Now).Length>0 &&
                J.Json().Serialize(p)==snapshot,"a fresh 100 percent sample and chat rejection never change account state");
            p.Checked=current.At-1;
            Check(!Shell.ChatAdvice(current,p,J.Now).Contains("100%"),"a pre-request reading is not shown as a new quota measurement");
            foreach(var pair in new[]{
                new[]{"401 Unauthorized",Health.Challenge},new[]{"403 Forbidden",Health.Denied},
                new[]{"429 Too Many Requests",Health.Throttled},new[]{"Audio input is not supported",Health.AudioFailure},
                new[]{"usage_limit_reached",Health.LimitFailure},new[]{"model_not_found",Health.ModelFailure},
                new[]{"Failed to resume",Health.HistoryFailure}}){
                var test=Scenario(root,add=>add(-3,"A",turn,"Turn error: "+pair[0]+" private-user-data"));
                Check(test.Warning(J.Now).Error==pair[1] && !Shell.UsageLine(test).Contains("private"),"chat failure classified "+pair[0]);
            }
        }
        static CodexSignals FullSamples(string root){
            var home=Path.Combine(root,"full");
            Directory.CreateDirectory(home);
            long now=J.Now,reset=now+12000;
            CodexSignals.Fixture(home,now,add=>{
                add(-720,"fixture","session::turn","total_usage_tokens=200");
                add(-670,"fixture","session::turn","Turn error: 403 Forbidden total_usage_tokens=222");
                add(-2,"fixture","stream_events_utils","next step");
            });
            Func<int,long,System.Collections.Generic.Dictionary<string,object>> quota=(used,until)=>
                J.Read(J.Json().Serialize(new{rateLimits=new{primary=new{windowDurationMins=300,usedPercent=used,resetsAt=until}}}));
            var p=new Profile{Id="test"};
            p.Quota(quota(0,reset));Health.Success(p,null);
            var data=CodexSignals.Read(home,now-970,true,0,p.Checked);
            Check(p.FullFiveSince==0 && !data.StillFull(p,J.Now),"one 100 percent sample is insufficient");
            p.Checked=now-890;
            p.Quota(quota(0,reset));Health.Success(p,null);
            Check(p.FullFiveSince==now-890 && data.ReportBeforeCheck==now-720 &&
                data.StillFull(p,J.Now) && data.Latest(J.Now).Stage==ChatStage.Streaming,
                "two readings enclose an earlier model step even across a 15 minute poll and a newer stream");
            Check(!J.Json().Serialize(p).Contains("FullFiveSince"),"comparison evidence is not persisted to the profile");
            Check(!data.StillFull(p,p.Checked+301),"flat usage notice expires five minutes after the new reading");
            Check(!CodexSignals.Read(home,now-970,false,now-800,p.Checked).StillFull(p,J.Now),
                "a baseline from before sign-in cannot be compared to later activity");
            Check(!CodexSignals.Read(home,now-800,false,0,p.Checked).StillFull(p,J.Now),
                "both samples must belong to the same Codex window");
            Check(!CodexSignals.Read(home,now-970,false,0,p.Checked-1).StillFull(p,J.Now),
                "a late asynchronous result cannot confirm a newer quota check");
            Check(!CodexSignals.Read(home,now-970,false,now-720,p.Checked).StillFull(p,J.Now),
                "no flat reading from a previous login or from a failed step with numbers");
            var tie=Path.Combine(root,"tie");
            Directory.CreateDirectory(tie);
            CodexSignals.Fixture(tie,now,add=>add(-2,"fixture","session::turn","total_usage_tokens=200"));
            Check(!CodexSignals.Read(tie,now-970,false,0,now-2).StillFull(p,J.Now),
                "a step in the same second as a quota check is inconclusive");
            long saved=p.FullFiveSince;
            p.FullFiveSince=now-720;
            Check(!data.StillFull(p,J.Now),"a step at the first reading is inconclusive");
            p.FullFiveSince=saved;
            p.Blocked=true;
            Check(!data.StillFull(p,J.Now),"spending block takes precedence over a flat reading");
            p.Blocked=false;Health.Failed(p,Health.Challenge,false);
            Check(!data.StillFull(p,J.Now),"failed authentication prevents a quota comparison");
            Health.Success(p,null);
            p.Checked=now-80;p.Quota(quota(0,reset));
            Check(p.FullFiveSince==now-80 && !data.StillFull(p,J.Now),
                "a quiet third sample does not reissue the first chat notice");
            p.Checked-=2;p.Quota(quota(0,reset+18000));
            Check(p.FullFiveSince==0 && !data.StillFull(p,J.Now),"new quota window clears the comparison");
            p.Checked-=3;p.Quota(quota(2,reset+18000));
            Check(p.FullFiveSince==0 && p.Five==98 && !data.StillFull(p,J.Now),"a decrease clears the comparison");
            p.FullFiveSince=now-720;p.InvalidateReadings();
            Check(p.FullFiveSince==0,"a changed sign-in clears the previous baseline");
            return data;
        }
        static int Snapshot(string dir,string name,Shell window,Profile p,CodexSignals signals){
            var view=new Border{Child=window.HealthBody(p,signals),Background=window.Background,Padding=new Thickness(24)};
            view.Measure(new Size(552,Double.PositiveInfinity));
            int height=(int)Math.Ceiling(view.DesiredSize.Height);
            view.Arrange(new Rect(0,0,552,height));view.UpdateLayout();
            var image=new RenderTargetBitmap(552,height,96,96,PixelFormats.Pbgra32);
            image.Render(view);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
            using(var output=File.Create(Path.Combine(dir,name+".png")))enc.Save(output);
            return height;
        }
        static void Render(string dir,CodexSignals data,CodexSignals flat){
            var store=new Store(dir,dir,true);
            Lang.Russian=true;
            Start.Mock(store);
            var p=store.S.Profiles.First();
            Health.Success(p,new ModelCapability{Id="gpt-6.3-astra",State="audio"});
            Health.Failed(p,Health.Denied,false);
            var window=new Shell(store);
            window.Draw();
            var audio=new CodexSignals{Available=true,WindowAt=J.Now-40};
            audio.Chats.Add(new ChatEvent{Stage=ChatStage.Failed,At=J.Now-5,Error=Health.AudioFailure,Model="gpt-6.3-astra",Effort="xhigh"});
            Check(window.TestBadge(audio)=="Ошибка аудио" && window.TestPanel(p,audio).Contains("gpt-6.3-astra  ·  xhigh") &&
                window.TestOverlayHint().Contains("новый чат") && window.TestPanel(p,audio).Contains("текстовом"),
                "audio error badge, requested model, effort and safe next step are visible");
            Snapshot(dir,"audio",window,p,audio);
            Check(window.TestBadge(data)=="Ошибка чата" && window.TestPanel(p,data).Contains("Другой чат"),
                "footer and diagnostics show parallel chat failure");
            Check(window.TestOverlayHint().Contains("401") && !window.TestOverlayHint().Contains("private"),
                "overlay logo hint uses only sanitized activity");
            store.S.Active=store.S.Profiles[1].Id;
            Check(!window.TestOverlayHint().Contains("401"),"a changed profile cannot see the previous overlay hint");
            store.S.Active=p.Id;
            Check(!window.TestPanel(store.S.Profiles[1],data).Contains("401") &&
                window.TestPanel(store.S.Profiles[1],data).Contains("только для текущего"),
                "inactive profile never inherits live chat status");
            var delayed=new CodexSignals{Available=true,WindowAt=J.Now-400};
            delayed.Chats.Add(new ChatEvent{Stage=ChatStage.Waiting,At=J.Now-100});
            Check(window.TestBadge(delayed)=="Нет ответа 90 с" && window.TestBadge(new CodexSignals())=="",
                "delayed response badge clears with missing diagnostic data");
            var quiet=new CodexSignals{Available=true,WindowAt=J.Now-400};
            quiet.Chats.Add(new ChatEvent{Stage=ChatStage.Streaming,At=J.Now-100});
            Check(window.TestBadge(quiet)=="Пауза 90 с" && window.TestPanel(p,quiet).Contains("Ответ начался"),
                "stalled stream and unanswered request have distinct messages");
            Health.Success(p,null);p.Five=100;p.FullFiveSince=flat.ReportBeforeCheck-90;p.Checked=flat.ComparedAt;
            Check(window.TestBadge(flat)=="Всё ещё 100%" && window.TestPanel(p,flat).Contains("Два замера"),
                "neutral 100 percent badge and explanation visible next to the active chat");
            Check(window.TestOverlayHint().Contains("Два замера"),"active overlay exposes the same 100 percent comparison");
            Check(window.TestBadge(data)=="Ошибка чата","real chat errors take priority over quota explanations");
            p.Five=99;
            Check(window.TestBadge(flat)=="","percentage change removes the badge without another chat");
            p.Five=100;
            int height=Snapshot(dir,"diagnostics",window,p,data);
            p.Issues.Clear();
            Snapshot(dir,"flat",window,p,flat);
            Snapshot(dir,"delayed",window,p,delayed);
            Check(height>250 && height<1250,"render diagnostics with anonymous fixture");
            foreach(var ru in new[]{true,false}){
                Lang.Russian=ru;
                foreach(var condition in new[]{data,flat,delayed,quiet,audio}){
                    window.Draw();
                    Check(window.TestBadge(condition)!="" && window.BadgeFits(830) && window.BadgeFits(1060),
                        "chat badge fits compact and regular windows "+(ru?"RU":"EN"));
                }
            }
            Lang.Russian=false;
            Check(window.TestBadge(audio)=="Audio error" && !Regex.IsMatch(window.TestPanel(p,audio),"[А-Яа-яЁё]"),
                "audio diagnostics are localized in English");
            var panel=window.HealthBody(p,data);
            Check(window.TestBadge(flat)=="Still at 100%" && !Regex.IsMatch(window.TestPanel(p,flat),"[А-Яа-яЁё]"),
                "English flat limit flow contains only localized labels");
            var labels=panel.Children.OfType<TextBlock>().ToArray();
            Check(labels.Length>0 && labels[0].Text=="Основной" && labels[0].Text==p.Name,
                "English diagnostics preserve the original Russian profile name");
            Check(!Regex.IsMatch(Shell.ContextLine(data),"[А-Яа-яЁё]") &&
                !Regex.IsMatch(window.TestPanel(p,data)+window.TestPanel(p,delayed)+window.TestBadge(delayed)+
                    window.TestPanel(p,quiet)+window.TestBadge(quiet),"[А-Яа-яЁё]") &&
                !labels.Skip(1).Any(x=>Regex.IsMatch(x.Text,"[А-Яа-яЁё]")),"diagnostics are localized");
            window.Close();
        }
        [STAThread] public static int Main(string[] args){
            string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
            string run=Path.Combine(root,"run-"+Guid.NewGuid().ToString("N"));Store.SecureDirectory(run);
            try{
                Accounts(run);
                long started=J.Now-20;
                Check(!CodexSignals.Read(run,started,true).Available && !File.Exists(Path.Combine(run,"logs_2.sqlite")),
                    "missing database stays absent");
                CodexSignals.Fixture(run,started);
                var data=CodexSignals.Read(run,started,true);
                Check(data.Available && data.Before==28 && data.After==38 && data.Model=="gpt-6.3-astra",
                    "same chat counts compared across startup boundary");
                Check(data.Errors.Count==5 && data.Errors[4].Kind==Health.AudioFailure && data.Errors[3].Kind==Health.Denied &&
                    data.Errors[2].Kind==Health.Challenge && data.Errors[1].Kind==Health.HistoryFailure &&
                    data.Errors[0].Kind==Health.OtherFailure && !J.Json().Serialize(data.Errors).Contains("private"),
                    "errors have time, safe model and category, no original text");
                ChatCases(run,data);
                var flat=FullSamples(run);
                var blank=CodexSignals.Read(run,J.Now,false);
                Check(blank.Available && blank.After<0 && blank.Errors.Count==0,"old events do not prove a new chat resumed");
                if(args.Contains("--local")){
                    var appStart=Windows.DesktopWindowStart();
                    var actual=CodexSignals.Read(Windows.Home(),appStart,true);
                    var last=actual.Latest(J.Now);
                    Console.WriteLine("Live read-only. Window {0}, log {1}, historical errors {2}, live state {3}, warning {4}",
                        appStart>0,actual.Available,actual.Errors.Count,last==null?ChatStage.None:last.Stage,actual.Warning(J.Now)!=null);
                    Check(actual.Available,"real local SQLite schema supported, read only");
                    var audioRows=actual.Errors.Where(e=>e.Kind==Health.AudioFailure).ToArray();
                    Console.WriteLine("Audio errors {0}, named requests {1}, known reasoning levels {2}",audioRows.Length,
                        audioRows.Count(e=>e.Model!=""),audioRows.Count(e=>e.Effort!=""));
                    int replayed=CodexSignals.Replay(Windows.Home(),actual);
                    Console.WriteLine("Historical errors visible on replay after 10s: {0}/{1}",replayed,actual.Errors.Count);
                    var elapsed=Stopwatch.StartNew();
                    int reads=0;
                    for(int i=0;i<10;i++){
                        var sample=CodexSignals.Read(Windows.Home(),Windows.DesktopWindowStart(),false);
                        if(sample.Available)reads++;
                    }
                    Console.WriteLine("Active window and SQLite: {0}/10 reads, {1} ms total",reads,elapsed.ElapsedMilliseconds);
                    Check(reads==10,"repeat observation leaves local database readable");
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Render(root,data,flat);
                app.Shutdown();
                Console.WriteLine("Passed "+passed);return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{Operations.Purge(root.TrimEnd(Path.DirectorySeparatorChar),run);}
        }
    }
}
#endif
