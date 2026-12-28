using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

static class DeviceBattery {
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey {
        public Guid guid;
        public uint pid;
    }
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint node, string path, uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_DevNode_PropertyW(uint node,ref PropertyKey prop,out uint type,byte[] buf,ref uint size,uint flags);

    public static int Read(string address,bool phone) {
        try {
            var key = new PropertyKey { guid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid=2 };
            foreach(string kind in new[]{phone?"BTHLE":"BTHENUM"}) {
                using(var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\"+kind)) {
                    if(root==null) continue;
                    foreach(var dev in root.GetSubKeyNames()) using(var device=root.OpenSubKey(dev)){
                        if(device==null) continue;
                        foreach(var inst in device.GetSubKeyNames()){
                            if((dev+" "+inst).IndexOf(address,StringComparison.OrdinalIgnoreCase)<0) continue;
                            uint node,type,size=4;
                            byte[] data=new byte[4];
                            if(CM_Locate_DevNodeW(out node,kind+"\\"+dev+"\\"+inst,0)!=0) continue;
                            uint res=CM_Get_DevNode_PropertyW(node,ref key,out type,data,ref size,0);

                            if(res==0 && size==1 && type==3 && data[0]<=100) return data[0];
                        }
                    }
                }
            }
        } catch(Exception) {}
        return -1;
    }
}

