using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AssistantPanel : UserControl {
    sealed class Draft {internal string Fan="",Context="",Result="";}
    readonly Dictionary<Tuple<string,string>,Draft> drafts=new Dictionary<Tuple<string,string>,Draft>();
    readonly Dictionary<string,string> modes=new Dictionary<string,string>();
    readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>();
    readonly TextBox fan=Box("粉丝评论或私信",12000),context=Box("补充背景或语言要求",12000),result=Box("回复草稿",32000);
    readonly Label state=LabelFor("");
    readonly TableLayoutPanel grid=new TableLayoutPanel{ColumnCount=1,Margin=Padding.Empty};
    readonly Panel scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
    readonly Button settings,generate,copy,fill,regenerate;
    readonly AssistantApi api;
    readonly Func<string,Task> insert;
    readonly System.Windows.Forms.Timer render=new System.Windows.Forms.Timer{Interval=100};
    readonly StringBuilder pending=new StringBuilder();
    ReplyPreferences config;
    CancellationTokenSource run;
    string account="",mode="抖音";
    Draft active;
    bool painting;
    int U(int value){return Math.Max(1,(int)Math.Round(value*Font.Height/17.0));}
    internal AssistantPanel(string path,Func<string,Task> insertText){
        api=new AssistantApi(path);insert=insertText;Dock=DockStyle.Fill;Font=new Font("Microsoft YaHei UI",9);
        BackColor=Color.FromArgb(250,251,254);ForeColor=DeskUI.Ink;
        Controls.Add(scroll);scroll.Controls.Add(grid);grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var head=Row(2,1);var title=LabelFor("AI 回复助手");title.Font=new Font(Font.FontFamily,12,FontStyle.Bold);
        settings=ButtonFor("AI 设置",Edit);head.Controls.Add(title,0,0);head.Controls.Add(settings,1,0);Add(head,39);
        var modesRow=Row(1,1,1,1);int num=0;
        foreach(string name in new[]{"小红书","B站","抖音","X"}){
            string platform=name;var button=ButtonFor(name,delegate{SetMode(platform);});buttons.Add(name,button);modesRow.Controls.Add(button,num++,0);
        }
        Add(modesRow,37);
        Add(LabelFor("粉丝评论或私信"),25);Add(fan,66);
        Add(LabelFor("补充背景或语言要求（可选）"),25);Add(context,48);
        generate=ButtonFor("生成回复",delegate{if(run!=null)run.Cancel();else Generate();});
        generate.BackColor=DeskUI.Accent;generate.ForeColor=Color.White;Add(generate,40);
        var resultHead=Row(2,1);resultHead.Controls.Add(LabelFor("回复草稿"),0,0);
        regenerate=ButtonFor("重新生成",Generate);resultHead.Controls.Add(regenerate,1,0);Add(resultHead,35);
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.Controls.Add(result,0,grid.RowCount++);
        var actions=Row(1,1);copy=ButtonFor("一键复制",Copy);copy.BackColor=DeskUI.Bolt;
        fill=ButtonFor("填入当前账号",Fill);actions.Controls.Add(copy,0,0);actions.Controls.Add(fill,1,0);Add(actions,45);
        state.ForeColor=DeskUI.Muted;state.AutoEllipsis=false;Add(state,40);
        scroll.SizeChanged+=delegate{LayoutEditor();};LayoutEditor();
        render.Tick+=delegate{lock(pending){if(pending.Length==0)return;result.AppendText(pending.ToString());pending.Clear();}};
        result.TextChanged+=delegate{if(!painting && run==null && active!=null){active.Result=result.Text;UpdateButtons();}};
        fan.TextChanged+=delegate{UpdateButtons();};
        fan.KeyDown+=(s,e)=>{if(e.Control && e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(run==null)Generate();}};
        try{config=api.Load();}catch(Exception ex){state.Text=ex.Message;}
        DisplayDraft();
    }
    static TextBox Box(string name,int max){return new TextBox{AccessibleName=name,MaxLength=max,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,AcceptsReturn=true};}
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
        int min=U(485),height=Math.Max(min,scroll.ClientSize.Height);
        int width=scroll.ClientRectangle.Width;
        if(scroll.ClientSize.Height<min && !scroll.VerticalScroll.Visible)width-=SystemInformation.VerticalScrollBarWidth;
        grid.Size=new Size(Math.Max(1,width),height);
    }
    void Remember(){if(active==null)return;active.Fan=fan.Text;active.Context=context.Text;if(run==null)active.Result=result.Text;}
    internal void SetAccount(string name,string platform){
        name=name??"";if(account==name)return;Remember();CancelOld();account=name;
        if(!modes.TryGetValue(account,out mode))mode=AssistantApi.Defaults.ContainsKey(platform??"")?platform:"抖音";
        DisplayDraft();
    }
    void SetMode(string name){
        if(name==mode)return;Remember();var previous=active;CancelOld();mode=name;modes[account]=mode;
        DisplayDraft();fan.Text=previous.Fan;context.Text=previous.Context;
    }
    void DisplayDraft(){
        var id=Tuple.Create(account,mode);if(!drafts.TryGetValue(id,out active)){active=new Draft();drafts[id]=active;}
        painting=true;try{fan.Text=active.Fan;context.Text=active.Context;result.Text=active.Result;}finally{painting=false;}
        foreach(var item in buttons){bool chosen=item.Key==mode;item.Value.BackColor=chosen?DeskUI.Dark:Color.White;item.Value.ForeColor=chosen?Color.White:DeskUI.Ink;}
        if(config!=null)state.Text=config.Provider+" · "+config.Connections[config.Provider].Model;
        UpdateButtons();
    }
    void UpdateButtons(){
        if(regenerate==null||copy==null||fill==null)return;
        bool busy=run!=null,has=!String.IsNullOrWhiteSpace(result.Text);
        generate.Enabled=busy||!String.IsNullOrWhiteSpace(fan.Text);
        generate.Text=busy?"停止生成":"生成回复";regenerate.Enabled=!busy && has && generate.Enabled;
        settings.Enabled=!busy;result.ReadOnly=busy;copy.Enabled=!busy&&has;fill.Enabled=copy.Enabled&&account!="";
    }
    void Edit(){
        try{using(var dlg=new ReplySettingsDialog(api,mode))if(dlg.ShowDialog(this)==DialogResult.OK){config=api.Load();state.Text="已保存 · "+config.Provider;}}
        catch(Exception ex){state.Text=ex.Message;}
    }
    void CancelOld(){
        if(run!=null){var previous=run;run=null;previous.Cancel();}
        render.Stop();lock(pending)pending.Clear();
    }
    async void Generate(){
        if(run!=null || config==null || String.IsNullOrWhiteSpace(fan.Text))return;
        Remember();var target=active;
        var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));run=source;
        result.Clear();render.Start();state.Text="正在生成 · "+mode;UpdateButtons();
        try{
            string answer=await api.Reply(config,mode,target.Fan,target.Context,chunk=>{
                lock(pending){if(!source.IsCancellationRequested)pending.Append(chunk);}
            },source.Token);
            if(run!=source || IsDisposed)return;
            target.Result=answer;state.Text="回复已生成，可编辑后使用。";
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
