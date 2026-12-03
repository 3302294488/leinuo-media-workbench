using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class SampleEditor : Form {
    readonly TextBox lane=new TextBox{MaxLength=60,Dock=DockStyle.Fill,AccessibleName="账号赛道"};
    readonly TextBox rows=new TextBox{Multiline=true,WordWrap=false,AcceptsTab=true,AcceptsReturn=true,MaxLength=40000,
        ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,AccessibleName="作品样本"};
    readonly Label error=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.Maroon};
    internal CreatorDataset Result {get;private set;}
    readonly string file;
    internal SampleEditor(string account,string path,CreatorDataset data,string imported){
        file=path;
        Text="作品样本 · "+account;StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new Size(620,455);MinimumSize=new Size(445,410);BackColor=Color.White;Font=new Font("Microsoft YaHei UI",9);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=7};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(grid);
        foreach(int h in new[]{28,35,32,50,0,32,40})grid.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
        grid.Controls.Add(Caption("内容赛道（留空可按标题推断）"),0,0);lane.Text=data.Lane;grid.Controls.Add(lane,0,1);
        grid.Controls.Add(Caption("作品样本"),0,2);
        grid.Controls.Add(Caption("每行一件作品，用 Tab 或 | 分隔「标题、播放或阅读量、互动数」。未知数量留空，选择发布时长相近的作品。"),0,3);
        rows.Text=CreatorAnalysis.FormatRows(data.Works);grid.Controls.Add(rows,0,4);grid.Controls.Add(error,0,5);
        if(!String.IsNullOrEmpty(imported)){
            try{
                var combined=data.Works.ToList();
                foreach(var work in CreatorAnalysis.ParseRows(imported)){
                    int index=combined.FindIndex(old=>String.Equals(old.Title,work.Title,StringComparison.OrdinalIgnoreCase));
                    if(index>=0){
                        work.Views=work.Views??combined[index].Views;work.Interactions=work.Interactions??combined[index].Interactions;combined[index]=work;
                    }else combined.Add(work);
                }
                rows.Text=CreatorAnalysis.FormatRows(combined);
                error.Text="已合并网页数据，保存前可修正标题和指标。";error.ForeColor=DeskUI.Muted;
            }catch(FormatException){
                rows.AppendText((rows.TextLength>0?Environment.NewLine:"")+imported);
                error.Text="已载入网页选文，请按上方格式整理后保存。";
            }
        }
        var bar=new FlowLayoutPanel{FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill,WrapContents=false};
        var save=DeskUI.Button("保存样本",(s,e)=>Save());save.BackColor=DeskUI.Dark;save.ForeColor=Color.White;save.Size=new Size(98,32);
        var cancel=DeskUI.Button("取消",(s,e)=>DialogResult=DialogResult.Cancel);cancel.Size=new Size(76,32);
        bar.Controls.Add(save);bar.Controls.Add(cancel);grid.Controls.Add(bar,0,6);CancelButton=cancel;
    }
    static Label Caption(string text){return new Label{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};}
    void Save(){
        try{
            Result=new CreatorDataset{Lane=lane.Text.Trim(),Works=CreatorAnalysis.ParseRows(rows.Text),SavedUtc=DateTime.UtcNow};
            CreatorAnalysis.Save(file,Result);DialogResult=DialogResult.OK;
        }
        catch(FormatException ex){error.ForeColor=Color.Maroon;error.Text=ex.Message;rows.Focus();}
        catch(Exception){error.ForeColor=Color.Maroon;error.Text="未能写入本地文件。输入已保留，可重试或复制。";}
    }
}
