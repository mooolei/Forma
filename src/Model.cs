using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Reflection;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("Forma · 随形")]
[assembly: AssemblyProduct("Forma · 随形")]
[assembly: AssemblyDescription("Forma · 随形  |  Windows 多屏窗口管理")]
[assembly: AssemblyFileVersion("3.3.0.0")]
[assembly: AssemblyVersion("3.3.0.0")]

namespace Forma {
public struct Box : IEquatable<Box> {
    public int X,Y,W,H;
    public Box(int x,int y,int w,int h){X=x;Y=y;W=w;H=h;}
    [ScriptIgnore] public int R=>X+W;
    [ScriptIgnore] public int B=>Y+H;
    [ScriptIgnore] public int Cx=>X+W/2;
    [ScriptIgnore] public int Cy=>Y+H/2;
    [ScriptIgnore] public long Area=>W<=0||H<=0?0:(long)W*H;
    public Box Pad(int m)=>new Box(X-m,Y-m,W+2*m,H+2*m);
    public bool Contains(Box b)=>b.X>=X&&b.Y>=Y&&b.R<=R&&b.B<=B;
    public bool Overlaps(Box b)=>X<b.R&&R>b.X&&Y<b.B&&B>b.Y&&Area>0&&b.Area>0;
    public Box Intersect(Box b)=>new Box(Math.Max(X,b.X),Math.Max(Y,b.Y),Math.Max(0,Math.Min(R,b.R)-Math.Max(X,b.X)),Math.Max(0,Math.Min(B,b.B)-Math.Max(Y,b.Y)));
    public static int Limit(int n,int lo,int hi)=>Math.Max(lo,Math.Min(n,hi));
    public Box Inside(Box outer) {
        int w=Math.Min(outer.W,W),h=Math.Min(outer.H,H);
        return new Box(Limit(X,outer.X,outer.R-w),Limit(Y,outer.Y,outer.B-h),w,h);
    }
    public Box Map(Box from,Box to){
        if(from.Area==0)return Inside(to);
        return new Box(to.X+(int)Math.Round((X-from.X)*(double)to.W/from.W),to.Y+(int)Math.Round((Y-from.Y)*(double)to.H/from.H),
            Math.Max(1,(int)Math.Round(W*(double)to.W/from.W)),Math.Max(1,(int)Math.Round(H*(double)to.H/from.H))).Inside(to);
    }
    public int Diff(Box b)=>new[]{Math.Abs(X-b.X),Math.Abs(Y-b.Y),Math.Abs(R-b.R),Math.Abs(B-b.B)}.Max();
    public override string ToString()=>W+" × "+H;
    public bool Equals(Box b)=>X==b.X&&Y==b.Y&&W==b.W&&H==b.H;
    public override bool Equals(object b)=>b is Box && Equals((Box)b);
    public override int GetHashCode()=>((X*397^Y)*397^W)*397^H;
}
public sealed class Display {
    public string Id="",Name="",Label="";
    public Box Work,Full;
    public int Dpi=96;
    public bool Primary;
    public int Px(int dip)=>(int)Math.Round(dip*Dpi/96.0);
    public int Dip(int px)=>(int)Math.Round(px*96.0/Dpi);
    [ScriptIgnore] public bool Tall=>Work.H>Work.W;
    [ScriptIgnore] public string Caption=>Label+" · "+(Tall?"竖屏":"横屏");
    public Display Copy()=>(Display)MemberwiseClone();
}
public sealed class Blank {
    public string Device;
    public Box Rect;
    public Blank Copy()=>(Blank)MemberwiseClone();
}
public class Profile {
    public int MinW=600,MinH=360,MaxW=1440,MaxH=960;
    public int Weight=2;
    public bool Auto,Wide,Calibrated;
    public Profile Copy()=>(Profile)MemberwiseClone();
    public static Profile For(string exe,string title){
        string e=(exe??"").ToLowerInvariant(),t=title??"";
        if(WindowUse.Browser(e)&&t.IndexOf("Muxboard",StringComparison.OrdinalIgnoreCase)>=0)return new Profile{MinW=1160,MinH=440,MaxW=1420,MaxH=456,Weight=1,Wide=true};
        if(e=="wmain")return new Profile{MinW=960,MinH=600,MaxW=1580,MaxH=970};
        if(e=="code"||e=="cursor"||e=="windsurf")return new Profile{MinW=880,MinH=420,MaxW=1580,MaxH=930};
        if(e.Contains("codex")||e=="chatgpt"||t=="Codex")return new Profile{MinW=1080,MinH=720,MaxW=1370,MaxH=1450};
        if(e.Contains("folio"))return new Profile{MinW=960,MinH=400,MaxW=1360,MaxH=1200};
        if(e=="chrome"||e=="msedge"||e=="firefox")return new Profile{MinW=800,MinH=460,MaxW=1550,MaxH=1100};
        if(e=="windowsterminal"||e.StartsWith("xshell"))return new Profile{MinW=640,MinH=320,MaxW=1520,MaxH=900,Wide=true};
        if(e=="weixin"||e=="wechat"||e=="wxwork")return new Profile{MinW=840,MinH=580,MaxW=1300,MaxH=1080};
        return new Profile();
    }
}
public class Live {
    public string Key,Title,Exe,Class,Device,Fingerprint;
    public long H;
    public Box Rect;
    public bool Minimized,Maximized,Resize,Front,Busy,Top;
    [ScriptIgnore] public IntPtr Handle=>new IntPtr(H);
    public static string Hash(string text){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text??"")));
    }
}
public sealed class Item {
    public string Key,Exe,Class,Fingerprint,Alias="",Pattern="",Device;
    public Box Rect;
    public bool Waiting,Pin,LockScreen,Must,Manual,NoFocus,RankChosen,Resizable=true;
    public Profile Size=new Profile();
    public int Weight=2;
    [ScriptIgnore] public string Title;
    [ScriptIgnore] public int SystemMinW,SystemMinH,SystemMaxW,SystemMaxH;
    [ScriptIgnore] public WindowUse Purpose;
    int Cap(int configured,int hard,int ideal){
        int value=configured;
        if(Purpose!=null&&!Size.Calibrated){
            if(Purpose.Learned||Purpose.Id=="mux")value=ideal;
            else if(Purpose.Id!="general")value=Math.Max(configured,ideal);
        }
        return hard>0?Math.Min(value,hard):value;
    }
    [ScriptIgnore] public int MaxWidth=>Cap(Size.MaxW,SystemMaxW,Purpose?.Width??0);
    [ScriptIgnore] public int MaxHeight=>Cap(Size.MaxH,SystemMaxH,Purpose?.Height??0);
    [ScriptIgnore] public string Name=>string.IsNullOrWhiteSpace(Alias)?(string.IsNullOrWhiteSpace(Title)?Exe:Title):Alias;
    [ScriptIgnore] public bool Required=>Must||Pin;
    public Item Copy(){var c=(Item)MemberwiseClone();c.Size=Size.Copy();return c;}
    public void Bind(Live l){Key=l.Key;Class=l.Class;Exe=l.Exe;Fingerprint=l.Fingerprint;Title=l.Title;Resizable=l.Resize;}
    public static Item From(Live l,Display d,Profile p) {
        var i=new Item{Rect=l.Rect,Device=d.Id,Waiting=l.Minimized,Size=p.Copy(),Weight=p.Weight};i.Bind(l);
        if(!i.Resizable){i.Size.MinW=i.Size.MaxW=d.Dip(l.Rect.W);i.Size.MinH=i.Size.MaxH=d.Dip(l.Rect.H);}
        return i;
    }
    public Box Min(Display d){
        if(!Resizable)return new Box(0,0,Rect.W,Rect.H);
        bool exact=Purpose?.Learned==true&&!Size.Calibrated;
        int w=Math.Max(exact?Math.Min(Purpose.Width,Size.MinW):Size.MinW,SystemMinW),
            h=Math.Max(exact?Math.Min(Purpose.Height,Size.MinH):Size.MinH,SystemMinH);
        if(SystemMaxW>0)w=Math.Min(w,SystemMaxW);
        if(SystemMaxH>0)h=Math.Min(h,SystemMaxH);
        return new Box(0,0,d.Px(w),d.Px(h));
    }
}
public class Layout {
    public List<Display> Screens=new List<Display>();
    public List<Item> Items=new List<Item>();
    public List<Blank> Blanks=new List<Blank>();
    public bool Dense;
    public string QuickStamp;
    public int Gap,Margin;
    public Item Find(string k)=>Items.FirstOrDefault(x=>x.Key==k);
    public Display Screen(string id)=>Screens.FirstOrDefault(x=>x.Id==id)??Screens.First();
    public Layout Copy()=>new Layout{Screens=Screens.Select(x=>x.Copy()).ToList(),Items=Items.Select(i=>i.Copy()).ToList(),Blanks=Blanks.Select(x=>x.Copy()).ToList(),Dense=Dense,Gap=Gap,Margin=Margin,QuickStamp=QuickStamp};
    public IEnumerable<Item> On(Display d)=>Items.Where(i=>i.Device==d.Id);
    public static string Topology(IEnumerable<Display> screens)=>string.Join("|",screens.OrderBy(x=>x.Id).Select(d=>d.Id+":"+d.Work.X+","+d.Work.Y+","+d.Work+"@"+d.Dpi));
    public void Remap(List<Display> now){
        if(now.Count==0)return;
        foreach(var old in Screens.ToList()){
            var d=now.FirstOrDefault(s=>s.Id==old.Id)??now.FirstOrDefault(s=>s.Name==old.Name)??now.First(s=>s.Primary);
            if(d.Id==old.Id&&old.Work.Equals(d.Work))continue;
            foreach(var i in Items.Where(i=>i.Device==old.Id)){i.Device=d.Id;i.Rect=i.Rect.Map(old.Work,d.Work);}
            foreach(var b in Blanks.Where(b=>b.Device==old.Id)){b.Device=d.Id;b.Rect=b.Rect.Map(old.Work,d.Work);}
        }
        Screens=now.Select(d=>d.Copy()).ToList();
        foreach(var i in Items.Where(i=>!now.Any(d=>d.Id==i.Device))){i.Device=now[0].Id;i.Rect=i.Rect.Inside(now[0].Work);}
        Normalize();
    }
    public void Normalize(){
        foreach(var d in Screens)foreach(var i in On(d).Where(i=>i.Weight==8).Skip(1))i.Weight=4;
    }
}
public class Placement {
    public string Key,Device;
    public Box Rect,Normal;
    public int Flags,State;
}
public class Snapshot {
    public List<Placement> Locations=new List<Placement>();
    public Layout Layout;
    public List<Place> Places;
    public List<string> SkipWindows;
    public string Note;
}
public class ZoomState {
    public Placement Before;
    public Box Expanded;
    public bool Hold,WasTop,Automatic;
    public string Purpose;
}
public sealed class DesktopPage {
    public string Name="";
    public Layout Active=new Layout();
    public List<Snapshot> History=new List<Snapshot>();
    public Snapshot Original,Pending;
    public Dictionary<string,Layout> Scenes=new Dictionary<string,Layout>();
    public Dictionary<string,Layout> Monitors=new Dictionary<string,Layout>();
    public List<ZoomState> Zooms=new List<ZoomState>();
    public Dictionary<string,Profile> Profiles=new Dictionary<string,Profile>();
    public bool AutoFill;
    public List<ReturnSlot> Loans=new List<ReturnSlot>();
    public List<string> SkipFocus=new List<string>();
    public List<string> SkipWindows=new List<string>();
    public List<Place> Places=new List<Place>();
    public List<SizePreference> Sizes=new List<SizePreference>();
}
public sealed class Data {
    public int Version=1,LayoutRevision;
    public const int EdgeLayoutRevision=2;
    public Dictionary<string,DesktopPage> Workspaces=new Dictionary<string,DesktopPage>();
    public string[] Hotkeys={"Ctrl+Alt+Space","Ctrl+Alt+Q","Ctrl+Alt+Enter","Ctrl+Alt+M"};
    public FocusSettings Focus=new FocusSettings();
    public AssistSettings Smart=new AssistSettings();
    [ScriptIgnore] public string Space {get;private set;}="";
    [ScriptIgnore] public DesktopPage Page {get;private set;}=new DesktopPage();
    public bool Use(string id){
        if(id==""||id==Space)return false;
        if(!Workspaces.TryGetValue(id,out var page))Workspaces[id]=page=new DesktopPage();
        Space=id;Page=page;return true;
    }
    [ScriptIgnore] public Layout Active {get=>Page.Active;set{Page.Active=value;Page.Loans.Clear();}}
    [ScriptIgnore] public Snapshot Original {get=>Page.Original;set=>Page.Original=value;}
    [ScriptIgnore] public Snapshot Pending {get=>Page.Pending;set=>Page.Pending=value;}
    [ScriptIgnore] public bool AutoFill {get=>Page.AutoFill;set=>Page.AutoFill=value;}
    [ScriptIgnore] public Dictionary<string,Layout> Scenes=>Page.Scenes;
    [ScriptIgnore] public Dictionary<string,Layout> Monitors=>Page.Monitors;
    [ScriptIgnore] public Dictionary<string,Profile> Profiles=>Page.Profiles;
    [ScriptIgnore] public List<Snapshot> History=>Page.History;
    [ScriptIgnore] public List<ZoomState> Zooms=>Page.Zooms;
}
public sealed class Store {
    public readonly string Folder,PathName;
    public string Warning="";
    public bool NeedsUpgrade {get;private set;}
    public Data Current;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=33554432};
    public Store(string folder){
        Folder=folder;Directory.CreateDirectory(folder);PathName=Path.Combine(folder,"布局.json");
        foreach(string path in new[]{PathName,PathName+".bak"}){
            if(!File.Exists(path))continue;
            try{
                var raw=File.ReadAllText(path,Encoding.UTF8);
                var result=json.Deserialize<Data>(raw);
                if(result==null||result.Version!=1||result.Workspaces==null||result.Hotkeys==null||result.Hotkeys.Length<3||result.Hotkeys.Length>4)throw new InvalidDataException();
                if(result.Hotkeys.Length==3){
                    var monitorKey=new[]{"Ctrl+Alt+M","Ctrl+Alt+Shift+M","Ctrl+Alt+Shift+H"}.FirstOrDefault(k=>!result.Hotkeys.Contains(k,StringComparer.OrdinalIgnoreCase))??"";
                    result.Hotkeys=result.Hotkeys.Concat(new[]{monitorKey}).ToArray();
                }
                if(result.Focus==null)result.Focus=new FocusSettings();
                result.Focus.Sanitize();
                if(result.Smart==null)result.Smart=new AssistSettings();
                foreach(var page in result.Workspaces.Values){
                    if(page.SkipFocus==null)page.SkipFocus=new List<string>();
                    if(page.SkipWindows==null)page.SkipWindows=new List<string>();
                    if(page.Places==null)page.Places=new List<Place>();
                    if(page.Loans==null)page.Loans=new List<ReturnSlot>();
                    if(page.Sizes==null)page.Sizes=new List<SizePreference>();
                }
                if(result.Workspaces.Count==1)result.Use(result.Workspaces.Keys.First());
                bool legacy=result.LayoutRevision<Data.EdgeLayoutRevision;
                if(legacy){
                    foreach(var page in result.Workspaces.Values){
                        var layout=page.Active;
                        // Only migrate the old stock spacing. Leave saved scenes, undo data,
                        // user-specified spacing, anchors and blank rectangles untouched.
                        if(layout!=null&&layout.Gap==16&&layout.Margin==20){
                            layout.Gap=layout.Margin=0;
                            layout.QuickStamp=null;
                        }
                    }
                    result.LayoutRevision=Data.EdgeLayoutRevision;
                }
                NeedsUpgrade=legacy||raw.Contains("\"RouteNew\"")||!raw.Contains("\"Reflow\":");
                Current=result;break;
            }catch{Warning="配置损坏，已尝试加载备份。";}
        }
        if(Current==null)Current=new Data{LayoutRevision=Data.EdgeLayoutRevision};
    }
    public void Save(){
        if(Current.LayoutRevision<Data.EdgeLayoutRevision)Current.LayoutRevision=Data.EdgeLayoutRevision;
        string temp=PathName+".tmp";
        File.WriteAllText(temp,json.Serialize(Current),new UTF8Encoding(false));
        if(File.Exists(PathName))File.Replace(temp,PathName,PathName+".bak",true);
        else File.Move(temp,PathName);
    }
    public void Log(string what){
        try{
            string path=Path.Combine(Folder,"诊断.log");
            if(File.Exists(path)&&new FileInfo(path).Length>512000)File.WriteAllText(path,"");
            File.AppendAllText(path,DateTime.Now.ToString("s")+" "+what+Environment.NewLine);
        }catch{}
    }
}
// Only activity categories and monotonic timing enter the policy.
public interface IFocusPolicy {
    FocusRequest Evaluate(string window,Interaction signal,DateTime timestamp);
}
public enum Interaction {Activated,Editing,Reading,Departure,Hold,Cancel,Click,Quiet,Blocked}
public enum FocusRequest {None,Expand,Keep,Restore}
public static class Roles {
    public static readonly int[] All={1,2,4,8};
    public static string Text(int w)=>w==8?"主力":w==4?"常用":w==2?"参考":"后台";
}
}
