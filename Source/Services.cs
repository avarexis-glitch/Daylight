using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Windows.Media.Control;
using Microsoft.Win32;

class ScheduleItem {
    public string title, start, end, source;
    [ScriptIgnore] public DateTime At { get {return Store.Date(start);} }
    [ScriptIgnore] public DateTime Until { get {return Store.Date(end);} }
}
class Message {
    public string subject, account, from, date, url;
}
class Snapshot {
    public int version;
    public string updated;
    public string[] brief;
    public ScheduleItem[] events;
    public Message[] mail;
}
class Todo {
    public string title;
    public bool done;
    DateTime localDue; public DateTime due { get{return localDue;} set{localDue=value==DateTime.MinValue?DateTime.MinValue:value.ToLocalTime();} }
    public bool notified;
}
class Position {public double x,y,w,h;public bool pin;}
class Settings {
    public bool light;
    public bool desktopConfigured=true, locked, passthrough;
    public bool alertsConfigured=true;
    public bool snap=true,dim=true;
    public double opacity=1;
    public List<string> fixedCards=new List<string>();
    public int city;
    public string path="";
    public List<string> order=new List<string>();
    public List<Todo> tasks=new List<Todo>();
    public Dictionary<string,Position> windows=new Dictionary<string,Position>();
    public Position dashboard;
}
static class Store {
    public const string FileName="Daylight-feed.json";
    public static string Home=Environment.GetCommandLineArgs().Skip(1).Any(x=>x=="--test"||x=="--smoke")
        ?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-output")
        :Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Daylight");
    static Store(){Directory.CreateDirectory(Home);}
    public static string Local=Path.Combine(Home,FileName);
    public static string Config=Path.Combine(Home,"settings.json");
    public static DateTime Date(string s) {
        DateTime t;
        return DateTime.TryParse(s,CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out t)? t.ToLocalTime(): DateTime.MinValue;
    }
    public static string ReadText(string file) {
        try {
            var info=new FileInfo(file);
            if(!info.Exists||info.Length>1500000) return null;
            return File.ReadAllText(file);
        }catch{return null;}
    }
    static T Parse<T>(string text) where T:class {
        try{return text==null?null:new JavaScriptSerializer().Deserialize<T>(text);}catch{return null;}
    }
    public static T Read<T>(string file) where T:class {return Parse<T>(ReadText(file));}
    public static void Write(string file,object obj) {
        string temp=file+".tmp";
        File.WriteAllText(temp,new JavaScriptSerializer().Serialize(obj),new UTF8Encoding(false));
        if(File.Exists(file)) File.Replace(temp,file,null);
        else File.Move(temp,file);
    }
    public static Snapshot Feed(string file) {return ParseFeed(ReadText(file));}
    public static Snapshot ParseFeed(string text) {
        var f=Parse<Snapshot>(text);
        if(f==null||f.version!=1||f.events==null||f.mail==null||f.brief==null||Date(f.updated)==DateTime.MinValue||
            f.events.Any(e=>e==null||String.IsNullOrWhiteSpace(e.title)||e.At==DateTime.MinValue||e.Until==DateTime.MinValue)||
            f.mail.Any(m=>m==null||m.subject==null||m.account==null)||f.brief.Any(s=>s==null)) return null;
        return f;
    }
    public static string Detect(string preferred) {
        if(!String.IsNullOrEmpty(preferred)&&File.Exists(preferred))return preferred;
        return null;
    }
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Auto {
        get {try {using(var k=Registry.CurrentUser.OpenSubKey(Key))return k!=null&&k.GetValue("DaylightWidgets")!=null;}catch{return false;}}
        set {using(var k=Registry.CurrentUser.CreateSubKey(Key)){
            if(value)k.SetValue("DaylightWidgets","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\"");
            else k.DeleteValue("DaylightWidgets",false);
        }}
    }
}

class Forecast {
    public static string[] Names={"London","Paris","Berlin","Madrid","Rome","New York","Tokyo","Sydney"};
    static string[] Points={"51.5074,-0.1278","48.8566,2.3522","52.5200,13.4050","40.4168,-3.7038","41.9028,12.4964","40.7128,-74.0060","35.6762,139.6503","-33.8688,151.2093"};
    public int degrees,high,low,code,wind,feels,rain,index;
    public bool day;
    DateTime localRead;public DateTime read {get{return localRead;}set{localRead=value.ToLocalTime();}}
    public string Summary { get{
        if(!String.IsNullOrEmpty(alternate))return alternate; return code==0?(day?"Sunny":"Clear sky"):code<=2?"Partly cloudy":code==3?"Cloudy":code<=48?"Fog":code<=57?"Drizzle":code<=67?"Rain":code<=77?"Snow":code<=82?"Showers":code<=86?"Snow showers":"Thunderstorms";
    } }
        public string provider="Open-Meteo";
    public string alternate;
    static string Fetch(string url) {
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Timeout=10000;req.ReadWriteTimeout=10000;req.UserAgent="DaylightWindows/1.0";
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(var response=req.GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream()))return reader.ReadToEnd();
    }
    public static Forecast Get(int city) {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        try {return Primary(city);}
        catch(Exception first) {
            try {
                string json=Fetch("https://wttr.in/"+Points[city]+"?format=j1");
                var parsed=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
                Func<object,Dictionary<string,object>> one=a=>(Dictionary<string,object>)((System.Collections.IList)a)[0];
                var cur=one(parsed["current_condition"]);var today=one(parsed["weather"]);
                string label=Convert.ToString(one(cur["weatherDesc"])["value"]).Trim();
                int rain=0;
                foreach(Dictionary<string,object> hour in (System.Collections.IList)today["hourly"])rain=Math.Max(rain,Convert.ToInt32(hour["chanceofrain"]));
                return new Forecast{provider="wttr.in",alternate=label,index=city,day=DateTime.Now.Hour>=8&&DateTime.Now.Hour<18,
                    degrees=Convert.ToInt32(cur["temp_C"]),feels=Convert.ToInt32(cur["FeelsLikeC"]),code=label.ToLower().Contains("rain")?61:label.ToLower().Contains("cloud")?3:0,
                    wind=Convert.ToInt32(cur["windspeedKmph"]),high=Convert.ToInt32(today["maxtempC"]),low=Convert.ToInt32(today["mintempC"]),rain=rain,read=DateTime.Now};
            }catch(Exception second){throw new Exception(first.GetBaseException().Message+" / "+second.GetBaseException().Message);}
        }
    }
    static Forecast Primary(int city) {
        string[] pt=Points[city].Split(',');
        string url="https://api.open-meteo.com/v1/forecast?latitude="+pt[0]+"&longitude="+pt[1]+"&current=temperature_2m,apparent_temperature,is_day,weather_code,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max&forecast_days=1&timezone=auto";
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Timeout=10000;req.ReadWriteTimeout=10000;req.UserAgent="DaylightWindows/1.0";
        using(var response=req.GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream())){
            var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
            var current=(Dictionary<string,object>)data["current"];
            var daily=(Dictionary<string,object>)data["daily"];
            Func<string,int> now=k=>Convert.ToInt32(current[k]);
            Func<string,int> today=k=>Convert.ToInt32(((System.Collections.IList)daily[k])[0]);
            return new Forecast{index=city,day=now("is_day")==1,degrees=now("temperature_2m"),feels=now("apparent_temperature"),code=now("weather_code"),wind=now("wind_speed_10m"),high=today("temperature_2m_max"),low=today("temperature_2m_min"),rain=today("precipitation_probability_max"),read=DateTime.Now};
        }
    }
}

static class Music {
    static GlobalSystemMediaTransportControlsSessionManager manager;
    static GlobalSystemMediaTransportControlsSession session;
    public static string title="Nothing playing",artist="Start music in a Windows app";
    public static bool playing;
    public static async Task Check() {
        try {
            if(manager==null)manager=await PowerSource.Run(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            session=manager.GetCurrentSession();
            if(session!=null) {
                var info=await PowerSource.Run(session.TryGetMediaPropertiesAsync());
                playing=session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                title=String.IsNullOrWhiteSpace(info.Title)?"Media session":info.Title;
                artist=String.IsNullOrWhiteSpace(info.Artist)?"Windows media":info.Artist;
                return;
            }
        } catch {session=null;}
        playing=false;title="Nothing playing";artist="Start music in a Windows app";
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    public static async Task Tap(int n) {
        if(session!=null) {
            try {
                var op=n==0?session.TrySkipPreviousAsync():n==1?session.TryTogglePlayPauseAsync():session.TrySkipNextAsync();
                if(await PowerSource.Run(op))return;
            }catch{}
        }
        byte k=new byte[]{177,179,176}[n];
        keybd_event(k,0,0,UIntPtr.Zero);
        keybd_event(k,0,2,UIntPtr.Zero);
    }
}

