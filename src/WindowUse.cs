using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace Forma {
// Persistent choices carry an opaque context key, never a browser URL or a page title.
public sealed class SizePreference {
    public string Key,Context,Kind;
    public int Width,Height;
    public long Ticks;
}
public sealed class WindowUse {
    public string Id,Label,Signature;
    public int Width,Height,ReadW,ReadH;
    public bool Learned,Override,PreferWidth,PreferHeight;
    public string Description=>Label+(Learned?" · 已记住":"")+"  "+Width+" × "+Height;
    public static readonly string[] Choices={"qsim","mux","edit","terminal","dialog","board","report","document","note","web"};
    static WindowUse Make(string id,string label,int w,int h,int readW,int readH,int axis=0){
        return new WindowUse{Id=id,Label=label,Width=w,Height=h,ReadW=readW,ReadH=readH,PreferWidth=axis>0,PreferHeight=axis<0};
    }
    public static WindowUse For(string id){
        switch(id){
            case "farm":return Make(id,"任务看板",1424,770,1360,650,1);
            case "qsim":return Make(id,"QSim 网页",1760,1080,1440,880,1);
            case "mux":return Make(id,"Muxboard 卡片",1420,456,1360,448,1);
            case "report":return Make(id,"回测图表",1500,940,1340,735,1);
            case "board":return Make(id,"监控看板",1420,785,1310,590,1);
            case "market":return Make(id,"行情表格",1580,970,1430,695,1);
            case "edit":return Make(id,"代码编辑",1440,1000,1060,710,-1);
            case "assistant":return Make(id,"编程对话",1290,965,1000,680,-1);
            case "dialog":return Make(id,"对话输入",1230,1150,1020,855,-1);
            case "terminal":return Make(id,"终端命令",1390,665,1210,465,1);
            case "document":return Make(id,"文档阅读",1060,1290,905,940,-1);
            case "note":return Make(id,"笔记编辑",1310,960,1110,660,-1);
            case "video":return Make(id,"视频演示",1365,810,1060,630,1);
            case "files":return Make(id,"文件管理",1030,700,840,495);
            case "web":return Make(id,"普通网页",1210,910,970,640);
            case "chat":return Make(id,"即时通信",975,815,865,630);
            default:return Make("general","普通窗口",1100,775,895,525);
        }
    }
    static bool Any(string text,params string[] words){
        foreach(string word in words)if(text.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)return true;
        return false;
    }
    public static bool Browser(string n)=>Any(n,"chrome","msedge","firefox","brave","vivaldi","opera","waterfox","librewolf","360se","quark","thorium")||n=="arc"||n=="zen";
    static string Detect(string e,string t){
        if(e=="wmain"||Any(e,"windfinancialterminal","excel","et.exe","dbeaver","tableau","datagrip")||e=="et")return "market";
        if(e=="chatgpt"||e=="codex"||e=="claude")return "dialog";
        if(e.StartsWith("folio")||e=="notion"||e=="obsidian"||e=="onenote")return "note";
        if(e=="explorer"||e=="winscp"||e=="xftp")return "files";
        if(e=="weixin"||e=="wechat"||e=="wxwork"||e=="telegram")return "chat";
        if(e=="winword"||Any(e,"acrord","acrobat","sumatrapdf","foxitpdf","zotero"))return "document";
        if(Any(e,"xshell","windowsterminal","mobaxterm","putty","securecrt","wezterm","tabby","termius","conhost","finalshell")||e=="cmd")return "terminal";
        if(e=="code"||Any(e,"code - insiders","cursor","windsurf","vscodium","trae","rider64","pycharm","webstorm","sublime_text","devenv","idea64")){
            if(Any(t,"claude code","copilot chat","codex chat","编程助手","编程对话"))return "assistant";
            if(Any(t,".log - ",".log — ","terminal - ","终端 - "))return "terminal";
            return "edit";
        }
        // Product pages in a browser can need very different frames on the same HWND.
        // Check executable-specific rules first so a matching project name never changes an IDE.
        if(Browser(e)&&!Any(t,"github.com"," · github"," - github"," - google 搜索"," - google search"," - 百度搜索")){
            if(Any(t,"muxboard","tmux 控制台","tmux dashboard"))return "mux";
            if(Any(t,"qsim","q-sim","q sim","q_sim"))return "qsim";
            if(Any(t,"因子")&&Any(t,"组合研究报告","组合回测报告"))return "qsim";
        }
        if(Any(t,"agent 农场","agent农场","agent farm","agent-farm","agentfarm","任务农场"))return "farm";
        if(Any(t,"回测","净值曲线","因子分析","策略表现","backtest","portfolio performance","绩效归因","超额收益","收益分析"))return "report";
        if(Any(t,"行情","自选股","证券终端","交易终端","股票筛选","交易看板","tradingview","k线图","google sheets","spreadsheet","在线表格","电子表格",".xlsx",".csv - ","数据库表","多维表格"))return "market";
        if(Any(t,"监控","仪表盘","dashboard","控制台","任务看板","任务管理","资源概览","grafana","prometheus","tensorboard","监测面板"))return "board";
        if(Any(t,"chatgpt","deepseek","claude.ai","claude - ","gemini","通义千问","豆包","kimi","智能问答","copilot chat","对话助手"))return "dialog";
        if(Any(t,"jupyter","code-server","vscode.dev","codespaces","colab","codepen","在线编辑器","github.dev"))return "edit";
        if(Any(t,"webssh","web terminal","shell terminal","命令终端","运行日志","日志查看","日志输出"))return "terminal";
        if(Any(t,"notion","obsidian","语雀","笔记编辑","google docs","腾讯文档","飞书文档"))return "note";
        if(Any(t,".pdf","文档","研报","论文","阅读器","阅读模式","readthedocs","documentation","docs.","arxiv","维基百科","wikipedia","用户手册","api reference","开发指南"))return "document";
        if(Any(t,"youtube","哔哩哔哩","bilibili","视频会议","演示文稿","powerpoint","直播间")||Any(e,"potplayer","vlc","mpv"))return "video";
        return Browser(e)?"web":"general";
    }
    static readonly Regex prefix=new Regex(@"^[\s●•*]*(?:[\(\[（]\s*\d+\+?[\)\]）]\s*)?",RegexOptions.CultureInvariant);
    static readonly Regex stamps=new Regex(@"\b(?:\d{1,2}:\d{2}(?::\d{2})?|\d{4}[-/]\d\d[-/]\d\d|\d+%)\b|\s+",RegexOptions.CultureInvariant);
    public static string Context(Live w,out string id){
        var app=(w.Exe??"").ToLowerInvariant();
        string title=prefix.Replace(w.Title??"","").Trim();
        id=Detect(app,title);
        // Dynamic counters and tab subtitles should not leak one dashboard's rule into
        // another. Distinct unknown pages use their own normalized title digest.
        string name="";
        if(Browser(app)&&id!="mux"&&id!="farm"&&id!="qsim"||id=="general"){
            name=stamps.Replace(title.ToLowerInvariant()," ").Trim();
        }
        return Live.Hash(app+"\n"+w.Class+"\n"+id+"\n"+name);
    }
    public static string Context(Live w)=>Context(w,out _);
    public static void RefreshProfile(Item i,Live w){
        // Earlier builds used a dedicated Muxboard minimum. Don't keep it when the
        // user opens another website in the same browser window.
        if(!w.Resize||i.Size.Calibrated)return;
        if(LocalWindows.CustomFrame(w.Exe,w.Class)&&i.Size.MinW==i.Size.MaxW&&i.Size.MinH==i.Size.MaxH){
            var wind=Profile.For(w.Exe,w.Title);wind.Auto=i.Size.Auto;i.Size=wind;
        }
        if(!Browser(w.Exe.ToLowerInvariant()))return;
        var plain=Profile.For(w.Exe,"");var mux=Profile.For(w.Exe,"Muxboard");
        bool Same(Profile a)=>i.Size.MinW==a.MinW&&i.Size.MinH==a.MinH&&i.Size.MaxW==a.MaxW&&i.Size.MaxH==a.MaxH&&i.Size.Wide==a.Wide;
        var legacy=mux.Copy();legacy.MaxH=980;
        if(!Same(plain)&&!Same(mux)&&!Same(legacy))return;
        var next=i.Purpose?.Id=="mux"?mux:plain;next.Auto=i.Size.Auto;i.Size=next;
    }
    public static SizePreference Preference(DesktopPage page,Live w,string context,IEnumerable<Live> catalog){
        var candidates=page.Sizes.Where(p=>p.Context==context).OrderByDescending(q=>q.Ticks).ToList();
        var exact=candidates.FirstOrDefault(p=>p.Key==w.Key);
        if(exact!=null)return exact;
        if(candidates.Count==0)return null;
        var available=candidates.Where(x=>!catalog.Any(c=>c.Key==x.Key)).ToList();
        if(available.Count!=1||catalog.Count(l=>l.Exe==w.Exe&&Context(l)==context)>1)return null;
        return available[0];
    }
    public static WindowUse Resolve(Session s,Live w){
        var key=Context(w,out var detected);
        var pref=Preference(s.Data.Page,w,key,s.Catalog);
        bool manual=pref!=null&&!string.IsNullOrEmpty(pref.Kind);
        var hint=For(manual?pref.Kind:detected);
        hint.Override=manual;hint.Signature=key;
        if(pref!=null&&pref.Width>=180&&pref.Height>=120){
            hint.Width=hint.ReadW=pref.Width;hint.Height=hint.ReadH=pref.Height;hint.Learned=true;
        }
        return hint;
    }
    public static void Describe(Session s,Item i,Live w){
        i.Purpose=Resolve(s,w);
        RefreshProfile(i,w);
    }
    internal static long Revision {get;private set;}
    public static void Set(Session s,Live w,string kind,int width=0,int height=0){
        Revision++;
        var page=s.Data.Page;var key=Context(w);
        var old=Preference(page,w,key,s.Catalog);
        if(old!=null)page.Sizes.Remove(old);
        page.Sizes.RemoveAll(p=>p.Key==w.Key&&p.Context==key);
        if(!string.IsNullOrEmpty(kind)||width>0&&height>0){
            page.Sizes.Insert(0,new SizePreference{Key=w.Key,Context=key,Kind=kind,Width=width,Height=height,Ticks=DateTime.UtcNow.Ticks});
            if(page.Sizes.Count>100)page.Sizes.RemoveRange(100,page.Sizes.Count-100);
        }
    }
    public static bool Learn(Session s,Live w){
        if(w==null||!w.Resize||w.Busy||w.Minimized||w.Maximized||w.Top||s.Controller.Moving||
            s.Data.Zooms.Any(z=>z.Before.Key==w.Key)||s.Data.Active.Find(w.Key)?.Pin==true)return false;
        var d=s.Monitors.FirstOrDefault(x=>x.Work.Contains(w.Rect));if(d==null)return false;
        int width=d.Dip(w.Rect.W),height=d.Dip(w.Rect.H);if(width<180||height<120)return false;
        var p=Preference(s.Data.Page,w,Context(w),s.Catalog);
        Set(s,w,p?.Kind,width,height);return true;
    }
}
}
