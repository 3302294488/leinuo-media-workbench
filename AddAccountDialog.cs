using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class AccountStrip : Panel {
    internal readonly Panel Content=new Panel();
    readonly HScrollBar bar=new HScrollBar();
    readonly Timer glide=new Timer{Interval=16};
    int target;
    internal event Action Scrolled;
    internal AccountStrip(){
        Controls.Add(Content);Controls.Add(bar);
        bar.ValueChanged+=delegate{
            Content.Left=-bar.Value;
            if(Scrolled!=null)Scrolled();
        };
        glide.Tick+=delegate{
            int remaining=target-bar.Value;
            int step=Math.Max(2,(int)Math.Ceiling(Math.Abs(remaining)*0.29));
            bar.Value+=Math.Sign(remaining)*Math.Min(Math.Abs(remaining),step);
            if(bar.Value==target)glide.Stop();
        };
    }
    internal void SetPages(int pages){
        glide.Stop();
        int width=Math.Max(1,ClientSize.Width);
        int total=width*Math.Max(1,pages);
        bar.Visible=pages>1;
        int height=Math.Max(1,ClientSize.Height-(pages>1?SystemInformation.HorizontalScrollBarHeight:0));
        bar.SetBounds(0,height,width,SystemInformation.HorizontalScrollBarHeight);
        int offset=Math.Min(bar.Value,total-width);
        bar.Maximum=total-1;bar.LargeChange=width;bar.SmallChange=Math.Max(1,width/8);
        bar.Value=offset;
        Content.SetBounds(-offset,0,total,height);
    }
    internal bool InView(Control c){return c.Right>bar.Value && c.Left<bar.Value+ClientSize.Width;}
    internal void Reveal(Control c){
        glide.Stop();
        if(c.Parent!=Content)return;
        int offset=bar.Value;
        if(c.Left<offset)offset=c.Left;
        else if(c.Right>offset+ClientSize.Width)offset=c.Right-ClientSize.Width;
        bar.Value=Math.Max(0,Math.Min(Content.Width-ClientSize.Width,offset));
    }
    internal void SlideBy(int delta){
        target=Math.Max(0,Math.Min(Math.Max(0,Content.Width-ClientSize.Width),(glide.Enabled?target:bar.Value)+delta));
        glide.Start();
    }
    protected override void Dispose(bool disposing){if(disposing)glide.Dispose();base.Dispose(disposing);}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x020E || (m.Msg==0x020A && (ModifierKeys&Keys.Shift)!=0)){
            int delta=(short)((long)m.WParam>>16);
            SlideBy(m.Msg==0x020E?delta:-delta);return;
        }
        base.WndProc(ref m);
    }
}
internal sealed class AddAccountDialog : Form {
    readonly ComboBox site=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    readonly TextBox name=new TextBox{Dock=DockStyle.Fill,MaxLength=80},url=new TextBox{Dock=DockStyle.Fill};
    string suggested;
    internal string AccountName {get;private set;}
    internal AddAccountDialog(){
        Text="新增账号";Font=new Font("Microsoft YaHei UI",10);AutoScaleMode=AutoScaleMode.Font;
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        ClientSize=new Size(410,230);
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=2,RowCount=4};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Control[] fields={site,name,url};string[] labels={"平台","账号名称","平台网址"};
        for(int i=0;i<3;i++){table.Controls.Add(new Label{Text=labels[i],AutoSize=true,Anchor=AnchorStyles.Left},0,i);table.Controls.Add(fields[i],1,i);}
        site.Items.AddRange(Accounts.Platforms.Concat(new[]{"自定义"}).ToArray());
        site.SelectedIndexChanged+=(s,e)=>{
            string platform=site.Text;int n=1;while(Accounts.Names.Contains(platform+"-"+n+"号"))n++;
            string next=platform+"-"+n+"号";if(name.Text.Length==0||name.Text==suggested)name.Text=next;
            suggested=next;url.Enabled=platform=="自定义";
        };site.SelectedIndex=0;
        var buttons=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill};
        Button done=new Button{Text="完成",AutoSize=true},cancel=new Button{Text="取消",AutoSize=true,DialogResult=DialogResult.Cancel};
        done.Click+=(s,e)=>{try{Accounts.Add(site.Text,name.Text,url.Text);AccountName=name.Text.Trim();DialogResult=DialogResult.OK;}catch(Exception ex){MessageBox.Show(this,ex.Message,"新增账号");}};
        buttons.Controls.Add(done);buttons.Controls.Add(cancel);table.Controls.Add(buttons,1,3);
        Controls.Add(table);AcceptButton=done;CancelButton=cancel;
    }
}
