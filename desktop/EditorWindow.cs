using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: System.Reflection.AssemblyCompany("PNBlance")]

class EditorWindow : Form {
    readonly WebView2 web = new WebView2();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    readonly List<string> visits=new List<string>();
    int visitIndex=-1;
    string path, initial, newline = Environment.NewLine;
    // Folder of the open document plus a per-document revision, used to serve images
    // the document references with relative paths.
    const string DocOrigin = "https://xmdocs.local/";
    string folder;
    int revision;
    Encoding encoding = new UTF8Encoding(false, true);
    bool dirty, closing, fullscreen;
    // Polls the open document so edits made by another program show up here.
    readonly Timer watch = new Timer { Interval = 1000 };
    DateTime stamp; long fileSize;
    bool externalSeen;
    Rectangle previousBounds;
    FormWindowState previousState;
    void ToggleFullscreen() {
        if (!fullscreen) {
            previousState = WindowState;
            previousBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var screen = Screen.FromHandle(Handle);
            fullscreen = true;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = screen.Bounds;
        } else {
            fullscreen = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = FormWindowState.Normal;
            Bounds = previousBounds;
            WindowState = previousState;
        }
        Post(new { action="windowState", fullscreen=fullscreen, pinned=TopMost });
    }
    const string Page = "https://xmarkdown.local/index.html";

    // Nominal metrics in this file are designed at 96 DPI. The process is per-monitor
    // DPI aware (desktop/app.manifest), so a scaled display needs these values scaled
    // as well; otherwise the content would be laid out for 96 DPI inside a native
    // window and clipped. On a DPI-unaware process ScreenDpi() reports 96 and the
    // factors stay 1.
    static readonly int dpi = ScreenDpi();
    static int ScreenDpi(){using(var screen=Graphics.FromHwnd(IntPtr.Zero))return (int)screen.DpiX;}
    static int Scaled(int value){return (int)Math.Round(value*dpi/96.0);}

    // A 1180x780 design at 150% needs 1770x1170 pixels, which does not fit a
    // 1366x768 or 1920x1080 screen once Windows scales it up. Keep the window
    // inside the working area so the layout is never cut off.
    static Size FitToScreen(int width, int height){
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        return new Size(Math.Min(width, area.Width), Math.Min(height, area.Height));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int dark = 1, chrome = 0x231e1d;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 34, ref chrome, 4);
        DwmSetWindowAttribute(Handle, 35, ref chrome, 4);
    }

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);

    protected override void WndProc(ref Message m) {
        const int WM_NCCALCSIZE = 0x83;
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero) {
            int top = Marshal.ReadInt32(m.LParam, 4);
            base.WndProc(ref m);
            // Maximized windows extend beyond the monitor by the resize frame.
            int inset = IsZoomed(m.HWnd) && !fullscreen
                ? Math.Max(0, Screen.FromHandle(m.HWnd).WorkingArea.Top - top) : 0;
            Marshal.WriteInt32(m.LParam, 4, top + inset);
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }
    [STAThread] static void Main(string[] args) {
        Application.EnableVisualStyles();
        Application.Run(new EditorWindow(args.Length == 0 ? null : args[0]));
    }
    EditorWindow(string document) {
        initial = document;
        Text = "X Markdown";
        Size size = FitToScreen(Scaled(1180), Scaled(780));
        Width = size.Width; Height = size.Height;
        MinimumSize = new Size(Math.Min(Scaled(600), size.Width), Math.Min(Scaled(420), size.Height));
        BackColor = Color.FromArgb(29,30,35);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        web.DefaultBackgroundColor = BackColor;
        web.Dock = DockStyle.Fill; Controls.Add(web);
        watch.Tick += delegate { PollFile(); };
        watch.Start();
        Shown += async delegate {
            try {
                string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"X Markdown","WebView");
                var environment = await CoreWebView2Environment.CreateAsync(null, profile, new CoreWebView2EnvironmentOptions("--host-resolver-rules=\"MAP xmarkdown.local 127.0.0.1\""));
                await web.EnsureCoreWebView2Async(environment);
                var core = web.CoreWebView2;
                core.Settings.IsNonClientRegionSupportEnabled = true;
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.AreBrowserAcceleratorKeysEnabled=false;
                core.SetVirtualHostNameToFolderMapping("xmarkdown.local", Path.Combine(Application.StartupPath,"ui"),CoreWebView2HostResourceAccessKind.DenyCors);
                // Document images are served from disk by the host. A virtual host name
                // mapping cannot be used here: it has to be registered before navigating
                // and cannot be pointed at another folder afterwards, so it cannot follow
                // whichever document is open.
                core.AddWebResourceRequestedFilter(DocOrigin+"*", CoreWebView2WebResourceContext.Image);
                core.WebResourceRequested += ServeImage;
                core.NavigationStarting += (s,e) => { if(e.Uri.Split('#')[0] != Page){e.Cancel=true;if(e.IsUserInitiated)OpenWebLink(e.Uri);} };
                core.NewWindowRequested += (s,e) => { e.Handled=true;if(e.IsUserInitiated)OpenWebLink(e.Uri); };
                core.WebMessageReceived += Receive;
                core.Navigate(Page);
            } catch(Exception ex) { MessageBox.Show("请检查 Microsoft Edge WebView2 运行时。\n"+ex.Message,Text); Close(); }
        };
        FormClosing += async (s,e) => {
            if (!dirty || closing) return;
            e.Cancel=true;
            var answer=await Prompt();
            if(answer==DialogResult.Cancel) return;
            try {
                if(answer==DialogResult.Yes) {
                    var snapshot=await web.CoreWebView2.ExecuteScriptAsync("document.getElementById('source').value");
                    if(!Save(json.Deserialize<string>(snapshot),false)) return;
                }
                closing=true; BeginInvoke(new Action(Close));
            } catch(Exception ex){MessageBox.Show(ex.Message,Text);}
        };
    }
    System.Threading.Tasks.TaskCompletionSource<DialogResult> pendingChoice;
    async System.Threading.Tasks.Task<DialogResult> Prompt(){
        if(pendingChoice!=null)return DialogResult.Cancel;
        pendingChoice=new System.Threading.Tasks.TaskCompletionSource<DialogResult>();
        try{Post(new {action="askSave"});return await pendingChoice.Task;}
        finally{pendingChoice=null;}
    }
    void Post(object value){web.CoreWebView2.PostWebMessageAsJson(json.Serialize(value));}
    string ReadFile(string file){
        byte[] bytes=File.ReadAllBytes(file);
        bool bom = bytes.Length>=3 && bytes[0]==239 && bytes[1]==187 && bytes[2]==191;
        string text;
        using(var reader=new StreamReader(new MemoryStream(bytes),new UTF8Encoding(false,true),true)){
            text=reader.ReadToEnd();
            encoding = reader.CurrentEncoding.CodePage==65001 ? new UTF8Encoding(bom,true) : reader.CurrentEncoding;
        }
        return text;
    }
    void Remember(){
        try{ var info=new FileInfo(path); stamp=info.LastWriteTimeUtc; fileSize=info.Length; externalSeen=false; }
        catch{ stamp=DateTime.MinValue; fileSize=-1; }
    }
    // Relative image paths in a document point at files next to it; the page asks for
    // them under DocOrigin and they are read from the open document's folder here.
    static string Mime(string file) {
        switch (Path.GetExtension(file).ToLowerInvariant()) {
            case ".png": return "image/png";
            case ".jpg": case ".jpeg": return "image/jpeg";
            case ".gif": return "image/gif";
            case ".webp": return "image/webp";
            case ".bmp": return "image/bmp";
            case ".svg": return "image/svg+xml";
            case ".ico": return "image/x-icon";
            case ".avif": return "image/avif";
            default: return "application/octet-stream";
        }
    }
    void ServeImage(object sender, CoreWebView2WebResourceRequestedEventArgs e) {
        Stream body = null;
        int status = 404;
        string mime = "text/plain";
        try {
            // https://xmdocs.local/<revision>/<relative path>
            string[] parts = new Uri(e.Request.Uri).AbsolutePath.TrimStart('/').Split(new[] { '/' }, 2);
            string relative = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            string root = folder;
            if (root != null && relative.Length > 0) {
                string allowed = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
                // Only files inside the document's own folder are readable this way.
                if (full.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) {
                    body = File.OpenRead(full);
                    status = 200;
                    mime = Mime(full);
                }
            }
        } catch (Exception) { }
        try {
            e.Response = web.CoreWebView2.Environment.CreateWebResourceResponse(
                body, status, status == 200 ? "OK" : "Not Found", "Content-Type: " + mime);
        } catch (Exception) { if (body != null) body.Dispose(); }
    }
    // Kept separate from the document path so a reopened document can refresh images.
    object LoadMessage(string text, bool external) {
        return new { action="load", name=Path.GetFileName(path), path=path, text=text,
            back=visitIndex>0, forward=visitIndex<visits.Count-1, external=external,
            dir=folder!=null, token=revision };
    }
    void Open(string next,int index=-1){
        string text=ReadFile(next);
        newline=text.Contains("\r\n")?"\r\n":text.Contains("\n")?"\n":Environment.NewLine;
        path=next;dirty=false;Text=Path.GetFileName(path)+" · X Markdown";
        if(index>=0)visitIndex=index;
        else if(visitIndex<0 || !String.Equals(visits[visitIndex],next,StringComparison.OrdinalIgnoreCase)){
            visits.RemoveRange(visitIndex+1,visits.Count-visitIndex-1);
            visits.Add(next);visitIndex=visits.Count-1;
        }
        Remember();
        revision++;
        folder=Path.GetDirectoryName(path);
        Post(LoadMessage(text,false));
    }
    // Re-reads the open file from disk without touching the visit history.
    void Reload(){
        if(path==null)return;
        string text;
        try{ text=ReadFile(path); }catch(Exception){ return; }
        newline=text.Contains("\r\n")?"\r\n":text.Contains("\n")?"\n":Environment.NewLine;
        dirty=false;Text=Path.GetFileName(path)+" · X Markdown";
        Remember();
        revision++;
        folder=Path.GetDirectoryName(path);
        Post(LoadMessage(text,true));
    }
    // Another program touched the file: reload when it is safe, otherwise just tell the page.
    void PollFile(){
        if(path==null || closing)return;
        DateTime when; long size;
        try{ var info=new FileInfo(path); when=info.LastWriteTimeUtc; size=info.Length; }
        catch{ return; }
        if(when==stamp && size==fileSize)return;
        if(dirty){
            if(!externalSeen){
                externalSeen=true;
                Text=Path.GetFileName(path)+" · X Markdown（已被外部修改）";
                if(web.CoreWebView2!=null)Post(new {action="external"});
            }
            return;
        }
        Reload();
    }
    bool Save(string text,bool asNew){
        string next=path;
        if(next==null || asNew) using(var dlg=new SaveFileDialog{Filter="Markdown|*.md|所有文件|*.*",FileName=path==null?"笔记.md":Path.GetFileName(path)}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return false;next=dlg.FileName;
        }
        string temp=Path.Combine(Path.GetDirectoryName(next),Guid.NewGuid()+".tmp");
        try{
            File.WriteAllText(temp,text.Replace("\r\n","\n").Replace("\n",newline),encoding);
            if(File.Exists(next))File.Replace(temp,next,null);else File.Move(temp,next);
        } finally {if(File.Exists(temp))File.Delete(temp);}
        path=next;dirty=false;Text=Path.GetFileName(path)+" · X Markdown";Remember();return true;
    }
    void OpenWebLink(string address){
        Uri uri;
        if(!Uri.TryCreate(address,UriKind.Absolute,out uri) ||
           (uri.Scheme!=Uri.UriSchemeHttps && uri.Scheme!=Uri.UriSchemeHttp) ||
           String.IsNullOrEmpty(uri.Host) || uri.Host=="xmarkdown.local")return;
        try{
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
        }catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(this,"无法打开默认浏览器。\n"+ex.Message,Text);}
    }
    async void Receive(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(e.Source.Split('#')[0]!=Page)return;
        try{
            var data=json.Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);
            string action=(string)data["action"];
            if(action=="fullscreen"){ToggleFullscreen();return;}
            if(action=="pin"){TopMost=!TopMost;Post(new {action="windowState",fullscreen=fullscreen,pinned=TopMost});return;}
            if(action=="saveChoice"){
                var choice=(string)data["choice"];
                if(pendingChoice!=null)pendingChoice.TrySetResult(choice=="save"?DialogResult.Yes:choice=="discard"?DialogResult.No:DialogResult.Cancel);
                return;
            }
            if(action=="fonts"){
                var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
                using(var fonts = new System.Drawing.Text.InstalledFontCollection()){
                    foreach(var family in fonts.Families) using(family){names.Add(family.Name);}
                }
                Post(new {action="fonts",names=new List<string>(names)});
                return;
            }
            if(action=="appearance"){
                var color = (string)data["color"];
                if(color=="light" || color=="dark"){
                    BackColor=color=="light"?Color.FromArgb(246,246,249):Color.FromArgb(29,30,35);
                    web.DefaultBackgroundColor=BackColor;
                    int frame=ColorTranslator.ToWin32(BackColor);
                    DwmSetWindowAttribute(Handle,34,ref frame,4);
                    DwmSetWindowAttribute(Handle,35,ref frame,4);
                }
                return;
            }
            if(action=="windowMenu"){
                Post(new {action="windowMenu",x=Convert.ToInt32(data["x"]),y=Convert.ToInt32(data["y"]),maximized=WindowState==FormWindowState.Maximized});
                return;
            }
            if(action=="dragWindow" || action=="moveWindow" || action=="sizeWindow"){
                if(fullscreen || (action=="dragWindow" && Control.MouseButtons!=MouseButtons.Left))return;
                ReleaseCapture();
                int command=action=="dragWindow"?0xf012:action=="moveWindow"?0xf010:0xf000;
                SendMessage(Handle,0x112,new IntPtr(command),IntPtr.Zero);return;
            }
            // The page owns the top strip (see desktop/resizer.js) so a modal backdrop can
            // dim it together with the rest of the document; hand the drag to Windows as
            // a native top-border resize.
            if(action=="resizeTop"){
                if(fullscreen)return;
                ReleaseCapture();
                SendMessage(Handle,0xA1,new IntPtr(12),IntPtr.Zero);return;
            }
            if(action=="minimize"){WindowState=FormWindowState.Minimized;return;}
            if(action=="maximize"){if(fullscreen){ToggleFullscreen();return;}WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;return;}
            if(action=="close"){Close();return;}
            if(action=="ready"){if(initial!=null){Open(Path.GetFullPath(initial));initial=null;}return;}
            if(action=="dirty"){dirty=true;return;}
            if(action=="feedback"){MessageBox.Show((string)data["message"],Text);return;}
            if(action=="browseDirectory"){
                string folder=(string)data["folder"];
                if(folder=="")folder=path==null?Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):Path.GetDirectoryName(path);
                var entries=new List<object>();string parent=null;
                if(folder=="::drives"){
                    foreach(var drive in DriveInfo.GetDrives())entries.Add(new {name=drive.Name,path=drive.Name,dir=true});
                }else{
                    folder=Path.GetFullPath(folder);
                    var info=new DirectoryInfo(folder);parent=info.Parent==null?"::drives":info.Parent.FullName;
                    var dirs=info.GetDirectories();Array.Sort(dirs,(a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));
                    foreach(var d in dirs)entries.Add(new {name=d.Name,path=d.FullName,dir=true});
                    var files=info.GetFiles();Array.Sort(files,(a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));
                    foreach(var f in files)if(System.Text.RegularExpressions.Regex.IsMatch(f.Extension,@"^\.(md|markdown|mdown|txt)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))entries.Add(new {name=f.Name,path=f.FullName,dir=false});
                }
                Post(new {action="directory",folder=folder,parent=parent,entries=entries,locate=data.ContainsKey("locate") && Convert.ToBoolean(data["locate"])});return;
            }
            if(action=="outputPdf" || action=="outputHtml"){
                bool pdf=action=="outputPdf";
                using(var dlg=new SaveFileDialog{Filter=pdf?"PDF|*.pdf":"HTML|*.html",FileName=(path==null?"笔记":Path.GetFileNameWithoutExtension(path))+(pdf?".pdf":".html")}){
                    if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                    string temp=Path.Combine(Path.GetDirectoryName(dlg.FileName),Guid.NewGuid()+(pdf?".pdf":".tmp"));
                    try{
                        if(pdf){if(!await web.CoreWebView2.PrintToPdfAsync(temp))throw new IOException("PDF 生成失败");}
                        else File.WriteAllText(temp,(string)data["html"],new UTF8Encoding(false));
                        if(File.Exists(dlg.FileName))File.Replace(temp,dlg.FileName,null);else File.Move(temp,dlg.FileName);
                    }finally{if(File.Exists(temp))File.Delete(temp);}
                }
                return;
            }
            string text=(string)data["text"];
            if(action=="navigate"||action=="openListed"){
                int index=action=="navigate"?visitIndex+Convert.ToInt32(data["step"]):-1;
                if(action=="navigate" && (index<0||index>=visits.Count))return;
                string next=index<0?(string)data["file"]:visits[index];
                if(!File.Exists(next))throw new FileNotFoundException("文件已移动或不存在",next);
                if(dirty){var answer=await Prompt();if(answer==DialogResult.Cancel || (answer==DialogResult.Yes&&!Save(text,false)))return;}
                Open(next,index);return;
            }
            if(action=="closeFile"){
                if(dirty){
                    var answer=await Prompt();
                    if(answer==DialogResult.Cancel || (answer==DialogResult.Yes && !Save(text,false)))return;
                }
                if(fullscreen)ToggleFullscreen();
                path=null;dirty=false;encoding=new UTF8Encoding(false,true);newline=Environment.NewLine;
                folder=null;
                Text="X Markdown";Post(new {action="closed"});return;
            }
            if(action=="reload"){
                if(path==null)return;
                if(dirty){
                    var answer=await Prompt();
                    if(answer==DialogResult.Cancel || (answer==DialogResult.Yes && !Save(text,false)))return;
                }
                Reload();return;
            }
            if(action=="open")using(var dlg=new OpenFileDialog{Filter="Markdown|*.md;*.markdown;*.txt|所有文件|*.*"}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                if(dirty){var answer=await Prompt();if(answer==DialogResult.Cancel || (answer==DialogResult.Yes && !Save(text,false)))return;}
                Open(dlg.FileName);
            }
            if((action=="save" || action=="saveAs") && Save(text,action=="saveAs"))
                Post(new {action="saved",path=path,name=Path.GetFileName(path),version=data["version"]});
        } catch(Exception ex){MessageBox.Show(ex.Message,Text);}
    }
}


