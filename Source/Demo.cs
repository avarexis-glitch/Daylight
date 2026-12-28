using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The offline test build supplies every field used in the documentation previews.
partial class Board {
    void LoadSamples(){
        cfg=new Settings{order=new System.Collections.Generic.List<string>(Names)};
        DateTime day=DateTime.Today.AddDays(1);
        Func<string,int,int,ScheduleItem> entry=(title,days,hour)=>new ScheduleItem{
            title=title,source="Sample",start=day.AddDays(days).AddHours(hour).ToString("o"),
            end=day.AddDays(days).AddHours(hour+1).ToString("o")};
        feed=new Snapshot{version=1,updated=DateTime.Today.AddHours(8).ToString("o"),
            events=new[]{entry("Design studio",0,9),entry("Lunch with Alex",0,12),entry("Revision: Colour theory",0,16),entry("Exam - Visual design",5,10)},
            mail=new[]{
                new Message{from="Studio",account="School",subject="Workshop materials for Thursday",date=day.AddHours(-9).ToString("o")},
                new Message{from="Alex",account="Personal",subject="Weekend cycling route",date=day.AddHours(-10).ToString("o")},
                new Message{from="Gallery",account="iCloud",subject="Your exhibition tickets",date=day.AddHours(-12).ToString("o")}},
            brief=new[]{"Your design studio starts at 09:00 tomorrow. Pack the swatches and leave time for lunch with Alex."}};
        Store.Write(Store.Local,feed);
        weather=new Forecast{code=0,day=true,degrees=21,high=24,low=14,wind=8,feels=22,rain=5,read=DateTime.Today.AddHours(8)};
        cfg.tasks.Add(new Todo{title="Return library books"});
        cfg.tasks.Add(new Todo{title="Pick up prints"});
        cfg.tasks.Add(new Todo{title="Book studio time",done=true});
        Music.title="First light";Music.artist="Sample track";Music.playing=true;
    }
    void RenderSamples(){
        cells=new[]{88,63,42};
        charge[0].Update("Laptop",88,true,DateTime.UtcNow);
        outputReading=new AudioReading{Name="AirPods Pro",Level=42};
        var stamp=DateTime.Today.AddHours(8).ToUniversalTime();
        SetAlerts(AlertState.Ready,new[]{new Alert{App="Mail",Title="Studio notes",Body="Workshop materials",At=stamp},
            new Alert{App="Phone Link",Phone=true,Title="Lunch plans",Body="See you tomorrow",At=stamp.AddMinutes(-4)}},2);
        cfg.light=false;Rebuild();clock.Text="08:30";syncLabel.Text="Daylight     /     Sample data";main.UpdateLayout();
        var view=(System.Windows.Controls.Viewbox)main.Content;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            dc.DrawRectangle(new VisualBrush(view.Child),null,new Rect(0,0,1082,790));
        }
        WritePreview(drawing,1082,790,"dashboard.png");
        var widgets=new DrawingVisual();
        using(var dc=widgets.RenderOpen()){
            int y=0;
            foreach(bool light in new[]{false,true}){
                cfg.light=light;Rebuild();int x=0;
                foreach(string key in new[]{"Batteries","Calendar",Alerts}){
                    var w=floats[key];w.UpdateLayout();
                    dc.DrawRectangle(new VisualBrush((Visual)w.Content),null,new Rect(x,y+(156-w.Height)/2,w.Width,w.Height));
                    x+=(int)w.Width+12;
                }
                y+=168;
            }
        }
        WritePreview(widgets,668,324,"widgets.png");
        cfg.light=false;Rebuild();
    }
    static void WritePreview(Visual visual,int width,int height,string file){
        var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
        using(var stream=File.Create(Path.Combine(Store.Home,file)))encoder.Save(stream);
    }
}
