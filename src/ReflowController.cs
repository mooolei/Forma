using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Threading;
namespace Forma {
// Runs on the tray dispatcher. Changes are deliberately restricted to members of
// the last confirmed layout. Everything else is left to the shell and the user.
internal sealed class ReflowController:IDisposable {
    readonly Session s;
    readonly WindowWatch memory;
    readonly Func<bool> blocked;
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly List<ReturnSlot> slots=new List<ReturnSlot>();
    readonly Dictionary<string,Live> identities=new Dictionary<string,Live>();
    readonly HashSet<string> known=new HashSet<string>();
    sealed class Arrival {
        public long Seen;
        public HashSet<string> Candidates;
    }
    readonly Dictionary<string,Arrival> arrivals=new Dictionary<string,Arrival>();
    readonly HashSet<string> retry=new HashSet<string>();
    readonly HashSet<string> manual=new HashSet<string>();
    readonly Dictionary<string,long> backoff=new Dictionary<string,long>();
    Layout basis;
    List<Live> lastSeen;
    long due,nextProbe;
    string topology;
    bool disposed,waitingForDesktop;
    ReflowMotion motion;
    ReflowPlan plan;
    Action afterMotion;
    internal void WhenSettled(Action run){if(Moving)afterMotion=run;else run();}
    public bool Moving=>motion!=null;
    internal ReflowMotion LastMotion {get;private set;}
    internal int Completed {get;private set;}
    bool Enabled=>!disposed&&s.Data.Smart.Reflow&&!s.Data.Smart.Paused;
    long Now=>clock.ElapsedMilliseconds;
    public ReflowController(Session session,WindowWatch watch,Func<bool> unavailable){
        s=session;memory=watch;blocked=unavailable;
        timer.Tick+=(o,e)=>{timer.Stop();TryRun();};
        Reset();
    }
    public void Reset(){
        if(Moving)Interrupt();
        timer.Stop();waitingForDesktop=s.Controller.Settling;
        basis=s.Data.Active;topology=Layout.Topology(s.Monitors);
        slots.Clear();identities.Clear();arrivals.Clear();known.Clear();manual.Clear();backoff.Clear();retry.Clear();
        lastSeen=s.Catalog;
        known.UnionWith(s.Catalog.Select(w=>w.Key));
        foreach(var item in basis.Items.Where(i=>!i.Waiting)){
            var saved=s.Data.Page.Loans.FirstOrDefault(q=>q.Key==item.Key&&q.Device==item.Device);
            var w=s.Get(item.Key);
            if(saved!=null)slots.Add(saved.Copy());
            else if(w!=null&&!w.Minimized&&!s.Data.Page.SkipWindows.Contains(w.Key))
                slots.Add(ReturnSlot.Capture(item,w,Home(item,w)));
            if(w!=null)identities[w.Key]=w;
        }
        nextProbe=Now+350;
        if(Enabled&&slots.Any(z=>z.Away))Schedule(330);
    }
    Box Home(Item item,Live w){
        var focused=s.Data.Zooms.FirstOrDefault(z=>z.Before.Key==item.Key);
        if(focused!=null)return focused.Before.Rect;
        return !w.Maximized&&!w.Busy&&!w.Top&&w.Device==item.Device?w.Rect:item.Rect;
    }
    void Schedule(int ms){
        if(!Enabled)return;
        long when=Now+ms;
        if(timer.IsEnabled&&due<=when)return;
        due=when;timer.Stop();timer.Interval=TimeSpan.FromMilliseconds(ms);timer.Start();
    }
    public void Hint(IntPtr h,uint id){
        if(!Enabled||basis!=s.Data.Active||waitingForDesktop)return;
        var item=identities.Values.FirstOrDefault(w=>w.Handle==h);
        if(item!=null&&backoff.TryGetValue(item.Device,out long until)&&until==long.MaxValue&&
            (id==0x16||id==0x17||id==0xB||id==0x8001||id==0x8002||id==0x8003))
            backoff.Remove(item.Device);
        if(id==0xA||id==0xB){
            if(item!=null){
                if(id==0xA){
                    manual.Add(item.Key);
                    if(motion?.Includes(h)==true)Interrupt();
                }else{manual.Remove(item.Key);Schedule(250);}
            }
            return;
        }
        bool arrival=(id==0x8000||id==0x8002)&&slots.Any(z=>z.Closed);
        if(item==null&&!arrival)return;
        if(Moving&&item!=null&&(id==0x16||id==0x17||id==0x8001||id==0x8003||id==0x8002)){
            var expected=plan.Next.FirstOrDefault(z=>z.Key==item.Key);
            if(expected!=null&&(id==0x16&&!expected.Away||id==0x17&&expected.Away||
                id==0x8001&&!expected.Closed||id==0x8002&&expected.Away))Interrupt();
        }
        // Let the native minimize/restore settle; a quick round trip cancels
        // here without a single application resize.
        Schedule(id==0x17?58:id==0x16?82:arrival?200:120);
    }
    void Observe(){
        if(lastSeen==s.Catalog)return;
        lastSeen=s.Catalog;
        foreach(var w in s.Catalog){
            if(!known.Add(w.Key))continue;
            if(basis.Find(w.Key)!=null||w.Minimized||w.Top||s.Data.Page.SkipWindows.Contains(w.Key))continue;
            // Never take a window which was already open before the vacancy.
            // A close and reopen may be observed together in the same enumeration.
            var possible=slots.Where(z=>s.Get(z.Key)==null&&
                string.Equals(basis.Find(z.Key)?.Exe,w.Exe,StringComparison.OrdinalIgnoreCase)).Select(z=>z.Key);
            var candidates=new HashSet<string>(possible);
            if(candidates.Count!=0)arrivals[w.Key]=new Arrival{Seen=Now,Candidates=candidates};
        }
        foreach(var k in arrivals.Where(t=>Now-t.Value.Seen>9000||s.Get(t.Key)==null).Select(t=>t.Key).ToList())arrivals.Remove(k);
        foreach(var z in slots){
            var w=s.Get(z.Key);
            if(w==null)continue;
            identities[z.Key]=w;
            if(!z.Away&&!w.Minimized){
                if(!slots.Any(q=>q.Device==z.Device&&q.Away)&&!retry.Contains(z.Device)&&!s.Controller.Moving&&
                   !s.Data.Zooms.Any(q=>q.Before.Key==w.Key)&&!w.Maximized&&!w.Top&&!w.Busy&&w.Device==z.Device){
                    // Outside a temporary layout the user's most recent placement is authoritative.
                    z.Home=z.Frame=w.Rect;
                }
                z.Print=w.Fingerprint;z.Context=WindowUse.Context(w);
            }
        }
        if(known.Count>1600)known.IntersectWith(s.Catalog.Select(w=>w.Key));
    }
    public void Pulse(){
        if(disposed||Moving||s.Acting||s.Controller.Settling)return;
        if(waitingForDesktop||basis!=s.Data.Active||topology!=Layout.Topology(s.Monitors)){Reset();return;}
        if(!Enabled||s.Data.Pending!=null||slots.Count==0)return;
        Observe();
        if(timer.IsEnabled||Now<nextProbe)return;
        nextProbe=Now+190;
        // Cheap handle checks cover missing accessibility events. Do not enumerate
        // every application on every timer tick.
        foreach(var z in slots){
            if(backoff.TryGetValue(z.Device,out long until)&&Now<until||
                s.Data.Zooms.Any(state=>state.Before.Device==z.Device))continue;
            bool present=identities.TryGetValue(z.Key,out var w)&&Native.IsWindow(w.Handle)&&Native.IsWindowVisible(w.Handle);
            if(z.Closed==present||z.Away!=(!present||Native.IsIconic(w.Handle))||retry.Contains(z.Device)){
                Schedule(35);return;
            }
        }
        if(arrivals.Count!=0&&slots.Any(z=>z.Closed))Schedule(180);
    }
    void TryRun(){
        if(!Enabled||Moving||s.Acting||s.Data.Pending!=null||basis!=s.Data.Active||s.Controller.Settling||waitingForDesktop)return;
        try{
            if(blocked()||s.Controller.Moving||!s.CorrectSpace||s.OnlyPid==0&&!Native.InputFree()){
                Schedule(180);return;
            }
            s.Scan();
            if(!s.CorrectSpace||topology!=Layout.Topology(s.Monitors))return;
            Observe();
            var live=s.Catalog.ToDictionary(w=>w.Key);
            var missing=slots.Where(z=>!live.ContainsKey(z.Key)).ToList();
            var fresh=s.Catalog.Where(w=>arrivals.TryGetValue(w.Key,out var start)&&Now-start.Seen>=175&&
                !memory.Touched(w.Handle)&&!s.Data.Page.SkipWindows.Contains(w.Key)&&QuickLayout.Protected(s,w)==null).ToList();
            var matches=ReflowPlan.Replacements(basis,missing,fresh,(key,w)=>arrivals[w.Key].Candidates.Contains(key));
            foreach(var d in s.Monitors){
                var group=slots.Where(z=>z.Device==d.Id).ToArray();
                if(group.Length==0||backoff.TryGetValue(d.Id,out long until)&&Now<until)continue;
                if(s.Data.Zooms.Any(z=>z.Before.Device==d.Id))continue;
                bool change=retry.Contains(d.Id)||group.Any(z=>{
                    var w=s.Get(z.Key);
                    return matches.ContainsKey(z.Key)||z.Closed!=(w==null)||z.Away!=(w==null||w.Minimized);
                });
                if(!change)continue;
                // A temporary enumeration miss, modal dialog or desktop transition
                // is not a window closing. Wait for a stable observation.
                if(group.Any(z=>!live.ContainsKey(z.Key)&&identities.TryGetValue(z.Key,out var w)&&Native.Same(w)&&
                    (Native.Cloaked(w.Handle)||!Desktops.Here(w.Handle)||Native.IsWindowVisible(w.Handle)))){
                    backoff[d.Id]=Now+580;continue;
                }
                var candidate=ReflowPlan.Build(basis,d,group,live,matches,(w,i,m)=>{
                    WindowUse.Describe(s,i,w);Native.Measure(w,i,m);
                },retry.Contains(d.Id));
                if(candidate.Deferred){backoff[d.Id]=Now+1150;continue;}
                if(candidate.Targets.Keys.Any(w=>manual.Contains(w.Key)||
                    !Native.Ready(w)||QuickLayout.Protected(s,w)!=null||Native.IsIconic(w.Handle)||Native.IsZoomed(w.Handle)||
                    Native.Read(w.Handle).Diff(w.Rect)>2||s.OnlyPid!=0&&Native.PidOf(w.Handle)!=s.OnlyPid)){
                    backoff[d.Id]=Now+400;continue;
                }
                if(!s.CorrectSpace||s.OnlyPid==0&&!Native.InputFree()){Schedule(130);return;}
                retry.Remove(d.Id);
                if(candidate.Targets.Count==0){
                    Commit(candidate);s.Store.Save();continue;
                }
                Begin(candidate);return;
            }
        }catch(Exception e){
            s.Store.Log("临时补位暂缓 "+e.Message);nextProbe=Now+2400;
            if(Moving)Interrupt();
        }
    }
    void Commit(ReflowPlan update){
        foreach(var pair in update.Rebound){
            var i=basis.Find(pair.Key);var w=pair.Value;
            if(i==null||basis.Find(w.Key)!=null)continue;
            i.Bind(w);WindowUse.Describe(s,i,w);basis.QuickStamp=null;
            identities.Remove(pair.Key);identities[w.Key]=w;arrivals.Remove(w.Key);
            foreach(var place in s.Data.Page.Places.Where(p=>p.Key==pair.Key))place.Key=w.Key;
            foreach(var size in s.Data.Page.Sizes.Where(p=>p.Key==pair.Key))size.Key=w.Key;
        }
        slots.RemoveAll(z=>z.Device==update.Device);slots.AddRange(update.Next);
        manual.RemoveWhere(k=>update.Next.Any(z=>z.Key==k));
        var book=s.Data.Page.Loans;
        book.RemoveAll(z=>z.Device==update.Device);
        if(update.Next.Any(z=>z.Away))book.AddRange(update.Next.Select(z=>z.Copy()));
        memory.IgnoreAutomatic(update.Targets.Keys.Concat(update.Rebound.Values));
    }
    void Begin(ReflowPlan update){
        var f=s.Data.Focus;
        var work=basis.Screen(update.Device).Work;
        double ratio=update.Targets.Max(entry=>entry.Key.Rect.Diff(entry.Value))/(double)Math.Max(work.W,work.H);
        int ms=f.Animate&&Native.MotionAllowed()?(int)Math.Round(f.Duration*(.64+.33*Math.Sqrt(Math.Min(1,ratio)))):0;
        if(update.Targets.All(entry=>entry.Key.Rect.Diff(entry.Value)<5))ms=0;
        var task=new ReflowMotion(update.Targets,ms,Finish);
        s.BeginLoan(update.Targets.Keys);
        motion=task;plan=update;
        memory.IgnoreAutomatic(update.Targets.Keys);
        s.Controller.ResetAfterReflow();
        task.Start(f.OutlineOnly,s.OnlyPid!=0);
    }
    void Finish(ReflowMotion result){
        if(motion!=result)return;
        LastMotion=result;
        try{
            if(result.Interrupted||!s.CorrectSpace||basis!=s.Data.Active){Interrupt();return;}
            var refused=new List<Live>();
            foreach(var pair in plan.Targets){
                var w=pair.Key;
                if(!Native.Same(w)||!Native.CanSlide(w.Handle,Native.PidOf(w.Handle))){Interrupt();return;}
                var actual=Native.Read(w.Handle);
                if(actual.Diff(pair.Value)>2)refused.Add(w);
                else plan.Next.First(z=>z.Key==w.Key).Frame=actual;
            }
            if(refused.Count>0){
                // A client declined. Don't retry a refused edge on every tick.
                foreach(var w in plan.Targets.Keys.Where(w=>!manual.Contains(w.Key)&&Native.Same(w)&&
                    !Native.IsIconic(w.Handle)&&!Native.IsZoomed(w.Handle)&&!Native.Cloaked(w.Handle)))
                    Native.Slide(w.Handle,Native.FrameFor(w.Handle,w.Rect));
                backoff[plan.Device]=long.MaxValue;
                s.Store.Log("应用未接受临时补位，已退回原边界 "+string.Join("、",refused.Select(w=>w.Exe)));
            }else{
                Commit(plan);Completed++;
            }
        }catch(Exception e){s.Store.Log("临时补位核对 "+e.Message);}
        finally{if(motion==result)Release();}
    }
    void Interrupt(){
        if(!Moving)return;
        motion.Stop();
        // A reversal starts from the actual intermediate edge, never from an
        // assumed endpoint. A newly minimized window must stay minimized.
        try{
            foreach(var p in plan.Targets){
                var w=p.Key;
                var z=plan.Next.First(item=>item.Key==w.Key);
                if(!Native.Same(w)||Native.IsIconic(w.Handle)||Native.IsZoomed(w.Handle))continue;
                z.Frame=Native.Read(w.Handle);
            }
            Commit(plan);retry.Add(plan.Device);
        }finally{Release();}
    }
    void Release(){
        motion=null;plan=null;memory.IgnoreAutomatic(new Live[0]);s.Controller.ResetAfterReflow();
        try{s.EndLoan();}catch(Exception e){s.Store.Log("记录临时补位 "+e.Message);}
        var action=afterMotion;afterMotion=null;
        if(!disposed&&action!=null)Dispatcher.CurrentDispatcher.BeginInvoke(new Action(()=>{if(!disposed)action();}));
        Schedule(60);
    }
    public void Dispose(){
        disposed=true;timer.Stop();
        if(Moving)Interrupt();
    }
}
}
