using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class PanelWindow {
    Border Cell(UIElement child,string tip,Action fn,bool active){
        var b=Btn(child,tip,fn);
        b.Width=Double.NaN;b.Height=Double.NaN;b.CornerRadius=new CornerRadius(6);
        b.Padding=new Thickness(5,6,5,6);b.Margin=new Thickness(1);
        var baseBrush=active?Paint(Light?"#FFE1D3":"#553B32"):Brushes.Transparent;
        b.Background=baseBrush;
        b.MouseLeave+=(s,e)=>b.Background=baseBrush;
        return b;
    }
    Border Word(string label,string tip,Action fn,bool active){
        var t=Text(label,12,active?Accent:Fg,true);t.HorizontalAlignment=HorizontalAlignment.Center;
        return Cell(t,tip,fn,active);
    }
    Border Segments(string[] choices,int selected,Action<int> set){
        var g=new UniformGrid{Rows=1,Columns=choices.Length};
        for(int i=0;i<choices.Length;i++){
            int idx=i;g.Children.Add(Word(choices[i],choices[i],()=>set(idx),idx==selected));
        }
        return new Border{Child=g,CornerRadius=new CornerRadius(8),Padding=new Thickness(2),Background=Paint(Surface)};
    }
    void Choose(StackPanel parent,string name,string[] labels,int value,Action<int> set){
        var t=Text(name,11.5,Muted,true);t.Margin=new Thickness(1,9,0,4);parent.Children.Add(t);
        parent.Children.Add(Segments(labels,value,i=>{set(i);Change();}));
    }
    void Switch(StackPanel parent,string name,bool on,Action<bool> set) {
        var line=new DockPanel();
        var toggle=new Border{Background=Paint(on?Accent:(Light?"#B8BAC2":"#555760")),CornerRadius=new CornerRadius(12),Width=32,Height=18,
          Child=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(8),Background=Paint(on&&!Light?"#2A1E1C":"#FFFFFF"),Margin=new Thickness(2,0,2,0),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left}};
        Right(line,toggle);line.Children.Add(Text(name,12.5,Fg,false));
        parent.Children.Add(Cell(line,name+(on?" on":" off"),()=>{set(!on);Change();},false));
    }
    Border ActionIcon(string glyph,string hint,Action fn,bool accent) {
        var t=Text(glyph,13,accent?Accent:Muted,false);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.HorizontalAlignment=HorizontalAlignment.Center;
        return Btn(t,hint,fn);
    }
    void WidgetLine(StackPanel parent,int n){
        var line=new DockPanel{Margin=new Thickness(3,5,0,5)};
        string name=PanelOptions.Names[n];
        int index=opt.Order.IndexOf(n);
        if(index<0) {
            var add=Word("+ Add","Add "+name,()=>{opt.Order.Add(n);Change();},true);add.Width=57;
            Right(line,add);
        } else {
            if(opt.Order.Count>1)Right(line,ActionIcon("\uE738","Remove "+name,()=>{opt.Order.Remove(n);opt.Folded.Remove(n);Change();},false));
            if(index<opt.Order.Count-1)Right(line,ActionIcon("\uE70D","Move "+name+" down",()=>{opt.Order.RemoveAt(index);opt.Order.Insert(index+1,n);Change();},false));
            if(index>0)Right(line,ActionIcon("\uE70E","Move "+name+" up",()=>{opt.Order.RemoveAt(index);opt.Order.Insert(index-1,n);Change();},false));
        }
        var text=new StackPanel();
        text.Children.Add(Text(name,13,Fg,true));
        var hint=Text(PanelOptions.Hints[n],11.5,Muted,false);hint.Margin=new Thickness(0,2,3,0);hint.ToolTip=PanelOptions.Hints[n];text.Children.Add(hint);
        line.Children.Add(text);parent.Children.Add(line);
    }
    TextBlock Caption(string s){
        var t=Text(s,11,Accent,true);t.Margin=new Thickness(3,11,0,2);return t;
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
        if(MessageBox.Show(this,note,"Connect Codex",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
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
            MessageBox.Show(this,"Review the Agent Monitor hooks in Codex Settings, then start a new thread.","Codex hooks added");
        } catch(Exception ex){ MessageBox.Show(this,ex.Message,"Could not confirm connection"); }
    }
    StackPanel Editor(){
        var p=new StackPanel{Margin=new Thickness(12,3,12,6)};
        p.Children.Add(Segments(new[]{"Widgets","Display","Agents"},tab,i=>{tab=i;BuildView();}));
        if(tab==0){
            p.Children.Add(Caption("ON YOUR PANEL"));
            foreach(int n in opt.Order)WidgetLine(p,n);
            if(opt.Order.Count<PanelOptions.Names.Length){
                p.Children.Add(Caption("ADD WIDGETS"));
                for(int i=0;i<PanelOptions.Names.Length;i++)if(!opt.Has(i))WidgetLine(p,i);
            }
        }else if(tab==1){
            Choose(p,"Appearance",new[]{"Dark","Light"},opt.Theme,i=>opt.Theme=i);
            Choose(p,"Panel width",new[]{"Narrow","Regular","Wide"},opt.Width,i=>opt.Width=i);
            Choose(p,"Session layout",new[]{"List","Compact","Cards"},opt.Style,i=>opt.Style=i);
            Choose(p,"Sessions to show",new[]{"3","6","12","All"},opt.Rows,i=>{opt.Rows=i;expanded=false;});
            Choose(p,"Limit gauges",new[]{"Bars","Detailed","Rings"},opt.Limits,i=>opt.Limits=i);
            p.Children.Add(Space(5));
            Switch(p,"Always on top",opt.OnTop,b=>opt.OnTop=b);
            Switch(p,"Show session titles",opt.Titles,b=>opt.Titles=b);
            Switch(p,"Show current action",opt.Details,b=>opt.Details=b);
            Switch(p,"Show finished turns in Sessions",opt.Finished,b=>opt.Finished=b);
            Switch(p,"Question and reply previews",opt.Preview,b=>opt.Preview=b);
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
                else p.Children.Add(Para("For optional Claude approval alerts, run Setup.cmd in your copy of the project.",12.5,Muted));
            }
            if(opt.Agent!=0){
                p.Children.Add(Caption("CODEX ALERTS"));
                if(reader.InvalidCodexPath)p.Children.Add(Para("Set CODEX_HOME to an absolute local folder and restart the panel.",12.5,Accent));
                else if(HooksPresent())p.Children.Add(Para("Hooks found. Review them in Codex settings to allow live approval events.",12.5,Muted));
                else if(!reader.DefaultCodexHome)p.Children.Add(Para("Using CODEX_HOME. Automatic hook setup requires the default Codex folder.",12.5,Muted));
                else if(File.Exists(Path.Combine(data,"bin","agent-monitor.exe"))){
                    p.Children.Add(Para("Local status may lag. Connect hooks for approval alerts, then review them in Codex settings.",12.5,Muted));
                    p.Children.Add(Space(7));p.Children.Add(Word("Connect Codex alerts…","Set up Codex hooks",ConnectCodex,true));
                }
                else p.Children.Add(Para("Local status may lag. For approval alerts, run Setup.cmd in your copy of the project and review the hooks in Codex settings.",12.5,Muted));
            }
            p.Children.Add(Caption("USAGE DATA"));
            p.Children.Add(Para("Limits come from saved Agent Monitor or Codex data. If percentages are missing, the latest local token counts appear in Usage limits unless you already have Token usage on your panel.",12.5,Muted));
            p.Children.Add(Space(8));
        }
        p.Children.Add(Space(6));
        var bottom=new DockPanel();
        var done=Word("Done","Close settings",()=>{editing=false;BuildView();Save();},true);done.Width=70;Right(bottom,done);
        var reset=Word("Reset layout","Restore original widgets and appearance",()=>{
            int agent=opt.Agent;opt=new PanelOptions{Agent=agent};expanded=false;Change();
        },false);
        reset.HorizontalAlignment=HorizontalAlignment.Left;bottom.Children.Add(reset);p.Children.Add(bottom);
        return p;
    }
}
