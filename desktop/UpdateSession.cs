using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// A snapshot is passed directly to one replacement window, never to the MSI.
// Unsaved text stays in the editor until the user saves or discards it.
internal sealed class WindowSnapshot {
    public string path {get;set;}
    public string view {get;set;}
    public int left {get;set;}
    public int top {get;set;}
    public int width {get;set;}
    public int height {get;set;}
    public bool maximized {get;set;}
    public bool minimized {get;set;}

    public string Encode(){
        string json=new JavaScriptSerializer().Serialize(this);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }
    public static WindowSnapshot Decode(string encoded){
        if(String.IsNullOrEmpty(encoded) || encoded.Length>30000)throw new InvalidDataException("窗口信息无效。");
        var json=Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        var result=new JavaScriptSerializer().Deserialize<WindowSnapshot>(json);
        if(result==null || (result.path!=null && !Path.IsPathRooted(result.path)) ||
           (result.view!="preview" && result.view!="split" && result.view!="source"))
            throw new InvalidDataException("窗口信息无效。");
        return result;
    }
}

// One local connection per window. A disconnected installer means abort;
// the only instruction that permits closing a prepared window is "commit".
internal static class UpdateChannel {
    static string Name(int pid){return "XMarkdown.Window.v1."+pid;}
    public static NamedPipeServerStream Listen(int pid){
        var acl=new PipeSecurity();
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        using(var user=WindowsIdentity.GetCurrent())
            acl.AddAccessRule(new PipeAccessRule(user.User,PipeAccessRights.FullControl,AccessControlType.Allow));
        return new NamedPipeServerStream(Name(pid),PipeDirection.InOut,1,PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,4096,4096,acl);
    }
    public static NamedPipeClientStream Connect(int pid){
        var pipe=new NamedPipeClientStream(".",Name(pid),PipeDirection.InOut,PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        try{pipe.Connect(800);return pipe;}
        catch{pipe.Dispose();throw;}
    }
    public static StreamWriter Writer(Stream stream){
        return new StreamWriter(stream,new UTF8Encoding(false),1024,true){AutoFlush=true};
    }
    public static async Task<bool> Serve(NamedPipeServerStream pipe,Func<Task<WindowSnapshot>> prepare,Action cancel){
        await pipe.WaitForConnectionAsync();
        using(var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true))
        using(var writer=Writer(pipe)){
            if(await reader.ReadLineAsync()!="prepare")return false;
            var decision=reader.ReadLineAsync();
            var pending=prepare();
            if(await Task.WhenAny(pending,decision)==decision){
                cancel();
                await pending;
                return false;
            }
            var window=await pending;
            if(window==null){await writer.WriteLineAsync("cancel");return false;}
            await writer.WriteLineAsync(window.Encode());
            return await decision=="commit";
        }
    }
}

internal sealed class UpdateSession : IDisposable {
    sealed class Peer {
        internal NamedPipeClientStream pipe;
        internal StreamWriter writer;
        internal StreamReader reader;
        internal string snapshot;
    }
    readonly List<Peer> peers=new List<Peer>();
    bool disposed;
    public readonly List<string> Windows=new List<string>();

    public async Task<bool> Prepare(IEnumerable<int> ids){
        // Connect to every editor before prompting any of them. Older clients
        // without a channel must be closed manually; never guess their answer.
        foreach(int id in ids){
            if(disposed)return false;
            var pipe=await Task.Run(()=>UpdateChannel.Connect(id));
            if(disposed){pipe.Dispose();return false;}
            peers.Add(new Peer{pipe=pipe,writer=UpdateChannel.Writer(pipe),reader=new StreamReader(pipe)});
        }
        foreach(var peer in peers){
            await peer.writer.WriteLineAsync("prepare");
            string reply=await peer.reader.ReadLineAsync();
            if(disposed || reply==null || reply=="cancel")return false;
            WindowSnapshot.Decode(reply);
            peer.snapshot=reply;
        }
        return !disposed;
    }
    public void Commit(){
        if(disposed)throw new ObjectDisposedException("UpdateSession");
        foreach(var peer in peers)
            if(peer.snapshot==null || !peer.pipe.IsConnected)throw new IOException("编辑器已断开连接。");
        foreach(var peer in peers){
            peer.writer.WriteLine("commit");
            Windows.Add(peer.snapshot);
        }
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        foreach(var peer in peers)peer.pipe.Dispose();
    }
}
