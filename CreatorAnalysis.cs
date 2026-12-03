using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class CreatorSample {
    public string Title {get;set;}
    public long? Views {get;set;}
    public long? Interactions {get;set;}
}

internal sealed class CreatorDataset {
    public string Lane {get;set;} = "";
    public List<CreatorSample> Works {get;set;} = new List<CreatorSample>();
    public DateTime SavedUtc {get;set;}
}

internal static class CreatorAnalysis {
    static readonly Dictionary<string,string[]> Topics = new Dictionary<string,string[]> {
        {"科技数码",new[]{"数码","手机","电脑","芯片","编程","软件","人工智能","大模型","显卡","耳机"}},
        {"游戏",new[]{"游戏","王者","原神","电竞","通关","上分","主机","英雄联盟"}},
        {"美食",new[]{"美食","食谱","做饭","烘焙","探店","厨房","早餐","咖啡"}},
        {"美妆穿搭",new[]{"美妆","化妆","穿搭","护肤","口红","显瘦","防晒"}},
        {"旅行户外",new[]{"旅行","旅游","徒步","露营","自驾","酒店","景点"}},
        {"运动健身",new[]{"健身","减脂","跑步","增肌","训练","游泳","马拉松"}},
        {"知识教育",new[]{"网课","学习","英语","考试","考研","数学","教学","读书"}},
        {"影视娱乐",new[]{"电影","影评","综艺","动漫","电视剧","番剧","剧评"}},
        {"居家生活",new[]{"收纳","装修","家居","育儿","亲子","租房","养猫"}}
    };
    internal static string FileFor(string directory,string account) {
        using(var hash=SHA256.Create()){
            var id=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(account))).Replace("-","");
            return Path.Combine(directory,"作品分析",id+".json");
        }
    }
    internal static CreatorDataset Load(string path) {
        if(!File.Exists(path))return new CreatorDataset();
        var data=new JavaScriptSerializer().Deserialize<CreatorDataset>(File.ReadAllText(path,Encoding.UTF8));
        if(data==null||data.Works==null||data.Works.Count>100||data.Works.Any(w=>w==null||String.IsNullOrWhiteSpace(w.Title)||w.Views<0||w.Interactions<0))
            throw new InvalidDataException("作品文件格式无效。");
        return data;
    }
    internal static void Save(string path,CreatorDataset data) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(data),new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static string FormatRows(IEnumerable<CreatorSample> rows) {
        return String.Join(Environment.NewLine,rows.Select(x=>x.Title+"\t"+x.Views+"\t"+x.Interactions));
    }
    static long? Count(string value,int line) {
        string raw=value.Trim().Replace(",","").Replace("，","");
        if(raw==""||raw=="-"||raw=="—")return null;
        var match=Regex.Match(raw,@"^(\d+(?:\.\d+)?)\s*([万亿kKmM]?)$");
        decimal number;
        if(match.Success&&Decimal.TryParse(match.Groups[1].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out number)){
            string unit=match.Groups[2].Value.ToLowerInvariant();
            decimal factor=unit=="万"?10000:unit=="亿"?100000000:unit=="k"?1000:unit=="m"?1000000:1;
            if(number<=1000000000000000m/factor&&Decimal.Truncate(number*factor)==number*factor)return (long)(number*factor);
        }
        throw new FormatException("第 "+line+" 行的数量无效。可填整数、1.2万，未知时留空。");
    }
    internal static List<CreatorSample> ParseRows(string text) {
        var rows=new List<CreatorSample>();var titles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int line=0;
        foreach(var raw in (text??"").Replace("\r","").Split('\n')){
            line++;if(String.IsNullOrWhiteSpace(raw))continue;
            var parts=raw.Contains("\t")?raw.Split('\t'):raw.Split('|');
            string title=parts[0].Trim();
            if(parts.Length>3||title.Length==0||title.Length>240)throw new FormatException("第 "+line+" 行请填写作品标题，最多三列。");
            if(!titles.Add(title))throw new FormatException("第 "+line+" 行标题重复，请合并同一作品或补充区分信息。");
            rows.Add(new CreatorSample{Title=title,Views=parts.Length>1?Count(parts[1],line):null,Interactions=parts.Length>2?Count(parts[2],line):null});
            if(rows.Count>100)throw new FormatException("每个账号最多使用 100 条样本。");
        }
        return rows;
    }
    static bool Matches(string title,string keyword){return title.IndexOf(keyword,StringComparison.OrdinalIgnoreCase)>=0;}
    static int TopicScore(CreatorDataset data,string[] words){return data.Works.Count(work=>words.Any(word=>Matches(work.Title,word)));}
    internal static string Lane(CreatorDataset data,out string evidence) {
        if(!String.IsNullOrWhiteSpace(data.Lane)){evidence="由你指定";return data.Lane;}
        var scores=Topics.Select(t=>new {Name=t.Key,Count=TopicScore(data,t.Value)}).OrderByDescending(t=>t.Count).ToList();
        if(scores[0].Count<2||scores[0].Count==scores[1].Count){evidence="可在「编辑样本」指定赛道";return "待确认";}
        evidence=scores[0].Count+" / "+data.Works.Count+" 条标题含相关关键词";
        return scores[0].Name;
    }
    static long Quantile(long[] sorted,decimal fraction) {
        decimal position=(sorted.Length-1)*fraction;
        int left=(int)position,right=(int)Math.Ceiling(position);
        return (long)Math.Round(sorted[left]+(sorted[right]-sorted[left])*(position-left));
    }
    internal static string Report(CreatorDataset data,IEnumerable<string> hotTitles) {
        var sb=new StringBuilder();
        string evidence;string lane=Lane(data,out evidence);
        sb.AppendLine("内容赛道").AppendLine(lane+" · "+evidence).AppendLine();
        var measured=data.Works.Where(x=>x.Views.HasValue).OrderByDescending(x=>x.Views.Value).ToList();
        var views=measured.Select(x=>x.Views.Value).OrderBy(x=>x).ToArray();
        sb.AppendLine("下一篇播放 / 阅读参考");
        if(views.Length<5)sb.AppendLine("已有 "+views.Length+" 条有效数据，再补 "+(5-views.Length)+" 条可估算区间。");
        else sb.AppendLine(Quantile(views,.25m).ToString("N0")+" – "+Quantile(views,.75m).ToString("N0"))
            .AppendLine("中位数 "+Quantile(views,.5m).ToString("N0")+" · "+views.Length+" 条作品的中间 50%。仅供同赛道、相同发布时长参考。");
        sb.AppendLine().AppendLine("下一篇怎么试");
        if(measured.Count>0){
            var best=measured[0];
            sb.AppendLine("以《"+best.Title+"》做对照（"+best.Views.Value.ToString("N0")+" 次）。下一篇保留主题，只换一个开头，在相同发布时长比较。");
        }else sb.AppendLine("先录入近期作品的标题和同一时间点的播放或阅读量。");
        var paired=data.Works.Where(x=>x.Views.GetValueOrDefault()>0&&x.Interactions.HasValue).ToList();
        if(paired.Count>0){
            decimal engagement=paired.Sum(w=>(decimal)w.Interactions.Value)/paired.Sum(w=>(decimal)w.Views.Value);
            sb.AppendLine("样本互动 / 播放为 "+engagement.ToString("P1")+"（"+paired.Count+" 条有两项数据）。下次沿用相同的互动统计口径。");
        }
        string[] keywords;if(!Topics.TryGetValue(lane,out keywords))keywords=new[]{lane};
        string hot=hotTitles.FirstOrDefault(title=>keywords.Any(k=>Matches(title,k)));
        if(hot!=null)sb.AppendLine("可测试的热点切口：「"+hot+"」。用本账号擅长的问题切入，次日对照播放与互动。");
        return sb.ToString().TrimEnd();
    }
}
