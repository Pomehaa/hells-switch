using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Orbit {
    // A close-window request can just hide the Codex window. Address the application instead.
    static class DesktopExit {
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        internal struct Identity {
            internal uint Pid;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Started;
            internal Identity(Process process){
                Pid=(uint)process.Id;
                long stamp=process.StartTime.ToUniversalTime().ToFileTimeUtc();
                Started=new System.Runtime.InteropServices.ComTypes.FILETIME {
                    dwLowDateTime=unchecked((int)stamp),dwHighDateTime=(int)(stamp>>32)
                };
            }
            internal bool Same(Identity other){
                return Pid==other.Pid && Started.dwLowDateTime==other.Started.dwLowDateTime &&
                       Started.dwHighDateTime==other.Started.dwHighDateTime;
            }
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        internal struct AppInfo {
            internal Identity Process;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] internal string AppName;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] internal string Service;
            internal uint Kind, Status, Session;
            internal int Restartable;
        }
        const string Manager="rstrtmgr.dll";
        [DllImport(Manager,CharSet=CharSet.Unicode,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmStartSession(out uint session,uint flags,[Out] StringBuilder key);
        [DllImport(Manager,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmRegisterResources(uint session,uint files,IntPtr paths,uint count,[In] Identity[] apps,uint services,IntPtr names);
        [DllImport(Manager,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmGetList(uint session,out uint needed,ref uint count,[In,Out] AppInfo[] apps,out uint reboot);
        [DllImport(Manager,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmShutdown(uint session,uint flags,IntPtr callback);
        [DllImport(Manager,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmCancelCurrentTask(uint session);
        [DllImport(Manager,ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int RmEndSession(uint session);

        internal static bool Matches(Identity requested,AppInfo listed,uint session){
            return requested.Same(listed.Process) && listed.Session==session &&
                (listed.Kind==1 || listed.Kind==2) && String.IsNullOrEmpty(listed.Service);
        }
        static bool Verified(Process process){
#if SWITCH_CHECKS
            // The test executable can only address its isolated windowed fixture.
            using(var self=Process.GetCurrentProcess())
                return process.Id!=self.Id && process.SessionId==self.SessionId &&
                    process.MainModule.FileName.Equals(SwitchChecks.FixturePath,StringComparison.OrdinalIgnoreCase);
#else
            return Windows.CanQuit(process);
#endif
        }
        internal static bool Request(Process process,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            var identity=new Identity(process);
            if(!Verified(process))return false;
            uint session;
            int resultCode=RmStartSession(out session,0,new StringBuilder(33));
            if(resultCode!=0)return false;
            try {
                // Register one PID and creation time, never paths, services or a process tree.
                if(RmRegisterResources(session,0,IntPtr.Zero,1,new[]{identity},0,IntPtr.Zero)!=0)return false;
                uint needed,count=1,reboot;
                var listed=new AppInfo[1];
                resultCode=RmGetList(session,out needed,ref count,listed,out reboot);
#if SWITCH_CHECKS
                Console.WriteLine("Fixture list result {0}, count {1}, reboot {2}, kind {3}, same {4}, session {5}",
                    resultCode,count,reboot,listed[0].Kind,identity.Same(listed[0].Process),listed[0].Session==process.SessionId);
#endif
                if(resultCode!=0 || reboot!=0 || count!=1 ||
                    !Matches(identity,listed[0],(uint)process.SessionId))return false;
                if(process.HasExited || !identity.Same(new Identity(process)) || !Verified(process))return false;
                using(cancel.Register(delegate{RmCancelCurrentTask(session);})){
                    cancel.ThrowIfCancellationRequested();
                    // Zero flags: respect shutdown refusal and never force termination.
                    int result=RmShutdown(session,0,IntPtr.Zero);
#if SWITCH_CHECKS
                    Console.WriteLine("Fixture shutdown result {0}",result);
#endif
                    cancel.ThrowIfCancellationRequested();
                    return result==0;
                }
            }finally{RmEndSession(session);}
        }
    }

    internal class DesktopSession {
        internal long LastWindowStart {get; private set;}
        protected virtual bool Open(){return Windows.Open();}
        protected virtual long WindowStart(){return Windows.DesktopWindowStart();}
        protected virtual bool CliOpen(){return Windows.CliOpen();}
        protected virtual bool RequestQuit(CancellationToken cancel){return Windows.RequestQuit(cancel);}
        protected virtual void Guard(){Windows.Guard();}
        protected virtual void Launch(){Windows.Launch();}
        protected virtual void Wait(int ms,CancellationToken cancel){cancel.WaitHandle.WaitOne(ms);}
        internal bool SameWindow(long start){return start>0 && WindowStart()==start;}
        internal string Finish(Store db,string original,Profile next,CancellationToken cancel,Action<string> progress,
            Action verifyAfterExit=null){
            bool wasOpen=Open(),closed=false;
            try{
                SwitchWait.UntilClosed(Open,CliOpen,RequestQuit,progress,ms=>Wait(ms,cancel),cancel);
                closed=true;
                cancel.ThrowIfCancellationRequested();
                // Fast mode moves only the network wait. A failure here still
                // follows the existing recovery path for the original desktop.
                if(verifyAfterExit!=null){
                    progress(SwitchWait.Checking);
                    verifyAfterExit();
                    cancel.ThrowIfCancellationRequested();
                }
                Guard();
                if(db.Sync(false)!=original)throw new Notice(Lang.T("Вход изменился во время проверки. Смена отменена."));
                cancel.ThrowIfCancellationRequested();
                db.Exchange(next,Guard,delegate{});
            }catch{
                if(!closed && !cancel.IsCancellationRequested){
                    Health.Record(next,Health.NotClosed);
                    try{db.Save();}catch{}
                }
                if(wasOpen)try{if(!Open())Launch();}
                catch{throw new Notice(Lang.T("Смена прервана. Не удалось снова открыть Codex. Запустите его через «Пуск»."));}
                throw;
            }
            try{
                progress(SwitchWait.Starting);
                Launch();
                long first=0;
                for(int elapsed=0;;){
                    long current=WindowStart();
                    if(current>0 && current==first){LastWindowStart=current;return Lang.T("Окно Codex открыто. Выбран профиль «")+next.Name+Lang.T("».");}
                    first=current;
                    if(elapsed>=15000)break;
                    int interval=elapsed<1000?150:250;
                    Wait(interval,CancellationToken.None);
                    elapsed+=interval;
                }
            }catch{}
            Health.Record(next,Health.NoWindow);
            try{db.Save();}catch{}
            LastWindowStart=0;
            return Lang.T("Вход изменён. Запуск не подтверждён. Откройте Codex через «Пуск».");
        }
    }

    // The guard is checked again by the store immediately before committing.
    static class SwitchWait {
        internal const string Tray="В трее нажмите правой кнопкой на Codex и выберите «Выйти». Смена продолжится автоматически.";
        internal const string Cli="Ожидаю завершения Codex CLI. Закройте отдельные сессии CLI после окончания работы.";
        internal const string Closing="Завершаю работу Codex…";
        internal const string Checking="Codex закрыт. Проверяю выбранный профиль…";
        internal const string Starting="Запускаю Codex с выбранным профилем…";
        internal const string Verifying="Проверяю вход, лимиты и каталог моделей…";
        internal static void UntilClosed(Func<bool> open,Func<bool> cli,Func<CancellationToken,bool> request,
            Action<string> progress,Action<int> wait,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            bool wasOpen=open();
            if(wasOpen)progress(Closing);
            bool accepted=wasOpen && request(cancel);
            int stable=0,required=wasOpen?4:2;
            string prompt="";
            var timeout=Stopwatch.StartNew();
            for(int elapsed=0;elapsed<90000 && timeout.ElapsedMilliseconds<90000;){
                cancel.ThrowIfCancellationRequested();
                bool running=open(), command=!running && cli();
                if(!running && !command){
                    // Confirm exit in consecutive samples. A respawn resets the count.
                    if(++stable>=required)return;
                }else {
                    // A client that started after the first probe also needs a full exit check.
                    stable=0;required=4;
                    string hint=running?Tray:Cli;
                    int delay=(running?accepted:wasOpen)?3000:0;
                    if(elapsed>=delay && hint!=prompt){progress(hint);prompt=hint;}
                }
                int interval=stable>0?50:elapsed<1000?75:150;
                wait(interval);
                elapsed+=interval;
            }
            cancel.ThrowIfCancellationRequested();
            throw new Notice(Lang.T("Codex не завершил работу за 90 секунд. Смена отменена, текущий профиль сохранён."));
        }
    }
}
