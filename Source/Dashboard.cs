using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Markup;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

partial class Board {
    static readonly string[] Names={"Weather","Calendar","Batteries","ChatGPT","University","Reminders","Mail","Music"};
    static string[] icons={"\uE706","\uE787","\uE83F","✦","\uE7BE","\uE9D5","\uE715","\uE8D6"};
    static string[] colors={"#FFDD81","#FF8290","#58EB9A","#EEEEEE","#89CDFF","#FFBC62","#80BCFF","#FF87B2"};
    static string[] dayColors={"#824300","#B32643","#057342","#643DB1","#155B9D","#9A5505","#145CB0","#B62261"};
    static CultureInfo en=CultureInfo.GetCultureInfo("en-GB");
    Settings cfg=Store.Read<Settings>(Store.Config)??new Settings();
    Snapshot feed=Store.Feed(Store.Local)??new Snapshot{events=new ScheduleItem[0],mail=new Message[0],brief=new string[0]};
    string drivePath;
    bool syncBusy, batteryBusy, mediaBusy, weatherBusy, quitting, hotkey, test;
    int[] cells={-2,-2,-2};
    readonly OutputMonitor audioOutput=new OutputMonitor();
    AudioReading outputReading=new AudioReading();
    OutputMonitor.Link outputLink;
    JblBattery jbl;
    string outputId;
    bool outputBusy;
    DateTime matchedAt;
    readonly ChargeTracker[] charge={new ChargeTracker(),new ChargeTracker(),new ChargeTracker()};
    Forecast weather;
    bool weatherFailed;string weatherError="";
    DateTime weatherAt=DateTime.MinValue;
    Window main=new Window();
    Dictionary<string,Window> floats=new Dictionary<string,Window>();
    Dictionary<string,Border> slots=new Dictionary<string,Border>();
    Dictionary<string,Border> floatSlots=new Dictionary<string,Border>();
    TextBlock clock,syncLabel;
    DispatcherTimer poll=new DispatcherTimer();
    int tick;DateTime lastDate=DateTime.Today;
    // The palette consists of fixed app colors. Share immutable brushes across widgets.
    static readonly Dictionary<string,Brush> palette=new Dictionary<string,Brush>();
    static Brush C(string s){
        Brush brush;
        if(!palette.TryGetValue(s,out brush)){
            brush=(Brush)new BrushConverter().ConvertFromString(s);brush.Freeze();palette.Add(s,brush);
        }
        return brush;
    }
    Brush ink {get{return C(cfg.light?"#16233C":"#FFFFFF");}}
    Brush muted {get{return C(cfg.light?"#475977":"#CCCCCC");}}
    Brush soft {get{return C(cfg.light?"#150A2540":"#19FFFFFF");}}
    Brush accent(string n){return n==Alerts?C(cfg.light?"#1260BD":"#72B6FF"):C((cfg.light?dayColors:colors)[Array.IndexOf(Names,n)]);}
    static Brush Blend(string a,string b,double angle=45){return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),angle);}
    TextBlock T(string s,double size,Brush color=null,bool bold=false) {
        return new TextBlock{Text=s??"",FontSize=size,Foreground=color??ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    static void Add(Panel p,params UIElement[] list){foreach(var v in list)p.Children.Add(v);}
    static void Put(DockPanel p,UIElement e,Dock d){DockPanel.SetDock(e,d);p.Children.Add(e);}
    static T Margin<T>(T c,double l,double t=0,double r=0,double b=0) where T:FrameworkElement {c.Margin=new Thickness(l,t,r,b);return c;}
    static ControlTemplate buttonTemplate=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
        <Border x:Name='B' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' CornerRadius='11' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border>
        <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#38A0B4FF'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='Background' Value='#448298C8'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='B' Property='Opacity' Value='.6'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
    Button B(string label,Action click,string hint=null,bool icon=false,bool filled=false){
        var b=new Button{Template=buttonTemplate,Content=label,FontSize=icon?14:12.5,FontWeight=icon?FontWeights.Normal:FontWeights.SemiBold,Foreground=ink,
            Background=filled?soft:Brushes.Transparent,Cursor=Cursors.Hand,Padding=new Thickness(icon?7:10,5,icon?7:10,5),MinHeight=27,ToolTip=hint};
        if(icon)b.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        AutomationProperties.SetName(b,hint??label);
        b.Click+=(s,e)=>{e.Handled=true;try{click();}catch(Exception ex){Notice(ex.Message);}};
        return b;
    }
    Button Icon(string glyph,Action a,string tip){return B(glyph,a,tip,true);}
    void Notice(string text){MessageBox.Show(text,"Daylight",MessageBoxButton.OK,MessageBoxImage.Information);}
    void Open(string url){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||
            !new[]{"mail.google.com","calendar.google.com","www.icloud.com","chatgpt.com","open-meteo.com","wttr.in","github.com"}.Contains(u.Host))return;
        Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});
    }
    void Save(){if(test)return;try{Store.Write(Store.Config,cfg);}catch{if(syncLabel!=null)syncLabel.Text="Couldn’t save preferences";}}
    void WindowStyleFor(Window w,string title){
        w.Title=title;w.WindowStyle=WindowStyle.None;w.ResizeMode=ResizeMode.CanResizeWithGrip;
        w.AllowsTransparency=true;w.Background=Brushes.Transparent;
        w.FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");w.UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
        if(test){w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;}
    }
    void Place(Window w,Position pos,double width,double height) {
        Rect r=SystemParameters.WorkArea;
        w.Width=Math.Min(r.Width,pos==null?width:Math.Max(w.MinWidth,pos.w));
        w.Height=Math.Min(r.Height,pos==null?height:Math.Max(w.MinHeight,pos.h));
        w.Left=pos==null?r.Left+(r.Width-w.Width)/2:Math.Min(r.Right-w.Width,Math.Max(r.Left,pos.x));
        w.Top=pos==null?r.Top+(r.Height-w.Height)/2:Math.Min(r.Bottom-w.Height,Math.Max(r.Top,pos.y));
        w.Topmost=pos!=null&&pos.pin;
    }
    Position Where(Window w){return new Position{x=w.Left,y=w.Top,w=w.Width,h=w.Height,pin=w.Topmost};}
    void Remember(){
        cfg.dashboard=Where(main);
        cfg.windows=floats.ToDictionary(p=>p.Key,p=>Where(p.Value));
        Save();
    }
    void Quit(){
        if(quitting)return;quitting=true;poll.Stop();Remember();
        foreach(var w in floats.Values.ToList())w.Close();
        Application.Current.Shutdown();
    }
    void ShowBoard(){if(!main.IsEnabled)return;main.Show();main.WindowState=WindowState.Normal;main.Activate();}
    void HideBoard(){if(floats.Count>0)main.Hide();else main.WindowState=WindowState.Minimized;}
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    void Attach(){
        var h=new WindowInteropHelper(main).Handle;
        hotkey=RegisterHotKey(h,731,0x4003,0x57);
        HwndSource.FromHwnd(h).AddHook((IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
            if(msg==0x312&&wp.ToInt32()==731){handled=true;if(main.IsVisible&&main.IsActive)HideBoard();else ShowBoard();}
            return IntPtr.Zero;
        });
    }
    Brush Back(){
        if(!cfg.light)return Brushes.Black;
        var group=new DrawingGroup();
        var area=new RectangleGeometry(new Rect(0,0,1100,800));
        group.Children.Add(new GeometryDrawing(Blend("#C6DAF5","#E2DBFE",42),null,area));
        Action<double,double,string> glow=(x,y,s)=>{
            var radial=new RadialGradientBrush((Color)ColorConverter.ConvertFromString(s),Colors.Transparent){Center=new Point(x,y),GradientOrigin=new Point(x,y),RadiusX=.62,RadiusY=.68};
            group.Children.Add(new GeometryDrawing(radial,null,area));
        };
        glow(.05,.08,"#A789D4FF");glow(.97,.82,"#A599ACFF");
        glow(.56,.02,"#8DFFF8DC");
        return new DrawingBrush(group){Stretch=Stretch.Fill};
    }
    void Layout() {
        slots.Clear();
        var board=new Grid{Width=1080,Height=788,Background=Brushes.Transparent};
        var frame=new Border{Background=Back(),CornerRadius=new CornerRadius(31),BorderBrush=C("#44FFFFFF"),BorderThickness=new Thickness(1),Child=board};
        var top=new DockPanel{Height=66,Margin=new Thickness(30,4,22,0),VerticalAlignment=VerticalAlignment.Top,Background=Brushes.Transparent};
        top.MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)main.DragMove();};
        var right=Row();
        clock=T("",17,ink,true);
        alertButton=B("",AlertList,"Notifications",false,true);UpdateAlertButton();
        Add(right,Margin(alertButton,0,0,18),Margin(clock,0,0,16),Icon("\uE72C",()=>Refresh(true),"Refresh widgets"),
            Icon(cfg.light?"\uE708":"\uE706",()=>{cfg.light=!cfg.light;Rebuild();Save();},"Switch light or dark mode"),
            Icon("\uE713",Preferences,"Settings"),Margin(Icon("\uE921",HideBoard,"Hide dashboard"),10),Icon("\uE8BB",()=>{if(floats.Count>0)HideBoard();else main.Close();},"Close dashboard"));
        Put(top,right,Dock.Right);
        var title=Row();
        Add(title,Margin(new Image{Source=main.Icon,Width=32,Height=32,Stretch=Stretch.Uniform},0,0,10),T("Daylight",25,ink,true),Margin(T(DateTime.Now.ToString("dddd, d MMMM",en),15,muted),17,4));
        Add(top,title);
        var grid=new Grid{Margin=new Thickness(16,65,16,43)};
        for(int i=0;i<3;i++){grid.RowDefinitions.Add(new RowDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());}
        int j=0;
        foreach(string name in cfg.order){
            var card=Card(name,false);
            int k=j++;
            Grid.SetRow(card,k/3);Grid.SetColumn(card,k%3);
            if(k==6)Grid.SetColumnSpan(card,2);
            if(k==7)Grid.SetColumn(card,2);
            card.AllowDrop=true;
            card.Drop+=(s,e)=>{
                string from=e.Data.GetData("Daylight.Card") as string;
                if(from==null||from==name||!cfg.order.Contains(from))return;
                int a=cfg.order.IndexOf(from),b=cfg.order.IndexOf(name);
                cfg.order[a]=name;cfg.order[b]=from;Layout();Save();
            };
            grid.Children.Add(card);
        }
        var foot=new DockPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(31,0,28,10)};
        Put(foot,B(hotkey?"Ctrl + Alt + W    ·    Dashboard":"Dashboard settings",Preferences,"Settings and shortcut"),Dock.Right);
        syncLabel=T("",12,muted);Add(foot,syncLabel);
        Add(board,top,grid,foot);
        main.Content=new Viewbox{Stretch=Stretch.Uniform,Child=frame};
        Status();
    }
    void Rebuild(){
        Layout();
        foreach(var kv in floats)kv.Value.Content=Card(kv.Key,true);
    }
    Border Card(string name,bool detached){
        int n=Array.IndexOf(Names,name);
        Brush glass=Brushes.Black;
        if(cfg.light){
            glass=detached?Blend("#F6FAFDFF","#F2DDEBFF"):Blend("#EFFFFFFF","#C6F1F6FF");
            if(name=="Weather")glass=Blend("#DF93D3FF","#EFE4F5FF");
            if(name=="Music")glass=Blend("#FFFFE2EE","#F2F9EDF8");
            if(name=="ChatGPT")glass=Blend("#FFF0E8FF","#F0F6F5FF");
        }
        var tile=new Border{Background=glass,CornerRadius=new CornerRadius(25),BorderBrush=C(cfg.light?"#BCFFFFFF":"#35FFFFFF"),BorderThickness=new Thickness(1),Margin=new Thickness(detached?1:7)};
        if(name==Alerts)return AlertCard(tile);
        if(detached && Compact(name))return CompactCard(name,tile);
        var inside=new DockPanel{Margin=new Thickness(17,11,14,12)};
        var header=new DockPanel{Height=29,Background=Brushes.Transparent};
        var actions=Row();
        if(detached){
            Add(actions,Icon("\uE712",()=>WidgetMenu(name),"Widget options"));
        }else{
            bool exists=floats.ContainsKey(name);
            var toggle=Icon(exists?"\uE73E":"\uE710",()=>SwitchCard(name),(exists?"Remove ":"Add ")+name+(exists?" from desktop":" to desktop"));
            if(exists)toggle.Foreground=accent(name);
            Add(actions,toggle);
        }
        Put(header,actions,Dock.Right);
        var label=Row();var glyph=T(icons[n],16,accent(name));
        if(n!=3)glyph.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        Add(label,glyph,Margin(T(name,15,ink,true),8));
        Add(header,label);
        Point origin=new Point();
        header.MouseLeftButtonDown+=(s,e)=>{origin=e.GetPosition(header);};
        header.MouseMove+=(s,e)=>{if(!detached&&e.LeftButton==MouseButtonState.Pressed&&(e.GetPosition(header)-origin).Length>7)DragDrop.DoDragDrop(header,new DataObject("Daylight.Card",name),DragDropEffects.Move);};
        header.Cursor=Cursors.SizeAll;
        Put(inside,header,Dock.Top);
        var content=new Border{Margin=new Thickness(0,6,2,0)};
        Add(inside,content);
        (detached?floatSlots:slots)[name]=content;
        content.Child=Body(name);
        if(detached){
            inside.Width=312;inside.Height=182;AttachCard(name,floats[name],tile,header,actions);
            tile.Child=new Viewbox{Child=inside,Stretch=Stretch.Uniform};
        }else tile.Child=inside;
        return tile;
    }
    void Paint(params string[] list) {
        foreach(string n in list){
            Border b;
            if(slots.TryGetValue(n,out b))b.Child=Body(n);
            if(floatSlots.TryGetValue(n,out b))b.Child=Compact(n)?CompactBody(n):Body(n);
        }
    }
    void Status(){
        if(clock==null)return;
        clock.Text=DateTime.Now.ToString("HH:mm");
        var stamp=Store.Date(feed.updated);
        syncLabel.Text=(drivePath!=null?"Feed connected":"Local copy")+"    ·    "+(stamp==DateTime.MinValue?"Waiting for data":"Last update   "+stamp.ToString("d MMM, HH:mm",en))+"    ·    "+(stamp<DateTime.Now.AddHours(-15)?"Update overdue":"Checks every 30 seconds");
        if(String.IsNullOrEmpty(feed.updated))syncLabel.Text="Choose an optional feed in Settings for mail, events and briefings.";syncLabel.ToolTip=drivePath??"Set the synced file in Settings";
    }
    string validatedFeed;
    async void Sync(){
        if(syncBusy)return;syncBusy=true;
        try{
            string pick=cfg.path;
            var found=await Task.Run(()=>{
                var p=Store.Detect(pick);
                var text=p==null?null:Store.ReadText(p);
                // Compare exact content even if the sync provider preserves timestamps or file size.
                if(text!=null&&text==validatedFeed)return Tuple.Create(p,feed);
                var data=Store.ParseFeed(text);
                validatedFeed=data!=null&&text.Length<=65536?text:null;
                return Tuple.Create(p,data);
            });
            drivePath=found.Item2!=null?found.Item1:null;
            if(pick!=cfg.path){validatedFeed=null;return;}if(drivePath!=null&&Store.Date(found.Item2.updated)>Store.Date(feed.updated)){
                feed=found.Item2;
                try{Store.Write(Store.Local,feed);}catch{}
                Paint("Calendar","Mail","University","ChatGPT");
            }
        }finally{syncBusy=false;Status();}
    }
    void DisplayOutput(AudioReading next){
        bool changed=charge[2].Update(outputId,next.Level,next.Charging,DateTime.UtcNow);
        if(!changed&&next.Name==outputReading.Name&&next.Detail==outputReading.Detail&&next.Level==outputReading.Level&&next.Speakers==outputReading.Speakers)return;
        outputReading=next;cells[2]=next.Level;Paint("Batteries");
    }
    async void AudioBattery(bool force){
        if(outputBusy||quitting)return;
        outputBusy=true;
        try{
            var lookup=Task.Run(()=>audioOutput.Current());
            if(await Task.WhenAny(lookup,Task.Delay(5000))!=lookup)throw new TimeoutException();
            var device=await lookup;
            if(quitting)return;
            string id=device==null?null:device.Id;
            bool changed=id!=outputId;
            if(changed||device==null){
                outputId=id;outputLink=null;jbl=null;
                DisplayOutput(OutputMonitor.Describe(device));
            }
            if(device==null)return;
            if(changed||force||(DateTime.UtcNow-matchedAt).TotalSeconds>=(outputLink==null?6:30)){
                var match=Task.Run(()=>OutputMonitor.Match(device));
                if(await Task.WhenAny(match,Task.Delay(5000))!=match)throw new TimeoutException();
                outputLink=await match;matchedAt=DateTime.UtcNow;
            }
            var result=await Task.Run(()=>OutputMonitor.Read(device,outputLink,force));
            if(!quitting&&outputLink!=null&&result.Go4&&result.Level<0){
                if(jbl==null||jbl.Address!=outputLink.Address)jbl=new JblBattery(outputLink.Address);
                result=jbl.Poll(result,force);
            }else jbl=null;
            if(!quitting)DisplayOutput(result);
        }catch(Exception){
            outputId=null;outputLink=null;jbl=null;
            if(!quitting)DisplayOutput(new AudioReading{Detail="Waiting for Windows audio output"});
        }finally{outputBusy=false;}
    }
    void SurfaceBattery(){
        bool charging;
        int level=PowerSource.Laptop(out charging);
        bool changed=charge[0].Update("Surface",level,charging,DateTime.UtcNow);
        if(changed||cells[0]!=level){cells[0]=level;Paint("Batteries");}
    }
    async void Batteries(){
        SurfaceBattery();
        if(batteryBusy)return;batteryBusy=true;
        try{
            var phone=Task.Run(()=>PowerSource.Phone());
            var sample=await Task.WhenAny(phone,Task.Delay(9000))==phone?await phone:new PhoneReading();
            if(quitting)return;
            bool changed=charge[1].Update(sample.Id,sample.Level,sample.Charging,DateTime.UtcNow);
            if(changed||cells[1]!=sample.Level){cells[1]=sample.Level;Paint("Batteries");}
        }finally{batteryBusy=false;}
    }
    async void Player(){
        if(mediaBusy)return;mediaBusy=true;
        try{var last=Music.title+Music.artist+Music.playing;await Music.Check();if(last!=Music.title+Music.artist+Music.playing)Paint("Music");}finally{mediaBusy=false;}
    }
    async void Weather(){
        if(weatherBusy)return;weatherBusy=true;int c=cfg.city;
        try{weather=await Task.Run(()=>Forecast.Get(c));weatherFailed=false;try{Store.Write(Path.Combine(Store.Home,"forecast.json"),weather);}catch{}}
        catch(Exception ex){weatherFailed=true;weatherError=ex.Message;}
        weatherBusy=false;weatherAt=DateTime.Now;Paint("Weather");
        if(c!=cfg.city)Weather();
    }
    DateTime lastScheduleCheck=DateTime.MinValue;
    void RefreshSchedule(bool manual,DateTime now){
        var previous=lastScheduleCheck;lastScheduleCheck=now;
        bool reset=manual||now.Date!=previous.Date||now<previous;
        if(reset||feed.events.Any(x=>x.Until>previous&&x.Until<=now))Paint("Calendar","University");
        if(reset||cfg.tasks.Any(x=>!x.done&&x.due>=previous&&x.due<=now))Paint("Reminders");
        if(now.Date!=previous.Date)Paint("Mail");
    }
    void Refresh(bool manual){
        AudioBattery(manual);Batteries();Sync();Player();PollAlerts();
        if(manual||(DateTime.Now-weatherAt).TotalMinutes>(weatherFailed?5:20))Weather();
        Status();RefreshSchedule(manual,DateTime.Now);
    }
    void Start(bool check){
        test=check;
        if(cfg.city<0||cfg.city>=Forecast.Names.Length)cfg.city=0;
        if(cfg.order.Count!=Names.Length||Names.Except(cfg.order).Any())cfg.order=Names.ToList();
        weather=Store.Read<Forecast>(Path.Combine(Store.Home,"forecast.json"));if(test&&!smoke)LoadSamples();
        using(var glyph=System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath)){
            if(glyph!=null){
                var logo=Imaging.CreateBitmapSourceFromHIcon(glyph.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                logo.Freeze();main.Icon=logo;
            }
        }
        WindowStyleFor(main,"Daylight");main.MinWidth=740;main.MinHeight=520;
        double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Width-36)/1082,(SystemParameters.WorkArea.Height-20)/790));
        Place(main,cfg.dashboard,1082*scale,790*scale);
        main.SourceInitialized+=(s,e)=>{if(!test){Attach();ListenForDashboard();}};
        main.Closing+=(s,e)=>{if(!quitting){quitting=true;Remember();poll.Stop();foreach(var w in floats.Values.ToList())w.Close();}};
        main.KeyDown+=(s,e)=>{if(e.Key==Key.Escape)HideBoard();if(e.Key==Key.F5)Refresh(true);};
        // StartDesktop lays out the dashboard once, after restoring the desktop widgets.
        // Keep it ready so the shortcut can reopen it without rebuilding the visual tree.
        main.ShowActivated=false;main.Show();main.ShowActivated=true;StartDesktop();
        if(!test&&floats.Count==0)ShowBoard();
        if(test&&!smoke){main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{try{SelfTest();}catch(Exception e){Log(e);Environment.Exit(1);}}));Application.Current.Run();return;}
        main.Dispatcher.BeginInvoke(new Action(()=>Refresh(true)));
        poll.Interval=TimeSpan.FromSeconds(3);
        poll.Tick+=(s,e)=>{
            tick++;if(main.IsVisible||floats.ContainsKey("Music"))Player();
            if(tick%10!=0&&(tick%2==0||alertPanel!=null))PollAlerts();
            if(tick%10!=0&&(main.IsVisible||(!hidden&&floats.ContainsKey("Batteries")))){
                AudioBattery(false);
                if(tick%5==0)Batteries();else SurfaceBattery();
            }
            if(tick%10==0){if(lastDate!=DateTime.Today){lastDate=DateTime.Today;Layout();}Refresh(false);CheckDue();}
        };poll.Start();if(!test)CheckDue();
    }
    static bool smoke;
    static string SmokePath(){return Path.Combine(Store.Home,"smoke.log");}
    static void Log(object value){try{File.AppendAllText(Path.Combine(Store.Home,"crash.log"),DateTime.Now+" "+value+Environment.NewLine);}catch{}}
    [STAThread] static void Main(string[] args){
        smoke=args.Contains("--smoke");bool check=smoke||args.Contains("--test");AppDomain.CurrentDomain.UnhandledException+=(s,e)=>Log(e.ExceptionObject);
        using(var mutex=new System.Threading.Mutex(false,"Local\\DaylightBoard_v1"+(check?"Test":""))){
            if(!mutex.WaitOne(0)){if(check){Environment.ExitCode=2;return;}try{using(var signal=System.Threading.EventWaitHandle.OpenExisting("Local\\Daylight_ShowBoard"))signal.Set();}catch{}return;}
            try{
                // Static, transparent cards need no continuously resident GPU rendering context.
                // Keep a hardware option for machines with different graphics drivers.
                if(!args.Contains("--hardware"))RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                var app=new Application();
                app.DispatcherUnhandledException+=(s,e)=>{Log(e.Exception);Environment.Exit(1);}; var board=new Board();board.Start(check);if(smoke){var t=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};t.Tick+=(s,e)=>{File.WriteAllText(SmokePath(),"done "+board.slots.Count);board.Quit();};t.Start();app.Run();}
                if(!check)app.Run();
            }catch(Exception e){if(check)File.WriteAllText(Path.Combine(Store.Home,"test.log"),e.ToString());else MessageBox.Show(e.Message,"Daylight");Environment.ExitCode=1;}
        }
    }
}



