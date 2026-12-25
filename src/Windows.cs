using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Forma {
internal static partial class Native {
    [StructLayout(LayoutKind.Sequential)] public struct R {
        public int L,T,Right,Bottom;
        public R(Box b){L=b.X;T=b.Y;Right=b.R;Bottom=b.B;}
        public Box Box()=>new Box(L,T,Right-L,Bottom-T);
    }
    [StructLayout(LayoutKind.Sequential)] public struct P {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] public struct WP {
        public int Length,Flags,Cmd;
        public P Min,Max;
        public R Normal;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct MI {
        public int size;public R full,work;public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct DD {
        public int size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Key;
    }
    [StructLayout(LayoutKind.Sequential)] struct GI {
        public int Size,Flags;public IntPtr Active,Focus,Capture,Menu,Drag,Caret;public R Cursor;
    }
    public delegate bool EnumFn(IntPtr h,IntPtr param);
    delegate bool MonFn(IntPtr m,IntPtr dc,IntPtr rect,IntPtr param);
    public delegate void EventCallback(IntPtr hook,uint ev,IntPtr h,int obj,int child,uint tid,uint time);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr h,IntPtr clip,MonFn callback,IntPtr param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h,ref MI info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name,uint index,ref DD device,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m,int type,out uint x,out uint y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumFn callback,IntPtr param);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint flag);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder cls,int length);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GWL(IntPtr h,int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R r);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int FrameRect(IntPtr h,int id,out R r,uint size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmFlag(IntPtr h,int id,out int v,uint size);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref WP p);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPlacement(IntPtr h,ref WP p);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr BeginDeferWindowPos(int count);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr DeferWindowPos(IntPtr batch,IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
    [DllImport("user32.dll",SetLastError=true)] static extern bool EndDeferWindowPos(IntPtr batch);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr mod,EventCallback callback,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid,ref GI info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr h);
    [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr h,IntPtr c);
    [DllImport("imm32.dll",CharSet=CharSet.Unicode)] static extern int ImmGetCompositionString(IntPtr c,int flag,IntPtr text,int len);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] static extern IntPtr GetClassLong(IntPtr h,int index);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out P pt);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder buf,ref int count);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long creation,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    static readonly int OwnPid=Process.GetCurrentProcess().Id;
    static MI Info(IntPtr m){var info=new MI{size=Marshal.SizeOf(typeof(MI))};GetMonitorInfo(m,ref info);return info;}
    public static List<Display> Displays(){
        var list=new List<Display>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(m,dc,r,p)=>{
            var info=Info(m);
            uint dx,dy;if(GetDpiForMonitor(m,0,out dx,out dy)!=0||dx<60)dx=96;
            var dev=new DD{size=Marshal.SizeOf(typeof(DD))};
            string id=info.name;
            if(EnumDisplayDevices(info.name,0,ref dev,1)&&!string.IsNullOrEmpty(dev.Id))id=dev.Id;
            if(list.Any(d=>d.Id==id))id+=":"+info.name;
            list.Add(new Display{Id=id,Name=info.name,Full=info.full.Box(),Work=info.work.Box(),Dpi=(int)dx,Primary=(info.flags&1)!=0});
            return true;
        },IntPtr.Zero);
        list=list.OrderBy(x=>x.Full.X).ThenBy(x=>x.Full.Y).ToList();
        for(int i=0;i<list.Count;i++)list[i].Label="屏 "+(i+1);
        return list;
    }
    static string ClassOf(IntPtr h){var buf=new StringBuilder(256);GetClassName(h,buf,256);return buf.ToString();}
    public static string TitleOf(IntPtr h){var buf=new StringBuilder(1024);GetWindowText(h,buf,1024);return buf.ToString().Trim();}
    static readonly HashSet<string> Ignore=new HashSet<string>(new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","Windows.UI.Core.CoreWindow","DV2ControlHost","XamlExplorerHostIslandWindow","TaskSwitcherWnd","MultitaskingViewFrame","ApplicationManager_ImmersiveShellWindow","tooltips_class32","SysShadow","PopupShadow","IME","MSCTFIME UI","NotifyIconOverflowWindow","Shell_InputSwitchTopLevelWindow","OperationStatusWindow","TaskManagerWindowDisabled"});
    static string ProcessInfo(int pid,out long start){
        var proc=OpenProcess(0x1000,false,pid);start=0;
        if(proc==IntPtr.Zero)return "";
        try{
            GetProcessTimes(proc,out start,out _,out _,out _);
            int len=2048;var buf=new StringBuilder(len);
            if(QueryFullProcessImageName(proc,0,buf,ref len))return System.IO.Path.GetFileNameWithoutExtension(buf.ToString());
            return "";
        }finally{CloseHandle(proc);}
    }
    static string Key(IntPtr h,int pid,long start)=>h.ToInt64().ToString("X")+"-"+pid+"-"+start;
    public static bool Same(Live w){
        if(w==null||!IsWindow(w.Handle))return false;
        GetWindowThreadProcessId(w.Handle,out var pid);
        var exe=ProcessInfo(pid,out var start);
        return w.Key==Key(w.Handle,pid,start)&&exe==w.Exe&&ClassOf(w.Handle)==w.Class;
    }
    public static Box Read(IntPtr h){
        if(FrameRect(h,9,out var frame,16)==0&&frame.Right>frame.L&&frame.Bottom>frame.T)return frame.Box();
        GetWindowRect(h,out var rect);return rect.Box();
    }
    static WP PlacementOf(IntPtr h){
        var wp=new WP{Length=Marshal.SizeOf(typeof(WP))};
        if(!GetWindowPlacement(h,ref wp))throw new InvalidOperationException("无法读取窗口状态。");
        return wp;
    }
    static Box NormalScreen(IntPtr h){
        Box n=PlacementOf(h).Normal.Box();
        var m=Info(MonitorFromWindow(h,2));
        n.X+=m.work.L-m.full.L;n.Y+=m.work.T-m.full.T;
        return n;
    }
    public static bool Cloaked(IntPtr h)=>DwmFlag(h,14,out var flag,4)==0&&flag!=0;
    public static List<Live> List(List<Display> screens,int onlyPid=0){
        var result=new List<Live>();var occlusion=new List<Box>();
        EnumWindows((h,param)=>{
            try{
                if(!IsWindowVisible(h))return true;
                GetWindowThreadProcessId(h,out int pid);
                if(pid==OwnPid||pid==0||onlyPid!=0&&pid!=onlyPid)return true;
                long ex=GWL(h,-20).ToInt64(),style=GWL(h,-16).ToInt64();
                bool appWindow=(ex&0x40000L)!=0;
                if(onlyPid==0&&((ex&(0x80L|0x08000000L))!=0||!appWindow&&(ex&0x20L)!=0)||(style&0x40000000L)!=0)return true;
                if(onlyPid==0&&GetWindow(h,4)!=IntPtr.Zero&&!appWindow)return true;
                if(Cloaked(h)||!Desktops.Here(h))return true;
                string cls=ClassOf(h);if(Ignore.Contains(cls)||cls=="#32770")return true;
                var title=TitleOf(h);
                if(title.Length==0&&!appWindow&&((style&0xC40000)!=0xC40000||GetWindow(h,4)!=IntPtr.Zero))return true;
                var exe=ProcessInfo(pid,out long start);
                if(start==0||exe.Length==0||new[]{"ShellExperienceHost","StartMenuExperienceHost","SearchHost","TextInputHost","Widgets","LockApp","GameBar","ShellHost"}.Contains(exe,StringComparer.OrdinalIgnoreCase))return true;
                if(title.Length==0)title=LocalWindows.Name(exe);
                bool mini=IsIconic(h),max=IsZoomed(h);
                Box b=mini?NormalScreen(h):Read(h);
                if(b.W<125||b.H<70)return true;
                var mon=Info(MonitorFromWindow(h,2));
                var d=screens.FirstOrDefault(x=>x.Name==mon.name)??screens.OrderByDescending(x=>x.Work.Intersect(b).Area).First();
                bool top=(ex&8)!=0;
                bool resize=(style&0x40000)!=0||LocalWindows.CustomFrame(exe,cls);
                if(!resize&&(style&0xC00000)==0&&(ex&0x40000)==0)return true;
                int visible=0;
                if(!mini){
                    for(int x=0;x<9;x++)for(int y=0;y<7;y++){
                        var sample=new Box(b.X+(x*2+1)*b.W/18,b.Y+(y*2+1)*b.H/14,1,1);
                        if(screens.Any(s=>s.Work.Contains(sample))&&!occlusion.Any(o=>o.Contains(sample)))visible++;
                    }
                    if(!top)occlusion.Add(b);
                }
                result.Add(new Live{H=h.ToInt64(),Title=title,Exe=exe,Class=cls,Key=Key(h,pid,start),Device=d.Id,Rect=b,Minimized=mini,Maximized=max,Resize=resize,
                    Front=visible>=24&&!mini&&!top,Top=top,Busy=!IsWindowEnabled(h)||IsHungAppWindow(h),Fingerprint=Live.Hash(title)});
            }catch{}
            return true;
        },IntPtr.Zero);
        return result;
    }
    public static ImageSource SmallIcon(IntPtr h){
        try{
            IntPtr icon=GetClassLong(h,-34);
            if(icon==IntPtr.Zero)icon=GetClassLong(h,-14);
            if(icon==IntPtr.Zero)SendMessageTimeout(h,0x7f,new IntPtr(2),IntPtr.Zero,2,35,out icon);
            if(icon==IntPtr.Zero)return null;
            var img=Imaging.CreateBitmapSourceFromHIcon(icon,System.Windows.Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(24,24));img.Freeze();return img;
        }catch{return null;}
    }
    public static bool IdleForLayout(){
        if(GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0)return false;
        var gi=new GI{Size=Marshal.SizeOf(typeof(GI))};
        if(!GetGUIThreadInfo(0,ref gi)||gi.Capture!=IntPtr.Zero||gi.Drag!=IntPtr.Zero||gi.Menu!=IntPtr.Zero)return false;
        if(gi.Focus!=IntPtr.Zero){
            var ic=ImmGetContext(gi.Focus);
            if(ic!=IntPtr.Zero){try{if(ImmGetCompositionString(ic,8,IntPtr.Zero,0)>0)return false;}finally{ImmReleaseContext(gi.Focus,ic);}}
        }
        var h=GetForegroundWindow();
        if(h!=IntPtr.Zero&&!IsZoomed(h)&&Read(h).Contains(Info(MonitorFromWindow(h,2)).full.Box()))return false;
        return true;
    }
    public static bool Ready(Live l)=>Same(l)&&Desktops.Here(l.Handle)&&!Cloaked(l.Handle)&&IsWindowVisible(l.Handle)&&IsWindowEnabled(l.Handle)&&!IsHungAppWindow(l.Handle)&&
        SendMessageTimeout(l.Handle,0,IntPtr.Zero,IntPtr.Zero,2,220,out _)!=IntPtr.Zero;
    public static Placement Capture(Live l){
        if(!Same(l))throw new InvalidOperationException("窗口已关闭或身份变化。");
        var p=PlacementOf(l.Handle);
        return new Placement{Key=l.Key,Device=l.Device,Normal=p.Normal.Box(),State=IsIconic(l.Handle)?2:IsZoomed(l.Handle)?3:1,Flags=p.Flags,
            Rect=IsIconic(l.Handle)?l.Rect:Read(l.Handle)};
    }
    static bool Wait(Func<bool> check,int ms=480){
        var t=Stopwatch.StartNew();while(t.ElapsedMilliseconds<ms){if(check())return true;Thread.Sleep(13);}return check();
    }
    static Box Outer(IntPtr h,Box target){
        if(!GetWindowRect(h,out var raw))throw new InvalidOperationException("无法读取外边框。");
        var a=raw.Box();var b=Read(h);
        return new Box(target.X+a.X-b.X,target.Y+a.Y-b.Y,target.W+a.W-b.W,target.H+a.H-b.H);
    }
    static void Normal(Live l){
        var h=l.Handle;
        if(!IsZoomed(h)&&!IsIconic(h))return;
        var p=PlacementOf(h);p.Flags=0;p.Cmd=4;
        if(!SetWindowPlacement(h,ref p)||!Wait(()=>!IsIconic(h)&&!IsZoomed(h),260)){
            ShowWindowAsync(h,9);
            if(!Wait(()=>!IsIconic(h)&&!IsZoomed(h)))throw new InvalidOperationException(l.Exe+" 无法退出最小化或最大化。");
        }
        Thread.Sleep(25);
    }
    const uint KeepOrder=0x0010|0x0004|0x0200;
    public static void Move(Dictionary<Live,Box> moves){
        if(moves.Count==0)return;
        foreach(var l in moves.Keys){
            if(!Ready(l))throw new InvalidOperationException(l.Exe+" 无响应、已关闭或权限不足。");
            Normal(l);
        }
        for(int pass=0;pass<3;pass++){
            var pending=moves.Where(p=>Read(p.Key.Handle).Diff(p.Value)>(pass==0?0:1)).ToList();
            if(pending.Count==0&&pass>0)break;
            if(pending.Count==0)continue;
            IntPtr batch=BeginDeferWindowPos(pending.Count);
            if(batch==IntPtr.Zero)throw new InvalidOperationException("系统无法创建窗口批次。");
            foreach(var kv in pending){
                IntPtr h=kv.Key.Handle;var b=Outer(h,kv.Value);
                batch=DeferWindowPos(batch,h,IntPtr.Zero,b.X,b.Y,b.W,b.H,KeepOrder);
                if(batch==IntPtr.Zero)throw new InvalidOperationException(kv.Key.Exe+" 拒绝移动。");
            }
            if(!EndDeferWindowPos(batch))throw new InvalidOperationException("系统未能完成批量定位。");
            Thread.Sleep(pass==0?58:90);
        }
        foreach(var kv in moves){
            var now=Read(kv.Key.Handle);
            if(!Same(kv.Key)||IsZoomed(kv.Key.Handle)||IsIconic(kv.Key.Handle)||now.Diff(kv.Value)>2)throw new InvalidOperationException(kv.Key.Exe+" 未接受目标尺寸 "+kv.Value+"，实际 "+now+"。可提高最小尺寸或钉住。");
        }
    }
    public static void Minimize(Live l){
        if(!Ready(l))throw new InvalidOperationException(l.Exe+" 暂时无法收起。");
        if(IsIconic(l.Handle))return;
        ShowWindowAsync(l.Handle,7);
        if(!Wait(()=>IsIconic(l.Handle)))throw new InvalidOperationException(l.Exe+" 未进入最小化。");
    }
    public static bool Restore(Live l,Placement before){
        if(!Ready(l))return false;
        var h=l.Handle;
        try{
            if(before.State==1){
                Move(new Dictionary<Live,Box>{{l,before.Rect}});
                return Read(h).Diff(before.Rect)<=2;
            }
            var p=PlacementOf(h);
            p.Flags=before.Flags&2;p.Cmd=before.State==2?7:3;p.Normal=new R(before.Normal);
            if(!SetWindowPlacement(h,ref p))return false;
            return Wait(()=>before.State==2?IsIconic(h):IsZoomed(h));
        }catch{return false;}
    }
    public static bool Raise(Live l,bool? onTop=null){
        return Same(l)&&SetWindowPos(l.Handle,new IntPtr(onTop.HasValue?(onTop.Value?-1:-2):0),0,0,0,0,0x0010|0x0001|0x0002|0x0200);
    }
    public static bool Hotkey(string value,out uint mods,out uint vk){
        mods=0x4000;vk=0;
        foreach(string token in value.Split('+')){
            if(token=="Ctrl")mods|=2;else if(token=="Alt")mods|=1;else if(token=="Shift")mods|=4;
            else if(Enum.TryParse(token,true,out Key k))vk=(uint)KeyInterop.VirtualKeyFromKey(k);
            else return false;
        }
        return (mods&3)!=0&&vk!=0&&vk!=0x7B;
    }
}
}
