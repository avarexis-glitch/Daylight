using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

partial class Board {
    // All HWND changes are confined to Daylight's own top-level windows.
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int cmd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string type,string title);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr w,int idx);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetWindowLong(IntPtr w,int idx,int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,uint flags);
    static IntPtr Handle(Window w){return new WindowInteropHelper(w).Handle;}
    static IntPtr DesktopHost(){
        IntPtr shell=GetShellWindow();
        if(shell!=IntPtr.Zero&&FindWindowEx(shell,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)return shell;
        IntPtr worker=IntPtr.Zero;
        for(int i=0;i<64;i++){
            worker=FindWindowEx(IntPtr.Zero,worker,"WorkerW",null);
            if(worker==IntPtr.Zero)break;
            if(FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)return worker;
        }
        return shell;
    }
    const int Tool=0x80,NoActivate=0x08000000,Pass=0x20,AppWindow=0x40000;
    void Styles(Window w){
        var h=Handle(w);if(h==IntPtr.Zero)return;
        int original=GetWindowLong(h,-20);
        int next=(original|Tool|NoActivate)&~(AppWindow|Pass);
        if(cfg.passthrough)next|=Pass;
        if(original!=next)SetWindowLong(h,-20,next);
    }
    DispatcherTimer desktopTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(650)};
    Forms.NotifyIcon tray;
    bool arranging,hidden;
    Rect workBounds;
    readonly HashSet<IntPtr> desktopHandles=new HashSet<IntPtr>();
    bool Locked(string n){return cfg.locked||cfg.fixedCards.Contains(n);}
    void DesktopLayer(){
        if(quitting||hidden||arranging||floats.Count==0)return;
        var area=SystemParameters.WorkArea;
        if(workBounds!=area){
            workBounds=area;
            foreach(var w in floats.Values)Constrain(w);
            Remember();
        }
        var host=DesktopHost();var foreground=GetForegroundWindow();
        bool quiet=cfg.dim&&foreground!=host&&foreground!=GetShellWindow()&&foreground!=IntPtr.Zero;
        var handles=desktopHandles;handles.Clear();
        foreach(var w in floats.Values){
            var h=Handle(w);
            if(h==IntPtr.Zero||!w.IsVisible)continue;
            if(IsIconic(h))ShowWindow(h,4);
            var alpha=Math.Max(.35,Math.Min(1,cfg.opacity))*(quiet&&!w.IsMouseOver&&!w.Topmost?.81:1);
            if(!test&&Math.Abs(w.Opacity-alpha)>.001)w.Opacity=alpha;
            if(!w.Topmost)handles.Add(h);
        }
        if(handles.Count==0||host==IntPtr.Zero||!IsWindowVisible(host))return;
        // Explorer can move its icon host when the desktop is shown or the shell restarts.
        // Keep one contiguous band above that host, without repeatedly raising the widgets.
        var before=GetWindow(host,3);
        var outside=handles;
        while(before!=IntPtr.Zero&&outside.Remove(before))before=GetWindow(before,3);
        if(outside.Count==0)return;
        foreach(var h in outside) {
            SetWindowPos(h,before,0,0,0,0,0x0013|0x0200);
            before=h;
        }
    }
    static void Constrain(Window w){
        var r=SystemParameters.WorkArea;
        w.Left=Math.Max(r.Left,Math.Min(r.Right-w.Width,w.Left));
        w.Top=Math.Max(r.Top,Math.Min(r.Bottom-w.Height,w.Top));
    }
    static double Nearest(double v,IEnumerable<double> points){
        double dist=13,best=v;
        foreach(var p in points)if(Math.Abs(p-v)<dist){dist=Math.Abs(p-v);best=p;}
        return best;
    }
    void MoveCard(Window w,double x,double y){
        var r=SystemParameters.WorkArea;
        if(cfg.snap&&(Keyboard.Modifiers&ModifierKeys.Control)==0){
            var xx=new List<double>{r.Left+14,r.Right-w.Width-14};
            var yy=new List<double>{r.Top+14,r.Bottom-w.Height-14};
            foreach(var o in floats.Values.Where(a=>a!=w)){
                if(y+w.Height>=o.Top-26&&y<=o.Top+o.Height+26)
                    xx.AddRange(new[]{o.Left,o.Left+o.Width-w.Width,o.Left+o.Width+12,o.Left-w.Width-12});
                if(x+w.Width>=o.Left-26&&x<=o.Left+o.Width+26)
                    yy.AddRange(new[]{o.Top,o.Top+o.Height-w.Height,o.Top+o.Height+12,o.Top-w.Height-12});
            }
            x=Nearest(x,xx);y=Nearest(y,yy);
        }
        w.Left=Math.Max(r.Left,Math.Min(r.Right-w.Width,x));
        w.Top=Math.Max(r.Top,Math.Min(r.Bottom-w.Height,y));
    }
    const double SmallWidth=252,SmallHeight=156;
    void ResizeCard(string n,double width){
        if(Locked(n))return;
        var w=floats[n];var r=SystemParameters.WorkArea;
        if(n==Alerts){
            double size=Math.Min(Math.Min(r.Width,r.Height),Math.Max(AlertSize,Math.Min(244,width)));
            w.Width=w.Height=size;Constrain(w);Remember();return;
        }
        double scale=Math.Min(r.Height/216,Math.Min(1.55,Math.Max(SmallWidth/350,width/350)));
        w.Width=Math.Min(r.Width,350*scale);w.Height=width<=SmallWidth?Math.Min(r.Height,SmallHeight):216*scale;
        Constrain(w);Remember();
    }
    void AttachCard(string name,Window w,Border tile,DockPanel header,StackPanel controls){
        controls.Opacity=0;controls.IsHitTestVisible=false;
        tile.MouseEnter+=(s,e)=>{controls.Opacity=1;controls.IsHitTestVisible=true;if(!test)w.Opacity=cfg.opacity;};
        tile.MouseLeave+=(s,e)=>{controls.Opacity=0;controls.IsHitTestVisible=false;};
        header.Cursor=Locked(name)?Cursors.Arrow:Cursors.SizeAll;
        Point anchor=new Point();
        header.MouseLeftButtonDown+=(s,e)=>{
            if(Locked(name)||e.ButtonState!=MouseButtonState.Pressed)return;
            anchor=e.GetPosition(w);
            if(header.CaptureMouse()){arranging=true;e.Handled=true;}
        };
        header.MouseMove+=(s,e)=>{
            if(!header.IsMouseCaptured)return;
            if(e.LeftButton!=MouseButtonState.Pressed){header.ReleaseMouseCapture();return;}
            var d=e.GetPosition(w)-anchor;
            MoveCard(w,w.Left+d.X,w.Top+d.Y);
        };
        header.MouseLeftButtonUp+=(s,e)=>{if(header.IsMouseCaptured){header.ReleaseMouseCapture();e.Handled=true;}};
        header.LostMouseCapture+=(s,e)=>{if(arranging){arranging=false;Remember();}};
        tile.MouseRightButtonUp+=(s,e)=>{e.Handled=true;WidgetMenu(name);};
        tile.PreviewMouseWheel+=(s,e)=>{
            if((Keyboard.Modifiers&ModifierKeys.Control)!=0){ResizeCard(name,w.Width+(e.Delta>0?24:-24));e.Handled=true;}
        };
    }
    void WidgetMenu(string n){
        if(!floats.ContainsKey(n))return;
        var win=floats[n];
        var menu=new ContextMenu{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),PlacementTarget=win,Placement=PlacementMode.MousePoint,HasDropShadow=false};
        var stack=new StackPanel{Width=221};
        var box=new Border{Child=stack,Background=cfg.light?C("#FCF6FAFF"):Brushes.Black,CornerRadius=new CornerRadius(17),BorderBrush=soft,BorderThickness=new Thickness(1),Padding=new Thickness(9)};
        menu.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'><ItemsPresenter/></ControlTemplate>");
        var item=new MenuItem{Header=box,StaysOpenOnClick=true,Padding=new Thickness(0)};
        item.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'><ContentPresenter ContentSource='Header'/></ControlTemplate>");
        menu.Items.Add(item);
        Action<string,Action> option=(title,go)=>{
            var b=B(title,()=>{menu.IsOpen=false;main.Dispatcher.BeginInvoke(go);});
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Height=31;Add(stack,b);
        };
        Add(stack,Margin(T(n,15,accent(n),true),10,4,0,7));
        var sizes=new UniformGrid{Columns=3};
        var choices=n==Alerts?new[]{AlertSize,188,244}:new[]{252,350,435};
        foreach(var v in choices){
            int width=v;
            var b=Chip(width==choices[0]?"Small":width==choices[1]?"Medium":"Large",()=>{menu.IsOpen=false;ResizeCard(n,width);},Math.Abs(win.Width-width)<5);
            b.IsEnabled=!Locked(n);if(!b.IsEnabled)b.Opacity=.5;Add(sizes,b);
        }
        Add(stack,sizes,Margin(new Border{Height=1,Background=soft},5,8,5,4));
        option(cfg.locked?"Unlock all widgets":Locked(n)?"Unlock position":"Lock position",()=>{
            if(cfg.locked){cfg.locked=false;cfg.fixedCards.Clear();}
            else if(!cfg.fixedCards.Remove(n))cfg.fixedCards.Add(n);
            win.Content=Card(n,true);Remember();
        });
        option(win.Topmost?"Move to desktop layer":"Keep above apps",()=>{win.Topmost=!win.Topmost;Styles(win);Remember();DesktopLayer();});
        option("Refresh",()=>Refresh(true));
        option("Desktop settings",Preferences);option("Show dashboard",ShowBoard);
        option("Remove widget",()=>win.Close());
        menu.IsOpen=true;
    }
    void Float(string name){
        if(floats.ContainsKey(name)){if(hidden)ToggleVisible();return;}
        var w=new Window();WindowStyleFor(w,"Daylight · "+name);
        w.ResizeMode=ResizeMode.NoResize;w.ShowInTaskbar=false;w.ShowActivated=false;
        bool square=name==Alerts;
        w.MinWidth=square?AlertSize:246;w.MinHeight=square?AlertSize:150;
        Position pos;cfg.windows.TryGetValue(name,out pos);
        Place(w,pos,square?AlertSize:SmallWidth,square?AlertSize:SmallHeight);
        if(square&&pos==null)PlaceAlerts(w);
        else if(pos==null){
            var r=SystemParameters.WorkArea;
            for(int i=0;i<12;i++){
                double x=r.Right-14-w.Width-i/4*(w.Width+12),y=r.Top+14+i%4*(w.Height+12);
                if(x<r.Left||y+w.Height>r.Bottom)continue;
                w.Left=x;w.Top=y;
                if(!floats.Values.Any(o=>new Rect(o.Left,o.Top,o.Width,o.Height).IntersectsWith(new Rect(x,y,w.Width,w.Height))))break;
            }
        }
        floats[name]=w;w.Content=Card(name,true);
        w.SizeChanged+=(s,e)=>{
            if(!square&&(e.PreviousSize.Width<CompactLimit)!=Compact(name))w.Content=Card(name,true);
        };
        w.SourceInitialized+=(s,e)=>{Styles(w);};
        w.Closed+=(s,e)=>{if(!quitting){floats.Remove(name);floatSlots.Remove(name);if(square)ForgetAlerts();Remember();if(floats.Count==0&&!main.IsVisible)ShowBoard();if(!test)Layout();}};
        if(!test)w.Opacity=.01;
        w.Show();
        if(square&&!arranging)PollAlerts();
        if(!arranging){DesktopLayer();Remember();}
    }
    void ArrangeAll(){
        var r=SystemParameters.WorkArea;arranging=true;hidden=false;
        int cols=3,rows=3;
        double h=Math.Min(SmallHeight,(r.Height-32-(rows-1)*12)/rows);
        double width=Math.Min((r.Width-32-(cols-1)*12)/cols,h*SmallWidth/SmallHeight);
        int i=0;
        foreach(var name in cfg.order.Concat(new[]{Alerts})){
            Float(name);var w=floats[name];w.Topmost=false;
            w.Width=name==Alerts?AlertSize:width;w.Height=name==Alerts?AlertSize:h;
            w.Left=r.Right-16-cols*width-(cols-1)*12+i%cols*(width+12)+(name==Alerts?width-AlertSize:0);
            w.Top=r.Top+16+(i/cols)*(h+12);i++;
            if(!w.IsVisible)w.Show();Styles(w);
        }
        arranging=false;cfg.desktopConfigured=true;cfg.alertsConfigured=true;Remember();DesktopLayer();Layout();PollAlerts();
    }
    void ToggleVisible(){
        if(floats.Count==0){ArrangeAll();return;}
        hidden=!hidden;
        foreach(var w in floats.Values){if(hidden)w.Hide();else{w.Show();Styles(w);}}
        DesktopLayer();
    }
    void SetPass(bool enabled){
        cfg.passthrough=enabled;foreach(var w in floats.Values)Styles(w);Save();
    }
    void SetLocked(bool enabled){
        cfg.locked=enabled;if(!enabled)cfg.fixedCards.Clear();Rebuild();Save();
    }
    void SwitchCard(string n){
        if(floats.ContainsKey(n))floats[n].Close();
        else {if(hidden)ToggleVisible();Float(n);Layout();}
    }
    System.Threading.EventWaitHandle summon;
    System.Threading.RegisteredWaitHandle listening;
    void ListenForDashboard(){
        summon=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,"Local\\Daylight_ShowBoard");
        listening=System.Threading.ThreadPool.RegisterWaitForSingleObject(summon,(s,t)=>main.Dispatcher.BeginInvoke(new Action(ShowBoard)),null,-1,false);
        Application.Current.Exit+=(s,e)=>{listening.Unregister(null);summon.Dispose();};
    }
    void InstallTray(){
        tray=new Forms.NotifyIcon{Text="Daylight  •  Desktop widgets",Icon=Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath)};
        var m=new Forms.ContextMenuStrip{ShowImageMargin=false,BackColor=Drawing.Color.FromArgb(34,40,58),ForeColor=Drawing.Color.White,RenderMode=Forms.ToolStripRenderMode.System};
        m.BackColor=Drawing.SystemColors.Menu;m.ForeColor=Drawing.SystemColors.MenuText;
        Action<string,Action> add=(title,a)=>{m.Items.Add(title,null,(s,e)=>main.Dispatcher.BeginInvoke(a));};
        add("Show dashboard",ShowBoard);m.Opening+=(s,e)=>{
            m.Items.Clear();
            add("Show dashboard",ShowBoard);
            add("Desktop settings",Preferences);
            add(hidden?"Show widgets":"Hide widgets",ToggleVisible);
            add(cfg.locked?"Unlock widgets":"Lock widgets",()=>SetLocked(!cfg.locked));
            add(cfg.passthrough?"Make widgets interactive":"Click through widgets",()=>SetPass(!cfg.passthrough));
            add(floats.ContainsKey(Alerts)?"Remove alerts widget":"Add alerts widget",()=>SwitchCard(Alerts));
            add("Arrange all widgets",ArrangeAll);
            m.Items.Add(new Forms.ToolStripSeparator());add("Quit Daylight",Quit);e.Cancel=false;
        };
        tray.ContextMenuStrip=m;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowBoard();};
        tray.Visible=true;
        Application.Current.Exit+=(s,e)=>{desktopTimer.Stop();tray.Visible=false;tray.Icon.Dispose();tray.Dispose();m.Dispose();};
    }
    void StartDesktop(){
        workBounds=SystemParameters.WorkArea;
        if(!test)InstallTray();
        if(!cfg.desktopConfigured){ArrangeAll();}
        else{
            arranging=true;
            foreach(var n in cfg.windows.Keys.ToList())if(Names.Contains(n)||n==Alerts)Float(n);
            if(!cfg.alertsConfigured){if(!floats.ContainsKey(Alerts))Float(Alerts);cfg.alertsConfigured=true;Remember();}
            arranging=false;DesktopLayer();Layout();
        }
        if(!test&&floats.Count>0)main.Hide();
        desktopTimer.Tick+=(s,e)=>DesktopLayer();desktopTimer.Start();
    }
}

