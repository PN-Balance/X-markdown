using System;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

// Windows Installer reports work in ticks, not bytes or elapsed time.
internal sealed class MsiProgress {
    const int ActionStart=8, ActionData=9, Progress=10;
    const int Filter=(1<<ActionStart)|(1<<ActionData)|(1<<Progress);
    const int NoUI=2, VerboseLog=0x1fff;
    readonly Action<int> report;
    long total,done;
    int step,last;
    bool reverse,executing;

    internal MsiProgress(Action<int> report){this.report=report;}

    // Field four distinguishes preparation of the installation script from
    // execution. The former has its own estimate and can end long before install.
    internal void Record(int kind,int ticks,int flag=0,int script=0){
        if(ticks<0)return;
        if(kind!=0 && !executing)return;
        switch(kind){
            case 0:
                step=0;
                executing=script!=1 && ticks!=0;
                total=ticks;
                reverse=flag==1;
                done=reverse?total:0;
                return;
            case 1:
                step=flag==1?ticks:0;
                return;
            case 2:
                done=Math.Max(0,done+(reverse?-1L:1L)*ticks);
                break;
            case 3:
                total+=ticks;
                return;
            default:return;
        }
        if(total<=0)return;
        // Never announce completion until MsiInstallProduct returns success.
        int percent=(int)Math.Min(99,done*100/total);
        if(!reverse && percent<=last)return;
        int value=reverse?-percent-1:percent;
        if(value!=last){last=value;report(value);}
    }
    internal void BeginAction(){step=0;}
    internal void ActionTick(){if(step>0)Record(2,step);}

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate int Handler(IntPtr context,uint type,uint record);
    [DllImport("msi.dll")] static extern int MsiSetInternalUI(int level,IntPtr owner);
    [DllImport("msi.dll")] static extern int MsiSetExternalUIRecord(Handler handler,int filter,IntPtr context,IntPtr previous);
    [DllImport("msi.dll")] static extern int MsiRecordGetInteger(uint record,uint field);
    [DllImport("msi.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    static extern int MsiEnableLogW(int mode,string path,int attributes);
    [DllImport("msi.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    static extern int MsiInstallProductW(string package,string properties);

    int Handle(IntPtr context,uint type,uint record){
        try{
            switch(type>>24){
                case ActionStart:BeginAction();break;
                case ActionData:ActionTick();break;
                case Progress:
                    Record(MsiRecordGetInteger(record,1),MsiRecordGetInteger(record,2),
                        MsiRecordGetInteger(record,3),MsiRecordGetInteger(record,4));
                    break;
            }
        }catch(Exception){
            // A UI reporting failure must never unwind through the native MSI callback.
            return 0;
        }
        return 1;
    }
    internal static int Install(string package,string log,string directory,Action<int> report){
        var tracker=new MsiProgress(report);
        Handler handler=tracker.Handle;
        int previous=MsiSetInternalUI(NoUI,IntPtr.Zero);
        try{
            int error=MsiEnableLogW(VerboseLog,log,0);
            if(error!=0)return error;
            error=MsiSetExternalUIRecord(handler,Filter,IntPtr.Zero,IntPtr.Zero);
            if(error!=0)return error;
            string properties="REBOOT=ReallySuppress MSIRESTARTMANAGERCONTROL=Disable INSTALLDIR=\""+directory.TrimEnd('\\')+"\"";
            return MsiInstallProductW(package,properties);
        }finally{
            MsiSetExternalUIRecord(null,0,IntPtr.Zero,IntPtr.Zero);
            GC.KeepAlive(handler);
            MsiEnableLogW(0,null,0);
            MsiSetInternalUI(previous,IntPtr.Zero);
        }
    }
}
