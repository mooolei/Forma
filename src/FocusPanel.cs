using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Forma.Visuals;
namespace Forma {
internal sealed partial class Board {
    public void ShowFocus()=>FocusSheet(Win);
    public void FocusSheet(Window owner){
        var d=new Sheet(owner,"智能聚焦与动画",556,owner==Win?null:Win.Resources);
        var data=session.Data;
        var opt=data.Focus.Copy();
        var on=d.Check("自动放大正在使用的小窗和分析页",opt.Enabled);
        on.FontWeight=FontWeights.SemiBold;on.FontSize=14;
        d.Line("小窗里连续输入或滚动会展开，切走后收回。QSim 网页单击即可展开到工作区，Muxboard 保持卡片高度。");
        var hero=new Grid{Margin=new Thickness(0,14,0,3)};
        hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(242)});
        hero.ColumnDefinitions.Add(new ColumnDefinition());
        var screen=new Canvas{Width=226,Height=126,Background=Color("#E4EDF9"),ClipToBounds=true};
        var surround=new Border{Child=screen,CornerRadius=new CornerRadius(9),Padding=new Thickness(6),Background=Color("#E4EDF9"),HorizontalAlignment=HorizontalAlignment.Left};
        hero.Children.Add(surround);
        Border Tile(double x,double y,double w,double h,string bg,string name,string fg){
            var tile=new Border{Background=Color(bg),CornerRadius=new CornerRadius(5),Width=w,Height=h,ClipToBounds=true};
            Canvas.SetLeft(tile,x);Canvas.SetTop(tile,y);
            var label=Text(name,11,fg,true);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            tile.Child=label;screen.Children.Add(tile);
            return tile;
        }
        Tile(1,1,79,71,"#FFFFFF","监控","#4E6481");
        Tile(84,1,141,71,"#FFFFFF","主窗口","#4E6481");
        Tile(1,76,110,49,"#FFFFFF","参考","#4E6481");
        var selected=Tile(115,76,110,49,"#195BC5","输入中","#FFFFFF");
        var stack=new StackPanel{Margin=new Thickness(16,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        var stage=Text("右下角的小窗",14,"#183A67",true);
        var hint=Text("其他窗口留在原位",12,"#526880");
        hint.Margin=new Thickness(0,5,0,11);
        var play=d.Small("预览展开与收回");
        play.HorizontalAlignment=HorizontalAlignment.Left;
        stack.Children.Add(stage);stack.Children.Add(hint);stack.Children.Add(play);
        Grid.SetColumn(stack,1);hero.Children.Add(stack);
        d.Body.Children.Add(hero);
        var animate=d.Check("平滑展开与收回",opt.Animate);
        if(!Native.MotionAllowed())d.Line("Windows 已关闭动画效果。实际窗口将直接到位。");
        Slider Option(Panel parent,string label,int value,int min,int max,int step,Func<int,string> show){
            var row=new Grid{Margin=new Thickness(0,10,0,0),MinHeight=27};
            foreach(int width in new[]{126,0,83})row.ColumnDefinitions.Add(new ColumnDefinition{Width=width>0?new GridLength(width):new GridLength(1,GridUnitType.Star)});
            var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,
                SmallChange=step,LargeChange=step*3,VerticalAlignment=VerticalAlignment.Center,IsMoveToPointEnabled=true};
            System.Windows.Automation.AutomationProperties.SetName(slider,label);
            var amount=Text(show(value),13,"#165ABC",true);
            amount.HorizontalAlignment=HorizontalAlignment.Right;
            slider.ValueChanged+=(o,e)=>amount.Text=show((int)slider.Value);
            row.Children.Add(Text(label,13,"#304D6F"));
            Grid.SetColumn(slider,1);row.Children.Add(slider);Grid.SetColumn(amount,2);row.Children.Add(amount);
            parent.Children.Add(row);
            return slider;
        }
        Func<int,string> ms=v=>v+" ms";
        var duration=Option(d.Body,"动画时长",opt.Duration,160,650,10,ms);
        var target=Option(d.Body,"展开幅度",opt.Size,50,80,1,v=>v+"%");
        target.ToolTip="横屏以可用宽度为基准，竖屏优先增加高度。不会缩小已有宽度和高度。";
        var wait=Option(d.Body,"切走后等待",opt.Delay,350,5000,50,v=>(v*.001).ToString("0.##")+" 秒");
        var click=d.Check("单击普通小窗后稍作停留也放大",opt.ClickToFocus);
        var watch=new Stopwatch();
        EventHandler render=null;
        void Paint(double fraction){
            double size=target.Value/100;
            double w=110+(226*size-110)*fraction;
            double h=49+(126*(size+.035)-49)*fraction;
            selected.Width=w;selected.Height=h;
            Canvas.SetLeft(selected,225-w);Canvas.SetTop(selected,125-h);
        }
        void StopPreview(){
            CompositionTarget.Rendering-=render;watch.Reset();
            Paint(0);stage.Text="右下角的小窗";play.Content="预览展开与收回";
        }
        render=(o,e)=>{
            double at=watch.Elapsed.TotalMilliseconds;
            double ms1=animate.IsChecked==true?duration.Value:0;
            double pause=760;
            if(at<ms1){Paint(FocusGeometry.Blend(at/ms1));stage.Text="在小窗里输入";}
            else if(at<ms1+pause){Paint(1);stage.Text="停下来读输出";}
            else if(at<ms1*2+pause){Paint(1-FocusGeometry.Blend((at-ms1-pause)/ms1));stage.Text="切走后收回";}
            else StopPreview();
        };
        void Preview(){
            StopPreview();watch.Restart();play.Content="重新预览";
            CompositionTarget.Rendering+=render;
        }
        play.Click+=(o,e)=>Preview();
        duration.IsEnabled=animate.IsChecked==true;
        animate.Click+=(o,e)=>{duration.IsEnabled=animate.IsChecked==true;Preview();};
        foreach(var bar in new[]{target,duration}){
            bar.PreviewMouseLeftButtonUp+=(o,e)=>Preview();
            bar.PreviewKeyUp+=(o,e)=>Preview();
        }
        StackPanel Details(string text){
            var content=new StackPanel{Margin=new Thickness(4,2,4,6)};
            var exp=new Expander{Header=text,Margin=new Thickness(0,13,0,0),Content=content,
                Foreground=Color("#28496C"),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            d.Body.Children.Add(exp);return content;
        }
        var advanced=Details("触发灵敏度与慢窗口");
        var edit=Option(advanced,"两次输入间隔",opt.EditWindow,300,1450,10,ms);
        var scroll=Option(advanced,"连续滚动间隔",opt.ScrollWindow,250,1300,10,ms);
        var still=Option(advanced,"单击后等待",opt.ClickDelay,180,950,10,ms);
        still.IsEnabled=click.IsChecked==true;
        click.Click+=(o,e)=>still.IsEnabled=click.IsChecked==true;
        var desc=Text("输入两次或滚动三次，间隔越长越容易触发。",12,"#526880");
        desc.Margin=new Thickness(0,6,0,0);advanced.Children.Add(desc);
        var outline=new CheckBox{Content="始终用轮廓过渡，结束时只调整一次真实窗口",IsChecked=opt.OutlineOnly,
            Margin=new Thickness(0,12,0,0),ToolTip="默认实时调整大小。发现窗口响应较慢时，后续改用轻量轮廓动画。"};
        advanced.Children.Add(outline);
        var skip=data.Page.SkipFocus;
        var apps=Details("此桌面允许自动放大的应用");
        var buttons=new Dictionary<string,CheckBox>(StringComparer.OrdinalIgnoreCase);
        foreach(string exe in data.Active.Items.Concat(Draft?.Items??new List<Item>()).Select(i=>i.Exe).Concat(session.Catalog.Where(w=>LocalWindows.Familiar(w.Exe)).Select(w=>w.Exe)).Concat(skip).Where(x=>!string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n)){
            var box=new CheckBox{Content=LocalWindows.Name(exe),ToolTip=exe+".exe",IsChecked=!skip.Contains(exe,StringComparer.OrdinalIgnoreCase),Margin=new Thickness(3,7,0,2)};
            apps.Children.Add(box);buttons[exe]=box;
        }
        if(buttons.Count==0)apps.Children.Add(Text("打开需要分屏的应用后，可在这里单独设置。",12,"#526880"));
        d.Line("只判断前台窗口、活动时间和鼠标动作，不记录输入内容。可在窗口的「更多」里单独关闭自动放大。");
        var defaults=d.Small("恢复默认");
        d.Secondary=defaults;
        defaults.Click+=(o,e)=>{
            var fresh=new FocusSettings();
            on.IsChecked=fresh.Enabled;animate.IsChecked=duration.IsEnabled=fresh.Animate;
            click.IsChecked=still.IsEnabled=fresh.ClickToFocus;
            outline.IsChecked=fresh.OutlineOnly;
            target.Value=fresh.Size;duration.Value=fresh.Duration;wait.Value=fresh.Delay;
            edit.Value=fresh.EditWindow;scroll.Value=fresh.ScrollWindow;still.Value=fresh.ClickDelay;
            foreach(var box in buttons.Values)box.IsChecked=true;
            Preview();
        };
        try{if(!d.Show("保存设置"))return;}
        finally{StopPreview();}
        opt.Enabled=on.IsChecked==true;opt.Animate=animate.IsChecked==true;
        opt.ClickToFocus=click.IsChecked==true;opt.OutlineOnly=outline.IsChecked==true;
        opt.Duration=(int)duration.Value;opt.Size=(int)target.Value;opt.Delay=(int)wait.Value;
        opt.ClickDelay=(int)still.Value;opt.EditWindow=(int)edit.Value;opt.ScrollWindow=(int)scroll.Value;
        data.Page.SkipFocus=buttons.Where(p=>p.Value.IsChecked!=true).Select(p=>p.Key).ToList();
        data.Focus=opt;session.Controller.ApplySettings();
        if(owner!=Win)return;
        Hint(opt.Enabled?"智能聚焦已开启，关闭面板后在小窗里输入或滚动即可。":"已暂停自动放大，仍可使用临时放大快捷键。");
        FocusRefresh();
    }
}
}
