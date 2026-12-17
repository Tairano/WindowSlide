using System;
using System.Diagnostics;

namespace WindowSlide
{
    // Positive progress means go to the next window with a leftward swipe.
    internal sealed class Gesture
    {
        public Func<int,bool> Start;
        public Action<double> Move;
        public Action<bool,double> Finish;
        public double Travel=0.36;
        public bool Tracking {get{return state==Phase.Dragging;}}
        public int Starts, Reversals, Drops;
        public double Progress { get; private set; }
        enum Phase {Idle, Arming, Dragging, Ignore}
        Phase state;
        IntPtr device;
        ulong fingers;
        double startX,startY,prevX,velocity;
        long last,previousMotion;
        double furthest;
        const double Jitter=0.0014;

        public void Abort(bool waitForLift)
        {
            bool active=Tracking;
            state=waitForLift?Phase.Ignore:Phase.Idle;
            if(active && Finish!=null)Finish(false,0);
            Progress=0;
        }
        public void Consume(Touchpad.Frame f)
        {
            if(state!=Phase.Idle && f.Device!=device)return;
            if(f.Count>3 || f.Button){
                device=f.Device;
                Abort(f.Count>0);
                return;
            }
            if(f.Count<3){
                bool moving=Tracking;
                if(moving)state=Phase.Ignore;
                if(f.Count<2 || state==Phase.Arming)state=Phase.Idle;
                if(moving){
                    // A recent flick in the direction of travel needs less distance.
                    // Returning towards the starting side takes priority over the halfway rule.
                    if(f.Timestamp-previousMotion>Stopwatch.Frequency*.095)velocity=0;
                    double speed=velocity*Math.Sign(Progress);
                    double distance=Math.Abs(Progress);
                    bool commit=distance>=.48;
                    if(distance>.095 && speed>1.6)commit=true;
                    if(distance<.88 && speed<-.72)commit=false;
                    if(Finish!=null)Finish(commit,velocity);
                    Progress=0;
                }
                return;
            }
            if(state==Phase.Ignore)return;
            if(state==Phase.Idle){
                device=f.Device;fingers=f.IdSet;
                startX=prevX=f.X;startY=f.Y;
                last=previousMotion=f.Timestamp;
                furthest=Progress=velocity=0;
                state=Phase.Arming;
                return;
            }
            if(f.IdSet!=fingers){
                Drops++;Abort(true);return;
            }
            double dx=startX-f.X,dy=(startY-f.Y)*.66;
            if(state==Phase.Arming){
                double ax=Math.Abs(dx),ay=Math.Abs(dy);
                if(ay>.021 && ay>ax*.87){state=Phase.Ignore;return;}
                if(ax<.012 || ax<ay*1.45)return;
                if(Start==null || !Start(Math.Sign(dx))){state=Phase.Ignore;return;}
                Starts++;
                state=Phase.Dragging;
            }
            double width=Math.Min(Travel,Math.Max(.14,(dx>0?startX:1-startX)*.87));
            double displacement=prevX-f.X;
            if(Math.Abs(displacement)>=Jitter){
                double seconds=Math.Max(.004,(f.Timestamp-last)/(double)Stopwatch.Frequency);
                double latest=Math.Max(-8,Math.Min(8,displacement/width/seconds));
                if(seconds>.09)velocity=0;
                double weight=1-Math.Exp(-seconds/.027);
                velocity=velocity*(1-weight)+latest*weight;
                prevX=f.X;last=f.Timestamp;previousMotion=f.Timestamp;
            }
            // Ease through the initial millimetres, then map movement one-to-one.
            // Match both slope and position where the ramp joins the linear region.
            double fraction=Math.Min(1, Math.Max(0,(Math.Abs(dx)-.011)/width));
            const double ramp=.045;
            if(fraction<ramp){
                double u=fraction/ramp;
                fraction*=u*(2-u);
            }
            double p=Math.Sign(dx)*fraction;
            if(Math.Abs(p)<furthest-.15){Reversals++;furthest=Math.Abs(p);}
            furthest=Math.Max(furthest,Math.Abs(p));
            // Stationary fingers keep the previous frame indefinitely; no animation timer.
            if(Math.Abs(p-Progress)>.001 || (p==0 && Progress!=0)){
                Progress=p;if(Move!=null)Move(p);
            }
        }
    }
}
