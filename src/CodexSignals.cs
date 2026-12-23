using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Orbit {
    // Chat activity and account verification are independent. None of these
    // events may sign a user out, update quota, or mark a profile verified.
    enum ChatStage { None, Waiting, Delayed, Streaming, Quiet, Reported, Unknown, Failed }
    sealed class ChatEvent {
        internal const int RecentSeconds=300, WaitSeconds=90;
        internal long At;
        internal ChatStage Stage;
        internal string Error="",Model="",Effort="";
        internal ChatStage State(long now){
            if(At<=0 || At>now || now-At>RecentSeconds)return ChatStage.None;
            if(Stage==ChatStage.Waiting && now-At>=WaitSeconds)return ChatStage.Delayed;
            if(Stage==ChatStage.Streaming && now-At>=WaitSeconds)return ChatStage.Quiet;
            return Stage;
        }
    }

    // These local events have no reliable account key. Keep them out of profiles.
    sealed partial class CodexSignals {
        internal readonly List<HealthEvent> Errors=new List<HealthEvent>();
        internal bool Available;
        internal long WindowAt, Observed;
        internal int Before=-1, After=-1;
        internal string Model="";
        internal readonly List<ChatEvent> Chats=new List<ChatEvent>();
        internal long ReportBeforeCheck,ComparedAt,LoginBoundary;
        internal bool StillFull(Profile p,long now){
            return Available && WindowAt>0 && p!=null && p.Fresh() && p.VerifiedForSwitch &&
                p.Five==100 && !p.Blocked && p.FiveAt>now && ComparedAt==p.Checked &&
                p.FullFiveSince>=Math.Max(WindowAt,LoginBoundary) &&
                ReportBeforeCheck>p.FullFiveSince && ReportBeforeCheck<p.Checked &&
                p.Checked<=now && now-p.Checked<=ChatEvent.RecentSeconds;
        }
        internal ChatEvent Latest(long now){
            return Chats.Find(e=>e.State(now)!=ChatStage.None);
        }
        internal ChatEvent Warning(long now){
            return Chats.Find(e=>e.State(now)==ChatStage.Failed) ??
                   Chats.Find(e=>e.State(now)==ChatStage.Delayed || e.State(now)==ChatStage.Quiet);
        }
        internal static string Category(string value){
            switch(value){
                case "audio":return Health.AudioFailure;
                case "401":return Health.Challenge;
                case "403":return Health.Denied;
                case "429":return "Слишком частые запросы (429)";
                case "limit":return Health.LimitFailure;
                case "model":return Health.ModelFailure;
                case "history":return Health.HistoryFailure;
                default:return Health.OtherFailure;
            }
        }
        // The only strings projected to .NET are bounded model names and fixed codes.
        const string Slug=@"CASE WHEN instr(feedback_log_body,' model=gpt-')>0
            AND (instr(feedback_log_body,'Turn error:')=0 OR
                 instr(feedback_log_body,' model=gpt-')<instr(feedback_log_body,'Turn error:')) THEN
            substr(feedback_log_body,instr(feedback_log_body,' model=gpt-')+7,46) ELSE '' END";
        // Desktop spans may qualify this key (e.g. model.reasoning_effort).
        const string Effort=@"CASE WHEN instr(feedback_log_body,'reasoning_effort=')>0
            AND (instr(feedback_log_body,'reasoning_effort=')=1 OR
                 substr(feedback_log_body,instr(feedback_log_body,'reasoning_effort=')-1,1) IN (' ','.','{'))
            AND (instr(feedback_log_body,'Turn error:')=0 OR
                 instr(feedback_log_body,'reasoning_effort=')<instr(feedback_log_body,'Turn error:')) THEN
            substr(feedback_log_body,instr(feedback_log_body,'reasoning_effort=')+17,11) ELSE '' END";
        internal static string EffortOf(string value){
            return Regex.Match(value??"",@"\A(?:none|minimal|low|medium|high|xhigh|max|persistent)(?=[\s},:]|$)").Value;
        }
        internal static string SlugOf(string value){
            return Health.Model(Regex.Match(value??"",@"\Agpt-[0-9][a-z0-9.\-]{0,40}(?=[\s},:]|$)").Value);
        }
        const string Count=@"CASE WHEN instr(feedback_log_body,' input_items=')>0 THEN
             CAST(substr(feedback_log_body,instr(feedback_log_body,' input_items=')+13,10) AS INTEGER) ELSE -1 END";
        const string ErrorCode=@"CASE
            WHEN msg LIKE '%audio input is not supported%' THEN 'audio'
            WHEN msg LIKE '%403 forbidden%' OR msg LIKE '%""status"":403%' THEN '403'
            WHEN msg LIKE '%401 unauthorized%' OR msg LIKE '%""status"":401%' THEN '401'
            WHEN msg LIKE '%usage limit%' OR msg LIKE '%usage_limit_reached%' THEN 'limit'
            WHEN msg LIKE '%429 too many%' OR msg LIKE '%""status"":429%' THEN '429'
            WHEN msg LIKE '%model_not_found%' OR msg LIKE '%model_unavailable%' THEN 'model'
            WHEN msg LIKE '%failed to load history%' OR msg LIKE '%failed to resume%' THEN 'history'
            ELSE 'other' END";
        const string HasStats=@"instr(feedback_log_body,'total_usage_tokens=')>0 AND
            CAST(substr(feedback_log_body,instr(feedback_log_body,'total_usage_tokens=')+19,20) AS INTEGER)>0";
        // The token counter can drop during compaction. Its presence is evidence
        // of a model step, never a measurement of billed usage or a quota delta.
        // Keep thread/process identifiers in SQLite and export only fixed codes.
        static void ReadActivity(IntPtr db,CodexSignals result,string from,string until){
            Query(db,@"WITH events AS (
                SELECT ts,ts_nanos,thread_id,process_uuid,
                  CASE WHEN target='codex_core::session::turn' THEN "+Slug+@" ELSE '' END AS model,
                  CASE WHEN target='codex_core::session::turn' THEN "+Effort+@" ELSE '' END AS effort,
                  CASE
                    WHEN target='codex_core::session::turn' THEN
                      CASE WHEN instr(feedback_log_body,'Turn error:')>0 THEN 'failed'
                           WHEN "+HasStats+@" THEN 'reported'
                           ELSE 'unknown' END
                    WHEN target='codex_core::stream_events_utils' THEN 'stream'
                    WHEN target='codex_core::session::handlers' AND instr(feedback_log_body,'op=TurnInput')=0 THEN 'stop'
                    ELSE 'wait' END AS step,
                  CASE WHEN target='codex_core::session::turn' AND instr(feedback_log_body,'Turn error:')>0
                    THEN substr(feedback_log_body,instr(feedback_log_body,'Turn error:'),512) ELSE '' END AS msg
                FROM logs
                WHERE ts BETWEEN "+from+" AND "+until+@"
                  AND thread_id<>'' AND process_uuid<>''
                  AND (target IN ('codex_core::session::turn','codex_core::history_item_count','codex_core::stream_events_utils')
                       OR (target='codex_core::session::handlers' AND
                          (instr(feedback_log_body,'op=TurnInput')>0 OR instr(feedback_log_body,'op=Shutdown')>0
                           OR instr(feedback_log_body,'op=Interrupt')>0)))
              ), ranked AS (
                SELECT ts,ts_nanos,step,msg,model,effort,ROW_NUMBER() OVER (
                  PARTITION BY process_uuid,thread_id ORDER BY ts DESC,ts_nanos DESC,
                  CASE step WHEN 'failed' THEN 0 WHEN 'stop' THEN 1 WHEN 'wait' THEN 2 ELSE 3 END
                ) AS latest FROM events
              )
              SELECT ts,step,CASE WHEN step='failed' THEN "+ErrorCode+@" ELSE '' END,model,effort
              FROM ranked WHERE latest=1 AND step<>'stop'
              ORDER BY ts DESC,ts_nanos DESC LIMIT 64",s=>{
                var e=new ChatEvent{At=sqlite3_column_int64(s,0),Model=SlugOf(Column(s,3)),Effort=EffortOf(Column(s,4))};
                switch(Column(s,1)){
                    case "failed":e.Stage=ChatStage.Failed;e.Error=Category(Column(s,2));break;
                    case "reported":e.Stage=ChatStage.Reported;break;
                    case "stream":e.Stage=ChatStage.Streaming;break;
                    case "wait":e.Stage=ChatStage.Waiting;break;
                    default:e.Stage=ChatStage.Unknown;break;
                }
                result.Chats.Add(e);
            });
        }
        internal static CodexSignals Read(string home,long start,bool full,long changedAt=0,long fullCheckAt=0){
            var result=new CodexSignals{WindowAt=start,LoginBoundary=changedAt};
            var db=IntPtr.Zero;
            try{
                string path=Path.Combine(home,"logs_2.sqlite");
                if(!File.Exists(path))return result;
                Store.RejectLink(home);
                foreach(string suffix in new[]{"","-wal","-shm","-journal"})Store.RejectLink(path+suffix);
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)return result;
                long now=J.Now;
                // Seconds on either side of a login can be indistinguishable.
                // Reject the boundary second rather than reuse another user's event.
                long boundary=Math.Max(start,changedAt);
                string since=(Math.Max(0,boundary)+1).ToString(CultureInfo.InvariantCulture);
                string recent=Math.Max(boundary+1,now-ChatEvent.RecentSeconds).ToString(CultureInfo.InvariantCulture);
                string cutoff=(now-86400).ToString(CultureInfo.InvariantCulture);
                string until=now.ToString(CultureInfo.InvariantCulture);
                if(start>0){
                    // Compare the same conversation across the startup boundary.
                    // Counts are observations, never a claim of complete restoration.
                    Query(db,@"SELECT ts,"+Slug+","+Count+@",COALESCE((
                          SELECT "+Count+@" FROM logs old
                          WHERE old.thread_id=cur.thread_id AND old.ts<"+start.ToString(CultureInfo.InvariantCulture)+@"
                          AND old.target='codex_core::history_item_count'
                          ORDER BY old.ts DESC,old.ts_nanos DESC LIMIT 1),-1)
                        FROM logs cur WHERE ts BETWEEN "+(full?since:recent)+" AND "+until+@"
                          AND target='codex_core::history_item_count' AND thread_id IS NOT NULL
                        ORDER BY ts DESC,ts_nanos DESC LIMIT 1",s=>{
                        result.Observed=sqlite3_column_int64(s,0);
                        result.Model=SlugOf(Column(s,1));
                        result.After=(int)sqlite3_column_int64(s,2);
                        result.Before=(int)sqlite3_column_int64(s,3);
                    });
                }
                if(full)Query(db,@"SELECT ts,model,"+ErrorCode+@",effort
                    FROM (SELECT ts,ts_nanos,"+Slug+@" AS model,"+Effort+@" AS effort,
                         substr(feedback_log_body,instr(feedback_log_body,'Turn error:'),512) AS msg
                         FROM logs WHERE ts BETWEEN "+cutoff+" AND "+until+@"
                         AND target='codex_core::session::turn' AND instr(feedback_log_body,'Turn error:')>0)
                    ORDER BY ts DESC,ts_nanos DESC LIMIT 16",s=>{
                    result.Errors.Add(new HealthEvent{At=sqlite3_column_int64(s,0),Model=SlugOf(Column(s,1)),
                        Kind=Category(Column(s,2)),Effort=EffortOf(Column(s,3))});
                });
                if(start>0 && boundary<now)ReadActivity(db,result,recent,until);
                // A poll can be 15 minutes apart. Find a completed step strictly
                // between readings even while a later request is streaming.
                if(start>0 && fullCheckAt>boundary && fullCheckAt<=now && now-fullCheckAt<=ChatEvent.RecentSeconds){
                    result.ComparedAt=fullCheckAt;
                    string from=Math.Max(boundary+1,fullCheckAt-Health.ValidFor).ToString(CultureInfo.InvariantCulture);
                    string before=(fullCheckAt-1).ToString(CultureInfo.InvariantCulture);
                    Query(db,@"SELECT ts FROM logs WHERE ts BETWEEN "+from+" AND "+before+@"
                        AND target='codex_core::session::turn' AND thread_id<>'' AND process_uuid<>''
                        AND instr(feedback_log_body,'Turn error:')=0 AND "+HasStats+@"
                        ORDER BY ts DESC,ts_nanos DESC LIMIT 1",s=>result.ReportBeforeCheck=sqlite3_column_int64(s,0));
                }
                result.Available=true;
            }catch(Exception){return new CodexSignals{WindowAt=start};}
            finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
            return result;
        }
        static void Query(IntPtr db,string sql,Action<IntPtr> accept){
            IntPtr statement=IntPtr.Zero;
            try{
                if(sqlite3_prepare16_v2(db,sql,-1,out statement,IntPtr.Zero)!=0)throw new IOException();
                int rc;
                while((rc=sqlite3_step(statement))==100)accept(statement);
                if(rc!=101)throw new IOException();
            }finally{if(statement!=IntPtr.Zero)sqlite3_finalize(statement);}
        }
        static string Column(IntPtr s,int c){return Marshal.PtrToStringUni(sqlite3_column_text16(s,c))??"";}
        const string Sqlite="winsqlite3.dll";
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_step(IntPtr statement);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr sqlite3_column_text16(IntPtr statement,int index);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern long sqlite3_column_int64(IntPtr statement,int index);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_close(IntPtr db);
    }
}
