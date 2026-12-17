using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace WindowSlide
{
    // The first page is the actual Explorer desktop. Leave its ordinary windows
    // untouched. Remember exactly what we minimized, including the original
    // window rectangles for DWM while GetWindowRect points off the screen.
    internal sealed class DesktopPage
    {
        sealed class Saved {
            public IntPtr Handle;
            public uint Process;
            public Rectangle Outer;
            public string Monitor;
            public bool SameWindow(){
                uint pid;
                return Win.IsWindow(Handle) && Win.GetWindowThreadProcessId(Handle,out pid)!=0 && Process==pid;
            }
        }
        readonly List<Saved> saved=new List<Saved>();
        public int Count {get{return saved.Count;}}
        public int Visits,Restores,Failures;
        public Rectangle SavedBounds(IntPtr h){
            foreach(var s in saved)if(s.Handle==h && s.SameWindow())return s.Outer;
            return Rectangle.Empty;
        }
        public void Refresh(){
            saved.RemoveAll(delegate(Saved s){return !s.SameWindow() || !Win.IsIconic(s.Handle);});
        }
        public bool SavedWindow(IntPtr h){
            foreach(var s in saved)if(s.Handle==h)return true;
            return false;
        }
        // Append parked pages behind the desktop in their former Z order.
        // Already minimized or explicitly reopened windows are never added here.
        public void Append(string device,List<IntPtr> full,HashSet<IntPtr> parked,HashSet<IntPtr> retained){
            foreach(var s in saved)if(s.Monitor==device && retained.Contains(s.Handle)){
                full.Add(s.Handle);
                parked.Add(s.Handle);
            }
        }
        static bool WaitFor(List<Saved> changed,bool minimized){
            var time=Stopwatch.StartNew();
            for(;;){
                bool done=true;
                foreach(var s in changed){
                    if(!s.SameWindow())continue;
                    if(!Win.IsWindowVisible(s.Handle) || Win.IsIconic(s.Handle)!=minimized){done=false;break;}
                }
                if(done)return true;
                if(time.ElapsedMilliseconds>=230)return false;
                Thread.Sleep(3);
            }
        }
        static bool Reopen(List<Saved> windows){
            bool sent=true;
            for(int i=windows.Count-1;i>=0;--i){
                var s=windows[i];
                if(s.SameWindow() && (Win.IsIconic(s.Handle) || !Win.IsWindowVisible(s.Handle))){
                    // SW_SHOWNOACTIVATE preserves both the user's focus and restore-to-maximized flag.
                    if(!Win.ShowWindowAsync(s.Handle,4))sent=false;
                }
            }
            return WaitFor(windows,false) && sent;
        }
        public bool Restore(string device){
            Refresh();
            var retired=new List<Saved>();
            foreach(var s in saved)if((device==null || s.Monitor==device) && !Win.Cloaked(s.Handle))retired.Add(s);
            if(retired.Count==0)return true;
            bool ok=Reopen(retired);
            Refresh();
            if(ok)Restores++;else Failures++;
            return ok;
        }
        public bool Enter(WindowOrder order,Transfer handoff,IntPtr target){
            var changed=new List<Saved>();
            if(!order.IsDesktopPage(target) || !Win.IsWindow(order.Shell))return false;
            // Stack contains only non-minimized eligible windows on this display.
            // Do not move, cover, minimize or otherwise reorder the shell itself.
            foreach(var h in order.Stack){
                if(!order.IsBase(h) || Win.IsIconic(h))continue;
                uint pid;Win.Rect bounds;
                if(!Win.IsWindowVisible(h) || !Win.IsWindowEnabled(h) || Win.Topmost(h) || Win.Cloaked(h)
                   || !Win.IsPageBase(h,order.Area)
                   || !Win.CanSwitchTo(h) || Win.GetWindowThreadProcessId(h,out pid)==0 || !Win.GetWindowRect(h,out bounds))return false;
                changed.Add(new Saved{Handle=h,Process=pid,Outer=bounds.AsRect(),Monitor=order.Monitor});
            }
            if(!order.HasFocus())return false;
            target=order.Layers(target)[0];
            bool bare=target==order.Shell;
            if(!bare && (!Win.IsApp(target,order.AllowSelf) || Win.IsIconic(target)
                || Win.IsPageBase(target,order.Area)))return false;
            bool focused=order.Origin==target || handoff.Commit(order.Origin,target);
            if(!focused && !(bare && (order.HasFocus() || Win.ShellFocus(Win.GetForegroundWindow(),order.Shell))))return false;
            var requested=new List<Saved>();
            bool success=false;
            try{
                // The animation has reached its endpoint. Minimize in back-to-front
                // order, never hiding an application from the taskbar.
                for(int i=changed.Count-1;i>=0;i--){
                    var s=changed[i];
                    if(!s.SameWindow() || Win.IsIconic(s.Handle))continue;
                    if(!Win.ShowWindowAsync(s.Handle,7))return false; // SW_SHOWMINNOACTIVE
                    requested.Insert(0,s);
                }
                if(!WaitFor(requested,true))return false;
                IntPtr now=Win.GetForegroundWindow();
                if(bare){
                    if(!Win.ShellFocus(now,order.Shell)){
                        if(now!=IntPtr.Zero && !Win.IsIconic(now) && now!=order.Origin)return false;
                        Win.SetForegroundWindow(order.Shell);
                        Win.DwmFlush();
                    }
                    if(!Win.ShellFocus(Win.GetForegroundWindow(),order.Shell))return false;
                }else if(now!=target)return false;
                saved.InsertRange(0,requested);
                success=true;Visits++;
                return true;
            }finally{
                if(!success){
                    Failures++;
                    WaitFor(requested,true);
                    Reopen(requested);
                    if(order.Origin!=IntPtr.Zero && Win.GetForegroundWindow()==target)Win.SetForegroundWindow(order.Origin);
                }
            }
        }
    }
}
