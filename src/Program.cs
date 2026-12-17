using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("WindowSlide")]
[assembly: System.Reflection.AssemblyDescription("Three-finger, touch-controlled window switching")]
[assembly: System.Reflection.AssemblyVersion("1.8.0.0")]
[assembly: System.Reflection.AssemblyProduct("WindowSlide")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace WindowSlide
{
    sealed class SwitchHost:NativeWindow,IDisposable
    {
        internal const string Caption="WindowSlide.Local.ThreeFinger.1";
        const int StatusMessage=0x8000+224, StopMessage=0x8000+225, InfoMessage=0x8000+226;
        const int LeftKey=3114,RightKey=3115,OverviewKey=3120;
        const int OverviewMessage=0x8000+227;
        static readonly string[] ShortcutLabels={"仅托盘菜单","Ctrl + ↑","Page Up（部分键盘的 Fn + ↑）","Ctrl + Alt + ↑"};
        readonly ToolStripMenuItem[] shortcutItems=new ToolStripMenuItem[ShortcutLabels.Length];
        int shortcut;
        const int Hotkey=0x0312;
        readonly Touchpad pad=new Touchpad();
        readonly Controller controller;
        readonly Foreground foreground;
        readonly Action<Touchpad.Frame> callback;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly Icon icon;
        readonly ToolStripMenuItem[] levels=new ToolStripMenuItem[3];
        readonly string project=ApprovedStartup.ProjectFolder();
        readonly Counters counters=new Counters();
        readonly Func<int,int> metric;
        readonly string startLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"WindowSlide.lnk");
        readonly string programLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"WindowSlide.lnk");
        bool leftRegistered,rightRegistered,closed;
        int sensitivity=1;
        public SwitchHost(){
            CreateHandle(new CreateParams{Caption=Caption,Parent=new IntPtr(-3)});
            controller=new Controller(Handle);
            callback=controller.Input;
            metric=Query;
            controller.Settled=delegate{if(!closed)counters.Update(metric);};
            pad.Refresh();
            if(!Touchpad.Register(Handle))throw new InvalidOperationException("无法订阅精密触摸板输入。");
            leftRegistered=Win.RegisterHotKey(Handle,LeftKey,0x4007,0x78);
            rightRegistered=Win.RegisterHotKey(Handle,RightKey,0x4007,0x79);
            if(!leftRegistered || !rightRegistered)throw new InvalidOperationException("Ctrl+Shift+Alt+F9/F10 已被另一程序占用。");
            LoadPrefs();
            controller.Prime();
            foreground=new Foreground(delegate(IntPtr front){
                if(closed)return;
                try{controller.ForegroundChanged(front);}
                catch(Exception){controller.Faults++;controller.CancelNow();}
                counters.Update(metric);
            });
            menu=new ContextMenuStrip();
            menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
            var title=new ToolStripMenuItem(Win.Elevated?"WindowSlide   ·   管理员模式":"WindowSlide   ·   普通模式"){Enabled=false};
            menu.Items.Add(title);
            var on=new ToolStripMenuItem("启用跟手切换"){Checked=true,CheckOnClick=true};
            menu.Items.Add(on);
            var showOverview=menu.Items.Add("页面总览",null,delegate{Win.PostMessage(Handle,OverviewMessage,IntPtr.Zero,IntPtr.Zero);});
            var shortcuts=new ToolStripMenuItem("总览快捷键");
            for(int i=0;i<ShortcutLabels.Length;i++){
                int value=i;
                var item=new ToolStripMenuItem(ShortcutLabels[i]);
                item.Click+=delegate{SaveShortcut(value);};
                shortcuts.DropDownItems.Add(item);shortcutItems[i]=item;
            }
            shortcuts.DropDownItems[2].ToolTipText="启用后，独立的 Page Up 键也会打开总览。";
            shortcuts.DropDownItems.Add(new ToolStripSeparator());
            shortcuts.DropDownItems.Add("识别 Fn + ↑…",null,delegate{
                int prior=shortcut;
                SelectShortcut(0);
                try{
                    using(var dialog=new OverviewShortcut())
                        if(dialog.ShowDialog()==DialogResult.OK)SaveShortcut(dialog.Choice);
                }finally{if(shortcut==0)SelectShortcut(prior);}
            });
            menu.Items.Add(shortcuts);
            if(!SelectShortcut(Mode.Read("OverviewKey",1)))SelectShortcut(0);
            on.Click+=delegate{
                controller.CancelNow();controller.Enabled=on.Checked;
                showOverview.Enabled=shortcuts.Enabled=on.Checked;
                if(!SelectShortcut(on.Checked?Mode.Read("OverviewKey",1):0))SelectShortcut(0);
                RefreshTitle();
            };
            var rev=new ToolStripMenuItem("反转左右方向"){Checked=controller.Invert,CheckOnClick=true};
            rev.Click+=delegate{controller.CancelNow();controller.Invert=rev.Checked;SavePrefs();};menu.Items.Add(rev);
            var distance=new ToolStripMenuItem("滑动距离");
            menu.Items.Add(distance);
            for(int i=0;i<3;i++){
                int selected=i;
                var entry=new ToolStripMenuItem(new[]{"短","标准","长"}[i]){Checked=i==sensitivity};
                entry.Click+=delegate{ChooseDistance(selected);SavePrefs();};
                levels[i]=entry;distance.DropDownItems.Add(entry);
            }
            menu.Items.Add(new ToolStripSeparator());
            bool approved=ApprovedStartup.Installed;
            var admin=new ToolStripMenuItem(approved?"启动时使用已授权的管理员副本":"启动时申请管理员权限"){
                Checked=approved?ApprovedStartup.Enabled:Mode.RequestAdmin,CheckOnClick=true
            };
            admin.Click+=delegate{
                if(!Mode.Save(approved?ApprovedStartup.Preference:"RequestAdmin",admin.Checked?1:0)){
                    admin.Checked=approved?ApprovedStartup.Enabled:Mode.RequestAdmin;
                    MessageBox.Show("无法保存权限选项。","WindowSlide");
                }
            };
            admin.ToolTipText=approved?"下次启动时生效。取消选择后以普通权限运行。":"下次启动时生效。拒绝 Windows 授权会保留普通模式。";
            menu.Items.Add(admin);
            var login=new ToolStripMenuItem(Win.Elevated?"管理登录启动项…":"登录时启动"){Checked=File.Exists(startLink)};
            login.Click+=delegate{
                try{
                    // Never copy or delete user-controlled shortcuts with elevated privileges.
                    if(Win.Elevated){
                        var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                        Process.Start(new ProcessStartInfo(explorer,"shell:startup"){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory});
                        return;
                    }
                    if(File.Exists(startLink)){
                        if(!File.Exists(programLink) || Convert.ToBase64String(File.ReadAllBytes(startLink))!=Convert.ToBase64String(File.ReadAllBytes(programLink)))throw new IOException("启动快捷方式已被修改，请在 Windows 启动应用中管理。");
                        File.Delete(startLink);
                    }else File.Copy(programLink,startLink);
                }catch(Exception e){MessageBox.Show(e.Message,"WindowSlide");}
                login.Checked=File.Exists(startLink);
            };
            menu.Items.Add(login);
            menu.Items.Add("手势状态",null,delegate{ShowInfo();});
            menu.Items.Add("打开项目文件夹",null,delegate{
                var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                Process.Start(new ProcessStartInfo(file,"\""+project+"\""){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory});
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出",null,delegate{Application.ExitThread();});
            icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray=new NotifyIcon{Icon=icon,ContextMenuStrip=menu,Visible=true};
            tray.DoubleClick+=delegate{ShowInfo();};
            RefreshTitle();
        }
        void SaveShortcut(int value){
            if(!SelectShortcut(value))MessageBox.Show("快捷键已被占用，保留原有设置。","WindowSlide");
            else if(!Mode.Save("OverviewKey",value))MessageBox.Show("快捷键已生效，但未能保存。","WindowSlide");
            counters.Update(metric);
        }
        bool SelectShortcut(int value){
            if(value<0 || value>=shortcutItems.Length)return false;
            if(value!=shortcut){
                uint mods=value==2?0u:value==3?3u:2u;
                if(value!=0 && !Win.RegisterHotKey(Handle,OverviewKey+value,0x4000|mods,value==2?0x21u:0x26u))return false;
                if(shortcut!=0)Win.UnregisterHotKey(Handle,OverviewKey+shortcut);
                shortcut=value;
            }
            for(int i=0;i<shortcutItems.Length;i++)shortcutItems[i].Checked=i==shortcut;
            return true;
        }
        void RefreshTitle(){
            if(metric!=null)counters.Update(metric);
            if(tray!=null)tray.Text="WindowSlide  ·  "+(Win.Elevated?"管理员  ·  ":"普通  ·  ")
                +(controller.Enabled?(pad.Count>0?"三指横滑切换窗口":"等待触摸板"):"已暂停");
        }
        void ChooseDistance(int i){
            sensitivity=Math.Max(0,Math.Min(2,i));controller.Travel=new[]{.25,.36,.48}[sensitivity];
            for(int x=0;x<levels.Length;x++)if(levels[x]!=null)levels[x].Checked=sensitivity==x;
        }
        void LoadPrefs(){
            controller.Invert=Mode.Read("Reverse",0)==1;
            ChooseDistance(Mode.Read("Distance",1));
        }
        void SavePrefs(){
            if(!Mode.Save("Distance",sensitivity) || !Mode.Save("Reverse",controller.Invert?1:0))
                MessageBox.Show("没有保存偏好设置，本次运行仍然生效。","WindowSlide");
        }
        void ShowInfo(){
            MessageBox.Show("三指左右翻页。大窗独占一页，小窗只在最左侧桌面。\n停住可预览，往回拖或按 Esc 取消。到达两端时轻微回弹。\n\n"
                +"触摸板数量  "+pad.Count+"     三指采样  "+pad.Metric(5)
                +"\n页面总览  "+ShortcutLabels[shortcut]+"     已排序  "+controller.Reorders
                +"\n最近页码  "+controller.Position+" / "+controller.PageCount+"     到边回弹  "+controller.EdgeReturns
                +"\n参与窗口  "+controller.WindowCount+"     本页窗口  "+controller.Members
                +"\n小窗返回桌面  "+controller.AutoDesktop+"     复用预览  "+controller.PreviewHits
                +"\n返回桌面  "+controller.DesktopVisits+"     暂时收起的窗口  "+controller.Parked
                +"\n跟手预览  "+controller.Started+"     退回  "+controller.Cancelled
                +"\n已切换  "+controller.Committed+"     快捷键回退  "+controller.Fallbacks
                +"\n从小窗切出  "+controller.WindowedSwitches+"     跳过的受限窗口  "+controller.Skipped
                +"\n管理员窗口  ·  切入  "+controller.EnteredAdmin+"     切出  "+controller.ExitedAdmin
                +"\n未找到其他页面  "+controller.Empty+"     切换未获焦点  "+controller.ActivationFailed
                +"\n再次申请焦点  "+controller.Retries+"     交接成功  "+controller.Recovered
                +"\n输入或显示错误  "+(pad.Metric(9)+controller.Rejected+controller.Faults)
                +"\n\n计数仅在本次运行中保留。","WindowSlide",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        int Query(int i){
            switch(i){
                case 0:return 180;case 1:return pad.Count;case 6:return controller.Started;case 7:return controller.Committed;
                case 8:return controller.Cancelled;case 10:return controller.ActivationFailed;case 11:return controller.Fallbacks;
                case 12:return controller.Busy?1:0;case 13:return controller.Faults;case 14:return controller.Rejected;
                case 15:return controller.Empty;case 16:return controller.Reversals;case 17:return (leftRegistered?1:0)+(rightRegistered?1:0);
                case 18:return controller.Enabled?1:0;
                case 19:return controller.WindowedStarts;case 20:return controller.WindowedSwitches;
                case 21:return controller.Skipped;case 22:return Win.Elevated?1:0;
                case 23:return controller.EnteredAdmin;case 24:return controller.ExitedAdmin;
                case 25:return controller.Position;case 26:return controller.PageCount;
                case 27:return controller.EdgeReturns;case 28:return controller.Retries;case 29:return controller.Recovered;
                case 30:return controller.WindowCount;case 31:return controller.Members;
                case 32:return controller.AutoDesktop;case 33:return controller.PreviewHits;
                case 34:return controller.ExcludedMinimized;
                case 35:return controller.DesktopVisits;case 36:return controller.DesktopRestores;
                case 37:return controller.DesktopFailures;case 38:return controller.Parked;
                case 39:return ApprovedStartup.ProtectedCopy?1:0;
                case 40:return controller.PaintRetries;case 41:return controller.PaintTimeouts;
                case 42:return controller.CopyFailures;
                case 43:return controller.CachedPreviews;case 44:return controller.IdleCovers;
                case 45:return shortcut;case 46:return controller.OverviewOpen?1:0;
                case 47:return controller.Overviews;case 48:return controller.Reorders;case 49:return controller.OverviewSwitches;
                default:return pad.Metric(i);
            }
        }
        protected override void WndProc(ref Message m){
            try{
                if(!closed && controller!=null){
                    if(m.Msg==Touchpad.InputMessage)pad.Receive(m.LParam,callback);
                    else if(m.Msg==Touchpad.DeviceMessage){controller.CancelNow(true);pad.Refresh();RefreshTitle();}
                    else if(m.Msg==Controller.TickMessage){controller.Tick(m.WParam.ToInt32());return;}
                    else if(m.Msg==StatusMessage){m.Result=new IntPtr(Query(m.WParam.ToInt32()));return;}
                    else if(m.Msg==StopMessage){Application.ExitThread();return;}
                    else if(m.Msg==InfoMessage){ShowInfo();return;}
                    else if(m.Msg==OverviewMessage){controller.ToggleOverview(true);return;}
                    else if(m.Msg==Hotkey){
                        int id=m.WParam.ToInt32();
                        if(id==Controller.CancelKey)controller.CancelNow();
                        else if(shortcut!=0 && id==OverviewKey+shortcut)controller.ToggleOverview();
                        else if(id==LeftKey || id==RightKey)controller.Discrete(id==LeftKey?1:-1);
                        return;
                    }
                }
            }catch(Exception){if(controller!=null){controller.Faults++;controller.CancelNow();}}
            finally{
                if(!closed && metric!=null && (m.Msg==Touchpad.InputMessage || m.Msg==Controller.TickMessage || m.Msg==OverviewMessage || m.Msg==Hotkey))
                    counters.Update(metric);
            }
            base.WndProc(ref m);
        }
        public void Dispose(){
            if(closed)return;closed=true;
            foreground.Dispose();controller.Dispose();counters.Dispose();
            Touchpad.Register(IntPtr.Zero);
            Win.UnregisterHotKey(Handle,LeftKey);Win.UnregisterHotKey(Handle,RightKey);
            if(shortcut!=0)Win.UnregisterHotKey(Handle,OverviewKey+shortcut);
            tray.Visible=false;tray.Dispose();icon.Dispose();menu.Dispose();pad.Dispose();DestroyHandle();
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        [STAThread] public static int Main(string[] args){
            Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool stop=Array.IndexOf(args,"--exit")>=0;
            var host=FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,Caption);
            // Explicit local update, after Windows approval. Do not stop other programs.
            if(host!=IntPtr.Zero && Win.Elevated && Array.IndexOf(args,"--restart")>=0){
                uint pid;
                if(Win.GetWindowThreadProcessId(host,out pid)==0 || pid==0)return 2;
                try{
                    using(var old=Process.GetProcessById((int)pid)){
                        string path=old.MainModule.FileName;
                        string folder=Path.GetDirectoryName(Application.ExecutablePath);
                        string filename=Path.GetFileName(path);
                        if(!string.Equals(folder,Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase)
                            || (filename!="WindowSlide.exe" && filename!="WindowSlide.previous.exe"))return 2;
                        if(!Win.PostMessage(host,StopMessage,IntPtr.Zero,IntPtr.Zero) || !old.WaitForExit(3000))return 3;
                    }
                }catch(ArgumentException){} // already exited
                host=FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,Caption);
            }
            if(host!=IntPtr.Zero){
                if(!Win.PostMessage(host,stop?StopMessage:InfoMessage,IntPtr.Zero,IntPtr.Zero))
                    MessageBox.Show("WindowSlide 已在运行。请使用托盘图标查看状态或退出。","WindowSlide");
                return 0;
            }
            if(stop)return 0;
            if(!Win.Elevated && Array.IndexOf(args,"--approved")<0 && Array.IndexOf(args,"--standard")<0){
                bool explicitAdmin=Array.IndexOf(args,"--admin")>=0;
                if(!explicitAdmin && ApprovedStartup.TryLaunch())return 0;
                if((explicitAdmin || (Mode.RequestAdmin && !ApprovedStartup.Enabled)) && Mode.StartApprovedInstance())return 0;
            }
            bool created;
            Mutex instance;
            try{instance=new Mutex(true,@"Local\WindowSlide.ThreeFinger.1",out created);}
            catch(UnauthorizedAccessException){return 0;}
            using(var mutex=instance){
                if(!created)return 0;
                try{using(var app=new SwitchHost())Application.Run();}
                catch(Exception ex){MessageBox.Show(ex.Message,"WindowSlide",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
                finally{mutex.ReleaseMutex();}
            }
            return 0;
        }
    }
}
