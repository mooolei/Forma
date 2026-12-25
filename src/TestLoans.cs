using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Threading;
namespace Forma {
internal static partial class Tests {
    static void LoanChecks(Session s,List<Live> samples){
        if(s.OnlyPid<=0||samples.Any(w=>Native.PidOf(w.Handle)!=s.OnlyPid))throw new Exception("仅对测试进程操作");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        s.Data.Hotkeys=new[]{"","","",""};
        s.Data.Smart.Reflow=true;s.Data.Focus.Duration=320;s.Data.Focus.Enabled=false;
        foreach(var extra in samples.Skip(7))Native.Minimize(extra);
        s.Scan();
        var basis=ReflowExample();
        var originals=basis.Items.ToDictionary(i=>i.Key,i=>i.Rect);
        var windows=basis.Items.Select((i,k)=>new{i.Key,w=s.Get(samples[k].Key)}).ToDictionary(p=>p.Key,p=>p.w);
        var layout=new Layout{Screens=s.Monitors.Select(d=>d.Copy()).ToList()};
        foreach(var sample in basis.Items){
            var w=windows[sample.Key];WindowUse.Set(s,w,sample.Purpose.Id);
            var i=s.Add(layout,w);i.Device=s.Monitors.First(d=>d.Tall==(sample.Device=="B")).Id;
            i.Size=sample.Size.Copy();if(!sample.Resizable)i.Size.Calibrated=true;
            i.Weight=sample.Weight;i.Rect=sample.Rect;
        }
        Check(s.Apply(layout,false,false,"七窗基准")==null,"实窗补位测试按双屏原始边界开始");
        int history=s.Data.History.Count;
        int remembered=s.Data.Page.Places.Count;
        using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var host=new Resident(s,app,ev,true)){
            host.Start(true);
            var flow=host.Reflow;
            var q=windows["qsim"];var code=windows["edit"];var dialog=windows["dialog"];
            var times=new List<string>{"action,ms,x,y,r,b"};
            Box Read(string key)=>Native.Read(windows[key].Handle);
            bool AtHome()=>windows.All(t=>!Native.IsIconic(t.Value.Handle)&&Read(t.Key).Equals(originals[t.Key]));
            void Down(Live w){Native.Minimize(w);}
            void Up(Live w){
                if(!Native.Same(w)||!Native.IsIconic(w.Handle))throw new Exception("不是最小化的样窗");
                Native.UnminimizeTest(w.Handle);
            }
            void WaitFor(Func<bool> test,string title,int timeout=2800){
                Pump(timeout,()=>test()&&!flow.Moving);
                if(flow.Moving||!test()){
                    Log("未完成 "+title+"  临时记录 "+s.Data.Page.Loans.Count+"  回填次数 "+flow.Completed+"  处理中 "+s.Acting);
                    foreach(var w in windows.Where(p=>Native.Same(p.Value)))Log(w.Key+" "+Read(w.Key)+" "+Read(w.Key).X+","+Read(w.Key).Y+" 最小化 "+Native.IsIconic(w.Value.Handle));
                    string path=Path.Combine(s.Store.Folder,"诊断.log");
                    if(File.Exists(path))foreach(var line in File.ReadLines(path).Reverse().Take(4))Log(line);
                }
                Check(!flow.Moving&&test(),title);
            }
            try{
                Pump(390);
                Check(AtHome()&&flow.Completed==0,"启动时不擅自修改现有窗口");
                var clock=Stopwatch.StartNew();double first=-1;
                var prior=Read("qsim");bool steady=true;
                Down(code);
                var goal=new Box(1086,0,1474,1392);
                WaitFor(()=>{
                    var b=Read("qsim");
                    if(!b.Equals(default(Box))&&!b.Equals(prior)){
                        double now=clock.Elapsed.TotalMilliseconds;if(first<0)first=now;
                        steady&=b.Contains(prior);prior=b;
                        times.Add("expand,"+(int)now+","+b.X+","+b.Y+","+b.R+","+b.B);
                    }
                    return b.Equals(goal)&&flow.Completed>=1;
                },"收到真实最小化事件后对应邻窗补齐");
                Log("首次可见调整 "+Math.Round(first)+" ms，"+flow.LastMotion.Summary);
                Check(first>=0&&first<850&&(!Native.MotionAllowed()||flow.LastMotion.Frames>=5)&&steady,"相邻窗口单向平滑伸展");
                Check(Native.IsIconic(code.Handle)&&windows.Where(k=>k.Key!="qsim"&&k.Key!="edit").All(k=>Read(k.Key).Equals(originals[k.Key])),
                    "保留五扇非邻窗，收起的编辑器没有被唤醒");
                var disk=new Store(s.Store.Folder);disk.Current.Use("fixtures");
                Check(disk.Current.Page.Loans.Any(z=>z.Away&&z.Key==code.Key)&&disk.Current.Pending==null&&
                    disk.Current.Active.Find(q.Key).Rect.Equals(originals["qsim"]),"临时状态单独落盘，原始分屏和恢复快照独立");
                flow.Reset();
                Up(code);WaitFor(AtHome,"重新加载临时状态，从任务栏还原后七扇窗口逐像素归位");
                Check(flow.LastMotion.Count==1&&s.Data.Page.Loans.Count==0,"还位只改动一扇邻窗，清空临时记录");
                Down(code);WaitFor(()=>Read("qsim").Equals(goal),"独立桌面测试先建立临时补位");
                s.Data.Use("other-fixture");flow.Reset();Up(code);Pump(600);
                Check(Read("qsim").Equals(goal)&&!s.Data.Page.Loans.Any(),"模拟切到另一个桌面，隔离原桌面的临时布局");
                s.Data.Use("fixtures");flow.Reset();WaitFor(AtHome,"切回时按原桌面记录归还空间");
                Down(dialog);
                WaitFor(()=>Read("qsim").X==0&&Read("edit").X==0,"一扇左侧窗口收起，两扇右侧窗口同步补位");
                Log("同步伸展 "+flow.LastMotion.Summary);
                Check(flow.LastMotion.Count==2&&(!Native.MotionAllowed()||flow.LastMotion.Frames>=5)&&Read("qsim").B==Read("edit").Y,
                    "真实双窗共用动画时钟与分界线");
                Down(code);
                WaitFor(()=>Read("qsim").Equals(basis.Screens[0].Work),"连续最小化可接续到整屏");
                Up(dialog);WaitFor(()=>Read("dialog").Equals(originals["dialog"])&&Read("qsim").Equals(goal),"先还原左侧窗口，分析页仍可借用编辑器的位置");
                Up(code);WaitFor(AtHome,"逆序恢复不漂移");
                Down(windows["board"]);
                WaitFor(()=>Read("note").Y==1071&&Read("mux").Equals(originals["mux"]),"固定应用收起，另一屏与指标卡不受影响");
                Up(windows["board"]);WaitFor(AtHome,"固定尺寸应用回来时按原尺寸还位");
                int done=flow.Completed;Down(code);Up(code);Pump(750);
                Check(AtHome()&&flow.Completed==done,"快速最小化和恢复不触发反复放缩");
                if(Native.MotionAllowed()){
                    Down(code);Pump(1100,()=>flow.Moving&&Read("qsim").H>835);
                    Check(flow.Moving,"捕获补位动画中间帧");
                    bool invoked=false;flow.WhenSettled(()=>invoked=true);
                    Up(code);WaitFor(AtHome,"中途恢复时从当前边界反向平滑还原");
                    Pump(160,()=>invoked);Check(invoked,"补位过程中收到的手动命令没有被丢弃");
                }
                s.Data.Smart.Paused=true;Down(code);Pump(880);
                Check(Read("qsim").Equals(originals["qsim"]),"暂停自动功能时不补位");
                Up(code);Pump(300);s.Data.Smart.Paused=false;
                s.Data.Smart.Reflow=false;Down(code);Pump(780);
                Check(Read("qsim").Equals(originals["qsim"]),"独立关闭补位时不自动重排");
                Up(code);Pump(270);s.Data.Smart.Reflow=true;
                s.Data.Focus.Animate=false;Down(code);
                WaitFor(()=>Read("qsim").Equals(goal),"关闭动画依然能补位");
                Check(flow.LastMotion.Duration==0,"遵循用户关闭动画的设置");
                Up(code);WaitFor(AtHome,"无动画还位");s.Data.Focus.Animate=true;
                Down(code);WaitFor(()=>Read("qsim").Equals(goal),"手动操作前补位");
                var manual=new Box(1186,10,1374,775);
                Native.Move(new Dictionary<Live,Box>{{q,manual}});
                Up(code);WaitFor(()=>!Native.IsIconic(code.Handle)&&s.Data.Page.Loans.Count==0,"手调后仍能结束临时布局");
                Check(Read("qsim").Equals(manual),"借位期间用户改动的边界不会被强行拉回");
                Native.Move(new Dictionary<Live,Box>{{q,originals["qsim"]}});s.Scan();Pump(320);
                var zoom=s.Zoom(q.Key,false);
                WaitFor(()=>!s.Controller.Moving&&s.Data.Zooms.Count==1&&Read("qsim").W>2000,"验证从聚焦状态最小化 "+zoom);
                Down(q);
                WaitFor(()=>s.Data.Zooms.Count==0&&Native.IsIconic(q.Handle)&&Read("edit").Y==0,
                    "最小化展开中的分析页后，仅编辑器接管原列");
                Up(q);WaitFor(AtHome,"从聚焦状态最小化再打开仍使用平铺原位");
                var previousKey=code.Key;var title=code.Title;
                Check(PostMessage(code.Handle,0x83AB,IntPtr.Zero,IntPtr.Zero),"让隔离样窗关闭再新建，模拟更换句柄");
                WaitFor(()=>Read("qsim").Equals(goal)&&!Native.IsWindow(code.Handle),"真实关闭后填补旧位置");
                WaitFor(()=>{
                    var replacement=s.Catalog.FirstOrDefault(w=>w.Title==title&&w.Key!=previousKey);
                    if(replacement==null||s.Data.Active.Find(replacement.Key)==null)return false;
                    windows["edit"]=replacement;
                    return AtHome();
                },"新句柄和相同内容重新绑定，编辑器与相邻分析页都归位",5300);
                Check(!s.Data.Active.Items.Any(i=>i.Key==previousKey)&&s.Data.Page.Loans.Count==0,"已关闭句柄解除绑定");
                Check(s.Data.History.Count==history&&s.Data.Pending==null&&s.Data.Page.Places.Count==remembered&&s.Data.Page.Sizes.Count==7,
                    "自动往返不增加撤销记录、污染窗口偏好或留未完成状态");
                Check(samples.Skip(7).All(w=>Native.IsIconic(w.Handle)),"其余五扇未参与的最小化窗口全程不弹出");
                File.WriteAllLines(Path.Combine(Folder,"补位边界.csv"),times);
            }finally{host.Shutdown();}
        }
    }
}
internal static partial class Native {
    // SW_SHOWNOACTIVATE, for the isolated no-activate test window only.
    internal static void UnminimizeTest(IntPtr h){ShowWindowAsync(h,4);}
}
}
