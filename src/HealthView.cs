using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Orbit {
    sealed partial class Shell {
        DateTime nextSignal;
        bool readingSignals;
        int observation;
        string observedProfile;
        long changedAt;
        CodexSignals signals;
        void ObserveStartup(){
            if(db.Demo || clock==null)return;
            if(observedProfile!=null)changedAt=J.Now;
            observedProfile=S.Active;
            observation++;signals=null;
            nextSignal=DateTime.UtcNow;
        }
        static long FullCheckAt(Profile p){
            return p!=null && p.FullFiveSince>0 && p.Five==100 && p.VerifiedForSwitch && p.Fresh()?p.Checked:0;
        }
        CodexSignals ReadLive(bool full,long boundary,long fullCheckAt){
            long window=Windows.DesktopWindowStart();
            if(window<=0 && !full)return new CodexSignals{Available=true};
            // Use file times only. The observer never opens the credentials.
            Store.RejectLink(db.Auth);
            var stamp=File.GetLastWriteTimeUtc(db.Auth);
            if(!File.Exists(db.Auth))boundary=J.Now;
            else boundary=Math.Max(boundary,new DateTimeOffset(stamp).ToUnixTimeSeconds());
            var data=CodexSignals.Read(db.Home,window,full,boundary,fullCheckAt);
            if(stamp!=File.GetLastWriteTimeUtc(db.Auth))return new CodexSignals();
            return data;
        }
        async void ObserveTick(DateTime now){
            if(db.Demo || clock==null || other || readingSignals || S.Active=="" || now<nextSignal)return;
            if(observedProfile!=S.Active)ObserveStartup();
            int request=observation;
            long boundary=changedAt;
            long fullCheckAt=FullCheckAt(S.Find(S.Active));
            nextSignal=now.AddSeconds(IsVisible && WindowState!=WindowState.Minimized?10:20);
            readingSignals=true;
            try{
                var result=await Task.Run(()=>ReadLive(false,boundary,fullCheckAt));
                if(request!=observation || exit || busy || !IsEnabled || other || observedProfile!=S.Active)return;
                signals=result;
                RefreshHealthHint();
            }catch(Exception){
                if(request==observation && !exit && !busy){signals=null;RefreshHealthHint();}
            }
            finally{readingSignals=false;}
        }
        Button healthShortcut;
        TextBlock chatBadge;
        void RefreshHealthHint(){
            if(healthShortcut==null)return;
            string hint=Lang.T("Диагностика");
            string badge="";
            bool attention=false;
            var p=S.Find(S.Active);
            var data=other || p==null || observedProfile!=S.Active?null:signals;
            if(data!=null){
                var warning=data.Warning(J.Now);
                hint+="\n"+UsageLine(data)+"\n"+ContextLine(data);
                if(warning!=null){
                    attention=true;
                    badge=Lang.T(warning.Error==Health.AudioFailure?"Ошибка аудио":warning.Stage==ChatStage.Failed?"Ошибка чата":
                        warning.Stage==ChatStage.Streaming?"Пауза 90 с":"Нет ответа 90 с");
                    if(warning!=data.Latest(J.Now))hint+="\n"+EventLine(warning,J.Now);
                    if(warning.Model!="")hint+="\n"+RequestDetails(warning.Model,warning.Effort);
                    if(warning.Error==Health.AudioFailure)hint+="\n"+Lang.T(AudioAdvice);
                }else if(data.StillFull(p,J.Now)){
                    badge=Lang.T("Всё ещё 100%");
                    hint+="\n"+Lang.T("Два замера показали 100%. Между ними Codex передал статистику токенов.");
                }
            }
            if(chatBadge!=null){
                chatBadge.Foreground=attention?warn:muted;
                chatBadge.Text=badge;chatBadge.Visibility=badge==""?Visibility.Collapsed:Visibility.Visible;
            }
            System.Windows.Automation.AutomationProperties.SetHelpText(healthShortcut,hint);
            healthShortcut.ToolTip=hint;
        }
        string OverlayHealthHint(){
            string title=Lang.T("Открыть ")+Art.Product;
            if(busy || other || healthShortcut==null || signals==null || observedProfile!=S.Active || S.Active=="")
                return title;
            return title+"\n"+System.Windows.Automation.AutomationProperties.GetHelpText(healthShortcut);
        }
        static string Stamp(long at){
            if(at<=0 || at>=253402214400L)return "";
            return DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("dd.MM  HH:mm:ss",Lang.Culture);
        }
        internal static string ContextLine(CodexSignals data){
            if(data==null || !data.Available)return Lang.T("Журнал Codex недоступен");
            if(data.WindowAt<=0)return Lang.T(Health.NoWindow);
            if(data.After<0)return Lang.T(data.Latest(J.Now)!=null || data.ReportBeforeCheck>0
                ?"Размер истории пока неизвестен.":"Жду данных первого запроса после запуска");
            if(data.Before<0)return String.Format(Lang.T("В запросе {0} элементов. Нет данных для сравнения."),data.After);
            return String.Format(Lang.T("Элементов в запросе до запуска {0}, после {1}"),data.Before,data.After);
        }
        internal static string EventLine(ChatEvent e,long now){
            switch(e==null?ChatStage.None:e.State(now)){
                case ChatStage.Waiting:return Lang.T("Запрос виден. Жду ответа модели.");
                case ChatStage.Delayed:return Lang.T("За 90 секунд ответ так и не появился в журнале.");
                case ChatStage.Streaming:return Lang.T("Codex зарегистрировал начало ответа.");
                case ChatStage.Quiet:return Lang.T("Ответ начался. За 90 секунд в журнале нет новых данных.");
                case ChatStage.Reported:return Lang.T("Codex получил статистику токенов.");
                case ChatStage.Failed:return Lang.T("Ошибка чата")+"  ·  "+Lang.T(e.Error);
                case ChatStage.Unknown:return Lang.T("Запрос виден. Данных об ответе недостаточно.");
                default:return Lang.T("За последние 5 минут запросов в журнале нет.");
            }
        }
        internal static string UsageLine(CodexSignals data){
            if(data==null || !data.Available)return Lang.T("Журнал Codex недоступен");
            if(data.WindowAt<=0)return Lang.T(Health.NoWindow);
            long now=J.Now;
            return EventLine(data.Latest(now),now);
        }
        const string AudioAdvice="В истории чата может быть аудио даже при текстовом запросе. Откройте новый чат с GPT-6.3 Astra и проверьте короткий аудиофайл. Если он работает, перенесите в новый чат текст задачи.";
        static string RequestDetails(string model,string effort){
            return Lang.T("В запросе")+"  ·  "+Health.Model(model)+(effort==""?"":"  ·  "+CodexSignals.EffortOf(effort));
        }
        internal static string ChatAdvice(ChatEvent e,Profile p,long now){
            if(e==null || e.State(now)==ChatStage.None)return Lang.T("После обычного запроса этот блок обновится автоматически.");
            if(e.Stage==ChatStage.Failed){
                if(e.Error==Health.AudioFailure)return Lang.T(AudioAdvice);
                if(e.Error==Health.LimitFailure)return Lang.T("Нажмите «Проверить», чтобы обновить лимиты.");
                if(e.Error==Health.Challenge || e.Error==Health.Denied)
                    return Lang.T("Нажмите «Проверить» и сверьте аккаунт в Codex. Если отказ повторяется, проверьте доступ к модели.");
                return Lang.T("Откройте чат и проверьте сообщение об ошибке в Codex.");
            }
            if(e.State(now)==ChatStage.Delayed || e.State(now)==ChatStage.Quiet)
                return Lang.T("Проверьте, продолжается ли задача в Codex. Если чат завис, нажмите «Проверить». Не отправляйте задачу повторно.");
            if(e.Stage==ChatStage.Waiting)return Lang.T("Во время запроса процент может оставаться прежним.");
            if(!p.Fresh() || p.Five<0 || p.Checked<=e.At)
                return Lang.T("После этого события нет свежего замера за 5 часов. Нажмите «Проверить» для обновления.");
            return p.Five==100
                ?Lang.T("Остаток за 5 часов составляет 100%. По целому проценту нельзя определить, сработал ли отдельный запрос.")
                :Lang.T("Процент показывает остаток за 5 часов. Статистика чата не показывает точную сумму списания.");
        }
        FrameworkElement ChatPanel(Profile p,CodexSignals data){
            var body=new StackPanel();
            HealthText(body,Lang.T("Работа чатов Codex"),ink).FontWeight=FontWeights.Bold;
            if(p.Id!=S.Active || S.Active=="" || other){
                HealthText(body,Lang.T("Проверка чатов доступна только для текущего профиля."),muted);
                return body;
            }
            if(data==null){HealthText(body,Lang.T("Читаю локальный журнал…"),muted);return body;}
            long now=J.Now;
            var last=data.Latest(now);
            var warning=data.Warning(now);
            var main=warning??last;
            string line=main==null?UsageLine(data):EventLine(main,now)+"    "+Stamp(main.At);
            HealthText(body,line,warning!=null?warn:ink).FontWeight=FontWeights.Bold;
            if(main!=null && main.Model!="")HealthText(body,RequestDetails(main.Model,main.Effort),ink);
            if(warning!=null && last!=warning)
                HealthText(body,Lang.T("Другой чат")+"  ·  "+EventLine(last,now)+"    "+Stamp(last.At),muted);
            if(data.Available && data.WindowAt>0){
                bool flat=data.StillFull(p,now);
                if(flat){
                    HealthText(body,Lang.T("Два замера показали 100%. Между ними Codex передал статистику токенов."),ink);
                    HealthText(body,Lang.T("Остаток за 5 часов")+"  ·  "+Stamp(p.FullFiveSince)+"  →  "+Stamp(p.Checked),muted);
                }else if(p.Fresh() && p.Five>=0)
                    HealthText(body,Lang.T("Остаток за 5 часов")+"  ·  "+p.Five+"%    "+Stamp(p.Checked),ink);
                HealthText(body,flat && warning==null
                    ?Lang.T("Если чат работает, ничего делать не нужно. Если ответа нет, нажмите «Проверить» и сверьте аккаунт в Codex.")
                    :ChatAdvice(main,p,now),muted);
            }
            return body;
        }
        void HealthCheck(Profile p,bool reopen=false){
            if(db.Demo || busy || other || p==null)return;
            Work(Lang.T("Проверяю вход и каталог моделей…"),ct=>{
                try{
                    ops.ReadProfile(p,ct,false,true);
                    return ProfileDisplay.AuthLabel(p)+"  ·  "+ProfileDisplay.ModelLabel(p);
                }finally{
                    if(!ct.IsCancellationRequested)usageUpdates.Completed(p,J.Now,p.Fresh());
                }
            },done:reopen?(Action)(()=>OpenHealth(p)):null);
        }
        void OpenHealth(Profile p){
            if(busy || p==null || !S.Profiles.Contains(p))return;
            var w=new Window{Title=Lang.T("Диагностика")+" · "+Art.Product,Owner=this,
                ShowInTaskbar=false,Background=bg,Foreground=ink,FontFamily=BodyFace,
                Width=640,Height=Math.Min(700,SystemParameters.WorkArea.Height-20),
                MinWidth=480,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            bool check=false;
            var container=new DockPanel{Margin=M(24,18,24,16)};
            var actions=GridOf(-1,0,0);
            DockPanel.SetDock(actions,Dock.Bottom);Put(container,actions);
            actions.Margin=M(0,12);
            Put(actions,Text(Lang.T("Проверка не расходует сбросы."),12,muted));
            if(!other && !db.Demo)Put(actions,Btn(Lang.T("Проверить"),()=>{check=true;w.Close();},1),1).Margin=M(8,0,8);
            var dismiss=Put(actions,Btn(Lang.T("Закрыть"),w.Close),2);dismiss.IsCancel=true;
            var viewer=Put(container,new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            var live=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            viewer.Content=HealthBody(p,null,live);
            w.Content=container;
            if(!db.Demo){
                var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
                bool loading=false,initial=true;
                int request=observation;
                long boundary=changedAt;
                long fullCheckAt=FullCheckAt(p);
                Action refresh=async delegate{
                    if(loading || !w.IsVisible || request!=observation || exit || busy)return;
                    loading=true;
                    try{
                        CodexSignals data;
                        try{data=await Task.Run(()=>ReadLive(initial,boundary,fullCheckAt));}
                        catch(Exception){data=new CodexSignals();}
                        if(!w.IsVisible || request!=observation || exit || busy)return;
                        if(initial){
                            live=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
                            viewer.Content=HealthBody(p,data,live);
                            initial=false;
                        }else live.Content=ChatPanel(p,data);
                        if(p.Id==S.Active && !other){signals=data;RefreshHealthHint();}
                    }finally{loading=false;}
                };
                timer.Tick+=delegate{refresh();};
                w.Loaded+=delegate{refresh();if(p.Id==S.Active && !other)timer.Start();};
                w.Closed+=delegate{timer.Stop();};
            }
            w.ShowDialog();
            if(check)HealthCheck(p,true);
        }
        TextBlock HealthText(Panel panel,string s,Brush color){
            var line=Put(panel,Text(s,13,color));
            line.TextWrapping=TextWrapping.Wrap;line.Margin=M(0,3,0,3);
            return line;
        }
        void HealthEvents(Panel panel,IEnumerable<HealthEvent> rows){
            int count=0;
            foreach(var e in rows){
                if(e==null)continue;
                count++;
                var row=Put(panel,GridOf(118,-1,138));row.Margin=M(0,3,0,3);
                Put(row,Text(Stamp(e.At),12,muted));
                var label=Put(row,Text(Lang.T(e.Kind),12.5,ink,true),1);
                label.TextWrapping=TextWrapping.Wrap;
                var model=Health.Model(e.Model);
                if(model!="" && e.Effort!="")model+="\n"+CodexSignals.EffortOf(e.Effort);
                var details=Put(row,Text(model,12,muted),2);
                details.TextAlignment=TextAlignment.Right;details.ToolTip=model;
            }
            if(count==0)HealthText(panel,Lang.T("Ошибок в журнале нет"),muted);
        }
        internal StackPanel HealthBody(Profile p,CodexSignals data,ContentControl live=null){
            var panel=new StackPanel{Margin=M(0,0,10)};
            Put(panel,Heavy(p.Name,23)).ToolTip=p.Name;
            var status=new StackPanel();
            Put(panel,Box(status,surface,10,14,edge)).Margin=M(0,12,0,4);
            HealthText(status,ProfileDisplay.AuthLabel(p)+"    "+Stamp(p.DiagnosticAt),
                p.Error==Health.SignIn?bad:p.AuthState=="ok" && Health.Recent(p.DiagnosticAt)?good:ink).FontWeight=FontWeights.Bold;
            HealthText(status,ProfileDisplay.ModelLabel(p)+"    "+Stamp(p.ModelAt),ink);
            if(p.ModelState=="audio" || p.ModelState=="no-audio")
                HealthText(status,Lang.T("Каталог показывает заявленные возможности модели. Доступ конкретного чата может отличаться."),muted);
            if(p.Error!=""){
                if(ProfileDisplay.Status(p)!=ProfileDisplay.AuthLabel(p))HealthText(status,ProfileDisplay.Status(p),warn);
                HealthText(status,ProfileDisplay.Guidance(p),muted);
            }
            if(live==null)live=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            live.Content=ChatPanel(p,data);
            Put(panel,Box(live,surface,10,14,edge)).Margin=M(0,6,0,6);
            HealthText(panel,Lang.T("События относятся к открытому Codex. По журналу нельзя точно установить аккаунт или подтвердить списание."),muted);
            Section(panel,Lang.T("Ошибки профиля"));
            HealthEvents(panel,(p.Issues??new List<HealthEvent>()).AsEnumerable().Reverse());
            if(db.Demo && data==null){HealthText(panel,Lang.T("Демонстрация   ·   Данные вымышлены"),muted);return panel;}
            if(data==null){HealthText(panel,Lang.T("Читаю локальный журнал…"),muted);return panel;}
            if(p.Id==S.Active && !other){
                Section(panel,Lang.T("Контекст после запуска Codex"));
                HealthText(panel,ContextLine(data),ink).FontWeight=FontWeights.Bold;
                if(data.Observed>0 && data.After>=0){
                    HealthText(panel,Stamp(data.Observed)+"    "+data.Model,muted);
                    HealthText(panel,Lang.T("Сравнение относится к последнему чату. Число элементов не подтверждает полноту истории."),muted);
                }
            }
            if(data.Available){
                Section(panel,Lang.T("Ошибки Codex за 24 часа"));
                HealthText(panel,Lang.T("Общий журнал для всех профилей. Показаны последние 16 ошибок."),muted);
                if(data.Errors.Any(e=>e.Kind==Health.AudioFailure) &&
                    !data.Chats.Any(c=>c.Error==Health.AudioFailure && c.State(J.Now)==ChatStage.Failed))
                    HealthText(panel,Lang.T(AudioAdvice),muted);
                HealthEvents(panel,data.Errors);
            }
            return panel;
        }
    }
}
