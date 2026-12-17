using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using WindowSlide;
class Measure
{
    // Compare a single foreground window with its own zero-offset DWM preview in memory.
    // Only aggregate pixel offsets are printed. There is no file or clipboard output.
    sealed class Capture : IDisposable {
        public Bitmap B;
        Graphics G;
        public int W,H;
        public Capture(Rectangle r){W=r.Width;H=r.Height;B=new Bitmap(W,H,PixelFormat.Format32bppRgb);G=Graphics.FromImage(B);}
        public void Read(Rectangle r){G.CopyFromScreen(r.X,r.Y,0,0,r.Size,CopyPixelOperation.SourceCopy);}
        public void Dispose(){G.Dispose();B.Dispose();}
    }
    static unsafe void Check(Capture live,Capture snap,string when) {
        var r=new Rectangle(0,0,live.W,live.H);
        BitmapData a=live.B.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        BitmapData b=snap.B.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            Console.Write(when+" ");
            for(int k=0;k<5;k++){
                int y0=30+(live.H-60)*k/5,y1=30+(live.H-60)*(k+1)/5;
                int x0=50,x1=Math.Min(2360,live.W-50);
                long best=long.MaxValue,baseDiff=0;int bestX=0,bestY=0;
                for(int j=-22;j<=22;j++)for(int i=-19;i<=19;i++){
                    long diff=0;int n=0;
                    for(int y=y0;y<y1;y+=5){
                        var ar=(byte*)a.Scan0+y*a.Stride+1;
                        var br=(byte*)b.Scan0+(y+j)*b.Stride+1;
                        for(int x=x0;x<x1;x+=15){
                            int p=ar[4*x],q=br[4*(x+i)];
                            diff+=Math.Abs(p-q);n++;
                        }
                    }
                    diff=diff*100/n;
                    if(i==0 && j==0)baseDiff=diff;
                    if(diff<best){best=diff;bestX=i;bestY=j;}
                }
                Console.Write("{0}:{1}/{2} ({3:F2}>{4:F2}) ",k,bestX,bestY,baseDiff/100.0,best/100.0);
            }
            Console.Write("edges ");
            for(int e=0;e<4;e++){
                long delta=0,count=0;
                int endX=e==0?18:live.W, endY=e==2?18:live.H;
                for(int y=e==3?live.H-18:0;y<endY;y++){
                    var ar=(byte*)a.Scan0+y*a.Stride;
                    var br=(byte*)b.Scan0+y*b.Stride;
                    for(int x=e==1?live.W-18:0;x<endX;x++){
                        for(int j=0;j<3;j++)delta+=Math.Abs(ar[4*x+j]-br[4*x+j]);
                        count+=3;
                    }
                }
                Console.Write("{0:F2} ",delta/(double)count);
            }
            Console.WriteLine();
        }finally{live.B.UnlockBits(a);snap.B.UnlockBits(b);}
    }
    [STAThread] static int Main(string[] args){
        if(args.Length!=2 || args[0]!="--process" || string.IsNullOrWhiteSpace(args[1])){
            Console.WriteLine("Usage: Align.exe --process <foreground-process-name-without-extension>");
            Console.WriteLine("Compares the selected maximized window with its DWM preview in memory.");return 2;
        }
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var order=new WindowOrder();if(!order.Collect())return 2;
        uint process;Win.GetWindowThreadProcessId(order.Origin,out process);
        var pn=Process.GetProcessById((int)process).ProcessName;
        if(!string.Equals(pn,args[1],StringComparison.OrdinalIgnoreCase)){
            Console.WriteLine("The foreground application does not match the requested process.");return 2;
        }
        Rectangle w=order.Area;
        if(!Win.IsZoomed(order.Origin)){Console.WriteLine("Needs maximized window");return 2;}
        using(var live=new Capture(w))using(var early=new Capture(w))using(var later=new Capture(w))using(var view=new Surface()){
            IntPtr hwnd=view.Handle;
            Application.DoEvents();Win.DwmFlush();
            if(Win.GetForegroundWindow()!=order.Origin)return 3;
            live.Read(w);
            var t=Stopwatch.StartNew();
            if(Win.GetForegroundWindow()!=order.Origin||!view.Prepare(order,1))return 3;
            long prepared=t.ElapsedMilliseconds;
            view.MoveTo(.005);view.MoveTo(0);long ready=t.ElapsedMilliseconds;
            Win.DwmFlush();long first=t.ElapsedMilliseconds;early.Read(w);
            var r=Win.Bounds(hwnd);var rc=view.RectangleToScreen(view.ClientRectangle);
            for(int j=0;j<7;j++){Application.DoEvents();Win.DwmFlush();}
            later.Read(w);view.End();
            Console.WriteLine("source="+pn+" target="+w+" frame="+r+" client="+rc+" prep="+prepared+" ready="+ready+" first="+first+" total="+t.ElapsedMilliseconds);
            Check(live,early,"early");Check(live,later,"after");
        }
        return 0;
    }
}
