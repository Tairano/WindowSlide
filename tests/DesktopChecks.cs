using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WindowSlide;

static partial class Checks
{
    static void DesktopLogic(){
        var desktop=new IntPtr(100);var newer=new IntPtr(101);
        var a=new IntPtr(102);var b=new IntPtr(103);var q=new IntPtr(104);var x=new IntPtr(105);
        var empty=ListOf();var none=new HashSet<IntPtr>();
        var one=new HashSet<IntPtr>{a};var two=new HashSet<IntPtr>{a,b};
        var o=new WindowOrder();
        Verify(o.Plan(a,ListOf(a),one,empty,desktop) && o.Position==2 && o.Count==2 && o.Previous==desktop && o.Next==IntPtr.Zero,"single application can reach the empty desktop");
        Verify(o.Windows==1 && o.Members==1 && o.FullScreenPages==1 && Same(o.PageAt(1),desktop),"Explorer is a page but never an application window");
        o.Note(desktop);
        Verify(o.Position==1 && o.Members==0 && o.IsDesktopPage(desktop) && !o.IsBase(desktop),"bare desktop has no app members");
        Verify(o.Plan(desktop,empty,none,ListOf(a),desktop) && o.Position==1 && o.Previous==IntPtr.Zero && o.Next==a,"desktop with no foreground application has a way back");
        Verify(o.Plan(a,ListOf(a,b),two,empty,desktop) && o.Previous==desktop && o.Next==b && o.Count==3,"a new full size page is added at the right");
        Verify(o.Plan(b,ListOf(b,a),two,empty,desktop) && o.Previous==a && o.Next==IntPtr.Zero && o.Position==3,"right edge is stable when the foreground changes");
        Verify(o.Plan(a,ListOf(a,q,x,b),two,empty,desktop) && o.Count==3 && Same(o.Layers(o.Next),b) && Same(o.Layers(desktop),q,x,desktop),"floats between two full windows belong only to Explorer");
        Verify(o.Plan(q,ListOf(q,x,b,a),two,empty,desktop) && o.Position==1 && o.Members==2 && o.Next==a,"opening a float above a full page switches to the desktop");
        Verify(o.Plan(a,ListOf(a),one,empty,newer) && o.Previous==newer && o.Count==2 && !o.IsDesktopPage(desktop),"Explorer restart replaces the desktop handle");
        Verify(!o.Plan(newer,empty,none,empty,newer) && o.Count==1 && o.Members==0 && o.Windows==0,"empty desktop with no application has no spurious neighbor");
        var grouped=new WindowOrder();
        Verify(grouped.Plan(a,ListOf(a,q,x),one,empty,desktop) && grouped.Count==2 && grouped.Previous==desktop && grouped.Next==IntPtr.Zero && Same(grouped.Layers(grouped.Previous),q,x,desktop),"ordinary windows behind the last large window belong to the desktop");
        grouped.Note(q);
        Verify(grouped.Position==1 && grouped.Members==2 && grouped.Windows==3 && grouped.IsDesktopPage(q),"desktop member count excludes Explorer");
        Verify(grouped.Plan(q,ListOf(q,x),none,ListOf(a),desktop) && grouped.Position==1 && grouped.Next==a && grouped.Previous==IntPtr.Zero,"one swipe leaves all desktop windows together");
        Verify(grouped.Plan(x,ListOf(x,q),none,ListOf(a),desktop) && grouped.Next==a && Same(grouped.Layers(x),x,q,desktop),"changing focus on the desktop keeps one page");
        Verify(grouped.Plan(desktop,ListOf(x,q),none,ListOf(a),desktop) && grouped.Next==a && grouped.Members==2 && Same(grouped.Layers(desktop),x,q,desktop),"clicking a desktop icon still permits the return swipe");
        Verify(!grouped.Plan(x,ListOf(x,q),none,empty,desktop) && grouped.Count==1 && grouped.Members==2,"a desktop with only floating windows has no extra empty stop");
        var floating=new WindowOrder();
        Verify(floating.Plan(q,ListOf(q,a,x),one,empty,desktop) && floating.Previous==IntPtr.Zero && floating.Next==a && Same(floating.Layers(q),q,x,desktop) && Same(floating.Layers(a),a),"a floating window appears on the desktop exactly once");
        Verify(floating.Windows==3 && !floating.IsBase(q) && floating.IsBase(a) && !floating.IsBase(x),"only the full background can be minimized");
        floating.Note(desktop);
        Verify(floating.Position==1 && floating.Members==2,"desktop shows both floating windows without extra stops");
        Verify(o.Plan(a,ListOf(a,b),two,empty,IntPtr.Zero) && o.Count==2 && o.Windows==2 && o.Previous==IntPtr.Zero,"missing Explorer falls back to application pages");
    }

    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
    static void DesktopLive(){
        var shell=Win.GetShellWindow();
        Verify(shell!=IntPtr.Zero && Win.IsWindowVisible(shell) && Win.ShellFocus(shell,shell),"Explorer desktop is available");
        var area=Screen.PrimaryScreen.WorkingArea;
        var r=new Rectangle(area.X+38,area.Y+38,Math.Min(area.Width-76,880),Math.Min(area.Height-76,460));
        var color=Color.FromArgb(48,142,126);
        using(var restored=Card(r,color,"WindowSlide / Restore"))
        using(var a=Card(r,Color.FromArgb(40,72,106),"WindowSlide / Desktop preview"))
        using(var surface=new Surface()){
            a.Activate();Wait();
            var o=new WindowOrder{AllowSelf=true,Area=r};
            o.Stack.Add(a.Handle);
            Verify(o.Plan(a.Handle,o.Stack,new HashSet<IntPtr>{a.Handle},ListOf(),shell) && o.HasFocus(),"an isolated test card has an empty desktop target");
            Verify(surface.Prepare(o,-1) && surface.MoveTo(-.5) && surface.Target==shell,"desktop preview follows halfway");
            Wait();
            Verify(surface.MoveTo(0) && o.Desktop.Count==0 && !Win.IsIconic(a.Handle),"reversal never minimizes the test window");
            surface.End();Wait();
            Verify(!surface.Visible && o.HasFocus() && a.Bounds==r && !Win.Topmost(a.Handle),"preview leaves the test card in place");
            var center=new Point(r.X+r.Width/2,r.Y+r.Height/2);
            Verify(surface.Prepare(o,-1) && surface.MoveTo(-1) && surface.LastOffset>0,"desktop enters from the left as the card moves right");
            Wait(2);
            Verify(surface.Visible && WindowFromPoint(center)==a.Handle,"preview remains click-through on the test card");
            surface.Settle();Wait(2);
            Verify(surface.Visible && WindowFromPoint(center)==a.Handle,"final live frame passes pointer input directly to the real window");
            Verify(surface.Prepare(o,-1) && surface.MoveTo(-.4) && surface.LastOffset>0,"a rapid new swipe can interrupt the final frame");
            Wait(2);
            Verify(WindowFromPoint(center)==a.Handle,"new swipe also passes through pointer input");
            surface.MoveTo(-1);surface.Settle();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(surface.Visible && timer.ElapsedMilliseconds<950)Wait(1);
            Verify(!surface.Visible && o.HasFocus() && !Win.IsIconic(a.Handle),"temporary cover ends without changing application state");

            var duo=new WindowOrder{Area=r,AllowSelf=true};
            duo.Arrange(a.Handle,ListOf(a.Handle,restored.Handle));
            Verify(surface.Prepare(duo,1) && surface.MoveTo(1),"compose a final frame before native restore");
            Wait(3);
            Verify(surface.HoldFinalFrame(),"keep the last composited frame over native restore");
            restored.BackColor=Color.White;restored.Update();surface.Settle();Wait(3);
            Verify(Colors(r,color,color),"a deliberately white application repaint does not flash through");
            timer.Restart();
            while(timer.ElapsedMilliseconds<320)Wait(1);
            Verify(surface.Visible && surface.PaintRetries>0 && Colors(r,color,color),"a delayed white repaint stays covered past the old fixed delay");
            restored.BackColor=color;restored.Update();
            while(surface.Visible && timer.ElapsedMilliseconds<900)Wait(1);
            Verify(!surface.Visible && surface.PaintTimeouts==0 && surface.CopyFailures==0,"the guard releases as soon as the real paint returns");
            restored.BackColor=Color.White;restored.Update();Wait(2);
            Verify(surface.Prepare(duo,1) && surface.MoveTo(1),"the next preview uses live thumbnails");
            Wait(3);
            Verify(Colors(r,Color.White,Color.White),"the old frame is released on the next swipe");
            int retries=surface.PaintRetries;
            Verify(surface.HoldFinalFrame(),"hold an intentionally white page");
            surface.Settle();timer.Restart();
            while(surface.Visible && timer.ElapsedMilliseconds<850)Wait(1);
            Verify(!surface.Visible && surface.PaintRetries==retries && surface.PaintTimeouts==0,"a legitimate white page does not delay handoff");

            restored.BackColor=color;restored.Update();
            Verify(surface.Prepare(duo,1) && surface.MoveTo(1),"prepare a preview for rapid swipes");Wait(3);
            Verify(surface.HoldFinalFrame(),"hold preview while content reloads");
            restored.BackColor=Color.White;restored.Update();surface.Settle();timer.Restart();
            while(timer.ElapsedMilliseconds<330)Wait(1);
            Verify(surface.Visible && surface.Prepare(duo,1) && surface.MoveTo(.5),"a new gesture can interrupt waiting for paint");
            timer.Restart();while(timer.ElapsedMilliseconds<440)Wait(1);
            Verify(surface.Visible && surface.DisplayedProgress==.5,"an old paint check cannot dismiss the new gesture");
            surface.End();
            restored.BackColor=color;restored.Update();
            Verify(surface.Prepare(duo,1) && surface.MoveTo(1),"prepare a permanently blank application");Wait(3);
            Verify(surface.HoldFinalFrame(),"hold a final frame before testing timeout");
            restored.BackColor=Color.White;restored.Update();surface.Settle();timer.Restart();
            while(surface.Visible && timer.ElapsedMilliseconds<1050)Wait(1);
            Verify(!surface.Visible && surface.PaintTimeouts==1,"an unresponsive application cannot strand the overlay");

            restored.BackColor=color;restored.Update();
            int warm=surface.PreviewHits;
            var pause=System.Diagnostics.Stopwatch.StartNew();
            while(pause.ElapsedMilliseconds<5100){Application.DoEvents();System.Threading.Thread.Sleep(15);}
            Verify(surface.Prepare(duo,1) && surface.AfterIdle && surface.PreviewHits==warm+2,
                "an idle switch reuses both full previews and requests paint protection");
            Verify(surface.MoveTo(1),"compose the target after an idle period");Wait(3);
            Verify(surface.HoldFinalFrame(),"hold a full-to-full switch before delayed repaint");
            restored.BackColor=Color.White;restored.Update();
            surface.Settle();timer.Restart();
            while(timer.ElapsedMilliseconds<360)Wait(1);
            Verify(surface.Visible && Colors(r,color,color),"idle repaint does not expose a white frame");
            restored.BackColor=color;restored.Update();
            while(surface.Visible && timer.ElapsedMilliseconds<1000)Wait(1);
            Verify(!surface.Visible && surface.PaintTimeouts==1 && surface.CopyFailures==0,"idle repaint completes without another timeout");
        }
    }
}
