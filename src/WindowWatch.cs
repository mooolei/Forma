using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
namespace Forma {
internal static partial class Native {
    public static uint IdleMilliseconds()=>unchecked((uint)Environment.TickCount-LastActivityTime());
    public static bool InputFree()=>!Chord()&&!PointerDown()&&IdleForLayout();
}
// Watch ordinary windows on the current desktop only. A switch takes a fresh baseline.
internal sealed class WindowWatch:IDisposable {
    readonly Session s;
    AssistSettings pref=>s.Data.Smart;
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly Dictionary<string,long> fit=new Dictionary<string,long>();
    readonly Dictionary<IntPtr,long> remember=new Dictionary<IntPtr,long>();
    sealed class ResizeGesture {public string Key,Context;public Box Frame;}
    readonly Dictionary<IntPtr,ResizeGesture> gestures=new Dictionary<IntPtr,ResizeGesture>();
    readonly Dictionary<IntPtr,long> touched=new Dictionary<IntPtr,long>();
    readonly HashSet<string> seen=new HashSet<string>();
    long inspectAt,lastScan,errorPause;
    IntPtr sampled;
    Box baseline;
    long stableSince;
    bool moved,baselinePending,started;
    public WindowWatch(Session owner){s=owner;}
    public void Start(){
        started=true;Reset();
        s.Controller.ArrivalInput=Interacted;
    }
    public void Reset(bool switchPage=false){
        fit.Clear();remember.Clear();gestures.Clear();touched.Clear();sampled=IntPtr.Zero;
        baselinePending=switchPage;seen.Clear();
        if(!switchPage){
            s.Scan();
            seen.UnionWith(s.Catalog.Select(w=>w.Key));
        }
        lastScan=watch.ElapsedMilliseconds;inspectAt=lastScan+(switchPage?450:4800);
    }
    void Interacted(IntPtr h,Interaction signal){
        if(!started||pref.Paused||h==IntPtr.Zero)return;
        touched[h]=watch.ElapsedMilliseconds+8000;
        if(fit.Count==0)return;
        var w=s.Catalog.FirstOrDefault(x=>x.Handle==h);
        if(w!=null)fit.Remove(w.Key);
    }
    internal void IgnoreAutomatic(IEnumerable<Live> moved){
        sampled=IntPtr.Zero;this.moved=false;
        foreach(var w in moved){
            fit.Remove(w.Key);remember.Remove(w.Handle);gestures.Remove(w.Handle);
            seen.Add(w.Key);
        }
    }
    public bool Touched(IntPtr h)=>touched.TryGetValue(h,out long until)&&watch.ElapsedMilliseconds<=until;
    public void Hint(IntPtr h,uint id){
        if(!started||pref.Paused)return;
        long now=watch.ElapsedMilliseconds;
        if(id==0xA||id==0xB){
            Interacted(h,Interaction.Cancel);
            if(id==0xA&&pref.PlaceNew){
                gestures.Remove(h);remember.Remove(h);
                var w=s.Catalog.FirstOrDefault(x=>x.Handle==h);
                if(w!=null&&w.Resize&&!s.Controller.Moving&&!s.Data.Zooms.Any(z=>z.Before.Key==w.Key)&&
                    !Native.IsZoomed(h)&&!Native.IsIconic(h)&&!s.Data.Page.SkipWindows.Contains(w.Key)){
                    gestures[h]=new ResizeGesture{Key=w.Key,Context=WindowUse.Context(new Live{Title=Native.TitleOf(h),Exe=w.Exe,Class=w.Class}),Frame=Native.Read(h)};
                }
            }
            if(id==0xB&&pref.PlaceNew)remember[h]=now+520;
        }
        if(id==0x8000||id==0x8002||id==0x8001||id==0xB||id==0x17)inspectAt=Math.Min(inspectAt,now+230);
    }
    public void Tick(){
        if(!started||pref.Paused||s.Acting||s.Data.Pending!=null||s.Controller.Settling)return;
        long now=watch.ElapsedMilliseconds;
        if(now<errorPause)return;
        try{
            if(!s.CorrectSpace)return;
            foreach(var h in touched.Where(p=>p.Value<now).Select(p=>p.Key).ToList())touched.Remove(h);
            foreach(var p in fit.Where(p=>now-p.Value>9000).ToList())fit.Remove(p.Key);
            if(now>=inspectAt&&now-lastScan>=390){
                s.Scan();if(!s.CorrectSpace)return;
                lastScan=now;inspectAt=now+5300;
                foreach(var w in s.Catalog){
                    if(!seen.Add(w.Key)||baselinePending||!pref.PlaceNew||!LocalWindows.Familiar(w.Exe)||w.Top||
                        w.Maximized||w.Minimized||Touched(w.Handle)||Native.IsTemporary(w.Handle))continue;
                    if(s.Data.Page.Places.Any(p=>p.Exe==w.Exe&&p.Class==w.Class))fit[w.Key]=now;
                }
                baselinePending=false;
                if(seen.Count>1800)seen.IntersectWith(s.Catalog.Select(w=>w.Key));
            }
            if(!pref.PlaceNew||s.Controller.Moving)return;
            if(s.OnlyPid==0)ObserveSnap(now);
            if(remember.Count>0&&remember.Any(p=>p.Value<=now))SaveManual(now);
            if(fit.Count==0||s.Data.Zooms.Count!=0)return;
            if(pref.Reflow&&s.Data.Page.Loans.Count!=0)return;
            if(s.OnlyPid==0&&(!Native.InputFree()||Native.IdleMilliseconds()<850))return;
            string key=fit.FirstOrDefault(p=>now-p.Value>=850).Key;
            if(key==null)return;
            fit.Remove(key);s.Scan();var live=s.Get(key);
            if(!s.CorrectSpace||live==null||Touched(live.Handle)||!Native.Ready(live)||Native.IsFull(live.Handle)||Native.IsTemporary(live.Handle))return;
            var draft=WindowMemory.Placement(s,live,out bool learned);
            if(!learned||draft==null||!Native.Same(live)||Native.Read(live.Handle).Diff(live.Rect)>3)return;
            var issue=s.Apply(draft,false,false,"恢复新窗位置",new HashSet<string>{key});
            if(issue!=null)s.Store.Log("沿用位置跳过 "+live.Exe+" "+issue);
        }catch(Exception e){errorPause=now+4500;s.Store.Log("位置记忆暂缓 "+e.Message);}
    }
    // Keyboard snapping sometimes has no MOVESIZEEND. Observe only the foreground frame
    // and wait for it to settle. Exclude every frame of a temporary focus animation.
    void ObserveSnap(long now){
        var h=Native.GetForegroundWindow();
        var w=s.Catalog.FirstOrDefault(x=>x.Handle==h);
        if(w==null||fit.ContainsKey(w.Key)||s.Controller.Moving||
            !WindowMemory.Available(s.Data.Page,w,pref)||Native.IsIconic(h)||Native.IsZoomed(h)){
            sampled=IntPtr.Zero;moved=false;return;
        }
        var actual=Native.Read(h);
        if(h!=sampled){baseline=actual;sampled=h;moved=false;return;}
        if(baseline.Diff(actual)>4){moved=true;stableSince=now;baseline=actual;return;}
        if(moved&&now-stableSince>=620&&Native.InputFree()){
            moved=false;remember[h]=now+140;
        }
    }
    void SaveManual(long now){
        s.Scan();if(!s.CorrectSpace)return;
        bool save=false;
        foreach(var p in remember.Where(p=>p.Value<=now).ToList()){
            remember.Remove(p.Key);
            var w=s.Catalog.FirstOrDefault(x=>x.Handle==p.Key);
            gestures.TryGetValue(p.Key,out var gesture);gestures.Remove(p.Key);
            if(w==null||!Native.Same(w))continue;
            if(gesture!=null&&gesture.Key==w.Key&&gesture.Context==WindowUse.Context(w)&&
                (Math.Abs(gesture.Frame.W-w.Rect.W)>=16||Math.Abs(gesture.Frame.H-w.Rect.H)>=16))
                save|=WindowUse.Learn(s,w);
            if(!WindowMemory.Available(s.Data.Page,w,pref))continue;
            var item=s.Data.Active.Find(w.Key);
            int weight=item?.Weight??s.Defaults(w).Weight;
            save|=WindowMemory.Remember(s,w,w.Rect,weight);
        }
        if(save)s.Store.Save();
    }

    public void Dispose(){started=false;s.Controller.ArrivalInput=null;}
}
}
