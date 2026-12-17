using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowSlide
{
    // Physical screen coordinates inside the overview window. Prefer a
    // single strip and use more rows before the thumbnails become too small.
    internal sealed class OverviewLayout
    {
        public readonly Rectangle[] Slots;
        public readonly Rectangle Detail,Close;
        public readonly int Caption,Gap;
        readonly float scale;
        public int Px(int value){return Math.Max(1,(int)Math.Round(value*scale));}
        public OverviewLayout(Size size,int count,float dpi){
            scale=Math.Min(dpi,Math.Min(size.Width/660f,size.Height/460f));
            int top=Px(72),margin=Px(34);
            Caption=Px(34);Gap=Px(22);
            Close=new Rectangle(size.Width-margin-Px(30),Px(17),Px(30),Px(30));
            Slots=new Rectangle[count];
            if(count==0)return;
            int width=size.Width-2*margin;
            int cols=Math.Min(count,Math.Max(1,(width+Gap)/(Px(172)+Gap)));
            int rows,w,h;
            for(;;){
                rows=(count+cols-1)/cols;
                w=Math.Max(1,Math.Min(Px(244),(width+Gap)/cols-Gap));
                h=Math.Max(1,(int)Math.Round(w*size.Height/(double)size.Width));
                if(top+rows*(h+Caption+Gap)<=size.Height || cols==count)break;
                cols++;
            }
            int start=(size.Width-cols*(w+Gap)+Gap)/2;
            for(int i=0;i<count;i++)
                Slots[i]=new Rectangle(start+(i%cols)*(w+Gap),top+(i/cols)*(h+Caption+Gap),w,h);
            int y=top+rows*(h+Caption+Gap)+Px(12);
            int available=size.Height-y-margin;
            if(available<Px(130))return;
            int dw=Math.Min(width,available*size.Width/size.Height);
            Detail=new Rectangle((size.Width-dw)/2,y,dw,dw*size.Height/size.Width);
        }
        public int Hit(Point p,int space=0){
            for(int i=0;i<Slots.Length;i++){
                var r=Slots[i];r.Height+=Caption;r.Inflate(space,space);
                if(r.Contains(p))return i;
            }
            return -1;
        }
    }

    // This is a non-activating, short-lived DWM destination. Neither hovering
    // nor dragging changes foreground, size, placement or native window order.
    internal sealed class Overview : Form
    {
        sealed class Card {
            public IntPtr Key;
            public uint Pid;
            public string Label;
            public readonly Scene Scene=new Scene(null);
            public bool Valid(){
                uint pid;
                return Win.GetWindowThreadProcessId(Key,out pid)!=0 && Pid==pid && Win.IsWindowVisible(Key) && !Win.Cloaked(Key);
            }
        }
        readonly WindowOrder order;
        readonly List<Card> cards=new List<Card>();
        readonly Scene detail=new Scene(null);
        readonly IntPtr active;
        readonly Action<IntPtr> choose;
        readonly Action reordered;
        readonly Font heading,caption,helper;
        internal readonly OverviewLayout LayoutInfo;
        Card shown,pressed;
        Point down,offset;
        Rectangle floating;
        int hover=-1,slot=-1,initialSlot;
        bool dragging;
        static readonly Color Cyan=Color.FromArgb(93,224,242);
        static readonly Color Violet=Color.FromArgb(184,161,255);
        static readonly Color TextLight=Color.FromArgb(235,241,255);
        static readonly Color Muted=Color.FromArgb(161,174,202);

        public Overview(WindowOrder group,Action<IntPtr> pick,Action moved){
            order=group;choose=pick;reordered=moved;active=group.KeyAt(group.Position-1);
            Text="WindowSlide · 页面总览";
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=group.Area;
            DoubleBuffered=true;SetStyle(ControlStyles.Opaque,true);
            LayoutInfo=new OverviewLayout(group.Area.Size,group.Count,Win.GetDpiForWindow(Handle)/96f);
            heading=new Font("Microsoft YaHei UI",LayoutInfo.Px(18),FontStyle.Bold,GraphicsUnit.Pixel);
            caption=new Font("Microsoft YaHei UI",LayoutInfo.Px(13),FontStyle.Bold,GraphicsUnit.Pixel);
            helper=new Font("Microsoft YaHei UI",LayoutInfo.Px(12),FontStyle.Regular,GraphicsUnit.Pixel);
            for(int i=0;i<group.Count;i++){
                IntPtr key=group.KeyAt(i);
                uint pid;Win.GetWindowThreadProcessId(key,out pid);
                string name=key==group.Shell?"桌面":AppName(pid);
                cards.Add(new Card{Key=key,Pid=pid,Label=name});
            }
        }
        static string AppName(uint id){
            try{using(var p=Process.GetProcessById((int)id))return p.ProcessName;}
            catch(Exception){return "应用";}
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000088;return cp;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        public void Open(){
            for(int i=0;i<cards.Count;i++)Bind(cards[i]);
            PlaceCards();
            ShowDetail(cards[order.Position-1]);
            Show();
            var r=order.Area;
            Win.SetWindowPos(Handle,new IntPtr(-1),r.X,r.Y,r.Width,r.Height,0x0050);
            Update();
        }
        void Bind(Card card){
            card.Scene.Dispose();
            if(card.Valid())card.Scene.Setup(Handle,card.Key,order);
        }
        void ShowDetail(Card card){
            if(shown==card)return;
            shown=card;detail.Dispose();
            if(LayoutInfo.Detail.IsEmpty || !card.Valid())return;
            if(detail.Setup(Handle,card.Key,order))detail.Preview(LayoutInfo.Detail,order.Area.Size);
        }
        void PlaceCards(){
            for(int i=0;i<cards.Count;i++)
                cards[i].Scene.Preview(dragging && cards[i]==pressed?floating:LayoutInfo.Slots[i],order.Area.Size);
        }
        void Pick(Card card){
            choose(card!=null && card.Valid()?card.Key:IntPtr.Zero);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left){Pick(null);return;}
            int i=LayoutInfo.Hit(e.Location);
            if(i<0){Pick(LayoutInfo.Detail.Contains(e.Location)?shown:null);return;}
            down=e.Location;pressed=cards[i];initialSlot=slot=i;
            var r=LayoutInfo.Slots[i];offset=new Point(e.X-r.X,e.Y-r.Y);
            Capture=true;
        }
        bool MoveCard(int i){
            if(i<0 || i>=cards.Count)return false;
            if(order.Shell!=IntPtr.Zero && i==0)i=1;
            if(i==slot || i>=cards.Count)return false;
            cards.RemoveAt(slot);cards.Insert(i,pressed);slot=i;return true;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            int i=LayoutInfo.Hit(e.Location);
            if(pressed==null){
                Cursor=i>=0 || LayoutInfo.Detail.Contains(e.Location) || LayoutInfo.Close.Contains(e.Location)?Cursors.Hand:Cursors.Default;
                if(i==hover)return;
                hover=i;
                if(i>=0)ShowDetail(cards[i]);
                Invalidate();return;
            }
            if(pressed.Key==order.Shell)return;
            if(!dragging){
                if(Math.Abs(e.X-down.X)+Math.Abs(e.Y-down.Y)<LayoutInfo.Px(6))return;
                dragging=true;Cursor=Cursors.SizeAll;
                ShowDetail(pressed);Bind(pressed); // draw the lifted card last
            }
            i=LayoutInfo.Hit(e.Location,LayoutInfo.Gap/2);
            bool moved=MoveCard(i);
            var prior=floating;
            floating=LayoutInfo.Slots[slot];
            floating.Location=new Point(Math.Max(0,Math.Min(Width-floating.Width,e.X-offset.X)),
                Math.Max(0,Math.Min(Height-floating.Height,e.Y-offset.Y)));
            if(moved || prior.IsEmpty){PlaceCards();Invalidate();}
            else{
                pressed.Scene.Preview(floating,order.Area.Size);
                var damage=Rectangle.Union(prior,floating);damage.Inflate(LayoutInfo.Gap,LayoutInfo.Gap);
                Invalidate(damage);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(pressed==null)return;
            var item=pressed;
            int hit=LayoutInfo.Hit(e.Location,LayoutInfo.Gap/2);
            if(!dragging){
                pressed=null;Capture=false;
                if(hit==slot)Pick(item);
                return;
            }
            MoveCard(hit);
            if(hit>=0 && item.Valid() && order.Reorder(item.Key,slot))reordered();
            else MoveCard(initialSlot);
            pressed=null;dragging=false;Capture=false;Cursor=Cursors.Default;
            hover=LayoutInfo.Hit(e.Location);
            floating=Rectangle.Empty;PlaceCards();Invalidate();
        }
        void LabelText(Graphics g,string text,Font font,Rectangle rect,Color color,bool center=false){
            var f=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
            if(center)f|=TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g,text,font,rect,color,f);
        }
        void Frame(Graphics g,Rectangle r,Color color,int width){
            int n=LayoutInfo.Px(5),d=LayoutInfo.Px(14);
            r.Inflate(n,n);
            using(var path=new GraphicsPath())
            using(var pen=new Pen(color,LayoutInfo.Px(width))){
                path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
                path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();
                g.DrawPath(pen,path);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var l=LayoutInfo;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var b=new LinearGradientBrush(ClientRectangle,Color.FromArgb(26,32,55),Color.FromArgb(8,11,22),68f))
                g.FillRectangle(b,e.ClipRectangle);
            int h=l.Px(60),m=l.Px(32);
            LabelText(g,"页面总览",heading,new Rectangle(m,0,l.Px(90),h),TextLight);
            LabelText(g,cards.Count+" 个页面",caption,new Rectangle(m+l.Px(96),0,l.Px(115),h),Cyan);
            LabelText(g,dragging?"松开以调整顺序":"拖动排序     单击切换     Esc 退出",helper,
                new Rectangle(l.Close.Left-l.Px(254),0,l.Px(246),h),Muted,true);
            LabelText(g,"×",heading,l.Close,TextLight,true);
            for(int i=0;i<cards.Count;i++){
                var c=cards[i];var r=l.Slots[i];
                bool current=c.Key==active;
                Color ink=dragging && i==slot?Violet:current?Cyan:!dragging && hover==i?Violet:Color.FromArgb(62,75,101);
                Frame(g,r,ink,current || hover==i?2:1);
                var label=new Rectangle(r.X,r.Bottom+l.Px(6),r.Width,l.Caption);
                string suffix=c.Key==order.Shell?"  ·  固定":current?"  ·  当前":"";
                LabelText(g,(i+1).ToString("00")+"    "+c.Label+suffix,caption,label,current?Cyan:TextLight,true);
            }
            if(!l.Detail.IsEmpty){
                Frame(g,l.Detail,Color.FromArgb(62,75,101),1);
                int y=l.Detail.Top-l.Px(18);
                using(var pen=new Pen(Color.FromArgb(51,59,85)))g.DrawLine(pen,m,y,Width-m,y);
            }
            if(dragging)Frame(g,floating,Violet,2);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                foreach(var card in cards)card.Scene.Dispose();
                detail.Dispose();heading.Dispose();caption.Dispose();helper.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
