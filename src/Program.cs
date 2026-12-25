using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
using System.Diagnostics;

namespace Forma {
internal static class Program {
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FreePane");
    const string Instance=@"Local\Forma.Desktop.1";
    [STAThread] public static int Main(string[] args){
        using(var mutex=new Mutex(true,Instance,out bool first)){
            if(!first){
                try{
                    using(var ev=EventWaitHandle.OpenExisting(Instance+".Show")){
                        var other=Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).FirstOrDefault(p=>p.Id!=Process.GetCurrentProcess().Id);
                        if(other!=null)Native.AllowSetForegroundWindow(other.Id);
                        if(!args.Contains("--tray"))ev.Set();
                    }
                }catch{}
                return 0;
            }
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var store=new Store(Root);
                var session=new Session(store);
                if(store.NeedsUpgrade&&string.IsNullOrEmpty(store.Warning))store.Save();
                using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+".Show"))
                using(var host=new Resident(session,app,open)){
                    app.DispatcherUnhandledException+=(o,e)=>{
                        store.Log(e.Exception.ToString());e.Handled=true;
                        try{host.Inform("操作未完成。"+e.Exception.Message);}catch{}
                    };
                    app.SessionEnding+=(o,e)=>host.Shutdown();
                    host.Start(args.Contains("--tray"));
                    return app.Run();
                }
            }catch(Exception e){
                try{Directory.CreateDirectory(Root);File.AppendAllText(Path.Combine(Root,"启动错误.log"),DateTime.Now.ToString("s")+" "+e+Environment.NewLine);}catch{}
                MessageBox.Show("Forma · 随形无法启动。"+e.Message,"Forma · 随形",MessageBoxButton.OK,MessageBoxImage.Error);return 1;
            }finally{mutex.ReleaseMutex();}
        }
    }
}
internal sealed partial class Resident : IDisposable {
    readonly Session session;
    readonly Application app;
    readonly EventWaitHandle open;
    readonly Forms.NotifyIcon icon;
    readonly Forms.ContextMenuStrip menu;
    readonly Drawing.Icon logo;
    readonly DispatcherTimer timer;
    readonly HwndSource receiver;
    readonly HashSet<int> registered=new HashSet<int>();
    readonly List<IntPtr> hooks=new List<IntPtr>();
    Native.EventCallback events;
    HashSet<string> known;
    string topology;
    readonly Dictionary<string,Live> temporaryTopmost=new Dictionary<string,Live>();
    DateTime debounce,autoLast,layoutCheck;
    bool eventsChanged,quitting;
    Board board;
    QuickPane quick;
    WindowWatch watcher;
    ReflowController reflow;
    internal ReflowController Reflow=>reflow;
    IntPtr previous;
    readonly bool testing;
    public Resident(Session session,Application app,EventWaitHandle open,bool test=false){
        testing=test;
        this.session=session;this.app=app;this.open=open;
        var p=new HwndSourceParameters("Forma.WM"){Width=0,Height=0,WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x80};
        receiver=new HwndSource(p);receiver.AddHook(Handle);
        logo=Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        menu=new Forms.ContextMenuStrip{Font=new Drawing.Font("Microsoft YaHei UI",9.5f),ShowImageMargin=false};
        icon=new Forms.NotifyIcon{Icon=logo,Text="Forma · 随形 3.3 · 单击分屏预览",ContextMenuStrip=menu,Visible=true};
        menu.Opening+=(o,e)=>{e.Cancel=false;BuildMenu();};
        menu.Items.Add("Forma · 随形");
        icon.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)OpenQuick(true);};
        icon.BalloonTipClicked+=(o,e)=>OpenQuick(true);
        timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(230)};timer.Tick+=(o,e)=>Tick();
    }
    public void Start(bool tray){
        var data=session.Data;
        board=new Board(session,Bind,Inform);
        known=new HashSet<string>(session.Catalog.Select(l=>l.Key));
        topology=Layout.Topology(session.Monitors);
        if(data.Active.Screens.Count>0&&Layout.Topology(data.Active.Screens)!=topology){
            data.Monitors[Layout.Topology(data.Active.Screens)]=data.Active.Copy();
            data.Active.Remap(session.Monitors);data.Page.Loans.Clear();session.Store.Save();
            session.Message="屏幕配置已改变。核对预览后再应用，恢复菜单可找回原布局。";
        }
        if(data.Pending!=null)session.Message="有中断的布局，请从「恢复」菜单检查。";
        session.Controller.ResumePage();
        if(data.Zooms.Any())session.Message="仍有临时放大的窗口，可从「恢复」收回。";
        watcher=new WindowWatch(session);
        if(!testing||session.OnlyPid>0)watcher.Start();
        MakeQuick();
        if(!testing||session.OnlyPid>0)
            reflow=new ReflowController(session,watcher,()=>quitting||board.Open||quick.Visible||menu.Visible);
        UpdateIcon();
        session.Controller.Connect(receiver.Handle,()=>quitting||testing||board.Open||menu.Visible||quick?.Visible==true,
            ()=>board?.FocusRefresh(),Inform);
        Bind();
        events=(h,id,window,obj,child,tid,time)=>{
            if(quitting||window==IntPtr.Zero||child!=0||obj!=0)return;
            if(testing&&(session.OnlyPid==0||Native.PidOf(window)!=session.OnlyPid))return;
            watcher.Hint(window,id);reflow?.Hint(window,id);
            if(id==0x000A||id==0x000B){
                try{session.Controller.Manipulated(window);}catch(Exception e){session.Store.Log("手动调整 "+e.Message);}
            }
            eventsChanged=true;debounce=DateTime.UtcNow.AddMilliseconds(640);
        };
        hooks.Add(Native.SetWinEventHook(0x8000,0x8003,IntPtr.Zero,events,0,0,2));
        hooks.Add(Native.SetWinEventHook(0x000A,0x000B,IntPtr.Zero,events,0,0,2));
        hooks.Add(Native.SetWinEventHook(0x0016,0x0017,IntPtr.Zero,events,0,0,2));
        timer.Start();
        session.Store.Log("启动 3.3 | 仅当前桌面 | 显示器 "+session.Monitors.Count+" | 可选窗口 "+session.Catalog.Count+" | 全局快捷键 "+registered.Count+"/4 | 临时补位 "+data.Smart.Reflow+" | 智能聚焦 "+data.Focus.Enabled+" | 鼠标 "+session.Controller.MouseReady+" | 事件 "+hooks.Count(h=>h!=IntPtr.Zero)+"/3");
        if(!tray)OpenQuick();
        else if(data.Pending!=null||!string.IsNullOrEmpty(session.Store.Warning))Inform(session.Message);
    }
    void MakeQuick(){
        quick=new QuickPane(session,watcher,k=>Open(k),()=>board.FocusSheet(quick.Win),UpdateIcon,Inform,testing);
    }
    void UpdateIcon(){
        icon.Text=session.Data.Smart.Paused?"Forma · 随形 3.3 · 自动功能已暂停":"Forma · 随形 3.3 · 单击预览，右键设置";
    }
    void OpenQuick(bool fromTray=false){
        if(reflow?.Moving==true){reflow.WhenSettled(()=>OpenQuick(fromTray));return;}
        if(quitting||session.Acting||board==null||board.Open&&!board.Win.IsEnabled||quick.Visible&&!quick.Win.IsEnabled)return;
        if(quick.Visible){quick.Hide();return;}
        var current=Native.GetForegroundWindow();
        SyncDesk();
        if(board.Open&&board.Dirty){board.Win.Activate();return;}
        if(board.Open)board.Hide();
        var l=session.Catalog.FirstOrDefault(w=>w.Handle==current)??session.Catalog.FirstOrDefault(w=>w.Handle==previous);
        quick.Show(l?.Key,fromTray);
    }
    readonly Dictionary<string,Layout> drafts=new Dictionary<string,Layout>();
    DateTime monitorDesk;
    bool SyncDesk(){
        if(board==null||quitting||session.Acting||board.Open&&!board.Win.IsEnabled)return false;
        var old=session.Data.Space;
        foreach(var z in session.Data.Zooms.Where(z=>z.Hold&&!z.WasTop)){
            var w=session.Get(z.Before.Key);
            if(w!=null)temporaryTopmost[w.Key]=w;
        }
        session.Scan();
        if(!session.SwitchSpace())return false;
        session.Controller.WaitForDesktop();
        known=new HashSet<string>(session.Catalog.Select(w=>w.Key));
        if(board.Open&&board.Dirty)drafts[old]=board.Draft.Copy();
        quick.Shutdown();board.Shutdown();
        board=new Board(session,Bind,Inform);
        previous=IntPtr.Zero;watcher.Reset(true);MakeQuick();reflow?.Reset();UpdateIcon();
        session.Message="已切到此桌面的独立布局。其他桌面未调整。";
        return true;
    }
    void Open(string key=null){
        if(reflow?.Moving==true){reflow.WhenSettled(()=>Open(key));return;}
        if(quitting||board==null)return;
        quick?.Hide();SyncDesk();
        if(!board.Open)session.Controller.PanelOpened();
        board.OpenPanel(key);
        if(drafts.TryGetValue(session.Data.Space,out var draft)){
            board.ResumeDraft(draft);drafts.Remove(session.Data.Space);
        }
    }
    void Bind(){
        foreach(int id in registered)Native.UnregisterHotKey(receiver.Handle,id);
        registered.Clear();
        var failed=new List<string>();
        for(int k=0;k<session.Data.Hotkeys.Length;k++){
            string value=session.Data.Hotkeys[k];
            if(string.IsNullOrEmpty(value))continue;
            if(Native.Hotkey(value,out uint mods,out uint vk)&&Native.RegisterHotKey(receiver.Handle,820+k,mods,vk))registered.Add(820+k);
            else failed.Add(value);
        }
        if(failed.Any()){
            string msg="快捷键已被占用或不可用："+string.Join("、",failed)+"。可在设置中改键。";
            session.Store.Log(msg);session.Message=msg;
            if(board?.Open==true)MessageBox.Show(board.Win,msg,"Forma · 随形");else Inform(msg);
        }
    }
    IntPtr Handle(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0xff){session.Controller.Mouse(lp);return IntPtr.Zero;}
        if(msg==0x7e){layoutCheck=DateTime.MinValue;return IntPtr.Zero;}
        if(msg!=0x312||quitting||board==null||!registered.Contains(wp.ToInt32()))return IntPtr.Zero;
        handled=true;int id=wp.ToInt32();
        app.Dispatcher.BeginInvoke(new Action(()=>Execute(id)));
        return IntPtr.Zero;
    }
    void Execute(int id){
        if(reflow?.Moving==true){
            var foreground=Native.GetForegroundWindow();
            reflow.WhenSettled(()=>{if(id==820||foreground==Native.GetForegroundWindow())Execute(id);});return;
        }
        if(session.Acting||quitting)return;
        if(board.Open&&!board.Win.IsEnabled||quick.Visible&&!quick.Win.IsEnabled)return;
        if(id==820){
            if(board.Open&&board.Win.IsActive)board.Hide();
            else OpenQuick();
            return;
        }
        if(quick.Visible){quick.Shortcut(id);return;}
        SyncDesk();
        if(board.Open&&board.Win.IsActive){board.Shortcut(id);return;}
        var h=Native.GetForegroundWindow();
        var l=session.Catalog.FirstOrDefault(w=>w.Handle==h);
        if(l==null){Inform("请先选中可以管理的普通窗口。");return;}
        if(id==822&&session.Data.Zooms.Count>0&&session.Data.Zooms.All(z=>z.Automatic&&!z.Hold)){
            var issue=session.UnzoomAll();
            if(issue!=null){Inform(issue);return;}
            var pending=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(45)};
            var from=session.Data.Space;
            pending.Tick+=(o,e)=>{
                if(!quitting&&session.Controller.Moving)return;
                pending.Stop();
                if(!quitting&&!board.Open&&session.Data.Space==from&&Native.GetForegroundWindow()==h&&Native.Same(l))Inform(session.SwapHot(l.Key));
            };
            pending.Start();return;
        }
        var err=id==821?session.Zoom(l.Key):id==823?session.Controller.Manual(l.Key,true,true):session.SwapHot(l.Key);
        if(err!=null)Inform(err);
        else if(board.Open)board.OutsideChanged();
    }
    public void Inform(string message){
        if(quitting||string.IsNullOrEmpty(message))return;
        icon.ShowBalloonTip(3500,"Forma · 随形",message.Length>230?message.Substring(0,229)+"…":message,Forms.ToolTipIcon.Info);
    }
    void Add(string title,Action action,bool enabled=true){
        var entry=new Forms.ToolStripMenuItem(title.Replace("&","&&")){Enabled=enabled,Padding=new Forms.Padding(8,5,12,5)};
        entry.Click+=(o,e)=>app.Dispatcher.BeginInvoke(new Action(()=>{try{action();}catch(Exception ex){session.Store.Log(ex.ToString());Inform(ex.Message);}}));
        menu.Items.Add(entry);
    }
    string ZoomLabel(ZoomState state){
        var item=session.Data.Active.Find(state.Before.Key);
        var live=session.Get(state.Before.Key);
        string title=string.IsNullOrWhiteSpace(item?.Alias)?live?.Title??"临时窗口":item.Alias;
        if(title.Length>30)title=title.Substring(0,29)+"…";
        var mon=session.Monitors.FirstOrDefault(d=>d.Id==state.Before.Device);
        return (mon?.Label??"")+"  "+title;
    }
    void BuildMenu(){
        SyncDesk();
        menu.Items.Clear();var data=session.Data;
        Add("分屏预览    "+data.Hotkeys[0],()=>OpenQuick(true));
        Add("撤销上次布局",()=>board.Undo(),data.History.Count>0&&data.Zooms.Count==0);
        Add(data.Smart.Paused?"恢复自动功能":"暂停自动功能",()=>{
            data.Smart.Paused=!data.Smart.Paused;watcher.Reset();session.Controller.ApplySettings();UpdateIcon();
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("精细布局…",()=>Open());
        Add("聚焦与动画…",()=>{if(!quick.Visible)OpenQuick(true);if(quick.Visible)quick.ShowFocus();});
        if(data.Zooms.Count>0){
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach(var z in data.Zooms.ToList()){
                string exe=ZoomLabel(z);
                Add((z.Hold?"解除监看置顶":"保持监看置顶")+"  ·  "+exe,()=>{Inform(session.Hold(z,!z.Hold));board.OutsideChanged();});
                Add("收回  ·  "+exe,()=>{session.Scan();Inform(session.Unzoom(z));board.OutsideChanged();});
            }
            if(data.Zooms.Count>1)Add("收回全部",()=>{Inform(session.UnzoomAll());board.OutsideChanged();});
        }
        if(data.Scenes.Count>0){
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach(var pair in data.Scenes.Take(12))Add("预览  ·  "+pair.Key,()=>board.PreviewScene(pair.Value,pair.Key));
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("设置与快捷键",()=>{Open();board.ShowKeys();});
        Add("使用说明",()=>{Open();board.ShowHelp();});
        Add("退出 Forma · 随形",Shutdown);
    }
    void Tick(){
        if(quitting||session.Acting)return;
        if(open.WaitOne(0)){if(!quick.Visible)OpenQuick();else quick.Win.Activate();}
        var front=Native.GetForegroundWindow();
        if(front!=IntPtr.Zero&&session.Catalog.Any(l=>l.Handle==front&&l.Handle!=receiver.Handle))previous=front;
        var now=DateTime.UtcNow;
        if(now>=monitorDesk){
            monitorDesk=now.AddMilliseconds(360);
            var current=Desktops.CurrentId();
            if(current!=""){
                if(current!=session.Data.Space&&session.OnlyPid==0)SyncDesk();
            }else{
                var anchor=session.Catalog.FirstOrDefault(l=>!l.Minimized&&!l.Top)??session.Catalog.FirstOrDefault();
                if(anchor==null||!Native.IsWindow(anchor.Handle)||!Desktops.Here(anchor.Handle))SyncDesk();
            }
        }
        if(now>=layoutCheck){
            layoutCheck=now.AddSeconds(4);
            var screens=Native.Displays();var config=Layout.Topology(screens);
            if(config!=topology&&screens.Count!=0){
                var data=session.Data;
                data.Monitors[topology]=data.Active.Copy();topology=config;
                while(data.Monitors.Count>10)data.Monitors.Remove(data.Monitors.Keys.First());
                session.Controller.SpaceChanged();
                session.Scan();data.Active.Remap(screens);data.Page.Loans.Clear();reflow?.Reset();session.Controller.ResumePage();session.Store.Save();
                board.ConfigurationChanged();
                Inform("屏幕配置已变化。可在恢复菜单预览这组屏幕上次使用的布局。");
            }
        }
        if(testing&&session.OnlyPid==0||session.Controller.Settling)return;
        if(!board.Open&&!quick.Visible&&!menu.Visible){
            reflow?.Pulse();watcher.Tick();
        }
        if(board.Open||quick.Visible||session.Data.Smart.Paused||session.Data.Pending!=null||session.Data.Zooms.Count>0||menu.Visible)return;
        if(!eventsChanged&&now-autoLast<TimeSpan.FromSeconds(12)||now<debounce||now-autoLast<TimeSpan.FromSeconds(2))return;
        autoLast=now;eventsChanged=false;
        if(session.Data.Smart.Reflow&&session.Data.Page.Loans.Count>0)return;
        if((!session.Data.AutoFill||session.Data.Smart.Reflow)&&!session.Data.Profiles.Values.Any(p=>p.Auto))return;
        if(!Native.IdleForLayout()){eventsChanged=true;return;}
        session.Scan();
        if(!session.CorrectSpace){SyncDesk();return;}
        var data1=session.Data;
        bool closed=data1.Active.Items.Any(i=>known.Contains(i.Key)&&session.Get(i.Key)==null);
        var fresh=session.Catalog.Where(w=>!known.Contains(w.Key)&&!watcher.Touched(w.Handle)&&!w.Minimized&&!w.Top&&!w.Maximized&&w.Resize&&!w.Busy&&session.Defaults(w).Auto).ToList();
        known=new HashSet<string>(session.Catalog.Select(l=>l.Key));
        if(!closed&&!fresh.Any())return;
        var draft=session.Current();
        var changed=new HashSet<string>();
        foreach(var l in fresh){
            if(draft.Find(l.Key)!=null)continue;
            if(session.TryReturn(draft,l))changed.Add(l.Key);
            else session.Store.Log(l.Exe+" 暂无可用空位。");
        }
        if(closed&&data1.AutoFill&&!data1.Smart.Reflow){
            foreach(var i in draft.Items.Where(i=>i.Waiting&&data1.Active.Find(i.Key)?.Waiting==true).OrderByDescending(i=>i.Weight)){
                if(Packing.FitSingle(draft,i,draft.Screen(i.Device)))changed.Add(i.Key);
            }
        }
        if(changed.Count>0&&Native.IdleForLayout()){
            string err=session.Apply(draft,false,false,"自动补位",changed);if(err!=null)session.Store.Log("自动补位 "+err);
        }
    }
    public void Shutdown(){
        if(quitting)return;
        if(session.Data.Zooms.Count!=0){
            var err=session.UnzoomAll(true);
            if(err!=null&&MessageBox.Show(err+" 仍要退出吗？","Forma · 随形",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        }
        foreach(var page in session.Data.Workspaces.Values){
            foreach(var z in page.Zooms.Where(z=>z.Hold&&!z.WasTop)){
                if(temporaryTopmost.TryGetValue(z.Before.Key,out var old)&&Native.Same(old)&&Native.Raise(old,false))z.Hold=false;
            }
        }
        if(temporaryTopmost.Count>0)session.Store.Save();
        quitting=true;timer.Stop();reflow?.Dispose();quick?.Shutdown();board?.Shutdown();icon.Visible=false;app.Shutdown();
    }
    public void Dispose(){
        timer.Stop();quitting=true;reflow?.Dispose();watcher?.Dispose();session.Controller.Dispose();
        foreach(var id in registered)Native.UnregisterHotKey(receiver.Handle,id);
        foreach(var h in hooks)if(h!=IntPtr.Zero)Native.UnhookWinEvent(h);
        receiver.Dispose();icon.Visible=false;icon.Dispose();menu.Dispose();logo.Dispose();
    }
}
internal sealed partial class Board {
    public void ResumeDraft(Layout draft){
        draft.Remap(session.Monitors);
        draft.Items.RemoveAll(i=>session.Get(i.Key)==null);
        Load(draft,null,"已恢复此桌面上次未应用的预览。",true);
    }
    public void ShowKeys()=>Settings();
    public void ShowHelp()=>Instructions();
    public void FocusRefresh(){if(Open&&Draft!=null){RenderEditor();RenderStatus();}}
    public void Shortcut(int id){if(Current!=null){if(id==821||id==823)Zoom(id==823);else Swap(null);}}
    public void OutsideChanged(){if(!Open)return;if(Dirty){Hint("桌面已改变，请核对当前预览。",true);Render();}else Reset();}
    public void ConfigurationChanged(){if(Open){Refresh();Hint("工作区变化，已调整预览。请确认后再应用。",true);RenderStatus();}}
}
}
