using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
namespace Forma {
internal static partial class Tests {
    static void Pump(int ms,Func<bool> done=null){
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<ms){
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            if(done!=null&&done())return;
            Thread.Sleep(5);
        }
    }
    static void MotionChecks(Session s,List<Live> live,List<Placement> original,string[] args){
        if(s.OnlyPid<=0||live.Any(w=>Native.PidOf(w.Handle)!=s.OnlyPid))throw new Exception("仅限隔离样窗");
        var d=s.Monitors.First(w=>!w.Tall);var p=s.Monitors.First(w=>w.Tall);
        var act=s.Current();
        var a=live[3];var b=live[0];var c=live[4];var main=live[1];
        var anchor=new Box(d.Work.R-1475,d.Work.B-450,1455,430);
        var small=new Box(d.Work.X+20,d.Work.Y+20,966,420);
        var portrait=new Box(p.Work.X+20,p.Work.B-610,1400,585);
        foreach(var l in new[]{a,b,c,main}){
            var i=s.Add(act,l);i.Weight=l==main?8:1;
            i.Rect=l==a?anchor:l==b?small:l==c?portrait:new Box(d.Work.R-1558,d.Work.Y+20,1538,906);
            i.Size.MinW=600;i.Size.MinH=310;
        }
        var msg=s.Apply(act,false,false,"测试布局");
        Check(msg==null,"按截图设置独立测试窗口 "+msg);
        var baseline=live.ToDictionary(w=>w.Key,w=>Native.Read(w.Handle));
        var end=FocusGeometry.Target(act,d,anchor,a.Key,new Box[0],62,true);
        Log("系统动画 "+Native.MotionAllowed()+" | 目标 "+end);
        int count=args.Contains("long")?8:2;
        var file=Path.Combine(Folder,"窗口边界采样.csv");
        File.WriteAllText(file,"pass,ms,x,y,width,height\n");
        var lines=new List<string>();
        var results=new List<MotionResult>();
        for(int n=0;n<count;n++){
            var target=n%2==0?end:anchor;
            var rect=Native.RawFrame(a.Handle);
            var motion=new Motion(a.Handle,target,340,null,null);
            bool monotone=true;
            var run=motion.Run((time,frame)=>{
                if(n%2==0?!frame.Contains(rect):!rect.Contains(frame))monotone=false;
                rect=frame;lines.Add(n+","+time.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+","+frame.X+","+frame.Y+","+frame.W+","+frame.H);
            });
            results.Add(run);
            Log((n%2==0?"展开 ":"收回 ")+run.Summary+"，终点误差 "+run.Actual.Diff(target)+" px");
            Check(run.Reached&&run.Observed>=4&&monotone,"原生窗口有连续的单向中间帧，终点与目标一致");
        }
        File.AppendAllLines(file,lines);
        Check(live.All(w=>Native.Read(w.Handle).Diff(baseline[w.Key])<=2),"完成往返，其他十一扇窗位置不变");
        var engine=s.Controller;
        var issues=new List<string>();
        engine.Connect(IntPtr.Zero,()=>false,()=>{},e=>issues.Add(e));
        var t=new DateTime(2026,1,1);
        void Pulse(Live w,Interaction action,int advance,int times=1){
            t=t.AddMilliseconds(advance);
            engine.Step(w?.Key,action,t,times);
        }
        void Edit(Live w){
            Pulse(w,Interaction.Activated,10);Pulse(w,Interaction.Editing,130);Pulse(w,Interaction.Editing,100);
        }
        void Settle(){Pump(2000,()=>!engine.Moving);if(engine.Moving)throw new Exception("动画未结束");}
        bool Back(Live w)=>Native.Read(w.Handle).Diff(baseline[w.Key])<=2;
        bool Bigger(Live w)=>Native.Read(w.Handle).Area>baseline[w.Key].Area*1.13;
        int initialHistory=s.Data.History.Count;
        Pulse(a,Interaction.Click,30);Pulse(a,Interaction.Quiet,1400);
        Check(Back(a)&&!engine.Moving,"单击无变化");
        Edit(a);Settle();
        Check(Bigger(a)&&s.Data.Zooms.Single().Automatic&&Back(b)&&Back(c)&&Back(main),"开始输入，只放大当前小窗");
        s.Scan();
        Check(s.Current().Find(a.Key).Rect.Equals(anchor)&&s.Current().Find(a.Key).Weight==1,"临时聚焦不改写布局或角色");
        var restart=new Store(s.Store.Folder);restart.Current.Use("fixtures");
        Check(restart.Current.Zooms.Single().Before.Rect.Equals(anchor),"放大前的落点已写入恢复记录");
        Pulse(a,Interaction.Quiet,600000);
        Check(Bigger(a)&&!engine.Moving,"前台停手十分钟仍保持");
        Pulse(main,Interaction.Activated,30);Pulse(main,Interaction.Quiet,900);Pulse(a,Interaction.Activated,160);
        Check(Bigger(a)&&!engine.Moving,"切出一秒再回来没有收放");
        Pulse(main,Interaction.Activated,50);Pulse(main,Interaction.Quiet,1800);Settle();
        Check(Back(a)&&Back(main)&&s.Data.Zooms.Count==0,"确认离开后自动原路收回");
        Pulse(b,Interaction.Activated,50);Pulse(b,Interaction.Reading,200,3);Settle();
        Check(Bigger(b)&&Back(a),"上方小窗滚动触发");
        Edit(a);Settle();
        Check(Bigger(a)&&Back(b),"同屏转去另一个小窗，旧窗复位");
        msg=s.Controller.Manual(a.Key,false,true);
        s.Scan();Check(msg==null&&s.Get(a.Key).Top&&s.Data.Zooms.Single().Hold,"自动聚焦转保持监看");
        Edit(c);Settle();Pulse(c,Interaction.Quiet,9000);
        Check(Bigger(a)&&Bigger(c)&&s.Data.Zooms.Count==2,"横屏监看，竖屏独立展开");
        s.Data.Focus.Enabled=false;engine.ApplySettings();Settle();
        Check(Bigger(a)&&Back(c)&&s.Data.Zooms.Count==1,"暂停智能聚焦只还原未保持的自动窗口");
        msg=s.Controller.Manual(a.Key,false,true);Settle();s.Scan();
        Check(msg==null&&Back(a)&&!s.Get(a.Key).Top&&s.Data.Zooms.Count==0,"再次监看键收回并取消置顶");
        s.Data.Focus.Enabled=true;engine.ApplySettings();Edit(a);Pump(110);
        msg=s.Zoom(a.Key,false);Settle();
        Pulse(a,Interaction.Editing,100);Pulse(a,Interaction.Editing,100);Settle();
        Check(msg==null&&Back(a)&&s.Data.Zooms.Count==0,"展开中手动收回，不会反弹");
        Edit(a);Settle();
        Pulse(main,Interaction.Activated,30);Pulse(main,Interaction.Quiet,2000);Pump(120);
        Pulse(a,Interaction.Activated,20);Settle();
        Check(Bigger(a)&&!engine.Returning(s.Data.Zooms.Single()),"自动收回途中重新聚焦，平滑回转");
        engine.Manipulated(a.Handle);
        var custom=new Box(anchor.X,anchor.Y-35,anchor.W-120,anchor.H+35);
        Native.Move(new Dictionary<Live,Box>{{a,custom}});
        Pulse(main,Interaction.Activated,10);Pulse(main,Interaction.Quiet,4000);
        Check(Native.Read(a.Handle).Diff(custom)<=2&&s.Data.Zooms.Count==0,"用户手动拖动后让出控制权");
        Edit(a);Settle();s.Scan();
        Check(Bigger(a)&&s.Current().Find(a.Key).Rect.Equals(custom),"手动调整后聚焦使用实际位置作为面板预览");
        s.UnzoomAll();Settle();
        Check(Native.Read(a.Handle).Diff(custom)<=2,"收回到刚刚手调的位置");
        Native.Move(new Dictionary<Live,Box>{{a,anchor}});
        s.Scan();
        s.Data.Active.Find(a.Key).NoFocus=true;
        Edit(a);Settle();
        Check(Back(a)&&s.Data.Zooms.Count==0,"禁止指定窗口自动放大");
        s.Data.Active.Find(a.Key).NoFocus=false;
        Edit(a);Pump(138);
        engine.SpaceChanged();Pump(80);s.Scan();engine.ResumePage();
        Check(s.Data.Zooms.Count==1,"模拟切桌面打断动画，保留中间帧的原始落点");
        s.UnzoomAll();Settle();
        Check(Back(a),"返回原页面后能够准确收回");
        var savedSmall=Native.Capture(s.Get(b.Key));
        Edit(b);Settle();Native.Minimize(b);
        msg=s.UnzoomAll(true);s.Scan();
        Check(msg==null&&Native.IsIconic(b.Handle)&&s.Data.Zooms.Count==0&&Native.Capture(s.Get(b.Key)).Normal.Diff(savedSmall.Normal)<=2,"已最小化的小窗复位不弹回前台，还原矩形准确 "+msg);
        Native.Move(new Dictionary<Live,Box>{{b,small}});s.Scan();
        Edit(b);Settle();
        var max=new Placement{State=3,Normal=Native.Capture(s.Get(b.Key)).Normal,Device=b.Device,Key=b.Key};
        Check(Native.Restore(b,max),"聚焦途中主动最大化");
        msg=s.UnzoomAll(true);s.Scan();
        Check(msg==null&&Native.IsZoomed(b.Handle)&&Native.Capture(s.Get(b.Key)).Normal.Diff(savedSmall.Normal)<=2,"不退出最大化并保留原还原位置");
        Native.Move(new Dictionary<Live,Box>{{b,small}});s.Scan();
        s.Data.Focus.Animate=false;
        s.Zoom(b.Key,false);Settle();
        Check(Bigger(b),"动画关闭时直接到位");
        s.UnzoomAll();Settle();
        Check(Back(b)&&s.Data.History.Count==initialHistory&&issues.Count==0,"聚焦不占用撤销历史，没有后台异常 "+string.Join(",",issues));
        s.Data.Focus.Animate=true;
        var lag=live[8];
        msg=s.Zoom(lag.Key,false);Settle();
        Log("慢窗口 "+engine.LastMotion.Summary);
        Check(msg==null&&engine.LastMotion.Slow&&engine.LastMotion.Reached&&Bigger(lag),"重绘刻意延迟 72 ms，完成定位且识别慢窗口");
        s.UnzoomAll();Settle();
        Log("轻量过渡 "+engine.LastMotion.OutlineFrames+" 帧，真实定位 "+engine.LastMotion.Submitted+" 次");
        Check(engine.LastMotion.OutlineFrames>=3&&engine.LastMotion.Submitted==1&&Back(lag),"慢窗口自动切换为点击穿透的轮廓过渡");
        s.Data.Focus.OutlineOnly=true;
        s.Zoom(b.Key,false);Pump(130);
        Check(Back(b),"轻量模式动画中途不改真实尺寸");
        Settle();Check(Bigger(b)&&engine.LastMotion.OutlineFrames>=3,"轻量动画结束时完成真实定位");
        s.UnzoomAll();Settle();s.Data.Focus.OutlineOnly=false;
        Edit(a);Pump(110);msg=s.UnzoomAll(true);Pump(450);
        Check(msg==null&&Back(a)&&s.Data.Zooms.Count==0&&!engine.Moving,"退出中断动画仍回到原位");
        Check(s.Undo()==null&&live.All(w=>Native.Read(w.Handle).Diff(original.First(o=>o.Key==w.Key).Rect)<=2),"测试退出前十二扇样窗复位");
        Log("平均不同边界 "+results.Average(x=>x.Observed).ToString("F1")+"，平均时长 "+results.Average(x=>x.Elapsed).ToString("F1")+" ms");
        engine.Dispose();
    }
}
}
