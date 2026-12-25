using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// Work in physical, half-open rectangles. Adjacent windows share the same boundary.
// Padding belongs to a user setting or a reserved rectangle, never to a profile.
internal static class EdgeFill {
    public static int Limit(Item i,Display d,bool width){
        if(!i.Resizable)return width?i.Rect.W:i.Rect.H;
        int limit=width?d.Work.W:d.Work.H;
        int hard=width?i.SystemMaxW:i.SystemMaxH;
        if(hard>0)limit=Math.Min(limit,d.Px(hard));
        if(i.Size.Calibrated)limit=Math.Min(limit,d.Px(width?i.Size.MaxW:i.Size.MaxH));
        else if(!width&&i.Purpose?.Id=="mux")limit=Math.Min(limit,d.Px(i.Purpose.Height));
        var min=i.Min(d);
        return Math.Max(width?min.W:min.H,limit);
    }
    // The union, not the sum, is needed when showing an existing desktop with overlaps.
    // Explicit blank rectangles count as intentional use of space.
    public static long Unused(Layout layout,Display d){
        var rects=layout.On(d).Where(i=>!i.Waiting).Select(i=>i.Rect)
            .Concat(layout.Blanks.Where(b=>b.Device==d.Id).Select(b=>b.Rect))
            .Select(b=>d.Work.Intersect(b)).Where(b=>b.Area>0).OrderBy(b=>b.Y).ToArray();
        var edges=rects.SelectMany(r=>new[]{r.X,r.R}).Distinct().OrderBy(x=>x).ToArray();
        long area=d.Work.Area;
        for(int n=1;n<edges.Length;n++){
            int start=edges[n-1],end=edges[n],bottom=d.Work.Y,coverage=0;
            foreach(var r in rects){
                if(r.R<=start||r.X>=end||r.B<=bottom)continue;
                coverage+=r.B-Math.Max(bottom,r.Y);bottom=r.B;
            }
            area-=(long)(end-start)*coverage;
        }
        return Math.Max(0,area);
    }
    static Box Stretch(Box b,Box bounds,List<Box> walls,int limit,bool horizontal){
        int start=horizontal?b.X:b.Y,stop=horizontal?b.R:b.B;
        if(stop-start>=limit)return b;
        int left=horizontal?bounds.X:bounds.Y,right=horizontal?bounds.R:bounds.B;
        foreach(var r in walls){
            if(horizontal?(b.B<=r.Y||b.Y>=r.B):(b.R<=r.X||b.X>=r.R))continue;
            int lo=horizontal?r.X:r.Y,hi=horizontal?r.R:r.B;
            if(hi<=start)left=Math.Max(left,hi);
            else if(lo>=stop)right=Math.Min(right,lo);
            else return b;
        }
        int length=Math.Min(right-left,limit);
        if(length<=stop-start)return b;
        int edge=Box.Limit(start,Math.Max(left,stop-length),Math.Min(start,right-length));
        return horizontal?new Box(edge,b.Y,length,b.H):new Box(b.X,edge,b.W,length);
    }
    // Handles irregular gaps next to pins and keep-out areas. Expanding in either order
    // is monotone: never displace a neighbor, cross an obstacle, or shrink the old frame.
    public static bool Extend(Layout layout,Display d,IEnumerable<Item> candidates){
        var on=layout.On(d).Where(i=>!i.Waiting).ToArray();
        int gap=d.Px(layout.Gap);
        var bounds=d.Work.Pad(-d.Px(layout.Margin));
        if(on.Length==0||bounds.Area==0)return false;
        if(gap==0&&on.Sum(i=>i.Rect.Area)>=bounds.Area)return false;
        var holes=layout.Blanks.Where(b=>b.Device==d.Id).Select(b=>b.Rect.Pad(gap)).ToList();
        bool changed=false;
        foreach(var i in candidates.Where(i=>i.Device==d.Id&&i.Resizable&&!i.Pin&&!i.Waiting)
            .OrderByDescending(i=>i.Weight).ThenBy(i=>i.Key,StringComparer.Ordinal)){
            Box current=i.Rect;
            if(!bounds.Contains(current)||current.Area<=0)continue;
            var walls=new List<Box>(holes);
            foreach(var other in on)if(other!=i)walls.Add(other.Rect.Pad(gap));
            if(walls.Any(r=>r.Overlaps(current)))continue;
            int width=Limit(i,d,true),height=Limit(i,d,false);
            var x=Stretch(Stretch(current,bounds,walls,width,true),bounds,walls,height,false);
            var y=Stretch(Stretch(current,bounds,walls,height,false),bounds,walls,width,true);
            var best=x.Area>y.Area||x.Area==y.Area&&i.Purpose?.PreferWidth==true?x:y;
            if(best.Area<=current.Area||!best.Contains(current)||walls.Any(r=>r.Overlaps(best)))continue;
            i.Rect=best;changed=true;
        }
        return changed;
    }
    // Produce a preview only. Never move windows while opening the advanced editor.
    public static bool Preview(Layout layout,Display only=null){
        if(layout.Margin!=0||layout.Gap!=0)return false;
        bool updated=false;
        foreach(var screen in layout.Screens){
            if(only!=null&&screen.Id!=only.Id)continue;
            var visible=layout.On(screen).Where(i=>!i.Waiting).ToList();
            if(visible.Count==0)continue;
            bool invalid=Packing.Check(layout,screen)!=null;
            if(!invalid&&Unused(layout,screen)==0)continue;
            var trial=layout.Copy();
            if(!invalid)Extend(trial,screen,trial.On(screen));
            long empty=Unused(trial,screen);
            // Legacy margins can strand a fixed-size application away from both edges.
            // Keep stable positions unless a new partition actually recovers room.
            if(invalid||empty>0){
                var rearranged=layout.Copy();
                if(Packing.Arrange(rearranged,screen,null,true)==null&&
                    visible.All(i=>!rearranged.Find(i.Key).Waiting)&&
                    (invalid||Unused(rearranged,screen)<empty))trial=rearranged;
                else if(invalid)continue;
            }
            if(Packing.Check(trial,screen)!=null||visible.Any(i=>trial.Find(i.Key).Waiting))continue;
            foreach(var original in visible){
                var next=trial.Find(original.Key);
                if(original.Rect.Equals(next.Rect))continue;
                original.Rect=next.Rect;updated=true;
            }
        }
        return updated;
    }
}
}
