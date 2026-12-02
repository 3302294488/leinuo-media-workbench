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
}

internal sealed class AssistantApi {
    private static readonly HttpClient Client = new HttpClient(new HttpClientHandler {AllowAutoRedirect=false, SslProtocols=System.Security.Authentication.SslProtocols.Tls12}) {Timeout=Timeout.InfiniteTimeSpan};
    private readonly string directory;
    internal AssistantApi(string directory){this.directory=directory;}
    private static bool Deep(string provider){
        if(provider!="OpenAI" && provider!="DeepSeek")throw new ArgumentException("未知服务");
        return provider=="DeepSeek";
    }
    private string FileFor(string provider){return Path.Combine(directory,Deep(provider)?"DeepSeek.dpapi":"OpenAI.dpapi");}
    internal static string DefaultModel(string provider){return Deep(provider)?"deepseek-flash":"gpt-4.1-mini";}
    internal static string EnvironmentKey(string provider){
        var variable=Deep(provider)?"DEEPSEEK_API_KEY":"OPENAI_API_KEY";
        return Environment.GetEnvironmentVariable(variable) ?? Environment.GetEnvironmentVariable(variable,EnvironmentVariableTarget.User) ?? "";
    }
    internal AssistantSettings Settings(string provider){
        var file=FileFor(provider);
        if(!File.Exists(file))return new AssistantSettings{Key="",Model=DefaultModel(provider)};
        var clear=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
        try{return new JavaScriptSerializer().Deserialize<AssistantSettings>(Encoding.UTF8.GetString(clear));}
        finally{Array.Clear(clear,0,clear.Length);}
    }
    internal void Save(string provider,string model,string key){
        model=model.Trim();key=key.Trim();
        if(model.Length==0||model.Length>160||model.Any(char.IsWhiteSpace)||model.Any(char.IsControl))throw new ArgumentException("请输入有效的模型名称。");
        if(key.Length>4096||key.Any(c=>c<'!'||c>'~'))throw new ArgumentException("密钥包含空格或不可用字符。");
        var cfg=new AssistantSettings{Key=key,Model=model};
        Directory.CreateDirectory(directory);
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(cfg));
        var file=FileFor(provider);var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }finally{Array.Clear(bytes,0,bytes.Length);if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string EffectiveKey(string provider,AssistantSettings cfg){return String.IsNullOrEmpty(cfg.Key)?EnvironmentKey(provider):cfg.Key;}
    internal sealed class Message {
        public string role {get;set;}
        public string content {get;set;}
    }
    internal Task<string> Reply(string provider,List<Message> messages,Action<string> onText,CancellationToken token){
        var cfg=Settings(provider);var key=EffectiveKey(provider,cfg);
        if(String.IsNullOrWhiteSpace(key))throw new InvalidOperationException("请先在 API 设置中填写 "+provider+" 密钥。");
        return StreamReply(Client,provider,cfg.Model,key,messages,onText,token);
    }
    private sealed class Delta { public string content {get;set;} public string refusal {get;set;} }
    private sealed class Choice { public Delta delta {get;set;} public string finish_reason {get;set;} }
    private sealed class Chunk { public Choice[] choices {get;set;} public object error {get;set;} }
    internal static async Task<string> StreamReply(HttpClient client,string provider,string model,string key,List<Message> messages,Action<string> onText,CancellationToken token){
        bool deep=Deep(provider);
        string url=deep?"https://api.deepseek.com/chat/completions":"https://api.openai.com/v1/chat/completions";
        var json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
        using(var request=new HttpRequestMessage(HttpMethod.Post,url)){
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            var payload=new Dictionary<string,object>{{"model",model},{"messages",messages},{"stream",true}};
            if(!deep)payload["store"]=false;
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
