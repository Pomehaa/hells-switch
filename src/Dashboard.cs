using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Orbit {
    public enum ProfileOrder { Manual, Remaining, Reset, Name }

    sealed class Advice {
        internal readonly string Label, Title, Reason, Details;
        internal readonly Profile Target;
        internal Advice(string label,string title,string reason,string details="",Profile target=null){
            Label=label;Title=title;Reason=reason;Details=details==""?reason:details;Target=target;
        }
    }

    /// <summary>Presentation rules shared by the profile list, the tray and the compact panel.</summary>
    static class ProfileDisplay {
        internal static readonly string[] OrderLabels={"Вручную","По остатку","По сбросу","По имени"};
        internal static readonly string[] OrderHints={
            "Порядок горячих клавиш. Измените его в меню профиля.",
            "Сначала наибольший остаток по более низкому из известных лимитов.",
            "Сначала ближайший предстоящий сброс любого из двух лимитов.",
            "По алфавиту от А до Я."
        };
        static bool ValidTime(long at){return at>0 && at<253402214400L;}
        internal static long NextReset(Profile p,long now){
            long a=ValidTime(p.FiveAt)&&p.FiveAt>now?p.FiveAt:long.MaxValue;
            long b=ValidTime(p.WeekAt)&&p.WeekAt>now?p.WeekAt:long.MaxValue;
            return Math.Min(a,b);
        }
        // A short-window reset, refresh error or partial reply must not undo a
        // known weekly zero. A saved reading only applies to its original week.
        internal static bool WeeklyExhausted(Profile p){
            if(p.Week>=0)return p.Week==0;
            var saved=p.LastWeek;
            return saved!=null && saved.Known() && saved.Remaining==0 && saved.Reset>J.Now;
        }
        internal static string WeeklyHint(Profile p){
            var hint=Lang.T("Исчерпан лимит на 7 дней");
            long at=p.Week>=0?p.WeekAt:p.Reading(false).Reset,now=J.Now;
            if(!ValidTime(at))return hint;
            if(at<=now)return hint+"\n"+Lang.T("Сброс не проверен");
            var when=ResetAt(at,now);
            return hint+"\n"+Lang.T("Сброс по данным Codex — ")+(Lang.Russian?when.ToLowerInvariant():when);
        }
        // Never reorder State.Profiles: the keyboard shortcuts use its original positions.
        internal static IEnumerable<Profile> Ordered(State state){
            var rows=state.Profiles.OrderBy(WeeklyExhausted).ThenByDescending(p=>p.Pinned);
            var now=J.Now;
            switch(state.Options.Order){
                case ProfileOrder.Remaining:
                    return rows.ThenByDescending(p=>p.Fresh()?p.Score():-1);
                case ProfileOrder.Reset:
                    return rows.ThenBy(p=>p.Fresh()?NextReset(p,now):long.MaxValue);
                case ProfileOrder.Name:
                    return rows.ThenBy(p=>p.Name,StringComparer.Create(Lang.Culture,true));
                default:return rows;
            }
        }
        internal static string ResetAt(long at,long now){
            if(!ValidTime(at))return Lang.T("Время неизвестно");
            if(at<=now)return Lang.T("Сброс не проверен");
            var local=DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime;
            var today=DateTimeOffset.FromUnixTimeSeconds(now).LocalDateTime.Date;
            string day=local.Date==today?Lang.T("Сегодня"):local.Date==today.AddDays(1)?Lang.T("Завтра"):
                local.ToString(Lang.Russian?(local.Year==today.Year?"dd.MM":"dd.MM.yyyy"):(local.Year==today.Year?"MMM d":"MMM d, yyyy"),Lang.Culture);
            return day+Lang.T(" в ")+local.ToString("HH:mm",CultureInfo.InvariantCulture);
        }
        internal static string Countdown(long at,long now){
            if(!ValidTime(at))return "";
            if(at<=now)return "";
            long seconds=at-now;
            if(seconds<60)return Lang.T("< 1 мин");
            long minutes=seconds/60;
            if(minutes<60)return minutes+Lang.T(" мин");
            if(minutes<1440)return minutes/60+Lang.T(" ч")+(minutes%60==0?"":" "+minutes%60+Lang.T(" мин"));
            return minutes/1440+Lang.T(" д")+(minutes/60%24==0?"":" "+minutes/60%24+Lang.T(" ч"));
        }
        // Only store fixed, local descriptions. Exceptions can contain private information.
        internal static string RefreshError(Exception e){
            if(e is OperationCanceledException)return "Обновление отменено";
            if(e is TimeoutException)return "Время ожидания истекло";
            if(e is UnauthorizedAccessException)return "Нет доступа к файлам";
            if(e is System.Security.Cryptography.CryptographicException)return "Хранилище недоступно";
            if(e is IOException)return "Ошибка чтения или записи";
            if(e is Notice){
                var kind=((Notice)e).Category;
                if(kind!="")return kind;
                string text=e.Message;
                if(text==Lang.T(Health.Challenge))return Health.Challenge;
                if(text==Lang.T(Health.Unverified))return Health.Unverified;
                if(Lang.Matches(text,"Истекло время ожидания"))return "Время ожидания истекло";
                if(Lang.Matches(text,"Вход в Codex требует проверки"))return "Нужен повторный вход";
                if(Lang.Matches(text,"Codex отклонил запрос (403)"))return "Codex отклонил запрос (403)";
                if(Lang.Matches(text,"Слишком частые запросы (429)"))return "Слишком частые запросы (429)";
                if(Lang.Matches(text,"Лимиты временно недоступны"))return "Лимиты временно недоступны";
                if(Lang.Matches(text,"Codex вернул лимиты другого"))return "Другое рабочее пространство";
                if(Lang.Matches(text,"Codex не передал данные лимитов"))return "Лимиты не получены";
                if(Lang.Matches(text,"Служба Codex завершила"))return "Служба Codex остановлена";
                if(Lang.Matches(text,"Codex не выполнил запрос"))return "Ошибка запроса к Codex";
            }
            return "Не удалось обновить";
        }
        internal static bool LimitsUnavailable(Exception e){
            return e is Notice && (((Notice)e).Category==Health.LimitsDown || e.Message==Lang.T("Лимиты временно недоступны."));
        }
        internal static string StatusKey(Profile p){
            if(p.Error!="")return p.Error=="Нет свежих данных"?"Не удалось обновить":p.Error;
            if(p.Checked<=0)return "Лимиты не проверены";
            if(p.Five<0 && p.Week<0 && !p.Blocked)return "Лимиты не получены";
            if(!p.Fresh())return "";
            if(p.Blocked && p.BlockReason=="budget")return "Достигнут лимит расходов";
            if(p.Five==0 && p.Week==0)return "Оба лимита исчерпаны";
            if(p.Week==0)return "Исчерпан лимит на 7 дней";
            if(p.Five==0)return "Исчерпан лимит на 5 часов";
            if(p.Blocked)return p.BlockReason=="quota"?"Достигнут лимит Codex":"Ограничение со стороны Codex";
            return "";
        }
        internal static string Status(Profile p){return Lang.T(StatusKey(p));}
        internal static string AsOf(long stamp){
            if(!ValidTime(stamp))return Lang.T("Последние данные");
            var local=DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime;
            string text=local.Date==DateTime.Today?local.ToString("HH:mm",CultureInfo.InvariantCulture):
                local.ToString(Lang.Russian?"dd.MM HH:mm":"MMM d HH:mm",Lang.Culture);
            return Lang.T("На ")+text;
        }
        internal static string ShortUsage(Profile p){
            if(p.Fresh())return p.Score()+"%";
            var a=p.Reading(true);var b=p.Reading(false);
            if(!a.Known() && !b.Known())return "—";
            int value=a.Known() && b.Known()?Math.Min(a.Remaining,b.Remaining):a.Known()?a.Remaining:b.Remaining;
            return "~"+value+"%";
        }
        // Prefer the short window, except when the weekly limit prevents any use.
        static bool WeeklyIndicator(Profile p){return p.Five<0 || (p.Week==0 && p.Five>0);}
        internal static int OverlayRemaining(Profile p){
            if(p==null || !p.Fresh())return -1;
            if(p.Blocked)return 0;
            return WeeklyIndicator(p)?p.Week:p.Five;
        }
        internal static string OverlayWindow(Profile p){
            if(p==null || !p.Fresh() || p.Blocked)return "";
            return WeeklyIndicator(p)?Lang.T("7 дней"):Lang.T("5 часов");
        }
        internal static string OverlayIndicator(Profile p){
            if(p==null)return "";
            int value=OverlayRemaining(p);
            string window=OverlayWindow(p);
            string quota=value<0 || window==""?Status(p):window+"  ·  "+value+"%";
            string diagnostic=DiagnosticProblem(p);
            return diagnostic=="" || diagnostic==quota?quota:quota==""?diagnostic:quota+"  ·  "+diagnostic;
        }
        internal static string AuthLabel(Profile p){
            if(p==null)return Lang.T("Вход не проверен");
            if(Health.RequiresLogin(p.Error))return Lang.T(p.Error);
            if(p.Error==Health.LoginChanged)return Lang.T(Health.LoginChanged);
            switch(p.AuthState){
                case "ok":return Lang.T(Health.Recent(p.DiagnosticAt)?"Вход подтверждён":"Вход проверялся ранее");
                case "challenge":return Lang.T(Health.Challenge);
                case "local":return Lang.T("Есть локальный вход");
                case "denied":return Lang.T(Health.Denied);
                case "mismatch":return Lang.T(Health.WrongWorkspace);
                case "unknown":return Lang.T(Health.Unverified);
                default:return Lang.T("Вход не проверен");
            }
        }
        internal static string ModelLabel(Profile p){
            if(p==null || String.IsNullOrEmpty(p.ModelState))return Lang.T("Модель не проверена");
            string id=Health.Model(p.ModelId);
            string label=p.ModelState=="audio"?"Аудиовход указан":p.ModelState=="no-audio"?"Аудиовход не указан":
                p.ModelState=="listed"?"Модель в каталоге":p.ModelState=="missing"?Health.MissingModel:Health.UnknownModel;
            return (id==""?"":id+"  ·  ")+Lang.T(label);
        }
        internal static string DiagnosticProblem(Profile p){
            if(p==null)return "";
            if(!String.IsNullOrEmpty(p.Error))return Status(p);
            if(p.AuthState=="signedout" || p.AuthState=="denied" || p.AuthState=="mismatch" ||
               p.AuthState=="challenge" || p.AuthState=="unknown")return AuthLabel(p);
            if(Health.Recent(p.ModelAt)){
                if(p.ModelState=="missing")return Lang.T(Health.MissingModel);
                if(p.ModelState=="no-audio")return Lang.T("Аудиовход не указан");
                if(p.ModelState=="unknown")return Lang.T(Health.UnknownModel);
            }
            return "";
        }
        internal static int DiagnosticLevel(Profile p){
            if(p==null)return 0;
            if(UsageUpdates.NeedsSignIn(p) || p.AuthState=="signedout")return 2;
            return DiagnosticProblem(p)==""?0:1;
        }
        internal static string ReadingText(Profile p,bool shortWindow){
            var r=p.Reading(shortWindow);
            if(!r.Known())return "—";
            bool cached=!p.Fresh() || (shortWindow?p.Five:p.Week)<0;
            return (cached?"~":"")+r.Remaining+"%";
        }
        internal static string Guidance(Profile p){
            var text=StatusKey(p);
            if(text=="")return "";
            switch(text){
                case Health.Revoked:case Health.Expired:case Health.SignedOut:
                case Health.SignIn:return Lang.T("Нажмите «Войти» в строке профиля и подтвердите вход в тот же аккаунт.");
                case Health.LoginChanged:return Lang.T("Сверьте аккаунт в Codex и повторите проверку.");
                case Health.NoLimits:case Health.LimitsDown:return Lang.T("Показаны последние известные значения. Повторите проверку позже.");
                case Health.Unverified:
                case Health.Challenge:return Lang.T("Повторите проверку. Профиль сохранён.");
                case "Codex отклонил запрос (403)":return Lang.T("Проверьте доступ к Codex в этом рабочем пространстве.");
                case "Слишком частые запросы (429)":return Lang.T("Подождите перед следующей проверкой.");
                case "Другое рабочее пространство":return Lang.T("Проверьте выбранное рабочее пространство в Codex.");
                case "Достигнут лимит расходов":return Lang.T("Проверьте лимит расходов в настройках рабочего пространства.");
                case "Время ожидания истекло":
                case "Ошибка запроса к Codex":return Lang.T("Проверьте подключение и повторите обновление.");
                case "Служба Codex остановлена":return Lang.T("Откройте Codex и повторите обновление.");
                case "Нет доступа к файлам":
                case "Хранилище недоступно":
                case "Ошибка чтения или записи":return Lang.T("Проверьте свободное место и доступ к файлам в Windows.");
            }
            if(!p.Fresh())return Lang.T("Обновите лимиты кнопкой в строке или клавишей F5.");
            if(p.Week==0 || p.Five==0){
                long at=Math.Max(p.Week==0?p.WeekAt:0,p.Five==0?p.FiveAt:0);
                if(ValidTime(at) && at>J.Now){
                    var when=ResetAt(at,J.Now);
                    return Lang.T("Сброс по данным Codex — ")+(Lang.Russian?when.ToLowerInvariant():when)+".";
                }
            }
            return Lang.T("Проверьте статус в Codex. Затем обновите лимиты.");
        }
        internal static string Pair(Profile p){
            if(p==null)return Lang.T("Сохраните профиль в этом окне");
            if(Status(p)!="")return Status(p);
            return Lang.T("5 ч — ")+ReadingText(p,true)+"    ·    "+Lang.T("7 дней — ")+ReadingText(p,false);
        }
        internal static Advice Suggest(State state){
            var active=state.Find(state.Active);
            if(state.Profiles.Count==1){
                var only=state.Profiles[0];
                long now=J.Now, at=NextReset(only,now);
                if(!only.Fresh() && only.Checked>0 && only.Error=="")
                    return new Advice(Lang.T("Последние данные"),AsOf(only.Checked),state.Options.AutoPoll?Lang.T("Проверка по расписанию"):Lang.T("Обновление вручную — F5"));
                if(!only.Fresh())return new Advice(Lang.T("Лимиты"),Lang.T("Обновите данные"),Lang.T("Обновление вручную — F5"),Guidance(only));
                if(at==long.MaxValue)return new Advice(Lang.T("Ближайший сброс"),Lang.T("Нет времени сброса"),Lang.T("Codex не указал дату"));
                string window=at==only.FiveAt&&at==only.WeekAt?Lang.T("Оба лимита"):at==only.FiveAt?Lang.T("5 часов"):Lang.T("7 дней");
                return new Advice(Lang.T("Ближайший сброс"),ResetAt(at,now),window+"  ·  "+Countdown(at,now));
            }
            var valid=state.Profiles.Where(p=>p.Fresh()).ToArray();
            if(valid.Length<2){
                if(state.Options.AutoPoll && state.Profiles.Any(p=>p.Error=="" && !p.Fresh()))
                    return new Advice(Lang.T("Сравнение"),Lang.T("Жду свежих данных"),Lang.T("Проверка по расписанию"));
                return new Advice(Lang.T("Сравнение"),Lang.T("Мало данных"),Lang.T("Обновите лимиты двух профилей"));
            }
            var usable=valid.Where(p=>!p.Blocked && p.Score()>0 && !WeeklyExhausted(p)).ToArray();
            if(usable.Length==0)return new Advice(Lang.T("Сравнение"),Lang.T("Нет доступных"),Lang.T("Проверьте статусы профилей"));
            if(usable.Any(p=>(p.Five<0)!=(usable[0].Five<0) || (p.Week<0)!=(usable[0].Week<0)))
                return new Advice(Lang.T("Сравнение"),Lang.T("Неполные данные"),Lang.T("Наборы лимитов различаются"));
            var sorted=usable.OrderByDescending(p=>p.Score()).ThenByDescending(p=>p.Five+p.Week).ToArray();
            var first=sorted[0];
            bool tied=sorted.Length>1 && first.Score()==sorted[1].Score();
            if(tied && first.Five+first.Week==sorted[1].Five+sorted[1].Week)
                return new Advice(Lang.T("Сравнение"),Lang.T("Равные остатки"),Lang.T("Минимальный остаток — ")+first.Score()+"%");
            bool current=first==active;
            string reason;
            if(usable.Length==1)reason=Lang.T("Единственный доступный · ")+first.Score()+"%";
            else if(tied)reason=Lang.T("При равных ")+first.Score()+Lang.T("% второй остаток выше");
            else if(current)reason=Lang.T("Лучший остаток — ")+first.Score()+"%";
            else if(active!=null && active.Fresh() && !active.Blocked)
                reason=Lang.T("Минимум ")+first.Score()+Lang.T("% · сейчас ")+active.Score()+"%";
            else reason=Lang.T("Наибольший остаток — ")+first.Score()+"%";
            string details=Lang.T("Сравниваем меньший остаток за 5 часов и 7 дней. При равенстве учитываем второй лимит. ")+
                Lang.T("Проверено ")+valid.Length+Lang.T(" из ")+state.Profiles.Count+".\n"+first.Name+"   ·   "+Pair(first);
            return new Advice(current?Lang.T("Текущий профиль"):Lang.T("Рекомендация"),current?Lang.T("Можно остаться"):first.Name,reason,details,first);
        }
    }
}
