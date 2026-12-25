using System;
using System.Collections.Generic;
using System.Linq;
namespace Forma {
public sealed class FocusSettings {
    public bool Enabled=true, ClickToFocus=false, Animate=true, OutlineOnly=false;
    public int Duration=340, Delay=1700, Size=62, ClickDelay=390, EditWindow=760, ScrollWindow=640;
    public FocusSettings Copy()=>(FocusSettings)MemberwiseClone();
    public void Sanitize(){
        Duration=Box.Limit(Duration,160,650);
        Delay=Box.Limit(Delay,350,5000);
        Size=Box.Limit(Size,50,80);
        ClickDelay=Box.Limit(ClickDelay,180,950);
        EditWindow=Box.Limit(EditWindow,300,1450);
        ScrollWindow=Box.Limit(ScrollWindow,250,1300);
    }
}
// One tracker for the foreground window. No keystroke, title or pointer coordinate is stored here.
public sealed class IntentPolicy : IFocusPolicy {
    readonly Func<FocusSettings> settings;
    string current;
    DateTime entered,lastEdit,lastRead,click;
    int edits,reads;
    bool skip,proposed;
    public IntentPolicy(Func<FocusSettings> opt){settings=opt;}
    public void Reset(){current=null;Clear();}
    void Clear(){skip=false;proposed=false;edits=reads=0;lastEdit=lastRead=click=DateTime.MinValue;}
    public static bool CanAuto(Item item,DesktopPage page){
        return item!=null&&item.Resizable&&!item.Pin&&!item.Waiting&&!item.NoFocus&&!page.SkipFocus.Contains(item.Exe,StringComparer.OrdinalIgnoreCase);
    }
    public FocusRequest Evaluate(string key,Interaction signal,DateTime time)=>Evaluate(key,signal,time,false);
    internal FocusRequest Evaluate(string key,Interaction signal,DateTime time,bool analysisPage){
        if(current!=key||signal==Interaction.Activated){current=key;Clear();entered=time;}
        if(signal==Interaction.Cancel){skip=true;return FocusRequest.Restore;}
        if(signal==Interaction.Departure){Reset();return FocusRequest.None;}
        if(signal==Interaction.Hold)return FocusRequest.Keep;
        if(signal==Interaction.Blocked){click=DateTime.MinValue;edits=reads=0;return FocusRequest.None;}
        var opt=settings();
        if(skip||key==null||!opt.Enabled)return FocusRequest.None;
        if(proposed)return FocusRequest.Keep;
        if(signal==Interaction.Editing){
            edits=(time-lastEdit).TotalMilliseconds<opt.EditWindow?edits+1:1;lastEdit=time;
        }
        if(signal==Interaction.Reading){
            reads=(time-lastRead).TotalMilliseconds<opt.ScrollWindow?reads+1:1;lastRead=time;
        }
        if(signal==Interaction.Click)click=time;
        var since=(time-click).TotalMilliseconds;
        int delay=analysisPage?Math.Min(opt.ClickDelay,260):opt.ClickDelay;
        bool clickReady=(analysisPage||opt.ClickToFocus)&&since>=delay&&since<delay+420;
        bool editReady=edits>=2&&(time-lastEdit).TotalMilliseconds<650;
        bool readReady=reads>=3&&(time-lastRead).TotalMilliseconds<600;
        if((time-entered).TotalMilliseconds>=110&&(editReady||readReady||clickReady)){
            proposed=true;return FocusRequest.Expand;
        }
        return FocusRequest.None;
    }
}
public static class FocusGeometry {
    public static bool IsSmall(Box r,Display d){
        var bounds=d.Work;
        return r.Area<bounds.Area*(d.Tall?.34:.32)||r.H<bounds.H*(d.Tall?.32:.42)||r.W<bounds.W*.36;
    }
    // Both old and new rectangles must fit a single free area. Every interpolated box is then safe.
    public static Box Target(Layout layout,Display d,Box original,string key,IEnumerable<Box> protectedZooms,int percent,bool auto,string purpose=null){
        if(!d.Work.Contains(original)||original.Area<=0)return default;
        bool analysisPage=purpose=="qsim";
        if(auto&&(purpose=="mux"||!analysisPage&&!IsSmall(original,d)))return default;
        var limit=d.Work;
        double f=Box.Limit(percent,50,88)*.01;
        int w=Math.Max(original.W,(int)Math.Round(limit.W*(d.Tall?Math.Min(.975,f+.31):f)));
        int h=Math.Max(original.H,(int)Math.Round(limit.H*(d.Tall?f*.82:Math.Min(.89,f+.035))));
        if(analysisPage){
            w=limit.W;h=limit.H;
            // Keep a one-pixel strip on a taskbar-free monitor. A regular window should
            // never be mistaken for an exclusive fullscreen application.
            if(limit.Equals(d.Full)){
                if(original.H<limit.H)h--;else if(original.W<limit.W)w--;
            }
        }else if(purpose=="edit"||purpose=="assistant"){
            h=Math.Max(h,(int)Math.Round(limit.H*(d.Tall?.61:.79)));
        }else if(purpose=="terminal"){
            w=Math.Max(w,(int)Math.Round(limit.W*(d.Tall?.975:.82)));
        }
        var occupied=layout.On(d).Where(i=>i.Key!=key&&!i.Waiting&&i.Required).Select(i=>i.Rect)
            .Concat(layout.Blanks.Where(b=>b.Device==d.Id).Select(b=>b.Rect)).Concat(protectedZooms);
        var available=new List<Box>{limit};
        foreach(var obstacle in occupied){
            if(obstacle.Overlaps(original))return default;
            var pad=obstacle.Pad(Math.Min(10,d.Px(layout.Gap)));
            available=Packing.Cut(available,pad.Overlaps(original)?obstacle:pad);
        }
        double best=0;Box chosen=default;
        foreach(var fbox in available.Where(b=>b.Contains(original))){
            int width=Math.Min(w,fbox.W),height=Math.Min(h,fbox.H);
            // Preserve the edge nearest the original position. A centered window expands symmetrically.
            double ax=(original.Cx-limit.X)/(double)limit.W,ay=(original.Cy-limit.Y)/(double)limit.H;
            int x=original.X-(int)Math.Round((width-original.W)*(ax<.38?0:ax>.62?1:.5));
            int y=original.Y-(int)Math.Round((height-original.H)*(ay<.38?0:ay>.62?1:.5));
            var b=new Box(x,y,width,height).Inside(fbox);
            if(!b.Contains(original)||b.Area<original.Area*(analysisPage?1.005:auto?1.13:1.015))continue;
            double score=b.Area*(1+.12*(b.H/(double)h));
            if(score>best){best=score;chosen=b;}
        }
        return chosen;
    }
    public static double Blend(double t){
        t=Math.Max(0,Math.Min(1,t));
        // Quintic ease. Zero velocity and acceleration at both ends.
        return t*t*t*(10+t*(-15+6*t));
    }
    public static Box Frame(Box start,Box end,double progress){
        var t=Blend(progress);
        int Lerp(int a,int b)=>a+(int)Math.Round((b-a)*t);
        int l=Lerp(start.X,end.X),u=Lerp(start.Y,end.Y);
        return new Box(l,u,Lerp(start.R,end.R)-l,Lerp(start.B,end.B)-u);
    }
}
}
