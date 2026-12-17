using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowSlide
{
    // Read only this dialog's own shortcut messages. Never claim an unmodified
    // arrow or numeric key when Fn cannot be distinguished from ordinary input.
    internal sealed class OverviewShortcut : Form
    {
        readonly Label message;
        readonly Button apply;
        public int Choice{get;private set;}
        public OverviewShortcut(){
            Text="WindowSlide · 识别 Fn + ↑";
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterScreen;
            MinimizeBox=MaximizeBox=false;ShowInTaskbar=false;TopMost=true;
            AutoScaleMode=AutoScaleMode.None;
            float s=Win.GetDpiForWindow(Handle)/96f;
            ClientSize=new Size((int)(430*s),(int)(198*s));
            Font=new Font("Microsoft YaHei UI",10);
            var title=new Label{Text="请在这个窗口按一次左 Fn + ↑",AutoSize=true,Font=new Font(Font,FontStyle.Bold)};
            title.Location=new Point((int)(20*s),(int)(18*s));
            message=new Label{Text="如果没有反应，键盘可能没有把组合键发送给 Windows。你也可以直接使用 Ctrl + ↑。"};
            message.SetBounds((int)(20*s),(int)(58*s),(int)(390*s),(int)(82*s));
            var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel};
            cancel.SetBounds((int)(322*s),(int)(149*s),(int)(86*s),(int)(32*s));
            apply=new Button{Text="使用 Ctrl + ↑",DialogResult=DialogResult.OK};
            apply.SetBounds((int)(140*s),(int)(149*s),(int)(170*s),(int)(32*s));
            Controls.AddRange(new Control[]{title,message,cancel,apply});
            CancelButton=cancel;Choice=1;
        }
        public static int Decode(Keys key){
            if(key==Keys.PageUp)return 2;
            if(key==(Keys.Control|Keys.Up))return 1;
            if(key==(Keys.Control|Keys.Alt|Keys.Up))return 3;
            return 0;
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            int id=Decode(key);
            if(id!=0){
                Choice=id;
                string name=id==2?"Page Up":id==1?"Ctrl + ↑":"Ctrl + Alt + ↑";
                message.Text="Windows 收到了 "+name+"。"+(id==2?"启用后，单独按 Page Up 也会打开总览，原有的向上翻页功能将被占用。":"按下方按钮后，此组合键将打开页面总览。");
                apply.Text="使用 "+name;return true;
            }
            if(key==Keys.Up || key==Keys.NumPad8){
                Choice=1;apply.Text="使用 Ctrl + ↑";
                message.Text="Windows 只收到了普通方向键或数字键。为了保留原来的输入功能，可以用 Ctrl + ↑ 打开总览。";
                return true;
            }
            return base.ProcessCmdKey(ref m,key);
        }
    }
}
