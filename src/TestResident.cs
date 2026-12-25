using System;
using System.Windows;
using System.Windows.Threading;
using System.Threading;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
namespace Forma {
internal static partial class Tests {
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
    static void HostTest(Session s){
        s.Data.Hotkeys=new[]{"Ctrl+Alt+F13","Ctrl+Alt+F14","Ctrl+Alt+F15","Ctrl+Alt+F16"};
        var app=Application.Current??new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var host=new Resident(s,app,ev,true)){
            host.Start(true);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            T Get<T>(string n)=>(T)typeof(Resident).GetField(n,flags).GetValue(host);
            var board=Get<Board>("board");var quick=Get<QuickPane>("quick");
            board.Win.ShowActivated=false;board.Win.ShowInTaskbar=false;board.Win.Opacity=.01;
            Check(!board.Open&&!quick.Visible,"托盘启动不自动打开面板");
            var registered=Get<HashSet<int>>("registered");
            Check(registered.Count==4&&s.Controller.MouseReady,"四组测试热键与鼠标活动通道注册");
            Log("注册成功 "+string.Join(" / ",registered.Select(k=>s.Data.Hotkeys[k-820])));
            s.Data.Focus.Enabled=false;s.Controller.ApplySettings();
            Check(!s.Controller.MouseReady,"暂停时注销鼠标信号");
            s.Data.Focus.Enabled=true;s.Controller.ApplySettings();
            Check(s.Controller.MouseReady,"恢复后重新注册鼠标信号");
            Check(Get<List<IntPtr>>("hooks").All(v=>v!=IntPtr.Zero),"Windows 事件通知");
            var hwnd=Get<HwndSource>("receiver").Handle;
            if(registered.Contains(820)){
                PostMessage(hwnd,0x0312,new IntPtr(820),IntPtr.Zero);
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                Check(quick.Visible&&!board.Open,"WM_HOTKEY 只打开轻量快捷面板");
                quick.Hide();
            }
            ev.Set();
            typeof(Resident).GetMethod("Tick",flags).Invoke(host,null);
            Check(quick.Visible&&!board.Open,"重复启动走单实例唤起");quick.Hide();
            typeof(Resident).GetMethod("BuildMenu",flags).Invoke(host,null);
            Check(Get<System.Windows.Forms.ContextMenuStrip>("menu").Items.Count>=5,"托盘菜单完整");
            typeof(Resident).GetMethod("Open",flags).Invoke(host,new object[]{null});
            Check(board.Open&&!quick.Visible,"精细布局可独立唤起");board.Hide();host.Shutdown();
        }
        var verify=Native.Hotkey("Ctrl+Alt+Q",out var mods,out var vk);
        Check(verify&&mods==0x4003&&vk==81,"快捷键值与禁止长按连发");
    }
}
}
