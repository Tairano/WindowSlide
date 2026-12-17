using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using WindowSlide;

static partial class Checks
{
    static bool Same(IList<IntPtr> read,params IntPtr[] expected){
        if(read.Count!=expected.Length)return false;
        for(int i=0;i<read.Count;i++)if(read[i]!=expected[i])return false;
        return true;
    }
    static List<IntPtr> ListOf(params IntPtr[] handles){return new List<IntPtr>(handles);}
    static void PageLogic(){
        var a=new IntPtr(81);var b=new IntPtr(82);var q=new IntPtr(83);var x=new IntPtr(84);
        var bases=new HashSet<IntPtr>{a,b};
        var empty=ListOf();var z=IntPtr.Zero;
        var o=new WindowOrder();
        Verify(o.Group(a,ListOf(a,b,q,x),bases,empty) && o.Windows==4 && o.Count==2 && o.Position==1,"two large and two ordinary windows form two pages");
        Verify(o.Previous==z && o.Next==q && Same(o.Layers(o.Next),q,x,b),"trailing windows join last background in original order");
        o.Note(q);
        Verify(o.Position==2 && o.Members==3,"one gesture selects all three windows together");
        Verify(o.Group(q,ListOf(q,x,b,a),bases,empty) && o.Next==z && o.Previous==a && Same(o.Layers(q),q,x,b),"the small window is on the last page, not a new stop");
        o.Group(x,ListOf(x,q,b,a),bases,empty);
        Verify(o.Previous==a && o.Next==z && o.Members==3 && Same(o.Layers(x),x,q,b),"changing focus inside a page preserves its position");
        o.Group(a,ListOf(a,x,q,b),bases,empty);
        Verify(o.Next==x && Same(o.Layers(x),x,q,b),"returning remembers which little window was on top");
        o.Group(b,ListOf(b,x,q,a),bases,empty);
        Verify(Same(o.Layers(b),b) && o.Previous==a,"current preview never pulls hidden windows in front");
        o.Group(a,ListOf(a,b,x,q),bases,empty);
        Verify(Same(o.Layers(o.Next),x,q,b),"raising a different base preserves the hidden group");
        o.Group(q,ListOf(q,a,x,b),bases,empty);
        Verify(o.Members==2 && o.Position==1 && o.Next==x && Same(o.Layers(q),q,a) && Same(o.Layers(x),x,b),"manually moved window joins the newly visible background once");
        o.Group(x,ListOf(x,b,q,a),bases,empty);
        Verify(o.Previous==q && Same(o.Layers(q),q,a),"two pages can each carry their own windows");
        o.Group(a,ListOf(a,x,b),bases,empty);
        Verify(o.Windows==3 && o.Members==1 && Same(o.Layers(o.Next),x,b),"closed or minimized small windows are not revived");
        o.Group(q,ListOf(q,a,x,b),new HashSet<IntPtr>{q,a,b},empty);
        Verify(o.Count==3 && o.Position==3 && o.Next==z && o.Previous==x,"maximizing a small window creates a page at the end");
        Verify(!o.Group(q,ListOf(q,x,b),new HashSet<IntPtr>{b},empty) && o.Count==1 && o.Members==3 && o.Next==z && o.Previous==z,"single background has no extra stop");
        Verify(!o.Group(x,ListOf(x,q),new HashSet<IntPtr>(),empty) && o.Count==1 && o.Members==2,"ordinary windows without a background form one desktop group");
        Verify(o.Group(q,ListOf(q,x),new HashSet<IntPtr>(),ListOf(b)) && o.Count==2 && o.Members==2 && o.Next==b,"minimized full-size window stays separate");
        var ordered=new WindowOrder();
        ordered.Group(a,ListOf(q,x,a,b),bases,empty);
        ordered.Group(a,ListOf(a,q,x,b),bases,empty);
        Verify(ordered.Members==3 && ordered.Next==b && Same(ordered.Layers(a),a),"clicking the background does not give other pages the small windows");
    }
    static List<IntPtr> ZOrder(params IntPtr[] selected){
        var ret=ListOf();
        Win.EnumWindows(delegate(IntPtr h,IntPtr x){
            if(Array.IndexOf(selected,h)>=0)ret.Add(h);
            return true;
        },IntPtr.Zero);
        return ret;
    }
    static bool Pixels(Rectangle bounds,int[] offsets,params Color[] expected){
        using(var image=new Bitmap(bounds.Width,1))
        using(var g=Graphics.FromImage(image)){
            g.CopyFromScreen(bounds.Left,bounds.Top+275,0,0,new Size(bounds.Width,1));
            for(int i=0;i<expected.Length;i++){
                var found=image.GetPixel(offsets[i],0);
                if(!Like(found,expected[i])){Console.WriteLine("at "+offsets[i]+" got "+found+" expected "+expected[i]);return false;}
            }
            return true;
        }
    }
    static void PageLive(){
        var work=Screen.PrimaryScreen.WorkingArea;
        var r=new Rectangle(work.X+(work.Width-880)/2,work.Y+(work.Height-500)/2,880,500);
        var left=new Rectangle(r.X+94,r.Y+80,412,314);
        var right=new Rectangle(r.X+325,r.Y+140,446,266);
        var ca=Color.FromArgb(23,41,87);var cb=Color.FromArgb(43,95,103);
        var cq=Color.FromArgb(136,59,128);var cx=Color.FromArgb(148,91,41);
        int[] samples={35,185,400,646,831};
        using(var xCard=Card(right,cx,"WindowSlide / X"))
        using(var qCard=Card(left,cq,"WindowSlide / Q"))
        using(var bCard=Card(r,cb,"WindowSlide / B"))
        using(var aCard=Card(r,ca,"WindowSlide / A"))
        using(var v=new Surface()){
            var a=aCard.Handle;var b=bCard.Handle;var q=qCard.Handle;var x=xCard.Handle;
            var roots=new HashSet<IntPtr>{a,b};var empty=ListOf();
            aCard.Activate();Wait(4);
            var order=new WindowOrder{Area=r,AllowSelf=true};
            var initial=ZOrder(a,b,q,x);
            Verify(Same(initial,a,b,q,x) && Win.GetForegroundWindow()==a,"controlled stack reproduces the starting window order");
            Verify(order.Group(a,initial,roots,empty) && order.Count==2 && order.Next==q,"four real windows map to two pages");
            Verify(v.Prepare(order,1) && v.MoveTo(.50),"show a grouped, halfway preview");
            Wait(4);
            Verify(Pixels(r,new[]{100,500,685,853},ca,cb,cq,cq),"all entering layers move together and clip at the page edge");
            v.MoveTo(0);Wait();v.End();Wait();
            Verify(Same(ZOrder(a,b,q,x),a,b,q,x) && Win.GetForegroundWindow()==a,"gesture reversal leaves the real stack untouched");
            Verify(v.Prepare(order,1) && v.MoveTo(1),"preview all three layers");
            Wait(4);Verify(Pixels(r,samples,cb,cq,cq,cx,cb),"preview uses the target's own background, including the overlap");
            var page=order.Layers(q);
            Verify(Win.Activate(q) && Stacking.Restore(order,page),"restore independent small windows directly behind the focused member");
            v.End();Wait(4);
            Verify(Same(ZOrder(a,b,q,x),q,x,b,a) && Win.GetForegroundWindow()==q,"group stays above the outgoing page after preview closes");
            Verify(Pixels(r,samples,cb,cq,cq,cx,cb),"the real stack matches preview pixels");
            Verify(qCard.Bounds==left && xCard.Bounds==right && bCard.Bounds==r && !Win.Topmost(b) && !Win.Topmost(x) && !Win.Topmost(q),"grouping preserves geometry and topmost flags");
            xCard.Activate();Wait(3);
            order.Group(x,ZOrder(a,b,q,x),roots,empty);
            Verify(order.Count==2 && order.Position==2 && order.Previous==a && order.Next==IntPtr.Zero,"other group member still exits with one gesture");
            Verify(v.Prepare(order,-1) && v.MoveTo(-.4) && v.MoveTo(0),"reverse a partially completed group swipe");Wait(4);v.End();Wait();
            Verify(Same(ZOrder(a,b,q,x),x,q,b,a) && Pixels(r,samples,cb,cq,cx,cx,cb),"reverse preserves new top member");
            Verify(Win.Activate(a),"leave the whole group once");Wait();
            order.Group(a,ZOrder(a,b,q,x),roots,empty);
            Verify(order.Next==x && Same(order.Layers(x),x,q,b),"return preview remembers the last top member");
            Verify(Win.Activate(x) && Stacking.Restore(order,order.Layers(x)),"one step restores the reordered stack");
            Wait(4);Verify(Pixels(r,samples,cb,cq,cx,cx,cb) && Same(ZOrder(a,b,q,x),x,q,b,a),"round-trip preserves exact grouping");
            qCard.WindowState=FormWindowState.Minimized;Wait(2);
            Verify(!Win.IsPageBase(q,r) && !Stacking.Ready(order.Layers(x)),"minimized small window invalidates a pending transfer");
        }
    }
}
