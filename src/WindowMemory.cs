using System;
using System.Collections.Generic;
using System.Linq;
namespace Forma {
internal static class WindowMemory {
    public static bool Available(DesktopPage page,Live live,AssistSettings pref){
        return live!=null&&live.Resize&&!live.Minimized&&!live.Maximized&&!live.Busy&&!live.Top&&
            !page.SkipWindows.Contains(live.Key)&&(page.Active.Find(live.Key)!=null||LocalWindows.Familiar(live.Exe))&&
            !page.Zooms.Any(z=>z.Before.Key==live.Key);
    }
    public static bool Remember(Session s,Live w,Box actual,int weight){
        var page=s.Data.Page;
        if(!Available(page,w,s.Data.Smart)||actual.W<220||actual.H<140)return false;
        var d=s.Monitors.FirstOrDefault(m=>m.Work.Contains(actual));
        if(d==null||page.Active.Blanks.Any(b=>b.Device==d.Id&&b.Rect.Overlaps(actual)))return false;
        var places=page.Places;
        places.RemoveAll(p=>p.Key==w.Key||(p.Exe==w.Exe&&p.Device==d.Id&&p.Frame.Diff(actual)<=4));
        places.Insert(0,new Place{Key=w.Key,Print=w.Fingerprint,Context=WindowUse.Context(w),Exe=w.Exe,Class=w.Class,Frame=actual,Weight=weight,
            Device=d.Id,Work=d.Work,Ticks=DateTime.UtcNow.Ticks});
        if(places.Count>64)places.RemoveRange(64,places.Count-64);
        return true;
    }
    public static void CaptureApplied(Session s,Layout layout,ISet<string> subset){
        var data=s.Data;
        if(!data.Smart.PlaceNew||data.Smart.Paused)return;
        foreach(var item in layout.Items.Where(i=>!i.Waiting&&(subset==null||subset.Contains(i.Key)))){
            var w=s.Get(item.Key);
            if(w!=null)Remember(s,w,item.Rect,item.Weight);
        }
    }
    // New windows can borrow unused space. A remembered position cannot displace another window.
    public static Layout Placement(Session s,Live w,out bool learned){
        learned=false;
        var data=s.Data;
        var page=data.Page;
        if(!Available(page,w,data.Smart)||page.Active.Find(w.Key)?.Required==true)return null;
        var layout=s.Current();
        var item=layout.Find(w.Key)??s.Add(layout,w);
        var occupied=layout.Items.Where(i=>i.Key!=w.Key&&!i.Waiting).Select(i=>i.Rect).ToList();

        foreach(var other in s.Catalog.Where(x=>x.Key!=w.Key&&!x.Minimized&&layout.Find(x.Key)==null&&
            (x.Front||x.Top||LocalWindows.Familiar(x.Exe)))){
            if(!other.Front&&!other.Top&&other.Maximized)continue;
            occupied.Add(other.Rect);
        }
        string context=WindowUse.Context(w);
        var free=page.Places.Where(p=>p.Exe==w.Exe&&p.Class==w.Class&&p.Work.Area>0&&
            (string.IsNullOrEmpty(p.Context)?p.Print==w.Fingerprint:p.Context==context)&&
            (p.Key==w.Key||s.Get(p.Key)==null)&&s.Monitors.Any(d=>d.Id==p.Device)).ToList();
        var exact=free.Where(p=>p.Key==w.Key||p.Print==w.Fingerprint).OrderByDescending(p=>p.Key==w.Key).ThenByDescending(p=>p.Ticks).ToList();
        IEnumerable<Place> candidates=exact.Count>0?exact:free.Count==1?free:new List<Place>();
        foreach(var pos in candidates){
            var display=layout.Screen(pos.Device);
            if(item.LockScreen&&item.Device!=display.Id)continue;
            var goal=pos.Frame.Map(pos.Work,display.Work);
            if(item.Purpose?.Id=="mux"&&!item.Size.Calibrated&&goal.H>display.Px(item.MaxHeight)+2)continue;
            if(goal.Area==0||goal.W<display.Px(310)||goal.H<display.Px(180)||goal.Diff(w.Rect)<=4||
                occupied.Any(x=>x.Overlaps(goal))||layout.Blanks.Any(x=>x.Device==display.Id&&x.Rect.Overlaps(goal)))continue;
            item.Rect=goal;item.Device=display.Id;
            if(Roles.All.Contains(pos.Weight))item.Weight=pos.Weight;
            if(item.Weight==8&&layout.On(display).Any(x=>x!=item&&x.Weight==8))item.Weight=4;
            item.Manual=true;item.Waiting=false;learned=true;
            return layout;
        }
        // Unknown or occupied locations are left to Windows. Never shrink a new window just to fit.
        return null;
    }
}
}
