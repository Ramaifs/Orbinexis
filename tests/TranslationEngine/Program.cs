using Studio;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

void Check(bool ok,string name){
 if(!ok)throw new Exception(name);
 Console.WriteLine("PASS "+name);
}
string scratch=Path.GetFullPath("verification/translation-engine/probe");
Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",scratch);
var pair=new TranslatorPair("en","ru");
if(args.Contains("--packages")){
 var progress=new Progress<string>(Console.WriteLine);
 await OcrPackages.Install("zh",progress,default);
 Check(OcrPackages.Ready("zh"),"Chinese package ready");
 using var stopped=new CancellationTokenSource();
 stopped.Cancel();
 try{await OcrPackages.Install("zh",progress,stopped.Token);throw new Exception("cancel failed");}
 catch(OperationCanceledException){Check(OcrPackages.Ready("zh"),"cancellation preserves installed model");}
 return;
}
if(args.Contains("--menu")){
 var phrase=await TranslatorService.Translate(new(){Provider="google-http"},"Oh my goodness",pair,TranslatorTone.Neutral,default);
 Console.WriteLine(phrase.Text+" | "+string.Join(" | ",phrase.Synonyms?.SelectMany(g=>g.Terms)??[]));
 var labels=new[]{"显示主窗口","退出"};
 foreach(var source in new string[]{null,"zh"}){
  var answers=await TranslationEngine.Run(new(){Provider="google-http"},labels,new(source,"ru"),TranslatorTone.Neutral,default);
  Console.WriteLine(string.Join(" | ",answers.Select(r=>r.Text)));
 }
 return;
}
if(Array.IndexOf(args,"--ocr") is int at&&at>=0){
 Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",args[at+1]);
 foreach(string file in Directory.GetFiles(args[at+2],"*.png")){
  var code=Path.GetFileNameWithoutExtension(file);
  foreach(var lang in new string[]{code,null}){
   var sw=Stopwatch.StartNew();
   var probeLayout=await TranslationLibrary.Ocr("Local",File.ReadAllBytes(file),lang,default,true);
   Console.WriteLine($"{code} {lang??"auto"} {sw.ElapsedMilliseconds} ms {string.Join(" | ",probeLayout.Blocks.Select(b=>b.Text))}");
  }
 }
 return;
}
if(args.Contains("--languages")){
 foreach(var l in TranslatorLanguages.Catalog.Where(l=>l.Code!="en")){
  try{
   var forward=await TranslatorService.Translate(new(){Provider="google-http"},"Open the main window",new("en",l.Code),TranslatorTone.Neutral,default);
   var back=await TranslatorService.Translate(new(){Provider="google-http"},forward.Text,new(l.Code,"en"),TranslatorTone.Neutral,default);
   Console.WriteLine($"{l.Code} {forward.Text} -> {back.Text}");
  }catch(Exception e){Console.WriteLine($"{l.Code} ERROR {e.Message}");}
 }
 return;
}
if(args.Contains("--ms-variants")){
 var ms=new TranslatorPreferences{Provider="microsoft-http"};
 var word=await TranslatorService.Translate(ms,"run",pair,TranslatorTone.Neutral,default);
 Check(word.Synonyms is {Length:>0},"microsoft-http returns dictionary variant groups for 'run'");
 Console.WriteLine("MS_WORD: "+word.Text+" | "+string.Join(" ; ",word.Synonyms.Select(g=>g.PartOfSpeech+": "+string.Join(", ",g.Terms))));
 var casual=await TranslatorService.Translate(ms,"How are you doing today, friend?",pair,TranslatorTone.Conversational,default);
 var formal=await TranslatorService.Translate(ms,"How are you doing today, friend?",pair,TranslatorTone.Business,default);
 Check(!string.IsNullOrWhiteSpace(casual.Text)&&!string.IsNullOrWhiteSpace(formal.Text)&&casual.Text!=formal.Text,"microsoft-http casual and business tones differ");
 Console.WriteLine("MS_CASUAL: "+casual.Text);
 Console.WriteLine("MS_FORMAL: "+formal.Text);
 return;
}
if(args.Contains("--services")){
 foreach(var id in new[]{"google-http","microsoft-http","yandex-http","microsoft-web","deepl-web",FirefoxDesktopTranslator.Provider,"yandex-web"}){
  if(args.Contains("--quick")&&id is not ("microsoft-http" or "yandex-http" or "google-http"))continue;
  using var web=TranslatorService.IsDirectHttp(id)?null:new FirefoxDesktopTranslator(null,id);
  foreach(var phrase in args.Contains("--batch")?new[]{TranslatorOcr.PackBatch(["显示主窗口","退出"])}:args.Contains("--asian")?new[]{"显示主窗口","退出","おはようございます"}:new[]{"Good morning","Hello world","Good morning"}){
   var sw=Stopwatch.StartNew();
   try{
    var answer=web==null?await TranslatorService.Translate(new(){Provider=id},phrase,pair,TranslatorTone.Neutral,default):await web.Translate(phrase,args.Contains("--batch")?"zh":args.Contains("--asian")?phrase.StartsWith("お")?"ja":"zh":args.Contains("--auto")?null:"en","ru",default);
    Console.WriteLine($"{id} {sw.ElapsedMilliseconds} ms {answer.Text} {answer.Synonyms?.Length}");
   }catch(Exception e){Console.WriteLine($"{id} {sw.ElapsedMilliseconds} ms {e.Message}");break;}
  }
 }
 return;
}
foreach(var service in TranslatorService.Providers){
 int count=0;
 foreach(var from in TranslatorLanguages.Catalog)foreach(var to in TranslatorLanguages.Catalog){
  bool expected=from!=to&&(service.Value!="opus"||from.Code is "en" or "ru"&&to.Code is "en" or "ru");
  try{
   var dir=TranslatorLanguages.Resolve(new(){Provider=service.Value,DirectionMode="fixed",SourceLanguage=from.Code,TargetLanguage=to.Code},"test");
   if(!expected||dir!=new TranslatorPair(from.Code,to.Code))throw new Exception("invalid pair");
   count++;
  }catch(InvalidDataException)when(!expected){}
 }
 Check(count==(service.Value=="opus"?2:156),service.Value+" pair validation "+count);
}
Check(TranslatorLanguages.Resolve(new(){Provider="google-http",DirectionMode="detect",TargetLanguage="ru"},"退出").To=="ru","short CJK");
Check(TranslatorOcr.UnpackBatch("[1] Показать главное окно [2] Выйти",2).SequenceEqual(["Показать главное окно","Выйти"]),"inline Bing markers");
Check(TranslatorService.ParseGoogleSingle(JsonNode.Parse("""{"sentences":[{"trans":"Привет"}],"dict":[{"pos":"interjection","terms":["Добрый день"]}]}"""),pair).Synonyms.Single().Terms.Single()=="Добрый день","phrase interjection");
foreach(var data in new[]{"\"да\"","[\"да\"]","[[\"да\",\"en\"]]"}) {
 var answer=TranslatorService.ParseBatch("google-http",JsonNode.Parse(data),pair,1);
 Check(answer.Single().Text=="да",data);
}
try{
 TranslatorService.ParseBatch("google-http",JsonNode.Parse("[\"one\"]"),pair,2);
 throw new Exception("incomplete response");
}catch(IOException){Check(true,"incomplete response rejected");}
Check(TranslatorService.ParseBatch("microsoft",JsonNode.Parse("""[{"translations":[{"text":"a"}]},{"translations":[{"text":"b"}]}]"""),pair,2)[1].Text=="b","ordered batch");
var msHttp=TranslatorService.ParseBatch("microsoft-http",JsonNode.Parse("""[{"detectedLanguage":{"language":"fr"},"translations":[{"text":"привет"}]},{"detectedLanguage":{"language":"fr"},"translations":[{"text":"пока"}]}]"""),new(null,"ru"),2);
Check(msHttp.Length==2&&msHttp[0].Text=="привет"&&msHttp[0].SourceLanguage=="fr"&&msHttp[1].Text=="пока","microsoft-http batch + detect");
var bingSyns=TranslatorService.ParseBingLookup(JsonNode.Parse("""[{"translations":[{"displayTarget":"бежать","posTag":"VERB","confidence":0.2},{"displayTarget":"запустить","posTag":"VERB","confidence":0.6},{"displayTarget":"пробежка","posTag":"NOUN","confidence":0.4}]}]"""));
Check(bingSyns is {Length:2}&&bingSyns[0].PartOfSpeech=="гл."&&bingSyns[0].Terms[0]=="запустить"&&bingSyns[0].Terms[1]=="бежать"&&bingSyns[1].PartOfSpeech=="сущ.","microsoft-http Bing lookup variants");
var yaHttp=TranslatorService.ParseBatch("yandex-http",JsonNode.Parse("""{"code":200,"lang":"ja-ru","text":["доброе утро","пока"]}"""),new(null,"ru"),2);
Check(yaHttp.Length==2&&yaHttp[0].Text=="доброе утро"&&yaHttp[0].SourceLanguage=="ja"&&yaHttp[1].Text=="пока","yandex-http batch + detect");
try{
 TranslatorService.ParseBatch("yandex-http",JsonNode.Parse("""{"code":403,"text":["err"]}"""),pair,1);
 throw new Exception("yandex error code accepted");
}catch(IOException){Check(true,"yandex-http non-200 rejected");}
Check(new TranslationError(429,null).Retry&&!new TranslationError(456,null).Retry&&!new TranslationError(401,null).Retry,"quota and auth");
string longText=new string('a',3999)+"💬";
Check(string.Concat(TranslationEngine.Split(longText))==longText&&!char.IsHighSurrogate(TranslationEngine.Split(longText).First().Last()),"Unicode split");
byte[] frame=new byte[512*512*4];
Check(TranslatorRuntime.Changes(frame,frame,512,512,2048).IsEmpty,"static frame");
byte[] next=(byte[])frame.Clone();
next[0]=255;
Check(TranslatorRuntime.Changes(frame,next,512,512,2048).Width<512,"changed region");
var ct=new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;
var layout=await TranslatorOcr.RecognizeLayoutAsync(File.ReadAllBytes("research/translation-engine/lookupper/sample-en-ui-18px.png"),"en",ct,false);
Check(layout.Words.Length>=10&&layout.Words.All(w=>w.Width>0&&w.Height>0),"Windows OCR word boxes");
var tcp=new TcpListener(IPAddress.Loopback,0);
tcp.Start();
int port=((IPEndPoint)tcp.LocalEndpoint).Port;
tcp.Stop();
using var listener=new HttpListener();
listener.Prefixes.Add($"http://127.0.0.1:{port}/");
listener.Start();
var provider=new TranslatorPreferences{Provider="local-llm",LocalModel="probe",LocalEndpoint=listener.Prefixes.Single()};
var server=Task.Run(async ()=>{
 for(int n=0;n<2;n++){
  var context=await listener.GetContextAsync().WaitAsync(ct);
  using var response=context.Response;
  if(n==0){response.StatusCode=429;response.Headers["Retry-After"]="0";continue;}
  var bytes=Encoding.UTF8.GetBytes("""{"choices":[{"message":{"content":"готово"}}]}""");
  await response.OutputStream.WriteAsync(bytes,ct);
 }
});
Task<TranslatorResult[]> Run()=>TranslationEngine.Run(provider,["test","test"],pair,TranslatorTone.Neutral,ct);
var tasks=await Task.WhenAll(Run(),Run());
await server;
listener.Stop();
Check(tasks.SelectMany(a=>a).All(a=>a.Text=="готово")&&(await Run())[1].Text=="готово","retry, deduplication and cache without network");
Check(TranslationModels.Resource("TranslationWorker.py").Contains("def serve")&&TranslationModels.Resource("TranslationModels.json").Contains("en-ru"),"worker embedded");
if(args.Contains("--capture")){
 var ready=new TaskCompletionSource<(IntPtr Handle,Window Window)>(TaskCreationOptions.RunContinuationsAsynchronously);
 var ui=new Thread(()=>{
  var window=new Window{Width=320,Height=200,WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowActivated=false,
   Background=System.Windows.Media.Brushes.Crimson,Title="Orbinexis · WGC test"};
  window.Loaded+=(_,_)=>ready.TrySetResult((new System.Windows.Interop.WindowInteropHelper(window).Handle,window));
  window.Closed+=(_,_)=>window.Dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Background);
  window.Show();
  System.Windows.Threading.Dispatcher.Run();
 }){IsBackground=true};
 ui.SetApartmentState(ApartmentState.STA);ui.Start();
 var target=await ready.Task.WaitAsync(TimeSpan.FromSeconds(8));
 await Task.Delay(300);
 try{
  using var capture=new TranslationCapture("WGC");
  var image=await capture.Grab(target.Handle,false,false,ct);
  var pixel=new byte[4];
  image.Bitmap.CopyPixels(new Int32Rect(image.PixelWidth/2,image.PixelHeight/2,1,1),pixel,4,0);
  Check(pixel[2]>160&&pixel[1]<70,"WGC isolated window");
 }finally{await target.Window.Dispatcher.InvokeAsync(target.Window.Close);}
 foreach(var method in new[]{"GDI","WGC","DXGI"}){
  using var capture=new TranslationCapture(method);
  var first=await capture.Grab(IntPtr.Zero,true,false,ct);
  var second=await capture.Grab(IntPtr.Zero,true,false,ct);
  Check(first.Bitmap.IsFrozen&&second.PixelWidth<=800&&second.PixelHeight<=144&&second.Bitmap.Format.BitsPerPixel==32,method+" local in-memory capture");
 }
}
if(args.Contains("--opus")){
 var timer=Stopwatch.StartNew();
 await TranslationModels.Install("opus",new Progress<string>(),ct);
 var local=new TranslatorPreferences{Provider="opus"};
 foreach(var text in new[]{"Open the door.","Save the game.","Сохранить игру","Открой дверь."}) {
  timer.Restart();
  var translation=await TranslatorService.Translate(local,text,TranslatorLanguages.LegacyPair(text),TranslatorTone.Neutral,ct);
  Check(translation.Text.Length>0&&translation.Text!=text,$"{text} → {translation.Text} · {timer.ElapsedMilliseconds} ms");
 }
}

if(args.Contains("--live")){
 var passed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
 var main=new Thread(()=>{
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var label=new System.Windows.Controls.TextBlock{FontSize=30,Text="Open the door.",Margin=new Thickness(30)};
  var win=new Window{Content=label,Width=480,Height=220,WindowStartupLocation=WindowStartupLocation.CenterScreen,Title="Translation Engine"};
  win.Loaded+=async (_,_)=>{
   try{
    win.Activate();
    await Task.Delay(350);
    var hwnd=new System.Windows.Interop.WindowInteropHelper(win).Handle;
    if(TranslatorInput.GetForegroundWindow()!=hwnd)throw new Exception("Test window inactive");
    var settings=new TranslatorPreferences{Provider="opus",LiveScreen=true,WindowOnly=true,CaptureEngine="WGC",DirectionMode="fixed",SourceLanguage="en",TargetLanguage="ru"};
    const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
    using var runtime=(TranslatorRuntime)Activator.CreateInstance(typeof(TranslatorRuntime),flags,null,[settings,scratch,Process.GetCurrentProcess()],null);
    var toggle=typeof(TranslatorRuntime).GetMethod("ToggleLive",flags);
    win.Activate();
    await Task.Delay(350);
    Check(TranslatorInput.GetForegroundWindow()==hwnd,"target foreground before Live");
    toggle.Invoke(runtime,null);
    foreach(string term in new[]{"двер","игр"}){
     bool seen=false;
     for(int i=0;i<80;i++){
      await Task.Delay(200);
      if(TranslatorInput.GetForegroundWindow()!=hwnd)throw new Exception("Lost focus");
      seen=app.Windows.OfType<Window>().Select(w=>w.Content).OfType<System.Windows.Controls.Canvas>()
       .SelectMany(canvas=>canvas.Children.OfType<System.Windows.Controls.Border>())
       .Any(border=>border.Child is System.Windows.Controls.TextBlock t&&t.Text.Contains(term,StringComparison.OrdinalIgnoreCase));
      if(seen)break;
     }
     Check(seen,"Live overlay without activation · "+term);
     label.Text="Save the game.";
    }
    toggle.Invoke(runtime,null);
    await Task.Delay(500);
    Check(app.Windows.Count==1,"Live stop");
    passed.TrySetResult(true);
   }catch(Exception e){passed.TrySetException(e);}
   finally{app.Shutdown();}
  };
  app.Run(win);
 }){IsBackground=true};
 main.SetApartmentState(ApartmentState.STA);main.Start();
 await passed.Task.WaitAsync(TimeSpan.FromSeconds(45));
}
