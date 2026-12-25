using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
namespace Forma {
internal static partial class Tests {
    static Layout Fixture(int n,bool dense=false){
        var row=new Display{Work=new Box(0,0,2560,1392),Id="A",Name="A",Label="横",Primary=true};
        var col=new Display{Work=new Box(2560,0,1440,2512),Id="B",Name="B",Label="竖"};
        var l=new Layout{Screens=new List<Display>{row,col},Dense=dense};
        for(int k=0;k<n;k++){
            int j=k<7?new[]{0,5,1,4,2,6,3}[k]:k;
            bool land=j<4||j>6&&j%2==1;
            var i=new Item{Key="K"+j,Device=land?"A":"B",Exe=j==5?"Codex":"Test",Weight=j<7?new[]{8,2,2,1,1,8,2}[j]:1};
            i.Size=Profile.For(j==4?"Chrome":j==5?"ChatGPT":j==6?"Folio":"Code",j==4?"Muxboard":"");i.Size.Wide=j==2||j==4;
            if(j==4)i.Purpose=WindowUse.For("mux");
            i.Rect=j<4?new Box(j%2*1280,j/2*696,1280,696):j<7?new Box(2560,j==4?0:j==5?626:1874,1440,j==5?1248:626):new Box(land?900:2700,500,880,420);
            l.Items.Add(i);
        }
        return l;
    }
    static partial void Geometry(string[] args){
        if(!args.Contains("geometry"))return;
        var timer=Stopwatch.StartNew();long slow=0;
        int tested=0,refused=0;
        foreach(int n in new[]{1,3,7,8,9,10,11,12,20,40,100}){
            foreach(bool dense in new[]{false,true}){
                var l=Fixture(n,dense);var then=timer.ElapsedMilliseconds;
                var err=Packing.ArrangeAll(l);long ms=timer.ElapsedMilliseconds-then;
                slow=Math.Max(slow,ms);
                if(err!=null||Packing.Check(l)!=null)throw new Exception("Invalid sample "+n);
                Log(n+" 窗 "+(dense?"多放":"主力")+" 可见 "+l.Items.Count(i=>!i.Waiting)+" 主位 "+l.Find("K0").Rect+" 耗时 "+ms+" ms");
                if(n<=7&&l.Items.Any(i=>i.Waiting))throw new Exception("常规窗口数不应进待切换。");
                tested++;
            }
        }
        int loops=args.Contains("long")?480:60;
        var rng=new Random(20261224);
        for(int sample=0;sample<loops;sample++){
            var l=Fixture(rng.Next(2,32),rng.Next(2)==0);
            l.Margin=rng.Next(0,44);l.Gap=rng.Next(0,32);
            l.Remap(new List<Display>{new Display{Id="A",Name="A",Work=new Box(0,0,rng.Next(1650,3950),rng.Next(940,2150)),Dpi=96+24*rng.Next(0,3),Primary=true},new Display{Id="B",Name="B",Work=new Box(-1570,-335,1570,2600),Dpi=rng.Next(2)==0?96:120}});
            foreach(var d in l.Screens){
                foreach(var i in l.On(d)){
                    i.Size.MinW=rng.Next(345,955);i.Size.MinH=rng.Next(238,590);
                    i.Size.MaxW=rng.Next(1060,1680);i.Size.MaxH=rng.Next(830,1450);
                    i.Must=rng.Next(24)==0;i.Manual=rng.Next(4)==0;
                    if(i.Weight!=8)i.Weight=1<<rng.Next(3);
                }
                for(int j=0;j<rng.Next(0,4);j++){
                    var b=new Box(d.Work.X+rng.Next(d.Work.W),d.Work.Y+rng.Next(d.Work.H),rng.Next(55,670),rng.Next(36,415)).Inside(d.Work);
                    l.Blanks.Add(new Blank{Device=d.Id,Rect=b});
                }
            }
            var before=l.Copy();var err=Packing.ArrangeAll(l);
            if(err!=null){refused++;continue;}
            if(Packing.Check(l)!=null)throw new Exception("非法布局 "+sample);
            var pin=l.Items.First(x=>!x.Waiting);pin.Pin=true;var rect=pin.Rect;
            var issue=Packing.ArrangeAll(l,true);
            if(issue==null&&(Packing.Check(l)!=null||!pin.Rect.Equals(rect)))throw new Exception("钉住失效");
            bool again=Packing.ArrangeAll(before)==null;
            if(!again||!before.Items.First(i=>i.Key==pin.Key).Rect.Equals(rect))throw new Exception("相同输入不一致");
            tested++;
        }
        Check(tested>loops*.75,"几何约束 "+tested+" 组合法，"+refused+" 组拒绝非法计划，含负坐标、混合缩放、多留白、固定和跨屏。");
        var test=Fixture(7);
        Packing.ArrangeAll(test);var first=test.Find("K0");
        var unchanged=test.On(test.Screens[1]).Select(x=>x.Rect).ToArray();
        var upgrade=test.Find("K3");long tiny=upgrade.Rect.Area;
        string msg=Packing.ChangeWeight(test,upgrade,4);
        Check(msg==null&&upgrade.Rect.Area>=tiny&&unchanged.SequenceEqual(test.On(test.Screens[1]).Select(x=>x.Rect)),"单屏提档后不缩小，其他屏幕坐标不变 "+msg);
        var removed=test.Items.Last();removed.Must=true;
        test.Blanks.Add(new Blank{Device="A",Rect=test.Screens[0].Work});
        Check(Packing.Arrange(test,test.Screens[0])!=null,"强制占满保留区拒绝排版");
        var identity=new Item{Key="code",Exe="Code",Pattern="示例"};
        Check(Session.Matches(identity,new[]{new Live{Key="a",Exe="Code",Title="条目"},new Live{Key="b",Exe="Code",Title="示例条目"}}).Single().Key=="b","稳定标题片段绑定");
        var map=new Data();map.Use("A");map.Active=Fixture(4);map.History.Add(new Snapshot());map.Scenes["开发"]=Fixture(3);
        map.Use("B");
        Check(map.Active.Items.Count==0&&map.History.Count==0&&map.Scenes.Count==0,"第二个虚拟桌面不继承第一个桌面的操作记录");
        map.Active=Fixture(2);map.Use("A");
        Check(map.Active.Items.Count==4&&map.History.Count==1&&map.Scenes.ContainsKey("开发"),"切回原桌面找回独立场景、布局和撤销");
        PolicyChecks();
        Log("总用时 "+timer.ElapsedMilliseconds+" ms，标准样例最长 "+slow+" ms");
    }
}
}
