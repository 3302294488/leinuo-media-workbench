using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: AssemblyTitle("雷诺自媒体工作台")]
[assembly: AssemblyProduct("雷诺自媒体工作台")]
[assembly: AssemblyDescription("本地多账号创作工作台")]

internal static class DeskUI {
    internal const string Name = "雷诺自媒体工作台";
    internal static readonly Color Ink = Color.FromArgb(26,35,54), Muted = Color.FromArgb(82,97,120),
        Paper = Color.FromArgb(236,240,246), White = Color.White, Accent = Color.FromArgb(57,70,161),
        Dark = Color.FromArgb(29,37,56), Line = Color.FromArgb(208,216,229),
        Navy = Color.FromArgb(21,28,49), Bolt = Color.FromArgb(255,211,77), Tint = Color.FromArgb(230,235,252);
    internal static Icon LoadIcon() {
        using(var stream=typeof(DeskUI).Assembly.GetManifestResourceStream("Brand.ico"))
        using(var source=new Icon(stream)) return (Icon)source.Clone();
    }
    internal static Bitmap LoadMark() {
        using(var stream=typeof(DeskUI).Assembly.GetManifestResourceStream("Brand.png"))
        using(var image=new Bitmap(stream)) return new Bitmap(image);
    }
    internal static Font FontPx(float px, bool bold=false) {
        return new Font("Microsoft YaHei UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }
    internal static Button Button(string title, EventHandler handle, bool dark=false) {
        var b=new SurfaceButton {Text=title, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand, TabStop=true, UseVisualStyleBackColor=false,
            BackColor=dark ? Dark : White, ForeColor=dark? Color.White:Ink, Font=FontPx(13), Margin=Padding.Empty};
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=dark?Color.FromArgb(55,66,95):Tint;
        b.Click+=handle;
        return b;
    }
    internal static GraphicsPath Round(Rectangle r, int radius) {
        var p=new GraphicsPath(); int d=Math.Max(2,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        p.AddArc(r.Left,r.Top,d,d,180,90); p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.Left,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
    }
    internal static void RoundControl(Control c,int radius) {
        if(c.Width<2 || c.Height<2)return;
        var old=c.Region;
        using(var p=Round(new Rectangle(0,0,c.Width,c.Height),radius)) c.Region=new Region(p);
        if(old!=null)old.Dispose();
    }
}

// Keep native button focus, accessibility and keyboard actions while painting the surface at the actual control DPI.
internal sealed class SurfaceButton : Button {
    bool hovered,pressed;
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovered=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovered=pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=e.Button==MouseButtons.Left;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        if(Width<3||Height<3)return;
        var bg=Parent==null?SystemColors.Control:Parent.BackColor;
        e.Graphics.Clear(bg);
        float dpi=e.Graphics.DpiX/96f;
        var color=BackColor;
        if(Enabled && hovered && !FlatAppearance.MouseOverBackColor.IsEmpty)color=FlatAppearance.MouseOverBackColor;
        if(Enabled && pressed)color=ControlPaint.Dark(color,0.08f);
        var bounds=new Rectangle(0,0,Width-1,Height-1);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=DeskUI.Round(bounds,Math.Max(3,(int)(7*dpi)))){
            using(var brush=new SolidBrush(color))e.Graphics.FillPath(brush,path);
            if(FlatAppearance.BorderSize>0)using(var pen=new Pen(FlatAppearance.BorderColor.IsEmpty?DeskUI.Line:FlatAppearance.BorderColor,Math.Max(1,dpi)))e.Graphics.DrawPath(pen,path);
        }
        var area=Rectangle.FromLTRB(Padding.Left+2,Padding.Top,Width-Padding.Right-2,Height-Padding.Bottom);
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        flags|=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
        flags|=Text.Contains("\n")?TextFormatFlags.WordBreak:TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics,Text,Font,area,Enabled?ForeColor:Color.FromArgb(126,136,151),flags);
        if(Focused&&ShowFocusCues){area.Inflate(-2,-2);ControlPaint.DrawFocusRectangle(e.Graphics,area,ForeColor,color);}
    }
}

internal static class Accounts {
    internal static string Base=Directory.GetParent(Application.StartupPath).FullName;
    internal static string ProgramDir=Path.Combine(Base,"程序"), Data=Path.Combine(Base,"手机账号"), Store=Path.Combine(Base,"工作台数据");
    internal static readonly string[] Platforms={"抖音","小红书","X","B站"};
    static readonly string[][] Routes={
        new[]{"https://creator.douyin.com/","https://creator.douyin.com/creator-micro/interactive/comment","https://creator.douyin.com/creator-micro/data/stats/overview"},
        new[]{"https://www.xiaohongshu.com/notification","https://www.xiaohongshu.com/notification","https://creator.xiaohongshu.com/"},
        new[]{"https://x.com/home","https://x.com/i/chat","https://x.com/i/account_analytics"},
        new[]{"https://m.bilibili.com/","https://message.bilibili.com/","https://member.bilibili.com/platform/home"}
    };
    internal sealed class Entry {
        public string Name {get;set;} public string Site {get;set;} public string Folder {get;set;}
        public string Home {get;set;} public bool Muted {get;set;} public bool Notify {get;set;}
    }
    static List<Entry> entries=new List<Entry>();
    static string Registry {get{return Path.Combine(Store,"多账号.json");}}
    internal static List<string> Names {get{return entries.Select(a=>a.Name).ToList();}}
    internal static Entry Get(string name){return entries.First(a=>a.Name==name);}
    internal static string Platform(string name){return Get(name).Site;}
    internal static string Url(string account,string view){
        var a=Get(account);
        if(a.Site=="自定义")return a.Home;
        if(a.Site=="抖音"&&view=="Chat")return "https://creator.douyin.com/creator-micro/data/following/chat";
        return Routes[Array.IndexOf(Platforms,a.Site)][view=="Data"?2:view=="Inbox"?1:0];
    }
    internal static string Profile(string name){
        var folder=Get(name).Folder;
        if(!Regex.IsMatch(folder,@"^(?:[a-f0-9]{32}|(?:抖音|小红书|X|B站)-[\p{L}\d_-]{1,48})$"))throw new IOException("无效的账号目录");
        return Path.Combine(Data,folder);
    }
    internal static void Load(){
        Directory.CreateDirectory(Data); Directory.CreateDirectory(Store);
        if(File.Exists(Registry)){
            entries=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<Entry>>(File.ReadAllText(Registry));
            foreach(var a in entries)Profile(a.Name);
            return;
        }
        var list=Path.Combine(ProgramDir,"账号清单.txt");
        var lines=File.Exists(list)?File.ReadAllLines(list,Encoding.UTF8):Platforms.Select(p=>p+"-1号").ToArray();
        foreach(var raw in lines){
            var s=raw.Trim(); if(s.Length==0||s.StartsWith("#"))continue;
            if(!Regex.IsMatch(s,@"^(抖音|小红书|X|B站)-[\p{L}\d_-]{1,48}$")||Names.Contains(s))throw new IOException("账号清单中的名称无效或重复："+s);
            entries.Add(new Entry{Name=s,Site=s.Split('-')[0],Folder=s,Notify=true});
        }
        Save(entries);
    }
    static void Save(List<Entry> next){
        string tmp=Registry+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(next),new UTF8Encoding(false));
            if(File.Exists(Registry))File.Replace(tmp,Registry,null);else File.Move(tmp,Registry);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        entries=next;
    }
    internal static void Add(string platform,string name,string url){
        name=name.Trim();Uri address;
        if(name.Length==0||name.Length>80||name.Any(char.IsControl)||Names.Contains(name))throw new ArgumentException("请输入不重复的账号名称，最多 80 个字符。");
        if(platform=="自定义"){
            if(!Uri.TryCreate(url,UriKind.Absolute,out address)||address.Scheme!="https"||address.UserInfo!="")throw new ArgumentException("请输入完整的 HTTPS 网址。");
            url=address.AbsoluteUri;
        }else if(!Platforms.Contains(platform))throw new ArgumentException("请选择平台。");
        var a=new Entry{Name=name,Site=platform,Home=url,Folder=Guid.NewGuid().ToString("N")};
        string folder=Path.Combine(Data,a.Folder);Directory.CreateDirectory(folder);
        try{Save(entries.Concat(new[]{a}).ToList());}catch{if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);throw;}
    }
    internal static void Remove(string name){Save(entries.Where(a=>a.Name!=name).ToList());}
    internal static void Toggle(string name,bool mute){
        var a=Get(name);if(mute)a.Muted=!a.Muted;else a.Notify=!a.Notify;
        try{Save(entries);}catch{if(mute)a.Muted=!a.Muted;else a.Notify=!a.Notify;throw;}
    }
}
