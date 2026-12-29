using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Studio;

internal sealed class TranslationError(int status,TimeSpan? delay):IOException($"HTTP {status} · "+(status switch {
 401 or 403=>"проверьте ключ и права доступа",429=>"слишком много запросов",456=>"квота исчерпана",
 >=500=>"сервис временно недоступен",_=>"проверьте параметры запроса"})) {
 internal bool Retry=>status==429||status>=500;
 internal TimeSpan? Delay=>delay;
}

internal static class TranslationEngine {
 static readonly object gate=new();
 static readonly Dictionary<string,SemaphoreSlim> limits=new();
 static readonly Dictionary<string,Task<TranslatorResult>> running=new();
 static readonly LinkedList<string> order=new();
 static readonly Dictionary<string,(TranslatorResult Value,DateTime Until,LinkedListNode<string> Node)> cache=new();
 static long cacheGeneration;
 internal static long CacheGeneration {get{lock(gate)return cacheGeneration;}}
 internal static void ClearCache(){lock(gate){cacheGeneration++;cache.Clear();order.Clear();running.Clear();}}
 static string Key(TranslatorPreferences o,TranslatorPair pair,TranslatorTone tone,string text)=>
  Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{o.Provider,o.CloudEndpoint,o.CloudModel,
   o.LocalEndpoint,o.LocalModel,o.CustomInstruction,pair,tone,text})));
 internal static IEnumerable<string> Split(string text,int max=4000) {
  while(text.Length>max) {
   int cut=text.LastIndexOfAny(['\n','.','!','?',' '],max-1,max/2)+1;
   if(cut==0)cut=char.IsHighSurrogate(text[max-1])?max-1:max;
   yield return text[..cut];
   text=text[cut..];
  }
  yield return text;
 }
 internal static async Task<TranslatorResult[]> Run(TranslatorPreferences o,string[] texts,TranslatorPair pair,TranslatorTone tone,CancellationToken cancel) {
  cancel.ThrowIfCancellationRequested();
  int size=o.Provider switch {"deepl"=>50,"google-http"=>30,"microsoft-http" or "yandex-http"=>25,"local-llm" or "cloud-llm" or "gemma" or "opus"=>1,_=>24};
  var groups=texts.Select(t=>Split(t,o.Provider=="opus"?380:4000).ToArray()).ToArray();
  var jobs=new List<Task<TranslatorResult>>();
  var missing=new List<(string Key,string Text,TaskCompletionSource<TranslatorResult> Done)>();
  SemaphoreSlim limit;
  long startGeneration;
  lock(gate) {
   startGeneration=cacheGeneration;
   if(!limits.TryGetValue(o.Provider,out limit))limits[o.Provider]=limit=new(size==1?1:3);
   foreach(string t in groups.SelectMany(x=>x)) {
    if(string.IsNullOrWhiteSpace(t)){jobs.Add(Task.FromResult(new TranslatorResult(t,pair.From)));continue;}
    string key=Key(o,pair,tone,t);
    if(cache.TryGetValue(key,out var hit)) {
     order.Remove(hit.Node);
     if(hit.Until>DateTime.UtcNow){order.AddFirst(hit.Node);jobs.Add(Task.FromResult(hit.Value with {ElapsedMs=0,BrowserStartupMs=0,ServiceLatencyMs=0,FromCache=true}));continue;}
     cache.Remove(key);
    }
    if(!running.TryGetValue(key,out var task)) {
     var done=new TaskCompletionSource<TranslatorResult>(TaskCreationOptions.RunContinuationsAsynchronously);
     running[key]=task=done.Task;
     missing.Add((key,t,done));
    }
    jobs.Add(task);
   }
  }
  for(int at=0;at<missing.Count;) {
   int end=at,chars=0;
   while(end<missing.Count&&end-at<size&&(chars+=missing[end].Text.Length)<=9000)end++;
   _=Send(missing.GetRange(at,end-at));
   at=end;
  }
  var values=await Task.WhenAll(jobs).WaitAsync(cancel);
  int pos=0;
  return groups.Select(parts=>{
   var slice=values.AsSpan(pos,parts.Length);
   pos+=parts.Length;
   return parts.Length==1?slice[0]:new TranslatorResult(string.Join(" ",slice.ToArray().Select(v=>v.Text)),slice[0].SourceLanguage);
  }).ToArray();

  async Task Send(List<(string Key,string Text,TaskCompletionSource<TranslatorResult> Done)> items) {
   try {
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(o.Provider is "opus" or "gemma"?150:35));
    var ct=timeout.Token;
    await limit.WaitAsync(ct);
    try {
     TranslatorResult[] result;
     var clock=Stopwatch.StartNew();
     for(int attempt=0;;attempt++) {
      try {
       result=o.Provider is "opus" or "gemma"
        ?[new(await TranslationModels.Translate(o.Provider,items[0].Text,pair,ct),pair.From)]
        :await TranslatorService.SendBatch(o,items.Select(v=>v.Text).ToArray(),pair,tone,ct);
       break;
      }catch(Exception e)when(attempt<2&&(e is TranslationError{Retry:true}||e is HttpRequestException&&!TranslatorService.IsDirectHttp(o.Provider))) {
       var wait=(e as TranslationError)?.Delay??TimeSpan.FromMilliseconds(250*(1<<attempt));
       if(wait>TimeSpan.FromSeconds(6))throw;
       await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0,wait.TotalMilliseconds)+Random.Shared.Next(120)),ct);
      }
     }
     long elapsed=Math.Max(1,clock.ElapsedMilliseconds);
     lock(gate)for(int i=0;i<items.Count;i++) {
      var (key,_,done)=items[i];
      running.Remove(key);
      var stamped=result[i] with {ElapsedMs=elapsed,BrowserStartupMs=0,ServiceLatencyMs=elapsed,FromCache=false};
      if(startGeneration==cacheGeneration) {
       if(cache.Count>=512){cache.Remove(order.Last.Value);order.RemoveLast();}
       cache[key]=(stamped,DateTime.UtcNow.AddMinutes(30),order.AddFirst(key));
      }
      done.TrySetResult(stamped);
     }
    }finally{limit.Release();}
   }catch(Exception e) {
    lock(gate)foreach(var item in items){running.Remove(item.Key);item.Done.TrySetException(e);}
   }
  }
 }
}
