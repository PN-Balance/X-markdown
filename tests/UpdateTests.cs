using System;
using System.Net;
using System.Net.Http;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal sealed class TestFeed : HttpMessageHandler {
    static readonly RSACryptoServiceProvider signer=new RSACryptoServiceProvider(2048,new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey});
    public static string Key {get{return signer.ToXmlString(false);}}
    public static readonly byte[] Package=Encoding.UTF8.GetBytes("test bytes only - not an executable");
    public static string Manifest(string version,string date,string channel="stable",byte[] data=null){
        var json=new JavaScriptSerializer();
        var bytes=data??Package;
        string sha;
        using(var hash=SHA256.Create())sha=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
        string payload=json.Serialize(new {version=version,releaseDate=date,channel=channel,size=bytes.Length,sha256=sha,
            changes=new[]{"优化文档预览与大纲交互","改善编辑器性能与稳定性"}});
        return json.Serialize(new {payload=payload,signature=Convert.ToBase64String(signer.SignData(Encoding.UTF8.GetBytes(payload),"SHA256"))});
    }
    public string gitee=Manifest("1.0.5","2026-12-26"),github=Manifest("1.0.5","2026-12-25");
    public bool badDownload,legacy,redirect,untrusted,slow,offline;
    class Throttled : MemoryStream {
        public Throttled(byte[] bytes):base(bytes){}
        public override async Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token){
            await Task.Delay(180,token);
            return Read(buffer,offset,Math.Min(count,Math.Max(1,Package.Length/12)));
        }
    }
    public int attempts;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        bool first=request.RequestUri.Host=="gitee.com";
        if(first && redirect){
            var response=new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location=new Uri("https://"+(untrusted?"example.org":"raw.giteeusercontent.com")+request.RequestUri.AbsolutePath);
            return Task.FromResult(response);
        }
        var path=request.RequestUri.AbsolutePath;
        if(!path.Contains("/main/"))throw new Exception("unexpected branch");
        if(path.EndsWith("update.json")){
            var text=first || request.RequestUri.Host=="raw.giteeusercontent.com"?gitee:github;
            if(legacy)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if(text==null)throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage{Content=new StringContent(text)});
        }
        if(path.EndsWith("desktop/version.mjs"))
            return Task.FromResult(new HttpResponseMessage{Content=new StringContent("export const version = '1.0.3';")});
        if(!path.EndsWith("/X-markdown-Setup.exe"))throw new Exception();
        attempts++;
        if(offline)throw new HttpRequestException();
        if(slow)return Task.FromResult(new HttpResponseMessage{Content=new StreamContent(new Throttled(Package))});
        return Task.FromResult(new HttpResponseMessage{Content=new ByteArrayContent(
            badDownload || attempts==1?new byte[Package.Length]:Package)});
    }
}
internal class UpdateTests {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine(name);
    }
    static void Main(){
        var feed=new TestFeed();
        string dir=Path.GetFullPath(".");
        var json=new JavaScriptSerializer();
        string state="";
        Action<object> capture=o=>state=json.Serialize(o);
        var local=new UpdateManager.Release{version="1.0.4"};
        var m=new UpdateManager(capture,dir,TestFeed.Key,local,feed);
        Action<string> call=a=>m.Handle("update"+a).GetAwaiter().GetResult();
        call("Restore");call("Check");
        Check(state.Contains("available") && state.Contains("2026-12-25") && feed.attempts==0,"earliest date, no automatic download");
        call("Download");
        Check(m.CanInstall && state.Contains("ready") && feed.attempts==2,"bad hash rejected, mirror succeeded");
        m=new UpdateManager(capture,dir,TestFeed.Key,local,feed);
        call("Restore");Check(m.CanInstall && state.Contains("ready"),"verified deferred install restored offline");
        var pending=Directory.GetFiles(dir,"setup-*.exe")[0];
        File.WriteAllText(pending,"changed since download");
        call("Restore");
        Check(!m.CanInstall && !File.Exists(pending),"modified cached download rejected");
        call("Download");
        call("Discard");Check(!m.CanInstall && Directory.GetFiles(dir,"setup-*.exe").Length==0,"discard cleaned up");
        feed.badDownload=true;call("Download");
        Check(state.Contains("invalid") && !m.CanInstall && Directory.GetFiles(dir,"*.part").Length==0,"corrupt downloads removed");
        feed.badDownload=false;feed.offline=true;call("Download");
        Check(state.Contains("retry") && !m.CanInstall,"network failure is retryable");
        feed.offline=false;feed.slow=true;
        int before=feed.attempts;
        var firstProgress=new TaskCompletionSource<string>();
        m=new UpdateManager(o=>{
            capture(o);
            if(state.Contains("downloading") && !state.Contains("\"speed\":0"))firstProgress.TrySetResult(state);
        },dir,TestFeed.Key,local,feed);
        call("Restore");
        var download=m.Handle("updateDownload");
        Check(firstProgress.Task.Wait(3000) && firstProgress.Task.Result.Contains("Gitee"),"live source, byte count and speed");
        m.CancelDownload();
        download.GetAwaiter().GetResult();
        Check(state.Contains("available") && feed.attempts==before+1 && !m.CanInstall &&
            Directory.GetFiles(dir,"*.part").Length==0,"cancel stops both mirrors and cleans partial download");
        feed.slow=false;
        feed.gitee=TestFeed.Manifest("1.0.5","2026-12-25","stable",new byte[3]);
        call("Check");Check(state.Contains("blocked"),"conflicting hashes block installation");
        feed.github=null;feed.gitee=feed.gitee.Replace("1.0.5","1.0.6");call("Check");
        Check(state.Contains("offline"),"forged signature rejected");
        feed.gitee=TestFeed.Manifest("1.0.5","2026-12-25","preview");call("Check");
        Check(state.Contains("offline"),"preview not eligible");
        feed.legacy=true;call("Check");Check(state.Contains("current"),"legacy main read without executing code");
        feed.legacy=false;feed.gitee=TestFeed.Manifest("1.0.3","2026-12-25");call("Check");
        Check(state.Contains("current"),"no downgrade when one source offline");
        feed.redirect=true;call("Check");
        Check(state.Contains("current"),"Gitee raw CDN redirect");
        feed.untrusted=true;call("Check");
        Check(state.Contains("offline"),"reject unexpected redirects");
        feed.redirect=false;
        feed.gitee=TestFeed.Manifest("1.0.9","2026-12-26");feed.github=TestFeed.Manifest("1.0.10","2026-12-27");call("Check");
        Check(state.Contains("1.0.10"),"numeric version comparison");
        feed.badDownload=false;call("Download");
        File.WriteAllText("other.exe","unrelated file");
        m=new UpdateManager(capture,dir,TestFeed.Key,new UpdateManager.Release{version="1.0.10"},feed);
        call("Restore");
        Check(state.Contains("2026-12-27") && !m.CanInstall && Directory.GetFiles(dir,"setup-*.exe").Length==0 && File.Exists("other.exe"),"cleanup after upgrade");
    }
}
