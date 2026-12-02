using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AssistantPanel : UserControl {
    sealed class Conversation {
        internal readonly List<AssistantApi.Message> Messages=new List<AssistantApi.Message>();
        internal readonly StringBuilder Transcript=new StringBuilder();
        internal string Draft="";
    }
    readonly AssistantApi api;
    readonly ComboBox services=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill,AccessibleName="AI 服务"};
    readonly RichTextBox transcript=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle,AccessibleName="对话记录"};
    readonly TextBox draft=new TextBox{Dock=DockStyle.Fill,Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,AccessibleName="消息"};
    readonly Label state=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,ForeColor=DeskUI.Muted};
    readonly Button settings=new Button{Text="API 设置",Dock=DockStyle.Fill},send=new Button{Text="发送",Dock=DockStyle.Fill};
    readonly Dictionary<string,Conversation> chats=new Dictionary<string,Conversation>{{"OpenAI",new Conversation()},{"DeepSeek",new Conversation()}};
    readonly System.Windows.Forms.Timer paint=new System.Windows.Forms.Timer{Interval=60};
    readonly StringBuilder pending=new StringBuilder();
    CancellationTokenSource run;
    bool configured;
    string provider;
    int U(int logical){return (int)Math.Ceiling(logical*Font.Height/17.0);}
    internal AssistantPanel(string directory){
        api=new AssistantApi(directory);
        Dock=DockStyle.Fill;BackColor=Color.FromArgb(250,251,254);
        Font=new Font("Microsoft YaHei UI",9);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=6,Padding=Padding.Empty,Margin=Padding.Empty};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,U(86)));
        foreach(var height in new[]{36,28,0,25,76,37})grid.RowStyles.Add(height==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,U(height)));
        grid.Controls.Add(services,0,0);grid.Controls.Add(settings,1,0);
        grid.Controls.Add(state,0,1);grid.SetColumnSpan(state,2);
        grid.Controls.Add(transcript,0,2);grid.SetColumnSpan(transcript,2);
        var label=new Label{Text="消息",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
        grid.Controls.Add(label,0,3);grid.SetColumnSpan(label,2);
        grid.Controls.Add(draft,0,4);grid.SetColumnSpan(draft,2);
        var shortcut=new Label{Text="Ctrl + Enter 发送",Dock=DockStyle.Fill,ForeColor=DeskUI.Muted,TextAlign=ContentAlignment.MiddleLeft};
        grid.Controls.Add(shortcut,0,5);grid.Controls.Add(send,1,5);
        send.FlatStyle=FlatStyle.Flat;send.FlatAppearance.BorderSize=0;send.BackColor=DeskUI.Accent;send.ForeColor=Color.White;
        Controls.Add(grid);
        services.Items.AddRange(new object[]{"OpenAI","DeepSeek"});
        services.SelectedIndexChanged+=delegate{
            if(provider!=null)chats[provider].Draft=draft.Text;
            provider=services.Text;draft.Text=chats[provider].Draft;
            transcript.Text=chats[provider].Transcript.ToString();transcript.Select(transcript.TextLength,0);transcript.ScrollToCaret();ShowReady();
        };
        settings.Click+=delegate{EditSettings();};
        send.Click+=async delegate{if(run==null)await SendAsync();else run.Cancel();};
        draft.KeyDown+=async (s,e)=>{if(e.Control&&e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(run==null)await SendAsync();}};
        draft.TextChanged+=delegate{UpdateSend();};
        paint.Tick+=delegate{Flush();};services.SelectedIndex=0;
    }
    void UpdateSend(){send.Enabled=run!=null || (configured&&!String.IsNullOrWhiteSpace(draft.Text));}
    void ShowReady(){
        try{
            var cfg=api.Settings(provider);configured=!String.IsNullOrWhiteSpace(AssistantApi.EffectiveKey(provider,cfg));
            state.Text=configured?cfg.Model:"待配置 · 请打开 API 设置";state.AccessibleName=state.Text;
        }catch(Exception){configured=false;state.Text="本机配置读取失败，请重新设置。";}
        UpdateSend();
    }
    void Append(string text){
        chats[provider].Transcript.Append(text);transcript.AppendText(text);
        transcript.SelectionStart=transcript.TextLength;transcript.ScrollToCaret();
    }
    void Flush(){
        string value;
        lock(pending){if(pending.Length==0)return;value=pending.ToString();pending.Clear();}
        Append(value);
    }
    async Task SendAsync(){
        string question=draft.Text.Trim();if(run!=null||!configured||question.Length==0)return;
        var conv=chats[provider];
        var user=new AssistantApi.Message{role="user",content=question};
        var messages=new List<AssistantApi.Message>(conv.Messages){user};
        using(var cancel=new CancellationTokenSource())
        using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2)))
        using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,timeout.Token)){
            run=cancel;services.Enabled=settings.Enabled=false;send.Text="停止";draft.Clear();UpdateSend();
            Append((transcript.TextLength==0?"":"\r\n\r\n")+"我\r\n"+question+"\r\n\r\n"+provider+"\r\n");
            state.Text="正在回复…";paint.Start();
            try{
                string answer=await api.Reply(provider,messages,delta=>{lock(pending)pending.Append(delta);},linked.Token);
                if(IsDisposed||Disposing)return;
                Flush();conv.Messages.Add(user);conv.Messages.Add(new AssistantApi.Message{role="assistant",content=answer});state.Text="回复完成";
            }catch(Exception ex){
                if(IsDisposed||Disposing)return;Flush();
                string message=cancel.IsCancellationRequested?"已停止":timeout.IsCancellationRequested?"请求超时":ex is HttpRequestException?"无法连接服务，请检查网络或代理":ex.Message;
                state.Text=message;Append("\r\n〔"+message+"〕");
                if(draft.TextLength==0)draft.Text=question;
            }finally{
                run=null;
                if(!IsDisposed&&!Disposing){paint.Stop();services.Enabled=settings.Enabled=true;send.Text="发送";UpdateSend();}
            }
        }
    }
    void EditSettings(){
        AssistantSettings old;
        try{old=api.Settings(provider);}catch{old=new AssistantSettings{Model=AssistantApi.DefaultModel(provider),Key=""};}
        using(var form=new Form{Text=provider+" API 设置",Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,ClientSize=new Size(U(365),U(250))}){
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(U(12))};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var key=new TextBox{Dock=DockStyle.Fill,UseSystemPasswordChar=true,AccessibleName="API Key",MaxLength=4096};
            var model=new TextBox{Dock=DockStyle.Fill,Text=old.Model,AccessibleName="模型"};
            var forget=new CheckBox{Text="移除已保存的密钥",AutoSize=true,Enabled=!String.IsNullOrEmpty(old.Key)};
            var note=new Label{AutoSize=true,Text=String.IsNullOrEmpty(old.Key)?"密钥使用当前 Windows 用户加密保存。":"已保存密钥，留空可继续使用。"};
            var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            var save=new Button{Text="保存",AutoSize=true};var cancel=new Button{Text="取消",AutoSize=true,DialogResult=DialogResult.Cancel};
            foreach(var c in new Control[]{new Label{Text="API Key",AutoSize=true},key,note,new Label{Text="模型",AutoSize=true},model,forget,buttons})layout.Controls.Add(c);
            buttons.Controls.Add(save);buttons.Controls.Add(cancel);form.Controls.Add(layout);
            forget.CheckedChanged+=delegate{key.Enabled=!forget.Checked;};
            save.Click+=delegate{
                try{api.Save(provider,model.Text,forget.Checked?"":key.Text.Length>0?key.Text:old.Key??"");form.DialogResult=DialogResult.OK;}
                catch(Exception ex){MessageBox.Show(form,ex.Message,"API 设置");}
            };
            form.AcceptButton=save;form.CancelButton=cancel;
            if(form.ShowDialog(FindForm())==DialogResult.OK)ShowReady();
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){if(run!=null)run.Cancel();paint.Dispose();}
        base.Dispose(disposing);
    }
}
