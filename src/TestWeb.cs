#if WEB_TEST
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace Forma {
internal static partial class Tests {
    static string WebLog(int pid)=>Path.Combine(Folder,"渲染-"+pid+".txt");
    static async void AttachTestBrowser(Specimen f){
        string report=WebLog(Process.GetCurrentProcess().Id);
        try{
            var web=new WebView2{Dock=DockStyle.Fill};
            f.Controls.Add(web);
            var opt=new CoreWebView2EnvironmentOptions("--disable-background-networking --no-first-run --disable-component-update --disable-sync --disable-background-timer-throttling --disable-backgrounding-occluded-windows --disable-renderer-backgrounding");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Folder,"BrowserProfile"),opt);
            await web.EnsureCoreWebView2Async(env);
            var core=web.CoreWebView2;
            core.Settings.AreDevToolsEnabled=false;
            core.WebMessageReceived+=(sender,e)=>File.AppendAllText(report,e.TryGetWebMessageAsString()+Environment.NewLine);
            core.NavigateToString(@"<!doctype html><meta charset=utf-8><style>
            body{font:14px/22px 'Microsoft YaHei UI';margin:0;color:#143055;overflow:hidden}
            main{height:calc(100vh - 90px);padding:10px 30px;overflow:auto}
            section{padding:12px 22px;margin:12px auto;border:1px solid #dae7e8;border-radius:11px}
            pre{background:#f2f3f8;font:13px/20px Consolas;white-space:pre-wrap}
            textarea{width:70%;border-radius:12px;height:46px;margin-left:14%;padding:6px 16px}
            aside#cards{display:grid;grid-template-columns:repeat(5,minmax(199px,1fr));gap:12px;position:fixed;left:261px;right:31px;top:178px}
            aside#cards div{box-sizing:border-box;height:216px;background:#182533;color:#fff;border-radius:12px;padding:20px}
            </style><aside id=cards></aside><main></main><textarea>本地独立窗口 · 输入框与对话渲染测试</textarea><script>
            const out=msg=>window.chrome.webview.postMessage(msg)
            const m=document.querySelector('main');
            const cards=document.getElementById('cards');
            cards.innerHTML=['会话','CPU','内存','GPU','存储'].map(n=>'<div>'+n+'</div>').join('');
            cards.style.visibility='hidden';
            m.innerHTML=Array.from({length:185},(_,i)=>'<section><strong>本机渲染测试 '+i+'</strong><p>'+('示例输入与数字 0123456789 · '.repeat(12))+'</p><pre>'+('Sample status 42   |  rendered page without any external content   +  mock data\n'.repeat(6))+'</pre></section>').join('');
            m.scrollTop=m.scrollHeight;
            let last=0,w=0,h=0,batch=[],timer;
            function sample(t){
                if(w!==innerWidth||h!==innerHeight){
                    w=innerWidth;h=innerHeight;m.scrollTop=m.scrollHeight;
                    batch.push([Math.round(t),w,h]);clearTimeout(timer);
                    if(h<460&&w>1330){
                        cards.style.visibility='visible';
                        const boxes=[...cards.children].map(x=>x.getBoundingClientRect());
                        const count=boxes.filter(b=>b.left>=0&&b.top>=0&&b.right<=w&&b.bottom<=h&&b.top===boxes[0].top).length;
                        out('cards '+count+' '+w+'x'+h);
                    }else cards.style.visibility='hidden';
                    timer=setTimeout(()=>{out('series '+batch.map(x=>x.join(',')).join(' '));batch=[]},185)
                }
                if(!last)out('ready');last=t;
                requestAnimationFrame(sample)
            } requestAnimationFrame(sample)
            </script>");
        }catch(Exception ex){File.WriteAllText(report,"error "+ex.ToString());}
    }
    static void BrowserChecks(Session s,List<Live> list){
        var w=list[3];var h=w.Handle;
        if(s.OnlyPid<=0||Native.PidOf(h)!=s.OnlyPid)throw new Exception("仅限隔离样窗");
        var report=WebLog(s.OnlyPid);
        var check=Stopwatch.StartNew();
        while(check.ElapsedMilliseconds<14000&&(!File.Exists(report)||new FileInfo(report).Length==0))Thread.Sleep(90);
        Check(File.Exists(report)&&File.ReadAllText(report).Contains("ready"),"Chromium 独立渲染就绪，185 组本地对话与代码块");
        var d=s.Monitors.First(x=>x.Id==w.Device);
        var saved=Native.Capture(w);
        var start=new Box(d.Work.X+20,d.Work.Y+20,966,420);
        var end=FocusGeometry.Target(s.Current(),d,start,w.Key,new Box[0],62,true);
        Native.Move(new Dictionary<Live,Box>{{w,start}});
        Thread.Sleep(500);
        for(int n=0;n<6;n++){
            var target=n%2==0?end:start;
            int count=File.ReadAllLines(report).Length;
            var motion=new Motion(h,target,340,null,null);
            var result=motion.Run();
            Thread.Sleep(480);
            Log("窗口 "+result.Summary+" 尺寸误差 "+result.Actual.Diff(target)+" px");
            var line=File.ReadAllLines(report).Skip(count).Where(x=>x.StartsWith("series ")).ToList();
            var samples=line.SelectMany(x=>x.Split(' ').Skip(1)).Select(x=>x.Split(',').Select(int.Parse).ToArray()).ToArray();
            var gaps=samples.Skip(1).Select((a,i)=>a[0]-samples[i][0]).ToList();
            if(gaps.Any())Log("网页 rAF 不同视口 "+samples.Length+" 次，间隔中位数 "+gaps.OrderBy(v=>v).ElementAt(gaps.Count/2)+" ms，最长 "+gaps.Max()+" ms");
            Check(result.Reached&&samples.Length>1,"网页重排与本机定位完成");
        }
        Native.Move(new Dictionary<Live,Box>{{w,new Box(d.Work.X,d.Work.Y,1440,448)}});
        Thread.Sleep(540);
        var cards=File.ReadAllLines(report).LastOrDefault(x=>x.StartsWith("cards "));
        Check(cards!=null&&cards.StartsWith("cards 5 "),"本地模拟看板的五张指标卡在同一行完整可见 "+cards);
        var main=new Box(d.Work.X+1097,d.Work.Y,1463,1392);
        Native.Move(new Dictionary<Live,Box>{{w,main}});Thread.Sleep(390);
        var analysis=FocusGeometry.Target(s.Current(),d,main,w.Key,new Box[0],62,true,"qsim");
        Check(analysis.Area>=d.Work.Area*.99&&d.Work.Contains(analysis),"主位报告可以展开到接近整屏");
        foreach(var r in new[]{analysis,main}){
            int count=File.ReadAllLines(report).Length;
            var result=new Motion(h,r,340,null,null).Run();Thread.Sleep(480);
            var frames=File.ReadAllLines(report).Skip(count).Where(x=>x.StartsWith("series ")).Sum(x=>x.Split(' ').Length-1);
            Log("分析页 "+r+"，"+result.Summary+"，网页可见尺寸变化 "+frames+" 次");
            Check(result.Reached&&frames>=3&&result.Actual.Diff(r)<=2,"大型网页在展开与收回过程中连续重排");
        }
        var upper=new Box(d.Work.X+1086,d.Work.Y,1474,800);
        var expanded=new Box(upper.X,upper.Y,upper.W,d.Work.H);
        Native.Move(new Dictionary<Live,Box>{{w,upper}});Thread.Sleep(340);
        foreach(var target in new[]{expanded,upper}){
            int startLine=File.ReadAllLines(report).Length;
            s.Scan();var current=s.Get(w.Key);
            ReflowMotion finished=null;
            var flow=new ReflowMotion(new Dictionary<Live,Box>{{current,target}},295,m=>finished=m);
            try{
                flow.Start(false,true);Pump(1600,()=>finished!=null);Thread.Sleep(390);
                int frames=File.ReadAllLines(report).Skip(startLine).Where(x=>x.StartsWith("series ")).Sum(x=>x.Split(' ').Length-1);
                Log("相邻窗口变化 "+target+"，"+flow.Summary+"，浏览器视口变化 "+frames+" 次");
                Check(finished!=null&&!flow.Failed&&!flow.Interrupted&&Native.Read(h).Equals(target)&&frames>=4,
                    "原生网页补位或还位有连续中间帧，最终尺寸无误差");
            }finally{flow.Stop();}
        }
        Check(Native.Restore(w,saved),"独立网页样窗恢复测试前尺寸");
    }
}
}
#endif
