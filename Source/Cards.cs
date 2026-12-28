using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Automation;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Win32;
using File=System.IO.File;
using IOPath=System.IO.Path;

partial class Board {
    int day,briefIndex,examIndex;
    string filter="All";
    static string[] accounts={"All","School","Personal","iCloud"};
    UIElement Body(string name){
        switch(name){
            case "Weather":return Sky();
            case "Calendar":return Agenda();
            case "University":return Study();
            case "Mail":return Mail();
            case "ChatGPT":return Brief();
            case "Reminders":return Tasks();
            case "Batteries":return Battery();
            default:return Audio();
        }
    }
    Button Line(UIElement child,Action a,string hint,double height){
        var b=B("",a,hint);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.Height=height;b.Padding=new Thickness(1,0,1,0);b.Content=child;return b;
    }
    TextBlock Wrap(string s,double size,Brush brush=null,bool bold=false){
        var t=T(s,size,brush,bold);t.TextWrapping=TextWrapping.Wrap;return t;
    }
    Button Chip(string label,Action click,bool selected=false){
        var b=B(label,click,null,false,selected);b.Padding=new Thickness(8,3,8,3);b.FontSize=12;b.Foreground=selected?ink:muted;return b;
    }
    UIElement Sky(){
        var p=new StackPanel(); var a=new DockPanel();
        var city=B(Forecast.Names[cfg.city]+"  ⌄",Cities,"Choose weather location");city.FontSize=17;city.Padding=new Thickness(0); 
        Put(a,city,Dock.Left);
        string provider=weather==null?"Open-Meteo":weather.provider;var link=B(provider+" ↗",()=>Open(provider=="wttr.in"?"https://wttr.in/":"https://open-meteo.com/"),"Forecast data by "+provider);link.FontSize=11;link.Foreground=muted;
        link.HorizontalAlignment=HorizontalAlignment.Right;Put(a,link,Dock.Right);Add(p,a);
        if(weather==null||weather.index!=cfg.city){
            Add(p,Margin(T(weatherFailed?"Weather unavailable":"Getting forecast…",21,ink,true),0,20),Margin(B("Refresh",Weather,"Retry forecast "+weatherError,false,true),0,9));return p;
        }
        var w=weather;var line=new DockPanel();
        var sym=T(w.code==0?(w.day?"☀":"☾"):w.code>=95?"ϟ":w.code>=71&&w.code<=77?"❄":w.code>=51?"☂":"☁",50,w.code==0&&w.day?accent("Weather"):ink);
        sym.FontFamily=new FontFamily("Segoe UI Symbol");
        Put(line,Margin(sym,0,0,10),Dock.Right);
        Put(line,Margin(T(w.degrees+"°",50,ink),0,-5,13),Dock.Left);
        var desc=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Add(desc,T(w.Summary,16,ink,true),T("H "+w.high+"°    L "+w.low+"°",13,muted));
        Add(line,desc);Add(p,line);
        Add(p,Margin(T("Feels like "+w.feels+"°     ·     Rain "+w.rain+"%     ·     "+w.wind+" km/h",13),0,6),
            Margin(T((weatherFailed?"Saved forecast   ·   ":"Updated   ")+w.read.ToString("d MMM, HH:mm",en),11.5,muted),0,6));
        return p;
    }
    void Cities(){
        Dialog("Weather location",(w,p)=>{
            for(int i=0;i<Forecast.Names.Length;i++){int j=i;
                Add(p,Margin(B(Forecast.Names[j]+(cfg.city==j?"   ✓":""),()=>{cfg.city=j;Save();w.Close();weatherFailed=false;Paint("Weather");Weather();},null,false,true),0,5));}
        });
    }
    List<ScheduleItem> Upcoming(){return feed.events.Where(x=>x.Until>DateTime.Now).OrderBy(x=>x.At).ToList();}
    UIElement Agenda(){
        var p=new StackPanel();var head=new DockPanel();
        var arrows=Row();
        Add(arrows,Icon("\uE76B",()=>{day--;Paint("Calendar");},"Previous day"),Icon("\uE76C",()=>{day++;Paint("Calendar");},"Next day"),Chip("Agenda",()=>EventList(false),true));
        Put(head,arrows,Dock.Right);
        DateTime date=DateTime.Today.AddDays(day);
        var title=B(day==0?"Up next":date.ToString("ddd, d MMM",en),()=>{day=0;Paint("Calendar");},"Return to upcoming events");
        title.HorizontalAlignment=HorizontalAlignment.Left;title.FontSize=16;title.Padding=new Thickness(1);Add(head,title);Add(p,head);
        var entries=day==0?Upcoming():feed.events.Where(x=>x.At.Date==date).OrderBy(x=>x.At).ToList();
        if(!entries.Any())Add(p,Margin(T("No events in this update",14,muted),0,18));
        foreach(var x in entries.Take(3)){
            var line=new DockPanel();
            var when=x.At.Date==DateTime.Today||day!=0?x.At.ToString("HH:mm"):x.At.ToString("dd MMM  HH:mm",en);
            Put(line,new Border{Background=accent(x.source=="Google"?"Mail":"Calendar"),Width=3,CornerRadius=new CornerRadius(2),Height=21,Margin=new Thickness(0,0,8,0)},Dock.Left);
            var time=T(when,12,muted,true);time.Width=when.Length>6?97:51;
            Put(line,time,Dock.Left);
            Add(line,T(x.title.Replace("Revision: ",""),13.4,ink,true));
            Add(p,Line(line,()=>EventList(false),x.title+" · "+x.source,36));
        }
        return p;
    }
    bool IsExam(ScheduleItem x){
        string s=x.title.ToLowerInvariant();return s.Contains("partiel")||s.Contains("partial exam")||s.Contains("exam")||s.Contains("parcial");
    }
    UIElement Study(){
        var p=new StackPanel();var list=Upcoming().Where(IsExam).ToList();
        var top=new DockPanel();var buttons=Row();
        Add(buttons,Icon("\uE76B",()=>{examIndex=(examIndex+Math.Max(1,list.Count)-1)%Math.Max(1,list.Count);Paint("University");},"Previous exam"),
            Icon("\uE76C",()=>{examIndex++;Paint("University");},"Next exam"));
        Put(top,buttons,Dock.Right);Add(top,T("UPCOMING EXAMS",11.5,accent("University"),true));Add(p,top);
        if(list.Count>0){
            var x=list[examIndex%list.Count];
            int d=(x.At.Date-DateTime.Today).Days;
            var line=Row();Add(line,T(d<1?"Today":d+(d==1?" day":" days"),29,ink,true),Margin(T(x.At.ToString("ddd d MMM, HH:mm",en),13,muted),13,7));
            var title=T(x.title.Split(new[]{" — "},StringSplitOptions.None).Last(),16,ink,true);title.ToolTip=x.title;
            Add(p,line,title);
        }else Add(p,T("No upcoming exams",17));
        var next=Upcoming().FirstOrDefault(x=>x.title.StartsWith("Revision",StringComparison.OrdinalIgnoreCase));
        var plan=new DockPanel();
        Put(plan,Margin(Chip("Study plan",()=>EventList(true),true),8),Dock.Right);
        var txt=T(next==null?"View your study plan":next.title.Split('—')[0].Trim(),12.5,muted);if(next!=null)txt.ToolTip=next.title;
        Add(plan,txt);Add(p,Margin(plan,0,11));return p;
    }
    void EventList(bool university){
        Dialog(university?"Exams & revision":"Upcoming events",(w,p)=>{
            var bar=Row();
            Add(bar,Chip("Google Calendar ↗",()=>Open("https://calendar.google.com/"),true),Margin(Chip("iCloud ↗",()=>Open("https://www.icloud.com/calendar/"),true),6));
            Add(p,bar);
            var date=DateTime.MinValue;
            foreach(var x in Upcoming().Where(x=>!university||IsExam(x)||x.title.StartsWith("Revision",StringComparison.OrdinalIgnoreCase))){
                if(x.At.Date!=date){date=x.At.Date;Add(p,Margin(T(date.ToString("dddd, d MMMM",en),16,accent("University"),true),0,19,0,3));}
                Add(p,Margin(Wrap(x.title,14,ink,true),0,7),T(x.At.ToString("HH:mm")+" – "+x.Until.ToString("HH:mm")+"   ·   "+x.source,12,muted));
            }
        });
    }
    UIElement Brief(){
        var p=new DockPanel();var tail=new DockPanel();
        Put(tail,B("Full briefing",FullBrief,null,false,true),Dock.Left);
        var ar=Row();ar.HorizontalAlignment=HorizontalAlignment.Right;
        int n=Math.Max(1,feed.brief.Length);
        Add(ar,Icon("\uE76B",()=>{briefIndex=(briefIndex+n-1)%n;Paint("ChatGPT");},"Previous insight"),
            T((briefIndex%n+1)+" / "+n,12,muted),Icon("\uE76C",()=>{briefIndex++;Paint("ChatGPT");},"Next insight"));
        Put(tail,ar,Dock.Right);Put(p,tail,Dock.Bottom);
        Put(p,T("DAILY BRIEFING",11.5,accent("ChatGPT"),true),Dock.Top);
        var t=Wrap(feed.brief.Length==0?"Waiting for your first update.":feed.brief[briefIndex%n],16,ink,true);
        t.LineHeight=21;t.MaxHeight=84;Add(p,t);return p;
    }
    void FullBrief(){
        Dialog("ChatGPT briefing",(w,p)=>{
            Add(p,T(String.IsNullOrEmpty(feed.updated)?"Choose a feed in Settings.":Store.Date(feed.updated).ToString("dddd d MMMM, HH:mm",en),13,muted));
            int i=0;
            foreach(var entry in feed.brief){
                Add(p,Margin(T("0"+(++i),13,accent("ChatGPT"),true),0,17),Wrap(entry,16));
            }
            Add(p,Margin(B("Open ChatGPT ↗",()=>Open("https://chatgpt.com/"),null,false,true),0,20));
        });
    }
    UIElement Mail(){
        var p=new StackPanel();var head=new DockPanel();
        Put(head,Chip("View all",MailList,true),Dock.Right);
        var tabs=Row();foreach(var a in accounts)Add(tabs,Chip(a,()=>{filter=a;Paint("Mail");},a==filter));
        Add(head,tabs);Add(p,head);
        var items=filter=="All"?accounts.Skip(1).Select(a=>feed.mail.FirstOrDefault(x=>x.account==a)).Where(m=>m!=null):feed.mail.Where(x=>x.account==filter).OrderByDescending(x=>Store.Date(x.date)).Take(3);
        foreach(var m in items){
            var row=new DockPanel();
            var provider=T(m.account,12,accent(m.account=="School"?"University":m.account=="iCloud"?"Batteries":"ChatGPT"),true);
            provider.Width=61;Put(row,provider,Dock.Left);
            Put(row,Margin(T(Store.Date(m.date).ToString("d MMM",en),12,muted),7),Dock.Right);
            Add(row,T(m.subject,13.4,ink,true));
            Add(p,Line(row,()=>OpenMail(m),m.from+" · "+m.subject,36));
        }
        return p;
    }
    void OpenMail(Message m){Open(m.account=="iCloud"?"https://www.icloud.com/mail/":(m.url??"https://mail.google.com/"));}
    void MailList(){
        Dialog("Mail",(w,p)=>{
            foreach(string a in accounts.Skip(1)){
                Add(p,Margin(T(a,17,accent("Mail"),true),0,12));
                foreach(var m in feed.mail.Where(x=>x.account==a).OrderByDescending(x=>Store.Date(x.date))){
                    Add(p,Margin(T(m.from+"   ·   "+Store.Date(m.date).ToString("d MMM HH:mm",en),12,muted),0,11));
                    var b=B("",()=>OpenMail(m),m.account=="iCloud"?"Open iCloud inbox":"Open in Gmail");
                    b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Padding=new Thickness(0,4,0,4);b.Content=Wrap(m.subject+" ↗",14,ink,true);Add(p,b);
                }
            }
        });
    }
    UIElement Audio(){
        var p=new StackPanel();
        var top=new DockPanel();
        var image=new Border{CornerRadius=new CornerRadius(15),Width=61,Height=61,Background=cfg.light?Blend("#FF6996","#A341B0"):soft};
        var note=T("♫",34,Brushes.White);note.HorizontalAlignment=HorizontalAlignment.Center;image.Child=note;
        Put(top,Margin(image,0,0,14),Dock.Left);
        var texts=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var title=T(Music.title,17,ink,true);title.ToolTip=Music.title;
        Add(texts,title,Margin(T(Music.artist,13,muted),0,4));Add(top,texts);Add(p,Margin(top,0,6));
        var controls=Row();controls.HorizontalAlignment=HorizontalAlignment.Center;
        for(int i=0;i<3;i++){int n=i;
            var b=Icon(n==0?"\uE892":n==1?(Music.playing?"\uE769":"\uE768"):"\uE893",async()=>{try{await Music.Tap(n);await Task.Delay(350);Player();}catch{Notice("Windows could not control this player.");}},n==0?"Previous track":n==1?"Play or pause":"Next track");
            b.FontSize=n==1?23:19;b.Width=54;b.Height=41;if(n==1)b.Background=soft;Add(controls,Margin(b,5,0,5));}
        Add(p,Margin(controls,0,17));return p;
    }
    Brush RingColor(int percent,bool plugged){
        if(plugged||percent>=20)return C(cfg.light?"#128F46":"#45E786");
        if(percent<10)return C(cfg.light?"#D71E2E":"#FF453A");
        return C(cfg.light?"#E8B000":"#FFD60A");
    }
    UIElement EarbudPair(bool nothing){
        // Two mirrored silhouettes with transparent vents. Keep the stems
        // inside the ring so the charging badge stays clear of the right bud.
        var pair=new Grid{Width=36,Height=32,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var bud=Geometry.Parse(nothing?
            "F0 M 0,7 C 0,2 4,0 8,0 C 13,0 16,3 16,8 L 16,27 Q 16,30 13,30 L 10,30 Q 7,30 7,27 L 7,15 Q 0,14 0,7 Z "+
            "M 3,7 A 3.6,3.6 0 1 0 10.2,7 A 3.6,3.6 0 1 0 3,7 Z M 10,14 H 13 V 24 H 10 Z":
            "F0 M 0,7 C 0,2 4,0 9,0 C 14,0 16,4 16,9 L 16,28 A 3.4,3.4 0 0 1 9.2,28 L 9.2,15 C 4,15 0,13 0,7 Z "+
            "M 3,7 C 3,1.8 7.5,1.8 7.5,7 C 7.5,12.2 3,12.2 3,7 Z M 10,5 H 13 V 7 H 10 Z");
        bud.Freeze();
        foreach(bool right in new[]{false,true}){
            var side=new Path{Data=bud,Fill=ink,Width=16,Height=32,
                HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left};
            if(right)side.RenderTransform=new ScaleTransform(-1,1,8,0);
            Add(pair,side);
        }
        return pair;
    }
    UIElement Battery(bool compact=false){
        var panel=new UniformGrid{Columns=3};
        string[] labels={"Laptop","iPhone",outputReading.Label(compact)};
        string[] paths={"M 2,21 L 2,4 Q 2,2 4,2 L 30,2 Q 32,2 32,4 L 32,21 Z M 0,24 L 34,24","M 6,1 L 17,1 Q 21,1 21,5 L 21,31 Q 21,35 17,35 L 6,35 Q 2,35 2,31 L 2,5 Q 2,1 6,1 Z M 9,5 L 14,5 M 9,31 L 14,31","M 2,23 L 2,15 A 14,14 0 0 1 30,15 L 30,23 M 2,22 Q 2,17 7,17 L 9,17 L 9,30 L 7,30 Q 2,30 2,25 Z M 30,22 Q 30,17 25,17 L 23,17 L 23,30 L 25,30 Q 30,30 30,25 Z"};
        for(int i=0;i<3;i++){
            int n=cells[i];
            bool plugged=charge[i].Active;
            var color=RingColor(n,plugged);
            var col=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            string hint=i==2?outputReading.Detail:labels[i]+(n>=0?" · "+n+"%":"");
            if(plugged)hint+=charge[i].Estimated?"\nCharging (estimated from rising battery level)":"\nCharging";
            col.ToolTip=hint;
            AutomationProperties.SetName(col,hint);
            if(i==2){
                if(outputReading.Go4)paths[2]="M 7,5 H 29 Q 36,5 36,12 V 25 Q 36,32 29,32 H 7 Q 0,32 0,25 V 12 Q 0,5 7,5 Z M 26,5 C 31,-6 42,0 34,9 M 10,18.5 A 8,8 0 1 0 26,18.5 A 8,8 0 1 0 10,18.5 Z M 15.5,18.5 A 2.5,2.5 0 1 0 20.5,18.5 A 2.5,2.5 0 1 0 15.5,18.5 Z";
                else if(outputReading.MajorV)paths[2]="M 2,19 V 14 C 2,-3 32,-3 32,14 V 19 M 5,13 H 9 Q 12,13 12,16 V 28 Q 12,31 9,31 H 5 Q 0,31 0,26 V 18 Q 0,13 5,13 Z M 29,13 H 25 Q 22,13 22,16 V 28 Q 22,31 25,31 H 29 Q 34,31 34,26 V 18 Q 34,13 29,13 Z M 7,14 V 30 M 27,14 V 30";
                else if(outputReading.Speakers)paths[2]="M 1,11 L 7,11 L 16,3 L 16,29 L 7,21 L 1,21 Z M 21,10 Q 27,16 21,22 M 26,5 Q 37,16 26,27";
            }
            var dial=new Grid{Width=72,Height=72};
            Add(dial,new Ellipse{Stroke=soft,StrokeThickness=6});
            if(n>=0)Add(dial,new Ellipse{Stroke=color,StrokeThickness=6,StrokeDashCap=PenLineCap.Round,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-90),StrokeDashArray=plugged||n==100?null:new DoubleCollection{Math.PI*66*Math.Max(n,1)/600,50}});
            if(i==2&&outputReading.Earbuds)Add(dial,EarbudPair(outputReading.NothingEar));
            else Add(dial,new Path{Data=Geometry.Parse(paths[i]),Stroke=ink,StrokeThickness=2.2,StrokeLineJoin=PenLineJoin.Round,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            if(plugged){
                var bolt=new Path{Data=Geometry.Parse("M 10,0 L 1,10 L 6,10 L 4,18 L 15,6.8 L 9,6.8 Z"),Fill=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                Add(dial,new Border{Width=25,Height=25,Background=color,BorderThickness=new Thickness(2),BorderBrush=cfg.light?Brushes.White:Brushes.Black,CornerRadius=new CornerRadius(13),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Child=bolt});
            }
            var amount=T(n<0?(n==-1?"Offline":"—"):n+"%",n<0?14:compact?18:22,n>=0&&n<20&&!plugged&&!cfg.light?color:ink,true);
            amount.TextAlignment=TextAlignment.Center;amount.Height=31;
            var t=T(labels[i],12,muted);t.TextAlignment=TextAlignment.Center;
            if(compact){
                t.FontSize=i==2&&labels[i].Length>10?11.5:12.5;t.Foreground=ink;
                Add(col,new Viewbox{Width=53,Height=53,Child=dial},Margin(amount,0,1),t);
            }else Add(col,dial,Margin(amount,0,5),t);
            Add(panel,col);
        }
        return panel;
    }

    UIElement Tasks(){
        var p=new DockPanel();var top=new DockPanel();
        Put(top,Chip("+ Add",()=>Edit(null),true),Dock.Right);
        Put(top,Margin(Chip("All",AllTasks),0,0,3),Dock.Right);
        int n=cfg.tasks.Count(x=>!x.done);
        Add(top,T(n+" open",16,ink,true));Put(p,top,Dock.Top);
        var list=new StackPanel();
        if(cfg.tasks.Count==0){
            Add(list,Margin(T("No reminders yet",15,ink,true),1,16),Margin(Wrap("Add a task or set a time for a reminder on this PC.",13,muted),1,4));
        }
        foreach(var item in cfg.tasks.OrderBy(x=>x.done).ThenBy(x=>x.due==DateTime.MinValue?DateTime.MaxValue:x.due).Take(3)){
            var line=new DockPanel();
            var done=Icon(item.done?"\uE73E":"\uEA3A",()=>{item.done=!item.done;if(!item.done)item.notified=false;Save();Paint("Reminders");},"Toggle task");
            done.Foreground=accent("Reminders");Put(line,done,Dock.Left);
            if(item.due!=DateTime.MinValue)Put(line,T(item.due.ToString("d MMM HH:mm",en),11,item.due<DateTime.Now&&!item.done?accent("Calendar"):muted),Dock.Right);
            var text=T(item.title,13.4,item.done?muted:ink,true);if(item.done)text.TextDecorations=TextDecorations.Strikethrough;
            Add(line,Line(text,()=>Edit(item),item.title,34));Add(list,line);
        }
        Add(p,list);return p;
    }
    void AllTasks(){
        Dialog("Local reminders",(w,p)=>{
            Add(p,Wrap("These reminders stay on this PC. Timed alerts appear while Daylight is running.",13,muted));
            foreach(var item in cfg.tasks){
                var row=new DockPanel();
                Put(row,Icon("\uE70F",()=>{w.Close();Edit(item);},"Edit reminder"),Dock.Right);
                Put(row,Icon(item.done?"\uE73E":"\uEA3A",()=>{item.done=!item.done;if(!item.done)item.notified=false;Save();Paint("Reminders");w.Close();},"Toggle task"),Dock.Left);
                Add(row,Wrap(item.title+(item.due==DateTime.MinValue?"":"  ·  "+item.due.ToString("d MMM HH:mm",en)),14));Add(p,Margin(row,0,12));
            }
            Add(p,Margin(B("Add reminder",()=>{w.Close();Edit(null);},null,false,true),0,17));
        });
    }
    TextBox Input(string s){return Margin(new TextBox{Text=s,FontSize=15,Background=soft,Foreground=ink,CaretBrush=ink,Padding=new Thickness(9),BorderBrush=soft,MaxLength=160},0,6,0,14);}
    void Edit(Todo item){
        Dialog(item==null?"Add reminder":"Edit reminder",(w,p)=>{
            var title=Input(item==null?"":item.title);
            var date=Input(item==null||item.due==DateTime.MinValue?"":item.due.ToString("dd/MM/yyyy HH:mm"));
            Add(p,T("Task",13,muted),title,T("Optional local date and time   ·   DD/MM/YYYY HH:mm",13,muted),date,
                Wrap("Alerts appear on this PC while Daylight is running.",13,muted));
            var buttons=Row();
            var save=B("Save",()=>{
                DateTime due=DateTime.MinValue;
                if(String.IsNullOrWhiteSpace(title.Text)){title.Focus();return;}
                if(!String.IsNullOrWhiteSpace(date.Text)&&!DateTime.TryParseExact(date.Text.Trim(),"d/M/yyyy H:mm",en,System.Globalization.DateTimeStyles.None,out due)){Notice("Use a date and time like 31/12/2026 18:30.");return;}
                var task=item??new Todo();task.title=title.Text.Trim();task.due=due;task.notified=false;
                if(item==null)cfg.tasks.Add(task);
                Save();Paint("Reminders");w.Close();CheckDue();
            },null,false,true);save.IsDefault=true;Add(buttons,save);
            if(item!=null)Add(buttons,Margin(B("Delete",()=>{cfg.tasks.Remove(item);Save();Paint("Reminders");w.Close();}),12));
            Add(p,Margin(buttons,0,18));w.Loaded+=(s,e)=>title.Focus();
        });
    }
    void CheckDue(){
        var due=cfg.tasks.Where(x=>!x.notified&&!x.done&&x.due>DateTime.MinValue&&x.due<=DateTime.Now).ToList();
        if(due.Count==0)return;
        foreach(var x in due)x.notified=true;Save();
        System.Media.SystemSounds.Exclamation.Play();
        MessageBox.Show(String.Join(Environment.NewLine,due.Select(x=>x.title)),"Daylight reminder",MessageBoxButton.OK,MessageBoxImage.Information,MessageBoxResult.OK,MessageBoxOptions.DefaultDesktopOnly);
    }
    void Dialog(string title,Action<Window,StackPanel> build){
        var w=new Window();WindowStyleFor(w,title);w.ResizeMode=ResizeMode.NoResize;
        var active=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x.IsActive&&x.IsVisible);
        if(active!=null)w.Owner=active;
        w.Width=Math.Min(486,SystemParameters.WorkArea.Width-24);w.MaxHeight=Math.Min(650,SystemParameters.WorkArea.Height-42);w.SizeToContent=SizeToContent.Height;
        w.WindowStartupLocation=WindowStartupLocation.CenterScreen;w.ShowInTaskbar=false;
        var box=new DockPanel{Margin=new Thickness(23)};
        var top=new DockPanel{Background=Brushes.Transparent};
        Put(top,Icon("\uE8BB",w.Close,"Close details"),Dock.Right);Add(top,T(title,22,ink,true));
        top.MouseLeftButtonDown+=(s,e)=>w.DragMove();
        Put(box,Margin(top,0,0,0,15),Dock.Top);
        var p=new StackPanel{Margin=new Thickness(0,0,9,0)};
        Add(box,new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=w.MaxHeight-105});
        w.Content=new Border{Child=box,CornerRadius=new CornerRadius(25),Background=cfg.light?Blend("#FAFCFF","#E2EAFA"):Brushes.Black,BorderBrush=soft,BorderThickness=new Thickness(1)};
        w.KeyDown+=(s,e)=>{if(e.Key==Key.Escape)w.Close();};
        build(w,p);
        if(test){w.Show();w.UpdateLayout();w.Close();}else w.ShowDialog();
    }
    void Preferences(){
        Dialog("Settings",(w,p)=>{
            Add(p,T("Desktop",16,ink,true),Margin(Wrap("Use + or ✓ on the dashboard to add or remove a widget. Drag its title on the desktop, or right-click for size and position. Hold Ctrl while dragging to skip snapping.",13,muted),0,4,0,12));
            var startup=new CheckBox{Content="Start Daylight when I sign in",Foreground=ink,FontSize=14,IsChecked=Store.Auto};
            startup.Click+=(s,e)=>{try{Store.Auto=startup.IsChecked==true;}catch{startup.IsChecked=Store.Auto;Notice("Windows could not change startup.");}};
            Add(p,startup,Margin(T(hotkey?"Show or hide dashboard    Ctrl + Alt + W":"Ctrl + Alt + W is in use by another app.",13,muted),0,9));
            Action<string,bool,Action<bool>> toggle=(name,on,change)=>{
                var cb=new CheckBox{Content=name,IsChecked=on,Foreground=ink,FontSize=14};
                cb.Click+=(s,e)=>change(cb.IsChecked==true);
                Add(p,Margin(cb,0,9));
            };
            toggle("Lock all positions",cfg.locked,SetLocked);
            toggle("Snap to nearby widgets and edges",cfg.snap,v=>{cfg.snap=v;Save();});
            toggle("Fade when another app is active",cfg.dim,v=>{cfg.dim=v;Save();DesktopLayer();});
            toggle("Click through widgets",cfg.passthrough,SetPass);
            Add(p,Margin(T("Opacity",13,muted),0,13));
            var opacity=new Slider{Minimum=.4,Maximum=1,Value=cfg.opacity,TickFrequency=.05,IsSnapToTickEnabled=true};
            opacity.ValueChanged+=(s,e)=>{cfg.opacity=opacity.Value;Save();DesktopLayer();};
            Add(p,Margin(opacity,0,6));
            var controls=Row();
            Add(controls,B("Reset grid",()=>{cfg.order=Names.ToList();Layout();Save();w.Close();},null,false,true),
                Margin(B("Arrange all",()=>{w.Close();ArrangeAll();HideBoard();},null,false,true),7),
                Margin(B(hidden?"Show widgets":"Hide widgets",()=>{w.Close();ToggleVisible();},null,false,true),7));
            Add(p,Margin(controls,0,12));
            Add(p,Margin(T("Optional data feed",16,ink,true),0,20),Margin(Wrap("Choose a local or synced JSON file to show events, mail and a daily briefing. Daylight checks for new data every 30 seconds.",13,muted),0,5),
                Margin(Wrap(drivePath??"No feed connected. See the example in the project README.",13,accent("University")),0,10));
            var links=Row();Add(links,B("Select synced file",()=>{
                var d=new OpenFileDialog{FileName=Store.FileName,Filter="Daylight feed|*.json"};
                if(d.ShowDialog()!=true)return;
                var selected=Store.Feed(d.FileName);if(selected==null){Notice("Choose a valid Daylight feed.");return;}
                cfg.path=d.FileName;feed=selected;drivePath=cfg.path;validatedFeed=null;Store.Write(Store.Local,feed);Save();Paint("Calendar","Mail","University","ChatGPT");Status();w.Close();
            },null,false,true),Margin(B("Feed guide",()=>Open("https://github.com/avarexis-glitch/Daylight#optional-data-feed")),5));
            Add(p,Margin(links,0,12),Margin(B("Quit Daylight",()=>{w.Close();Quit();},null,false,true),0,20));
        });
    }
    void SelfTest(){
        var log=new List<string>();
        Action<bool,string> check=(ok,name)=>{if(!ok)throw new Exception("Test failed "+name);log.Add(name);};
        check(feed.events.Length>0&&feed.mail.Select(x=>x.account).Distinct().Count()==3&&feed.brief.Length>0,"Read both calendars, three accounts and briefing");
        check(Upcoming().Any(IsExam),"Upcoming exams");
        var when=DateTime.Now;
        var line=when.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)+
            " Srv Info 42 AirPods Pro  Apple battery updated l=64, lc=0, r=55, rc=0";
        var tail=System.Text.Encoding.UTF8.GetBytes("noise\n"+line+"\r\n"+line.Replace("55, rc","12, rc"));
        var last=PodLevels.ParseTail(tail,tail.Length,"AirPods Pro",when);
        check(last!=null&&last.Level==55&&last.Charging==false,"MagicPods ignores an incomplete update");
        check(PodLevels.ParseTail(tail,tail.Length,"AirPods Pro",when.AddMinutes(6))==null&&
            PodLevels.ParseTail(tail,tail.Length,"Other",when)==null,"Reject stale or unrelated MagicPods data");
        var oldCard=slots["Calendar"].Child;
        lastScheduleCheck=when;
        RefreshSchedule(false,when);
        check(oldCard==slots["Calendar"].Child,"Reuse unchanged calendar");
        var events=feed.events;
        feed.events=events.Concat(new[]{new ScheduleItem{title="Test",start=when.AddHours(-1).ToString("o"),end=when.ToString("o")}}).ToArray();
        lastScheduleCheck=when.AddSeconds(-1);
        RefreshSchedule(false,when.AddSeconds(1));
        check(oldCard!=slots["Calendar"].Child,"Refresh on event expiry");
        feed.events=events;RefreshSchedule(true,DateTime.Now);
        main.UpdateLayout();
        check(slots.Count==8&&slots.Values.All(b=>b.ActualWidth>0),"Dashboard 8 tiles");
        foreach(var name in Names)Float(name);
        Float(Alerts);check(floats.Count==9,"Desktop windows");
        CheckAlerts(check);
        check(floats.Values.All(w=>!w.ShowInTaskbar&&!w.ShowActivated&&w.ResizeMode==ResizeMode.NoResize),"No taskbar or resize chrome");
        ArrangeAll();
        check(floats.Values.All(w=>floats.Values.All(v=>w==v||!new Rect(v.Left,v.Top,v.Width,v.Height).IntersectsWith(new Rect(w.Left,w.Top,w.Width,w.Height)))),"Non-overlapping desktop layout");
        SetPass(true);check(floats.Values.All(w=>(GetWindowLong(Handle(w),-20)&Pass)!=0),"Click through");SetPass(false);
        var win=floats["Batteries"];var width=win.Width;
        SetLocked(true);ResizeCard("Batteries",435);check(Math.Abs(win.Width-width)<1,"Position lock");SetLocked(false);
        ResizeCard("Batteries",276);check(Math.Abs(win.Width-276)<1,"Size change");ArrangeAll();
        foreach(string key in Names){
            var card=floats[key];card.UpdateLayout();
            check(Math.Abs(card.Width-252)<1&&Math.Abs(card.Height-156)<1,"Small default "+key);
            Paint(key);card.UpdateLayout();
            var body=floatSlots[key];
            check(Compact(key)&&Math.Abs(body.ActualWidth-224)<1&&Math.Abs(body.ActualHeight-111)<1&&body.Child.RenderSize.Height<=112,"Compact "+key);
        }
        ArrangeAll();
        RenderSamples();ToggleVisible();check(floats.Values.All(x=>!x.IsVisible),"Hide all");ToggleVisible();
        check(floats.Values.All(x=>x.IsVisible),"Restore all");
        cfg.light=false;Rebuild();main.UpdateLayout();
        check(new AudioReading{Name="AirPods Pro (sample)"}.Earbuds&&new AudioReading{Name="AirPods 4"}.Earbuds&&
            new AudioReading{Name="Nothing Ear"}.Earbuds&&new AudioReading{Name="Nothing Ear (a)"}.Earbuds&&
            !new AudioReading{Name="AirPods Max"}.Earbuds&&!new AudioReading{Name="Nothing Headphone (1)"}.Earbuds&&
            !new AudioReading{Name="Speakers"}.Earbuds,"Earbud and over-ear detection");
        check(new AudioReading{Name="MAJOR V"}.Label(true)=="Major V"&&AudioReading.IsMajorV("Marshall Major 5")&&
            AudioReading.IsGo4("Haut-parleurs (JBL Go 4)")&&!AudioReading.IsGo4("JBL Go 40"),"Major V and Go 4 labels");
        var go=JblBattery.Parse(new byte[]{0xaa,0x12,3,0,0x44,0x4b});
        check(go!=null&&go.Level==75&&go.Charging==false&&go.Go4,"Go 4 battery packet");
        var plugged=JblBattery.Parse(new byte[]{0xaa,0x12,3,0,0x43,1,0xaa,0x12,3,0,0x44,0x8a});
        check(plugged!=null&&plugged.Level==10&&plugged.Charging==true,"Go 4 charging packet");
        check(JblBattery.Parse(new byte[]{0xaa,0x12,3,0,0x44})==null&&
            JblBattery.Parse(new byte[]{0xaa,0x12,3,0,0x44,255})==null&&
            JblBattery.Parse(new byte[]{0xaa,0x12,3,0,0x43,43})==null,"Reject missing and invalid battery readings");
        foreach(string name in new[]{"AirPods Pro","Nothing Ear","MAJOR V","JBL Go 4"}){
            outputReading=new AudioReading{Name=name,Level=56};
            charge[2].Update(name,56,true,DateTime.UtcNow);cells[2]=56;
            Paint("Batteries");main.UpdateLayout();floats["Batteries"].UpdateLayout();
        }
        check(RingColor(9,false).ToString()=="#FFFF453A"&&RingColor(10,false).ToString()=="#FFFFD60A"&&
            RingColor(19,false).ToString()=="#FFFFD60A"&&RingColor(20,false).ToString()=="#FF45E786"&&
            RingColor(0,true).ToString()=="#FF45E786","Battery thresholds and charging priority");
        var probe=new ChargeTracker();var time=DateTime.UtcNow;
        probe.Update("A",10,null,time);probe.Update("A",11,null,time.AddSeconds(15));
        check(probe.Active&&probe.Estimated,"Charging estimate from rising level");
        probe.Update("B",80,null,time.AddSeconds(30));check(!probe.Active,"No carryover across devices");
        probe.Update("B",81,false,time.AddSeconds(45));check(!probe.Active,"Reported state overrides estimate");
        probe.Update("B",82,true,time.AddSeconds(60));check(probe.Active&&!probe.Estimated,"Explicit charging");
        probe.Update("B",-1,null,time.AddSeconds(75));check(!probe.Active,"Clear charge on disconnect");
        check(Back()==Brushes.Black&&floats.Values.All(x=>((Border)x.Content).Background==Brushes.Black),"Black dashboard and widgets");
        cfg.light=true;Rebuild();main.UpdateLayout();
        Preferences();Cities();FullBrief();MailList();EventList(false);EventList(true);Edit(null);AllTasks();
        var tmp=IOPath.Combine(Store.Home,"daylight-test.tmp");
        cfg.tasks.Add(new Todo{title="Round trip",due=DateTime.Today.AddDays(1)});Paint("Reminders");
        Store.Write(tmp,cfg);check(Store.Read<Settings>(tmp).tasks.Last().due==DateTime.Today.AddDays(1),"Persistence");Store.Write(tmp,feed);check(Store.Feed(tmp).events.Length==feed.events.Length,"Sync cache");File.Delete(tmp);
        check(Store.Feed(Store.Local).events.All(e=>e.At<=e.Until),"Calendar dates");
        log.Add("All dialogs and light/dark layouts rendered");
        File.WriteAllLines(IOPath.Combine(Store.Home,"test.log"),log);
        main.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(Quit));
    }
}


