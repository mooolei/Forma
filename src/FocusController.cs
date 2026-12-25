using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
namespace Forma {
// All state changes (including callbacks after a move) are serialized on the UI thread.
// A frame worker owns one HWND only. No per-frame enumeration, input query, or disk write.
internal sealed class FocusController : IDisposable {
    readonly Session s;
    Data data=>s.Data;
    readonly Stopwatch clock=Stopwatch.StartNew();
    DateTime now=>new DateTime(2001,1,1)+clock.Elapsed;
    readonly Dictionary<string,Motion> jobs=new Dictionary<string,Motion>();
    readonly Dictionary<string,DateTime> away=new Dictionary<string,DateTime>();
    readonly HashSet<string> returning=new HashSet<string>();
    readonly HashSet<string> reversible=new HashSet<string>();
    readonly HashSet<string> slow=new HashSet<string>();
    internal MotionResult LastMotion {get;private set;}
    public readonly IntentPolicy Policy;
    Dispatcher dispatcher;
    DispatcherTimer timer;
    Func<bool> suspended;
    Action refresh;
    Action<string> inform;
    Activity input;
    DateTime checkAt,retryAt,requestedAt,settleAt;
    Live hintWindow;
    string lastTitle,purpose,seenKey,seenUse,clickKey;
    DateTime clickAt;
    long hintRevision;
    DateTime nextTitleRead;
    string CurrentUse(string key,Interaction signal,DateTime time){
        var w=key==null?null:s.Get(key);
        if(w==null){hintWindow=null;return null;}
        bool changed=w!=hintWindow;
        if((changed||time>=nextTitleRead||signal==Interaction.Click)&&w.Handle!=IntPtr.Zero&&WindowUse.Browser(w.Exe)){
            string title=Native.TitleOf(w.Handle);
            if(!string.IsNullOrWhiteSpace(title)&&title!=w.Title){
                w.Title=title;w.Fingerprint=Live.Hash(title);
            }
            nextTitleRead=time.AddMilliseconds(signal==Interaction.Click?155:390);
        }
        if(changed||lastTitle!=w.Title||hintRevision!=WindowUse.Revision){
            hintWindow=w;lastTitle=w.Title;hintRevision=WindowUse.Revision;
            purpose=WindowUse.Resolve(s,w).Id;
        }
        return purpose;
    }
    public bool Settling=>settleAt!=default;
    string requested;
    bool disposed;
    internal Action<IntPtr,Interaction> ArrivalInput;
    bool WatchArrivals=>ArrivalInput!=null&&data.Smart.PlaceNew;
    bool NeedInput=>!data.Smart.Paused&&(data.Focus.Enabled||WatchArrivals);
    public bool MouseReady=>input?.MouseRegistered==true;
    public bool Moving=>jobs.Count!=0;
    public bool Returning(ZoomState z)=>returning.Contains(z.Before.Key);
    public FocusController(Session owner){
        s=owner;Policy=new IntentPolicy(()=>data.Focus);
    }
    public void Connect(IntPtr target,Func<bool> busy,Action update,Action<string> error){
        dispatcher=Dispatcher.CurrentDispatcher;
        suspended=busy;refresh=update;inform=error;
        if(target==IntPtr.Zero)return;
        input=new Activity(target,NeedInput);
        timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(36)};
        timer.Tick+=(o,e)=>Tick();
        timer.Start();
    }
    public void Mouse(IntPtr packet){if(!disposed&&NeedInput)input?.Feed(packet,clock.ElapsedMilliseconds);}
    void Tick(){
        if(disposed||s.Acting||now<retryAt)return;
        try{
            if(Settling){
                if(now<settleAt||!s.CorrectSpace)return;
                s.Scan();
                if(!s.CorrectSpace)return;
                ResumePage();settleAt=default;
            }
            if(now>=checkAt){
                checkAt=now.AddMilliseconds(410);
                Prune();
            }
            if(!NeedInput&&data.Zooms.Count==0)return;
            if(suspended()||data.Pending!=null){
                input.Reset();requested=null;return;
            }
            IntPtr h=Native.GetForegroundWindow();
            var live=s.Catalog.FirstOrDefault(x=>x.Handle==h);
            if(h==IntPtr.Zero||Native.OurWindow(h)||Native.IsTemporary(h)){
                input.Reset();requested=null;
                if(h!=IntPtr.Zero&&Native.IsDesktopSurface(h))Step(null,Interaction.Quiet,now);
                return;
            }
            string key=live?.Key;
            // A foreground window can receive a click before the first window enumeration.
            // Keep the activity sample long enough to protect it, even if zoom is disabled.
            var signal=input.Poll(h,clock.ElapsedMilliseconds,out int pulses);
            Notice(h,signal);
            if(data.Zooms.Count==0&&(!data.Focus.Enabled||key==null||!LocalWindows.AllowedForFocus(s,key))){
                Policy.Reset();requested=null;
                return;
            }
            if(signal==Interaction.Blocked){
                Policy.Evaluate(key,signal,now);requested=null;return;
            }
            Step(key,signal,now,pulses);
        }catch(Exception ex){
            retryAt=now.AddSeconds(4);Policy.Reset();requested=null;
            s.Store.Log("聚焦已暂缓 "+ex.Message);
        }
    }
    internal void Notice(IntPtr h,Interaction signal){
        if(!data.Smart.Paused&&WatchArrivals&&(signal==Interaction.Click||signal==Interaction.Editing||signal==Interaction.Reading))
            ArrivalInput(h,signal);
    }
    // Tests exercise this same state machine with synthetic activity and real, isolated windows.
    internal void Step(string key,Interaction signal,DateTime time,int repeats=1){
        if(disposed||data.Pending!=null||s.Acting)return;
        if(requested!=key||signal==Interaction.Blocked)requested=null;
        if(signal==Interaction.Blocked){Policy.Evaluate(key,signal,time);return;}
        string use=CurrentUse(key,signal,time);
        if(signal==Interaction.Click){clickKey=key;clickAt=time;}
        // Switching tabs leaves the same foreground HWND. Reset the previous tab's intent,
        // carrying only a just-completed tab click across a delayed browser title update.
        if(seenKey==key&&seenUse!=use){
            Policy.Reset();requested=null;
            if(use=="qsim"&&clickKey==key&&signal==Interaction.Quiet&&(time-clickAt).TotalMilliseconds<380)
                signal=Interaction.Click;
        }
        if(seenKey!=key&&signal!=Interaction.Click)clickKey=null;
        seenKey=key;seenUse=use;
        foreach(var z in data.Zooms.Where(z=>z.Automatic&&!z.Hold).ToList()){
            string id=z.Before.Key;
            if(!data.Focus.Enabled||data.Smart.Paused){
                if(!returning.Contains(id)&&(!away.TryGetValue(id,out var retry)||time>=retry)){
                    if(Restore(z,true)!=null)away[id]=time.AddSeconds(3);
                }
                continue;
            }
            if(id==key){
                if(use=="mux"||z.Purpose=="qsim"&&use!=null&&use!="qsim"){
                    if(!returning.Contains(id)&&SafeMoment(id)&&(!away.TryGetValue(id,out var again)||time>=again)){
                        if(Restore(z,false)!=null)away[id]=time.AddSeconds(2);
                        reversible.Remove(id);
                    }
                    continue;
                }
                away.Remove(id);
                if(reversible.Contains(id)&&SafeMoment(id))Begin(z,s.Get(id),false);
                continue;
            }
            if(returning.Contains(id))continue;
            if(!away.TryGetValue(id,out var left)){away[id]=time;continue;}
            if((time-left).TotalMilliseconds<data.Focus.Delay||!SafeMoment(null))continue;
            var err=Restore(z,false);
            if(err!=null)away[id]=time.AddSeconds(2);
        }
        if(key==null||use=="mux"){Policy.Reset();requested=null;return;}
        for(int i=0;i<Math.Min(4,repeats);i++){
            if(Policy.Evaluate(key,signal,time,use=="qsim")==FocusRequest.Expand&&use!="mux"){
                requested=key;requestedAt=time;
            }
        }
        if(requested==null)return;
        if((time-requestedAt).TotalMilliseconds>1400||!LocalWindows.AllowedForFocus(s,key)||
           data.Zooms.Any(z=>z.Before.Key==key)){requested=null;return;}
        if(!SafeMoment(key))return;
        requested=null;
        Expand(key,true,false,false);
    }
    bool SafeMoment(string key){
        if(s.OnlyPid>0)return true;
        return !Native.Chord()&&Native.IdleForLayout()&&(key==null||s.Get(key)?.Handle==Native.GetForegroundWindow());
    }
    void Silence(string key){
        if(requested==key)requested=null;
        Policy.Evaluate(key,Interaction.Cancel,now);
    }
    public void Manipulated(IntPtr h){
        var l=s.Catalog.FirstOrDefault(w=>w.Handle==h);
        if(l==null)return;
        var state=data.Zooms.FirstOrDefault(z=>z.Before.Key==l.Key);
        Silence(l.Key);
        if(state==null)return;
        Stop(l.Key);
        if(state.Hold&&!state.WasTop&&Native.Same(l))Native.Raise(l,false);
        Forget(state);
    }
    void Prune(){
        foreach(var z in data.Zooms.ToList()){
            string key=z.Before.Key;
            if(jobs.ContainsKey(key))continue;
            var live=s.Get(key);
            if(live==null){
                if(s.CorrectSpace)Forget(z);
                continue;
            }
            if(!Native.Same(live)){Forget(z);continue;}
            var h=live.Handle;
            if(Native.Cloaked(h)||!Desktops.Here(h))continue;
            if(Native.IsIconic(h)||Native.IsZoomed(h)){
                Restore(z,true,true);continue;
            }
            // Win+arrows, snapping and third-party repositioning can bypass MOVESIZESTART.
            if(Native.IsWindowVisible(h)&&Native.Read(h).Diff(z.Expanded)>5)Manipulated(h);
        }
    }
    public string Manual(string key,bool activate=true,bool hold=false){
        s.Scan();
        if(!s.CorrectSpace)return "桌面已变化，请重新选择窗口。";
        var z=data.Zooms.FirstOrDefault(q=>q.Before.Key==key);
        if(z!=null){
            if(returning.Contains(key)){
                var live=s.Get(key);
                if(live==null||!Native.Ready(live))return "当前窗口暂时不可用。";
                z.Automatic=false;
                var err=Begin(z,live,false);
                if(err!=null)return err;
                return hold?s.Hold(z,true):null;
            }
            if(hold&&!z.Hold)return s.Hold(z,true);
            return Restore(z,true);
        }
        return Expand(key,false,activate,hold);
    }
    string Expand(string key,bool automatic,bool activate,bool hold){
        if(data.Pending!=null)return "请先处理上次中断的布局。";
        if(automatic){
            s.Scan();
            if(!s.CorrectSpace||!LocalWindows.AllowedForFocus(s,key))return null;
        }
        var l=s.Get(key);
        if(l==null||l.Minimized||!l.Resize||!Native.Ready(l))return "请选一个可调整大小的普通窗口。";
        if(l.Maximized||Native.IsFull(l.Handle))return "已在最大化或全屏状态。";
        if(automatic&&(l.Top||!SafeMoment(key)))return null;
        var layout=s.Current();
        if(layout.Find(key)?.Pin==true)return "请先解除位置固定。";
        var same=data.Zooms.Where(z=>z.Before.Device==l.Device).ToList();
        var keep=same.Where(z=>z.Hold||automatic&&!z.Automatic&&!Returning(z)).ToList();
        var display=layout.Screen(l.Device);
        int size=automatic||FocusGeometry.IsSmall(l.Rect,display)?data.Focus.Size:Math.Max(76,data.Focus.Size);
        string use=layout.Find(key)?.Purpose?.Id??WindowUse.Resolve(s,l).Id;
        var area=FocusGeometry.Target(layout,display,l.Rect,key,keep.Select(z=>z.Expanded),size,automatic,use);
        if(hold&&area.Area==0&&display.Work.Contains(l.Rect)&&!keep.Any(z=>z.Expanded.Overlaps(l.Rect)))area=l.Rect;
        if(area.Area==0)return "当前位置已足够大，或受留白和监看区域限制。";
        foreach(var old in same.Except(keep).Where(z=>!Returning(z))){
            var err=Restore(old,false);
            if(err!=null)return err;
        }
        var before=Native.Capture(l);
        if(before.State!=1||before.Rect.Diff(l.Rect)>2||automatic&&!SafeMoment(key))return "窗口正在变化，请稍后再试。";
        var state=new ZoomState{Before=before,Expanded=area,WasTop=l.Top,Automatic=automatic,Purpose=use};
        data.Zooms.Add(state);
        try{s.Store.Save();}catch{data.Zooms.Remove(state);throw;}
        if(automatic&&!SafeMoment(key)){Forget(state);return null;}
        if(hold){
            var err=s.Hold(state,true);
            if(err!=null){Forget(state);return err;}
        }
        if(activate&&s.OnlyPid==0){Native.Raise(l);Native.SetForegroundWindow(l.Handle);}
        return Begin(state,l,false);
    }
    public string Restore(ZoomState z,bool manual=false,bool immediate=false){
        if(z==null||!data.Zooms.Contains(z))return null;
        string key=z.Before.Key;
        if(manual)Silence(key);
        if(returning.Contains(key)&&!immediate){
            if(manual)reversible.Remove(key);
            return null;
        }
        var l=s.Get(key);
        if(l==null||!Native.Same(l)){Forget(z);return null;}
        if(!Native.Ready(l))return l.Exe+" 暂时无法收回，可从「恢复」重试。";
        if(z.Hold){
            if(!Native.Raise(l,z.WasTop))return "无法取消置顶，请检查窗口权限。";
            z.Hold=false;
        }
        if(Native.IsIconic(l.Handle)||Native.IsZoomed(l.Handle)){
            Stop(key);
            if(!Native.ResetHiddenNormal(l,z.Before))return "暂时无法更新窗口的还原位置。";
            Forget(z);return null;
        }
        if(!s.Monitors.Any(d=>d.Id==z.Before.Device&&d.Work.Contains(z.Before.Rect))){
            Forget(z);return "工作区已变化，保留系统分配的当前位置。";
        }
        return Begin(z,l,true,immediate,!manual&&z.Automatic);
    }
    string Begin(ZoomState z,Live l,bool back,bool immediate=false,bool canReverse=false){
        string key=z.Before.Key;
        Stop(key);
        Box goal=back?z.Before.Rect:z.Expanded;
        if(!back&&z.Hold&&goal.Equals(z.Before.Rect))return null;
        if(immediate||dispatcher==null){
            if(back){
                if(!Native.Restore(l,z.Before))return l.Exe+" 未能恢复原大小。";
                Forget(z);
            }else try{Native.Move(new Dictionary<Live,Box>{{l,goal}});}
            catch(Exception e){Restore(z,true,true);return e.Message;}
            return null;
        }
        if(back)returning.Add(key);
        if(canReverse)reversible.Add(key);
        int ms=data.Focus.Animate&&Native.MotionAllowed()?data.Focus.Duration:0;
        if(ms>0){
            double portion=Native.Read(l.Handle).Diff(goal)/(double)Math.Max(1,z.Expanded.Diff(z.Before.Rect));
            ms=(int)Math.Round(ms*Math.Sqrt(Math.Min(1,Math.Max(.12,portion))));
        }
        Motion motion=null;
        motion=new Motion(l.Handle,goal,ms,dispatcher,result=>{
            if(disposed||!jobs.TryGetValue(key,out var active)||active!=motion)return;
            jobs.Remove(key);returning.Remove(key);reversible.Remove(key);
            LastMotion=result;
            if(result.Slow&&result.Reached)slow.Add(key);
            if(!data.Zooms.Contains(z))return;
            if(!Native.Same(l)){Forget(z);return;}
            if(!Desktops.Here(l.Handle)||Native.Cloaked(l.Handle))return;
            if(Native.IsIconic(l.Handle)||Native.IsZoomed(l.Handle)){Restore(z,true,true);return;}
            if(result.Reached||Native.Read(l.Handle).Diff(goal)<=2){
                if(back)Forget(z);else refresh?.Invoke();
                return;
            }
            // Do not repeatedly fight a renderer that constrains its own frame.
            s.Store.Log("聚焦定位未完成 "+l.Exe+" "+result.Summary);
            if(!back){
                Silence(key);
                var err=Restore(z,true,true);
                if(err!=null)inform?.Invoke(err);
            }else{
                z.Automatic=false;z.Expanded=Native.Read(l.Handle);
                s.Store.Save();refresh?.Invoke();inform?.Invoke("此窗口未接受原尺寸，可从「恢复」重试。");
            }
        });
        jobs[key]=motion;motion.Start(data.Focus.OutlineOnly||slow.Contains(key),s.OnlyPid>0);
        return null;
    }
    void Stop(string key){
        if(jobs.TryGetValue(key,out var moving)){moving.Stop();jobs.Remove(key);}
        returning.Remove(key);reversible.Remove(key);
    }
    void Forget(ZoomState state){
        string key=state.Before.Key;
        Stop(key);away.Remove(key);
        if(data.Zooms.Remove(state))s.Store.Save();
        refresh?.Invoke();
    }
    public void ApplySettings(){
        data.Focus.Sanitize();s.Store.Save();input?.Enable(NeedInput);
        Policy.Reset();requested=null;input?.Reset();
        foreach(var z in data.Zooms.Where(q=>q.Automatic&&!q.Hold).ToList()){
            if(!data.Focus.Enabled||!LocalWindows.AllowedForFocus(s,z.Before.Key))Restore(z,true);
        }
        refresh?.Invoke();
    }
    internal void ResetAfterReflow(){
        Policy.Reset();requested=null;seenKey=clickKey=seenUse=null;input?.Reset();
    }
    public void PanelOpened(){
        requested=null;input?.Reset();
        foreach(var z in data.Zooms.Where(q=>q.Automatic&&!q.Hold).ToList())Restore(z,true);
    }
    public void ResumePage(){
        // A desktop change or process shutdown can interrupt an async return.
        // Accept a partial frame only if it is on the original resize path.
        foreach(var z in data.Zooms.ToList()){
            var w=s.Get(z.Before.Key);
            if(w==null){data.Zooms.Remove(z);continue;}
            if(w.Minimized||w.Maximized||!Native.Same(w))continue;
            if(w.Rect.Diff(z.Expanded)<=5)continue;
            var before=z.Before.Rect;
            if(w.Rect.Diff(before)<=2&&!z.Hold){data.Zooms.Remove(z);continue;}
            bool partial=z.Expanded.Pad(2).Contains(w.Rect)&&w.Rect.Pad(2).Contains(before);
            if(partial)z.Expanded=w.Rect;
            else if(!z.Hold||z.WasTop||Native.Raise(w,false))data.Zooms.Remove(z);
        }
    }
    public void WaitForDesktop(){
        // The shell can update CurrentVirtualDesktop before its windows are uncloaked.
        // Re-read the final frames once the desktop transition has settled.
        SpaceChanged();settleAt=now.AddMilliseconds(620);
    }
    public void SpaceChanged(){
        foreach(var key in jobs.Keys.ToList())Stop(key);
        settleAt=default;away.Clear();hintWindow=null;seenKey=clickKey=seenUse=null;Policy.Reset();requested=null;input?.Reset();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;timer?.Stop();SpaceChanged();input?.Dispose();
    }
}
}
