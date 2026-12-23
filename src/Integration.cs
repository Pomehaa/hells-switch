using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Orbit {
    sealed partial class Shell {
        Forms.NotifyIcon tray;
        Drawing.Icon currentIcon;
        Window overlay;
        LoginPanel loginPanel;
        bool panelDirty=true;
        double wideWidth,panelWidth;
        const int TitleBarHeight=36,PanelHeight=32,PanelButtonHeight=26;
        ContextMenu profileMenu;
        IntPtr host,oh,anchor;
        delegate bool FindPanelTarget(out Windows.Rect bounds,out double dpi);
        FindPanelTarget panelTarget;
        DispatcherTimer clock;
        readonly UsageUpdates usageUpdates=new UsageUpdates();
        bool syncOnReturn;
        bool polling;
        void DeferUsageRead(){
            var until=DateTime.UtcNow.AddSeconds(3);
            if(nextCheck<until)nextCheck=until;
        }
        DateTime nextCheck=DateTime.UtcNow.AddSeconds(4),nextDraw=DateTime.UtcNow.AddMinutes(1),nextDetect=DateTime.UtcNow;
        bool compact,dragging;
        int holdX,baseX;
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [StructLayout(LayoutKind.Sequential)] struct NativePoint{public int X,Y;}
        void Setup(){
            Theme();
            if(db.Demo)return;
            panelTarget=FindCodexWindow;
            Activated+=delegate{syncOnReturn=true;nextSignal=DateTime.UtcNow;};
            // Create the handle for hotkeys and tray actions without showing the main window.
            host=new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(host).AddHook(NotifyKey);
            tray=new Forms.NotifyIcon();tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left)ShowMain();};
            Keys();
            clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(320)};
            clock.Tick+=delegate{try{Tick();}catch(Exception){if(overlay!=null)overlay.Hide();}};
            clock.Start();
        }
        void ShowMain(){
            if(exit || Dispatcher.HasShutdownStarted)return;
            if(!IsVisible)Show();
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            // A launcher can override the first native ShowWindow call with SW_HIDE.
            if(host!=IntPtr.Zero && !Windows.IsWindowVisible(host)){Hide();Show();}
            Activate();
            ScheduleHeight();
            InvalidateVisual();
        }
        void Keys(){
            if(db.Demo || host==IntPtr.Zero)return;
            for(int i=0;i<10;i++)Windows.UnregisterHotKey(host,9200+i);
            conflicts="";
            if(!O.Hotkeys || other)return;
            uint mods=(uint)(O.Keys=="Ctrl + Alt"?3:O.Keys=="Ctrl + Shift"?6:5);
            for(int i=0;i<10;i++)if(!Windows.RegisterHotKey(host,9200+i,mods|0x4000,i==0?0x43u:0x30u+(uint)i))conflicts+=" "+(i==0?"C":i.ToString());
            if(conflicts!="")conflicts=Lang.T("Уже заняты клавиши ")+O.Keys+" +"+conflicts;
        }
        IntPtr NotifyKey(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(message!=0x312)return IntPtr.Zero;
            int id=wp.ToInt32()-9200;
            if(id<0||id>9)return IntPtr.Zero;
            handled=true;
            if((!busy || polling) && IsEnabled)Dispatcher.BeginInvoke(new Action(()=>RunSafe(delegate{
                if(id==0)ChangeSettings(()=>O.Overlay=!O.Overlay);
                else if(id<=S.Profiles.Count)Switch(S.Profiles[id-1]);
                else Balloon(Lang.T("Для этой клавиши пока нет профиля."));
            })));
            return IntPtr.Zero;
        }
        void Balloon(string text){
            if(tray==null || String.IsNullOrEmpty(text))return;
            if(text==lastBalloon && J.Now-lastBalloonAt<120)return;
            lastBalloon=text;lastBalloonAt=J.Now;
            tray.ShowBalloonTip(4500,Art.Product,text,Forms.ToolTipIcon.Info);
        }
        string lastBalloon="";
        long lastBalloonAt;
        void Notices(){
            if(!O.Notify || tray==null)return;
            bool changed=false;
            foreach(var p in S.Profiles){
                if(p.Fresh()){
                    bool low=p.Score()<O.Low;
                    if(low && !p.Warned)Balloon(p.Name+Lang.T("  ·  Осталось ")+Pct(p.Score())+Lang.T(" лимита."));
                    if(p.Warned!=low){p.Warned=low;changed=true;}
                }
                DateTime until;
                if(!p.DateWarned && DateTime.TryParseExact(p.Expiry(),"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out until) &&
                    until>=DateTime.Today && until<=DateTime.Today.AddDays(3)){
                    Balloon(p.Name+Lang.T("  ·  Дата подписки ")+Lang.Expiry(p.Expiry())+Lang.T(". Проверьте продление."));
                    p.DateWarned=true;changed=true;
                }
            }
            if(changed)db.Save();
        }
        public static Drawing.Icon MakeIcon(string text,string color,int size){
            using(var bmp=new Drawing.Bitmap(size,size))
            using(var g=Drawing.Graphics.FromImage(bmp))
            using(var paint=new Drawing.SolidBrush(Drawing.ColorTranslator.FromHtml(color)))
            using(var pen=new Drawing.Pen(paint,size*.067f)){
                g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;g.Clear(Drawing.Color.Transparent);
                using(var fill=new Drawing.SolidBrush(Drawing.Color.FromArgb(22,26,32)))g.FillEllipse(fill,0,0,size-1,size-1);
                if(text==""){
                    g.TranslateTransform(size*.5f,size*.5f);g.RotateTransform(-40);
                    g.DrawEllipse(pen,-size*.42f,-size*.235f,size*.84f,size*.47f);
                    g.FillEllipse(paint,-size*.118f,-size*.118f,size*.236f,size*.236f);
                    g.FillEllipse(paint,size*.31f,-size*.09f,size*.18f,size*.18f);
                } else {
                    using(var f=new Drawing.Font("Segoe UI",size*(text.Length==3?.41f:.53f),Drawing.FontStyle.Bold,Drawing.GraphicsUnit.Pixel))
                    using(var format=new Drawing.StringFormat{Alignment=Drawing.StringAlignment.Center,LineAlignment=Drawing.StringAlignment.Center})
                        g.DrawString(text,f,paint,new Drawing.RectangleF(0,0,size,size),format);
                }
                var h=bmp.GetHicon();
                try {using(var icon=Drawing.Icon.FromHandle(h))return (Drawing.Icon)icon.Clone();}
                finally{DestroyIcon(h);}
            }
        }
        void Item(Forms.ContextMenuStrip menu,string name,Action a,bool enable=true){
            var i=menu.Items.Add(name.Replace("&","&&"));
            i.Enabled=enable;
            i.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>RunSafe(a)));};
        }
        void UpdateExtras(){
            if(db.Demo)return;
            RefreshPanel();
            if(tray==null)return;
            var menu=new Forms.ContextMenuStrip {ShowImageMargin=false,Font=new Drawing.Font("Segoe UI",10)};
            Item(menu,Lang.T("Открыть ")+Art.Product,ShowMain);
            if(!busy){
                var p=S.Find(S.Active);
                int number=p==null||!p.Fresh()||O.Tray==3?-1:O.Tray==1?p.Five:O.Tray==2?p.Week:p.Score();
                var ico=number<0?Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location):null;
                if(ico==null)ico=MakeIcon(number<0?"":number.ToString(),number<0?"#9CECC5":number<O.Low?"#FF969B":number<O.High?"#FFD085":"#9CECC5",64);
                tray.Icon=ico;if(currentIcon!=null)currentIcon.Dispose();currentIcon=ico;
                string tooltip=Art.Product+" · "+(p==null?Lang.T("Профили Codex"):p.Name+Lang.T("  |  5 ч ")+ProfileDisplay.ReadingText(p,true)+Lang.T("  ·  7 д ")+ProfileDisplay.ReadingText(p,false));
                tray.Text=tooltip.Substring(0,Math.Min(63,tooltip.Length));tray.Visible=true;
                menu.Items.Add(new Forms.ToolStripSeparator());
                var best=S.Best();
                foreach(var item in ProfileDisplay.Ordered(S)){
                    Item(menu,item.Name+"     "+ProfileDisplay.ShortUsage(item)+(item==p?Lang.T("   ·   Активен"):item==best?Lang.T("   ·   Рекомендован"):""),()=>Switch(item),item!=p&&!other);
                }
                menu.Items.Add(new Forms.ToolStripSeparator());
                if(!other && !NeedsSide)Item(menu,Lang.T("Добавить профиль"),()=>{ShowMain();NewLogin();});
                if(!other && S.Profiles.Count>0)Item(menu,Lang.T("Обновить лимиты"),()=>RefreshAll(false));
                Item(menu,O.Overlay?Lang.T("Скрыть панель"):Lang.T("Показать панель"),()=>ChangeSettings(()=>O.Overlay=!O.Overlay));
                Item(menu,Lang.T("Оформление"),()=>{ShowMain();Go(1);});
                Item(menu,Lang.T("Открыть Codex"),Windows.Launch);
                menu.Items.Add(new Forms.ToolStripSeparator());
            }
            Item(menu,busy?Lang.T("Отменить операцию"):Lang.T("Выйти"),()=>{if(busy){pending.Cancel();return;}exit=true;Close();});
            var old=tray.ContextMenuStrip;tray.ContextMenuStrip=menu;if(old!=null)old.Dispose();
        }
        void Tick(){
            // A native restore can expose the HWND while WPF still considers it hidden.
            if(!exit && !IsVisible && host!=IntPtr.Zero && Windows.IsWindowVisible(host))ShowMain();
            if(!IsEnabled||pathDialogOpen||dragging||sortMenu!=null)return;
            // Login owns the store. Only position the pre-rendered controls while it runs.
            if(busy){
                if(loginPanel!=null || polling)Track();
                return;
            }
            var now=DateTime.UtcNow;
            if(now>=nextDetect){
                nextDetect=now.AddSeconds(4);
                bool run=Windows.Other();
                if(run!=other){other=run;Keys();if(!run&&S.Profiles.Count>0)RunSafe(delegate{db.Recover();db.Sync(false);db.Save();});Draw();}
            }
            if(syncOnReturn && !other && Mouse.Captured==null){
                syncOnReturn=false;
                if(S.Profiles.Count>0 && S.PendingNew==""){
                    RunSafe(delegate{
                        bool changed;
                        db.Sync(false,out changed);
                        if(changed){
                            ObserveStartup();
                            db.Save();
                            if(S.Active!="")usageUpdates.Forget(S.Active);
                            nextCheck=DateTime.UtcNow;
                            Draw();
                        }
                    });
                }
            }
            ObserveTick(now);
            if(now>=nextCheck && O.AutoPoll && !other && S.Profiles.Count>0 && Mouse.Captured==null){
                nextCheck=now.AddSeconds(3);
                var due=usageUpdates.Next(S,J.Now,other);
                if(due!=null){RefreshAll(true,due);return;}
            }
            if(now>=nextDraw){nextDraw=now.AddMinutes(1);if(Page==0 && !NeedsSide){scroll=view.VerticalOffset;Draw();}else UpdateExtras();}
            Track();
        }
        // Build both layouts on the UI thread *before* Add starts modifying the list.
        // Switching between them during login never reads a partially saved profile.
        sealed class LoginPanel {
            internal readonly Border Wide,List;
            readonly TextBlock wideText,listText;
            internal LoginPanel(Shell shell){
                wideText=shell.Text("",12.5,shell.PrintAccent,true);
                listText=shell.Text("",12.5,shell.PrintAccent,true);
                SetMessage(Lang.T("Вход в браузере…"),Lang.T("Откройте свитчер, чтобы отменить вход."));
                Wide=shell.PanelView(false,false,wideText);
                List=shell.PanelView(true,false,listText);
            }
            internal void SetMessage(string label,string hint){
                wideText.Text=listText.Text=label;
                wideText.ToolTip=listText.ToolTip=hint;
            }
        }
        void LoginReceived(System.Threading.CancellationToken token){
            if(pending==null || token!=pending.Token || token.IsCancellationRequested)return;
            status=Lang.T("Профиль сохранён. Проверяю лимиты…");
            if(footerText!=null){footerText.Text=status;footerText.ToolTip=status;}
            if(loginPanel!=null){
                loginPanel.SetMessage(Lang.T("Проверка лимитов…"),status);
                wideWidth=0;panelDirty=true;
            }
        }
        bool PanelAllowed(){
            return O.Overlay && !other && (loginPanel!=null ||
                ((!busy || polling) && S.Profiles.Any(p=>!ProfileDisplay.WeeklyExhausted(p))));
        }
        void RefreshPanel(){
            panelDirty=true;wideWidth=0;
            // The picker belongs to the old layout and holds its old profile snapshot.
            if(profileMenu!=null)profileMenu.IsOpen=false;
            if(overlay==null)return;
            if(!PanelAllowed()){overlay.Hide();overlay.Content=null;return;}
            if(overlay.IsVisible && !dragging)Track();
        }
        void Track(){
            if(dragging)return;
            Windows.Rect bounds;
            double dpi;
            if(!PanelAllowed() || panelTarget==null || !panelTarget(out bounds,out dpi)){
                if(overlay!=null)overlay.Hide();
                return;
            }
            PlacePanel(bounds,dpi);
        }
        bool FindCodexWindow(out Windows.Rect bounds,out double dpi){
            bounds=new Windows.Rect();dpi=1;
            var fg=Windows.GetForegroundWindow();
            if(oh!=IntPtr.Zero && fg==oh)fg=anchor;
            uint pid;
            Windows.GetWindowThreadProcessId(fg,out pid);
            if(fg==IntPtr.Zero || !Windows.IsWindowVisible(fg) || Windows.IsIconic(fg) || !Windows.Official(pid) || !Windows.VisibleFrame(fg,out bounds))return false;
            anchor=fg;
            dpi=Math.Max(1,Windows.GetDpiForWindow(fg)/96.0);
            return true;
        }
        // All sizes here are logical units until converted to screen pixels.
        // Keep the side buttons free and ignore legacy vertical drag offsets.
        internal static Windows.Rect PanelSlot(Windows.Rect rect,double dpi){
            return new Windows.Rect{
                L=rect.L+(int)Math.Ceiling(128*dpi),R=rect.R-(int)Math.Ceiling(150*dpi),
                T=rect.T,B=Math.Min(rect.B,rect.T+(int)Math.Round(TitleBarHeight*dpi))};
        }
        internal static Windows.Rect AlignPanel(Windows.Rect slot,int width,int height,int position,int offsetX){
            long start=position==0?slot.L:position==1?slot.L+(slot.R-slot.L-width)/2:slot.R-width;
            int x=(int)Math.Max(slot.L,Math.Min(start+offsetX,slot.R-width));
            int y=slot.T+(slot.B-slot.T-height)/2;
            return new Windows.Rect{L=x,R=x+width,T=y,B=y+height};
        }
        void PlacePanel(Windows.Rect rect,double dpi){
            var slot=PanelSlot(rect,dpi);
            double available=(slot.R-slot.L)/dpi;
            if(available<64 || slot.B-slot.T<Math.Ceiling(PanelHeight*dpi)){
                if(overlay!=null)overlay.Hide();
                return;
            }
            // Auto leaves extra room to grab the title bar. Measure actual labels
            // before showing the window so a list never flashes as a long row.
            double limit=available-(O.Mode==0?48:0);
            bool small=O.Mode==2 || (wideWidth>0 && wideWidth>limit);
            if(overlay==null || panelDirty || compact!=small)MakePanel(small);
            if(!small && wideWidth>limit)MakePanel(true);
            var frame=(Border)overlay.Content;
            double fit=Math.Min(1,available/panelWidth);
            if(frame.LayoutTransform.Value.M11!=fit)
                frame.LayoutTransform=fit==1?Transform.Identity:new ScaleTransform(fit,fit);
            if(!overlay.IsVisible)overlay.Show();
            overlay.UpdateLayout();
            int w=(int)Math.Ceiling(overlay.ActualWidth*dpi),h=(int)Math.Ceiling(overlay.ActualHeight*dpi);
            var bounds=AlignPanel(slot,w,h,O.Position,O.OffsetX);
            Windows.SetWindowPos(oh,new IntPtr(-1),bounds.L,bounds.T,0,0,0x0011);
        }
        void MakePanel(bool small){
            if(overlay==null)CreatePanelWindow();
            overlay.Opacity=O.Opacity/100.0;
            overlay.Title=Art.Product+Lang.T(" · Панель");
            var frame=loginPanel==null?PanelView(small,false):(small?loginPanel.List:loginPanel.Wide);
            frame.LayoutTransform=Transform.Identity;
            frame.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            panelWidth=Math.Ceiling(frame.DesiredSize.Width);
            if(!small)wideWidth=panelWidth;
            overlay.Content=frame;
            compact=small;panelDirty=false;
        }
        void CreatePanelWindow(){
            overlay=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,
                ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,ShowActivated=false,
                Topmost=true,FontFamily=FontFamily,WindowStartupLocation=WindowStartupLocation.Manual,
                Left=-9000,Top=-9000};
            // WPF permits Show after Hide, but never after Close. Drop the native handle
            // and detach any login layout so the next eligible tick can build a new window.
            overlay.Closed+=delegate(object sender,EventArgs args){
                if(sender!=overlay)return;
                if(profileMenu!=null)profileMenu.IsOpen=false;
                overlay.Content=null;
                overlay=null;oh=IntPtr.Zero;dragging=false;panelDirty=true;wideWidth=0;
            };
            overlay.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(busy || (Keyboard.Modifiers&ModifierKeys.Alt)==0)return;
                NativePoint m;if(!GetCursorPos(out m))return;
                holdX=m.X;baseX=O.OffsetX;dragging=overlay.CaptureMouse();e.Handled=true;
            };
            overlay.PreviewMouseMove+=delegate{
                NativePoint m;if(!dragging||!GetCursorPos(out m))return;
                O.OffsetX=baseX+m.X-holdX;O.OffsetY=0;
                dragging=false;Track();dragging=true;
            };
            overlay.LostMouseCapture+=delegate{if(dragging){dragging=false;RunSafe(db.Save);}};
            overlay.PreviewMouseLeftButtonUp+=delegate{if(dragging)overlay.ReleaseMouseCapture();};
            oh=new WindowInteropHelper(overlay).EnsureHandle();
        }
        void SwitchFromPanel(Profile profile){
            // A background poll can finish between a click and deferred input.
            if(S.Profiles.Contains(profile) && !ProfileDisplay.WeeklyExhausted(profile))Switch(profile);
        }
        Border PanelView(bool small,bool preview,TextBlock loginStatus=null){
            double scale=Math.Max(.75,Math.Min(1.45,O.Scale/100.0));
            var tools=Row();
            var logo=Put(tools,Btn("",()=>{ShowMain();Go(0);},3,"",PanelButtonHeight,Lang.T("Открыть ")+Art.Product));
            logo.Content=Logo(Math.Min(22,20*scale));logo.Padding=new Thickness(2);
            if(!preview && loginStatus==null)logo.ToolTipOpening+=delegate{logo.ToolTip=OverlayHealthHint();};
            var profiles=S;
            if(preview){
                var sample=new Store(db.Root,db.Home,true);
                Start.Mock(sample);
                profiles=sample.S;
            }
            var visible=ProfileDisplay.Ordered(profiles).Where(p=>!ProfileDisplay.WeeklyExhausted(p)).ToArray();
            var active=visible.FirstOrDefault(p=>p.Id==profiles.Active);
            bool locked=loginStatus!=null;
            if(small && visible.Length>0){
                string name=active==null?Lang.T("Профили"):active.Name;
                var pick=Put(tools,Btn(name,delegate{},2,"",PanelButtonHeight));
                if(active!=null)pick.ToolTip=Info(active);
                var summary=GridOf(-1,0);
                var title=Put(summary,Text(name,12.5*scale,pick.Foreground,true));
                title.MaxWidth=(locked?85:150)*scale;
                string usage=active==null?"":"  "+ProfileDisplay.ShortUsage(active);
                Put(summary,Text(usage+(locked?"":"   ▾"),12.5*scale,pick.Foreground,true),1);
                pick.Content=summary;pick.Padding=new Thickness(10*scale,0,10*scale,0);
                pick.Click+=delegate{
                    if(locked || (busy && !polling))return;
                    var menu=new ContextMenu{PlacementTarget=pick,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
                    foreach(var p in visible){
                        var it=new MenuItem{Header=p.Name+"    "+ProfileDisplay.ShortUsage(p),IsEnabled=p!=active,ToolTip=Info(p)};
                        it.Click+=delegate{RunSafe(()=>SwitchFromPanel(p));};menu.Items.Add(it);
                    }
                    profileMenu=menu;
                    menu.Closed+=delegate{if(profileMenu==menu)profileMenu=null;};
                    menu.IsOpen=true;
                };
            }else{

                foreach(var p in visible){
                    var btn=Put(tools,Btn("",()=>SwitchFromPanel(p),p==active?2:3,"",PanelButtonHeight,Info(p)));
                    btn.Padding=new Thickness(8*scale,0,8*scale,0);
                    int indicator=ProfileDisplay.OverlayRemaining(p);
                    var row=Row();
                    var dot=Put(row,new Ellipse{Width=7*scale,Height=7*scale,Fill=indicator<0?muted:ScoreColor(indicator),Margin=M(0,0,6*scale)});
                    dot.ToolTip=ProfileDisplay.OverlayIndicator(p);
                    row.ToolTip=Info(p);
                    var label=Put(row,Text(p.Name,12.5*scale,p==active?PrintAccent:ink,true));label.MaxWidth=100*scale;
                    btn.Content=row;btn.Margin=M(2,0,2);
                }
            }
            if(locked){
                foreach(var button in tools.Children.OfType<Button>().Where(b=>b!=logo)){
                    button.IsEnabled=false;
                    button.Template=ButtonStyle(panel:true);
                    button.Cursor=Cursors.Arrow;
                }
                var badge=Row();
                Put(badge,IconText("\uE823",PrintAccent,13*scale)).Margin=M(0,0,6);
                loginStatus.FontSize=12.5*scale;
                Put(badge,loginStatus);
                var pill=Put(tools,Box(badge,Mix(surface,accent,.12),7));
                pill.Padding=new Thickness(9,0,9,0);pill.Height=PanelButtonHeight;pill.Margin=M(5);
            }else{
                var prefs=Put(tools,Btn("···",()=>{ShowMain();Go(1);},3,"",PanelButtonHeight,Lang.T("Оформление   ·   Alt + перетаскивание")));
                prefs.Padding=new Thickness(4,0,4,0);
            }
            var frame=Box(tools,surface,9,0,edge);
            frame.Padding=new Thickness(3,2,3,2);
            frame.Height=PanelHeight;
            if(preview){
                frame.IsHitTestVisible=false;
                foreach(Button btn in tools.Children.OfType<Button>())btn.Focusable=false;
                frame.Opacity=O.Opacity/100.0;
            }
            return frame;
        }
        void Cleanup(){
            if(clock!=null)clock.Stop();
            if(host!=IntPtr.Zero)for(int i=0;i<10;i++)Windows.UnregisterHotKey(host,9200+i);
            if(overlay!=null)overlay.Close();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            if(currentIcon!=null)currentIcon.Dispose();
        }
    }
}
