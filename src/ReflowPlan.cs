using System;
using System.Collections.Generic;
using System.Linq;
namespace Forma {
// Only stored while one or more members are away. Home is the user's arrangement,
// Frame is the edge we last set. Context and Print are one-way local title digests.
public sealed class ReturnSlot {
    public string Key,Device,Context,Print;
    public Box Home,Frame;
    public bool Away,Closed,Frozen;
    public ReturnSlot Copy()=>(ReturnSlot)MemberwiseClone();
    internal static ReturnSlot Capture(Item i,Live w,Box frame){
        return new ReturnSlot{Key=i.Key,Device=i.Device,Home=frame,Frame=frame,
            Context=WindowUse.Context(w),Print=w.Fingerprint};
    }
}
internal sealed class ReflowPlan {
    public List<ReturnSlot> Next=new List<ReturnSlot>();
    public Dictionary<Live,Box> Targets=new Dictionary<Live,Box>();
    public Dictionary<string,Live> Rebound=new Dictionary<string,Live>();
    public HashSet<string> Returning=new HashSet<string>();
    public bool Changed,Deferred;
    public string Device;
    static string ClassFamily(string value){
        // WinForms and WPF append per-process IDs to their class names.
        var cls=value??"";
        int suffix=cls.IndexOf(".app.",StringComparison.OrdinalIgnoreCase);
        if(cls.StartsWith("WindowsForms",StringComparison.OrdinalIgnoreCase)&&suffix>0)return cls.Substring(0,suffix);
        if(cls.StartsWith("HwndWrapper[",StringComparison.OrdinalIgnoreCase))return "HwndWrapper";
        return cls;
    }
    static int Match(Item home,ReturnSlot slot,Live w){
        if(w.Minimized||w.Maximized||w.Busy||w.Top||!string.Equals(home.Exe,w.Exe,StringComparison.OrdinalIgnoreCase)||
            ClassFamily(home.Class)!=ClassFamily(w.Class)||!w.Resize&&(w.Rect.W!=slot.Home.W||w.Rect.H!=slot.Home.H))return 0;
        if(!string.IsNullOrWhiteSpace(home.Pattern))
            return (w.Title??"").IndexOf(home.Pattern,StringComparison.OrdinalIgnoreCase)>=0?4:0;
        if(!string.IsNullOrEmpty(slot.Print)&&w.Fingerprint==slot.Print)return 3;
        var ctx=WindowUse.Context(w,out var kind);
        if(ctx!=slot.Context)return 0;
        // Do not map an arbitrary new tab or an unrelated application window by process name.
        if(WindowUse.Browser(w.Exe.ToLowerInvariant()))return 2;
        return kind!="general"&&LocalWindows.Familiar(w.Exe)&&w.Device==home.Device?1:0;
    }
    // Accept only a unique best match in both directions. A newly started browser
    // often shows a blank tab first, so a later title update can still match.
    internal static Dictionary<string,Live> Replacements(Layout layout,IEnumerable<ReturnSlot> missing,
        IEnumerable<Live> fresh,Func<string,Live,bool> eligible=null){
        var result=new Dictionary<string,Live>();
        var choices=(from slot in missing
            let item=layout.Find(slot.Key)
            where item!=null
            from w in fresh
            where layout.Find(w.Key)==null&&(eligible==null||eligible(slot.Key,w))
            let rank=Match(item,slot,w)
            where rank>0&&(rank>=3||layout.Items.Count(i=>i.Exe==item.Exe&&ClassFamily(i.Class)==ClassFamily(item.Class))==1||WindowUse.Browser(item.Exe.ToLowerInvariant()))
            select new{slot.Key,Window=w,Rank=rank}).ToList();
        foreach(var c in choices){
            if(choices.Count(x=>x.Key==c.Key&&x.Rank>=c.Rank)!=1||
               choices.Count(x=>x.Window.Key==c.Window.Key&&x.Rank>=c.Rank)!=1)continue;
            result[c.Key]=c.Window;
        }
        return result;
    }
    // Solve from the same original frames each time. Restoring three windows in
    // any order therefore never accumulates rounding or replaces a manual layout.
    internal static ReflowPlan Build(Layout active,Display d,IEnumerable<ReturnSlot> slots,
        IDictionary<string,Live> live,IDictionary<string,Live> replacements,
        Action<Live,Item,Display> describe=null,bool recompute=false){
        var p=new ReflowPlan{Device=d.Id};
        var local=new Layout{Screens=new List<Display>{d},Margin=active.Margin,Gap=active.Gap,
            Blanks=active.Blanks.Where(b=>b.Device==d.Id).Select(b=>b.Copy()).ToList()};
        var source=slots.Where(z=>z.Device==d.Id).ToList();
        bool borrowing=source.Any(z=>z.Away);
        var absent=new List<Box>();
        var shown=new Dictionary<ReturnSlot,Live>();
        var drift=new Dictionary<ReturnSlot,int>();
        foreach(var old in source){
            var original=active.Find(old.Key);
            if(original==null||original.Waiting)continue;
            var z=old.Copy();p.Next.Add(z);
            live.TryGetValue(z.Key,out var w);
            if(w==null&&replacements.TryGetValue(z.Key,out var found)){
                w=found;p.Rebound[z.Key]=w;z.Key=w.Key;p.Changed=true;
            }
            if(w==null||w.Minimized){
                if(!z.Away||z.Closed!=(w==null))p.Changed=true;
                z.Away=true;z.Closed=w==null;absent.Add(z.Home);
                if(w!=null){z.Print=w.Fingerprint;z.Context=WindowUse.Context(w);}
                continue;
            }
            bool returning=z.Away||old.Key!=w.Key;
            if(returning){p.Returning.Add(w.Key);p.Changed=true;}
            z.Away=z.Closed=false;
            z.Print=w.Fingerprint;z.Context=WindowUse.Context(w);
            if(w.Busy||w.Maximized||w.Top||!returning&&w.Device!=d.Id){
                p.Deferred=true;continue;
            }
            if(!returning&&w.Rect.Diff(z.Frame)>2){
                // A drag or Windows Snap outranks a loan. Preserve the new position.
                z.Home=z.Frame=w.Rect;z.Frozen=borrowing;
            }
            var tile=original.Copy();tile.Bind(w);tile.Rect=z.Home;tile.Device=d.Id;
            if(!w.Resize&&(w.Rect.W!=z.Home.W||w.Rect.H!=z.Home.H)){p.Deferred=true;continue;}
            if(z.Frozen)tile.Pin=true;
            local.Items.Add(tile);shown.Add(z,w);drift[z]=z.Home.Diff(original.Rect);
        }
        if(!p.Changed&&!recompute||p.Deferred)return p;
        foreach(var pair in shown)describe?.Invoke(pair.Value,local.Find(pair.Key.Key),d);
        // A custom frame or a hand-aligned seam can straddle the monitor
        // or touch its neighbor by a few pixels. Trim only the changed,
        // unpinned frame; a real manual overlap still blocks automatic changes.
        bool TrimSmallOverlap(){
            int tolerance=Math.Max(4,d.Px(8));
            foreach(var pair in shown.OrderByDescending(x=>drift[x.Key])){
                var z=pair.Key;var item=local.Find(z.Key);
                if(item.Pin||!item.Resizable)continue;
                var clipped=item.Rect.Intersect(d.Work);
                foreach(var other in local.Items.Where(t=>t!=item)){
                    var r=other.Rect;var overlap=clipped.Intersect(r);
                    if(overlap.Area==0||Math.Min(overlap.W,overlap.H)>tolerance)continue;
                    if(overlap.W<overlap.H){
                        if(overlap.X==clipped.X)clipped.X+=overlap.W;
                        clipped.W-=overlap.W;
                    }else{
                        if(overlap.Y==clipped.Y)clipped.Y+=overlap.H;
                        clipped.H-=overlap.H;
                    }
                }
                if(clipped.Area==0||clipped.Diff(item.Rect)>tolerance)continue;
                z.Home=item.Rect=clipped;
            }
            return Valid();
        }
        bool Valid(){
            foreach(var i in local.Items){
                var r=i.Rect;
                if(!d.Work.Contains(r)||r.Area==0||local.Blanks.Any(b=>b.Rect.Overlaps(r))||
                    local.Items.Any(other=>other!=i&&r.Overlaps(other.Rect)))return false;
            }
            return true;
        }
        if(!Valid()&&!TrimSmallOverlap()){p.Deferred=true;return p;}
        ReflowGeometry.Fill(local,d,absent);
        if(!Valid()){p.Deferred=true;return p;}
        foreach(var pair in shown){
            var z=pair.Key;var w=pair.Value;var i=local.Find(z.Key);
            if(absent.Count==0)z.Frozen=false;
            if(!w.Rect.Equals(i.Rect)){
                var min=i.Min(d);
                // A client may have changed its native constraints while it was closed.
                // Preserve an existing smaller frame unless we would shrink it further.
                if(i.Rect.W<Math.Min(min.W,w.Rect.W)||i.Rect.H<Math.Min(min.H,w.Rect.H)||
                   i.Rect.W>Math.Max(EdgeFill.Limit(i,d,true),w.Rect.W)||
                   i.Rect.H>Math.Max(EdgeFill.Limit(i,d,false),w.Rect.H)||
                   i.Pin&&!p.Returning.Contains(z.Key)){
                    p.Deferred=true;return p;
                }
                p.Targets[w]=i.Rect;
            }
            z.Frame=i.Rect;
        }
        return p;
    }
}
}
