using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class MainWindow : Form {
    readonly AccountStrip canvas=new AccountStrip();
    readonly Panel header=new Panel();
    readonly List<Phone> phones=new List<Phone>();
    readonly Label title=new Label();
    readonly PictureBox mark=new PictureBox();
    readonly ToolTip hints=new ToolTip();
    Button showTools,top,min,restore,close,add,prev,nextCard;
    Phone focused;
    bool arranging, startQueued;
    readonly DeskTools tools;
    Phone selected;
    bool overviewToolsVisible=true, focusedToolsVisible, wide=true;
    bool ToolsVisible {get{return focused==null?overviewToolsVisible:focusedToolsVisible;}}
    double dpi;
    Rectangle workArea,smallBounds;
    public MainWindow(){
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;Text=DeskUI.Name;Name="LocalMobileDesk";Icon=DeskUI.LoadIcon();
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;BackColor=DeskUI.Paper;
        workArea=Screen.FromPoint(Cursor.Position).WorkingArea;Bounds=workArea;
        using(var g=CreateGraphics())dpi=g.DpiX/96.0;
        MinimumSize=new Size(Math.Min(workArea.Width,P(870)),Math.Min(workArea.Height,P(520)));
        smallBounds=new Rectangle(workArea.X+workArea.Width/14,workArea.Y+workArea.Height/14,workArea.Width*6/7,workArea.Height*6/7);
        header.BackColor=DeskUI.Navy;canvas.BackColor=DeskUI.Paper;
        Controls.Add(canvas);Controls.Add(header);
        title.Text=DeskUI.Name;title.ForeColor=Color.White;title.Font=DeskUI.FontPx(P(22),true);title.TextAlign=ContentAlignment.MiddleLeft;
        mark.Image=DeskUI.LoadMark();mark.SizeMode=PictureBoxSizeMode.Zoom;
        add=DeskUI.Button("＋ 新增账号",(s,e)=>AddAccount());prev=DeskUI.Button("‹",(s,e)=>ScrollBy(-1));nextCard=DeskUI.Button("›",(s,e)=>ScrollBy(1));
        prev.AccessibleName="上一组账号";nextCard.AccessibleName="下一组账号";
        showTools=DeskUI.Button("AI 助手",(s,e)=>{
            if(focused==null)overviewToolsVisible=!overviewToolsVisible;else focusedToolsVisible=!focusedToolsVisible;
            LayoutAll();if(ToolsVisible)tools.OpenAssistant();
        });
        top=DeskUI.Button("窗口置顶",(s,e)=>{TopMost=!TopMost;top.Text=TopMost?"取消置顶":"窗口置顶";top.ForeColor=TopMost?DeskUI.Bolt:Color.White;});
        min=DeskUI.Button("—",(s,e)=>WindowState=FormWindowState.Minimized);
        restore=DeskUI.Button("□",(s,e)=>ToggleSize());close=DeskUI.Button("×",(s,e)=>Close());
        close.AccessibleName="关闭工作台";restore.AccessibleName="最大化或还原";min.AccessibleName="最小化";
        foreach(var button in new[]{showTools,top,min,restore,close}){
            button.BackColor=DeskUI.Navy;button.ForeColor=Color.White;
            button.FlatAppearance.MouseOverBackColor=Color.FromArgb(54,65,94);
            button.Font=DeskUI.FontPx(P(13));
        }
        top.FlatAppearance.BorderSize=1;top.FlatAppearance.BorderColor=Color.FromArgb(75,87,116);
        showTools.BackColor=Color.FromArgb(52,65,100);
        close.FlatAppearance.MouseOverBackColor=Color.FromArgb(165,51,65);
        foreach(var b in new[]{min,restore,close}){b.Font=DeskUI.FontPx(P(17));hints.SetToolTip(b,b.AccessibleName);}
        add.BackColor=DeskUI.Bolt;add.ForeColor=DeskUI.Ink;
        foreach(Control c in new Control[]{title,mark,add,prev,nextCard,showTools,top,min,restore,close})header.Controls.Add(c);
        foreach(Control c in new Control[]{header,title,mark}) {c.MouseDown+=Drag;c.DoubleClick+=(s,e)=>ToggleSize();}
        tools=new DeskTools(Accounts.Store);Controls.Add(tools);
        foreach(string name in Accounts.Names)Attach(name);
        tools.Go=(account,view)=>{
            var p=phones.FirstOrDefault(phone=>phone.Account==account);
            if(p!=null){if(focused!=null && focused!=p)SetFocus(null);canvas.Reveal(p);SelectPhone(p);p.Navigate(view);}
        };
        tools.ReadSelection=async name=>{
            var target=selected;
            if(target==null || target.Account!=name || !target.Visible)return "";
            var selection=await target.Page.SelectedTextAsync();
            return target==selected?selection:"";
        };
        tools.ReadWorks=async name=>{
            var target=selected;
            if(target==null||target.Account!=name||!target.Visible)return "";
            var rows=await target.Page.WorkRowsAsync();
            return target==selected?rows:"";
        };
        tools.FillDraft=async text=>{
            var target=selected;
            if(target==null || target.IsDisposed || !target.Visible)throw new InvalidOperationException("请先选择要回复的账号。");
            await target.Page.InsertTextAsync(text);
        };
        tools.SetAccounts(Accounts.Names);
        if(phones.Count>0)SelectPhone(phones[0]);LayoutAll();
        canvas.AddRequested+=AddAccount;
        canvas.Scrolled+=delegate {
            prev.Enabled=canvas.HasPrevious;nextCard.Enabled=canvas.HasNext;
            var shown=canvas.VisiblePhones;
            if((selected==null || !selected.Detached) && !shown.Contains(selected))SelectPhone(shown.FirstOrDefault());
            QueueVisible();
        };
        Shown+=(s,e)=>BeginInvoke((Action)StartVisible);
        KeyPreview=true;KeyDown+=(s,e)=>{
            if(e.Alt&&e.KeyCode>=Keys.D1&&e.KeyCode<=Keys.D4&&(int)e.KeyCode-(int)Keys.D1<phones.Count){
                var phone=phones[(int)e.KeyCode-(int)Keys.D1];if(focused!=null&&focused!=phone)SetFocus(null);
                canvas.Reveal(phone);SelectPhone(phone);phone.Page.Focus();e.Handled=true;
            }
        };
        FormClosing+=(s,e)=>{foreach(var p in phones)p.RestoreDock();};
    }
    void Attach(string name){
        var p=new Phone(Accounts.Platform(name),name);
        p.Visible=false;phones.Add(p);canvas.Content.Controls.Add(p);p.Selected+=SelectPhone;
        p.Page.GridWheel+=direction=>{if(focused==null && !p.Detached && canvas.VisiblePhones.Contains(p))canvas.Wheel(direction);};
        p.DockStateChanged+=delegate{if(p.Detached && focused==p)SetFocus(null);else PositionPhones();};
        p.Message+=(phone,t,b)=>tools.NewNotice(phone.Account,t,b);
        p.FocusRequested+=phone=>SetFocus(focused==phone?null:phone);
        p.RemoveRequested+=phone=>{
            if(MessageBox.Show(this,"从工作台移除「"+phone.Account+"」？本地登录资料将保留。","移除账号",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            try{Accounts.Remove(phone.Account);}catch(Exception ex){MessageBox.Show(ex.Message);return;}
            phone.RestoreDock();phones.Remove(phone);if(focused==phone)focused=null;
            if(selected==phone)selected=null;phone.Dispose();tools.SetAccounts(Accounts.Names);
            LayoutAll();StartVisible();
        };
    }
    void SetFocus(Phone phone){
        if(phone!=null && phone.Detached)phone.RestoreDock();
        var previous=focused;focused=phone;LayoutAll();
        if(phone==null && previous!=null && !previous.IsDisposed && !previous.Detached){
            canvas.Reveal(previous);SelectPhone(previous);previous.FocusTitle();
        }
        if(phone!=null){SelectPhone(phone);phone.Page.FocusBrowser();}
        StartVisible();
    }
    void ScrollBy(int direction){
        canvas.Turn(direction);
    }
    void QueueVisible(){
        if(startQueued||!IsHandleCreated||Disposing||IsDisposed)return;
        startQueued=true;BeginInvoke((Action)(()=>{startQueued=false;StartVisible();}));
    }
    void StartVisible(){
        if(!Visible||IsDisposed)return;
        foreach(var p in canvas.VisiblePhones)if(!p.Started)p.Navigate("Home",false);
    }
    void AddAccount(){
        using(var form=new AddAccountDialog()){
            if(form.ShowDialog(this)!=DialogResult.OK)return;
            Attach(form.AccountName);tools.SetAccounts(Accounts.Names);SetFocus(null);var p=phones.Last();
            canvas.Reveal(p);SelectPhone(p);StartVisible();
        }
    }
    int P(double value){return (int)Math.Round(value*dpi);}
    void SelectPhone(Phone p){
        if(selected==p)return;
        if(selected!=null && !selected.IsDisposed)selected.SetActive(false);
        selected=p;if(p!=null)p.SetActive(true);
        tools.SelectAccount(p==null?null:p.Account);
    }
    void ToggleSize(){
        if(wide){wide=false;Bounds=smallBounds;}else{smallBounds=Bounds;workArea=Screen.FromControl(this).WorkingArea;wide=true;Bounds=workArea;}
        LayoutAll();
    }
    protected override CreateParams CreateParams {
        get {var value=base.CreateParams;value.Style|=0x00040000;return value;} // WS_THICKFRAME
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x0083){m.Result=IntPtr.Zero;return;} // draw our own title bar
        if(m.Msg==0x0084 && !wide){
            long xy=m.LParam.ToInt64();
            Point p=PointToClient(new Point((short)(xy&0xffff),(short)(xy>>16)));
            int edge=Math.Max(4,P(6));
            bool left=p.X<edge,right=p.X>=ClientSize.Width-edge;
            bool topEdge=p.Y<edge,bottom=p.Y>=ClientSize.Height-edge;
            int hit=topEdge?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:0;
            if(hit!=0){m.Result=new IntPtr(hit);return;}
        }
        base.WndProc(ref m);
    }
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
    void Drag(object sender,MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||e.Clicks!=1||wide)return;
        ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);
    }
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(tools!=null)LayoutAll();}
    protected override void OnDpiChanged(DpiChangedEventArgs e){
        base.OnDpiChanged(e);dpi=e.DeviceDpiNew/96.0;if(tools!=null)LayoutAll();
    }
    void LayoutAll(){
        if(tools==null||WindowState==FormWindowState.Minimized)return;
        int edge=wide?0:Math.Max(4,P(6));
        int w=ClientSize.Width-2*edge,h=ClientSize.Height-2*edge,bar=P(64),side=ToolsVisible?Math.Min(P(348),w/3):0;
        header.SetBounds(edge,edge,w,bar);mark.SetBounds(P(20),P(10),P(44),P(44));
        title.SetBounds(P(76),0,P(208),bar);add.SetBounds(P(286),P(14),P(100),P(36));prev.SetBounds(P(394),P(14),P(36),P(36));nextCard.SetBounds(P(436),P(14),P(36),P(36));
        int next=w-P(8);
        foreach(var b in new[]{close,restore,min}){int n=P(36);next-=n;b.SetBounds(next,P(12),n-P(2),P(38));}
        next-=P(120);showTools.SetBounds(next,P(15),P(101),P(34));showTools.Text=ToolsVisible?"收起侧栏":"AI 助手";
        next-=P(101);top.SetBounds(next,P(15),P(92),P(34));
        tools.Visible=ToolsVisible;if(ToolsVisible)tools.SetBounds(edge+w-side,edge+bar,side,h-bar);
        canvas.SetBounds(edge,edge+bar,w-side,h-bar);PositionPhones();
    }
    void PositionPhones(){
        if(arranging||canvas.ClientSize.Height<80)return;arranging=true;
        try{
            var visible=phones.Where(p=>!p.Detached&&(focused==null||p==focused)).ToList();
            foreach(var p in phones){
                p.SetPresentation(p==focused, dpi);
            }
            canvas.SetPhones(visible,focused!=null,P(5));
            prev.Enabled=canvas.HasPrevious;nextCard.Enabled=canvas.HasNext;
        }finally{arranging=false;}
        QueueVisible();
    }
    internal IEnumerable<Phone> Phones {get{return phones;}}
    protected override void Dispose(bool disposing){if(disposing){hints.Dispose();if(mark.Image!=null)mark.Image.Dispose();}base.Dispose(disposing);}
}

internal static class MobileDesk {
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd,int cmd);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [STAThread] static void Main(){
        try{
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            bool first;
            using(var mutex=new Mutex(true,@"Local\CreatorMobileWorkbench_v1",out first)){
                if(!first){var h=FindWindow(null,DeskUI.Name);if(h!=IntPtr.Zero){if(IsIconic(h))ShowWindow(h,9);SetForegroundWindow(h);}return;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Accounts.Load();using(var main=new MainWindow()){
                    if(Environment.GetCommandLineArgs().Contains("--verify-viewports"))
                        main.Shown+=async(s,e)=>{
                            string file=Path.Combine(Accounts.Base,"work","视口实测.json");
                            var values=new Dictionary<string,object>();
                            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
                            for(int i=0;i<25;i++){
                                await Task.Delay(600);
                                if(main.IsDisposed||main.Disposing)return;
                                foreach(var phone in main.Phones){
                                    try{values[phone.Platform]=serializer.DeserializeObject(await phone.Page.ProbeAsync());}
                                    catch(Exception ex){values[phone.Platform]=ex.GetType().Name;}
                                }
                                File.WriteAllText(file,serializer.Serialize(values));
                            }
                        };
                    Application.Run(main);
                }
            }
        }catch(Exception ex){MessageBox.Show(ex.Message,DeskUI.Name,MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
}
