using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Forma {
// For unusually slow windows animate a nonactivating, click-through guide.
// Neither the application surface nor any screen pixels are sampled.
internal sealed class FocusOutline : IDisposable {
    readonly Box from,to,bounds;
    readonly int duration;
    readonly Action finish;
    readonly Stopwatch clock=new Stopwatch();
    readonly DrawingVisual visual=new DrawingVisual();
    readonly SolidColorBrush tint=new SolidColorBrush(Color.FromArgb(17,62,131,245));
    readonly Pen edge=new Pen(new SolidColorBrush(Color.FromArgb(212,36,104,226)),2.3);
    readonly Pen inner=new Pen(new SolidColorBrush(Color.FromArgb(180,255,255,255)),1);
    readonly DispatcherTimer timeout=new DispatcherTimer(DispatcherPriority.Normal);
    HwndSource source;
    bool stopped;
    public int Frames {get;private set;}
    public FocusOutline(Box from,Box to,int duration,bool quiet,Action done){
        this.from=from;this.to=to;this.duration=duration;finish=done;
        int x=Math.Min(from.X,to.X),y=Math.Min(from.Y,to.Y);
        bounds=new Box(x,y,Math.Max(from.R,to.R)-x,Math.Max(from.B,to.B)-y);
        visual.Opacity=quiet?.01:1;
        tint.Freeze();edge.Freeze();inner.Freeze();
    }
    public void Start(){
        var options=new HwndSourceParameters("Forma.Outline"){
            PositionX=bounds.X,PositionY=bounds.Y,Width=bounds.W,Height=bounds.H,
            WindowStyle=unchecked((int)0x90000000),ExtendedWindowStyle=0x080000A8,UsesPerPixelOpacity=true
        };
        source=new HwndSource(options);
        source.CompositionTarget.BackgroundColor=Colors.Transparent;
        source.RootVisual=visual;
        timeout.Interval=TimeSpan.FromMilliseconds(duration+140);
        timeout.Tick+=(o,e)=>End();
        timeout.Start();clock.Start();
        CompositionTarget.Rendering+=Frame;
    }
    void Frame(object o,EventArgs e){
        if(stopped)return;
        double fraction=Math.Min(1,clock.Elapsed.TotalMilliseconds/duration);
        if(fraction>=1){End();return;}
        var area=FocusGeometry.Frame(from,to,fraction);
        var m=source.CompositionTarget.TransformFromDevice;
        var rect=new Rect((area.X-bounds.X)*m.M11+2,(area.Y-bounds.Y)*m.M22+2,Math.Max(8,area.W*m.M11-4),Math.Max(8,area.H*m.M22-4));
        using(var dc=visual.RenderOpen()){
            dc.DrawRoundedRectangle(tint,edge,rect,8,8);
            rect.Inflate(-1.6,-1.6);dc.DrawRoundedRectangle(null,inner,rect,6,6);
        }
        Frames++;
    }
    void End(){
        if(stopped)return;
        Dispose();finish();
    }
    public void Dispose(){
        if(stopped)return;
        stopped=true;timeout.Stop();CompositionTarget.Rendering-=Frame;
        source?.Dispose();source=null;
    }
}
}
