using System;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;

namespace Orbit {
    // Directory entries are display metadata only. Never put them into State.Profiles.
    public sealed class DirectoryEntry {
        public string Name {get;set;}
        public string Mail {get;set;}
    }

    static class ProfileDirectory {
        internal const string FileName="directory.dpapi";
        const int MaxFileSize=1024*1024;
        static readonly byte[] Purpose=Encoding.UTF8.GetBytes("Orbit.ProfileDirectory.v1");
        static bool Clean(string value,int length){
            return !String.IsNullOrWhiteSpace(value) && value.Length<=length &&
                value.Trim()==value && !value.Any(Char.IsControl);
        }
        internal static void Validate(DirectoryEntry[] rows){
            if(rows==null || rows.Length<1 || rows.Length>500)throw new FormatException();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var r in rows){
                if(r==null || !Clean(r.Name,160) || !Clean(r.Mail,320) || r.Mail.Any(Char.IsWhiteSpace)
                    || r.Mail.IndexOf('@')<1 || r.Mail.EndsWith("@") || r.Mail.Count(c=>c=='@')!=1
                    || !seen.Add(r.Mail))throw new FormatException();
            }
        }
        internal static DirectoryEntry[] Read(string root){
            var file=Path.Combine(root,FileName);
            Store.RejectLink(root); Store.RejectLink(file);
            if(!File.Exists(file))return new DirectoryEntry[0];
            if(new FileInfo(file).Length>MaxFileSize)throw new FormatException();
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(file),Purpose,DataProtectionScope.CurrentUser);
            try{
                var rows=J.Json().Deserialize<DirectoryEntry[]>(Encoding.UTF8.GetString(clear));
                Validate(rows);
                return rows;
            }finally{Array.Clear(clear,0,clear.Length);}
        }
        // Only edit the imported address book. Never rewrite the saved profiles.
        internal static void CommitRemoval(string root,DirectoryEntry[] expected,DirectoryEntry[] remaining){
            var file=Path.Combine(root,FileName);
            var current=Read(root);
            if(current.Length!=expected.Length || current.Where((r,i)=>
                r.Name!=expected[i].Name || r.Mail!=expected[i].Mail).Any())
                throw new Notice(Lang.T("Список изменился. Перезапустите Hell’S Switch и проверьте его перед удалением."));
            if(remaining.Length>=expected.Length)throw new InvalidOperationException();
            if(remaining.Length==0){
                File.Delete(file);
                return;
            }
            Validate(remaining);
            var clear=Encoding.UTF8.GetBytes(J.Json().Serialize(remaining));
            try{
                var encrypted=ProtectedData.Protect(clear,Purpose,DataProtectionScope.CurrentUser);
                if(encrypted.Length>MaxFileSize)throw new Notice(Lang.T("Список слишком большой. Изменения не сохранены."));
                Store.Atomic(file,encrypted);
            }finally{Array.Clear(clear,0,clear.Length);}
        }
        internal static HashSet<string> Listed(IEnumerable<Profile> saved){
            return new HashSet<string>(saved.Where(p=>!String.IsNullOrWhiteSpace(p.Mail))
                .Select(p=>p.Mail.Trim()),StringComparer.OrdinalIgnoreCase);
        }
    }

    sealed partial class Shell {
        DirectoryEntry[] directory=new DirectoryEntry[0];
        bool managingDirectory;
        double settingsOffset;
        Func<DirectoryEntry,bool> confirmRemoval;
        void DirectorySetting(Panel body){
            if(db.Demo?directory.Length==0:!File.Exists(Path.Combine(db.Root,ProfileDirectory.FileName)))return;
            var row=Setting(body,Lang.T("Импортированные адреса"),Lang.T("Имена и почта из Account Switcher. Удаление записей не затрагивает сохранённые профили."));
            Put(row,Btn(Lang.T("Открыть список"),OpenDirectory),1);
        }
        void OpenDirectory(){
            if(busy || Page!=2)return;
            settingsOffset=scroll=view.VerticalOffset;
            if(!db.Demo){
                try{directory=ProfileDirectory.Read(db.Root);}
                catch(Exception){throw new Notice(Lang.T("Не удалось открыть список адресов. Сохранённые профили доступны."));}
            }
            if(directory.Length==0){Report(Lang.T("Список адресов пуст."));return;}
            managingDirectory=true;
            scroll=0;status="";Draw();
        }
        FrameworkElement RemovalPrompt(DirectoryEntry entry,Action<bool> respond){
            bool all=entry==null;
            var panel=new StackPanel{Margin=new Thickness(25,23,25,24)};
            Put(panel,Caps(Lang.T("Из Account Switcher"),PrintAccent));
            Put(panel,Heavy(all?Lang.T("Очистить список?"):Lang.T("Удалить запись из списка?"),24)).Margin=M(0,5,0,12);
            if(all){
                Put(panel,Text(Lang.T("Будут удалены все записи из этого списка (")+directory.Length+").",14,ink,true));
            }else{
                var label=O.HideMail?Lang.T("Профиль ")+(Array.IndexOf(directory,entry)+1):entry.Name;
                var title=Put(panel,Text(label,15,ink,true));title.ToolTip=label;
                if(!O.HideMail){
                    var mail=Put(panel,Text(entry.Mail,14,muted));mail.ToolTip=entry.Mail;
                    mail.Margin=M(0,2);
                }
            }
            var explanation=Put(panel,Text(Lang.T("Сохранённые профили и текущий вход в Codex останутся без изменений."),14,muted));
            explanation.TextWrapping=TextWrapping.Wrap;explanation.Margin=M(0,10,0,21);
            var buttons=Put(panel,Row());buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var cancel=Put(buttons,Btn(Lang.T("Отмена"),()=>respond(false)));
            cancel.IsCancel=true;cancel.IsDefault=true;
            cancel.Loaded+=delegate{cancel.Focus();};
            var confirm=Put(buttons,Btn(all?Lang.T("Очистить список"):Lang.T("Удалить запись"),()=>respond(true),1));
            confirm.Margin=M(10);
            return Box(panel,surface,0,0,Mix(surface,ink,.28));
        }
        bool ConfirmRemoval(DirectoryEntry entry){
            var dialog=new Window{Title=entry==null?Lang.T("Очистить список"):Lang.T("Удалить запись"),Owner=this,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=444,SizeToContent=SizeToContent.Height,
                Background=surface,Foreground=ink,FontFamily=FontFamily,UseLayoutRounding=true};
            dialog.Content=RemovalPrompt(entry,ok=>dialog.DialogResult=ok);
            return dialog.ShowDialog()==true;
        }
        void RemoveFromDirectory(DirectoryEntry entry){
            if(busy || directory.Length==0 || (entry!=null && !directory.Contains(entry)))return;
            var before=directory;
            if(!confirmRemoval(entry) || busy || before!=directory)return;
            var remaining=entry==null?new DirectoryEntry[0]:before.Where(r=>r!=entry).ToArray();
            if(!db.Demo)ProfileDirectory.CommitRemoval(db.Root,before,remaining);
            directory=remaining;
            status=entry==null?Lang.T("Список адресов очищен."):Lang.T("Запись удалена из списка адресов.");
            if(remaining.Length==0){Go(2);return;}
            scroll=view.VerticalOffset;
            Draw();
        }
        Button ClearDirectoryButton(){
            return Btn(Lang.T("Очистить список"),()=>RemoveFromDirectory(null),0,"",32,
                Lang.T("Убрать все импортированные записи, сохранив профили"));
        }
        Button RemoveEntryButton(DirectoryEntry entry,int number){
            var hint=Lang.T("Удалить запись № ")+number+Lang.T(" из списка");
            var button=Btn("",()=>RemoveFromDirectory(entry),3,"",32,hint);
            var icon=IconText("\uE74D",muted,15);
            button.Content=icon;button.HorizontalAlignment=HorizontalAlignment.Right;
            Action highlight=()=>{
                bool active=button.IsMouseOver||button.IsKeyboardFocused;
                button.Background=active?Mix(bg,bad,.13):Brushes.Transparent;
                icon.Foreground=active?bad:muted;
            };
            button.MouseEnter+=delegate{highlight();};button.MouseLeave+=delegate{highlight();};
            button.IsKeyboardFocusedChanged+=delegate{highlight();};
            return button;
        }
        void DrawDirectory(Panel body){
            var listed=ProfileDirectory.Listed(S.Profiles);
            var count=directory.Count(x=>listed.Contains(x.Mail));
            var back=Put(body,Btn(Lang.T("К настройкам"),()=>Go(2),3,"\uE72B",32,Lang.T("Назад к настройкам  ·  Esc")));
            back.HorizontalAlignment=HorizontalAlignment.Left;back.Padding=new Thickness(0);back.Margin=M(0,0,0,10);
            var actions=PageTitle(body,Lang.T("Импортированные адреса"));
            Put(actions,ClearDirectoryButton());
            var summary=Put(body,GridOf(-1,0));summary.Margin=M(0,0,0,22);
            var note=Put(summary,Text(Lang.T("Здесь можно убрать адрес из списка, сохранив профиль в Hell’S Switch."),14,muted));
            note.TextWrapping=TextWrapping.Wrap;note.Margin=M(0,0,16);
            Put(summary,Text(count+Lang.T(" из ")+directory.Length+Lang.T(" добавлено"),13,ink,true),1);
            var head=Put(body,GridOf(46,-1.05,-1.3,108,46));head.Margin=M(0,3,0,11);
            Put(head,Caps(Lang.T("№")));Put(head,Caps(Lang.T("Название")),1);
            if(!O.HideMail)Put(head,Caps(Lang.T("Почта")),2);
            Put(head,Caps(Lang.T("Статус")),3).HorizontalAlignment=HorizontalAlignment.Right;
            Rule(body,true);
            int n=0;
            foreach(var item in directory){
                n++;
                bool exists=listed.Contains(item.Mail);
                int gap=O.Dense?2:other?4:7;
                var row=Put(body,GridOf(46,-1.05,-1.3,108,46));row.Margin=M(0,gap,0,gap);
                Put(row,Text(n.ToString("00"),12.5,muted,true));
                var label=Put(row,Text(O.HideMail?Lang.T("Профиль ")+n:item.Name,15,ink,true),1);
                label.Margin=M(0,0,14);label.ToolTip=label.Text;
                if(!O.HideMail){
                    var mail=Put(row,Text(item.Mail,13.5,muted),2);mail.Margin=M(0,0,14);mail.ToolTip=mail.Text;
                }
                var state=Put(row,Text(exists?Lang.T("Добавлен"):Lang.T("Нужен вход"),13,exists?good:muted,true),3);
                state.HorizontalAlignment=HorizontalAlignment.Right;
                Put(row,RemoveEntryButton(item,n),4);
                Rule(body);
            }
        }
    }
}
