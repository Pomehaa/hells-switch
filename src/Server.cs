using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Orbit {
    // All protocol traffic goes through a child process on anonymous stdin/stdout pipes.
    sealed partial class Rpc : IDisposable {
        Process proc;
        int seq;
        CancellationToken cancel;
        StreamWriter input;
        internal bool ConfirmedAccount {get; private set;}
        public Rpc(string home,string cwd,CancellationToken token){
            cancel=token;
            var si=new ProcessStartInfo(Windows.Cli(),@"app-server --listen stdio:// -c cli_auth_credentials_store=file -c features.plugins=false -c features.remote_plugin=false -c features.apps=false -c features.shell_snapshot=false -c analytics.enabled=false"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=new UTF8Encoding(false),WorkingDirectory=cwd
            };
            foreach(string k in si.EnvironmentVariables.Keys.Cast<string>().ToArray())
                if(Regex.IsMatch(k,@"^(CODEX|OPENAI|CHATGPT|RUST_|NODE_OPTIONS|ELECTRON_|OTEL_|SSL_CERT_|HTTP_PROXY|HTTPS_PROXY|ALL_PROXY)",RegexOptions.IgnoreCase))si.EnvironmentVariables.Remove(k);
            si.EnvironmentVariables["CODEX_HOME"]=home;
            proc=new Process {StartInfo=si};
            try {
                proc.Start(); proc.BeginErrorReadLine();
                input=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
                var init=Call("initialize",new {clientInfo=new {name="orbit_windows",title=Art.Product,version=typeof(Rpc).Assembly.GetName().Version.ToString(3)},capabilities=new {experimentalApi=true}});
                if(!home.TrimEnd('\\').Equals(init.Str("codexHome").TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))throw new Notice(Lang.T("Служба Codex выбрала другую папку. Операция отменена."));
                input.WriteLine(@"{""method"":""initialized"",""params"":{}}");
            } catch {Dispose();throw;}
        }
        Map Read(DateTime until){
            var wait=proc.StandardOutput.ReadLineAsync();
            while(!wait.Wait(150,cancel)){
                if(DateTime.UtcNow>until)throw new Notice(Lang.T("Истекло время ожидания Codex. Проверьте подключение и повторите."));
            }
            if(wait.Result==null)throw new Notice(Lang.T("Служба Codex завершила работу."));
            cancel.ThrowIfCancellationRequested();
            return J.Read(wait.Result);
        }
        public Map Call(string method,object args){
            cancel.ThrowIfCancellationRequested();
            int id=++seq; input.WriteLine(J.Json().Serialize(new {id=id,method=method,@params=args}));
            DateTime until=DateTime.UtcNow.AddSeconds(method=="model/list"?4:35);
            while(true) {
                if(DateTime.UtcNow>until)throw new Notice(Lang.T("Истекло время ожидания Codex. Проверьте подключение и повторите."));
                Map response;
                try{response=Read(until);}
                catch(Notice e){
                    // A transport failure cannot establish that the account signed out.
                    if(method=="account/rateLimits/read" &&
                       (e.Message==Lang.T("Служба Codex завершила работу.") || e.Message==Lang.T("Истекло время ожидания Codex. Проверьте подключение и повторите.")))
                        throw new Notice(Lang.T("Лимиты временно недоступны."));
                    throw;
                }
                if(response.Get("id")!=null && response.Str("method")!="")
                    throw new Notice(Lang.T("Нужно подтверждение в Codex. Продолжите задачу вручную."));
                if(response.Num("id")!=id || response.Str("method")!="")continue;
                if(response.Get("error")!=null)throw Failure(method,response.Obj("error"));
                return response.Obj("result");
            }
        }
        // Never display or persist free-form RPC messages. Unknown errors remain retryable.
        internal static Notice Failure(string method,Map error){
            if(method=="account/read" || method=="account/rateLimits/read"){
                var data=error.Obj("data");var detail=data.Obj("error");
                long status=data.Num("httpStatus",data.Num("statusCode",data.Num("status",error.Num("code"))));
                string text=error.Str("message")+" "+data.Str("code")+" "+data.Str("message")+" "+
                    error.Str("code")+" "+detail.Str("code")+" "+detail.Str("message");
                // Only an explicit session / refresh failure is terminal. In particular
                // an expired access token or repeated 401 is not evidence of revocation.
                if(Regex.IsMatch(text,@"(?i)\b(?:refresh[_ -]token|session|token)[_ -](?:(?:was|has been|is) )?(?:revoked|invalidated)\b"))
                    return Health.Problem(Health.Revoked);
                if(Regex.IsMatch(text,@"(?i)\b(?:refresh[_ -]token|session)[_ -](?:(?:has|is) )?expired\b"))
                    return Health.Problem(Health.Expired);
                if(Regex.IsMatch(text,@"(?i)\b(?:invalid_grant|refresh[_ -]token[_ -](?:reused|has already been used|already used)|login_required|session_invalid)\b"))
                    return Health.Problem(Health.SignIn);
                if(status==403 || Regex.IsMatch(text,@"(?i)\b403 forbidden\b"))
                    return Health.Problem(Health.Denied);
                if(status==429 || Regex.IsMatch(text,@"(?i)\b429 too many requests\b"))
                    return Health.Problem(Health.Throttled);
                if(status==401 || Regex.IsMatch(text,@"(?i)\b(401|unauthorized|authentication[_ -]?(required|failed)|not authenticated|(?:access[_ -])?token[_ -]?(expired|revoked|invalid|invalidated))\b"))
                    return Health.Problem(Health.Challenge);
                if(Regex.IsMatch(text,@"(?i)\b(not logged in|please sign in again)\b"))
                    return Health.Problem(Health.Unverified);
                if(Regex.IsMatch(text,@"(?i)\b(timed out|timeout)\b"))
                    return method=="account/rateLimits/read"?new Notice(Lang.T("Лимиты временно недоступны.")):new Notice(Lang.T("Истекло время ожидания Codex. Проверьте подключение и повторите."));
                if(method=="account/rateLimits/read")
                    return new Notice(Lang.T("Лимиты временно недоступны."));
                if(method=="account/read")return new Notice(Lang.T(Health.Unverified));
            }
            return new Notice(Lang.T("Codex не выполнил запрос ")+method+Lang.T(". Проверьте вход и сеть."));
        }
        public static bool LoginUrl(string s){
            Uri u;
            return Uri.TryCreate(s,UriKind.Absolute,out u) && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
                   (u.Host=="auth.openai.com" || u.Host=="auth0.openai.com" || u.Host=="chatgpt.com");
        }
        public void LoginBrowser(){
            var start=Call("account/login/start",new {type="chatgpt"});
            string url=start.Str("authUrl"),id=start.Str("loginId");
            if(id=="" || !LoginUrl(url))throw new Notice(Lang.T("Codex вернул неизвестный адрес входа. Браузер не открыт."));
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
            var until=DateTime.UtcNow.AddMinutes(6);
            while(true){
                var msg=Read(until); var p=msg.Obj("params");
                if(msg.Str("method")=="account/login/completed" && p.Str("loginId")==id){
                    if(!object.Equals(p.Get("success"),true))throw new Notice(Lang.T("Браузерный вход не завершён."));
                    return;
                }
            }
        }
        internal static Map MatchAccount(Map reply,Login expected){
            if(reply.ContainsKey("account") && reply.Get("account")==null)
                throw Health.Problem(object.Equals(reply.Get("requiresOpenaiAuth"),true)?Health.SignedOut:Health.Unverified);
            var a=reply.Obj("account");
            if(a.Str("type")!="chatgpt")throw Health.Problem(Health.Unverified);
            if((expected.Email!="" && a.Str("email").Trim()!="" && !a.Str("email").Trim().Equals(expected.Email,StringComparison.OrdinalIgnoreCase))
                || (a.Str("accountId")!="" && a.Str("accountId")!=expected.Account))
                throw Health.Problem(Health.WrongWorkspace);
            return a;
        }
        internal static void MatchLimits(Map account,Map limits,Login expected,bool sharedEmail){
            string workspace=limits.Str("accountId");
            if(workspace!="" && workspace!=expected.Account)throw Health.Problem(Health.WrongWorkspace);
            // Some Codex versions omit the workspace ID. A shared email alone is ambiguous.
            if(workspace=="" && account.Str("accountId")=="" &&
                (sharedEmail || expected.Email=="" || account.Str("email").Trim()==""))
                throw Health.Problem(Health.Unverified);
        }
        public Map Limits(Login expected,bool sharedEmail){
            ConfirmedAccount=false;
            var account=MatchAccount(Call("account/read",new {refreshToken=false}),expected);
            ConfirmedAccount=true;
            var r=Call("account/rateLimits/read",new {excludeResetCreditDetails=false});
            MatchLimits(account,r,expected,sharedEmail);
            return r;
        }
        internal ModelCapability Catalog(string requested){
            try{return ModelCapability.Read(Call("model/list",new {limit=100}),requested);}
            catch(OperationCanceledException){throw;}
            catch(Exception){cancel.ThrowIfCancellationRequested();return new ModelCapability{Id=requested};}
        }
        public void Dispose(){
            if(proc==null)return;
            try{if(input!=null)input.Close();}catch{}
            try{if(!proc.WaitForExit(2200)){proc.Kill();proc.WaitForExit(3000);}}catch{}
            proc.Dispose();proc=null;
        }
    }

    sealed partial class Operations {
        Store db;
        public Operations(Store data){db=data;}
        public static void Purge(string root,string path) {
            var dir=new DirectoryInfo(path);
            if(dir.Parent==null || !dir.Parent.FullName.Equals(Path.GetFullPath(root),StringComparison.OrdinalIgnoreCase)
                || !Regex.IsMatch(dir.Name,@"^run-[a-f0-9]{32}$"))throw new Notice(Lang.T("Временная папка не прошла проверку."));
            if(!dir.Exists)return;
            DeleteBranch(dir);
        }
        static void DeleteBranch(DirectoryInfo dir){
            Store.RejectLink(dir.FullName);
            foreach(var f in dir.GetFiles()){
                if((f.Attributes&FileAttributes.ReparsePoint)!=0)throw new Notice(Lang.T("Обнаружена ссылка во временной папке."));
                if(f.IsReadOnly)f.IsReadOnly=false;
                f.Delete();
            }
            foreach(var child in dir.GetDirectories())DeleteBranch(child);
            dir.Delete(false);
        }
        public void ClearSessions(){
            if(db.Demo)return;
            foreach(string dir in Directory.GetDirectories(db.Root,"run-*"))Purge(db.Root,dir);
        }
        string Temp(){
            if(db.Demo)throw new Notice(Lang.T("В демонстрации доступ к Codex отключён."));
            string path=Path.Combine(db.Root,"run-"+Guid.NewGuid().ToString("N"));
            Store.SecureDirectory(path);return path;
        }
        internal Profile SaveCurrent(Profile expected=null){
            Windows.CheckOther();db.Ready();db.Space();db.Recover();
            var live=db.Live();
            if(live==null)throw new Notice(Lang.T("Текущего входа нет. Нажмите «Добавить» и войдите в браузере."));
            string id=Login.Parse(live).Id;
            if(expected!=null && (expected.Id!=id || db.S.Find(id)!=expected))
                throw Health.Problem(Health.WrongWorkspace);
            var saved=db.S.Remember(live);
            db.S.Active=id;
            db.Save();
            return saved;
        }
        public Profile Add(CancellationToken cancel,Profile expected=null){
            Windows.CheckOther();db.Ready();db.Space();db.Recover();
            string scratch=Temp();
            try{
                using(var rpc=new Rpc(scratch,scratch,cancel))rpc.LoginBrowser();
                cancel.ThrowIfCancellationRequested();
                string path=Path.Combine(scratch,"auth.json");Store.RejectLink(path);
                if(!File.Exists(path) || new FileInfo(path).Length>1024*1024)throw new Notice(Lang.T("Codex не создал файловую сессию."));
                return AcceptLogin(File.ReadAllBytes(path),expected);
            }finally{Purge(db.Root,scratch);}
        }
        internal Profile AcceptLogin(byte[] bytes,Profile expected){
            var id=Login.Parse(bytes).Id;
            if(expected!=null && (expected.Id!=id || db.S.Find(id)!=expected))
                throw new Notice(Lang.T("Выбран другой аккаунт или рабочее пространство. Профиль не изменён."));
            // An active sign-in is owned by Codex. Re-check it in place. A browser
            // response must never silently replace the running desktop's login.
            if(db.Sync(false)==id){
                var existing=db.S.Find(id);
                if(existing!=null && Health.RequiresLogin(existing.Error))
                    throw new Notice(Lang.T("Войдите в самом Codex и нажмите «Сохранить текущий»."));
                return SaveCurrent(existing);
            }
            var p=db.S.Remember(bytes);
            db.Save();return p;
        }
        public static string ResetKey(string profile,string credit) {
            using(var h=SHA256.Create())return new Guid(h.ComputeHash(Encoding.UTF8.GetBytes("orbit-reset:"+profile+"\n"+credit)).Take(16).ToArray()).ToString();
        }
        public static bool Due(Profile p,Map credit,Settings settings,long now){
            long expires=credit.Num("expiresAt");
            return settings.AutoCredit && p.Fresh() && p.Score()<100 && expires>now && expires-now<=600 && credit.Str("id")!="" && p.LastReset!=ResetKey(p.Id,credit.Str("id"));
        }
        public void Refresh(Profile p,CancellationToken cancel,bool allowAuto){
            ReadProfile(p,cancel,allowAuto,allowAuto || !Health.Recent(p.ModelAt));
        }
        internal enum ReadScope { Standard, BeforeSwitch, ActiveOnly }
        internal static Profile CheckedQuota(Profile p,Map state){
            var sample=p.PreviewQuota(state);
            if((sample.Five<0 && sample.Week<0) || !sample.Fresh())throw Health.Problem(Health.NoLimits);
            return sample;
        }
        internal void ReadProfile(Profile p,CancellationToken cancel,bool allowAuto,bool catalog,ReadScope scope=ReadScope.Standard){
            cancel.ThrowIfCancellationRequested();
            Windows.CheckOther();db.Ready();db.Space();db.Recover();
            bool active=db.Sync(false)==p.Id;
            if(db.S.Find(p.Id)!=p)throw new Notice(Lang.T("Профиль больше не доступен."));
            if((scope==ReadScope.ActiveOnly && !active) || (scope==ReadScope.BeforeSwitch && active))
                throw Health.Problem(Health.LoginChanged);
            if(Health.RequiresLogin(p.Error))throw Health.Problem(p.Error);
            var login=Login.Parse(p.Bytes());
            if(login.Id!=p.Id)throw Health.Problem(Health.WrongWorkspace);
            bool sharedEmail=login.Email!="" && db.S.Profiles.Any(x=>x!=p && String.Equals(x.Mail,login.Email,StringComparison.OrdinalIgnoreCase));
            string scratch=Temp(), home=active?db.Home:scratch, file=Path.Combine(home,"auth.json");
            Rpc rpc=null;
            Map state=null;
            ModelCapability model=null;
            try {
                if(!active)Store.Atomic(file,p.Bytes());
                using(rpc=new Rpc(home,scratch,cancel)){
                    state=rpc.Limits(login,sharedEmail);
                    var sample=CheckedQuota(p,state);var cr=Profile.Credit(state);
                    if(scope==ReadScope.Standard && allowAuto && Due(sample,cr,db.S.Options,J.Now) && state.Str("accountId")==login.Account) {
                        var id=ResetKey(p.Id,cr.Str("id"));
                        if(Login.Parse(File.ReadAllBytes(file)).Id!=p.Id)throw new Notice(Lang.T("Профиль изменён. Сброс пропущен."));
                        p.LastReset=id;db.Save();
                        var resp=rpc.Call("account/rateLimitResetCredit/consume",new {creditId=cr.Str("id"),idempotencyKey=id});
                        string outcome=resp.Str("outcome");
                        if(outcome=="reset" || outcome=="alreadyRedeemed"){
                            p.CharacterWindow=null;
                            state=rpc.Limits(login,sharedEmail);
                            CheckedQuota(p,state);
                        }
                        else if(outcome=="nothingToReset")p.LastReset="";
                    }
                    // Metadata is optional. No prompt, quota reset or model invocation for diagnostics.
                    if(catalog)model=rpc.Catalog(ModelCapability.Configured(db.Home));
                }
                // Commit the reading only after the original account is still present.
                // Never assign quota, credit state, or XP from another workspace.
                Store.RejectLink(file);
                if(!File.Exists(file) || new FileInfo(file).Length>1024*1024)throw Health.Problem(Health.LoginChanged);
                var latest=File.ReadAllBytes(file);
                if(Login.Parse(latest).Id!=p.Id)throw Health.Problem(Health.LoginChanged);
                p.Update(latest);
                cancel.ThrowIfCancellationRequested();
                db.S.ApplyQuota(p,state);
                Health.Success(p,model);
            }catch(OperationCanceledException){throw;}
            catch(Exception e){
                string failure=ProfileDisplay.RefreshError(e);
                if(active && failure==Health.LoginChanged)db.S.Active="";
                Health.Failed(p,failure,rpc!=null && rpc.ConfirmedAccount);
                throw;
            }finally{
                try{db.Save();}finally{Purge(db.Root,scratch);}
            }
        }
        public string Switch(Profile p,CancellationToken cancel,Action<string> progress){
            // Ask for capabilities only on the active desktop's post-start check.
            // Catalog metadata is advisory and does not prove that a chat can use audio.
            return SwitchForVerified(p,cancel,progress,(target,token,scope)=>
                ReadProfile(target,token,false,scope==ReadScope.ActiveOnly,scope),new DesktopSession());
        }
        internal const int VerificationSeconds=600;
        internal string Switch(Profile p,CancellationToken cancel,Action<string> progress,
            Action<Profile,CancellationToken,bool> refresh,DesktopSession desktop){
            return SwitchLegacy(p,cancel,progress,refresh,desktop);
        }
        void CheckForSwitch(Profile p,CancellationToken cancel,ReadScope scope,Action<Profile,CancellationToken,ReadScope> check){
            cancel.ThrowIfCancellationRequested();
            if(UsageUpdates.NeedsSignIn(p))throw Health.Problem(p.Error);
            long started=J.Now;
            p.VerifiedForSwitch=false;
            check(p,cancel,scope);
            cancel.ThrowIfCancellationRequested();
            if(!p.VerifiedForSwitch || p.AuthState!="ok" || p.DiagnosticAt<started || p.Checked<started ||
                !p.Fresh() || (p.Five<0 && p.Week<0))
                throw Health.Problem(p.Error!=""?p.Error:Health.Unverified);
        }
        internal string SwitchForVerified(Profile p,CancellationToken cancel,Action<string> progress,
            Action<Profile,CancellationToken,ReadScope> refresh,DesktopSession desktop){
            cancel.ThrowIfCancellationRequested();
            Windows.CheckOther();db.Recover();
            var id=db.Sync(false);
            if(id==p.Id)throw new Notice(Lang.T("Этот аккаунт уже используется."));
            if(id!="" && db.S.Find(id)==null){
                // Preserve an account opened directly in Codex before switching.
                db.Sync(true);db.Save();id=db.S.Active;
            }
            if(db.S.Find(p.Id)!=p)throw new Notice(Lang.T("Профиль больше не доступен."));
            if(Login.Parse(p.Bytes()).Id!=p.Id)throw new Notice(Lang.T("Неверный профиль."));
            // Reject known local problems before asking the desktop to quit.
            if(UsageUpdates.NeedsSignIn(p))throw Health.Problem(p.Error);
            db.Space();
            // Both paths require a fresh remote check before any change, and
            // recheck the original desktop state once the network wait ends.
            Action verify=delegate{
                CheckForSwitch(p,cancel,ReadScope.BeforeSwitch,refresh);
                cancel.ThrowIfCancellationRequested();
                if(db.Sync(false)!=id)throw Health.Problem(Health.LoginChanged);
                Windows.CheckOther();db.Space();
            };
            bool closeFirst=db.S.Options.Fast;
            if(!closeFirst)verify();
            string started=desktop.Finish(db,id,p,cancel,progress,closeFirst?verify:null);
            if(desktop.LastWindowStart==0)throw new Notice(Lang.T("Профиль выбран. Окно Codex не найдено. Откройте Codex через «Пуск»."));
            // The local change has committed. Do not retry the switch or silently roll back.
            // Only the active account can confirm it, never a saved copy of the target.
            progress(SwitchWait.Verifying);
            try{
                if(db.Sync(false)!=p.Id)throw Health.Problem(Health.LoginChanged);
                CheckForSwitch(p,cancel,ReadScope.ActiveOnly,refresh);
                bool changed;
                if(db.Sync(false,out changed)!=p.Id || changed)throw Health.Problem(Health.LoginChanged);
                if(!desktop.SameWindow(desktop.LastWindowStart))throw Health.Problem(Health.NoWindow);
                var confirmed=String.Format(Lang.T("Codex открыт. Вход и лимиты профиля «{0}» подтверждены."),p.Name);
                var issue=ProfileDisplay.DiagnosticProblem(p);
                return issue==""?confirmed:issue+"  ·  "+confirmed;
            }catch(Exception e){
                string kind=e is OperationCanceledException?Health.Unverified:ProfileDisplay.RefreshError(e);
                if(kind==Health.NoWindow || kind==Health.LoginChanged || p.Error=="" || p.Error==Health.Unverified)
                    Health.Failed(p,kind,false);
                db.Save();
                throw new Notice(Lang.T("После запуска Codex проверка не пройдена. ")+Lang.T(p.Error));
            }
        }
        internal string SwitchLegacy(Profile p,CancellationToken cancel,Action<string> progress,
            Action<Profile,CancellationToken,bool> refresh,DesktopSession desktop){
            cancel.ThrowIfCancellationRequested();
            Windows.CheckOther();db.Recover();
            var id=db.Sync(false);
            if(id==p.Id)throw new Notice(Lang.T("Этот аккаунт уже используется."));
            if(db.S.Find(p.Id)!=p)throw new Notice(Lang.T("Профиль больше не доступен."));
            if(Login.Parse(p.Bytes()).Id!=p.Id)throw new Notice(Lang.T("Неверный профиль."));
            long now=J.Now;
            bool recent=p.VerifiedForSwitch && p.Fresh() && p.Score()>0 && p.Checked<=now && now-p.Checked<VerificationSeconds;
            if(!recent)refresh(p,cancel,false);
            return desktop.Finish(db,id,p,cancel,progress);
        }
    }
}
