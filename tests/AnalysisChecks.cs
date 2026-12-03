using System;
using System.IO;
using System.Linq;

internal static class AnalysisChecks {
    static void Check(bool condition,string name){
        if(!condition)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Invalid(string row){
        try{CreatorAnalysis.ParseRows(row);}catch(FormatException){return;}
        throw new Exception("Invalid sample was accepted");
    }
    public static int Main(){
        try{Run();return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" at "+ex.TargetSite?.Name+": "+ex.Message);return 1;}
    }
    static void Run(){
        var sample=new CreatorDataset{Works=CreatorAnalysis.ParseRows("手机评测|0|0\n电脑拆机|100|2\n手机软件|200|\n显卡|300|4\n耳机\t400\t—\n充电器||")};
        Check(sample.Works[0].Views==0&&!sample.Works[5].Views.HasValue,"zero and unknown stay distinct");
        Check(CreatorAnalysis.ParseRows("样本|1.2万|2k")[0].Views==12000,"abbreviated counts");
        Invalid("同名|100\n同名|200");Invalid("大数|100000000000000000000亿");Invalid("负数|-3");
        Check(CreatorAnalysis.ParseRows(CreatorAnalysis.FormatRows(sample.Works)).Count==6,"editable sample round trip");
        string evidence;
        Check(CreatorAnalysis.Lane(sample,out evidence)=="科技数码","lane supported by titles");
        var report=CreatorAnalysis.Report(sample,new[]{"新款手机发布"});
        Check(report.Contains("100 – 300")&&report.Contains("中位数 200")&&report.Contains("新款手机发布"),"quartile baseline and matching trend");
        Check(CreatorAnalysis.Report(new CreatorDataset(),new string[0]).Contains("再补 5 条"),"small sample has no forecast");
        sample.Lane="木工";Check(CreatorAnalysis.Lane(sample,out evidence)=="木工","user lane overrides guess");
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sample-"+Guid.NewGuid().ToString("N"));
        string file=CreatorAnalysis.FileFor(root,"account-a");
        Check(file!=CreatorAnalysis.FileFor(root,"account-b"),"account data isolation");
        try{CreatorAnalysis.Save(file,sample);sample.Lane="家居";CreatorAnalysis.Save(file,sample);
            Check(CreatorAnalysis.Load(file).Lane=="家居","atomic save and reload");}
        finally{if(File.Exists(file))File.Delete(file);if(Directory.Exists(Path.GetDirectoryName(file)))Directory.Delete(Path.GetDirectoryName(file));if(Directory.Exists(root))Directory.Delete(root);}
        var baidu=PublicTrends.Parse("{\"data\":{\"cards\":[{\"content\":[{\"content\":[{\"word\":\"测试热词\"}]}]}]}}",true);
        Check(baidu.Single()=="测试热词","nested Baidu source");
        Check(PublicTrends.Parse("{\"code\":0,\"data\":{\"list\":[{\"title\":\"作品\"}]}}",false).Single()=="作品","Bilibili source");
        try{PublicTrends.Parse("{\"code\":-1}",false);throw new Exception("Invalid result accepted");}catch(InvalidDataException){}
    }
}
