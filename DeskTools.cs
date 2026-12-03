using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Forms;

public sealed class DeskTools : UserControl
{
    [DataContract] sealed class Reply {
        [DataMember] public string Title;
        [DataMember] public string Body;
        public override string ToString() { return Title ?? ""; }
    }
    [DataContract] sealed class Alert {
        [DataMember] public string Account;
        [DataMember] public string Title;
        [DataMember] public string Body;
        [DataMember] public long Ticks;
        [DataMember] public bool Read;
        public override string ToString() { return Account + " · " + Title; }
    }
    [DataContract] sealed class Metrics {
        [DataMember] public string Account;
        [DataMember] public string Day;
        [DataMember] public long? Views;
        [DataMember] public long? Interactions;
        [DataMember] public long? Followers;
    }
    [DataContract] sealed class Store {
        [DataMember] public List<Reply> Replies = new List<Reply>();
        [DataMember] public List<Alert> Alerts = new List<Alert>();
        [DataMember] public List<Metrics> Records = new List<Metrics>();
    }

    static readonly Color Paper = Color.FromArgb(250,251,254);
    static readonly Color Ink = DeskUI.Ink;
    static readonly Color Muted = DeskUI.Muted;
    static readonly Color Tint = DeskUI.Tint;
    static readonly Color Line = DeskUI.Line;
    static readonly string[] BaseAccounts = {"抖音-1号","小红书-1号","X-1号","B站-1号"};
    readonly HashSet<string> accounts = new HashSet<string>(BaseAccounts, StringComparer.OrdinalIgnoreCase);
    readonly List<Button> tabs = new List<Button>();
    readonly List<Panel> pages = new List<Panel>();
    readonly Label current = new Label();
    readonly Panel content = new Panel();
    readonly ListBox replies = new ListBox(), alerts = new ListBox();
    readonly TextBox replyDetail = new TextBox(), alertDetail = new TextBox();
    readonly DateTimePicker day = new DateTimePicker();
    readonly Label feedback = new Label();
    TableLayoutPanel cards;
    Button editReply, deleteReply, insertReply, openAlert, readAlerts;
    string active = BaseAccounts[0];
    readonly string storeFile;
    bool readonlyStore, cardsDirty=true;
    Store store;
    public Action<string,string> Go;
    readonly AssistantPanel replyAssistant;
    readonly CreatorInsightsPanel insights;
    public Func<string,System.Threading.Tasks.Task> FillDraft;
    internal Func<string,System.Threading.Tasks.Task<string>> ReadSelection;
    internal Func<string,System.Threading.Tasks.Task<string>> ReadWorks;
    public void OpenAssistant(){ShowTab(3);}

    public DeskTools(string localStorePath)
    {
        if (String.IsNullOrWhiteSpace(localStorePath)) throw new ArgumentException("工具栏数据目录不能为空");
        storeFile = localStorePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ?
            Path.GetFullPath(localStorePath) : Path.Combine(Path.GetFullPath(localStorePath), "工具栏.json");
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Paper;
        ForeColor = Ink;
        Font = new Font("Microsoft YaHei UI", 9, FontStyle.Regular, GraphicsUnit.Point);
        store = LoadStore();
        foreach (var m in store.Records) accounts.Add(m.Account);
        foreach (var n in store.Alerts) accounts.Add(n.Account);
        var shell = Stack();
        shell.Dock = DockStyle.Fill;
        shell.AutoSize = false;
        shell.Padding = new Padding(U(16), U(14), U(16), U(8));
        Controls.Add(shell);
        Put(shell,Caption("当前操作账号",false),19);
        var heading = Row(1, 0);
        heading.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, U(48));
        current.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
        current.ForeColor = Ink;
        current.Dock = DockStyle.Fill;
        current.TextAlign = ContentAlignment.MiddleLeft;
        current.AutoEllipsis = true;
        heading.Controls.Add(current,0,0);
        heading.Controls.Add(Btn("首页", delegate { Navigate(active,"Home"); }),1,0);
        Put(shell, heading, 44);
        var bar = Row(1,1,1,1,1);
        string[] captions = {"话术","通知","手记","AI 回复","分析"};
        for(int i=0;i<captions.Length;i++) {
            int page = i;
            var b=Btn(captions[i],delegate { ShowTab(page); });
            if(i==4)b.AccessibleName="作品分析";
            tabs.Add(b);
            bar.Controls.Add(b,i,0);
        }
        Put(shell,bar,42);
        content.Dock=DockStyle.Fill; content.Margin=Padding.Empty;
        int index=shell.RowCount++;
        shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        shell.Controls.Add(content,0,index);
        feedback.Dock=DockStyle.Fill; feedback.ForeColor=Muted; feedback.AutoEllipsis=true;
        feedback.TextAlign=ContentAlignment.MiddleLeft;
        Put(shell,feedback,36);
        BuildReplies();
        BuildAlerts();
        BuildData();
        var assistant=new Panel {Dock=DockStyle.Fill,BackColor=Paper};
        pages.Add(assistant);content.Controls.Add(assistant);
        replyAssistant=new AssistantPanel(Path.GetDirectoryName(storeFile),text=>{
            if(FillDraft==null)throw new InvalidOperationException("请先选中账号的回复输入框。");
            return FillDraft(text);
        },name=>ReadSelection==null?System.Threading.Tasks.Task.FromResult(""):ReadSelection(name));
        assistant.Controls.Add(replyAssistant);
        var analytics=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
        insights=new CreatorInsightsPanel(Path.GetDirectoryName(storeFile),
            name=>ReadWorks==null?System.Threading.Tasks.Task.FromResult(""):ReadWorks(name),()=>Navigate(active,"Data"));
        pages.Add(analytics);content.Controls.Add(analytics);analytics.Controls.Add(insights);
        RefreshReplies(0);
        RefreshAlerts(0);
        SelectAccount(active);
        OpenAssistant();
    }

    int U(int value) { return (int)Math.Round(value * Font.Height / 17.0); }
    static Store Defaults() {
        var s = new Store();
        s.Replies.Add(new Reply {Title="感谢反馈",Body="收到，谢谢你的反馈。"});
        s.Replies.Add(new Reply {Title="了解详情",Body="方便再说说你遇到的具体情况吗？"});
        s.Replies.Add(new Reply {Title="感谢建议",Body="谢谢你的建议，我会仔细看看。"});
        return s;
    }
    static void Check(Store s) {
        if (s==null || s.Replies==null || s.Alerts==null || s.Records==null ||
            s.Replies.Any(x=>x==null || x.Title==null || x.Body==null) ||
            s.Alerts.Any(x=>x==null || x.Account==null || x.Title==null || x.Ticks < 0 || x.Ticks>DateTime.MaxValue.Ticks) ||
            s.Records.Any(x=>x==null || x.Day==null || x.Account==null))
            throw new SerializationException("本地工具栏数据格式有误");
    }
    static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(Store));
    Store LoadStore() {
        if (!File.Exists(storeFile)) return Defaults();
        try {
            using (var f=File.OpenRead(storeFile)) { var s=(Store)Serializer.ReadObject(f); Check(s); return s; }
        } catch (Exception) {
            try {
                string bak=storeFile+"."+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+Guid.NewGuid().ToString("N").Substring(0,6)+".bak";
                File.Copy(storeFile,bak,false);
                feedback.Text="原数据读取失败，已保存原文件副本。";
            } catch (Exception) {
                readonlyStore=true; feedback.Text="原数据无法备份。当前以只读方式打开。";
            }
            return Defaults();
        }
    }
    bool Commit(Action<Store> change) {
        if (readonlyStore) {feedback.Text="当前只读，请检查工具栏数据文件。"; return false;}
        string temp=null;
        try {
            Store next;
            using(var mem=new MemoryStream()) {
                Serializer.WriteObject(mem,store); mem.Position=0; next=(Store)Serializer.ReadObject(mem);
            }
            change(next);
            string dir=Path.GetDirectoryName(storeFile); Directory.CreateDirectory(dir);
            temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                Serializer.WriteObject(f,next); f.Flush(true);
            }
            if(File.Exists(storeFile)) File.Replace(temp,storeFile,null);
            else File.Move(temp,storeFile);
            store=next; feedback.Text=""; return true;
        } catch(Exception e) {feedback.Text="保存失败："+e.Message; return false;}
        finally {if(temp!=null && File.Exists(temp)) try {File.Delete(temp);} catch(IOException){}}
    }

    TableLayoutPanel Stack() {
        var t=new TableLayoutPanel{ColumnCount=1,RowCount=0,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,Margin=Padding.Empty,Padding=Padding.Empty};
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); return t;
    }
    TableLayoutPanel Row(params int[] weights) {
        var t=new TableLayoutPanel{RowCount=1,ColumnCount=weights.Length,Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty};
        foreach(int n in weights)t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,n));
        t.RowStyles.Add(new RowStyle(SizeType.Percent,100));return t;
    }
    void Put(TableLayoutPanel stack, Control item, int logicalHeight) {
        int row=stack.RowCount++; stack.RowStyles.Add(new RowStyle(SizeType.Absolute,U(logicalHeight))); stack.Controls.Add(item,0,row);
    }
    Label Caption(string text, bool heading) {
        return new Label {Text=text,Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=heading?Ink:Muted,
            Font=heading?new Font(Font.FontFamily,9,FontStyle.Bold):Font,TextAlign=ContentAlignment.MiddleLeft,Margin=Padding.Empty};
    }
    Button Btn(string text,Action fn) {
        var b=new SurfaceButton{Text=text,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,BackColor=Color.White,
            ForeColor=Ink,Margin=new Padding(0,U(3),U(3),U(3)),Cursor=Cursors.Hand,AutoEllipsis=true,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderColor=Line;b.FlatAppearance.MouseOverBackColor=Tint;
        b.Click+=delegate{fn();};return b;
    }
    void Accent(Button b) {
        b.BackColor=DeskUI.Accent; b.ForeColor=Color.White;b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(69,84,181);
    }
    TableLayoutPanel NewPage() {
        var page=new Panel{Dock=DockStyle.Fill,BackColor=Paper,AutoScroll=true,Margin=Padding.Empty};
        pages.Add(page);content.Controls.Add(page);
        var stack=Stack();page.Controls.Add(stack);return stack;
    }
    void ShowTab(int i) {
        for(int j=0;j<pages.Count;j++){
            pages[j].Visible=i==j;
            tabs[j].BackColor=i==j?DeskUI.Dark:Color.FromArgb(234,238,246);tabs[j].ForeColor=i==j?Color.White:Muted;
            tabs[j].FlatAppearance.BorderSize=0;tabs[j].FlatAppearance.MouseOverBackColor=i==j?DeskUI.Dark:Tint;
        }
        pages[i].BringToFront();
        if(i==2 && cardsDirty)RefreshCards();
    }
    void ListStyle(ListBox list,string label) {
        list.AccessibleName=label;list.Dock=DockStyle.Fill;list.BorderStyle=BorderStyle.None;
        list.IntegralHeight=false;list.BackColor=Paper;list.ForeColor=Ink;list.Margin=new Padding(0,0,0,U(4));
        list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=U(32);
        list.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=list.Items.Count)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var bounds=e.Bounds;bounds.Inflate(-1,-1);
            bool highContrast=SystemInformation.HighContrast;
            Color fill=selected?(highContrast?SystemColors.Highlight:Tint):Paper;
            Color fg=selected?(highContrast?SystemColors.HighlightText:DeskUI.Accent):Ink;
            using(var b=new SolidBrush(Paper))e.Graphics.FillRectangle(b,e.Bounds);
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var p=DeskUI.Round(bounds,U(6)))using(var b=new SolidBrush(fill))e.Graphics.FillPath(b,p);
            if(selected)using(var b=new SolidBrush(fg))e.Graphics.FillRectangle(b,bounds.X+U(3),bounds.Y+U(7),U(3),bounds.Height-2*U(7));
            bounds.Inflate(-U(12),0);
            TextRenderer.DrawText(e.Graphics,list.GetItemText(list.Items[e.Index]),list.Font,bounds,fg,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if((e.State&DrawItemState.Focus)!=0 && highContrast)e.DrawFocusRectangle();
        };
    }
    void DetailStyle(TextBox box,string label) {
        box.AccessibleName=label;box.Dock=DockStyle.Fill;box.Multiline=true;box.ReadOnly=true;box.WordWrap=true;box.ScrollBars=ScrollBars.Vertical;
        box.BorderStyle=BorderStyle.FixedSingle;box.BackColor=Color.White;box.ForeColor=Ink;box.Margin=new Padding(0,U(2),0,U(4));
    }
    public void SetAccounts(IEnumerable<string> list) {
        if(list==null)return;
        accounts.Clear();if(!list.Contains(active)){active=null;current.Text="请选择账号";replyAssistant.SetAccount(null,null);insights.SetAccount(null,null);}
        foreach(string name in list) if(!String.IsNullOrWhiteSpace(name)) accounts.Add(name);
        RefreshCards();
    }
    public void SelectAccount(string account) {
        if(String.IsNullOrWhiteSpace(account)){
            active=null;current.Text="请选择账号";replyAssistant.SetAccount(null,null);insights.SetAccount(null,null);RefreshCards();return;
        }
        active=account; accounts.Add(account);current.Text=account;
        if(Accounts.Names.Contains(account)){
            replyAssistant.SetAccount(account,Accounts.Platform(account));
            insights.SetAccount(account,Accounts.Platform(account));
        }
        RefreshCards();
    }
    void Navigate(string account,string target) {if(Go!=null)Go(account,target);}
    void BuildReplies(){
        var s=NewPage();Put(s,Caption("常用话术",true),36);
        ListStyle(replies,"常用话术");replies.SelectedIndexChanged+=delegate{ShowReply();};
        replies.DoubleClick+=delegate{InsertSelected();};Put(s,replies,144);
        var r=Row(1,1,1);
        r.Controls.Add(Btn("新增",delegate {WriteReply(false);}),0,0);
        editReply=Btn("编辑",delegate {WriteReply(true);});r.Controls.Add(editReply,1,0);
        deleteReply=Btn("删除",RemoveReply);r.Controls.Add(deleteReply,2,0);Put(s,r,36);
        Put(s,Caption("话术正文",true),34);DetailStyle(replyDetail,"选中话术正文");Put(s,replyDetail,106);
        insertReply=Btn("填入当前输入框",InsertSelected);Accent(insertReply);Put(s,insertReply,42);
    }
    void ShowReply(){
        var r=replies.SelectedItem as Reply;
        replyDetail.Text=r==null?"":r.Body;
        if(editReply!=null){editReply.Enabled=r!=null;deleteReply.Enabled=r!=null;insertReply.Enabled=r!=null;}
    }
    void RefreshReplies(int idx) {
        replies.BeginUpdate();replies.Items.Clear();replies.Items.AddRange(store.Replies.Cast<object>().ToArray());replies.EndUpdate();
        if(replies.Items.Count>0)replies.SelectedIndex=Math.Max(0,Math.Min(idx,replies.Items.Count-1));
        ShowReply();
    }
    void WriteReply(bool editing) {
        int index=replies.SelectedIndex;
        Reply old=editing?replies.SelectedItem as Reply:null;if(editing && old==null)return;
        string[] values=Editor(editing?"编辑话术":"新增话术",new[]{"名称","正文"},old==null?new[]{"",""}:new[]{old.Title,old.Body},true);
        if(values==null)return;
        var reply=new Reply{Title=values[0],Body=values[1]};
        if(Commit(s=>{if(editing)s.Replies[index]=reply;else s.Replies.Add(reply);}))RefreshReplies(editing?index:store.Replies.Count-1);
    }
    void RemoveReply(){
        int idx=replies.SelectedIndex;if(idx<0)return;
        if(MessageBox.Show(this,"删除「"+((Reply)replies.SelectedItem).Title+"」？","删除话术",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        if(Commit(s=>s.Replies.RemoveAt(idx)))RefreshReplies(idx);
    }
    async void InsertSelected(){var r=replies.SelectedItem as Reply;if(r==null||FillDraft==null)return;
        try{await FillDraft(r.Body);feedback.Text="已填入当前账号。";}catch(Exception ex){feedback.Text=ex.Message;}}

    void BuildAlerts(){
        var s=NewPage();Put(s,Caption("各账号的网站通知",true),36);
        ListStyle(alerts,"各账号的网站通知");alerts.SelectedIndexChanged+=delegate{ShowAlert();};
        alerts.DoubleClick+=delegate{VisitAlert();};Put(s,alerts,159);
        DetailStyle(alertDetail,"通知详情");Put(s,alertDetail,105);
        openAlert=Btn("前往该账号消息页",VisitAlert);Accent(openAlert);Put(s,openAlert,40);
        readAlerts=Btn("全部标为已读",delegate {if(Commit(st=>st.Alerts.ForEach(n=>n.Read=true)))RefreshAlerts(alerts.SelectedIndex);});
        Put(s,readAlerts,36);
        Put(s,Caption("仅显示网页交给工作台的通知。",false),35);
    }
    public void NewNotice(string account,string title,string body){
        if(IsDisposed||String.IsNullOrWhiteSpace(account))return;
        if(InvokeRequired){BeginInvoke((Action)(()=>NewNotice(account,title,body)));return;}
        title=String.IsNullOrWhiteSpace(title)?"新通知":title.Trim();
        body=body??"";
        if(title.Length>200)title=title.Substring(0,200);
        if(body.Length>1500)body=body.Substring(0,1500);
        var n=new Alert{Account=account,Title=title,Body=body,Ticks=DateTime.UtcNow.Ticks};
        if(store.Alerts.Any(x=>x.Account==account && x.Title==title && x.Body==body && Math.Abs(n.Ticks-x.Ticks)<TimeSpan.FromSeconds(8).Ticks))return;
        accounts.Add(account);
        if(!Commit(s=>{s.Alerts.Insert(0,n); if(s.Alerts.Count>200)s.Alerts.RemoveRange(200,s.Alerts.Count-200);}))return;
        RefreshAlerts(0);
    }
    void ShowAlert(){
        var n=alerts.SelectedItem as Alert;
        alertDetail.Text=n==null?"暂无网站通知。":new DateTime(n.Ticks,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm")+"   "+n.Account+Environment.NewLine+n.Title+Environment.NewLine+n.Body;
        if(openAlert!=null)openAlert.Enabled=n!=null;
    }
    void RefreshAlerts(int idx) {
        int unread=store.Alerts.Count(n=>!n.Read);
        tabs[1].Text=unread==0?"通知":"通知 "+unread.ToString();
        alerts.BeginUpdate();alerts.Items.Clear();alerts.Items.AddRange(store.Alerts.Cast<object>().ToArray());alerts.EndUpdate();
        if(alerts.Items.Count>0)alerts.SelectedIndex=Math.Max(0,Math.Min(idx,alerts.Items.Count-1));
        if(readAlerts!=null)readAlerts.Enabled=unread>0;
        ShowAlert();
    }
    void VisitAlert(){
        int idx=alerts.SelectedIndex;if(idx<0)return;var n=store.Alerts[idx];
        if(!n.Read && Commit(s=>s.Alerts[idx].Read=true))RefreshAlerts(idx);
        Navigate(n.Account,"Inbox");
    }

    void BuildData(){
        var s=NewPage();Put(s,Caption("本地数据手记",true),36);
        day.AccessibleName="手记日期";day.Format=DateTimePickerFormat.Custom;day.CustomFormat="yyyy 年 MM 月 dd 日";
        day.Dock=DockStyle.Fill;day.Margin=new Padding(0,U(3),0,0);day.ValueChanged+=delegate{RefreshCards();};Put(s,day,36);
        var actions=Row(1,1);
        actions.Controls.Add(Btn("记一笔",WriteMetrics),0,0);
        actions.Controls.Add(Btn("官方数据",delegate{Navigate(active,"Data");}),1,0);Put(s,actions,40);
        cards=Stack();int i=s.RowCount++;s.RowStyles.Add(new RowStyle(SizeType.AutoSize));s.Controls.Add(cards,0,i);
    }
    string DateKey(){return day.Value.Date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    string Display(long? n){return n.HasValue?n.Value.ToString("N0"):"—";}
    void RefreshCards(){
        if(cards==null || pages.Count<3 || !pages[2].Visible){cardsDirty=true;return;}
        cardsDirty=false;
        cards.SuspendLayout();
        while(cards.Controls.Count>0){var c=cards.Controls[0];cards.Controls.RemoveAt(0);c.Dispose();}
        cards.RowStyles.Clear();cards.RowCount=0;
        string currentDay=DateKey();
        foreach(string acc in accounts.OrderBy(x=>Array.IndexOf(BaseAccounts,x)<0?99:Array.IndexOf(BaseAccounts,x)).ThenBy(x=>x)){
            string name=acc;
            var m=store.Records.FirstOrDefault(x=>x.Account==name && x.Day==currentDay)??new Metrics();
            var b=Btn(name+"   ›"+Environment.NewLine+"播放/阅读 "+Display(m.Views)+"   互动 "+Display(m.Interactions)+Environment.NewLine+"新增粉丝 "+Display(m.Followers),
                delegate{Navigate(name,"Data");});
            b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(U(6),0,U(4),0);b.BackColor=name==active?Tint:Color.White;
            b.AccessibleName=name+" 本地手记。打开官方数据";Put(cards,b,77);
        }
        cards.ResumeLayout(true);
    }
    void WriteMetrics(){
        string name=active, date=DateKey();
        var old=store.Records.FirstOrDefault(x=>x.Account==name && x.Day==date)??new Metrics();
        string[] vals=Editor(name+" · "+date,new[]{"播放 / 阅读","互动","新增粉丝"},new[]{old.Views.ToString(),old.Interactions.ToString(),old.Followers.ToString()},false);
        if(vals==null)return;
        long?[] numbers=vals.Select(v=>v==""?(long?)null:long.Parse(v,CultureInfo.InvariantCulture)).ToArray();
        if(Commit(s=>{
            s.Records.RemoveAll(x=>x.Account==name&&x.Day==date);
            if(numbers.Any(n=>n.HasValue))s.Records.Add(new Metrics{Account=name,Day=date,Views=numbers[0],Interactions=numbers[1],Followers=numbers[2]});
        }))RefreshCards();
    }
    string[] Editor(string title,string[] labels,string[] vals,bool phrase){
        using(var dialog=new Form()){
            dialog.Text=title;dialog.Font=Font;dialog.ForeColor=Ink;dialog.BackColor=Paper;
            dialog.FormBorderStyle=FormBorderStyle.FixedDialog;dialog.MaximizeBox=false;dialog.MinimizeBox=false;dialog.ShowInTaskbar=false;
            dialog.StartPosition=FormStartPosition.CenterParent;dialog.ClientSize=new Size(U(350),U(phrase?292:274));dialog.AutoScaleMode=AutoScaleMode.None;
            var panel=Stack();panel.Padding=new Padding(U(16),U(8),U(16),0);dialog.Controls.Add(panel);
            var inputs=new List<TextBox>();
            for(int i=0;i<labels.Length;i++){
                Put(panel,Caption(labels[i],true),28);
                bool multi=phrase && i==1;
                var input=new TextBox{Text=vals[i]??"",Dock=DockStyle.Fill,Multiline=multi,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None,MaxLength=phrase?(multi?2000:100):19,AccessibleName=labels[i]};
                Put(panel,input,multi?104:32);inputs.Add(input);
            }
            var actions=Row(1,1);
            var cancel=Btn("取消",delegate{dialog.DialogResult=DialogResult.Cancel;});cancel.DialogResult=DialogResult.Cancel;actions.Controls.Add(cancel,0,0);
            var save=Btn("保存",delegate{
                for(int j=0;j<inputs.Count;j++){
                    string value=inputs[j].Text.Trim();long parsed;
                    if((phrase && value=="")||(!phrase && value!="" && (!long.TryParse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out parsed) || (j<2 && parsed<0)))){
                        MessageBox.Show(dialog,phrase?"请填写名称和正文。":"请输入整数。未知数据可以留空。","检查输入",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        inputs[j].Focus();return;
                    }
                }
                dialog.DialogResult=DialogResult.OK;
            });
            Accent(save);actions.Controls.Add(save,1,0);Put(panel,actions,45);dialog.CancelButton=cancel;
            if(!phrase)dialog.AcceptButton=save;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return null;
            return inputs.Select(t=>t.Text.Trim()).ToArray();
        }
    }
}
