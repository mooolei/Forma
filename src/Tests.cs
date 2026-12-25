using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace Forma {
internal static partial class Tests {
    static string Folder=AppDomain.CurrentDomain.BaseDirectory;
    static string Report=Path.Combine(Folder,"测试.txt");
    static void Log(string s)=>File.AppendAllText(Report,s+Environment.NewLine);
    static void Check(bool yes,string condition){if(!yes)throw new Exception(condition);Log("通过  "+condition);}
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length>0&&args[0]=="fixtures"){Fixtures(args);return 0;}
            File.WriteAllText(Report,"Forma · 随形 · "+DateTime.Now.ToString("s")+Environment.NewLine);
            if(args.Contains("unit")){
                ReflowChecks();EdgeChecks();BalanceChecks();Geometry(new[]{"geometry","long"});
                Log("完成");return 0;
            }
            var displays=Native.Displays();var list=Native.List(displays);
            foreach(var d in displays)Log(d.Caption+"  "+d.Work+"  DPI "+d.Dpi);
            Log("系统窗口数 "+list.Count+"  桌面前排 "+list.Count(w=>w.Front));
            Check(Desktops.Vote(list)!=""&&list.All(w=>Desktops.Here(w.Handle)),"虚拟桌面身份识别与当前桌面窗口过滤");
            if(args.Contains("scan")){
                var keys=list.Select(l=>Desktops.Of(l.Handle)).Distinct().ToList();
                using(var probe=new Form{ShowInTaskbar=false,Text="Forma.Probe"})Log("virtual desktops "+keys.Count+" foreground "+keys.IndexOf(Desktops.Of(Native.GetForegroundWindow()))+" empty "+keys.IndexOf("")+" probe "+keys.IndexOf(Desktops.Of(probe.Handle))+" here "+Desktops.Here(probe.Handle));
                foreach(var l in list.Where(x=>!x.Minimized))Log(l.Exe+" | "+l.Class+" | "+l.Rect+" | "+l.Rect.X+","+l.Rect.Y+(l.Front?" front":"")+" #"+keys.IndexOf(Desktops.Of(l.Handle)));
            }
            if(args.Contains("reflow"))ReflowChecks();
            else if(args.Contains("edge"))EdgeChecks();
            else if(args.Contains("balance"))BalanceChecks();
            else if(args.Contains("quick"))TestQuick();
            else if(args.Contains("split"))SplitChecks(args);
            else if(args.Contains("preflight"))Preflight();
            else RunTests(args);
            Log("完成");
            return 0;
        }catch(Exception ex){Log("失败 "+ex);return 1;}
    }
    static partial void RunTests(string[] args);
    class Specimen : Form {
        public bool Lag;
        public Action Reopen;
        bool armed;
        Rectangle prior;
        protected override void WndProc(ref Message m){
            if(m.Msg==0x83AB&&Reopen!=null){BeginInvoke(Reopen);return;}
            if(m.Msg==0x83AA){
                prior=Bounds;armed=true;
                using(var signal=EventWaitHandle.OpenExisting(@"Local\Forma.Arm."+Process.GetCurrentProcess().Id))signal.Set();
                return;
            }
            if(Lag&&m.Msg==0x46)Thread.Sleep(72);
            base.WndProc(ref m);
            if(armed&&m.Msg==0x47&&Bounds!=prior){
                armed=false;
                var delayed=new System.Windows.Forms.Timer{Interval=86};
                delayed.Tick+=(sender,args)=>{
                    delayed.Stop();delayed.Dispose();
                    Bounds=prior;
                    if(EventWaitHandle.TryOpenExisting(@"Local\Forma.Drift."+Process.GetCurrentProcess().Id,out var signal)){
                        signal.Set();signal.Dispose();
                    }
                };
                delayed.Start();
            }
        }
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000020;return p;}
        }
    }
    static void Fixtures(string[] args){
        var screens=Native.Displays();
        var forms=new List<Specimen>();
        for(int i=0;i<12;i++){
            var screen=screens[i<4?0:i<7?screens.Count-1:(i+1)%screens.Count];
            var f=new Specimen{Text="Forma 样窗 "+(i+1),StartPosition=FormStartPosition.Manual,Opacity=.01,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.Sizable};
            f.Bounds=new Rectangle(screen.Work.X+35+20*i,screen.Work.Y+80+35*i,600,385);
            if(i==11)f.MinimumSize=new Size(805,485);
            int index=i;
            f.Reopen=()=>{
                var text=f.Text;var origin=f.Bounds;f.Close();
                var pause=new System.Windows.Forms.Timer{Interval=1150};
                pause.Tick+=(o,e)=>{
                    pause.Stop();pause.Dispose();
                    var replacement=new Specimen{Text=text,StartPosition=FormStartPosition.Manual,Opacity=.01,ShowInTaskbar=false,
                        FormBorderStyle=FormBorderStyle.Sizable,Bounds=new Rectangle(origin.X+90,origin.Y+10,985,480)};
                    forms[index]=replacement;replacement.Show();
                };
                pause.Start();
            };
            forms.Add(f);f.Show();
            f.Lag=i==8&&args.Contains("motion");
#if WEB_TEST
            if(i==3&&args.Contains("web"))AttachTestBrowser(f);
#endif
        }
        using(var done=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\Forma.QA."+Process.GetCurrentProcess().Id)){
            var timer=new System.Windows.Forms.Timer{Interval=175};
            var elapsed=Stopwatch.StartNew();
            timer.Tick+=(o,e)=>{if(done.WaitOne(0)||elapsed.Elapsed.TotalSeconds>100){timer.Stop();foreach(var f in forms)f.Close();Application.ExitThread();}};
            timer.Start();Application.Run();
        }
    }
}
}
