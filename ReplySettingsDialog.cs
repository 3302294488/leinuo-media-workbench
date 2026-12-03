using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class ReplySettingsDialog : Form {
    readonly ComboBox service=Choice(), platform=Choice();
    readonly TextBox address=new TextBox(),model=new TextBox(),key=new TextBox{UseSystemPasswordChar=true};
    readonly TextBox prompt=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,MaxLength=8000};
    readonly Label error=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.Maroon};
    readonly AssistantApi api;
    readonly ReplyPreferences config;
    string currentService,currentPlatform;
    bool loading;
    static ComboBox Choice(){return new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};}
    internal ReplySettingsDialog(AssistantApi client,string mode){
        api=client;config=api.Load();
        Text="AI 设置";Font=new Font("Microsoft YaHei UI",9);StartPosition=FormStartPosition.CenterParent;
        MinimizeBox=false;MaximizeBox=false;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.Sizable;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new Size(510,440);MinimumSize=new Size(400,390);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=3};
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        Controls.Add(layout);
        var tabs=new TabControl{Dock=DockStyle.Fill};layout.Controls.Add(tabs,0,0);
        var connection=new TabPage("模型连接");var templates=new TabPage("平台提示词");tabs.TabPages.Add(connection);tabs.TabPages.Add(templates);
        var form=Grid(connection);var styles=Grid(templates);
        Field(form,"服务",service,0);Field(form,"Base URL",address,1);Field(form,"模型名称",model,2);Field(form,"API Key",key,3);
        var note=new Label{Text="密钥加密保存在当前 Windows 用户下。本机 Ollama 的 Key 可留空。",Dock=DockStyle.Fill,ForeColor=DeskUI.Muted};
        form.Controls.Add(note,1,4);
        Field(styles,"平台",platform,0);styles.RowStyles.Add(new RowStyle(SizeType.Percent,100));prompt.Dock=DockStyle.Fill;prompt.AccessibleName="回复风格提示词";styles.Controls.Add(prompt,0,1);styles.SetColumnSpan(prompt,2);
        var reset=new Button{Text="恢复此平台默认提示词",AutoSize=true};styles.RowStyles.Add(new RowStyle(SizeType.AutoSize));styles.Controls.Add(reset,0,2);styles.SetColumnSpan(reset,2);
        reset.Click+=delegate{prompt.Text=AssistantApi.Defaults[currentPlatform];};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
        var save=new Button{Text="保存",AutoSize=true};var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,AutoSize=true};
        actions.Controls.Add(save);actions.Controls.Add(cancel);layout.Controls.Add(error,0,1);error.Dock=DockStyle.Fill;layout.Controls.Add(actions,0,2);CancelButton=cancel;
        service.Items.AddRange(AssistantApi.Services);service.SelectedIndexChanged+=delegate{
            StoreConnection();currentService=service.Text;var c=config.Connections[currentService];
            loading=true;try{address.Text=c.BaseUrl;model.Text=c.Model;key.Text=c.Key;}finally{loading=false;}
        };
        address.TextChanged+=delegate{if(!loading && key.TextLength>0)key.Clear();};
        foreach(string name in AssistantApi.Defaults.Keys)platform.Items.Add(name);
        platform.SelectedIndexChanged+=delegate{
            if(currentPlatform!=null)config.Prompts[currentPlatform]=prompt.Text;
            currentPlatform=platform.Text;prompt.Text=config.Prompts[currentPlatform];
        };
        service.SelectedItem=config.Provider;platform.SelectedItem=mode;
        save.Click+=delegate{
            try{
                StoreConnection();config.Provider=currentService;config.Prompts[currentPlatform]=prompt.Text.Trim();
                api.Save(config);DialogResult=DialogResult.OK;
            }catch(Exception ex){error.Text=ex.Message;}
        };
    }
    void StoreConnection(){
        if(currentService==null)return;
        config.Connections[currentService]=new AssistantSettings{BaseUrl=address.Text.Trim(),Model=model.Text.Trim(),Key=key.Text.Trim()};
    }
    static TableLayoutPanel Grid(Control parent){
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=2};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));parent.Controls.Add(table);return table;
    }
    static void Field(TableLayoutPanel grid,string label,Control input,int row){
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
        grid.Controls.Add(new Label{Text=label,AutoSize=true,Anchor=AnchorStyles.Left},0,row);
        input.AccessibleName=label;input.Anchor=AnchorStyles.Left|AnchorStyles.Right;grid.Controls.Add(input,1,row);
    }
}
