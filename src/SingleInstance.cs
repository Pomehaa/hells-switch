using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Orbit {
    // The existing mutex still owns the data store. A second launch can only ask to show the window.
    sealed class SingleInstance : IDisposable {
        static string Channel(bool demo){
            return @"Local\OrbitProfilesV1"+(demo?"Demo":"")+".ShowWindow";
        }
        readonly EventWaitHandle signal;
        RegisteredWaitHandle wait;
        volatile bool closed;

        internal SingleInstance(bool demo){
            signal=new EventWaitHandle(false,EventResetMode.AutoReset,Channel(demo));
        }
        internal void Listen(Shell shell){
            if(wait!=null)return;
            wait=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>{
                if(closed||shell.Dispatcher.HasShutdownStarted)return;
                shell.Dispatcher.BeginInvoke(new Action(delegate{
                    if(!closed&&!shell.Dispatcher.HasShutdownStarted)shell.ReopenFromTray();
                }));
            },null,Timeout.Infinite,false);
        }
        public void Dispose(){
            closed=true;
            if(wait!=null)wait.Unregister(null);
            signal.Dispose();
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);

        static IntPtr ExistingWindow(bool demo,out uint pid){
            using(var here=Process.GetCurrentProcess()){
                foreach(string suffix in demo?new[]{" · Demo"," · Демонстрация"}:new[]{" · Codex profiles"," · Профили Codex"})
                foreach(string product in new[]{Art.Product,"Hell\"S Switch","Orbit"}){
                    var hwnd=FindWindow(null,product+suffix);
                    if(hwnd==IntPtr.Zero)continue;
                    Windows.GetWindowThreadProcessId(hwnd,out pid);
                    if(pid==0||pid==here.Id)continue;
                    try{
                        using(var candidate=Process.GetProcessById((int)pid)){
                            if(candidate.SessionId!=here.SessionId || !IsSwitcherProcess(candidate.ProcessName))continue;
                            if(candidate.MainModule.FileVersionInfo.ProductName==product)return hwnd;
                        }
                    }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }
            }
            pid=0;return IntPtr.Zero;
        }
        // A second launch can encounter a pre-rename version that still owns the same store.
        internal static bool IsSwitcherProcess(string name){
            return String.Equals(name,"HellsSwitch",StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(name,"Orbit",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Reopen(bool demo){
            for(int i=0;i<20;i++){
                uint pid;
                var previous=ExistingWindow(demo,out pid);
                EventWaitHandle other;
                try{
                    if(EventWaitHandle.TryOpenExisting(Channel(demo),out other)){
                        using(other){
                            if(pid!=0)AllowSetForegroundWindow(pid);
                            return other.Set();
                        }
                    }
                }catch(UnauthorizedAccessException){}catch(WaitHandleCannotBeOpenedException){}
                // A hidden legacy WPF window needs its original tray menu to start rendering again.
                if(previous!=IntPtr.Zero){
                    return Windows.IsWindowVisible(previous)&&SetForegroundWindow(previous);
                }
                Thread.Sleep(60);
            }
            return false;
        }
    }

    sealed partial class Shell {
        internal void ReopenFromTray(){
            if(!IsEnabled){
                foreach(Window child in OwnedWindows)if(child.IsVisible){child.Activate();return;}
            }
            ShowMain();
        }
    }
}
