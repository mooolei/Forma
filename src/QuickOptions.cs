using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Forma {
internal sealed partial class QuickPane {
    void Selection()=>Selection(plan.Keys);
    void Selection(HashSet<string> initial){
        Page(2);
        choices=new HashSet<string>(initial.Where(k=>catalog.Any(w=>w.Key==k)));
        var boxes=new Dictionary<string,CheckBox>();
        var confirm=Small("confirm","预览",ConfirmSelection,true);
        void Update(){
            Describe("选择窗口",choices.Count+" 个参与 · 同一应用的窗口可分开选择");
            confirm.IsEnabled=choices.Count>=2;
            confirm.Content="预览 "+choices.Count+" 个窗口";
        }
        var all=Small("allOpen","全选未最小化",()=>{
            foreach(var w in catalog)if(boxes.TryGetValue(w.Key,out var cb)&&cb.IsEnabled)cb.IsChecked=!w.Minimized;
        });
        var none=Small("clear","清空选择",()=>{
            foreach(var b in boxes.Values)if(b.IsEnabled)b.IsChecked=false;
        });
        var strip=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=2,Margin=new Thickness(0,0,0,5)};
        strip.Children.Add(all);strip.Children.Add(none);body.Children.Add(strip);
        foreach(bool minimized in new[]{false,true}){
            var group=catalog.Where(w=>w.Minimized==minimized).ToList();
            if(group.Count==0)continue;
            var rows=new StackPanel();
            if(minimized)body.Children.Add(new Expander{Header="已最小化  ·  "+group.Count+" 个，按需展开",Content=rows,
                Foreground=Ink("Muted"),FontSize=12.5,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                IsExpanded=group.Any(w=>choices.Contains(w.Key)),Margin=new Thickness(3,12,3,5)});
            else{
                body.Children.Add(Caption("当前窗口 · 包含被遮挡的窗口"));
                body.Children.Add(rows);
            }
            foreach(var w in group){
                var blocked=QuickLayout.Protected(s,w);
                var grid=new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(32)});
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                var icon=new Image{Source=SmallIcon(w),Width=20,Height=20};grid.Children.Add(icon);
                var stack=new StackPanel{Margin=new Thickness(5,1,5,1)};
                var title=s.Data.Active.Find(w.Key)?.Alias;
                var use=plan.Basis.Find(w.Key)?.Purpose??WindowUse.Resolve(s,w);
                var name=DisplayName(w.Key,w.Exe,use,null);
                if(use.Id=="qsim"||use.Id=="mux"||use.Id=="farm"||use.Id=="report")name+=" · "+LocalWindows.Name(w.Exe);
                else if(use.Id!="general"&&use.Id!="web")name+=" · "+use.Label;
                if(use.Learned)name+=" · 已记住";
                stack.Children.Add(Text(string.IsNullOrWhiteSpace(title)?name:title+" · "+name,12.5,"Ink",true));
                stack.Children.Add(Text(w.Title,11.5,"Muted"));
                Grid.SetColumn(stack,1);grid.Children.Add(stack);
                string state=blocked??(w.Minimized?"已最小化":!w.Resize?"固定尺寸":w.Maximized?"已最大化":!w.Front?"被遮挡":s.Monitors.FirstOrDefault(d=>d.Id==w.Device)?.Label??"");
                var flag=Text(state,11,"Muted");Grid.SetColumn(flag,2);grid.Children.Add(flag);
                var box=new CheckBox{Tag=w.Key,Content=grid,IsEnabled=blocked==null,IsChecked=choices.Contains(w.Key),
                    ToolTip=blocked??(w.Title+"\n"+use.Description+" · 右键调整用途"),HorizontalContentAlignment=HorizontalAlignment.Stretch};
                if(blocked==null)OfferPurpose(box,w);
                boxes[w.Key]=box;
                box.Checked+=(o,e)=>{choices.Add(w.Key);Update();};
                box.Unchecked+=(o,e)=>{choices.Remove(w.Key);Update();};
                rows.Children.Add(new Border{Child=box,CornerRadius=new CornerRadius(5),Background=Ink("Card"),Padding=new Thickness(11,6,11,6),Margin=new Thickness(0,1,0,2)});
            }
        }
        Update();
        Actions(Small("cancel","取消",Back),confirm);Position();
    }
    void ConfirmSelection(){
        if(choices==null||choices.Count<2)return;
        var chosen=choices;choices=null;
        Reload(target?.Key,chosen);
    }
    void SwitchRow(string id,string label,bool value,Action<bool> set){
        var grid=new Grid();
        grid.Children.Add(Text(label));
        var toggle=(FrameworkElement)Switch(value,"");toggle.HorizontalAlignment=HorizontalAlignment.Right;
        grid.Children.Add(toggle);
        var button=ActionButton(id,grid,label,()=>{
            if(id=="login"){
                string issue=login.SetEnabled(!value);Settings();if(issue!=null)Message(issue);
            }else{
                set(!value);watch.Reset();s.Controller.ApplySettings();updated?.Invoke();Settings();
            }
        });
        button.MinHeight=41;button.Padding=new Thickness(9,6,9,6);
        body.Children.Add(button);
    }
    void Settings(){
        Page(1);Describe("设置","修改后自动保存");
        SwitchRow("auto","启用自动功能",!pref.Paused,b=>pref.Paused=!b);
        SwitchRow("reflow","关闭或最小化时补位，恢复时让位",pref.Reflow,b=>pref.Reflow=b);
        SwitchRow("memory","记住手调尺寸和空闲位置",pref.PlaceNew,b=>pref.PlaceNew=b);
        SwitchRow("enlarge","操作小窗或查看 QSim 时放大",s.Data.Focus.Enabled,b=>s.Data.Focus.Enabled=b);
        SwitchRow("other","未加入布局的常用小窗也可放大",pref.FocusNew,b=>pref.FocusNew=b);
        SwitchRow("login","登录 Windows 后在托盘启动",login.Enabled,null);
        body.Children.Add(new Border{Background=Ink("Line"),Height=1,Margin=new Thickness(4,8,4,8)});
        body.Children.Add(Row("focus","\uE740","聚焦与动画","调整手感   ›",ShowFocus));
        Actions(Small("done","完成",Home,true));
        Position();
    }
}
}
