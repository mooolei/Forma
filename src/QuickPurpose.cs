using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Forma {
internal sealed partial class QuickPane {
    bool returnToSelection;
    void OfferPurpose(Control control,Live window){
        control.PreviewMouseRightButtonUp+=(o,e)=>{e.Handled=true;Purpose(window);};
        control.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Apps||e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift){
                e.Handled=true;Purpose(window);
            }
        };
    }
    void ReturnSelection(){
        var initial=choices??plan.Keys;
        returnToSelection=false;Selection(initial);
    }
    void Purpose(Live window){
        returnToSelection=page==2;
        Page(3);
        var hint=WindowUse.Resolve(s,window);
        var current=s.Data.Active.Find(window.Key);
        var d=s.Monitors.FirstOrDefault(x=>x.Id==window.Device)??screen;
        bool sized=window.Resize&&!window.Minimized&&!window.Maximized&&!window.Top&&current?.Pin!=true&&
            !s.Data.Zooms.Any(z=>z.Before.Key==window.Key)&&d.Work.Contains(window.Rect);
        bool calibrated=current?.Size.Calibrated==true;
        Describe(LocalWindows.Name(window.Exe)+" · 用途和大小",window.Title);
        var summary=new StackPanel{Margin=new Thickness(12,10,12,10)};
        var role=Text((hint.Override?"已指定":"自动识别")+" · "+hint.Label,14,"Ink",true);
        summary.Children.Add(role);
        var tips=hint.Learned?"优先沿用手调的 "+hint.Width+" × "+hint.Height:
            hint.Id=="mux"?"只留顶部卡片，操作时保持这个大小":
            hint.Id=="qsim"?"优先排在主位，点进网页时放大至工作区":
            hint.Id=="terminal"?"优先给命令和日志留足行宽":
            hint.Id=="edit"||hint.Id=="assistant"?"为编辑区和输入框留出更多高度":
            "参考尺寸 "+hint.Width+" × "+hint.Height+"，按可用空间调整";
        var tip=Text(tips,12,"Muted");tip.Margin=new Thickness(0,4,0,0);summary.Children.Add(tip);
        body.Children.Add(new Border{Background=Ink("Card"),Child=summary,CornerRadius=new CornerRadius(7),Margin=new Thickness(2,4,2,3)});
        void Save(string kind,bool remember=false){
            try{
                var participants=new HashSet<string>(plan.Keys);
                var manual=plan.Result?.Items.Where(i=>i.Weight==8&&i.RankChosen).Select(i=>i.Key).ToList();
                s.Scan();
                var w=s.Get(window.Key);
                if(!s.CorrectSpace||w==null||!Native.Same(w)||WindowUse.Context(w)!=hint.Signature){
                    Reload(target?.Key,participants);
                    Message("当前页面已变，已重新识别。");return;
                }
                var old=s.Data.Page.Sizes.ToList();
                if(remember){
                    if(w.Rect.Diff(window.Rect)>3||!WindowUse.Learn(s,w)){
                        Message("尺寸已变化，请先调到合适大小再记住。");return;
                    }
                }else WindowUse.Set(s,w,kind);
                try{s.Store.Save();}catch{s.Data.Page.Sizes=old;throw;}
                Reload(target?.Key,participants);
                if(manual!=null&&plan.Error==null)
                    foreach(var key in manual)if(plan.Result.Find(key)?.Weight!=8)plan.Choose(key);
                if(returnToSelection)ReturnSelection();else Home();
                Message(remember?"已记住当前大小。":kind==null?"已恢复自动识别和推荐大小。":"已按「"+WindowUse.For(kind).Label+"」更新。");
                if(!test)Win.Focus();
            }catch(Exception ex){s.Store.Log("保存窗口用途 "+ex.Message);Message("保存失败，请重试。");}
        }
        string size=sized?d.Dip(window.Rect.W)+" × "+d.Dip(window.Rect.H):"当前不可用";
        var learn=Row("rememberSize","\uE73E","记住当前大小",size,()=>Save(null,true));
        learn.IsEnabled=sized&&!calibrated;
        body.Children.Add(learn);
        body.Children.Add(Caption("选择用途后立即保存，随时可以恢复自动识别。",true));
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        foreach(var id in WindowUse.Choices){
            string caption=id=="edit"?"VS Code · 编辑":id=="terminal"?"Xshell · 终端":WindowUse.For(id).Label;
            var choose=Small("use-"+id,caption,()=>Save(id));
            bool chosen=hint.Id==id;
            choose.Margin=new Thickness(2,2,2,2);
            choose.Background=Ink(chosen?"Pale":"Card");
            choose.Foreground=Ink(chosen?"Accent":"Ink");
            if(chosen)choose.BorderBrush=Ink("Accent");
            grid.Children.Add(choose);
        }
        body.Children.Add(grid);
        if(calibrated)body.Children.Add(Caption("该窗口已校准，具体尺寸以精细布局为准。",true));
        Actions(Small("autoUse","恢复自动识别",()=>Save(null)),Small("backUse","返回",Back,true));
        Position();
    }
}
}
