using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class TrendEdition {
    public string Source,Board;
    public DateTime Retrieved;
    public List<string> Titles=new List<string>();
    public string Error;
}

internal static class PublicTrends {
    static readonly HttpClient Client=new HttpClient(new HttpClientHandler {
        UseCookies=false,AllowAutoRedirect=false,
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=2*1024*1024};
    const string Baidu="https://top.baidu.com/api/board?platform=wise&tab=realtime";
    const string Bili="https://api.bilibili.com/x/web-interface/popular?pn=1&ps=10";
    sealed class Envelope {public int code {get;set;} public Payload data {get;set;}}
    sealed class Payload {public Item[] cards {get;set;} public Item[] list {get;set;}}
    sealed class Item {
        public string title {get;set;} public string word {get;set;}
        public Item[] content {get;set;}
    }
    static IEnumerable<string> BaiduEntries(IEnumerable<Item> cards) {
        foreach(var card in cards??new Item[0]){
            if(card==null)continue;
            if(card.content!=null&&card.content.Length>0){
                foreach(var title in BaiduEntries(card.content))yield return title;
            }else if(!String.IsNullOrWhiteSpace(card.word))yield return card.word;
        }
    }
    internal static List<string> Parse(string json,bool baidu){
        var envelope=new JavaScriptSerializer().Deserialize<Envelope>(json);
        if(envelope==null||envelope.data==null||envelope.code!=0)throw new InvalidDataException();
        var names=baidu?BaiduEntries(envelope.data.cards):(envelope.data.list??new Item[0]).Where(i=>i!=null).Select(i=>i.title);
        var entries=names.Where(s=>!String.IsNullOrWhiteSpace(s)&&s.Length<=240).Distinct().Take(10).ToList();
        if(entries.Count==0)throw new InvalidDataException();
        return entries;
    }
    internal static async Task<TrendEdition> Fetch(bool baidu,CancellationToken token){
        var edition=new TrendEdition{Source=baidu?"百度热搜":"B站综合热门",Board=baidu?"https://top.baidu.com/board?tab=realtime":"https://www.bilibili.com/v/popular/all"};
        try{
            using(var request=new HttpRequestMessage(HttpMethod.Get,baidu?Baidu:Bili)){
                request.Headers.UserAgent.ParseAdd("LeinuoMediaWorkbench/1.0");
                using(var response=await Client.SendAsync(request,token).ConfigureAwait(false)){
                    response.EnsureSuccessStatusCode();
                    edition.Titles=Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false),baidu);
                    edition.Retrieved=DateTime.Now;
                }
            }
        }catch(Exception ex) when(ex is HttpRequestException||ex is IOException||ex is OperationCanceledException||ex is ArgumentException||ex is InvalidOperationException||ex is FormatException){
            token.ThrowIfCancellationRequested();edition.Error="暂时无法获取，可打开官方榜单";
        }
        return edition;
    }
}
