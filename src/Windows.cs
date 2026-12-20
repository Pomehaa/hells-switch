using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Orbit {
    static class Windows {
        internal const string AppID="OpenAI.Codex_2p2nqsd0c76g0!App";
        internal static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string Home(){
            var path=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrWhiteSpace(path))path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            if(!Path.IsPathRooted(path) || path.StartsWith(@"\\") || path.Length<4)throw new Notice(Lang.T("Требуется локальная папка Codex."));
            return Path.GetFullPath(path);
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        class FileInfoW {
            public uint Size=(uint)Marshal.SizeOf(typeof(FileInfoW));
            [MarshalAs(UnmanagedType.LPWStr)]public string Path;
            public IntPtr Handle=IntPtr.Zero, Known=IntPtr.Zero;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        class Trust {
            public uint Size=(uint)Marshal.SizeOf(typeof(Trust));
            public IntPtr Policy=IntPtr.Zero,Sip=IntPtr.Zero;
            public uint UI=2, Check=0, Choice=1;
            public IntPtr Info;
            public uint Action=0;
            public IntPtr Data=IntPtr.Zero,URL=IntPtr.Zero;
            public uint Flags=0x1000,Context=0;
            public IntPtr Signature=IntPtr.Zero;
        }
        [DllImport("wintrust.dll",ExactSpelling=true,PreserveSig=true)]
        static extern int WinVerifyTrust(IntPtr hwnd,[In]ref Guid action,[In,Out]Trust data);
        static bool Signed(string file){
            var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var f=new FileInfoW{Path=file};var d=new Trust {Info=Marshal.AllocHGlobal(Marshal.SizeOf(f))};
            Marshal.StructureToPtr(f,d.Info,false);
            try {
                if(WinVerifyTrust(new IntPtr(-1),ref action,d)!=0)return false;
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(file))){
                    var org=cert.GetNameInfo(X509NameType.SimpleName,false);
                    return org=="OpenAI OpCo, LLC" || org=="OpenAI, LLC" || org=="OpenAI, Inc.";
                }
            }finally{Marshal.DestroyStructure(d.Info,typeof(FileInfoW)); Marshal.FreeHGlobal(d.Info);}
        }
        public static string Cli(){
            string root=Path.Combine(Local,@"OpenAI\Codex\bin");
            if(Directory.Exists(root)){
                foreach(var dir in new DirectoryInfo(root).GetDirectories().OrderByDescending(d=>d.LastWriteTimeUtc)){
                    if((dir.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    var f=Path.Combine(dir.FullName,"codex.exe");
                    if(File.Exists(f)){Store.RejectLink(f);if(Signed(f))return f;}
                }
            }
            throw new Notice(Lang.T("Подписанный OpenAI файл codex.exe не найден. Откройте или обновите приложение Codex."));
        }

        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out Rect r,int size);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        internal static bool VisibleFrame(IntPtr h,out Rect r){
            // DWMWA_EXTENDED_FRAME_BOUNDS excludes the invisible resize margins.
            if(DwmGetWindowAttribute(h,9,out r,Marshal.SizeOf(typeof(Rect)))!=0 || r.R<=r.L || r.B<=r.T){
                if(!GetWindowRect(h,out r))return false;
            }
            if(IsZoomed(h)){
                var area=System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
                r.T=Math.Max(r.T,area.Top);r.L=Math.Max(r.L,area.Left);
                r.R=Math.Min(r.R,area.Right);r.B=Math.Min(r.B,area.Bottom);
            }
            return r.R>r.L && r.B>r.T;
        }
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h,IntPtr order,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr host,int id,uint mods,uint code);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr host,int id);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetApplicationUserModelId(IntPtr handle,ref uint length,StringBuilder id);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
        [StructLayout(LayoutKind.Sequential)] internal struct Rect {public int L,T,R,B;}
        public static bool Official(uint id){
            IntPtr h=OpenProcess(0x1000,false,id); if(h==IntPtr.Zero)return false;
            try {
                int n=1024;var image=new StringBuilder(n);
                if(!QueryFullProcessImageName(h,0,image,ref n))return false;
                string path=image.ToString();
                if(!IsDesktopPath(path))return false;
                uint size=512;var app=new StringBuilder((int)size);
                int result=GetApplicationUserModelId(h,ref size,app);
                return result!=0 || app.ToString().Equals(AppID,StringComparison.OrdinalIgnoreCase);
            }finally{CloseHandle(h);}
        }
        public static bool IsDesktopPath(string path) {
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
            return Regex.IsMatch(path,"^"+Regex.Escape(root)+@"\\OpenAI\.Codex_\d+\.\d+\.\d+\.\d+_x64__2p2nqsd0c76g0\\app\\(ChatGPT|Codex)\.exe$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
        public static bool Other(){
            foreach(var p in Process.GetProcesses()){
                using(p) {try{
                    string n=p.ProcessName;
                    if(n.StartsWith("Codex-Account-Switcher",StringComparison.OrdinalIgnoreCase) || n=="CodexProfileOverlay" || n=="CodexSwapAccount" || n=="Codex Account Switcher" || n=="SwitcherHost")return true;
                }catch(InvalidOperationException){}}
            }
            return false;
        }
        public static void CheckOther(){
            if(Other())throw new Notice(Lang.T("Завершите другой переключатель через его значок в трее. Одновременная работа с профилями заблокирована."));
        }
        static readonly int CurrentSession=Session();
        static int Session(){using(var p=Process.GetCurrentProcess())return p.SessionId;}

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder family);
        internal static bool CanQuit(Process process){
            if(process.HasExited || process.SessionId!=CurrentSession || !Official((uint)process.Id))return false;
            var handle=OpenProcess(0x1000,false,(uint)process.Id);
            if(handle==IntPtr.Zero)return false;
            try{
                uint size=256;var family=new StringBuilder((int)size);
                return GetPackageFamilyName(handle,ref size,family)==0 &&
                    family.ToString().Equals("OpenAI.Codex_2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase);
            }finally{CloseHandle(handle);}
        }
        static List<int> DesktopIds(){
            var ids=new List<int>();
            foreach(string name in new[]{"ChatGPT","Codex"}){
                foreach(var p in Process.GetProcessesByName(name)){
                    using(p)try{
                        if(p.SessionId==CurrentSession && Official((uint)p.Id))ids.Add(p.Id);
                    }catch(InvalidOperationException){}
                }
            }
            return ids;
        }
        public static bool Open(){return DesktopIds().Count>0;}
        delegate bool WindowVisitor(IntPtr hwnd,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder value,int length);
        static int WindowOwner(List<int> ids,bool visibleOnly=false){
            // A minimized Electron window can be hidden from Process.MainWindowHandle.
            var visible=new HashSet<int>();var hidden=new HashSet<int>();
            EnumWindows(delegate(IntPtr hwnd,IntPtr data){
                uint pid;GetWindowThreadProcessId(hwnd,out pid);
                if(!ids.Contains((int)pid))return true;
                var type=new StringBuilder(128);
                if(GetClassName(hwnd,type,type.Capacity)>0 && type.ToString()=="Chrome_WidgetWin_1")
                    (IsWindowVisible(hwnd)?visible:hidden).Add((int)pid);
                return true;
            },IntPtr.Zero);
            if(visibleOnly)return visible.Count==1?visible.Single():0;
            if(visible.Count==0 && hidden.Count==0){
                foreach(int id in ids){
                    try{using(var p=Process.GetProcessById(id))if(p.MainWindowHandle!=IntPtr.Zero)visible.Add(id);}
                    catch(ArgumentException){}
                    catch(InvalidOperationException){}
                }
            }
            var candidates=visible.Count>0?visible:hidden;
            return candidates.Count==1?candidates.Single():0;
        }
        internal static long DesktopWindowStart(){
            int id=WindowOwner(DesktopIds(),true);
            if(id==0)return 0;
            try{
                using(var owner=Process.GetProcessById(id)){
                    if(!CanQuit(owner))return 0;
                    return new DateTimeOffset(owner.StartTime).ToUnixTimeSeconds();
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            return 0;
        }
        public static bool RequestQuit(CancellationToken cancel){
            CheckOther();
            try{
                var id=WindowOwner(DesktopIds());
                if(id==0)return false;
                using(var process=Process.GetProcessById(id))return DesktopExit.Request(process,cancel);
            }catch(ArgumentException){return false;}
             catch(InvalidOperationException){return false;}
             catch(System.ComponentModel.Win32Exception){return false;}
             catch(DllNotFoundException){return false;}
             catch(EntryPointNotFoundException){return false;}
        }
        public static bool CliOpen(){
            bool running=false;
            foreach(var p in Process.GetProcessesByName("codex")){
                using(p)try{if(!p.HasExited && p.SessionId==CurrentSession)running=true;}
                catch(InvalidOperationException){}
            }
            return running;
        }
        public static void Guard(){
            CheckOther();
            if(Open())throw new Notice(Lang.T("Codex ещё запущен. Переключение остановлено."));
            if(CliOpen())throw new Notice(Lang.T("Остались процессы Codex CLI. Завершите их и повторите переключение."));
        }
        public static void Launch(){
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),@"shell:AppsFolder\"+AppID){UseShellExecute=false});
        }
        public static void Startup(bool enable) {
            using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
                if(enable)key.SetValue("OrbitCodexProfiles","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --tray",RegistryValueKind.String);
                else key.DeleteValue("OrbitCodexProfiles",false);
            }
        }
    }
}
