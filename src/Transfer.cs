using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WindowSlide
{
    // Called only from the committed release of a user gesture. No global hooks,
    // keyboard modifiers, thread attachment, focus policy or topmost changes.
    internal sealed class Transfer : NativeWindow,IDisposable
    {
        const int InternalKey=0x87, InternalId=3190, Hotkey=0x0312; // VK_F24
        static readonly int[] CheckKeys={1,2,4,5,6,16,17,18,27,91,92,InternalKey};
        [StructLayout(LayoutKind.Sequential)]
        struct MessageData{
            public IntPtr hwnd;public uint message;public IntPtr wparam,lparam;
            public uint time;public int x,y;public uint extra;
        }
        // The project targets x64. The INPUT union is padded to sizeof(MOUSEINPUT).
        [StructLayout(LayoutKind.Explicit,Size=40)]
        struct KeyInput{
            [FieldOffset(0)]public uint Type;
            [FieldOffset(8)]public ushort Key;
            [FieldOffset(12)]public uint Flags;
        }
        static readonly KeyInput Down=new KeyInput{Type=1,Key=InternalKey};
        static readonly KeyInput Up=new KeyInput{Type=1,Key=InternalKey,Flags=2};
        [DllImport("user32.dll")] static extern uint SendInput(uint n,KeyInput[] inputs,int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",EntryPoint="PeekMessageW")] static extern bool PeekMessage(out MessageData m,IntPtr h,uint min,uint max,uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,uint message,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
        public int Retries,Recovered;
        static bool NoChord(){
            foreach(int key in CheckKeys)if(GetAsyncKeyState(key)<0)return false;
            return true;
        }
        static bool IsEligible(IntPtr h){
            return Win.IsWindow(h) && Win.IsWindowVisible(h) && Win.IsWindowEnabled(h)
                && !Win.Cloaked(h) && Win.CanSwitchTo(h);
        }
        static void SyncWithWindow(IntPtr h){
            // The target's queue may not have processed the activation yet.
            IntPtr result;
            SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0x23,38,out result);
        }
        static bool Confirm(IntPtr from,IntPtr to,bool accepted){
            if(Win.GetForegroundWindow()==to)return true;
            SyncWithWindow(to);
            var t=Stopwatch.StartNew();
            for(;;){
                var front=Win.GetForegroundWindow();
                if(front==to)return true;
                if(front!=IntPtr.Zero && (front!=from || !accepted))return false;
                if(t.ElapsedMilliseconds>=55)return false;
                Thread.Sleep(1);
            }
        }
        bool OwnHotkey(IntPtr from){
            if(IntPtr.Size!=8 || !NoChord() || Win.GetForegroundWindow()!=from)return false;
            if(Handle==IntPtr.Zero)CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
            if(!Win.RegisterHotKey(Handle,InternalId,0x4000,InternalKey))return false;
            try{
                if(!NoChord() || Win.GetForegroundWindow()!=from)return false;
                // Both events in a single batch. Only send when this dedicated
                // message-only window holds the shortcut, never to run a command.
                uint count=SendInput(2,new[]{Down,Up},40);
                if(count==1)SendInput(1,new[]{Up},40);
                if(count!=2)return false;
                var t=Stopwatch.StartNew();
                do{
                    MessageData m;
                    if(PeekMessage(out m,Handle,Hotkey,Hotkey,1) && m.wparam.ToInt32()==InternalId)
                        return Win.GetForegroundWindow()==from;
                    if(Win.GetForegroundWindow()!=from)return false;
                    Thread.Sleep(1);
                }while(t.ElapsedMilliseconds<45);
                return false;
            }finally{
                Win.UnregisterHotKey(Handle,InternalId);
            }
        }
        public bool Commit(IntPtr from,IntPtr to){
            if(from==to || !IsEligible(to) || Win.GetForegroundWindow()!=from)return false;
            if(Win.IsIconic(to)){
                Win.ShowWindowAsync(to,9);SyncWithWindow(to);
                if(Win.GetForegroundWindow()==to)return true;
                if(Win.GetForegroundWindow()!=from)return false;
            }
            if(Confirm(from,to,Win.SetForegroundWindow(to)))return true;
            if(Win.GetForegroundWindow()!=from || !IsEligible(to))return false;
            Retries++;
            if(!OwnHotkey(from) || !IsEligible(to) || Win.GetForegroundWindow()!=from)
                return Win.GetForegroundWindow()==to;
            if(!Confirm(from,to,Win.SetForegroundWindow(to)))return false;
            Recovered++;
            return true;
        }
        public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
}
