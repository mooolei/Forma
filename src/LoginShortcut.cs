using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Forma {
// Only a click in settings creates or removes this single, user-visible Windows shortcut.
// The QA build supplies a private test folder. Never replace an unrelated shortcut.
internal sealed class LoginShortcut {
    readonly string link,exe;
    public LoginShortcut(string isolatedFolder=null){
        exe=Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
        var folder=isolatedFolder??Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if(!string.IsNullOrWhiteSpace(folder)&&Path.IsPathRooted(folder))link=Path.Combine(folder,"Forma · 随形 · 托盘启动.lnk");
    }
    public bool Exists=>link!=null&&File.Exists(link);
    bool Access(bool write){
        object shell=null,shortcut=null;
        try{
            var type=Type.GetTypeFromProgID("WScript.Shell",true);
            shell=Activator.CreateInstance(type);
            shortcut=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{link});
            object Read(string field)=>shortcut.GetType().InvokeMember(field,BindingFlags.GetProperty,null,shortcut,null);
            void Set(string field,object value)=>shortcut.GetType().InvokeMember(field,BindingFlags.SetProperty,null,shortcut,new[]{value});
            if(write){
                Set("TargetPath",exe);Set("Arguments","--tray");
                Set("WorkingDirectory",Path.GetDirectoryName(exe));
                Set("Description","登录 Windows 后在托盘中打开 Forma · 随形");
                Set("IconLocation",exe+",0");
                shortcut.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,shortcut,null);
                return true;
            }
            return string.Equals((string)Read("TargetPath"),exe,StringComparison.OrdinalIgnoreCase)
                &&(string)Read("Arguments")=="--tray";
        }finally{
            if(shortcut!=null)Marshal.ReleaseComObject(shortcut);
            if(shell!=null)Marshal.ReleaseComObject(shell);
        }
    }
    public bool Enabled{
        get{try{return Exists&&Access(false);}catch{return false;}}
    }
    public string SetEnabled(bool enable){
        try{
            if(link==null||!Directory.Exists(Path.GetDirectoryName(link)))return "Windows 启动文件夹暂时不可用。";
            if(Exists&&!Enabled)return "有同名快捷方式，已保留原文件。";
            if(enable&&!Exists)Access(true);
            else if(!enable&&Exists&&Enabled)File.Delete(link);
            if(Enabled==enable)return null;
        }catch{}
        return "无法更改启动快捷方式，请检查 Windows 启动文件夹的权限。";
    }
}
}
