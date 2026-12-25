using System;
using System.Windows;
using System.Windows.Input;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Windows.Threading;
namespace Forma {
internal static partial class Tests {
    static partial void OtherTests(string[] args,Session session){
        if(args.Contains("ui")){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var board=new Board(session,()=>{},Log);
            try{board.Test(Folder,Check);}finally{board.Shutdown();app.Shutdown();}
        }
        if(args.Contains("e2e")){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var board=new Board(session,()=>{},Log);
            try{board.FlowTest(Check);}finally{board.Shutdown();app.Shutdown();}
        }
        if(args.Contains("host"))HostTest(session);
        Geometry(args);
    }
    static partial void Geometry(string[] args);
}
internal sealed partial class Board {
    internal void FlowTest(Action<bool,string> check){
        if(session.OnlyPid<=0)throw new Exception("仅限样窗");
        session.Scan();
        var layout=session.Current();var set=session.Catalog.OrderBy(x=>int.Parse(x.Title.Split(' ').Last())).Take(7).ToList();
        var initial=set.Select(w=>Native.Capture(w)).ToList();
        foreach(var win in set){
            var item=session.Add(layout,win);item.Waiting=false;item.Weight=win==set[0]||win==set[5]?8:2;
            item.Size=Profile.For("Code","");item.Alias=win.Title;
        }
        check(Packing.ArrangeAll(layout)==null&&layout.Items.Count==7&&layout.Items.All(w=>!w.Waiting),"正式界面测试 · 7 个可用样窗");
        Load(layout,layout.Items[3].Key,"测试",false);
        Win.ShowActivated=false;Win.ShowInTaskbar=false;Win.Opacity=.01;Win.Show();
        void Press(string name){Btn(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Win.UpdateLayout();}
        check(Btn("Apply").IsEnabled,"允许确认预览");
        var selected=Current;var before=layout.Items[0].Rect;
        Press("Swap");check(Current.Rect.Equals(before),"面板预览互换");
        Press("Pin");check(Current.Pin,"固定窗口");
        var pinned=Current.Rect;
        Press("Dense");check(Current.Rect.Equals(pinned),"改变策略时钉住的窗口不动");
        Press("Apply");
        check(!Open&&set.All(l=>Native.Read(l.Handle).Diff(layout.Find(l.Key).Rect)<=2),"点击应用，快调面板收起且实窗与预览相同");
        OpenPanel();Press("Undo");check(set.All(w=>Native.Read(w.Handle).Diff(initial.First(x=>x.Key==w.Key).Rect)<=2),"再次打开面板撤销，7 个窗口复原");
        Hide();
    }
    internal void Test(string folder,Action<bool,string> check){
        if(session.OnlyPid<=0)throw new Exception("精细布局测试仅限隔离样窗");
        var layout=session.Current();
        var aliases=new[]{"项目界面","功能开发","调试输出","测试工具","Muxboard","Codex","Folio"};
        var sample=session.Catalog.OrderBy(x=>int.Parse(x.Title.Split(' ').Last())).Take(7).ToArray();
        for(int n=0;n<sample.Length;n++){
            var w=sample[n];var i=session.Add(layout,w);
            i.Size=Profile.For(n<4?"Code":n==4?"chrome":n==5?"ChatGPT":"Folio",aliases[n]);
            i.Weight=n==0||n==5?8:n==4?1:2;
            i.Purpose=WindowUse.For(n<4?"edit":n==4?"mux":n==5?"dialog":"note");
            i.Alias=i.Title=w.Title=aliases[n];
        }
        var error=Packing.ArrangeAll(layout);
        check(error==null&&layout.Items.All(i=>!i.Waiting),"独立界面测试 7 扇样窗可见 "+error);
        var cards=layout.Find(sample[4].Key);var dialogWindow=layout.Find(sample[5].Key);
        var cardRect=cards.Rect;var dialogRect=dialogWindow.Rect;
        check(Packing.Exchange(layout,cards,dialogWindow)!=null&&cards.Rect.Equals(cardRect)&&dialogWindow.Rect.Equals(dialogRect),"卡片和高对话框尺寸不兼容时，拒绝交换并保留原位");
        Load(layout,cards.Key,"按用途试排，核对左侧勾选后再应用。",false);
        check(!Btn("Swap").IsEnabled&&Btn("Swap").ToolTip!=null,"提前说明为什么两个窗口不能直接互换");
        Load(layout,sample[1].Key,"按用途试排，核对左侧勾选后再应用。",false);
        Win.ShowActivated=false;Win.ShowInTaskbar=false;Win.Opacity=.01;Win.Show();
        void Snap(string name){
            Win.UpdateLayout();Render();Win.UpdateLayout();
            var el=(FrameworkElement)Win.Content;
            var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(el);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(Path.Combine(folder,name+".png")))enc.Save(f);
        }
        void Press(string name){Btn(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Win.UpdateLayout();}
        Snap("面板");
        check(maps.Count==session.Monitors.Count&&Draft.Items.Count>0&&Btn("Apply").IsEnabled,"WPF 双屏预览");
        string key=Selected;
        if(Current!=null&&Current.Weight!=8){
            var orig=Current.Rect;Press("Swap");
            check(Current.Weight==8,"点击换到主位");
            Press("Undo");check(Selected==key&&Current.Rect.Equals(orig),"撤销预览");
            Press("Rank4");check(Current.Weight==4,"点击权重");
        }
        Press("Dense");check(Draft.Dense,"切换策略");
        Press("Draw");check(drawing,"启用框选");
        Press("Draw");
        var d=Draft.Screens[0];
        blank=new Blank{Device=d.Id,Rect=new Box(d.Work.X+1100,d.Work.Y+950,455,422)};
        Draft.Blanks.Add(blank);
        var issue=LocalMove(d,null);check(issue==null&&Packing.Check(Draft)==null,"框选预留空间 "+issue);
        blank=Draft.Blanks.First();BlankKeys(Key.Right);check(blank.Rect.X==d.Work.X+1104,"方向键微调");
        Snap("留白");
        var marked=blank.Rect;
        Press("Action");check(Draft.Blanks.Count==0&&EdgeFill.Unused(Draft,d)==0,"删除预留区后立即回填，其他窗口没有缝隙");
        Press("Undo");check(Draft.Blanks.Single().Rect.Equals(marked),"撤销删除后框选区域回到原位");
        ClearBlanks(d);check(Draft.Blanks.Count==0&&EdgeFill.Unused(Draft,d)==0,"清除本屏的框选也回填余下空间");
        Win.Width=1100;Win.Height=715;
        Snap("紧凑面板");
        Press("Chosen");check(rows.Count==Draft.Items.Count,"窗口筛选");
        Press("Standby");check(rows.Count==Draft.Items.Count(x=>x.Waiting),"待切换筛选");
        Press("All");
        var dlg=new Sheet(Win,"控件测试",410);dlg.Field("测试","示例");
        check(dlg.Body.Children.Count!=0,"对话框构建");
        Win.Height=856;
        void Dialog(string name,string shot){
            bool found=false;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            timer.Tick+=(o,e)=>{
                var modal=Application.Current.Windows.Cast<Window>().FirstOrDefault(x=>x!=Win&&x.IsVisible);
                if(modal==null)return;
                timer.Stop();
                try{
                    modal.UpdateLayout();var content=(FrameworkElement)modal.Content;
                    var bmp=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bmp.Render(content);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                    using(var f=File.Create(Path.Combine(folder,shot+".png")))enc.Save(f);
                    found=true;
                }finally{modal.DialogResult=false;}
            };
            timer.Start();Press(name);timer.Stop();
            check(found,"打开与取消"+shot);
        }
        Dialog("FocusMode","智能聚焦");
        IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject{
            for(int j=0;j<VisualTreeHelper.GetChildrenCount(root);j++){
                var child=VisualTreeHelper.GetChild(root,j);
                if(child is T found)yield return found;
                foreach(var x in Descendants<T>(child))yield return x;
            }
        }
        var attempt=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(140)};
        bool played=false,optionsSaved=false;
        string failure="";
        attempt.Tick+=(o,e)=>{
            var dialog=Application.Current.Windows.Cast<Window>().FirstOrDefault(x=>x!=Win&&x.IsVisible);
            if(dialog==null)return;
            try{
                dialog.UpdateLayout();
                var controls=Descendants<Button>(dialog).ToList();
                if(!played){
                    var preview=controls.First(b=>b.Content as string=="预览展开与收回");
                    var slider=Descendants<Slider>(dialog).First();
                    slider.Value=410;
                    var opt=Descendants<CheckBox>(dialog).First(b=>(b.Content as string)?.StartsWith("单击")==true);
                    opt.IsChecked=true;
                    preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    played=true;return;
                }
                var lab=Descendants<TextBlock>(dialog).Any(t=>t.Text=="在小窗里输入"||t.Text=="停下来读输出");
                if(!lab)throw new Exception("预览未进入动画");
                attempt.Stop();optionsSaved=true;
                controls.First(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }catch(Exception err){failure=err.Message;attempt.Stop();dialog.DialogResult=false;}
        };
        attempt.Start();Press("FocusMode");attempt.Stop();
        var read=new Store(session.Store.Folder);
        check(played&&optionsSaved&&read.Current.Focus.Duration==410&&read.Current.Focus.ClickToFocus,"预览播放及设置持久化 "+failure);
        Dialog("Keys","设置");
        Dialog("Tune","校准");
        Dialog("SaveScene","保存");
        Dialog("Help","说明");
        // Show the same topology as the edge regression in the real preview control,
        // with invented labels only. No desktop captures or user window data.
        var prior=session.Catalog;
        try{
            Win.Width=1296;Win.Height=856;
            var demo=Tests.EdgeExample();
            var captions=new[]{"Wind","VS Code","QSim · 示例分析","ChatGPT","Folio","Muxboard · 示例","Xshell"};
            demo.Screens[0].Label="屏 1";demo.Screens[1].Label="屏 2";
            session.Catalog=demo.Items.Select((i,k)=>new Live{Key=i.Key,Title=captions[k],Exe=i.Exe,Device=i.Device,Rect=i.Rect,Resize=i.Resizable}).ToList();
            foreach(var item in demo.Items)icons[item.Key]=null;
            demo=QuickLayout.Solve(demo,"qsim",out var demoError);
            check(demoError==null&&demo.Screens.All(m=>EdgeFill.Unused(demo,m)==0),"双屏贴边示例来自实际预览求解器");
            Load(demo,"qsim","示例",false);
            Win.UpdateLayout();Render();Win.UpdateLayout();
            var shot=new RenderTargetBitmap((int)Stage.ActualWidth,(int)Stage.ActualHeight,96,96,PixelFormats.Pbgra32);
            var backdrop=new DrawingVisual();
            using(var pen=backdrop.RenderOpen())pen.DrawRectangle(Visuals.Color("#EBF0F7"),null,new Rect(0,0,shot.PixelWidth,shot.PixelHeight));
            shot.Render(backdrop);shot.Render(Stage);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot));
            using(var f=File.Create(Path.Combine(folder,"贴边示例.png")))encoder.Save(f);
        }finally{session.Catalog=prior;icons.Clear();}
    }
}
}
