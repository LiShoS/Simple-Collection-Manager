# Read PE icon resources directly; Explorer/shortcut icon caches are not consulted.
# Run on Windows after a successful publish.
param(
    [Parameter(Mandatory=$true)][string]$Executable,
    [Parameter(Mandatory=$true)][string]$Icon
)
$ErrorActionPreference = 'Stop'
if (-not ('ScmPublishedIconCheck' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class ScmPublishedIconCheck {
    private delegate bool EnumNames(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumNames callback, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern void SHChangeNotify(int eventId, uint flags, string item, IntPtr other);

    private static byte[] ReadResource(IntPtr module, IntPtr name, int type) {
        IntPtr handle=FindResource(module,name,new IntPtr(type));
        if(handle==IntPtr.Zero) throw new InvalidDataException("Missing executable icon resource.");
        uint length=SizeofResource(module,handle);
        IntPtr ptr=LockResource(LoadResource(module,handle));
        if(length==0 || ptr==IntPtr.Zero) throw new InvalidDataException("Empty executable icon resource.");
        byte[] bytes=new byte[checked((int)length)];
        Marshal.Copy(ptr,bytes,0,bytes.Length);
        return bytes;
    }

    private static int FrameKey(byte[] bytes,int offset) {
        return bytes[offset] | (bytes[offset+1]<<8);
    }

    public static int Verify(string executable,string icon) {
        byte[] source=File.ReadAllBytes(icon);
        int expected=BitConverter.ToUInt16(source,4);
        var frames=new Dictionary<int,int>();
        for(int i=0;i<expected;i++) {
            int entry=6+i*16;
            frames.Add(FrameKey(source,entry),entry);
        }
        // DATAFILE | IMAGE_RESOURCE: no executable code runs.
        IntPtr module=LoadLibraryEx(executable,IntPtr.Zero,0x22);
        if(module==IntPtr.Zero) throw new InvalidDataException("Cannot read published executable icon resources.");
        try {
            byte[] group=null;
            Exception readError=null;
            // Windows chooses the first icon group for the default file icon.
            EnumNames callback=delegate(IntPtr m, IntPtr t, IntPtr n, IntPtr p) {
                try { group=ReadResource(m,n,14); } // RT_GROUP_ICON
                catch(Exception error) { readError=error; }
                return false;
            };
            EnumResourceNames(module,new IntPtr(14),callback,IntPtr.Zero);
            GC.KeepAlive(callback);
            if(readError!=null) throw readError;
            if(group==null || group.Length<6 || BitConverter.ToUInt16(group,2)!=1 ||
               BitConverter.ToUInt16(group,4)!=expected || group.Length!=6+expected*14)
                throw new InvalidDataException("Published executable does not have the expected icon group.");
            for(int i=0;i<expected;i++) {
                int entry=6+i*14;
                int key=FrameKey(group,entry);
                int sourceEntry;
                if(!frames.TryGetValue(key,out sourceEntry))
                    throw new InvalidDataException("Unexpected or duplicate published icon size.");
                frames.Remove(key);
                int length=BitConverter.ToInt32(source,sourceEntry+8);
                int offset=BitConverter.ToInt32(source,sourceEntry+12);
                int resourceId=BitConverter.ToUInt16(group,entry+12);
                byte[] embedded=ReadResource(module,new IntPtr(resourceId),3); // RT_ICON
                if(length!=embedded.Length || length!=BitConverter.ToInt32(group,entry+8))
                    throw new InvalidDataException("Published executable icon frame length differs from source.");
                for(int j=0;j<length;j++)
                    if(embedded[j]!=source[offset+j])
                        throw new InvalidDataException("Published executable icon frame differs from source artwork.");
            }
            return expected;
        } finally { FreeLibrary(module); }
    }

    public static void RefreshShellIcon(string path) {
        // Notify Explorer about this one file only; do not clear system icon caches.
        SHChangeNotify(0x00002000,0x0005,path,IntPtr.Zero);
    }
}
'@
}
$exePath = (Resolve-Path -LiteralPath $Executable).Path
$icoPath = (Resolve-Path -LiteralPath $Icon).Path
$count = [ScmPublishedIconCheck]::Verify($exePath,$icoPath)
Write-Host "PASS: published executable contains all $count original icon frames (PE resources verified)."
