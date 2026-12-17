using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using WindowSlide;
static partial class Checks
{
    static int ok=0;
    static void Verify(bool val,string label){if(!val)throw new Exception(label);ok++;Console.WriteLine("OK "+label);}
    static long tick=Stopwatch.GetTimestamp();
    static void Frame(Gesture g,double x,int fingers,double y=.45,int ms=20,ulong ids=7){
        tick+=(long)(ms*Stopwatch.Frequency/1000.0);
        g.Consume(new Touchpad.Frame{X=x,Y=y,Count=fingers,Timestamp=tick,IdSet=ids});
    }
    static void Logic(){
        Verify(Win.Allowed(0,false) && Win.Allowed(0,true),"both modes allow standard applications");
        Verify(!Win.Allowed(1,false) && Win.Allowed(1,true),"administrator applications require an elevated switcher");
        Verify(!Win.Allowed(-1,false) && !Win.Allowed(-1,true),"unreadable permissions are skipped in both modes");
        var windows=new WindowOrder();
        var w1=new IntPtr(1);var w2=new IntPtr(2);var w3=new IntPtr(3);var w4=new IntPtr(4);
        var queue=new List<IntPtr>{w1,w2,w3};
        Verify(windows.Arrange(w1,queue) && windows.Position==1 && windows.Previous==IntPtr.Zero && windows.Next==w2,"first page has no left neighbor");
        queue.Reverse();
        Verify(windows.Arrange(w3,queue) && windows.Position==3 && windows.Next==IntPtr.Zero && windows.Previous==w2,"last page has no right neighbor");
        Verify(windows.Arrange(w2,queue) && windows.Position==2 && windows.Next==w3 && windows.Previous==w1,"manual focus and Z-order changes preserve layout");
        queue.Insert(0,w4);
        Verify(windows.Arrange(w4,queue) && windows.Position==4 && windows.Previous==w3 && windows.Next==IntPtr.Zero,"new window is added on the right");
        queue.Remove(w2);
        Verify(windows.Arrange(w3,queue) && windows.Position==2 && windows.Previous==w1 && windows.Next==w4,"closing a window keeps remaining order");
        Verify(!windows.Arrange(w1,new List<IntPtr>{w1}) && windows.Next==IntPtr.Zero && windows.Previous==IntPtr.Zero,"single window never wraps");
        Verify(Surface.Resist(0)==0 && Surface.Resist(1)<.05 && Surface.Resist(1)>0 && Surface.Resist(-1)==-Surface.Resist(1),"edge feedback is symmetric and below five percent");
        Gesture g=new Gesture();int start=0,end=0;bool done=false;double pos=0;
        g.Start=delegate(int sign){start++;return true;};
        g.Finish=delegate(bool commit,double velocity){end++;done=commit;};
        g.Move=delegate(double value){pos=value;};
        Frame(g,.6,2);Frame(g,.29,2);Frame(g,.28,0);
        Verify(start==0,"two fingers ignored");
        Frame(g,.6,3);Frame(g,.62,3,.52);Frame(g,.30,3,.71);Frame(g,.4,0);
        Verify(start==0,"vertical gesture left to Windows");
        Frame(g,.65,3);Frame(g,.459,3);Frame(g,.459,3,.45,6000);
        Verify(g.Tracking && Math.Abs(pos-.5)<.001 && end==0,"halfway follows finger and holds for six seconds");
        Frame(g,.58,3);Frame(g,.636,3);Frame(g,.63,2);Frame(g,.63,0);
        Verify(!done && end==1,"returning to origin cancels");
        Frame(g,.55,3);Frame(g,.30,3);Frame(g,.30,0,.45,340);
        Verify(done && end==2 && pos>.5,"past halfway commit");
        Frame(g,.50,3);Frame(g,.38,3);Frame(g,.76,3);Frame(g,.76,0,.45,300);
        Verify(done && pos<-.5,"reverse direction across origin");
        Frame(g,.55,3);Frame(g,.515,3,.45,12);Frame(g,.483,3,.45,12);Frame(g,.481,0,.45,10);
        Verify(done && pos<.3,"short intentional flick");
        Frame(g,.6,3);Frame(g,.35,3);Frame(g,.36,4);Frame(g,.38,0);
        Verify(!done&&!g.Tracking,"fourth finger aborts");
        Frame(g,.6,3);Frame(g,.38,3);Frame(g,.35,3,.45,30,13);Frame(g,.3,0);
        Verify(!done&&!g.Tracking,"changed contact identities abort");
        Frame(g,.60,3);Frame(g,.590,3);
        Verify(!g.Tracking,"small touch noise does not arm a slide");
        Frame(g,.587,3);
        Verify(g.Tracking && pos>0 && pos<.002,"first slow movement stays within five pixels at 2560px");
        double prior=pos;
        for(int i=14;i<=60;i++){
            Frame(g,.60-i*.001,3);
            if(pos<prior || pos-prior>.0045)throw new Exception("Discontinuity in the initial motion");
            prior=pos;
        }
        Verify(Math.Abs(prior-(.060-.011)/.36)<.001,"onset ramp rejoins finger position continuously");
        g.Abort(true);Frame(g,.52,3);Frame(g,.44,3);
        Verify(!g.Tracking,"cancel cannot immediately restart under held fingers");
        Frame(g,.4,0);Frame(g,.53,3);Frame(g,.40,3);
        Verify(g.Tracking,"next fresh swipe works after cancel");
        Frame(g,.4,0);
    }
    static Form Card(Rectangle r,Color color,string title){
        Form f=new Form();f.FormBorderStyle=FormBorderStyle.None;f.StartPosition=FormStartPosition.Manual;f.Bounds=r;f.Text=title;f.BackColor=color;f.TopMost=false;
        var label=new Label{AutoSize=true,Font=new Font("Segoe UI",18,FontStyle.Bold),ForeColor=Color.White,Text=title,Location=new Point(18,18)};
        f.Controls.Add(label);f.Show();f.Update();return f;
    }
    static void Wait(int count=3){for(int i=0;i<count;i++){Application.DoEvents();Win.DwmFlush();Thread.Sleep(3);}}
    static bool Like(Color actual,Color expect){return Math.Abs(actual.R-expect.R)+Math.Abs(actual.G-expect.G)+Math.Abs(actual.B-expect.B)<60;}
    static bool Colors(Rectangle r,Color a,Color b){
        using(Bitmap im=new Bitmap(2,1))using(Graphics gfx=Graphics.FromImage(im)){
            gfx.CopyFromScreen(r.X+r.Width/4,r.Y+r.Height/2,0,0,new Size(1,1));
            gfx.CopyFromScreen(r.X+3*r.Width/4,r.Y+r.Height/2,1,0,new Size(1,1));
            Console.WriteLine("sample L="+im.GetPixel(0,0)+" R="+im.GetPixel(1,0));
            return Like(im.GetPixel(0,0),a)&&Like(im.GetPixel(1,0),b);
        }
    }
    static void Live(){
        Rectangle w=Screen.PrimaryScreen.WorkingArea;
        Rectangle r=new Rectangle(w.X+(w.Width-840)/2,w.Y+(w.Height-460)/2,840,460);
        Color a=Color.FromArgb(36,61,147),b=Color.FromArgb(126,39,111),c=Color.FromArgb(18,128,126);
        using(var other=Card(r,b,"WindowSlide   /   B"))
        using(var main=Card(r,a,"WindowSlide   /   A"))
        using(var v=new Surface()){
            var set=new WindowOrder{Area=r,Origin=main.Handle,Next=other.Handle,Previous=other.Handle};
            set.Stack.Add(main.Handle);set.Stack.Add(other.Handle);
            main.Activate();Wait(5);
            if(Win.GetForegroundWindow()!=main.Handle){
                using(var handoff=new Transfer())
                    Verify(handoff.Commit(Win.GetForegroundWindow(),main.Handle),"acquire focus for interactive test cards");
                Wait(2);
            }
            Verify(v.Prepare(set,1),"DWM live surfaces registered");
            Verify(v.MoveTo(.5),"drag to 50 percent");Wait(5);
            Verify(Colors(r,a,b),"leftward split has A on left B on right");
            var old=v.LastOffset;other.BackColor=c;other.Update();Wait(4);
            Verify(v.LastOffset==old && Colors(r,a,c),"held position still displays live updates");
            v.MoveTo(-.5);Wait(3);
            Verify(Colors(r,c,a),"opposite direction");
            v.MoveTo(0);Wait();
            Verify(Colors(r,a,a),"cancel restores starting appearance");
            v.MoveTo(.99);Wait();
            Verify(Colors(r,c,c),"finish reveals target");
            Verify(Win.Activate(other.Handle),"activate target");
            v.End();Wait();
            Verify(!v.Visible && Win.GetForegroundWindow()==other.Handle,"overlay closes and target keeps focus");
            var inset=r;
            inset.Inflate(-124,-70);
            other.Bounds=inset;other.Update();Wait();
            Verify(Win.CanSwitchTo(other.Handle) && !Win.IsZoomed(other.Handle),"ordinary small window is eligible");
            var pair=new WindowOrder{Area=r,Origin=other.Handle,Next=main.Handle,Previous=main.Handle};
            pair.Stack.Add(other.Handle);pair.Stack.Add(main.Handle);
            Verify(v.Prepare(pair,1) && v.MoveTo(.5),"slide out of a smaller foreground window");
            Wait(4);
            Verify(Colors(r,c,a),"both small foreground and full destination remain live");
            v.MoveTo(0);Wait();v.End();Wait();
            Verify(Win.GetForegroundWindow()==other.Handle && other.Bounds==inset,"cancel restores small window, dimensions and focus");
            Verify(v.Prepare(pair,-1) && v.MoveTo(-.5),"reverse from smaller window");
            Wait(4);Verify(Colors(r,a,c),"opposite direction from smaller window");
            v.MoveTo(-1);Wait();Verify(Win.Activate(main.Handle),"leave the smaller window");
            v.End();Wait();Verify(!v.Visible && Win.GetForegroundWindow()==main.Handle,"no overlay left after leaving smaller window");
            set.Stack.Clear();set.Stack.Add(main.Handle);set.Stack.Add(other.Handle);
            Verify(v.Prepare(set,1) && v.MoveTo(1),"re-enter smaller window");
            Wait(4);Verify(Colors(r,c,c),"smaller target stays at native size in preview");
            v.End();Wait();
            set.Previous=IntPtr.Zero;
            Verify(v.Prepare(set,-1) && v.MoveTo(-1) && v.AtEdge,"left edge has no destination at full drag");
            Wait(3);
            Verify(v.LastOffset>0 && v.LastOffset<r.Width*.055 && Colors(r,a,a),"left edge resists without wrapping");
            Verify(v.MoveTo(0) && v.MoveTo(.5) && !v.AtEdge && v.Target==other.Handle,"drag back through origin to a real neighbor");
            Verify(v.MoveTo(-.80) && v.AtEdge && v.Target==IntPtr.Zero,"reverse again into the edge");
            double shown=v.DisplayedProgress;
            int offset=v.LastOffset;
            Verify(v.MoveTo(shown,true) && v.LastOffset==offset,"elastic return starts on the displayed pixel");
            v.MoveTo(shown*.25,true);Wait();
            Verify(v.LastOffset<offset && v.LastOffset>0,"elastic return approaches the origin");
            v.MoveTo(0,true);v.End();
            set.Previous=other.Handle;set.Next=IntPtr.Zero;
            Verify(v.Prepare(set,1) && v.MoveTo(1) && v.AtEdge && v.LastOffset<0,"right edge resists without wrapping");
            v.MoveTo(0,true);v.End();Wait();
            Verify(!v.Visible && Win.GetForegroundWindow()==main.Handle,"edge drag cannot change focus");
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetGuiResources(IntPtr process,uint type);
    // Exercise the registration lifecycle without ever showing an overlay or
    // changing focus. Use two real, eligible windows from the same display.
    static void CacheTest(){
        var actual=new WindowOrder();actual.Collect();
        var pair=ListOf();
        for(int i=1;i<=actual.Count;i++){
            var page=actual.PageAt(i);
            if(page.Count==1 && actual.IsBase(page[0]))pair.Add(page[0]);
        }
        if(pair.Count<2)throw new Exception("Keep two full windows available for --cache");
        var o=new WindowOrder{Area=actual.Area};
        o.Arrange(pair[0],ListOf(pair[0],pair[1]));
        using(var v=new Surface())
        using(var p=Process.GetCurrentProcess()){
            for(int pass=0;pass<4;pass++){
                bool clear=pass==1;
                int n=pass==0?32:200;
                int start=v.PreviewHits;
                long ticks=0;
                for(int i=0;i<n;i++){
                    if(clear)v.ClearCache();
                    var t=Stopwatch.GetTimestamp();
                    if(!v.Prepare(o,1) || v.Visible)throw new Exception("Hidden preview failed");
                    ticks+=Stopwatch.GetTimestamp()-t;
                    v.End();
                    if(v.CachedPreviews!=2)throw new Exception("Cache capacity");
                    if(i%10==9){Application.DoEvents();Win.DwmFlush();}
                }
                int hits=v.PreviewHits-start;
                if(pass>0 && hits!=(clear?0:n*2))throw new Exception("Unexpected number of cache hits");
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                p.Refresh();
                Console.WriteLine("pass={0} count={1} clear={2} hits={3} averagePrep={4:F3}ms private={5:F2}MiB WS={6:F2}MiB GDI={7} USER={8}",
                    pass,n,clear,hits,1000.0*ticks/n/Stopwatch.Frequency,p.PrivateMemorySize64/1048576.0,
                    p.WorkingSet64/1048576.0,GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1));
            }
            v.ClearCache();
            Verify(!v.Visible && v.CachedPreviews==0,"all cached DWM registrations released");
        }
    }
    [STAThread] static int Main(string[] args){
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
        try{Logic();PageLogic();DesktopLogic();OverviewLogic();if(Array.IndexOf(args,"--overview")>=0)OverviewLive();if(Array.IndexOf(args,"--cache")>=0)CacheTest();if(Array.IndexOf(args,"--live")>=0){Live();PageLive();DesktopLive();}Console.WriteLine("Passed: "+ok);return 0;}
        catch(Exception e){Console.WriteLine("FAILED: "+e.Message);return 1;}
    }
}
