using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
namespace Forma {
internal static partial class Tests {
    static partial void OtherTests(string[] args,Session session);
    static partial void RunTests(string[] args){
        var dir=Path.Combine(Folder,"隔离测试-"+Process.GetCurrentProcess().Id);
        var st=new Store(dir);
        var s=new Session(st);
        var sample=s.Start(true);
        var sw=Stopwatch.StartNew();
        var reason=Packing.ArrangeAll(sample);
        Log("只读开发预览，识别 "+sample.Items.Count+" 耗时 "+sw.ElapsedMilliseconds+" ms");
        foreach(var x in sample.Items)Log("样例 "+x.Exe+" "+x.Weight+" "+(x.Waiting?"待切换":x.Rect.ToString())+" ("+x.Rect.X+","+x.Rect.Y+")");
        Check(reason==null,"只读预览可行 "+reason);
        if(!args.Contains("live")&&!args.Contains("ui")){OtherTests(args,s);return;}
        var fi=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,args.Contains("web")?"fixtures web":args.Contains("motion")?"fixtures motion":"fixtures"){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden});
        try{
            var local=new Session(st,fi.Id);
            for(int i=0;i<60&&local.Catalog.Count<12;i++){Thread.Sleep(100);local.Scan();}
            var live=local.Catalog.OrderBy(x=>int.Parse(x.Title.Split(' ').Last())).ToList();
            Check(live.Count==12,"隔离进程发现 12 个实窗 "+live.Count);
            var saved=live.Select(w=>Native.Capture(w)).ToList();
#if WEB_TEST
            if(args.Contains("web")){BrowserChecks(local,live);return;}
#endif
            if(args.Contains("ui")){OtherTests(args,local);return;}
            if(args.Contains("motion")){MotionChecks(local,live,saved,args);return;}
            if(args.Contains("purpose")){PurposeChecks(local,live,saved);return;}
            if(args.Contains("loans")){LoanChecks(local,live);return;}
            if(args.Contains("stack")){StackChecks(local,live,saved);return;}
            var l=local.Current();
            for(int k=0;k<7;k++){
                var w=local.Add(l,live[k]);w.Size=Profile.For(k<4?"Code":k==4?"Chrome":k==5?"ChatGPT":"Folio",k==4?"Muxboard":"");
                if(k==4)w.Purpose=WindowUse.For("mux");
                w.Weight=new[]{8,2,2,1,1,8,2}[k];
                var d=l.Screen(w.Device);
                w.Rect=k<4?new Box(d.Work.X+k%2*1280,k/2*690,1280,690):new Box(d.Work.X,new[]{0,640,1870}[k-4],1440,new[]{630,1230,630}[k-4]);
                if(k==2)w.Size.Wide=true;
            }
            string res=Packing.ArrangeAll(l);
            Check(res==null&&!l.Items.Any(i=>i.Waiting),"7 窗全可见 "+res);
            res=local.Apply(l,false,false);
            Check(res==null,"双屏实窗应用 "+res);
            foreach(var i in l.Items){
                var actual=Native.Read(local.Get(i.Key).Handle);
                Check(actual.Diff(i.Rect)<=2,"可见边框 "+i.Rect+" → "+actual);
            }
            var k0=live[0].Key;var k3=live[3].Key;
            var a=l.Find(k0).Rect;var b=l.Find(k3).Rect;
            res=local.SwapHot(k3);
            Check(res==null&&Native.Read(live[3].Handle).Diff(a)<=2&&Native.Read(live[0].Handle).Diff(b)<=2,"实窗主位交换 "+res);
            Check(l.Items.Where(x=>x.Key!=k0&&x.Key!=k3).All(i=>Native.Read(local.Get(i.Key).Handle).Diff(i.Rect)<=2),"其余五窗未移动");
            res=local.Undo();
            Check(res==null&&Native.Read(live[3].Handle).Diff(b)<=2,"撤销交换 "+res);
            res=local.Zoom(k3,false);
            Check(res==null&&Native.Read(live[3].Handle).Area>b.Area,"临时放大 "+res);
            res=local.Hold(local.Data.Zooms.Single(),true);local.Scan();
            Check(res==null&&local.Get(k3).Top,"保持监看");
            res=local.Zoom(k3,false);local.Scan();
            Check(res==null&&Native.Read(live[3].Handle).Diff(b)<=2&&!local.Get(k3).Top,"放大收回与取消置顶 "+res);
            var next=local.Current();next.Find(k3).Waiting=true;
            Check(local.Apply(next,false,false)!=null&&!Native.IsIconic(live[3].Handle),"未同意则不收起");
            res=local.Apply(next,true,false);
            Check(res==null&&Native.IsIconic(live[3].Handle),"经同意转待切换 "+res);
            res=local.Undo();
            Check(res==null&&!Native.IsIconic(live[3].Handle)&&Native.Read(live[3].Handle).Diff(b)<=2,"撤回待切换 "+res);
            next=local.Current();
            var bad=local.Add(next,live.Last());bad.Size.MinW=260;bad.Size.MinH=200;
            bad.Rect=new Box(30,30,320,220);
            next.Find(k0).Rect=new Box(530,80,900,460);
            res=local.Apply(next,false,false,"错误注入",new HashSet<string>{k0,bad.Key});
            Check(res!=null&&res.Contains("未接受目标尺寸")&&Native.Read(live[0].Handle).Diff(a)<=2&&
                Native.Read(live.Last().Handle).Diff(saved.Last().Rect)<=2&&local.Data.Pending==null,"应用拒绝尺寸时实测整批回滚 "+res);
            var newStore=new Store(dir);newStore.Current.Use("fixtures");
            Check(newStore.Current.Active.Items.Count==7&&newStore.Current.History.Count==1&&newStore.Current.Active.Find(k0).Rect.Diff(a)<=2,"持久化和启动重载");
            res=local.Restore(local.Data.Original);
            Check(res==null&&live.Take(7).All(w=>Native.Read(w.Handle).Diff(saved.First(x=>x.Key==w.Key).Rect)<=2),"恢复首次整理前 "+res);
            var max=new Placement{Key=live[7].Key,Normal=saved[7].Normal,Rect=saved[7].Rect,State=3,Device=saved[7].Device};
            Check(Native.Restore(live[7],max)&&Native.IsZoomed(live[7].Handle),"构造隔离最大化样窗");
            local.Scan();var temp=local.Current();var maxi=local.Add(temp,local.Get(max.Key));
            maxi.Rect=new Box(120,110,1020,680);
            res=local.Apply(temp,false,false);
            Check(res==null&&!Native.IsZoomed(live[7].Handle)&&Native.Read(live[7].Handle).Diff(maxi.Rect)<=2,"从最大化恢复并实排 "+res);
            res=local.Undo();Check(res==null&&Native.IsZoomed(live[7].Handle),"撤销后回到最大化状态 "+res);
            Check(Native.Restore(live[7],saved[7]),"结束最大化测试");
            if(local.Monitors.Count>1){
                local.Scan();var cross=local.Current();var moved=local.Add(cross,local.Get(live[7].Key));
                var dest=local.Monitors.First(d=>d.Id!=moved.Device);
                moved.Device=dest.Id;moved.Rect=new Box(dest.Work.X+80,dest.Work.Y+240,960,470);
                res=local.Apply(cross,false,false);
                Check(res==null&&local.Get(live[7].Key).Device==dest.Id&&Native.Read(live[7].Handle).Diff(moved.Rect)<=2,"实窗从横屏移到竖屏 "+res);
                res=local.Undo();Check(res==null&&Native.Read(live[7].Handle).Diff(saved[7].Rect)<=2,"撤销跨屏操作 "+res);
            }
            local.Scan();var about=local.Current();var x1=local.Add(about,local.Get(live[1].Key));
            x1.Rect=new Box(330,310,850,465);x1.Alias="样窗";
            local.Data.Scenes["开发"]=about.Copy();local.Store.Save();
            var readback=new Store(dir);readback.Current.Use("fixtures");var restored=local.Scene(readback.Current.Scenes["开发"],null,out int lost);
            Check(lost==0&&restored.Find(x1.Key).Rect.Equals(x1.Rect)&&restored.Find(x1.Key).Alias=="样窗","场景持久化与同一进程窗口重绑定");
            for(int j=0;j<24;j++){
                var msg=local.Apply(about,false,false,"记录 "+j);
                if(msg!=null)throw new Exception(msg);
            }
            Check(local.Data.History.Count==20&&local.Data.History.Last().Note=="记录 23","仅保留最近 20 次布局记录");
            res=local.Restore(local.Data.Original);
            Check(res==null,"多次操作后恢复 "+res);
            OtherTests(args,local);
        }finally{
            if(!fi.HasExited&&EventWaitHandle.TryOpenExisting("Local\\Forma.QA."+fi.Id,out var evt)){evt.Set();evt.Dispose();}
            fi.WaitForExit(3000);
            Log("测试进程已退出 "+fi.HasExited);
        }
    }
}
}
