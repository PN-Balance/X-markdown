using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;

// Only signed, stable manifests can authorize a download. URLs are never read from the feed.
internal sealed class UpdateManager {
    internal class Release {
        public string version,releaseDate,channel,sha256;
        public int size {get;set;}
        public string[] changes {get;set;}
        [ScriptIgnore] public string envelope;
        [ScriptIgnore] public int source;
        [ScriptIgnore] public Version Number {get{return Version.Parse(version);}}
    }
    class Signed {public string payload {get;set;} public string signature {get;set;}}
    static readonly string[] Roots={
        "https://gitee.com/li-bai-he-du-fu/xmarkdown/raw/main/",
        "https://raw.githubusercontent.com/PN-Balance/X-markdown/main/"
    };
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=8};
    static string Resource(string name){
        using(var reader=new StreamReader(typeof(UpdateManager).Assembly.GetManifestResourceStream(name)))
            return reader.ReadToEnd();
    }
    readonly string folder,key;
    readonly HttpClient client;
    readonly Release local;
    readonly Action<object> post;
    Release latest;
    bool running;
    CancellationTokenSource download;
    public void CancelDownload(){if(download!=null)download.Cancel();}
    string Cache {get{return Path.Combine(folder,"stable.json");}}
    string Package {get{return Path.Combine(folder,"setup-"+latest.version+"-"+latest.sha256+".exe");}}
    public UpdateManager(Action<object> notify):this(notify,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"X Markdown","Updates"),
        Resource("update-public.xml"),Json.Deserialize<Release>(Resource("release.json")),
        new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){}
    internal UpdateManager(Action<object> notify,string dir,string publicKey,Release installed,HttpMessageHandler handler){
        post=notify;folder=dir;key=publicKey;local=installed;
        client=new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("XMarkdown/"+local.version);
    }
    internal static Release Verify(string raw,string publicKey){
        var signed=Json.Deserialize<Signed>(raw);
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
            rsa.FromXmlString(publicKey);
            if(!rsa.VerifyData(Encoding.UTF8.GetBytes(signed.payload),"SHA256",Convert.FromBase64String(signed.signature)))
                throw new InvalidDataException("清单签名不匹配");
        }
        var r=Json.Deserialize<Release>(signed.payload);
        DateTime date;
        if(r.channel!="stable" || !Regex.IsMatch(r.version,@"\A(0|[1-9]\d{0,4})(\.(0|[1-9]\d{0,4})){2}\z")
            || !DateTime.TryParseExact(r.releaseDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)
            || !Regex.IsMatch(r.sha256,@"\A[0-9a-fA-F]{64}\z") || r.size<1 || r.size>64*1024*1024
            || r.changes==null || r.changes.Length>100)throw new InvalidDataException("无效稳定版清单");
        r.sha256=r.sha256.ToUpperInvariant();
        r.envelope=raw;
        return r;
    }
    internal static Release Choose(Release a,Release b){
        if(a==null)return b;
        if(b==null)return a;
        if(a.Number!=b.Number)return a.Number>b.Number?a:b;
        if(a.sha256!=b.sha256 || a.size!=b.size)throw new InvalidDataException("同版本安装包不一致");
        var earliest=String.CompareOrdinal(a.releaseDate,b.releaseDate)<=0?a:b;
        earliest.source=Math.Min(a.source,b.source);
        return earliest;
    }
    static void Remove(string path){
        try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Cleanup(){
        if(!Directory.Exists(folder))return;
        foreach(var file in Directory.GetFiles(folder)){
            string name=Path.GetFileName(file);
            if(Regex.IsMatch(name,@"\Asetup-\d+\.\d+\.\d+-[0-9A-F]{64}\.exe\z") && (latest==null || file!=Package)){
                Remove(file);
                if(File.Exists(file))RetryCleanup(file);
            }
            if(Regex.IsMatch(name,@"\A[0-9a-f]{32}\.part\z") && File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddHours(-1))
                Remove(file);
        }
    }
    static async void RetryCleanup(string file){
        for(int i=0;i<5 && File.Exists(file);i++){await Task.Delay(1500);Remove(file);}
    }
    void RememberDate(Release r){
        if(r!=null && r.Number==local.Number && r.releaseDate!=null &&
            (local.releaseDate==null || String.CompareOrdinal(r.releaseDate,local.releaseDate)<0))
            local.releaseDate=r.releaseDate;
    }
    void State(string state,int percent=0,bool finished=false,bool checkedOk=false,string message=null,
               string mirror=null,long bytes=0,long speed=0){
        post(new {action="updateState",state=state,percent=percent,finished=finished,checkedOk=checkedOk,
            date=local.releaseDate,release=latest,message=message,mirror=mirror,bytes=bytes,speed=speed});
    }
    // Gitee serves raw main files via its content CDN. Never follow an arbitrary Location.
    async Task<HttpResponseMessage> Get(string url,CancellationToken cancel){
        var uri=new Uri(url);
        for(int hop=0;hop<4;hop++){
            var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel);
            if((int)response.StatusCode<300 || (int)response.StatusCode>=400)return response;
            using(response){
                var location=response.Headers.Location;
                if(location==null)throw new HttpRequestException();
                var next=new Uri(uri,location);
                if(next.Scheme!="https" || !next.IsDefaultPort || next.UserInfo!="" ||
                   (next.Host!=uri.Host && !(uri.Host=="gitee.com" && next.Host=="raw.giteeusercontent.com")))
                    throw new HttpRequestException();
                uri=next;
            }
        }
        throw new HttpRequestException();
    }
    async Task<Release> Fetch(int index){
        string root=Roots[index];
        using(var timeout=new CancellationTokenSource(6000)){
            try{
                using(var response=await Get(root+"update.json",timeout.Token)){
                    if(response.StatusCode==HttpStatusCode.NotFound){
                        // Older public branches only expose a version. Never execute the module.
                        using(var old=await Get(root+"desktop/version.mjs",timeout.Token)){
                            old.EnsureSuccessStatusCode();
                            var match=Regex.Match(await ReadSmall(old,timeout.Token),@"\A\uFEFF?\s*export const version = '(\d{1,5}\.\d{1,5}\.\d{1,5})';");
                            if(!match.Success)return null;
                            return new Release{version=match.Groups[1].Value,channel="legacy"};
                        }
                    }
                    response.EnsureSuccessStatusCode();
                    var release=Verify(await ReadSmall(response,timeout.Token),key);
                    release.source=index;
                    return release;
                }
            }catch(Exception){return null;}
        }
    }
    static async Task<string> ReadSmall(HttpResponseMessage response,CancellationToken cancel){
        using(var input=await response.Content.ReadAsStreamAsync())
        using(var registration=cancel.Register(input.Dispose))
        using(var buffer=new MemoryStream()){
            var block=new byte[4096];int n;
            while((n=await input.ReadAsync(block,0,block.Length,cancel))>0){
                if(buffer.Length+n>65536)throw new InvalidDataException();
                buffer.Write(block,0,n);
            }
            return Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF');
        }
    }
    static bool Matches(Stream input,Release release){
        if(input.Length!=release.size)return false;
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(input)).Replace("-","")==release.sha256;
    }
    async Task<bool> Ready(){
        if(latest==null || !File.Exists(Package))return false;
        var file=Package;
        bool ok=await Task.Run(()=>{
            using(var stream=File.OpenRead(file))return Matches(stream,latest);
        });
        if(!ok)Remove(file);
        return ok;
    }
    async Task Check(){
        var feeds=await Task.WhenAll(Fetch(0),Fetch(1));
        Release selected=null;
        bool legacyNew=false;
        foreach(var item in feeds){
            if(item==null)continue;
            if(item.channel=="legacy"){legacyNew|=item.Number>local.Number;continue;}
            selected=Choose(selected,item);
        }
        bool ok=feeds[0]!=null || feeds[1]!=null;
        foreach(var item in feeds)if(item!=null && item.channel=="stable")RememberDate(item);
        if(selected!=null && selected.Number>=local.Number){
            selected=Choose(selected,latest);
            string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
            try{
                File.WriteAllText(tmp,selected.envelope,new UTF8Encoding(false));
                if(File.Exists(Cache))File.Replace(tmp,Cache,null);else File.Move(tmp,Cache);
            }finally{Remove(tmp);}
            if(selected.Number>local.Number)latest=selected;
            Cleanup();
        }
        string status=latest!=null?(await Ready()?"ready":"available"):!ok?"offline":legacyNew?"unsigned":"current";
        State(status,0,true,ok, !ok?"检查失败，请检查网络或版本清单":null);
    }
    async Task Transfer(string url,string mirror,string tmp,CancellationToken cancel){
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            timeout.CancelAfter(90000);
            using(var response=await Get(url,timeout.Token)){
                response.EnsureSuccessStatusCode();
                long? size=response.Content.Headers.ContentLength;
                if(size.HasValue && size!=latest.size)throw new InvalidDataException();
                using(var input=await response.Content.ReadAsStreamAsync())
                using(var registration=timeout.Token.Register(input.Dispose))
                using(var output=new FileStream(tmp,FileMode.Create,FileAccess.ReadWrite,FileShare.None,65536,true)){
                    int n;
                    long last=0;
                    var clock=Stopwatch.StartNew();
                    byte[] buffer=new byte[65536];
                    while((n=await input.ReadAsync(buffer,0,buffer.Length,timeout.Token))>0){
                        if(output.Length+n>latest.size)throw new InvalidDataException();
                        await output.WriteAsync(buffer,0,n,timeout.Token);
                        int progress=(int)(output.Position*100/latest.size);
                        long elapsed=clock.ElapsedMilliseconds;
                        if(elapsed-last>=150 || progress==100){
                            last=elapsed;
                            State("downloading",progress,mirror:mirror,bytes:output.Position,
                                speed:output.Position*1000/Math.Max(1,elapsed));
                        }
                    }
                    output.Position=0;
                    if(!await Task.Run(()=>Matches(output,latest)))throw new InvalidDataException();
                }
            }
        }
    }
    async Task Download(CancellationToken cancel){
        if(await Ready()){State("ready",100,true);return;}
        string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
        bool invalid=false;
        try{
            for(int attempt=0;attempt<2;attempt++){
                cancel.ThrowIfCancellationRequested();
                int index=(latest.source+attempt)%2;
                string url=Roots[index]+"X-markdown-Setup.exe";
                string mirror=index==0?"Gitee":"GitHub";
                try{
                    State("downloading",mirror:mirror);
                    await Transfer(url,mirror,tmp,cancel);
                    cancel.ThrowIfCancellationRequested();
                    if(File.Exists(Package))File.Replace(tmp,Package,null);
                    else File.Move(tmp,Package);
                    State("ready",100,true);return;
                }catch(InvalidDataException){invalid=true;}
                catch(HttpRequestException){}
                catch(OperationCanceledException){}
                catch(ObjectDisposedException){}
                catch(IOException){}
                cancel.ThrowIfCancellationRequested();
            }
            if(invalid)State("invalid",0,true,false,"安装包校验失败，已拦截");
            else State("retry",0,true,false,"下载失败，请重试");
        }finally{Remove(tmp);}
    }
    public async Task Handle(string action){
        if(running)return;
        running=true;
        try{
            Directory.CreateDirectory(folder);
            if(action=="updateRestore"){
                if(File.Exists(Cache)){
                    try{
                        var cached=Verify(File.ReadAllText(Cache),key);
                        RememberDate(cached);
                        if(cached.Number>local.Number)latest=cached;
                    }catch(Exception){Remove(Cache);}
                }
                Cleanup();
                State(latest==null?"idle":await Ready()?"ready":"available");
            }else if(action=="updateCheck")await Check();
            else if(action=="updateDownload" && latest!=null){
                using(var token=new CancellationTokenSource()){
                    download=token;
                    try{await Download(token.Token);}
                    catch(OperationCanceledException){State("available",0,true,false,"下载已取消");}
                    catch(Exception){State("retry",0,true,false,"下载失败，请检查网络和存储空间");}
                    finally{download=null;}
                }
            }
            else if(action=="updateDiscard" && latest!=null){
                Remove(Package);State("available",0,true);
            }
        }catch(InvalidDataException){
            latest=null;Remove(Cache);Cleanup();
            State("blocked",0,true,false,"同版本安装包不一致，已停止更新");
        }catch(Exception){State("offline",0,true,false,"更新失败，请检查网络和缓存目录");}
        finally{running=false;}
    }
    public bool CanInstall {get{return !running && latest!=null && File.Exists(Package);}}
    public void Expired(){
        if(latest!=null)State("retry",0,true,false,"安装包已失效，请重新下载");
    }
    public bool TryLaunch(bool restart){
        if(!CanInstall)throw new IOException("安装包已失效，请重新下载。");
        // Deny changes to the checked file until Windows has started it.
        using(var file=File.OpenRead(Package)){
            if(!Matches(file,latest)){
                file.Close();
                Remove(Package);
                State("invalid",0,true,false,"安装包校验失败，已取消安装");
                return false;
            }
            string args="--update "+Process.GetCurrentProcess().Id+(restart?" --restart":" --no-restart");
            using(var process=Process.Start(new ProcessStartInfo(Package,args){
                UseShellExecute=false,WorkingDirectory=folder
            })){
                if(process==null)throw new IOException("无法启动安装程序。");
                return true;
            }
        }
    }
}
