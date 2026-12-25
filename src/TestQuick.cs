using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Forma {
internal static partial class Tests {
    static void TestQuick(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var st=new Store(Path.Combine(Folder,"快捷隔离-"+Process.GetCurrentProcess().Id));
        st.Current=new Store(Program.Root).Current;
        var s=new Session(st);
        var l=s.Catalog.FirstOrDefault(w=>w.Exe=="Code"&&!w.Minimized)??s.Catalog.FirstOrDefault(w=>!w.Minimized);
        using(var watch=new WindowWatch(s)){
            watch.Start();
            var q=new QuickPane(s,watch,_=>{},()=>{},()=>{},Log,true);
            try{q.Show(l?.Key);q.CheckQuick(Folder,Check);}finally{q.Shutdown();app.Shutdown();}
        }
    }
    static int OverlapCount(IEnumerable<Box> boxes){
        var all=boxes.ToArray();int n=0;
        for(int i=0;i<all.Length;i++)for(int j=0;j<i;j++)if(all[i].Overlaps(all[j]))n++;
        return n;
    }
    static void SplitChecks(string[] args){
        var s=new Session(new Store(Program.Root));
        var active=s.Catalog.FirstOrDefault(w=>!w.Minimized&&w.Exe=="Code")??s.Catalog.FirstOrDefault(w=>!w.Minimized);
        var sw=Stopwatch.StartNew();
        var p=QuickLayout.From(s,active?.Key);
        Log("当前桌面 "+s.Catalog.Count+"，最小化 "+s.Catalog.Count(w=>w.Minimized)+"，未最小化 "+s.Catalog.Count(w=>!w.Minimized)+"，预览参与 "+p.Keys.Count+"，耗时 "+sw.ElapsedMilliseconds+" ms");
        foreach(var w in s.Catalog.Where(w=>!w.Minimized)){
            var item=p.Result?.Find(w.Key);
            if(item==null){Log(w.Exe+" 跳过 "+p.Skipped[w.Key]);continue;}
            Log(w.Exe+"  "+(w.Front?"前排":"被遮挡")+"  "+w.Rect.X+","+w.Rect.Y+" "+w.Rect+" → "+item.Rect.X+","+item.Rect.Y+" "+item.Rect+"  "+item.Purpose?.Description+"  最小跟踪 "+item.SystemMinW+"x"+item.SystemMinH);
        }
        if(p.Result!=null)Log("实际原位重叠 "+OverlapCount(p.Basis.Items.Select(i=>i.Rect))+" 对，预览重叠 "+OverlapCount(p.Result.Items.Where(i=>!i.Waiting).Select(i=>i.Rect))+" 对");
        Check(s.Catalog.Count==p.Keys.Count+p.Skipped.Count,"每个识别到的窗口都有参与或具体跳过原因");
        Check(!p.Keys.Any(k=>s.Get(k).Minimized)&&s.Catalog.Where(w=>!w.Minimized&&!s.Data.Page.SkipWindows.Contains(w.Key)&&QuickLayout.Protected(s,w)==null).All(w=>p.Keys.Contains(w.Key)),"被遮挡和同名窗口全部计入，最小化与手动排除除外");
        if(p.Keys.Count>1){
            if(p.Error==null)foreach(var d in p.Result.Screens){
                long free=EdgeFill.Unused(p.Result,d);
                Log(d.Caption+"   未分配 "+free+" 像素，工作区 "+d.Work+"，外边距 "+p.Result.Margin+"，间距 "+p.Result.Gap);
            }
            Check(p.Error==null&&p.Visible==p.Keys.Count&&Packing.Check(p.Result)==null,"只读预览全员平铺，无重叠和越界 "+p.Error);
        }
        if(args.Contains("simulate")){
            ProbeReturns(s,s.Current(),s.Data.Active,"当前分屏");
            if(p.Result!=null&&p.Error==null)ProbeReturns(s,p.Result,p.Result,"快捷预览");
        }
        Check(s.CorrectSpace,"全程只读，不应用用户的真实窗口");
    }
    // Use zero-handle copies. Only query real minimum/maximum sizes, never move or
    // minimize a user's application as part of a desktop diagnostic.
    static void ProbeReturns(Session s,Layout measured,Layout basis,string name){
        var items=measured.Items.Where(i=>!i.Waiting&&s.Get(i.Key)!=null&&!s.Get(i.Key).Minimized).ToList();
        int done=0,skipped=0,affected=0,drift=0;
        foreach(var away in items){
            var d=measured.Screen(away.Device);
            var live=items.ToDictionary(i=>i.Key,i=>new Live{Key=i.Key,Title=i.Title,Exe=i.Exe,Class=i.Class,
                Device=i.Device,Rect=i.Rect,Resize=i.Resizable,Fingerprint=i.Fingerprint});
            var slots=items.Select(i=>ReturnSlot.Capture(i,live[i.Key],i.Rect)).ToList();
            var vacant=live[away.Key];
            ReflowPlan Step(IEnumerable<ReturnSlot> state,bool down){
                vacant.Minimized=down;
                var plan=ReflowPlan.Build(basis,d,state,live,new Dictionary<string,Live>(),(w,i,screen)=>{
                    var actual=s.Get(w.Key);WindowUse.Describe(s,i,actual);Native.Measure(actual,i,screen);
                });
                if(plan.Deferred)return plan;
                foreach(var update in plan.Targets){
                    if(update.Key.Device!=d.Id||update.Key.H!=0||update.Key.Minimized)throw new Exception("跨屏或目标选择错误");
                    update.Key.Rect=update.Value;
                }
                if(OverlapCount(live.Values.Where(w=>!w.Minimized&&w.Device==d.Id).Select(w=>w.Rect))!=0)
                    throw new Exception("模拟补位重叠");
                return plan;
            }
            var downPlan=Step(slots,true);
            var upPlan=downPlan.Deferred?null:Step(downPlan.Next,false);
            if(upPlan==null||upPlan.Deferred){skipped++;Log(name+" · "+away.Exe+" 因已有约束暂缓");continue;}
            int shift=items.Max(i=>live[i.Key].Rect.Diff(i.Rect));
            drift=Math.Max(drift,shift);done++;affected=Math.Max(affected,downPlan.Targets.Count);
            Log(name+" · "+away.Exe+" → "+string.Join("、",downPlan.Targets.Select(p=>p.Key.Exe+" "+p.Value))+
                "，归还后最大边界差 "+shift+" px");
        }
        int tolerance=measured.Screens.Max(d=>Math.Max(4,d.Px(8)));
        Check(drift<=tolerance&&done+skipped==items.Count,name+"逐窗模拟完成 "+done+"，暂缓 "+skipped+"，最多调整 "+affected+" 扇，最大边界差 "+drift+" px");
    }
}
internal sealed partial class QuickPane {
    internal QuickLayout Plan=>plan;
    internal Button FindTest(string tag){
        Button Find(DependencyObject root){
            if(root is Button b&&(string)b.Tag==tag)return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var hit=Find(VisualTreeHelper.GetChild(root,i));if(hit!=null)return hit;
            }
            return null;
        }
        Win.UpdateLayout();return Find(Win);
    }
    void ClickTest(Button b){
        if(!test||b==null||!b.IsEnabled)throw new Exception("按钮不可用 "+b?.Tag);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Win.UpdateLayout();
    }
    internal void PressTest(string tag)=>ClickTest(FindTest(tag));
    internal void CheckQuick(string folder,Action<bool,string> check){
        if(!test)throw new Exception();
        void Snap(string name){
            Win.UpdateLayout();
            var el=(FrameworkElement)Win.Content;
            var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(el);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(Path.Combine(folder,name+".png")))enc.Save(f);
        }
        void Redact(){
            int n=0;
            foreach(var w in catalog)w.Title=LocalWindows.Name(w.Exe)+" · 本地演示窗口 "+(++n);
            foreach(var i in plan.Result?.Items??new List<Item>())i.Alias="";
            foreach(var i in s.Data.Active.Items)i.Alias="";
        }
        Redact();Theme(false);Home();Snap("快捷面板");
        check(Visible&&page==0&&plan.Keys.Count>1&&plan.Error==null,"首页是当前屏幕和真实分屏预览");
        var other=plan.Result.Items.FirstOrDefault(w=>!w.Required&&w.Weight!=8);
        if(other!=null){
            PressTest("tile-"+other.Key);
            check(plan.Result.Find(other.Key).Weight==8&&Packing.Check(plan.Result)==null,"点击预览指定主力，其余窗口不叠放");
        }
        PressTest("windows");Snap("选择窗口");
        check(page==2&&choices.Count==plan.Keys.Count,"窗口清单和真实参与数字一致");
        PressTest("clear");check(choices.Count==0&&!FindTest("confirm").IsEnabled,"空清单不能应用");
        PressTest("allOpen");check(choices.Count==catalog.Count(w=>!w.Minimized&&QuickLayout.Protected(s,w)==null),"全选未最小化，包含被完全挡住的应用");
        PressTest("confirm");Redact();check(page==0&&plan.Error==null,"修改清单后重新预览");
        ClickTest(UI<Button>("Options"));Snap("简洁设置");
        bool paused=pref.Paused;
        PressTest("auto");check(pref.Paused!=paused,"暂停与恢复");PressTest("auto");
        bool follow=pref.Reflow;
        PressTest("reflow");check(pref.Reflow!=follow,"关闭或最小化时的自动补位开关");PressTest("reflow");
        bool remember=pref.PlaceNew;
        PressTest("memory");check(pref.PlaceNew!=remember,"位置记忆开关");PressTest("memory");
        bool enabled=s.Data.Focus.Enabled;
        PressTest("enlarge");check(s.Data.Focus.Enabled!=enabled,"智能聚焦开关");PressTest("enlarge");
        check(!login.Exists,"首次启动不注册开机启动");
        PressTest("login");check(login.Enabled,"隔离目录内创建托盘启动快捷方式");
        PressTest("login");check(!login.Exists,"撤销测试启动快捷方式");
        PressTest("done");Theme(true);Redact();Home();Snap("快捷面板深色");
        ClickTest(UI<Button>("Dismiss"));check(!Visible,"快捷面板收起");
    }
}
}
