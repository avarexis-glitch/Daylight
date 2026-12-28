using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

// Only the current Notification Center snapshot is retained, in memory.
// Phone Link alerts arrive through the same Windows API as desktop alerts.
partial class Board {
    const string Alerts="Alerts";
    const int AlertSize=140;
    enum AlertState { Checking, Ready, Permission, Blocked, Unavailable }
    sealed class Alert {
        public uint Id;
        public DateTime At;
        public string App,Title,Body;
        public bool Phone;
        public string Time {
            get {return At.ToLocalTime().Date==DateTime.Today?At.ToLocalTime().ToString("HH:mm"):At.ToLocalTime().ToString("d MMM",en);}
        }
        public bool Same(Alert other){
            return Id==other.Id&&At==other.At&&App==other.App&&Title==other.Title&&Body==other.Body&&Phone==other.Phone;
        }
    }
    AlertState alertState;
    Alert[] alerts=new Alert[0];
    int totalAlerts,alertGeneration;
    DateTime alertDay;
    bool alertBusy;
    Button alertButton;
    StackPanel alertPanel;
    static string CleanAlert(string text,int limit){
        var s=(text??"").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
        if(s.Length<=limit)return s;
        return s.Substring(0,Char.IsHighSurrogate(s[limit-1])?limit-1:limit)+"\u2026";
    }
    static Alert ReadAlert(UserNotification item){
        try{
            var binding=item.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
            if(binding==null)return null;
            var lines=binding.GetTextElements().Select(x=>CleanAlert(x.Text,500)).Where(x=>x.Length>0).ToArray();
            if(lines.Length==0)return null;
            string app="",appId="";
            try{appId=item.AppInfo.AppUserModelId??"";app=CleanAlert(item.AppInfo.DisplayInfo.DisplayName,80);}catch{}
            bool phone=appId.StartsWith("Microsoft.YourPhone_",StringComparison.OrdinalIgnoreCase)||
                String.Equals(app,"Phone Link",StringComparison.OrdinalIgnoreCase)||String.Equals(app,"Mobile connecté",StringComparison.OrdinalIgnoreCase);
            return new Alert{Id=item.Id,At=item.CreationTime.UtcDateTime,Phone=phone,
                App=phone?"Phone Link":app.Length==0?"Windows":app,Title=lines[0],Body=CleanAlert(String.Join(" ",lines.Skip(1)),900)};
        }catch{return null;} // A toast can disappear while Windows resolves it.
    }
    static Alert[] Latest(IEnumerable<Alert> rows){
        return rows.Where(x=>x!=null).OrderByDescending(x=>x.At).ThenByDescending(x=>x.Id).Take(20).ToArray();
    }
    void SetAlerts(AlertState state,Alert[] next=null,int count=0){
        next=next??new Alert[0];
        if(state==alertState&&count==totalAlerts&&alertDay==DateTime.Today&&alerts.Length==next.Length&&
           alerts.Zip(next,(a,b)=>a.Same(b)).All(s=>s))return;
        alerts=next;totalAlerts=count;alertState=state;alertDay=DateTime.Today;
        UpdateAlertButton();
        Border slot;if(floatSlots.TryGetValue(Alerts,out slot))slot.Child=AlertBody();
        if(alertPanel!=null)FillAlerts();
    }
    void ForgetAlerts(){
        alertGeneration++;SetAlerts(AlertState.Checking);
    }
    async void PollAlerts(bool request=false){
        if(test||quitting||alertBusy||(!floats.ContainsKey(Alerts)&&alertPanel==null))return;
        alertBusy=true;int version=alertGeneration;
        try{
            var listener=UserNotificationListener.Current;
            var access=request?await PowerSource.Run(listener.RequestAccessAsync()):listener.GetAccessStatus();
            if(quitting||version!=alertGeneration)return;
            if(access!=UserNotificationListenerAccessStatus.Allowed){
                SetAlerts(access==UserNotificationListenerAccessStatus.Denied&&(request||alertState==AlertState.Blocked)
                    ?AlertState.Blocked:AlertState.Permission);
                return;
            }
            var pending=PowerSource.Run(listener.GetNotificationsAsync(NotificationKinds.Toast));
            if(await Task.WhenAny(pending,Task.Delay(5000))!=pending)throw new TimeoutException();
            var snapshot=await pending;
            if(quitting||version!=alertGeneration)return;
            var parsed=snapshot.Select(ReadAlert).Where(x=>x!=null).ToArray();
            SetAlerts(AlertState.Ready,Latest(parsed),parsed.Length);
        }catch(Exception ex){
            if(!quitting&&version==alertGeneration)SetAlerts(ex is UnauthorizedAccessException?AlertState.Blocked:AlertState.Unavailable);
        }finally{alertBusy=false;}
    }
    void PlaceAlerts(Window w){
        var r=SystemParameters.WorkArea;
        Func<double,double,bool> put=(x,y)=>{
            var rect=new Rect(x,y,w.Width,w.Height);
            if(!r.Contains(rect))return false;
            rect.Inflate(9,9);
            if(floats.Values.Any(o=>rect.IntersectsWith(new Rect(o.Left,o.Top,o.Width,o.Height))))return false;
            w.Left=x;w.Top=y;return true;
        };
        // Fill a gap alongside the existing stack without moving locked tiles.
        foreach(var o in floats.Values.OrderByDescending(x=>x.Top).ThenBy(x=>x.Left))
            if(put(o.Left+o.Width-w.Width,o.Top-w.Height-12))return;
        for(double x=r.Right-w.Width-14;x>=r.Left;x-=w.Width+12)
            for(double y=r.Bottom-w.Height-14;y>=r.Top;y-=w.Height+12)
                if(put(x,y))return;
    }
    TextBlock Bell(double size){
        var t=T("\uEA8F",size,accent(Alerts));
        t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
    }
    void UpdateAlertButton(){
        if(alertButton==null)return;
        var row=Row();Add(row,Bell(15),Margin(T(totalAlerts>0?"Alerts  "+totalAlerts:"Alerts",13,ink,true),7));
        alertButton.Content=row;
        AutomationProperties.SetName(alertButton,!floats.ContainsKey(Alerts)?"Notifications and widget options":
            alertState==AlertState.Ready?"Notifications, "+totalAlerts+" available":"Notifications, "+alertState);
    }
    Border AlertCard(Border tile){
        tile.CornerRadius=new CornerRadius(20);
        var root=new DockPanel{Width=136,Height=136};
        var head=new DockPanel{Height=25,Margin=new Thickness(10,6,6,1),Background=Brushes.Transparent};
        var menu=Row();Add(menu,Mini("\uE712",()=>WidgetMenu(Alerts),"Widget options",true));
        Put(head,menu,Dock.Right);
        Put(head,Margin(Bell(15),1,0,6),Dock.Left);Add(head,T("Alerts",14,ink,true));
        Put(root,head,Dock.Top);
        var slot=new Border{Margin=new Thickness(7,0,7,7),Child=AlertBody()};
        floatSlots[Alerts]=slot;Add(root,slot);
        AttachCard(Alerts,floats[Alerts],tile,head,menu);
        tile.Child=new Viewbox{Child=root,Stretch=Stretch.Uniform};
        return tile;
    }
    string EmptyLabel(){
        switch(alertState){
            case AlertState.Permission:return "Allow alerts";
            case AlertState.Blocked:return "Access off";
            case AlertState.Ready:return "All caught up";
            case AlertState.Unavailable:return "Try again";
            default:return "Checking\u2026";
        }
    }
    UIElement AlertBody(){
        var p=new StackPanel{Margin=new Thickness(3,0,3,0),VerticalAlignment=VerticalAlignment.Center};
        if(alerts.Length==0){
            var glyph=Bell(22);glyph.HorizontalAlignment=HorizontalAlignment.Center;
            var title=T(EmptyLabel(),13,ink,true);title.TextAlignment=TextAlignment.Center;
            var sub=T(alertState==AlertState.Ready?"No new alerts":alertState==AlertState.Checking?"Windows":"Tap for details",12,muted);
            sub.TextAlignment=TextAlignment.Center;
            Add(p,glyph,Margin(title,0,5),Margin(sub,0,1));
        }else{
            foreach(var a in alerts.Take(2)){
                if(p.Children.Count!=0)Add(p,Margin(new Border{Height=1,Background=soft},0,5,0,5));
                var meta=new DockPanel{Height=17};
                Put(meta,Margin(T(a.Time,11,muted),4),Dock.Right);
                Add(meta,T(a.App,12,a.Phone?accent("Batteries"):accent(Alerts),true));
                Add(p,meta,Margin(T(a.Title,13.5,ink,true),0,1));
                if(alerts.Length==1&&a.Body.Length>0)Add(p,Margin(Lines(a.Body,12.5,16,2,false),0,2));
            }
        }
        var b=Line(p,AlertList,"See recent notifications",97);b.Padding=new Thickness(0);return b;
    }
    void AlertList(){
        if(alertPanel!=null)return;
        Dialog("Notifications",(w,p)=>{
            var toggle=B(floats.ContainsKey(Alerts)?"Remove from desktop":"Add to desktop",()=>{w.Close();SwitchCard(Alerts);},null,false,true);
            var actions=Row();Add(actions,toggle,Margin(B("Refresh",()=>PollAlerts()),8));
            Add(p,actions,Margin(Wrap("Windows alerts and iPhone notifications shared through Phone Link. Previews stay on this PC and disappear when cleared in Windows.",13,muted),0,12,0,10));
            alertPanel=new StackPanel();Add(p,alertPanel);
            w.Closed+=(s,e)=>{alertPanel=null;if(!floats.ContainsKey(Alerts))ForgetAlerts();};
            FillAlerts();PollAlerts();
        });
    }
    void FillAlerts(){
        var p=alertPanel;p.Children.Clear();
        if(alerts.Length==0){
            Add(p,Margin(T(EmptyLabel(),17,ink,true),0,6,0,6));
            if(alertState==AlertState.Permission||alertState==AlertState.Blocked){
                Add(p,Margin(Wrap("Daylight needs permission to read Notification Center and show the latest two previews on your desktop.",13,muted),0,0,0,10));
                if(alertState==AlertState.Blocked)
                    Add(p,B("Windows notification privacy",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-notifications"){UseShellExecute=true}),null,false,true));
                else Add(p,B("Allow notifications",()=>PollAlerts(true),null,false,true));
            }else if(alertState==AlertState.Unavailable)Add(p,Wrap("Windows notification history is unavailable. Daylight will retry automatically.",13,muted));
            return;
        }
        if(totalAlerts>alerts.Length)Add(p,T("Latest "+alerts.Length+" of "+totalAlerts,12,muted));
        foreach(var a in alerts){
            var row=new StackPanel();
            var meta=new DockPanel();
            Put(meta,T(a.At.ToLocalTime().ToString("ddd d MMM, HH:mm",en),12,muted),Dock.Right);
            Add(meta,T(a.App,13,a.Phone?accent("Batteries"):accent(Alerts),true));
            Add(row,meta,Margin(Wrap(a.Title,15,ink,true),0,4));
            if(a.Body.Length>0)Add(row,Margin(Wrap(a.Body,13,muted),0,3));
            Add(p,Margin(new Border{Child=row,Background=soft,Padding=new Thickness(12,9,12,10),CornerRadius=new CornerRadius(14)},0,6));
        }
    }
    void CheckAlerts(Action<bool,string> check){
        var w=floats[Alerts];w.UpdateLayout();
        check(w.Width==AlertSize&&w.Height==AlertSize,"Half-area square alert widget");
        var now=DateTime.UtcNow;
        var rows=Latest(new[]{new Alert{App="Mail",Title="Lecture notes",Body="Slides for Monday",At=now.AddMinutes(-3)},null,
            new Alert{App="Phone Link",Phone=true,Title="Messages",Body="See you soon",At=now}});
        check(rows.Length==2&&rows[0].Phone&&Latest(Enumerable.Repeat(rows[0],25)).Length==20,"Newest alerts first and bounded history");
        SetAlerts(AlertState.Ready,rows,2);w.UpdateLayout();AlertList();
        var body=floatSlots[Alerts];
        check(body.Child.RenderSize.Height<=98&&body.ActualWidth>=120,"Two notification previews fit");
        SetAlerts(AlertState.Ready,rows.Take(1).ToArray(),1);w.UpdateLayout();
        SetAlerts(AlertState.Permission);w.UpdateLayout();AlertList();
        check(alerts.Length==0&&totalAlerts==0,"Clear previews on access loss");
        SetAlerts(AlertState.Ready);w.UpdateLayout();AlertList();
    }
}
