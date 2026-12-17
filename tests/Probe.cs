using System;
using System.Windows.Forms;
using WindowSlide;
sealed class Probe : NativeWindow {
  Touchpad pad=new Touchpad();
  Action<Touchpad.Frame> sink=delegate(Touchpad.Frame f){};
  protected override void WndProc(ref Message m){
    if(m.Msg==Touchpad.InputMessage)pad.Receive(m.LParam,sink);
    base.WndProc(ref m);
  }
  [STAThread] static void Main(string[] args){
     var p=new Probe();
     p.CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
     p.pad.Refresh();
     Console.WriteLine(p.pad.Describe());
     Console.WriteLine("Registered: "+Touchpad.Register(p.Handle));
     if(args.Length>0){
         var t=new Timer();t.Interval=int.Parse(args[0]);
         t.Tick+=delegate{Application.ExitThread();};t.Start();Application.Run();t.Dispose();
         Console.WriteLine(p.pad.Describe());
     }
     Touchpad.Register(IntPtr.Zero);p.pad.Dispose();p.DestroyHandle();
  }
}
