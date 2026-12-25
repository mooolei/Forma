using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using static Forma.Visuals;
namespace Forma {
internal sealed partial class Board {
    void Alert(string message)=>MessageBox.Show(Win,message,"Forma · 随形",MessageBoxButton.OK,MessageBoxImage.Information);
    bool Ask(string message)=>MessageBox.Show(Win,message,"Forma · 随形",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    static MenuItem Entry(string text,Action action,bool enabled=true){
        var item=new MenuItem{Header=text.Replace("_","__"),IsEnabled=enabled,Padding=new Thickness(10,6,12,6)};
        item.Click+=(o,e)=>action();return item;
    }
    void Menu(FrameworkElement target,IEnumerable<MenuItem> entries,bool atCursor=false){
        var menu=new ContextMenu{FontFamily=Win.FontFamily,FontSize=13,MinWidth=188,MaxHeight=620,
            PlacementTarget=target,Placement=atCursor?PlacementMode.MousePoint:PlacementMode.Bottom};
        foreach(var it in entries)menu.Items.Add((object)it??new Separator());
        menu.IsOpen=true;
    }
    void ItemMenu(FrameworkElement target,bool mouse=false){
        var i=Current;if(i==null)return;
        var items=new List<MenuItem>{
            Entry(i.Pin?"解除位置固定":"钉住位置和大小",()=>Toggle("pin")),
            Entry(i.Must?"允许进入待切换":"始终可见",()=>Toggle("must")),
            Entry(i.LockScreen?"允许跨屏整理":"固定在此屏",()=>Toggle("screen")),
            Entry(i.Waiting?"尝试放回屏幕":"移至待切换",()=>Change(()=>{
                if(!i.Waiting){i.Waiting=true;EdgeFill.Preview(Draft,Draft.Screen(i.Device));return null;}
                var d=Draft.Screen(i.Device);if(Packing.FitSingle(Draft,i,d))return null;
                bool required=i.Must;i.Must=true;string issue=Packing.Arrange(Draft,d);i.Must=required;return issue;
            },"已调整待切换名单，应用前会核对。"),!i.Required||i.Waiting),null
        };
        foreach(var d in Draft.Screens.Where(d=>d.Id!=i.Device))items.Add(Entry("移到"+d.Caption,()=>MoveTo(d),!i.Pin&&!i.LockScreen));
        var swapList=new MenuItem{Header="交换指定窗口",Padding=new Thickness(10,6,12,6)};
        foreach(var j in Draft.Items.Where(j=>j!=i&&!j.Pin&&!(i.Waiting&&j.Waiting))){
            string title=Title(j,session.Get(j.Key));
            swapList.Items.Add(Entry(Draft.Screen(j.Device).Label+" · "+(j.Waiting?"待切换":Roles.Text(j.Weight))+"   "+(title.Length>36?title.Substring(0,35)+"…":title),()=>Swap(j)));
        }
        swapList.IsEnabled=swapList.Items.Count!=0&&!i.Pin;items.Add(swapList);
        items.Add(Entry(session.Data.Zooms.Any(z=>z.Before.Key==i.Key&&z.Hold)?"收回监看窗口":"放大并保持监看",()=>Zoom(true),!i.Pin&&!i.Waiting&&i.Resizable));
        items.Add(Entry((i.NoFocus?"允许此窗口智能聚焦":"此窗口不自动放大")+(session.Data.Active.Find(i.Key)==null?"":"  ·  立即"),()=>ToggleAuto(i)));
        items.Add(Entry("智能聚焦与动画…",ShowFocus));
        items.Add(Entry("校准尺寸、别名与应用规则",Tune));
        items.Add(Entry("不管理这个窗口",()=>Participate(i.Key,false)));
        Menu(target,items,mouse);
    }
    void ToggleAuto(Item i){
        var active=session.Data.Active.Find(i.Key);
        if(active==null){
            Change(()=>{i.NoFocus=!i.NoFocus;return null;},"已更改此窗口的聚焦设置，加入布局后生效。");
            return;
        }
        active.NoFocus=i.NoFocus=!i.NoFocus;
        foreach(var draft in undo){
            var it=draft.Find(i.Key);
            if(it!=null)it.NoFocus=i.NoFocus;
        }
        session.Controller.ApplySettings();
        Hint(i.NoFocus?"此窗口不再自动放大，其他窗口不受影响。":
            session.Data.Page.SkipFocus.Contains(i.Exe)?"已允许此窗口聚焦。还需从「智能聚焦」中启用此应用。":"已恢复此窗口的自动聚焦许可。");
        RenderEditor();RenderStatus();
    }
    void CheckMenu(){
        var subset=Filtered().Where(l=>!l.Busy).ToList();
        Menu(Btn("CheckMenu"),new[]{
            Entry("勾选筛选结果  ("+subset.Count+")",()=>Change(()=>{foreach(var w in subset)session.Add(Draft,w);return Packing.ArrangeAll(Draft);},"已勾选当前筛选结果。",true)),
            Entry("取消勾选筛选结果",()=>Change(()=>{Draft.Items.RemoveAll(i=>subset.Any(w=>w.Key==i.Key));EdgeFill.Preview(Draft);return null;},"已取消选中，未移动真实窗口。")),
            Entry("将结果中已勾选的窗口设为后台",()=>Change(()=>{
                foreach(var i in Draft.Items.Where(i=>subset.Any(w=>w.Key==i.Key)))i.Weight=1;
                return Packing.ArrangeAll(Draft);
            },"已批量设为后台。")),null,
            Entry("清空选择",()=>Change(()=>{Draft.Items.Clear();tab=0;return null;},"已清空窗口选择。")),
            Entry("清除全部留白",()=>Change(()=>{Draft.Blanks.Clear();EdgeFill.Preview(Draft);return null;},"已释放全部预留区。"),Draft.Blanks.Count>0)
        });
    }
    void SceneMenu(){
        var list=new List<MenuItem>{Entry("开发双屏",()=>Preset(true)),Entry("全部普通窗口",()=>Preset(false)),
            Entry("预览上次应用的布局",()=>PreviewScene(session.Data.Active,"上次应用"),session.Data.Active.Items.Count>0),Entry("读取实际窗口位置",Reset),null};
        foreach(var pair in session.Data.Scenes){
            var root=new MenuItem{Header=pair.Key.Replace("_","__"),Padding=new Thickness(10,6,12,6)};
            root.Items.Add(Entry("预览场景",()=>PreviewScene(pair.Value,pair.Key)));
            root.Items.Add(Entry("用预览覆盖",()=>{if(Ask("覆盖场景「"+pair.Key+"」？"))StoreScene(pair.Key);}));
            root.Items.Add(Entry("删除此场景",()=>{if(Ask("从本机删除场景「"+pair.Key+"」？")){session.Data.Scenes.Remove(pair.Key);session.Store.Save();if(scene==pair.Key)scene="";RenderStatus();}}));
            list.Add(root);
        }
        if(session.Data.Scenes.Count==0)list.Add(Entry("还没有已保存的场景",()=>{},false));
        list.Add(Entry("保存当前预览…",SaveScene));Menu(Btn("Scenes"),list);
    }
    void StoreScene(string name){
        string error=Packing.Check(Draft);
        if(error!=null){Alert(error);return;}
        session.Data.Scenes[name]=Draft.Copy();session.Store.Save();scene=name;
        Hint("已保存「"+name+"」的预览。不会自动移动窗口。");RenderStatus();
    }
    void SaveScene(){
        var dlg=new Sheet(Win,"保存场景",436);
        dlg.Line("保存当前窗口角色、位置、尺寸、固定规则和留白。下次从「切换场景」预览。");
        var name=dlg.Field("场景名称",scene.Length>0?scene:"开发");
        if(!dlg.Show("保存",()=>name.Text.Trim().Length==0||name.Text.Trim().Length>32?"请输入 1 到 32 字的场景名称。":null))return;
        string key=name.Text.Trim();if(session.Data.Scenes.ContainsKey(key)&&!Ask("已有同名场景。覆盖「"+key+"」？"))return;
        StoreScene(key);
    }
    public void PreviewScene(Layout sceneLayout,string name){
        if(!Open)OpenPanel();
        session.Scan();int missing;
        var candidate=session.Scene(sceneLayout,Resolve,out missing);
        var issue=Packing.Check(candidate);
        if(issue!=null)issue=Packing.ArrangeAll(candidate);
        Push(Draft.Copy());Draft=candidate;Selected=Draft.Items.FirstOrDefault()?.Key;scene=name;drawing=false;blank=null;tab=0;UI<TextBox>("Search").Clear();
        Hint(issue??("预览「"+name+"」"+(missing>0?"，跳过 "+missing+" 个未找到或未绑定的窗口。":"。确认后点击应用。")),issue!=null);Render();
    }
    Live Resolve(Item i,List<Live> choices){
        var dlg=new Sheet(Win,"重新绑定窗口",590);
        dlg.Line("请为「"+i.Name+"」选择对应的 "+i.Exe+" 窗口。位置与上次一致时可参考屏幕和方位。");
        var cb=new ComboBox{MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,Margin=new Thickness(0,10,0,0)};
        foreach(var l in choices)cb.Items.Add(Place(null,l)+"  ·  "+l.Title);
        cb.SelectedIndex=0;dlg.Body.Children.Add(cb);
        return dlg.Show("绑定",null,"跳过")?choices[cb.SelectedIndex]:null;
    }
    void RecoverMenu(){
        var s=session.Data;
        var list=new List<MenuItem>();
        if(s.Zooms.Count>0){
            list.Add(Entry("收回全部临时放大",()=>{var err=session.UnzoomAll();Hint(err??"已收回。",err!=null);Render();}));
            foreach(var z in s.Zooms)list.Add(Entry((z.Hold?"解除置顶 · ":"保持监看 · ")+(session.Get(z.Before.Key)?.Exe??"已关闭"),()=>{var msg=session.Hold(z,!z.Hold);if(msg!=null)Alert(msg);Render();}));
            list.Add(null);
        }
        if(s.Pending!=null){
            list.Add(Entry("重试中断前的恢复",()=>Recover(s.Pending,false)));
            list.Add(Entry("放弃中断恢复",()=>{if(Ask("放弃这份中断快照，保留当前实际状态？")){s.Pending=null;session.Store.Save();Reset();}}));
            list.Add(null);
        }
        list.Add(Entry("恢复到首次整理前",()=>Recover(s.Original,false),s.Original!=null));
        list.Add(Entry("按当前显示器恢复上次布局预览",()=>PreviewScene(s.Monitors[Layout.Topology(session.Monitors)],"显示器重连"),s.Monitors.ContainsKey(Layout.Topology(session.Monitors))));
        if(s.History.Count>0){
            list.Add(null);int n=0;
            foreach(var snap in s.History.AsEnumerable().Reverse())list.Add(Entry("前 "+(++n)+" 次 · "+snap.Note+"前  ("+snap.Locations.Count+" 窗)",()=>Recover(snap,false)));
        }
        Menu(Btn("Recovery"),list);
    }
    void Tune(){
        var i=Current;if(i==null)return;
        var d=Draft.Screen(i.Device);var live=session.Get(i.Key);
        var dialog=new Sheet(Win,"校准与命名",540);
        dialog.Line(i.Exe+"  ·  "+d.Caption+"  ·  "+Math.Round(d.Dpi*100.0/96)+"% 缩放");
        var alias=dialog.Field("窗口别名（可选）",i.Alias);
        var pattern=dialog.Field("重开后用标题中的固定字样匹配（可选）",i.Pattern);
        dialog.Line("尺寸按 100% 缩放记录。也可先在桌面把真实窗口拉到合适大小，再用下方按钮读取。");
        TextBox[] values=new TextBox[4];
        for(int row=0;row<2;row++){
            int a=row*2;
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,9,0,0)};
            bar.Children.Add(new TextBlock{Text=(row==0?"最小":"舒适上限"),Width=77,VerticalAlignment=VerticalAlignment.Center});
            foreach(int j in new[]{a,a+1}){
                var t=new TextBox{Text=new[]{i.Size.MinW,i.Size.MinH,i.Size.MaxW,i.Size.MaxH}[j].ToString(),Width=74,Padding=new Thickness(7,5,7,5),VerticalContentAlignment=VerticalAlignment.Center};
                values[j]=t;bar.Children.Add(t);
                bar.Children.Add(new TextBlock{Text=j==a?" × ":"  ",VerticalAlignment=VerticalAlignment.Center});
            }
            var record=dialog.Small(row==0?"记为最小":"记为舒适");
            record.Click+=(o,e)=>{
                if(!Native.Same(live)||Native.IsIconic(live.Handle)){dialog.Error.Text="请先恢复真实窗口。";return;}
                var bounds=Native.Read(live.Handle);var screen=session.Monitors.FirstOrDefault(m=>m.Work.Contains(new Box(bounds.Cx,bounds.Cy,1,1)))??d;
                values[a].Text=screen.Dip(bounds.W).ToString();values[a+1].Text=screen.Dip(bounds.H).ToString();
                dialog.Error.Text="已读取 "+bounds;
            };
            bar.Children.Add(record);dialog.Body.Children.Add(bar);
        }
        var wide=dialog.Check("偏好宽横窗口，适合长日志",i.Size.Wide);
        var profile=dialog.Check("另存为 "+i.Exe+" 的默认尺寸与档位",false);
        var auto=dialog.Check("此应用新窗口自动加入（只试空位，不移动已有窗口）",session.Data.Profiles.TryGetValue(i.Exe,out var pf)&&pf.Auto);
        dialog.Line("别名、尺寸和当前窗口规则点「应用布局」后生效。应用默认值和自动加入选项在确认本页时保存。");
        int[] a1=new int[4];
        if(!dialog.Show("确认",()=>{
            for(int j=0;j<4;j++)if(!int.TryParse(values[j].Text,out a1[j])||a1[j]<(j%2==0?160:100)||a1[j]>16384)return "请输入有效的宽和高。";
            if(a1[2]<a1[0]||a1[3]<a1[1])return "舒适上限不能小于最小尺寸。";
            return null;
        }))return;
        Change(()=>{
            i.Size=new Profile{Calibrated=true,MinW=a1[0],MinH=a1[1],MaxW=a1[2],MaxH=a1[3],Weight=i.Weight,Wide=wide.IsChecked==true,Auto=auto.IsChecked==true};
            i.Alias=alias.Text.Trim();i.Pattern=pattern.Text.Trim();
            if(profile.IsChecked==true)session.Data.Profiles[i.Exe]=i.Size.Copy();
            else if((pf?.Auto??false)!=(auto.IsChecked==true)){
                var def=session.Defaults(live);def.Auto=auto.IsChecked==true;session.Data.Profiles[i.Exe]=def;
            }
            session.Store.Save();
            return i.Pin?null:Packing.Arrange(Draft,d);
        },"校准已写入预览。",true);
    }
    void Settings(){
        var dlg=new Sheet(Win,"设置与快捷键",490);
        var spaceName=dlg.Field("当前桌面的备注（只在随形中显示）",session.Data.Page.Name);
        dlg.Line("窗口、场景与撤销记录按桌面分开。快捷键通用，按新组合改键，退格可禁用。");
        string[] keys=session.Data.Hotkeys.ToArray();var labels=new[]{"快捷面板","临时放大 / 收回","与主位交换","保持监看 / 收回"};
        var editor=new List<TextBox>();
        for(int i=0;i<keys.Length;i++){
            int k=i;var box=dlg.Field(labels[k],keys[k]);box.IsReadOnly=true;editor.Add(box);
            box.PreviewKeyDown+=(o,e)=>{
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(key==Key.Tab||key==Key.Escape)return;
                e.Handled=true;var m=Keyboard.Modifiers;
                if(key==Key.Back||key==Key.Delete){box.Text=keys[k]="";return;}
                if((m&(ModifierKeys.Alt|ModifierKeys.Control))==0||key>=Key.LeftShift&&key<=Key.RightAlt||key==Key.F12||key==Key.LWin||key==Key.RWin||m.HasFlag(ModifierKeys.Windows))return;
                keys[k]=(m.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+(m.HasFlag(ModifierKeys.Alt)?"Alt+":"")+(m.HasFlag(ModifierKeys.Shift)?"Shift+":"")+(key==Key.Return?"Enter":key.ToString());
                box.Text=keys[k];
            };
        }
        var reset=dlg.Small("恢复默认快捷键");reset.HorizontalAlignment=HorizontalAlignment.Left;reset.Margin=new Thickness(0,10,0,0);
        reset.Click+=(o,e)=>{keys=new Data().Hotkeys;for(int k=0;k<keys.Length;k++)editor[k].Text=keys[k];};dlg.Body.Children.Add(reset);
        var gap=dlg.Field("窗口间距（0 至 80）",Draft.Gap.ToString());var margin=dlg.Field("外边距（0 至 120）",Draft.Margin.ToString());
        var follow=dlg.Check("窗口最小化或关闭时相邻窗口补位，回来时还原",session.Data.Smart.Reflow);
        var fill=dlg.Check("关闭自动补位后，允许用待切换窗口填补关闭的空位",session.Data.AutoFill);
        fill.IsEnabled=follow.IsChecked!=true;
        follow.Checked+=(o,e)=>fill.IsEnabled=false;follow.Unchecked+=(o,e)=>fill.IsEnabled=true;
        dlg.Line("快捷键、补位立即保存。间距影响当前预览，应用布局后保存。放大的方式和速度可在「智能聚焦」调整。");
        int g=0,m1=0;
        if(!dlg.Show("保存设置",()=>{
            var enabled=keys.Where(v=>v!="").ToList();
            if(enabled.Distinct().Count()!=enabled.Count)return "不能使用重复的组合键。";
            if(!int.TryParse(gap.Text,out g)||!int.TryParse(margin.Text,out m1)||g<0||g>80||m1<0||m1>120)return "请检查间距范围。";
            return null;
        }))return;
        session.Data.Page.Name=spaceName.Text.Trim();
        Win.Title="Forma · 随形  ·  "+(session.Data.Page.Name.Length>0?session.Data.Page.Name:"当前虚拟桌面")+"   |   3.3";
        session.Data.Hotkeys=keys;session.Data.Smart.Reflow=follow.IsChecked==true;session.Data.AutoFill=fill.IsChecked==true;session.Store.Save();keysChanged();
        if(g!=Draft.Gap||m1!=Draft.Margin)Change(()=>{Draft.Gap=g;Draft.Margin=m1;return Packing.ArrangeAll(Draft);},"已预览新间距。");
        else{Hint("设置已保存。");RenderStatus();}
    }
    void Instructions(){
        var d=new Sheet(Win,"Forma · 随形 3.3",540);
        d.Line("按 Ctrl + Alt + Space 打开快捷面板，点预览中的窗口选择主力，按 Enter 分屏。窗口保持在当前 Windows 桌面。");
        d.Line("快捷面板右键窗口可选择用途、记住当前大小，或恢复自动识别。手调边框后会优先沿用新尺寸。");
        d.Line("QSim 网页优先主位，点击后平滑展开到工作区。Muxboard 只保留顶部卡片。编辑器多留高度，终端优先保留行宽。");
        d.Line("最小化或关闭已分屏的窗口，相邻窗口会临时补位。恢复或重新打开时，能唯一识别的窗口会回到原来的位置。快捷面板的设置里可单独关闭。");
        d.Line("以下是精细布局的操作。");
        d.Line("1　左侧选择参与窗口。鼠标停留半秒看实时缩略图。点「开发双屏」按编辑器、对话、监控和笔记试排。");
        d.Line("2　点选预览，按 1 / 2 / 3 / 4 设置后台、参考、常用、主力。主位交换只移动两个兼容窗口。");
        d.Line("3　可拖动移位，拖右下角缩放，按住 Shift 一起推相邻边。框选留白后拖出矩形，右键可删除。");
        d.Line("4　「钉住位置」固定预览中的矩形。「始终可见」防止被排到待切换。「更多」可移动到别的显示器。");
        d.Line("5　确认名单后应用。取消或关闭只回托盘。临时放大直接控制真实窗口，托盘中可保持置顶或收回。");
        d.Line("6　Ctrl + Z 先撤销预览，再回退实际布局。恢复菜单保留最近 20 次快照和首次整理前的状态。");
        d.Line("智能聚焦　在小窗里连续输入或滚动即可展开。停手阅读时保持，切走后自动收回。快捷键手动收回后，本次停留不再触发。");
        d.Line("保持监看　放大并置顶，切换窗口也能看。再次按监看键收回。托盘右键可暂停自动功能，或收回指定窗口。");
        d.Line("当前全局快捷键\n"+string.Join("\n",session.Data.Hotkeys.Select((k,i)=>new[]{"快调面板   ","临时放大   ","与主位交换   ","保持监看   "}[i]+(k==""?"已禁用":k))));
        d.Line("如果快捷键冲突可改键。管理员窗口、未响应窗口和部分特殊应用可能无法定位，请取消勾选。");
        d.Show("知道了",null,null);
    }
}
internal class Sheet {
    readonly Window window;
    readonly StackPanel stack;
    public StackPanel Body {get;}=new StackPanel();
    public Button Secondary {get;set;}
    public TextBlock Error {get;}=new TextBlock{Foreground=Color("#9E4713"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
    public Sheet(Window owner,string title,int width,ResourceDictionary resources=null){
        stack=new StackPanel{Margin=new Thickness(24,18,24,18)};
        var scroll=new ScrollViewer{Background=Color("#FFFFFF"),Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        window=new Window{Owner=owner,Title=title,Width=width,ShowInTaskbar=false,MaxHeight=resources==null?Math.Max(510,Math.Min(860,owner.ActualHeight)):Math.Max(450,Math.Min(815,SystemParameters.WorkArea.Height-48)),Content=scroll,Background=Color("#FFFFFF"),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,FontFamily=owner.FontFamily,FontSize=13,Foreground=Color("#243B58")};
        window.Resources=resources??owner.Resources;
        window.SourceInitialized+=(o,e)=>{if(owner.Opacity<.1)window.Opacity=owner.Opacity;};
        stack.Children.Add(Text(title,19,"#1C3658",true));stack.Children.Add(Body);stack.Children.Add(Error);
    }
    public void Line(string s){
        var label=Text(s.Replace("\\n","\n"),13,"#526880");label.TextWrapping=TextWrapping.Wrap;label.LineHeight=22;label.Margin=new Thickness(0,10,0,0);Body.Children.Add(label);
    }
    public TextBox Field(string title,string value){
        var label=Text(title,12,"#526880");label.Margin=new Thickness(0,11,0,4);Body.Children.Add(label);
        var field=new TextBox{Text=value,Padding=new Thickness(8,6,8,6),BorderBrush=Color("#C4D2E3"),MaxLength=160};Body.Children.Add(field);return field;
    }
    public CheckBox Check(string caption,bool yes){
        var b=new CheckBox{Content=caption,IsChecked=yes,Margin=new Thickness(0,12,0,0),VerticalContentAlignment=VerticalAlignment.Center};Body.Children.Add(b);return b;
    }
    public Button Small(string label)=>new Button{Content=label,Padding=new Thickness(10,4,10,4)};
    public bool Show(string ok,Func<string> validation=null,string cancel="取消"){
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        if(cancel!=null){
            var back=Small(cancel);back.IsCancel=true;back.Margin=new Thickness(0,0,8,0);
            back.Click+=(o,e)=>window.DialogResult=false;bar.Children.Add(back);
        }
        var apply=Small(ok);apply.IsDefault=true;apply.Style=(Style)window.Resources["Blue"];
        apply.Click+=(o,e)=>{var issue=validation?.Invoke();if(issue==null)window.DialogResult=true;else Error.Text=issue;};
        bar.Children.Add(apply);
        if(Secondary==null)stack.Children.Add(bar);
        else{
            var footer=new Grid();
            Secondary.HorizontalAlignment=HorizontalAlignment.Left;
            Secondary.Margin=new Thickness(0,12,0,0);
            footer.Children.Add(Secondary);footer.Children.Add(bar);
            stack.Children.Add(footer);
        }
        return window.ShowDialog()==true;
    }
}
}
