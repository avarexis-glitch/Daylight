using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

// Sized in logical pixels for a 252 x 156 window, including its frame.
partial class Board {
    const double CompactLimit=310;
    bool Compact(string name){return floats[name].Width<CompactLimit;}
    Button Mini(string label,Action go,string hint,bool symbol=false){
        var b=B(label,go,hint,symbol);
        b.MinHeight=22;b.Height=22;b.Padding=new Thickness(4,0,4,0);
        b.FontSize=symbol?12:12.5;
        if(!symbol)b.Foreground=muted;
        return b;
    }
    Border CompactCard(string name,Border tile){
        tile.CornerRadius=new CornerRadius(19);
        var root=new DockPanel{Width=248,Height=152};
        var head=new DockPanel{Height=25,Margin=new Thickness(12,6,8,2),Background=Brushes.Transparent};
        var menu=Row();
        Add(menu,Mini("\uE712",()=>WidgetMenu(name),"Widget options",true));
        Put(head,menu,Dock.Right);
        switch(name){
            case "Weather":Put(head,Mini("City \u2304",Cities,"Choose location"),Dock.Right);break;
            case "Calendar":Put(head,Mini("Agenda",()=>EventList(false),"All events"),Dock.Right);break;
            case "ChatGPT":Put(head,Mini("Read all",FullBrief,"Full briefing"),Dock.Right);break;
            case "Mail":Put(head,Mini("All mail",MailList,"All messages"),Dock.Right);break;
            case "University":Put(head,Mini("Plan",()=>EventList(true),"Study plan"),Dock.Right);break;
            case "Reminders":
                Put(head,Mini("+ Add",()=>Edit(null),"New reminder"),Dock.Right);
                Put(head,Mini("All",AllTasks,"All reminders"),Dock.Right);break;
        }
        int i=Array.IndexOf(Names,name);
        var icon=T(icons[i],15,accent(name));
        if(i!=3)icon.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        Put(head,Margin(icon,0,0,7),Dock.Left);Add(head,T(name,14.5,ink,true));
        Put(root,head,Dock.Top);
        var content=new Border{Margin=new Thickness(12,0,12,8),Child=CompactBody(name)};
        floatSlots[name]=content;Add(root,content);
        AttachCard(name,floats[name],tile,head,menu);
        tile.Child=new Viewbox{Child=root,Stretch=Stretch.Uniform};
        return tile;
    }
    UIElement CompactBody(string n){
        switch(n){
            case "Weather":return SmallSky();
            case "Batteries":return Battery(true);
            case "Calendar":return SmallList(false);
            case "Mail":return SmallList(true);
            case "University":return SmallStudy();
            case "Reminders":return SmallTasks();
            case "Music":return SmallAudio();
            default:return SmallBrief();
        }
    }
    TextBlock Lines(string text,double size,double height,int count,bool bold=true){
        var t=Wrap(text,size,ink,bold);
        t.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
        t.LineHeight=height;t.MaxHeight=height*count;t.ToolTip=text;
        return t;
    }
    UIElement SmallSky(){
        var w=weather;var p=new StackPanel();
        var top=new DockPanel();
        if(w==null||w.index!=cfg.city){
            Add(p,T(Forecast.Names[cfg.city],16,ink,true),Margin(T(weatherFailed?"Weather unavailable":"Getting forecast…",14),0,8),B("Refresh",Weather));
            return p;
        }
        var link=Mini((weatherFailed?"Saved ":"")+w.read.ToString("HH:mm"),()=>Open(w.provider=="wttr.in"?"https://wttr.in/":"https://open-meteo.com/"),"Forecast from "+w.provider);
        Put(top,link,Dock.Right);Add(top,T(Forecast.Names[cfg.city],16,ink,true));Add(p,top);
        var line=new DockPanel{Height=60};
        Put(line,Margin(T(w.degrees+"°",39),0,-4,10),Dock.Left);
        var sym=T(w.code==0?(w.day?"☀":"☽"):w.code>=95?"⚡":w.code>=71&&w.code<=77?"❄":w.code>=51?"☂":"☁",29,ink);
        sym.FontFamily=new FontFamily("Segoe UI Symbol");Put(line,sym,Dock.Right);
        var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Add(info,Lines(w.Summary,14,17,2),T("H "+w.high+"°   L "+w.low+"°",13));
        Add(line,info);Add(p,line);
        var bottom=new DockPanel();
        Put(bottom,T(w.wind+" km/h",12.5),Dock.Right);
        Add(bottom,T("Feels "+w.feels+"°    Rain "+w.rain+"%",12.5));Add(p,Margin(bottom,0,4));
        return p;
    }
    UIElement SmallList(bool mail){
        var p=new StackPanel();
        Action<string,string,Brush,string,string,Action> add=(left,stamp,color,title,hint,go)=>{
            var line=new DockPanel();
            var meta=new StackPanel{Width=mail?60:54,VerticalAlignment=VerticalAlignment.Center};
            Add(meta,T(left,12.5,color,true),T(stamp,11.5,muted));
            Put(line,meta,Dock.Left);
            Add(line,Lines(title,13.2,16,2));
            if(p.Children.Count>0)Add(p,new Border{Height=1,Background=soft});
            Add(p,Line(line,go,hint,36));
        };
        if(mail){
            foreach(var a in accounts.Skip(1)){
                var m=feed.mail.Where(x=>x.account==a).OrderByDescending(x=>Store.Date(x.date)).FirstOrDefault();
                if(m==null)continue;
                var when=Store.Date(m.date);
                add(a,when.ToString(when.Date==DateTime.Today?"HH:mm":"d MMM",en),
                    accent(a=="School"?"University":a=="iCloud"?"Batteries":"ChatGPT"),
                    String.IsNullOrWhiteSpace(m.subject)?"(No subject)":m.subject,m.from+" · "+m.subject,()=>OpenMail(m));
            }
        }else{
            foreach(var x in Upcoming().Take(3)){
                var dt=x.At;
                add(dt.ToString("HH:mm"),dt.Date==DateTime.Today?"Today":dt.ToString("d MMM",en),
                    accent(x.source=="Google"?"Mail":"Calendar"),x.title.Replace("Revision: ",""),x.title,()=>EventList(false));
            }
        }
        if(p.Children.Count==0)Add(p,Margin(T(mail?"No recent messages":"No upcoming events",15,ink,true),0,18));
        return p;
    }
    void Pager(DockPanel bar,int current,int count,Action previous,Action next){
        if(count<2)return;
        var buttons=Row();
        Add(buttons,Mini("\uE76B",previous,"Previous",true),T((current%count+1)+" / "+count,12,muted),
            Mini("\uE76C",next,"Next",true));
        Put(bar,buttons,Dock.Right);
    }
    UIElement SmallBrief(){
        var panel=new DockPanel();var bar=new DockPanel();int n=feed.brief.Length;
        Pager(bar,briefIndex,n,()=>{briefIndex=(briefIndex+n-1)%n;Paint("ChatGPT");},()=>{briefIndex=(briefIndex+1)%n;Paint("ChatGPT");});
        Add(bar,T("Daily briefing",12.5,accent("ChatGPT"),true));Put(panel,bar,Dock.Bottom);
        var t=Lines(n==0?"Waiting for your first update.":feed.brief[briefIndex%n],14,17,5);
        t.VerticalAlignment=VerticalAlignment.Top;Add(panel,t);return panel;
    }
    UIElement SmallStudy(){
        var exams=Upcoming().Where(IsExam).ToList();var panel=new DockPanel();
        var next=Upcoming().FirstOrDefault(x=>x.title.StartsWith("Revision",StringComparison.OrdinalIgnoreCase));
        if(next!=null){
            var study=Lines(next.title,12.5,15,2,false);study.Foreground=muted;
            Put(panel,study,Dock.Bottom);
        }
        int n=exams.Count;
        if(n==0){Add(panel,T("No upcoming exams",16,ink,true));return panel;}
        var bar=new DockPanel();
        Pager(bar,examIndex,n,()=>{examIndex=(examIndex+n-1)%n;Paint("University");},()=>{examIndex=(examIndex+1)%n;Paint("University");});
        var xam=exams[examIndex%n];int d=(xam.At.Date-DateTime.Today).Days;
        Add(bar,T(d<1?"Today":d==1?"Tomorrow":d+" days",20,accent("University"),true));
        Put(panel,bar,Dock.Top);
        Put(panel,T(xam.At.ToString("ddd d MMM  ·  HH:mm",en),13,muted),Dock.Top);
        Add(panel,Lines(xam.title.Split(new[]{" - "},StringSplitOptions.None).Last(),14,16,2));
        return panel;
    }
    UIElement SmallTasks(){
        var panel=new StackPanel();
        if(cfg.tasks.Count==0){
            Add(panel,Margin(T("No reminders yet",17,ink,true),0,17),Margin(Wrap("Use + Add to set a reminder on this PC.",14,muted),0,4));return panel;
        }
        foreach(var item in cfg.tasks.OrderBy(x=>x.done).ThenBy(x=>x.due==DateTime.MinValue?DateTime.MaxValue:x.due).Take(3)){
            var line=new DockPanel{Height=36};
            var check=Mini(item.done?"\uE73E":"\uEA3A",()=>{item.done=!item.done;if(!item.done)item.notified=false;Save();Paint("Reminders");},"Toggle task",true);
            check.Foreground=accent("Reminders");Put(line,check,Dock.Left);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var title=T(item.title,13.5,item.done?muted:ink,true);
            if(item.done)title.TextDecorations=TextDecorations.Strikethrough;
            Add(text,title);
            if(item.due!=DateTime.MinValue)Add(text,T(item.due.ToString("d MMM · HH:mm",en),12,item.due<DateTime.Now&&!item.done?accent("Calendar"):muted));
            Add(line,Line(text,()=>Edit(item),item.title,36));Add(panel,line);
        }
        return panel;
    }
    UIElement SmallAudio(){
        var p=new DockPanel();var controls=Row();controls.HorizontalAlignment=HorizontalAlignment.Center;
        for(int i=0;i<3;i++){
            int n=i;
            var button=Icon(n==0?"\uE892":n==1?(Music.playing?"\uE769":"\uE768"):"\uE893",async()=>{
                try{await Music.Tap(n);await Task.Delay(350);Player();}catch{Notice("Windows could not control this player.");}
            },n==0?"Previous track":n==1?"Play or pause":"Next track");
            button.Width=48;button.Height=33;button.FontSize=n==1?19:16;
            if(n==1)button.Background=soft;
            Add(controls,Margin(button,5,0,5));
        }
        Put(p,controls,Dock.Bottom);
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Add(text,Lines(Music.title,15,19,2),Margin(T(Music.artist,13,muted),0,3));Add(p,text);return p;
    }
}
