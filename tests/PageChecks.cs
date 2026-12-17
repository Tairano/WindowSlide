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
    static void UniquePages(WindowOrder o,int count){
        var seen=new HashSet<IntPtr>();
        for(int i=1;i<=o.Count;i++){
            var page=o.PageAt(i);
            if(i>1 && page.Count!=1)throw new Exception("More than one window on an app page");
            foreach(var h in page)
                if(!seen.Add(h))throw new Exception("Same window on two pages");
        }
        if(seen.Count!=count || seen.Count!=o.Windows+1)throw new Exception("Window omitted or counted twice");
    }
    static void PageLogic(){
        var a=new IntPtr(81);var b=new IntPtr(82);var q=new IntPtr(83);var x=new IntPtr(84);
        var d=new IntPtr(85);var z=IntPtr.Zero;
        var bases=new HashSet<IntPtr>{a,b};
        var empty=ListOf();var o=new WindowOrder();
        Verify(o.Plan(a,ListOf(a,b,q,x),bases,empty,d) && o.Windows==4 && o.Count==3 && o.Position==2,"two full windows and a desktop");
        Verify(o.Previous==d && o.Next==b && Same(o.Layers(b),b) && Same(o.Layers(d),q,x,d),"small windows belong only to the desktop even behind the last app");
        Verify(o.Plan(q,ListOf(q,a,x,b),bases,empty,d) && o.Windowed && o.Position==1 && o.Next==a && o.Previous==z,"opening a chat from a maximized terminal selects the desktop");
        Verify(Same(o.Layers(q),q,x,d) && Same(o.Layers(a),a) && Same(o.Layers(b),b),"one chat handle is never visible on two pages");
        o.Plan(x,ListOf(x,q,b,a),bases,empty,d);
        Verify(o.Members==2 && o.Next==a && Same(o.Layers(d),x,q,d),"focus inside the desktop changes only its internal order");
        o.Plan(b,ListOf(b,x,q,a),bases,empty,d);
        Verify(o.Members==1 && o.Position==3 && o.Previous==a && o.Next==z,"a full window is always alone, including after a manual focus change");
        o.Plan(a,ListOf(a,x,b),bases,empty,d);
        Verify(o.Windows==3 && o.Members==1 && Same(o.Layers(d),x,d) && !o.IsDesktopPage(q),"closed small windows disappear on the next plan");
        o.Plan(q,ListOf(q,a,x,b),new HashSet<IntPtr>{q,a,b},empty,d);
        Verify(o.Count==4 && o.Position==4 && o.Members==1 && o.Next==z && o.Previous==b && Same(o.Layers(d),x,d),"maximizing a chat moves it off the desktop to the right end");
        o.Plan(q,ListOf(q,a,x,b),bases,empty,d);
        Verify(o.Count==3 && o.Position==1 && o.Members==2 && o.Next==a && !o.IsBase(q),"restoring a chat removes its full page");
        Verify(!o.Plan(x,ListOf(x,q),new HashSet<IntPtr>(),empty,d) && o.Count==1 && o.Members==2,"only ordinary windows make a single desktop");
        Verify(o.Plan(q,ListOf(q,x),new HashSet<IntPtr>(),ListOf(b),d) && o.Count==2 && o.Members==2 && o.Next==b,"minimized full window stays separate");
        Verify(!o.Plan(q,ListOf(q,a,b),bases,empty,z) && o.Position==0 && o.Next==z && o.Previous==z,"missing Explorer does not attach chat to a full window");
        // Exercise every foreground / Z-order permutation and all size combinations.
        int cases=0;
        foreach(var i in new[]{a,b,q,x})foreach(var j in new[]{a,b,q,x})
        foreach(var k in new[]{a,b,q,x})foreach(var l in new[]{a,b,q,x}){
            var stack=ListOf(i,j,k,l);
            if(new HashSet<IntPtr>(stack).Count!=4)continue;
            for(int mask=0;mask<16;mask++){
                var roots=new HashSet<IntPtr>();
                for(int n=0;n<4;n++)if((mask & (1<<n))!=0)roots.Add(stack[n]);
                o.Plan(i,stack,roots,empty,d);
                UniquePages(o,5);
                if(o.Count!=1+roots.Count || o.Position<1 || o.Position>o.Count
                    || o.Windowed==roots.Contains(i) || (o.Position==1)!=o.Windowed)
                    throw new Exception("Bad foreground or count for "+mask);
                foreach(var h in stack)if(o.IsBase(h)!=roots.Contains(h))throw new Exception("Wrong page for "+h);
                cases++;
            }
        }
        Verify(cases==384,"384 Z-order and size combinations keep every window on exactly one page");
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
            var d=Win.GetShellWindow();
            Verify(order.Plan(a,initial,roots,empty,d) && order.Count==3 && order.Next==b,"four real windows map to desktop plus two single-window pages");
            Verify(v.Prepare(order,1) && v.AfterIdle && v.MoveTo(.50),"first preview uses the idle path");
            Wait(4);
            Verify(Pixels(r,new[]{100,500,685,853},ca,cb,cb,cb),"no floating window on the entering page");
            v.MoveTo(0);Wait();v.End();Wait();
            Verify(Same(ZOrder(a,b,q,x),a,b,q,x) && Win.GetForegroundWindow()==a,"gesture reversal leaves the real stack untouched");
            Verify(v.CachedPreviews==2 && v.PreviewHits==0,"only the two full window registrations are kept");
            Verify(v.Prepare(order,1) && !v.AfterIdle && v.MoveTo(1) && v.PreviewHits==2,"rapid repeat reuses both hidden thumbnails");
            Wait(4);Verify(Pixels(r,samples,cb,cb,cb,cb,cb),"full target covers the entire preview");
            bCard.BackColor=cq;bCard.Update();Wait(4);
            Verify(Pixels(r,samples,cq,cq,cq,cq,cq),"a reused DWM preview stays live");
            bCard.BackColor=cb;bCard.Update();Wait(3);
            Verify(Win.Activate(b),"activate just the full window");
            v.End();Wait(4);
            Verify(Same(ZOrder(a,b,q,x),b,a,q,x) && Win.GetForegroundWindow()==b,"real foreground matches the single-window preview");
            Verify(Pixels(r,samples,cb,cb,cb,cb,cb),"neither small window leaks through after the preview");
            Verify(qCard.Bounds==left && xCard.Bounds==right && bCard.Bounds==r && !Win.Topmost(b) && !Win.Topmost(x) && !Win.Topmost(q),"no geometry or topmost changes");
            Verify(Win.Activate(a),"select the first app again");Wait(3);
            order.Plan(a,ZOrder(a,b,q,x),roots,empty,d);
            Verify(v.Prepare(order,-1) && v.MoveTo(-1),"show both small windows on the desktop only");Wait(4);
            Verify(Pixels(r,new[]{185,400,646},cq,cq,cx),"desktop preview preserves relative overlap");
            v.End();Wait(3);
            Verify(v.CachedPreviews==2,"desktop and chat layers never enter the preview cache");
            xCard.Activate();Wait(3);
            order.Plan(x,ZOrder(a,b,q,x),roots,empty,d);
            Verify(order.Position==1 && order.Next==a && order.Previous==IntPtr.Zero && Same(order.Layers(x),x,q,d),"taskbar activation of a small window selects the desktop");
            Verify(v.CoverDesktop(order),"automatic desktop cover is available");Wait(4);
            Verify(Pixels(r,new[]{185,400,646},cq,cx,cx),"automatic desktop cover keeps the foreground small window on top");
            v.Settle();Wait(2);v.End();
            var beforeReverse=ZOrder(a,b,q,x).ToArray();
            Verify(v.Prepare(order,1) && v.MoveTo(.4) && v.MoveTo(0),"reverse a partially completed swipe from the desktop");Wait(4);v.End();Wait();
            Verify(Same(ZOrder(a,b,q,x),beforeReverse),"reversing the preview leaves actual windows alone");
            qCard.Close();Wait(2);
            order.Plan(x,ZOrder(a,b,x),roots,empty,d);
            Verify(!order.IsDesktopPage(q) && Same(order.PageAt(1),x,d) && Same(order.PageAt(2),a),"no ghost copy after closing a chat");
            bCard.Close();Wait(2);
            order.Plan(x,ZOrder(a,x),new HashSet<IntPtr>{a},empty,d);
            Verify(v.Prepare(order,1) && v.MoveTo(1),"closed cached full page is dropped");
            v.End();
            Verify(v.CachedPreviews==1,"only surviving full window remains cached");
            aCard.Bounds=left;Wait(2);
            order.Plan(x,ZOrder(a,x),new HashSet<IntPtr>(),empty,d);
            Verify(v.CoverDesktop(order),"a restored small window can join the desktop");
            v.End();
            Verify(v.CachedPreviews==0,"no cached full preview survives a size-class change");
            v.ClearCache();
        }
    }
}
