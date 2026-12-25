using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Forma {
public sealed class Session {
    public readonly Store Store;
    public Data Data=>Store.Current;
    public List<Display> Monitors;
    public List<Live> Catalog=new List<Live>();
    public int OnlyPid;
    readonly bool realDesktopIds;
    public string Message="";
    internal readonly FocusController Controller;
    public IFocusPolicy Focus=>Controller.Policy;
    public bool Acting {get;private set;}
    public Session(Store store,int pid=0,bool testDesktopIds=false){
        realDesktopIds=pid==0||testDesktopIds;Store=store;OnlyPid=pid;Scan();Controller=new FocusController(this);
        Data.Use(DetectedSpace());
        if(Data.Active.Screens.Count==0)Data.Active.Screens=Monitors.Select(d=>d.Copy()).ToList();
        if(Data.Pending!=null)Message="上次布局没有完成。可在恢复菜单恢复中断前的状态。";
        if(!string.IsNullOrEmpty(Store.Warning))Message=Store.Warning;
    }
    public void Scan(){
        Monitors=Native.Displays();Catalog=Native.List(Monitors,OnlyPid);
        if(Monitors.Count==0)throw new InvalidOperationException("未找到可用显示器。");
    }
    public string DetectedSpace(){
        if(!realDesktopIds)return "fixtures";
        string key=Desktops.CurrentId();
        if(key=="")key=Desktops.Vote(Catalog);
        if(key=="")key=Catalog.Count==0?"empty":"local";
        return key;
    }
    public bool SwitchSpace(){
        if(!Data.Use(DetectedSpace()))return false;
        if(Data.Active.Screens.Count==0)Data.Active.Screens=Monitors.Select(d=>d.Copy()).ToList();
        return true;
    }
    public bool CorrectSpace=>!realDesktopIds||DetectedSpace()==Data.Space;
    public Live Get(string key)=>Catalog.FirstOrDefault(l=>l.Key==key);
    public string CurrentKey()=>Catalog.FirstOrDefault(l=>l.Handle==Native.GetForegroundWindow())?.Key;
    public Profile Defaults(Live l)=>Data.Profiles.TryGetValue(l.Exe,out var p)?p.Copy():Profile.For(l.Exe,l.Title);
    public Item Add(Layout layout,Live l){
        var item=layout.Find(l.Key);
        if(item!=null)return item;
        item=Item.From(l,layout.Screen(l.Device),Defaults(l));
        WindowUse.Describe(this,item,l);
        if(item.Weight==8&&layout.On(layout.Screen(l.Device)).Any(x=>x.Weight==8))item.Weight=2;
        layout.Items.Add(item);
        return item;
    }
    public Layout Start(bool developer){
        var fresh=new Layout{Screens=Monitors.Select(d=>d.Copy()).ToList(),Dense=Data.Active.Dense,Margin=Data.Active.Margin,Gap=Data.Active.Gap};
        foreach(var mon in Monitors){
            var eligible=Catalog.Where(l=>l.Device==mon.Id&&!l.Minimized&&QuickLayout.Protected(this,l)==null&&(!developer||l.Resize));
            if(developer)eligible=eligible.Where(l=>{
                var e=l.Exe.ToLowerInvariant();
                return e=="code"||e=="cursor"||e=="windsurf"||e=="codex"||e=="chatgpt"||e.Contains("folio")||
                new[]{"qsim","mux","terminal"}.Contains(WindowUse.Resolve(this,l).Id)||mon.Tall&&l.Front&&(e=="chrome"||e=="msedge");
            });
            var subset=eligible.OrderBy(l=>l.Rect.Cy/100).ThenBy(l=>l.Rect.Cx).ToList();
            if(subset.Count==0)continue;
            foreach(var live in subset){
                var item=Add(fresh,live);Native.Measure(live,item,mon);
                if(!developer)continue;
                var e=live.Exe.ToLowerInvariant();
                if(e=="code"||e=="cursor"||e=="windsurf"){
                    int n=subset.Where(x=>x.Exe==live.Exe).ToList().IndexOf(live);
                    item.Weight=n>=3?1:2;item.Size.Wide=n==2;
                }else if(item.Purpose.Id=="mux")item.Weight=1;
            }
            var focus=developer?subset.FirstOrDefault(w=>new[]{"chatgpt","codex","code","cursor"}.Contains(w.Exe.ToLowerInvariant())):subset.OrderByDescending(w=>w.Rect.Area).First();
            QuickLayout.Promote(fresh,mon,focus?.Key);
        }
        return fresh;
    }
    public Layout Current(bool sync=true){
        var l=Data.Active.Copy();
        l.Remap(Monitors);
        foreach(var i in l.Items.ToList()){
            var live=Get(i.Key);
            if(live==null){l.Items.Remove(i);continue;}
            i.Bind(live);
            WindowUse.Describe(this,i,live);
            if(!sync)continue;
            var focused=Data.Zooms.FirstOrDefault(z=>z.Before.Key==i.Key);
            if(focused!=null){
                // The user may have resized this window since the last full layout.
                var before=focused.Before;
                if(l.Screens.Any(d=>d.Id==before.Device)){
                    if(before.Rect.Diff(i.Rect)>3)i.Manual=true;
                    i.Waiting=false;i.Rect=before.Rect;i.Device=before.Device;
                }
                continue;
            }
            if(live.Minimized){if(!i.Required)i.Waiting=true;continue;}
            if(i.Rect.Diff(live.Rect)>3)i.Manual=true;
            i.Waiting=false;i.Device=live.Device;i.Rect=live.Rect;
        }
        l.Normalize();
        return l;
    }
    public static List<Live> Matches(Item i,IEnumerable<Live> source){
        var set=source.Where(l=>l.Exe.Equals(i.Exe,StringComparison.OrdinalIgnoreCase)).ToList();
        var exact=set.FirstOrDefault(l=>l.Key==i.Key);
        if(exact!=null)return new List<Live>{exact};
        var matched=set.Where(l=>!string.IsNullOrWhiteSpace(i.Pattern)&&l.Title.IndexOf(i.Pattern,StringComparison.OrdinalIgnoreCase)>=0).ToList();
        if(!string.IsNullOrWhiteSpace(i.Pattern))return matched;
        var names=set.Where(l=>l.Fingerprint==i.Fingerprint).ToList();
        return names.Count>0?names:set;
    }
    public Layout Scene(Layout saved,Func<Item,List<Live>,Live> resolve,out int missing){
        var scene=saved.Copy();scene.Remap(Monitors);missing=0;
        var used=new HashSet<string>();
        var orig=scene.Items.ToList();
        foreach(var i in orig.OrderByDescending(i=>Get(i.Key)!=null).ThenByDescending(i=>!string.IsNullOrWhiteSpace(i.Pattern))){
            var candidates=Matches(i,Catalog.Where(l=>!used.Contains(l.Key)));
            var hit=candidates.FirstOrDefault();
            if(hit!=null&&hit.Key!=i.Key){
                bool unambiguous=candidates.Count==1&&(!string.IsNullOrWhiteSpace(i.Pattern)||hit.Fingerprint==i.Fingerprint||orig.Count(x=>x.Exe==i.Exe)==1);
                if(!unambiguous)hit=resolve?.Invoke(i,candidates);
            }
            if(hit==null){scene.Items.Remove(i);missing++;continue;}
            i.Bind(hit);WindowUse.Describe(this,i,hit);Native.Measure(hit,i,scene.Screen(i.Device));used.Add(hit.Key);
        }
        return scene;
    }
    public bool TryReturn(Layout draft,Live l){
        if(draft.Find(l.Key)!=null)return false;
        var old=Data.Active.Items.Where(i=>i.Exe==l.Exe&&Get(i.Key)==null&&i.Device==l.Device&&
            (i.Fingerprint==l.Fingerprint||!string.IsNullOrWhiteSpace(i.Pattern)&&l.Title.IndexOf(i.Pattern,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
        if(old.Count==1){
            var copy=old[0].Copy();copy.Bind(l);WindowUse.Describe(this,copy,l);copy.Waiting=false;
            draft.Items.Add(copy);
            if(Packing.Check(draft,draft.Screen(copy.Device))==null)return true;
            draft.Items.Remove(copy);
            if(copy.Pin)return false;
        }
        var item=Add(draft,l);
        if(Packing.FitSingle(draft,item,draft.Screen(item.Device)))return true;
        draft.Items.Remove(item);return false;
    }
    public List<Item> ToMinimize(Layout l)=>l.Items.Where(i=>i.Waiting&&Get(i.Key)?.Minimized==false).ToList();
    Snapshot Before(IEnumerable<Live> live,string note)=>new Snapshot{
        Note=note,Layout=Current(),Locations=live.Select(Native.Capture).ToList(),
        Places=Data.Page.Places.ToList(),SkipWindows=Data.Page.SkipWindows.ToList()
    };
    void RestorePreferences(Snapshot saved){
        if(saved.Places!=null)Data.Page.Places=saved.Places.ToList();
        if(saved.SkipWindows!=null)Data.Page.SkipWindows=saved.SkipWindows.ToList();
    }
    void Push(Snapshot s){
        Data.History.Add(s);
        while(Data.History.Count>20)Data.History.RemoveAt(0);
    }
    List<string> PutBack(Snapshot snap,out int missing){
        var failed=new List<string>();missing=0;
        if(snap==null)return failed;
        var different=Layout.Topology(snap.Layout.Screens)!=Layout.Topology(Monitors);
        foreach(var p in snap.Locations){
            var live=Get(p.Key);
            if(live==null){missing++;continue;}
            var saved=p;
            if(different){
                var old=snap.Layout.Screen(p.Device);
                var d=Monitors.FirstOrDefault(x=>x.Id==p.Device)??Monitors.First(x=>x.Primary);
                saved=new Placement{State=p.State,Flags=p.Flags,Key=p.Key,Device=d.Id,Rect=p.Rect.Map(old.Work,d.Work),Normal=p.Normal.Map(old.Work,d.Work)};
            }
            if(!Native.Restore(live,saved))failed.Add(live.Exe);
        }
        return failed;
    }
    // Temporary edge loans do not replace the user's layout, train size memory
    // or consume an undo slot. Keep a recovery snapshot only while frames are moving.
    internal void BeginLoan(IEnumerable<Live> affected){
        if(Acting||Data.Pending!=null)throw new InvalidOperationException("布局正在调整。");
        var prior=Before(affected,"临时补位前");
        Acting=true;Data.Pending=prior;
        try{Store.Save();}catch{Acting=false;Data.Pending=null;throw;}
    }
    internal void EndLoan(){
        Data.Pending=null;Acting=false;Store.Save();
    }
    public string Apply(Layout draft,bool consent=false,bool raise=true,string note="应用布局",ISet<string> only=null,ISet<string> skipped=null,bool quick=false){
        if(Acting)return "正在处理上次操作。";
        if(Data.Zooms.Count!=0)return "请先收回临时放大的窗口，再应用布局。";
        if(Data.Pending!=null)return "请先从恢复菜单处理上次中断的操作。";
        var layout=draft.Copy();
        string Validate(){
            if(only==null)return Packing.Check(layout);
            var check=layout.Copy();check.Items.RemoveAll(i=>!only.Contains(i.Key));
            return Packing.Check(check);
        }
        var issue=Validate();
        if(issue!=null)return issue;
        if(layout.Items.Count==0&&Data.Active.Items.Count==0&&layout.Blanks.Count==0)return "先勾选要管理的窗口。";
        Scan();
        if(!CorrectSpace)return "虚拟桌面发生变化。请重新打开本桌面的面板。";
        if(Layout.Topology(layout.Screens)!=Layout.Topology(Monitors))return "显示器或工作区已变化。请刷新后重新预览。";
        var moves=new Dictionary<Live,Box>();var down=new List<Live>();var participants=new List<Live>();
        foreach(var i in layout.Items){
            if(only!=null&&!only.Contains(i.Key))continue;
            var l=Get(i.Key);
            if(l==null)return i.Exe+" 已关闭。请刷新窗口。";
            if(!Native.Ready(l))return l.Exe+" 无响应、存在对话框或权限不同，请暂时取消勾选。";
            participants.Add(l);i.Bind(l);
            if(i.Waiting){if(!l.Minimized)down.Add(l);continue;}
            if(!l.Minimized&&l.Rect.Equals(i.Rect))continue;
            moves.Add(l,i.Rect);
        }
        if(!consent&&down.Count!=0)return "请确认哪些窗口可以收起。";
        var before=Before(participants,note);
        var touched=new HashSet<string>(moves.Keys.Concat(down).Select(l=>l.Key));
        Acting=true;
        var oldOriginal=Data.Original;
        try{
            Data.Pending=before;Store.Save();
            var inputAt=Native.LastActivityTime();
            Native.Move(moves);
            if(quick&&moves.Count>0){
                // A browser may reapply its previous frame after processing WM_SIZE.
                // Recheck just this batch once, without a resident snap-back loop.
                Thread.Sleep(85);
                var drift=moves.Where(pair=>Native.Read(pair.Key.Handle).Diff(pair.Value)>2).ToDictionary(p=>p.Key,p=>p.Value);
                if(drift.Count>0&&CorrectSpace&&(OnlyPid>0||Native.LastActivityTime()==inputAt&&Native.InputFree())&&
                    drift.Keys.All(l=>Native.Same(l)&&!Native.IsIconic(l.Handle)&&!Native.IsZoomed(l.Handle))){
                    Native.Move(drift);Thread.Sleep(85);
                }
            }
            foreach(var w in down)Native.Minimize(w);
            // Read back all participants, including clients that enforce a different minimum.
            foreach(var l in participants){
                var i=layout.Find(l.Key);
                if(!Native.Same(l)||i.Waiting!=Native.IsIconic(l.Handle))throw new InvalidOperationException(l.Exe+" 在排版过程中状态改变。");
                if(!i.Waiting){
                    var actual=Native.Read(l.Handle);
                    if(actual.Diff(i.Rect)>2)throw new InvalidOperationException(l.Exe+" 的实际尺寸与预览不一致。");
                    i.Rect=actual;
                }
            }
            string error=Validate();
            if(error!=null)throw new InvalidOperationException(error);
            if(Data.Original==null)Data.Original=new Snapshot{Note="首次整理前",Layout=before.Layout.Copy(),Locations=before.Locations.ToList(),
                Places=before.Places,SkipWindows=before.SkipWindows};
            else foreach(var pos in before.Locations)if(!Data.Original.Locations.Any(p=>p.Key==pos.Key))Data.Original.Locations.Add(pos);
            Push(before);
            var excl=Data.Page.SkipWindows;
            if(skipped!=null){
                excl.RemoveAll(k=>only.Contains(k)||Get(k)==null);
                foreach(var key in skipped)if(!excl.Contains(key))excl.Add(key);
            }else if(only==null){
                foreach(var old in before.Layout.Items.Where(i=>layout.Find(i.Key)==null))
                    if(!excl.Contains(old.Key))excl.Add(old.Key);
                excl.RemoveAll(k=>layout.Find(k)!=null||Get(k)==null);
            }
            if(quick)layout.QuickStamp=QuickLayout.Signature(layout,only);
            Data.Active=layout;
            WindowMemory.CaptureApplied(this,layout,only);
            Data.Pending=null;Store.Save();
            if(raise)foreach(var l in participants.Where(w=>!layout.Find(w.Key).Waiting).Reverse())Native.Raise(l);
            return null;
        }catch(Exception e){
            Store.Log("应用失败 "+e.Message);
            var rollback=new Snapshot{Layout=before.Layout,Locations=before.Locations.Where(p=>touched.Contains(p.Key)).ToList()};
            var failed=PutBack(rollback,out int gone);
            RestorePreferences(before);Data.Active=before.Layout;Data.History.Remove(before);Data.Original=oldOriginal;
            Data.Pending=failed.Count==0?null:before;
            try{Store.Save();}catch{}
            return e.Message+(failed.Count==0?" 已撤回本次移动。":" 未恢复 "+string.Join("、",failed)+"，请使用恢复菜单重试。")+(gone==0?"":" 有窗口已关闭。");
        }finally{Acting=false;Scan();}
    }
    public string Restore(Snapshot saved,bool pop=false){
        if(saved==null)return "还没有对应的快照。";
        if(Data.Zooms.Count!=0)return "请先收回临时放大。";
        if(Data.Pending!=null&&saved!=Data.Pending)return "请先恢复上次中断的操作。";
        Scan();
        if(!CorrectSpace)return "当前虚拟桌面已变化，未执行恢复。";
        var backup=Before(saved.Locations.Select(x=>Get(x.Key)).Where(x=>x!=null),"恢复前");
        Acting=true;
        try{
            Data.Pending=saved;Store.Save();
            var failed=PutBack(saved,out int gone);
            if(failed.Count>0)return "未能恢复 "+string.Join("、",failed)+"。处理后可在恢复菜单重试。";
            if(pop)Data.History.Remove(saved);else Push(backup);
            Data.Pending=null;Data.Active=saved.Layout.Copy();Data.Active.Remap(Monitors);
            Scan();Data.Active=Current();RestorePreferences(saved);Store.Save();
            Message=gone>0?"已恢复，跳过 "+gone+" 个已关闭的窗口。":"已恢复原位置和窗口状态。";
            return null;
        }finally{Acting=false;}
    }
    public string Undo()=>Restore(Data.History.LastOrDefault(),true);
    public string SwapHot(string key){
        Scan();var l=Current();var i=l.Find(key);
        if(i==null)return "该窗口未加入布局。请在面板里勾选后应用。";
        var main=l.Items.FirstOrDefault(x=>x.Device==i.Device&&x.Weight==8&&!x.Waiting);
        if(main==null)return "本屏还没有主力窗口，请在面板中设置。";
        if(main==i)return "已经在主位。";
        var reason=Packing.Exchange(l,i,main);
        if(reason!=null)return reason;
        return Apply(l,false,true,"与主位交换",new HashSet<string>{key,main.Key});
    }
    public string Zoom(string key,bool activate=true)=>Controller.Manual(key,activate);
    public string Hold(ZoomState state,bool keep){
        if(!Data.Zooms.Contains(state)||Controller.Returning(state))return "这个窗口正在收回。";
        var l=Get(state.Before.Key);
        if(l==null||!Native.Raise(l,keep||state.WasTop))return "该窗口不能保持置顶。";
        state.Hold=keep;Store.Save();return null;
    }
    public string Unzoom(ZoomState z)=>Controller.Restore(z,true);
    public string UnzoomAll(bool immediate=false){
        Scan();string issue=null;
        foreach(var z in Data.Zooms.ToList())issue=Controller.Restore(z,true,immediate)??issue;
        return issue;
    }
}
}
