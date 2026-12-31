using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Brush=System.Windows.Media.Brush;
using Shape=System.Windows.Shapes.Path;

partial class PanelWindow {
    TextBlock ClockText(double at) {
        var age=Text(Age(at),11,Muted,false);
        age.ToolTip="Last recorded event";times[age]=at;return age;
    }
    static string TimeLeft(double s){
        if(s<=0)return "reset due";
        var left=TimeSpan.FromSeconds(s);
        if(s>=86400)return left.Days+"d "+left.Hours+"h";
        if(s>=3600)return left.Hours+"h "+left.Minutes+"m";
        return Math.Ceiling(s/60)+"m";
    }
    Border Session(Row r,bool compact) {
        string name=opt.Titles&&r.title.Length>0?r.title:r.source;
        var wrap=new StackPanel();
        var line=new DockPanel {LastChildFill=true};
        var chevron=Symbol("M0 0 L5 5 0 10",Muted,1.45);chevron.Margin=new Thickness(9,0,3,0);
        Right(line,chevron);Right(line,ClockText(r.at));
        if(opt.Agent==2){
            var provider=Text(r.source,11,AgentColor(r.source),true);
            provider.Margin=new Thickness(3,0,9,0);Right(line,provider);
        }
        line.Children.Add(StatusMark(r));
        var status=Text(r.label,compact?13:16,Ink(r),true);
        status.ToolTip=r.state=="yourTurn"?"Latest turn finished. No background tasks reported.":r.detail.Length>0?r.detail:r.label;
        if(compact&&opt.Titles&&opt.Agent!=2&&r.title.Length>0){
            var desc=Text("  "+name,11.5,Muted,false);desc.Margin=new Thickness(0,0,6,0);
            LeftOf(line,status);line.Children.Add(desc);
        } else line.Children.Add(status);
        wrap.Children.Add(line);
        if(!compact && opt.Titles) {
            var sessionTitle=Text(name,13.5,Fg,true);
            sessionTitle.Margin=new Thickness(29,4,0,0);wrap.Children.Add(sessionTitle);
        }
        var detail=opt.Preview&&r.preview.Length>0?r.preview:opt.Details&&r.state=="working"?r.detail:"";
        if(!compact && detail.Length>0){
           var what=Para(detail,12,Muted);what.MaxHeight=36;what.Margin=new Thickness(29,3,0,0);wrap.Children.Add(what);
        }
        var row=Btn(wrap,"Open in "+(r.agent=="codex"?"Codex":"Claude Desktop"),()=>Open(r));
        row.Width=Double.NaN;row.Height=Double.NaN;row.Margin=new Thickness(6,0,6,opt.Style==2?6:2);
        row.Padding=new Thickness(9,compact?5:10,9,compact?5:10);row.CornerRadius=new CornerRadius(9);
        var natural=r.blocked?Paint(Light?"#FCEBDD":"#392D24"):opt.Style==2?Paint(Surface):Brushes.Transparent;
        row.Background=natural;row.MouseLeave+=(s,e)=>row.Background=natural;
        System.Windows.Automation.AutomationProperties.SetName(row,r.label+" "+name+". Open session");
        return row;
    }
    void SessionList(StackPanel parent,List<Row> show,bool waiting,int blockedCount){
        if(show.Count==0){
            var blank=new StackPanel{Margin=new Thickness(16,7,12,10)};
            blank.Children.Add(Text(waiting?"Nothing needs you right now":current.rows.Count>0?"No active turns":"No active sessions",14.5,Fg,true));
            if(!waiting&&current.rows.Count==0) {
                var msg=Para(opt.Agent==0?"Start a local Code task in Claude Desktop.":opt.Agent==1?"Start a Codex task or check Agents in settings.":"Start a local Claude Code or Codex task.",12,Muted);
                msg.Margin=new Thickness(0,5,0,0);blank.Children.Add(msg);
            }
            parent.Children.Add(blank);return;
        }
        int cap=Math.Max(opt.Cap,blockedCount);
        foreach(var row in show.Take(expanded?show.Count:cap))parent.Children.Add(Session(row,opt.Style==1));
        if(show.Count>cap){
            parent.Children.Add(Word(expanded?"Show fewer":"Show all "+show.Count+" sessions","Toggle session list",()=>{expanded=!expanded;last=null;Render();},false));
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
    void Label(StackPanel p,string name,double at){
        var top=new DockPanel{Margin=new Thickness(0,3,0,5)};
        if(at>0)Right(top,ClockText(at));
        top.Children.Add(new Ellipse{Width=7,Height=7,Fill=Paint(AgentColor(name)),Margin=new Thickness(0,0,7,0)});
        top.Children.Add(Text(name,13,Fg,true));p.Children.Add(top);
    }
    string BarColor(string name,double pct){
        return pct>=90?(Light?"#CB3037":"#FC7771"):pct>=75?(Light?"#AA5A02":"#FFB250"):AgentColor(name);
    }
    Grid Track(Meter m,string name){
        var track=new Grid{Height=13,Margin=new Thickness(0,3,0,1)};
        track.Children.Add(new Border{Height=7,CornerRadius=new CornerRadius(4),Background=Paint(Rule)});
        var fill=new Border{Height=7,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(4),Background=Paint(BarColor(name,m.percent))};
        var tick=new Border{Width=2,Height=12,Background=Paint(Fg),CornerRadius=new CornerRadius(1),HorizontalAlignment=HorizontalAlignment.Left};
        track.Children.Add(fill);track.Children.Add(tick);
        track.SizeChanged+=(s,e)=>{fill.Width=Math.Max(0,e.NewSize.Width*m.percent/100);tick.Margin=new Thickness(Math.Max(0,(e.NewSize.Width-2)*m.Pace),0,0,0);};
        track.ToolTip=Math.Round(m.percent)+"% used   ·   "+Math.Round(m.Pace*100)+"% of time elapsed";
        return track;
    }
    FrameworkElement Ring(Meter m,string name) {
        var wrap=new Grid{Width=56,Height=56,Margin=new Thickness(0,4,0,3)};
        wrap.Children.Add(new Ellipse{Stroke=Paint(Rule),StrokeThickness=5,Width=52,Height=52});
        if(m.percent>=99.99)wrap.Children.Add(new Ellipse{Stroke=Paint(BarColor(name,m.percent)),StrokeThickness=5,Width=52,Height=52});
        else if(m.percent>0){
            double rad=m.percent*Math.PI/50;
            var geometry=new StreamGeometry();
            using(var g=geometry.Open()){
                g.BeginFigure(new Point(28,4.5),false,false);
                g.ArcTo(new Point(28+23.5*Math.Sin(rad),28-23.5*Math.Cos(rad)),new Size(23.5,23.5),0,m.percent>50,SweepDirection.Clockwise,true,false);
            }
            wrap.Children.Add(new Shape{Data=geometry,StrokeThickness=5,Stroke=Paint(BarColor(name,m.percent)),StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        }
        var n=Text(Math.Round(m.percent)+"%",13,Fg,true);n.HorizontalAlignment=HorizontalAlignment.Center;wrap.Children.Add(n);
        return wrap;
    }
    void Limits(StackPanel p,Account a){
        if(a.limits.Count==0){
            string fallback=opt.LimitFallback(a);
            Label(p,a.name,fallback.Length>0?a.tokens.at:0);
            if(fallback.Length>0){
                var sample=Para(fallback,12,Fg);sample.Margin=new Thickness(0,0,0,3);p.Children.Add(sample);
            }
            Hint(p,"Limit percentages unavailable."+(a.tokens!=null&&opt.Has(5)?" See Token usage.":""));
            return;
        }
        double captured=a.limits.Min(x=>x.at);
        Label(p,a.name,captured);
        if(MonitorData.Now-captured>900)Hint(p,"Saved limits may be out of date.");
        var box=new UniformGrid{Columns=opt.Limits==1?1:a.limits.Count,Margin=new Thickness(-4,0,-4,0)};
        foreach(var m in a.limits){
            var col=new StackPanel{Margin=new Thickness(4,0,4,6)};box.Children.Add(col);
            string reset=TimeLeft(m.reset-MonitorData.Now);
            if(opt.Limits==2) {
                col.HorizontalAlignment=HorizontalAlignment.Center;
                col.Children.Add(Ring(m,a.name));
                var t=Text(m.Label,12,Fg,true);t.HorizontalAlignment=HorizontalAlignment.Center;col.Children.Add(t);
                var countdown=Text("Resets in "+reset,11,Muted,false);countdown.HorizontalAlignment=HorizontalAlignment.Center;col.Children.Add(countdown);
            }else{
                bool big=opt.Limits==1;
                var line=new DockPanel();
                var percent=Text(Math.Round(m.percent)+"%",big?22:13,Fg,true);
                var label=Text(m.Label,12,Muted,true);
                if(big){
                    Right(line,Text("Resets in "+reset,11,Muted,false));LeftOf(line,percent);label.Margin=new Thickness(6,4,0,0);
                }else Right(line,percent);
                line.Children.Add(label);col.Children.Add(line);col.Children.Add(Track(m,a.name));
                if(!big)col.Children.Add(Text("Resets in "+reset,11,Muted,false));
                else {
                    double fraction=m.Pace;
                    var pace=Text(Math.Round(fraction*100)+"% of time elapsed",11,Muted,false);
                    if(m.percent>=100){pace.Text="Limit reached";pace.Foreground=Paint(BarColor(a.name,100));}
                    else if(fraction>.01 && m.percent>fraction*100+5 && MonitorData.Now-m.at<600){
                        double left=m.minutes*60*fraction*(100-m.percent)/m.percent;
                        pace.Text="At this pace, about "+TimeLeft(left)+" left";pace.Foreground=Paint(Ink(new Row{state="approval"}));
                    }
                    col.Children.Add(pace);
                }
            }
        }
        p.Children.Add(box);
    }
    void History(StackPanel p,Account a){
        int period=a.series.Keys.OrderBy(x=>x).FirstOrDefault();
        if(period==0 && a.recent.Count>0){
            Label(p,a.name+"   ·   Output tokens",a.recent.Last().at);
            var bars=new UniformGrid{Columns=Math.Max(12,a.recent.Count),Rows=1,Height=59,Margin=new Thickness(0,0,0,5)};
            double max=a.recent.Max(x=>x.output);
            foreach(var point in a.recent){
                var col=new Border {Background=Paint(AgentColor(a.name)),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(1.5,0,1.5,0),
                    Height=Math.Max(3,point.output/max*56),CornerRadius=new CornerRadius(2),
                    ToolTip=point.output.ToString("N0")+" output tokens   ·   "+Age(point.at)};
                bars.Children.Add(col);
            }
            p.Children.Add(bars);
            var captionBar=new DockPanel{Margin=new Thickness(0,0,0,6)};
            Right(captionBar,Text("Peak "+max.ToString("N0"),11,Muted,true));
            captionBar.Children.Add(Text(a.recent.Count+" recent "+(a.recent.Count==1?"sample":"samples"),11,Muted,false));
            p.Children.Add(captionBar);return;
        }
        if(period==0){Label(p,a.name,0);Hint(p,"No usage samples in the last 24 hours.");return;}
        var points=a.series[period].OrderBy(x=>x.at).ToList();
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
        var caption=Text(points[0].Label+"   ·   peak "+Math.Round(points.Max(x=>x.percent))+"%",11,Muted,true);caption.HorizontalAlignment=HorizontalAlignment.Center;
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
    void Render(){
        var rows=current.rows;
        string key=String.Join("\t",rows.Select(r=>r.key))+"@"+Math.Floor(MonitorData.Now/30)+String.Join(",",current.accounts.Select(a=>a.name+":"+(a.tokens==null?0:a.tokens.at)+":"+a.limits.Select(m=>m.at).DefaultIfEmpty(0).Max()+":"+a.series.Count));
        if(last!=key){
            bool attention=last!=null&&rows.Count>0&&rows[0].blocked && !last.Contains(rows[0].key);
            last=key;list.Children.Clear();times.Clear();
            var sessions=new SessionLists(opt,rows);
            title.Text=sessions.HeadingCount>1?opt.Heading+"   ·   "+sessions.HeadingCount:opt.Heading;
            foreach(int n in opt.Order){
                if(list.Children.Count>0)list.Children.Add(Divider());
                bool folded=opt.Folded.Contains(n);
                var items=n==0?sessions.Sessions:n==1?sessions.Waiting:null;
                if(n!=0||opt.Order.Count>1||folded){
                    var head=new DockPanel{Margin=new Thickness(3,0,5,0)};
                    var arrow=Symbol(folded?"M0,0 L4,4 0,8":"M0,0 L4,4 8,0",Muted,1.4);arrow.Margin=new Thickness(6,0,0,0);Right(head,arrow);
                    if(items!=null)Right(head,Text(items.Count.ToString(),13,sessions.Waiting.Count>0?Ink(new Row{state="error"}):Muted,true));
                    head.Children.Add(Text(PanelOptions.Names[n],13,Fg,true));
                    var h=Cell(head,(folded?"Expand ":"Collapse ")+PanelOptions.Names[n],()=>{
                        if(folded)opt.Folded.Remove(n);else opt.Folded.Add(n);
                        opt.Save(data);last=null;Render();
                    },false);
                    h.Margin=new Thickness(7,0,7,1);list.Children.Add(h);
                }
                if(folded)continue;
                if(items!=null)SessionList(list,items,n==1,sessions.Waiting.Count);
                else if(n==2)Totals(list,rows,sessions.Waiting.Count);
                else if(n==6){
                    if(recent.Count==0){var empty=new StackPanel{Margin=new Thickness(16,0,16,6)};Hint(empty,"New status changes will appear here.");list.Children.Add(empty);}
                    foreach(var r in recent)list.Children.Add(Session(r,true));
                } else {
                    var block=new StackPanel{Margin=new Thickness(16,0,16,7)};
                    foreach(var account in current.accounts){
                        if(n==3)Limits(block,account);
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
