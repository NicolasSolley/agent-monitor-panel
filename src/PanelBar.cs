using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shape=System.Windows.Shapes.Path;

partial class PanelWindow {
    readonly PanelFold panelFold=new();
    Grid fullPanel;
    DockPanel head;
    Border expandButton,collapseButton,headerRule;
    Shape tabArrow;
    TabStatus? paintedStatus;
    bool isMini,swappingBar,movingPanel;
    SettingsPlacement.FoldAnchor anchor;
    Point? tabOrigin;
    Size expandedSize;
    double savedOffset;

    Grid PanelBody(){
        fullPanel=ResizeFrame();
        // The whole visible tab remains clickable, including the portions
        // that would otherwise overlap resize grips at the screen edges.
        collapseButton=PanelButton(Symbol("M0,6 L6,0 12,6",Muted,2.1),"Collapse panel",()=>ToggleBar(true));
        collapseButton.Width=SettingsPlacement.TabWidth-2;
        collapseButton.Height=SettingsPlacement.TabHeight-2;
        fullPanel.Children.Add(collapseButton);
        tabArrow=Symbol("M0,0 L6,6 12,0",Muted,2.1);
        tabArrow.IsVisibleChanged+=(s,e)=>UpdateTabPulse();
        expandButton=PanelButton(tabArrow,"Expand panel",()=>ToggleBar(false));
        paintedStatus=null;
        UpdateTabArrow();
        expandButton.Width=expandButton.Height=double.NaN;
        expandButton.CornerRadius=new CornerRadius(16);
        Explain(expandButton,"Open the panel or drag this button to move it.");
        // Treat a short press as a click, and a drag as a move, never both.
        Point start=default;
        expandButton.PreviewMouseLeftButtonDown+=(s,e)=>{
            start=e.GetPosition(expandButton);
            expandButton.CaptureMouse();
        };
        expandButton.MouseMove+=(s,e)=>{
            if(!expandButton.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed)return;
            var d=e.GetPosition(expandButton)-start;
            if(Math.Abs(d.X)<SystemParameters.MinimumHorizontalDragDistance &&
               Math.Abs(d.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            expandButton.ReleaseMouseCapture();
            MovePanel();
        };
        expandButton.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(expandButton.IsMouseCaptured){
                expandButton.ReleaseMouseCapture();
                if(!expandButton.IsMouseOver)e.Handled=true;
            }
        };
        fullPanel.Visibility=isMini?Visibility.Collapsed:Visibility.Visible;
        expandButton.Visibility=isMini?Visibility.Visible:Visibility.Collapsed;
        if(tabOrigin==null)ResetAnchor();
        else AlignArrow();
        return new Grid{Children={fullPanel,expandButton}};
    }
    Rect PanelBounds(Rect area){
        if(isMini || movingPanel || resizeDrag!=null || tabOrigin is not Point p)return area;
        var bounds=anchor.Available(p,area);
        // The monitor or taskbar may have moved while the panel was open.
        return bounds.Width<SettingsPlacement.PanelMinWidth || bounds.Height<SettingsPlacement.PanelMinHeight
            ?area:bounds;
    }
    void ResetAnchor(){
        tabOrigin=null;
        var area=PanelWorkArea();
        var box=new Rect(Left,Top,Width,isMini?Height:ActualHeight);
        anchor=isMini?SettingsPlacement.FoldAnchor.ForTab(box,area):SettingsPlacement.FoldAnchor.ForPanel(box,area);
        AlignArrow();
    }
    void AlignArrow(){
        var dock=anchor.Bottom?Dock.Bottom:Dock.Top;
        DockPanel.SetDock(head,dock);
        DockPanel.SetDock(headerRule,dock);
        // Move the row within its existing height when the tab is flush
        // with the taskbar. Changing that height would resize the panel.
        double outer=anchor.Inset+2,inner=18-outer;
        head.Margin=new Thickness(anchor.Right?15:SettingsPlacement.TabWidth,
            anchor.Bottom?inner:outer,anchor.Right?SettingsPlacement.TabWidth:9,anchor.Bottom?outer:inner);
        collapseButton.HorizontalAlignment=anchor.Right?HorizontalAlignment.Right:HorizontalAlignment.Left;
        collapseButton.VerticalAlignment=anchor.Bottom?VerticalAlignment.Bottom:VerticalAlignment.Top;
        collapseButton.Margin=new Thickness(1,anchor.Inset+1,1,anchor.Inset+1);
        // Flip both chevrons when a dragged tab opens upwards.
        tabArrow.RenderTransformOrigin=collapseButton.RenderTransformOrigin=new Point(.5,.5);
        tabArrow.RenderTransform=collapseButton.RenderTransform=anchor.Bottom?new ScaleTransform(1,-1):Transform.Identity;
    }
    void UpdateTabArrow(){
        if(paintedStatus==panelFold.Status)return;
        var (label,color)=panelFold.Status switch {
            TabStatus.NeedsYou=>("Needs you",Light?"#846000":"#FFDA52"),
            TabStatus.Working=>("Working",Light?"#155DB4":"#69B4FF"),
            TabStatus.Done=>("Done",Light?"#116A40":"#61DDA0"),
            _=>("Idle",Muted)
        };
        tabArrow.Stroke=Paint(color);
        System.Windows.Automation.AutomationProperties.SetItemStatus(expandButton,label);
        paintedStatus=panelFold.Status;
    }
    void UpdateTabPulse(){
        // Keep the arrow legible throughout the pulse. Do not restart its
        // animation clock when polling or receiving another background event.
        bool pulse=tabArrow.IsVisible && panelFold.NeedsAttention &&
            WindowState!=WindowState.Minimized && SystemParameters.ClientAreaAnimation &&
            !SystemParameters.HighContrast;
        if(pulse==tabArrow.HasAnimatedProperties)return;
        if(!pulse){
            tabArrow.BeginAnimation(UIElement.OpacityProperty,null);
            return;
        }
        var fade=new DoubleAnimation(1,.34,TimeSpan.FromMilliseconds(750)){
            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
        };
        Timeline.SetDesiredFrameRate(fade,20);
        tabArrow.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    void MovePanel(){
        movingPanel=true;
        try{
            DragMove();
            ResetAnchor();
            KeepPanelOnScreen();
            Save();
        }catch(InvalidOperationException){}
        finally{movingPanel=false;}
    }
    void ToggleBar(bool collapse){
        if(settingsWindow!=null)CloseSettings();
        // Establish a baseline even if clicked before the first polling cycle.
        panelFold.ShouldCollapse(opt,current.rows,Environment.TickCount64);
        panelFold.SetManual(collapse);
        ShowTab(collapse);
        (collapse?expandButton:collapseButton).Focus();
    }
    void UpdateBar()=>UpdateBarAt(Environment.TickCount64);
    void UpdateBarAt(long now){
        if(movingPanel || resizeDrag!=null || expandButton.IsMouseCaptured)return;
        bool collapse=panelFold.ShouldCollapse(opt,current.rows,now);
        if(settingsWindow!=null || (!isMini && Mouse.Captured!=null))return;
        ShowTab(collapse);
    }
    void ShowTab(bool collapse){
        // A session can disappear without opening the panel. Keep the arrow
        // current even when there is no window transition.
        if(collapse){
            UpdateTabArrow();
            UpdateTabPulse();
        }
        if(collapse==isMini || swappingBar)return;
        var area=PanelWorkArea();
        var before=new Rect(Left,Top,ActualWidth,ActualHeight);
        var target=collapse?anchor.Tab(before):anchor.Panel(before.TopLeft,expandedSize,area);
        swappingBar=true;
        try{
            if(collapse){
                expandedSize=before.Size;
                tabOrigin=null;
                savedOffset=scroll.VerticalOffset;
                list.Children.Clear();times.Clear();last=null;
            }else tabOrigin=before.TopLeft;
            isMini=collapse;
            fullPanel.Visibility=collapse?Visibility.Collapsed:Visibility.Visible;
            expandButton.Visibility=collapse?Visibility.Visible:Visibility.Collapsed;
            ApplyPanelSize(area);
            Left=target.X;Top=target.Y;
            if(!collapse){
                Render();
                if(panelFold.NeedsAttention)scroll.ScrollToTop();
                else scroll.ScrollToVerticalOffset(savedOffset);
            }
        }finally{swappingBar=false;}
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            if(!IsLoaded || isMini!=collapse)return;
            FitPanelContent(PanelWorkArea());
            KeepPanelOnScreen();
        }));
    }
}
