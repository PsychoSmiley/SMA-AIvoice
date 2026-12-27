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
    public bool Exhausted=>Limit-Spent-held<=rate*2;
    public void Begin(bool gemini,bool video){
        End();
        rate=(gemini?(video?.105:.09):(video?.07:.05))/60.0;
        if(Exhausted)throw new InvalidOperationException("Session limit reached.");
        clock.Restart();
    }
    public void End(){
        if(clock.IsRunning)paid=Spent;
        clock.Reset();thinking=rate=0;
    }
    static int Count(JToken t,string name)=>Math.Max(0,t?.Value<int?>(name)??0);
    public void Account(JToken usage){
        var input=Count(usage,"total_input_tokens");
        var cached=Math.Min(input,Count(usage,"total_cached_tokens"));
        var output=Count(usage,"total_output_tokens")+Math.Max(Count(usage,"total_thoughts_tokens"),Count(usage,"total_thought_tokens"));
        thinking=Math.Max(thinking,((input-cached)*1.5+cached*.075+output*7.5)/1e6);
    }
    public async Task<object> Direct(JObject body,string key,CancellationToken cancel){
        var model=(string)body["model"];
        var max=Count(body,"max_output_tokens");
        bool astra=model=="gpt-6.3-astra";
        var data=body.ToString(Newtonsoft.Json.Formatting.None);
        if((!astra&&model!="gpt-6-luna")||max<1||max>900||Encoding.UTF8.GetByteCount(data)>16000||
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
