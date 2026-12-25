using System;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;

namespace Forma {
internal static partial class Desktops {
    [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window,out int yes);
        [PreserveSig] int GetWindowDesktopId(IntPtr window,out Guid id);
    }
    static Manager manager;
    static Manager Api{
        get{
            if(manager==null){
                try{manager=(Manager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")));}
                catch{}
            }
            return manager;
        }
    }
    static readonly int sessionId=SessionId();
    static int SessionId(){using(var self=System.Diagnostics.Process.GetCurrentProcess())return self.SessionId;}
    // Read only the active desktop ID. Never enumerate, select or move to another desktop.
    public static string CurrentId(){
        try{
            const string explorer=@"Software\Microsoft\Windows\CurrentVersion\Explorer\";
            foreach(var path in new[]{explorer+"VirtualDesktops",explorer+@"SessionInfo\"+sessionId+@"\VirtualDesktops"}){
                using(var r=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)){
                    var bytes=r?.GetValue("CurrentVirtualDesktop") as byte[];
                    if(bytes!=null&&bytes.Length==16&&new Guid(bytes)!=Guid.Empty)return new Guid(bytes).ToString("N");
                }
            }
        }catch{}
        return "";
    }
    public static bool Here(IntPtr handle){
        if(handle==IntPtr.Zero)return false;
        try{
            var m=Api;if(m!=null&&m.IsWindowOnCurrentVirtualDesktop(handle,out int yes)==0)return yes!=0;
        }catch{manager=null;}
        return !Native.Cloaked(handle);
    }
    public static string Of(IntPtr handle){
        if(handle==IntPtr.Zero)return "";
        try{
            var m=Api;
            if(m!=null&&m.GetWindowDesktopId(handle,out var id)==0&&id!=Guid.Empty)return id.ToString("N");
        }catch{manager=null;}
        return "";
    }
    public static string Vote(IEnumerable<Live> entries){
        var id=entries.Select(w=>Of(w.Handle)).Where(g=>g!="").GroupBy(x=>x).OrderByDescending(g=>g.Count()).FirstOrDefault()?.Key;
        return id??"";
    }
}
}
