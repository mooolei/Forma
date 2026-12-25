using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Forma.Visuals;

namespace Forma {
internal sealed partial class Board {
    class Map {
        public Display D;
        public Rect Frame;
        public double S;
        public Rect Project(Box b){
            // Round shared edges, not each tile's width or height independently.
            double left=Math.Round(Frame.X+(b.X-D.Work.X)*S),top=Math.Round(Frame.Y+(b.Y-D.Work.Y)*S);
            return new Rect(left,top,Math.Max(0,Math.Round(Frame.X+(b.R-D.Work.X)*S)-left),
                Math.Max(0,Math.Round(Frame.Y+(b.B-D.Work.Y)*S)-top));
        }
        public Point Pixel(Point p)=>new Point(D.Work.X+(p.X-Frame.X)/S,D.Work.Y+(p.Y-Frame.Y)/S);
    }
    class DragState {
        public Map Start,Target;
        public Point Down;
        public Item Item;
        public Blank Blank;
        public Box Initial,Proposed;
        public bool Resize,Moved;
    }
    readonly List<Map> maps=new List<Map>();
    DragState drag;
    Border ghost;
    static void Put(Canvas canvas,FrameworkElement child,double x,double y,double w,double h){
        Canvas.SetLeft(child,x);Canvas.SetTop(child,y);child.Width=Math.Max(0,w);child.Height=Math.Max(0,h);canvas.Children.Add(child);
    }
    static DrawingBrush Pattern(bool hatch){
        var pen=new Pen(Color(hatch?"#9BAFC7":"#D3DFEC"),hatch?1.2:1);
        var g=new DrawingGroup();
        if(hatch){
            g.Children.Add(new GeometryDrawing(Color("#F0F4F9"),null,new RectangleGeometry(new Rect(0,0,8,8))));
            g.Children.Add(new GeometryDrawing(null,pen,new LineGeometry(new Point(0,8),new Point(8,0))));
        }else{
            g.Children.Add(new GeometryDrawing(Color("#FAFCFF"),null,new RectangleGeometry(new Rect(0,0,10,10))));
            g.Children.Add(new GeometryDrawing(Color("#D4DFED"),null,new EllipseGeometry(new Point(5,5),.8,.8)));
        }
        var size=hatch?8:10;var brush=new DrawingBrush(g){TileMode=TileMode.Tile,Viewport=new Rect(0,0,size,size),ViewportUnits=BrushMappingMode.Absolute};brush.Freeze();return brush;
    }
    readonly DrawingBrush dots=Pattern(false),stripes=Pattern(true);
    void InitCanvas(){
        Stage.SizeChanged+=(o,e)=>{if(Draft!=null)RenderCanvas();};
        Stage.PreviewMouseLeftButtonDown+=StartDrag;
        Stage.PreviewMouseLeftButtonUp+=EndDrag;
        Stage.MouseMove+=DragMove;
        Stage.MouseRightButtonUp+=(o,e)=>{
            if(drag!=null){CancelDrag();return;}
            var p=e.GetPosition(Stage);var map=maps.FirstOrDefault(m=>m.Frame.Contains(p));if(map==null)return;
            var tile=AtPoint(map,p);
            if(tile!=null){Select(tile.Key,true);ItemMenu(Stage,true);e.Handled=true;return;}
            blank=Draft.Blanks.FirstOrDefault(z=>z.Device==map.D.Id&&map.Project(z.Rect).Contains(p));
            if(blank!=null){Render();Menu(Stage,new[]{Entry("删除这块留白",DropBlank),Entry("清除本屏所有留白",()=>ClearBlanks(map.D))},true);}
            else Menu(Stage,new[]{Entry("整理这块屏幕",()=>Repack(map.D)),Entry("清除本屏留白",()=>ClearBlanks(map.D))},true);
        };
        Stage.PreviewMouseWheel+=(o,e)=>{
            if(drag!=null||drawing)return;
            var p=e.GetPosition(Stage);var m=maps.FirstOrDefault(x=>x.Frame.Contains(p));if(m==null)return;
            var i=AtPoint(m,p);if(i==null)return;
            Selected=i.Key;blank=null;
            int next=Box.Limit(Array.IndexOf(Roles.All,i.Weight)+Math.Sign(e.Delta),0,3);
            Rank(Roles.All[next]);e.Handled=true;
        };
        Stage.LostMouseCapture+=(o,e)=>{if(drag!=null){drag=null;RenderCanvas();}};
    }
    Item AtPoint(Map m,Point p)=>Draft.On(m.D).Where(x=>!x.Waiting).LastOrDefault(x=>m.Project(x.Rect).Contains(p));
    void RenderCanvas(){
        if(Draft==null||Stage.ActualWidth<30||Stage.ActualHeight<40)return;
        Stage.Children.Clear();maps.Clear();
        int n=Draft.Screens.Count,across=n<=3?n:(int)Math.Ceiling(Math.Sqrt(n*1.45));
        int lines=(int)Math.Ceiling((double)n/across);
        double row=(Stage.ActualHeight-10)/lines,top=5;
        for(int j=0;j<lines;j++){
            var set=Draft.Screens.Skip(j*across).Take(across).ToList();
            double sum=set.Sum(d=>(double)d.Work.W/d.Work.H),available=Stage.ActualWidth-28-(set.Count-1)*20;
            double height=Math.Max(12,Math.Min(row-38,available/sum));
            double left=(Stage.ActualWidth-sum*height-(set.Count-1)*20)/2;
            double y=top+(row-height-26)/2;
            foreach(var d in set){
                double width=height*d.Work.W/d.Work.H;
                var map=new Map{D=d,S=height/d.Work.H,Frame=new Rect(left,y+24,width,height)};
                maps.Add(map);
                var items=Draft.On(d).Where(i=>!i.Waiting).ToList();
                double space=EdgeFill.Unused(Draft,d)/(double)d.Work.Area;
                var coverage=space==0?(Draft.Blanks.Any(b=>b.Device==d.Id)?"余区铺满":"已铺满"):
                    space<.005?"空 <1%":"空 "+space.ToString("0%");
                var compact=width<160?d.Label:d.Caption;
                var label=Text(width<=268?compact+"  ·  "+items.Count+" 窗  ·  "+coverage:d.Caption+"   "+d.Work,12,"#3C5677",true);
                label.ToolTip=d.Caption+"  "+d.Work+"  "+Math.Round(d.Dpi*100.0/96)+"%";
                Put(Stage,label,left,y,width>268?width-111:width,18);
                if(width>268)Put(Stage,Text(items.Count+" 窗  ·  "+coverage,12,"#546D8C"),left+width-96,y,98,18);
                var frame=new Border{CornerRadius=new CornerRadius(Draft.Gap==0?0:7),BorderThickness=new Thickness(1.4),BorderBrush=Color(drawing?"#2668CB":"#89A0BA"),Background=dots,ClipToBounds=true};
                Put(Stage,frame,left-1,y+23,width+2,height+2);
                foreach(var hole in Draft.Blanks.Where(q=>q.Device==d.Id)){
                    var r=map.Project(hole.Rect);
                    var shape=new Border{Background=stripes,BorderBrush=Color(hole==blank?"#2B65BD":"#8C9EB5"),BorderThickness=new Thickness(hole==blank?2:1),CornerRadius=new CornerRadius(3),ClipToBounds=true,Cursor=Cursors.SizeAll,ToolTip="留白  "+hole.Rect+" · 右键删除"};
                    if(r.Width>=45&&r.Height>=21)shape.Child=new TextBlock{Text="留白",Background=Color("#F7FAFD"),Padding=new Thickness(5,2,5,2),FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                    Put(Stage,shape,r.X,r.Y,r.Width,r.Height);
                }
                foreach(var item in items.OrderBy(x=>x.Key==Selected?1:0))DrawTile(map,item);
                left+=width+20;
            }
            top+=row;
        }
        Stage.ForceCursor=drawing;Stage.Cursor=drawing?Cursors.Cross:Cursors.Arrow;
        Txt("Hint").Text=Draft.Items.Count==0&&Draft.Blanks.Count==0?"在左侧勾选要管理的窗口":"";
    }
    void DrawTile(Map map,Item i){
        var live=session.Get(i.Key);if(live==null)return;
        var r=map.Project(i.Rect);bool active=blank==null&&i.Key==Selected;
        var clipped=Rect.Intersect(r,map.Frame);if(clipped.IsEmpty||clipped.Width<1||clipped.Height<1)return;r=clipped;
        var tile=new Border{CornerRadius=new CornerRadius(Draft.Gap==0?0:5),BorderThickness=new Thickness(active?2:1),BorderBrush=Color(active?"#1858BA":Edge(i.Weight)),Background=Color(Fill(i.Weight)),ClipToBounds=true,
            Cursor=i.Pin?Cursors.Hand:Cursors.SizeAll,ToolTip=i.Name+"\n"+i.Rect+" · "+Roles.Text(i.Weight)+(i.Pin?" · 位置固定":"")};
        var grid=new Grid();tile.Child=grid;
        string fg=Ink(i.Weight);
        var middle=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)};
        grid.Children.Add(middle);
        string title=Title(i,live);
        if(string.IsNullOrEmpty(i.Alias)&&(i.Purpose?.Id=="qsim"||i.Purpose?.Id=="mux")){
            var peers=Draft.Items.Where(w=>w.Purpose?.Id==i.Purpose.Id&&string.IsNullOrEmpty(w.Alias)).ToList();
            title=(i.Purpose.Id=="qsim"?"QSim":"Muxboard")+(peers.Count>1?"  "+(peers.IndexOf(i)+1):"");
        }else if(string.IsNullOrEmpty(i.Alias)&&title.Length>Math.Max(7,r.Width/10)){
            var peers=Draft.Items.Where(w=>w.Exe==i.Exe).OrderBy(w=>session.Get(w.Key)?.Rect.Cy/120).ThenBy(w=>session.Get(w.Key)?.Rect.X).ToList();
            title=ShortName(live)+(peers.Count>1?"  "+(peers.IndexOf(i)+1):"");
        }
        if(r.Height>=112&&r.Width>=104&&GetIcon(live)!=null)middle.Children.Add(new Image{Source=GetIcon(live),Width=23,Height=23,Margin=new Thickness(0,0,0,6)});
        var name=Text(title,r.Width>230&&r.Height>105?17:r.Width>105?13:11,fg,true);name.TextAlignment=TextAlignment.Center;middle.Children.Add(name);
        if(r.Height>47&&r.Width>77){
            var details=Text(r.Width>143?Roles.Text(i.Weight)+"   ·   "+i.Rect:Roles.Text(i.Weight)+"  "+i.Weight,11.5,fg);details.Margin=new Thickness(0,3,0,0);details.TextAlignment=TextAlignment.Center;middle.Children.Add(details);
        }
        if(active&&r.Width>68&&r.Height>35)grid.Children.Add(new TextBlock{Text="✓",FontSize=11,FontWeight=FontWeights.Bold,Foreground=Brushes.White,Background=Color("#1858BA"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Padding=new Thickness(4,0,4,2)});
        if(i.Pin||i.Must||i.LockScreen){
            string label=i.Pin?"固定":i.Must?"必留":"锁屏";
            grid.Children.Add(new TextBlock{Text=label,FontSize=10,Background=Color("#F4FAFF"),Foreground=Color(fg),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Padding=new Thickness(3,1,3,2)});
        }
        if(!i.Pin&&i.Resizable)grid.Children.Add(new TextBlock{Text="◢",FontSize=12,Opacity=.6,Foreground=Color(fg),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Padding=new Thickness(3,3,2,0),Cursor=Cursors.SizeNWSE});
        Put(Stage,tile,r.X,r.Y,r.Width,r.Height);
    }
    void StartDrag(object sender,MouseButtonEventArgs e){
        var p=e.GetPosition(Stage);var m=maps.FirstOrDefault(a=>a.Frame.Contains(p));if(m==null)return;
        e.Handled=true;Stage.Focus();peek.Close();
        var i=drawing?null:AtPoint(m,p);
        blank=drawing||i!=null?null:Draft.Blanks.LastOrDefault(z=>z.Device==m.D.Id&&m.Project(z.Rect).Contains(p));
        if(i==null&&blank==null&&!drawing){Render();return;}
        if(i!=null)Selected=i.Key;
        if(i!=null&&i.Pin){Select(i.Key,true);return;}
        var r=i?.Rect??blank?.Rect??default;var frame=m.Project(r);
        drag=new DragState{Start=m,Target=m,Initial=r,Proposed=r,Item=i,Blank=blank,Down=p,Resize=!drawing&&(i==null||i.Resizable)&&p.X>frame.Right-17&&p.Y>frame.Bottom-17};
        ghost=new Border{Visibility=Visibility.Collapsed,IsHitTestVisible=false,Background=Color("#885595EC"),BorderBrush=Color("#1D58C3"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(5),ClipToBounds=true};
        Stage.Children.Add(ghost);Stage.CaptureMouse();
    }
    void DragMove(object sender,MouseEventArgs e){
        if(drag==null)return;
        var st=drag;var p=e.GetPosition(Stage);if(!st.Moved&&(p-st.Down).Length<4)return;
        st.Moved=true;var origin=st.Start;
        var m=maps.FirstOrDefault(a=>a.Frame.Contains(p))??st.Target;
        if(st.Item==null||st.Item.LockScreen||st.Resize)m=origin;
        st.Target=m;
        var a=origin.Pixel(st.Down);var b=m.Pixel(p);var r=st.Initial;
        if(drawing){
            r=new Box((int)Math.Min(a.X,b.X),(int)Math.Min(a.Y,b.Y),(int)Math.Abs(b.X-a.X),(int)Math.Abs(b.Y-a.Y)).Intersect(m.D.Work);
        }else if(st.Resize){
            var min=st.Item?.Min(m.D)??new Box(0,0,30,30);
            r.W=Box.Limit((int)(r.W+b.X-a.X),min.W,m.D.Work.R-r.X);
            r.H=Box.Limit((int)(r.H+b.Y-a.Y),min.H,m.D.Work.B-r.Y);
        }else{
            double ratio=m.D.Dpi/(double)origin.D.Dpi;
            r=new Box((int)(b.X-(a.X-r.X)*ratio),(int)(b.Y-(a.Y-r.Y)*ratio),(int)Math.Round(r.W*ratio),(int)Math.Round(r.H*ratio)).Inside(m.D.Work);
        }
        st.Proposed=r;
        var pos=m.Project(r);ghost.Visibility=Visibility.Visible;
        Canvas.SetLeft(ghost,pos.X);Canvas.SetTop(ghost,pos.Y);ghost.Width=pos.Width;ghost.Height=pos.Height;
        var t=Text(r.ToString(),12,"#0B3870",true);t.HorizontalAlignment=HorizontalAlignment.Center;ghost.Child=t;
        Txt("Tip").Text=m.D.Caption+"   "+r+"   ·   松开试排，Esc 取消";
    }
    bool CancelDrag(){
        if(drag==null)return false;
        drag=null;Stage.ReleaseMouseCapture();Render();return true;
    }
    void EndDrag(object sender,MouseButtonEventArgs e){
        if(drag==null)return;
        var st=drag;drag=null;Stage.ReleaseMouseCapture();e.Handled=true;
        var r=st.Proposed;var d=st.Target.D;
        if(!st.Moved||r.W<24||r.H<24){
            if(st.Item!=null)Select(st.Item.Key,true);else Render();
            return;
        }
        var old=Draft.Copy();
        Blank z=null;string error=null;
        if(st.Item==null){
            z=st.Blank??new Blank{Device=d.Id};
            if(st.Blank==null)Draft.Blanks.Add(z);
            z.Rect=r;drawing=false;
        }else{
            var i=st.Item;
            if(i.Device!=d.Id&&i.Weight==8&&Draft.On(d).Any(a=>a.Weight==8))i.Weight=4;
            i.Rect=r;i.Manual=true;i.Device=d.Id;
            if(st.Resize&&Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){
                foreach(var j in Draft.On(d).Where(x=>x!=i&&!x.Pin&&!x.Waiting&&x.Resizable)){
                    var b=j.Rect;int gap=d.Px(Draft.Gap)+4;
                    if(Math.Abs(b.X-st.Initial.R)<=gap&&b.Y<st.Initial.B&&b.B>st.Initial.Y){
                        int diff=r.R-st.Initial.R;b.X+=diff;b.W-=diff;
                    }
                    if(Math.Abs(b.Y-st.Initial.B)<=gap&&b.X<st.Initial.R&&b.R>st.Initial.X){
                        int diff=r.B-st.Initial.B;b.Y+=diff;b.H-=diff;
                    }
                    if(b.W>=j.Min(d).W&&b.H>=j.Min(d).H)j.Rect=b;
                }
            }
        }
        error=LocalMove(d,st.Item);
        if(error!=null){Draft=old;blank=null;Hint(error,true);}
        else{Push(old);blank=z==null?null:Draft.Blanks.FirstOrDefault(v=>v.Device==z.Device&&v.Rect.Equals(z.Rect));Hint(st.Item==null?"留白已保留。可继续拖动，或再框选一块。":"已预览手动位置。点击「钉住位置」可在整理时固定。");}
        Render();
    }
    string LocalMove(Display d,Item edited){
        if(edited==null)EdgeFill.Preview(Draft,d);
        string issue=Packing.Check(Draft,d);if(issue==null)return null;
        var stable=new HashSet<string>(Draft.On(d).Where(i=>!i.Waiting&&(i==edited||!Draft.Blanks.Any(z=>z.Device==d.Id&&z.Rect.Overlaps(i.Rect))&&(edited==null||!edited.Rect.Overlaps(i.Rect)))).Select(i=>i.Key));
        var prev=Draft.On(d).Count(i=>i.Waiting);
        var layout=Draft.Copy();
        string err=Packing.Arrange(layout,d,stable,true);
        if(err==null&&layout.On(d).Count(i=>i.Waiting)<=prev){Draft=layout;return null;}
        return Packing.Arrange(Draft,d,edited==null?null:new HashSet<string>{edited.Key},true);
    }
    void ClearBlanks(Display d){Change(()=>{Draft.Blanks.RemoveAll(b=>b.Device==d.Id);EdgeFill.Preview(Draft,d);return null;},"本屏留白已释放。");}
    void DropBlank(){if(blank!=null)Change(()=>{var d=Draft.Screen(blank.Device);Draft.Blanks.Remove(blank);EdgeFill.Preview(Draft,d);return null;},"已释放该区域。");}
    bool BlankKeys(Key k){
        if(k==Key.Delete){DropBlank();return true;}
        if(k!=Key.Up&&k!=Key.Down&&k!=Key.Left&&k!=Key.Right)return false;
        int delta=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?20:4;
        var old=Draft.Copy();var d=Draft.Screen(blank.Device);var r=blank.Rect;
        r.X+=k==Key.Left?-delta:k==Key.Right?delta:0;r.Y+=k==Key.Up?-delta:k==Key.Down?delta:0;blank.Rect=r.Inside(d.Work);
        int index=Draft.Blanks.IndexOf(blank);var error=LocalMove(d,null);
        if(error!=null){Draft=old;Hint(error,true);}else Push(old);
        blank=Draft.Blanks[index];Render();return true;
    }
}
}
