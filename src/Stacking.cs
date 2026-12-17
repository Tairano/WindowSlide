using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WindowSlide
{
    // Only committed navigation changes the desktop. Bring the page's top
    // member to the foreground once, then place its siblings directly behind it.
    internal static class Stacking
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,uint message,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
        const int KeepGeometry=0x0001|0x0002|0x0010|0x0200|0x4000; // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER | ASYNCWINDOWPOS

        static bool Available(IntPtr h){
            return Win.IsWindow(h) && Win.IsWindowVisible(h) && Win.IsWindowEnabled(h)
                && !Win.IsIconic(h) && !Win.Cloaked(h) && !Win.Topmost(h);
        }
        public static bool Ready(IList<IntPtr> page){
            if(page.Count==0)return false;
            if(page.Count==1)return Win.IsWindow(page[0]);
            foreach(IntPtr h in page)if(!Available(h) || !Win.CanSwitchTo(h))return false;
            return true;
        }
        public static bool InOrder(WindowOrder order,IList<IntPtr> page){
            int index=0;
            Win.EnumWindows(delegate(IntPtr h,IntPtr data){
                if(!order.Known(h) || !Win.IsWindowVisible(h) || Win.IsIconic(h) || Win.Topmost(h))return true;
                if(h!=page[index])return false;
                index++;
                return index<page.Count;
            },IntPtr.Zero);
            return index==page.Count;
        }
        public static bool Restore(WindowOrder order,IList<IntPtr> page){
            if(page.Count<=1)return true;
            if(Win.GetForegroundWindow()!=page[0] || !Ready(page))return false;
            if(InOrder(order,page))return true;
            // No minimize, no focus hopping through individual windows, and
            // never use HWND_TOPMOST. Wait only briefly for other UI threads.
            var watch=Stopwatch.StartNew();
            for(int i=1;i<page.Count;i++){
                var above=page[i-1];var h=page[i];
                if(Win.GetForegroundWindow()!=page[0] || !Available(above) || !Available(h))return false;
                if(!Win.SetWindowPos(h,above,0,0,0,0,KeepGeometry))return false;
                if(watch.ElapsedMilliseconds<48){
                    IntPtr ignored;SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0x23,15,out ignored);
                }
            }
            do{
                if(Win.GetForegroundWindow()!=page[0])return false;
                if(InOrder(order,page))return true;
                if(watch.ElapsedMilliseconds>=68)return false;
                Thread.Sleep(2);
            }while(true);
        }
    }
}
