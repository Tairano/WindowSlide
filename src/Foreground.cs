using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowSlide
{
    // Coalesce activation and resize notifications. Watch geometry only on
    // the foreground UI thread, never by polling all windows or injecting code.
    internal sealed class Foreground : IDisposable
    {
        const uint Activation=3,Location=0x800B,SkipOwnProcess=2;
        delegate void Handler(IntPtr hook,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,Handler callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly Handler callback;
        readonly Timer debounce=new Timer{Interval=95};
        readonly IntPtr activation;
        IntPtr tracked,location;
        bool closed;

        public Foreground(Action<IntPtr> settled){
            callback=Changed;
            activation=SetWinEventHook(Activation,Activation,IntPtr.Zero,callback,0,0,SkipOwnProcess);
            if(activation==IntPtr.Zero)throw new InvalidOperationException("Cannot observe foreground changes.");
            debounce.Tick+=delegate{
                debounce.Stop();
                if(!closed && tracked!=IntPtr.Zero && tracked==Win.GetForegroundWindow())settled(tracked);
            };
            Track(Win.GetForegroundWindow());
        }
        void Track(IntPtr window){
            if(location!=IntPtr.Zero)UnhookWinEvent(location);
            tracked=window;
            uint pid;
            uint thread=Win.GetWindowThreadProcessId(window,out pid);
            location=thread==0?IntPtr.Zero:SetWinEventHook(Location,Location,IntPtr.Zero,callback,pid,thread,SkipOwnProcess);
            debounce.Stop();
            if(window!=IntPtr.Zero)debounce.Start();
        }
        void Changed(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time){
            if(closed)return;
            if(type==Activation)Track(window);
            else if(window==tracked && obj==0 && child==0){
                debounce.Stop();debounce.Start();
            }
        }
        public void Dispose(){
            closed=true;
            if(location!=IntPtr.Zero)UnhookWinEvent(location);
            UnhookWinEvent(activation);
            debounce.Dispose();
        }
    }
}
