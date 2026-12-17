$ErrorActionPreference='Stop'
if(!('WindowSlideHealth' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WindowSlideHealth{
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr key,IntPtr unused,uint flags,uint ms,out IntPtr answer);
  public static IntPtr Handle(){return FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,"WindowSlide.Local.ThreeFinger.1");}
  public static int Value(IntPtr h,int key){IntPtr result;return SendMessageTimeout(h,0x8000+224,new IntPtr(key),IntPtr.Zero,2,550,out result)!=IntPtr.Zero?result.ToInt32():-1;}
}
'@
}
$h=[WindowSlideHealth]::Handle()
if($h -eq [intptr]::Zero){[pscustomobject]@{Running=$false};return}
$names='Version','Pads','Reports','Frames','TwoOrMore','Three','Started','Switched','Cancelled','DecodeErrors','ActivationFailed','KeyFallbacks','Busy','Faults','Rejected','NoOtherWindow','Reversals','RegisteredKeys','Enabled'
$names+='WindowedStarts','WindowedSwitches','Skipped','Elevated','EnteredAdmin','ExitedAdmin'
$names+='Position','PageCount','EdgeReturns','FocusRetries','FocusRecovered'
$names+='WindowCount','PageMembers','AutoDesktop','PreviewHits','ExcludedMinimized'
$names+='DesktopVisits','DesktopRestores','DesktopFailures','Parked','ProtectedCopy','PaintRetries','PaintTimeouts','CopyFailures','CachedPreviews','IdleCovers'
$names+='OverviewKey','OverviewOpen','Overviews','Reorders','OverviewSwitches'
$info=[ordered]@{Running=$true}
if(!('WindowSlideReadOnly' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.IO.MemoryMappedFiles;
public static class WindowSlideReadOnly{
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  public static int[] Read(IntPtr h, int n){
    uint pid;
    if(GetWindowThreadProcessId(h,out pid)==0)return null;
    try{
      using(var m=MemoryMappedFile.OpenExisting(@"Local\WindowSlide.Status.1."+pid,MemoryMappedFileRights.Read))
      using(var v=m.CreateViewAccessor(0,256,MemoryMappedFileAccess.Read)){
        var data=new int[n];v.ReadArray<int>(0,data,0,n);
        return data[0]>=130 ? data : null;
      }
    }catch(Exception){return null;}
  }
}
'@
}
$data=[WindowSlideReadOnly]::Read($h,$names.Count)
if($null -ne $data -and $data[0] -lt 170){
    $names[32]='RestoredStacks'
    $names[33]='StackFailures'
    $names=$names[0..42]
}elseif($null -ne $data -and $data[0] -lt 180){$names=$names[0..44]}
for($i=0;$i -lt $names.Count;$i++){
    $value=if($null -ne $data){$data[$i]}else{[WindowSlideHealth]::Value($h,$i)}
    if($value -lt 0){$info['StatusAvailable']=$false;break}
    $info[$names[$i]]=$value
}
[pscustomobject]$info
