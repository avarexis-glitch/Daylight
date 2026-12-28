using System;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

sealed class ChargeTracker {
    string device;
    int last=-1;
    DateTime lastSeen,lastRise;
    public bool Active {get;private set;}
    public bool Estimated {get;private set;}
    public bool Update(string key,int level,bool? reported,DateTime now){
        bool old=Active,wasEstimate=Estimated;
        if(key!=device||level<0||last<0||level<last||reported.HasValue||
           now<lastSeen||now-lastSeen>TimeSpan.FromMinutes(2))lastRise=DateTime.MinValue;
        else if(level>last)lastRise=now;
        // Some Bluetooth devices only advertise a percentage. Expire an
        // inferred charge on disconnect, decline, full charge or a plateau.
        Estimated=!reported.HasValue&&level>=0&&level<100&&now-lastRise<TimeSpan.FromMinutes(4);
        Active=level>=0&&(reported==true||Estimated);
        last=level;lastSeen=now;device=key;
        return old!=Active||wasEstimate!=Estimated;
    }
}
sealed class PhoneReading {
    public int Level=-2;
    public string Id;
    public bool? Charging;
}

static class PowerSource {
    public const string ChargingProperty="System.Devices.ChargingState";
    public static bool? ChargingState(DeviceInformation device){
        object raw;
        if(device==null||!device.Properties.TryGetValue(ChargingProperty,out raw)||!(raw is byte))return null;
        return (byte)raw<=1?(bool?)((byte)raw==1):null;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Status {
        public byte ac, flags, percent, saver;
        public uint remaining, full;
    }
    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out Status status);

    public static int Laptop(out bool charging) {
        Status s;
        bool ok=GetSystemPowerStatus(out s);
        charging=ok && s.flags!=255 && (s.flags&8)!=0;
        return ok && s.percent<=100 ? s.percent : -1;
    }

    public static Task<T> Run<T>(Windows.Foundation.IAsyncOperation<T> operation) {
        var result=new TaskCompletionSource<T>();
        operation.Completed=(op,state)=>{
            try {result.TrySetResult(op.GetResults());}
            catch(Exception e){result.TrySetException(e);}
        };
        return result.Task;
    }

    public static async Task<PhoneReading> Phone() {
        const string connected="System.Devices.Aep.IsConnected";
        try {
            string selector=BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
            var devices=await Run(DeviceInformation.FindAllAsync(selector,new[]{connected,ChargingProperty}));
            foreach(var entry in devices) {
                if(String.IsNullOrEmpty(entry.Name) ||
                   entry.Name.IndexOf("iphone",StringComparison.OrdinalIgnoreCase)<0) continue;
                object active;
                if(!entry.Properties.TryGetValue(connected,out active) || !Object.Equals(active,true)) continue;
                int percent=DeviceBattery.Read(entry.Id.Substring(entry.Id.Length-17).Replace(":",""),true);
                return new PhoneReading{Id=entry.Id,Level=percent>=0?percent:-2,Charging=ChargingState(entry)};
            }
            return new PhoneReading{Level=-1};
        } catch(Exception) { return new PhoneReading(); }
    }

#if PROBE
    static void Main(){
        bool charging;
        Console.WriteLine("Surface "+Laptop(out charging)+" charging "+charging);
        Console.WriteLine("iPhone "+Task.Run(()=>Phone()).Result.Level);
    }
#endif
}
