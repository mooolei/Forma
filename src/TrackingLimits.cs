using System;
using System.Runtime.InteropServices;
namespace Forma {
internal static partial class Native {
    [StructLayout(LayoutKind.Sequential)]
    struct TrackInfo { public P Reserved,MaxSize,MaxPosition,Lower,Upper; }
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",SetLastError=true)]
    static extern IntPtr ReadTrack(IntPtr h,uint msg,IntPtr wp,ref TrackInfo info,uint flags,uint timeout,out IntPtr result);
    public static void Measure(Live w,Item item,Display d){
        if(w==null||!w.Resize||item.Pin||w.Busy||!Same(w))return;
        // A bounded WM_GETMINMAXINFO call, only during deliberate arrangement.
        var info=new TrackInfo{MaxSize=new P{X=d.Work.W,Y=d.Work.H},MaxPosition=new P{X=d.Work.X,Y=d.Work.Y},
            Upper=new P{X=32767,Y=32767}};
        if(ReadTrack(w.Handle,0x24,IntPtr.Zero,ref info,0x23,65,out _) == IntPtr.Zero)return;
        // Keeping the outer minimum is deliberately conservative for framed windows.
        int Min(int v)=>v>=60&&v<24000?(int)Math.Ceiling(v*96.0/d.Dpi):0;
        int Max(int v,int lo)=>v>=Math.Max(260,lo)&&v<24000?(int)Math.Floor(v*96.0/d.Dpi):0;
        item.SystemMinW=Min(info.Lower.X);item.SystemMinH=Min(info.Lower.Y);
        item.SystemMaxW=Max(info.Upper.X,info.Lower.X);item.SystemMaxH=Max(info.Upper.Y,info.Lower.Y);
    }
}
}
