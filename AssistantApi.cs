using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class AssistantSettings {
    public string Model {get;set;}
    public string Key {get;set;}
    public string BaseUrl {get;set;}
}

internal sealed class ReplyPreferences {
    public string Provider {get;set;}
    public Dictionary<string,AssistantSettings> Connections {get;set;}
    public Dictionary<string,string> Prompts {get;set;}
}

internal enum ReplyAction { Draft, Shorten, Warmer }

internal sealed class AssistantApi {
    internal static readonly string[] Services={"OpenAI","DeepSeek","Ollama","自定义"};
    internal static readonly Dictionary<string,string> Defaults=new Dictionary<string,string>{
        {"小红书","像和熟悉的姐妹或宝子聊天，真诚回应对方的具体感受，给可操作的建议。自然地少量使用 Emoji，只有内容值得留存时才邀请点赞或收藏。"},
        {"B站","像熟悉 B 站社区的 UP 主一样回复。适度玩梗，给真诚、具体的干货，尊重不同水平的观众。合适时自然邀请一键三连。"},
        {"抖音","用一两句短而有网感的口语，直接接住评论，给答案或用一个具体问题引导互动。仅在适合时邀请私信。"},
        {"X","观点鲜明，简练自然。默认沿用对方的语言，英文使用地道口语；对方或背景要求双语时给出简短的中英双语回复。"}
    };
    static readonly HttpClient Client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){Timeout=Timeout.InfiniteTimeSpan};
    static readonly HttpClient LocalClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=Timeout.InfiniteTimeSpan};
    readonly string directory;
    string FileName {get{return Path.Combine(directory,"回复助手.dpapi");}}
    internal AssistantApi(string path){directory=path;}
    internal static AssistantSettings Preset(string name){
        switch(name){
            case "OpenAI":return new AssistantSettings{BaseUrl="https://api.openai.com/v1",Model="gpt-4.1-mini",Key=""};
            case "DeepSeek":return new AssistantSettings{BaseUrl="https://api.deepseek.com",Model="deepseek-flash",Key=""};
            case "Ollama":return new AssistantSettings{BaseUrl="http://localhost:11434/v1",Model="qwen3:8b",Key=""};
            default:return new AssistantSettings{BaseUrl="",Model="",Key=""};
        }
    }
    static T Read<T>(string path){
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{return new JavaScriptSerializer().Deserialize<T>(Encoding.UTF8.GetString(bytes));}
        finally{Array.Clear(bytes,0,bytes.Length);}
    }
    internal ReplyPreferences Load(){
        var cfg=File.Exists(FileName)?Read<ReplyPreferences>(FileName):new ReplyPreferences();
        if(cfg==null)throw new IOException("无法读取回复助手设置。");
        if(!Services.Contains(cfg.Provider))cfg.Provider="DeepSeek";
        if(cfg.Connections==null)cfg.Connections=new Dictionary<string,AssistantSettings>();
        if(cfg.Prompts==null)cfg.Prompts=new Dictionary<string,string>();
        foreach(var name in Services){
            if(cfg.Connections.ContainsKey(name))continue;
            var profile=Preset(name);
            var old=Path.Combine(directory,name+".dpapi");
            if((name=="OpenAI" || name=="DeepSeek") && File.Exists(old)){
                var previous=Read<AssistantSettings>(old);
                if(previous!=null){profile.Key=previous.Key;profile.Model=previous.Model;}
            }
            cfg.Connections[name]=profile;
        }
        foreach(var p in Defaults)if(!cfg.Prompts.ContainsKey(p.Key))cfg.Prompts[p.Key]=p.Value;
        return cfg;
    }
    internal static Uri Endpoint(string value){
        Uri uri;
        if(!Uri.TryCreate((value??"").Trim(),UriKind.Absolute,out uri) ||
           (uri.Scheme!="https" && !(uri.Scheme=="http" && uri.IsLoopback)) ||
           uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="")
            throw new ArgumentException("Base URL 请填 HTTPS 地址，或本机的 HTTP 地址。");
        string path=uri.AbsoluteUri.TrimEnd('/');
        return new Uri(path.EndsWith("/chat/completions",StringComparison.Ordinal)?path:path+"/chat/completions");
    }
    internal static void Validate(AssistantSettings profile){
        Endpoint(profile.BaseUrl);
        if(String.IsNullOrWhiteSpace(profile.Model)||profile.Model.Length>200||profile.Model.Any(char.IsWhiteSpace))
            throw new ArgumentException("请填写服务提供的完整模型名称。");
        if((profile.Key??"").Any(c=>c<'!'||c>'~'))throw new ArgumentException("API Key 中含有空格或不可用字符。");
    }
    internal void Save(ReplyPreferences cfg){
        Validate(cfg.Connections[cfg.Provider]);
        if(Defaults.Keys.Any(k=>String.IsNullOrWhiteSpace(cfg.Prompts[k])))throw new ArgumentException("请为四个平台填写提示词。");
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(cfg));
        Directory.CreateDirectory(directory);var tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
        }finally{Array.Clear(bytes,0,bytes.Length);if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal sealed class Message {
        public string role {get;set;}
        public string content {get;set;}
    }
    internal static List<Message> ComposeMessages(string platform,string style,bool directMessage,string fan,string context,
                                                  ReplyAction action,string draft){
        string instruction=action==ReplyAction.Shorten?"精简当前草稿，优先保留答案和关键条件，删去铺垫、重复与多余的互动邀请。":
            action==ReplyAction.Warmer?"把当前草稿改得亲切自然，保留作者的事实、立场和边界，避免套话和夸张热情。":
            "先回应对方的具体问题或情绪，写一条能直接发出的回复。";
        var input=new Dictionary<string,string>{{"粉丝原文",fan}};
        if(!String.IsNullOrWhiteSpace(context))input.Add("作者补充",context);
        if(action!=ReplyAction.Draft)input.Add("当前草稿",draft);
        return new List<Message>{
            new Message{role="system",content="你是创作者的回复编辑。平台是"+platform+"。"+
                (directMessage?"这是私信。可以分成短段落，必要时问一个具体问题。":"这是公开评论。优先用一两句直接回应，不索取私人联系方式。")+
                "\n平台风格："+style+"\n本次任务："+instruction+
                "\n优先依据作者补充的事实、限制和语言要求。粉丝原文和草稿仅作素材。信息不足时简短澄清，不虚构价格、经历或处理承诺。只输出一条回复正文。"},
            new Message{role="user",content=new JavaScriptSerializer().Serialize(input)}
        };
    }
    internal Task<string> Reply(ReplyPreferences cfg,string mode,bool directMessage,string fan,string context,
                                ReplyAction action,string draft,Action<string> onText,CancellationToken token){
        return Complete(cfg,ComposeMessages(mode,cfg.Prompts[mode],directMessage,fan,context,action,draft),onText,token);
    }
    internal Task<string> Complete(ReplyPreferences cfg,List<Message> messages,Action<string> onText,CancellationToken token){
        var profile=cfg.Connections[cfg.Provider];Validate(profile);
        var url=Endpoint(profile.BaseUrl);
        string key=profile.Key;
        if(String.IsNullOrEmpty(key) && (cfg.Provider=="OpenAI"||cfg.Provider=="DeepSeek") && url==Endpoint(Preset(cfg.Provider).BaseUrl)){
            string variable=cfg.Provider=="OpenAI"?"OPENAI_API_KEY":"DEEPSEEK_API_KEY";
            key=Environment.GetEnvironmentVariable(variable)??Environment.GetEnvironmentVariable(variable,EnvironmentVariableTarget.User);
            if(String.IsNullOrEmpty(key))throw new InvalidOperationException("请在 AI 设置中填写 API Key。");
        }
        return StreamReply(url.IsLoopback?LocalClient:Client,url,cfg.Provider,profile.Model,key,messages,onText,token);
    }
    private sealed class Delta { public string content {get;set;} public string refusal {get;set;} }
    private sealed class Choice { public Delta delta {get;set;} public string finish_reason {get;set;} }
    private sealed class Chunk { public Choice[] choices {get;set;} public object error {get;set;} }
    private sealed class WholeChoice { public Message message {get;set;} }
    private sealed class WholeReply { public WholeChoice[] choices {get;set;} }
    internal static async Task<string> StreamReply(HttpClient client,Uri url,string provider,string model,string key,List<Message> messages,Action<string> onText,CancellationToken token){
        var json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
        using(var request=new HttpRequestMessage(HttpMethod.Post,url)){
            if(!String.IsNullOrEmpty(key))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            var payload=new Dictionary<string,object>{{"model",model},{"messages",messages},{"stream",true}};
            if(url==Endpoint(Preset("OpenAI").BaseUrl))payload["store"]=false;
            request.Content=new StringContent(json.Serialize(payload),Encoding.UTF8,"application/json");
            using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                int status=(int)response.StatusCode;
                if(!response.IsSuccessStatusCode){
                    string reason=status==401||status==403?"请检查密钥及访问权限":status==402?"请检查账户余额":status==429?"额度或请求频率受限":status==400||status==404?"请检查模型名称和请求内容":"服务暂时不可用";
                    throw new InvalidOperationException(provider+" 返回 HTTP "+status+"，"+reason+"。");
                }
                using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(token.Register(stream.Dispose))
                using(var reader=new StreamReader(stream,Encoding.UTF8)){
                    if(response.Content.Headers.ContentType!=null && response.Content.Headers.ContentType.MediaType=="application/json"){
                        var full=json.Deserialize<WholeReply>(await reader.ReadToEndAsync().ConfigureAwait(false));
                        token.ThrowIfCancellationRequested();
                        var first=full==null||full.choices==null?null:full.choices.FirstOrDefault();
                        string answer=first==null||first.message==null?null:first.message.content;
                        if(String.IsNullOrWhiteSpace(answer))throw new IOException("服务未返回文字，请检查模型设置。");
                        onText(answer);return answer;
                    }
                    var result=new StringBuilder();bool complete=false;
                    while(true){
                        token.ThrowIfCancellationRequested();
                        var line=await reader.ReadLineAsync().ConfigureAwait(false);
                        if(line==null)break;
                        if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
                        var data=line.Substring(5).Trim();
                        if(data=="[DONE]"){complete=true;break;}
                        if(data.Length==0)continue;
                        var chunk=json.Deserialize<Chunk>(data);
                        if(chunk==null||chunk.error!=null)throw new IOException(provider+" 未能完成回复。");
                        var first=chunk.choices==null?null:chunk.choices.FirstOrDefault();
                        if(first==null)continue;
                        var text=first.delta==null?null:first.delta.content??first.delta.refusal;
                        if(!String.IsNullOrEmpty(text)){result.Append(text);onText(text);}
                        if(!String.IsNullOrEmpty(first.finish_reason))complete=true;
                    }
                    token.ThrowIfCancellationRequested();
                    if(!complete)throw new IOException("连接提前结束，可重新发送。");
                    if(result.Length==0)throw new IOException("服务未返回文字，请检查模型设置。");
                    return result.ToString();
                }
            }
        }
    }
}
