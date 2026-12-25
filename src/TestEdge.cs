using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace Forma {
internal static partial class Tests {
    // An anonymized reproduction of the two monitors. Wind has a fixed-size frame,
    // the analysis page had a 1100 DIP browser cap, and the two left tiles can overlap.
    internal static Layout EdgeExample(bool overlap=false){
        var l=Fixture(0);
        void Add(string exe,string use,int weight,int x,int y,int w,int h){
            var screen=l.Screens[x>=2560?1:0];
            var win=new Live{Exe=exe,Title=use,Key=use,Device=screen.Id,Resize=use!="board",Rect=new Box(x,y,w,h)};
            var i=Item.From(win,screen,Profile.For(exe,use=="mux"?"Muxboard":""));
            i.Purpose=WindowUse.For(use);i.Weight=weight;l.Items.Add(i);
        }
        Add("wmain","board",2,20,20,1097,617);
        Add("Code","edit",2,20,overlap?636:653,1062,736);
        Add("chrome","qsim",overlap?1:8,1133,146,1407,1100);
        Add("ChatGPT","dialog",8,2616,20,1328,854);
        Add("Folio5","note",2,2600,890,1360,659);
        Add("chrome","mux",1,2580,1565,1400,448);
        Add("Xshell","terminal",2,2580,2029,1400,463);
        return l;
    }
    static void EdgeChecks(){
        bool Full(Layout l)=>Packing.Check(l)==null&&l.Items.All(i=>!i.Waiting)
            &&l.Screens.All(d=>EdgeFill.Unused(l,d)==0);
        var split=EdgeExample();
        Check(split.Gap==0&&split.Margin==0,"新布局默认零外边距、零窗口间距");
        var quick=QuickLayout.Solve(split,"edit",out var error);
        Check(error==null&&Full(quick)&&quick.Find("qsim").Rect.Equals(new Box(1097,0,1463,1392))&&
            quick.Find("board").Rect.Equals(new Box(0,0,1097,617))&&quick.Find("edit").Rect.Equals(new Box(0,617,1097,775))&&
            quick.Find("mux").Rect.W==1440&&quick.Find("mux").Rect.H<=456,"七窗双屏无缝，固定 Wind 和编辑器共边，QSim 贴满整列，Muxboard 只显示卡片");
        foreach(bool overlap in new[]{false,true}){
            var preview=EdgeExample(overlap);
            Check(EdgeFill.Preview(preview)&&Full(preview)&&!EdgeFill.Preview(preview),
                "精细布局修复"+(overlap?"原来的一像素重叠":"旧版的边距和居中空带")+"，重复预览不漂移");
        }
        Layout Simple(int count){
            var l=Fixture(0);l.Screens.RemoveAt(1);
            for(int n=0;n<count;n++)l.Items.Add(new Item{Device="A",Key="sample"+n,Exe="Window",Rect=new Box(n*170,70,810,500),
                Weight=n==0?8:1<<(n%3),Size=new Profile{MinW=320,MinH=210}});
            return l;
        }
        var random=new Random(2512);
        for(int n=0;n<96;n++){
            var l=Simple(1+n%8);var d=l.Screens[0];
            d.Dpi=96+24*(n%3);
            d.Work=new Box(-3701,-219,random.Next(1921,3440),random.Next(1201,2150));
            foreach(var i in l.Items)i.Rect=new Box(d.Work.X+random.Next(d.Work.W),random.Next(d.Work.H)+d.Work.Y,780,460).Inside(d.Work);
            if(Packing.ArrangeAll(l)!=null||!Full(l)||l.Items.Sum(i=>i.Rect.Area)!=d.Work.Area)
                throw new Exception("可伸缩窗口未铺满 "+n+" "+d.Work);
        }
        Check(true,"96 组单窗至八窗在不同缩放、负坐标与奇数尺寸下没有遗漏一像素");
        var across=Simple(6);
        across.Screens[0].Work=new Box(0,0,1920,1080);
        across.Screens.Add(new Display{Id="B",Name="B",Work=new Box(1920,0,1920,1080)});
        foreach(var item in across.Items){item.Size.MinW=950;item.Size.MinH=500;}
        across.Dense=true;
        Check(Packing.ArrangeAll(across,true)==null&&Full(across)&&across.On(across.Screens[1]).Count()==2,
            "精细布局可让第二块屏重新分配已铺满的区域，容纳多扇待切换窗口");
        var padded=Simple(2);padded.Gap=8;padded.Margin=12;
        var frame=padded.Screens[0].Work.Pad(-12);
        Check(Packing.ArrangeAll(padded)==null&&padded.Items.All(i=>frame.Contains(i.Rect))&&
            padded.Items.Sum(i=>i.Rect.Area)==frame.Area-8*(padded.Items[0].Rect.H==frame.H?frame.H:frame.W)&&!EdgeFill.Preview(padded),
            "手动设置的外边距和窗口间距仍有效");
        var caps=Simple(1);var limited=caps.Items[0];
        limited.SystemMaxH=810;limited.SystemMaxW=1260;
        Check(Packing.ArrangeAll(caps)==null&&limited.Rect.Equals(new Box(0,0,1260,810)),"遵守应用最大尺寸，不将应用居中留出两条空带");
        limited.SystemMaxH=1150;limited.SystemMaxW=1800;
        var stamp=QuickLayout.Signature(caps);limited.SystemMaxW=1590;
        Check(QuickLayout.Signature(caps)!=stamp,"超过旧偏好尺寸的系统上限变化仍会触发重新排版");
        limited.SystemMaxW=limited.SystemMaxH=0;limited.Size.Calibrated=true;
        Check(Packing.ArrangeAll(caps)==null&&limited.Rect.Equals(new Box(0,0,limited.Size.MaxW,limited.Size.MaxH)),"遵守用户校准的最大尺寸");
        limited.Size.Calibrated=false;limited.Purpose=WindowUse.For("mux");
        Check(Packing.ArrangeAll(caps)==null&&limited.Rect.Equals(new Box(0,0,2560,456)),"只剩卡片时靠上铺满宽度，不拉高卡片");
        var pinned=Simple(3);var pin=pinned.Items[0];pin.Pin=true;var fixedBox=pin.Rect=new Box(0,0,1000,1392);
        Check(Packing.ArrangeAll(pinned)==null&&Full(pinned)&&pin.Rect.Equals(fixedBox),"固定窗口位置不变，剩余区域贴边填满");
        var counts=Simple(2);
        counts.Items[0].Rect=counts.Items[1].Rect=new Box(0,0,1000,800);
        counts.Blanks.Add(new Blank{Device="A",Rect=new Box(800,0,400,800)});
        Check(EdgeFill.Unused(counts,counts.Screens[0])==2560L*1392-1200L*800,"重叠和框选区域按并集计算剩余面积");
        var dir=Path.Combine(Folder,"旧间距迁移");
        Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"布局.json");
        File.WriteAllText(file,@"{""Version"":1,""Workspaces"":{""D"":{""Active"":{""Gap"":16,""Margin"":20,""QuickStamp"":""old"",""Blanks"":[{""Device"":""A"",""Rect"":{""W"":640,""H"":300}}]},""Scenes"":{""saved"":{""Gap"":16,""Margin"":20}}},""E"":{""Active"":{""Gap"":5,""Margin"":9}}}}");
        var store=new Store(dir);var data=store.Current;data.Use("D");
        Check(store.NeedsUpgrade&&data.Active.Gap==0&&data.Active.Margin==0&&data.Active.QuickStamp==null&&
            data.Active.Blanks.Single().Rect.Area==640*300&&data.Scenes["saved"].Margin==20&&
            data.Workspaces["E"].Active.Gap==5&&data.Workspaces["E"].Active.Margin==9,"只升级旧版活动布局的默认间距，保留留白、保存场景和自定义间距");
        data.Active.Gap=16;data.Active.Margin=20;store.Save();var reload=new Store(dir);reload.Current.Use("D");
        Check(!reload.NeedsUpgrade&&reload.Current.Active.Margin==20&&reload.Current.Active.Gap==16,"用户重新指定相同数值也不会二次迁移");
        void BlankTest(Box hole,int n){
            var l=Simple(n);l.Blanks.Add(new Blank{Device="A",Rect=hole});
            var issue=Packing.ArrangeAll(l);
            Check(issue==null&&Full(l)&&l.Blanks.Single().Rect.Equals(hole)&&l.Items.Sum(i=>i.Rect.Area)==2560L*1392-hole.Area,
                "只保留框选区域 "+hole.X+","+hole.Y+" "+hole+"，其他空白 "+EdgeFill.Unused(l,l.Screens[0]));
        }
        BlankTest(new Box(0,0,409,1392),3);
        BlankTest(new Box(0,0,423,301),2);
        BlankTest(new Box(991,476,510,406),4);
        BlankTest(new Box(850,0,447,1392),5);
        var two=Simple(5);
        two.Blanks.Add(new Blank{Device="A",Rect=new Box(0,0,560,535)});
        two.Blanks.Add(new Blank{Device="A",Rect=new Box(2070,950,490,442)});
        Check(Packing.ArrangeAll(two)==null&&Full(two),"两块对角留白只占用各自的框选面积");
        var center=Simple(6);
        var obstacle=center.Items[2];obstacle.Pin=true;
        var locked=obstacle.Rect=new Box(892,402,780,490);
        Check(Packing.ArrangeAll(center)==null&&Full(center)&&obstacle.Rect.Equals(locked),"中间窗口钉住，周边五窗贴边铺满");
        var hidden=EdgeExample(true);var sleeper=hidden.Find("terminal");sleeper.Waiting=true;
        var priorPos=sleeper.Rect;
        Check(EdgeFill.Preview(hidden)&&sleeper.Waiting&&priorPos.Equals(sleeper.Rect)&&hidden.Screens.All(d=>EdgeFill.Unused(hidden,d)==0),
            "原来收起的窗口保持原状态，预览只填充可见窗口");
        var invalid=EdgeExample(true);invalid.Find("board").Pin=invalid.Find("edit").Pin=true;
        var saved=invalid.On(invalid.Screens[0]).Select(w=>w.Rect).ToArray();
        EdgeFill.Preview(invalid);
        Check(Packing.Check(invalid)!=null&&saved.SequenceEqual(invalid.On(invalid.Screens[0]).Select(w=>w.Rect)),
            "固定位置互相冲突时保留原位和提示，避免覆盖用户设置");
    }
}
}
