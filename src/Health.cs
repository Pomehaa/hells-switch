using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Orbit {
    // Belongs to the encrypted profile. Never persist free-form CLI or chat data.
    public sealed class HealthEvent {
        public long At;
        public string Kind="", Model="";
        // Only populated for transient Codex log rows. Profile history omits it.
        internal string Effort="";
    }

    sealed class ModelCapability {
        internal string Id="", State="unknown";

        internal static string Configured(string home){
            try{
                string path=Path.Combine(home,"config.toml");
                Store.RejectLink(path);
                if(!File.Exists(path) || new FileInfo(path).Length>1024*1024)return "";
                foreach(string line in File.ReadLines(path,Encoding.UTF8)){
                    if(line.TrimStart().StartsWith("[",StringComparison.Ordinal))break;
                    var m=Regex.Match(line,@"^\s*model\s*=\s*['""]([^'""]{1,64})['""]\s*(?:#.*)?$");
                    if(m.Success)return Health.Model(m.Groups[1].Value);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(Notice){}
            return "";
        }

        internal static ModelCapability Read(Map result,string requested){
            var items=result.Get("data") as object[];
            var target=Health.Model(requested);
            var outcome=new ModelCapability{Id=target};
            if(items==null || items.Length==0)return outcome;
            bool complete=result.Str("nextCursor")=="";
            foreach(var item in items){
                var row=item as Map;
                string id=Health.Model(row.Str("id"));
                if(id=="")id=Health.Model(row.Str("model"));
                if(id==""){complete=false;continue;}
                if(target!=""?id!=target:!object.Equals(row.Get("isDefault"),true))continue;
                outcome.Id=id;
                var modes=row.Get("inputModalities") as object[];
                if(modes==null || modes.Length==0 || modes.Any(x=>!(x is string)))outcome.State="listed";
                else outcome.State=modes.Contains("audio")?"audio":"no-audio";
                return outcome;
            }
            if(complete && target!="")outcome.State="missing";
            return outcome;
        }
    }

    static class Health {
        internal const string SignIn="Нужен повторный вход", Unverified="Вход не подтверждён",
            Revoked="Сессия отозвана", Expired="Срок сессии истёк", SignedOut="Нет входа в Codex",
            LoginChanged="Вход изменился во время проверки", NoLimits="Лимиты не получены",
            LimitsDown="Лимиты временно недоступны", Throttled="Слишком частые запросы (429)",
            Denied="Codex отклонил запрос (403)", Challenge="Проверка входа отклонена (401)",
            WrongWorkspace="Другое рабочее пространство", UnknownModel="Каталог моделей недоступен",
            MissingModel="Модель отсутствует в каталоге", NoWindow="Окно Codex не обнаружено",
            NotClosed="Codex не завершил работу", ModelFailure="Модель отклонила запрос",
            AudioFailure="Модель отклонила аудио", HistoryFailure="Ошибка загрузки истории",
            LimitFailure="Лимит исчерпан", OtherFailure="Ошибка запроса к Codex";
        internal const long ValidFor=1800;
        internal static bool RequiresLogin(string category){
            return category==SignIn || category==Revoked || category==Expired || category==SignedOut;
        }
        internal static Notice Problem(string category){
            return new Notice(Lang.T(category),category);
        }
        internal static bool Recent(long stamp){return stamp>0 && stamp<=J.Now && J.Now-stamp<ValidFor;}
        internal static string Model(string name){
            return name!=null && Regex.IsMatch(name,@"\Agpt-[0-9][a-z0-9.\-]{0,40}\z",RegexOptions.CultureInvariant)?name:"";
        }
        internal static void Migrate(Profile p){
            if(p.Issues==null)p.Issues=new List<HealthEvent>();
            // Before 1.9, two ambiguous challenges could permanently mark a login as lost.
            // An explicit rejection in 1.9 is persisted as "signedout" and survives reload.
            if(p.Error==SignIn && (String.IsNullOrEmpty(p.AuthState)||p.AuthState=="reauth")){
                p.Error=Unverified;p.VerifiedForSwitch=false;p.AuthState="unknown";
            }
            if(p.AuthState=="ok" && p.LastVerifiedAt==0 && p.DiagnosticAt>0 && p.DiagnosticAt<=J.Now)
                p.LastVerifiedAt=p.DiagnosticAt;
            if(String.IsNullOrEmpty(p.AuthState) && !p.VerifiedForSwitch && p.Error=="" && p.Checked>0 && p.Data!="")
                p.InvalidateReadings();
        }
        internal static void Record(Profile p,string kind,string model=""){
            if(p==null)return;
            switch(kind){
                case SignIn:case Unverified:case Denied:case Challenge:case WrongWorkspace:
                case Revoked:case Expired:case SignedOut:case LoginChanged:case NoLimits:
                case UnknownModel:case MissingModel:case NoWindow:case NotClosed:
                case "Лимиты временно недоступны":case "Время ожидания истекло":
                case "Слишком частые запросы (429)":case "Служба Codex остановлена":break;
                default:kind=OtherFailure;break;
            }
            string safe=Model(model);
            if(p.Issues==null)p.Issues=new List<HealthEvent>();
            var last=p.Issues.LastOrDefault();
            if(last!=null && last.Kind==kind && last.Model==safe && last.At<=J.Now && J.Now-last.At<60)return;
            p.Issues.Add(new HealthEvent{At=J.Now,Kind=kind,Model=safe});
            if(p.Issues.Count>32)p.Issues.RemoveRange(0,p.Issues.Count-32);
        }

        internal static void Failed(Profile p,string category,bool localAccount){
            p.VerifiedForSwitch=false;
            p.Error=category;
            p.AuthState=RequiresLogin(category)?"signedout":category==Challenge?"challenge":
                category==Denied?"denied":category==WrongWorkspace?"mismatch":
                localAccount && category!=LoginChanged && category!=Unverified?"local":"unknown";
            p.DiagnosticAt=J.Now;
            Record(p,category);
        }
        internal static void AwaitConfirmation(Profile p){
            if(p==null)return;
            p.VerifiedForSwitch=false;p.Error=Unverified;p.AuthState="unknown";p.DiagnosticAt=J.Now;
        }
        internal static void Success(Profile p,ModelCapability model){
            p.AuthState="ok";p.LastVerifiedAt=p.DiagnosticAt=J.Now;p.VerifiedForSwitch=true;p.Error="";
            if(model==null)return;
            p.ModelId=Model(model.Id);p.ModelState=model.State;p.ModelAt=J.Now;
            if(model.State=="unknown")Record(p,UnknownModel,p.ModelId);
            else if(model.State=="missing")Record(p,MissingModel,p.ModelId);
        }
    }
}
