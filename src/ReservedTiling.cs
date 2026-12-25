using System;
using System.Collections.Generic;
using System.Linq;

namespace Forma {
// The maximal free rectangles returned by Packing.Cut overlap one another. Taking just
// the largest one can leave an empty arm next to a pin or a user-drawn blank. Build
// disjoint regions, then let the regular row/column solver divide each populated region.
internal static class ReservedTiling {
    static IEnumerable<Box[]> Partitions(List<Box> free){
        var seen=new HashSet<string>();
        foreach(var seed in free.OrderByDescending(r=>r.Area).Take(6)){
            foreach(bool rows in new[]{true,false}){
                var cells=Packing.Cut(free,seed);
                var list=new List<Box>{seed};
                while(cells.Count>0&&list.Count<=12){
                    var next=cells.OrderByDescending(r=>rows?r.W:r.H).ThenByDescending(r=>r.Area).First();
                    list.Add(next);cells=Packing.Cut(cells,next);
                }
                if(cells.Count!=0)continue;
                var sorted=list.OrderByDescending(r=>r.Area).ThenBy(r=>r.Y).ThenBy(r=>r.X).ToArray();
                if(seen.Add(string.Join("|",sorted.Select(r=>r.X+","+r.Y+","+r.W+","+r.H))))yield return sorted;
            }
        }
    }
    public static Dictionary<Item,Box> Find(Layout layout,Display d,List<Item> windows,List<Box> free){
        if(layout.Gap!=0||free.Count<2||free.Count>16||windows.Count<2||windows.Count>120)return null;
        var minima=windows.ToDictionary(i=>i,i=>i.Min(d));
        bool Fits(Item i,Box r)=>minima[i].W<=r.W&&minima[i].H<=r.H;
        Dictionary<Item,Box> best=null;
        long area=0;double utility=double.NegativeInfinity;
        var cache=new Dictionary<Tuple<Box,string>,Dictionary<Item,Box>>();
        var id=windows.Select((item,n)=>new{item,n}).ToDictionary(x=>x.item,x=>x.n);
        foreach(var parts in Partitions(free)){
            var zones=parts.Where(r=>windows.Any(i=>Fits(i,r))).Take(windows.Count).ToArray();
            if(zones.Length<2||zones.Sum(r=>r.Area)<Math.Max(area,minima.Values.Sum(m=>m.Area)))continue;
            var items=windows.OrderBy(i=>zones.Count(z=>Fits(i,z))).ThenByDescending(i=>minima[i].Area)
                .ThenByDescending(i=>i.Weight).ThenBy(i=>i.Key,StringComparer.Ordinal).ToList();
            var groups=zones.Select(z=>new List<Item>()).ToArray();
            var used=new long[zones.Length];
            var load=new double[zones.Length];
            int attempts=0,visits=0;
            // Bound enumeration independently of the number of windows. Prefer assignments
            // that balance demand across regions and keep each window close to its old site.
            void Assign(int at,int empty){
                if(attempts>=(items.Count>8?6:42)||++visits>650||empty>items.Count-at)return;
                if(at==items.Count){
                    attempts++;
                    var plan=new Dictionary<Item,Box>();
                    for(int j=0;j<zones.Length;j++){
                        var group=groups[j];
                        var key=Tuple.Create(zones[j],string.Join(",",group.Select(i=>id[i])));
                        if(!cache.TryGetValue(key,out var sub)){
                            sub=AdaptiveTiling.Find(layout,d,group,new List<Box>{zones[j]},64);
                            cache[key]=sub;
                        }
                        if(sub==null)return;
                        foreach(var pair in sub)plan.Add(pair.Key,pair.Value);
                    }
                    long coverage=plan.Values.Sum(r=>r.Area);
                    if(coverage<area)return;
                    double score=plan.Sum(p=>AdaptiveTiling.Benefit(p.Key,d,p.Value)-AdaptiveTiling.Travel(p.Key,p.Value,d));
                    if(coverage>area||score>utility+.000001){area=coverage;utility=score;best=plan;}
                    return;
                }
                var i=items[at];long min=minima[i].Area;
                double demand=min*Math.Sqrt(Math.Max(1,i.Weight));
                var options=Enumerable.Range(0,zones.Length)
                    .Where(j=>Fits(i,zones[j])&&used[j]+min<=zones[j].Area&&(empty<items.Count-at||groups[j].Count==0))
                    .OrderBy(j=>(load[j]+demand)/zones[j].Area+AdaptiveTiling.Travel(i,zones[j],d)*.4).ToArray();
                foreach(int j in options){
                    var g=groups[j];g.Add(i);used[j]+=min;load[j]+=demand;
                    Assign(at+1,empty-(g.Count==1?1:0));
                    load[j]-=demand;used[j]-=min;g.RemoveAt(g.Count-1);
                }
            }
            Assign(0,zones.Length);
        }
        return best;
    }
}
}
