using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Orbit {
    sealed partial class Shell {
        // Sorting is a view preference, independent of the order bound to the number keys.
        void ChangeOrder(ProfileOrder order){
            if(busy || O.Order==order)return;
            var old=O.Order;
            O.Order=order;
            try{db.Save();}catch{O.Order=old;throw;}
            scroll=0;Draw();
        }
        void TogglePin(Profile profile){
            if(busy || !S.Profiles.Contains(profile))return;
            profile.Pinned=!profile.Pinned;
            try{db.Save();}catch{profile.Pinned=!profile.Pinned;throw;}
            scroll=profile.Pinned && !ProfileDisplay.WeeklyExhausted(profile)?0:view.VerticalOffset;
            Draw();
        }
        Button PinButton(Profile profile,Brush pinColor){
            var action=profile.Pinned?Lang.T("Открепить"):Lang.T("Закрепить");
            var btn=Btn("",()=>TogglePin(profile),3,"",32,action+Lang.T(" профиль"));
            btn.Padding=new Thickness(3);
            AutomationProperties.SetName(btn,action+Lang.T(" профиль"));
            AutomationProperties.SetItemStatus(btn,profile.Pinned?Lang.T("Закреплён"):"");
            btn.Content=Art.Pin(profile.Pinned?pinColor:muted,profile.Pinned);
            btn.MouseEnter+=delegate{btn.Background=raised;};
            btn.MouseLeave+=delegate{btn.Background=Brushes.Transparent;};
            return btn;
        }
        static ControlTemplate OrderItemTemplate(Brush hover){
            var template=new ControlTemplate(typeof(MenuItem));
            var frame=new FrameworkElementFactory(typeof(Border));
            frame.Name="item";
            frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            frame.SetValue(Border.PaddingProperty,new Thickness(11,8,11,8));
            frame.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            var contents=new FrameworkElementFactory(typeof(ContentPresenter));
            contents.SetValue(ContentPresenter.ContentSourceProperty,"Header");
            frame.AppendChild(contents);template.VisualTree=frame;
            var highlight=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};
            highlight.Setters.Add(new Setter(Border.BackgroundProperty,hover,"item"));
            template.Triggers.Add(highlight);
            return template;
        }
        ContextMenu sortMenu;
        ContextMenu MakeSortMenu(Button anchor){
            var menu=new ContextMenu{PlacementTarget=anchor,Placement=PlacementMode.Bottom,
                HorizontalOffset=anchor.ActualWidth-213,VerticalOffset=4,MinWidth=213,HasDropShadow=true};
            var panel=new FrameworkElementFactory(typeof(StackPanel));
            panel.SetValue(StackPanel.IsItemsHostProperty,true);
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty,surface);
            border.SetValue(Border.BorderBrushProperty,Mix(surface,ink,.25));
            border.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            border.SetValue(Border.PaddingProperty,new Thickness(5));
            border.AppendChild(panel);
            menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=border};
            var template=OrderItemTemplate(raised);
            for(int i=0;i<ProfileDisplay.OrderLabels.Length;i++){
                var order=(ProfileOrder)i;
                bool chosen=order==O.Order;
                var label=Lang.T(ProfileDisplay.OrderLabels[i]);
                var row=GridOf(-1,23);
                Put(row,Text(label,14,ink,chosen));
                if(chosen)Put(row,IconText("\uE73E",PrintAccent,14),1).HorizontalAlignment=HorizontalAlignment.Right;
                var item=new MenuItem{Header=row,Template=template,ToolTip=Lang.T(ProfileDisplay.OrderHints[i])};
                AutomationProperties.SetName(item,label);
                AutomationProperties.SetItemStatus(item,chosen?Lang.T("Выбрано"):"");
                item.Click+=delegate{menu.IsOpen=false;RunSafe(()=>ChangeOrder(order));};
                menu.Items.Add(item);
            }
            menu.Closed+=delegate{if(sortMenu==menu)sortMenu=null;};
            return menu;
        }
        Button SortButton(){
            int i=(int)O.Order;
            if(i<0||i>=ProfileDisplay.OrderLabels.Length)i=0;
            string label=Lang.T(ProfileDisplay.OrderLabels[i]);
            Button button=null;
            button=Btn("",()=>{
                if(sortMenu!=null)sortMenu.IsOpen=false;
                sortMenu=MakeSortMenu(button);sortMenu.IsOpen=true;
            },3,"",28,Lang.T("Сортировка · ")+Lang.T(ProfileDisplay.OrderHints[i])+"\n"+
                Lang.T("Профили с остатком 0% за 7 дней свёрнуты внизу списка и скрыты с панели."));
            button.HorizontalAlignment=HorizontalAlignment.Right;
            button.Padding=new Thickness(8,0,2,0);
            AutomationProperties.SetName(button,Lang.T("Сортировка · ")+label);
            var content=Row();
            Put(content,IconText("\uE8CB",muted,13)).Margin=M(0,0,7);
            Put(content,Text(label,13,ink,true));
            Put(content,IconText("\uE70D",muted,10)).Margin=M(8);
            button.Content=content;
            return button;
        }

        // Fit to the rendered content when the page or number of rows changes.
        // Leave manual resizes alone during background refresh and clock ticks.
        string fittedLayout="";
        internal static double ContentHeight(double content,double chrome,double available,bool profiles){
            double cap=Math.Max(1,available-24);
            double wanted=profiles?Math.Ceiling(content+chrome+2):740;
            return Math.Min(cap,Math.Max(475,wanted));
        }
        void ScheduleHeight(){
            if(!O.AutoHeight){fittedLayout="";return;}
            if(busy || !IsVisible || WindowState!=WindowState.Normal)return;
            bool welcome=Page==0 && NeedsSide;
            string layout=welcome?"welcome":Page==0?("profiles/"+S.Profiles.Count+"/"+O.Dense+"/"+other+
                "/"+weeklyExhaustedCount+"/"+showWeeklyExhausted):"preferences";
            if(Evolved)layout+="/evolution/"+(themeStage>=9?9:themeStage>=5?5:1);
            if(layout==fittedLayout)return;
            var current=view;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if(!O.AutoHeight || busy || view!=current || !IsVisible || WindowState!=WindowState.Normal ||
                    layout==fittedLayout)return;
                current.UpdateLayout();
                var body=current.Content as FrameworkElement;
                if(body==null || current.ActualHeight<=0 || body.DesiredSize.Height<=0)return;
                IntPtr handle=new WindowInteropHelper(this).Handle;
                Windows.Rect rect;
                if(handle==IntPtr.Zero || !Windows.GetWindowRect(handle,out rect))return;
                var work=Forms.Screen.FromHandle(handle).WorkingArea;
                var source=PresentationSource.FromVisual(this);
                double scale=source==null?1:source.CompositionTarget.TransformToDevice.M22;
                double available=work.Height/scale;
                double height=ContentHeight(body.DesiredSize.Height,ActualHeight-current.ActualHeight,available,Page==0 && !welcome);
                double y=fittedLayout==""?work.Top+(work.Height-height*scale)/2:rect.T;
                y=Math.Max(work.Top+10*scale,Math.Min(y,work.Bottom-(height+10)*scale));
                MinHeight=Math.Min(475,Math.Max(1,available-24));
                if(!Double.IsNaN(Top) && Math.Abs(y-rect.T)>1)Top+=(y-rect.T)/scale;
                if(Math.Abs(Height-height)>.5)Height=height;
                fittedLayout=layout;
            }));
        }
    }
}
