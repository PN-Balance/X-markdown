using System;
using System.Diagnostics;
using System.Threading.Tasks;

class SetupTests {
    static async Task MultiWindow(){
        int first=Process.GetCurrentProcess().Id,second=first+1000000;
        var a=new WindowSnapshot{path=System.IO.Path.GetFullPath("新的文件 名.md"),view="split",width=900,left=-900};
        var b=new WindowSnapshot{view="source",maximized=true};
        foreach(bool cancel in new[]{true,false}){
            using(var pipeA=UpdateChannel.Listen(first))
            using(var pipeB=UpdateChannel.Listen(second)){
                var windowA=UpdateChannel.Serve(pipeA,()=>Task.FromResult(a),()=>{});
                var windowB=UpdateChannel.Serve(pipeB,()=>Task.FromResult(cancel?null:b),()=>{});
                using(var installer=new UpdateSession()){
                    Check(await installer.Prepare(new[]{first,second})==!cancel,"all windows must agree");
                    Check(!windowA.IsCompleted,"first window stays open");
                    if(!cancel){
                        installer.Commit();
                        Check(installer.Windows.Count==2,"one restore entry per window");
                        var saved=WindowSnapshot.Decode(installer.Windows[0]);
                        var blank=WindowSnapshot.Decode(installer.Windows[1]);
                        Check(saved.path==a.path && saved.view=="split" && saved.left==-900,"file and view");
                        Check(blank.path==null && blank.maximized && blank.view=="source","untitled window");
                    }
                }
                Check(await windowA==!cancel && await windowB==!cancel,"both windows get the same decision");
            }
        }
        using(var pipe=UpdateChannel.Listen(first)){
            var shown=new TaskCompletionSource<bool>();
            var answer=new TaskCompletionSource<WindowSnapshot>();
            var editor=UpdateChannel.Serve(pipe,()=>{shown.SetResult(true);return answer.Task;},()=>answer.TrySetResult(null));
            using(var session=new UpdateSession()){
                var preparing=session.Prepare(new[]{first});
                await shown.Task;
                session.Dispose();
                Check(!await editor,"installer cancellation releases the open save prompt");
                try{Check(!await preparing,"aborted session");}
                catch(System.IO.IOException){}catch(ObjectDisposedException){}
            }
        }
    }
    static void Check(bool condition,string message){
        if(!condition)throw new Exception(message);
    }
    static void Main(string[] args){
        if(args.Length==1 && args[0]=="--exit")return;
        try{MultiWindow().GetAwaiter().GetResult();}
        catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);Environment.Exit(1);}
        var values=new System.Collections.Generic.List<int>();
        var progress=new MsiProgress(values.Add);
        progress.Record(0,100,0,1);
        progress.Record(3,100);
        progress.Record(2,100);
        Check(values.Count==0,"script generation must not fill the progress bar");
        progress.Record(0,1000);
        progress.Record(2,250);
        progress.Record(1,50,1);
        progress.ActionTick();
        progress.BeginAction();
        progress.ActionTick();
        progress.Record(3,500);
        progress.Record(2,15);
        Check(String.Join(",",values)=="25,30","action data and increasing totals");
        progress.Record(2,435);
        progress.Record(2,750);
        progress.Record(0,0);
        Check(String.Join(",",values)=="25,30,50,99","wait for a successful exit before completion");
        progress.Record(0,100,1);
        progress.Record(2,40);
        progress.Record(2,60);
        Check(values[4]==-61 && values[5]==-1,"reverse progress during rollback");
        var external=Setup.Request.Parse(new string[0]);
        Check(external.Parent==0 && !external.Restart.HasValue,"standalone setup");
        int pid;
        using(var process=Process.Start(new ProcessStartInfo(
            System.Reflection.Assembly.GetExecutingAssembly().Location,"--exit"){
              CreateNoWindow=true,UseShellExecute=false
        })){
            pid=process.Id;
            process.WaitForExit();
        }
        var legacy=Setup.Request.Parse(new[]{"--update",pid.ToString()});
        Check(!legacy.Restart.HasValue && legacy.Parent==pid,"legacy update prompts for restart choice");
        Check(!Setup.EditorIds().Contains(pid),"already exited editor");
        foreach(var restart in new[]{false,true}){
            var request=Setup.Request.Parse(new[]{"--update",pid.ToString(),restart?"--restart":"--no-restart"});
            Check(request.Restart==restart && request.Parent==pid,"restart choice");
        }
        foreach(var invalid in new[]{new[]{"--update","-1"},new[]{"--update","abc"},new[]{"--update","2","invalid"}}){
            try{Setup.Request.Parse(invalid);throw new Exception("unexpected arguments accepted");}
            catch(ArgumentException){}
        }
    }
}
