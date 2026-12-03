using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

internal sealed class Phone : UserControl {
    internal readonly string Platform;
    internal string Account {get;private set;}
    internal readonly MobilePage Page=new MobilePage();
    internal event Action<Phone> Selected;
    internal event Action DockStateChanged;
    internal event Action<Phone,string,string> Message;
    readonly Button accountTitle;
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly ToolTip tips=new ToolTip();
    Font headingFont;
    readonly Color mark;
    Rectangle badge;
    Form floating;
    Control dockParent;
    internal event Action<Phone> FocusRequested, RemoveRequested;
    internal bool FocusedCard, Started;
    string route="Home";
    float displayScale=1f;
    string lastStatus="准备打开";

    internal Phone(string platform,string account){
        Platform=platform; Account=account;
        mark=platform=="抖音"?Color.FromArgb(37,43,58):platform=="小红书"?Color.FromArgb(185,44,70):platform=="B站"?Color.FromArgb(18,109,151):Color.FromArgb(30,33,40);
        DoubleBuffered=true; BackColor=DeskUI.Paper;
        accountTitle=new Button {
            Text=account,TextAlign=ContentAlignment.MiddleLeft,
            FlatStyle=FlatStyle.Flat,BackColor=BackColor,ForeColor=DeskUI.Ink,Cursor=Cursors.Hand,
            AutoEllipsis=true,UseMnemonic=false,TabStop=true,Margin=Padding.Empty
        };
        accountTitle.FlatAppearance.BorderSize=0;
        accountTitle.FlatAppearance.MouseOverBackColor=DeskUI.Tint;
        accountTitle.Click+=(s,e)=>ToggleFocus();
        accountTitle.MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Right)ShowMenu();};
        accountTitle.KeyDown+=(s,e)=>{
            if(e.KeyCode==Keys.Apps || (e.Shift && e.KeyCode==Keys.F10)){
                e.SuppressKeyPress=true;ShowMenu();
            }
        };
        Controls.Add(Page);Controls.Add(accountTitle);
        Page.Enter+=(s,e)=>SelectMe();Page.AccountActivated+=SelectMe;
        MouseClick+=(s,e)=>{
            if(!badge.Contains(e.Location))return;
            if(e.Button==MouseButtons.Left)ToggleFocus();
            else if(e.Button==MouseButtons.Right)ShowMenu();
        };
        Page.Notice+=(title,detail)=>{if(Accounts.Get(Account).Notify && Message!=null)Message(this,title,detail);};
        Page.Status+=UpdateStatus;UpdateCaption();
        BuildMenu();
    }
    void SelectMe(){if(Selected!=null)Selected(this);}
    internal void SetActive(bool value){accountTitle.ForeColor=value?DeskUI.Accent:DeskUI.Ink;}
    void UpdateStatus(string text){
        lastStatus=text??"";
        tips.SetToolTip(accountTitle,(FocusedCard?"单击返回总览":"单击放大网页")+"，右键打开账号菜单\n"+lastStatus);
    }
    void UpdateCaption(){
        accountTitle.Text=FocusedCard?"‹  "+Account+"  ·  返回总览":Account;
        accountTitle.AccessibleName=Account+(FocusedCard?" · 返回总览":" · 放大网页");
        UpdateStatus(lastStatus);
    }
    void ToggleFocus(){if(FocusRequested!=null)FocusRequested(this);}
    internal void FocusTitle(){accountTitle.Focus();}
    void Reload(){
        if(lastStatus.Contains("失败")||lastStatus.Contains("错误")||lastStatus.Contains("异常"))Navigate(route);
        else Page.ReloadPage();
    }
    void ShowMenu(){
        SelectMe();
        menu.Show(accountTitle,0,accountTitle.Height);
    }
    void BuildMenu(){
        menu.Items.Add(Platform=="抖音"?"创作者中心":"首页",null,(s,e)=>Navigate("Home"));
        if(Platform!="自定义"){
            menu.Items.Add(Platform=="抖音"?"评论管理":"消息",null,(s,e)=>Navigate("Inbox"));
            menu.Items.Add("数据",null,(s,e)=>Navigate("Data"));
        }
        menu.Items.Add("刷新",null,(s,e)=>Reload());
        menu.Items.Add(new ToolStripSeparator());
        var focus=menu.Items.Add("展开账号",null,(s,e)=>ToggleFocus());
        var pop=menu.Items.Add("单独弹出",null,(s,e)=>TogglePin());
        var mute=menu.Items.Add("静音",null,(s,e)=>{try{Accounts.Toggle(Account,true);Page.SetMuted(Accounts.Get(Account).Muted);}catch(Exception ex){MessageBox.Show(ex.Message);}});
        var notify=menu.Items.Add("启用通知",null,(s,e)=>{try{Accounts.Toggle(Account,false);}catch(Exception ex){MessageBox.Show(ex.Message);}});
        menu.Items.Add("返回上一页",null,(s,e)=>Page.BackPage());
        if(Platform=="抖音")menu.Items.Add("打开私信管理",null,(s,e)=>Navigate("Chat"));
        menu.Items.Add(new ToolStripSeparator());menu.Items.Add("移除账号…",null,(s,e)=>{if(RemoveRequested!=null)RemoveRequested(this);});
        menu.Opening+=(s,e)=>{
            var entry=Accounts.Get(Account);
            focus.Text=FocusedCard?"返回总览":"展开账号";pop.Text=Detached?"收回窗口":"单独弹出";
            mute.Text=entry.Muted?"取消静音":"静音";notify.Text=entry.Notify?"关闭通知":"启用通知";
        };
    }
    internal async void Navigate(string view,bool select=true){
        if(select)SelectMe();
        if(Account==null){UpdateStatus("请新建账号");return;}
        Started=true;route=view;
        try{
            string path=Accounts.Profile(Account);Directory.CreateDirectory(path);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("账号目录已重定向");
            await Page.OpenAsync(Account,path,Accounts.Url(Account,view));
        }catch(Exception e){UpdateStatus("打开失败 · "+e.Message);}
    }
    internal bool Detached {get{return floating!=null;}}
    void TogglePin(){
        SelectMe();
        if(floating!=null){floating.Close();return;}
        dockParent=Parent; var oldBounds=RectangleToScreen(ClientRectangle); var form=new Form{
            FormBorderStyle=FormBorderStyle.SizableToolWindow,StartPosition=FormStartPosition.Manual, Location=oldBounds.Location,ClientSize=oldBounds.Size,TopMost=true,ShowInTaskbar=false,
            Text=Account+" · "+DeskUI.Name,Icon=FindForm().Icon,BackColor=DeskUI.Paper,KeyPreview=true};
        var owner=FindForm(); floating=form;form.Controls.Add(this);Dock=DockStyle.Fill;Visible=true;
        var changed=DockStateChanged;
        form.FormClosing+=(s,e)=>{Dock=DockStyle.None;floating=null;if(dockParent!=null&&!dockParent.IsDisposed){dockParent.Controls.Add(this);if(changed!=null)changed();} };
        form.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)form.Close();}; form.Show(owner);if(changed!=null)changed();
    }
    internal void RestoreDock(){if(floating!=null)floating.Close();}
    internal void SetPresentation(bool focused,double scale){
        if(FocusedCard!=focused){FocusedCard=focused;UpdateCaption();}
        displayScale=(float)scale;
        Page.SetGridMode(!focused && !Detached, scale);
        Arrange();
    }
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(accountTitle!=null)Arrange();}
    void Arrange(){
        int w=ClientSize.Width,h=ClientSize.Height;
        if(w<1||h<1)return;
        int caption=(int)Math.Round(32*displayScale),badgeSize=(int)Math.Round(22*displayScale);
        badge=new Rectangle(4,(caption-badgeSize)/2,badgeSize,badgeSize);
        accountTitle.SetBounds(badge.Right+4,0,Math.Max(1,w-badge.Right-5),caption);
        Page.SetBounds(0,caption,w,Math.Max(1,h-caption));
        float size=16*displayScale;
        if(headingFont==null||Math.Abs(headingFont.Size-size)>0.01f){
            Font old=headingFont;headingFont=DeskUI.FontPx(size,true);accountTitle.Font=headingFont;if(old!=null)old.Dispose();
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e); if(accountTitle==null)return;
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
    protected override void Dispose(bool disposing){if(disposing){menu.Dispose();tips.Dispose();if(headingFont!=null)headingFont.Dispose();}base.Dispose(disposing);}
}
