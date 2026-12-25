using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyCompany("PNBlance")]

internal static class Setup {
    internal const int Cancelled=1602, EditorsOpen=10001, AccountChanged=10002;
    internal static string ExistingDirectory(){
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Classes\XMarkdown.Document\shell\open\command")){
            string command=key==null?null:key.GetValue(null) as string;
            if(String.IsNullOrEmpty(command) || command[0]!='"')return null;
            int end=command.IndexOf('"',1);
            if(end<2)return null;
            string exe=command.Substring(1,end-1);
            if(Path.IsPathRooted(exe) && String.Equals(Path.GetFileName(exe),"XMarkdown.exe",StringComparison.OrdinalIgnoreCase) && File.Exists(exe))
                return Path.GetDirectoryName(exe);
        }
        return null;
    }

    internal static string DefaultDirectory(){
        string system=Path.GetPathRoot(Environment.SystemDirectory);
        var drives=DriveInfo.GetDrives();
        Array.Sort(drives,(a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name));
        foreach(var drive in drives){
            if(String.Equals(drive.Name,system,StringComparison.OrdinalIgnoreCase) ||
               String.Equals(drive.Name,@"C:\",StringComparison.OrdinalIgnoreCase))continue;
            try{
                if(drive.DriveType==DriveType.Fixed && drive.IsReady && drive.AvailableFreeSpace>=32L*1024*1024)
                    return Path.Combine(drive.Name,"Xmarkdown");
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"X Markdown");
    }

    internal class Request {
        public int Parent;
        public bool? Restart;
        public static Request Parse(string[] args){
            var result=new Request();
            if(args.Length==0)return result;
            // 1.0.4–1.0.7 pass only a PID. The editor may already have exited.
            if((args.Length!=2 && args.Length!=3) || args[0]!="--update" ||
               !Int32.TryParse(args[1],out result.Parent) || result.Parent<=0)
                throw new ArgumentException("安装参数无效，请重新打开安装包。");
            if(args.Length==3){
                if(args[2]!="--restart" && args[2]!="--no-restart")throw new ArgumentException("无效的更新选项。");
                result.Restart=args[2]=="--restart";
            }
            return result;
        }
    }

    // Enumerate by name in our session. Never inspect process memory during shutdown.
    internal static List<int> EditorIds(){
        var ids=new List<int>();
        int session;
        using(var self=Process.GetCurrentProcess())session=self.SessionId;
        foreach(var p in Process.GetProcessesByName("XMarkdown")){
            using(p){
                try{
                    if(p.SessionId==session && !p.HasExited)ids.Add(p.Id);
                }catch(InvalidOperationException){} // Exited during enumeration.
                catch(Win32Exception){ids.Add(p.Id);} // Fail closed if the window is inaccessible.
            }
        }
        ids.Sort();
        return ids;
    }

    internal static string Log(string id){
        return Path.Combine(Path.GetTempPath(),"XMarkdown-setup-"+id+".log");
    }
    internal static string Error(int code){
        switch(code){
            case EditorsOpen:return "X Markdown 仍在运行，请保存文件并关闭窗口后重试。";
            case AccountChanged:return "请使用原安装账户授权更新。";
            case 1603:return "安装失败，请检查安装目录的写入权限及文件占用情况。";
            case 1618:return "其他安装程序正在运行，请稍后重试。";
            case 1638:return "已安装其他版本，请确认安装包版本。";
            case 3010:return "安装完成，请重启 Windows 后再打开软件。";
            default:return "安装未完成。"+new Win32Exception(code).Message;
        }
    }

    // Run only the embedded MSI. The UI and the optional editor restart stay in
    // the original process, at the original user's privilege level.
    static int Install(string directory,string id,Action<int> report){
        report(0);
        if(EditorIds().Count!=0)return EditorsOpen;
        string temp=Path.Combine(Path.GetTempPath(),"XMarkdown-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string msi=Path.Combine(temp,"XMarkdown.msi");
        try{
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("XMarkdown.msi"))
            using(var output=new FileStream(msi,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
            if(EditorIds().Count!=0)return EditorsOpen;
            return MsiProgress.Install(msi,Log(id),directory,report);
        }finally{
            try{File.Delete(msi);Directory.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    static string ProgressName(string id){return @"Local\XMarkdown.Progress."+id;}
    internal static int RunInstaller(string directory,string id,IProgress<int> progress){
        using(var user=WindowsIdentity.GetCurrent()){
            if(new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))return Install(directory,id,progress.Report);
            var start=new ProcessStartInfo(Application.ExecutablePath,
                "--account "+user.User.Value+" "+id+" \""+directory.TrimEnd('\\')+"\""){UseShellExecute=true,Verb="runas"};
            try{
                // Share a single progress sample with the elevated worker. Only its
                // actual exit code decides success, never the progress channel.
                using(var map=MemoryMappedFile.CreateNew(ProgressName(id),sizeof(int)))
                using(var view=map.CreateViewAccessor()){
                    int last=Int32.MinValue;
                    view.Write(0,last);
                    using(var child=Process.Start(start)){
                        bool exited;
                        do{
                            exited=child.WaitForExit(16);
                            int sample=view.ReadInt32(0);
                            if(sample!=last && sample>=-100 && sample<=99){
                                last=sample;progress.Report(sample);
                            }
                        }while(!exited);
                        return child.ExitCode;
                    }
                }
            }catch(Win32Exception ex){if(ex.NativeErrorCode==1223)return Cancelled;throw;}
        }
    }

    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length>0 && args[0]=="--account"){
            Guid id;
            using(var user=WindowsIdentity.GetCurrent()){
                if(args.Length!=4 || args[1]!=user.User.Value || !new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
                    return AccountChanged;
            }
            if(!Guid.TryParseExact(args[2],"N",out id))return Cancelled;
            try{
                var path=Path.GetFullPath(args[3]);
                if(path!=args[3] || path.StartsWith(@"\\") || path.IndexOf('"')>=0)return Cancelled;
                using(var map=MemoryMappedFile.OpenExisting(ProgressName(id.ToString("N")),MemoryMappedFileRights.Write))
                using(var view=map.CreateViewAccessor(0,sizeof(int),MemoryMappedFileAccess.Write))
                    return Install(path,id.ToString("N"),value=>view.Write(0,value));
            }catch(Exception){return 1603;}
        }
        bool first;
        using(var gate=new Mutex(true,@"Local\XMarkdown.Setup",out first))
        using(var form=new InstallWindow()){
            form.Shown+=async delegate {
                try{
                    if(!first){form.Failure("安装程序已在运行，请切换到已打开的安装窗口。",1618);return;}
                    await form.BeginSetup(Request.Parse(args));
                }catch(Exception ex){form.Failure(ex.Message,1);}
            };
            Application.Run(form);
            return form.Result;
        }
    }
}
