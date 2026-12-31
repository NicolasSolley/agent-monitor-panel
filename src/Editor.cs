using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Automation;
using Ellipse=System.Windows.Shapes.Ellipse;

partial class PanelWindow {
    // Settings buttons highlight on hover. Only setting and widget names show help.
    Border Btn(UIElement icon,string tip,Action fn) {
        var b=PanelButton(icon,tip,fn);
        b.MouseEnter+=(s,e)=>b.Background=Paint(Hover);
        b.MouseLeave+=(s,e)=>b.Background=Brushes.Transparent;
        return b;
    }
    Border Cell(UIElement child,string tip,Action fn,bool active){
        var b=Btn(child,tip,fn);
        b.Width=Double.NaN;b.Height=Double.NaN;b.CornerRadius=new CornerRadius(6);
        b.Padding=new Thickness(5,6,5,6);b.Margin=new Thickness(1);
        var baseBrush=active?Paint(palette.Soft):Brushes.Transparent;
        b.Background=baseBrush;
        if(active){
            b.BorderThickness=new Thickness(1);b.BorderBrush=Paint(palette.Edge);
            b.Padding=new Thickness(4,5,4,5);
            b.MouseEnter+=(s,e)=>b.Background=baseBrush;
        }
        b.MouseLeave+=(s,e)=>b.Background=baseBrush;
        return b;
    }
    Border Word(string label,string tip,Action fn,bool active){
        var t=Text(label,12,active?palette.OnSoft:Fg,true);t.HorizontalAlignment=HorizontalAlignment.Center;
        return Cell(t,tip,fn,active);
    }
    Border Segments(string[] choices,int selected,Action<int> set,string setting=null){
        var g=new UniformGrid{Rows=1,Columns=choices.Length};
        for(int i=0;i<choices.Length;i++){
            int idx=i;
            var choice=Word(choices[i],choices[i],()=>set(idx),idx==selected);
            Explain(choice,SettingDescription(setting??choices[i]));
            g.Children.Add(choice);
        }
        return new Border{Child=g,CornerRadius=new CornerRadius(8),Padding=new Thickness(2),Background=Paint(Light?Surface:"#29292E")};
    }
    void DisplayRow(StackPanel parent,string name,FrameworkElement control,string description=null){
        var row=new Grid{Margin=new Thickness(4,3,4,3)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(32,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(68,GridUnitType.Star)});
        var label=Para(name,12.5,Fg);label.Margin=new Thickness(0,0,6,0);
        ExplainLabel(label,description??SettingDescription(name));
        Grid.SetColumn(control,1);row.Children.Add(label);row.Children.Add(control);
        parent.Children.Add(row);
    }
    void Choose(StackPanel parent,string name,string[] labels,int value,Action<int> set){
        var choices=Segments(labels,value,i=>{set(i);Change();},name);
        if(tab!=2){
            DisplayRow(parent,name,choices);
        }else{
            var t=Text(name,12.5,Fg,true);t.Margin=new Thickness(3,9,0,6);parent.Children.Add(t);
            ExplainLabel(t,SettingDescription(name));
            parent.Children.Add(choices);
        }
    }
    void Switch(StackPanel parent,string name,bool on,Action<bool> set,Action refresh=null) {
        var line=new DockPanel();
        var toggle=new Border{Background=Paint(on?palette.Fill:(Light?"#8492A4":"#555760")),CornerRadius=new CornerRadius(12),Width=32,Height=18,
          Child=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(8),Background=Paint(on?palette.OnFill:"#FFFFFF"),Margin=new Thickness(2,0,2,0),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left}};
        if(on)OutlineControl(toggle);
        var label=Text(name,12.5,Fg,false);
        ExplainLabel(label,SettingDescription(name));
        Right(line,toggle);line.Children.Add(label);
        var cell=Cell(line,name+(on?" on":" off"),()=>{set(!on);if(refresh!=null)refresh();else Change();},false);
        Explain(cell,SettingDescription(name));
        parent.Children.Add(cell);
    }
    void ChangeFrame(){
        // Keep both window surfaces and live rows in place while changing the outline.
        SavePreferences();
        panelGlass.Refresh();
        settingsGlass?.Refresh();
        if(settingsScroll==null)return;
        double offset=settingsScroll.VerticalOffset;
        settingsScroll.Content=Editor();
        FitSettings();
        settingsScroll.ScrollToVerticalOffset(offset);
    }
    sealed class WidgetDrag {
        public StackPanel Rows;
        public Border Source;
        public int Widget,From,Target;
        public double StartY;
        public bool Moving;
    }
    WidgetDrag widgetDrag;
    readonly Border[] widgetHandles=new Border[PanelOptions.Names.Length];

    void UpdateWidgetDrag(Point point){
        var d=widgetDrag;
        if(d==null)return;
        double dy=point.Y-d.StartY;
        if(!d.Moving){
            if(Math.Abs(dy)<SystemParameters.MinimumVerticalDragDistance)return;
            d.Moving=true;
            Panel.SetZIndex(d.Source,1);
            d.Source.Background=Paint(Surface);
            d.Source.BorderBrush=Paint(Accent);
        }
        // Keep each slot in place for hit testing. Only its contents move during the drag.
        double top=VisualTreeHelper.GetOffset(d.Source).Y;
        double height=d.Source.ActualHeight;
        double y=Math.Max(0,Math.Min(top+dy,d.Rows.ActualHeight-height));
        ((TranslateTransform)d.Source.RenderTransform).Y=y-top;
        int target=0;
        foreach(Border row in d.Rows.Children){
            if(y+height/2<VisualTreeHelper.GetOffset(row).Y+row.ActualHeight)break;
            target++;
        }
        if(target!=d.Target){
            d.Target=target;
            for(int i=0;i<d.Rows.Children.Count;i++){
                if(i==d.From)continue;
                var shift=(TranslateTransform)d.Rows.Children[i].RenderTransform;
                double next=i<d.From && i>=target?height:i>d.From && i<=target?-height:0;
                if(shift.Y==next && !shift.HasAnimatedProperties)continue;
                double before=shift.Y;
                shift.Y=next;
                if(SystemParameters.ClientAreaAnimation)
                    shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(before,next,TimeSpan.FromMilliseconds(100)){
                        FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            }
        }
        // Scroll only if the dragged row would leave the settings viewport.
        var pos=d.Source.TranslatePoint(new Point(),settingsScroll);
        if(pos.Y<0 || pos.Y+height>settingsScroll.ViewportHeight)d.Source.BringIntoView();
    }
    void EndWidgetDrag(bool commit){
        var d=widgetDrag;
        if(d==null)return;
        widgetDrag=null;
        if(d.Source.IsMouseCaptured)d.Source.ReleaseMouseCapture();
        foreach(Border row in d.Rows.Children)row.RenderTransform=new TranslateTransform();
        Panel.SetZIndex(d.Source,0);
        d.Source.BorderBrush=null;
        d.Source.Background=d.Source.IsMouseOver?Paint(Hover):Brushes.Transparent;
        if(commit && d.Moving && opt.MoveWidget(d.Widget,d.Target))Change();
    }
    void EnableReorder(StackPanel rows,Border row,int widget){
        widgetHandles[widget]=row;
        row.RenderTransform=new TranslateTransform();
        row.Cursor=Cursors.Hand;
        row.Focusable=true;
        row.Background=Brushes.Transparent;
        row.CornerRadius=new CornerRadius(8);
        row.BorderThickness=new Thickness(1);
        AutomationProperties.SetName(row,"Reorder "+PanelOptions.Names[widget]);
        AutomationProperties.SetHelpText(row,"Drag the row or use the up and down keys.");
        row.MouseEnter+=(s,e)=>{if(widgetDrag==null)row.Background=Paint(Hover);};
        row.MouseLeave+=(s,e)=>{if(widgetDrag==null || widgetDrag.Source!=row)row.Background=Brushes.Transparent;};
        // The remove button handles its own press before this bubbles to the row.
        row.MouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;
            row.Focus();
            int from=rows.Children.IndexOf(row);
            if(row.CaptureMouse())widgetDrag=new WidgetDrag{Rows=rows,Source=row,Widget=widget,
                StartY=e.GetPosition(rows).Y,From=from,Target=from};
        };
        row.MouseMove+=(s,e)=>{if(row.IsMouseCaptured)UpdateWidgetDrag(e.GetPosition(rows));};
        row.MouseLeftButtonUp+=(s,e)=>{
            if(!row.IsMouseCaptured)return;
            e.Handled=true;
            UpdateWidgetDrag(e.GetPosition(rows));
            EndWidgetDrag(true);
        };
        row.LostMouseCapture+=(s,e)=>{if(widgetDrag!=null && widgetDrag.Source==row)EndWidgetDrag(false);};
        row.KeyDown+=(s,e)=>{
            if(!row.IsKeyboardFocused || widgetDrag!=null || (e.Key!=Key.Up && e.Key!=Key.Down))return;
            e.Handled=true;
            if(opt.MoveWidget(widget,opt.Order.IndexOf(widget)+(e.Key==Key.Up?-1:1))){
                Change();
                widgetHandles[widget].Focus();
                widgetHandles[widget].BringIntoView();
            }
        };
    }
    void AddWidget(int n){
        if(opt.Has(n))return;
        opt.Order.Add(n);
        Change();
        var row=widgetHandles[n];
        if(row==null)return;
        row.BringIntoView();
        if(!SystemParameters.ClientAreaAnimation)return;
        var highlight=new SolidColorBrush(((SolidColorBrush)Paint(palette.Soft)).Color);
        row.Background=highlight;
        highlight.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(850)){
            BeginTime=TimeSpan.FromMilliseconds(200)});
    }
    void WidgetLine(StackPanel parent,int n){
        var line=new DockPanel{Margin=new Thickness(3,4,0,4)};
        string name=PanelOptions.Names[n];
        var row=new Border{Child=line};
        if(!opt.Has(n)) {
            var add=Word("+ Add","Add "+name,()=>AddWidget(n),true);add.Width=57;
            Explain(add,"Add "+name+" to the bottom of your panel.");
            Right(line,add);
        } else if(opt.Order.Count>1){
            var remove=Btn(Symbol("M0,0 L9,9 M0,9 L9,0",Muted,1.4),"Remove "+name,()=>{
                opt.Order.Remove(n);opt.Folded.Remove(n);Change();
            });
            Explain(remove,"Remove "+name+" from the panel. You can add it again below.");
            Right(line,remove);
            var dots=new UniformGrid{Rows=3,Columns=2,Width=14,Height=20,Margin=new Thickness(9,0,10,0)};
            Explain(dots,"Drag anywhere on this row to reorder");
            for(int i=0;i<6;i++)dots.Children.Add(new Ellipse{Width=3.5,Height=3.5,Fill=Paint(Muted)});
            Right(line,dots);
            line.Margin=new Thickness(5,5,0,5);
            EnableReorder(parent,row,n);
        }
        var text=new StackPanel();
        var label=Text(name,13,Fg,true);
        ExplainLabel(label,SettingDescription(name));
        text.Children.Add(label);
        var hint=Text(PanelOptions.Hints[n],11.5,Muted,false);hint.Margin=new Thickness(0,2,3,0);text.Children.Add(hint);
        line.Children.Add(text);parent.Children.Add(row);
    }
    void WidgetSection(StackPanel parent,string heading){
        parent.Children.Add(new Border{Height=1,Margin=new Thickness(3,5,3,1),Background=Paint(Rule)});
        parent.Children.Add(Caption(heading));
    }
    void EmptyBehavior(StackPanel parent,int widget){
        string name=PanelOptions.Names[widget];
        var labels=widget==1?new[]{"Show","Collapse","Hide"}:new[]{"Show","Collapse"};
        int selected=widget==1 && opt.HideEmptyWaiting?2:opt.AutoCollapse.Contains(widget)?1:0;
        var choices=Segments(labels,selected,i=>{
            if(i==selected)return;
            if(widget==1)opt.HideEmptyWaiting=i==2;
            opt.Folded.Remove(widget);
            opt.AutoCollapse.Remove(widget);
            if(i==1)opt.AutoCollapse.Add(widget);
            Change();
        });
        var buttons=((UniformGrid)choices.Child).Children;
        for(int i=0;i<buttons.Count;i++){
            var b=(Border)buttons[i];
            string description=labels[i]+" "+name+" when empty";
            Explain(b,EmptyDescription(labels[i]));
            AutomationProperties.SetName(b,description);
        }
        DisplayRow(parent,name,choices,widget==1?
            "Show an empty section, keep just the heading or hide it completely. A new request always opens it.":
            "Keep Sessions visible when empty or collapse it to its heading until activity returns.");
    }
    TextBlock Caption(string s){
        var t=Text(s,11,Accent,true);t.Margin=new Thickness(3,11,0,2);
        Explain(t,SettingDescription(s));return t;
    }
    bool HooksPresent(){
        try {
            var file=reader.CodexHooksFile;
            if(!File.Exists(file))return false;
            return File.ReadAllText(file).IndexOf("agent-monitor.exe",StringComparison.OrdinalIgnoreCase)>=0;
        } catch{return false;}
    }
    void ConnectCodex(){
        string note="Connect Agent Monitor to Codex for live approvals and turn changes?\n\nThis adds command hooks to your user .codex\\hooks.json and backs up an existing file. Session titles, project paths and short summaries may be stored locally. Review the new hooks in Codex before using them.";
        if(MessageBox.Show(settingsWindow??this,note,"Connect Codex",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        try {
            string path=Path.Combine(data,"bin","agent-monitor.exe");
            using(var hash=SHA256.Create())using(var f=File.OpenRead(path)){
                if(BitConverter.ToString(hash.ComputeHash(f)).Replace("-","")!="C9C31C44BD3B325CC4B01E0B3EFE54242B21AF9B5AA525EA678A1BBF0449AE76")
                    throw new IOException("The installed Agent Monitor version has changed. Use its own Integrations menu.");
            }
            var backup=reader.CodexHooksFile+".agentmonitor-backup";
            if(File.Exists(backup))File.Copy(backup,reader.CodexHooksFile+"."+Guid.NewGuid().ToString("N")+".agentmonitor-backup",false);
            using(var p=Process.Start(new ProcessStartInfo(path,"--connect codex"){UseShellExecute=false,CreateNoWindow=true})){
                if(!p.WaitForExit(5000)||p.ExitCode!=0||!HooksPresent())throw new IOException("Check Agent Monitor's app.log before trying again.");
            }
            BuildView();
            MessageBox.Show(settingsWindow??this,"Review the Agent Monitor hooks in Codex Settings, then start a new thread.","Codex hooks added");
        } catch(Exception ex){ MessageBox.Show(settingsWindow??this,ex.Message,"Could not confirm connection"); }
    }
    StackPanel Editor(){
        var p=new StackPanel{Margin=new Thickness(13,0,13,8)};
        if(tab==0){
            var active=new DockPanel();
            var options=new StackPanel();
            var jump=Word("Options ↓","Jump to widget options",()=>{
                var y=options.TranslatePoint(new Point(),p).Y+p.Margin.Top+5;
                settingsScroll.ScrollToVerticalOffset(y);
            },false);
            ((TextBlock)jump.Child).Foreground=Paint(Accent);
            Explain(jump,SettingDescription("Options ↓"));
            jump.Margin=new Thickness(2,4,0,0);
            Right(active,jump);
            if(opt.Order.Count>1){
                var help=Text("Drag to reorder",11,Muted,false);
                Explain(help,SettingDescription("ON YOUR PANEL"));
                help.Margin=new Thickness(0,5,5,2);
                Right(active,help);
            }
            var heading=Caption("ON YOUR PANEL");
            heading.Margin=new Thickness(3,5,0,2);
            active.Children.Add(heading);
            p.Children.Add(active);
            var rows=new StackPanel();
            foreach(int n in opt.Order)WidgetLine(rows,n);
            p.Children.Add(rows);
            if(opt.Order.Count<PanelOptions.Names.Length){
                WidgetSection(p,"ADD WIDGETS");
                for(int i=0;i<PanelOptions.Names.Length;i++)if(!opt.Has(i))WidgetLine(p,i);
            }
            p.Children.Add(options);
            WidgetSection(options,"WIDGET OPTIONS");
            Switch(options,"Hide widget titles",opt.HideWidgetTitles,b=>opt.HideWidgetTitles=b);
            if(opt.Has(0) || opt.Has(1)){
                WidgetSection(options,"WHEN EMPTY");
                if(opt.Has(0))EmptyBehavior(options,0);
                if(opt.Has(1))EmptyBehavior(options,1);
            }
            WidgetSection(options,"SESSIONS");
            Choose(options,"Session layout",new[]{"List","Compact","Cards"},opt.Style,i=>opt.Style=i);
            Choose(options,"Sessions to show",new[]{"3","6","12","All"},opt.Rows,i=>{opt.Rows=i;expanded=false;});
            Switch(options,"Show session titles",opt.Titles,b=>opt.Titles=b);
            Switch(options,"Show time since activity",opt.ShowActivityAge,b=>opt.ShowActivityAge=b);
            Switch(options,"Show current action",opt.Details,b=>opt.Details=b);
            Switch(options,"Show finished turns in Sessions",opt.Finished,b=>opt.Finished=b);
            Switch(options,"Question and reply previews",opt.Preview,b=>opt.Preview=b);
            WidgetSection(options,"USAGE");
            Choose(options,"Limit gauges",new[]{"Detailed","Rings"},opt.Limits-1,i=>opt.Limits=i+1);
            if(opt.Agent!=1 && reader.DefaultClaudeHome)
                Switch(options,"Read Claude Desktop usage",opt.DesktopMeters,b=>opt.DesktopMeters=b);
        }else if(tab==1){
            p.Children.Add(Caption("LAYOUT"));
            Choose(p,"Appearance",new[]{"Dark","Light"},opt.Theme,i=>opt.Theme=i);
            Switch(p,"Collapse between updates",opt.CollapseBetweenUpdates,b=>opt.CollapseBetweenUpdates=b);
            DisplayRow(p,"Corners",Segments(new[]{"Rounded","Square"},opt.SquareCorners?1:0,i=>{
                if(opt.SquareCorners==(i==1))return;
                opt.SquareCorners=i==1;
                ChangeFrame();
            },"Corners"));
            Switch(p,"Hide window borders",opt.HideWindowBorders,b=>opt.HideWindowBorders=b,ChangeFrame);
            Switch(p,"Frosted glass",opt.FrostedGlass,b=>opt.FrostedGlass=b,ChangeFrame);
            if(opt.FrostedGlass && !panelGlass.Available)
                p.Children.Add(Para("Using a solid background. Glass needs Windows 11 with transparency effects enabled and high contrast off.",12,Muted));
            DisplayRow(p,"Accent color",AccentPicker());
            WidgetSection(p,"NOTIFICATIONS");
            Switch(p,"Sound when needed or done",opt.Sounds,b=>opt.Sounds=b);
        }else{
            Choose(p,"Show sessions from",new[]{"Claude Code","Codex","Both"},opt.Agent,i=>{
                opt.Agent=i;recent.Clear();prior.Clear();primed=false;expanded=false;current=new Board();Dispatcher.BeginInvoke(new Action(Tick));
            });
            p.Children.Add(Caption("LOCAL SESSIONS"));
            p.Children.Add(Para("This panel follows local Claude Code and Codex sessions for your Windows account. Regular ChatGPT and Claude chats are outside this view.",12.5,Muted));
            if(opt.Agent!=1){
                if(reader.InvalidClaudePath)p.Children.Add(Para("Set CLAUDE_CONFIG_DIR to an absolute local folder and restart the panel.",12.5,Accent));
                else if(!reader.DefaultClaudeHome)p.Children.Add(Para("Using CLAUDE_CONFIG_DIR. Automatic hook setup requires the default Claude folder.",12.5,Muted));
                else p.Children.Add(Para("For optional Claude approval alerts, reopen AgentMonitorSetup.exe.",12.5,Muted));
            }
            if(opt.Agent!=0){
                p.Children.Add(Caption("CODEX ALERTS"));
                if(reader.InvalidCodexPath)p.Children.Add(Para("Set CODEX_HOME to an absolute local folder and restart the panel.",12.5,Accent));
                else if(HooksPresent())p.Children.Add(Para("Hooks found. Review them in Codex settings to allow live approval events.",12.5,Muted));
                else if(!reader.DefaultCodexHome)p.Children.Add(Para("Using CODEX_HOME. Automatic hook setup requires the default Codex folder.",12.5,Muted));
                else if(File.Exists(Path.Combine(data,"bin","agent-monitor.exe"))){
                    p.Children.Add(Para("Local status may lag. Connect hooks for approval alerts, then review them in Codex settings.",12.5,Muted));
                    var connect=Word("Connect Codex alerts…","Set up Codex hooks",ConnectCodex,true);
                    Explain(connect,SettingDescription("Connect Codex alerts…"));
                    p.Children.Add(Space(7));p.Children.Add(connect);
                }
                else p.Children.Add(Para("Local status may lag. For approval alerts, reopen AgentMonitorSetup.exe and review the hooks in Codex settings.",12.5,Muted));
            }
            p.Children.Add(Space(8));
        }
        return p;
    }
}
