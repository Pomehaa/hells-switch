using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace Orbit {
    /// <summary>Last confirmed values are for display only. Never infer usage from a reset timer.</summary>
    public sealed class LimitReading {
        public int Remaining=-1;
        public long Reset, Observed;
        public LimitReading(){}
        internal LimitReading(int value,long reset,long observed){Remaining=value;Reset=reset;Observed=observed;}
        public bool Known(){return Remaining>=0 && Remaining<=100 && Observed>0;}
    }

    /// <summary>One read per turn. Eligibility depends on the last successful observation, not on UI redraws.</summary>
    sealed class UsageUpdates {
        sealed class Attempt {
            internal long Until;
            internal int Failures;
        }
        readonly Dictionary<string,Attempt> cooldown=new Dictionary<string,Attempt>();
        long pausedUntil;
        internal static int Minutes(int requested){
            return requested==2||requested==10||requested==15?requested:5;
        }
        internal void Forget(string id){cooldown.Remove(id);}
        internal static bool NeedsSignIn(Profile p){
            return Health.RequiresLogin(p.Error) || p.Error==Health.WrongWorkspace;
        }
        internal static long DueAt(Profile p,int minutes,long now){
            if(NeedsSignIn(p))return long.MaxValue;
            // Respect the last rejection even if the app was just restarted.
            if(p.DiagnosticAt>0 && p.DiagnosticAt<=now){
                if(p.Error==Health.Challenge)return p.DiagnosticAt+60;
                if(p.Error==Health.Denied || p.Error==Health.Throttled)return p.DiagnosticAt+900;
            }
            if(p.Checked<=0 || p.Checked>now+60 || p.Error!="" || p.Score()<0)return 0;
            long due=p.Checked+60L*Minutes(minutes);
            // Give the service time to publish a reset. Old reset timestamps must not trigger a retry loop.
            if(p.FiveAt>p.Checked)due=Math.Min(due,p.FiveAt+5);
            if(p.WeekAt>p.Checked)due=Math.Min(due,p.WeekAt+5);
            return due;
        }
        internal Profile Next(State state,long now,bool conflict){
            if(!state.Options.AutoPoll || conflict || now<pausedUntil)return null;
            var profiles=state.Profiles;
            if(cooldown.Count>profiles.Count){
                var ids=new HashSet<string>(profiles.Select(p=>p.Id));
                foreach(var id in cooldown.Keys.Where(id=>!ids.Contains(id)).ToArray())cooldown.Remove(id);
            }
            return profiles.Where(p=>{
                Attempt a;
                return (!cooldown.TryGetValue(p.Id,out a)||now>=a.Until) &&
                       DueAt(p,state.Options.Poll,now)<=now;
            }).OrderByDescending(p=>p.Id==state.Active).ThenBy(p=>p.Checked).FirstOrDefault();
        }
        internal void Completed(Profile p,long now,bool success){
            if(success){cooldown.Remove(p.Id);return;}
            Attempt last;
            if(!cooldown.TryGetValue(p.Id,out last))cooldown[p.Id]=last=new Attempt();
            last.Failures=Math.Min(last.Failures+1,5);
            int minimum=p.Error==Health.Throttled||p.Error==Health.Denied?900:60;
            last.Until=now+Math.Max(minimum,Math.Min(900,60*(1<<(last.Failures-1))));
        }
        internal void Pause(long now,int minutes){pausedUntil=now+60L*Minutes(minutes);}
        internal void Resume(){pausedUntil=0;}
        static bool ShowsSavedValue(Profile p){
            bool fresh=p.Fresh();
            return ((!fresh || p.Five<0) && p.Reading(true).Known()) ||
                   ((!fresh || p.Week<0) && p.Reading(false).Known());
        }
        internal string Refresh(State state,Profile one,bool quiet,CancellationToken cancel,Action<Profile> read){
            var list=one==null?state.Profiles.ToArray():new[]{one};
            int ok=0;
            string last="";
            foreach(var p in list){
                cancel.ThrowIfCancellationRequested();
                bool refreshed=false;
                try{
                    read(p);
                    refreshed=p.Fresh();
                    if(refreshed)ok++;
                    else{
                        // Deliberately quiet stale rows have no status text. They are
                        // still failed refreshes and must not erase a preceding error.
                        string detail=ProfileDisplay.Status(p);
                        if(detail!="")last=detail;
                    }
                }
                catch(Notice e){if(!String.IsNullOrEmpty(e.Message))last=e.Message;}
                finally{if(!cancel.IsCancellationRequested)Completed(p,J.Now,refreshed);}
            }
            cancel.ThrowIfCancellationRequested();
            if(!quiet && ok!=list.Length){
                if(last=="")last=Lang.T("Нет свежих данных");
                return Lang.T("Обновлено ")+ok+Lang.T(" из ")+list.Length+". "+last;
            }
            if(quiet && last!="")return one!=null && ProfileDisplay.Status(one)!=""?ProfileDisplay.Status(one):last;
            int saved=state.Profiles.Count(ShowsSavedValue);
            if(saved>0)return String.Format(Lang.T("У {0} из {1} профилей показаны сохранённые значения."),saved,state.Profiles.Count);
            if(ok!=list.Length)return Lang.T("Нет свежих данных");
            return Lang.T("Лимиты обновлены  ·  ")+DateTime.Now.ToString("HH:mm");
        }
    }
}
