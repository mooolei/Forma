using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
namespace Forma {
internal static partial class Tests {
    static void StackChecks(Session s,List<Live> windows,List<Placement> originals){
        if(s.OnlyPid<=0||windows.Any(w=>Native.PidOf(w.Handle)!=s.OnlyPid))throw new Exception("操作限定在测试进程");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var landscape=s.Monitors.First(d=>!d.Tall);var portrait=s.Monitors.First(d=>d.Tall);
        var batch=windows.Take(6).ToList();
        using(var watcher=new WindowWatch(s)){
            watcher.Start();
            var quick=new QuickPane(s,watcher,_=>{},()=>{},()=>{},Log,true);
            void Show()=>quick.Show(batch[0].Key);
            void PlanDetails(QuickLayout p){
                Log("预览 "+p.Keys.Count+" 对应 "+p.Visible+" 个，跨物理屏 "+p.Transfers+"，"+(p.Error??"可行"));
                if(p.Result!=null)foreach(var i in p.Result.Items)Log("样窗 "+(windows.FindIndex(w=>w.Key==i.Key)+1)+" "+i.Rect.X+","+i.Rect.Y+" "+i.Rect+(i.Waiting?" 待切换":""));
            }
            void Verify(QuickLayout p,string tag){
                var layout=p.Result;
                s.Scan();
                var actual=p.Keys.Select(key=>s.Get(key)).ToList();
                int n=OverlapCount(actual.Select(w=>w.Rect));
                Check(!quick.Visible&&n==0&&actual.All(w=>!w.Minimized&&!w.Maximized&&w.Rect.Diff(layout.Find(w.Key).Rect)<=2&&
                    s.Monitors.Any(d=>d.Work.Contains(w.Rect))),tag+"  "+actual.Count+" 扇，重叠 "+n+" 对，全部实测位置符合预览");
                Check(s.Monitors.All(d=>actual.Sum(w=>w.Rect.Intersect(d.Work).Area)==d.Work.Area),
                    tag+"  两块工作区实测均无未分配像素");
            }
            try{
                foreach(var w in windows.Skip(6))Native.Minimize(w);
                var one=new Box(landscape.Work.X+134,landscape.Work.Y+95,1200,790);
                Native.Move(batch.ToDictionary(w=>w,w=>one));s.Scan();
                Check(OverlapCount(batch.Select(w=>Native.Read(w.Handle)))==15,"同应用六个真实窗口叠在一个位置，原始重叠 15 对");
                Check(s.Catalog.Count(w=>w.Front)==1,"只有最上面一个被旧的前排筛选看见");
                Check(s.Start(false).Items.Count==6,"精细布局的全部窗口包含其余五扇");
                var max=new Placement{State=3,Key=batch[0].Key,Normal=Native.Capture(batch[0]).Normal,Device=landscape.Id};
                Check(Native.Restore(batch[0],max)&&Native.IsZoomed(batch[0].Handle),"最上层样窗最大化，盖住其他样窗");
                Show();
                var p=quick.Plan;PlanDetails(p);
                Check(p.Keys.Count==6&&p.Visible==6&&p.Error==null&&p.Skipped.Count==6,"快捷面板逐窗选择，包含完全遮住的同进程窗口");
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\Forma.Arm."+s.OnlyPid))
                using(var bounced=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\Forma.Drift."+s.OnlyPid)){
                    Check(PostMessage(batch[2].Handle,0x83AA,IntPtr.Zero,IntPtr.Zero)&&ready.WaitOne(900),"模拟应用会延时改回原位置");
                    quick.PressTest("arrange");Pump(70);
                    Check(bounced.WaitOne(350),"观察到应用在收到新尺寸后自行改回");
                    Verify(p,"点击一键分屏后校正延迟写回");
                }
                Pump(1200);Verify(p,"重绘后复查");
                Check(windows.Skip(6).All(w=>Native.IsIconic(w.Handle)),"原来最小化的应用全程不弹出");
                Show();quick.PressTest("undoLayout");Pump(100);
                Check(Native.IsZoomed(batch[0].Handle)&&batch.Skip(1).All(w=>Native.Read(w.Handle).Diff(one)<=2),"撤销还原先前最大化状态和重叠位置");
                var profile=new[]{"Code","chrome","chrome","ChatGPT","Xshell","Folio5"};
                var positions=batch.Select((w,i)=>new {window=w,rect=i<3?one:new Box(portrait.Work.X+80,portrait.Work.Y+420,1200,900)}).ToDictionary(x=>x.window,x=>x.rect);
                Native.Move(positions);s.Scan();
                s.Data.Active=new Layout{Screens=s.Monitors.Select(m=>m.Copy()).ToList(),Dense=true};
                int k=0;
                foreach(var l in batch){
                    if(k==2)WindowUse.Set(s,s.Get(l.Key),"mux");
                    var i=s.Add(s.Data.Active,s.Get(l.Key));i.Size=Profile.For(profile[k],k==2?"Muxboard":"");
                    i.Weight=new[]{2,4,1,4,2,2}[k];i.Manual=true;k++;
                }
                Check(OverlapCount(batch.Select(w=>Native.Read(w.Handle)))==6,"按实测应用约束，横竖屏各三窗完全重叠");
                Show();p=quick.Plan;PlanDetails(p);
                Check(p.Error==null&&p.Keys.Count==6&&p.Result.Items.All(i=>i.Key==batch[2].Key?i.Rect.H>=440&&i.Rect.H<=456:i.Rect.H>=500),"使用编辑器、浏览器、对话、终端与笔记的尺寸规则");
                quick.PressTest("tile-"+batch[1].Key);
                Check(quick.Plan.Result.Find(batch[1].Key).Weight==8,"面板点选浏览器主位");
                quick.PressTest("arrange");Pump(400);Verify(p,"双屏各自分开");
                Show();p=quick.Plan;
                Check(p.Error==null&&p.Result.Items.All(i=>i.Rect.Diff(s.Get(i.Key).Rect)<=2),"再次打开同一布局，位置不漂移");
                quick.PressTest("windows");quick.ToggleTest(windows[11].Key,true);quick.PressTest("confirm");
                p=quick.Plan;
                PlanDetails(p);
                var hard=p.Basis.Find(windows[11].Key);
                Check(hard!=null&&hard.SystemMinW>=790&&hard.SystemMinH>=470,"实测读取应用声明的最小尺寸 "+hard?.SystemMinW+" × "+hard?.SystemMinH);
                Check(p.Keys.Count==7&&p.Error==null,"勾选一扇已最小化的样窗加入预览");
                quick.PressTest("arrange");Pump(480);Verify(p,"手动加入第七扇窗口");
                Check(windows.Skip(6).Take(5).All(w=>Native.IsIconic(w.Handle)),"其余未勾选的最小化窗口保持不动");
                Show();p=quick.Plan;Native.Minimize(batch[2]);var history=s.Data.History.Count;
                quick.PressTest("arrange");
                Check(quick.Visible&&s.Data.History.Count==history&&Native.IsIconic(batch[2].Handle)&&quick.Plan.Keys.Count==6,"预览后状态变更，不照旧计划强行搬动");
                quick.Hide();
                s.Data.Active=new Layout{Screens=s.Monitors.Select(m=>m.Copy()).ToList()};
                s.Data.Page.Sizes.Clear();
                Native.Move(windows.ToDictionary(w=>w,w=>one));s.Scan();Show();p=quick.Plan;PlanDetails(p);
                Check(p.Error==null&&p.Keys.Count==12&&p.Visible==12,"十二窗挤在同一屏时全部参与，空闲物理屏可分担");
                quick.PressTest("arrange");Pump(1150);Verify(p,"12 窗从 66 对重叠恢复");
                Check(p.Result.Screens.All(d=>p.Result.On(d).Any()),"两块物理屏都利用");
                Show();var repeated=quick.Plan;
                Check(repeated.Error==null&&repeated.Transfers==0&&repeated.Result.Items.All(i=>i.Rect.Diff(s.Get(i.Key).Rect)<=2),"12 窗再次打开预览不漂移");
                quick.Hide();
                // Repeat the seven-window regression at native resolution. The first
                // test window models a client with a fixed 1097 x 617 visible frame.
                var example=EdgeExample(true);
                var seven=windows.Take(example.Items.Count).ToList();
                foreach(var w in windows.Skip(seven.Count))Native.Minimize(w);
                var before=seven.Select((w,index)=>new{w,rect=example.Items[index].Rect}).ToDictionary(z=>z.w,z=>z.rect);
                Native.Move(before);s.Scan();
                s.Data.Page.Sizes.Clear();
                s.Data.Active=new Layout{Screens=s.Monitors.Select(m=>m.Copy()).ToList()};
                for(int index=0;index<seven.Count;index++){
                    var w=s.Get(seven[index].Key);var template=example.Items[index];
                    WindowUse.Set(s,w,template.Purpose.Id);
                    var i=s.Add(s.Data.Active,w);i.Size=template.Size.Copy();i.Weight=template.Weight;
                    if(!template.Resizable)i.Size.Calibrated=true;
                }
                Show();p=quick.Plan;
                Check(p.Keys.Count==7&&p.Error==null&&p.Result.Find(seven[2].Key).Rect.Equals(new Box(1097,0,1463,1392)),
                    "七窗复现，分析页从居中 1100 像素高调整到整列 1392 像素高");
                quick.PressTest("arrange");Pump(350);Verify(p,"从旧版居中空带与一像素重叠恢复");
                Check(Native.Read(seven[0].Handle).Equals(new Box(0,0,1097,617))&&
                    Native.Read(seven[1].Handle).Equals(new Box(0,617,1097,775))&&
                    Native.Read(seven[2].Handle).Equals(new Box(1097,0,1463,1392))&&
                    Native.Read(seven[5].Handle).W==1440&&Native.Read(seven[5].Handle).H<=456,
                    "逐像素回读固定窗口、编辑器、分析页与竖屏卡片，全部符合目标边界");
                var applied=seven.ToDictionary(w=>w,w=>Native.Read(w.Handle));
                var code=seven[1];var offset=applied[code];offset.X++;offset.W--;
                Native.Move(new Dictionary<Live,Box>{{code,offset}});
                Show();p=quick.Plan;quick.PressTest("arrange");Pump(190);Verify(p,"再分屏修补一像素手动偏移");
                Check(Native.Read(code.Handle).Equals(applied[code]),"应用阶段处理一像素的缝隙");
                Show();quick.PressTest("undoLayout");Pump(100);
                Check(Native.Read(code.Handle).Equals(offset),"撤销能找回手动的一像素偏移");
                Show();quick.PressTest("undoLayout");Pump(100);
                Check(before.All(pair=>Native.Read(pair.Key.Handle).Equals(pair.Value)),"再次撤销，七窗回到原来尺寸和位置");
                Check(s.Data.Pending==null,"没有残留未完成状态");
            }finally{
                quick.Shutdown();
                foreach(var l in windows)Native.Restore(l,originals.First(b=>b.Key==l.Key));
                app.Shutdown();
            }
        }
    }
}
internal sealed partial class QuickPane {
    internal void ToggleTest(string key,bool value){
        if(!test||s.OnlyPid<=0||page!=2)throw new Exception();
        foreach(var expander in body.Children.OfType<Expander>())expander.IsExpanded=true;
        Win.UpdateLayout();
        CheckBox Find(DependencyObject el){
            if(el is CheckBox box&&(string)box.Tag==key)return box;
            for(int j=0;j<System.Windows.Media.VisualTreeHelper.GetChildrenCount(el);j++){
                var hit=Find(System.Windows.Media.VisualTreeHelper.GetChild(el,j));
                if(hit!=null)return hit;
            }
            return null;
        }
        var b=Find(Win);
        if(b==null||!b.IsEnabled)throw new Exception("没有选择框");
        b.IsChecked=value;
    }
}
}
