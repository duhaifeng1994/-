using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class VddSetup {
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public int size; public Guid guid; public uint dev; public IntPtr data; }
    const string Hardware=@"Root\MttVDD";
    [DllImport("setupapi.dll",SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid g,IntPtr parent);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiCreateDeviceInfo(IntPtr h,string name,ref Guid g,string desc,IntPtr parent,uint flags,ref Device d);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiSetDeviceRegistryProperty(IntPtr h,ref Device d,uint prop,byte[] data,int size);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr h,ref Device d,StringBuilder id,int size,out int required);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiCallClassInstaller(uint action,IntPtr h,ref Device d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);
    [DllImport("newdev.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool UpdateDriverForPlugAndPlayDevices(IntPtr parent,string hw,string inf,uint flags,out bool reboot);
    static void Check(bool ok){if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error());}
    public static string Register(){
        Guid g=new Guid("4D36E968-E325-11CE-BFC1-08002BE10318");
        IntPtr h=SetupDiCreateDeviceInfoList(ref g,IntPtr.Zero);
        Check(h!=new IntPtr(-1));
        try{
            Device d=new Device();d.size=Marshal.SizeOf(d);
            Check(SetupDiCreateDeviceInfo(h,"Display",ref g,null,IntPtr.Zero,1,ref d));
            byte[] data=Encoding.Unicode.GetBytes(Hardware+"\0\0");
            Check(SetupDiSetDeviceRegistryProperty(h,ref d,1,data,data.Length));
            var id=new StringBuilder(512);int count;
            Check(SetupDiGetDeviceInstanceId(h,ref d,id,512,out count));
            Check(SetupDiCallClassInstaller(0x19,h,ref d));
            return id.ToString();
        }finally{SetupDiDestroyDeviceInfoList(h);}
    }
    public static bool Bind(string inf){
        bool reboot;
        Check(UpdateDriverForPlugAndPlayDevices(IntPtr.Zero,Hardware,inf,0,out reboot));
        return reboot;
    }
}
