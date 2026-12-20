#if TEST
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Orbit {
    static class Tests {
        static int n;
        static void Check(bool b,string name){if(!b)throw new Exception("FAIL "+name);Console.WriteLine("OK "+(++n)+" "+name);}
        static void Fail(Action a,string name){try{a();}catch{Check(true,name);return;}Check(false,name);}
        internal static byte[] Fake(string s,string account,string code){
            var meta=new Map {{"chatgpt_account_id",account},{"chatgpt_subscription_active_until","2027-01-30T12:00:00Z"},{"chatgpt_plan_type","pro"}};
            var json=J.Json().Serialize(new Map {{"email",s+"@example.invalid"},{"sub",s},{"https://api.openai.com/auth",meta}});
            var stub="fake."+Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+','-').Replace('/','_')+".fake";
            return Encoding.UTF8.GetBytes(J.Json().Serialize(new {auth_mode="chatgpt",tokens=new {account_id=account,id_token=stub,access_token="fake-not-a-token-"+code,refresh_token="not-a-secret"}}));
        }
        [STAThread] public static int Main(string[] args){
            Lang.Russian=true;
            string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
            string run=Path.Combine(root,"run-"+Guid.NewGuid().ToString("N"));Store.SecureDirectory(run);
            try {
                string home=Path.Combine(run,"fake");Directory.CreateDirectory(home);
                string db=Path.Combine(run,"db");var v=new Store(db,home);
                byte[] a=Fake("a","team","one"),b=Fake("b","team","two"),a2=Fake("a","team","rotated");
                Store.Atomic(v.Auth,a);v.Sync(true);var A=v.S.Profiles[0];var B=v.S.Remember(b);
                Check(A.Id!=B.Id && v.S.Profiles.Count==2,"shared workspace identity");
                Check(A.Until=="30.01.2027","subscription claim");
                v.Save();
                Check(!Encoding.UTF8.GetString(File.ReadAllBytes(v.Db)).Contains(Convert.ToBase64String(a)),"DPAPI at rest");
                var copy=new Store(db,home);Check(copy.S.Profiles[1].Bytes().SequenceEqual(b),"encrypted vault round trip");
                Fail(()=>A.Update(b),"wrong login rejected");
                Fail(()=>Login.Parse(Encoding.UTF8.GetBytes("{}")),"malformed auth rejected");
                Store.Atomic(v.Auth,a2);v.Exchange(B,delegate{},delegate{});
                Check(File.ReadAllBytes(v.Auth).SequenceEqual(b)&&A.Bytes().SequenceEqual(a2),"swap and rotated token writeback");
                Fail(()=>v.Exchange(A,delegate{},delegate{throw new Exception();}),"fault injection");
                Check(File.ReadAllBytes(v.Auth).SequenceEqual(b)&&v.S.Active==B.Id,"automatic rollback");
                int step=0;
                Fail(()=>v.Exchange(A,delegate{if(++step==2)Store.Atomic(v.Auth,Fake("other","new","new"));},delegate{}),"external change blocks swap");
                Check(Login.Parse(File.ReadAllBytes(v.Auth)).Id!=B.Id,"external change preserved");
                Fail(()=>v.Exchange(A,delegate{},delegate{}),"unknown login protected");
                Store.Atomic(v.Auth,b);v.S.PendingOld=A.Id;v.S.PendingNew=B.Id;v.Save();v.Load();v.Recover();
                Check(v.S.PendingNew==""&&v.S.Active==B.Id,"journal recovery after crash");
                File.WriteAllText(Path.Combine(home,"config.toml"),"cli_auth_credentials_store = \"keyring\"");
                Fail(()=>v.Ready(),"keyring refused");
                File.WriteAllText(Path.Combine(home,"config.toml"),"cli_auth_credentials_store = \"file\"");v.Ready();
                var map=J.Read(J.Json().Serialize(new {rateLimits=new {primary=new {usedPercent=2,windowDurationMins=300},secondary=new {usedPercent=81,windowDurationMins=10080}},rateLimitResetCredits=new {availableCount=1,credits=new [] {new {id="fake",resetType="codexRateLimits",status="available",expiresAt=J.Now+120L}}}}));
                A=v.S.Profiles[0]; B=v.S.Profiles[1]; A.Quota(map); B.Quota(map);
                Check(A.Score()==19 && A.Five==98 && A.Credits==1,"quota parsing");
                Check(v.S.Best()==null,"ties have no recommendation");B.Week=70;
                Check(v.S.Best()==B,"recommendation");
                B.Checked-=2000;Check(v.S.Best()==null,"stale quota excluded");
                var credit=Profile.Credit(map);
                Check(!Operations.Due(A,credit,v.S.Options,J.Now),"reset disabled by default");
                v.S.Options.AutoCredit=true;Check(Operations.Due(A,credit,v.S.Options,J.Now),"expiring credit");
                A.LastReset=Operations.ResetKey(A.Id,"fake");Check(!Operations.Due(A,credit,v.S.Options,J.Now),"reset idempotency");
                Check(!Rpc.LoginUrl("https://auth.openai.com.bad.invalid/")&&!Rpc.LoginUrl("file:///C:/bad") && Rpc.LoginUrl("https://auth.openai.com/oauth/authorize"),"browser host allowlist");
                Check(!Windows.IsDesktopPath(@"D:\Random\ChatGPT.exe"),"no arbitrary desktop matches");
                var tamper=File.ReadAllBytes(v.Db);tamper[tamper.Length-5]^=1;File.WriteAllBytes(v.Db,tamper);
                Fail(()=>v.Load(),"tamper detection");
                Check(Windows.Cli().EndsWith("codex.exe"),"OpenAI Authenticode validation");
                Console.WriteLine("Current desktop detected = "+Windows.Open()+"; competing app = "+Windows.Other());
                bool recognized=false;
                foreach(string name in new[]{"ChatGPT","Codex"})
                    foreach(var proc in System.Diagnostics.Process.GetProcessesByName(name))
                        using(proc)try{if(Windows.CanQuit(proc))recognized=true;}catch(InvalidOperationException){}
                Console.WriteLine("Read-only match for installed Codex package in this session = "+recognized);
                var blank=Path.Combine(run,"blank");Store.SecureDirectory(blank);
                using(var rpc=new Rpc(blank,blank,CancellationToken.None)){
                    var response=rpc.Call("account/read",new {refreshToken=false});Check(response.ContainsKey("account") && response.Get("account")==null,"signed CLI in empty isolated home");
                }
#if UI
                using(var ico=Shell.MakeIcon("","#9CECC5",64))
                using(var stream=File.Create(Path.Combine(root,"Orbit.ico")))ico.Save(stream);
                var app=new Application();var data=new Store(run,home,true);Start.Mock(data);var w=new Shell(data);
                for(int i=0;i<5;i++){
                    w.Page=i==4?0:i%3;if(i==3)data.S.Options.Theme=2;
                    if(i==4)data.S.Profiles.Clear();
                    w.Draw();
                    var content=(FrameworkElement)w.Content;
                    var size=new Size(1020,680);
                    content.Measure(size);content.Arrange(new Rect(size));content.UpdateLayout();
                    var image=new RenderTargetBitmap(1020,680,96,96,PixelFormats.Pbgra32);
                    image.Render(content); var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
                    using(var output=File.Create(Path.Combine(root,"ui"+i+".png")))enc.Save(output);
                    Check(content.ActualWidth==1020,"render screen "+i);
                    if(i==0){
                        Click(content,"Выбрать");
                        Check(data.S.Active=="2"&&data.S.Previous=="1","switch via UI in demo");
                        Click((FrameworkElement)w.Content,"Вернуться");
                        Check(data.S.Active=="1","return using UI");
                    }
                    if(i==1){
                        Click(content,"Черника"); Check(data.S.Options.Theme==1,"theme picker");
                        Click((FrameworkElement)w.Content,"Список");Check(data.S.Options.Mode==2,"compact overlay selector");
                        Click((FrameworkElement)w.Content,"По умолчанию");Check(data.S.Options.Theme==0&&data.S.Options.Mode==0,"reset appearance");
                    }
                    if(i==2){
                        Click(content,"Запускать вместе с Windows");
                        Check(data.S.Options.StartAtLogin,"demo toggle with no registry writes");
                    }
                }
                app.Shutdown();
#endif
                Console.WriteLine("Passed "+n);return 0;
            }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
            finally {Operations.Purge(root,run);}
        }
        static void Click(FrameworkElement tree,string name){
            var item=Find(tree,name);
            if(item==null)throw new Exception("button not found: "+name);
            item.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        static System.Windows.Controls.Button Find(DependencyObject d,string name){
            var b=d as System.Windows.Controls.Button;
            if(b!=null && System.Windows.Automation.AutomationProperties.GetName(b)==name)return b;
            foreach(var x in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()){
                var v=Find(x,name);if(v!=null)return v;
            }
            return null;
        }
    }
}
#endif
