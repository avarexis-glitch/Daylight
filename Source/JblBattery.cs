using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

// Instantiated only for the paired Go 4 that owns the current audio endpoint.
// The GATT exchange requests the battery token only. No audio or EQ changes.
sealed class JblBattery {
    public readonly string Address;
    public JblBattery(string address){Address=address;}
    static readonly Guid Standard=new Guid("65786365-6c70-6f69-6e74-2e636f6d0000");
    static readonly Guid GoService=new Guid("65786365-6c70-6f69-6e74-2e04ffe42003");
    static readonly Guid Reply=new Guid("65786365-6c70-6f69-6e74-2e636f6d0001");
    static readonly Guid Request=new Guid("65786365-6c70-6f69-6e74-2e636f6d0002");
    Task<AudioReading> pending;
    DateTime lastAttempt,received;
    AudioReading cached;

    // Run independently of the three-second audio routing loop. A change of
    // output discards this instance, so an old reply cannot update another dial.
    public AudioReading Poll(AudioReading fallback,bool force){
        var now=DateTime.UtcNow;
        if(pending!=null&&pending.IsCompleted){
            var value=pending.Result;pending=null;
            if(value!=null&&now-lastAttempt<TimeSpan.FromSeconds(30)){cached=value;received=now;}
        }
        if(pending==null&&(force||now-lastAttempt>=TimeSpan.FromSeconds(45))){
            lastAttempt=now;pending=Task.Run(()=>Read());
        }
        if(cached!=null&&now-received<TimeSpan.FromSeconds(90))return cached;
        fallback.Detail="JBL Go 4\n"+(pending!=null?"Checking speaker battery…":"Battery unavailable · will retry");
        return fallback;
    }
    // JBL Portable: AA 12, payload length, success, battery token, charge + %.
    public static AudioReading Parse(byte[] data){
        if(data==null)return null;
        for(int p=0;p+3<=data.Length;){
            if(data[p]!=0xaa)return null;
            int len=data[p+2];if(p+3+len>data.Length)return null;
            if(data[p+1]==0x12&&len==3&&data[p+3]==0&&data[p+4]==0x44){
                int value=data[p+5];int percent=value&0x7f;
                if(percent>100)return null;
                return new AudioReading{Name="JBL Go 4",Speakers=true,Level=percent,
                    Charging=(value&0x80)!=0,Detail="JBL Go 4\nBluetooth · "+percent+"%"};
            }
            p+=3+len;
        }
        return null;
    }
    static async Task<BluetoothLEDevice> Find(ulong address){
        var dev=await PowerSource.Run(BluetoothLEDevice.FromBluetoothAddressAsync(address));
        if(dev!=null)return dev;
        // An unpaired BLE companion may not be in the Windows device cache.
        // Never select another speaker merely because it has the same name.
        var seen=new TaskCompletionSource<bool>();
        var watch=new BluetoothLEAdvertisementWatcher{ScanningMode=BluetoothLEScanningMode.Passive};
        watch.Received+=(s,e)=>{if(e.BluetoothAddress==address)seen.TrySetResult(true);};
        watch.Stopped+=(s,e)=>seen.TrySetResult(false);
        try{
            watch.Start();
            if(await Task.WhenAny(seen.Task,Task.Delay(4000))!=seen.Task||!await seen.Task)return null;
        }finally{watch.Stop();}
        return await PowerSource.Run(BluetoothLEDevice.FromBluetoothAddressAsync(address));
    }
    async Task<AudioReading> Read(){
        try{
            ulong addr=Convert.ToUInt64(Address,16);
            using(var device=await Find(addr)){
                if(device==null||device.BluetoothAddress!=addr)return null;
                var list=await PowerSource.Run(device.GetGattServicesAsync(BluetoothCacheMode.Uncached));
                if(list.Status!=GattCommunicationStatus.Success)return null;
                try{
                    foreach(var svc in list.Services.Where(s=>s.Uuid==Standard||s.Uuid==GoService)){
                        var result=await Query(svc);
                        if(result!=null)return result;
                    }
                }finally{foreach(var svc in list.Services)svc.Dispose();}
            }
        }catch(Exception){ /* Disconnected, busy or denied by Windows. Retry on next poll. */ }
        return null;
    }
    static async Task<AudioReading> Query(GattDeviceService service){
        var chars=await PowerSource.Run(service.GetCharacteristicsAsync(BluetoothCacheMode.Cached));
        if(chars.Status!=GattCommunicationStatus.Success)return null;
        var rx=chars.Characteristics.FirstOrDefault(c=>c.Uuid==Reply);
        var tx=chars.Characteristics.FirstOrDefault(c=>c.Uuid==Request);
        if(rx==null||tx==null)return null;
        var mode=rx.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)?
            GattClientCharacteristicConfigurationDescriptorValue.Notify:GattClientCharacteristicConfigurationDescriptorValue.Indicate;
        var option=tx.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)?
            GattWriteOption.WriteWithoutResponse:GattWriteOption.WriteWithResponse;
        var answer=new TaskCompletionSource<AudioReading>(TaskCreationOptions.RunContinuationsAsynchronously);
        Windows.Foundation.TypedEventHandler<GattCharacteristic,GattValueChangedEventArgs> handler=(s,e)=>{
            try{
                using(var reader=DataReader.FromBuffer(e.CharacteristicValue)){
                    byte[] data=new byte[reader.UnconsumedBufferLength];reader.ReadBytes(data);
                    var sample=Parse(data);if(sample!=null)answer.TrySetResult(sample);
                }
            }catch(Exception){}
        };
        if(await PowerSource.Run(rx.WriteClientCharacteristicConfigurationDescriptorAsync(mode))!=GattCommunicationStatus.Success)return null;
        AudioReading reading=null;
        rx.ValueChanged+=handler;
        try{
            using(var writer=new DataWriter()){
                writer.WriteBytes(new byte[]{0xaa,0x13,2,0,0x44});
                var status=await PowerSource.Run(tx.WriteValueAsync(writer.DetachBuffer(),option));
                if(status==GattCommunicationStatus.Success&&await Task.WhenAny(answer.Task,Task.Delay(3000))==answer.Task)
                    reading=answer.Task.Result;
            }
        }catch(Exception){}finally{rx.ValueChanged-=handler;}
        try{
            await PowerSource.Run(rx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None));
        }catch(Exception){}
        return reading;
    }
}
