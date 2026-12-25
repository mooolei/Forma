using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
namespace Forma {
internal static partial class Tests {
    static void BalanceChecks(){
        Layout TestCase(int count,bool mixed){
            var l=Fixture(0);
            var names=new[]{"chrome","Code","Code","Xshell","ChatGPT","chrome","Folio5","Xshell","Code","Code","Xshell","Xshell"};
            for(int n=0;n<count;n++){
                var title=n==0?"QSim":n==5?"Muxboard":"Example "+n;
                var w=new Live{Exe=mixed?names[n%names.Length]:"Window",Title=mixed?title:"Example "+n,Key=n.ToString("D2"),Device="A",
                    Rect=new Box(300,180,1160,715),Resize=true};
                var i=Item.From(w,l.Screens[0],Profile.For(w.Exe,w.Title));
                WindowUse.Context(w,out string id);i.Purpose=WindowUse.For(id);
                l.Items.Add(i);
            }
            QuickLayout.Promote(l,l.Screens[0],"00");
            return l;
        }
        foreach(var mixed in new[]{false,true}){
            foreach(int count in new[]{4,6,7,9,10,12,15,24}){
                var l=TestCase(count,mixed);
                var timer=Stopwatch.StartNew();
                var result=QuickLayout.Solve(l,"00",out var reason);
                string spread=string.Join(" + ",result.Screens.Select(d=>result.On(d).Count(i=>!i.Waiting)));
                Log((mixed?"多用途 ":"同类 ")+count+" 窗 "+spread+" 计算 "+timer.ElapsedMilliseconds+" ms 主位 "+result.Find("00").Rect+" "+(reason??""));
                if((!mixed||count<=15)&&reason!=null)throw new Exception("有可行的布局却未找到 "+count+" "+reason);
                if(reason!=null)continue;
                if(result.Items.Count!=count||result.Items.Any(i=>i.Waiting)||Packing.Check(result)!=null)
                    throw new Exception("重叠、丢失或越界");
                var again=result.Copy();
                foreach(var d in again.Screens)QuickLayout.Promote(again,d,"00");
                var repeated=QuickLayout.Solve(again,"00",out var issue);
                int drift=repeated.Items.Count(i=>i.Rect.Diff(result.Find(i.Key).Rect)>2);
                if(drift>0||issue!=null)throw new Exception("再次整理时改变了 "+drift+" 个窗口 "+issue);
                if(count==7&&mixed){
                    var selected=result.Find("01");var stamp=result.QuickStamp;
                    selected.Rect=new Box(110,130,900,530);
                    Check(stamp!=QuickLayout.Signature(result),"手动移动后重新求解，旧的分屏结果不会复用");
                }
            }
        }
        Check(true,"两类窗口集合重复排版不漂移，常规同类窗口 24 扇可放下");
        var lockTest=TestCase(6,true);var locked=lockTest.Find("03");locked.LockScreen=true;
        var anchor=lockTest.Find("02");anchor.Pin=true;anchor.Rect=new Box(70,70,980,620);
        var safe=QuickLayout.Solve(lockTest,"00",out var error);
        Check(error==null&&safe.Find("03").Device==locked.Device&&safe.Find("02").Rect.Equals(anchor.Rect)&&Packing.Check(safe)==null,
            "均衡时尊重位置和屏幕锁定 "+error);
        var crowded=TestCase(12,true);
        foreach(var d in crowded.Screens)crowded.Blanks.Add(new Blank{Device=d.Id,Rect=d.Work});
        QuickLayout.Solve(crowded,"00",out error);
        Check(!string.IsNullOrEmpty(error),"没有空间时不生成会强行叠放的计划");
    }
}
}
