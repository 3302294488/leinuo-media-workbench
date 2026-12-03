using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class AccountStrip : Panel {
    internal readonly Panel Content = new Panel { Dock = DockStyle.Fill };
    internal readonly Button AddTile;
    const int Columns = 3, Rows = 2, Capacity = Columns * Rows;
    System.Collections.Generic.IList<Phone> phones = new Phone[0];
    Phone[] visible = new Phone[0];
    int page, gap = 6;
    long lastWheel;
    bool expanded;
    internal event Action Scrolled, AddRequested;
    internal bool HasPrevious { get { return !expanded && page > 0; } }
    internal bool HasNext { get { return !expanded && page < phones.Count / Capacity; } }
    internal Phone[] VisiblePhones { get { return visible; } }

    internal AccountStrip() {
        Controls.Add(Content);
        AddTile = DeskUI.Button("＋  新增账号", delegate { if (AddRequested != null) AddRequested(); });
        AddTile.AccessibleName = "新增账号";
        AddTile.BackColor = Color.White;
        AddTile.ForeColor = DeskUI.Accent;
        AddTile.FlatAppearance.BorderSize = 1;
        AddTile.FlatAppearance.BorderColor = Color.FromArgb(192, 202, 220);
        Content.Controls.Add(AddTile);
    }

    internal void SetPhones(System.Collections.Generic.IList<Phone> list, bool single, int spacing) {
        phones = list; expanded = single; gap = Math.Max(1, spacing);
        if (!single) page = Math.Min(page, phones.Count / Capacity);
        Place();
    }

    Rectangle Cell(int slot) {
        if (expanded) return Content.ClientRectangle;
        int col = slot % Columns, row = slot / Columns;
        int width = Math.Max(0, Content.ClientSize.Width - (Columns + 1) * gap);
        int height = Math.Max(0, Content.ClientSize.Height - (Rows + 1) * gap);
        return new Rectangle((col+1)*gap + width*col/Columns, (row+1)*gap + height*row/Rows,
            width*(col+1)/Columns - width*col/Columns, height*(row+1)/Rows - height*row/Rows);
    }

    void Place() {
        int start = expanded ? 0 : page * Capacity;
        var next = phones.Skip(start).Take(expanded ? 1 : Capacity).ToArray();
        Content.SuspendLayout();
        try {
            foreach (var old in visible)
                if (!old.IsDisposed && !old.Detached && !next.Contains(old)) old.Visible = false;
            visible = next;
            for (int i = 0; i < next.Length; i++) {
                next[i].Bounds = Cell(i);
                next[i].Visible = true;
            }
            bool showAdd = !expanded && next.Length < Capacity;
            if (showAdd) AddTile.Bounds = Cell(next.Length);
            AddTile.Visible = showAdd;
        } finally { Content.ResumeLayout(false); }
        if (Scrolled != null) Scrolled();
    }

    internal void Reveal(Phone phone) {
        int index = phones.IndexOf(phone);
        if (!expanded && index >= 0 && page != index / Capacity) { page = index / Capacity; Place(); }
    }

    internal void Turn(int direction) {
        if (direction < 0 ? !HasPrevious : !HasNext) return;
        page += Math.Sign(direction); Place();
    }

    internal void Wheel(int direction) {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        bool newGesture = now - lastWheel > System.Diagnostics.Stopwatch.Frequency / 5;
        lastWheel = now;
        if (newGesture) Turn(direction);
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        if (e.Delta != 0) Wheel(-Math.Sign(e.Delta));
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
