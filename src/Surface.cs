using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowSlide
{
    // DWM clips and displays live window surfaces during a gesture.
    internal sealed class Layer:IDisposable
    {
        IntPtr handle;
        Rectangle mapped;
        Win.PixelSize size;
        bool visible;
        public IntPtr Source{get;private set;}
        uint pid;
        public bool Matches(IntPtr window){
            uint current;
            return window==Source && Win.GetWindowThreadProcessId(window,out current)!=0 && current==pid;
        }
        public bool Hide(){
            if(!visible)return handle!=IntPtr.Zero;
            var off=new Win.ThumbProps{Flags=8,Visible=0};
            if(Win.DwmUpdateThumbnailProperties(handle,ref off)!=0)return false;
            visible=false;return true;
        }
        internal bool Bind(IntPtr parent,IntPtr window,Rectangle region,Rectangle saved)
        {
            Source=window;
            if(Win.GetWindowThreadProcessId(window,out pid)==0)return false;
            if(handle==IntPtr.Zero && Win.DwmRegisterThumbnail(parent,window,out handle)!=0)return false;
            if(Win.DwmQueryThumbnailSourceSize(handle,out size)!=0 || size.W<=1 || size.H<=1){Dispose();return false;}
            Win.Rect outer;
            if(!Win.GetWindowRect(window,out outer)){Dispose();return false;}
            var a=outer.AsRect();var b=Win.Bounds(window);
            if(!saved.IsEmpty)a=saved;
            if(Win.IsIconic(window) && saved.IsEmpty){
                double scale=Math.Min(1,Math.Min(region.Width/(double)size.W,region.Height/(double)size.H));
                int w=(int)(size.W*scale),h=(int)(size.H*scale);
                mapped=new Rectangle((region.Width-w)/2,(region.Height-h)/2,w,h);
            }else{
                // DwmQueryThumbnailSourceSize excludes invisible sizing borders but
                // rcSource uses the full GetWindowRect origin. Offset before clipping.
                var r=a;
                if(r.Width>0 && r.Height>0 && Math.Abs(r.Width-size.W)<=96 && Math.Abs(r.Height-size.H)<=96){
                    size.W=r.Width;size.H=r.Height;
                }else r=b;
                mapped=new Rectangle(r.X-region.Left,r.Y-region.Top,r.Width,r.Height);
            }
            if(mapped.Width<=0 || mapped.Height<=0){Dispose();return false;}
            return true;
        }
        public bool Place(int dx,Rectangle view,int pageWidth)
        {
            if(handle==IntPtr.Zero)return false;
            Rectangle dest=mapped;dest.Offset(dx,0);
            var cropped=Rectangle.Intersect(Rectangle.Intersect(dest,view),new Rectangle(dx,0,pageWidth,view.Height));
            return Project(dest,cropped,cropped);
        }
        public bool Preview(Rectangle frame,Size area){
            var clip=Rectangle.Intersect(mapped,new Rectangle(Point.Empty,area));
            if(clip.Width<1 || clip.Height<1)return Hide();
            double x=frame.Width/(double)area.Width,y=frame.Height/(double)area.Height;
            var target=Rectangle.FromLTRB(frame.Left+(int)Math.Round(x*clip.Left),frame.Top+(int)Math.Round(y*clip.Top),
                frame.Left+(int)Math.Round(x*clip.Right),frame.Top+(int)Math.Round(y*clip.Bottom));
            return Project(mapped,clip,target);
        }
        bool Project(Rectangle dest,Rectangle cropped,Rectangle target){
            if(target.Width<1 || target.Height<1)return Hide();
            int left=(int)Math.Round((cropped.Left-dest.Left)*(double)size.W/dest.Width);
            int top=(int)Math.Round((cropped.Top-dest.Top)*(double)size.H/dest.Height);
            int right=(int)Math.Round((cropped.Right-dest.Left)*(double)size.W/dest.Width);
            int bottom=(int)Math.Round((cropped.Bottom-dest.Top)*(double)size.H/dest.Height);
            var props=new Win.ThumbProps{Flags=31,Destination=new Win.Rect(target),
                Source=new Win.Rect(Rectangle.FromLTRB(left,top,Math.Min(size.W,Math.Max(left+1,right)),Math.Min(size.H,Math.Max(top+1,bottom)))),
                Alpha=255,Visible=1,ClientOnly=0};
            visible=true;
            return Win.DwmUpdateThumbnailProperties(handle,ref props)==0;
        }
        public void Dispose(){
            if(handle!=IntPtr.Zero){Win.DwmUnregisterThumbnail(handle);handle=IntPtr.Zero;}visible=false;
        }
    }

    // Keep at most two hidden DWM registrations, never a screenshot or a
    // desktop group. The OS owns the live pixels. Re-query geometry on reuse.
    internal sealed class PreviewCache
    {
        readonly List<Layer> idle=new List<Layer>(2);
        public int Hits;
        public int Count{get{return idle.Count;}}
        public void Trim(WindowOrder order){
            for(int i=idle.Count-1;i>=0;i--){
                var layer=idle[i];
                if(order.IsBase(layer.Source) && layer.Matches(layer.Source))continue;
                layer.Dispose();idle.RemoveAt(i);
            }
        }
        public Layer Take(IntPtr h){
            int i=idle.FindIndex(layer=>layer.Matches(h));
            if(i<0)return null;
            var result=idle[i];idle.RemoveAt(i);return result;
        }
        public void Return(Layer layer){
            if(!layer.Hide()){layer.Dispose();return;}
            if(idle.Count==2){idle[0].Dispose();idle.RemoveAt(0);}
            idle.Add(layer);
        }
        public void Clear(){
            foreach(var layer in idle)layer.Dispose();
            idle.Clear();
        }
    }

    internal sealed class Scene : IDisposable
    {
        readonly List<Layer> layers=new List<Layer>();
        readonly PreviewCache cache;
        bool desktop;
        public Scene(PreviewCache previews){cache=previews;}
        public bool Setup(IntPtr host, IntPtr selected, WindowOrder order)
        {
            var stack=order.Layers(selected);
            var area=order.Area;
            // DWM thumbnails registered last are on top.
            for(int i=stack.Count-1;i>=0;i--){
                var h=stack[i];
                var saved=order.Desktop.SavedBounds(h);
                Layer layer=cache==null?null:cache.Take(h);
                if(layer!=null){
                    if(layer.Bind(host,h,area,saved)){cache.Hits++;layers.Add(layer);continue;}
                    layer.Dispose();
                }
                layer=new Layer();
                if(layer.Bind(host,h,area,saved)){layers.Add(layer);continue;}
                layer.Dispose();
                if(h==order.Shell && h!=IntPtr.Zero)desktop=true;
                else {Dispose();return false;}
            }
            return layers.Count>0 || desktop;
        }
        public void Preview(Rectangle frame,Size area){
            foreach(var layer in layers)layer.Preview(frame,area);
        }
        public bool Draw(int offset,Rectangle view)
        {
            foreach(var layer in layers)if(!layer.Place(offset,view,view.Width))return false;
            return layers.Count>0 || desktop;
        }
        public void Dispose(){
            foreach(var layer in layers){
                if(cache==null)layer.Dispose();else cache.Return(layer);
            }
            layers.Clear();desktop=false;
        }
    }

    internal sealed class Surface : Form
    {
        Scene current,other;
        readonly PreviewCache cache=new PreviewCache();
        readonly Stopwatch idle=new Stopwatch();
        public bool AfterIdle{get;private set;}
        public int PreviewHits{get{return cache.Hits;}}
        public int CachedPreviews{get{return cache.Count;}}
        public void ClearCache(){cache.Clear();}
        WindowOrder order;
        int side,space;
        const int TransparentLayer=0x00080020; // WS_EX_LAYERED | WS_EX_TRANSPARENT
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint color,byte opacity,uint flags);
        const int NativeMotion=245, MaxCover=700;
        readonly Timer settle=new Timer();
        readonly Stopwatch waiting=new Stopwatch();
        Task<bool> paint;
        IntPtr restoring,focus;
        uint owner;
        static int sampling;
        public int PaintRetries,PaintTimeouts,CopyFailures;
        Rectangle view;
        public IntPtr Target{get;private set;}
        public int LastOffset{get;private set;}
        public bool AtEdge{get{return current!=null && Target==IntPtr.Zero;}}
        public double DisplayedProgress{get;private set;}
        public static double Resist(double signed){
            double clamped=Math.Min(1,Math.Max(-1,signed));
            const double limit=.05;
            return clamped*limit/(limit+Math.Abs(clamped));
        }
        public Action Settled{get;set;}
        public Surface(){
            settle.Tick+=delegate{ReleaseIfReady();if(!Visible && Settled!=null)Settled();};
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;Text="WindowSlide Transition";
            BackColor=Color.FromArgb(9,12,28);
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|ControlStyles.UserPaint,true);
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000088|TransparentLayer;return cp;}
        }
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            if(!SetLayeredWindowAttributes(Handle,0,255,2))throw new InvalidOperationException("Cannot configure the slide surface.");
            int yes=1;
            Win.DwmSetWindowAttribute(Handle,3,ref yes,4);
            Win.DwmSetWindowAttribute(Handle,33,ref yes,4);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(!holding)e.Graphics.Clear(BackColor);
        }
        bool Other(int direction){
            IntPtr target=direction>0?order.Next:order.Previous;
            if(other!=null && target==Target){side=direction;return true;}
            if(other!=null)other.Dispose();
            other=null;side=direction;Target=target;
            if(target==IntPtr.Zero)return true;
            other=new Scene(order.IsBase(target)?cache:null);
            return other.Setup(Handle,target,order);
        }
        void Begin(WindowOrder group){
            End();
            order=group;
            cache.Trim(group);
            AfterIdle=!idle.IsRunning || idle.ElapsedMilliseconds>=5000;
            var r=group.Area;
            Bounds=r;view=new Rectangle(0,0,r.Width,r.Height);
            space=Math.Max(12,(int)(Win.GetDpiForWindow(Handle)*.13));
            current=new Scene(group.IsBase(group.Origin)?cache:null);
        }
        void ShowOverlay(){
            Show();
            var r=order.Area;
            Win.SetWindowPos(Handle,new IntPtr(-1),r.Left,r.Top,r.Width,r.Height,0x0010|0x0040);
            Update();
        }
        public bool CoverDesktop(WindowOrder group){
            Begin(group);
            Target=group.Shell;
            if(!current.Setup(Handle,Target,group) || !current.Draw(0,view)){End();return false;}
            ShowOverlay();Win.DwmFlush();
            return true;
        }
        public bool Prepare(WindowOrder group,int direction){
            Begin(group);
            if(!current.Setup(Handle,order.Origin,order) || !Other(direction)){End();return false;}
            if(!MoveTo(0)){End();return false;}
            return true;
        }
        public bool MoveTo(double signed,bool releasingEdge=false){
            if(current==null || order==null)return false;
            if(signed!=0 && Math.Sign(signed)!=side && !Other(Math.Sign(signed)))return false;
            int span=view.Width+space;
            DisplayedProgress=AtEdge && !releasingEdge?Resist(signed):Math.Min(1,Math.Max(-1,signed));
            LastOffset=(int)Math.Round(-DisplayedProgress*span);
            if(!current.Draw(LastOffset,view))return false;
            if(other!=null && !other.Draw(LastOffset+side*span,view))return false;
            if(!Visible && Math.Abs(LastOffset)>1)ShowOverlay();
            return true;
        }
        // DWM can continue a native minimize/restore animation after IsIconic
        // has changed. Leave the final live page over it briefly, click-through.
        // A new swipe replaces it immediately. System animation settings stay intact.
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr h,int x,int y);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr source,int sx,int sy,uint operation);
        bool holding,checkPaint;
        // A minimized application may briefly repaint in white during restore.
        // Keep the already composed last frame on the overlay until the app repaints.
        public bool HoldFinalFrame(){
            if(CopyFinalFrame())return true;
            Win.DwmFlush();
            if(CopyFinalFrame())return true;
            CopyFailures++;return false;
        }
        static bool NearWhite(uint rgb){return (rgb&0xf8f8f8)==0xf8f8f8;}
        bool CopyFinalFrame(){
            if(!Visible || other==null || Math.Abs(DisplayedProgress)<1 || Bounds!=order.Area)return false;
            IntPtr dc=GetDC(Handle),screen=GetDC(IntPtr.Zero);
            try{
                if(dc==IntPtr.Zero || screen==IntPtr.Zero)return false;
                if(!BitBlt(dc,0,0,view.Width,view.Height,screen,order.Area.Left,order.Area.Top,0x40CC0020))return false;
                // When the preview itself is white, that is already the expected result.
                checkPaint=!NearWhite(GetPixel(dc,16,16)) || !NearWhite(GetPixel(dc,68,42))
                    || !NearWhite(GetPixel(dc,36,112));
            }finally{
                if(dc!=IntPtr.Zero)ReleaseDC(Handle,dc);
                if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
            }
            holding=true;
            other.Dispose();
            Win.DwmFlush();
            return true;
        }
        // A thumbnail can go white after activation even when IsIconic is false.
        // Check a small client tile in memory, only for a pending handoff. Never
        // block gestures waiting on another process or queue up capture work.
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        static bool FreshPaint(IntPtr h,uint pid){
            try{
                uint actual,affinity;
                if(Win.GetWindowThreadProcessId(h,out actual)==0 || actual!=pid ||
                    !Win.IsWindowVisible(h) || Win.IsIconic(h) || Win.Cloaked(h) ||
                    !Win.GetWindowDisplayAffinity(h,out affinity) || affinity!=0)return true;
                using(var tile=new Bitmap(96,144)){
                    using(var g=Graphics.FromImage(tile)){
                        var dc=g.GetHdc();
                        try{if(!PrintWindow(h,dc,3))return true;} // client area, including composited content
                        finally{g.ReleaseHdc(dc);}
                    }
                    int white=0;
                    for(int y=8;y<144;y+=16)for(int x=8;x<96;x+=16){
                        var c=tile.GetPixel(x,y);
                        if(c.R>=248 && c.G>=248 && c.B>=248)white++;
                    }
                    return white<52; // Retry only for an almost completely blank tile.
                }
            }catch(Exception){return true;}
            finally{System.Threading.Interlocked.Exchange(ref sampling,0);}
        }
        public void Settle(){
            if(!Visible || current==null){End();return;}
            focus=Win.GetForegroundWindow();
            if(checkPaint){
                restoring=Target;
                Win.GetWindowThreadProcessId(restoring,out owner);
            }
            waiting.Restart();settle.Interval=NativeMotion;settle.Start();
        }
        void ReleaseIfReady(){
            if(!checkPaint || focus!=Win.GetForegroundWindow() || !Win.IsWindow(restoring)){End();return;}
            if(waiting.ElapsedMilliseconds>=MaxCover){PaintTimeouts++;End();return;}
            if(paint!=null){
                if(!paint.IsCompleted)return;
                if(paint.Status!=TaskStatus.RanToCompletion || paint.Result){End();return;}
                PaintRetries++;
            }
            if(System.Threading.Interlocked.CompareExchange(ref sampling,1,0)!=0){End();return;}
            IntPtr h=restoring;uint pid=owner;
            paint=Task.Run(()=>FreshPaint(h,pid));
            settle.Interval=32;
        }
        public void End(){
            settle.Stop();waiting.Reset();paint=null;checkPaint=false;restoring=focus=IntPtr.Zero;owner=0;
            if(Visible){Hide();idle.Restart();}
            if(holding){holding=false;Invalidate();}
            if(current!=null)current.Dispose();if(other!=null)other.Dispose();
            current=other=null;order=null;Target=IntPtr.Zero;LastOffset=0;DisplayedProgress=0;
        }
        protected override void Dispose(bool disposing){if(disposing){End();ClearCache();settle.Dispose();}base.Dispose(disposing);}
    }
}
