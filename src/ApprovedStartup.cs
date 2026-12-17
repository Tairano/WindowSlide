using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

namespace WindowSlide
{
    // Optional per-user launch of one protected copy. No command line, path,
    // task name or other execution parameters come from the caller or HKCU.
    internal static class ApprovedStartup
    {
        public const string Preference="UseApprovedCopy";
        static string Folder{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowSlide");}}
        static string InstalledFile{get{return Path.Combine(Folder,"WindowSlide.exe");}}
        public static bool Installed{get{return File.Exists(InstalledFile);}}
        public static bool Enabled{get{return Mode.Read(Preference,0)==1;}}
        public static readonly bool ProtectedCopy=EqualPath(Application.ExecutablePath,InstalledFile);
        static bool EqualPath(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        public static string ProjectFolder(){
            if(!ProtectedCopy)return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
            // This file is installed alongside the protected binary. It is
            // used only for the Explorer "Open project" menu item.
            try{
                string path=File.ReadAllText(Path.Combine(Folder,"Project.txt")).Trim();
                if(path.Length>3 && path[1]==':' && path[2]=='\\' && path.IndexOfAny(new[]{'"',',','\r','\n'})<0
                    && EqualPath(Path.GetFullPath(path),path) && Directory.Exists(path))return path;
            }catch(Exception){}
            return Folder;
        }
        public static bool TryLaunch(){
            if(Win.Elevated || !Enabled || !Installed)return false;
            try{
                string sid;
                using(var user=WindowsIdentity.GetCurrent())sid=user.User.Value;
                dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
                service.Connect();
                dynamic item=service.GetFolder(@"\").GetTask("WindowSlide-"+sid);
                dynamic definition=item.Definition;
                if(!item.Enabled || definition.Triggers.Count!=0 || definition.Actions.Count!=1 ||
                   definition.Principal.LogonType!=3 || definition.Principal.RunLevel!=1)return false;
                dynamic launch=definition.Actions.Item(1);
                if(launch.Type!=0 || !EqualPath((string)launch.Path,InstalledFile) ||
                   !EqualPath((string)launch.WorkingDirectory,Folder) || (string)launch.Arguments!="--approved")return false;
                // The registration accepts no parameters or unattended triggers.
                object running=item.Run(null);
                return running!=null;
            }catch(Exception){return false;} // deleted, disabled or denied: use normal mode
        }
    }
}
