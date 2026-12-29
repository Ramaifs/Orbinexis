using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Studio;

internal sealed record TranslatorImageResult(string TranslatedText,byte[] TranslatedImage,string SourceLanguage);

internal sealed class FirefoxDesktopTranslator : IDisposable {
 internal const string Provider="google-firefox";
 internal const string MicrosoftWebProvider="microsoft-web";
 internal const string DeepLWebProvider="deepl-web";
 internal const string YandexWebProvider="yandex-web";
 internal const string SpeedFast="fast";
 internal const string SpeedNormal="normal";
 internal const string SpeedRelease="release";
 internal const double DefaultIdleMinutes=1.5;
 static readonly Lazy<string> googleImageScript=LoadScript("Studio.GoogleImagePage");
 static readonly Dictionary<string,Lazy<string>> scripts=new() {
  [Provider]=LoadScript("Studio.GoogleTranslatePage"),
  [MicrosoftWebProvider]=LoadScript("Studio.BingTranslatePage"),
  [DeepLWebProvider]=LoadScript("Studio.DeepLTranslatePage"),
  [YandexWebProvider]=LoadScript("Studio.YandexTranslatePage")
 };
 static Lazy<string> LoadScript(string name)=>new(()=>{
  using var reader=new StreamReader(typeof(FirefoxDesktopTranslator).Assembly.GetManifestResourceStream(name));
  return reader.ReadToEnd();
 });
 readonly object gate=new();
 readonly SemaphoreSlim requests=new(1,1);
 readonly Timer idle;
 readonly string browserChoice;
 readonly string provider;
 readonly string speedMode;
 readonly TimeSpan idleLimit;
 Connection connection;
 bool disposed,inUse;
 long idleSince;
 long cacheGeneration;

 internal FirefoxDesktopTranslator():this(null,Provider,SpeedNormal,DefaultIdleMinutes){}
 internal FirefoxDesktopTranslator(string browserChoice,string provider=Provider,string speedMode=SpeedNormal,double idleMinutes=DefaultIdleMinutes) {
  this.browserChoice=browserChoice;
  this.provider=scripts.ContainsKey(provider??"")?provider:Provider;
  this.speedMode=speedMode is SpeedFast or SpeedRelease?speedMode:SpeedNormal;
  idleLimit=TimeSpan.FromMinutes(Math.Clamp(idleMinutes<=0?DefaultIdleMinutes:idleMinutes,0.5,30.0));
  idle=new(_=>ReleaseIdle());
 }

 internal long CacheGeneration {get{lock(gate)return cacheGeneration;}}
 internal void ClearCache(){lock(gate){cacheGeneration++;recent.Clear();}}
 internal bool TryStoreForGeneration(string text,string from,string to,TranslatorTone tone,TranslatorResult answer,long expectedGeneration) {
  lock(gate) {
   if(disposed||expectedGeneration!=cacheGeneration)return false;
   var key=(text,from,to,tone);
   if(recent.Count>=64)recent.Remove(recent.Keys.First());
   recent[key]=(Environment.TickCount64,answer);
   return true;
  }
 }
 internal bool TryGetCached(string text,string from,string to,TranslatorTone tone,out TranslatorResult cached) {
  lock(gate) {
   if(!disposed&&recent.TryGetValue((text,from,to,tone),out var hit)&&Environment.TickCount64-hit.At<300000) {
    cached=hit.Answer with {FromCache=true,ElapsedMs=0,BrowserStartupMs=0,ServiceLatencyMs=0};
    return true;
   }
   cached=null;
   return false;
  }
 }
 internal bool HasActiveConnection {
  get {lock(gate){return connection?.HasExited==false;}}
 }

 internal void Warmup() {
  if(speedMode!=SpeedFast)return;
  _=Task.Run(async()=>{
   try {
    await requests.WaitAsync().ConfigureAwait(false);
    try {
     lock(gate) {
      if(disposed)return;
      inUse=true;
      idle.Change(Timeout.Infinite,Timeout.Infinite);
     }
     var browser=GetConnection();
     using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
     await browser.EnsureConnected(timeout.Token).ConfigureAwait(false);
    }catch(Exception){}
    finally {
     lock(gate) {
      inUse=false;
      idleSince=Environment.TickCount64;
     }
     requests.Release();
    }
   }catch(ObjectDisposedException){}
  });
 }

 internal static string SiteName(string provider)=>provider switch {
  MicrosoftWebProvider=>"Bing Translator",
  DeepLWebProvider=>"DeepL",
  YandexWebProvider=>"Яндекс Переводчик",
  _=>"Google Translate"
 };

 internal static string BuildUrl(string provider,string from,string to,string text) {
  string escaped=Uri.EscapeDataString(text);
  return provider switch {
   MicrosoftWebProvider=>$"https://www.bing.com/translator?from={from??"auto-detect"}&to={to}&text={escaped}",
   DeepLWebProvider=>$"https://www.deepl.com/translator#{from}/{to}/{escaped}",
   YandexWebProvider=>from==null
    ?$"https://translate.yandex.com/?target_lang={to}&text={escaped}"
    :$"https://translate.yandex.com/?source_lang={from}&target_lang={to}&text={escaped}",
   _=>$"https://translate.google.com/?sl={from??"auto"}&tl={to}&text={escaped}&op=translate"
  };
 }

 internal static string FindExecutable() {
  const string appPath=@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\firefox.exe";
  foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
   using var entry=hive.OpenSubKey(appPath);
   if(entry?.GetValue(null) is string exe&&File.Exists(exe))return Path.GetFullPath(exe);
  }
  foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}) {
   string programs=Environment.GetFolderPath(folder);
   if(string.IsNullOrEmpty(programs))continue;
   foreach(string channel in new[]{"Mozilla Firefox","Firefox Developer Edition","Firefox Nightly"}) {
    string exe=Path.Combine(programs,channel,"firefox.exe");
    if(File.Exists(exe))return exe;
   }
  }
  return null;
 }
 readonly Dictionary<(string Text,string From,string To,TranslatorTone Tone),(long At,TranslatorResult Answer)> recent=new();
 internal async Task<TranslatorResult> Translate(string text,string from,string to,CancellationToken cancel,TranslatorTone tone=TranslatorTone.Neutral) {
  if((from!=null&&TranslatorLanguages.Find(from)==null)||TranslatorLanguages.Find(to)==null||from==to||
     string.IsNullOrWhiteSpace(text)||text.Length>TranslatorInput.Limit)
   throw new InvalidDataException("Выберите поддерживаемую языковую пару и выделите текст для перевода.");
  if(from==null&&!TranslatorLanguages.SupportsDetection(provider))
   throw new InvalidDataException("Этот сервис требует указать исходный язык.");
  cancel.ThrowIfCancellationRequested();
  var key=(text,from,to,tone);
  long startGeneration;
  lock(gate){
   ObjectDisposedException.ThrowIf(disposed,this);
   startGeneration=cacheGeneration;
   if(recent.TryGetValue(key,out var hit)&&Environment.TickCount64-hit.At<300000)
    return hit.Answer with {FromCache=true,ElapsedMs=0,BrowserStartupMs=0,ServiceLatencyMs=0};
  }
  var totalClock=Stopwatch.StartNew();
  long browserStartupMs=0;
  long serviceLatencyMs=0;
  string source=TranslatorLanguages.ProviderCode(provider,from,false);
  string target=TranslatorLanguages.ProviderCode(provider,to,true);
  await requests.WaitAsync(cancel).ConfigureAwait(false);
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
  timeout.CancelAfter(TimeSpan.FromSeconds(45));
  (string Text,string Detected) translated;
  try {
   bool neededLaunch;
   lock(gate) {
    ObjectDisposedException.ThrowIf(disposed,this);
    inUse=true;
    idle.Change(Timeout.Infinite,Timeout.Infinite);
    neededLaunch=connection==null||connection.HasExited;
   }
   var startupClock=Stopwatch.StartNew();
   var browser=await Task.Run(GetConnection,timeout.Token).ConfigureAwait(false);
   if(neededLaunch) {
    await browser.EnsureConnected(timeout.Token).ConfigureAwait(false);
    browserStartupMs=Math.Max(1,startupClock.ElapsedMilliseconds);
   }
   var svcClock=Stopwatch.StartNew();
   translated=await browser.Translate(provider,text,source,target,tone,timeout.Token).ConfigureAwait(false);
   serviceLatencyMs=Math.Max(1,svcClock.ElapsedMilliseconds);
  }catch(OperationCanceledException)when(!cancel.IsCancellationRequested) {
   ReleaseConnection();
   throw new IOException("Истекло время ожидания фонового браузера на отдельном рабочем столе.");
  }catch(Exception error)when(error is Win32Exception or WebSocketException or JsonException or UnauthorizedAccessException) {
   ReleaseConnection();
   throw new IOException("Связь с фоновым браузером на отдельном рабочем столе недоступна. Повторите перевод.");
  }catch {
   ReleaseConnection();
   throw;
  }finally {
   bool releaseNow=false;
   lock(gate) {
    inUse=false;
    idleSince=Environment.TickCount64;
    if(!disposed&&connection!=null) {
     if(speedMode==SpeedRelease)releaseNow=true;
     else if(speedMode==SpeedNormal)idle.Change(idleLimit,Timeout.InfiniteTimeSpan);
    }
   }
   if(releaseNow)ReleaseConnection();
   requests.Release();
  }
  string original=from??TranslatorLanguages.NormalizeDetected(translated.Detected);
  if(from==null&&original==to)
   throw new InvalidDataException("Сервис определил тот же язык, что и язык перевода. Выберите другой язык.");
  var answer=new TranslatorResult(translated.Text,original,
   ElapsedMs:Math.Max(1,totalClock.ElapsedMilliseconds),
   FromCache:false,
   BrowserStartupMs:browserStartupMs,
   ServiceLatencyMs:serviceLatencyMs);
  TryStoreForGeneration(text,from,to,tone,answer,startGeneration);
  return answer;
 }
 internal async Task<TranslatorImageResult> TranslateGoogleImage(byte[] imageBytes,string mimeType,string from,string to,CancellationToken cancel) {
  if(provider!=Provider||imageBytes==null||imageBytes.Length==0||imageBytes.Length>8*1024*1024)return null;
  string source=TranslatorLanguages.ProviderCode(provider,from,false);
  string target=TranslatorLanguages.ProviderCode(provider,to,true);
  await requests.WaitAsync(cancel).ConfigureAwait(false);
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
  timeout.CancelAfter(TimeSpan.FromSeconds(30));
  try {
   lock(gate) {
    ObjectDisposedException.ThrowIf(disposed,this);
    inUse=true;
    idle.Change(Timeout.Infinite,Timeout.Infinite);
   }
   var browser=await Task.Run(GetConnection,timeout.Token).ConfigureAwait(false);
   return await browser.TranslateGoogleImage(imageBytes,mimeType,source,target,timeout.Token).ConfigureAwait(false);
  }catch(Exception)when(!cancel.IsCancellationRequested) {
   return null;
  }finally {
   bool releaseNow=false;
   lock(gate) {
    inUse=false;
    idleSince=Environment.TickCount64;
    if(!disposed&&connection!=null) {
     if(speedMode==SpeedRelease)releaseNow=true;
     else if(speedMode==SpeedNormal)idle.Change(idleLimit,Timeout.InfiniteTimeSpan);
    }
   }
   if(releaseNow)ReleaseConnection();
   requests.Release();
  }
 }
 Connection GetConnection() {
  lock(gate) {
   ObjectDisposedException.ThrowIf(disposed,this);
   if(connection?.HasExited==false)return connection;
   connection?.Dispose();
   connection=null;
   var selected=TranslatorBrowser.Resolve(browserChoice,true)??
    throw new InvalidOperationException("Выберите установленный Firefox, Edge, Chrome или Opera в способе «В фоне».");
   return connection=new(FirefoxDesktopProcess.Start(selected.Executable,selected.Family),selected.Family);
  }
 }
 void ReleaseConnection() {
  Connection previous;
  lock(gate){previous=connection;connection=null;}
  previous?.Dispose();
 }
 void ReleaseIdle() {
  Connection previous;
  lock(gate) {
   if(disposed||inUse||Environment.TickCount64-idleSince<idleLimit.TotalMilliseconds)return;
   previous=connection;connection=null;
  }
  previous?.Dispose();
 }
 public void Dispose() {
  lock(gate) {
   if(disposed)return;
   disposed=true;
   idle.Dispose();
  }
  ReleaseConnection();
 }

 sealed class Connection : IDisposable {
  const int MaxMessage=16*1024*1024;
  readonly ClientWebSocket socket=new();
  readonly FirefoxDesktopProcess browser;
  readonly string family;
  string tab;
  string chromiumTarget;
  int nextId;
  internal Connection(FirefoxDesktopProcess browser,string family="firefox") {
   this.browser=browser;
   this.family=family;
  }
  internal bool HasExited=>browser.HasExited;
  bool IsFirefox=>family=="firefox";
  string BrowserName=>family switch {"edge"=>"Edge","chrome"=>"Chrome","opera"=>"Opera",_=>"Firefox"};

  internal async Task EnsureConnected(CancellationToken cancel) {
   if(tab==null)await Connect(cancel).ConfigureAwait(false);
  }
  (string From,string To)? bingPage;
  internal async Task<(string Text,string Detected)> Translate(string provider,string text,string from,string to,TranslatorTone tone,CancellationToken cancel) {
   await EnsureConnected(cancel).ConfigureAwait(false);
   string url=BuildUrl(provider,from,to,text);
   string encodedText=JsonSerializer.Serialize(text);
   bool hadPage=bingPage!=null;
   bool reuse=provider==MicrosoftWebProvider&&bingPage==(from,to)&&tone==TranslatorTone.Neutral;
   bingPage=null;
   if(reuse) {
    var changed=await Evaluate($$"""
     (()=>{
       if(location.origin!=="https://www.bing.com")return "no";
       const input=document.querySelector("#tta_input_ta"), output=document.querySelector("#tta_output_ta");
       if(!input||!output||input.value==={{encodedText}})return "no";
       if("value" in output)output.value="";else output.textContent="";
       input.focus();
       input.select();
       document.execCommand("insertText",false,{{encodedText}});
       if(input.value!=={{encodedText}})return "no";
       input.dispatchEvent(new Event("input",{bubbles:true}));
       input.dispatchEvent(new KeyboardEvent("keyup",{key:"a",keyCode:65,which:65,bubbles:true}));
       document.querySelector("#tta_translate")?.click();
       return "yes";
     })()
     """,cancel).ConfigureAwait(false);
    reuse=changed=="yes";
   }
   if(!reuse){
    if(hadPage)await Navigate("about:blank",cancel).ConfigureAwait(false);
    await Navigate(url,cancel).ConfigureAwait(false);
    await WaitForPage(provider,cancel).ConfigureAwait(false);
   }
   string bingTone=tone switch {
    TranslatorTone.Conversational=>"Casual",
    TranslatorTone.Business=>"Formal",
    _=>"Standard"
   };
   string scriptArgs=provider==MicrosoftWebProvider?$"{encodedText},{JsonSerializer.Serialize(bingTone)},{(reuse?"true":"false")}":encodedText;
   string originCheck=provider switch {
    MicrosoftWebProvider=>"location.hostname==='www.bing.com'",
    DeepLWebProvider=>"location.hostname==='www.deepl.com'",
    YandexWebProvider=>"(location.hostname==='translate.yandex.com'||location.hostname==='translate.yandex.ru')",
    _=>"location.origin==='https://translate.google.com'"
   };
   var data=await Evaluate(
    $"(async()=>({originCheck})?JSON.stringify(await ({scripts[provider].Value})({scriptArgs})):null)()",
    cancel).ConfigureAwait(false);
   var translated=data==null?null:JsonNode.Parse(data);
   var err=translated?["error"]?.GetValue<string>();
   if(reuse&&err=="timeout")return await Translate(provider,text,from,to,tone,cancel).ConfigureAwait(false);
   if(err=="challenge")
    throw new IOException($"{SiteName(provider)} запросил проверку. Повторите позже или выберите другой сервис.");
   var result=translated?["text"]?.GetValue<string>();
   var detected=translated?["detected"]?.GetValue<string>();
   if(string.IsNullOrWhiteSpace(result)||result.Length>12000)
    throw new IOException($"Страница {SiteName(provider)} не вернула перевод. Повторите запрос или выберите другой сервис.");
   if(provider==MicrosoftWebProvider&&tone==TranslatorTone.Neutral)bingPage=(from,to);
   else await Navigate("about:blank",cancel).ConfigureAwait(false);
   return (result.Trim(),detected);
  }
  internal async Task<TranslatorImageResult> TranslateGoogleImage(byte[] imageBytes,string mimeType,string from,string to,CancellationToken cancel) {
   await EnsureConnected(cancel).ConfigureAwait(false);
   string url=$"https://translate.google.com/?sl={from??"auto"}&tl={to}&op=images";
   await Navigate(url,cancel).ConfigureAwait(false);
   await WaitForPage(Provider,cancel).ConfigureAwait(false);
   string b64=Convert.ToBase64String(imageBytes);
   string mime=string.IsNullOrWhiteSpace(mimeType)?"image/png":mimeType;
   string ext=mime.Contains("jpeg",StringComparison.OrdinalIgnoreCase)?"image.jpg":"image.png";
   string args=$"{JsonSerializer.Serialize(b64)},{JsonSerializer.Serialize(mime)},{JsonSerializer.Serialize(ext)}";
   var data=await Evaluate(
    $"(async()=>(location.origin==='https://translate.google.com')?JSON.stringify(await ({googleImageScript.Value})({args})):null)()",
    cancel).ConfigureAwait(false);
   await Navigate("about:blank",cancel).ConfigureAwait(false);
   if(string.IsNullOrWhiteSpace(data))return null;
   var parsed=JsonNode.Parse(data);
   string text=parsed?["text"]?.GetValue<string>();
   string imgB64=parsed?["image"]?.GetValue<string>();
   byte[] translatedImg=null;
   if(!string.IsNullOrWhiteSpace(imgB64)) {
    try{translatedImg=Convert.FromBase64String(imgB64);}catch(FormatException){}
   }
   if(string.IsNullOrWhiteSpace(text)&&translatedImg==null)return null;
   return new(text?.Trim(),translatedImg,from);
  }
  async Task Connect(CancellationToken cancel) {
   if(IsFirefox)await ConnectFirefox(cancel).ConfigureAwait(false);
   else await ConnectChromium(cancel).ConfigureAwait(false);
  }
  async Task ConnectFirefox(CancellationToken cancel) {
   string metadata=Path.Combine(browser.Profile,"WebDriverBiDiServer.json");
   int port=0;
   while(port==0&&!browser.HasExited) {
    cancel.ThrowIfCancellationRequested();
    if(File.Exists(metadata)) {
     try {
      var endpoint=JsonNode.Parse(await File.ReadAllTextAsync(metadata,cancel).ConfigureAwait(false));
      string host=endpoint?["ws_host"]?.GetValue<string>();
      int value=endpoint?["ws_port"]?.GetValue<int>()??0;
      if(host is not ("127.0.0.1" or "localhost" or "::1")||value is <=0 or >65535)
       throw new IOException("Firefox не предоставил локальное подключение к браузеру.");
      port=value;
     }catch(JsonException){}
    }
    if(port==0)await Task.Delay(100,cancel).ConfigureAwait(false);
   }
   if(port==0)throw new IOException("Firefox завершился до подключения переводчика.");
   socket.Options.Proxy=null;
   await socket.ConnectAsync(new UriBuilder("ws","127.0.0.1",port,"/session").Uri,cancel).ConfigureAwait(false);
   await Call("session.new",new{capabilities=new{}},cancel).ConfigureAwait(false);
   var tree=await Call("browsingContext.getTree",new{maxDepth=0},cancel).ConfigureAwait(false);
   tab=tree?["contexts"]?.AsArray().FirstOrDefault()?["context"]?.GetValue<string>()
    ??throw new IOException("Firefox не открыл вкладку для перевода.");
  }
  async Task ConnectChromium(CancellationToken cancel) {
   string metadata=Path.Combine(browser.Profile,"DevToolsActivePort");
   int port=0;
   string wsPath=null;
   while(port==0&&!browser.HasExited) {
    cancel.ThrowIfCancellationRequested();
    if(File.Exists(metadata)) {
     try {
      var lines=(await File.ReadAllTextAsync(metadata,cancel).ConfigureAwait(false))
       .Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
      if(lines.Length>=2&&int.TryParse(lines[0],out int value)&&value is >0 and <=65535&&
         lines[1].StartsWith("/devtools/",StringComparison.Ordinal)&&!lines[1].Any(char.IsWhiteSpace)) {
       port=value;
       wsPath=lines[1];
      }
     }catch(IOException){}
    }
    if(port==0)await Task.Delay(100,cancel).ConfigureAwait(false);
   }
   if(port==0)throw new IOException($"{BrowserName} завершился до подключения переводчика.");
   socket.Options.Proxy=null;
   await socket.ConnectAsync(new UriBuilder("ws","127.0.0.1",port,wsPath).Uri,cancel).ConfigureAwait(false);
   var created=await Call("Target.createTarget",new{url="about:blank"},cancel).ConfigureAwait(false);
   chromiumTarget=created?["targetId"]?.GetValue<string>()
    ??throw new IOException($"{BrowserName} не открыл вкладку для перевода.");
   var attached=await Call("Target.attachToTarget",new{targetId=chromiumTarget,flatten=true},cancel).ConfigureAwait(false);
   tab=attached?["sessionId"]?.GetValue<string>()
    ??throw new IOException($"{BrowserName} не подключил вкладку для перевода.");
  }
  Task<JsonNode> Navigate(string url,CancellationToken cancel)=>IsFirefox
   ?Call("browsingContext.navigate",new{context=tab,url,wait="none"},cancel)
   :Call("Page.navigate",new{url},cancel,tab);
  static bool MatchesTargetHost(string provider,Uri page)=>provider switch {
   MicrosoftWebProvider=>page.Scheme=="https"&&page.Host=="www.bing.com",
   DeepLWebProvider=>page.Scheme=="https"&&page.Host=="www.deepl.com",
   YandexWebProvider=>page.Scheme=="https"&&page.Host is "translate.yandex.com" or "translate.yandex.ru",
   _=>page.GetLeftPart(UriPartial.Authority)=="https://translate.google.com"
  };
  static string ChallengeMessage(string provider,Uri page) {
   if(provider==Provider&&(page.Host is "consent.google.com" or "accounts.google.com"||
      page.Host=="www.google.com"&&page.AbsolutePath.StartsWith("/sorry/",StringComparison.Ordinal)))
    return "Google просит подтверждение. Выберите обычный браузерный режим или другой сервис.";
   if(provider==YandexWebProvider&&page.AbsolutePath.Contains("showcaptcha",StringComparison.OrdinalIgnoreCase))
    return "Яндекс запросил проверку. Повторите позже или выберите другой сервис.";
   return null;
  }
  async Task WaitForPage(string provider,CancellationToken cancel) {
   string site=SiteName(provider);
   var loading=Stopwatch.StartNew();
   while(loading.Elapsed<TimeSpan.FromSeconds(20)) {
    string current;
    if(IsFirefox) {
     var tree=await Call("browsingContext.getTree",new{root=tab,maxDepth=0},cancel).ConfigureAwait(false);
     current=tree?["contexts"]?.AsArray().FirstOrDefault()?["url"]?.GetValue<string>();
    }else {
     var info=await Call("Target.getTargetInfo",new{targetId=chromiumTarget},cancel).ConfigureAwait(false);
     current=info?["targetInfo"]?["url"]?.GetValue<string>();
    }
    if(Uri.TryCreate(current,UriKind.Absolute,out var page)) {
     if(ChallengeMessage(provider,page) is string blocked)
      throw new IOException(blocked);
     if(MatchesTargetHost(provider,page)) {
      string state=null;
      try {
       state=await Evaluate(IsFirefox
        ?"document.documentURI.startsWith('about:neterror')||document.documentURI.startsWith('about:certerror')?'network-error':document.readyState"
        :"document.readyState",cancel).ConfigureAwait(false);
      }catch(IOException)when(!IsFirefox){}
      if(state=="network-error")throw new IOException($"{BrowserName} не смог установить соединение с {site}.");
      if(state is "interactive" or "complete")return;
     }
     if((page.Scheme=="about"&&page.AbsolutePath is "neterror" or "certerror")||page.Scheme=="chrome-error")
      throw new IOException($"{BrowserName} не смог установить соединение с {site}.");
    }
    await Task.Delay(65,cancel).ConfigureAwait(false);
   }
   throw new IOException($"{BrowserName} не дождался загрузки {site}. Проверьте подключение и повторите перевод.");
  }
  async Task<string> Evaluate(string expression,CancellationToken cancel) {
   if(IsFirefox) {
    var reply=await Call("script.evaluate",new{target=new{context=tab},expression,awaitPromise=true},cancel).ConfigureAwait(false);
    return reply?["type"]?.GetValue<string>()=="success"?reply?["result"]?["value"]?.GetValue<string>():null;
   }
   var cdp=await Call("Runtime.evaluate",new{expression,awaitPromise=true,returnByValue=true},cancel,tab).ConfigureAwait(false);
   return cdp?["exceptionDetails"]==null?cdp?["result"]?["value"]?.GetValue<string>():null;
  }
  async Task<JsonNode> Call(string method,object parameters,CancellationToken cancel,string sessionId=null) {
   int id=++nextId;
   byte[] message=sessionId==null
    ?JsonSerializer.SerializeToUtf8Bytes(new{id,method,@params=parameters})
    :JsonSerializer.SerializeToUtf8Bytes(new{id,method,@params=parameters,sessionId});
   await socket.SendAsync(message,WebSocketMessageType.Text,true,cancel).ConfigureAwait(false);
   var buffer=new byte[4096];
   while(true) {
    using var response=new MemoryStream();
    WebSocketReceiveResult chunk;
    do {
     chunk=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),cancel).ConfigureAwait(false);
     if(chunk.MessageType!=WebSocketMessageType.Text||response.Length+chunk.Count>MaxMessage)
      throw new IOException($"Соединение с {BrowserName} прервано.");
     response.Write(buffer,0,chunk.Count);
    }while(!chunk.EndOfMessage);
    var reply=JsonNode.Parse(response.GetBuffer().AsSpan(0,(int)response.Length));
    if(reply?["id"]?.GetValue<int>()!=id)continue;
    if(reply["error"]!=null||reply["type"]?.GetValue<string>()=="error")
     throw new IOException($"{BrowserName} не выполнил запрос переводчика.");
    return reply["result"];
   }
  }
  public void Dispose() {
   socket.Dispose();
   browser.Dispose();
  }
 }
}
