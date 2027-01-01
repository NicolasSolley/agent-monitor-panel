using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Shape=System.Windows.Shapes.Path;

partial class PanelWindow {
    TextBlock ClockText(double at) {
        var age=Text(Age(at),11,Muted,false);
        System.Windows.Automation.AutomationProperties.SetHelpText(age,"Last recorded event");
        times[age]=at;return age;
    }
    static string TimeLeft(double s){
        if(s<=0)return "reset due";
        var left=TimeSpan.FromSeconds(s);
        if(s>=86400)return left.Days+"d "+left.Hours+"h";
        if(s>=3600)return left.Hours+"h "+left.Minutes+"m";
        return Math.Ceiling(s/60)+"m";
    }
    static TextBlock ProviderLabel(string name,string color,double size=14){
        return Text(name,size,color,true);
    }
    FrameworkElement SessionStatus(Row r,bool compact){
        double size=compact?14:16;
        var group=new StackPanel{Orientation=Orientation.Horizontal};
        var status=Text(r.label,size,Ink(r),true);
        System.Windows.Automation.AutomationProperties.SetHelpText(status,r.state=="yourTurn"?"Latest turn finished. No background tasks reported.":r.detail);
        group.Children.Add(status);
        if(r.state!="unavailable"){
            group.Children.Add(new Ellipse{Width=3,Height=3,Fill=Paint(Muted),Margin=new Thickness(6,0,6,0),
                VerticalAlignment=VerticalAlignment.Center});
            group.Children.Add(ProviderLabel(r.source,AgentColor(r.source),size));
        }
        // Reserve the optional clock and action first. Scale only an overlong pair, as
        // a unit, so neither the request nor the provider gets cut off.
        return new Viewbox{Child=group,StretchDirection=StretchDirection.DownOnly,Stretch=Stretch.Uniform,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,6,0)};
    }
    Border Session(Row r,bool compact,bool recentActivity=false) {
        string name=opt.Titles&&r.title.Length>0?r.title:r.source;
        var wrap=new StackPanel();
        var chevron=Symbol("M0 0 L5 5 0 10",Muted,1.45);chevron.Margin=new Thickness(9,0,3,0);
        var line=new DockPanel {LastChildFill=true};
        if(r.state=="yourTurn" || r.canDismissQuestion){
            string action=r.canDismissQuestion?"Dismiss question in panel":"Clear finished turn";
            var clear=PanelButton(Symbol("M0,0 L9,9 M0,9 L9,0",Muted,1.4),action,()=>{
                if(r.canDismissQuestion){
                    if(!opt.DismissQuestion(r))return;
                    SavePreferences();
                    Tick();
                    return;
                }
                if(!opt.DismissDone(r))return;
                recent.RemoveAll(item=>item.agent==r.agent && item.id==r.id && item.state=="yourTurn" && item.at<=r.at);
                SavePreferences();
                last=null;
                Render();
            });
            clear.Margin=new Thickness(3,-3,-4,-3);
            System.Windows.Automation.AutomationProperties.SetName(clear,action+" for "+name);
            if(r.canDismissQuestion)System.Windows.Automation.AutomationProperties.SetHelpText(clear,
                "Hide this question in Agent Monitor without sending a reply to Codex.");
            Right(line,clear);
        }else Right(line,chevron);
        if(recentActivity || opt.ShowActivityAge)Right(line,ClockText(r.at));
        var mark=StatusMark(r);
        bool stacked=!compact && opt.Titles && r.title.Length>0;
        if(!stacked)LeftOf(line,mark);
        var status=SessionStatus(r,compact);
        if(compact&&opt.Titles&&opt.Agent!=2&&r.title.Length>0){
            var desc=Text(name,11.5,Muted,false);desc.Margin=new Thickness(0,0,6,0);
            LeftOf(line,status);line.Children.Add(desc);
        } else line.Children.Add(status);
        if(stacked){
            // Center on the status and title, independent of optional preview text.
            var heading=new DockPanel();
            mark.VerticalAlignment=VerticalAlignment.Center;
            LeftOf(heading,mark);
            var labels=new StackPanel();
            line.MinHeight=mark.Height;
            labels.Children.Add(line);
            var sessionTitle=Text(name,13.5,Fg,true);
            sessionTitle.Margin=new Thickness(0,4,0,0);
            labels.Children.Add(sessionTitle);
            heading.Children.Add(labels);
            wrap.Children.Add(heading);
        }else wrap.Children.Add(line);
        var detail=opt.Preview&&r.preview.Length>0?r.preview:opt.Details&&r.state=="working"?r.detail:"";
        if(!compact && detail.Length>0){
           var what=Para(detail,12,Muted);what.MaxHeight=36;what.Margin=new Thickness(29,3,0,0);wrap.Children.Add(what);
        }
        var row=PanelButton(wrap,"Open in "+(r.agent=="codex"?"Codex":"Claude Desktop"),()=>Open(r));
        row.Width=Double.NaN;row.Height=Double.NaN;row.Margin=new Thickness(6,0,6,opt.Style==2?6:2);
        double pad=compact?5:10;
        row.Padding=new Thickness(9,pad,9,pad);row.CornerRadius=new CornerRadius(9);
        var natural=r.blocked?Paint(Light?(r.state=="error"?"#F2DFE1":"#F4E6D7"):"#392D24"):opt.Style==2?Paint(Surface):Brushes.Transparent;
        row.Background=natural;
        System.Windows.Automation.AutomationProperties.SetName(row,r.label+" "+name+". Open session");
        return row;
    }
    void SessionList(StackPanel parent,List<Row> show,bool waiting,int blockedCount){
        if(show.Count==0){
            var blank=new StackPanel{Margin=new Thickness(16,7,12,10)};
            string empty=waiting?"Nothing needs you right now":blockedCount>0?"No other active sessions":current.rows.Count>0?"No active turns":"No active sessions";
            blank.Children.Add(Text(empty,14.5,Fg,true));
            if(!waiting&&current.rows.Count==0) {
                var msg=Para(opt.Agent==0?"Start a local Code task in Claude Desktop.":opt.Agent==1?"Start a Codex task or check Agents in settings.":"Start a local Claude Code or Codex task.",12,Muted);
                msg.Margin=new Thickness(0,5,0,0);blank.Children.Add(msg);
            }
            parent.Children.Add(blank);return;
        }
        int cap=Math.Max(opt.Cap,show.Count(r=>r.blocked));
        foreach(var row in show.Take(expanded?show.Count:cap))parent.Children.Add(Session(row,opt.Style==1));
        if(show.Count>cap){
            var label=Text(expanded?"Show fewer":"Show all "+show.Count+" sessions",12,Fg,true);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            parent.Children.Add(PanelCell(label,"Toggle session list",()=>{expanded=!expanded;last=null;Render();}));
        }
    }
    void Totals(StackPanel parent,List<Row> rows,int blockedCount){
        var grid=new UniformGrid{Rows=1,Columns=3,Margin=new Thickness(9,2,9,8)};
        int[] counts={rows.Count(r=>r.state=="working"),blockedCount,rows.Count(r=>r.state=="yourTurn")};
        string[] labels={"Working","Needs you","Done"};
        string[] kinds={"working","approval","yourTurn"};
        for(int i=0;i<3;i++){
            var col=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
            col.Children.Add(Text(counts[i].ToString(),23,counts[i]>0?Ink(new Row{state=kinds[i]}):Muted,true));
            col.Children.Add(Text(labels[i],11.5,Muted,true));grid.Children.Add(col);
        }
        parent.Children.Add(grid);
    }
    void Hint(StackPanel p,string text){
        var t=Para(text,12,Muted);t.Margin=new Thickness(0,3,0,5);p.Children.Add(t);
    }
    void Label(StackPanel p,string name,double at=0){
        var top=new DockPanel{Margin=new Thickness(0,3,0,5)};
        if(at>0)Right(top,ClockText(at));
        top.Children.Add(new Ellipse{Width=7,Height=7,Fill=Paint(AgentColor(name)),Margin=new Thickness(0,0,7,0)});
        top.Children.Add(ProviderLabel(name,Fg));p.Children.Add(top);
    }
    Grid Track(Meter m){
        const double h=7;
        var track=new Grid{Height=14,Margin=new Thickness(0,1,0,1)};
        track.Children.Add(new Border{Height=h,CornerRadius=new CornerRadius(h/2),Background=Paint(Rule)});
        if(m==null)return track;
        var fill=new Border{Height=h,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(h/2),Background=Paint(m.Color(Light))};
        track.Children.Add(fill);
        track.SizeChanged+=(s,e)=>fill.Width=e.NewSize.Width*m.percent/100;
        return track;
    }
    FrameworkElement Ring(Meter m) {
        var wrap=new Grid{Width=56,Height=56,Margin=new Thickness(0,4,0,3)};
        wrap.Children.Add(new Ellipse{Stroke=Paint(Rule),StrokeThickness=5,Width=52,Height=52});
        if(m!=null && m.percent>=99.99)wrap.Children.Add(new Ellipse{Stroke=Paint(m.Color(Light)),StrokeThickness=5,Width=52,Height=52});
        else if(m!=null && m.percent>0){
            double rad=m.percent*Math.PI/50;
            var geometry=new StreamGeometry();
            using(var g=geometry.Open()){
                g.BeginFigure(new Point(28,4.5),false,false);
                g.ArcTo(new Point(28+23.5*Math.Sin(rad),28-23.5*Math.Cos(rad)),new Size(23.5,23.5),0,m.percent>50,SweepDirection.Clockwise,true,false);
            }
            wrap.Children.Add(new Shape{Data=geometry,StrokeThickness=5,Stroke=Paint(m.Color(Light)),StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        }
        var n=Text(m==null?"—":m.DisplayPercent+"%",13,m==null?Muted:Fg,true);n.HorizontalAlignment=HorizontalAlignment.Center;wrap.Children.Add(n);
        return wrap;
    }
    DockPanel ResetTime(string remaining){
        var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
        var clock=new Grid{Width=11,Height=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
        clock.Children.Add(new Ellipse{Stroke=Paint(Muted),StrokeThickness=1});
        clock.Children.Add(new Shape{Data=Geometry.Parse("M5.5,2.4 L5.5,5.5 8,6.8"),Stroke=Paint(Muted),StrokeThickness=1,StrokeEndLineCap=PenLineCap.Round});
        LeftOf(row,clock);
        row.Children.Add(Text("Resets in "+remaining,11,Muted,false));
        return row;
    }
    void UsageWindow(StackPanel cell,string name,string period,Meter m){
        string used=m==null?"—":m.DisplayPercent+"%";
        string left=m==null?"—":TimeLeft(m.reset-MonitorData.Now);
        string description=name+" · "+period+" · "+(m==null?"Waiting for update":
            used+" used · Resets in "+left);
        cell.Background=Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(cell,description);
        if(opt.Limits==2){
            cell.HorizontalAlignment=HorizontalAlignment.Center;
            cell.Children.Add(Ring(m));
            var label=Text(period,12,Fg,true);label.HorizontalAlignment=HorizontalAlignment.Center;cell.Children.Add(label);
            var reset=Text(m==null?"Waiting for update":"Resets in "+left,11,Muted,false);
            reset.HorizontalAlignment=HorizontalAlignment.Center;cell.Children.Add(reset);
            return;
        }
        var line=new DockPanel();
        var percent=Text(used,14,m==null?Muted:Fg,true);percent.FontWeight=FontWeights.Bold;
        Right(line,percent);
        line.Children.Add(Text(period,13,Fg,true));
        cell.Children.Add(line);
        cell.Children.Add(Track(m));
        cell.Children.Add(m==null?Text("Waiting for update",11,Muted,false):ResetTime(left));
    }
    void UsageLimits(StackPanel p,List<Account> accounts){
        if(accounts.Count==0)return;
        bool splitAgents=opt.Limits==1 && accounts.Count>1;
        double now=MonitorData.Now;
        var providers=new UniformGrid{Columns=splitAgents?accounts.Count:1};
        p.Children.Add(providers);
        foreach(var account in accounts){
            bool first=account==accounts[0],lastProvider=account==accounts.Last();
            var col=new StackPanel();
            var frame=new Border{Child=col,BorderBrush=Paint(Rule),
                BorderThickness=new Thickness(splitAgents&&!first?1:0,0,0,0),
                Padding=new Thickness(splitAgents&&!first?10:0,0,splitAgents&&!lastProvider?10:0,0),
                Margin=new Thickness(0,0,0,!splitAgents&&!lastProvider?8:3)};
            providers.Children.Add(frame);
            var windows=account.VisibleLimits(now);
            Label(col,account.name);
            if(windows.Count==0){
                Hint(col,account.name=="Claude" && opt.DesktopMeters && reader.DefaultClaudeHome
                    ?"Waiting for Claude Desktop to report usage."
                    :"Waiting for usage data.");
                continue;
            }
            var grid=new UniformGrid{Columns=splitAgents?1:Math.Min(2,windows.Count),Margin=new Thickness(-5,0,-5,0)};
            col.Children.Add(grid);
            // Providers and plans may report different sets of active windows.
            foreach(var (label,meter) in windows){
                var cell=new StackPanel{Margin=new Thickness(5,grid.Children.Count>=grid.Columns?6:0,5,0)};
                grid.Children.Add(cell);
                UsageWindow(cell,account.name,label,meter);
            }
        }
    }
    void History(StackPanel p,Account a){
        int period=a.series.Keys.OrderBy(x=>x).FirstOrDefault();
        if(period==0 && a.recent.Count>0){
            Label(p,a.name+"   ·   Output tokens",a.recent.Last().at);
            var bars=new UniformGrid{Columns=Math.Max(12,a.recent.Count),Rows=1,Height=59,Margin=new Thickness(0,0,0,5)};
            double max=a.recent.Max(x=>x.output);
            foreach(var point in a.recent){
                var col=new Border {Background=Paint(AgentColor(a.name)),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(1.5,0,1.5,0),
                    Height=Math.Max(3,point.output/max*56),CornerRadius=new CornerRadius(2)};
                System.Windows.Automation.AutomationProperties.SetName(col,point.output.ToString("N0")+" output tokens   ·   "+Age(point.at));
                bars.Children.Add(col);
            }
            p.Children.Add(bars);
            var captionBar=new DockPanel{Margin=new Thickness(0,0,0,6)};
            Right(captionBar,Text("Peak "+max.ToString("N0"),11,Muted,true));
            captionBar.Children.Add(Text(a.recent.Count+" recent "+(a.recent.Count==1?"sample":"samples"),11,Muted,false));
            p.Children.Add(captionBar);return;
        }
        if(period==0){Label(p,a.name,0);Hint(p,"No usage samples in the last 24 hours.");return;}
        var samples=a.series[period];
        // Parallel workers can report thousands of samples on a 24-hour plot.
        // Keep the newest value per five-minute interval and compute the peak from all samples.
        var points=samples.GroupBy(m=>Math.Floor(m.at/300)).Select(g=>g.MaxBy(m=>m.at)).OrderBy(m=>m.at).ToList();
        Label(p,a.name,points.Last().at);
        var plot=new Canvas{Height=63,ClipToBounds=true};
        plot.SizeChanged+=(s,e)=>{
            plot.Children.Clear();double w=plot.ActualWidth-4;
            for(int k=0;k<3;k++)plot.Children.Add(new Line{X1=1,X2=w+2,Y1=k*29+2,Y2=k*29+2,Stroke=Paint(Rule),StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3}});
            Meter priorMeter=null;double oldX=0,oldY=0;double now=MonitorData.Now;var ink=Paint(AgentColor(a.name));
            foreach(var item in points){
                double x=2+w*Math.Max(0,1-(now-item.at)/86400),y=60-58*item.percent/100;
                if(priorMeter!=null&&priorMeter.at+3600>=item.at&&item.percent>=priorMeter.percent)
                   plot.Children.Add(new Line{X1=oldX,X2=x,Y1=oldY,Y2=y,Stroke=ink,StrokeThickness=2});
                var dot=new Ellipse{Width=4,Height=4,Fill=ink};Canvas.SetLeft(dot,x-2);Canvas.SetTop(dot,y-2);plot.Children.Add(dot);
                priorMeter=item;oldX=x;oldY=y;
            }
        };
        p.Children.Add(plot);
        var axis=new DockPanel();Right(axis,Text("Now",11,Muted,false));LeftOf(axis,Text("24h ago",11,Muted,false));
        var caption=Text(points[0].Label+"   ·   peak "+Math.Round(samples.Max(x=>x.percent))+"%",11,Muted,true);caption.HorizontalAlignment=HorizontalAlignment.Center;
        axis.Children.Add(caption);p.Children.Add(axis);p.Children.Add(Space(7));
    }
    void Tokens(StackPanel p,Account a){
        var t=a.tokens;Label(p,a.name,t==null?0:t.at);
        if(t==null){Hint(p,"Waiting for a local token count.");return;}
        var values=new UniformGrid{Rows=1,Columns=2};
        foreach(bool output in new[]{false,true}) {
            var block=new StackPanel();
            block.Children.Add(Text((output?t.output:t.input).ToString("N0"),19,Fg,true));
            block.Children.Add(Text(output?"Output tokens":"Input incl. cache",11.5,Muted,false));
            values.Children.Add(block);
        }
        p.Children.Add(values);
        var small=Text("Last sample"+(t.model.Length>0?"   ·   "+t.model:""),11,Muted,false);small.Margin=new Thickness(0,5,0,3);p.Children.Add(small);
    }
    readonly WidgetFolds widgetFolds=new WidgetFolds();
    static string UsageKey(Account a,double now){
        // A provider may revise one window while the latest timestamp stays unchanged.
        string windows=String.Join("|",a.limits.Where(m=>m.reset>now)
            .Select(m=>String.Join(":",m.minutes,m.percent,m.reset,m.at)));
        return String.Join("/",a.name,a.tokens==null?0:a.tokens.at,a.recent.Count,a.series.Count,a.fiveHourSeen,windows);
    }
    void Render(){
        if(isMini)return;
        var rows=current.rows.Where(opt.ShowRow).ToList();
        double now=MonitorData.Now;
        string key=String.Join("\t",rows.Select(r=>r.key))+"@"+Math.Floor(now/30)+"@"+recent.Count+
            "@"+String.Join(";",current.accounts.Select(a=>UsageKey(a,now)));
        if(last!=key){
            bool attention=last!=null && rows.Any(row=>row.blocked && !last.Contains(row.key));
            last=key;list.Children.Clear();times.Clear();
            var sessions=new SessionLists(opt,rows);
            var activity=recent.Where(r=>opt.ShowRow(r) && !r.blocked).ToList();
            foreach(int n in sessions.DisplayOrder(opt)){
                var view=widgetFolds.View(n,opt,sessions);
                if(view==WidgetView.Hidden)continue;
                if(list.Children.Count>0)list.Children.Add(Divider());
                var items=n==0?sessions.Sessions:n==1?sessions.Waiting:null;
                if(view!=WidgetView.ContentOnly){
                    bool folded=view==WidgetView.Collapsed;
                    var head=new DockPanel{Margin=new Thickness(3,0,5,0)};
                    var arrow=Symbol(folded?"M0,0 L4,4 0,8":"M0,0 L4,4 8,0",Muted,1.4);arrow.Margin=new Thickness(6,0,0,0);Right(head,arrow);
                    if(items!=null){
                        var request=items.FirstOrDefault(r=>r.blocked);
                        string countInk=request==null?Muted:Ink(request);
                        Right(head,Text(items.Count.ToString(),13,countInk,true));
                    }
                    head.Children.Add(Text(PanelOptions.Names[n],13,Fg,true));
                    var h=PanelCell(head,(folded?"Expand ":"Collapse ")+PanelOptions.Names[n],()=>{
                        widgetFolds.Toggle(n,opt,folded);
                        if(!opt.Automatic(n))opt.Save(data);
                        last=null;Render();
                    });
                    h.Margin=new Thickness(7,0,7,1);list.Children.Add(h);
                    if(folded)continue;
                }
                if(items!=null)SessionList(list,items,n==1,sessions.Waiting.Count);
                else if(n==2)Totals(list,rows,sessions.Waiting.Count);
                else if(n==6){
                    if(activity.Count==0){var empty=new StackPanel{Margin=new Thickness(16,0,16,6)};Hint(empty,"New status changes will appear here.");list.Children.Add(empty);}
                    foreach(var r in activity)list.Children.Add(Session(r,true,recentActivity:true));
                } else {
                    var block=new StackPanel{Margin=new Thickness(16,0,16,7)};
                    if(n==3)UsageLimits(block,current.accounts);
                    else foreach(var account in current.accounts){
                        if(n==4)History(block,account);
                        if(n==5)Tokens(block,account);
                    }
                    list.Children.Add(block);
                }
            }
            if(attention)scroll.ScrollToTop();
        }
        foreach(var kv in times)kv.Key.Text=Age(kv.Value);
    }
}
