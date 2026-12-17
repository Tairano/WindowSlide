using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowSlide
{
    // Only the Digitizers / Touch Pad collection is registered. No mouse or keyboard input.
    internal sealed class Touchpad : IDisposable
    {
        internal const int InputMessage = 0x00FF, DeviceMessage = 0x00FE;
        const uint ListInfo = 0x2000000b, Preparsed = 0x20000005, Raw = 0x10000003;
        const int Success = 0x00110000;
        const ushort Digitizer = 13, PadUsage = 5;
        const int Header = 24; // This application targets x64.
        const int MaxPacket = 32768;
        [StructLayout(LayoutKind.Sequential)]
        struct Device { public IntPtr Handle; public uint Type; }
        [StructLayout(LayoutKind.Sequential)]
        struct Registration { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Explicit, Size=32)]
        struct DeviceInfo {
            [FieldOffset(0)] public uint Size;
            [FieldOffset(4)] public uint Type;
            [FieldOffset(20)] public ushort Page;
            [FieldOffset(22)] public ushort Usage;
        }
        [StructLayout(LayoutKind.Explicit, Size=64)]
        struct Caps {
            [FieldOffset(0)] public ushort Usage;
            [FieldOffset(2)] public ushort Page;
            [FieldOffset(4)] public ushort ReportLength;
            [FieldOffset(44)] public ushort Links;
            [FieldOffset(46)] public ushort Buttons;
            [FieldOffset(48)] public ushort Values;
            [FieldOffset(50)] public ushort Indices;
        }
        // Only fields shared by button and value caps are consulted for button records.
        [StructLayout(LayoutKind.Explicit, Size=72)]
        struct Cap {
            [FieldOffset(0)] public ushort Page;
            [FieldOffset(2)] public byte Report;
            [FieldOffset(6)] public ushort Link;
            [FieldOffset(8)] public ushort LinkUsage;
            [FieldOffset(12)] public byte Range;
            [FieldOffset(40)] public int Min;
            [FieldOffset(44)] public int Max;
            [FieldOffset(48)] public int PhysMin;
            [FieldOffset(52)] public int PhysMax;
            [FieldOffset(56)] public ushort Usage;
            [FieldOffset(58)] public ushort LastUsage;
            [FieldOffset(68)] public ushort Index;
            [FieldOffset(70)] public ushort LastIndex;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Datum { public ushort Index, Reserved; public uint Value; }
        [DllImport("user32.dll",SetLastError=true)] static extern uint GetRawInputDeviceList([Out] Device[] list,ref uint count,uint size);
        [DllImport("user32.dll",SetLastError=true,EntryPoint="GetRawInputDeviceInfoW")] static extern uint Info(IntPtr handle,uint what,ref DeviceInfo data,ref uint size);
        [DllImport("user32.dll",SetLastError=true,EntryPoint="GetRawInputDeviceInfoW")] static extern uint Info(IntPtr handle,uint what,IntPtr data,ref uint size);
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices([In] Registration[] input,uint count,uint size);
        [DllImport("user32.dll",SetLastError=true)] static extern uint GetRawInputData(IntPtr input,uint what,IntPtr data,ref uint size,uint header);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,out Caps c);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type,[Out] Cap[] cs,ref ushort count,IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetButtonCaps(int type,[Out] Cap[] cs,ref ushort count,IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetData(int type,[Out] Datum[] data,ref uint count,IntPtr preparsed,IntPtr report,uint length);

        public struct Frame
        {
            public IntPtr Device;
            public int Count;
            public double X, Y;
            public ulong IdSet;
            public bool Button;
            public long Timestamp;
        }

        sealed class Slot
        {
            public int Link, Report, X=-1, Y=-1, Tip=-1, Confidence=-1, Id=-1;
            public int MinX, MinY, Width, Height;
            public bool Ready { get { return X>=0 && Y>=0 && Tip>=0 && Width>0 && Height>0; } }
        }

        sealed class Reader : IDisposable
        {
            IntPtr raw;
            readonly IntPtr handle;
            Slot[] slots;
            Datum[] data;
            uint[] values;
            readonly List<int> buttons = new List<int>();
            int countIndex=-1, scanIndex=-1, packetId=-1;
            int awaiting, used;
            uint lastScan;
            Frame frame;
            public int Reports, Frames, MultiFrames, ThreeFrames, Errors;
            public string Details;
            public bool Ready {get{return raw!=IntPtr.Zero && countIndex>=0 && slots!=null && slots.Length>0;}}
            public Reader(IntPtr h)
            {
                handle=h;
                uint len=0;
                if(Info(h,Preparsed,IntPtr.Zero,ref len)==uint.MaxValue || len<10 || len>1048576) return;
                raw=Marshal.AllocHGlobal((int)len);
                if(Info(h,Preparsed,raw,ref len)==uint.MaxValue)return;
                Caps c;
                if(HidP_GetCaps(raw,out c)!=Success || c.Page!=Digitizer || c.Usage!=PadUsage || c.Values==0 || c.Indices>4096) return;
                var parts=new List<Slot>();
                var sb=new StringBuilder();
                sb.AppendFormat("report={0} bytes, links={1}, values={2}, buttons={3}, indices={4}",c.ReportLength,c.Links,c.Values,c.Buttons,c.Indices);
                data=new Datum[Math.Max(32,(int)c.Indices+8)];
                values=new uint[data.Length];
                for(int k=0;k<2;k++)
                {
                    ushort number=k==0?c.Values:c.Buttons;
                    if(number==0)continue;
                    Cap[] list=new Cap[number];
                    int res=k==0?HidP_GetValueCaps(0,list,ref number,raw):HidP_GetButtonCaps(0,list,ref number,raw);
                    if(res!=Success)return;
                    for(int i=0;i<number;i++)
                    {
                        Cap a=list[i];
                        int span=a.Range!=0?Math.Min(a.LastUsage-a.Usage,a.LastIndex-a.Index):0;
                        for(int j=0;j<=span && j<512;j++)
                        {
                            int usage=a.Usage+j, index=a.Index+j;
                            if(index>=values.Length) continue;
                            if(a.Page==Digitizer && usage==0x54){countIndex=index;packetId=a.Report;continue;}
                            if(a.Page==Digitizer && usage==0x56){scanIndex=index;continue;}
                            if(a.Page==9){buttons.Add(index);continue;}
                            if(a.Page!=1 && a.Page!=Digitizer) continue;
                            if(a.Link==0) continue;
                            Slot z=parts.Find(delegate(Slot v){return v.Link==a.Link && v.Report==a.Report;});
                            if(z==null){z=new Slot{Link=a.Link,Report=a.Report};parts.Add(z);}
                            if(a.Page==1 && usage==0x30){z.X=index;z.MinX=a.Min;z.Width=a.Max-a.Min;}
                            if(a.Page==1 && usage==0x31){z.Y=index;z.MinY=a.Min;z.Height=a.Max-a.Min;}
                            if(a.Page==Digitizer && usage==0x51)z.Id=index;
                            if(a.Page==Digitizer && usage==0x42)z.Tip=index;
                            if(a.Page==Digitizer && usage==0x47)z.Confidence=index;
                        }
                    }
                }
                parts.RemoveAll(delegate(Slot z){return !z.Ready|| z.Report!=packetId;});
                parts.Sort(delegate(Slot a,Slot b){return a.Link.CompareTo(b.Link);});
                slots=parts.ToArray();
                sb.AppendFormat(", report ID={0}, count index={1}, scan index={2}, slots={3}",packetId,countIndex,scanIndex,slots.Length);
                foreach(Slot z in slots) sb.AppendFormat("\n  collection {0} id:{1} tip:{2} conf:{3} x:{4} y:{5} logical:{6}x{7}",z.Link,z.Id,z.Tip,z.Confidence,z.X,z.Y,z.Width,z.Height);
                Details=sb.ToString();
            }

            public void Consume(IntPtr report,uint len,Action<Frame> deliver)
            {
                if(!Ready || (packetId>0 && Marshal.ReadByte(report)!=packetId))return;
                Reports++;
                uint n=(uint)data.Length;
                if(HidP_GetData(0,data,ref n,raw,report,len)!=Success){Errors++;return;}
                Array.Clear(values,0,values.Length);
                for(int i=0;i<n;i++) if(data[i].Index<values.Length) values[data[i].Index]=data[i].Value;
                int count=(int)values[countIndex];
                uint scan=scanIndex<0?0:values[scanIndex];
                if(count>32 || count<0){Errors++;awaiting=0;return;}
                if(count!=0 || awaiting==0 || (scanIndex>=0 && lastScan!=scan))
                {
                    frame=new Frame{Device=handle};
                    used=0;awaiting=count;lastScan=scan;
                }
                foreach(int index in buttons) if(values[index]!=0)frame.Button=true;
                // Hybrid devices send continuation packets with a zero contact count.
                for(int s=0;s<slots.Length && awaiting>0;s++,used++,awaiting--)
                {
                    Slot z=slots[s];
                    if(values[z.Tip]==0 || (z.Confidence>=0 && values[z.Confidence]==0))continue;
                    double x=((long)values[z.X]-z.MinX)/(double)z.Width;
                    double y=((long)values[z.Y]-z.MinY)/(double)z.Height;
                    if(x<0 || x>1 || y<0 || y>1)continue;
                    int id=(z.Id>=0)? (int)(values[z.Id]&63):used;
                    frame.IdSet |= 1UL<<id;
                    frame.X+=x;frame.Y+=y;frame.Count++;
                }
                if(awaiting>0)return;
                if(frame.Count>0){frame.X/=frame.Count;frame.Y/=frame.Count;}
                frame.Timestamp=Stopwatch.GetTimestamp();
                Frames++;
                if(frame.Count>=2)MultiFrames++;
                if(frame.Count==3)ThreeFrames++;
                deliver(frame);
            }
            public void Dispose(){if(raw!=IntPtr.Zero){Marshal.FreeHGlobal(raw);raw=IntPtr.Zero;}}
        }

        readonly Dictionary<IntPtr,Reader> readers=new Dictionary<IntPtr,Reader>();
        IntPtr buffer=Marshal.AllocHGlobal(MaxPacket);
        public int Count{get{return readers.Count;}}
        public int Metric(int id){
            int n=0;
            foreach(var r in readers.Values){
                switch(id){case 2:n+=r.Reports;break;case 3:n+=r.Frames;break;case 4:n+=r.MultiFrames;break;case 5:n+=r.ThreeFrames;break;case 9:n+=r.Errors;break;}
            }
            return n;
        }
        public static bool Register(IntPtr hwnd)
        {
            Registration item=new Registration {Page=Digitizer,Usage=PadUsage,Flags=hwnd==IntPtr.Zero?1U:0x2100U,Target=hwnd};
            return RegisterRawInputDevices(new[]{item},1,(uint)Marshal.SizeOf(typeof(Registration)));
        }
        public void Refresh()
        {
            uint n=0,size=(uint)Marshal.SizeOf(typeof(Device));
            if(GetRawInputDeviceList(null,ref n,size)==uint.MaxValue || n>4096)return;
            var list=new Device[n+4];n=(uint)list.Length;
            uint found=GetRawInputDeviceList(list,ref n,size);
            if(found==uint.MaxValue)return;
            var seen=new HashSet<IntPtr>();
            for(int i=0;i<found;i++)
            {
                if(list[i].Type!=2)continue;
                var h=list[i].Handle;uint len=32;var info=new DeviceInfo{Size=len};
                if(Info(h,ListInfo,ref info,ref len)==uint.MaxValue || info.Page!=Digitizer || info.Usage!=PadUsage)continue;
                seen.Add(h);
                if(readers.ContainsKey(h))continue;
                var rd=new Reader(h);
                if(rd.Ready)readers.Add(h,rd);else rd.Dispose();
            }
            foreach(var h in new List<IntPtr>(readers.Keys))if(!seen.Contains(h)){readers[h].Dispose();readers.Remove(h);}
        }
        public string Describe(){
            var s=new StringBuilder("Precision touchpads: "+Count);
            foreach(var r in readers.Values)s.AppendFormat("\n{0}\nReports={1} Frames={2} TwoOrMore={3} Three={4} Errors={5}",r.Details,r.Reports,r.Frames,r.MultiFrames,r.ThreeFrames,r.Errors);
            return s.ToString();
        }
        public void Receive(IntPtr packet,Action<Frame> onFrame)
        {
            uint size=MaxPacket;
            uint got=GetRawInputData(packet,Raw,buffer,ref size,Header);
            if(got==uint.MaxValue||got<Header+8||got>MaxPacket||Marshal.ReadInt32(buffer)!=2)return;
            Reader r;if(!readers.TryGetValue(Marshal.ReadIntPtr(buffer,8),out r))return;
            int stride=Marshal.ReadInt32(buffer,Header), total=Marshal.ReadInt32(buffer,Header+4);
            if(stride<=0 || total<=0 || (long)stride*total>got-Header-8)return;
            for(int i=0;i<total;i++)r.Consume(IntPtr.Add(buffer,Header+8+stride*i),(uint)stride,onFrame);
        }
        public void Dispose(){
            foreach(var r in readers.Values) r.Dispose();readers.Clear();
            if(buffer!=IntPtr.Zero){Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;}
        }
    }
}
