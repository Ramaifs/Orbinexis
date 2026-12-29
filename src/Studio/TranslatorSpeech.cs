using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace Studio;

internal sealed class TranslatorSpeech : IDisposable {
 static readonly HttpClient http=new(new HttpClientHandler{AutomaticDecompression=System.Net.DecompressionMethods.All}) {
  Timeout=TimeSpan.FromSeconds(12)
 };
 static readonly Dictionary<string,(string Locale,string Voice)> MicrosoftVoices=new(StringComparer.OrdinalIgnoreCase) {
  ["ru"]=("ru-RU","ru-RU-SvetlanaNeural"),
  ["en"]=("en-US","en-US-AriaNeural"),
  ["de"]=("de-DE","de-DE-KatjaNeural"),
  ["es"]=("es-ES","es-ES-ElviraNeural"),
  ["fr"]=("fr-FR","fr-FR-DeniseNeural"),
  ["it"]=("it-IT","it-IT-ElsaNeural"),
  ["pt"]=("pt-BR","pt-BR-FranciscaNeural"),
  ["uk"]=("uk-UA","uk-UA-PolinaNeural"),
  ["pl"]=("pl-PL","pl-PL-ZofiaNeural"),
  ["tr"]=("tr-TR","tr-TR-EmelNeural"),
  ["ja"]=("ja-JP","ja-JP-NanamiNeural"),
  ["ko"]=("ko-KR","ko-KR-SunHiNeural"),
  ["zh"]=("zh-CN","zh-CN-XiaoxiaoNeural")
 };
 static readonly Regex BingIgRegex=new(@"IG:""([^""]+)""",RegexOptions.Compiled);
 static readonly Regex BingIidRegex=new(@"data-iid=""([^""]+)""",RegexOptions.Compiled);
 static readonly Regex BingAbuseRegex=new(@"var\s+params_AbusePreventionHelper\s*=\s*\[(\d+),""([^""]+)""",RegexOptions.Compiled);
 static readonly SemaphoreSlim bingGate=new(1,1);
 static BingSession bingSession;

 internal sealed record BingSession(string Ig,string Iid,string Key,string Token,string Cookie,DateTimeOffset ExpiresAt);

 readonly Dispatcher dispatcher;
 readonly Action<string> onStateChanged;
 readonly MediaPlayer player=new();
 readonly Queue<byte[]> queue=new();
 CancellationTokenSource pending;
 string activeTag;
 string currentTempFile;
 object sapiVoice;
 bool disposed;

 internal string ActiveTag=>activeTag;

 internal TranslatorSpeech(Dispatcher dispatcher,Action<string> onStateChanged=null) {
  this.dispatcher=dispatcher;
  this.onStateChanged=onStateChanged;
  player.MediaEnded+=(_,_)=>PlayNextChunk();
  player.MediaFailed+=(_,_)=>PlayNextChunk();
 }

 internal static string EngineCaption(string provider)=>TranslatorService.ServiceGroup(provider) switch {
  "opus" or "gemma" or "local-llm"=>"Windows",
  "microsoft"=>"Microsoft Neural",
  "google"=>"Google",
  _=>"Microsoft / Google"
 };

 internal static string GoogleLanguageCode(string code)=>code=="zh"?"zh-CN":code;

 internal static IReadOnlyList<string> ChunkText(string text,int maxLength=180) {
  var result=new List<string>();
  if(string.IsNullOrWhiteSpace(text))return result;
  string clean=Regex.Replace(text.Trim(),@"\s+"," ");
  int pos=0;
  while(pos<clean.Length) {
   int remaining=clean.Length-pos;
   if(remaining<=maxLength) {
    result.Add(clean[pos..].Trim());
    break;
   }
   int end=pos+maxLength;
   int split=-1;
   for(int i=end;i>pos+maxLength/3;i--) {
    char c=clean[i-1];
    if(c is '.' or '!' or '?' or ';' or '。' or '！' or '？') {split=i;break;}
   }
   if(split<0) {
    for(int i=end;i>pos+maxLength/3;i--) {
     if(char.IsWhiteSpace(clean[i-1])) {split=i;break;}
    }
   }
   if(split<0)split=end;
   string piece=clean[pos..split].Trim();
   if(piece.Length>0)result.Add(piece);
   pos=split;
   while(pos<clean.Length&&char.IsWhiteSpace(clean[pos]))pos++;
  }
  return result;
 }

 internal static async Task<byte[]> SynthesizeGoogleAsync(string text,string languageCode,CancellationToken cancel) {
  string tl=GoogleLanguageCode(languageCode??"en");
  string url=$"https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob&tl={Uri.EscapeDataString(tl)}&q={Uri.EscapeDataString(text)}";
  using var req=new HttpRequestMessage(HttpMethod.Get,url);
  req.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
  req.Headers.TryAddWithoutValidation("Referer","https://translate.google.com/");
  using var resp=await http.SendAsync(req,cancel).ConfigureAwait(false);
  if(!resp.IsSuccessStatusCode)throw new IOException($"Google TTS HTTP {(int)resp.StatusCode}");
  byte[] bytes=await resp.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
  if(bytes.Length<128)throw new IOException("Google TTS вернул пустой аудиопоток.");
  return bytes;
 }

 internal static async Task<BingSession> GetBingSessionAsync(bool forceRefresh,CancellationToken cancel) {
  await bingGate.WaitAsync(cancel).ConfigureAwait(false);
  try {
   if(!forceRefresh&&bingSession!=null&&bingSession.ExpiresAt>DateTimeOffset.UtcNow)return bingSession;
   using var req=new HttpRequestMessage(HttpMethod.Get,"https://www.bing.com/translator");
   req.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
   using var resp=await http.SendAsync(req,cancel).ConfigureAwait(false);
   if(!resp.IsSuccessStatusCode)throw new IOException($"Bing Translator HTTP {(int)resp.StatusCode}");
   string html=await resp.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
   var ig=BingIgRegex.Match(html);
   var abuse=BingAbuseRegex.Match(html);
   if(!ig.Success||!abuse.Success)throw new IOException("Не удалось получить токен озвучивания Microsoft.");
   var iid=BingIidRegex.Match(html);
   string cookie="";
   if(resp.Headers.TryGetValues("Set-Cookie",out var setCookies)) {
    cookie=string.Join("; ",setCookies.Select(c=>c.Split(';')[0].Trim()).Where(c=>c.Length>0));
   }
   bingSession=new(ig.Groups[1].Value,iid.Success?iid.Groups[1].Value:"translator.5023",
    abuse.Groups[1].Value,abuse.Groups[2].Value,cookie,DateTimeOffset.UtcNow.AddMinutes(12));
   return bingSession;
  }finally{bingGate.Release();}
 }

 internal static async Task<byte[]> SynthesizeMicrosoftAsync(string text,string languageCode,CancellationToken cancel) {
  var (locale,voice)=MicrosoftVoices.TryGetValue(languageCode??"en",out var v)?v:("en-US","en-US-AriaNeural");
  string escaped=SecurityElement.Escape(text)??text;
  string ssml=$"<speak version='1.0' xml:lang='{locale}'><voice xml:lang='{locale}' name='{voice}'><prosody rate='-5%'>{escaped}</prosody></voice></speak>";
  for(int attempt=0;attempt<2;attempt++) {
   var session=await GetBingSessionAsync(attempt>0,cancel).ConfigureAwait(false);
   string url=$"https://www.bing.com/tfettts?isVertical=1&IG={Uri.EscapeDataString(session.Ig)}&IID={Uri.EscapeDataString(session.Iid)}.1";
   using var req=new HttpRequestMessage(HttpMethod.Post,url) {
    Content=new FormUrlEncodedContent(new Dictionary<string,string> {
     ["ssml"]=ssml,["token"]=session.Token,["key"]=session.Key
    })
   };
   req.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
   req.Headers.TryAddWithoutValidation("Referer","https://www.bing.com/translator");
   req.Headers.TryAddWithoutValidation("Origin","https://www.bing.com");
   if(!string.IsNullOrEmpty(session.Cookie))req.Headers.TryAddWithoutValidation("Cookie",session.Cookie);
   using var resp=await http.SendAsync(req,cancel).ConfigureAwait(false);
   if(resp.IsSuccessStatusCode) {
    byte[] bytes=await resp.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
    if(bytes.Length>=128)return bytes;
   }
  }
  throw new IOException("Microsoft TTS не вернул аудиопоток.");
 }

 internal async Task<string> ToggleOrSpeakAsync(string tag,string text,string languageCode,string provider) {
  if(disposed)return null;
  if(!string.IsNullOrEmpty(tag)&&activeTag==tag) {
   Stop();
   return null;
  }
  Stop();
  if(string.IsNullOrWhiteSpace(text))return "Нет текста для озвучивания.";
  var work=new CancellationTokenSource();
  pending=work;
  SetTag(tag);

  string resolvedLang=languageCode;
  if(TranslatorLanguages.Find(resolvedLang)==null) {
   resolvedLang=TranslatorLanguages.LegacyPair(text).From;
  }
  string group=TranslatorService.ServiceGroup(provider);
  bool preferGoogle=group=="google";

  try {
   List<byte[]> clips=null;
   if(!TranslatorService.IsCloud(provider))clips=null;
   else if(preferGoogle) {
    clips=await TryGoogleChunksAsync(text,resolvedLang,work.Token).ConfigureAwait(false)
       ??await TryMicrosoftChunksAsync(text,resolvedLang,work.Token).ConfigureAwait(false);
   }else {
    clips=await TryMicrosoftChunksAsync(text,resolvedLang,work.Token).ConfigureAwait(false)
       ??await TryGoogleChunksAsync(text,resolvedLang,work.Token).ConfigureAwait(false);
   }
   if(work.IsCancellationRequested||disposed)return null;
   if(clips is {Count:>0}) {
    _=dispatcher.BeginInvoke(new Action(()=>{
     if(work.IsCancellationRequested||disposed)return;
     queue.Clear();
     foreach(var clip in clips)queue.Enqueue(clip);
     PlayNextChunk();
    }));
    return null;
   }
   // Offline fallback: Windows SAPI
   string sapiError=SpeakWindowsSapi(text,resolvedLang);
   if(sapiError!=null) {
    _=dispatcher.BeginInvoke(new Action(()=>{if(ReferenceEquals(pending,work))Stop();}));
    return sapiError;
   }
   _=dispatcher.BeginInvoke(new Action(()=>{if(ReferenceEquals(pending,work))SetTag(null);}));
   return null;
  }catch(OperationCanceledException) {
   return null;
  }catch(Exception) {
   string sapiError=SpeakWindowsSapi(text,resolvedLang);
   _=dispatcher.BeginInvoke(new Action(()=>{if(ReferenceEquals(pending,work))SetTag(null);}));
   return sapiError;
  }
 }

 static async Task<List<byte[]>> TryGoogleChunksAsync(string text,string lang,CancellationToken cancel) {
  try {
   var chunks=ChunkText(text,175);
   var clips=new List<byte[]>(chunks.Count);
   foreach(var chunk in chunks.Take(12)) {
    clips.Add(await SynthesizeGoogleAsync(chunk,lang,cancel).ConfigureAwait(false));
   }
   return clips;
  }catch(Exception)when(!cancel.IsCancellationRequested){return null;}
 }

 static async Task<List<byte[]>> TryMicrosoftChunksAsync(string text,string lang,CancellationToken cancel) {
  try {
   var chunks=ChunkText(text,650);
   var clips=new List<byte[]>(chunks.Count);
   foreach(var chunk in chunks.Take(6)) {
    clips.Add(await SynthesizeMicrosoftAsync(chunk,lang,cancel).ConfigureAwait(false));
   }
   return clips;
  }catch(Exception)when(!cancel.IsCancellationRequested){return null;}
 }

 void PlayNextChunk() {
  CleanupTempFile();
  if(disposed||queue.Count==0) {
   player.Close();
   SetTag(null);
   return;
  }
  byte[] bytes=queue.Dequeue();
  try {
   string path=Path.Combine(Path.GetTempPath(),$"orbinexis-tts-{Guid.NewGuid():N}.mp3");
   File.WriteAllBytes(path,bytes);
   currentTempFile=path;
   player.Open(new Uri(path));
   player.Play();
  }catch(Exception) {
   CleanupTempFile();
   SetTag(null);
  }
 }

 string SpeakWindowsSapi(string text,string languageCode) {
  try {
   sapiVoice??=Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice",throwOnError:true));
   dynamic speaker=sapiVoice;
   var entry=TranslatorLanguages.Find(languageCode);
   if(entry==null)return "Не удалось определить язык для озвучивания.";
   string locale=CultureInfo.GetCultureInfo(entry.VoiceLocale).LCID.ToString("x",CultureInfo.InvariantCulture);
   dynamic voices=speaker.GetVoices("Language="+locale,"");
   try {
    if(voices.Count==0)return "Не удалось озвучить через сеть, а голос Windows для этого языка не установлен.";
    speaker.Voice=voices.Item(0);
    speaker.Speak(text,19);
    return null;
   }finally{Marshal.ReleaseComObject((object)voices);}
  }catch(Exception) {
   return "Не удалось озвучить текст. Проверьте подключение к интернету.";
  }
 }

 internal void Stop() {
  var prev=pending;
  pending=null;
  try{prev?.Cancel();prev?.Dispose();}catch(ObjectDisposedException){}
  if(sapiVoice!=null) {
   try{((dynamic)sapiVoice).Speak("",3);}catch(Exception){}
  }
  void StopUi() {
   queue.Clear();
   try{player.Stop();player.Close();}catch(Exception){}
   CleanupTempFile();
   SetTag(null);
  }
  if(dispatcher.CheckAccess())StopUi();
  else dispatcher.BeginInvoke(new Action(StopUi));
 }

 void SetTag(string tag) {
  if(activeTag==tag)return;
  activeTag=tag;
  void Notify()=>onStateChanged?.Invoke(activeTag);
  if(dispatcher.CheckAccess())Notify();
  else dispatcher.BeginInvoke(new Action(Notify));
 }

 void CleanupTempFile() {
  string file=currentTempFile;
  currentTempFile=null;
  if(file!=null) {
   try{if(File.Exists(file))File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }

 public void Dispose() {
  if(disposed)return;
  disposed=true;
  Stop();
  if(sapiVoice!=null) {
   try{Marshal.FinalReleaseComObject(sapiVoice);}catch(Exception){}
   sapiVoice=null;
  }
 }
}
