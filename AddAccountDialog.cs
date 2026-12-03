using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class AccountStrip : Panel {
    internal readonly Panel Content=new Panel();
    readonly HScrollBar horizontal=new HScrollBar();
    readonly VScrollBar vertical=new VScrollBar();
    readonly Timer glide=new Timer{Interval=16};
    System.Collections.Generic.IList<Phone> phones=new Phone[0];
    readonly System.Collections.Generic.HashSet<Phone> visible=new System.Collections.Generic.HashSet<Phone>();
    int cardWidth=390,cardHeight=936,targetX,targetY;
    bool setting;
    internal event Action Scrolled;
    internal bool CanSlide {get{return horizontal.Maximum-horizontal.LargeChange+1>0;}}
    internal Phone[] VisiblePhones {get{return visible.ToArray();}}
    internal AccountStrip(){
        Controls.Add(Content);Controls.Add(horizontal);Controls.Add(vertical);
        horizontal.ValueChanged+=delegate{if(!setting)Place();};
        vertical.ValueChanged+=delegate{if(!setting)Place();};
        horizontal.Scroll+=delegate{glide.Stop();};vertical.Scroll+=delegate{glide.Stop();};
        glide.Tick+=delegate{
            setting=true;
            try{horizontal.Value=Advance(horizontal.Value,targetX);vertical.Value=Advance(vertical.Value,targetY);}
            finally{setting=false;}
            Place();
            if(horizontal.Value==targetX && vertical.Value==targetY)glide.Stop();
        };
    }
    static int Advance(int value,int goal){
        int distance=goal-value;
        return value+Math.Sign(distance)*Math.Min(Math.Abs(distance),Math.Max(2,(int)Math.Ceiling(Math.Abs(distance)*0.3)));
    }
    static void Range(ScrollBar bar,int total,int span){
        span=Math.Max(1,span);total=Math.Max(span,total);
        int value=Math.Min(bar.Value,total-span);
        bar.Maximum=total-1;bar.LargeChange=span;bar.SmallChange=Math.Max(1,span/8);
        bar.Value=value;
    }
    internal void SetPhones(System.Collections.Generic.IList<Phone> list,int width,int height){
        glide.Stop();phones=list;cardWidth=width;cardHeight=height;
        int totalWidth=phones.Count*width,totalHeight=phones.Count==0?0:height;
        int w=ClientSize.Width,h=ClientSize.Height;
        bool y=totalHeight>h;
        bool x=totalWidth>w-(y?SystemInformation.VerticalScrollBarWidth:0);
        y=totalHeight>h-(x?SystemInformation.HorizontalScrollBarHeight:0);
        w=Math.Max(1,w-(y?SystemInformation.VerticalScrollBarWidth:0));
        h=Math.Max(1,h-(x?SystemInformation.HorizontalScrollBarHeight:0));
        setting=true;
        try{
            horizontal.Visible=x;vertical.Visible=y;
            horizontal.SetBounds(0,h,w,SystemInformation.HorizontalScrollBarHeight);
            vertical.SetBounds(w,0,SystemInformation.VerticalScrollBarWidth,h);
            Range(horizontal,totalWidth,w);Range(vertical,totalHeight,h);
            Content.SetBounds(0,0,w,h);
        }finally{setting=false;}
        Place();
    }
    void Place(){
        int offset=horizontal.Value, first=offset/cardWidth;
        int end=Math.Min(phones.Count,(offset+Content.Width+cardWidth-1)/cardWidth);
        var next=new System.Collections.Generic.HashSet<Phone>();
        for(int i=first;i<end;i++)next.Add(phones[i]);
        Content.SuspendLayout();
        try{
            foreach(var old in visible)if(!old.IsDisposed && !old.Detached && !next.Contains(old))old.Visible=false;
            visible.Clear();
            for(int i=first;i<end;i++){
                var phone=phones[i];phone.SetBounds(i*cardWidth-offset,-vertical.Value,cardWidth,cardHeight);
                phone.Visible=true;visible.Add(phone);
            }
        }finally{Content.ResumeLayout(false);}
        if(Scrolled!=null)Scrolled();
    }
    internal void Reveal(Phone phone){
        int index=phones.IndexOf(phone);if(index<0)return;
        glide.Stop();int left=index*cardWidth;
        int offset=Math.Max(left+Math.Min(cardWidth,Content.Width)-Content.Width,Math.Min(left,horizontal.Value));
        horizontal.Value=Bound(horizontal,offset);
    }
    static int Bound(ScrollBar bar,int value){return Math.Max(0,Math.Min(bar.Maximum-bar.LargeChange+1,value));}
    void Slide(int dx,int dy){
        targetX=Bound(horizontal,(glide.Enabled?targetX:horizontal.Value)+dx);
        targetY=Bound(vertical,(glide.Enabled?targetY:vertical.Value)+dy);glide.Start();
    }
    internal void SlideBy(int delta){Slide(delta,0);}
    protected override void OnMouseWheel(MouseEventArgs e){
        if((ModifierKeys&Keys.Shift)!=0)Slide(-e.Delta,0);else Slide(0,-e.Delta);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x020E){SlideBy((short)((long)m.WParam>>16));return;}
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing){if(disposing)glide.Dispose();base.Dispose(disposing);}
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
