using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace Forma {
internal static partial class Tests {
    // Read-only. Never move the user's windows or save from this session.
    static void Preflight(){
        var src=new Store(Program.Root);
        var s=new Session(src);
        var d=s.Data;
        var copy=s.Current();int band=0;
        Check(src.Warning==""&&s.CorrectSpace&&d.Hotkeys.Length==4,"本机布局读取，桌面标识和四个快捷键");
        Check(d.Pending==null,"当前桌面没有未完成的布局");
        Check(Desktops.CurrentId()==""||d.Space==Desktops.CurrentId(),"只读识别当前 Windows 桌面");
        Log("记忆位置 "+d.Smart.PlaceNew+"，未添加小窗聚焦 "+d.Smart.FocusNew+"，总暂停 "+d.Smart.Paused);
        Log("已有布局 "+d.Active.Items.Count+" 项，目前仍匹配 "+copy.Items.Count+" 项，历史 "+d.History.Count+"，场景 "+d.Scenes.Count);
        foreach(var item in d.Active.Items){
            var l=s.Get(item.Key);
            if(l==null){Log(item.Exe+" 已关闭或不在当前桌面");continue;}
            var mon=copy.Screen(l.Device);
            var goal=FocusGeometry.Target(copy,mon,l.Rect,l.Key,new Box[0],d.Focus.Size,true,copy.Find(l.Key)?.Purpose?.Id);
            bool can=IntentPolicy.CanAuto(item,d.Page)&&!l.Maximized&&!l.Minimized&&!l.Top&&Native.Ready(l)&&!Native.IsTemporary(l.Handle)&&!Native.IsFull(l.Handle);
            if(can&&goal.Area>0)band++;
            Log(mon.Caption+" "+item.Exe+"  "+l.Rect+"  "+(can?(goal.Area>0?"→ "+goal:"保持"):"暂不接管")+"  基础位置差 "+item.Rect.Diff(l.Rect)+" px");
        }
        Log("当前可自动聚焦 "+band+" 项，当前已展开 "+d.Zooms.Count+" 项，启用 "+d.Focus.Enabled+"，动画 "+d.Focus.Animate+"，系统动画 "+Native.MotionAllowed());
    }
    static void PolicyChecks(){
        using(var signals=new Activity(IntPtr.Zero)){
            var h=new IntPtr(1);var p=new Native.P{X=20,Y=44};
            int count=0;
            Interaction Read(int time,bool blocked=false,bool inside=true)=>signals.Analyze(h,time,(uint)time,p,blocked,inside,out count);
            Read(1);p.X++;
            Check(Read(61)==Interaction.Quiet,"鼠标经过忽略");
            signals.Push(1,83,h,p);
            Read(99,true);
            signals.Push(2,110,h,p);
            Check(Read(120)==Interaction.Click&&Read(150)==Interaction.Quiet&&Read(225)==Interaction.Editing,"点击后不误判为输入，后续活动进入输入模式");
            signals.Push(1,270,h,p);p.Y+=10;Read(300,true);p.Y-=10;signals.Push(2,318,h,p);
            Check(Read(330)==Interaction.Quiet,"拖选即使回到同一点也不误触");
            for(int j=0;j<3;j++)signals.Push(0x400,360+j,h,p);
            Check(Read(380)==Interaction.Reading&&count==3,"同一轮快速滚动累积计数");
            signals.Push(0x400,420,h,p);
            Check(Read(440,false,false)==Interaction.Quiet&&Read(470,true)==Interaction.Blocked&&Read(510)==Interaction.Quiet,"忽略非内容区域滚动及快捷键松开");
            h=new IntPtr(2);
            Check(Read(660)==Interaction.Quiet,"新焦点不继承上一个窗口的输入");
        }
        var opt=new FocusSettings();
        var policy=new IntentPolicy(()=>opt);
        var start=new DateTime(2026,1,1);
        FocusRequest Send(int ms,Interaction action=Interaction.Quiet,string key="A")=>policy.Evaluate(key,action,start.AddMilliseconds(ms));
        Check(Send(0,Interaction.Click)==FocusRequest.None&&Send(520)==FocusRequest.None,"单击和停留不放大");
        Check(Send(560,Interaction.Editing)==FocusRequest.None&&Send(735,Interaction.Editing)==FocusRequest.Expand,"短时间内两次输入触发");
        Check(Send(992,Interaction.Editing)==FocusRequest.Keep&&Send(120000)==FocusRequest.Keep,"持续输入不连续放大，等待两分钟保持");
        Check(Send(120100,Interaction.Cancel)==FocusRequest.Restore&&Send(120200,Interaction.Editing)==FocusRequest.None&&Send(120480,Interaction.Editing)==FocusRequest.None,"手动取消后不反弹");
        Send(121000,Interaction.Activated,"B");
        Send(121100,Interaction.Reading,"B");Send(121240,Interaction.Reading,"B");
        Check(Send(121360,Interaction.Reading,"B")==FocusRequest.Expand,"连续三次滚动触发");
        Send(122000,Interaction.Editing);Send(122050,Interaction.Blocked);
        Check(Send(122160,Interaction.Editing)==FocusRequest.None&&Send(124000,Interaction.Editing)==FocusRequest.None,"拖选和间隔过久的输入不触发");
        opt.ClickToFocus=true;
        Send(125000,Interaction.Click);
        Check(Send(125200)==FocusRequest.None&&Send(125400)==FocusRequest.Expand,"可选单击延迟触发");
        opt.Enabled=false;Send(126000,Interaction.Activated);
        Check(Send(126180,Interaction.Editing)==FocusRequest.None&&Send(126260,Interaction.Editing)==FocusRequest.None,"暂停后不自动放大");
        var page=new DesktopPage();var item=new Item{Exe="Editor"};
        bool allowed=IntentPolicy.CanAuto(item,page);item.NoFocus=true;
        bool denied=!IntentPolicy.CanAuto(item,page);item.NoFocus=false;item.Pin=true;
        denied&=!IntentPolicy.CanAuto(item,page);item.Pin=false;page.SkipFocus.Add("editor");
        Check(allowed&&denied&&!IntentPolicy.CanAuto(item,page),"单窗口排除、钉住与应用排除");
        var model=Fixture(0);var d=model.Screens[0];
        var small=new Box(1085,942,1455,430);
        var goal=FocusGeometry.Target(model,d,small,"A",new Box[0],62,true);
        Check(goal.R==small.R&&goal.B==small.B&&goal.W==1587&&goal.H==912,"右下角 1455 × 430 原位向左上展开至 "+goal);
        Check(FocusGeometry.Target(model,d,new Box(1002,20,1538,906),"A",new Box[0],62,true).Area==0,"截图中的大窗不放大");
        var r=new Random(62043);int actual=0;
        for(int i=0;i<2000;i++){
            d=model.Screens[i%2];var world=d.Work;
            if(i==3)world.X=-1550;
            d.Work=world;
            int w=r.Next(250,world.W*2/3),h=r.Next(160,world.H*3/7);
            var src=new Box(r.Next(world.X,world.R-w),r.Next(world.Y,world.B-h),w,h);
            Box RandomObstacle()=>new Box(r.Next(world.X,world.R-230),r.Next(world.Y,world.B-140),220,130);
            var blank=RandomObstacle();var pin=RandomObstacle();var hold=RandomObstacle();
            model.Blanks=new List<Blank>{new Blank{Device=d.Id,Rect=blank}};
            model.Items=new List<Item>{new Item{Key="pin",Pin=true,Device=d.Id,Rect=pin}};
            var result=FocusGeometry.Target(model,d,src,"A",new[]{hold},r.Next(50,81),true);
            if(result.Area==0)continue;
            actual++;
            var prev=src;
            for(int step=0;step<=80;step++){
                var q=FocusGeometry.Frame(src,result,step/80d);
                if(!world.Contains(q)||!q.Contains(prev)||q.Overlaps(blank)||q.Overlaps(pin)||q.Overlaps(hold))throw new Exception("中间帧越界或回退");
                prev=q;
            }
            if(!prev.Equals(result))throw new Exception("动效终点不一致");
        }
        Check(actual>400,"2000 组随机布局，"+actual+" 条合法展开路径逐帧检查，避开保留空白、固定与监看窗口");
        Check(FocusGeometry.Blend(.5)==.5&&FocusGeometry.Blend(.02)<.0001&&FocusGeometry.Blend(.98)>.9999,"缓动两端速度接近零");
        var folder=Path.Combine(Folder,"兼容测试-"+Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"布局.json"),"{\"Version\":1,\"Workspaces\":{\"D\":{\"Name\":\"原桌面\",\"Active\":{\"Items\":[{\"Key\":\"ABC\",\"Weight\":8}]}}},\"Hotkeys\":[\"Ctrl+Alt+A\",\"Ctrl+Alt+B\",\"Ctrl+Alt+C\"]}");
        var migration=new Store(folder);
        Check(migration.Warning==""&&migration.Current.Page.Name=="原桌面"&&migration.Current.Active.Find("ABC").Weight==8&&migration.Current.Hotkeys[0]=="Ctrl+Alt+A"&&migration.Current.Hotkeys[3]=="Ctrl+Alt+M"&&migration.Current.Focus.Enabled,"1.0 配置保留原名、角色和快捷键，补齐 2.0 设置");
        var legacy=Path.Combine(folder,"3.0");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy,"布局.json"),"{\"Version\":1,\"Workspaces\":{\"D\":{\"Name\":\"原桌面\",\"History\":[{\"Note\":\"测试\"}]}},\"Smart\":{\"RouteNew\":true,\"Groups\":[{}],\"Applications\":[{}],\"FocusNew\":false,\"PlaceNew\":false}}");
        var previous=new Store(legacy);
        Check(previous.NeedsUpgrade&&previous.Warning==""&&!previous.Current.Smart.FocusNew&&!previous.Current.Smart.PlaceNew,"读取旧版本的本地偏好");
        previous.Save();
        var clean=File.ReadAllText(previous.PathName);
        var latest=new Store(legacy);
        Check(!latest.NeedsUpgrade&&latest.Current.Page.History.Count==1&&latest.Current.Page.Name=="原桌面"&&
            !new[]{"RouteNew","Groups","Applications"}.Any(clean.Contains),"清除旧分配规则，保留桌面名称和撤销历史");
    }
}
}
