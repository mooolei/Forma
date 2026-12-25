using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using System.Collections.Generic;

namespace Forma {
internal static partial class Native {
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint u,out int value,uint flags);
    public static bool MotionAllowed(){
        int on=1;
        return !SystemParametersInfo(0x1042,0,out on,0)||on!=0;
    }
    public static Box RawFrame(IntPtr h){GetWindowRect(h,out R r);return r.Box();}
    public static Box FrameFor(IntPtr h,Box target)=>Outer(h,target);
    public static bool Slide(IntPtr h,Box r){
        // ASYNCWINDOWPOS means a slow renderer in another process cannot block this thread.
        return SetWindowPos(h,IntPtr.Zero,r.X,r.Y,r.W,r.H,KeepOrder|0x4000);
    }
}
internal sealed class MotionResult {
    public Box From,Target,Actual;
    public int Submitted,Observed,OutlineFrames;
    public bool Slow;
    public double Elapsed,LongestGap;
    public bool Cancelled,Invalid;
    public bool Reached=>!Cancelled&&!Invalid&&Actual.Diff(Target)<=2;
    public string Summary=>Submitted+" 次定位 / "+Observed+" 次不同窗口边界 / "+Math.Round(Elapsed)+" ms / 最长间隔 "+Math.Round(LongestGap,1)+" ms";
}
internal sealed class Motion {
    readonly IntPtr handle;
    readonly int pid;
    readonly Box start,end;
    readonly int duration;
    FocusOutline guide;
    readonly object gate=new object();
    volatile bool cancelled;
    readonly Dispatcher ui;
    readonly Action<MotionResult> complete;
    public Motion(IntPtr h,Box to,int ms,Dispatcher dispatcher,Action<MotionResult> callback){
        handle=h;pid=Native.PidOf(h);end=to;duration=ms;ui=dispatcher;complete=callback;
        start=Native.Read(h);
    }
    public void Start(bool light=false,bool quiet=false){
        if(light&&duration>0&&ui!=null&&start.Diff(end)>3){
            guide=new FocusOutline(start,end,duration,quiet,StartWorker);
            try{guide.Start();return;}
            catch{guide.Dispose();guide=null;}
        }
        StartWorker();
    }
    void StartWorker(){
        if(cancelled)return;
        var worker=new Thread(Execute){Name="Forma frame clock",IsBackground=true};
        worker.Start();
    }
    public void Stop(){lock(gate)cancelled=true;guide?.Dispose();}
    void Execute(){
        MotionResult result;
        try{result=Run();}
        catch{result=new MotionResult{Invalid=true,From=start,Target=end};}
        if(!cancelled&&ui!=null&&!ui.HasShutdownStarted){
            try{ui.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{if(!cancelled)complete?.Invoke(result);}));}catch(InvalidOperationException){}
        }
    }
    bool Safe()=>Native.PidOf(handle)==pid&&pid!=0&&Native.IsWindowVisible(handle)&&!Native.IsIconic(handle)&&!Native.IsZoomed(handle)&&!Native.Cloaked(handle);
    // DWM pacing, real elapsed time, no backlog of unpainted resizes.
    public MotionResult Run(Action<double,Box> observe=null){
        var result=new MotionResult{From=start,Target=end,OutlineFrames=guide?.Frames??0};
        int span=guide==null?duration:0;
        if(!Safe()){result.Invalid=true;return result;}
        var from=Native.RawFrame(handle);
        var dest=Native.FrameFor(handle,end);
        var previous=from;var queued=from;
        if(span>0)Native.DwmFlush();
        var watch=Stopwatch.StartNew();
        double observedAt=0,lastSubmit=-100,lastFrame=-100;
        int finalPosts=0;
        while(!cancelled){
            if(!Safe()){result.Invalid=true;break;}
            double at=watch.Elapsed.TotalMilliseconds;
            var actual=Native.RawFrame(handle);
            if(!actual.Equals(previous)){
                if(span>=160&&at-observedAt>Math.Max(95,span*.30))result.Slow=true;
                result.LongestGap=Math.Max(result.LongestGap,at-observedAt);
                result.Observed++;observedAt=at;previous=actual;
                observe?.Invoke(at,actual);
            }
            if(actual.Equals(dest)&&finalPosts>0)break;
            bool final=at>=span;
            if(at>span+440)break;
            // When the previous asynchronous size request is not reflected by Windows,
            // wait for it instead of accumulating stale frames in a busy process.
            bool pending=actual.Diff(queued)>1&&at-lastSubmit<128;
            if(!pending&&at-lastFrame>=5.8&&(!final||finalPosts==0||at-lastSubmit>90&&finalPosts<2)){
                Box r=final?dest:FocusGeometry.Frame(from,dest,at/span);
                if(!r.Equals(queued)||final){
                    lock(gate){
                        if(cancelled)break;
                        if(!Native.Slide(handle,r)){result.Invalid=true;break;}
                    }
                    queued=r;lastSubmit=at;result.Submitted++;
                    if(final)finalPosts++;
                }
                lastFrame=at;
            }
            if(cancelled)break;
            double before=watch.Elapsed.TotalMilliseconds;
            if(span>0&&finalPosts==0)Native.DwmFlush();
            if(watch.Elapsed.TotalMilliseconds-before<1.5)Thread.Sleep(2);
        }
        result.Cancelled=cancelled;result.Elapsed=watch.Elapsed.TotalMilliseconds;
        result.Actual=Native.Read(handle);
        if(span>=160&&start.Diff(end)>120&&result.Observed<span/42.0)result.Slow=true;
        return result;
    }
}
}
