using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// Search staggered rows and columns. Each row/column gets its own internal boundaries.
// Distribute usable height before giving extra area to higher-priority windows.
internal static class AdaptiveTiling {
    struct Span {
        public int Min,Comfort,Max,Size,Reserve,Limit;
        public double Weight;
        public Span(int low,int preferred,int cap,double weight,int reserve,int limit){
            Min=Size=low;Limit=Math.Max(low,limit);Max=Box.Limit(cap,low,Limit);Comfort=Box.Limit(preferred,low,Max);Reserve=Box.Limit(reserve,low,Comfort);Weight=weight;
        }
        public int Need(int phase)=>(phase<0?Reserve:phase==0?Comfort:phase==1?Max:Limit)-Size;
    }
    static bool Allocate(Span[] tracks,int total,int gap,out int inset){
        int free=total-gap*(tracks.Length-1);
        foreach(var t in tracks)free-=t.Min;
        inset=0;if(free<0)return false;
        // A profile's preferred maximum is a soft target. Only after all siblings are
        // comfortable do we distribute the rest, bounded by real resizing constraints.
        for(int phase=-1;phase<=2&&free>0;phase++){
            while(free>0){
                double mass=0;
                foreach(var t in tracks){
                    int need=t.Need(phase);
                    if(need>0)mass+=phase<=0?need:t.Weight;
                }
                if(mass<=0)break;
                int budget=free;
                for(int j=0;j<tracks.Length&&free>0;j++){
                    var t=tracks[j];
                    int need=t.Need(phase);
                    if(need<=0)continue;
                    int give=Math.Min(free,Math.Min(need,Math.Max(1,(int)Math.Floor(budget*(phase<=0?need:t.Weight)/mass))));
                    tracks[j].Size+=give;free-=give;
                }
                if(free==budget)break;
            }
        }
        // Non-stretchable tracks (e.g. one short dashboard) stay on the leading edge.
        inset=0;
        return true;
    }
    internal static int ReadHeight(Item i,Display d){
        int min=i.Min(d).H;
        int preferred=d.Px(i.Size.Wide?505:i.Size.MinH>=680?760:i.Size.MinW>=840?565:525);
        if(i.Purpose!=null&&(i.Purpose.Id!="general"||i.Purpose.Learned))preferred=d.Px(i.Purpose.ReadH);
        return i.Resizable?Math.Max(min,Math.Min(d.Px(i.MaxHeight),preferred)):min;
    }
    static int ReadWidth(Item i,Display d){
        int min=i.Min(d).W;
        int preferred=i.Purpose!=null&&(i.Purpose.Id!="general"||i.Purpose.Learned)?i.Purpose.ReadW:d.Tall?980:950;
        return i.Resizable?Math.Max(min,Math.Min(d.Px(i.MaxWidth),d.Px(preferred))):min;
    }
    static Span Dimension(Item i,Display d,bool width){
        Box m=i.Min(d);
        int minimum=width?m.W:m.H;
        int limit=i.Resizable?d.Px(width?i.MaxWidth:i.MaxHeight):minimum;
        var use=i.Purpose;
        int read=width?ReadWidth(i,d):ReadHeight(i,d);
        if(use!=null&&!i.Size.Calibrated&&use.Id!="general"&&!use.Learned){
            int goal=d.Px(width?use.Width:use.Height);
            double cap=width&&use.PreferHeight?1.08:!width&&use.PreferWidth?1.18:1.23;
            limit=Math.Min(limit,Math.Max(read,(int)Math.Round(goal*cap)));
        }
        int reserve=minimum;
        if(!i.Size.Calibrated&&use!=null){
            if(use.Learned||use.Id=="mux")reserve=read;
            else if(use.Id=="qsim"&&i.Weight==8)reserve=d.Px(width?1360:785);
            else if(use.Id=="terminal"&&width)reserve=d.Px(990);
            else if(!width&&(use.Id=="edit"||use.Id=="assistant"))reserve=d.Px(570);
        }
        return new Span(minimum,read,limit,Math.Max(1,i.Weight),reserve,EdgeFill.Limit(i,d,width));
    }
    internal static double Benefit(Item i,Display d,Box r){
        double importance=1+.34*Math.Sqrt(i.Weight)+.10*i.Weight;
        double shape=r.W/(double)Math.Max(1,r.H);
        double wanted=i.Size.Wide?2.05:d.Tall?1.18:1.58;
        var use=i.Purpose;
        if(use!=null&&(use.Id!="general"||use.Learned))wanted=use.Width/(double)use.Height;
        double error=Math.Abs(Math.Log(shape/wanted));
        double h=Math.Max(0,1-r.H/(double)ReadHeight(i,d)),w=Math.Max(0,1-r.W/(double)ReadWidth(i,d));
        // Compare in device-independent pixels, including when trading space between displays.
        double area=Math.Max(1,r.Area/((d.Dpi/96.0)*(d.Dpi/96.0)));
        double pressure=6*h*h+1.25*w*w;
        double gain=Math.Log(area/700000.0);
        if(use!=null&&(use.Id!="general"||use.Learned)){
            double shortW=Math.Max(0,1-r.W/(double)d.Px(use.Width)),shortH=Math.Max(0,1-r.H/(double)d.Px(use.Height));
            pressure+=(use.PreferWidth?6:1.25)*shortW*shortW+(use.PreferHeight?5:1.15)*shortH*shortH;
            if(use.Learned)pressure+=7*(shortW+shortH);
            double excess=Math.Log(area/(use.Width*(double)use.Height));
            gain-=Math.Max(0,excess)*.82;
        }
        return importance*(gain-.22*error*error-pressure);
    }
    internal static double Travel(Item i,Box b,Display d){
        double dx=(b.Cx-i.Rect.Cx)/(double)d.Work.W,dy=(b.Cy-i.Rect.Cy)/(double)d.Work.H;
        return Math.Min(1,dx*dx+dy*dy)*(i.Manual?2.7:1.6);
    }
    sealed class Search {
        internal Display Screen;
        internal Box Bounds;
        internal int Gap;
        internal bool Columns;
        internal List<Item> Items;
        internal Dictionary<Item,Box> Best;
        internal double best=double.NegativeInfinity;
        bool bestFills;
        internal List<List<Item>> groups=new List<List<Item>>();
        internal int attempts,visits,budget;
        int Width=>Columns?Bounds.W:Bounds.H;
        int Height=>Columns?Bounds.H:Bounds.W;
        int Outer(Item i)=>Columns?i.Rect.Cx:i.Rect.Cy;
        int Inner(Item i)=>Columns?i.Rect.Cy:i.Rect.Cx;
        bool Fits(){
            int used=-Gap;
            foreach(var group in groups){
                int min=0,inside=-Gap;
                foreach(var win in group){
                    var m=win.Min(Screen);
                    min=Math.Max(min,Columns?m.W:m.H);
                    inside+=(Columns?m.H:m.W)+Gap;
                }
                used+=min+Gap;
                if(used>Width||inside>Height)return false;
            }
            return true;
        }
        internal void Regular(){
            // For large sets use bounded, evenly sized groups instead of enumerating partitions.
            int minOuter=Items.Min(i=>Columns?i.Min(Screen).W:i.Min(Screen).H);
            int minInner=Items.Min(i=>Columns?i.Min(Screen).H:i.Min(Screen).W);
            int perBand=(Height+Gap)/Math.Max(1,minInner+Gap);
            if(perBand==0)return;
            int minBands=(Items.Count+perBand-1)/perBand;
            int maxBands=Math.Min(Items.Count,(Width+Gap)/Math.Max(1,minOuter+Gap));
            for(int n=minBands;n<=maxBands;n++){
                foreach(bool anchored in new[]{true,false}){
                    groups.Clear();
                    var sorted=anchored?Items.OrderBy(i=>Outer(i)).ToList():Items;
                    for(int j=0;j<n;j++)groups.Add(new List<Item>());
                    for(int j=0;j<sorted.Count;j++)
                        groups[anchored?j*n/sorted.Count:j%n].Add(sorted[j]);
                    if(Fits())Score();
                }
            }
            groups.Clear();
        }
        internal void Walk(int at){
            if(attempts>=budget||++visits>4800)return;
            if(at==Items.Count){attempts++;Score();return;}
            int count=groups.Count;
            for(int j=0;j<=count;j++){
                if(j==count)groups.Add(new List<Item>());
                var g=groups[j];
                g.Add(Items[at]);
                if(Fits())Walk(at+1);
                g.RemoveAt(g.Count-1);
                if(j==count)groups.RemoveAt(j);
            }
        }
        void Score(){
            var d=Screen;
            var bands=groups.OrderBy(g=>g.Average(i=>Outer(i))).ToList();
            var across=new Span[bands.Count];
            var shared=new int[bands.Count];
            long extent=Gap*(bands.Count-1);
            for(int j=0;j<bands.Count;j++){
                int minimum=0,cap=0,comfortable=0,reserve=0,limit=0;
                double mass=0;int compatible=Width;
                foreach(var win in bands[j]){
                    var t=Dimension(win,d,Columns);
                    minimum=Math.Max(minimum,t.Min);
                    comfortable=Math.Max(comfortable,t.Comfort);reserve=Math.Max(reserve,t.Reserve);
                    cap=Math.Max(cap,t.Max);limit=Math.Max(limit,t.Limit);
                    compatible=Math.Min(compatible,t.Limit);
                    mass+=Math.Sqrt(t.Weight);
                }
                across[j]=new Span(minimum,comfortable,cap,mass*mass/Math.Sqrt(bands[j].Count),reserve,limit);
                shared[j]=Math.Max(minimum,compatible);extent+=shared[j];
            }
            // A fixed frame determines the common edge of its whole column/row if
            // the neighboring tracks can absorb the rest. Do not leave thin slivers.
            if(extent>=Width)for(int j=0;j<bands.Count;j++){
                var band=across[j];
                if(shared[j]<band.Limit)across[j]=new Span(band.Min,band.Comfort,band.Max,band.Weight,band.Reserve,shared[j]);
            }
            if(!Allocate(across,Width,Gap,out int next))return;
            double score=0;
            var boxes=new Dictionary<Item,Box>();
            for(int j=0;j<bands.Count;j++){
                int span=across[j].Size;
                var members=bands[j].OrderBy(i=>Inner(i)).ThenBy(i=>Outer(i)).ToList();
                var along=members.Select(i=>Dimension(i,d,!Columns)).ToArray();
                if(!Allocate(along,Height,Gap,out int cursor))return;
                for(int k=0;k<members.Count;k++){
                    var win=members[k];var t=Dimension(win,d,Columns);
                    int size=Math.Min(span,t.Limit),length=along[k].Size;
                    int edge=next;
                    var r=Columns?new Box(Bounds.X+edge,Bounds.Y+cursor,size,length):
                        new Box(Bounds.X+cursor,Bounds.Y+edge,length,size);
                    if(!Bounds.Contains(r))return;
                    score+=Benefit(win,d,r)-Travel(win,r,d);
                    boxes[win]=r;
                    cursor+=length+Gap;
                }
                next+=span+Gap;
            }
            // A capped track may leave a hole alongside a taller neighbor. Prefer
            // orientations that put the constrained window in its own row or column.
            double slots=Bounds.Area;
            foreach(var b in boxes.Values)slots-=b.Area;
            score-=18*Math.Max(0,slots/Bounds.Area);
            var main=Items.FirstOrDefault(i=>i.Weight==8);
            if(main!=null){
                double biggest=boxes.Values.Max(r=>(double)r.Area);
                score-=2*Math.Max(0,1-boxes[main].Area/biggest);
            }
            bool fills=Gap==0&&slots==0;
            if(Best==null||(fills!=bestFills?fills:score>best+1e-6)){
                best=score;Best=boxes;bestFills=fills;
            }
        }
    }
    internal static Dictionary<Item,Box> Find(Layout layout,Display d,List<Item> windows,List<Box> available,int budget=650){
        if(windows.Count<1||windows.Count>120)return null;
        int gap=d.Px(layout.Gap);
        long total=windows.Sum(i=>i.Min(d).Area);
        // Keep the search bounded when many tiny windows or holes are present.
        var f=new Search{Screen=d,Gap=gap,budget=budget,Items=windows.OrderByDescending(i=>i.Min(d).Area)
            .ThenByDescending(i=>i.Weight).ThenBy(i=>i.Key,StringComparer.Ordinal).ToList()};
        foreach(var b in available.OrderByDescending(x=>x.Area).Take(4)){
            if(total>b.Area||windows.Any(i=>i.Min(d).W>b.W||i.Min(d).H>b.H))continue;
            f.Bounds=b;
            foreach(bool vertical in new[]{true,false}){
                f.Columns=vertical;f.attempts=f.visits=0;
                if(windows.Count<=10)f.Walk(0);else f.Regular();
            }
        }
        return f.Best;
    }
}
}
