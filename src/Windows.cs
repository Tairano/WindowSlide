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
            if(GetWindow(h,4)!=IntPtr.Zero && (ex&0x00040000)==0)return false;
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

    // A page is identified by the full-size window underneath its ordinary windows.
    // Page order is independent of Z order. The latter is used only inside a page.
    internal sealed class WindowOrder
    {
        readonly List<IntPtr> order=new List<IntPtr>();
        readonly Dictionary<IntPtr,IntPtr> home=new Dictionary<IntPtr,IntPtr>();
        readonly Dictionary<IntPtr,List<IntPtr>> pages=new Dictionary<IntPtr,List<IntPtr>>();
        readonly List<IntPtr> visible=new List<IntPtr>();
        readonly List<IntPtr> desktopLayers=new List<IntPtr>();
        readonly HashSet<IntPtr> parked=new HashSet<IntPtr>();
        public readonly List<IntPtr> Stack=new List<IntPtr>();
        public IntPtr Origin,Next,Previous;
        public Rectangle Area;
        public int Skipped { get; private set; }
        public bool Windowed { get; private set; }
        public bool ElevatedOrigin { get; private set; }
        public bool AllowSelf=false;
        public int Position {get;private set;}
        public int Count {get{return order.Count;}}
        public int Windows {get{return home.Count-(Shell==IntPtr.Zero?0:1);}}
        public int Members {get{return Position<1 || Position>Count?0:order[Position-1]==Shell?desktopLayers.Count-1:pages[order[Position-1]].Count;}}
        internal IList<IntPtr> PageAt(int position){var key=order[position-1];return (key==Shell?desktopLayers:pages[key]).AsReadOnly();}
        public int FullScreenPages {get;private set;}
        public int ExcludedMinimized {get;private set;}

        public readonly DesktopPage Desktop=new DesktopPage();
        public IntPtr Shell {get;private set;}
        public string Monitor {get;private set;}
        public bool IsDesktopPage(IntPtr h){
            IntPtr root;
            return Shell!=IntPtr.Zero && (h==Shell || (home.TryGetValue(h,out root) && root==Shell));
        }
        public bool IsBase(IntPtr h){return pages.ContainsKey(h) && h!=Shell;}
        public bool HasFocus(){
            var fg=Win.GetForegroundWindow();
            return Origin==Shell && Shell!=IntPtr.Zero?Win.ShellFocus(fg,Shell):fg==Origin;
        }
        public bool Collect(){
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
            Windowed=!onShell && !bases.Contains(front);
            return Plan(front,Stack,bases,minimized,desktop,retained);
        }
        internal bool Plan(IntPtr front,List<IntPtr> stack,HashSet<IntPtr> roots,List<IntPtr> minimized,IntPtr desktop,HashSet<IntPtr> retained=null){
            var z=new List<IntPtr>(stack);
            var bases=new HashSet<IntPtr>(roots);
            Shell=desktop;
            desktopLayers.Clear();parked.Clear();
            if(retained!=null)parked.UnionWith(retained);
            if(Shell!=IntPtr.Zero){
                // The shell is the final background in the Z order but always
                // the first page. A page may consist of just the desktop icons.
                // The desktop exposes every unminimized small window. Members
                // of an app page keep their association for the reverse swipe.
                foreach(var h in stack)if(!roots.Contains(h))desktopLayers.Add(h);
                desktopLayers.Add(Shell);
                z.Add(Shell);bases.Add(Shell);
                order.Remove(Shell);order.Insert(0,Shell);
            }
            if(retained!=null)Desktop.Append(Monitor,z,bases,retained);
            return Group(front,z,bases,minimized);
        }

        // Input is front-to-back. A small window on the currently visible page
        // follows its actual background. Covered windows remember their previous
        // page so that raising a different page never moves them to that page.
        internal bool Group(IntPtr front,List<IntPtr> stack,HashSet<IntPtr> roots,List<IntPtr> minimized){
            if(stack.Count==0 || !stack.Contains(front))return false;
            var bases=new List<IntPtr>();
            foreach(var h in stack)if(roots.Contains(h))bases.Add(h);
            FullScreenPages=bases.Count+minimized.Count-(Shell==IntPtr.Zero?0:1);
            // With only floating windows there is one desktop group, not a page per app.
            bool desk=bases.Count==0;
            bool onDesktop=Shell!=IntPtr.Zero && (front==Shell || bases[0]==Shell);
            if(desk){
                IntPtr baseWindow=stack[stack.Count-1];
                foreach(var existing in order)if(stack.Contains(existing)){baseWindow=existing;break;}
                bases.Add(baseWindow);
            }
            var live=new HashSet<IntPtr>(bases);
            int limit=desk?stack.Count-1:stack.IndexOf(bases[0]);
            visible.Clear();
            for(int i=0;i<=limit;i++)visible.Add(stack[i]);
            var owner=new Dictionary<IntPtr,IntPtr>();
            IntPtr below=bases[bases.Count-1];
            for(int i=stack.Count-1;i>=0;i--){
                IntPtr h=stack[i],old;
                if(!desk && roots.Contains(h))below=h;
                if(desk)owner[h]=bases[0];
                else if(roots.Contains(h))owner[h]=h;
                else if(home.TryGetValue(h,out old) && live.Contains(old) && (i>limit || (onDesktop && parked.Contains(old))))owner[h]=old;
                else owner[h]=below;
            }
            foreach(var h in minimized)if(h!=IntPtr.Zero && !live.Contains(h))bases.Add(h);
            order.RemoveAll(delegate(IntPtr h){return !bases.Contains(h);});
            foreach(var h in bases)if(!order.Contains(h))order.Add(h);
            pages.Clear();home.Clear();
            foreach(var h in order)pages[h]=new List<IntPtr>();
            foreach(var h in stack){
                var root=owner[h];home[h]=root;
                if(desk || h!=root)pages[root].Add(h);
            }
            // Keep each background behind the windows that belong to it.
            foreach(var h in order){
                if(!desk || !live.Contains(h))pages[h].Add(h);
                home[h]=h;
            }
            Origin=front;
            int index=order.IndexOf(onDesktop?Shell:home[front]);
            Position=index+1;
            Previous=index>0?Destination(order[index-1]):IntPtr.Zero;
            Next=index>=0 && index+1<order.Count?Destination(order[index+1]):IntPtr.Zero;
            return index>=0 && order.Count>=2;
        }
        // A floating window can be the current foreground on the desktop and
        // the top layer of a parked page. Use a distinct handle for navigation.
        IntPtr Destination(IntPtr key){
            if(key==Shell || parked.Contains(key))return key;
            return pages[key][0];
        }
        public bool WasParked(IntPtr h){return parked.Contains(h);}
        internal bool Arrange(IntPtr front,List<IntPtr> opened){
            return Group(front,opened,new HashSet<IntPtr>(opened),new List<IntPtr>());
        }
        public IList<IntPtr> Layers(IntPtr selected){
            if(selected==Shell && Shell!=IntPtr.Zero)return desktopLayers;
            if(selected==Origin && visible.Count>0)return visible;
            IntPtr key;
            if(home.TryGetValue(selected,out key))return pages[key];
            return new IntPtr[]{selected};
        }
        public bool Known(IntPtr h){return home.ContainsKey(h);}
        public void Note(IntPtr foreground){
            IntPtr key;
            if(home.TryGetValue(foreground,out key))Position=order.IndexOf(key)+1;
        }
    }
}
