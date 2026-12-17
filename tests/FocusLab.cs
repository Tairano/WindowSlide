using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using WindowSlide;

// Standalone diagnostics. All key events, if any, are restricted to our own test forms.
class FocusLab
{
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk,byte scan,int flags,UIntPtr info);
    static void Pause(int ms){var sw=Stopwatch.StartNew();while(sw.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(4);}}
    static bool KeysDown(){foreach(var k in new[]{1,2,16,17,18,91,92,134,135})if(GetAsyncKeyState(k)<0)return true;return false;}
    sealed class Origin:Form {
        static int transientDown,transientUp;
        protected override void WndProc(ref Message m){
            if((m.Msg==0x100 || m.Msg==0x104) && m.WParam.ToInt32()==135)transientDown++;
            if((m.Msg==0x101 || m.Msg==0x105) && m.WParam.ToInt32()==135)transientUp++;
            if(m.Msg==0x8072){m.Result=new IntPtr(transientDown*100+transientUp);return;}
            if(m.Msg==0x8071){
                if(Handle==Win.GetForegroundWindow() && !KeysDown() && Win.RegisterHotKey(Handle,3591,0x4000,134)){
                    try{if(Handle==Win.GetForegroundWindow() && !KeysDown())Hit(134);}
                    finally{Win.UnregisterHotKey(Handle,3591);}
                }
                return;
            }
            base.WndProc(ref m);
        }
    }
    static int Host(bool first){
        using(var f=new Origin{Text="WindowSlide  /  "+(first?"A":"B"),StartPosition=FormStartPosition.CenterScreen,
            Size=first?new Size(760,400):new Size(500,290),
            BackColor=first?Color.FromArgb(34,43,76):Color.FromArgb(39,93,112)}){
            f.Show();f.Activate();f.Update();Pause(60);
            Console.WriteLine(f.Handle.ToInt64());Console.Out.Flush();
            var timer=new System.Windows.Forms.Timer{Interval=7500};timer.Tick+=delegate{Application.ExitThread();};timer.Start();
            f.FormClosed+=delegate{Application.ExitThread();};Application.Run();timer.Dispose();
        }
        return 0;
    }
    static void Hit(byte k){
        try{keybd_event(k,0,0,UIntPtr.Zero);}
        finally{keybd_event(k,0,2,UIntPtr.Zero);}
    }
    static int Assess(){
        var psi=new ProcessStartInfo(Application.ExecutablePath,"--host"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
        var otherInfo=new ProcessStartInfo(Application.ExecutablePath,"--host --second"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
        using(var child=Process.Start(psi))using(var second=Process.Start(otherInfo)){
            string input=child.StandardOutput.ReadLine();
            if(input==null)return 3;
            var parts=input.Split(' ');var f=new IntPtr(long.Parse(parts[0]));var g=new IntPtr(long.Parse(second.StandardOutput.ReadLine().Split(' ')[0]));
            uint pid1,pid2;Win.GetWindowThreadProcessId(f,out pid1);Win.GetWindowThreadProcessId(g,out pid2);
            if(pid1!=child.Id || pid2!=second.Id)return 4;
            try{
                Win.SetForegroundWindow(f);Pause(150);
                using(var handoff=new Transfer())for(int step=0;step<6;step++){
                    IntPtr from=Win.GetForegroundWindow();
                    if((from!=f && from!=g) || KeysDown()){Console.WriteLine("Active window or key changed");return 5;}
                    IntPtr to=from==f?g:f;
                    // A test-only shortcut in the controlled host gives it the last input event.
                    Win.PostMessage(from,0x8071,IntPtr.Zero,IntPtr.Zero);Pause(90);
                    if(Win.GetForegroundWindow()!=from || KeysDown())return 6;
                    var sw=Stopwatch.StartNew();bool ok=handoff.Commit(from,to);
                    Console.WriteLine("result="+ok+" current="+(Win.GetForegroundWindow()==to)+" retries="+handoff.Retries+" recovered="+handoff.Recovered+" ms="+sw.Elapsed.TotalMilliseconds);
                    if(!ok || Win.GetForegroundWindow()!=to)return 7;
                }
                Pause(30);IntPtr first,other;
                SendMessageTimeout(f,0x8072,IntPtr.Zero,IntPtr.Zero,0x23,100,out first);
                SendMessageTimeout(g,0x8072,IntPtr.Zero,IntPtr.Zero,0x23,100,out other);
                int down=first.ToInt32()/100+other.ToInt32()/100;
                Console.WriteLine("F24 presses seen by foreground forms: "+down+"; release events: "+(first.ToInt32()%100+other.ToInt32()%100));
                return down==0?0:8;
            }finally{
                Win.PostMessage(f,16,IntPtr.Zero,IntPtr.Zero);Win.PostMessage(g,16,IntPtr.Zero,IntPtr.Zero);child.WaitForExit(1100);second.WaitForExit(1100);
            }
        }
    }
    [STAThread]static int Main(string[] args){
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if(Array.IndexOf(args,"--host")>=0)return Host(Array.IndexOf(args,"--second")<0);
        return Assess();
    }
}
