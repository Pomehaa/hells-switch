using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

namespace Orbit {
    sealed partial class Shell {
        // Remember the previous palette of the opposite brightness, including manual colours.
        SavedPalette CapturePalette(){
            return new SavedPalette{Index=SelectedStyle,Background=O.Background,Surface=O.Surface,Ink=O.Ink,Accent=O.Accent};
        }
        bool IsDark {get{return Light(bg)<Light(ink);}}
        static bool DarkPalette(SavedPalette palette){
            var set=sets[palette.Index];
            return Light(B(Valid(palette.Background)?palette.Background:set[1]))<
                Light(B(Valid(palette.Ink)?palette.Ink:set[3]));
        }
        void ApplyPalette(SavedPalette selection){
            O.Graphite=selection.Index==5;
            O.Night=selection.Index==6;
            O.Theme=O.Graphite||O.Night?0:selection.Index;
            O.Accent=Valid(selection.Accent)?selection.Accent:"";
            O.Surface=Valid(selection.Surface)?selection.Surface:"";
            O.Background=Valid(selection.Background)?selection.Background:"";
            O.Ink=Valid(selection.Ink)?selection.Ink:"";
        }
        void ChoosePalette(SavedPalette palette){
            if(busy)return;
            ChangeSettings(delegate{
                var saved=CapturePalette();
                if(DarkPalette(saved)!=DarkPalette(palette))O.OtherPalette=saved;
                if(BranchChosen)O.ProgressStyle=false;
                ApplyPalette(palette);
            });
        }
        void SetMode(bool dark){
            if(busy||dark==IsDark)return;
            var target=Evolved && DarkPalette(CapturePalette())==dark?CapturePalette():O.OtherPalette;
            if(target==null||target.Index<0||target.Index>=sets.Length||DarkPalette(target)!=dark)
                target=new SavedPalette{Index=dark?6:0};
            ChoosePalette(target);
        }
        // A running operation can be writing settings. Keep the last click in the window
        // until that operation releases the store. A theme click must never cancel a refresh.
        bool? pendingDark;
        void ApplyPendingTheme(){
            if(!pendingDark.HasValue || busy)return;
            bool dark=pendingDark.Value;
            pendingDark=null;
            RunSafe(()=>SetMode(dark));
        }
        void PaintModes(StackPanel row){
            for(int i=0;i<row.Children.Count;i++){
                var button=(Button)row.Children[i];
                bool dark=i==1,chosen=(pendingDark??IsDark)==dark;
                bool waiting=chosen && pendingDark.HasValue;
                string label=AutomationProperties.GetName(button);
                string state=waiting?Lang.T("Тема сменится после завершения операции."):chosen?Lang.T("Выбрана"):"";
                button.Background=waiting?accent:chosen?ink:Brushes.Transparent;
                button.Content=Art.ModeIcon(dark,waiting?onAccent:chosen?bg:ink);
                button.ToolTip=waiting?label+" · "+state:Evolved && !chosen?label+" · "+Lang.T("Обычное оформление"):label;
                AutomationProperties.SetItemStatus(button,state);
            }
        }
        FrameworkElement Modes(){
            var row=Row();
            for(int i=0;i<2;i++){
                bool dark=i==1;
                var label=dark?Lang.T("Тёмная тема"):Lang.T("Светлая тема");
                var option=Put(row,new Button{Template=ButtonStyle(),Cursor=Cursors.Hand,
                    Width=38,Height=32,Padding=new Thickness(0),BorderThickness=new Thickness(0)});
                AutomationProperties.SetName(option,label);
                option.Click+=delegate{
                    if(!busy){RunSafe(()=>SetMode(dark));return;}
                    pendingDark=dark==IsDark?(bool?)null:dark;
                    PaintModes(row);
                };
            }
            PaintModes(row);
            var frame=Box(row,Mix(bg,ink,IsDark?.103:.080),10,3);
            frame.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(frame,Lang.T("Режим оформления"));
            return frame;
        }
        void BrandLockup(Panel group){
            Put(group,Evolved?BranchLogo():Logo(50));
            var words=Put(group,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=M(10,0,0,1)});
            TextOptions.SetTextRenderingMode(words,TextRenderingMode.Grayscale);
            var title=Put(words,Heavy(Art.TitleLine,22,ink));title.FontWeight=FontWeights.ExtraBold;
            var second=Put(words,Heavy("Switch",18,ink));second.FontWeight=FontWeights.Bold;
            second.Margin=M(0,-6);
            var limit=new Size(double.PositiveInfinity,double.PositiveInfinity);
            title.Measure(limit);second.Measure(limit);
            if(second.DesiredSize.Width>0){
                var match=title.DesiredSize.Width/second.DesiredSize.Width;
                second.LayoutTransform=new ScaleTransform(Math.Max(.95,Math.Min(1.07,match)),1);
            }
            AutomationProperties.SetName(group,Art.Product);
        }
    }
}
