using System;
using System.Collections.Generic;
using System.Linq;
namespace Forma {
// These settings have no desktop targets or remote-window actions.
public sealed class AssistSettings {
    public bool Paused,PlaceNew=true,FocusNew=true,Reflow=true;
}
public sealed class Place {
    public string Key,Exe,Class,Device,Print,Context;
    public Box Work,Frame;
    public int Weight;
    public long Ticks;
}
internal static class LocalWindows {
    static readonly HashSet<string> standard=new HashSet<string>((
        "Code|Code - Insiders|VSCodium|Cursor|Windsurf|Trae|Trae CN|ChatGPT|Codex|Claude|devenv|idea64|"+
        "pycharm64|webstorm64|rider64|sublime_text|Zed|chrome|msedge|firefox|brave|vivaldi|opera|opera_gx|arc|zen|"+
        "thorium|waterfox|librewolf|360chrome|360se|quark|Folio5|Folio|wmain|WindFinancialTerminal|Xshell|XshellCore|Xftp|"+
        "WindowsTerminal|WindowsTerminalPreview|MobaXterm|MobaXterm_Personal|putty|kitty|SecureCRT|SecureFX|Tabby|FinalShell|WinSCP|"+
        "mstsc|msrdc|WezTerm-gui|Termius|RoyalTS|RemoteDesktopManager").Split('|'),StringComparer.OrdinalIgnoreCase);
    // The Wind main form uses a custom frame without WS_THICKFRAME. Its native
    // tracking response provides the actual minimum. Tool windows are excluded.
    internal static bool CustomFrame(string exe,string cls)=>
        string.Equals(exe,"wmain",StringComparison.OrdinalIgnoreCase)&&cls=="TMasterForm";
    public static bool Familiar(string exe)=>!string.IsNullOrEmpty(exe)&&standard.Contains(exe);
    public static string Name(string exe){
        switch((exe??"").ToLowerInvariant()){
            case "wmain":return "Wind";
            case "chatgpt":return "Codex";
            case "code":return "VS Code";
            case "chrome":return "Chrome";
            case "msedge":return "Edge";
            case "windowsterminal":return "终端";
            case "xshell":return "Xshell";
            case "explorer":return "文件资源管理器";
            case "folio5":return "Folio";
            default:return exe??"窗口";
        }
    }
    public static bool AllowedForFocus(Session s,string key){
        if(s.Data.Smart.Paused)return false;
        var page=s.Data.Page;var item=s.Data.Active.Find(key);
        if(item!=null){
            if(!item.Waiting)return IntentPolicy.CanAuto(item,page);
            var current=s.Get(key);
            if(current==null||Native.IsIconic(current.Handle))return false;
            var visible=item.Copy();visible.Waiting=false;
            return IntentPolicy.CanAuto(visible,page);
        }
        var w=s.Get(key);
        return s.Data.Smart.FocusNew&&w!=null&&w.Resize&&!w.Top&&!w.Busy&&Familiar(w.Exe)&&
            !page.SkipFocus.Contains(w.Exe,StringComparer.OrdinalIgnoreCase)&&!page.SkipWindows.Contains(key);
    }
}
}
