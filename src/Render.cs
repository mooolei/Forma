using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Forma.Visuals;

namespace Forma {
internal sealed partial class Board {
    static string ShortName(Live l)=>l.Exe=="Code"?"VS Code":l.Exe=="chrome"?"Chrome":l.Exe=="ChatGPT"?(l.Title.StartsWith("Codex")?"Codex":"ChatGPT"):l.Exe;
    IEnumerable<Live> Filtered(){
        string term=UI<TextBox>("Search").Text.Trim();
        return session.Catalog.Where(l=>{
            var i=Draft.Find(l.Key);
            if(tab==1&&i==null||tab==2&&i?.Waiting!=true)return false;
            return term.Length==0||(l.Title+" "+l.Exe+" "+i?.Alias+" "+ShortName(l)).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        }).OrderBy(x=>Draft.Find(x.Key)==null?2:Draft.Find(x.Key).Waiting?1:0)
          .ThenBy(x=>Draft.Screen(Draft.Find(x.Key)?.Device??x.Device).Label)
          .ThenBy(x=>x.Minimized?1:0).ThenBy(x=>x.Rect.Cy/120).ThenBy(x=>x.Rect.Cx);
    }
    string Place(Item i,Live l){
        var d=Draft.Screen(i?.Device??l.Device);
        var b=i?.Rect??l.Rect;
        var a=d.Work;
        var vertical=b.Cy<a.Y+a.H*.39?"上":b.Cy>a.Y+a.H*.61?"下":"中";
        var horizontal=b.Cx<a.X+a.W*.39?"左":b.Cx>a.X+a.W*.61?"右":"";
        return d.Label+" · "+(i?.Waiting==true?"待切换":l.Minimized&&i==null?"已最小化":horizontal+vertical);
    }
    string Title(Item i,Live l){
        if(l==null)return i?.Name??"窗口已关闭";
        if(!string.IsNullOrWhiteSpace(i?.Alias))return i.Alias;
        if(l.Exe=="Code"&&session.Catalog.Count(x=>x.Exe=="Code"&&x.Title==l.Title)>1){
            var group=Draft.Items.Where(x=>x.Exe=="Code").ToList();
            return i==null?"VS Code · "+Place(null,l):"VS Code  "+(group.IndexOf(i)+1);
        }
        return l.Title;
    }
    void RenderList(){
        if(Draft==null)return;
        peek.Close();
        var holder=UI<StackPanel>("Rows");
        holder.Children.Clear();rows.Clear();
        Txt("Count").Text=Draft.Items.Count+" / "+session.Catalog.Count;
        int num=Draft.Items.Count(i=>i.Waiting);
        Btn("Standby").Content="待切换"+(num>0?" "+num:"");
        int k=0;
        foreach(var n in new[]{"All","Chosen","Standby"}){
            var b=Btn(n);bool active=k++==tab;
            b.Background=Color(active?"#E9F1FF":"#FFFFFF");b.Foreground=Color(active?"#1555B1":"#526B86");b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
        }
        foreach(var l in Filtered()){
            var i=Draft.Find(l.Key);bool selected=l.Key==Selected&&blank==null;
            var border=new Border{Background=Color(selected?"#EDF4FF":"#FFFFFF"),BorderBrush=Color(selected?"#8CB7F8":"#FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),
                Margin=new Thickness(0,1,0,2),Cursor=Cursors.Hand,Padding=new Thickness(7,6,6,6),Height=59};
            var g=new Grid();
            foreach(int width in new[]{25,29,0,43})g.ColumnDefinitions.Add(new ColumnDefinition{Width=width==0?new GridLength(1,GridUnitType.Star):new GridLength(width)});
            var cb=new CheckBox{IsChecked=i!=null,IsEnabled=!l.Busy||i!=null,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,ToolTip=l.Busy?"窗口忙或有弹窗":i==null?"加入布局":"不管理这个窗口",Cursor=Cursors.Hand};
            cb.Click+=(o,e)=>{e.Handled=true;Participate(l.Key,cb.IsChecked==true);};
            g.Children.Add(cb);
            var source=GetIcon(l);
            FrameworkElement icon=source==null?(FrameworkElement)new Border{Width=22,Height=22,Background=Color("#E3EBF6"),CornerRadius=new CornerRadius(6),Child=new TextBlock{Text=l.Exe.Substring(0,1).ToUpperInvariant(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=Color("#395983")}}:new Image{Source=source,Height=21,Width=21};
            icon.HorizontalAlignment=HorizontalAlignment.Left;
            Grid.SetColumn(icon,1);g.Children.Add(icon);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)};
            text.Children.Add(Text(Title(i,l),13,selected?"#123E83":"#21374F",selected));
            var detail=Text(ShortName(l)+" · "+Place(i,l),11.5,"#65788F");detail.Margin=new Thickness(0,3,0,0);text.Children.Add(detail);
            Grid.SetColumn(text,2);g.Children.Add(text);
            if(i!=null){
                var tag=Text(i.Waiting?"候选":i.Pin?"钉住":Roles.Text(i.Weight),11.5,i.Waiting?"#8F4A0B":Ink(i.Weight),true);
                tag.HorizontalAlignment=HorizontalAlignment.Center;
                var badge=new Border{Background=Color(i.Waiting?"#FFEBCF":Fill(i.Weight)),CornerRadius=new CornerRadius(5),VerticalAlignment=VerticalAlignment.Center,Child=tag,Padding=new Thickness(1,4,1,4)};
                Grid.SetColumn(badge,3);g.Children.Add(badge);
            }
            border.Child=g;
            border.MouseEnter+=(o,e)=>{if(!selected)border.Background=Color("#F4F7FC");peek.Schedule(border,l);};
            border.MouseLeave+=(o,e)=>{if(!selected)border.Background=Brushes.White;peek.Close();};
            border.MouseLeftButtonDown+=(o,e)=>{
                if(e.GetPosition(g).X<25)return;
                peek.Close();e.Handled=true;Stage.Focus();Select(l.Key);
            };
            border.MouseRightButtonUp+=(o,e)=>{e.Handled=true;peek.Close();Select(l.Key);if(i!=null)ItemMenu(rows.ContainsKey(l.Key)?rows[l.Key]:border);};
            holder.Children.Add(border);rows.Add(l.Key,border);
        }
        if(holder.Children.Count==0){
            var t=Text(tab==2?"没有待切换的窗口":"没有符合条件的窗口",13,"#6B7C92");t.HorizontalAlignment=HorizontalAlignment.Center;t.Margin=new Thickness(5,32,5,5);holder.Children.Add(t);
        }
    }
    void Render(){
        if(Draft==null)return;
        RenderList();RenderCanvas();RenderEditor();RenderStatus();
    }
    void RenderEditor(){
        var i=Current;var l=session.Get(Selected);
        bool visible=i!=null&&blank==null;
        UI<Grid>("Editor").Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        UI<StackPanel>("NoEditor").Visibility=visible?Visibility.Collapsed:Visibility.Visible;
        if(!visible){
            Txt("EmptyText").Text=blank!=null?"保留区域 · "+blank.Rect+"　方向键微调，Delete 删除":l==null?"从左侧选择要参与排版的窗口":ShortName(l)+" 尚未参与布局";
            Btn("Action").Content=blank!=null?"移除这块留白":l==null?"试排开发双屏":"加入此窗口";return;
        }
        Txt("Selected").Text=Title(i,l);Txt("Selected").ToolTip=l?.Title;
        UI<Image>("Icon").Source=GetIcon(l);
        var d=Draft.Screen(i.Device);
        Txt("Dimensions").Text=d.Caption+"   ·   "+(i.Waiting?"空间不足或已收起":i.Rect+"   ·   "+(100.0*i.Rect.Area/d.Work.Area).ToString("0.0")+"%")+(i.LockScreen?"   ·   固定本屏":"")+(i.NoFocus||session.Data.Page.SkipFocus.Contains(i.Exe)?"   ·   不自动放大":"");
        Txt("Dimensions").ToolTip="最小 "+i.Min(d)+"　目标 "+Packing.Goal(i,d)+"　应用 "+i.Exe;
        foreach(int w in Roles.All){var b=Btn("Rank"+w);Active(b,w==i.Weight,w);b.ToolTip="按 "+(Array.IndexOf(Roles.All,w)+1)+" 设为"+Roles.Text(w);}
        Btn("Pin").Content=i.Pin?"已钉住":"钉住位置";Active(Btn("Pin"),i.Pin);
        Active(Btn("Must"),i.Must);Btn("Must").Content=i.Must?"✓ 始终可见":"始终可见";
        var main=Draft.On(d).FirstOrDefault(w=>w.Weight==8&&!w.Waiting);
        var swap=Btn("Swap");
        var issue=main!=null&&main!=i?Packing.ExchangeIssue(Draft,i,main):null;
        swap.Content=main==null?"设为主力":main==i?"已在主位":"换到主位";
        swap.IsEnabled=main!=i&&!i.Pin&&issue==null;
        swap.ToolTip=issue??(i.Pin?"请先解除位置固定。":main==null?"设为本屏主力":"互换位置和角色，其余窗口不动。");
        ToolTipService.SetShowOnDisabled(swap,true);
        Btn("Zoom").Content=session.Data.Zooms.Any(z=>z.Before.Key==i.Key)?"收回":"临时放大";
        Btn("Zoom").ToolTip="立即对真实窗口放大或收回。预览的改动仍需应用。";
        Btn("Zoom").IsEnabled=l!=null&&!l.Minimized&&l.Resize;
    }
    void RenderStatus(){
        bool enabled=session.Data.Focus.Enabled;
        Btn("FocusMode").Content=enabled?"智能聚焦 · 开":"智能聚焦 · 关";
        Active(Btn("FocusMode"),enabled);
        bool hasZoom=session.Data.Zooms.Count>0;
        string error=Packing.Check(Draft);
        int visible=Draft.Items.Count(i=>!i.Waiting),pending=Draft.Items.Count-visible;
        Txt("Summary").Text=visible+" 个平铺   ·   "+pending+" 个待切换"+(Draft.Blanks.Count>0?"   ·   "+Draft.Blanks.Count+" 块留白":"");
        Txt("Tip").Text=drawing?"拖出矩形留白，Esc 取消":blank!=null?"拖动调整留白，方向键微调，Delete 移除":"拖动移位   ·   拖角缩放   ·   滚轮调权重";
        string note=error??(hasZoom?"有临时放大的窗口。打开「恢复」可收回，托盘菜单可保持监看。":status);
        Txt("Status").Text=note;Txt("Status").ToolTip=note;
        Txt("Status").Foreground=Color(error!=null||warning?"#A64D12":"#1D3D60");
        Txt("Note").Text=error!=null?status:"仅处理勾选的窗口。"+(pending>0?"收起窗口前会列出名单。":"应用前保存实际位置，可随时撤销。");
        Txt("Note").ToolTip=Txt("Note").Text;
        Active(Btn("Protect"),!Draft.Dense);Active(Btn("Dense"),Draft.Dense);
        Active(Btn("Draw"),drawing);Btn("Draw").Content=drawing?"取消框选":"框选留白";
        Btn("Undo").IsEnabled=undo.Count>0||session.Data.History.Count>0;
        Btn("Undo").Content=undo.Count>0?"↶  撤销预览":"↶  撤销布局";
        Btn("Scenes").Content=scene.Length>0?(scene.Length<=10?scene:scene.Substring(0,9)+"…")+"  ▾":"切换场景  ▾";
        Btn("Apply").IsEnabled=error==null&&!hasZoom&&session.Data.Pending==null&&(Draft.Items.Count>0||session.Data.Active.Items.Count>0||Draft.Blanks.Count>0);
        Btn("Apply").Content=pending>0?"核对并应用":"应用布局";
    }
}
}
