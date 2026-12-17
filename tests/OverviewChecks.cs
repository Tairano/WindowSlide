using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using WindowSlide;

static partial class Checks
{
    static void OverviewLogic(){
        Verify(OverviewShortcut.Decode(Keys.PageUp)==2 && OverviewShortcut.Decode(Keys.Up)==0 &&
            OverviewShortcut.Decode(Keys.NumPad8)==0,"Fn calibration can use Page Up without ever claiming bare Up or numpad 8");
        Verify(OverviewShortcut.Decode(Keys.Control|Keys.Up)==1 && OverviewShortcut.Decode(Keys.Control|Keys.Alt|Keys.Up)==3,
            "control-arrow overview shortcuts have separate settings");
        var shell=new IntPtr(1);var a=new IntPtr(2);var b=new IntPtr(3);
        var c=new IntPtr(4);var chat=new IntPtr(5);var n=new IntPtr(6);
        var o=new WindowOrder();
        var roots=new HashSet<IntPtr>{a,b,c};
        o.Plan(a,ListOf(a,chat,b,c),roots,ListOf(),shell);
        Verify(!o.Reorder(shell,2) && !o.Reorder(a,0) && !o.Reorder(chat,2),"desktop stays first and chat is not draggable separately");
        Verify(!o.Reorder(n,2) && !o.Reorder(a,9) && !o.Reorder(a,1),"unknown, invalid and no-op drops do nothing");
        Verify(o.Reorder(a,3) && o.Position==4 && o.Previous==c && o.Next==IntPtr.Zero,"moving the selected page preserves selection");
        Verify(o.KeyAt(0)==shell && o.KeyAt(1)==b && o.KeyAt(2)==c && o.KeyAt(3)==a,"insertion shifts the intervening pages");
        o.Plan(a,ListOf(a,b,chat,c),roots,ListOf(),shell);
        Verify(o.Position==4 && o.KeyAt(1)==b && Same(o.PageAt(1),chat,shell),"later window enumeration retains the drag order");
        Verify(o.Reorder(c,1) && o.Position==4 && o.Previous==b && o.KeyAt(1)==c,"a background page moves without changing focus");
        Verify(o.RouteTo(shell)==-1 && o.Previous==shell,"direct selection can skip application pages");
        o.Note(chat);
        Verify(o.RouteTo(a)==1 && o.Next==a && o.RouteTo(shell)==0 && o.RouteTo(n)==0,"desktop can jump to the final app and ignores invalid choices");
        o.Plan(chat,ListOf(chat,a,c,n),new HashSet<IntPtr>{a,c,n},ListOf(),shell);
        Verify(o.Count==4 && o.KeyAt(1)==c && o.KeyAt(2)==a && o.KeyAt(3)==n && o.Next==c,"closing a page preserves the others and newly opened apps append");
        int total=0;
        foreach(var size in new[]{new Size(2560,1600),new Size(1920,1080),new Size(1280,720),new Size(1024,768),new Size(1080,1920)})
        foreach(var dpi in new[]{1f,1.25f,1.5f,2f,2.5f})
        for(int count=1;count<=40;count++){
            var layout=new OverviewLayout(size,count,dpi);
            var bounds=new Rectangle(Point.Empty,size);
            for(int i=0;i<count;i++){
                var slot=layout.Slots[i];
                if(!bounds.Contains(slot) || slot.Width<=0 || slot.Height<=0 || layout.Hit(Middle(slot))!=i
                    || slot.IntersectsWith(layout.Detail) || slot.IntersectsWith(layout.Close))
                    throw new Exception("Layout outside bounds "+size+" dpi="+dpi+" pages="+count+" index="+i+" "+slot);
            }
            total++;
        }
        Verify(total==1000,"1,000 overview layouts fit mixed resolutions, scaling and page counts");
    }
    static Point Middle(Rectangle frame){return new Point(frame.Left+frame.Width/2,frame.Top+frame.Height/2);}
    static void Mouse(Overview view,int msg,Point pt){
        bool down=msg==0x201 || msg==0x200;
        if(!Win.PostMessage(view.Handle,msg,new IntPtr(down?1:0),new IntPtr((pt.Y<<16)|pt.X)))throw new Exception("Test mouse dispatch");
        Wait(2);
    }
    static void Drag(Overview view,Point from,Point to){
        Mouse(view,0x201,from);
        Mouse(view,0x200,new Point((from.X+to.X)/2,(from.Y+to.Y)/2));
        Mouse(view,0x200,to);
        Mouse(view,0x202,to);
    }
    // Test cards are tool windows so the installed foreground monitor ignores them.
    sealed class Example:Form{
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}
        }
        public Example(Rectangle area,Color background,string label){
            Text=label;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;Bounds=area;BackColor=background;
            Controls.Add(new Label{AutoSize=true,Location=new Point(40,40),Text=label,Font=new Font("Segoe UI",16),ForeColor=Color.White});
            Show();Update();
        }
    }
    static Color Sample(Rectangle r,Point point){
        using(var image=new Bitmap(1,1))
        using(var g=Graphics.FromImage(image)){
            g.CopyFromScreen(r.Left+point.X,r.Top+point.Y,0,0,new Size(1,1));
            return image.GetPixel(0,0);
        }
    }
    static void OverviewLive(){
        var area=Screen.PrimaryScreen.WorkingArea;
        var small=new Rectangle(area.Left+area.Width/4,area.Top+area.Height/4,area.Width/2,area.Height/2);
        var a=Color.FromArgb(26,69,94);var b=Color.FromArgb(68,52,100);var desk=Color.FromArgb(29,54,88);
        var q=Color.FromArgb(36,115,96);
        var original=Win.GetForegroundWindow();
        using(var shell=new Example(area,desk,"Desktop"))
        using(var chat=new Example(small,q,"Chat"))
        using(var left=new Example(area,a,"Editor"))
        using(var right=new Example(area,b,"Browser")){
            var o=new WindowOrder{Area=area};
            var stack=ListOf(left.Handle,chat.Handle,right.Handle);
            var roots=new HashSet<IntPtr>{left.Handle,right.Handle};
            o.Plan(left.Handle,stack,roots,ListOf(),shell.Handle);
            int moves=0;IntPtr chosen=IntPtr.Zero;
            using(var v=new Overview(o,h=>chosen=h,delegate{moves++;})){
                v.Open();Wait(6);
                var l=v.LayoutInfo;var d=Middle(l.Slots[0]);var x=Middle(l.Slots[1]);var y=Middle(l.Slots[2]);
                Verify(v.Visible && Win.GetForegroundWindow()==original && v.Bounds==area,"overview covers the display without stealing focus");
                Verify(Like(Sample(area,d),q) && Like(Sample(area,x),a) && Like(Sample(area,y),b),"desktop includes the chat and both app cards have their own pixels");
                Verify(!l.Detail.IsEmpty && Like(Sample(area,Middle(l.Detail)),a),"large preview starts on the current page");
                Mouse(v,0x200,y);Wait(3);
                Verify(Like(Sample(area,Middle(l.Detail)),b),"hover shows the second live page");
                right.BackColor=q;right.Update();Wait(3);
                Verify(Like(Sample(area,y),q) && Like(Sample(area,Middle(l.Detail)),q),"both sizes update live");
                right.BackColor=b;right.Update();Wait(2);
                Drag(v,d,y);
                Verify(moves==0 && o.KeyAt(0)==shell.Handle,"dragging the pinned desktop never changes the order");
                Drag(v,x,y);Wait(4);
                Verify(moves==1 && o.Position==3 && o.Previous==right.Handle && Win.GetForegroundWindow()==original,"drag changes page order while leaving focus untouched");
                Verify(Like(Sample(area,x),b) && Like(Sample(area,y),a),"DWM cards moved to their new slots");
                Drag(v,y,new Point(0,area.Height-3));Wait(3);
                Verify(moves==1 && o.KeyAt(2)==left.Handle && Like(Sample(area,y),a),"dropping outside cancels the pending reorder");
                Mouse(v,0x201,x);Mouse(v,0x202,x);
                Verify(chosen==right.Handle,"click selects the window at its new location");
                Drag(v,y,x);
                Verify(moves==2 && o.Position==2 && o.Next==right.Handle,"reordering in the other direction restores the original navigation");
                Mouse(v,0x201,x);Mouse(v,0x200,y);
                Verify(o.Position==2 && moves==2,"a pending drag does not commit before release");
            }
            Verify(Win.GetForegroundWindow()==original && o.Position==2 && o.Next==right.Handle,"closing mid-drag leaves focus and order intact");
        }
    }
}
