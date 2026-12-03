using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class Phone : UserControl {
    internal readonly string Platform;
    internal string Account {get;private set;}
    internal readonly MobilePage Page=new MobilePage();
    internal event Action<Phone> Selected;
    internal event Action DockStateChanged;
    internal event Action<Phone,string,string> Message;
    readonly Button accounts,refresh,pin,more,expand;
    readonly Label status=new Label();
    readonly ToolTip tips=new ToolTip();
    readonly Dictionary<Control,Font> sizedFonts=new Dictionary<Control,Font>();
    readonly Panel body=new Panel();
    readonly Button[] nav=new Button[3];
    readonly string[] views={"Home","Inbox","Data"};
    readonly Color mark;
    Rectangle badge;
    Form floating;
    Control dockParent;
    internal event Action<Phone> FocusRequested, RemoveRequested;
    internal bool FocusedCard, Started;
    string route="Home";
    int fontDpi;
    float displayScale=1f;
    string lastStatus="准备打开";

    internal Phone(string platform,string account){
        Platform=platform; Account=account;
        mark=platform=="抖音"?Color.FromArgb(37,43,58):platform=="小红书"?Color.FromArgb(185,44,70):platform=="B站"?Color.FromArgb(18,109,151):Color.FromArgb(30,33,40);
        DoubleBuffered=true; BackColor=DeskUI.Paper;
        accounts=DeskUI.Button("",(s,e)=>ShowAccounts());
        accounts.TextAlign=ContentAlignment.MiddleLeft;
        refresh=DeskUI.Button("刷新",(s,e)=>{SelectMe();if(lastStatus.Contains("失败") || lastStatus.Contains("错误") || lastStatus.Contains("异常"))Navigate(route);else Page.ReloadPage();},true);
        pin=DeskUI.Button("弹出",(s,e)=>TogglePin(),true);
        expand=DeskUI.Button("展开",(s,e)=>{if(FocusRequested!=null)FocusRequested(this);},true);
        more=DeskUI.Button("···",(s,e)=>ShowMenu(),true);
        tips.SetToolTip(accounts,"账号管理");
        tips.SetToolTip(pin,"独立显示这个账号，再点一次收回");
        tips.SetToolTip(more,"聚焦、静音、通知和移除");
        status.ForeColor=Color.FromArgb(211,221,240);status.BackColor=DeskUI.Dark;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;
        body.BackColor=DeskUI.Dark;body.Controls.Add(Page);body.Controls.Add(status);body.Controls.Add(refresh);body.Controls.Add(pin);body.Controls.Add(more);body.Controls.Add(expand);
        for(int i=0;i<3;i++){string v=views[i];string label=new[]{"首页","消息","数据"}[i];
            if(Platform=="抖音"&&i==0)label="创作者中心";
            if(Platform=="抖音"&&i==1)label="评论";
            nav[i]=DeskUI.Button(label,(s,e)=>Navigate(v),true);body.Controls.Add(nav[i]);}
        Controls.Add(accounts);Controls.Add(body);
        if(Platform=="自定义"){nav[1].Visible=false;nav[2].Visible=false;}
        Page.Enter+=(s,e)=>SelectMe();body.MouseDown+=(s,e)=>SelectMe();status.MouseDown+=DragFloat;
        MouseClick+=(s,e)=>{if(badge.Contains(e.Location))ShowAccounts();};
        Page.Notice+=(title,detail)=>{if(Accounts.Get(Account).Notify && Message!=null)Message(this,title,detail);};
        Page.Status+=text=>{lastStatus=text;UpdateStatus();};
        UpdateCaption();
    }
    void SelectMe(){if(Selected!=null)Selected(this);}
    internal void SetActive(bool value){Invalidate();accounts.ForeColor=value?DeskUI.Accent:DeskUI.Ink;}
    void UpdateCaption(){accounts.Text=(Account??Platform)+"  ▾";UpdateStatus();}
    internal void UpdateStatus(){string s=(lastStatus??"").Trim(); status.Text=DateTime.Now.ToString("HH:mm")+"   "+s; tips.SetToolTip(status,s);}
    internal void ShowAccounts(){ShowMenu();}
    void ShowMenu(){
        SelectMe();
        var menu=new ContextMenuStrip();var entry=Accounts.Get(Account);
        menu.Items.Add(FocusedCard?"返回总览":"展开账号",null,(s,e)=>{if(FocusRequested!=null)FocusRequested(this);});
        menu.Items.Add(Detached?"收回窗口":"单独弹出",null,(s,e)=>TogglePin());
        menu.Items.Add(entry.Muted?"取消静音":"静音",null,(s,e)=>{try{Accounts.Toggle(Account,true);Page.SetMuted(Accounts.Get(Account).Muted);}catch(Exception ex){MessageBox.Show(ex.Message);}});
        menu.Items.Add(entry.Notify?"关闭通知":"启用通知",null,(s,e)=>{try{Accounts.Toggle(Account,false);}catch(Exception ex){MessageBox.Show(ex.Message);}});
        menu.Items.Add("返回上一页",null,(s,e)=>Page.BackPage());
        if(Platform=="抖音")menu.Items.Add("打开私信管理",null,(s,e)=>Navigate("Chat"));
        menu.Items.Add(new ToolStripSeparator());menu.Items.Add("移除账号…",null,(s,e)=>{if(RemoveRequested!=null)RemoveRequested(this);});
        menu.Closed+=(s,e)=>menu.Dispose();menu.Show(more,0,more.Height);
    }
    internal async void Navigate(string view,bool select=true){
        if(select)SelectMe();
        if(Account==null){status.Text="请新建账号";return;}
        Started=true;route=view;
        for(int i=0;i<nav.Length;i++){
            bool current=views[i]==route||(route=="Chat"&&views[i]=="Inbox");
            nav[i].ForeColor=current?DeskUI.Bolt:Color.FromArgb(218,225,238);
            nav[i].BackColor=current?Color.FromArgb(55,66,96):DeskUI.Dark;
        }
        try{
            string path=Accounts.Profile(Account);Directory.CreateDirectory(path);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("账号目录已重定向");
            await Page.OpenAsync(Account,path,Accounts.Url(Account,view));
        }catch(Exception e){lastStatus="打开失败 · "+e.Message;UpdateStatus();}
    }
    internal bool Detached {get{return floating!=null;}}
    void TogglePin(){
        SelectMe();
        if(floating!=null){floating.Close();return;}
        dockParent=Parent; var oldBounds=RectangleToScreen(ClientRectangle); var form=new Form{
            FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual, Bounds=oldBounds,TopMost=true,ShowInTaskbar=false,
            Text=Account+" · "+DeskUI.Name,Icon=FindForm().Icon,BackColor=DeskUI.Paper,KeyPreview=true};
        var owner=FindForm(); floating=form; pin.Text="收回";form.Controls.Add(this);Dock=DockStyle.Fill;Visible=true;
        var changed=DockStateChanged;
        form.FormClosing+=(s,e)=>{Dock=DockStyle.None;floating=null;pin.Text="弹出";if(dockParent!=null&&!dockParent.IsDisposed){dockParent.Controls.Add(this);if(changed!=null)changed();} };
        form.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)form.Close();}; form.Show(owner);if(changed!=null)changed();
    }
    internal void RestoreDock(){if(floating!=null)floating.Close();}
    internal void SetPresentation(bool focused,double scale){
        FocusedCard=focused;displayScale=(float)scale;
        expand.Text=focused?"收起":"展开";
        expand.Visible=!Detached;
        Page.SetGridMode(!focused && !Detached);
        Arrange();
    }
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr a,IntPtr b);
    void DragFloat(object sender,MouseEventArgs e){if(floating!=null&&e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(floating.Handle,0xA1,new IntPtr(2),IntPtr.Zero);}}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(accounts!=null)Arrange();}
    internal void Arrange(){
        if(Width<50||Height<100)return;
        int w=ClientSize.Width, h=ClientSize.Height;
        float scale=displayScale;
        int dpi=(int)Math.Round(scale*96);
        int caption=(int)Math.Round(32*scale), top=(int)Math.Round(28*scale), bottom=(int)Math.Round(32*scale);
        int badgeSize=(int)Math.Round(22*scale);
        badge=new Rectangle(4,(caption-badgeSize)/2,badgeSize,badgeSize);
        accounts.SetBounds(badge.Right+4,0,Math.Max(1,w-badge.Right-5),caption);
        accounts.BackColor=BackColor;
        body.SetBounds(0,caption,w,Math.Max(1,h-caption));
        int controlW=Math.Max(24,(int)Math.Round(41*scale)), dots=(int)Math.Round(32*scale);
        int right=w;
        more.SetBounds(right-dots,0,dots,top);right-=dots;
        pin.SetBounds(right-controlW,0,controlW,top);right-=controlW;
        if(!Detached){expand.SetBounds(right-controlW,0,controlW,top);right-=controlW;}
        refresh.SetBounds(right-controlW,0,controlW,top);right-=controlW;
        status.SetBounds(4,0,Math.Max(1,right-4),top);
        int navY=Math.Max(top+1,body.ClientSize.Height-bottom);
        Page.SetBounds(0,top,w,navY-top);
        int links=Platform=="自定义"?1:nav.Length;
        for(int i=0;i<links;i++)nav[i].SetBounds(w*i/links,navY,w*(i+1)/links-w*i/links,bottom);
        if(fontDpi!=dpi){
            fontDpi=dpi;
            foreach(var c in new Control[]{status,refresh,pin,more,expand,nav[0],nav[1],nav[2],accounts}){
                Font old; sizedFonts.TryGetValue(c,out old);
                var font=DeskUI.FontPx((c==accounts?16:13)*scale,c==accounts);
                c.Font=font;sizedFonts[c]=font;if(old!=null)old.Dispose();
            }
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e); if(accounts==null)return;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        if(badge.Width>0)DrawBadge(e.Graphics);
    }
    void DrawBadge(Graphics g){
        var save=g.Save();
        try{
            g.TranslateTransform(badge.X,badge.Y);g.ScaleTransform(badge.Width/28f,badge.Height/28f);
            using(var bg=new SolidBrush(mark))using(var path=DeskUI.Round(new Rectangle(0,0,28,28),8))g.FillPath(bg,path);
            using(var pen=new Pen(Color.White,1.7f)){
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                if(Platform=="抖音"){
                    g.FillEllipse(Brushes.White,7,16,7,5);g.DrawLine(pen,13,18,13,7);g.DrawBezier(pen,13,7,14,10,17,12,21,11);
                }else if(Platform=="小红书"){
                    g.DrawLines(pen,new[]{new Point(6,8),new Point(14,10),new Point(22,8),new Point(22,18),new Point(14,20),new Point(6,18),new Point(6,8)});g.DrawLine(pen,14,10,14,20);
                }else if(Platform=="X"){
                    g.DrawLine(pen,8,7,20,21);g.DrawLine(pen,20,7,8,21);
                }else{
                    using(var r=DeskUI.Round(new Rectangle(5,10,18,11),3))g.DrawPath(pen,r);
                    g.DrawLine(pen,9,6,13,10);g.DrawLine(pen,19,6,15,10);g.DrawLine(pen,10,14,10,16);g.DrawLine(pen,18,14,18,16);
                }
            }
        }finally{g.Restore(save);}
    }
    protected override void Dispose(bool disposing){if(disposing){tips.Dispose();foreach(var f in sizedFonts.Values)f.Dispose();}base.Dispose(disposing);}
}
