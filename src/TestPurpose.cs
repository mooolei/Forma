using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Forma {
internal static partial class Tests {
    static void PurposeChecks(Session s,List<Live> windows,List<Placement> original){
        if(s.OnlyPid<=0||windows.Any(w=>Native.PidOf(w.Handle)!=s.OnlyPid))throw new Exception("只可操作测试进程");
        Live Tab(string exe,string title,string key="test-page")=>new Live{Key=key,Exe=exe,Title=title,Class="AppTest",Resize=true};
        string Detect(string exe,string title)=>WindowUse.Resolve(s,Tab(exe,title)).Id;
        Check(Detect("chrome","QSim Studio - 任务分析")=="qsim"&&Detect("msedge","(3) Q-Sim · 回测")=="qsim"&&
              Detect("firefox","示例因子 · 组合研究报告")=="qsim","识别浏览器中的分析页和组合研究报告");
        Check(Detect("Code","qsim-tools - Visual Studio Code")=="edit"&&Detect("Code","Muxboard - Visual Studio Code")=="edit"
            &&Detect("Code","Claude Code - 示例")=="assistant"&&Detect("Xshell","QSim - Xshell")=="terminal"
            &&Detect("chrome","QSim · GitHub")=="web","同名工程、代码对话、仓库和终端各自独立");
        Check(Detect("chrome","Muxboard · tmux 控制台")=="mux"&&Detect("msedge","MuxBoard - 日志")=="mux"&&
            Detect("chrome","普通网页")=="web","识别顶栏卡片与普通网页");
        var demo=Tab("chrome","(23) Demo Window 10:20 - Google Chrome");
        WindowUse.Set(s,demo,"qsim",1277,833);
        demo.Title="(24) Demo Window 10:21 - Google Chrome";
        var remembered=WindowUse.Resolve(s,demo);
        Check(remembered.Learned&&remembered.Override&&remembered.Width==1277&&remembered.Id=="qsim","标题计数和时钟变化不丢设置");
        demo.Title="Muxboard · tmux 控制台";
        Check(WindowUse.Resolve(s,demo).Id=="mux"&&!WindowUse.Resolve(s,demo).Learned,"相同浏览器窗口切到另外一个站点，不串用尺寸");
        s.Store.Save();
        Check(!File.ReadAllText(s.Store.PathName).Contains("Demo Window"),"用途偏好没有保存网页标题原文");
        s.Data.Page.Sizes.Clear();
        var d=s.Monitors.First(m=>!m.Tall);var p=s.Monitors.First(m=>m.Tall);
        var batch=windows.Take(6).ToArray();
        var q=batch[0];var code=batch[1];var term=batch[2];var mux=batch[3];var dialog=batch[4];
        var use=new[]{"qsim","edit","terminal","mux","dialog","assistant"};
        var exes=new[]{"chrome","Code","Xshell","chrome","ChatGPT","Code"};
        var engine=s.Controller;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var errors=new List<string>();
        engine.Connect(IntPtr.Zero,()=>false,()=>{},e=>errors.Add(e));
        using(var watcher=new WindowWatch(s)){
            var pane=new QuickPane(s,watcher,_=>{},()=>{},()=>{},Log,true);
            try{
                foreach(var w in windows.Skip(6))Native.Minimize(w);
                var starts=batch.Select((w,k)=>new{w,b=k<3?new Box(d.Work.X+100,d.Work.Y+80,1080,670):
                    new Box(p.Work.X+50,p.Work.Y+50+((k-3)*700),1250,690)}).ToDictionary(c=>c.w,c=>c.b);
                Native.Move(starts);s.Scan();
                s.Data.Active=new Layout{Screens=s.Monitors.Select(m=>m.Copy()).ToList()};
                for(int j=0;j<batch.Length;j++){
                    var w=s.Get(batch[j].Key);
                    WindowUse.Set(s,w,use[j]);
                    var i=s.Add(s.Data.Active,w);i.Size=Profile.For(exes[j],j==3?"Muxboard":"");
                    i.Weight=j==1||j==3?8:2;
                }
                watcher.Start();
                pane.Show(code.Key);
                var plan=pane.Plan;
                Check(plan.Error==null&&plan.Keys.Count==6&&Packing.Check(plan.Result)==null,"两屏六种用途全部放下 "+plan.Error);
                var main=plan.Result.Find(q.Key);var card=plan.Result.Find(mux.Key);
                foreach(var i in plan.Result.Items)Log("用途 "+i.Purpose.Id+" "+i.Rect+" 权重 "+i.Weight+" 左上 "+i.Rect.X+","+i.Rect.Y);
                Check(main.Weight==8&&main.Rect.W>=1360&&main.Rect.H>=785&&!FocusGeometry.IsSmall(main.Rect,d),"QSim 首选主位，可从大窗继续放大");
                Check(card.Weight==1&&card.Rect.W>=1360&&card.Rect.H>=440&&card.Rect.H<=456,"Muxboard 保留顶部横排指标");
                Check(plan.Result.Find(code.Key).Rect.H>=570&&plan.Result.Find(term.Key).Rect.W>=990,"编辑区有足够高度，命令行有足够行宽");
                pane.ExportExamples(batch,exes,Folder);
                pane.TestPurposeUi(q.Key,Folder,Check);
                plan=pane.Plan;
                pane.PressTest("arrange");Pump(160);
                Check(!pane.Visible&&s.Data.History.Count==1&&OverlapCount(batch.Select(w=>Native.Read(w.Handle)))==0,"从用途面板应用，实窗没有重叠");
                var baseline=batch.ToDictionary(w=>w.Key,w=>Native.Read(w.Handle));
                Check(s.Monitors.All(screen=>baseline.Values.Sum(r=>r.Intersect(screen.Work).Area)==screen.Work.Area),
                    "按用途排版后的两块工作区按实测可见边框计算均已铺满");
                var originalSizes=s.Data.Page.Sizes.Count;
                var t=new DateTime(2026,1,1);
                void Pulse(Live w,Interaction action,int ms=45,int repeats=1){
                    t=t.AddMilliseconds(ms);engine.Step(w?.Key,action,t,repeats);
                }
                void Done(){
                    Pump(2200,()=>!engine.Moving);if(engine.Moving)throw new Exception("动画未完成");
                }
                bool Same(Live w)=>Native.Read(w.Handle).Diff(baseline[w.Key])<=2;
                void Click(Live w){
                    Pulse(w,Interaction.Click);Pulse(w,Interaction.Quiet,310);Done();
                }
                Click(q);
                var expected=d.Work.Equals(d.Full)?new Box(d.Work.X,d.Work.Y,d.Work.W,d.Work.H-1):d.Work;
                Check(Native.Read(q.Handle).Diff(expected)<=2&&s.Data.Zooms.Single().Automatic&&s.Data.Zooms.Single().Purpose=="qsim","点击 QSim 从主位展开到工作区 "+Native.Read(q.Handle));
                if(engine.LastMotion!=null)Log("QSim 动画 "+engine.LastMotion.Summary);
                Pulse(q,Interaction.Quiet,600000);Done();
                Check(batch.Skip(1).All(Same)&&!Same(q)&&!WindowUse.Learn(s,s.Get(q.Key)),"停留查看不缩回，其他窗口不动，临时尺寸不参与记忆");
                Pulse(code,Interaction.Activated);Pulse(code,Interaction.Quiet,800);Done();
                Check(!Same(q),"短暂离开不来回闪动");
                Pulse(code,Interaction.Quiet,1100);Done();
                Check(batch.All(Same)&&s.Data.Zooms.Count==0,"切走后回到原主位");
                Click(mux);Pulse(mux,Interaction.Editing,150,3);Pulse(mux,Interaction.Reading,220,4);Done();
                Check(Same(mux)&&s.Data.Zooms.Count==0,"Muxboard 单击、输入和滚动均维持卡片高度");
                Click(q);Check(!Same(q),"重新点进分析页再次展开");
                WindowUse.Set(s,s.Get(q.Key),"mux");Pulse(q,Interaction.Quiet,410);Done();
                Check(Same(q)&&s.Data.Zooms.Count==0,"同一句柄从分析页切到卡片页自动复位");
                Pulse(q,Interaction.Click);WindowUse.Set(s,s.Get(q.Key),"qsim");Pulse(q,Interaction.Quiet,165);Pulse(q,Interaction.Quiet,305);Done();
                Check(!Same(q),"浏览器标题晚于标签点击变化仍能展开");
                Pulse(null,Interaction.Quiet);Pulse(null,Interaction.Quiet,1800);Done();
                Check(batch.All(Same)&&s.Data.Zooms.Count==0&&s.Data.Page.Sizes.Count==originalSizes,"点到桌面也能复位，原布局未被改写");
                s.Data.Smart.Paused=true;Click(q);
                Check(Same(q)&&s.Data.Zooms.Count==0,"暂停期间 QSim 不放大");s.Data.Smart.Paused=false;
                var layout=s.Current();
                var box=new Box(d.Work.X+30,d.Work.Y+40,810,425);
                var edit=FocusGeometry.Target(layout,d,box,code.Key,new Box[0],62,true,"edit");
                var shell=FocusGeometry.Target(layout,d,box,term.Key,new Box[0],62,true,"terminal");
                Check(edit.H>shell.H&&shell.W>edit.W,"VS Code 临时聚焦更高，Xshell 更宽");
                var blank=new Box(d.Work.R-180,d.Work.Y,180,d.Work.H);
                var safe=FocusGeometry.Target(layout,d,box,q.Key,new[]{blank},62,true,"qsim");
                Check(!blank.Overlaps(safe)&&safe.Contains(box),"QSim 展开尊重保持监看区域");
                watcher.Hint(term.Handle,0xA);
                var hand=new Box(d.Work.X+95,d.Work.Y+75,1105,585);
                Native.Move(new Dictionary<Live,Box>{{s.Get(term.Key),hand}});
                watcher.Hint(term.Handle,0xB);Pump(660);watcher.Tick();
                var h=WindowUse.Resolve(s,s.Get(term.Key));
                Check(h.Learned&&h.Width==1105&&h.Height==585&&h.Id=="terminal","手调边框后自动记住命令行尺寸，不丢用途");
                var saved=new Store(s.Store.Folder);saved.Current.Use("fixtures");
                Check(saved.Current.Page.Sizes.Any(a=>a.Key==term.Key&&a.Width==1105&&a.Height==585),"记忆写入隔离配置，重启可读");
                Check(errors.Count==0&&s.Data.Pending==null,"无聚焦错误和中断记录 "+string.Join(" ",errors));
            }finally{
                engine.Dispose();pane.Shutdown();
                foreach(var w in windows)Native.Restore(w,original.First(x=>x.Key==w.Key));
                app.Shutdown();
            }
        }
    }
}
internal sealed partial class QuickPane {
    // Render documentation only from the private fixture layout and invented captions.
    // No real titles, handles, application icons or per-user settings go to these files.
    internal void ExportExamples(Live[] batch,string[] apps,string folder){
        if(!test||s.OnlyPid<=0||batch.Any(w=>Native.PidOf(w.Handle)!=s.OnlyPid))throw new Exception();
        var prior=plan;var list=catalog;var active=target;bool previousDark=dark;
        void Capture(string name){
            Win.UpdateLayout();
            var el=(FrameworkElement)Win.Content;
            var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(el);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(Path.Combine(folder,name+".png")))enc.Save(f);
        }
        try{
            var titles=new[]{"QSim · 示例分析","编辑器","命令行","Muxboard","对话","编程助手"};
            plan=new QuickLayout{Basis=prior.Basis.Copy(),Result=prior.Result.Copy()};
            catalog=new List<Live>();
            for(int j=0;j<batch.Length;j++){
                var i=plan.Result.Find(batch[j].Key);
                var src=plan.Basis.Find(i.Key);
                src.Exe=i.Exe=apps[j];i.Alias=src.Alias=j==5?"编程助手":"";
                plan.Keys.Add(i.Key);images[i.Key]=null;
                catalog.Add(new Live{Key=i.Key,Exe=apps[j],Title=titles[j],Class="Example",Rect=i.Rect,Device=i.Device,Resize=true});
            }
            target=catalog[0];Theme(false);Home();Capture("示例预览");
            Purpose(target);Capture("示例用途");
        }finally{
            plan=prior;catalog=list;target=active;images.Clear();Theme(previousDark);Home();
        }
    }
    internal void TestPurposeUi(string key,string folder,Action<bool,string> check){
        if(!test||s.OnlyPid<=0)throw new Exception();
        void Open(){
            var tile=FindTest("tile-"+key);
            if(tile==null)throw new Exception("用途测试没有预览窗");
            tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right)
                {RoutedEvent=UIElement.PreviewMouseRightButtonUpEvent});Win.UpdateLayout();
        }
        Open();check(page==3&&FindTest("use-qsim")!=null,"预览右键打开用途面板");
        var el=(FrameworkElement)Win.Content;
        var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(el);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(folder,"用途和大小.png")))enc.Save(f);
        PressTest("autoUse");check(page==0&&!WindowUse.Resolve(s,s.Get(key)).Override,"单个窗口恢复自动识别");
        Open();PressTest("use-qsim");
        check(page==0&&plan.Result.Find(key).Purpose.Id=="qsim"&&plan.Result.Find(key).Weight==8,"指定分析页后重算预览，无需另开设置");
    }
}
}
