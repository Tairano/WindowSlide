using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WindowSlide
{
    internal static class Win
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect {
            public int L,T,R,B;
            public Rect(Rectangle r){L=r.Left; T=r.Top; R=r.Right; B=r.Bottom;}
            public Rectangle AsRect(){return Rectangle.FromLTRB(L,T,R,B);}
        }
        [StructLayout(LayoutKind.Sequential)] internal struct PixelSize{public int W,H;}
        [StructLayout(LayoutKind.Sequential)] internal struct ThumbProps {
            public uint Flags;public Rect Destination,Source;
            public byte Alpha;
            public int Visible,ClientOnly;
        }
        public delegate bool EnumCallback(IntPtr h,IntPtr extra);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumCallback callback,IntPtr param);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [StructLayout(LayoutKind.Sequential)]
        struct Placement {
            public uint Length,Flags,Show;
            public int MinX,MinY,MaxX,MaxY;
            public Rect Normal;
        }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
        public static bool IsPageBase(IntPtr h,Rectangle area){
            var cover=area;cover.Inflate(-3,-3);
            if(!IsIconic(h))return IsZoomed(h)||Bounds(h).Contains(cover);
            var p=new Placement{Length=(uint)Marshal.SizeOf(typeof(Placement))};
            if(!GetWindowPlacement(h,ref p))return false;
            // A minimized normal window must never be restored as a result of paging.
            return (p.Flags&2)!=0 || (p.Normal.R-p.Normal.L>=cover.Width && p.Normal.B-p.Normal.T>=cover.Height);
        }
        public static bool Topmost(IntPtr h){return (GetWindowLong(h,-20)&8)!=0;}
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h,int cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect rect);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        public static bool ShellFocus(IntPtr h,IntPtr shell){
            if(h==IntPtr.Zero || shell==IntPtr.Zero)return false;
            if(h==shell)return true;
            uint a,b;
            if(GetWindowThreadProcessId(h,out a)==0 || GetWindowThreadProcessId(shell,out b)==0 || a!=b)return false;
            string cls=ClassOf(h);
            return cls=="WorkerW" || cls=="Progman" || cls=="SHELLDLL_DefView" || cls=="SysListView32";
        }
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h,int how);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int how);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] public static extern bool GetWindowDisplayAffinity(IntPtr h,out uint affinity);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h,StringBuilder name,int maxCount);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr order,int x,int y,int w,int height,int flags);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect rect,int cb);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int val,int cb);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int cb);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr source,out IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out PixelSize size);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref ThumbProps props);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token,int info,out int value,int length,out int used);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        // Query only. A normal instance skips elevated destinations. A user-approved
        // administrator instance can also switch into elevated applications.
        public static readonly bool Elevated=ProcessElevation(GetCurrentProcessId())==1;
        static int ProcessElevation(uint pid){
            IntPtr process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if(process==IntPtr.Zero)return -1;
            IntPtr token=IntPtr.Zero;
            try{
                if(!OpenProcessToken(process,8,out token))return -1; // TOKEN_QUERY
                int elevated,used;
                if(!GetTokenInformation(token,20,out elevated,4,out used) || used!=4)return -1;
                return elevated==0?0:1;
            }finally{
                if(token!=IntPtr.Zero)CloseHandle(token);
                CloseHandle(process);
            }
        }
        public static int WindowElevation(IntPtr h){
            uint pid;
            if(GetWindowThreadProcessId(h,out pid)==0 || pid==0)return -1;
            return ProcessElevation(pid);
        }
        public static bool Allowed(int targetLevel,bool callerElevated){
            return targetLevel==0 || (targetLevel==1 && callerElevated);
        }
        public static bool CanSwitchTo(IntPtr h){return Allowed(WindowElevation(h),Elevated);}
        public static bool Cloaked(IntPtr h){int flag;return DwmGetWindowAttribute(h,14,out flag,4)==0 && flag!=0;}
        public static Rectangle Bounds(IntPtr h){
            Rect r;
            if(DwmGetWindowAttribute(h,9,out r,16)==0)return r.AsRect();
            return GetWindowRect(h,out r)?r.AsRect():Rectangle.Empty;
        }
        public static bool Activate(IntPtr h)
        {
            if(!IsWindow(h) || !IsWindowEnabled(h) || Cloaked(h))return false;
            if(IsIconic(h))ShowWindowAsync(h,9);
            SetForegroundWindow(h);
            return GetForegroundWindow()==h;
        }
        public static string ClassOf(IntPtr h){
            var sb=new StringBuilder(256);GetClassName(h,sb,sb.Capacity);return sb.ToString();
        }
        public static bool IsApp(IntPtr h,bool allowSelf)
        {
            if(h==IntPtr.Zero || !IsWindowVisible(h) || !IsWindowEnabled(h) || Cloaked(h))return false;
            int ex=GetWindowLong(h,-20);
            if((ex&0x08000080)!=0)return false; // NOACTIVATE or TOOLWINDOW
            var owner=GetWindow(h,4);
            if(owner!=IntPtr.Zero && ((ex&0x00040000)==0 || IsWindowVisible(owner)))return false;
            uint id;GetWindowThreadProcessId(h,out id);
            if(!allowSelf && id==GetCurrentProcessId())return false;
            string cls=ClassOf(h);
            switch(cls){
                case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
                case "Windows.UI.Core.CoreWindow":case "XamlExplorerHostIslandWindow":
                case "MultitaskingViewFrame":case "TaskSwitcherWnd":case "#32768":
                case "tooltips_class32":case "IME":case "MSCTFIME UI":return false;
            }
            if(GetWindowTextLength(h)==0 && (ex&0x00040000)==0)return false;
            if(!IsIconic(h)){
                var r=Bounds(h);if(r.Width<96 || r.Height<70)return false;
            }
            uint affinity;
            if(GetWindowDisplayAffinity(h,out affinity) && affinity!=0)return false;
            return true;
        }
    }

    // Only Explorer has layers. Every other page is exactly one full-size HWND.
    // Keep page order across changes in foreground and Z order.
    internal sealed class WindowOrder
    {
        readonly List<IntPtr> order=new List<IntPtr>();
        readonly List<IntPtr> desktopLayers=new List<IntPtr>();
        readonly HashSet<IntPtr> parked=new HashSet<IntPtr>();
        public readonly List<IntPtr> Stack=new List<IntPtr>();
        public IntPtr Origin,Next,Previous;
        public Rectangle Area;
        public int Skipped {get;private set;}
        public bool Windowed {get;private set;}
        public bool ElevatedOrigin {get;private set;}
        public bool AllowSelf=false;
        public int Position {get;private set;}
        public int Count {get{return order.Count;}}
        public int FullScreenPages {get{return Count-(Shell==IntPtr.Zero?0:1);}}
        public int Windows {get{return FullScreenPages+Math.Max(0,desktopLayers.Count-1);}}
        public int Members {get{return Position<1?0:order[Position-1]==Shell?desktopLayers.Count-1:1;}}
        public int ExcludedMinimized {get;private set;}
        public readonly DesktopPage Desktop=new DesktopPage();
        public IntPtr Shell {get;private set;}
        public string Monitor {get;private set;}
        public bool IsDesktopPage(IntPtr h){return desktopLayers.Contains(h);}
        public bool IsBase(IntPtr h){return h!=Shell && order.Contains(h);}
        public bool WasParked(IntPtr h){return parked.Contains(h);}
        internal IList<IntPtr> PageAt(int position){return Layers(order[position-1]);}
        public IList<IntPtr> Layers(IntPtr h){
            return IsDesktopPage(h)?(IList<IntPtr>)desktopLayers.AsReadOnly():new[]{h};
        }
        public bool HasFocus(){
            var fg=Win.GetForegroundWindow();
            return Origin==Shell && Shell!=IntPtr.Zero?Win.ShellFocus(fg,Shell):fg==Origin;
        }
        public bool Collect(bool allowSingle=false){
            IntPtr front=Win.GetForegroundWindow();
            IntPtr desktop=Win.GetShellWindow();
            if(!Win.IsWindowVisible(desktop))desktop=IntPtr.Zero;
            bool onShell=Win.ShellFocus(front,desktop);
            if(!onShell && (!Win.IsApp(front,AllowSelf) || Win.IsIconic(front)))return false;
            var display=onShell?Screen.FromPoint(Cursor.Position):Screen.FromHandle(front);
            Monitor=display.DeviceName;
            Area=display.WorkingArea;
            if(!onShell && Win.Bounds(front).Contains(display.Bounds))Area=display.Bounds;
            if(Area.Width<200 || Area.Height<120)return false;
            Stack.Clear();Skipped=ExcludedMinimized=0;
            ElevatedOrigin=!onShell && Win.WindowElevation(front)==1;
            Desktop.Refresh();
            var retained=new HashSet<IntPtr>();
            var bases=new HashSet<IntPtr>();
            var minimized=new List<IntPtr>();
            Win.EnumWindows(delegate(IntPtr h,IntPtr data){
                if(!Win.IsApp(h,AllowSelf))return true;
                bool parked=Desktop.SavedWindow(h);
                if(!parked && Screen.FromHandle(h).DeviceName!=Monitor)return true;
                if(h!=front && !Win.CanSwitchTo(h)){Skipped++;return true;}
                if(parked && Win.IsIconic(h)){retained.Add(h);return true;}
                bool root=Win.IsPageBase(h,Area);
                if(Win.IsIconic(h)){
                    if(root)minimized.Add(h);else ExcludedMinimized++;
                }else if(Area.IntersectsWith(Win.Bounds(h))){
                    if(Win.Topmost(h) && h!=front)return true;
                    if(root)bases.Add(h);
                    Stack.Add(h);
                }
                return true;
            },IntPtr.Zero);
            if(Win.GetForegroundWindow()!=front)return false;
            if(onShell)front=desktop;
            else{
                if(!Stack.Contains(front))return false;
                Stack.Remove(front);Stack.Insert(0,front);
            }
            return Plan(front,Stack,bases,minimized,desktop,retained) || (allowSingle && Position>0);
        }
        internal bool Plan(IntPtr front,List<IntPtr> stack,HashSet<IntPtr> roots,List<IntPtr> minimized,IntPtr desktop,HashSet<IntPtr> retained=null){
            Shell=desktop;
            desktopLayers.Clear();
            parked.Clear();
            var full=new List<IntPtr>();
            foreach(var h in stack){
                if(roots.Contains(h))full.Add(h);
                else if(Shell!=IntPtr.Zero)desktopLayers.Add(h);
            }
            if(retained!=null)Desktop.Append(Monitor,full,parked,retained);
            full.AddRange(minimized);
            if(Shell!=IntPtr.Zero)desktopLayers.Add(Shell);

            // Remove stale pages before appending new ones. Explorer may restart.
            order.RemoveAll(delegate(IntPtr h){return !full.Contains(h);});
            if(Shell!=IntPtr.Zero)order.Insert(0,Shell);
            foreach(var h in full)if(!order.Contains(h))order.Add(h);

            Origin=front;
            Windowed=front!=Shell && IsDesktopPage(front);
            Note(front);
            return Position>0 && Count>=2;
        }
        internal bool Arrange(IntPtr front,List<IntPtr> opened){
            return Plan(front,opened,new HashSet<IntPtr>(opened),new List<IntPtr>(),IntPtr.Zero);
        }
        public IntPtr KeyAt(int index){return order[index];}
        public void Note(IntPtr foreground){
            Position=order.IndexOf(IsDesktopPage(foreground)?Shell:foreground)+1;
            Previous=Position>1?order[Position-2]:IntPtr.Zero;
            Next=Position>0 && Position<Count?order[Position]:IntPtr.Zero;
        }
        // A drag changes only the order used for navigation. Identify the
        // current page by handle so it stays selected as its index moves.
        public bool Reorder(IntPtr key,int index){
            int from=order.IndexOf(key);
            if(Position<1 || from<0 || from==index || key==Shell || index<(Shell==IntPtr.Zero?0:1) || index>=Count)return false;
            var selected=order[Position-1];
            order.RemoveAt(from);
            order.Insert(index,key);
            Note(selected);
            return true;
        }
        // Direct selection can cross several pages in one transition.
        public int RouteTo(IntPtr key){
            int index=order.IndexOf(key);
            if(index<0 || Position<1 || index==Position-1)return 0;
            if(index<Position-1){Previous=key;return -1;}
            Next=key;return 1;
        }
    }
}
