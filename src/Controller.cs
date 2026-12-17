using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace WindowSlide
{
    internal sealed class Controller : IDisposable
    {
        readonly Surface surface=new Surface();
        readonly WindowOrder order=new WindowOrder();
        readonly Gesture gesture=new Gesture();
        readonly Transfer transfer=new Transfer();
        public int Retries{get{return transfer.Retries;}}
        public int Recovered{get{return transfer.Recovered;}}
        public int Position{get{return order.Position;}}
        public int PageCount{get{return order.Count;}}
        public int WindowCount{get{return order.Windows;}}
        public int Members{get{return order.Members;}}
        public int ExcludedMinimized{get{return order.ExcludedMinimized;}}
        public int AutoDesktop;
        public int PreviewHits{get{return surface.PreviewHits;}}
        public int CachedPreviews{get{return surface.CachedPreviews;}}
        public int IdleCovers;
        public Action Settled{get{return surface.Settled;}set{surface.Settled=value;}}
        public void Prime(){if(!Busy)order.Collect();}
        public int DesktopVisits{get{return order.Desktop.Visits;}}
        public int DesktopRestores{get{return order.Desktop.Restores;}}
        public int DesktopFailures{get{return order.Desktop.Failures;}}
        public int PaintRetries{get{return surface.PaintRetries;}}
        public int PaintTimeouts{get{return surface.PaintTimeouts;}}
        public int CopyFailures{get{return surface.CopyFailures;}}
        public int Parked{get{return order.Desktop.Count;}}
        public int EdgeReturns;
        readonly Timer guard=new Timer{Interval=180};
        readonly IntPtr owner;
        public const int TickMessage=0x8000+221;
        public const int CancelKey=3116;
        public int Committed,Cancelled,ActivationFailed,Fallbacks,Rejected,Faults,Empty;
        public int Started {get{return gesture.Starts;}}
        public int Reversals {get{return gesture.Reversals;}}
        public int WindowedStarts,WindowedSwitches,EnteredAdmin,ExitedAdmin;
        public int Skipped {get{return order.Skipped;}}
        Overview overview;
        public int Overviews,Reorders,OverviewSwitches;
        public bool OverviewOpen{get{return overview!=null;}}
        public bool Busy{get{return live || easing || OverviewOpen;}}
        bool enabled=true;
        public bool Enabled{
            get{return enabled;}
            set{enabled=value;if(!enabled){surface.ClearCache();order.Desktop.Restore(null);}}
        }
        public double Travel {get{return gesture.Travel;}set{gesture.Travel=value;}}
        public bool Invert;
        bool live,easing,esc,dropPending,finishing,returningEdge;
        long lastThree,started;
        double current,initial,goal,seconds;
        int frameId;
        public Controller(IntPtr window){
            owner=window;
            gesture.Start=Begin;gesture.Move=Move;gesture.Finish=Finish;
            guard.Tick+=delegate{
                if(!Busy){guard.Stop();return;}
                if(OverviewOpen){
                    if(!order.HasFocus() || !Win.IsWindowVisible(order.Origin)
                        || !Screen.FromHandle(overview.Handle).Bounds.Contains(order.Area))CancelNow();
                }else if(!StillValid())CancelNow();
            };
        }
        public void ToggleOverview(bool fromTray=false){
            if(OverviewOpen){CancelNow();return;}
            if(!Enabled || Busy)return;
            if(!order.Collect(true)){
                // The notification menu may still be foreground when it closes.
                // Return only to the most recent eligible window on explicit request.
                var last=order.Origin;
                if(!fromTray || !Win.IsWindowVisible(last) || Win.IsIconic(last)
                    || (last!=order.Shell && (!Win.IsApp(last,false) || !Win.CanSwitchTo(last))))return;
                Win.SetForegroundWindow(last);Win.DwmFlush();
                if(!order.Collect(true))return;
            }
            surface.End();
            overview=new Overview(order,ChoosePage,delegate{Reorders++;if(Settled!=null)Settled();});
            esc=Win.RegisterHotKey(owner,CancelKey,0x4000,27);
            overview.Open();guard.Start();Overviews++;
        }
        void CloseOverview(){
            if(overview==null)return;
            var previous=overview;overview=null;
            previous.Dispose();guard.Stop();
            if(esc){Win.UnregisterHotKey(owner,CancelKey);esc=false;}
        }
        void ChoosePage(IntPtr key){
            CloseOverview();
            try{
                if(key==IntPtr.Zero || !order.HasFocus() || !order.Collect())return;
                int direction=order.RouteTo(key);
                if(direction==0 || !StartSlide(direction))return;
                OverviewSwitches++;
                current=direction*.003;Finish(true,0);
            }catch(Exception){Faults++;CancelNow();}
            finally{if(Settled!=null)Settled();}
        }
        // A taskbar click or Alt+Tab can raise an ordinary app above a full
        // window. Keep focus on the app and uncover its one real desktop.
        public void ForegroundChanged(IntPtr front){
            if(OverviewOpen && !order.HasFocus())CloseOverview();
            if(!Enabled || Busy || front!=Win.GetForegroundWindow() || Win.IsIconic(front)
                || Win.Topmost(front) || !Win.IsApp(front,false) || !Win.CanSwitchTo(front))return;
            if(Win.ClassOf(front)=="#32770" || !order.Collect() || !order.Windowed
                || order.Origin!=front || !order.Stack.Exists(order.IsBase))return;
            bool covered=surface.CoverDesktop(order);
            bool done=false;
            try{
                done=order.Desktop.Enter(order,transfer,order.Shell);
                if(done)AutoDesktop++;
            }finally{
                if(covered && done)surface.Settle();else surface.End();
            }
        }
        bool StillValid(){
            return order.HasFocus() && Win.IsWindowVisible(order.Origin)
                && !Win.IsIconic(order.Origin) && (surface.AtEdge || Win.IsWindow(surface.Target))
                && (order.Origin==order.Shell || order.Area==Screen.FromHandle(order.Origin).WorkingArea || order.Area==Screen.FromHandle(order.Origin).Bounds);
        }
        public void Input(Touchpad.Frame f)
        {
            if(!Enabled)return;
            if(f.Count>=3)lastThree=f.Timestamp;
            if(easing || OverviewOpen){dropPending=f.Count!=0;return;}
            if(dropPending){if(f.Count==0)dropPending=false;return;}
            if(Invert)f.X=1-f.X;
            gesture.Consume(f);
        }
        bool Begin(int direction){
            if(Busy || !Enabled)return false;
            if(!order.Collect()){Empty++;return false;}
            return StartSlide(direction);
        }
        bool StartSlide(int direction){
            if(!surface.Prepare(order,direction)){Rejected++;return false;}
            current=0;live=true;
            if(order.Windowed)WindowedStarts++;
            esc=Win.RegisterHotKey(owner,CancelKey,0x4000,27);
            guard.Start();return true;
        }
        void Move(double p){
            if(!live || easing)return;
            current=p;
            if(!surface.MoveTo(p)){Rejected++;CancelNow();}
        }
        public void Discrete(int direction){
            if(!Enabled || Busy || (lastThree>0 && Stopwatch.GetTimestamp()-lastThree<Stopwatch.Frequency*.55))return;
            // Windows may send the assigned hotkey on touchpads that do not deliver raw contacts.
            if(Invert)direction=-direction;
            if(!Begin(direction))return;
            Fallbacks++;
            current=direction*.003;
            Finish(true,0);
        }
        void Finish(bool commit,double velocity)
        {
            if(!live || easing)return;
            returningEdge=surface.AtEdge;
            if(returningEdge){EdgeReturns++;commit=false;}
            initial=returningEdge?surface.DisplayedProgress:current;
            goal=commit?Math.Sign(current):0;
            double distance=Math.Abs(goal-initial);
            seconds=returningEdge?.155:Math.Max(.085, Math.Min(.225, .085+.134*distance-.009*Math.Min(4,Math.Abs(velocity))));
            if(distance<.001){Complete();return;}
            started=Stopwatch.GetTimestamp();
            easing=true;
            ++frameId;
            Win.PostMessage(owner,TickMessage,new IntPtr(frameId),IntPtr.Zero);
        }
        public void Tick(int id)
        {
            if(!easing || !live || id!=frameId)return;
            if(!StillValid()){CancelNow();return;}
            double d=(Stopwatch.GetTimestamp()-started)/(Stopwatch.Frequency*seconds);
            if(d>=1){Complete();return;}
            double t=1-Math.Pow(1-d,3);
            if(Math.Abs(initial)<.01 && goal!=0)t=d*d*(3-2*d);
            current=initial+(goal-initial)*t;
            if(!surface.MoveTo(current,returningEdge)){Rejected++;CancelNow();return;}
            if(Win.DwmFlush()!=0)System.Threading.Thread.Sleep(8);
            Win.PostMessage(owner,TickMessage,new IntPtr(frameId),IntPtr.Zero);
        }
        void Complete(){
            if(finishing)return;
            finishing=true;
            bool coverMotion=false;
            try{
                if(!StillValid() || goal==0){Cancelled++;return;}
                var next=surface.Target;
                bool toDesktop=next==order.Shell;
                var focus=toDesktop?order.Layers(next)[0]:next;
                if(!surface.MoveTo(goal)){Rejected++;return;}
                Win.DwmFlush();
                // Nothing has changed on the desktop until this point. Do all
                // native window transitions behind the fully drawn final frame.
                bool switched;
                // After a quiet period even an unminimized app can repaint on activation.
                bool restoring=!toDesktop && (order.Desktop.Count>0 || Win.IsIconic(next)
                    || surface.AfterIdle || (order.Windowed && (Win.GetWindowLong(next,-20)&0x00200000)!=0));
                if(toDesktop){
                    switched=order.Desktop.Enter(order,transfer,next);
                }else{
                    if(!order.HasFocus() || !Win.IsApp(next,false)
                        || (!order.WasParked(next) && !Win.IsPageBase(next,order.Area))){Cancelled++;return;}
                    if(restoring){
                        if(surface.HoldFinalFrame() && surface.AfterIdle)IdleCovers++;
                        if(!order.HasFocus()){Cancelled++;return;}
                    }
                    if(order.Desktop.Count>0)order.Desktop.Restore(order.Monitor);
                    IntPtr currentFront=Win.GetForegroundWindow();
                    switched=currentFront==focus || ((order.HasFocus() || order.WasParked(currentFront))
                        && transfer.Commit(currentFront,focus));
                }
                if(switched){
                    coverMotion=toDesktop || restoring;
                    Committed++;
                    if(order.Windowed)WindowedSwitches++;
                    if(order.ElevatedOrigin)ExitedAdmin++;
                    if(Win.Elevated && Win.WindowElevation(focus)==1)EnteredAdmin++;
                    order.Note(next);Win.DwmFlush();
                }
                else ActivationFailed++;
            }finally{CleanUp(coverMotion);finishing=false;}
        }
        void CleanUp(bool coverMotion=false){
            live=easing=false;guard.Stop();frameId++;
            if(esc){Win.UnregisterHotKey(owner,CancelKey);esc=false;}
            if(coverMotion)surface.Settle();else surface.End();
            current=0;returningEdge=false;
        }
        public void CancelNow(bool resetDevice=false){
            CloseOverview();
            if(Busy)Cancelled++;
            bool wait=gesture.Tracking && !resetDevice;
            CleanUp();gesture.Abort(wait);dropPending=false;
        }
        public void Dispose(){CancelNow();order.Desktop.Restore(null);transfer.Dispose();surface.Dispose();guard.Dispose();}
    }
}
