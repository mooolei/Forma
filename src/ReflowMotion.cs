using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
namespace Forma {
internal static partial class Native {
    internal static bool CanSlide(IntPtr h,int pid)=>pid!=0&&PidOf(h)==pid&&IsWindowVisible(h)&&
        !IsIconic(h)&&!IsZoomed(h)&&!Cloaked(h)&&IsWindowEnabled(h)&&!IsHungAppWindow(h);
}
// A single compositor clock for every shared edge. There is at most one
// unacknowledged frame per client, and no activation or change of z-order.
internal sealed class ReflowMotion {
    internal sealed class Track {
        internal Live Window;
        internal int Pid;
        internal Box From,To,Outer,Dest,Posted,Observed;
        internal double LastPost=-200,LastSeen;
        internal int Frames,Requests,Final;
    }
    readonly Track[] tracks;
    readonly Dispatcher ui;
    readonly Action<ReflowMotion> complete;
    readonly List<FocusOutline> guides=new List<FocusOutline>();
    readonly object gate=new object();
    volatile bool stopped;
    int duration;
    internal double Elapsed,Longest;
    internal bool Failed,Interrupted;
    internal int Frames=>tracks.Length==0?0:tracks.Min(t=>t.Frames);
    internal int Count=>tracks.Length;
    internal int Duration=>duration;
    internal string Summary=>Count+" 扇同步，最少 "+Frames+" 帧，"+Math.Round(Elapsed)+" ms，最长间隔 "+Math.Round(Longest,1)+" ms";
    public ReflowMotion(Dictionary<Live,Box> goals,int ms,Action<ReflowMotion> finish){
        ui=Dispatcher.CurrentDispatcher;complete=finish;duration=ms;
        tracks=goals.OrderBy(p=>p.Value.Area-p.Key.Rect.Area).Select(p=>new Track{
            Window=p.Key,Pid=Native.PidOf(p.Key.Handle),From=p.Key.Rect,To=p.Value,
            Outer=Native.RawFrame(p.Key.Handle),Dest=Native.FrameFor(p.Key.Handle,p.Value)
        }).ToArray();
        foreach(var t in tracks)t.Posted=t.Observed=t.Outer;
    }
    public void Start(bool outline,bool quiet){
        if(outline&&duration>0){
            var remaining=tracks.Length;
            try{
                foreach(var t in tracks){
                    var guide=new FocusOutline(t.From,t.To,duration,quiet,()=>{
                        if(--remaining==0&&!stopped){duration=0;Launch();}
                    });
                    guides.Add(guide);guide.Start();
                }
                return;
            }catch{foreach(var g in guides)g.Dispose();guides.Clear();}
        }
        Launch();
    }
    void Launch(){
        var thread=new Thread(Run){IsBackground=true,Name="Forma shared edges"};
        thread.Start();
    }
    internal bool Includes(IntPtr handle)=>tracks.Any(t=>t.Window.Handle==handle);
    public void Stop(){
        lock(gate)stopped=true;
        foreach(var g in guides)g.Dispose();
        guides.Clear();
    }
    void Run(){
        var clock=new Stopwatch();
        try{
            if(duration>0)Native.DwmFlush();
            clock.Start();
            double frameAt=-100;
            while(!stopped){
                double at=clock.Elapsed.TotalMilliseconds;
                bool final=at>=duration,done=true;
                if(at>duration+390){Failed=true;break;}
                foreach(var t in tracks){
                    var h=t.Window.Handle;
                    if(!Native.CanSlide(h,t.Pid)){Interrupted=true;return;}
                    var actual=Native.RawFrame(h);
                    if(!actual.Equals(t.Observed)){
                        Longest=Math.Max(Longest,at-t.LastSeen);
                        t.Frames++;t.LastSeen=at;t.Observed=actual;
                    }
                    if(t.Final>0&&actual.Equals(t.Dest))continue;
                    done=false;
                    if(at-frameAt<5.5||actual.Diff(t.Posted)>1&&at-t.LastPost<108||
                       final&&t.Final>0&&(at-t.LastPost<92||t.Final>=2))continue;
                    var rect=final?t.Dest:FocusGeometry.Frame(t.Outer,t.Dest,at/duration);
                    if(!final&&rect.Equals(t.Posted))continue;
                    lock(gate){
                        if(stopped)return;
                        if(!Native.Slide(h,rect)){Failed=true;return;}
                    }
                    t.Posted=rect;t.LastPost=at;t.Requests++;
                    if(final)t.Final++;
                }
                if(done)break;
                if(at-frameAt>=5.5)frameAt=at;
                if(!final&&duration>0)Native.DwmFlush();
                if(clock.Elapsed.TotalMilliseconds-at<1.5)Thread.Sleep(2);
            }
        }catch{Failed=true;}
        finally{
            Elapsed=clock.Elapsed.TotalMilliseconds;
            if(!stopped&&!ui.HasShutdownStarted){
                try{ui.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{if(!stopped)complete(this);}));}
                catch(InvalidOperationException){}
            }
        }
    }
}
}
