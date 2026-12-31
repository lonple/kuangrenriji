using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Linq;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("狂人日记")]
[assembly: AssemblyProduct("狂人日记")]

static class PortableData {
    static string Digest(string path){
        using(var hash=System.Security.Cryptography.SHA256.Create())
        using(var input=File.OpenRead(path))
            return BitConverter.ToString(hash.ComputeHash(input)).Replace("-","");
    }
    internal static string Open(string root,string legacy){
        string folder=Path.Combine(root,"data");
        Directory.CreateDirectory(folder);
        // Only the initial snapshot made while the previous app was running
        // needs reconciliation. Never import arbitrary data on another PC.
        string marker=Path.Combine(folder,".migration-pending");
        if(!File.Exists(marker))return folder;
        var snapshot=File.ReadAllLines(marker);
        if(snapshot.Length!=4||snapshot[0]!=Environment.MachineName)return folder;
        string[] files={"notes.json","notes.json.bak","position.txt"};
        for(int i=0;i<files.Length;i++){
            string from=Path.Combine(legacy,files[i]),to=Path.Combine(folder,files[i]);
            if(!File.Exists(from)||!File.Exists(to)||Digest(to)!=snapshot[i+1])continue;
            if(File.GetLastWriteTimeUtc(from)<=File.GetLastWriteTimeUtc(to))continue;
            string temp=to+".migration-tmp";
            File.Copy(from,temp,true);
            File.Replace(temp,to,null);
        }
        File.Delete(marker);
        return folder;
    }
    internal static string Test(){
        string root=Path.Combine(Path.GetTempPath(),"ShijiTest-"+Guid.NewGuid());
        string old=Path.Combine(root,"legacy");
        Directory.CreateDirectory(old);
        string folder=Open(root,old);
        string file=Path.Combine(folder,"notes.json");
        File.WriteAllText(file,"initial");
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddMinutes(-2));
        File.WriteAllLines(Path.Combine(folder,".migration-pending"),new[]{Environment.MachineName,Digest(file),"",""});
        File.WriteAllText(Path.Combine(old,"notes.json"),"latest");
        Open(root,old);
        if(File.ReadAllText(file)!="latest")throw new Exception("snapshot refresh");
        File.WriteAllText(file,"{\"notes\":[],\"daily\":{}}");
        Open(root,old);
        if(File.ReadAllText(file)=="latest")throw new Exception("repeated import");
        Console.WriteLine("PASS portable data and one-time migration");
        return folder;
    }
}
[ComVisible(true),ClassInterface(ClassInterfaceType.AutoDual)]
public sealed class NoteStore {
    internal readonly string Folder;
    readonly string path;
    const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal NoteStore(string folder){
        Folder=folder;
        Directory.CreateDirectory(folder);
        path=Path.Combine(folder,"notes.json");
    }
    public string Load(){
        return File.Exists(path)?File.ReadAllText(path):"{\"daily\":{},\"notes\":[]}";
    }
    public bool Save(string json){
        try {
            File.WriteAllText(path+".tmp",json);
            if(File.Exists(path))File.Replace(path+".tmp",path,path+".bak");
            else File.Move(path+".tmp",path);
            return true;
        } catch {return false;}
    }
    public bool Started(){
        using(var k=Registry.CurrentUser.OpenSubKey(run))
            return k!=null && (k.GetValue("狂人日记")!=null || k.GetValue("ShijiNotes")!=null);
    }
    public bool Startup(bool enabled){
        try {
            using(var k=Registry.CurrentUser.CreateSubKey(run)){
                if(enabled)k.SetValue("狂人日记","\""+Application.ExecutablePath+"\" --tray");
                else k.DeleteValue("狂人日记",false);
                k.DeleteValue("ShijiNotes",false);
            }
            return true;
        } catch {return false;}
    }
}
class Grip : Form {
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x24){ // WM_GETMINMAXINFO: allow a strip thinner than a normal window
            Marshal.WriteInt32(m.LParam,24,1);
            Marshal.WriteInt32(m.LParam,28,1);
        }
    }
}
class Notes : Form {
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int w,int h,int flags);
    readonly WebView2 browser=new WebView2();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly Timer clock=new Timer{Interval=50};
    readonly Form strip=new Grip{StartPosition=FormStartPosition.Manual,FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,BackColor=Color.FromArgb(112,81,211),Cursor=Cursors.Hand};
    readonly NoteStore store;
    readonly string pos;
    readonly bool test;
    readonly bool reload;
    string edge="";
    bool quit,busy,ready,moving,quiet;
    bool preview,waitForLeave;
    int border,thickness;
    [Flags] enum Sides { None=0, West=1, East=2, North=4, South=8 }
    Sides sizing;
    Rectangle original,limits;
    Point anchor;
    Sides Hit(Point p){
        var x=p.X<border?Sides.West:p.X>=ClientSize.Width-border?Sides.East:Sides.None;
        var y=p.Y<border?Sides.North:p.Y>=ClientSize.Height-border?Sides.South:Sides.None;
        if(edge=="right"&&x==Sides.East)x=Sides.None;
        if(edge=="top"&&y==Sides.North)y=Sides.None;
        return x|y;
    }
    static Cursor ResizeCursor(Sides s){
        switch(s){
            case Sides.West:case Sides.East:return Cursors.SizeWE;
            case Sides.North:case Sides.South:return Cursors.SizeNS;
            case Sides.West|Sides.North:case Sides.East|Sides.South:return Cursors.SizeNWSE;
            case Sides.East|Sides.North:case Sides.West|Sides.South:return Cursors.SizeNESW;
            default:return Cursors.Default;
        }
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left||busy)return;
        sizing=Hit(e.Location);
        if(sizing==Sides.None)return;
        anchor=Cursor.Position;original=Bounds;limits=Work;
        Capture=true;
    }
    Rectangle ResizeBounds(Rectangle r,Rectangle a,Sides s,int dx,int dy){
        int l=r.Left,t=r.Top,b=r.Bottom,h=r.Right;
        if((s&Sides.West)!=0)l=Math.Min(h-MinimumSize.Width,Math.Max(a.Left,l+dx));
        if((s&Sides.East)!=0)h=Math.Max(l+MinimumSize.Width,Math.Min(a.Right,h+dx));
        if((s&Sides.North)!=0)t=Math.Min(b-MinimumSize.Height,Math.Max(a.Top,t+dy));
        if((s&Sides.South)!=0)b=Math.Max(t+MinimumSize.Height,Math.Min(a.Bottom,b+dy));
        return Rectangle.FromLTRB(l,t,h,b);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(sizing==Sides.None){Cursor=ResizeCursor(Hit(e.Location));return;}
        var p=Cursor.Position;
        Bounds=ResizeBounds(original,limits,sizing,p.X-anchor.X,p.Y-anchor.Y);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(sizing!=Sides.None)Capture=false;
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(Capture||sizing==Sides.None)return;
        sizing=Sides.None;Cursor=Cursors.Default;Remember();
    }
    DateTime activity=DateTime.Now,hover=DateTime.Now;
    Rectangle Work { get {return Screen.FromRectangle(Bounds).WorkingArea;} }
    void Remember(){
        if(WindowState!=FormWindowState.Normal)return;
        try{File.WriteAllLines(pos,new[]{Left.ToString(),Top.ToString(),edge,Width.ToString(),Height.ToString()});}catch(IOException){}
    }
    void Restore(){
        try{
            if(File.Exists(pos)){
                var p=File.ReadAllLines(pos);
                Location=new Point(int.Parse(p[0]),int.Parse(p[1]));
                edge=p[2]=="top"||p[2]=="right"?p[2]:"";
                if(p.Length>=5){
                    var screen=Screen.FromPoint(Location).WorkingArea;
                    Size=new Size(Math.Min(screen.Width,int.Parse(p[3])),Math.Min(screen.Height,int.Parse(p[4])));
                }
            }
        }catch{edge="";}
        var a=Work;
        Left=Math.Max(a.Left,Math.Min(Left,a.Right-Width));
        Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-Height));
        if(edge=="top")Top=a.Top;
        if(edge=="right")Left=a.Right-Width;
    }
    void Snap(){
        var a=Work;
        edge=Math.Abs(Top-a.Top)<=12?"top":Math.Abs(Right-a.Right)<=12?"right":"";
        if(edge=="top")Top=a.Top;
        if(edge=="right")Left=a.Right-Width;
        activity=DateTime.Now;
        Remember();
    }
    void Collapse(){
        if(edge=="")return;
        var r=edge=="top"?new Rectangle(Left,Top,Width,thickness):new Rectangle(Right-thickness,Top,thickness,Height);
        waitForLeave=r.Contains(Cursor.Position);
        Hide();
        SetWindowPos(strip.Handle,new IntPtr(-1),r.X,r.Y,r.Width,r.Height,16);
        strip.Show();
        hover=DateTime.Now;
    }
    void Reveal(bool activate){
        preview=!activate;
        quiet=false;
        strip.Hide();
        activity=DateTime.Now;
        WindowState=FormWindowState.Normal;
        if(activate){Show();Activate();}
        else{
            Show();
            SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,19);
        }
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    void ToTray(){strip.Hide();Hide();}
    bool ShouldHide(bool focused,bool inside){
        if(focused)preview=false;
        return edge!=""&&!focused&&!(preview&&inside)&&!moving&&!busy&&sizing==Sides.None;
    }
    void Tick(object sender,EventArgs args){
        var now=DateTime.Now;
        if(strip.Visible){
            if(!strip.Bounds.Contains(Cursor.Position)){hover=now;waitForLeave=false;}
            else if(waitForLeave)return;
            else if((now-hover).TotalMilliseconds>=150)Reveal(false);
        }else if(!Visible||WindowState!=FormWindowState.Normal||MouseButtons!=MouseButtons.None||
            !ShouldHide(GetForegroundWindow()==Handle,Bounds.Contains(Cursor.Position)))
            activity=now;
        else if((now-activity).TotalMilliseconds>=300)Collapse();
    }
    Notes(bool silent,bool testing,string folder,bool second){
        test=testing;quiet=silent;reload=second;
        store=new NoteStore(folder);
        pos=Path.Combine(store.Folder,"position.txt");
        Text="狂人日记";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        float scale;using(var g=CreateGraphics())scale=g.DpiX/96f;
        var a=Screen.PrimaryScreen.WorkingArea;
        border=(int)Math.Ceiling(5*scale);thickness=(int)Math.Ceiling(8*scale);
        Padding=new Padding(border);BackColor=Color.FromArgb(246,245,251);
        MinimumSize=new Size(Math.Min(a.Width,(int)(480*scale)),Math.Min(a.Height,(int)(300*scale)));
        Activated+=(s,e)=>preview=false;
        Size=new Size(Math.Min(a.Width,(int)(856*scale)),Math.Min(a.Height,(int)(590*scale)));
        Location=new Point(a.Left+(a.Width-Width)/2,a.Top+(a.Height-Height)/2);
        Restore();
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var menu=new ContextMenuStrip();
        menu.Items.Add("显示 / 隐藏",null,(s,e)=>{if(Visible&&WindowState==FormWindowState.Normal)ToTray();else Reveal(true);});
        menu.Items.Add("设置",null,(s,e)=>{Reveal(true);if(ready)browser.CoreWebView2.PostWebMessageAsString("settings");});
        menu.Items.Add("退出",null,(s,e)=>{quit=true;Close();});
        tray.Text=Text;tray.Icon=Icon;tray.ContextMenuStrip=menu;tray.Visible=!test;
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Reveal(true);};
        strip.Click+=(s,e)=>Reveal(true);
        clock.Tick+=Tick;
        Controls.Add(browser);browser.Dock=DockStyle.Fill;browser.AllowExternalDrop=false;
        FormClosing+=(s,e)=>{
            Remember();
            if(!quit&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;ToTray();return;}
            tray.Dispose();strip.Dispose();clock.Dispose();
        };
        Opacity=0;
        Shown+=Init;
    }
    static string Resource(string name){
        using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))return r.ReadToEnd();
    }
    void Failure(string error){
        if(test)Console.WriteLine("FAIL "+error);
        else MessageBox.Show(error,"狂人日记启动失败");
        Environment.ExitCode=1;quit=true;Close();
    }
    async void Init(object sender,EventArgs args){
        try{
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(store.Folder,"WebView"));
            await browser.EnsureCoreWebView2Async(env);
            var web=browser.CoreWebView2;
            web.Settings.AreDevToolsEnabled=false;
            web.Settings.AreBrowserAcceleratorKeysEnabled=false;
            web.Settings.AreDefaultContextMenusEnabled=false;
            web.Settings.IsZoomControlEnabled=false;
            web.NewWindowRequested+=(s,e)=>e.Handled=true;
            bool initial=true;
            web.NavigationStarting+=(s,e)=>{if(!initial||!(e.Uri=="about:blank"||e.Uri.StartsWith("data:text/html")))e.Cancel=true;initial=false;};
            web.AddHostObjectToScript("notesHost",store);
            web.WebMessageReceived+=Message;
            web.NavigateToString(Resource("page").Replace("<script src=\"editor.bundle.js\"></script>","<script>"+Resource("editor")+"</script>"));
            await System.Threading.Tasks.Task.Delay(15000);
            if(!ready&&!IsDisposed)Failure("界面未能加载，请检查 WebView2 和便签数据。");
        }catch(Exception e){Failure(e.ToString());}
    }
    async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        string action=e.TryGetWebMessageAsString();
        activity=DateTime.Now;
        switch(action){
            case "ready":
                ready=true;
                if(test){
                    try{
                        var result=await browser.ExecuteScriptAsync(reload?"current.text.includes('test-text') && current.text.includes('[x]') && !notes.length":Resource("test"));
                        if(result!="true"||!store.Load().Contains("test-text"))throw new Exception("editor "+result);
                        if(reload){
                            if(edge!="right"||Right!=Work.Right)throw new Exception("restart position");
                            if(Size!=new Size(MinimumSize.Width+30,MinimumSize.Height+30))throw new Exception("restart size");
                            Collapse();if(!strip.Visible||Visible||strip.Height!=Height||strip.Top!=Top||strip.Right!=Right||strip.Width!=thickness)throw new Exception("collapse right "+strip.Bounds);
                            Reveal(false);if(!Visible||strip.Visible)throw new Exception("expand");
                            if(ShouldHide(false,true)||!ShouldHide(false,false)||ShouldHide(true,false)||!ShouldHide(false,true))throw new Exception("focus");
                            ToTray();if(Visible||strip.Visible)throw new Exception("tray");
                            Console.WriteLine("PASS reload, collapse, expand, tray hide");quit=true;Close();return;
                        }
                        edge="";Size=new Size(MinimumSize.Width+80,MinimumSize.Height+80);
                        Top=Work.Top;Snap();if(edge!="top")throw new Exception("top");
                        var corner=Hit(new Point(Width-1,Height-1));
                        Bounds=ResizeBounds(Bounds,Work,corner,-50,-50);
                        if(Width!=MinimumSize.Width+30||Height!=MinimumSize.Height+30||Top!=Work.Top)throw new Exception("resize");
                        Collapse();if(strip.Width!=Width||strip.Left!=Left||strip.Top!=Top||strip.Height!=thickness)throw new Exception("collapse top "+strip.Bounds+" "+Bounds);
                        Reveal(false);
                        Top+=30;Left=Work.Right-Width;Snap();if(edge!="right")throw new Exception("right");
                        if(Hit(new Point(Width-1,50))!=Sides.None||ResizeBounds(Bounds,Work,Sides.West,10000,0).Width!=MinimumSize.Width)throw new Exception("right anchor");
                        Left-=60;Restore();if(Right!=Work.Right)throw new Exception("restore");
                        Console.WriteLine("PASS "+store.Folder);quit=true;Close();
                    }catch(Exception ex){Failure(ex.ToString());}
                    return;
                }
                if(quiet)ToTray();else Activate();
                Opacity=1;clock.Start();break;
            case "busy":busy=true;break;
            case "free":busy=false;break;
            case "min":WindowState=FormWindowState.Minimized;break;
            case "close":ToTray();break;
            case "dock":if(edge==""){edge="right";Left=Work.Right-Width;Remember();}Collapse();break;
            case "drag":
                moving=true;ReleaseCapture();
                SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
                moving=false;Snap();break;
        }
    }
    [STAThread]static void Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        bool first,test=args.Contains("--test");
        using(var mutex=new System.Threading.Mutex(true,test?Guid.NewGuid().ToString():"Local\\ShijiNotesApp",out first)){
            if(!first){MessageBox.Show("狂人日记正在运行，请点击托盘图标打开。");return;}
            string folder;
            try {
                folder=test?PortableData.Test():PortableData.Open(Application.StartupPath,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShijiNotes"));
            }catch(Exception ex){
                if(test)Console.WriteLine("FAIL "+ex);
                else MessageBox.Show("无法准备程序目录下的 data 文件夹，请检查写入权限。\n"+ex.Message,"狂人日记");
                Environment.ExitCode=1;return;
            }
            Application.Run(new Notes(args.Contains("--tray"),test,folder,false));
            if(test&&Environment.ExitCode==0)Application.Run(new Notes(false,true,folder,true));
        }
    }
}
