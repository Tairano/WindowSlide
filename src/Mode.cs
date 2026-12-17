using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowSlide
{
    // Only a few integer preferences are persisted. No privileged command,
    // executable path or executable arguments can be supplied by settings.
    internal static class Mode
    {
        const string Key=@"Software\WindowSlide";
        public static int Read(string name,int fallback){
            try{
                using(var k=Registry.CurrentUser.OpenSubKey(Key)){
                    object value=k==null?null:k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                    return value is int?(int)value:fallback;
                }
            }catch(Exception){return fallback;}
        }
        public static bool Save(string name,int value){
            try{
                using(var k=Registry.CurrentUser.CreateSubKey(Key)){
                    k.SetValue(name,value,RegistryValueKind.DWord);
                }
                return true;
            }catch(Exception){return false;}
        }
        public static bool RequestAdmin{get{return Read("RequestAdmin",0)==1;}}
        public static bool StartApprovedInstance(){
            if(Win.Elevated)return false;
            try{
                var start=new ProcessStartInfo(Application.ExecutablePath,"--approved"){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
                };
                using(var child=Process.Start(start)){return child!=null;}
            }catch(Win32Exception){return false;} // UAC declined or unavailable
            catch(InvalidOperationException){return false;}
        }
    }

    // One-way diagnostics for an ordinary user's Status.ps1. Application logic
    // never reads this page, and no message filter or privilege is relaxed.
    internal sealed class Counters:IDisposable
    {
        readonly int[] values=new int[45];
        MemoryMappedFile page;
        MemoryMappedViewAccessor view;
        public Counters(){
            try{
                string name=@"Local\WindowSlide.Status.1."+Win.GetCurrentProcessId();
                page=MemoryMappedFile.CreateNew(name,256,MemoryMappedFileAccess.ReadWrite);
                view=page.CreateViewAccessor(0,256,MemoryMappedFileAccess.Write);
            }catch(Exception){Dispose();}
        }
        public void Update(Func<int,int> read){
            if(view==null)return;
            try{
                for(int i=0;i<values.Length;i++)values[i]=read(i);
                view.WriteArray<int>(0,values,0,values.Length);
            }catch(Exception){Dispose();}
        }
        public void Dispose(){
            if(view!=null){view.Dispose();view=null;}
            if(page!=null){page.Dispose();page=null;}
        }
    }
}
