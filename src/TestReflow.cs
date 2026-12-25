using System;
using System.Linq;
using System.Collections.Generic;

namespace Forma {
internal static partial class Tests {
    // Three asymmetric frames and a four-window portrait stack. These dimensions
    // include a single-height dashboard and an application with a fixed frame.
    internal static Layout ReflowExample(){
        var l=EdgeExample();var a=l.Screens[0];var b=l.Screens[1];
        var order=new[]{"qsim","dialog","edit","terminal","mux","board","note"};
        var rectangles=new[]{new Box(1086,0,1474,800),new Box(0,0,1086,1392),new Box(1086,800,1474,592),
            new Box(2560,0,1440,622),new Box(2560,622,1440,449),new Box(2747,1071,1097,617),new Box(2560,1695,1440,817)};
        for(int n=0;n<order.Length;n++){
            var i=l.Find(order[n]);i.Rect=rectangles[n];i.Device=n<3?a.Id:b.Id;i.Weight=n==0||n==5?8:2;
            i.Class="Example";i.Title=i.Key=="qsim"?"Example QSim":i.Key=="mux"?"Muxboard":i.Key;
            i.Fingerprint=Live.Hash(i.Title);
        }
        return l;
    }
    static void ReflowChecks(){
        var l=ReflowExample();var a=l.Screens[0];var b=l.Screens[1];
        Live AsLive(Item i)=>new Live{Key=i.Key,Title=i.Title,Exe=i.Exe,Class=i.Class,Device=i.Device,Rect=i.Rect,
            Resize=i.Resizable,Fingerprint=i.Fingerprint};
        var live=l.Items.Select(AsLive).ToDictionary(w=>w.Key);
        var slots=l.Items.Select(i=>ReturnSlot.Capture(i,live[i.Key],i.Rect)).ToList();
        var original=l.Items.ToDictionary(i=>i.Key,i=>i.Rect);
        ReflowPlan Step(string id,bool down){
            var w=live[id];w.Minimized=down;
            var d=l.Screen(w.Device);
            var plan=ReflowPlan.Build(l,d,slots,live,new Dictionary<string,Live>());
            if(!plan.Changed||plan.Deferred)throw new Exception("未处理状态变化 "+id);
            foreach(var pair in plan.Targets)pair.Key.Rect=pair.Value;
            slots.RemoveAll(q=>q.Device==d.Id);slots.AddRange(plan.Next);
            var shown=live.Values.Where(p=>!p.Minimized&&p.Device==d.Id).Select(p=>p.Rect).ToList();
            if(OverlapCount(shown)>0||shown.Any(r=>!d.Work.Contains(r)))throw new Exception("补位有冲突 "+id);
            return plan;
        }
        bool AtHome()=>live.Values.All(w=>w.Rect.Equals(original[w.Key]));
        Check(Step("edit",true).Targets.Count==1&&live["qsim"].Rect.Equals(new Box(1086,0,1474,1392))&&
            live["dialog"].Rect.Equals(original["dialog"]),"收起编辑器只让同列分析页向下延伸");
        Check(Step("edit",false).Targets.Count==1&&AtHome(),"编辑器回来时还原，其他六扇位置不漂移");
        var left=Step("dialog",true);
        Check(left.Targets.Count==2&&live["qsim"].Rect.Equals(new Box(0,0,2560,800))&&live["edit"].Rect.Equals(new Box(0,800,2560,592)),
            "一条边对应两扇窗口，一起向左扩展，保持原分界线");
        Step("dialog",false);
        Check(Step("board",true).Targets.Count==1&&live["note"].Rect.Y==1071&&live["mux"].Rect.Equals(original["mux"]),
            "固定尺寸的行情窗离开后由笔记向上补位，卡片高度不变");
        Step("board",false);
        Check(AtHome()&&l.Items.All(i=>i.Rect.Equals(original[i.Key])),"自动补位不会改写原布局");
        var stack=EdgeExample();QuickLayout.Promote(stack,stack.Screens[0],"qsim");Packing.ArrangeAll(stack);
        var card=stack.Find("mux");var bottom=stack.Find("terminal");
        var was=card.Rect;var vacated=bottom.Rect;stack.Items.Remove(bottom);
        ReflowGeometry.Fill(stack,b,new[]{vacated});
        Check(card.Rect.H==was.H&&card.Rect.B==b.Work.B&&EdgeFill.Unused(stack,b)==0&&Packing.Check(stack)==null,
            "底部终端离开后卡片只平移，上方笔记延展，竖屏无缝");
        var order=new[]{"edit","dialog","qsim"};
        int sequences=0;
        foreach(var first in order)foreach(var second in order.Where(x=>x!=first)){
            string third=order.First(x=>x!=first&&x!=second);
            foreach(var back in new[]{new[]{first,second,third},new[]{third,second,first},new[]{second,third,first}}){
                Step(first,true);Step(second,true);
                if(!live[third].Rect.Equals(a.Work))throw new Exception("单窗没有铺满");
                Step(third,true);
                foreach(string name in back)Step(name,false);
                if(!AtHome())throw new Exception("乱序恢复发生漂移");
                sequences++;
            }
        }
        Check(sequences==18,"连续收起三窗、全部隐藏、乱序还原 18 组不累计误差");
        var reserved=l.Copy();
        var gone=reserved.Find("edit");var keep=gone.Rect;reserved.Items.Remove(gone);
        reserved.Blanks.Add(new Blank{Device=a.Id,Rect=keep});
        ReflowGeometry.Fill(reserved,a,new[]{keep});
        Check(reserved.Items.All(i=>original[i.Key].Equals(i.Rect)),"手动保留区不被借走");
        reserved.Blanks.Clear();reserved.Find("qsim").Pin=true;ReflowGeometry.Fill(reserved,a,new[]{keep});
        Check(reserved.Find("qsim").Rect.Equals(original["qsim"]),"只有钉住的邻窗可补位时不强行移动");
        var measured=ReflowExample();var custom=measured.Find("board");
        var wind=new Live{Exe="wmain",Class="TMasterForm",Title="Example",Key=custom.Key,Device=b.Id,Resize=true,Rect=new Box(2557,1065,1443,889)};
        var atStart=measured.Items.ToDictionary(i=>i.Key,AsLive);
        atStart["board"]=wind;atStart["note"].Rect=new Box(2560,1953,1440,559);
        var frames=measured.Items.Select(i=>ReturnSlot.Capture(i,atStart[i.Key],atStart[i.Key].Rect)).ToList();
        WindowUse.RefreshProfile(custom,wind);
        Check(LocalWindows.CustomFrame(wind.Exe,wind.Class)&&!LocalWindows.CustomFrame(wind.Exe,"ToolWindow")&&
            custom.Size.MinW==960&&custom.Size.MinH==600,"自绘行情主窗按真实最小尺寸处理，其他工具窗不受影响");
        atStart["note"].Minimized=true;
        var around=ReflowPlan.Build(measured,b,frames,atStart,new Dictionary<string,Live>());
        Check(!around.Deferred&&around.Targets[wind].Equals(new Box(2560,1071,1440,1441)),
            "自绘边框超出三像素并与看板相交六像素时，只修正活动侧的微小误差");
        var rand=new Random(330025);
        int rounds=0;
        for(int trial=0;trial<216;trial++){
            int n=2+trial%8;
            var d=new Display{Id="S",Name="S",Dpi=96+24*(trial%3),Work=new Box(-2695,-256,2677,1581)};
            var scene=new Layout{Screens=new List<Display>{d},Gap=trial%4==0?6:0,Margin=trial%5==0?9:0};
            for(int j=0;j<n;j++)scene.Items.Add(new Item{Key="frame"+j,Exe="Fixture",Device="S",Rect=new Box(-1650,100,570,360),
                Size=new Profile{MinW=360,MinH=240},Weight=j==0?8:1<<(j%3)});
            if(Packing.ArrangeAll(scene)!=null||scene.Items.Any(i=>i.Waiting))throw new Exception("自动补位基准不可行");
            var before=scene.Copy();var holes=new List<Box>();
            foreach(var tile in scene.Items.ToArray()){
                if(rand.Next(3)==0){holes.Add(tile.Rect);scene.Items.Remove(tile);}
                else if(rand.Next(5)==0)tile.Pin=true;
            }
            ReflowGeometry.Fill(scene,d,holes);
            if(Packing.Check(scene)!=null||scene.Items.Any(t=>!t.Rect.Contains(before.Find(t.Key).Rect)||
                   t.Pin&&!t.Rect.Equals(before.Find(t.Key).Rect)||!d.Work.Pad(-d.Px(scene.Margin)).Contains(t.Rect)||
                   scene.Items.Any(other=>other!=t&&t.Rect.Pad(d.Px(scene.Gap)).Overlaps(other.Rect))))
                throw new Exception("补位越界、位移或破坏间距 "+trial);
            rounds++;
        }
        Check(rounds==216,"216 组局部补位保留钉住窗口、原有内容区、负坐标、缩放和手动间距");
        var noteSlot=slots.Single(z=>z.Key=="note");
        var cloned=l.Copy();cloned.Find("note").Class="WindowsForms10.Window.8.app.0.example1";
        var newNote=AsLive(l.Find("note"));newNote.Key="another-instance";newNote.Class="WindowsForms10.Window.8.app.0.example2";
        Check(ReflowPlan.Replacements(cloned,new[]{noteSlot},new[]{newNote}).Count==1,
            "重新启动 WinForms 窗口后允许类名末尾的进程标识发生变化");
        var slot=slots.Single(z=>z.Key=="qsim");
        var older=live["qsim"];live.Remove("qsim");
        var away=ReflowPlan.Build(l,a,slots,live,new Dictionary<string,Live>());
        Check(away.Changed&&away.Next.Single(z=>z.Key=="qsim").Closed&&away.Targets.Count==1,"关闭和最小化使用同一套局部补位");
        Live Browser(string key,string title)=>new Live{Key=key,Title=title,Fingerprint=Live.Hash(title),Class=older.Class,Exe=older.Exe,Device="A",Resize=true,Rect=older.Rect};
        var reopened=Browser("fresh","QSim · Other analysis");
        var irrelevant=Browser("other","Muxboard");
        var match=ReflowPlan.Replacements(l,new[]{slot},new[]{irrelevant,reopened});
        Check(ReflowPlan.Replacements(l,new[]{slot},new[]{reopened},(id,w)=>false).Count==0,
            "关闭前已经存在的同类窗口不被当成重开的窗口");
        Check(match.Count==1&&match["qsim"]==reopened,"同一浏览器重开分析页，卡片页不会占错位置");
        Check(ReflowPlan.Replacements(l,new[]{slot},new[]{reopened,Browser("new2",reopened.Title)}).Count==0,
            "同用途窗口有歧义时放弃自动匹配");
        Check(ReflowPlan.Replacements(l,new[]{slot},new[]{Browser("other2","新标签页")}).Count==0,
            "新标签页不被当成关闭的分析窗口");
        live["edit"].Rect=away.Targets[live["edit"]];
        var backPlan=ReflowPlan.Build(l,a,away.Next,live,match);
        Check(!backPlan.Deferred&&backPlan.Rebound.Count==1&&backPlan.Targets[live["edit"]].Equals(original["edit"]),
            "关闭重开并更换句柄后仍归还借出的空间");
    }
}
}
