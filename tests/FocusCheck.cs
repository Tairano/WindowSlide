using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using WindowSlide;

// Paired full-size backgrounds, plus two independent processes for the small windows.
// --standalone checks the grouping code without interacting with a running switcher.
static class CrossWindowTest
{
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    static void Require(bool ok,string problem){if(!ok)throw new Exception(problem);}
    static int[] Status(){
        var host=FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,"WindowSlide.Local.ThreeFinger.1");
        uint pid;
        if(host==IntPtr.Zero || Win.GetWindowThreadProcessId(host,out pid)==0)throw new Exception("Start WindowSlide first");
        using(var page=MemoryMappedFile.OpenExisting(@"Local\WindowSlide.Status.1."+pid,MemoryMappedFileRights.Read))
        using(var map=page.CreateViewAccessor(0,256,MemoryMappedFileAccess.Read)){
            var data=new int[35];map.ReadArray<int>(0,data,0,35);
            Require(data[0]>=150 && data[12]==0 && data[17]==2 && data[18]==1,"Need idle WindowSlide 1.5 with both shortcuts enabled");
            return data;
        }
    }
    static void Edge(bool left,IntPtr expected){
        var before=Status();
        if(before[25]!=(left?1:before[26]))return;
        Swipe(left,expected);Wait(290);
        var after=Status();
        Require(Win.GetForegroundWindow()==expected && before[25]==after[25] && after[27]==before[27]+1,"Unexpected wraparound");
        Console.WriteLine((left?"Left":"Right")+" edge stays put");
    }
    static void Swipe(bool reverse,IntPtr expected){
        Status();
        Require(Win.GetForegroundWindow()==expected,"User focus changed");
        foreach(int key in new int[]{1,2,16,17,18,91,92})Require(GetAsyncKeyState(key)>=0,"Modifier down");
        byte k=(byte)(reverse?121:120);
        try{keybd_event(0xA2,0x1d,0,UIntPtr.Zero);keybd_event(0xA0,0x2a,0,UIntPtr.Zero);keybd_event(0xA4,0x38,0,UIntPtr.Zero);keybd_event(k,(byte)(reverse?0x44:0x43),0,UIntPtr.Zero);Thread.Sleep(35);}
        finally{keybd_event(k,(byte)(reverse?0x44:0x43),2,UIntPtr.Zero);keybd_event(0xA4,0x38,2,UIntPtr.Zero);keybd_event(0xA0,0x2a,2,UIntPtr.Zero);keybd_event(0xA2,0x1d,2,UIntPtr.Zero);}
    }
    static void Wait(int ms){var t=Stopwatch.StartNew();while(t.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(4);}}
    static Form Card(string title,Rectangle r,Color c){
        var f=new Form{FormBorderStyle=FormBorderStyle.None,Text="WindowSlide Check "+title,StartPosition=FormStartPosition.Manual,
            Bounds=r,BackColor=c};
        f.Controls.Add(new Label{Text=title+"   /   WindowSlide",Location=new Point(36,36),AutoSize=true,ForeColor=Color.White,Font=new Font("Segoe UI",16)});
        f.Show();f.Activate();f.Update();return f;
    }
    static int SmallWindow(string name,Rectangle r){
        bool left=name=="Q";
        var bounds=new Rectangle(r.X+(left?2:4)*r.Width/10,r.Y+(left?2:3)*r.Height/10,4*r.Width/10,5*r.Height/10);
        using(var form=Card(name,bounds,left?Color.FromArgb(99,42,110):Color.FromArgb(36,99,110)))
        using(var timer=new System.Windows.Forms.Timer{Interval=9000}){
            if(name=="Base"){form.FormBorderStyle=FormBorderStyle.Sizable;form.WindowState=FormWindowState.Maximized;}
            if(name=="Min")form.WindowState=FormWindowState.Minimized;
            timer.Tick+=delegate{Application.ExitThread();};timer.Start();
            form.FormClosed+=delegate{Application.ExitThread();};
            Console.WriteLine(form.Handle.ToInt64());Console.Out.Flush();Application.Run();
        }
        return 0;
    }
    sealed class Child:IDisposable{
        Process app;public IntPtr Handle;
        public Child(string name){
            app=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--card "+name){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true});
            Handle=new IntPtr(long.Parse(app.StandardOutput.ReadLine()));
            uint pid;Win.GetWindowThreadProcessId(Handle,out pid);
            Require(pid==app.Id,"Unexpected test window");
        }
        public void Dispose(){
            uint pid;Win.GetWindowThreadProcessId(Handle,out pid);
            if(pid==app.Id)Win.PostMessage(Handle,16,IntPtr.Zero,IntPtr.Zero);
            app.WaitForExit(650);app.Dispose();
        }
    }
    static void DesktopTest(Rectangle r){
        using(var x=new Child("X"))
        using(var b=new Child("Base"))
        using(var q=new Child("Q"))
        using(var m=new Child("Min"))
        using(var handoff=new Transfer()){
            Wait(120);
            var fg=Win.GetForegroundWindow();
            Require(fg==q.Handle || handoff.Commit(fg,q.Handle),"Test foreground not available");
            var shell=Win.GetShellWindow();
            var order=new WindowOrder{Area=r};
            var roots=new HashSet<IntPtr>{b.Handle};
            var empty=new List<IntPtr>();
            var qBounds=Win.Bounds(q.Handle);var xBounds=Win.Bounds(x.Handle);
            Require(Win.IsIconic(m.Handle) && Win.IsZoomed(b.Handle),"Unexpected initial window state");
            for(int pass=0;pass<2;pass++){
                order.Stack.Clear();order.Stack.AddRange(new[]{q.Handle,b.Handle,x.Handle});
                Require(order.Plan(q.Handle,order.Stack,roots,empty,shell) && order.Previous==shell,"No desktop stop");
                Require(order.Desktop.Enter(order,handoff,order.Previous),"Could not enter desktop");
                Wait(45);
                Require(order.Desktop.Count==1 && Win.IsIconic(b.Handle) && Win.IsIconic(m.Handle),"Minimized the wrong windows");
                Require(!Win.IsIconic(q.Handle) && !Win.IsIconic(x.Handle) && Win.GetForegroundWindow()==q.Handle,"Lost a desktop window");
                order.Stack.Clear();order.Stack.AddRange(new[]{q.Handle,x.Handle});
                Require(order.Plan(q.Handle,order.Stack,new HashSet<IntPtr>(),empty,shell,roots) && order.Position==1 &&
                    order.Members==2 && order.Next==b.Handle && order.Previous==IntPtr.Zero,"Lost the reverse path");
                var next=order.Layers(order.Next);
                Require(next.Count==2 && next[0]==q.Handle && next[1]==b.Handle,"Application group was split");
                Require(order.Desktop.Restore(null),"Restoring the background failed");
                Wait(55);
                Require(Win.IsZoomed(b.Handle) && !Win.IsIconic(b.Handle) && Win.IsIconic(m.Handle),"Incorrect post-restore state");
                fg=Win.GetForegroundWindow();
                Require(fg==q.Handle || (fg==b.Handle && handoff.Commit(fg,q.Handle)),"Could not return to the first card");
                Require(Stacking.Restore(order,next),"Restored window order incorrect");
                Require(qBounds==Win.Bounds(q.Handle) && xBounds==Win.Bounds(x.Handle),"Small window changed dimensions");
                Console.WriteLine("Desktop round trip "+(pass+1)+" preserved both floating windows, maximization and prior minimization");
            }
            Require(order.Desktop.Count==0 && order.Desktop.Visits==2 && order.Desktop.Restores==2 && order.Desktop.Failures==0,"Unexpected desktop counters");
        }
    }
    [STAThread] static int Main(string[] args){
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var r=Screen.PrimaryScreen.WorkingArea;
        if(args.Length==2 && args[0]=="--card" && (args[1]=="X" || args[1]=="Q" || args[1]=="Base" || args[1]=="Min"))return SmallWindow(args[1],r);
        bool standalone=Array.IndexOf(args,"--standalone")>=0;
        try{
            if(Array.IndexOf(args,"--desktop")>=0){DesktopTest(r);return 0;}
            if(!standalone)Status();
            using(var b=Card("B",r,Color.FromArgb(31,51,90)))
            using(var x=new Child("X"))
            using(var q=new Child("Q"))
            using(var a=Card("A",r,Color.FromArgb(27,47,67)))
            using(var handoff=new Transfer()){
                a.Activate();Wait(120);
                var active=Win.GetForegroundWindow();
                if(active!=a.Handle){
                    Require(handoff.Commit(active,a.Handle),"Could not select the first test card");Wait(60);
                }
                // Give the four test windows a contiguous Z order even when
                // the foreground policy kept a real application in front of B.
                Require(Win.GetForegroundWindow()==a.Handle,"Test lost focus during setup");
                IntPtr above=a.Handle;
                foreach(IntPtr sibling in new[]{q.Handle,x.Handle,b.Handle}){
                    Require(Win.SetWindowPos(sibling,above,0,0,0,0,0x213),"Cannot prepare test stack");
                    above=sibling;
                }
                Wait(65);
                var snapshot=new WindowOrder{AllowSelf=true};
                Require(snapshot.Collect() && snapshot.Origin==a.Handle,"Test card no longer foreground ("+Win.ClassOf(Win.GetForegroundWindow())+")");
                var page=snapshot.Layers(snapshot.Next);
                Require(page.Count==3 && page[0]==q.Handle && page[1]==x.Handle && page[2]==b.Handle,"Wrong group in initial Z order: "+page.Count+" members. Start order "+string.Join(",",snapshot.Stack.ConvertAll<string>(h=>h==a.Handle?"A":h==b.Handle?"B":h==q.Handle?"Q":h==x.Handle?"X":"other")));
                var gq=Win.Bounds(q.Handle);var gx=Win.Bounds(x.Handle);
                if(standalone){
                    Require(handoff.Commit(a.Handle,q.Handle),"Cannot activate grouped card");
                    Require(Stacking.Restore(snapshot,page),"Z-order transfer failed");
                }else{Swipe(false,a.Handle);Wait(530);}
                Wait(70);
                Require(Win.GetForegroundWindow()==q.Handle && Stacking.InOrder(snapshot,page),"Group did not appear as a unit");
                Require(Win.Bounds(q.Handle)==gq && Win.Bounds(x.Handle)==gx && !Win.Topmost(q.Handle) && !Win.Topmost(x.Handle),"Window size or topmost flag changed");
                Console.WriteLine("A -> [Q, X, B] in one step, native geometry preserved");
                if(standalone){
                    Require(snapshot.Collect() && snapshot.Previous==a.Handle && snapshot.Members==3,"Reverse group plan incorrect");
                    Require(handoff.Commit(q.Handle,a.Handle),"Reverse handoff failed");
                }else{
                    Require(Status()[31]==3,"Wrong page member count");
                    Edge(false,q.Handle);Swipe(true,q.Handle);Wait(540);
                }
                Require(Win.GetForegroundWindow()==a.Handle,"Return to A failed");
                Console.WriteLine("[Q, X, B] -> A in one step");
                if(!standalone)Edge(true,a.Handle);
                return 0;
            }
        }catch(Exception e){Console.WriteLine("FAILED: "+e.Message);return 1;}
    }
}
