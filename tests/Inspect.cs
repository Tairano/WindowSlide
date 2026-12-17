using System;
using System.Collections.Generic;
using System.Windows.Forms;
using WindowSlide;
class Inspect {
 [STAThread] static void Main(string[] args){
 Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
 using(Form host=new Form()){
    Console.WriteLine("Screen bounds "+Screen.PrimaryScreen.Bounds+" work "+Screen.PrimaryScreen.WorkingArea);
    var front=Win.GetForegroundWindow();
    var screen=Screen.FromHandle(front);
    var area=Win.Bounds(front).Contains(screen.Bounds)?screen.Bounds:screen.WorkingArea;
    var z=new List<IntPtr>();var roots=new HashSet<IntPtr>();var minimized=new List<IntPtr>();
    var names=new Dictionary<IntPtr,string>();
    bool admin=Array.IndexOf(args,"--admin-layout")>=0 || Win.Elevated;
    Win.EnumWindows(delegate(IntPtr h,IntPtr extra){
        if(!Win.IsApp(h,false))return true;
        uint pid;Win.GetWindowThreadProcessId(h,out pid);
        string name=System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;
        Win.Rect r;Win.GetWindowRect(h,out r);IntPtr th;Win.PixelSize sz;string size="?";
        if(Win.DwmRegisterThumbnail(host.Handle,h,out th)==0){
          if(Win.DwmQueryThumbnailSourceSize(th,out sz)==0)size=sz.W+"x"+sz.H;
          Win.DwmUnregisterThumbnail(th);
        }
        int target=Win.WindowElevation(h);
        if(Screen.FromHandle(h).DeviceName==screen.DeviceName && (h==front || Win.Allowed(target,admin))){
            names[h]=name;
            bool full=Win.IsPageBase(h,area);
            if(Win.IsIconic(h)){if(full)minimized.Add(h);}
            else if((h==front || !Win.Topmost(h)) && area.IntersectsWith(Win.Bounds(h))){
                z.Add(h);if(full)roots.Add(h);
            }
        }
        Console.WriteLine("{0} {1} {2} dpi {3}, W{4} D{5} texture {6}, standard={7}, administrator={8}",h,name,Win.IsIconic(h)?"min":Win.IsZoomed(h)?"max":"normal",Win.GetDpiForWindow(h),r.AsRect(),Win.Bounds(h),size,Win.Allowed(target,false),Win.Allowed(target,true));
        return true;
    },IntPtr.Zero);
    var desktop=Win.GetShellWindow();
    names[desktop]="Desktop";
    if(Win.ShellFocus(front,desktop))front=desktop;
    if(z.Contains(front) || front==desktop){
        if(front!=desktop){z.Remove(front);z.Insert(0,front);}
        var plan=new WindowOrder{Area=area};
        plan.Plan(front,z,roots,minimized,desktop);
        Console.WriteLine("Fresh "+(admin?"administrator":"standard")+" layout, "+plan.Windows+" windows, "+plan.Count+" pages");
        for(int pos=1;pos<=plan.Count;pos++){
            var group=new List<string>();
            foreach(var h in plan.PageAt(pos))group.Add(names[h]);
            Console.WriteLine("Page "+pos+" (front to back): "+string.Join(" + ",group));
        }
    }
 }}
}
