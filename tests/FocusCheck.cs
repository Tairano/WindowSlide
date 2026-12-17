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
            var data=new int[45];map.ReadArray<int>(0,data,0,data.Length);
            Require(data[0]>=170 && data[12]==0 && data[17]==2 && data[18]==1,"Need idle WindowSlide 1.7 with both shortcuts enabled");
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
        if((int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\WindowSlide","Reverse",0)==1)reverse=!reverse;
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
        using(var timer=new System.Windows.Forms.Timer{Interval=16000}){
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
            int deliveries=0;
            using(var foreground=new Foreground(delegate(IntPtr h){
                if(h!=q.Handle || Win.IsZoomed(h) || Win.IsIconic(b.Handle))return;
                order.Stack.Clear();order.Stack.AddRange(new[]{q.Handle,b.Handle,x.Handle});
                Require(order.Plan(q.Handle,order.Stack,roots,empty,shell) && order.Position==1 && order.Next==b.Handle,"Chat is not on the desktop");
                Require(order.Desktop.Enter(order,handoff,shell),"Could not uncover desktop for the chat");
                deliveries++;
            })){
                for(int pass=0;pass<2;pass++){
                    if(pass==1)Require(handoff.Commit(b.Handle,q.Handle),"Could not reopen the chat");
                    Wait(330);
                    Require(deliveries==pass+1 && order.Desktop.Count==1 && Win.IsIconic(b.Handle) && Win.IsIconic(m.Handle),"Activation did not minimize just the underlying full window");
                    Require(!Win.IsIconic(q.Handle) && !Win.IsIconic(x.Handle) && Win.GetForegroundWindow()==q.Handle,"Lost a desktop window");
                    order.Stack.Clear();order.Stack.AddRange(new[]{q.Handle,x.Handle});
                    Require(order.Plan(q.Handle,order.Stack,new HashSet<IntPtr>(),empty,shell,roots) && order.Position==1 &&
                        order.Members==2 && order.Next==b.Handle && order.Previous==IntPtr.Zero,"Lost the reverse path");
                    var next=order.Layers(order.Next);
                    Require(next.Count==1 && next[0]==b.Handle,"Chat duplicated on the parked app page");
                    Require(order.Desktop.Restore(null),"Restoring the full window failed");
                    Wait(55);
                    Require(Win.IsZoomed(b.Handle) && !Win.IsIconic(b.Handle) && Win.IsIconic(m.Handle),"Incorrect post-restore state");
                    fg=Win.GetForegroundWindow();
                    Require(fg==b.Handle || (fg==q.Handle && handoff.Commit(fg,b.Handle)),"Could not focus the full window");
                    Require(qBounds==Win.Bounds(q.Handle) && xBounds==Win.Bounds(x.Handle),"Small window changed dimensions");
                    Console.WriteLine("Round trip "+(pass+1)+" preserved both floats, maximization and prior minimization");
                }
            }
            Require(order.Desktop.Count==0 && order.Desktop.Visits==2 && order.Desktop.Restores==2 && order.Desktop.Failures==0,"Unexpected desktop counters");
        }
    }

    // Start from a maximized app. Only the child created here is ever closed.
    static void RunningTest(Rectangle r){
        var before=Status();
        var original=Win.GetForegroundWindow();
        Require(Win.IsPageBase(original,r) && before[38]==0,"Start with a full-size foreground app");
        using(var transfer=new Transfer())
        using(var chat=new Child("Q")){
            var front=Win.GetForegroundWindow();
            Require(front==chat.Handle || (front==original && transfer.Commit(front,chat.Handle)),"Test chat lost focus");
            Wait(670);
            var desktop=Status();
            Require(Win.GetForegroundWindow()==chat.Handle && desktop[25]==1 && desktop[32]==before[32]+1
                && desktop[38]>0 && Win.IsIconic(original),"Foreground chat did not uncover the desktop");
            Console.WriteLine("Opening an independent chat activates the desktop, parked="+desktop[38]);
            var smallBounds=Win.Bounds(chat.Handle);
            Require(Win.ShowWindowAsync(chat.Handle,3),"Cannot maximize test chat");
            Wait(460);
            var maximized=Status();
            Require(Win.IsZoomed(chat.Handle) && maximized[26]==desktop[26]+1 && maximized[25]==maximized[26]
                && maximized[31]==1,"Maximizing the chat did not give it exactly one full page");
            Require(Win.ShowWindowAsync(chat.Handle,9),"Cannot restore test chat");
            Wait(460);
            var restored=Status();
            Require(!Win.IsZoomed(chat.Handle) && Win.Bounds(chat.Handle)==smallBounds && restored[26]==desktop[26]
                && restored[25]==1 && restored[31]==desktop[31],"Restoring the chat left a duplicate or changed its bounds");
            Console.WriteLine("Maximizing and restoring the same chat moves it between pages exactly once");
            Edge(true,chat.Handle);
            Swipe(false,chat.Handle);Wait(820);
            var app=Status();
            front=Win.GetForegroundWindow();
            Require(app[25]==2 && app[31]==1 && app[38]==0 && Win.IsPageBase(front,r)
                && !Win.IsIconic(chat.Handle) && front!=chat.Handle,"Application page did not return alone");
            Console.WriteLine("Entering the first app exposes one full window and no chat");
            Swipe(true,front);Wait(800);
            Require(Win.GetForegroundWindow()==chat.Handle && Status()[25]==1,"Desktop lost the original chat");
            Swipe(false,chat.Handle);Wait(800);
            front=Win.GetForegroundWindow();
            var last=Status();
            Require(last[31]==1 && last[25]==2 && last[33]>before[33] && last[43]<=2
                && last[37]==before[37] && last[13]==before[13],"Failed a repeat visit or preview cache check");
            Console.WriteLine("Round trip succeeded, preview hits="+(last[33]-before[33])+", cached="+last[43]);
            if(front!=original && Win.IsPageBase(front,r))transfer.Commit(front,original);
        }
    }
    // Sample two strips of a dark application in memory. No pixels are logged.
    static int Observe(int ms,Rectangle r){
        int frames=0,whiteFrames=0;
        using(var image=new Bitmap(r.Width,2))
        using(var g=Graphics.FromImage(image)){
            var t=Stopwatch.StartNew();
            while(t.ElapsedMilliseconds<ms){
                Win.DwmFlush();
                g.CopyFromScreen(r.Left,r.Top+r.Height/8,0,0,new Size(r.Width,1));
                g.CopyFromScreen(r.Left,r.Top+r.Height/2,0,1,new Size(r.Width,1));
                int total=0,white=0;
                for(int y=0;y<2;y++)for(int x=16;x<r.Width;x+=32){
                    var c=image.GetPixel(x,y);total++;
                    if(c.R>=248 && c.G>=248 && c.B>=248)white++;
                }
                if(white>=total*.95)whiteFrames++;
                frames++;
            }
        }
        Console.WriteLine("Samples="+frames+" nearly white="+whiteFrames);
        return whiteFrames;
    }
    static void IdleTest(Rectangle r){
        var before=Status();
        var start=Win.GetForegroundWindow();
        Require(Win.IsPageBase(start,r) && before[26]==3 && before[25]>1 && before[38]==0,
            "Needs two full dark applications with one in the foreground");
        var back=before[25]==3;
        Wait(5300);
        Require(Status()[7]==before[7],"A switch occurred during the idle period");
        Swipe(back,start);
        int white=Observe(1030,r);
        var middle=Status();
        var second=Win.GetForegroundWindow();
        Require(start!=second && Win.IsPageBase(second,r) && middle[31]==1 && middle[7]==before[7]+1,"Did not reach the adjacent application");
        Wait(5350);
        Require(Status()[7]==middle[7],"Another transition occurred during the second pause");
        Swipe(!back,second);
        white+=Observe(1030,r);
        var after=Status();
        Require(Win.GetForegroundWindow()==start && after[31]==1 && after[25]==before[25],"Could not return to the starting page");
        Require(after[44]>=before[44]+2 && after[33]>=before[33]+2 && after[43]==2,"An idle cover or preview was lost");
        Require(after[13]==before[13] && after[41]==before[41] && after[42]==before[42],"Rendering error");
        Require(white==0,"Nearly white sample during dark transition");
        Console.WriteLine("Idle covers="+(after[44]-before[44])+" preview hits="+(after[33]-before[33])+" cached="+after[43]);
    }
    [STAThread] static int Main(string[] args){
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var r=Screen.PrimaryScreen.WorkingArea;
        if(args.Length==2 && args[0]=="--card" && (args[1]=="X" || args[1]=="Q" || args[1]=="Base" || args[1]=="Min"))return SmallWindow(args[1],r);
        bool standalone=Array.IndexOf(args,"--standalone")>=0;
        try{
            if(Array.IndexOf(args,"--desktop")>=0){DesktopTest(r);return 0;}
            if(Array.IndexOf(args,"--idle")>=0){IdleTest(r);return 0;}
            if(!standalone){RunningTest(r);return 0;}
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
                Require(page.Count==1 && page[0]==b.Handle,"Another window leaked onto the second app page");
                var desk=snapshot.Layers(snapshot.Shell);
                Require(desk.Count>=3 && desk[0]==q.Handle && desk[1]==x.Handle,"Desktop did not retain both chat windows");
                var gq=Win.Bounds(q.Handle);var gx=Win.Bounds(x.Handle);
                Require(handoff.Commit(a.Handle,b.Handle),"Cannot select the second app alone");
                Wait(70);
                Require(Win.GetForegroundWindow()==b.Handle && snapshot.Collect() && snapshot.Members==1,"Second app not alone");
                Require(Win.Bounds(q.Handle)==gq && Win.Bounds(x.Handle)==gx && !Win.Topmost(q.Handle) && !Win.Topmost(x.Handle),"Window size or topmost flag changed");
                Console.WriteLine("A -> B in one step, desktop contains Q and X");
                Require(snapshot.Previous==a.Handle,"Reverse page incorrect");
                Require(handoff.Commit(b.Handle,a.Handle),"Reverse handoff failed");
                Require(Win.GetForegroundWindow()==a.Handle,"Return to A failed");
                Console.WriteLine("B -> A in one step");
                return 0;
            }
        }catch(Exception e){Console.WriteLine("FAILED: "+e.Message);return 1;}
    }
}
