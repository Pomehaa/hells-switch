#if SWITCH_CHECKS || TRAY_FIXTURE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Orbit {
    static class SwitchChecks {
        static int passed;
        static void Check(bool success,string detail){
            if(!success)throw new Exception("FAIL "+detail);
            passed++;Console.WriteLine("OK "+detail);
        }
        sealed class TrayWindow:Forms.Form {
            public EventWaitHandle Observed;
            protected override void WndProc(ref Forms.Message m){
                if(m.Msg==0x11 || m.Msg==0x16)Observed.Set(); // WM_QUERYENDSESSION or WM_ENDSESSION
                base.WndProc(ref m);
            }
        }
        static int TrayFixture(string key){
            using(var ready=EventWaitHandle.OpenExisting(key))
            using(var quit=EventWaitHandle.OpenExisting(key+"-exit"))
            using(var observed=EventWaitHandle.OpenExisting(key+"-observed"))
            using(var form=new TrayWindow{Observed=observed,ShowInTaskbar=false,Opacity=0,Text="Switch test fixture"})
            using(var timer=new Forms.Timer{Interval=100}){
                bool closing=false;
                form.FormClosing+=delegate(object sender,Forms.FormClosingEventArgs e){
                    if(!closing && e.CloseReason==Forms.CloseReason.UserClosing){
                        form.Hide();e.Cancel=true;
                    }
                };
                form.Shown+=delegate{form.BeginInvoke(new Action(form.Close));};
                var elapsed=Stopwatch.StartNew();
                timer.Tick+=delegate{
                    if(!form.Visible)ready.Set();
                    if(quit.WaitOne(0) || elapsed.Elapsed.TotalSeconds>55){
                        closing=true;form.Close();
                    }
                };
                timer.Start();
                Forms.Application.Run(form);
                if(!closing)observed.Set();
                return 0;
            }
        }
#if SWITCH_CHECKS
        internal static readonly string FixturePath=System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(typeof(SwitchChecks).Assembly.Location),"Orbit.TrayFixture.exe");
        static void TestNative(){
            string key=@"Local\SwitchChecks-"+Guid.NewGuid().ToString("N");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,key))
            using(var quit=new EventWaitHandle(false,EventResetMode.ManualReset,key+"-exit"))
            using(var observed=new EventWaitHandle(false,EventResetMode.ManualReset,key+"-observed"))
            using(var child=Process.Start(new ProcessStartInfo(FixturePath,"--fixture "+key){
                UseShellExecute=false,CreateNoWindow=true})){
                try {
                    Check(ready.WaitOne(6500) && !child.WaitForExit(350),"ordinary close leaves tray fixture alive");
                    var id=new DesktopExit.Identity(child);
                    var info=new DesktopExit.AppInfo{Process=id,Session=(uint)child.SessionId,Kind=1};
                    Check(DesktopExit.Matches(id,info,info.Session),"verified app identity");
                    Check(!DesktopExit.Matches(id,info,info.Session+1),"reject different Windows session");
                    info.Process.Started.dwLowDateTime^=1;
                    Check(!DesktopExit.Matches(id,info,info.Session),"reject PID reuse");
                    info.Process=id;info.Kind=3;
                    Check(!DesktopExit.Matches(id,info,info.Session),"exclude services");
                    var abort=new CancellationTokenSource();abort.Cancel();
                    try{DesktopExit.Request(child,abort.Token);throw new Exception("request not canceled");}
                    catch(OperationCanceledException){Check(!child.HasExited,"abort before native request");}
                    bool requested=DesktopExit.Request(child,CancellationToken.None);
                    Check(requested && child.WaitForExit(6000),"Restart Manager closes the isolated hidden app");
                    Console.WriteLine("Fixture exit code {0}",child.ExitCode);
                    Check(observed.WaitOne(1000),"fixture observed shutdown notification or clean message loop exit");
                }finally{
                    quit.Set();
                    if(!child.HasExited)child.WaitForExit(2000);
                }
            }
        }
        sealed class MockDesktop:DesktopSession {
            public bool Running=true,Tray,BlockCli,RejectFinal,Ready,DelayedLaunch,NoWindow,FailLaunch;
            public int Launches,Calls,Ticks,Guards,BeforeLaunch,AfterLaunch;
            public Action OnWait;
            protected override bool Open(){return Running;}
            protected override long WindowStart(){return Running && !NoWindow?101L:0L;}
            protected override bool CliOpen(){return BlockCli || (!Ready && Ticks<3);}
            protected override bool RequestQuit(CancellationToken cancel){
                Calls++;Running=Tray;
                return !Tray;
            }
            protected override void Guard(){
                if(Running || CliOpen() || (++Guards==3 && RejectFinal))throw new Notice("Guard refused");
            }
            protected override void Launch(){Launches++;if(FailLaunch)throw new InvalidOperationException();Running=!DelayedLaunch;}
            protected override void Wait(int ms,CancellationToken cancel){
                Ticks++;
                if(Launches==0)BeforeLaunch+=ms;
                else {AfterLaunch+=ms;if(DelayedLaunch && AfterLaunch>=125)Running=true;}
                if(OnWait!=null)OnWait();
                if(Ticks==15 && Tray)Running=false;
            }
        }
        static byte[] WithExpiry(byte[] fake,long expires){
            var data=J.Read(Encoding.UTF8.GetString(fake));
            string json=J.Json().Serialize(new {exp=expires});
            string payload=Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+','-').Replace('/','_');
            data.Obj("tokens")["access_token"]="fake."+payload+".fake";
            return Encoding.UTF8.GetBytes(J.Json().Serialize(data));
        }
        static void TestSwitchSpeed(){
            string root=System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
            string run=System.IO.Path.Combine(root,"run-"+Guid.NewGuid().ToString("N"));
            Store.SecureDirectory(run);
            try{
                var home=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(run,"home")).FullName;
                var db=new Store(System.IO.Path.Combine(run,"db"),home);
                var a=db.S.Remember(WithExpiry(Tests.Fake("a","first","a"),J.Now+3600));
                var b=db.S.Remember(WithExpiry(Tests.Fake("b","second","b"),J.Now+3600));
                Store.Atomic(db.Auth,a.Bytes());db.Sync(false);
                foreach(var p in db.S.Profiles){
                    p.Checked=J.Now-60;p.Five=50;p.Week=30;p.VerifiedForSwitch=true;
                }
                db.Save();db.Load();a=db.S.Profiles[0];b=db.S.Profiles[1];
                var ops=new Operations(db);
                int reads=0;
                Action<Profile,CancellationToken,bool> server=(p,ct,credit)=>{
                    reads++;if(credit)throw new Exception("Switch must never use resets");
                    throw new Notice("fixture check failed");
                };
                var instant=new MockDesktop{Ready=true};
                ops.Switch(b,CancellationToken.None,delegate{},server,instant);
                Check(reads==0 && db.S.Active==b.Id && instant.Launches==1 && instant.Guards==3,
                    "recent verified login skips the network and keeps all commit guards");
                Check(instant.BeforeLaunch==150 && instant.AfterLaunch==150,"stable shutdown and two matching window observations");
                var delayed=new MockDesktop{Ready=true,DelayedLaunch=true};
                ops.Switch(a,CancellationToken.None,delegate{},server,delayed);
                Check(reads==0 && db.S.Active==a.Id && delayed.AfterLaunch==300,"wait for window on manual return");
                Action<string> needsRead=reason=>{
                    int before=reads;
                    var desktop=new MockDesktop{Ready=true};
                    try{ops.Switch(b,CancellationToken.None,delegate{},server,desktop);throw new Exception("Unexpected switch");}
                    catch(Notice){Check(reads==before+1 && desktop.Calls==0 && desktop.Running &&
                        db.S.Active==a.Id && Login.Parse(db.Live()).Id==a.Id,"verify before shutdown: "+reason);}
                };
                b.Checked=J.Now-Operations.VerificationSeconds;needsRead("stale observation");
                b.Checked=J.Now+30;needsRead("future clock");
                b.Checked=J.Now;b.FiveAt=J.Now-1;needsRead("reset passed");b.FiveAt=0;
                b.Error="401";needsRead("last refresh failed");b.Error="";
                b.Blocked=true;needsRead("account restricted");b.Blocked=false;
                b.Five=0;needsRead("zero balance");b.Five=55;
                b.VerifiedForSwitch=false;needsRead("unverified old store");b.VerifiedForSwitch=true;
                b.Update(WithExpiry(Tests.Fake("b","second","rotated"),J.Now+5400));
                Check(!b.VerifiedForSwitch,"session change invalidates previous verification");
                needsRead("new session for the same account");
                b.Update(WithExpiry(Tests.Fake("b","second","b"),J.Now+90));b.VerifiedForSwitch=true;
                needsRead("expiring session");
                b.Update(Tests.Fake("b","second","opaque"));b.VerifiedForSwitch=true;
                needsRead("unknown token lifetime");
                b.Data=a.Data;
                var mismatch=new MockDesktop{Ready=true};
                int count=reads;
                try{ops.Switch(b,CancellationToken.None,delegate{},server,mismatch);throw new Exception("Mismatch ignored");}
                catch(Notice){Check(reads==count && mismatch.Calls==0 && db.S.Active==a.Id,"wrong profile rejected before any shutdown");}
                b.Update(WithExpiry(Tests.Fake("b","second","b"),J.Now+3600));
                var fallback=new MockDesktop{Ready=true};
                ops.Switch(b,CancellationToken.None,delegate{},(p,ct,credit)=>{reads++;},fallback);
                Check(reads==count+1 && fallback.Launches==1 && db.S.Active==b.Id,"successful full check still allows manual switch");
            }finally{Operations.Purge(root.TrimEnd(System.IO.Path.DirectorySeparatorChar),run);}
        }
        static void TestVerifiedSwitch(){
            string root=System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
            string run=System.IO.Path.Combine(root,"run-"+Guid.NewGuid().ToString("N"));
            Store.SecureDirectory(run);
            try{
                var home=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(run,"home")).FullName;
                var db=new Store(System.IO.Path.Combine(run,"db"),home);
                var a=db.S.Remember(Tests.Fake("verify-a","first","a"));
                var b=db.S.Remember(Tests.Fake("verify-b","second","b"));
                Store.Atomic(db.Auth,a.Bytes());db.Sync(false);
                a.Five=b.Five=80;a.Week=b.Week=70;a.Checked=b.Checked=J.Now;
                a.VerifiedForSwitch=b.VerifiedForSwitch=true;
                db.Save();db.Load();a=db.S.Profiles[0];b=db.S.Profiles[1];
                int reads=0;
                var desktop=new MockDesktop{Ready=true};
                Action<Profile,CancellationToken,Operations.ReadScope> check=(p,ct,scope)=>{
                    if(scope==Operations.ReadScope.BeforeSwitch)
                        Check(desktop.Running && desktop.Calls==0,"normal mode checks the target before asking Codex to quit");
                    reads++;p.Five=80;p.Week=70;p.Checked=J.Now;p.Error="";
                    Health.Success(p,scope==Operations.ReadScope.ActiveOnly?
                        new ModelCapability{Id="gpt-6.3-astra",State="audio"}:null);
                };
                var result=new Operations(db).SwitchForVerified(b,CancellationToken.None,delegate{},check,desktop);
                Check(reads==2 && db.S.Active==b.Id && b.AuthState=="ok" && b.VerifiedForSwitch &&
                    result.Contains(Lang.Russian?"подтверждены":"verified") && b.ModelState=="audio",
                    "switch verifies the target before and after restart, localizing the result");
                Check(desktop.Launches==1 && desktop.LastWindowStart>0,"verified switch launches one Codex window");
                var previous=Lang.Russian;
                try {
                    Lang.Russian=!previous;
                    db.S.Options.Fast=true;
                    var fast=new MockDesktop{Ready=true};
                    var steps=new List<string>();
                    var warning=new Operations(db).SwitchForVerified(a,CancellationToken.None,steps.Add,(p,ct,scope)=>{
                        if(scope==Operations.ReadScope.BeforeSwitch)
                            Check(!fast.Running && fast.Calls==1 && fast.Launches==0 && db.S.Active==b.Id && fast.Guards==0,
                                "fast mode finishes desktop exit before the remote check, with the original profile still selected");
                        else Check(fast.Running && fast.Launches==1 && db.S.Active==a.Id,
                            "fast mode still verifies the newly opened desktop");
                        p.Checked=J.Now;
                        Health.Success(p,scope==Operations.ReadScope.ActiveOnly?
                            new ModelCapability{Id="gpt-6.2-astra",State="no-audio"}:null);
                    },fast);
                    Check(steps.SequenceEqual(new[]{SwitchWait.Closing,SwitchWait.Checking,SwitchWait.Starting,SwitchWait.Verifying}) &&
                        fast.Guards==3 && fast.Calls==1,"one orderly exit, check, launch and post-start verification");
                    Check(warning.StartsWith(Lang.T("Аудиовход не указан")) &&
                        warning.Contains(Lang.Russian?"подтверждены":"verified") && a.AuthState=="ok" && a.VerifiedForSwitch,
                        "catalog warning stays distinct from a verified sign-in in the other language");
                }finally{Lang.Russian=previous;}
                foreach(bool open in new[]{true,false}){
                    var failed=new MockDesktop{Running=open,Ready=true};
                    try{
                        new Operations(db).SwitchForVerified(b,CancellationToken.None,delegate{},(p,ct,scope)=>{
                            throw new Notice("fixture check failed");
                        },failed);
                        throw new Exception("verification failure ignored");
                    }catch(Notice e){
                        Check(e.Message=="fixture check failed" && failed.Launches==(open?1:0) && failed.Running==open &&
                            failed.Guards==0 && db.S.Active==a.Id && db.S.PendingNew=="" && Login.Parse(db.Live()).Id==a.Id,
                            "failed fast-mode check preserves original selection and initial window state, open="+open);
                    }
                }
                var unableToReopen=new MockDesktop{Ready=true,FailLaunch=true};
                try{
                    new Operations(db).SwitchForVerified(b,CancellationToken.None,delegate{},(p,ct,scope)=>{
                        throw new Notice("fixture check failed");
                    },unableToReopen);
                    throw new Exception("failed restore ignored");
                }catch(Notice e){
                    Check(unableToReopen.Launches==1 && db.S.Active==a.Id &&
                        e.Message.Contains(Lang.Russian?"Пуск":"Start"),"a failed recovery launch includes manual startup guidance");
                }
                var canceled=new MockDesktop{Ready=true};
                using(var stop=new CancellationTokenSource()){
                    try{
                        new Operations(db).SwitchForVerified(b,stop.Token,delegate{},(p,ct,scope)=>stop.Cancel(),canceled);
                        throw new Exception("canceled verification continued");
                    }catch(OperationCanceledException){
                        Check(canceled.Running && canceled.Launches==1 && canceled.Guards==0 &&
                            db.S.Active==a.Id && Login.Parse(db.Live()).Id==a.Id,
                            "cancel during the fast-mode check reopens the original desktop without a change");
                    }
                }
                var restarted=new MockDesktop{Ready=true};
                try{
                    new Operations(db).SwitchForVerified(b,CancellationToken.None,delegate{},(p,ct,scope)=>{
                        restarted.Running=true;p.Checked=J.Now;Health.Success(p,null);
                    },restarted);
                    throw new Exception("external restart ignored");
                }catch(Notice){
                    Check(restarted.Running && restarted.Calls==1 && restarted.Launches==0 && db.S.Active==a.Id,
                        "external relaunch during verification blocks the change without closing the new window");
                }
                var blocked=new MockDesktop{Ready=true};
                b.Error=Health.SignIn;
                try{
                    new Operations(db).SwitchForVerified(b,CancellationToken.None,delegate{},(p,ct,scope)=>{
                        throw new Exception("known local sign-in issue reached the remote check");
                    },blocked);
                    throw new Exception("known local issue ignored");
                }catch(Notice){
                    Check(blocked.Running && blocked.Calls==0 && db.S.Active==a.Id,"a known sign-in problem does not close Codex");
                }
            }finally{Operations.Purge(root.TrimEnd(System.IO.Path.DirectorySeparatorChar),run);}
        }
        static void TestExchange(){
            var root=System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
            string run=System.IO.Path.Combine(root,"run-"+Guid.NewGuid().ToString("N"));
            Store.SecureDirectory(run);
            try{
                var home=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(run,"mock-home")).FullName;
                var db=new Store(System.IO.Path.Combine(run,"mock-store"),home);
                var first=Tests.Fake("demo-a","first","one");var second=Tests.Fake("demo-b","second","two");
                Store.Atomic(db.Auth,first);db.Sync(true);
                var a=db.S.Find(db.S.Active);var b=db.S.Remember(second);db.Save();
                var signals=new List<string>();
                var tray=new MockDesktop {Tray=true};
                tray.Finish(db,a.Id,b,CancellationToken.None,signals.Add);
                Check(tray.Calls==1 && tray.Launches==1 && signals.Contains(SwitchWait.Tray) && signals.Contains(SwitchWait.Starting) &&
                    db.S.Active==b.Id && db.S.Previous==a.Id && Login.Parse(db.Live()).Id==b.Id,"tray exit commits fake profile once then relaunches");
                var desktop=new MockDesktop();
                desktop.Finish(db,b.Id,a,CancellationToken.None,signals.Add);
                Check(desktop.Launches==1 && db.S.Active==a.Id && db.S.Previous==b.Id && Login.Parse(db.Live()).Id==a.Id,
                    "switch back with delayed CLI shutdown");
                var stop=new CancellationTokenSource();
                var canceled=new MockDesktop{OnWait=stop.Cancel};
                try{canceled.Finish(db,a.Id,b,stop.Token,signals.Add);throw new Exception("cancel ignored");}
                catch(OperationCanceledException){
                    Check(canceled.Launches==1 && db.S.Active==a.Id && Login.Parse(db.Live()).Id==a.Id,"cancel after exit reopens the original profile");
                }
                var blocked=new MockDesktop{BlockCli=true};
                try{blocked.Finish(db,a.Id,b,CancellationToken.None,signals.Add);throw new Exception("CLI ignored");}
                catch(Notice){Check(blocked.Guards==0 && db.S.Active==a.Id && Login.Parse(db.Live()).Id==a.Id,"CLI timeout prevents commit");}
                var respawn=new MockDesktop{RejectFinal=true};
                try{respawn.Finish(db,a.Id,b,CancellationToken.None,signals.Add);throw new Exception("guard ignored");}
                catch(Notice){Check(respawn.Guards==3 && db.S.Active==a.Id && db.S.PendingNew=="" &&
                    Login.Parse(db.Live()).Id==a.Id,"final guard blocks late restart and clears pending switch");}
                var changed=new MockDesktop {OnWait=()=>Store.Atomic(db.Auth,second)};
                try{changed.Finish(db,a.Id,b,CancellationToken.None,signals.Add);throw new Exception("external change ignored");}
                catch(Notice){Check(changed.Guards==1 && Login.Parse(db.Live()).Id==b.Id,"external changes abort the pending switch");}
                var hidden=new MockDesktop {NoWindow=true};
                var note=hidden.Finish(db,b.Id,a,CancellationToken.None,signals.Add);
                Check(hidden.Launches==1 && hidden.AfterLaunch>=15000 && db.S.Active==a.Id &&
                    note==Lang.T("Вход изменён. Запуск не подтверждён. Откройте Codex через «Пуск».") &&
                    a.Issues.Exists(x=>x.Kind==Health.NoWindow),"a process without a window is not a successful startup");
            }finally{Operations.Purge(root.TrimEnd(System.IO.Path.DirectorySeparatorChar),run);}
        }
        static void TestWait(){
            var signals=new List<string>();
            int tick=0,requests=0,waited=0;
            Action<int> sleep=ms=>{tick++;waited+=ms;};
            SwitchWait.UntilClosed(()=>false,()=>false,ct=>{requests++;return true;},signals.Add,sleep,CancellationToken.None);
            Check(tick==1 && requests==0 && waited==50,"closed app stays closed through stability check");
            tick=waited=0;
            SwitchWait.UntilClosed(()=>waited<1200,()=>waited<3600,ct=>{requests++;return false;},signals.Add,sleep,CancellationToken.None);
            Check(signals.Contains(SwitchWait.Tray) && signals.Contains(SwitchWait.Cli) && requests==1 && waited==3750,
                "tray fallback resumes once after desktop and CLI have exited");
            tick=0;waited=0;signals.Clear();
            SwitchWait.UntilClosed(()=>tick<3||tick==5,()=>false,ct=>true,signals.Add,sleep,CancellationToken.None);
            Check(tick==9 && waited==550 && !signals.Contains(SwitchWait.Tray),"respawn resets stable exit interval");
            tick=waited=0;signals.Clear();
            SwitchWait.UntilClosed(()=>tick==1,()=>false,ct=>{throw new Exception("unexpected close request");},signals.Add,sleep,CancellationToken.None);
            Check(tick==5 && waited==275,"a late app start requires a fresh full exit check");
            tick=0;waited=0;signals.Clear();
            SwitchWait.UntilClosed(()=>tick<21,()=>false,ct=>true,signals.Add,sleep,CancellationToken.None);
            Check(tick==24 && waited==2250 && !signals.Contains(SwitchWait.Tray),"slow close finishes before the old tray delay");
            var stop=new CancellationTokenSource();
            try{
                SwitchWait.UntilClosed(()=>true,()=>false,ct=>false,signals.Add,ms=>stop.Cancel(),stop.Token);
                throw new Exception("switch continued after cancellation");
            }catch(OperationCanceledException){Check(true,"cancel stops the switch");}
            tick=waited=0;
            try{
                SwitchWait.UntilClosed(()=>false,()=>true,ct=>true,signals.Add,sleep,CancellationToken.None);
                throw new Exception("switch continued after timeout");
            }catch(Notice){Check(waited==90000,"persistent CLI blocks changes until timeout");}
            Check(Marshal.SizeOf(typeof(DesktopExit.Identity))==12 && Marshal.SizeOf(typeof(DesktopExit.AppInfo))==668,
                "native Restart Manager layout");
            Check(Lang.English(SwitchWait.Tray).Contains("Quit") && Lang.English(SwitchWait.Cli).Contains("CLI"),"English fallback guidance");
        }
        [STAThread] public static int Main(string[] args){
            try{TestWait();TestExchange();TestSwitchSpeed();TestVerifiedSwitch();TestNative();Console.WriteLine("Passed "+passed);return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
#else
        [STAThread] public static int Main(string[] args){
            return args.Length==2 && args[0]=="--fixture" ? TrayFixture(args[1]) : 1;
        }
#endif
    }
}
#endif
