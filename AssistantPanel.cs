using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AssistantPanel : UserControl {
    sealed class Draft {internal string Fan="",Context="",Result="",Previous;internal bool DirectMessage;}
    readonly Dictionary<Tuple<string,string>,Draft> drafts=new Dictionary<Tuple<string,string>,Draft>();
    readonly Dictionary<string,string> modes=new Dictionary<string,string>();
    readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>();
    readonly TextBox fan=Box("粉丝评论或私信",12000),context=Box("补充背景或语言要求",12000),result=Box("回复草稿",32000);
    readonly Label state=LabelFor("");
    readonly TableLayoutPanel grid=new TableLayoutPanel{ColumnCount=1,Margin=Padding.Empty,Dock=DockStyle.Top};
    readonly Panel scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
    readonly Button settings,generate,copy,fill,selection,shorten,warmer,undo,contextToggle,clearFan,clearContext,clearResult;
    readonly ComboBox channel=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="回复场景",Dock=DockStyle.Fill};
    readonly RowStyle contextRow;
    bool contextOpen,reading;
    int revision;
    readonly AssistantApi api;
    readonly Func<string,Task> insert;
    readonly Func<string,Task<string>> readSelection;
    readonly System.Windows.Forms.Timer render=new System.Windows.Forms.Timer{Interval=100};
    readonly StringBuilder pending=new StringBuilder();
    ReplyPreferences config;
    CancellationTokenSource run;
    string account="",mode="抖音";
    Draft active;
    bool painting;
    int U(int value){return Math.Max(1,(int)Math.Round(value*Font.Height/17.0));}
    internal AssistantPanel(string path,Func<string,Task> insertText,Func<string,Task<string>> readText){
        api=new AssistantApi(path);insert=insertText;readSelection=readText;Dock=DockStyle.Fill;Font=new Font("Microsoft YaHei UI",9);
        BackColor=Color.FromArgb(250,251,254);ForeColor=DeskUI.Ink;
        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,U(42)));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute,U(36)));Controls.Add(shell);
        scroll.Margin=Padding.Empty;shell.Controls.Add(scroll,0,0);scroll.Controls.Add(grid);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var head=Row(2,1);var title=LabelFor("AI 回复助手");title.Font=new Font(Font.FontFamily,12,FontStyle.Bold);
        settings=ButtonFor("AI 设置",Edit);head.Controls.Add(title,0,0);head.Controls.Add(settings,1,0);Add(head,39);
        var modesRow=Row(1,1,1,1);int num=0;
        foreach(string name in new[]{"小红书","B站","抖音","X"}){
            string platform=name;var button=ButtonFor(name,delegate{SetMode(platform);});buttons.Add(name,button);modesRow.Controls.Add(button,num++,0);
        }
        Add(modesRow,37);
        var inputHead=Row(2,1,2);inputHead.Controls.Add(LabelFor("粉丝原文"),0,0);
        clearFan=ClearButton(fan,"清空粉丝原文");inputHead.Controls.Add(clearFan,1,0);
        channel.Items.AddRange(new[]{"公开评论","私信"});channel.SelectedIndex=0;inputHead.Controls.Add(channel,2,0);
        Add(inputHead,32);Add(fan,64);
        contextToggle=ButtonFor("添加背景或语言要求",delegate{ShowContext(!contextOpen);});
        contextToggle.TextAlign=ContentAlignment.MiddleLeft;contextToggle.FlatAppearance.BorderSize=0;
        contextToggle.BackColor=BackColor;contextToggle.ForeColor=DeskUI.Accent;
        var contextHead=Row(4,1);contextHead.Controls.Add(contextToggle,0,0);
        clearContext=ClearButton(context,"清空补充背景");contextHead.Controls.Add(clearContext,1,0);Add(contextHead,30);
        Add(context,48);contextRow=grid.RowStyles[grid.RowCount-1];
        var create=Row(1,1);
        generate=ButtonFor("生成回复",delegate{if(run!=null)run.Cancel();else Generate(ReplyAction.Draft);});
        generate.BackColor=DeskUI.Accent;generate.ForeColor=Color.White;generate.FlatAppearance.MouseOverBackColor=DeskUI.Dark;
        selection=ButtonFor("用网页选文生成",GenerateSelection);create.Controls.Add(generate,0,0);create.Controls.Add(selection,1,0);Add(create,41);
        var resultHead=Row(2,1,2);resultHead.Controls.Add(LabelFor("回复草稿"),0,0);
        clearResult=ClearButton(result,"清空回复草稿");resultHead.Controls.Add(clearResult,1,0);
        undo=ButtonFor("撤回改写",Undo);resultHead.Controls.Add(undo,2,0);Add(resultHead,32);
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.Controls.Add(result,0,grid.RowCount++);
        var actions=Row(1,1);copy=ButtonFor("一键复制",Copy);copy.BackColor=DeskUI.Bolt;
        var refine=Row(1,1);shorten=ButtonFor("短一点",()=>Generate(ReplyAction.Shorten));
        warmer=ButtonFor("更亲切",()=>Generate(ReplyAction.Warmer));
        refine.Controls.Add(shorten,0,0);refine.Controls.Add(warmer,1,0);Add(refine,35);
        fill=ButtonFor("填入当前账号",Fill);actions.Controls.Add(copy,0,0);actions.Controls.Add(fill,1,0);shell.Controls.Add(actions,0,1);
        state.ForeColor=DeskUI.Muted;state.AutoEllipsis=false;shell.Controls.Add(state,0,2);
        scroll.SizeChanged+=delegate{LayoutEditor();};ShowContext(false);
        render.Tick+=delegate{lock(pending){if(pending.Length==0)return;result.AppendText(pending.ToString());pending.Clear();}};
        result.TextChanged+=delegate{if(!painting && run==null && active!=null){active.Result=result.Text;UpdateButtons();}};
        fan.TextChanged+=delegate{UpdateButtons();};
        fan.KeyDown+=(s,e)=>{if(e.Control && e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(run==null)Generate(ReplyAction.Draft);}};
        try{config=api.Load();}catch(Exception ex){state.Text=ex.Message;}
        DisplayDraft();
    }
    static TextBox Box(string name,int max){return new TextBox{AccessibleName=name,MaxLength=max,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,AcceptsReturn=true};}
    Button ClearButton(TextBox field,string accessibleName){
        var button=ButtonFor("清空",delegate{
            field.Focus();field.SelectAll();
            // EM_REPLACESEL with undo enabled keeps Ctrl+Z available in the native edit control.
            ReplaceSelection(field.Handle,0x00C2,new IntPtr(1),"");
        });
        button.AccessibleName=accessibleName;button.FlatAppearance.BorderSize=0;
        button.BackColor=BackColor;button.ForeColor=DeskUI.Muted;
        field.TextChanged+=delegate{UpdateButtons();};
        return button;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr ReplaceSelection(IntPtr handle,int message,IntPtr undo,string text);
    static Label LabelFor(string text){return new Label{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};}
    static TableLayoutPanel Row(params int[] weights){
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=weights.Length,RowCount=1,Margin=Padding.Empty};
        foreach(int weight in weights)panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,weight));return panel;
    }
    Button ButtonFor(string title,Action action){
        var b=DeskUI.Button(title,(s,e)=>action());b.Font=Font;b.Dock=DockStyle.Fill;b.Margin=new Padding(1,2,1,2);
        b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=DeskUI.Line;return b;
    }
    void Add(Control widget,int h){grid.RowStyles.Add(new RowStyle(SizeType.Absolute,U(h)));grid.Controls.Add(widget,0,grid.RowCount++);}
    void LayoutEditor(){
        grid.Height=Math.Max(U(414+(contextOpen?48:0)),scroll.ClientSize.Height);
    }
    void ShowContext(bool open){
        contextOpen=open;context.Visible=open;contextRow.Height=open?U(48):0;
        clearContext.Visible=open;
        contextToggle.Text=open?"收起补充背景":String.IsNullOrWhiteSpace(context.Text)?"添加背景或语言要求":"查看已填背景";
        LayoutEditor();
    }
    void Remember(){if(active==null)return;active.Fan=fan.Text;active.Context=context.Text;active.DirectMessage=channel.SelectedIndex==1;if(run==null)active.Result=result.Text;}
    internal void SetAccount(string name,string platform){
        name=name??"";if(account==name)return;Remember();CancelOld();account=name;
        if(!modes.TryGetValue(account,out mode))mode=AssistantApi.Defaults.ContainsKey(platform??"")?platform:"抖音";
        DisplayDraft();
    }
    void SetMode(string name){
        if(name==mode)return;Remember();var previous=active;CancelOld();mode=name;modes[account]=mode;
        if(!drafts.ContainsKey(Tuple.Create(account,mode)))drafts[Tuple.Create(account,mode)]=new Draft{Fan=previous.Fan,Context=previous.Context,DirectMessage=previous.DirectMessage};
        DisplayDraft();
    }
    void DisplayDraft(){
        var id=Tuple.Create(account,mode);if(!drafts.TryGetValue(id,out active)){active=new Draft();drafts[id]=active;}
        painting=true;try{fan.Text=active.Fan;context.Text=active.Context;channel.SelectedIndex=active.DirectMessage?1:0;result.Text=active.Result;ShowContext(!String.IsNullOrWhiteSpace(active.Context));}finally{painting=false;}
        foreach(var item in buttons){bool chosen=item.Key==mode;item.Value.BackColor=chosen?DeskUI.Dark:Color.White;item.Value.ForeColor=chosen?Color.White:DeskUI.Ink;}
        if(config!=null)state.Text=config.Provider+" · "+config.Connections[config.Provider].Model;
        UpdateButtons();
    }
    void UpdateButtons(){
        if(shorten==null||copy==null||fill==null)return;
        bool busy=run!=null,has=!String.IsNullOrWhiteSpace(result.Text);
        bool available=!busy&&!reading;
        clearFan.Enabled=available&&fan.TextLength>0;
        clearContext.Visible=contextOpen;clearContext.Enabled=available&&context.TextLength>0;
        clearResult.Enabled=available&&result.TextLength>0;
        generate.Enabled=busy||(available&&config!=null&&!String.IsNullOrWhiteSpace(fan.Text));
        generate.Text=busy?"停止生成":has?"重新生成":"生成回复";
        selection.Enabled=available&&config!=null&&account!="";
        shorten.Enabled=warmer.Enabled=available&&has&&config!=null;
        undo.Enabled=available&&active!=null&&active.Previous!=null;
        settings.Enabled=available;fan.ReadOnly=context.ReadOnly=result.ReadOnly=!available;channel.Enabled=available;
        copy.Enabled=available&&has;fill.Enabled=copy.Enabled&&account!="";
    }
    void Edit(){
        try{using(var dlg=new ReplySettingsDialog(api,mode))if(dlg.ShowDialog(this)==DialogResult.OK){config=api.Load();state.Text="已保存 · "+config.Provider;UpdateButtons();}}
        catch(Exception ex){state.Text=ex.Message;}
    }
    void CancelOld(){
        revision++;reading=false;
        if(run!=null){var previous=run;run=null;previous.Cancel();}
        render.Stop();lock(pending)pending.Clear();
    }
    async void GenerateSelection(){
        if(reading||run!=null||config==null)return;
        int version=revision;reading=true;UpdateButtons();
        string text;
        try{text=await readSelection(account);}
        catch(Exception ex){if(!IsDisposed&&version==revision)state.Text=ex.Message;return;}
        finally{if(!IsDisposed&&version==revision){reading=false;UpdateButtons();}}
        if(IsDisposed||version!=revision)return;
        if(String.IsNullOrWhiteSpace(text)){state.Text="请先在账号网页选中原文，或粘贴到原文框。";return;}
        if(text.Length>fan.MaxLength){state.Text="选文过长，请缩短到 "+fan.MaxLength+" 字以内。";return;}
        Generate(ReplyAction.Draft,text);
    }
    void Undo(){
        if(active==null||active.Previous==null||run!=null)return;
        string before=active.Previous;active.Previous=null;result.Text=before;UpdateButtons();state.Text="已恢复上一个草稿。";
    }
    async void Generate(ReplyAction action,string selectedText=null){
        if(run!=null||reading||config==null)return;
        string original=selectedText??fan.Text;
        if(action==ReplyAction.Draft?String.IsNullOrWhiteSpace(original):String.IsNullOrWhiteSpace(result.Text))return;
        Remember();var target=active;
        string before=target.Result;
        var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));run=source;
        result.Clear();render.Start();state.Text=selectedText==null?"正在生成 · "+mode:"正在根据网页选文生成…";UpdateButtons();
        try{
            string answer=await api.Reply(config,mode,target.DirectMessage,original,target.Context,action,before,chunk=>{
                lock(pending){if(!source.IsCancellationRequested)pending.Append(chunk);}
            },source.Token);
            if(run!=source || IsDisposed)return;
            source.Token.ThrowIfCancellationRequested();
            target.Previous=original==target.Fan&&!String.IsNullOrEmpty(before)?before:null;
            target.Fan=original;fan.Text=original;target.Result=answer;state.Text="草稿已就绪，可编辑、复制或填入。";
        }catch(Exception ex){
            if(run!=source || IsDisposed)return;
            state.Text=source.IsCancellationRequested?"生成已停止或超时。":ex.Message;
        }finally{
            if(run==source && !IsDisposed){run=null;render.Stop();lock(pending)pending.Clear();result.Text=target.Result;UpdateButtons();}
            source.Dispose();
        }
    }
    void Copy(){
        try{Clipboard.SetDataObject(result.Text,true,3,60);state.Text="已复制";}catch(System.Runtime.InteropServices.ExternalException){state.Text="剪贴板正忙，请再点一次。";}
    }
    async void Fill(){
        var target=account;try{await insert(result.Text);if(!IsDisposed && account==target)state.Text="已填入「"+target+"」，请检查后发送。";}
        catch(Exception ex){if(!IsDisposed)state.Text=ex.Message;}
    }
    protected override void Dispose(bool disposing){if(disposing){CancelOld();render.Dispose();}base.Dispose(disposing);}
}
