using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace Forma {
internal static partial class Native {
    [StructLayout(LayoutKind.Sequential)] struct LastActivity {public uint size,tick;}
    [StructLayout(LayoutKind.Sequential)] struct RawDevice {public ushort page,usage;public uint flags;public IntPtr target;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastActivity v);
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref RawDevice device,uint num,uint stride);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr packet,uint mode,IntPtr output,ref uint size,uint header);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref P p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out R rect);
    public static uint LastActivityTime(){
        var t=new LastActivity{size=8};return GetLastInputInfo(ref t)?t.tick:0;
    }
    public static bool MouseStream(IntPtr target){
        // Generic desktop mouse only. No keyboard registration, hooks, or suppression.
        var dev=new RawDevice{page=1,usage=2,flags=target==IntPtr.Zero?1u:0x100u,target=target};
        return RegisterRawInputDevices(ref dev,1,(uint)Marshal.SizeOf(typeof(RawDevice)));
    }
    public static int MouseFlags(IntPtr packet,IntPtr scratch){
        uint n=80;
        // x64 RAWINPUTHEADER = 24, RAWMOUSE button flags are at offset 4.
        uint bytes=GetRawInputData(packet,0x10000003,scratch,ref n,24);
        if(bytes==uint.MaxValue||bytes<32||n>80||Marshal.ReadInt32(scratch)!=0)return 0;
        return (ushort)Marshal.ReadInt16(scratch,28);
    }
    public static bool PointerInClient(IntPtr h,P pos){
        if(h==IntPtr.Zero||GetAncestor(WindowFromPoint(pos),2)!=h||!ScreenToClient(h,ref pos)||!GetClientRect(h,out var rect))return false;
        return pos.X>=rect.L+4&&pos.X<rect.Right-4&&pos.Y>=rect.T+4&&pos.Y<rect.Bottom-4;
    }
    public static bool PointerDown()=>GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0;
    public static bool Chord()=>GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||GetAsyncKeyState(91)<0||GetAsyncKeyState(92)<0;
    public static bool ForegroundBusy(){
        var gi=new GI{Size=Marshal.SizeOf(typeof(GI))};
        return !GetGUIThreadInfo(0,ref gi)||gi.Capture!=IntPtr.Zero||gi.Drag!=IntPtr.Zero||gi.Menu!=IntPtr.Zero;
    }
    public static int PidOf(IntPtr h){GetWindowThreadProcessId(h,out int pid);return pid;}
    public static bool OurWindow(IntPtr h)=>PidOf(h)==OwnPid;
    public static bool IsDesktopSurface(IntPtr h){
        string c=ClassOf(h);return c=="Progman"||c=="WorkerW";
    }
    public static bool IsTemporary(IntPtr h){
        string c=ClassOf(h);
        long ex=GWL(h,-20).ToInt64();
        return Ignore.Contains(c)||c=="#32768"||c=="#32770"||
            GetWindow(h,4)!=IntPtr.Zero&&(ex&0x40000L)==0||(ex&0x08000080)!=0;
    }
    public static bool IsFull(IntPtr h)=>h!=IntPtr.Zero&&!IsZoomed(h)&&Read(h).Contains(Info(MonitorFromWindow(h,2)).full.Box());
    public static bool ResetHiddenNormal(Live l,Placement saved){
        if(!Ready(l)||!IsZoomed(l.Handle)&&!IsIconic(l.Handle))return false;
        var p=PlacementOf(l.Handle);p.Normal=new R(saved.Normal);p.Cmd=IsIconic(l.Handle)?7:3;
        return SetWindowPlacement(l.Handle,ref p);
    }
}
// Only a mouse pulse category, the foreground window and the OS last-activity tick are compared.
// The input sample is discarded after every update. No text, key identity or input history.
internal sealed class Activity : IDisposable {
    IntPtr scratch=Marshal.AllocHGlobal(80);
    public bool MouseRegistered {get;private set;}
    bool pointerEvent,clicked,dragged;
    int wheel;
    uint last;
    Native.P prev,down;
    long buttonAt,skipUntil;
    IntPtr mouseTarget,lastTarget;
    bool downSeen;
    public bool Targeted=>lastTarget!=IntPtr.Zero;
    readonly IntPtr receiver;
    public Activity(IntPtr window,bool enabled=true){
        receiver=window;Enable(enabled);
    }
    public void Enable(bool enabled){
        if(enabled==MouseRegistered){Reset();return;}
        if(enabled&&receiver!=IntPtr.Zero)MouseRegistered=Native.MouseStream(receiver);
        if(!enabled&&MouseRegistered){Native.MouseStream(IntPtr.Zero);MouseRegistered=false;}
        Reset();
    }
    public void Feed(IntPtr packet,long now){
        if(!MouseRegistered)return;
        int flags=Native.MouseFlags(packet,scratch);
        if((flags&0xC03)==0){pointerEvent=true;return;}
        Native.GetCursorPos(out var p);
        Push(flags,now,Native.GetForegroundWindow(),p);
    }
    internal void Push(int flags,long now,IntPtr target,Native.P p){
        pointerEvent=true;
        if((flags&1)!=0){
            buttonAt=now;down=p;downSeen=true;dragged=false;
        }
        if((flags&2)!=0){
            clicked=downSeen&&!dragged&&now-buttonAt<530&&Math.Abs(p.X-down.X)+Math.Abs(p.Y-down.Y)<7;
            downSeen=false;mouseTarget=target;skipUntil=now+68;
        }
        if((flags&0xC00)!=0){wheel=Math.Min(4,wheel+1);mouseTarget=target;}
    }
    public void Reset(){
        last=Native.LastActivityTime();Native.GetCursorPos(out prev);
        lastTarget=IntPtr.Zero;wheel=0;skipUntil=0;clicked=pointerEvent=downSeen=dragged=false;
    }
    public Interaction Poll(IntPtr target,long now,out int repeats){
        var stamp=Native.LastActivityTime();
        Native.GetCursorPos(out var p);
        bool blocked=target==IntPtr.Zero||Native.Chord()||Native.PointerDown()||Native.ForegroundBusy();
        bool inside=!blocked&&(wheel>0||clicked)&&Native.PointerInClient(target,p);
        return Analyze(target,now,stamp,p,blocked,inside,out repeats);
    }
    internal Interaction Analyze(IntPtr target,long now,uint stamp,Native.P p,bool blocked,bool inside,out int repeats){
        repeats=1;
        var moved=p.X!=prev.X||p.Y!=prev.Y;
        if(downSeen&&Math.Abs(p.X-down.X)+Math.Abs(p.Y-down.Y)>6)dragged=true;
        bool signal=stamp!=last&&target==lastTarget&&!moved&&!pointerEvent&&now>skipUntil;
        lastTarget=target;last=stamp;prev=p;
        bool click=clicked;int roll=wheel;wheel=0;clicked=pointerEvent=false;
        if(blocked){skipUntil=now+64;return Interaction.Blocked;}
        if((roll>0||click)&&target==mouseTarget&&inside){
            if(roll>0){repeats=roll;return Interaction.Reading;}
            return Interaction.Click;
        }
        if(signal)return Interaction.Editing;
        return Interaction.Quiet;
    }
    public void Dispose(){
        if(MouseRegistered)Native.MouseStream(IntPtr.Zero);
        MouseRegistered=false;
        if(scratch!=IntPtr.Zero){Marshal.FreeHGlobal(scratch);scratch=IntPtr.Zero;}
    }
}
}
