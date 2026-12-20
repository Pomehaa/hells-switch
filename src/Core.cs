using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Orbit {
    sealed class Notice:Exception {
        internal readonly string Category;
        public Notice(string message,string category=""):base(message){Category=category;}
    }

    static class J {
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer {MaxJsonLength=16*1024*1024, RecursionLimit=48}; }
        public static Map Read(string text) { return Json().DeserializeObject(text) as Map ?? new Map(); }
        public static object Get(this Map m,string k) { object v; return m!=null && m.TryGetValue(k,out v) ? v : null; }
        public static string Str(this Map m,string k) { return m.Get(k) as string ?? ""; }
        public static Map Obj(this Map m,string k) { return m.Get(k) as Map ?? new Map(); }
        public static long Num(this Map m,string k,long def=0) { long n; return long.TryParse(Convert.ToString(m.Get(k),CultureInfo.InvariantCulture),out n)?n:def; }
        public static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
        public static string Date(long ts) {return ts>0 && ts<253402214400L ? DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime.ToString(Lang.Russian?"dd.MM  HH:mm":"MMM d  HH:mm",Lang.Culture) : "—";}
        public static string Left(long ts) {
            if(ts<=0) return "—"; if(ts<=Now) return Lang.T("пора обновить");
            var span=TimeSpan.FromSeconds(Math.Min(ts-Now,315360000));
            if(span.Days>0) return span.Days+Lang.T(" д ")+span.Hours+Lang.T(" ч");
            if(span.Hours>0) return span.Hours+Lang.T(" ч ")+span.Minutes+Lang.T(" м");
            return Math.Max(1,span.Minutes)+Lang.T(" мин");
        }
        public static string Hash(byte[] bytes) {using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(bytes));}
        public static string Safe(Exception e) {
            if(e is Notice)return e.Message;
            if(e is UnauthorizedAccessException)return Lang.T("Нет доступа к файлу. Проверьте права пользователя Windows.");
            if(e is IOException)return Lang.T("Ошибка записи или чтения. Проверьте место на диске и закройте другие переключатели.");
            if(e is CryptographicException)return Lang.T("Windows не смогла расшифровать хранилище. Проверьте учётную запись Windows.");
            if(e is OperationCanceledException)return Lang.T("Операция отменена.");
            return Lang.T("Операция прервана (")+e.GetType().Name+Lang.T("). Подробности скрыты для защиты данных.");
        }
    }

    sealed class Login {
        public string Id,Account,Email,Plan,Until;
        public static Login Parse(byte[] bytes) {
            try {
                if(bytes.Length==0 || bytes.Length>1024*1024)throw new FormatException();
                var doc=J.Read(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF'));
                if(doc.Str("OPENAI_API_KEY")!="" || (doc.Str("auth_mode")!="" && !doc.Str("auth_mode").Equals("chatgpt",StringComparison.OrdinalIgnoreCase)))throw new FormatException();
                var tokens=doc.Obj("tokens"); var parts=tokens.Str("id_token").Split('.');
                if(parts.Length!=3 || tokens.Str("access_token")=="" || tokens.Str("refresh_token")=="")throw new FormatException();
                string payload=parts[1].Replace('-','+').Replace('_','/');
                payload=payload.PadRight((payload.Length+3)/4*4,'=');
                var claims=J.Read(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
                var meta=claims.Obj("https://api.openai.com/auth");
                string account=tokens.Str("account_id"), email=claims.Str("email").Trim(),sub=claims.Str("sub");
                if(account=="") account=meta.Str("chatgpt_account_id");
                if(account=="" || (email=="" && sub=="") || (meta.Str("chatgpt_account_id")!="" && meta.Str("chatgpt_account_id")!=account))throw new FormatException();
                string until=""; DateTimeOffset end;
                if(DateTimeOffset.TryParse(meta.Str("chatgpt_subscription_active_until"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out end))
                    until=end.LocalDateTime.ToString("dd.MM.yyyy");
                string id=J.Hash(Encoding.UTF8.GetBytes(account+"\n"+(sub=="" ? email.ToLowerInvariant():sub)));
                return new Login {Id=id,Account=account,Email=email,Plan=meta.Str("chatgpt_plan_type"),Until=until};
            } catch {throw new Notice(Lang.T("Формат входа не поддерживается. Нужен вход через ChatGPT с файловым хранением в Codex. Исходный файл оставлен на месте."));}
        }
    }

    public sealed class Profile {
        public bool VerifiedForSwitch;
        public long LastVerifiedAt,LastDecreaseAt;
        // In-memory baseline for two comparable five-hour samples. Not part of
        // the vault or the profile's authentication state.
        internal long FullFiveSince;
        public string Id="", Name="", Mail="", Note="", Plan="", Until="", ManualDate="", Data="", Color="", Error="", LastReset="";
        // These fields contain only fixed health categories and a model identifier.
        // They never contain RPC responses, tokens, chat text or account identifiers.
        public string AuthState="", ModelId="", ModelState="";
        public long DiagnosticAt, ModelAt;
        public List<HealthEvent> Issues=new List<HealthEvent>();
        public long Checked, FiveAt, WeekAt, CreditAt;
        public int Five=-1, Week=-1, Credits=-1;
        public LimitReading LastFive,LastWeek;
        public LimitReading CharacterWindow;
        public LimitReading Reading(bool shortWindow){
            int left=shortWindow?Five:Week;
            if(left>=0 && Checked>0)return new LimitReading(left,shortWindow?FiveAt:WeekAt,Checked);
            return (shortWindow?LastFive:LastWeek)??new LimitReading();
        }
        public bool Blocked, Warned, DateWarned, Pinned;
        public string BlockReason="";
        public int Score() {return Blocked ? 0 : Five<0 ? Week : Week<0 ? Five : Math.Min(Five,Week);}
        public bool Fresh() {return Checked>0 && Checked<=J.Now+60 && J.Now-Checked<1800 && Error=="" && Score()>=0 && !(FiveAt>0 && FiveAt<=J.Now || WeekAt>0 && WeekAt<=J.Now);}
        public string Initials() {
            var words=Name.Split(new char[]{' ','@','.','-','_'},StringSplitOptions.RemoveEmptyEntries);
            if(words.Length==0) return "?";
            return (StringInfo.GetNextTextElement(words[0])+(words.Length>1 && !Name.Contains("@")?StringInfo.GetNextTextElement(words[1]):"")).ToUpperInvariant();
        }
        public string Expiry(){return ManualDate!=""?ManualDate:Until;}
        public byte[] Bytes(){return Convert.FromBase64String(Data);}
        // A new local login must not inherit a green status or "fresh" quota.
        // Preserve the last measurements for display, including their original times.
        internal void InvalidateReadings(){
            if(Checked>0 && Five>=0)LastFive=new LimitReading(Five,FiveAt,Checked);
            if(Checked>0 && Week>=0)LastWeek=new LimitReading(Week,WeekAt,Checked);
            Checked=FiveAt=WeekAt=CreditAt=FullFiveSince=0;
            Five=Week=Credits=-1;Blocked=false;BlockReason="";
            VerifiedForSwitch=false;
        }
        public void Update(byte[] data){
            var login=Login.Parse(data);
            if(Id!="" && Id!=login.Id) throw new Notice(Lang.T("Учётная запись не совпадает. Запись заблокирована."));
            var encoded=Convert.ToBase64String(data);
            if(Data!=encoded){
                InvalidateReadings();
                AuthState=ModelId=ModelState="";
                DiagnosticAt=ModelAt=0;
                Error="";
            }
            Data=encoded;Id=login.Id;Mail=login.Email;
            if(login.Plan!="")Plan=login.Plan;
            if(Until!=login.Until) DateWarned=false;
            Until=login.Until;
            if(Name=="") Name=Mail==""?Lang.T("Профиль"):Mail.Split('@')[0];
            if(Name.Length>42)Name=Name.Substring(0,42);
        }
        static bool Decreased(LimitReading before,int remaining,long reset,long now){
            return before.Known() && before.Observed<=now && reset>now && reset==before.Reset &&
                   remaining>=0 && remaining<before.Remaining;
        }
        internal Profile PreviewQuota(Map r){
            var sample=(Profile)MemberwiseClone();
            sample.Quota(r);
            return sample;
        }
        public void Quota(Map r) {
            var snap=r.Obj("rateLimitsByLimitId").Obj("codex");
            if(snap.Count==0)snap=r.Obj("rateLimits");
            if(snap.Count==0)throw new Notice(Lang.T("Codex не передал данные лимитов."));
            // Some responses omit a window. Keep its previous reading out of the live score.
            bool wasFull=Five==100 && VerifiedForSwitch && !Blocked && Fresh();
            var beforeFive=Reading(true);var beforeWeek=Reading(false);
            if(beforeFive.Known())LastFive=beforeFive;
            if(beforeWeek.Known())LastWeek=beforeWeek;
            Five=Week=-1;FiveAt=WeekAt=0;
            foreach(var m in new [] {snap.Obj("primary"),snap.Obj("secondary")}) {
                long n=m.Num("usedPercent",-1); if(n<0)continue;
                int left=100-(int)Math.Min(100,n);
                if(m.Num("windowDurationMins")==300){Five=left;FiveAt=m.Num("resetsAt");}
                if(m.Num("windowDurationMins")==10080){Week=left;WeekAt=m.Num("resetsAt");}
            }
            long now=J.Now;
            if(Decreased(beforeFive,Five,FiveAt,now)||Decreased(beforeWeek,Week,WeekAt,now))LastDecreaseAt=now;
            if(Five>=0)LastFive=null;
            if(Week>=0)LastWeek=null;
            if(snap.Str("planType")!="")Plan=snap.Str("planType");
            BlockReason=object.Equals(snap.Get("spendControlReached"),true)?"budget":
                snap.Str("rateLimitReachedType")!=""?"quota":object.Equals(r.Get("ordinaryUsageAllowed"),false)?"usage":"";
            Blocked=BlockReason!="";
            // Only compare adjacent readings. One old step must not create
            // the same notice on every later refresh during an idle session.
            FullFiveSince=wasFull && !Blocked && Five==100 && FiveAt>now && FiveAt==beforeFive.Reset &&
                beforeFive.Observed>0 && beforeFive.Observed<now ? beforeFive.Observed : 0;
            Checked=now; Error=""; var cr=r.Obj("rateLimitResetCredits");Credits=(int)cr.Num("availableCount",-1);
            var first=Credit(r);CreditAt=first.Num("expiresAt");
        }
        public static Map Credit(Map r) {
            return (r.Obj("rateLimitResetCredits").Get("credits") as object[] ?? new object[0]).OfType<Map>()
                .Where(x=>x.Str("resetType")=="codexRateLimits" && x.Str("status")=="available" && x.Str("id")!="" && x.Num("expiresAt")>J.Now)
                .OrderBy(x=>x.Num("expiresAt")).FirstOrDefault() ?? new Map();
        }
    }
    public sealed class SavedPalette {
        public int Index;
        public string Accent="", Background="", Surface="", Ink="";
    }
    public sealed class Settings {
        // Palette selections are replaced as a unit. The other preferences are value types or strings.
        internal Settings Snapshot(){return (Settings)MemberwiseClone();}
        // Write explicit off values for older switchers that default missing flags to on.
        // Old settings cannot turn these features back on during deserialization.
        public int Continuation {get{return 0;}}
        public bool ResumeOnReturn {get{return false;}}
        public bool ResumeOnReset {get{return false;}}
        public bool ShowQueuedCounts {get{return false;}}
        public bool TestAutoResume {get{return false;}}
        public bool TestAutoSwitchOnZero {get{return false;}}
        public bool AutoSwitchOnZero {get{return false;}}
        public bool AutoResumeAfterSwitch {get{return false;}}
        public ProfileOrder Order=ProfileOrder.Manual;
        public bool AutoHeight=true;
        public bool AnimateCharacter=true;
        // Existing stores opt in only once a path has actually been confirmed.
        public bool ProgressStyle=true;
        public int CharacterForm; // 0 follows the highest unlocked stage
        public int OtherCharacterForm; // last selected appearance on the inactive path
        public string Language="en";
        public bool Graphite=false;
        public bool Night=false;
        public SavedPalette OtherPalette;
        public int Theme=0, Scale=100, Opacity=96, Position=1, Mode=0, Low=20, High=60, Poll=5, Tray=0, OffsetX=0, OffsetY=0;
        public string Accent="", Background="", Surface="", Ink="", Keys="Ctrl + Alt";
        public bool Overlay=true, Hotkeys=true, Minimize=true, AutoPoll=true, AutoCredit=false, Notify=true, HideMail=false, Dense=false, StartAtLogin=false, Fast=false;
    }
    public sealed class State {
        public List<Profile> Profiles=new List<Profile>();
        public Settings Options=new Settings();
        public CharacterProgress Character=new CharacterProgress();
        // A single, local timestamp for all profiles, palettes and character paths.
        public long LastWeeklyBannerAt;
        internal bool WeeklyBanner {
            get{return Character.Stage>=9 || Character.CompletedXP(!Character.Angel)>0;}
        }
        internal bool WeeklyBannerDue(long now){
            return WeeklyBanner && now>0 && (LastWeeklyBannerAt==0 ||
                (LastWeeklyBannerAt>0 && now-LastWeeklyBannerAt>=7*24*60*60));
        }
        internal void ApplyQuota(Profile profile,Map data){
            profile.Quota(data);
            Character.Observe(profile,profile.Five,profile.FiveAt,profile.Checked);
        }
        public string Active="", PendingOld="", PendingNew="", Previous="";
        public Profile Find(string id){return Profiles.FirstOrDefault(x=>x.Id==id);}
        public Profile Best(){return ProfileDisplay.Suggest(this).Target;}
        public Profile Remember(byte[] bytes){
            var login=Login.Parse(bytes);var p=Find(login.Id);
            if(p==null){p=new Profile();p.Update(bytes);Profiles.Add(p);}else p.Update(bytes);
            return p;
        }
    }

    sealed class Store {
        public readonly string Root,Home,Auth,Db;
        public State S=new State();
        public readonly bool Demo;
        static readonly byte[] Purpose=Encoding.UTF8.GetBytes("Orbit.Windows.v1");
        public Store(string root,string home,bool demo=false){
            Demo=demo;Root=Path.GetFullPath(root);Home=Path.GetFullPath(home);Auth=Path.Combine(Home,"auth.json"); Db=Path.Combine(Root,"profiles.dpapi");
            if(demo)return;
            SecureDirectory(Root);RejectLink(Db);
            if(File.Exists(Db))Load();
        }
        public static void RejectLink(string path){
            try {if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new Notice(Lang.T("Ссылки и перенаправленные файлы не поддерживаются."));}
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
        }
        public static void SecureDirectory(string path){
            RejectLink(path);
            var user=WindowsIdentity.GetCurrent().User;
            var acl=new DirectorySecurity();
            acl.SetAccessRuleProtection(true,false);
            acl.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            if(!Directory.Exists(path))Directory.CreateDirectory(path,acl);
            else {var old=Directory.GetAccessControl(path);if(!user.Equals(old.GetOwner(typeof(SecurityIdentifier))))throw new Notice(Lang.T("Проверьте владельца каталога Orbit."));Directory.SetAccessControl(path,acl);}
        }
        public void Load() {
            RejectLink(Db);
            if(new FileInfo(Db).Length>20*1024*1024) throw new Notice(Lang.T("Хранилище слишком велико."));
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(Db),Purpose,DataProtectionScope.CurrentUser);
            try {S=J.Json().Deserialize<State>(Encoding.UTF8.GetString(clear));if(S==null || S.Profiles==null || S.Options==null)throw new FormatException();}
            finally {Array.Clear(clear,0,clear.Length);}
            if(S.Character==null)S.Character=new CharacterProgress();
            S.Character.RestoreCompletedPaths();
            foreach(var p in S.Profiles)Health.Migrate(p);
        }
        public void ChooseCharacter(bool angel){
            var old=S.Character;
            S.Character=old.Choose(angel);
            try{Save();}
            catch{S.Character=old;throw;}
        }
        internal void StartOtherPath(CharacterProgress expected){
            // Ignore stale actions even when both directions are unlocked.
            if(expected==null || expected!=S.Character)throw new InvalidOperationException(Lang.T("Персонаж уже изменился."));
            var next=expected.OtherPath();
            bool free=expected.BothCompleted;
            int form=S.Options.CharacterForm,other=S.Options.OtherCharacterForm;
            var windows=free?null:S.Profiles.Select(p=>p.CharacterWindow).ToArray();
            try{
                S.Character=next;
                S.Options.OtherCharacterForm=form>0 && form<expected.Stage?form:0;
                S.Options.CharacterForm=free && other>0 && other<next.Stage?other:0;
                // Only the first trip to an unplayed path starts at zero. Free
                // swaps retain the shared low-water mark across all profiles.
                if(!free)foreach(var p in S.Profiles)p.CharacterWindow=null;
                Save();
            }catch{
                S.Character=expected;S.Options.CharacterForm=form;
                S.Options.OtherCharacterForm=other;
                if(!free)for(int i=0;i<windows.Length;i++)S.Profiles[i].CharacterWindow=windows[i];
                throw;
            }
        }
        internal bool TryBeginWeeklyBanner(long now){
            if(!S.WeeklyBannerDue(now))return false;
            long previous=S.LastWeeklyBannerAt;
            S.LastWeeklyBannerAt=now;
            try{Save();return true;}
            catch{
                // Skip this impression if its cooldown cannot be saved.
                S.LastWeeklyBannerAt=previous;
                return false;
            }
        }
        public void Save(){
            if(Demo)return;
            byte[] clear=Encoding.UTF8.GetBytes(J.Json().Serialize(S));
            try {Atomic(Db,ProtectedData.Protect(clear,Purpose,DataProtectionScope.CurrentUser));}
            finally {Array.Clear(clear,0,clear.Length);}
        }
        public static void Atomic(string dest,byte[] data){
            RejectLink(dest);
            string tmp=Path.Combine(Path.GetDirectoryName(dest),".orbit-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                var acl=new FileSecurity();acl.SetAccessRuleProtection(true,false);
                acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.FullControl,AccessControlType.Allow));
                using(var fs=new FileStream(tmp,FileMode.CreateNew,FileSystemRights.Write,FileShare.None,4096,FileOptions.WriteThrough,acl)){
                    fs.Write(data,0,data.Length); fs.Flush(true);
                }
                if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        public void Ready(){
            if(Demo)throw new Notice(Lang.T("В демонстрации нет доступа к реальным профилям."));
            RejectLink(Home);RejectLink(Auth);
            var config=Path.Combine(Home,"config.toml");
            if(File.Exists(config) && Regex.IsMatch(File.ReadAllText(config),@"(?im)^\s*cli_auth_credentials_store\s*=\s*(?!\s*['""]file['""])"))throw new Notice(Lang.T("В Codex задано другое хранилище авторизации. Настройки Codex не изменены."));
            if(!Directory.Exists(Home))throw new Notice(Lang.T("Сначала запустите Codex и войдите в аккаунт."));
        }
        public void Space(){
            long total=File.Exists(Db)?new FileInfo(Db).Length:0;
            foreach(var folder in new[]{Root,Home}){
                var drive=new DriveInfo(Path.GetPathRoot(folder));
                if(drive.AvailableFreeSpace<total*2+8L*1024*1024)
                    throw new Notice(Lang.T("Мало места на ")+drive.Name+Lang.T(" Освободите место для временных файлов и резервной копии."));
            }
        }
        public byte[] Live(){
            Ready();
            if(!File.Exists(Auth))return null;
            if(new FileInfo(Auth).Length>1024*1024)throw new Notice(Lang.T("Неизвестный формат файла входа."));
            var b=File.ReadAllBytes(Auth);Login.Parse(b);return b;
        }
        public string Sync(bool remember){
            bool changed;
            return Sync(remember,out changed);
        }
        public string Sync(bool remember,out bool changed){
            string prior=S.Active;
            var b=Live();if(b==null){S.Active="";changed=prior!="";return "";}
            string id=Login.Parse(b).Id;var known=S.Find(id);
            string previous=known==null?null:known.Data;
            if(remember || known!=null){S.Remember(b); S.Active=id;}
            else S.Active="";
            changed=prior!=S.Active || (known!=null && previous!=known.Data);
            return id;
        }
        public void Recover(){
            if(S.PendingNew=="")return;
            var b=Live();string id=b==null?"":Login.Parse(b).Id;
            if(id!=S.PendingOld && id!=S.PendingNew)throw new Notice(Lang.T("Состояние входа изменилось вне Orbit. Сверьте профиль в Codex. Перезапись остановлена."));
            if(id==S.PendingNew){
                S.Previous=S.PendingOld;
                Health.AwaitConfirmation(S.Find(id));
            }
            S.Active=id;S.PendingOld=S.PendingNew="";Save();
        }
        public void Exchange(Profile next,Action guard,Action afterWrite){
            Ready();Space();Recover();guard();
            var newBytes=next.Bytes();if(Login.Parse(newBytes).Id!=next.Id || S.Find(next.Id)!=next)throw new Notice(Lang.T("Неверный профиль."));
            var old=Live(); string oldId=old==null?"":Login.Parse(old).Id;
            if(oldId==next.Id)throw new Notice(Lang.T("Этот аккаунт уже выбран."));
            if(old!=null && S.Find(oldId)==null)throw new Notice(Lang.T("Сначала сохраните текущий вход, чтобы у него была резервная копия."));
            if(old!=null)S.Remember(old);
            string prev=S.Previous;
            S.PendingOld=oldId;S.PendingNew=next.Id;Save();
            bool written=false;
            try {
                guard();var again=Live();
                if((again==null)!=(old==null) || (old!=null && !old.SequenceEqual(again)))throw new Notice(Lang.T("Вход успел измениться. Повторите операцию."));
                Atomic(Auth,newBytes);written=true;
                afterWrite();
                if(!newBytes.SequenceEqual(Live()))throw new Notice(Lang.T("Проверка записи не пройдена."));
                // The old check covered the saved profile. A new process still has to confirm its sign-in.
                Health.AwaitConfirmation(next);
                S.Previous=oldId; S.Active=next.Id; S.PendingNew=S.PendingOld="";Save();
            } catch {
                if(written){
                    guard();
                    if(!File.Exists(Auth) || !File.ReadAllBytes(Auth).SequenceEqual(newBytes))throw new Notice(Lang.T("Файл изменён извне. Автоматический откат остановлен."));
                    if(old==null) File.Delete(Auth);else Atomic(Auth,old);
                }
                S.Active=oldId;S.Previous=prev;S.PendingNew=S.PendingOld="";Save();throw;
            }
        }
    }

}
