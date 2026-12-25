using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// Describe every expansion in coordinates where the common edge moves to the
// right. Reflecting and transposing back uses the exact same integral edge.
internal static class ReflowGeometry {
    static Box Map(Box r,bool vertical,bool reverse){
        if(vertical)r=new Box(r.Y,r.X,r.H,r.W);
        if(reverse)r.X=-r.R;
        return r;
    }
    static Box Unmap(Box r,bool vertical,bool reverse){
        if(reverse)r.X=-r.R;
        return vertical?new Box(r.Y,r.X,r.H,r.W):r;
    }
    sealed class Option {
        internal Item Edge,Donor;
        internal Box Frame,Behind;
        internal long Area;
        internal int Cost;
        // A single neighboring edge wins ties. Prefer a stationary upper-left
        // corner so the content under the pointer stays put when possible.
        internal bool Better(Option prior){
            if(prior==null||Area!=prior.Area)return prior==null||Area>prior.Area;
            if(Cost!=prior.Cost)return Cost<prior.Cost;
            if(Edge.Weight!=prior.Edge.Weight)return Edge.Weight>prior.Edge.Weight;
            return string.CompareOrdinal(Edge.Key,prior.Edge.Key)<0;
        }
    }
    // Operates on one monitor's scratch copy only. It never promotes, hides,
    // exchanges or changes the screen of an item. Unusable gaps can remain.
    public static void Fill(Layout layout,Display screen,IList<Box> holes){
        if(holes.Count==0)return;
        var items=layout.On(screen).Where(i=>!i.Waiting).ToArray();
        var bounds=screen.Work.Pad(-screen.Px(layout.Margin));
        int gap=screen.Px(layout.Gap);
        var blanks=layout.Blanks.Where(b=>b.Device==screen.Id).Select(b=>b.Rect).ToArray();
        if(items.Length==0||bounds.Area==0)return;
        var frames=new Box[items.Length];
        for(int step=0;step<items.Length*4;step++){
            Option best=null;
            for(int side=0;side<4;side++){
                bool vertical=side%2==1,reverse=side>=2;
                Box Project(Box b)=>Map(b,vertical,reverse);
                Box Back(Box b)=>Unmap(b,vertical,reverse);
                var vacant=holes.Select(Project).ToArray();
                var walls=blanks.Select(Project).ToArray();
                var limit=Project(bounds);
                for(int j=0;j<items.Length;j++)frames[j]=Project(items[j].Rect);
                for(int j=0;j<items.Length;j++){
                    var i=items[j];var b=frames[j];
                    if(i.Pin||!limit.Contains(b))continue;
                    int end=limit.R;
                    void Block(Box wall){
                        if(wall.Y-gap<b.B&&wall.B+gap>b.Y&&wall.X>=b.R)end=Math.Min(end,wall.X-gap);
                    }
                    foreach(var w in walls)Block(w);
                    for(int k=0;k<frames.Length;k++)if(k!=j)Block(frames[k]);
                    if(end<=b.R)continue;
                    // Only reclaim a newly vacated strip, not arbitrary old free space.
                    int last=b.R;
                    foreach(var h in vacant)if(h.X<end&&h.R>last&&h.Y<b.B&&h.B>b.Y)last=h.R;
                    int room=Math.Min(end,last)-b.R;
                    if(room<=0)continue;
                    int allow=i.Resizable?Math.Max(0,EdgeFill.Limit(i,screen,!vertical)-b.W):0;
                    void Consider(int grow,Item donor,Box behind,int shift){
                        int add=grow+shift;
                        if(add<=0)return;
                        var strip=new Box(b.R,b.Y,add,b.H);
                        long covered=0;
                        foreach(var h in vacant)covered+=strip.Intersect(h).Area;
                        if(covered<=0)return;
                        var option=new Option{Edge=i,Frame=Back(new Box(b.X+shift,b.Y,b.W+grow,b.H)),
                            Area=covered,Cost=(donor==null?0:4)+(reverse?1:0),
                            Donor=donor,Behind=donor==null?default:Back(new Box(behind.X,behind.Y,behind.W+shift,behind.H))};
                        if(option.Better(best))best=option;
                    }
                    Consider(Math.Min(room,allow),null,default,0);
                    if(allow>=room)continue;
                    // A shallow dashboard can slide as one piece while its neighbor
                    // takes the extra height. Never stretch the cards to fill a gap.
                    for(int k=0;k<items.Length;k++){
                        var behind=frames[k];var donor=items[k];
                        if(behind.R+gap!=b.X||behind.Y!=b.Y||behind.H!=b.H||!limit.Contains(behind)||
                            donor.Pin||!donor.Resizable)continue;
                        int more=EdgeFill.Limit(donor,screen,!vertical)-behind.W;
                        if(more<=0)continue;
                        int slide=Math.Min(room,more);
                        Consider(Math.Min(allow,room-slide),donor,behind,slide);
                    }
                }
            }
            if(best==null)break;
            best.Edge.Rect=best.Frame;
            if(best.Donor!=null)best.Donor.Rect=best.Behind;
        }
    }
}
}
