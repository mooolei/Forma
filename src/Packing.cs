using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// Axis-aligned free rectangles. Splitting a gap does not impose a shared grid.
public static class Packing {
    public static List<Box> Cut(List<Box> cells,Box obstacle){
        var free=new List<Box>();
        foreach(var box in cells){
            if(!box.Overlaps(obstacle)){free.Add(box);continue;}
            if(obstacle.X>box.X)free.Add(new Box(box.X,box.Y,obstacle.X-box.X,box.H));
            if(obstacle.R<box.R)free.Add(new Box(obstacle.R,box.Y,box.R-obstacle.R,box.H));
            if(obstacle.Y>box.Y)free.Add(new Box(box.X,box.Y,box.W,obstacle.Y-box.Y));
            if(obstacle.B<box.B)free.Add(new Box(box.X,obstacle.B,box.W,box.B-obstacle.B));
        }
        var distinct=new List<Box>();
        foreach(var b in free.Where(b=>b.W>=2&&b.H>=2).OrderByDescending(b=>b.Area)){
            if(!distinct.Any(q=>q.Contains(b)))distinct.Add(b);
        }
        return distinct;
    }
    static List<Box> Space(Layout l,Display d,IEnumerable<Box> occupied,bool margins=true){
        var a=new List<Box>{d.Work.Pad(-(margins?d.Px(l.Margin):0))};
        int gap=d.Px(l.Gap);
        foreach(var z in l.Blanks.Where(x=>x.Device==d.Id))a=Cut(a,z.Rect.Pad(gap));
        foreach(var z in occupied)a=Cut(a,z.Pad(gap));
        return a;
    }
    public static Box Goal(Item i,Display d){
        var m=i.Min(d);
        if(!i.Resizable)return m;
        int w=d.Px(i.MaxWidth),h=d.Px(i.MaxHeight);
        w=Math.Max(m.W,w);h=Math.Max(m.H,h);
        if(!i.Size.Calibrated&&i.Purpose!=null&&(i.Purpose.Learned||i.Purpose.Id=="mux"||i.Purpose.Id=="qsim"&&i.Weight==8))
            return new Box(0,0,w,h);
        double unit=d.Px(1000)*(double)d.Px(d.Tall?112:128);
        double a=Math.Min((double)w*h,m.Area+unit*i.Weight);
        double ratio=i.Size.Wide?Math.Max(2.55,m.W/(double)m.H):d.Tall?1.12:1.68;
        if(i.Weight==8)ratio=(double)w/h;
        int iw=Box.Limit((int)Math.Round(Math.Sqrt(a*ratio)),m.W,w);
        iw=Math.Min(iw,(int)(a/m.H));
        int ih=Box.Limit((int)Math.Round(a/iw),m.H,h);
        iw=Box.Limit((int)Math.Round(a/ih),m.W,w);
        return new Box(0,0,iw,ih);
    }
    static Box Fit(Box f,Box min,Box ideal,Item i,Display d,double factor){
        if(min.W>f.W||min.H>f.H)return default;
        if(factor<=0||!i.Resizable)return min;
        int mw=Math.Min(f.W,Math.Max(min.W,d.Px(i.MaxWidth))),mh=Math.Min(f.H,Math.Max(min.H,d.Px(i.MaxHeight)));
        double a=Math.Min(mw*(double)mh,min.Area+factor*(ideal.Area-min.Area));
        int w=Box.Limit((int)Math.Round(Math.Sqrt(a*ideal.W/ideal.H)),min.W,mw);
        int h=Box.Limit((int)Math.Round(a/w),min.H,mh);
        w=Box.Limit((int)Math.Round(a/h),min.W,mw);
        return new Box(0,0,w,h);
    }
    static double Distance(Box a,Box b,Display d){
        double x=(a.Cx-b.Cx)/(double)d.Work.W,y=(a.Cy-b.Cy)/(double)d.Work.H;
        return x*x+y*y;
    }
    static Box At(Box f,Box size,Box anchor,int mode){
        int x=anchor.Cx-size.W/2,y=anchor.Cy-size.H/2;
        if(mode==1||mode==2){
            x=anchor.Cx<f.Cx?f.X:f.R-size.W;
            y=anchor.Cy<f.Cy?f.Y:f.B-size.H;
        }else if(mode==3){x=f.X;y=f.Y;}
        else if(mode==4){x=f.R-size.W;y=f.Y;}
        return new Box(x,y,size.W,size.H).Inside(f);
    }
    static Box Choose(Item item,Display d,List<Box> free,Box anchor,int mode,double factor,bool requireGoal=false){
        var min=item.Min(d);var ideal=Goal(item,d);
        double best=double.MaxValue;
        Box chosen=default;
        foreach(var f in free){
            var fit=Fit(f,min,ideal,item,d,factor);
            if(fit.Area==0||requireGoal&&fit.Area<ideal.Area*.97)continue;
            var box=At(f,fit,anchor,mode);
            double deficit=Math.Max(0,1-(double)fit.Area/ideal.Area);
            double shape=Math.Abs(Math.Log((double)fit.W*ideal.H/fit.H/ideal.W));
            double cost=deficit*factor*5+shape*.14*factor+Distance(box,anchor,d)*(item.Manual?6:1);
            if(mode==2)cost+=(double)f.Area/d.Work.Area*.56;
            if(mode>=3)cost+=((box.Y-d.Work.Y)/(double)d.Work.H)*.9;
            if(cost<best){best=cost;chosen=box;}
        }
        return chosen;
    }
    static bool HardFits(Item i,Box r,Display d){
        var m=i.Min(d);
        return d.Work.Contains(r)&&r.W>=m.W&&r.H>=m.H&&(i.Resizable||r.W==m.W&&r.H==m.H);
    }
    public static string Check(Layout l,Display d){
        var list=l.On(d).ToList();
        if(list.Count(i=>i.Weight==8)>1)return d.Caption+" 只能有一个主力。";
        var occupied=new List<Item>();
        foreach(var i in list){
            if(i.Waiting){
                if(i.Required)return i.Exe+" 已设为始终可见，请腾出空间。";
                continue;
            }
            if(!d.Work.Contains(i.Rect))return i.Exe+" 超出可用区，请重新整理或释放固定。";
            if(!i.Pin&&!HardFits(i,i.Rect,d))return i.Exe+" 低于最小尺寸 "+i.Min(d)+"。请调整尺寸或校准。";
            if(l.Blanks.Any(b=>b.Device==d.Id&&b.Rect.Overlaps(i.Rect)))return i.Exe+" 占用了留白区，请调整留白或释放固定。";
            var other=occupied.FirstOrDefault(x=>x.Rect.Overlaps(i.Rect));
            if(other!=null)return i.Exe+" 与 "+other.Exe+" 重叠。请整理本屏或解开固定。";
            occupied.Add(i);
        }
        return null;
    }
    public static string Check(Layout l){
        if(l.Items.GroupBy(i=>i.Key).Any(g=>g.Count()>1))return "有重复绑定的窗口。";
        if(l.Items.Any(i=>!l.Screens.Any(s=>s.Id==i.Device)))return "显示器发生变化，请刷新。";
        foreach(var d in l.Screens){var reason=Check(l,d);if(reason!=null)return reason;}
        return null;
    }
    sealed class Option {
        public Dictionary<Item,Box> Boxes=new Dictionary<Item,Box>();
        public int Count;
        public double Priority,Main,Loss;
        public bool Better(Option other,bool dense){
            if(other==null)return true;
            if(!dense&&Math.Abs(Main-other.Main)>.035)return Main>other.Main;
            if(Count!=other.Count)return Count>other.Count;
            if(Priority!=other.Priority)return Priority>other.Priority;
            return Loss<other.Loss;
        }
    }
    static Option TryOrder(Layout l,Display d,List<Box> initial,List<Item> order,int mode,double scale,bool protect){
        var a=new Option();var cells=initial;
        int gap=d.Px(l.Gap);
        foreach(var i in order){
            if(cells.Count==0&&!i.Required)continue;
            var anchor=order.Count==1&&initial.Count==1&&!i.Manual?d.Work:i.Rect;
            var r=Choose(i,d,cells,anchor,mode,i.Weight==8&&protect?1:scale);
            if(r.Area==0){if(i.Required)return null;continue;}
            a.Boxes.Add(i,r);a.Count++;a.Priority+=i.Weight;
            cells=Cut(cells,r.Pad(gap));
        }
        // Grow preferred windows into genuine free space. Other rectangles stay put.
        var grow=a.Boxes.Keys.OrderByDescending(i=>i.Weight).ToList();
        foreach(var i in grow){
            var r=a.Boxes[i];var goal=Goal(i,d);
            if(r.Area<goal.Area*.995){
                var usable=initial;
                foreach(var other in a.Boxes)if(other.Key!=i)usable=Cut(usable,other.Value.Pad(gap));
                var expanded=Choose(i,d,usable,i.Rect,0,1);
                if(expanded.Area>r.Area)a.Boxes[i]=r=expanded;
            }
            var share=Math.Min(1,(double)r.Area/goal.Area);
            var shape=Math.Abs(Math.Log((double)r.W*goal.H/r.H/goal.W));
            if(i.Weight==8)a.Main=share;
            a.Loss+=i.Weight*(1-share)*3+shape*.09+Distance(r,i.Rect,d)*(i.Manual?8:1.4)+(r.Diff(i.Rect)>3?.035:0);
        }
        return a;
    }
    public static string Arrange(Layout l,Display d,ISet<string> anchors=null,bool keepHidden=false){
        var all=l.On(d).ToList();
        var fixedItems=all.Where(i=>i.Pin||anchors!=null&&anchors.Contains(i.Key)).ToList();
        var work=all.Where(i=>!fixedItems.Contains(i)&&(!keepHidden||!i.Waiting||i.Required)).ToList();
        if(work.Count==0)return Check(l,d);
        var space=Space(l,d,fixedItems.Where(i=>!i.Waiting).Select(i=>i.Rect));
        var adaptive=ReservedTiling.Find(l,d,work,space)??AdaptiveTiling.Find(l,d,work,space);
        if(adaptive!=null){
            foreach(var pair in adaptive){pair.Key.Waiting=false;pair.Key.Rect=pair.Value;}
            EdgeFill.Extend(l,d,work);
            return Check(l,d);
        }
        Option best=null;
        var weights=work.OrderByDescending(i=>i.Required).ThenByDescending(i=>i.Weight).ThenBy(i=>i.Waiting).ThenByDescending(i=>i.Manual).ToList();
        var orders=new List<List<Item>>{weights,
            work.OrderByDescending(i=>i.Required).ThenBy(i=>i.Rect.Cy).ThenBy(i=>i.Rect.Cx).ToList(),
            work.OrderByDescending(i=>i.Required).ThenByDescending(i=>i.Min(d).Area).ThenByDescending(i=>i.Weight).ToList(),
            work.OrderByDescending(i=>i.Required).ThenByDescending(i=>i.Weight==8&&!l.Dense).ThenBy(i=>i.Min(d).Area).ThenByDescending(i=>i.Weight).ToList()};
        var seen=new HashSet<string>();
        foreach(var order in orders){
            if(!seen.Add(string.Join("/",order.Select(x=>x.Key))))continue;
            var cells=space;
            foreach(var factor in new double[]{1,.65,.3,0}){
                foreach(int mode in new[]{1,0,2,3,4}){
                    var option=TryOrder(l,d,cells,order,mode,factor,!l.Dense);
                    if(option!=null&&option.Better(best,l.Dense))best=option;
                }
            }
            if(best!=null&&best.Count==work.Count&&best.Loss<.15)break;
        }
        if(best==null||best.Count<work.Count||best.Main<.9&&work.Any(i=>i.Weight==8)){
            var alt=Space(l,d,fixedItems.Where(i=>!i.Waiting).Select(i=>i.Rect),false);
            foreach(int mode in new[]{1,0,2,3,4})foreach(bool protect in new[]{false,true}){
                var candidate=TryOrder(l,d,alt,weights,mode,0,protect);
                if(candidate!=null&&candidate.Better(best,l.Dense))best=candidate;
            }
        }
        if(best==null)return d.Caption+" 放不下所有必留窗口。请缩小留白、解除固定或调整最小尺寸。";
        if(best.Count==0&&fixedItems.Count==0)return d.Caption+" 没有可用空间。请缩小留白或校准尺寸。";
        foreach(var i in work){
            i.Waiting=!best.Boxes.TryGetValue(i,out var b);
            if(!i.Waiting)i.Rect=b;
        }
        EdgeFill.Extend(l,d,work);
        return Check(l,d);
    }
    public static bool FitSingle(Layout l,Item i,Display d,bool requireGoal=false){
        if(i.Pin||i.LockScreen&&d.Id!=i.Device)return false;
        var cells=Space(l,d,l.On(d).Where(j=>!j.Waiting&&j!=i).Select(j=>j.Rect));
        var r=Choose(i,d,cells,i.Device==d.Id?i.Rect:d.Work,0,1,requireGoal);
        if(r.Area==0)return false;
        i.Rect=r;i.Device=d.Id;i.Waiting=false;
        if(l.Gap==0&&l.Margin==0)EdgeFill.Extend(l,d,new[]{i});
        return true;
    }
    // The first transferred window may already fill the destination. A later one
    // can still fit if the user explicitly requested balancing between screens.
    static bool ReflowTransfer(Layout l,Item item,Display d){
        if(l.Gap!=0||l.Margin!=0)return false;
        var on=l.On(d).Where(i=>!i.Waiting).ToList();
        if(on.Count==0||on.Sum(i=>i.Min(d).Area)+item.Min(d).Area>d.Work.Area)return false;
        var trial=l.Copy();trial.Dense=true;
        var next=trial.Find(item.Key);
        next.Rect=next.Rect.Map(l.Screen(item.Device).Work,d.Work);next.Device=d.Id;next.Waiting=false;
        if(Arrange(trial,d,null,true)!=null||next.Waiting||on.Any(i=>trial.Find(i.Key).Waiting))return false;
        foreach(var current in on)current.Rect=trial.Find(current.Key).Rect;
        item.Device=d.Id;item.Rect=next.Rect;item.Waiting=false;return true;
    }
    public static string ArrangeAll(Layout l,bool cross=false){
        foreach(var d in l.Screens){var reason=Arrange(l,d);if(reason!=null)return reason;}
        if(cross&&l.Screens.Count>1){
            foreach(var i in l.Items.Where(q=>q.Waiting&&!q.LockScreen&&!q.Pin).OrderByDescending(q=>q.Weight)){
                foreach(var d in l.Screens.Where(z=>z.Id!=i.Device).OrderByDescending(z=>z.Work.Area-l.On(z).Where(w=>!w.Waiting).Sum(w=>w.Rect.Area))){
                    if(i.Weight==8&&l.On(d).Any(x=>x.Weight==8))continue;
                    if(FitSingle(l,i,d)||ReflowTransfer(l,i,d))break;
                }
            }
        }
        return Check(l);
    }
    public static string ChangeWeight(Layout l,Item i,int weight){
        if(i.Weight==weight)return null;
        var d=l.Screen(i.Device);int old=i.Weight;var was=i.Rect;
        bool visible=!i.Waiting;
        var prior=l.On(d).FirstOrDefault(j=>j.Weight==8);
        if(weight==8&&prior!=null){prior.Weight=old;prior.RankChosen=false;}
        i.Weight=weight;i.RankChosen=true;
        if(i.Pin)return null;
        var before=l.Copy();
        if((prior==null||weight!=8)&&(l.Gap!=0||l.Margin!=0||!visible)){
            if(FitSingle(l,i,d,true)&&Check(l,d)==null&&(!visible||weight<old||i.Rect.Area>=was.Area))return null;
            i.Rect=was;i.Waiting=!visible;
        }
        bool must=i.Must;
        if(weight>old)i.Must=true;
        string error=Arrange(l,d);
        i.Must=must;
        if(error!=null)return error;
        if(visible&&weight>old&&(i.Waiting||i.Rect.Area<was.Area)){
            foreach(var x in l.On(d)){var original=before.Find(x.Key);x.Rect=original.Rect;x.Waiting=original.Waiting;}
            return "新排法会让所选窗口缩小，已保留原布局。试试换到主位。";
        }
        return null;
    }
    public static string ExchangeIssue(Layout l,Item a,Item b){
        if(a==null||b==null||a==b)return "请另选一个交换对象。";
        if(a.Pin||b.Pin)return "请先解除窗口的位置固定。";
        if(a.Device!=b.Device&&(a.LockScreen||b.LockScreen))return "该窗口已固定在此屏。";
        if(a.Waiting&&b.Required||b.Waiting&&a.Required)return "不能收起始终可见的窗口。";
        if(!b.Waiting&&!HardFits(a,b.Rect,l.Screen(b.Device))||!a.Waiting&&!HardFits(b,a.Rect,l.Screen(a.Device)))return "两个窗口的尺寸不兼容，请调整最小尺寸或预览重排。";
        return null;
    }
    public static string Exchange(Layout l,Item a,Item b){
        var issue=ExchangeIssue(l,a,b);
        if(issue!=null)return issue;
        var rect=a.Rect;var screen=a.Device;int weight=a.Weight;bool hidden=a.Waiting;
        a.Rect=b.Rect;a.Device=b.Device;a.Weight=b.Weight;a.Waiting=b.Waiting;
        b.Rect=rect;b.Device=screen;b.Weight=weight;b.Waiting=hidden;
        a.Manual=b.Manual=true;
        a.RankChosen=b.RankChosen=true;
        return null;
    }
}
}
