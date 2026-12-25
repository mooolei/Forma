using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Forma {
internal sealed partial class QuickPane {
    ImageSource SmallIcon(Live live){
        if(live==null)return null;
        if(!images.TryGetValue(live.Key,out var icon))images[live.Key]=icon=Native.SmallIcon(live.Handle);
        return icon;
    }
    string DisplayName(string key,string exe,WindowUse use,string alias){
        if(!string.IsNullOrWhiteSpace(alias))return alias;
        string name=LocalWindows.Name(exe);
        switch(use?.Id){
            case "qsim":name="QSim";break;
            case "mux":name="Muxboard";break;
            case "farm":name="任务看板";break;
            case "report":name="回测图表";break;
        }
        var siblings=plan.Basis.Items.Where(w=>w.Exe==exe&&
            (!WindowUse.Browser(exe)||w.Purpose?.Id==use?.Id)&&string.IsNullOrWhiteSpace(w.Alias))
            .OrderBy(w=>w.Device).ThenBy(w=>w.Rect.Y).ThenBy(w=>w.Rect.X).ThenBy(w=>w.Key,StringComparer.Ordinal).ToList();
        int n=siblings.FindIndex(i=>i.Key==key);
        return siblings.Count>1&&n>=0?name+" "+(n+1):name;
    }
    string AppName(Item i)=>DisplayName(i.Key,i.Exe,i.Purpose,i.Alias);
    Button Tile(Item item,double width,double height){
        var w=catalog.FirstOrDefault(x=>x.Key==item.Key);
        var name=AppName(item);
        var hero=item.Weight==8;
        var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var icon=SmallIcon(w);
        bool tight=height<40&&width>=74&&height>=19;
        if(tight)stack.Orientation=Orientation.Horizontal;
        bool showIcon=icon!=null&&width>23&&height>=21;
        if(showIcon)stack.Children.Add(new Image{Source=icon,Width=tight?14:17,Height=tight?14:17,Stretch=Stretch.Uniform});
        if(width>=40&&(tight||height>=(showIcon?39:18))){
            var label=Text(name,11,hero?"Accent":"Ink",hero);label.MaxWidth=Math.Max(20,width-(showIcon&&tight?28:9));
            label.HorizontalAlignment=HorizontalAlignment.Center;
            label.Margin=new Thickness(showIcon&&tight?5:0,showIcon&&!tight?2:0,0,0);stack.Children.Add(label);
        }
        string hint=name+" · "+item.Rect+" · "+(item.Pin?"已钉住":hero?"主力":"点选设为主力");
        if(!string.IsNullOrWhiteSpace(w?.Title))hint+="\n"+w.Title;
        if(item.Purpose!=null)hint+="\n"+item.Purpose.Description+" · 右键调整用途";
        var b=ActionButton("tile-"+item.Key,stack,hint,()=>{
            if(item.Pin){Message("此窗口已钉住，可在精细布局里取消固定。");return;}
            if(plan.Error!=null)return;
            plan.Choose(item.Key);
            if(plan.Result.Find(item.Key)?.Weight!=8){Message("现有主力已钉住，或没有足够的调整空间。");return;}
            target=w;Home();
            if(!test)Win.Focus();
        });
        if(w!=null)OfferPurpose(b,w);
        b.MinWidth=0;b.MinHeight=0;b.Padding=new Thickness(0);b.ClipToBounds=true;
        b.Width=Math.Max(1,width);b.Height=Math.Max(1,height);b.HorizontalContentAlignment=HorizontalAlignment.Center;
        b.Background=Ink(hero?"Pale":"Card");
        b.BorderBrush=hero?Ink("Accent"):Visuals.Color(dark?"#626C7A":"#B6C4D4");
        return b;
    }
    FrameworkElement Preview(){
        var layout=plan.Result??plan.Basis;
        double width=Win.Width-34;
        double maxH=layout.Screens.Count>1?194:178;
        double gap=12;
        double factor=Math.Min((width-gap*(layout.Screens.Count-1))/layout.Screens.Sum(d=>(double)d.Work.W),
            maxH/layout.Screens.Max(d=>(double)d.Work.H));
        factor=Math.Max(.005,factor);
        var surface=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,3,0,4)};
        foreach(var display in layout.Screens.OrderBy(d=>d.Work.X).ThenBy(d=>d.Work.Y)){
            var frame=display.Work;
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(surface.Children.Count>0?gap:0,0,0,0)};
            double X(int edge)=>Math.Round((edge-frame.X)*factor);
            double Y(int edge)=>Math.Round((edge-frame.Y)*factor);
            var canvas=new Canvas{Width=X(frame.R),Height=Y(frame.B),ClipToBounds=true,Background=Visuals.Color(dark?"#17191C":"#E3E9F1")};
            var wrap=new Border{Child=canvas,BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(layout.Gap==0?0:5)};
            foreach(var z in layout.Blanks.Where(z=>z.Device==display.Id)){
                var block=new Border{Width=X(z.Rect.R)-X(z.Rect.X),Height=Y(z.Rect.B)-Y(z.Rect.Y),Background=Visuals.Color(dark?"#373D46":"#CBD5E2"),CornerRadius=new CornerRadius(3)};
                Canvas.SetLeft(block,X(z.Rect.X));Canvas.SetTop(block,Y(z.Rect.Y));canvas.Children.Add(block);
            }
            if(plan.Result!=null&&plan.Error==null){
                foreach(var item in layout.On(display).Where(i=>!i.Waiting)){
                    var r=item.Rect;
                    var tile=Tile(item,X(r.R)-X(r.X),Y(r.B)-Y(r.Y));
                    if(layout.Gap==0)tile.Resources["ControlRadius"]=new CornerRadius(0);
                    Canvas.SetLeft(tile,X(r.X));Canvas.SetTop(tile,Y(r.Y));
                    canvas.Children.Add(tile);
                }
            }
            stack.Children.Add(wrap);
            var label=Text(display.Label+"  ·  "+layout.On(display).Count(i=>!i.Waiting)+" 窗",11.5,"Muted");
            label.Margin=new Thickness(0,6,0,0);label.HorizontalAlignment=HorizontalAlignment.Center;
            stack.Children.Add(label);surface.Children.Add(stack);
        }
        return surface;
    }
    void Home(){
        Page(0);
        UI<Image>("AppImage").Source=Win.Icon;
        bool ok=plan.Error==null;
        Describe("Forma · 随形",!ok?"点「选择窗口」调整参与名单":pref.Paused?"自动功能已暂停，仍可手动分屏":"左键设为主力，右键调整用途和大小");
        if(ok)body.Children.Add(Preview());
        else body.Children.Add(Caption(plan.Error,true));
        int mini=catalog.Count(w=>w.Minimized&&!plan.Keys.Contains(w.Key));
        int skipped=plan.Skipped.Count-mini;
        string detail=skipped>0?skipped+" 个未加入":mini>0?mini+" 个最小化":"已全部加入";
        var list=Row("windows","\uE8A5","选择窗口  ·  "+plan.Keys.Count+" 个",detail+"   ›",Selection);
        list.Margin=new Thickness(0,3,0,2);body.Children.Add(list);
        if(plan.Transfers>0&&ok)body.Children.Add(Caption("已为 "+plan.Transfers+" 个窗口在另一块屏幕预留位置。",true));
        var row=new Grid{Margin=new Thickness(0,3,0,4)};
        row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(109)});
        var split=Small("arrange","一键分屏",Arrange,true);split.ToolTip="按 Enter 应用预览";
        split.IsEnabled=ok;split.MinHeight=39;split.FontSize=14;split.Margin=new Thickness(0,0,8,0);
        var undo=Small("undoLayout","撤销",UndoLayout);undo.IsEnabled=s.Data.History.Count>0;
        undo.Background=Ink("Card");undo.BorderBrush=Ink("Line");undo.MinHeight=39;undo.ToolTip="撤销上次布局   Ctrl + Z";
        row.Children.Add(split);Grid.SetColumn(undo,1);row.Children.Add(undo);body.Children.Add(row);
        var fullButton=Small("layout","精细布局",()=>{Hide();full(target?.Key);});
        if(target!=null&&!target.Minimized&&!target.Maximized&&target.Resize&&s.Data.Active.Find(target.Key)?.Pin!=true){
            bool expanded=s.Data.Zooms.Any(z=>z.Before.Key==target.Key);
            bool held=expanded&&s.Data.Zooms.Any(z=>z.Before.Key==target.Key&&z.Hold);
            var zoom=Small("zoom",expanded?"收回":"临时放大",()=>Zoom(false));
            var keep=Small("hold",held?"结束监看":"保持监看",()=>Zoom(true));
            zoom.ToolTip=LocalWindows.Name(target.Exe)+"   "+s.Data.Hotkeys[1];
            keep.ToolTip=LocalWindows.Name(target.Exe)+"   "+s.Data.Hotkeys[3];
            zoom.IsEnabled=keep.IsEnabled=expanded||target.Resize&&!target.Maximized&&s.Data.Active.Find(target.Key)?.Pin!=true;
            Actions(fullButton,zoom,keep);
        }else Actions(fullButton,Small("focus","聚焦与动画",ShowFocus));
        Position();
    }
}
}
