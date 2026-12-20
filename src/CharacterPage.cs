using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Orbit {
    sealed partial class Shell {
        static readonly string[][] forms={
            new[]{"@stage.hell.01.name.ru","@stage.hell.02.name.ru","@stage.hell.03.name.ru","@stage.hell.04.name.ru","@stage.hell.05.name.ru","@stage.hell.06.name.ru","@stage.hell.07.name.ru","@stage.hell.08.name.ru","@stage.hell.09.name.ru","@stage.hell.10.name.ru"},
            new[]{"@stage.angel.01.name.ru","@stage.angel.02.name.ru","@stage.angel.03.name.ru","@stage.angel.04.name.ru","@stage.angel.05.name.ru","@stage.angel.06.name.ru","@stage.angel.07.name.ru","@stage.angel.08.name.ru","@stage.angel.09.name.ru","@stage.angel.10.name.ru"}
        };
        // Only locked stages are previews. Unlocked choices drive the portrait and theme together.
        int characterPreview;
        int? pendingForm;
        int DisplayedForm {
            get {
                int form=pendingForm??O.CharacterForm;
                int earned=S.Character.Stage;
                return form>0 && form<earned?form:earned;
            }
        }
        void CommitForm(){
            int form=pendingForm.Value;
            pendingForm=null;
            if(form==O.CharacterForm || form<0 || form>S.Character.Stage)return;
            int old=O.CharacterForm;
            O.CharacterForm=form;
            try{db.Save();}catch{O.CharacterForm=old;throw;}
        }
        string FormName(int stage){return Lang.T(forms[S.Character.Angel?1:0][stage-1]);}
        static string StageLabel(int stage){
            return String.Format(Lang.T("Стадия {0} / {1}"),stage.ToString("00"),CharacterProgress.Stages);
        }
        static string Points(long xp){return xp.ToString("N0",Lang.Culture);}
        Brush PathColor(bool angel){
            var color=B(angel?(IsDark?"#FFCF62":"#A05A00"):(IsDark?"#FF8162":"#CE331B"));
            return Ratio(color,surface)<3?Mix(color,ink,.5):color;
        }
        static Path PathMark(bool angel,Brush paint){
            var path=angel?
                "M1 3 Q6 7 11 7 C18 7 19 13 14 17 Q10 20 7 16 L11 14 Q3 15 3 10 L9 11 Q1 9 1 3Z M16 1 L17 4 L20 5 L17 6 L16 9 L15 6 L12 5 L15 4Z":
                "M9 0 C15 4 11 8 15 9 Q17 8 16 5 C24 16 14 21 11 20 Q16 17 10 11 Q11 14 8 15 Q6 17 9 20 C3 19 0 14 4 7 Q4 10 6 10 C6 6 11 5 9 0Z";
            return new Path{Fill=paint,Data=Geometry.Parse(path),Width=18,Height=18,Stretch=Stretch.Uniform,IsHitTestVisible=false};
        }
        int? candidatePath;
        int choiceRevision;
        Action<int> showCharacter;
        Action updateCharacterXP;
        long displayedXP;
        static DrawingImage MysteryArt(){
            var art=new DrawingGroup();
            using(var g=art.Open()){
                g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,100,100));
                var cream=new SolidColorBrush(Color.FromRgb(255,239,196));
                var honey=new SolidColorBrush(Color.FromRgb(180,111,58));
                var question=Geometry.Parse("M24,30 C22,13 39,5 55,6 C74,6 86,18 81,34 C78,44 68,49 61,54 C55,58 56,62 55,65 Q54,69 43,67 Q37,66 38,58 C39,47 47,43 55,37 C66,28 60,19 51,21 Q43,22 44,31 C43,43 25,42 24,30 Z M35,83 C36,69 57,70 56,84 C55,96 33,97 35,83 Z");
                g.PushTransform(new TranslateTransform(2,3));
                g.DrawGeometry(honey,null,question);g.Pop();
                g.DrawGeometry(cream,null,question);
                g.DrawGeometry(Brushes.White,null,Geometry.Parse("M30,25 Q33,12 50,11 Q36,15 34,26 Q30,31 30,25 Z M40,81 Q41,76 47,76 Q44,78 43,82 Q39,85 40,81 Z"));
                g.DrawGeometry(cream,null,Geometry.Parse("M14,43 Q15,53 22,54 Q15,55 14,65 Q13,55 6,54 Q13,53 14,43 Z M81,56 Q83,68 91,69 Q82,70 81,82 Q80,71 71,69 Q80,68 81,56 Z M90,9 L92,14 L97,16 L92,18 L90,23 L88,18 L83,16 L88,14 Z"));
            }
            var image=new DrawingImage(art);image.Freeze();return image;
        }
        static readonly DrawingImage mystery=MysteryArt();
        Border MysteryCard(double size){
            var card=Box(new Image{Source=mystery,Width=size*.88,Height=size*.88},Brushes.Black,8);
            card.Width=card.Height=size;
            AutomationProperties.SetName(card,Lang.T("Скрытая стадия"));
            return card;
        }
        void ChoosePath(Panel body){
            var commands=PageTitle(body,Lang.T("Выберите ветку"));
            var xp=Put(commands,Text("",14,muted,true));
            updateCharacterXP=delegate{
                xp.Text=String.Format(Lang.T("Всего {0} XP"),Points(S.Character.XP));
            };
            updateCharacterXP();
            var cards=Put(body,GridOf(-1,16,-1));
            var bottom=Put(body,GridOf(-1,0));bottom.Margin=M(0,22);
            var notes=Put(bottom,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,12)});
            Put(notes,Text(Lang.T("Сменить ветку можно на 10-й стадии."),15,ink,true)).TextWrapping=TextWrapping.Wrap;
            var hint=Put(notes,Text(Lang.T("Весь накопленный опыт получит выбранный персонаж."),13,muted));
            hint.TextWrapping=TextWrapping.Wrap;hint.Margin=M(0,4);
            var confirm=Put(bottom,Btn(Lang.T("Подтвердить выбор"),ConfirmPath,1,"",42,local:true),1);
            AutomationProperties.SetAutomationId(confirm,"ConfirmPath");
            Action paint=delegate{confirm.IsEnabled=candidatePath.HasValue;};
            for(int i=0;i<2;i++){
                int path=i;
                bool angel=path==1;
                string name=Lang.T(angel?"Ангельская ветка":"Адская ветка");
                var tone=PathColor(angel);
                var panel=new Grid{Height=356};
                var border=Put(cards,Box(panel,surface,16),path*2);
                border.BorderThickness=new Thickness(2);
                var scene=StageScene(angel,1,false,true);
                scene.Height=300;scene.VerticalAlignment=VerticalAlignment.Top;
                Put(panel,scene);
                var caption=Put(panel,GridOf(0,-1,0));
                caption.Height=56;caption.VerticalAlignment=VerticalAlignment.Bottom;caption.Margin=M(18,0,18);
                Put(caption,PathMark(angel,tone)).Margin=M(0,0,10);
                Put(caption,Heavy(name,19),1);
                var dot=new Ellipse{Width=10,Height=10,Fill=tone};
                var ring=Put(caption,Box(dot,Brushes.Transparent,11,0,edge),2);
                ring.Width=ring.Height=21;ring.BorderThickness=new Thickness(2);
                var pick=Put(panel,new Button{Template=ButtonStyle(),Background=Brushes.Transparent,
                    BorderThickness=new Thickness(0),Cursor=System.Windows.Input.Cursors.Hand});
                AutomationProperties.SetName(pick,name);
                AutomationProperties.SetAutomationId(pick,angel?"PathAngel":"PathHell");
                Action highlight=delegate{
                    bool selected=candidatePath==path;
                    bool hover=pick.IsMouseOver || pick.IsKeyboardFocused;
                    border.BorderBrush=selected?tone:hover?Mix(surface,tone,.62):edge;
                    border.Background=selected?Mix(surface,tone,.12):surface;
                    dot.Visibility=selected?Visibility.Visible:Visibility.Hidden;
                    ring.BorderBrush=selected?tone:muted;
                    AutomationProperties.SetItemStatus(pick,selected?Lang.T("Выбрано"):"");
                };
                paint+=highlight;
                pick.MouseEnter+=delegate{highlight();};pick.MouseLeave+=delegate{highlight();};
                pick.GotKeyboardFocus+=delegate{highlight();};pick.LostKeyboardFocus+=delegate{highlight();};
                pick.Click+=delegate{
                    if(candidatePath==path)return;
                    choiceRevision++;
                    candidatePath=path;paint();
                };
            }
            paint();
        }
        void ConfirmPath(){
            if(!candidatePath.HasValue)return;
            // Capture the user's choice now, not when a background read finally releases the store.
            int revision=choiceRevision;
            bool angel=candidatePath.Value==1;
            RunSafe(delegate{
                if(Page!=3 || busy || S.Character.BranchChosen || revision!=choiceRevision)return;
                db.ChooseCharacter(angel);
                candidatePath=null;characterPreview=0;scroll=0;Draw();
            });
        }
        static string NextPathTitle(bool angel){
            return Lang.T(angel?"Начать ангельскую ветку?":"Начать адскую ветку?");
        }
        static string PathRecord(bool angel,long score){
            return String.Format(Lang.T(angel?"Рекорд ангельской ветки · {0} XP":"Рекорд адской ветки · {0} XP"),Points(score));
        }
        static string PathName(bool angel){return Lang.T(angel?"Ангельская ветка":"Адская ветка");}
        static string RecordHint(CharacterProgress c){
            string text=Lang.T("За расход 1% пятичасового лимита вы получаете 1 XP. Учитываются все профили.");
            if(c.CompletedXP(false)>0)text+="\n"+PathRecord(false,c.CompletedXP(false));
            if(c.CompletedXP(true)>0)text+="\n"+PathRecord(true,c.CompletedXP(true));
            return text;
        }
        bool pathDialogOpen;
        Func<CharacterProgress,bool> confirmNextPath;
        internal FrameworkElement NextPathPanel(CharacterProgress c,Action cancel,Action accept){
            bool angel=!c.Angel;
            var panel=new StackPanel{Margin=new Thickness(24)};
            Put(panel,Heavy(NextPathTitle(angel),25)).TextWrapping=TextWrapping.Wrap;
            var head=GridOf(0,-1);
            var tone=PathColor(angel);
            Put(panel,Box(head,Mix(surface,tone,.08),12,8,Mix(edge,tone,.4))).Margin=M(0,16,0,14);
            var hero=Put(head,new CharacterPortrait(CharacterArt.Key(angel,1),O.AnimateCharacter){Width=84,Height=84});
            string name=Lang.T(forms[angel?1:0][0]);
            AutomationProperties.SetName(hero,name);
            var details=Put(head,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(12,0,6)},1);
            Put(details,Heavy(name,21));
            Put(details,Text(StageLabel(1)+"   ·   0 XP",14,tone,true)).Margin=M(0,3);
            var help=Put(panel,Text(Lang.T("Новая ветка начнётся с нуля. Достигните в ней 10-й стадии, чтобы свободно переключаться между ветками без потери опыта."),14,ink));
            help.TextWrapping=TextWrapping.Wrap;help.LineHeight=20;
            long record=Math.Max(c.XP,c.Angel?c.BestAngelXP:c.BestHellXP);
            Put(panel,Text(PathRecord(c.Angel,record),13,muted,true)).Margin=M(0,12,0,2);
            var note=Put(panel,Text(Lang.T("Опыт и выбранный облик текущей ветки сохранятся."),13,muted));
            note.TextWrapping=TextWrapping.Wrap;
            var controls=Put(panel,GridOf(-1,0,0));controls.Margin=M(0,22);
            var back=Put(controls,Btn(Lang.T("Отмена"),cancel,0,"",38,local:true),1);
            back.Margin=M(0,0,10);back.IsCancel=true;
            AutomationProperties.SetAutomationId(back,"CancelNextPath");
            var start=Put(controls,Btn(Lang.T("Начать с нуля"),accept,1,"",38,local:true),2);
            AutomationProperties.SetAutomationId(start,"ConfirmNextPath");
            panel.Loaded+=delegate{back.Focus();};
            return panel;
        }
        bool ConfirmNextPath(CharacterProgress c){
            var w=new Window{Title=Lang.T("Сменить ветку")+" · "+Art.Product,Owner=this,ShowInTaskbar=false,
                Background=surface,Foreground=ink,FontFamily=BodyFace,ResizeMode=ResizeMode.NoResize,
                Width=Math.Min(506,SystemParameters.WorkArea.Width-20),SizeToContent=SizeToContent.Height,
                MaxHeight=SystemParameters.WorkArea.Height-20,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.Content=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Content=NextPathPanel(c,w.Close,()=>{w.DialogResult=true;})};
            return w.ShowDialog()==true;
        }
        void StartOtherPath(CharacterProgress expected,bool free){
            if(exit || pathDialogOpen || Page!=3 || busy || !IsEnabled || S.Character!=expected ||
                !expected.CanChangePath || expected.BothCompleted!=free)return;
            if(!free){
                // ShowDialog pumps the dispatcher. Don't start a poll or accept
                // another queued action between reading the score and saving it.
                pathDialogOpen=true;
                try{if(!confirmNextPath(expected))return;}
                finally{pathDialogOpen=false;}
                if(exit || Page!=3 || busy || S.Character!=expected || !expected.CanChangePath || expected.BothCompleted)return;
            }
            db.StartOtherPath(expected);
            choiceRevision++;candidatePath=null;pendingForm=null;characterPreview=0;scroll=0;
            status=free?Lang.T("Обе ветки открыты. У каждой свой опыт и облик."):
                Lang.T("Новая ветка · 0 XP. Отсчёт начнётся с первого обновления лимитов каждого профиля.");
            Draw();
        }
        Action CompletedPathSelector(Panel commands,CharacterProgress c){
            var row=Row();
            var frame=Put(commands,Box(row,surface,12,3,Mix(surface,ink,.29)));
            frame.VerticalAlignment=VerticalAlignment.Center;
            var hint=Lang.T("Обе ветки открыты. У каждой свой опыт и облик.");
            AutomationProperties.SetName(frame,hint);
            Action update=delegate{};
            foreach(bool angel in new[]{false,true}){
                bool selected=c.Angel==angel;
                string label=PathName(angel);
                var button=Put(row,Btn(label,()=>{if(!selected)StartOtherPath(c,true);},3,"",45,hint,local:selected));
                button.Padding=new Thickness(6,0,6,0);button.Width=124;
                AutomationProperties.SetAutomationId(button,angel?"SwitchPathAngel":"SwitchPathHell");
                AutomationProperties.SetItemStatus(button,Lang.T(selected?"Выбрано":"Открыта"));
                if(selected){
                    button.Background=B(angel?"#1D41AC":"#BE311E");
                    button.Cursor=System.Windows.Input.Cursors.Arrow;
                    button.IsTabStop=false;
                }
                var content=GridOf(0,-1);
                Put(content,PathMark(angel,selected?Brushes.White:PathColor(angel))).Margin=M(0,0,8);
                var copy=Put(content,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
                Put(copy,Text(Lang.T(angel?"Ангельская":"Адская"),13,selected?Brushes.White:ink,true));
                var score=Put(copy,Text("",12,selected?Brushes.White:muted,true));
                button.Content=content;
                update+=delegate{
                    score.Text=Points(c.CompletedXP(angel))+" XP";
                    button.ToolTip=label+" · "+score.Text+"\n"+hint;
                    AutomationProperties.SetHelpText(button,(string)button.ToolTip);
                };
            }
            update();
            return update;
        }
        void NextPathButton(Panel commands,CharacterProgress c){
            var button=Put(commands,Btn(Lang.T("Сменить ветку"),()=>StartOtherPath(c,false),0,"",40,NextPathTitle(!c.Angel)));
            AutomationProperties.SetAutomationId(button,"StartOtherPath");
            var mark=PathMark(!c.Angel,PathColor(!c.Angel));
            mark.Margin=M(0,0,9);
            ((StackPanel)button.Content).Children.Insert(0,mark);
        }
        void PreviewForm(int stage){
            var c=S.Character;
            if(Page!=3 || !c.BranchChosen || showCharacter==null)return;
            int target=stage==0?(characterPreview>c.Stage?DisplayedForm:c.Stage):stage;
            if(target==(characterPreview==0?DisplayedForm:characterPreview))return;
            if(target<=c.Stage){
                pendingForm=target==c.Stage?0:target;
                // Apply the selection immediately, then persist when the writer is free.
                if(!busy)CommitForm();
            }
            characterPreview=target>c.Stage?target:0;
            if(themeStage!=SelectedThemeStage){RedrawInPlace();return;}
            showCharacter(target);
        }
        void Portrait(Panel paper,int stage){
            Put(paper,StageScene(S.Character.Angel,stage,stage>S.Character.Stage,false));
        }
        Grid StageScene(bool angel,int stage,bool locked,bool picker){
            var scene=new Grid{ClipToBounds=true};
            scene.SizeChanged+=delegate{
                scene.Clip=new RectangleGeometry(new Rect(0,0,scene.ActualWidth+(picker?0:16),scene.ActualHeight+(picker?16:0)),14,14);
            };
            if(locked){
                scene.Background=Brushes.Black;
                Put(scene,MysteryCard(156));
                return scene;
            }
            var pose=ScenePose.For(angel,stage);
            var city=Put(scene,new CityScene(angel,stage));
            if(Evolved && !picker){
                var tint=new RadialGradientBrush(EvolutionArt.ColorOf(angel?"#33FFF4BE":"#10FB6116"),
                    EvolutionArt.ColorOf(angel?"#443F3377":"#68240918")){RadiusX=.7,RadiusY=.8,Center=new Point(.5,.6),GradientOrigin=new Point(.5,.6)};
                Put(scene,new Border{IsHitTestVisible=false,Background=tint});
                if(themeStage==10)AddSeal(scene,296);
            }
            var portrait=Put(scene,new CharacterPortrait(CharacterArt.Key(angel,stage),O.AnimateCharacter));
            portrait.Width=portrait.Height=pose.Size;
            portrait.FrameChanged=city.SetFrame;
            if(stage==3 || pose.View==CityView.Valley)
                portrait.HideFloor(stage==3?(angel?144:148):stage==8?151:149);
            portrait.RenderTransform=new TranslateTransform(pose.Offset,pose.Top-(300-pose.Size)*.5);
            AutomationProperties.SetName(portrait,Lang.T(forms[angel?1:0][stage-1]));
            return scene;
        }
        Button LatestFormButton(int latest){
            var button=Btn(String.Format(Lang.T("К стадии {0}"),latest.ToString("00")),()=>PreviewForm(0),0,"",32,FormName(latest),local:true);
            AutomationProperties.SetAutomationId(button,"LatestCharacterForm");
            return button;
        }
        void CharacterDetails(StackPanel detail,int stage,Brush tone){
            detail.Children.Clear();
            var c=S.Character;
            bool preview=stage!=c.Stage,locked=stage>c.Stage,max=stage==CharacterProgress.Stages;
            if(Evolved && !locked){EffectDetails(detail,stage);return;}
            var head=Put(detail,GridOf(-1,0));
            string label=StageLabel(stage);
            if(preview)label=Lang.T(locked?"Просмотр":"Выбрано")+"   /   "+label;
            Put(head,Caps(label,tone));
            Put(head,Text(String.Format(Lang.T("Всего {0} XP"),Points(c.XP)),13,muted,true),1);
            var title=Put(detail,new Viewbox{StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Height=54,Margin=M(0,2,0,14)});
            title.Child=Heavy(locked?Lang.T("Скрытая стадия"):FormName(stage),36);
            if(preview){
                string requirement=locked?String.Format(Lang.T("Для открытия нужно {0} XP"),Points(CharacterProgress.Threshold(stage))):Lang.T("Открыта");
                var line=Put(detail,Row());
                Put(line,IconText(locked?"\uE72E":"\uE73E",tone,15)).Margin=M(0,0,8);
                Put(line,Text(requirement,14,ink,true));
                var close=Put(detail,locked?Btn(Lang.T("К персонажу"),()=>PreviewForm(0),0,"\uE72B",34,local:true):LatestFormButton(c.Stage));
                close.HorizontalAlignment=HorizontalAlignment.Left;close.Margin=M(0,18);
                return;
            }
            int start=CharacterProgress.Threshold(stage);
            int next=CharacterProgress.Threshold(Math.Min(stage+1,CharacterProgress.Stages));
            var progress=Put(detail,GridOf(-1,0));
            Put(progress,Text(Lang.T(max?"Высшая форма":"Опыт стадии"),14,ink,true));
            Put(progress,Text(max?"100%":Points(c.XP-start)+" / "+Points(next-start)+" XP",14,tone,true),1);
            var track=Put(detail,new Grid{Height=10,Margin=M(0,9,0,18)});
            Put(track,Box(null,Mix(surface,ink,.12),5));
            double ratio=max?1:(double)(c.XP-start)/(next-start);
            if(ratio>0){
                var fill=Put(track,Box(null,tone,5));
                fill.RenderTransform=new ScaleTransform(ratio,1);
            }
            if(max){
                Put(detail,Text(Lang.T("Все стадии этой ветки открыты"),14,muted,true));return;
            }
            var upcoming=Put(detail,GridOf(0,-1,0));
            Put(upcoming,MysteryCard(43)).Margin=M(0,0,11);
            var text=Put(upcoming,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
            Put(text,Text(Lang.T("Дальше"),12,muted));
            Put(text,Heavy(String.Format(Lang.T("Стадия {0}"),(stage+1).ToString("00")),16));
            Put(upcoming,Text(String.Format(Lang.T("Ещё {0} XP"),Points(next-c.XP)),13,muted,true),2).Margin=M(8);
        }
        TextBlock EvolutionStrip(Panel body,Button[] tiles,Brush tone){
            var c=S.Character;
            var header=Put(body,GridOf(-1,0));header.Margin=M(0,17,0,12);
            Put(header,Heavy(Lang.T("Эволюции"),22));
            var opened=Put(header,Text(String.Format(Lang.T("Открыто {0} из {1}"),c.Stage,CharacterProgress.Stages),13,muted,true),1);
            opened.ToolTip=RecordHint(c);
            var strip=Put(body,new Grid{Margin=M(-4,0,-4)});
            for(int i=1;i<=CharacterProgress.Stages;i++){
                int level=i;
                bool locked=level>c.Stage;
                string state=locked?String.Format(Lang.T("Для открытия нужно {0} XP"),Points(CharacterProgress.Threshold(level))):Lang.T("Открыта");
                strip.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                string label=level.ToString("00")+"  ·  "+(locked?Lang.T("Скрытая стадия"):FormName(level));
                var tile=Put(strip,Btn(label,()=>PreviewForm(level),3,"",90,label+"\n"+state,local:true),i-1);
                tile.MinWidth=0;tile.Padding=new Thickness(0);tile.Margin=M(4,0,4);
                tiles[i-1]=tile;
                tile.Background=locked?Brushes.Black:surface;
                AutomationProperties.SetAutomationId(tile,"CharacterStage"+i);
                AutomationProperties.SetItemStatus(tile,state);
                var content=new StackPanel();
                UIElement mini;
                if(locked)mini=MysteryCard(58);
                else{
                    var image=new Image{Source=CharacterArt.Still(CharacterArt.Key(c.Angel,level),true),
                        Width=58,Height=58,Margin=M(0,0,0,6)};
                    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);mini=image;
                }
                Put(content,mini);((FrameworkElement)mini).Margin=M(0,0,0,3);
                var number=Put(content,Row());number.HorizontalAlignment=HorizontalAlignment.Center;
                var labelColor=locked?B("#D1C6AF"):muted;
                if(!Evolved)Put(number,IconText(locked?"\uE72E":"\uE73E",locked?labelColor:tone,12)).Margin=M(0,0,5);
                Put(number,Text(level.ToString("00"),12.5,labelColor,true));
                tile.Content=content;
            }
            return opened;
        }
        void CharacterPage(Panel body){
            var c=S.Character;
            if(!Evolved)body.Margin=M(40,20,40,12);
            displayedXP=c.XP;
            if(!c.BranchChosen){ChoosePath(body);return;}
            if(characterPreview<=c.Stage)characterPreview=0;
            int stage=characterPreview>0?characterPreview:Evolved?themeStage:DisplayedForm;
            var tone=Evolved?branchText:PathColor(c.Angel);
            var commands=PageTitle(body,Lang.T("Персонаж"));
            Action updatePaths=null;
            if(c.BothCompleted)updatePaths=CompletedPathSelector(commands,c);
            else if(c.CanChangePath)NextPathButton(commands,c);
            // The theme switch belongs to the selected character. Give it a
            // fixed row that survives XP refreshes and local form previews.
            var paper=GridOf(-.468,-.532);
            AutomationProperties.SetAutomationId(paper,"CharacterCard");
            if(Evolved)IllustratedFrame(body,paper).Height=302;
            else Put(body,Box(paper,surface,16,0,edge)).Height=302;
            var portrait=Put(paper,new Grid());
            var info=Put(paper,new Grid{Margin=M(32,0,32)},1);
            info.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            info.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var detail=Put(info,new StackPanel{VerticalAlignment=VerticalAlignment.Center});
            AutomationProperties.SetAutomationId(detail,"CharacterDetails");
            var footer=Put(info,new StackPanel{Margin=M(0,0,0,6)});
            Grid.SetRow(footer,1);
            Put(footer,new Border{Background=Mix(surface,ink,.17),Height=1,SnapsToDevicePixels=true});
            Put(footer,ProgressControl(true));
            var tiles=new Button[CharacterProgress.Stages];
            var opened=EvolutionStrip(body,tiles,tone);
            int current=c.Stage;
            updateCharacterXP=delegate{
                if(updatePaths==null && c.BothCompleted)status=Lang.T("Обе ветки открыты. У каждой свой опыт и облик.");
                if(current!=c.Stage || (updatePaths!=null)!=c.BothCompleted){Draw();return;}
                if(updatePaths!=null)updatePaths();
                opened.ToolTip=RecordHint(c);
                CharacterDetails(detail,stage,tone);
            };
            showCharacter=level=>{
                stage=level;
                portrait.Children.Clear();
                Portrait(portrait,stage);
                CharacterDetails(detail,stage,tone);
                int selected=DisplayedForm;
                for(int i=1;i<=tiles.Length;i++){
                    var tile=tiles[i-1];
                    tile.BorderThickness=new Thickness(i==stage?2:1);
                    tile.BorderBrush=i==stage?tone:i==selected?Mix(surface,tone,.65):edge;
                    if(i>current)continue;
                    tile.Background=i==selected?Mix(surface,tone,.11):surface;
                    string state=Lang.T(i==selected?"Выбрано":"Открыта");
                    AutomationProperties.SetItemStatus(tile,state);
                    tile.ToolTip=AutomationProperties.GetName(tile)+"\n"+state;
                }
            };
            showCharacter(stage);
            if(Evolved)return;
            var guide=Put(body,GridOf(0,-1));guide.Margin=M(0,20);
            Put(guide,IconText("\uE946",muted,15)).VerticalAlignment=VerticalAlignment.Top;
            var caption=Put(guide,new StackPanel{Margin=M(9,-2,0,0)},1);
            Put(caption,Text(Lang.T("За расход 1% пятичасового лимита вы получаете 1 XP. Учитываются все профили."),13,muted)).TextWrapping=TextWrapping.Wrap;
            var note=Put(caption,Text(Lang.T(c.BothCompleted?"Обе ветки открыты. У каждой свой опыт и облик.":
                c.CompletedXP(!c.Angel)>0?"На 10-й стадии откроется свободная смена веток.":"Сменить ветку можно на 10-й стадии."),13,muted));
            note.TextWrapping=TextWrapping.Wrap;note.Margin=M(0,2);
        }
    }
}
