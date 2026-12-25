using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Forma {
internal static partial class Native {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int field,ref int value,int length);
    public static void StyleFlyout(IntPtr h,bool dark){
        int color=dark?1:0,round=2;
        DwmSetWindowAttribute(h,20,ref color,4);DwmSetWindowAttribute(h,33,ref round,4);
    }
    public static void LocateFlyout(IntPtr h,Box screen,P pointer,bool alignRight){
        var b=RawFrame(h);
        int x=alignRight?pointer.X-b.W+34:pointer.X-b.W/2,y=pointer.Y-70;
        if(y+b.H>screen.B-10)y=pointer.Y-b.H-12;
        var r=new Box(x,y,b.W,b.H).Inside(screen.Pad(-10));
        SetWindowPos(h,IntPtr.Zero,r.X,r.Y,0,0,KeepOrder|1);
    }
}
internal sealed partial class QuickPane {
    public readonly Window Win;
    readonly Session s;
    readonly WindowWatch watch;
    AssistSettings pref=>s.Data.Smart;
    readonly Action<string> full;
    readonly Action focus,updated;
    readonly Action<string> notice;
    readonly bool test;
    readonly LoginShortcut login;
    List<Live> catalog;
    Live target;
    QuickLayout plan;
    HashSet<string> choices;
    readonly Dictionary<string,ImageSource> images=new Dictionary<string,ImageSource>();
    bool dark,closing,submenu,alignRight,returning;
    int page;
    Native.P pointer;
    Display screen;
    public bool Visible=>Win.IsVisible;
    public string CurrentKey=>target?.Key;
    T UI<T>(string name)where T:class=>(T)Win.FindName(name);
    StackPanel body=>UI<StackPanel>("Body");
    Grid footer=>UI<Grid>("Footer");
    Brush Ink(string key)=>(Brush)Win.Resources[key];
    TextBlock Text(string label,double size=13,string ink="Ink",bool bold=false){
        return new TextBlock{Text=label,FontSize=size,Foreground=Ink(ink),VerticalAlignment=VerticalAlignment.Center,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    TextBlock Symbol(string glyph,int size=16,string ink="Ink"){
        var t=Text(glyph,size,ink);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
    }
    TextBlock Caption(string text,bool wrap=false){
        var c=Text(text,12,"Muted");c.Margin=new Thickness(4,9,4,6);if(wrap){c.TextWrapping=TextWrapping.Wrap;c.LineHeight=20;}
        return c;
    }
    void Describe(string name,string sub){
        var h=UI<TextBlock>("Heading");h.Text=name;h.ToolTip=name;
        var detail=UI<TextBlock>("Sub");detail.Text=sub;detail.ToolTip=sub;
    }
    static void Identify(FrameworkElement e,string name)=>System.Windows.Automation.AutomationProperties.SetName(e,name);
    Button ActionButton(string id,object content,string hint,Action action){
        var b=new Button{Content=content,Tag=id,ToolTip=hint};
        Identify(b,hint);
        b.Click+=(o,e)=>{try{action();}catch(Exception ex){s.Store.Log("快捷面板 "+ex.Message);Message("操作未完成，请重新打开面板。");}};
        return b;
    }
    Button Row(string id,string glyph,string title,string right,Action action,bool card=false){
        var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(30)});
        g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var icon=Symbol(glyph,16);icon.HorizontalAlignment=HorizontalAlignment.Left;
        g.Children.Add(icon);var text=Text(title);Grid.SetColumn(text,1);g.Children.Add(text);
        if(!string.IsNullOrEmpty(right)){
            var detail=Text(right,12,"Muted");detail.MaxWidth=165;Grid.SetColumn(detail,2);detail.Margin=new Thickness(8,0,0,0);g.Children.Add(detail);
        }
        var b=ActionButton(id,g,title,action);b.MinHeight=39;b.Padding=new Thickness(12,6,10,6);
        if(card){b.Background=Ink("Card");b.BorderBrush=Ink("Line");}
        return b;
    }
    UIElement Switch(bool on,string title){
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        if(title!=""){var caption=Text(title,12.5);caption.Margin=new Thickness(0,0,8,0);row.Children.Add(caption);}
        var rail=new Border{Width=34,Height=19,CornerRadius=new CornerRadius(10),
            BorderBrush=Ink(on?"Accent":"Muted"),BorderThickness=new Thickness(1),Background=on?Ink("Accent"):Brushes.Transparent};
        rail.Child=new Border{Width=11,Height=11,Background=on?Ink("OnAccent"):Ink("Muted"),CornerRadius=new CornerRadius(6),
            Margin=new Thickness(3,0,3,0),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left};
        row.Children.Add(rail);return row;
    }
    void Actions(params Button[] controls){
        footer.Children.Clear();footer.ColumnDefinitions.Clear();
        for(int k=0;k<controls.Length;k++){
            var b=controls[k];footer.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(b,k);
            b.Margin=new Thickness(3,0,3,0);b.HorizontalContentAlignment=HorizontalAlignment.Center;footer.Children.Add(b);
        }
    }
    Button Small(string id,string title,Action command,bool blue=false){
        var b=ActionButton(id,title,title,command);b.FontSize=12.5;b.HorizontalContentAlignment=HorizontalAlignment.Center;
        if(blue){b.Background=Ink("Accent");b.Foreground=Ink("OnAccent");b.FontWeight=FontWeights.SemiBold;}
        return b;
    }
    void Theme(bool isDark){
        dark=isDark;
        string[] colors=dark?new[]{"#222429","#303238","#18FFFFFF","#B8C0CA","#F5F6F8","#484B52","#67BFFF","#193F5C","#10243A"}:
            new[]{"#F5F6F8","#FFFFFF","#0E005A95","#596576","#1B2330","#DDE1E6","#0067C0","#DFEFFF","#FFFFFF"};
        int i=0;
        foreach(var key in new[]{"Surface","Card","Hover","Muted","Ink","Line","Accent","Pale","OnAccent"})
            Win.Resources[key]=Visuals.Color(colors[i++]);
        var hwnd=new WindowInteropHelper(Win).Handle;
        if(hwnd!=IntPtr.Zero)Native.StyleFlyout(hwnd,dark);
    }
    static bool SystemDark(){
        try{return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}catch{return false;}
    }
    public QuickPane(Session session,WindowWatch service,Action<string> showLayout,Action showFocus,Action onSettings,Action<string> inform,bool testing=false){
        s=session;watch=service;full=showLayout;focus=showFocus;updated=onSettings;notice=inform;test=testing;
        login=new LoginShortcut(testing?session.Store.Folder:null);
        Win=(Window)XamlReader.Parse(Markup.Flyout);
        Win.Icon=Visuals.Icon();
        if(test){Win.ShowActivated=false;Win.Opacity=.01;}
        Win.SourceInitialized+=(o,e)=>Native.StyleFlyout(new WindowInteropHelper(Win).Handle,dark);
        Win.Closing+=(o,e)=>{if(!closing){e.Cancel=true;Hide();}};
        Win.Deactivated+=(o,e)=>{if(!submenu&&!test&&!closing)Hide();};
        Win.PreviewKeyDown+=KeyDown;
        UI<Button>("Options").Click+=(o,e)=>Settings();
        Identify(UI<Button>("Options"),"设置");
        UI<Button>("Back").Click+=(o,e)=>Back();
        UI<Button>("Dismiss").Click+=(o,e)=>Hide();
        Identify(UI<Button>("Dismiss"),"收起");Identify(UI<Button>("Back"),"返回");
    }
    void Back(){
        if(page==0){Hide();return;}
        if(page==3&&returnToSelection){ReturnSelection();return;}
        if(page==2)choices=null;
        Home();
    }
    void KeyDown(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape){Back();e.Handled=true;return;}
        if(e.Key==Key.Enter&&page==2&&choices!=null&&choices.Count>=2){ConfirmSelection();e.Handled=true;return;}
        if(page!=0||submenu)return;
        if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control){UndoLayout();e.Handled=true;return;}
        if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None&&!(Keyboard.FocusedElement is Button)){
            if(plan?.Error==null)Arrange();e.Handled=true;
        }
    }
    public void Show(string key,bool fromTray=false){
        Native.GetCursorPos(out pointer);alignRight=fromTray;
        screen=s.Monitors.FirstOrDefault(d=>d.Full.Contains(new Box(pointer.X,pointer.Y,1,1)))??s.Monitors.First(d=>d.Primary);
        Win.MaxHeight=Math.Min(670,Math.Max(330,screen.Dip(screen.Work.H)-32));
        Win.Width=Math.Min(432,Math.Max(344,screen.Dip(screen.Work.W)-26));
        Win.Left=screen.Work.X*96.0/screen.Dpi+18;Win.Top=screen.Work.Y*96.0/screen.Dpi+18;
        Theme(SystemDark());
        images.Clear();choices=null;
        Reload(key);
        if(!Win.IsVisible)Win.Show();
        Position();
        if(!test){Win.Activate();Win.Focus();}
    }
    void Reload(string key,HashSet<string> selection=null){
        s.Scan();catalog=s.Catalog.ToList();
        target=catalog.FirstOrDefault(w=>w.Key==key&&!w.Minimized);
        plan=QuickLayout.From(s,target?.Key,selection);
        Home();
    }
    void Position(){
        if(!Visible||screen==null)return;
        Win.UpdateLayout();Native.LocateFlyout(new WindowInteropHelper(Win).Handle,screen.Work,pointer,alignRight);
    }
    void Page(int id){
        page=id;body.Children.Clear();UI<TextBlock>("Feedback").Visibility=Visibility.Collapsed;
        UI<Button>("Back").Visibility=id==0?Visibility.Collapsed:Visibility.Visible;
        UI<StackPanel>("Tools").Visibility=id==0?Visibility.Visible:Visibility.Collapsed;
        UI<Image>("AppImage").Visibility=id==0?Visibility.Visible:Visibility.Collapsed;
        UI<ScrollViewer>("Scroll").ScrollToTop();
        if(s.Data.Focus.Animate&&Native.MotionAllowed()&&!test)body.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(.74,1,TimeSpan.FromMilliseconds(110)));
    }
    void Message(string message){
        var field=UI<TextBlock>("Feedback");field.Text=message??"";
        field.Visibility=string.IsNullOrWhiteSpace(message)?Visibility.Collapsed:Visibility.Visible;
        Position();
    }
    public void Hide(){if(Visible)Win.Hide();}
    public void Shutdown(){closing=true;Win.Close();}
    public void Shortcut(int id){
        if(target==null){Message("请先选中一个可操作的普通窗口。");return;}
        if(id==821||id==823)Zoom(id==823);
        if(id==822){
            string key=target.Key;Hide();
            if(!test)notice(s.SwapHot(key));
        }
    }
    void Zoom(bool hold){
        if(target==null)return;
        if(test){Message("预览");return;}
        var err=s.Controller.Manual(target.Key,true,hold);
        if(err!=null)Message(err);else Hide();
    }
    void ThenResume(Action run,string key=null){
        if(returning)return;
        var auto=s.Data.Zooms.Where(z=>z.Automatic&&!z.Hold&&(key==null||z.Before.Key==key)).ToList();
        if(auto.Count==0){run();return;}
        foreach(var z in auto){
            var err=s.Unzoom(z);if(err!=null){Message(err);return;}
        }
        returning=true;
        var from=s.Data.Space;
        var revisit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
        revisit.Tick+=(o,e)=>{
            if(!closing&&Visible&&s.Controller.Moving)return;
            revisit.Stop();returning=false;
            if(!closing&&Visible&&from==s.Data.Space)run();
        };
        revisit.Start();
    }
    void Arrange()=>ThenResume(ArrangeReady);
    void ArrangeReady(){
        if(test&&s.OnlyPid==0)return;
        var reason=plan.Apply(s,!test);
        if(reason==null){watch.Reset();Hide();return;}
        Reload(target?.Key);Message(reason);
    }
    void UndoLayout()=>ThenResume(()=>{
        if(test&&s.OnlyPid==0)return;
        var error=s.Undo();
        if(error==null){watch.Reset();Hide();}
        else Message(error);
    });
    public void ShowFocus(){
        submenu=true;try{focus();}finally{submenu=false;Hide();}
    }
}
}
