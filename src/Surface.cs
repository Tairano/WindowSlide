using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowSlide
{
    // DWM clips and displays live window surfaces. No screenshots or pixel buffers of user windows.
    internal sealed class Layer:IDisposable
    {
        IntPtr handle;
        Rectangle mapped;
        Win.PixelSize size;
        bool visible;
        public bool Full;
        internal bool Bind(IntPtr parent,IntPtr window,Rectangle region,Rectangle saved)
        {
            if(Win.DwmRegisterThumbnail(parent,window,out handle)!=0)return false;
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
            Full=mapped.Contains(new Rectangle(0,0,region.Width,region.Height));
            return true;
        }
        public bool Place(int dx,Rectangle view,int pageWidth)
        {
            if(handle==IntPtr.Zero)return false;
            Rectangle dest=mapped;dest.Offset(dx,0);
            var cropped=Rectangle.Intersect(Rectangle.Intersect(dest,view),new Rectangle(dx,0,pageWidth,view.Height));
            if(cropped.Width<1 || cropped.Height<1){
                if(!visible)return true;
                visible=false;
                var off=new Win.ThumbProps{Flags=8,Visible=0};
                return Win.DwmUpdateThumbnailProperties(handle,ref off)==0;
            }
            int left=(int)Math.Round((cropped.Left-dest.Left)*(double)size.W/dest.Width);
            int top=(int)Math.Round((cropped.Top-dest.Top)*(double)size.H/dest.Height);
            int right=(int)Math.Round((cropped.Right-dest.Left)*(double)size.W/dest.Width);
            int bottom=(int)Math.Round((cropped.Bottom-dest.Top)*(double)size.H/dest.Height);
            var props=new Win.ThumbProps{Flags=31,Destination=new Win.Rect(cropped),
                Source=new Win.Rect(Rectangle.FromLTRB(left,top,Math.Min(size.W,Math.Max(left+1,right)),Math.Min(size.H,Math.Max(top+1,bottom)))),
                Alpha=255,Visible=1,ClientOnly=0};
            visible=true;
            return Win.DwmUpdateThumbnailProperties(handle,ref props)==0;
        }
        public void Dispose(){
            if(handle!=IntPtr.Zero){Win.DwmUnregisterThumbnail(handle);handle=IntPtr.Zero;}visible=false;
        }
    }

    internal sealed class Scene : IDisposable
    {
        readonly List<Layer> layers=new List<Layer>();
        bool desktop;
        public bool Setup(IntPtr host, IntPtr selected, WindowOrder order)
        {
            var stack=order.Layers(selected);
            var area=order.Area;
            // DWM thumbnails registered last are on top.
            for(int i=stack.Count-1;i>=0;i--){
                Layer layer=new Layer();
                if(layer.Bind(host,stack[i],area,order.Desktop.SavedBounds(stack[i])))layers.Add(layer);
                else if(stack[i]==order.Shell && order.Shell!=IntPtr.Zero)desktop=true;
                else {Dispose();return false;}
            }
            return layers.Count>0 || desktop;
        }
        public bool Draw(int offset,Rectangle view)
        {
            foreach(var layer in layers)if(!layer.Place(offset,view,view.Width))return false;
            return layers.Count>0 || desktop;
        }
        public void Dispose(){foreach(var layer in layers)layer.Dispose();layers.Clear();desktop=false;}
    }

    internal sealed class Surface : Form
    {
        Scene current,other;
        WindowOrder order;
        int side,space;
        const int TransparentLayer=0x00080020; // WS_EX_LAYERED | WS_EX_TRANSPARENT
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint color,byte opacity,uint flags);
        readonly Timer settle=new Timer{Interval=245};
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
        public Surface(){
            settle.Tick+=delegate{End();};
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
            other=new Scene();
            return other.Setup(Handle,target,order);
        }
        public bool Prepare(WindowOrder group,int direction){
            End();
            order=group;
            var r=group.Area;
            Bounds=r;view=new Rectangle(0,0,r.Width,r.Height);
            space=Math.Max(12,(int)(Win.GetDpiForWindow(Handle)*.13));
            current=new Scene();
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
            if(!Visible && Math.Abs(LastOffset)>1){
                Show();
                var r=order.Area;
                Win.SetWindowPos(Handle,new IntPtr(-1),r.Left,r.Top,r.Width,r.Height,0x0010|0x0040);
                Update();
            }
            return true;
        }
        // DWM can continue a native minimize/restore animation after IsIconic
        // has changed. Leave the final live page over it briefly, click-through.
        // A new swipe replaces it immediately. System animation settings stay intact.
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr source,int sx,int sy,uint operation);
        bool holding;
        // A minimized application may briefly repaint in white during restore.
        // Keep the already composed last frame in this window's drawing surface.
        // No buffers are retained in the application, and nothing is written to disk.
        public bool HoldFinalFrame(){
            if(!Visible || other==null || Math.Abs(DisplayedProgress)<1 || Bounds!=order.Area)return false;
            IntPtr dc=GetDC(Handle),screen=GetDC(IntPtr.Zero);
            try{
                if(dc==IntPtr.Zero || screen==IntPtr.Zero)return false;
                if(!BitBlt(dc,0,0,view.Width,view.Height,screen,order.Area.Left,order.Area.Top,0x40CC0020))return false;
            }finally{
                if(dc!=IntPtr.Zero)ReleaseDC(Handle,dc);
                if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
            }
            holding=true;
            other.Dispose();
            Win.DwmFlush();
            return true;
        }
        public void Settle(){
            if(!Visible || current==null || other==null){End();return;}
            settle.Start();
        }
        public void End(){
            settle.Stop();
            if(Visible)Hide();
            if(holding){holding=false;Invalidate();}
            if(current!=null)current.Dispose();if(other!=null)other.Dispose();
            current=other=null;order=null;Target=IntPtr.Zero;LastOffset=0;DisplayedProgress=0;
        }
        protected override void Dispose(bool disposing){if(disposing){End();settle.Dispose();}base.Dispose(disposing);}
    }
}
