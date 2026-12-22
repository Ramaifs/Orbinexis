using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using Studio;

partial class Program {
 const BindingFlags FirefoxProbeMembers=BindingFlags.Instance|BindingFlags.NonPublic;
 static async Task<int> CheckFirefoxDriver(string targetFamily="firefox") {
  var assembly=typeof(RuntimeSession).Assembly;
  var browserType=assembly.GetType("Studio.TranslatorBrowser",true);
  var installed=(IEnumerable<object>)browserType.GetMethod("Installed",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,[]);
  object selected=installed.FirstOrDefault(item=>(string)item.GetType().GetProperty("Family").GetValue(item)==targetFamily);
  string executable=(string)selected?.GetType().GetProperty("Executable").GetValue(selected);
  if(string.IsNullOrEmpty(executable)) {
   Check(false,$"{targetFamily} executable was not found");
   return 1;
  }
  Console.WriteLine($"Testing {targetFamily}: {executable}");
  var type=assembly.GetType("Studio.FirefoxDesktopTranslator",true);
  using var driver=(IDisposable)Activator.CreateInstance(type,FirefoxProbeMembers,null,[executable,"google-firefox","normal",1.5],null);
  var translate=type.GetMethod("Translate",FirefoxProbeMembers);
  async Task<(string Text,string Source)> Call(string sample,string from,string to) {
   var task=(Task)translate.Invoke(driver,[sample,from,to,CancellationToken.None,Type.Missing]);
   await task.ConfigureAwait(false);
   object value=task.GetType().GetProperty("Result").GetValue(task);
   return ((string)value.GetType().GetProperty("Text").GetValue(value),(string)value.GetType().GetProperty("SourceLanguage").GetValue(value));
  }
  try {
   var cases=targetFamily!="firefox"
    ?new[] {
     ("Привет","ru","en","hello|hi","ru"),
     ("Good evening!","en","ru","добрый вечер","en"),
     ("Guten Morgen!","de","ru","доброе утро","de"),
     ("おはようございます","ja","en","good morning","ja"),
     ("早上好","zh","en","good morning","zh"),
     ("Guten Morgen!",(string)null,"ru","доброе утро","de"),
     ("早上好",(string)null,"en","good morning","zh")
    }
    :new[] {
     ("Привет","ru","en","hello|hi","ru"),
     ("Good evening!","en","ru","добрый вечер","en"),
     ("Guten Morgen!","de","ru","доброе утро","de"),
     ("Доброе утро!","ru","de","guten morgen","ru"),
     ("おはようございます","ja","en","good morning","ja"),
     ("Good morning!","en","ja","おはよう","en"),
     ("Доброго ранку!","uk","ru","доброе утро","uk"),
     ("Доброе утро!","ru","uk","доброго ранку","ru"),
     ("早上好","zh","en","good morning","zh"),
     ("Good morning!","en","zh","早上好","en"),
     ("Buenos días","es","en","good morning","es"),
     ("Bonjour","fr","ru","привет|добрый день|доброе утро","fr"),
     ("Buongiorno","it","en","good morning","it"),
     ("Bom dia","pt","en","good morning","pt"),
     ("Dzień dobry","pl","ru","добрый день|доброе утро","pl"),
     ("Günaydın","tr","en","good morning","tr"),
     ("안녕하세요","ko","en","hello|hi","ko"),
     ("Guten Morgen!",(string)null,"ru","доброе утро","de"),
     ("Привіт, як справи?",(string)null,"en","hello|hi","uk"),
     ("早上好",(string)null,"en","good morning","zh")
    };
   foreach(var (sample,from,to,expected,expectedSource) in cases) {
    var started=Stopwatch.StartNew();
    var answer=await Call(sample,from,to);
    Check(expected.Split('|').Any(value=>answer.Text.Contains(value,StringComparison.OrdinalIgnoreCase))&&
     answer.Source==expectedSource,
     $"{targetFamily} returned {from??"auto"} -> {to} (source={answer.Source}) in {started.ElapsedMilliseconds} ms");
   }
   bool sameRejected=false;
   try {await Call("Доброе утро!",null,"ru");}
   catch(InvalidDataException){sameRejected=true;}
   Check(sameRejected,$"{targetFamily} rejects auto-detection when source equals target");
  }catch(Exception error) {Check(false,error.GetBaseException().Message);}
  return failures==0?0:1;
 }
 static int FirefoxField(string directory) {
  var app=new Application();
  var input=new TextBox{FontSize=23,Margin=new(12),AcceptsReturn=true};
  var password=new PasswordBox{FontSize=23,Margin=new(12)};
  var editor=new Window{Title="Orbinexis · тестовое поле",Width=465,Height=150,Content=input,WindowStartupLocation=WindowStartupLocation.CenterScreen};
  var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
  var timer=Stopwatch.StartNew();
  string previous=null;
  poll.Tick+=(_,_)=>{
   if(timer.Elapsed>TimeSpan.FromSeconds(110)){editor.Close();return;}
   if(previous==null)editor.Activate();
   if(GetForegroundWindow()!=new WindowInteropHelper(editor).Handle)return;
   string command=Path.Combine(directory,"source.json");
   if(!File.Exists(command))return;
   string current;
   try{current=File.ReadAllText(command);}catch(IOException){return;}
   if(current==previous)return;
   var phrase=JsonSerializer.Deserialize<FirefoxPhrase>(current);
   if(phrase.Protected) {
    editor.Content=password;editor.UpdateLayout();password.Password=phrase.Text;Keyboard.Focus(password);password.SelectAll();
   }else {
    editor.Content=input;editor.UpdateLayout();input.Text=phrase.Text;Keyboard.Focus(input);
    if(phrase.CaretOnly)input.Select(0,0);else input.SelectAll();
   }
   previous=current;
   File.WriteAllText(Path.Combine(directory,"ready.txt.next"),phrase.Number.ToString());
   File.Move(Path.Combine(directory,"ready.txt.next"),Path.Combine(directory,"ready.txt"),true);
  };
  poll.Start();
  app.Run(editor);
  return 0;
 }
 static int CheckFirefoxDesktop(string directory,string family="firefox") {
  directory=Path.GetFullPath(directory);
  Directory.CreateDirectory(directory);
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  app.Dispatcher.BeginInvoke(new Action(async()=>{
   Process editor=null;
   IDisposable runtime=null;
   int browserPid=0;
   try {
    var assembly=Assembly.Load("Studio");
    var method=assembly.GetType("Studio.TranslatorRuntime",true);
    var optionsType=assembly.GetType("Studio.TranslatorPreferences",true);
    var browserType=assembly.GetType("Studio.TranslatorBrowser",true);
    var installed=(IEnumerable<object>)browserType.GetMethod("Installed",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,[]);
    object selectedBrowser=installed.FirstOrDefault(item=>(string)item.GetType().GetProperty("Family").GetValue(item)==family);
    string executable=(string)selectedBrowser?.GetType().GetProperty("Executable").GetValue(selectedBrowser)
     ??throw new InvalidOperationException($"{family} executable was not found.");
    var options=JsonSerializer.Deserialize(JsonSerializer.Serialize(new {
     Provider="google-firefox",Enabled=true,DirectionMode="legacy",BackgroundBrowser=executable,
     TranslateKey="Ctrl + Alt + Shift + U",SpeakKey="Ctrl + Alt + Shift + Y"
    }),optionsType);
    using var owner=Process.GetCurrentProcess();
    runtime=(IDisposable)Activator.CreateInstance(method,FirefoxProbeMembers,null,[options,directory,owner],null);
    var request=method.GetMethod("Request",FirefoxProbeMembers);
    var inputCapture=method.Assembly.GetType("Studio.TranslatorInput",true).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic);
    var capture=method.GetMethod("Start",FirefoxProbeMembers);
    var overlayField=method.GetField("overlay",FirefoxProbeMembers);
    var resultField=method.GetField("result",FirefoxProbeMembers);
    var driver=method.GetField("firefox",FirefoxProbeMembers).GetValue(runtime);
    var connectionField=driver.GetType().GetField("connection",FirefoxProbeMembers);
    string DesktopName(IntPtr desktop) {
     var text=new StringBuilder(160);
     return desktop!=IntPtr.Zero&&GetUserObjectInformation(desktop,2,text,320,out _)?text.ToString():"";
    }
    string InputDesktopName() {
     IntPtr desktop=OpenInputDesktop(0,false,1);
     try{return DesktopName(desktop);}
     finally{if(desktop!=IntPtr.Zero)CloseDesktop(desktop);}
    }
    int ReadBrowserPid() {
     var connection=connectionField.GetValue(driver);
     var browser=connection?.GetType().GetField("browser",FirefoxProbeMembers).GetValue(connection);
     return (browser?.GetType().GetField("process",FirefoxProbeMembers).GetValue(browser) as Process)?.Id??0;
    }
    (string Name,int[] Windows) FirefoxDesktop() {
     var connection=connectionField.GetValue(driver);
     var browser=connection?.GetType().GetField("browser",FirefoxProbeMembers).GetValue(connection);
     var handle=(SafeHandleZeroOrMinusOneIsInvalid)browser?.GetType().GetField("desktop",FirefoxProbeMembers).GetValue(browser);
     if(handle==null||handle.IsInvalid)return ("",[]);
     var pids=new HashSet<int>();
     EnumDesktopWindows(handle.DangerousGetHandle(),(window,_)=>{
      GetWindowThreadProcessId(window,out uint pid);
      if(pid!=0&&IsWindowVisible(window))pids.Add((int)pid);
      return true;
     },IntPtr.Zero);
     return (DesktopName(handle.DangerousGetHandle()),pids.ToArray());
    }
    async Task WaitFor(Func<bool> match,int milliseconds,string name) {
     var elapsed=Stopwatch.StartNew();
     while(elapsed.ElapsedMilliseconds<milliseconds) {
      if(match())return;
      await Task.Delay(55);
     }
     if(overlayField.GetValue(runtime) is Window window) {
      var details=All<TextBox>(window).FirstOrDefault(box=>box.IsVisible)?.Text;
      if(!string.IsNullOrWhiteSpace(details)&&details.Length<=250)Console.WriteLine("Overlay status: "+details);
     }
     throw new InvalidOperationException(name);
    }
    var launch=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"StudioPages.exe")){UseShellExecute=false};
    launch.ArgumentList.Add("--firefox-field");launch.ArgumentList.Add(directory);
    editor=Process.Start(launch)??throw new InvalidOperationException("Synthetic source did not start.");
    await WaitFor(()=>{editor.Refresh();return editor.MainWindowHandle!=IntPtr.Zero&&editor.MainWindowHandle==GetForegroundWindow();},
     7000,"Synthetic source did not receive focus.");
    IntPtr originalWindow=editor.MainWindowHandle;
    string inputDesktop=InputDesktopName();
    if(inputDesktop.Length==0)throw new IOException("Unable to identify the input desktop.");
    capture.Invoke(runtime,[]);
    string command=Path.Combine(directory,"source.json");
    string ready=Path.Combine(directory,"ready.txt");
    async Task Prepare(FirefoxPhrase phrase) {
     File.WriteAllText(command+".next",JsonSerializer.Serialize(phrase));
     File.Move(command+".next",command,true);
     await WaitFor(()=>{
      if(!File.Exists(ready))return false;
      try{return File.ReadAllText(ready)==phrase.Number.ToString();}
      catch(IOException){return false;}
     },4500,"Source selection was not prepared.");
     await Task.Delay(150);
    }
    await Prepare(new FirefoxPhrase(0,"synthetic-password","",Protected:true));
    await WaitFor(()=>{
     var source=AutomationElement.FocusedElement;
     return source.Current.ProcessId==editor.Id&&source.Current.IsPassword;
    },3000,"UI Automation did not observe the protected fixture.");
    if(await Task.Run(()=>inputCapture.Invoke(null,[true,new HashSet<string>()]))!=null)
     throw new InvalidOperationException("The translator captured a protected field.");
    request.Invoke(runtime,[true,null]);
    await Task.Delay(350);
    Check(ReadBrowserPid()==0&&overlayField.GetValue(runtime)==null,"protected field is rejected without opening Firefox or the overlay");
    foreach(var phrase in new[]{new FirefoxPhrase(1,"Привет","hello|hi"),new FirefoxPhrase(2,"Good evening!","добрый вечер")}) {
     await Prepare(phrase);
     var source=AutomationElement.FocusedElement;
     if(source.Current.ProcessId!=editor.Id||!source.TryGetCurrentPattern(TextPattern.Pattern,out var pattern)||
        ((TextPattern)pattern).GetSelection().Single().GetText(100)!=phrase.Text)
      throw new InvalidOperationException("UI Automation did not observe the selected synthetic text.");
     object selected=await Task.Run(()=>inputCapture.Invoke(null,[true,new HashSet<string>()]));
     if(selected==null)throw new InvalidOperationException("The Translator input capture rejected the synthetic selection.");
     var inputType=selected.GetType();
     if(!(bool)inputType.GetProperty("CanReplace",FirefoxProbeMembers).GetValue(selected))
      throw new InvalidOperationException("The synthetic source did not support replacement before the selection changed.");
     Console.WriteLine($"PASS Runtime captured the synthetic selection {phrase.Number}.");
     int focusChanges=0;
     int desktopChanges=0;
     int samples=0;
     void Sample() {
      Interlocked.Increment(ref samples);
      if(GetForegroundWindow()!=originalWindow)Interlocked.Increment(ref focusChanges);
      if(InputDesktopName()!=inputDesktop)Interlocked.Increment(ref desktopChanges);
     }
     var elapsed=Stopwatch.StartNew();
     using(var sampler=new Timer(_=>Sample(),null,0,35)) {
      request.Invoke(runtime,[true,selected]);
      await WaitFor(()=>resultField.GetValue(runtime) is string text&&phrase.Expected.Split('|').Any(expected=>text.Contains(expected,StringComparison.OrdinalIgnoreCase))&&
       overlayField.GetValue(runtime) is Window {IsVisible:true},34000,$"Firefox did not return synthetic translation {phrase.Number}.");
      Sample();
     }
     if(focusChanges!=0||desktopChanges!=0||!AutomationElement.FocusedElement.Equals(source))
      throw new InvalidOperationException($"During request {phrase.Number}, foreground changed {focusChanges} times and desktop changed {desktopChanges} times.");
     int pid=ReadBrowserPid();
     if(pid==0||browserPid!=0&&pid!=browserPid)throw new InvalidOperationException("The Firefox instance was not reused.");
     browserPid=pid;
     Console.WriteLine($"PASS request {phrase.Number}, {samples} samples, {elapsed.ElapsedMilliseconds} ms, Firefox PID {pid}");
     var isolated=FirefoxDesktop();
     if(!isolated.Name.StartsWith("OrbinexisTranslator-",StringComparison.Ordinal)||isolated.Name==inputDesktop)
      throw new InvalidOperationException("The Firefox desktop handle does not identify a separate desktop.");
     Console.WriteLine($"     Source HWND 0x{originalWindow:X}, input desktop {inputDesktop}, Firefox desktop {isolated.Name}, same focused control.");
     Console.WriteLine($"     Visible top-level window owners on that desktop: {string.Join(", ",isolated.Windows)}.");
    }
    await Prepare(new FirefoxPhrase(3,"Good evening!","",CaretOnly:true));
    var popup=(Window)overlayField.GetValue(runtime);
    method.GetMethod("Apply",FirefoxProbeMembers).Invoke(runtime,[]);
    await WaitFor(()=>All<System.Windows.Controls.TextBlock>(popup).Any(text=>text.IsVisible&&text.Text.Contains("выделение изменилось")),
     4000,"The translator did not reject a changed selection.");
    var unchanged=(ValuePattern)AutomationElement.FocusedElement.GetCurrentPattern(ValuePattern.Pattern);
    Check(unchanged.Current.Value=="Good evening!","stale replacement leaves the source field untouched");
    var shutdown=Stopwatch.StartNew();
    using var stopped=Process.GetProcessById(browserPid);
    runtime.Dispose();runtime=null;
    await stopped.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
    Check(shutdown.Elapsed<TimeSpan.FromSeconds(8),$"translator and Firefox shut down in {shutdown.ElapsedMilliseconds} ms");
    Console.WriteLine("PASS disposing translator terminates the dedicated Firefox.");
   }catch(ArgumentException)when(runtime==null&&browserPid!=0) {
    Console.WriteLine("PASS disposing translator terminates the dedicated Firefox.");
   }catch(Exception error) {
    Check(false,error.GetBaseException().Message);
   }finally {
    runtime?.Dispose();
    if(editor!=null) {
     using(editor)if(!editor.HasExited){editor.CloseMainWindow();if(!editor.WaitForExit(3000))editor.Kill();}
    }
    app.Shutdown(failures==0?0:1);
   }
  }));
  return app.Run();
 }
 static async Task<int> CheckExtensionLive(string family,string studioExe,string extDir) {
  var assembly=typeof(RuntimeSession).Assembly;
  var browserType=assembly.GetType("Studio.TranslatorBrowser",true);
  var bridgeType=assembly.GetType("Studio.TranslatorBrowserBridge",true);
  var installed=(IEnumerable<object>)browserType.GetMethod("Installed",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,[]);
  object selected=installed.FirstOrDefault(item=>(string)item.GetType().GetProperty("Family").GetValue(item)==family);
  string executable=(string)selected?.GetType().GetProperty("Executable").GetValue(selected);
  if(string.IsNullOrEmpty(executable)){Check(false,$"{family} executable not found");return 1;}
  Console.WriteLine($"Extension live test {family}: {executable}");
  string hostName=(string)bridgeType.GetField("Name",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  string origin=(string)bridgeType.GetField("Origin",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Orbinexis Studio","Browser");
  Directory.CreateDirectory(dir);
  string manifestFile=Path.Combine(dir,$"translator-host-{(family=="edge"?"edge":"chrome")}.json");
  File.WriteAllText(manifestFile,JsonSerializer.Serialize(new {
   name=hostName,description="Orbinexis Runtime translation bridge",path=Path.GetFullPath(studioExe),type="stdio",
   allowed_origins=new[]{origin}
  }));
  string regBrowser=family=="edge"?@"Microsoft\Edge":@"Google\Chrome";
  using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"Software\{regBrowser}\NativeMessagingHosts\{hostName}"))
   key.SetValue("",manifestFile,Microsoft.Win32.RegistryValueKind.String);
  var connectedTcs=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  Action<bool> onConnected=active=>{if(active)connectedTcs.TrySetResult();};
  using var bridge=(IDisposable)Activator.CreateInstance(bridgeType,FirefoxProbeMembers,null,[executable,onConnected,null],null);
  string profile=Directory.CreateTempSubdirectory("OrbinexisExtLive-").FullName;
  Process browser=null;
  using var socket=new System.Net.WebSockets.ClientWebSocket();
  try {
   var start=new ProcessStartInfo(executable){UseShellExecute=false};
   foreach(string arg in new[]{$"--user-data-dir={profile}","--remote-debugging-port=0","--no-first-run","--no-default-browser-check",
    "--disable-extensions-except="+Path.GetFullPath(extDir),"--load-extension="+Path.GetFullPath(extDir),"about:blank"})
    start.ArgumentList.Add(arg);
   browser=Process.Start(start)??throw new InvalidOperationException("Browser did not start.");
   string portFile=Path.Combine(profile,"DevToolsActivePort");
   var deadline=Stopwatch.StartNew();
   while(!File.Exists(portFile)&&!browser.HasExited&&deadline.Elapsed<TimeSpan.FromSeconds(25))await Task.Delay(150);
   if(!File.Exists(portFile))throw new IOException($"{family} did not create DevToolsActivePort.");
   var lines=File.ReadAllText(portFile).Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
   socket.Options.Proxy=null;
   await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{lines[0]}{lines[1]}"),CancellationToken.None);
   int nextId=0;
   async Task<System.Text.Json.Nodes.JsonNode> Cdp(string m,object p,string sid=null) {
    int id=++nextId;
    byte[] bytes=sid==null?JsonSerializer.SerializeToUtf8Bytes(new{id,method=m,@params=p})
     :JsonSerializer.SerializeToUtf8Bytes(new{id,method=m,@params=p,sessionId=sid});
    await socket.SendAsync(bytes,System.Net.WebSockets.WebSocketMessageType.Text,true,CancellationToken.None);
    var buf=new byte[8192];
    while(true) {
     using var ms=new MemoryStream();
     System.Net.WebSockets.WebSocketReceiveResult r;
     do{r=await socket.ReceiveAsync(buf,CancellationToken.None);ms.Write(buf,0,r.Count);}while(!r.EndOfMessage);
     var node=System.Text.Json.Nodes.JsonNode.Parse(ms.GetBuffer().AsSpan(0,(int)ms.Length));
     if(node?["id"]?.GetValue<int>()==id)return node["result"];
    }
   }
   var waitWorker=Stopwatch.StartNew();
   bool loaded=false;
   while(!loaded&&waitWorker.Elapsed<TimeSpan.FromSeconds(15)) {
    var targets=await Cdp("Target.getTargets",new{});
    loaded=(targets?["targetInfos"]?.AsArray()??[]).Any(t=>(t?["url"]?.GetValue<string>()??"").StartsWith(origin,StringComparison.OrdinalIgnoreCase));
    if(!loaded)await Task.Delay(250);
   }
   if(!loaded)throw new IOException($"{family} did not load extension 0.1.3 worker.");
   string targetId=(await Cdp("Target.createTarget",new{url=origin+"popup.html"}))?["targetId"]?.GetValue<string>()
    ??throw new IOException($"{family} could not open popup.html.");
   string sid=(await Cdp("Target.attachToTarget",new{targetId,flatten=true}))?["sessionId"]?.GetValue<string>();
   for(int wait=0;wait<40;wait++) {
    var ready=(await Cdp("Runtime.evaluate",new{expression="document.readyState==='complete'&&Boolean(document.querySelector('#toggle'))&&document.querySelector('#status')?.textContent!=='Проверяю связь с Runtime…'",returnByValue=true},sid))?["result"]?["value"]?.GetValue<bool>()??false;
    if(ready)break;
    await Task.Delay(250);
   }
   var before=(await Cdp("Runtime.evaluate",new{expression="JSON.stringify({ready:document.readyState,href:location.href,btn:document.querySelector('#toggle')?.textContent,status:document.querySelector('#status')?.textContent})",returnByValue=true},sid))?["result"]?["value"]?.GetValue<string>();
   Console.WriteLine($"Popup before click ({family}): {before}");
   await Cdp("Runtime.evaluate",new{expression="document.querySelector('#toggle')?.click()",returnByValue=true},sid);
   try {
    await connectedTcs.Task.WaitAsync(TimeSpan.FromSeconds(15));
   }catch(TimeoutException) {
    var st=(await Cdp("Runtime.evaluate",new{expression="document.querySelector('#status')?.textContent||''",returnByValue=true},sid))?["result"]?["value"]?.GetValue<string>();
    throw new TimeoutException($"Timed out waiting for Native Messaging. Popup status: {st}");
   }
   Check(true,$"{family} extension 0.1.3 connected via Native Messaging and matched executable");
   var translate=bridgeType.GetMethod("Translate",FirefoxProbeMembers);
   async Task<(string Text,string Source)> Ask(string sample,string from,string to) {
    var task=(Task)translate.Invoke(bridge,[sample,from,to,CancellationToken.None]);
    await task.ConfigureAwait(false);
    object val=task.GetType().GetProperty("Result").GetValue(task);
    return ((string)val.GetType().GetProperty("Text").GetValue(val),(string)val.GetType().GetProperty("SourceLanguage").GetValue(val));
   }
   var r1=await Ask("Guten Morgen!","de","ru");
   Check(r1.Text.Contains("доброе утро",StringComparison.OrdinalIgnoreCase)&&r1.Source=="de",$"{family} extension translated de -> ru");
   var r2=await Ask("早上好",null,"en");
   Check(r2.Text.Contains("good morning",StringComparison.OrdinalIgnoreCase)&&r2.Source=="zh",$"{family} extension auto-detected zh -> en");
  }catch(Exception error){Check(false,$"{family} extension failed: {error.GetBaseException().Message}");}
  finally {
   try{if(browser!=null&&!browser.HasExited){browser.Kill(true);browser.WaitForExit(3000);}}catch{}
   browser?.Dispose();
   try{Directory.Delete(profile,true);}catch{}
  }
  return failures==0?0:1;
 }
 static async Task<int> CheckWebAdapters(string targetFamily="edge") {
  var assembly=typeof(RuntimeSession).Assembly;
  var browserType=assembly.GetType("Studio.TranslatorBrowser",true);
  var installed=(IEnumerable<object>)browserType.GetMethod("Installed",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,[]);
  object selected=installed.FirstOrDefault(item=>(string)item.GetType().GetProperty("Family").GetValue(item)==targetFamily);
  string executable=(string)selected?.GetType().GetProperty("Executable").GetValue(selected);
  if(string.IsNullOrEmpty(executable)) {
   Check(false,$"{targetFamily} executable was not found");
   return 1;
  }
  Console.WriteLine($"Testing all 4 web adapters on {targetFamily}: {executable}");
  var type=assembly.GetType("Studio.FirefoxDesktopTranslator",true);
  var translate=type.GetMethod("Translate",FirefoxProbeMembers);
  var suites=new (string Provider,(string Sample,string From,string To,string Expected,string ExpectedSource)[] Cases)[] {
   ("google-firefox",[("Good morning!","en","ru","доброе утро","en"),("Guten Morgen!",null,"ru","доброе утро","de")]),
   ("microsoft-web",[("Good morning!","en","ru","доброе утро","en"),("Guten Morgen!",null,"ru","доброе утро","de"),("你好世界","zh","en","hello","zh")]),
   ("deepl-web",[("Good morning!","en","ru","доброе утро","en"),("你好世界","zh","en","hello","zh"),("おはようございます","ja","ru","доброе утро","ja")]),
   ("yandex-web",[("Good morning!","en","ru","доброе утро","en"),("Guten Morgen!",null,"ru","доброе утро","de"),("你好世界","zh","en","hello","zh")])
  };
  var activeProp=type.GetProperty("HasActiveConnection",FirefoxProbeMembers);
  var warmup=type.GetMethod("Warmup",FirefoxProbeMembers);
  try {
   using var releaseDriver=(IDisposable)Activator.CreateInstance(type,FirefoxProbeMembers,null,[executable,"google-firefox","release",1.5],null);
   var t=(Task)translate.Invoke(releaseDriver,["Good morning!","en","ru",CancellationToken.None,Type.Missing]);
   await t.ConfigureAwait(false);
   Check(!(bool)activeProp.GetValue(releaseDriver),$"release speed mode closes the isolated {targetFamily} immediately after translation");
  }catch(Exception error) {Check(false,$"release speed mode failed: {error.GetBaseException().Message}");}
  try {
   using var fastDriver=(IDisposable)Activator.CreateInstance(type,FirefoxProbeMembers,null,[executable,"google-firefox","fast",1.5],null);
   warmup.Invoke(fastDriver,[]);
   var sw=Stopwatch.StartNew();
   while(!(bool)activeProp.GetValue(fastDriver)&&sw.ElapsedMilliseconds<15000)await Task.Delay(150);
   Check((bool)activeProp.GetValue(fastDriver),$"fast speed mode warms up isolated {targetFamily} in {sw.ElapsedMilliseconds} ms before any translation");
   var t=(Task)translate.Invoke(fastDriver,["Good morning!","en","ru",CancellationToken.None,Type.Missing]);
   await t.ConfigureAwait(false);
   Check((bool)activeProp.GetValue(fastDriver),$"fast speed mode keeps isolated {targetFamily} alive after translation");
  }catch(Exception error) {Check(false,$"fast speed mode failed: {error.GetBaseException().Message}");}
  foreach(var (providerId,cases) in suites) {
   try {
    using var driver=(IDisposable)Activator.CreateInstance(type,FirefoxProbeMembers,null,[executable,providerId,"normal",1.5],null);
    foreach(var (sample,from,to,expected,expectedSource) in cases) {
     var sw=Stopwatch.StartNew();
     var task=(Task)translate.Invoke(driver,[sample,from,to,CancellationToken.None,Type.Missing]);
     await task.ConfigureAwait(false);
     object val=task.GetType().GetProperty("Result").GetValue(task);
     string text=(string)val.GetType().GetProperty("Text").GetValue(val);
     string src=(string)val.GetType().GetProperty("SourceLanguage").GetValue(val);
     Check(expected.Split('|').Any(item=>text.Contains(item,StringComparison.OrdinalIgnoreCase))&&src==expectedSource,
      $"{providerId} ({targetFamily}) {from??"auto"} -> {to} => '{text}' (source={src}) in {sw.ElapsedMilliseconds} ms");
    }
   }catch(Exception error) {
    Check(false,$"{providerId} ({targetFamily}) failed: {error.GetBaseException().Message}");
   }
  }
  return failures==0?0:1;
 }
 sealed record FirefoxPhrase(int Number,string Text,string Expected,bool Protected=false,bool CaretOnly=false);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 delegate bool DesktopWindowCallback(IntPtr window,IntPtr parameter);
 [DllImport("user32.dll")]static extern bool EnumDesktopWindows(IntPtr desktop,DesktopWindowCallback callback,IntPtr parameter);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
 [DllImport("user32.dll")]static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
 [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern bool GetUserObjectInformation(IntPtr handle,int index,StringBuilder buffer,int bytes,out int needed);
}
