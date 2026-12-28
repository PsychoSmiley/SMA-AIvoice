using System;
using System.Diagnostics;
using Newtonsoft.Json.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;

namespace StudioVoice;

// One meter per game launch. Values are estimates at paid rates, in USD.
// Switching provider, changing model or reconnecting never resets the run.
internal sealed class VoiceMeter : IDisposable {
    readonly Stopwatch clock=new();
    readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false}){
        Timeout=TimeSpan.FromSeconds(22)};
    double paid,held,rate,thinking;
    public double Spent=>paid+clock.Elapsed.TotalSeconds*rate+thinking;
    public double Limit {get;set;}=1;
    // The player states that a Google key has no billing. OpenAI always keeps the cap.
    public bool Free {get;set;}
    bool gemini;
    public const string Limited="The session limit stopped voice. ";
    public string Reached=>Limited+(gemini?"Raise it, or turn on Free Google key if yours has no billing.":"Raise it and press Resume voice.");
    public bool Exhausted=>Limit<=0||!(Free&&gemini)&&Limit-Spent-held<=rate*2;
    public void Select(bool gemini)=>this.gemini=gemini;
    public void Begin(bool gemini,bool video,bool turns=false){
        End();this.gemini=gemini;
        rate=gemini&&Free?0:(gemini?turns?(video?.04:.025):(video?.105:.09):(video?.07:.05))/60.0;
        if(Exhausted)throw new InvalidOperationException(Reached);
        clock.Restart();
    }
    public void End(){
        if(clock.IsRunning)paid=Spent;
        clock.Reset();thinking=rate=0;
    }
    static int Count(JToken t,string name)=>Math.Max(0,t?.Value<int?>(name)??0);
    public void Account(JToken usage){
        if(Free&&gemini)return;
        var input=Count(usage,"total_input_tokens");
        var cached=Math.Min(input,Count(usage,"total_cached_tokens"));
        var output=Count(usage,"total_output_tokens")+Math.Max(Count(usage,"total_thoughts_tokens"),Count(usage,"total_thought_tokens"));
        thinking=Math.Max(thinking,((input-cached)*1.5+cached*.075+output*7.5)/1e6);
    }
    // Picks one game action when Duplex talks without calling its tool. Free tier keys pay nothing.
    async Task<object> Gemini(JObject body,string key,CancellationToken cancel){
        const double reserved=.005;
        if(!Free&&Limit-Spent-held<reserved)throw new InvalidOperationException("Insufficient allowance for director.");
        var data=new JObject{
            ["model"]=Models.Id("gemini-actions"),["store"]=false,
            ["system_instruction"]=body["input"]?[0]?["content"]?[0]?["text"],["input"]=body["input"]?[1]?["content"],
            ["generation_config"]=new JObject{["thinking_level"]="minimal",["max_output_tokens"]=300},
            ["response_format"]=new JObject{["type"]="text",["mime_type"]="application/json",["schema"]=body["text"]?["format"]?["schema"]}
        };
        if((string)body["model"]!=Models.Default("gemini-actions")||Encoding.UTF8.GetByteCount(data.ToString(Newtonsoft.Json.Formatting.None))>18000)
            throw new InvalidOperationException("Director request outside allowed bounds.");
        var start=Stopwatch.StartNew();
        double actual=0;held+=reserved;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(7000);
        try{
            for(int attempt=0;;attempt++){
                using var request=new HttpRequestMessage(HttpMethod.Post,"https://generativelanguage.googleapis.com/v1beta/interactions");
                request.Headers.Add("x-goog-api-key",key);
                request.Content=new StringContent(data.ToString(Newtonsoft.Json.Formatting.None),Encoding.UTF8,"application/json");
                using var response=await http.SendAsync(request,limit.Token);
                // A retired helper is replaced by the newest one of its kind. Others may not take a thinking level.
                if((int)response.StatusCode==404&&attempt==0&&await Models.Newest("gemini-actions",key) is string next){
                    Models.Set("gemini-actions",next);data["model"]=next;continue;
                }
                if((int)response.StatusCode==400&&((JObject)data["generation_config"]).Remove("thinking_level"))continue;
                if((int)response.StatusCode==503&&attempt==0){await Task.Delay(250,limit.Token);continue;}
                if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Director HTTP "+(int)response.StatusCode);
                var result=JObject.Parse(await response.Content.ReadAsStringAsync());
                int input=Count(result["usage"],"total_input_tokens"),output=Count(result["usage"],"total_output_tokens");
                actual=Free?0:(input*.3+output*2.5)/1e6;
                string value=null;
                foreach(var step in result["steps"]??new JArray())if((string)step["type"]=="model_output")
                    foreach(var part in step["content"]??new JArray())if((string)part["type"]=="text")value+=(string)part["text"];
                return new{status=value==null?"failed":"completed",value,stats=new{ms=start.ElapsedMilliseconds,input,output,read=0,write=0,estimatedUSD=actual}};
            }
        }finally{held=Math.Max(0,held-reserved);paid+=actual;}
    }
    public async Task<object> Direct(JObject body,string key,bool gemini,CancellationToken cancel){
        if(gemini)return await Gemini(body,key,cancel);
        var model=(string)body["model"];
        var max=Count(body,"max_output_tokens");
        bool astra=model==Models.Default("gpt-actions");
        body["model"]=Models.Resolve(model);
        var data=body.ToString(Newtonsoft.Json.Formatting.None);
        if((!astra&&model!=Models.Default("gpt-quick"))||max<1||max>900||Encoding.UTF8.GetByteCount(data)>16000||
           body["tools"]!=null||body["background"]!=null||body["stream"]!=null)
            throw new InvalidOperationException("Director request outside allowed bounds.");
        double reserved=(17000*(astra?10:.125)+max*(astra?40:.5))/1e6;
        if(Limit-Spent-held<reserved+.005)throw new InvalidOperationException("Insufficient allowance for director.");
        var start=Stopwatch.StartNew();
        held+=reserved;
        double actual=reserved;
        try{
            using var request=new HttpRequestMessage(HttpMethod.Post,"https://api.openai.com/v1/responses");
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            request.Content=new StringContent(data,Encoding.UTF8,"application/json");
            using var response=await http.SendAsync(request,cancel);
            if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Director HTTP "+(int)response.StatusCode);
            var result=JObject.Parse(await response.Content.ReadAsStringAsync());
            var u=result["usage"];
            int input=Count(u,"input_tokens"),output=Count(u,"output_tokens");
            var details=u?["input_tokens_details"];
            int read=Count(details,"cached_tokens"),write=Count(details,"cache_write_tokens");
            if(input==0||read+write>input||output>max||u?["output_tokens"]==null)
                throw new InvalidOperationException("Missing director usage.");
            actual=((input-read-write)*(astra?8:.1)+read*(astra?.4:.01)+write*(astra?10:.125)+output*(astra?40:.5))/1e6;
            string value=null;
            foreach(var item in result["output"]??new JArray())
                foreach(var part in item["content"]??new JArray())
                    if((string)part["type"]=="output_text")value=(string)part["text"];
            return new{status=(string)result["status"],value,stats=new{ms=start.ElapsedMilliseconds,input,output,read,write,estimatedUSD=actual}};
        }finally{held=Math.Max(0,held-reserved);paid+=actual;}
    }
    public void Dispose()=>http.Dispose();
}
