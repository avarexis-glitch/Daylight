using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Media.Devices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

// All readings belong to one render endpoint. Never reuse a previous
// endpoint's level when Windows changes the output.
sealed class AudioReading {
    public string Name="Audio",Detail="No output selected";
    public int Level=-2;
    public bool? Charging;
    public bool Speakers;
    public bool Go4 {get{return IsGo4(Name);}}
    public bool MajorV {get{return IsMajorV(Name);}}
    public static bool IsGo4(string name){
        return Regex.IsMatch(name??"", @"\bjbl[\s_-]*go[\s_-]*4\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    public static bool IsMajorV(string name){
        return Regex.IsMatch(name??"", @"\bmajor[\s_-]*(?:v|5)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    public bool NothingEar {
        get{return Regex.IsMatch(Name??"", @"\bnothing[\s_-]+ear\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
    }
    public bool Earbuds {
        get{return NothingEar||Regex.IsMatch(Name??"", @"\bair[\s_-]*pods(?![\s_-]*max\b)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
    }
    public string Label(bool compact){
        if(Go4)return "JBL Go 4";
        if(MajorV)return compact?"Major V":"Marshall Major V";
        if(compact&&NothingEar)return "Nothing Ear";
        if(Name.IndexOf("AirPods",StringComparison.OrdinalIgnoreCase)>=0){
            if(Name.IndexOf("AirPods Pro",StringComparison.OrdinalIgnoreCase)>=0)return "AirPods Pro";
            if(Name.IndexOf("AirPods Max",StringComparison.OrdinalIgnoreCase)>=0)return "AirPods Max";
            return "AirPods";
        }
        if(Name.IndexOf("Headphone (1)",StringComparison.OrdinalIgnoreCase)>=0)return compact?"Nothing":"Headphone (1)";
        return Name;
    }
}

static class PodLevels {
    const string Relative=@"Packages\715AleksandrMaslov.MagicPods_vk1h99z2mpttm\TempState\MagicPodsServiceLog.txt";
    static readonly Regex Row=new Regex(@"^(?<time>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\s+Srv\s+Info\s+\d+\s+(?<device>.+?)\s{2,}\S+ battery updated\s+l=(?<l>-?\d{1,3}),\s*lc=(?<lc>\d)(?:,\s*r=(?<r>-?\d{1,3}),\s*rc=(?<rc>\d))?",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static string Key(string name){
        name=(name??"").Trim();
        return name.Substring(0,Math.Min(16,name.Length)).Trim();
    }
    static int Number(Group g){
        int n;return Int32.TryParse(g.Value,out n)&&n>=0&&n<=100?n:-1;
    }
    public static AudioReading Parse(string text,string name,DateTime now){
        return ParseNewest(text.Split('\n').Reverse(),name,now);
    }
    // MagicPods appends records. Decode complete lines newest first and stop as
    // soon as the current device matches. Never expand the entire tail to UTF-16.
    static IEnumerable<string> CompleteLines(byte[] data,int length){
        int end=length==0?-1:Array.LastIndexOf(data,(byte)10,length-1);
        while(end>0){
            int start=Array.LastIndexOf(data,(byte)10,end-1)+1;
            yield return Encoding.UTF8.GetString(data,start,end-start);
            end=start-1;
        }
    }
    public static AudioReading ParseTail(byte[] data,int length,string name,DateTime now){
        return ParseNewest(CompleteLines(data,length),name,now);
    }
    static AudioReading ParseNewest(IEnumerable<string> rows,string name,DateTime now){
        string key=Key(name);
        if(key.Length==0)return null;
        foreach(string row in rows){
            string line=row.TrimEnd('\r');
            if(line.IndexOf("battery updated",StringComparison.OrdinalIgnoreCase)<0)continue;
            var m=Row.Match(line);if(!m.Success||!String.Equals(key,m.Groups["device"].Value.Trim(),StringComparison.OrdinalIgnoreCase))continue;
            DateTime stamp;
            if(!DateTime.TryParseExact(m.Groups["time"].Value,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))continue;
            if((now-stamp).TotalMinutes>5 || stamp>now.AddSeconds(5))return null;
            int l=Number(m.Groups["l"]),r=Number(m.Groups["r"]);
            if(l<0&&r<0)return null;
            bool leftWorn=l>=0&&m.Groups["lc"].Value=="0",rightWorn=r>=0&&m.Groups["rc"].Value=="0";
            int level=leftWorn!=rightWorn?(leftWorn?l:r):l<0?r:r<0?l:Math.Min(l,r);
            bool lc=l>=0&&m.Groups["lc"].Value=="1",rc=r>=0&&m.Groups["rc"].Value=="1";
            bool split=m.Groups["r"].Success;
            string levels=split?
                (l>=0?"Left "+l+"%"+(lc?" (charging)":""):"")+(l>=0&&r>=0?"   ":"")+
                (r>=0?"Right "+r+"%"+(rc?" (charging)":""):""):level+"%";
            // If one bud is in use, the ring represents that bud alone.
            // Windows-derived MagicPods rows can have a placeholder zero.
            bool? charging=lc||rc?(bool?)(!leftWorn&&!rightWorn):
                (split||line.IndexOf("Apple battery updated",StringComparison.OrdinalIgnoreCase)>=0?(bool?)false:null);
            return new AudioReading{Name=name,Level=level,Charging=charging,Detail=name+"\n"+levels+"\nMagicPods · "+stamp.ToString("HH:mm")};
        }
        return null;
    }
    public static AudioReading Read(string name){
        // MagicPods Store edition writes named battery updates to its service log.
        // Only inspect a short tail, sharing access with the writer and log rotation.
        foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Local")}.Distinct()){
            try{
                var file=Path.Combine(root,Relative);
                if(!File.Exists(file))continue;
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long end=stream.Length;int count=(int)Math.Min(end,65536);
                    stream.Position=end-count;
                    byte[] data=new byte[count];int total=0;
                    while(total<count){int got=stream.Read(data,total,count-total);if(got==0)break;total+=got;}
                    return ParseTail(data,total,name,DateTime.Now);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return null;
    }
}

static class RenderMeter {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface Devices {
        void EnumAudioEndpoints(int flow,int mask,out IntPtr collection);
        void GetDefaultAudioEndpoint(int flow,int role,out Endpoint ep);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Endpoint ep);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface Endpoint {
        void Activate(ref Guid iid,uint context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    interface Meter { void GetPeakValue(out float peak); }
    // Query only a numeric output level. No audio capture or recording.
    public static float Peak(string id){
        Devices devices=null;Endpoint ep=null;object meter=null;
        try{
            int start=id.IndexOf("{0.0.",StringComparison.OrdinalIgnoreCase);
            if(start<0)return 0;
            string endpointId=id.Substring(start).Split('#')[0];
            devices=(Devices)new Enumerator();
            devices.GetDevice(endpointId,out ep);
            Guid iid=typeof(Meter).GUID;ep.Activate(ref iid,23,IntPtr.Zero,out meter);
            float peak;((Meter)meter).GetPeakValue(out peak);return peak;
        }catch(Exception){return 0;}
        finally{
            if(meter!=null)Marshal.ReleaseComObject(meter);
            if(ep!=null)Marshal.ReleaseComObject(ep);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
    }
}

sealed class OutputMonitor {
    string lastDefault,lastActive;
    DateTime heard;
    const string Container="System.Devices.ContainerId",BtContainer="System.Devices.Aep.ContainerId",Connected="System.Devices.Aep.IsConnected";
    static string ContainerOf(DeviceInformation d,string property){
        object raw;Guid id;
        if(!d.Properties.TryGetValue(property,out raw)||!Guid.TryParse(Convert.ToString(raw),out id)||id==Guid.Empty)return "";
        return id.ToString();
    }
    public string Choose(string preferred,string sounding,string[] live,DateTime now){
        if(lastDefault!=preferred){lastActive=null;lastDefault=preferred;}
        if(!String.IsNullOrEmpty(sounding)){heard=now;lastActive=sounding;}
        if(lastActive!=null&&live.Contains(lastActive)&&(now-heard).TotalSeconds<8)return lastActive;
        return live.Contains(preferred)?preferred:null;
    }
    public async Task<DeviceInformation> Current(){
        string preferred=MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
        var all=await PowerSource.Run(DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(),new[]{Container,PowerSource.ChargingProperty}));
        var live=all.Where(x=>x.IsEnabled).ToArray();
        string sounding=null;float best=0.00001f;
        if(live.Length>1)foreach(var d in live){
            float p=RenderMeter.Peak(d.Id);
            if(p>best){best=p;sounding=d.Id;}
        }
        var pick=Choose(preferred,sounding,live.Select(d=>d.Id).ToArray(),DateTime.UtcNow);
        return live.FirstOrDefault(x=>x.Id==pick);
    }
    public static AudioReading Describe(DeviceInformation device){
        if(device==null)return new AudioReading();
        string raw=device.Name??"Audio";
        bool speakers=Regex.IsMatch(raw,@"^(speakers?|haut-parleurs?|altavoces|lautsprecher)\b",RegexOptions.IgnoreCase);
        int i=raw.IndexOf(" (",StringComparison.Ordinal);
        string name=i>0&&raw.EndsWith(")")&&!speakers?raw.Substring(i+2,raw.Length-i-3):raw;
        if(speakers&&i>0)name=raw.Substring(0,i);
        if(AudioReading.IsGo4(raw)){name="JBL Go 4";speakers=true;}
        else if(AudioReading.IsMajorV(raw)){name="Major V";speakers=false;}
        return new AudioReading{Name=name,Speakers=speakers,Detail=raw+"\nNo battery level reported"};
    }
    public sealed class Link {
        public string Name,Address;
        public bool? Charging;
        public bool Le,Unique;
        public int Battery=-2;
        public DateTime Checked;
    }
    public static async Task<Link> Match(DeviceInformation device){
        string id=ContainerOf(device,Container);
        if(id==""||id=="00000000-0000-0000-ffff-ffffffffffff")return null;
        foreach(bool le in new[]{false,true}){
            string sel=le?BluetoothLEDevice.GetDeviceSelectorFromPairingState(true):BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var all=await PowerSource.Run(DeviceInformation.FindAllAsync(sel,new[]{BtContainer,Connected,PowerSource.ChargingProperty}));
            var connected=all.Where(x=>{object active;return x.Properties.TryGetValue(Connected,out active)&&Object.Equals(true,active);}).ToArray();
            foreach(var bt in connected){
                if(ContainerOf(bt,BtContainer)!=id||String.IsNullOrWhiteSpace(bt.Name))continue;
                var addr=Regex.Match(bt.Id,@"(?i)(?:[a-f0-9]{2}:){5}[a-f0-9]{2}$");
                if(!addr.Success)continue;
                return new Link{Name=bt.Name,Address=addr.Value.Replace(":",""),Le=le,Charging=PowerSource.ChargingState(bt),
                    Unique=connected.Count(x=>String.Equals(PodLevels.Key(x.Name),PodLevels.Key(bt.Name),StringComparison.OrdinalIgnoreCase))==1};
            }
        }
        return null;
    }
    public static AudioReading Read(DeviceInformation device,Link link,bool refresh){
        var result=Describe(device);if(link==null)return result;
        result.Name=link.Name;
        if(result.Go4)result.Speakers=true;
        if(result.MajorV)result.Speakers=false;
        bool apple=link.Name.IndexOf("AirPods",StringComparison.OrdinalIgnoreCase)>=0;
        var pods=link.Unique?PodLevels.Read(link.Name):null;
        if(apple&&pods!=null)return pods;
        result.Charging=PowerSource.ChargingState(device)??link.Charging;
        if(pods!=null&&pods.Charging.HasValue&&!result.Charging.HasValue)return pods;
        if(refresh||(DateTime.UtcNow-link.Checked).TotalSeconds>=30){
            link.Battery=DeviceBattery.Read(link.Address,link.Le);link.Checked=DateTime.UtcNow;
        }
        if(link.Battery>=0){
            result.Level=link.Battery;result.Detail=link.Name+"\nWindows · "+link.Battery+"%";
        }else if(link.Unique){
            if(pods!=null){pods.Charging=result.Charging??pods.Charging;return pods;}
            if(apple)result.Detail=link.Name+"\nWaiting for a fresh MagicPods reading";
        }
        return result;
    }
}
