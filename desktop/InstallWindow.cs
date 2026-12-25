using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class InstallWindow : Form {
    readonly Color ink,muted,accent,line;
    readonly Label title=new Label(),message=new Label();
    readonly FlowLayoutPanel actions=new FlowLayoutPanel();
    readonly Label percentage=new Label();
    sealed class Track : Panel {
        internal Track(){DoubleBuffered=true;}
    }
    readonly Track bar=new Track();
    readonly PictureBox logo=new PictureBox();
    bool installing;
    int percent;
    string directory,log;
    UpdateSession pending;
    readonly List<string> windows=new List<string>();
    internal int Result=Setup.Cancelled;
    static Color Mix(Color bg,Color fg,int percent){
        return Color.FromArgb(bg.R+(fg.R-bg.R)*percent/100,bg.G+(fg.G-bg.G)*percent/100,bg.B+(fg.B-bg.B)*percent/100);
    }
    static GraphicsPath Rounded(int w,int h,int d){
        var path=new GraphicsPath();
        path.AddArc(0,0,d,d,180,90);
        path.AddArc(w-d,0,d,d,270,90);
        path.AddArc(w-d,h-d,d,d,0,90);
        path.AddArc(0,h-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    sealed class Choice : Button {
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool hover=ClientRectangle.Contains(PointToClient(MousePosition));
            var fill=!hover?BackColor:MouseButtons==MouseButtons.Left?FlatAppearance.MouseDownBackColor:FlatAppearance.MouseOverBackColor;
            using(var shape=Rounded(Width-1,Height-1,Height/3))
            using(var brush=new SolidBrush(!hover && Focused && ShowFocusCues?FlatAppearance.MouseOverBackColor:fill))
            using(var pen=new Pen(FlatAppearance.BorderColor)){
                g.FillPath(brush,shape);
                g.DrawPath(pen,shape);
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        }
    }
    int ScalePx(int n){return (int)Math.Round(n*scale);}
    readonly float scale;
    internal InstallWindow(){
        bool light=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;
        BackColor=light?Color.FromArgb(246,246,249):Color.FromArgb(29,30,35);
        ink=light?Color.FromArgb(37,36,49):Color.FromArgb(231,229,240);
        accent=light?Color.FromArgb(121,96,188):Color.FromArgb(184,170,255);
        muted=Mix(BackColor,ink,74);line=Mix(BackColor,ink,16);
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
        Font=new Font("Microsoft YaHei UI",10);
        ForeColor=ink;
        Text="X Markdown 安装程序";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(ScalePx(480),ScalePx(212));
        logo.Image=Icon.ToBitmap();logo.SizeMode=PictureBoxSizeMode.Zoom;
        logo.SetBounds(ScalePx(24),ScalePx(23),ScalePx(32),ScalePx(32));
        title.Font=new Font(Font.FontFamily,12,FontStyle.Bold);
        title.TextAlign=ContentAlignment.MiddleLeft;
        title.SetBounds(ScalePx(66),ScalePx(21),ScalePx(390),ScalePx(36));
        message.ForeColor=muted;message.UseMnemonic=false;message.AutoEllipsis=true;
        message.SetBounds(ScalePx(24),ScalePx(71),ScalePx(432),ScalePx(66));
        percentage.SetBounds(ScalePx(376),ScalePx(71),ScalePx(80),ScalePx(28));
        percentage.TextAlign=ContentAlignment.TopRight;percentage.ForeColor=ink;
        actions.SetBounds(ScalePx(24),ScalePx(151),ScalePx(434),ScalePx(40));
        actions.WrapContents=false;
        bar.SetBounds(ScalePx(24),ScalePx(120),ScalePx(432),ScalePx(6));
        bar.BackColor=line;bar.Visible=false;bar.AccessibleName="安装进度";
        using(var path=Rounded(bar.Width,bar.Height,bar.Height))bar.Region=new Region(path);
        bar.Paint+=delegate(object sender,PaintEventArgs e){
            int w=(int)Math.Round(bar.Width*percent/100.0);
            if(w==0)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.SetClip(new Rectangle(0,0,w,bar.Height));
            using(var brush=new SolidBrush(accent))
            using(var path=Rounded(Math.Max(w,bar.Height),bar.Height,bar.Height))e.Graphics.FillPath(brush,path);
        };
        Controls.AddRange(new Control[]{logo,title,percentage,message,actions,bar});
        DoubleBuffered=true;
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(installing)e.Cancel=true;};
        FormClosed+=delegate{if(pending!=null)pending.Dispose();logo.Image.Dispose();};
    }

    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(line))
        using(var path=Rounded(Width-1,Height-1,ScalePx(26)))e.Graphics.DrawPath(pen,path);
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x84 && m.Result==(IntPtr)1)m.Result=(IntPtr)2;
    }

    void Page(string heading,string body,params string[] buttons){
        title.Text=heading;message.Text=body;
        bar.Visible=buttons.Length==0;
        percentage.Visible=bar.Visible && installing;
        percentage.Text=percent+"%";
        actions.Visible=buttons.Length>0;
        message.Width=ScalePx(bar.Visible?340:432);
        message.Height=ScalePx(bar.Visible?40:66);
        ClientSize=new Size(ScalePx(480),ScalePx(bar.Visible?157:212));
        using(var path=Rounded(Width,Height,ScalePx(26)))Region=new Region(path);
        CancelButton=null;AcceptButton=null;
        while(actions.Controls.Count!=0)actions.Controls[0].Dispose();
        for(int i=0;i<buttons.Length;i++){
            var b=new Choice{Text=buttons[i],FlatStyle=FlatStyle.Flat,ForeColor=ink,Cursor=Cursors.Hand,
                Margin=new Padding(0,0,i+1==buttons.Length?0:ScalePx(8),0),
                Width=(ScalePx(432)-(buttons.Length-1)*ScalePx(8))/buttons.Length,Height=ScalePx(36)};
            b.FlatAppearance.BorderColor=line;
            b.BackColor=i+1==buttons.Length?Mix(BackColor,accent,24):BackColor;
            b.FlatAppearance.MouseOverBackColor=Mix(BackColor,accent,i+1==buttons.Length?35:13);
            b.FlatAppearance.MouseDownBackColor=Mix(BackColor,accent,38);
            actions.Controls.Add(b);
            if(i==0)CancelButton=b;
        }
        if(buttons.Length>0)actions.Controls[0].Focus();
    }
    void ActionAt(int index,Action action){
        actions.Controls[index].Click+=delegate{action();};
    }
    internal void Failure(string reason,int code){
        installing=false;Result=code;
        bool logged=File.Exists(log);
        Page("未能完成安装",reason+"  ("+code+")",logged?new[]{"关闭","查看日志"}:new[]{"关闭"});
        ActionAt(0,Close);
        if(logged)ActionAt(1,delegate{
            try{Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+log+"\"");}
            catch(Exception){message.Text=log;}
        });
        Activate();
    }
    internal void OfferUpdate(bool running=true){
        string body=running?"更新前会逐个确认未保存的文档。取消保存将停止更新。\r\n选择重启后会重新打开当前文件和窗口。"
            :"将更新已安装的 X Markdown。\r\n可选择更新完成后是否重新打开软件。";
        Page("更新 X Markdown",body,"取消","更新","更新并重启软件");
        ActionAt(0,Close);
        ActionAt(1,()=>Start(false));
        ActionAt(2,()=>Start(true));
    }
    internal async Task BeginSetup(Setup.Request request){
        directory=Setup.ExistingDirectory();
        bool installed=directory!=null;
        if(request.Parent>0 && !request.Restart.HasValue){
            // Older editors close themselves and explicitly promise a restart.
            Page("X Markdown","正在等待编辑器退出…");
            for(int i=0;i<40 && Setup.EditorIds().Contains(request.Parent);i++)await Task.Delay(100);
            if(IsDisposed)return;
        }
        if(directory==null)directory=Setup.DefaultDirectory();
        if(request.Parent>0){Start(request.Restart??true);return;}
        if(Setup.EditorIds().Count>0){OfferUpdate();return;}
        if(installed){OfferUpdate(false);return;}
        Page("安装 X Markdown","安装位置\r\n"+directory,"取消","更改位置","安装");
        ActionAt(0,Close);
        ActionAt(1,delegate{
            using(var picker=new FolderBrowserDialog{Description="选择安装位置，将在此目录下创建 Xmarkdown 文件夹。"}){
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                directory=Path.Combine(picker.SelectedPath,"Xmarkdown");
                message.Text="安装位置\r\n"+directory;
            }
        });
        ActionAt(2,()=>Start(false));
    }

    void ReportProgress(int value){
        if(!installing || IsDisposed)return;
        bool rollback=value<0;
        percent=rollback?-(value+1):value;
        message.Text=rollback?"正在回滚更改…":percent==0?"正在准备安装…":percent==100?"安装完成":"正在安装…";
        percentage.Text=percent+"%";
        bar.AccessibleDescription=percentage.Text;
        bar.Invalidate();
    }
    async Task<bool> PrepareWindows(bool restart){
        var ids=Setup.EditorIds();
        if(ids.Count==0)return true;
        Page("等待文档保存","请在编辑器中确认未保存的文档。\r\n全部确认后才会关闭窗口，任一窗口取消都会停止更新。","取消更新");
        ActionAt(0,Close);
        using(var session=new UpdateSession()){
            pending=session;
            try{
                if(!await session.Prepare(ids)){
                    if(!IsDisposed)Close();
                    return false;
                }
                if(IsDisposed)return false;
                if(!ids.SequenceEqual(Setup.EditorIds()))
                    throw new IOException("打开的窗口已变化。");
                installing=true;
                Page("X Markdown","正在关闭已确认的窗口…");
                session.Commit();
            }catch(Exception ex){
                if(IsDisposed)return false;
                if(installing)throw;
                if(!(ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException))throw;
                Page("暂时无法连接编辑器","请检查是否有旧版或正在启动的窗口。请先手动保存并关闭旧版窗口，再继续更新。","取消","继续更新");
                ActionAt(0,Close);
                ActionAt(1,()=>Start(restart));
                return false;
            }finally{
                windows.AddRange(session.Windows);
                pending=null;
            }
        }
        for(int i=0;i<100;i++){
            if(Setup.EditorIds().Count==0)return true;
            await Task.Delay(100);
        }
        throw new IOException("仍有窗口未关闭，已停止更新。");
    }
    bool Reopen(bool allowBlank){
        if(windows.Count==0 && !allowBlank)return true;
        try{
            var installed=Setup.ExistingDirectory()??directory;
            var path=Path.Combine(installed,"XMarkdown.exe");
            if(windows.Count==0)windows.Add(null);
            while(windows.Count>0){
                string args=windows[0]==null?"":"--restore-window "+windows[0];
                using(var opened=Process.Start(new ProcessStartInfo(path,args){WorkingDirectory=installed,UseShellExecute=false})){
                    if(opened==null)return false;
                }
                windows.RemoveAt(0);
            }
            return true;
        }catch(Exception){return false;}
    }
    async void Start(bool restart){
        try{
            if(!await PrepareWindows(restart) || IsDisposed)return;
            installing=true;
            Page("X Markdown","正在等待系统授权…");
            var progress=new Progress<int>(ReportProgress);
            string id=Guid.NewGuid().ToString("N");
            log=Setup.Log(id);
            int code=await Task.Run(()=>Setup.RunInstaller(directory,id,progress));
            if(code==0 || code==3010 || code==1641)ReportProgress(100);
            installing=false;Result=code;
            if(code==Setup.Cancelled){
                Page("已取消安装",Reopen(false)?"安装包已保留，可以稍后重新安装。":"请手动重新打开编辑器。","关闭");ActionAt(0,Close);return;
            }
            if(code==3010 || code==1641){
                Page("安装完成",Setup.Error(3010),"完成");ActionAt(0,Close);return;
            }
            if(code!=0){Failure(Setup.Error(code)+(Reopen(false)?"":" 请手动重新打开编辑器。"),code);return;}
            await Task.Delay(600);
            if(IsDisposed)return;
            if(restart && !Reopen(true)){
                Page("安装完成","部分窗口无法自动恢复，请从开始菜单打开 X Markdown。","完成");
                ActionAt(0,Close);return;
            }
            Close();
        }catch(Exception ex){if(!IsDisposed)Failure(ex.Message+(Reopen(false)?"":" 请手动重新打开编辑器。"),1);}
    }
}
