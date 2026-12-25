using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// The flyout displays the exact rectangles passed to Session.Apply. Redraw explicitly if
// an application has changed since the preview instead of silently solving another plan.
internal sealed class QuickLayout {
    public Layout Basis,Result;
    public string Error;
    public readonly HashSet<string> Keys=new HashSet<string>();
    readonly List<Item> untouched=new List<Item>();
    public int Transfers=>Result==null?0:Result.Items.Count(i=>Basis.Find(i.Key)?.Device!=i.Device);
    public int Visible=>Result?.Items.Count(i=>!i.Waiting)??0;
    public string Selected;
    readonly Dictionary<string,Box> before=new Dictionary<string,Box>();
    readonly HashSet<string> maximized=new HashSet<string>(),minimized=new HashSet<string>();
    readonly HashSet<string> excluded=new HashSet<string>();
    public readonly Dictionary<string,string> Skipped=new Dictionary<string,string>();
    public static string Protected(Session s,Live w){
        if(w.Top)return "置顶";
        if(w.Busy)return "正在忙或有弹窗";
        if(s.OnlyPid==0&&Native.IsTemporary(w.Handle))return "临时窗口";
        if(!w.Minimized&&Native.IsFull(w.Handle))return "独占全屏";
        return null;
    }
    public static QuickLayout From(Session s,string focus,HashSet<string> include=null){
        var plan=new QuickLayout{Basis=s.Current()};
        var draft=plan.Basis;
        var page=s.Data.Page;
        foreach(var w in s.Catalog){
            var prior=draft.Find(w.Key);
            string reason=Protected(s,w);
            bool chosen=include!=null?include.Contains(w.Key):!w.Minimized&&!page.SkipWindows.Contains(w.Key);
            if(!chosen||reason!=null){
                plan.Skipped[w.Key]=reason??(w.Minimized?"已最小化":"未勾选");
                if(!chosen&&!w.Minimized&&reason==null)plan.excluded.Add(w.Key);
                if(prior!=null){
                    if(w.Minimized||reason!=null)plan.untouched.Add(prior.Copy());
                    draft.Items.Remove(prior);
                }
                continue;
            }
            // Every ordinary window participates, including covered and fixed-size windows.
            var item=prior??s.Add(draft,w);
            var zoom=s.Data.Zooms.FirstOrDefault(z=>z.Before.Key==w.Key);
            if(zoom!=null){item.Device=zoom.Before.Device;item.Rect=zoom.Before.Rect;}
            else if(w.Minimized){item.Rect=w.Rect;item.Device=w.Device;}
            item.Waiting=false;
            Native.Measure(w,item,draft.Screen(item.Device));
            plan.Keys.Add(w.Key);plan.before[w.Key]=item.Rect;
            if(w.Maximized)plan.maximized.Add(w.Key);
            if(w.Minimized)plan.minimized.Add(w.Key);
        }
        draft.Normalize();
        foreach(var d in draft.Screens)Promote(draft,d,focus);
        plan.Selected=focus;plan.Compute();
        return plan;
    }
    internal static void Promote(Layout draft,Display d,string focus){
        var on=draft.On(d).Where(i=>!i.Waiting).ToList();
        var prior=on.FirstOrDefault(i=>i.Weight==8);
        if(prior!=null&&(prior.Pin||prior.RankChosen))return;
        foreach(var item in on.Where(i=>!i.Pin&&!i.RankChosen&&i.Purpose?.Id=="mux"))item.Weight=1;
        var pool=on.Where(i=>!i.Pin&&i.Purpose?.Id!="mux"&&i.Resizable).ToList();
        if(pool.Count==0)return;
        // A manual choice always wins. Otherwise prefer the analysis page, then the existing main.
        var main=pool.Where(i=>i.Purpose?.Id=="qsim"&&!i.RankChosen)
            .OrderByDescending(i=>i.Weight==8).ThenByDescending(i=>i.Key==focus).ThenByDescending(i=>i.Weight).ThenByDescending(i=>i.Rect.Area).FirstOrDefault()
            ??pool.FirstOrDefault(i=>i.Weight==8)??pool.FirstOrDefault(i=>i.Key==focus&&!i.RankChosen)
            ??pool.Where(i=>!i.RankChosen).OrderByDescending(i=>i.Weight).ThenByDescending(i=>i.Rect.Area).FirstOrDefault();
        if(main==null)return;
        if(prior!=null&&prior!=main&&prior.Weight==8)prior.Weight=4;
        main.Weight=8;
    }
    public void Choose(string key){
        if(Result==null||!Keys.Contains(key))return;
        var item=Result.Find(key);
        if(item==null||item.Pin)return;
        // Preserve the screen shown in the preview, including a previous physical-screen trade.
        var next=Result.Copy();
        var winner=next.Find(key);
        var old=next.Items.FirstOrDefault(i=>i.Device==winner.Device&&i.Weight==8);
        if(old!=null&&old!=winner&&old.Pin)return;
        if(old!=null&&old!=winner){old.Weight=winner.Weight;old.RankChosen=false;}
        winner.Weight=8;winner.RankChosen=true;
        var error=Packing.Arrange(next,next.Screen(winner.Device));
        if(error!=null||next.Items.Any(i=>i.Waiting)||Packing.Check(next)!=null)return;
        next.QuickStamp=Signature(next);Result=next;Selected=key;
    }
    public void Compute(){
        if(Basis.Items.Count==0){Error="当前没有可分屏的普通窗口。";return;}
        if(Basis.Items.Count==1){Error="再打开一个窗口就能分屏。";return;}
        Result=Solve(Basis,Selected,out string error);Error=error;
    }
    static double Value(Layout layout){
        return layout.Items.Sum(i=>i.Waiting?-10000-i.Weight:AdaptiveTiling.Benefit(i,layout.Screen(i.Device),i.Rect));
    }
    static bool Crowded(Layout l,Display d){
        var list=l.On(d).ToList();
        return list.Any(i=>i.Waiting)||list.Count>=3&&list.Any(i=>!i.Pin&&
            (i.Rect.H<AdaptiveTiling.ReadHeight(i,d)+d.Px(50)||i.Rect.W<i.Min(d).W+d.Px(75)||
             i.Weight==8&&i.Rect.Area<Packing.Goal(i,d).Area*.71));
    }
    // Reopening a verified split is idempotent. Measure again on any user change, including
    // tab purpose, native size constraints, manual moves, pins, new windows and work area changes.
    internal static string Signature(Layout l,ISet<string> only=null){
        string Rect(Box r)=>r.X+","+r.Y+","+r.W+","+r.H;
        var parts=new List<string>{"edge-2",Layout.Topology(l.Screens),l.Gap+" "+l.Margin+" "+l.Dense};
        foreach(var blank in l.Blanks)parts.Add(blank.Device+":"+Rect(blank.Rect));
        foreach(var i in l.Items.Where(i=>only==null||only.Contains(i.Key)).OrderBy(i=>i.Key,StringComparer.Ordinal)){
            var d=l.Screen(i.Device);
            parts.Add(string.Join("|",i.Key,i.Device,Rect(i.Rect),i.Weight,i.RankChosen,i.LockScreen,i.Required,i.Pin,i.Resizable,
                i.Min(d),i.MaxWidth,i.MaxHeight,i.SystemMaxW,i.SystemMaxH,i.Size.Calibrated,i.Size.Wide,i.Purpose?.Id,i.Purpose?.Learned,i.Purpose?.Width,i.Purpose?.Height));
        }
        return Live.Hash(string.Join("\n",parts));
    }
    static string FitAll(Layout l){
        // The one-click command must never trade a selected window for a larger primary.
        // Advanced mode keeps the user's separate choice of density.
        bool dense=l.Dense;
        try{l.Dense=true;return Packing.ArrangeAll(l);}
        finally{l.Dense=dense;}
    }
    public static Layout Solve(Layout basis,string active,out string error){
        var result=basis.Copy();
        if(!string.IsNullOrEmpty(result.QuickStamp)&&!result.Items.Any(i=>i.Waiting)&&
            result.QuickStamp==Signature(result)&&Packing.Check(result)==null){
            error=null;return result;
        }
        result.QuickStamp=null;
        error=FitAll(result);
        bool enough=basis.Items.Sum(i=>basis.Screens.Min(d=>i.Min(d).Area))<=basis.Screens.Sum(d=>d.Work.Area);
        if(basis.Screens.Count>1&&enough){
            var moved=new HashSet<string>();
            var model=basis.Copy();
            for(int round=0;round<Math.Min(32,basis.Items.Count);round++){
                bool overflow=error!=null||result.Items.Any(i=>i.Waiting);
                double best=error==null?Value(result):double.NegativeInfinity;
                Layout better=null,betterBase=null;string change=null;
                foreach(var d in model.Screens){
                    if(!overflow&&!Crowded(result,d))continue;
                    var local=model.On(d).ToList();
                    if(local.Count<=1)continue;
                    foreach(var dest in model.Screens.Where(x=>x.Id!=d.Id)){
                        var other=model.On(dest).ToList();
                        if(!overflow&&other.Count>=local.Count-1)continue;
                        foreach(var i in local.Where(i=>i.Key!=active&&!i.Required&&!i.LockScreen&&i.Resizable&&i.Weight!=8&&
                            !moved.Contains(i.Key)).OrderBy(i=>i.Weight).ThenByDescending(i=>i.Size.Wide)
                            .GroupBy(i=>new {i.Rect,i.Weight,i.Manual,i.Size.Wide,Min=i.Min(d),i.MaxWidth,i.MaxHeight,i.SystemMaxW,i.SystemMaxH,
                                Use=i.Purpose?.Id,i.Size.Calibrated,Learned=i.Purpose?.Learned})
                            .Select(g=>g.First()).Take(local.Count>25?3:8)){
                            var candidate=model.Copy();var it=candidate.Find(i.Key);
                            it.Device=dest.Id;it.Rect=it.Rect.Map(d.Work,dest.Work);
                            var trial=candidate.Copy();
                            if(FitAll(trial)!=null||Packing.Check(trial)!=null)continue;
                            if(!overflow&&trial.Items.Any(a=>a.Waiting))continue;
                            double penalty=(i.Manual?.82:.53)+.085*i.Weight;
                            double score=Value(trial)-penalty;
                            if(score>best+.00001){
                                best=score;better=trial;betterBase=candidate;change=i.Key;
                            }
                        }
                    }
                }
                if(better==null)break;
                result=better;model=betterBase;moved.Add(change);error=null;
                if(!result.Items.Any(i=>i.Waiting)&&!result.Screens.Any(d=>Crowded(result,d)))break;
            }
        }
        if(error==null&&result.Items.Any(i=>i.Waiting))
            error=!enough?"所选窗口的最小尺寸超过屏幕总面积。请减少参与窗口，或在精细布局中校准。":
                "还有 "+result.Items.Count(i=>i.Waiting)+" 个窗口放不下。请减少参与窗口，或在精细布局中调整。";
        if(error==null)error=Packing.Check(result);
        if(error==null){
            foreach(var d in result.Screens){
                var before=result.On(d).FirstOrDefault(i=>i.Weight==8);
                Promote(result,d,active);
                if(before==result.On(d).FirstOrDefault(i=>i.Weight==8))continue;
                var adjusted=result.Copy();
                adjusted.Dense=true;
                if(Packing.Arrange(adjusted,d)==null&&!adjusted.On(d).Any(i=>i.Waiting)&&Packing.Check(adjusted)==null)
                    foreach(var i in result.On(d))i.Rect=adjusted.Find(i.Key).Rect;
            }
            result.QuickStamp=Signature(result);
        }
        return result;
    }
    public string Apply(Session s,bool activate){
        if(Error!=null)return Error;
        if(Result==null||Packing.Check(Result)!=null)return "请重新打开分屏预览。";
        if(s.Data.Zooms.Count>0)return "请先收回保持监看的窗口。";
        s.Scan();
        if(!s.CorrectSpace||Layout.Topology(Result.Screens)!=Layout.Topology(s.Monitors))return "屏幕已变化，请重新打开预览。";
        foreach(var w in s.Catalog){
            if(Keys.Contains(w.Key)||Skipped.ContainsKey(w.Key)||w.Minimized||Protected(s,w)!=null)continue;
            return "出现了新窗口，已更新预览。";
        }
        foreach(string key in Keys){
            var w=s.Get(key);
            if(w==null||WindowUse.Context(w)!=Basis.Find(key).Purpose?.Signature||w.Minimized!=minimized.Contains(key)||w.Top||w.Busy||!Native.Same(w)||w.Maximized!=maximized.Contains(key)||w.Rect.Diff(before[key])>4)
                return "窗口状态已变化，已更新预览。";
        }
        foreach(var i in Result.Items.Where(i=>i.Pin)){
            if(i.Rect.Diff(before[i.Key])>2)return "固定窗口已变化，请重新打开预览。";
        }
        var final=Result.Copy();
        foreach(var i in untouched)if(s.Get(i.Key)!=null)final.Items.Add(i.Copy());
        final.Normalize();
        return s.Apply(final,false,activate,"一键分屏",Keys,excluded,true);
    }
}
}
