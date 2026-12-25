using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace Forma {
internal static class Visuals {
    static Dictionary<string,SolidColorBrush> cache=new Dictionary<string,SolidColorBrush>();
    public static SolidColorBrush Color(string hex){
        if(!cache.ContainsKey(hex)){
            var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);brush.Freeze();cache[hex]=brush;
        }
        return cache[hex];
    }
    public static string Fill(int w)=>w==8?"#C4DDFE":w==4?"#E4DEFF":w==2?"#CFEEE7":"#E1E8F0";
    public static string Ink(int w)=>w==8?"#14478C":w==4?"#5A4198":w==2?"#155C51":"#415570";
    public static string Edge(int w)=>w==8?"#83B2F4":w==4?"#B7A6E7":w==2?"#87C9BE":"#B1C0D3";
    public static TextBlock Text(string s,double size,string color,bool strong=false)=>new TextBlock{Text=s,FontSize=size,Foreground=Color(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    public static void Active(Button b,bool yes,int w=0){
        b.Background=Color(yes?(w==0?"#E7F0FF":Fill(w)):"#FFFFFF");
        b.BorderBrush=Color(yes?(w==0?"#74A8EF":Edge(w)):"#D8E2ED");
        b.Foreground=Color(yes?(w==0?"#104FA9":Ink(w)):"#37516F");
        b.FontWeight=yes?FontWeights.SemiBold:FontWeights.Normal;
    }
    public static ImageSource Icon(){
        using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location)){
            var img=Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(32,32));img.Freeze();return img;
        }
    }
}
// A transient native DWM preview. Content stays in the compositor, never saved.
internal class Peek {
    [StructLayout(LayoutKind.Sequential)] struct Props {
        public uint flags;public Native.R dest,src;public byte opacity;public int visible,client;
    }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr to,IntPtr from,out IntPtr handle);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr handle);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr h,ref Props p);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr h,out Native.P size);
    IntPtr link;
    Window bubble;
    readonly DispatcherTimer delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(560)};
    FrameworkElement target;Live live;Window owner;
    public Peek(Window win){owner=win;delay.Tick+=(o,e)=>{delay.Stop();Show();};}
    public void Schedule(FrameworkElement row,Live w){Close();target=row;live=w;delay.Start();}
    void Show(){
        if(!owner.IsActive||target==null||!target.IsMouseOver||!target.IsLoaded||!Native.Same(live))return;
        try{
            var p=owner.PointFromScreen(target.PointToScreen(new Point(target.ActualWidth+14,0)));
            bubble=new Window{ShowInTaskbar=false,ShowActivated=false,Owner=owner,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=Visuals.Color("#172D48"),
                Width=344,Height=216,Left=owner.Left+p.X,Top=Math.Min(owner.Top+p.Y+24,owner.Top+owner.ActualHeight-260),Focusable=false};
            bubble.Show();
            var handle=new WindowInteropHelper(bubble).Handle;
            if(DwmRegisterThumbnail(handle,live.Handle,out link)!=0||DwmQueryThumbnailSourceSize(link,out Native.P s)!=0||s.X<=0||s.Y<=0){Close();return;}
            var scale=PresentationSource.FromVisual(bubble).CompositionTarget.TransformToDevice.M11;
            double ratio=Math.Min(332.0/s.X,204.0/s.Y);
            int w=(int)(s.X*ratio*scale),h=(int)(s.Y*ratio*scale);
            var props=new Props{flags=1|4|8,dest=new Native.R(new Box((int)(172*scale)-w/2,(int)(108*scale)-h/2,w,h)),opacity=255,visible=1};
            if(DwmUpdateThumbnailProperties(link,ref props)!=0)Close();
        }catch{Close();}
    }
    public void Close(){
        delay.Stop();
        if(link!=IntPtr.Zero){DwmUnregisterThumbnail(link);link=IntPtr.Zero;}
        if(bubble!=null){bubble.Close();bubble=null;}
        target=null;
    }
}
internal sealed partial class Board {
    readonly Session session;
    readonly Action keysChanged;
    readonly Action<string> notify;
    readonly Peek peek;
    public readonly Window Win;
    public Layout Draft;
    public string Selected;
    public bool Dirty {get;private set;}
    public bool Open=>Win.IsVisible;
    readonly List<Layout> undo=new List<Layout>();
    readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>();
    readonly Dictionary<string,Border> rows=new Dictionary<string,Border>();
    string status="",scene="";
    int tab;
    Blank blank;
    bool drawing,closing,loading,warning;
    T UI<T>(string n) where T:class=>(T)Win.FindName(n);
    Button Btn(string n)=>UI<Button>(n);
    TextBlock Txt(string n)=>UI<TextBlock>(n);
    void Click(string n,Action action)=>Btn(n).Click+=(o,e)=>{peek.Close();action();};
    Canvas Stage=>UI<Canvas>("Stage");
    Item Current=>Draft?.Find(Selected);
    Display ActiveScreen=>Draft.Screen(blank?.Device??Current?.Device??session.Get(Selected)?.Device??Draft.Screens.First(s=>s.Primary).Id);
    ImageSource GetIcon(Live live){
        if(live==null)return null;
        if(!icons.TryGetValue(live.Key,out var image)){
            image=Native.SmallIcon(live.Handle);icons[live.Key]=image;
        }
        return image;
    }
    public Board(Session s,Action rebind,Action<string> info){
        session=s;keysChanged=rebind;notify=info;
        Win=(Window)XamlReader.Parse(Markup.Panel);
        peek=new Peek(Win);
        Win.Icon=Visuals.Icon();UI<Image>("Logo").Source=Win.Icon;
        var primary=s.Monitors.First(d=>d.Primary);
        Win.Width=Math.Max(Win.MinWidth,Math.Min(Win.Width,primary.Dip(primary.Work.W)-54));
        Win.Height=Math.Max(Win.MinHeight,Math.Min(Win.Height,primary.Dip(primary.Work.H)-54));
        Win.Closing+=(o,e)=>{if(!closing){e.Cancel=true;Hide();}};
        Win.Deactivated+=(o,e)=>peek.Close();
        Win.PreviewKeyDown+=KeyDown;
        UI<TextBox>("Search").TextChanged+=(o,e)=>{if(!loading&&Draft!=null){UI<TextBlock>("Watermark").Visibility=UI<TextBox>("Search").Text.Length==0?Visibility.Visible:Visibility.Collapsed;RenderList();}};
        UI<ScrollViewer>("Scroller").ScrollChanged+=(o,e)=>peek.Close();
        Click("Suggest",()=>Preset(true));Click("Visible",()=>Preset(false));Click("Refresh",Refresh);
        Click("All",()=>Filter(0));Click("Chosen",()=>Filter(1));Click("Standby",()=>Filter(2));
        Click("CheckMenu",CheckMenu);Click("Scenes",SceneMenu);Click("SaveScene",SaveScene);
        Click("Recovery",RecoverMenu);Click("Keys",Settings);Click("FocusMode",ShowFocus);Click("Help",Instructions);
        Click("Protect",()=>Policy(false));Click("Dense",()=>Policy(true));
        Click("Draw",()=>{drawing=!drawing;blank=null;Hint(drawing?"拖出要保留的区域，可划多块。Esc 退出框选。":"已退出框选。");Render();});
        Click("Arrange",()=>Repack(ActiveScreen));
        Click("ArrangeAll",()=>Menu(Btn("ArrangeAll"),new[]{Entry("按原屏分别整理",()=>Repack(null)),Entry("跨屏均衡 · 尝试安放待切换窗口",()=>Repack(null,true)),Entry("重新从实际位置开始",Reset)}));
        Click("Cancel",Hide);Click("Apply",Commit);Click("Undo",Undo);
        foreach(int w in Roles.All)Click("Rank"+w,()=>Rank(w));
        Click("Pin",()=>Toggle("pin"));Click("Must",()=>Toggle("must"));Click("Tune",Tune);Click("More",()=>ItemMenu(Btn("More")));
        Click("Swap",()=>Swap(null));Click("Zoom",()=>Zoom());
        Click("Action",()=>{if(blank!=null)DropBlank();else if(Selected!=null)Participate(Selected,true);else Preset(true);});
        InitCanvas();
    }
    public void OpenPanel(string key=null){
        if(!Open){
            session.Scan();icons.Clear();
            Win.Title="Forma · 随形  ·  "+(session.Data.Page.Name.Length>0?session.Data.Page.Name:"当前虚拟桌面")+"   |   3.2";
            var l=session.Current();
            if(l.Items.Count==0&&l.Blanks.Count==0&&session.Data.Active.Items.Count==0&&session.Data.Original==null){
                l=session.Start(false);
                var err=Packing.ArrangeAll(l);
                Load(l,key,err??"首次试排 · 已选中全部普通窗口，核对后应用。",false);
            }else{
                foreach(var i in l.Items.Where(i=>!i.Waiting))Native.Measure(session.Get(i.Key),i,l.Screen(i.Device));
                bool adjusted=EdgeFill.Preview(l);
                Load(l,key,adjusted?"已预览贴边排版。点「应用布局」生效，取消不会移动窗口。":"显示当前实际位置。点「整理本屏」预览新的排法。",false);
            }
            if(!string.IsNullOrWhiteSpace(session.Message)){Hint(session.Message,true);session.Message="";RenderStatus();}
            Win.Show();
        }else if(key!=null&&session.Get(key)!=null)Select(key);
        if(Win.WindowState==WindowState.Minimized)Win.WindowState=WindowState.Normal;
        Win.Activate();Win.Focus();
    }
    public void Shutdown(){closing=true;peek.Close();Win.Close();}
    public void Hide(){peek.Close();Win.Hide();undo.Clear();Dirty=false;drawing=false;blank=null;scene="";}
    void Load(Layout layout,string key,string text,bool changed){
        loading=true;Draft=layout;Selected=key!=null&&session.Get(key)!=null&&layout.Find(key)!=null?key:layout.Items.FirstOrDefault(x=>x.Weight==8)?.Key??layout.Items.FirstOrDefault()?.Key;
        blank=null;drawing=false;tab=0;Dirty=changed;undo.Clear();scene="";
        UI<TextBox>("Search").Clear();Txt("Watermark").Visibility=Visibility.Visible;loading=false;
        Hint(text);Render();
    }
    void Reset(){session.Scan();Load(session.Current(),null,"已按实际桌面重新读取。",false);}
    void Refresh(){
        session.Scan();icons.Clear();
        var missing=Draft.Items.RemoveAll(x=>session.Get(x.Key)==null);
        if(Layout.Topology(Draft.Screens)!=Layout.Topology(session.Monitors)){
            Draft.Remap(session.Monitors);Packing.ArrangeAll(Draft);undo.Clear();
        }
        foreach(var x in Draft.Items)x.Bind(session.Get(x.Key));
        if(session.Get(Selected)==null)Selected=Draft.Items.FirstOrDefault()?.Key;
        Hint(missing>0?"已移除 "+missing+" 个关闭的窗口。":"已刷新窗口列表。实际位置可从「全部整理」菜单重新读取。");
        Render();
    }
    void Push(Layout old){
        undo.Add(old);if(undo.Count>20)undo.RemoveAt(0);
        Dirty=true;
    }
    void Change(Func<string> operation,string text,bool retainError=false){
        var old=Draft.Copy();string issue=operation();
        if(issue==null||retainError)Push(old);else Draft=old;
        blank=null;drawing=false;Hint(issue??text,issue!=null);Render();
    }
    void Preset(bool developer){
        session.Scan();var fresh=session.Start(developer);
        if(fresh.Items.Count==0){Hint("未发现符合条件的普通窗口，请手动勾选。",true);RenderStatus();return;}
        var old=Draft.Copy();fresh.Blanks=old.Blanks.Select(b=>b.Copy()).ToList();
        fresh.Dense=old.Dense;fresh.Margin=old.Margin;fresh.Gap=old.Gap;
        var issue=Packing.ArrangeAll(fresh);
        Draft=fresh;Push(old);scene="";drawing=false;blank=null;tab=0;UI<TextBox>("Search").Clear();
        Selected=fresh.Items.FirstOrDefault(x=>x.Weight==8)?.Key??fresh.Items[0].Key;
        Hint(issue??(developer?"开发双屏 · 已按应用和原位置试排。可逐个修改角色。":"已加入全部普通窗口，包括被挡住的窗口。"),issue!=null);
        Render();
    }
    void Repack(Display d,bool cross=false){
        Change(()=>d==null?Packing.ArrangeAll(Draft,cross):Packing.Arrange(Draft,d),d==null?cross?"已尝试跨屏安放待切换窗口。":"两屏分别整理，可继续调整。":d.Caption+" 已重新试排。");
    }
    void Policy(bool dense){
        if(Draft.Dense==dense)return;
        Change(()=>{Draft.Dense=dense;return Packing.ArrangeAll(Draft);},dense?"优先让更多窗口同屏。":"优先保留主窗口的舒适尺寸。");
    }
    void Hint(string text,bool error=false){status=text;warning=error;}
    void Filter(int n){tab=n;RenderList();UI<ScrollViewer>("Scroller").ScrollToHome();}
    void Select(string key,bool scroll=false){
        Selected=key;blank=null;drawing=false;
        Hint(Current==null?"选中的是未参与窗口。勾选后加入布局。":Current.Waiting?"此窗口待切换。可提高权重，或与其他窗口交换。":"在下方调整角色和尺寸，也可直接拖动预览。");
        Render();
        if(scroll&&rows.TryGetValue(key,out var row))row.BringIntoView();
    }
    void Participate(string key,bool add){
        var live=session.Get(key);if(live==null)return;
        Selected=key;
        Change(()=>{
            if(!add){
                var prior=Draft.Find(key);
                if(prior!=null){Draft.Items.Remove(prior);EdgeFill.Preview(Draft,Draft.Screen(prior.Device));}
                return null;
            }
            var i=session.Add(Draft,live);var d=Draft.Screen(i.Device);Native.Measure(live,i,d);
            if(!Packing.FitSingle(Draft,i,d))return Packing.Arrange(Draft,d);
            return null;
        },add?"已加入预览。只在点击应用后移动窗口。":"已取消管理。该窗口不会被移动或关闭。",true);
    }
    void Rank(int rank){
        var i=Current;if(i==null||i.Weight==rank)return;
        Change(()=>Packing.ChangeWeight(Draft,i,rank),"当前窗口 → "+Roles.Text(rank)+"。"+(i.Pin?"已钉住，尺寸保持不变。":"仅调整所属屏。"));
    }
    void Toggle(string what){
        var i=Current;if(i==null)return;
        Change(()=>{
            if(what=="pin"){
                if(i.Waiting)return "请先让窗口上屏，再钉住。";
                i.Pin=!i.Pin;
            }else if(what=="must"){
                i.Must=!i.Must;
                if(i.Waiting&&i.Must)return Packing.Arrange(Draft,Draft.Screen(i.Device));
            }else i.LockScreen=!i.LockScreen;
            return null;
        },"已更新窗口规则，点击应用后生效。");
    }
    void Swap(Item other){
        var i=Current;if(i==null)return;
        var target=other??Draft.Items.FirstOrDefault(x=>x.Device==i.Device&&x.Weight==8&&x!=i&&!x.Waiting);
        if(target==null){Rank(8);return;}
        Change(()=>Packing.Exchange(Draft,i,target),"两个窗口已交换位置和角色，其余窗口不动。");
    }
    void MoveTo(Display d){
        var i=Current;if(i==null)return;
        Change(()=>{
            if(i.Pin||i.LockScreen)return "请先解除位置或屏幕固定。";
            if(i.Weight==8&&Draft.On(d).Any(w=>w.Weight==8))i.Weight=4;
            var source=Draft.Screen(i.Device);
            if(!Packing.FitSingle(Draft,i,d)){
                i.Rect=i.Rect.Map(source.Work,d.Work);i.Device=d.Id;
                var issue=Packing.Arrange(Draft,d);if(issue!=null)return issue;
            }
            EdgeFill.Preview(Draft,source);
            return null;
        },"已移到 "+d.Caption+"。");
    }
    void Zoom(bool keep=false){
        var k=Selected;if(k==null)return;
        string reason=session.Controller.Manual(k,false,keep);
        if(reason==null){
            if(Dirty){Hint("已操作真实窗口。预览仍保留，应用前请收回。");Render();}
            else Hide();
            var live=session.Get(k);if(live!=null){Native.Raise(live);Native.SetForegroundWindow(live.Handle);}
        }else{Hint(reason,true);RenderStatus();}
    }
    void Commit(){
        string issue=Packing.Check(Draft);
        if(issue!=null){Alert(issue);return;}
        if(session.Data.Zooms.Count!=0){Alert("请先用托盘菜单或「恢复」收回临时放大的窗口。");return;}
        session.Scan();
        var wait=session.ToMinimize(Draft);
        if(wait.Count>0){
            var dialog=new Sheet(Win,"核对待切换名单",570);
            dialog.Line("以下 "+wait.Count+" 个窗口将最小化，不会关闭。取消后可将需要保留的窗口设为「始终可见」。");
            var names=new ListBox{MaxHeight=300,Margin=new Thickness(0,12,0,0),BorderBrush=Visuals.Color("#D9E4F0")};
            foreach(var w in wait){
                var name=Visuals.Text(Draft.Screen(w.Device).Label+"  ·  "+w.Exe+"   "+w.Name,13,"#284464");
                name.ToolTip=w.Name;name.Margin=new Thickness(6,4,6,4);name.MaxWidth=432;names.Items.Add(name);
            }
            dialog.Body.Children.Add(names);
            if(!dialog.Show("允许收起并应用"))return;
        }
        string res=session.Apply(Draft,wait.Count>0);
        if(res!=null){Hint(res,true);Alert(res);Render();return;}
        Hide();
    }
    public void Undo(){
        if(Open&&undo.Count>0){
            Draft=undo.Last();undo.RemoveAt(undo.Count-1);
            Dirty=undo.Count>0;blank=null;drawing=false;
            Hint("已撤销一步预览。");Render();return;
        }
        Recover(session.Data.History.LastOrDefault(),true);
    }
    void Recover(Snapshot snap,bool pop){
        if(snap==null){notify("尚无可恢复的布局。");return;}
        if(Open&&Dirty&&!Ask("放弃这次预览并恢复实际窗口位置？"))return;
        string res=session.Restore(snap,pop);
        if(Open){Load(session.Current(),Selected,res??session.Message,false);Win.Activate();}else notify(res??session.Message);
        if(res!=null&&Open)Alert(res);
    }
    void KeyDown(object o,KeyEventArgs e){
        if(e.Key==Key.Escape){e.Handled=true;if(CancelDrag())return;
            if(drawing||blank!=null){drawing=false;blank=null;Render();}else Hide();return;}
        if(Keyboard.FocusedElement is TextBox)return;
        if(e.Key==Key.Enter){if(Btn("Apply").IsEnabled)Commit();e.Handled=true;return;}
        if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control){Undo();e.Handled=true;return;}
        if(blank!=null&&BlankKeys(e.Key)){e.Handled=true;return;}
        int n=(int)e.Key-(int)Key.D1;if(n<0||n>3)n=(int)e.Key-(int)Key.NumPad1;
        if(n>=0&&n<=3&&Keyboard.Modifiers==ModifierKeys.None){Rank(Roles.All[n]);e.Handled=true;}
    }
}
}
