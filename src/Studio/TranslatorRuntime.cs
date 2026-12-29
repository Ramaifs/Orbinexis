using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Studio;

internal sealed partial class TranslatorRuntime : IDisposable {
 internal const string StatusFile="translator-status.txt";
 const string ConnectionFile="translator-connection.json";
 internal sealed record ConnectionState(string Provider,string BrowserChoice,string Browser,bool Connected,string LastError=null);
 internal static ConnectionState ReadConnection(string configuration) {
  if(configuration==null)return null;
  try {
   string path=Path.Combine(Path.GetDirectoryName(configuration),ConnectionFile);
   return System.Text.Json.JsonSerializer.Deserialize<ConnectionState>(File.ReadAllText(path));
  }catch(Exception error)when(error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){return null;}
 }
 TranslatorPreferences options;
 readonly HashSet<string> allowed;
 readonly HashSet<string> excluded;
 readonly TranslatorHistory history=new();
 long lastEmptyTranslateTick;
 readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
 readonly DispatcherTimer debounce;
 readonly DispatcherTimer selectionRefresh;
 readonly DispatcherTimer foreground;
 readonly DispatcherTimer idleTrim;
 readonly DispatcherTimer ownerWatch;
 readonly HwndSource messages;
 readonly Hook keyboard;
 readonly SemaphoreSlim watchLock=new(1);
 readonly string directory;
 readonly Process owner;
 readonly TranslatorBrowserBridge browserBridge;
 readonly FirefoxDesktopTranslator firefox;
 readonly TranslatorSpeech speech;
 ConnectionState connection;
 readonly Dictionary<TranslatorTone,string> translations=new();
 readonly Dictionary<TranslatorTone,string> imageTranslations=new();
 AutomationElement watched;
 bool watchesSelection,watchesValue,watchesText;
 IntPtr automaticWindow;
 readonly List<(int Id,TranslatorChord Chord)> shortcuts=new();
 TranslatorOverlay overlay;
 TranslatorLanguagePopover languagePopover;
 TranslatorImageWindow imageWindow;
 TranslatorScreenOverlay screenOverlay;
 string languagePopoverTarget="overlay";
 TranslatorInput active;
 TranslatorInput selectionHint;
 Task<TranslatorInput> shortcutCapture;
 CancellationTokenSource pending;
 CancellationTokenSource imagePending;
 CancellationTokenSource screenPending;
 TranslatorImagePayload lastImagePayload;
 byte[] lastTranslatedImageBytes;
 TranslatorOcrBlock[] lastImageBlocks=[];
 ScreenTranslatedBlock[] lastImageRendered=[];
 string lastAutoPastedImageHash;
 string imageSourceText;
 string imageDetectedLanguage;
 TranslatorPair? imageActivePair;
 TranslatorTone imageTone;
 ScreenCaptureResult lastScreenCapture;
 TranslatorOcrBlock[] lastScreenBlocks=[];
 ScreenTranslatedBlock[] lastScreenRendered=[];
 int[] lastScreenFailedIndices=[];
 bool lastScreenWasRegion;
 string screenDetectedLanguage;
 TranslatorPair? screenActivePair;
 string screenQuickAltTarget;
 IntPtr hook;
 int generation,selectionGeneration;
 volatile bool closed;
 bool changing,refreshFocusAfterBrowser,soloAltArmed;
 string dismissed,result;
 TranslatorPair? activePair;
 TranslatorTone attemptedTone;
 TranslatorSynonymGroup[] variants;
 string detectedLanguage;
 string activeLayout;

 TranslatorRuntime(TranslatorPreferences settings,string directory,Process owner) {
  this.directory=directory;
  this.owner=owner;
  options=settings;
  bool background=TranslatorService.IsBackground(options.Provider);
  string choice=background?options.BackgroundBrowser:options.Provider==TranslatorBrowserBridge.Provider?options.ExtensionBrowser:null;
  var browser=TranslatorService.IsBrowser(options.Provider)?TranslatorBrowser.Resolve(choice,background):null;
  connection=new(options.Provider,choice,browser?.Name,false);
  if(options.Provider==TranslatorBrowserBridge.Provider) {
   string executable=choice is null or TranslatorBrowser.Legacy?null:browser?.Executable??"";
   WriteConnection(connection);
   browserBridge=new(executable,connected=>WriteConnection(connection=connection with {Connected=connected,LastError=connected?null:connection.LastError}));
  }else WriteConnection(connection);
  if(background)firefox=new(browser?.Executable??"",options.Provider,options.BackgroundSpeedMode,options.BackgroundIdleMinutes);
  allowed=new((settings.Apps??"").Split(new[]{',',';','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),StringComparer.OrdinalIgnoreCase);
  excluded=new((settings.ExcludedApps??"").Split(new[]{',',';','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),StringComparer.OrdinalIgnoreCase);
  debounce=new(DispatcherPriority.Background,dispatcher){Interval=TimeSpan.FromMilliseconds(Math.Clamp(options.Delay,200,5000))};
  debounce.Tick+=(_,_)=>{debounce.Stop();Request(false);};
  selectionRefresh=new(DispatcherPriority.Background,dispatcher){Interval=TimeSpan.FromMilliseconds(40)};
  selectionRefresh.Tick+=(_,_)=>{
   selectionRefresh.Stop();
   _=RefreshSelection(generation);
  };
  foreground=new(DispatcherPriority.Background,dispatcher){Interval=TimeSpan.FromMilliseconds(150)};
  foreground.Tick+=(_,_)=>{
   if(active==null)return;
   var fg=TranslatorInput.GetForegroundWindow();
   if(fg==active.Window||IsOwnWindow(fg))return;
   if(WaitingForBrowser){languagePopover?.HidePopover();overlay?.Hide();}
   else if(overlay?.CanReplace==true)overlay.SetCanReplace(false);
  };
  idleTrim=new(DispatcherPriority.Background,dispatcher){Interval=TimeSpan.FromSeconds(25)};
  idleTrim.Tick+=(_,_)=>{
   idleTrim.Stop();
   if(closed||IsAnyTranslatorWindowVisible()||pending!=null||imagePending!=null||screenPending!=null)return;
   ReleaseIdleMemory();
  };
  ownerWatch=new(DispatcherPriority.Background,dispatcher){Interval=TimeSpan.FromSeconds(1)};
  var cleared=OcrPackages.CacheStamp;
  string clearedToken=OcrPackages.ReadCacheToken();
  ownerWatch.Tick+=(_,_)=>{
   var stamp=OcrPackages.CacheStamp;
   string token=OcrPackages.ReadCacheToken();
   if(stamp!=cleared||(!string.IsNullOrEmpty(token)&&token!=clearedToken)){
    cleared=stamp;clearedToken=token;
    TranslationEngine.ClearCache();
    firefox?.ClearCache();reserve?.ClearCache();
    translations.Clear();imageTranslations.Clear();
    OcrPackages.WriteCacheAck(token);
   }
   try {if(owner==null||owner.HasExited)Application.Current?.Shutdown();}
   catch(Exception){Application.Current?.Shutdown();}
  };
  messages=new HwndSource(new HwndSourceParameters("Orbinexis.Translator.Hotkeys"){ParentWindow=new IntPtr(-3)});
  keyboard=Keyboard;
  speech=new TranslatorSpeech(dispatcher,tag=>{
   overlay?.SetSpeakingState(tag=="overlay-result"?"result":tag=="overlay-source"?"source":null);
   imageWindow?.SetSpeakingState(tag=="image-result"?"result":tag=="image-source"?"source":null);
   screenOverlay?.SetSpeakingState(tag=="screen");
  });
 }
 internal static void Run(int runtimePid,long start) {
  string directory=Environment.CurrentDirectory;
  try {
   string expected=Path.Combine(directory,"PieMenu.exe");
   using var runtime=ResolveOwner(runtimePid,start,expected);
   if(runtime==null||runtime.HasExited)return;
   long actualStart=runtime.StartTime.ToUniversalTime().Ticks;
   using var lifetime=new Mutex(true,LifetimeName(runtime.Id,actualStart),out bool first);
   if(!first)return;
   // Signal any lingering translator worker from a previous Runtime in this session to exit.
   using var sessionLock=AcquireSessionMutex(out var stopSignal);
   if(sessionLock==null)return;
   try {RunForOwner(runtime,directory,stopSignal);}
   finally {
    stopSignal?.Dispose();
    try{sessionLock.ReleaseMutex();}catch(ApplicationException){}
    try{lifetime.ReleaseMutex();}catch(ApplicationException){}
   }
  }catch(Exception error)when(TranslatorInput.IsExpected(error)||error is IOException or System.Text.Json.JsonException) {
   SaveStatus(directory,"Не удалось запустить модуль переводчика. Проверьте настройки.");
  }
 }
 static Mutex AcquireSessionMutex(out EventWaitHandle stopSignal) {
  stopSignal=null;
  const string mutexName=@"Local\Orbinexis.Translator.Session";
  const string stopName=@"Local\Orbinexis.Translator.Stop";
  var mutex=new Mutex(false,mutexName);
  bool acquired=false;
  try {acquired=mutex.WaitOne(0);}
  catch(AbandonedMutexException){acquired=true;}
  if(!acquired) {
   try {
    if(EventWaitHandle.TryOpenExisting(stopName,out var existing)) {
     using(existing)existing.Set();
    }
   }catch{}
   try {acquired=mutex.WaitOne(TimeSpan.FromSeconds(4));}
   catch(AbandonedMutexException){acquired=true;}
   if(!acquired){mutex.Dispose();return null;}
  }
  stopSignal=new EventWaitHandle(false,EventResetMode.ManualReset,stopName);
  stopSignal.Reset();
  return mutex;
 }
 static Process ResolveOwner(int runtimePid,long start,string expectedExecutable) {
  try {
   var direct=Process.GetProcessById(runtimePid);
   if(!direct.HasExited&&(start==0||direct.StartTime.ToUniversalTime().Ticks==start)&&
      string.Equals(ProcessImagePath(direct),expectedExecutable,StringComparison.OrdinalIgnoreCase))return direct;
   direct.Dispose();
  }catch(ArgumentException){}
  using var self=Process.GetCurrentProcess();
  int session=self.SessionId;
  foreach(var candidate in Process.GetProcessesByName("PieMenu")) {
   try {
    if(!candidate.HasExited&&candidate.SessionId==session&&
       string.Equals(ProcessImagePath(candidate),expectedExecutable,StringComparison.OrdinalIgnoreCase))return candidate;
   }catch(Exception error)when(TranslatorInput.IsExpected(error)){}
   candidate.Dispose();
  }
  return null;
 }
 internal static string LifetimeName(int runtimePid,long start)=>$@"Local\Orbinexis.Translator.{runtimePid}.{start}";
 static void RunForOwner(Process runtime,string directory,EventWaitHandle stopSignal) {
   var options=StudioPreferences.Load(StudioPreferences.DefaultPath).Translator;
   if(!options.Enabled)return;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   using var translator=new TranslatorRuntime(options,directory,runtime);
   string preferencesPath=StudioPreferences.DefaultPath;
   using var changes=new FileSystemWatcher(Path.GetDirectoryName(preferencesPath),Path.GetFileName(preferencesPath));
   void StopIfDisabled() {
    var latest=StudioPreferences.Load(preferencesPath);
    if(latest.Error==null&&!latest.Translator.Enabled) {
     SaveStatus(directory,"Переводчик выключен.");
     app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
    }
   }
   changes.Changed+=(_,_)=>StopIfDisabled();
   changes.Created+=(_,_)=>StopIfDisabled();
   changes.Renamed+=(_,_)=>StopIfDisabled();
   changes.EnableRaisingEvents=true;
   RegisteredWaitHandle stopRegistration=stopSignal!=null
    ?ThreadPool.RegisterWaitForSingleObject(stopSignal,(_,__)=>app.Dispatcher.BeginInvoke(new Action(app.Shutdown)),null,Timeout.Infinite,true)
    :null;
   try {
    translator.Start();
    runtime.Exited+=(_,_)=>app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
    runtime.EnableRaisingEvents=true;
    if(!runtime.HasExited)app.Run();
   }finally {stopRegistration?.Unregister(null);}
 }
 internal static void SaveStatus(string directory,string text) {
  try {File.WriteAllText(Path.Combine(directory,StatusFile),text);}
  catch(Exception error)when(error is IOException or UnauthorizedAccessException){}
 }
 void WriteConnection(ConnectionState state) {
  try {
   string path=Path.Combine(directory,ConnectionFile);
   WorkspaceDocument.WriteAtomic(path,System.Text.Json.JsonSerializer.SerializeToNode(state).AsObject());
  }catch(Exception error)when(error is IOException or UnauthorizedAccessException or ArgumentException){}
 }
 void Start() {
  var conflicts=new List<string>();
  string imgKey=string.IsNullOrWhiteSpace(options.ImageKey)?"Ctrl + Shift + E":options.ImageKey;
  string scrKey=string.IsNullOrWhiteSpace(options.ScreenKey)?"Ctrl + Shift + Y":options.ScreenKey;
  var bindings=new List<(int,string)>{(1,options.TranslateKey),(2,options.SpeakKey),(3,imgKey),(4,scrKey)};
  if(options.WordLookup)bindings.Add((5,string.IsNullOrWhiteSpace(options.WordLookupKey)?"Ctrl + Alt + D":options.WordLookupKey));
  if(options.NoHook)messages.AddHook(HotkeyMessage);
  foreach(var (id,text) in bindings) {
   try {
    var chord=TranslatorChord.Parse(text);
    if(RegisterHotKey(messages.Handle,id,chord.Modifiers|0x4000,chord.Key)) {
     if(!options.NoHook)UnregisterHotKey(messages.Handle,id);
     shortcuts.Add((id,chord));
    }else conflicts.Add(text);
   }catch(InvalidDataException){}
  }
  SaveStatus(directory,conflicts.Count==0?"Переводчик подключён к Runtime.":"Сочетания заняты: "+string.Join(", ",conflicts)+". Измените их в Studio и перезапустите Runtime.");
  if(!options.NoHook)hook=SetWindowsHookEx(13,keyboard,GetModuleHandle(null),0);
  if(!options.NoHook&&hook==IntPtr.Zero)SaveStatus(directory,"Не удалось подключить сочетания переводчика.");
  // Only subscribe to global OS UI Automation focus events when automatic translation is active.
  if(AutoEnabled) {
   uiaSubscribed=true;
   Automation.AddAutomationFocusChangedEventHandler(FocusChanged);
   TrackFocus();
  }
  ownerWatch.Start();
  if(firefox!=null&&options.BackgroundSpeedMode==FirefoxDesktopTranslator.SpeedFast)firefox.Warmup();
  ScheduleIdleTrim(TimeSpan.FromSeconds(4));
 }
 bool uiaSubscribed;
 bool IsAnyTranslatorWindowVisible()=>overlay?.IsVisible==true||imageWindow?.IsVisible==true||screenOverlay?.IsVisible==true||languagePopover?.IsVisible==true||wordWindow?.IsVisible==true;
 void ScheduleIdleTrim(TimeSpan? delay=null) {
  if(closed)return;
  idleTrim.Stop();
  idleTrim.Interval=delay??TimeSpan.FromSeconds(25);
  idleTrim.Start();
 }
 void ReleaseIdleMemory() {
  if(imageWindow?.IsVisible!=true){imageWindow?.Close();imageWindow=null;lastImagePayload=null;lastTranslatedImageBytes=null;lastImageBlocks=[];imageTranslations.Clear();}
  if(screenOverlay?.IsVisible!=true){screenOverlay?.Close();screenOverlay=null;lastScreenCapture=null;lastScreenBlocks=[];}
  if(languagePopover?.IsVisible!=true){languagePopover?.Close();languagePopover=null;}
  GC.Collect(2,GCCollectionMode.Optimized,false);
  TrimWorkingSet();
 }
 internal static void TrimWorkingSet() {
  try {
   using var current=Process.GetCurrentProcess();
   SetProcessWorkingSetSizeEx(current.Handle,new IntPtr(-1),new IntPtr(-1),0);
  }catch{}
 }
 bool AutoFilterIsBlacklist=>string.Equals(options.AutoAppFilterMode,TranslatorInput.FilterBlacklist,StringComparison.OrdinalIgnoreCase);
 bool AutoEnabled=>!TranslatorService.IsBrowser(options.Provider)&&options.Automatic&&(AutoFilterIsBlacklist||allowed.Count>0)&&
  (!TranslatorService.IsCloud(options.Provider)||options.AutomaticCloud);
 bool WaitingForBrowser=>browserBridge!=null&&pending!=null&&active!=null;
 bool IsOwnWindow(IntPtr hwnd)=>(overlay?.OwnsHandle(hwnd)==true)||(languagePopover?.OwnsHandle(hwnd)==true)||(imageWindow?.OwnsHandle(hwnd)==true)||(screenOverlay?.OwnsHandle(hwnd)==true);
 void FocusChanged(object sender,AutomationFocusChangedEventArgs args) {
  if(closed)return;
  int senderPid=0;
  try {
   if(sender is AutomationElement element)senderPid=element.Current.ProcessId;
  }catch(Exception error)when(TranslatorInput.IsExpected(error)){}
  if(senderPid==Environment.ProcessId)return;
  dispatcher.BeginInvoke(new Action(()=>{
   if(closed)return;
   var fg=TranslatorInput.GetForegroundWindow();
   if(IsOwnWindow(fg))return;
   try {
    if(active is {} input&&sender is AutomationElement current&&current.Equals(input.Element)&&fg==input.Window)return;
   }catch(Exception error)when(TranslatorInput.IsExpected(error)){}
   selectionHint=null;
   selectionRefresh.Stop();
   automaticWindow=IntPtr.Zero;
   if(WaitingForBrowser) {
    // A window opened by the extension may briefly receive foreground focus.
    refreshFocusAfterBrowser=true;
    if(fg!=active.Window){languagePopover?.HidePopover();overlay?.Hide();}
    return;
   }
   // Keep the overlay open on accidental clicks; disable replacement if focus left the source field.
   if(active!=null&&overlay?.CanReplace==true)overlay.SetCanReplace(false);
   TrackFocus();
  }));
 }
 async void TrackFocus() {
  int revision=++generation;
  await watchLock.WaitAsync();
  try {
   if(closed||revision!=generation)return;
   var allowedWindow=await Task.Run(()=>{
    Unwatch();
    var element=AutomationElement.FocusedElement;
    if(!TranslatorInput.Usable(element))return IntPtr.Zero;
    watched=element;
    if(element.TryGetCurrentPattern(TextPattern.Pattern,out _)) {
     Automation.AddAutomationEventHandler(TextPattern.TextSelectionChangedEvent,element,TreeScope.Element,SelectionChanged);
     watchesSelection=true;
    }
    if(AutoEnabled&&TranslatorInput.Watchable(element,options.AutoAppFilterMode,allowed,excluded)) {
     if(element.TryGetCurrentPattern(ValuePattern.Pattern,out _)) {
      Automation.AddAutomationPropertyChangedEventHandler(element,TreeScope.Element,ValueChanged,ValuePattern.ValueProperty);
      watchesValue=true;
     }
     if(watchesSelection) {
      Automation.AddAutomationEventHandler(TextPattern.TextChangedEvent,element,TreeScope.Element,TextChanged);
      watchesText=true;
     }
     return TranslatorInput.GetForegroundWindow();
    }
    return IntPtr.Zero;
   });
   if(!closed&&revision==generation) {
    automaticWindow=allowedWindow;
    await RefreshSelection(revision);
   }
  }catch(Exception error)when(TranslatorInput.IsExpected(error)){}
  finally{watchLock.Release();}
 }
 void Unwatch() {
  if(watched==null)return;
  try{
   if(watchesValue)Automation.RemoveAutomationPropertyChangedEventHandler(watched,ValueChanged);
   if(watchesSelection)Automation.RemoveAutomationEventHandler(TextPattern.TextSelectionChangedEvent,watched,SelectionChanged);
   if(watchesText)Automation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent,watched,TextChanged);
  }
  catch(Exception error)when(TranslatorInput.IsExpected(error)){}
  watched=null;watchesValue=false;watchesSelection=false;watchesText=false;
 }
 void SelectionChanged(object sender,AutomationEventArgs args) {
  if(closed)return;
  dispatcher.BeginInvoke(new Action(()=>{
   if(closed)return;
   selectionHint=null;
   selectionGeneration++;
   if(!selectionRefresh.IsEnabled)selectionRefresh.Start();
  }));
 }
 async Task RefreshSelection(int revision) {
  int change=++selectionGeneration;
  selectionHint=null;
  var snapshot=await Task.Run(ReadSelection);
  if(closed||revision!=generation||change!=selectionGeneration)return;
  selectionHint=snapshot;
  if(active is not {Selection:true} input||WaitingForBrowser)return;
  if(input.Matches(snapshot))return;
  if(overlay?.CanReplace==true)overlay.SetCanReplace(false);
 }
 TranslatorInput ReadSelection() {
  try{return TranslatorInput.Capture(true,options.AutoAppFilterMode,allowed,excluded);}
  catch(Exception error)when(TranslatorInput.IsExpected(error)){return null;}
 }
 void ValueChanged(object sender,AutomationPropertyChangedEventArgs args)=>QueueAutomatic();
 void TextChanged(object sender,AutomationEventArgs args)=>QueueAutomatic();
 void QueueAutomatic() {
  if(closed)return;
  dispatcher.BeginInvoke(new Action(()=>{
   if(closed||changing)return;
   Dismiss();
   debounce.Start();
  }));
 }
 async void Speak(TranslatorInput input) {
  try {
   var latest=await Task.Run(ReadSelection);
   if(closed||!input.Matches(latest))return;
   string language=options.DirectionMode switch {
    TranslatorLanguages.Fixed=>options.SourceLanguage,
    TranslatorLanguages.Detect when active is {} current&&current.Matches(input)=>detectedLanguage,
    TranslatorLanguages.Legacy=>TranslatorLanguages.LegacyPair(input.Text).From,
    _=>null
   };
   string error=await speech.ToggleOrSpeakAsync("hotkey",input.Text,language,options.Provider);
   if(error!=null)SaveStatus(directory,error);
  }catch(Exception error)when(TranslatorInput.IsExpected(error)) {
   SaveStatus(directory,"Не удалось озвучить текст.");
  }
 }
 async void SpeakOverlayResult() {
  if(string.IsNullOrWhiteSpace(result))return;
  string lang=activePair?.To??options.TargetLanguage??"en";
  string error=await speech.ToggleOrSpeakAsync("overlay-result",result,lang,options.Provider);
  if(error!=null)overlay?.ShowActionError(error);
 }
 async void SpeakOverlaySource() {
  string text=active?.Text;
  if(string.IsNullOrWhiteSpace(text))return;
  string lang=activePair?.From??detectedLanguage??options.SourceLanguage;
  string error=await speech.ToggleOrSpeakAsync("overlay-source",text,lang,options.Provider);
  if(error!=null)overlay?.ShowActionError(error);
 }
 async void SpeakImageSource() {
  string text=imageWindow?.CurrentSourceText;
  if(string.IsNullOrWhiteSpace(text))return;
  string lang=imageActivePair?.From??imageDetectedLanguage??options.SourceLanguage;
  string error=await speech.ToggleOrSpeakAsync("image-source",text,lang,options.Provider);
  if(error!=null)imageWindow?.ShowError(error,false,false);
 }
 async void SpeakImageResult() {
  string text=imageWindow?.CurrentResultText;
  if(string.IsNullOrWhiteSpace(text))return;
  string lang=imageActivePair?.To??options.TargetLanguage??"en";
  string error=await speech.ToggleOrSpeakAsync("image-result",text,lang,options.Provider);
  if(error!=null)imageWindow?.ShowError(error,false,false);
 }
 async void Request(bool selection,TranslatorInput captured=null) {
  if(overlay?.IsPinned!=true)Dismiss();
  else {pending?.Cancel();pending=null;translations.Clear();}
  var work=new CancellationTokenSource();
  pending=work;
  try {
   var input=captured??await Task.Run(()=>TranslatorInput.Capture(selection,options.AutoAppFilterMode,allowed,excluded));
   if(!Current(work)||(!selection&&input!=null&&dismissed==input.Text))return;
   if(input==null) {
    if(selection) {
     if(options.OpenOnEmptySelection)OpenManualInput();
     else SaveStatus(directory,"Выделение недоступно для чтения. Запрос перевода не отправлен.");
    }
    return;
   }
   active=input;
   activeLayout=options.Layout;
   await Translate(input,options.DefaultTone,work,captured!=null);
  }catch(Exception error)when(TranslatorInput.IsExpected(error)) {
   if(selection&&Current(work))SaveStatus(directory,"Приложение не предоставило доступ к выделенному тексту.");
  }
  finally {Finish(work);}
 }
 TranslatorOverlay EnsureOverlay() {
  if(overlay!=null)return overlay;
  overlay=new TranslatorOverlay(Apply,()=>Dismiss(true),Tone,OpenSettings,Retry,Expand,Collapse,Regenerate,
   ToggleLanguagePopover,SwapLanguages,EditSource,SpeakOverlayResult,SpeakOverlaySource,OpenImageTranslator);
  overlay.VariantChosen+=value=>{
   result=translations[attemptedTone]=value;
   if(active?.Text is {Length:>0} src)history.UpdateLatestTranslation(src,FormatLanguageCaption(activePair,detectedLanguage),value);
  };
  overlay.ConfigureExtras(
   (word,answer)=>TranslationLibrary.SaveQuick(word,answer,"",FormatLanguageCaption(activePair,detectedLanguage)),
   ()=>history.Items,
   entry=>{
    active=new TranslatorInput(null,IntPtr.Zero,entry.Source,null,-1,Rect.Empty,true);
    activeLayout=options.Layout;
    EditSource(entry.Source);
   });
  overlay.SetBackgroundImage(options.UseOverlayImage?options.OverlayBackgroundImage:"",options.OverlayBackgroundOpacity);
  return overlay;
 }
 void OpenManualInput() {
  pending?.Cancel();pending=null;
  activePair=null;detectedLanguage=null;result=null;translations.Clear();
  speech.Stop();debounce.Stop();
  active=new TranslatorInput(null,IntPtr.Zero,"",null,-1,Rect.Empty,true);
  activeLayout=options.Layout=="minimal"?"standard":options.Layout;
  string provider=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  var window=EnsureOverlay();
  window.OpenManualInput(FormatLanguageCaption(activePair,detectedLanguage),provider,activeLayout,
   CanSwapPair(activePair,detectedLanguage),options.TextSize,options.OverlayTheme,
   TranslatorSpeech.EngineCaption(options.Provider),string.IsNullOrWhiteSpace(options.ImageKey)?"Ctrl + Shift + E":options.ImageKey);
  SaveStatus(directory,"Открыто окно ручного ввода переводчика.");
 }
 async Task Translate(TranslatorInput input,TranslatorTone tone,CancellationTokenSource work,bool skipInitialCapture=false) {
  string provider=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  string source=input.Selection||activeLayout=="expanded"?input.Text:null;
  bool canReplace;
  if(input.Element==null||!input.CanReplace||options.NoHook) {
   canReplace=false;
  }else if(skipInitialCapture) {
   canReplace=TranslatorInput.GetForegroundWindow()==input.Window;
  }else {
   var initial=await Task.Run(()=>TranslatorInput.Capture(input.Selection,options.AutoAppFilterMode,allowed,excluded));
   if(!Current(work))return;
   canReplace=input.Matches(initial)&&TranslatorInput.GetForegroundWindow()==input.Window;
  }
  var window=EnsureOverlay();
  foreground.Start();
  var supportedTones=TranslatorLanguages.SupportedTones(options.Provider);
  tone=TranslatorLanguages.CoerceTone(options.Provider,tone);
  bool canRegenerate=TranslatorLanguages.SupportsCustomInstruction(options.Provider);
  attemptedTone=tone;
  string LanguageCaption()=>FormatLanguageCaption(activePair,detectedLanguage);
  bool CanSwap()=>CanSwapPair(activePair,detectedLanguage);
  void Present(string text,bool hasResult,bool busy=false,bool retry=false,bool errorActions=false) =>
   window.Present(input.Anchor,LanguageCaption(),provider,source,text,activeLayout,hasResult,hasResult&&canReplace,
    supportedTones,tone,translations,busy,retry,errorActions,canRegenerate,CanSwap(),options.TextSize,options.OverlayTheme,options.ShowOriginal,
    TranslatorSpeech.EngineCaption(options.Provider),string.IsNullOrWhiteSpace(options.ImageKey)?"Ctrl + Shift + E":options.ImageKey);
  void ShowResult(string translated,TranslatorSynonymGroup[] synonyms=null,long elapsedMs=0,bool fromCache=false,bool fromFallback=false,long browserStartupMs=0,long serviceLatencyMs=0) {
   result=translations[tone]=translated;
   Present(result,true);
   long svcMs=serviceLatencyMs>0?serviceLatencyMs:elapsedMs;
   string fallbackLabel=TranslatorService.ServiceGroup(options.Provider) switch {"microsoft"=>"Microsoft","yandex"=>"Яндекс",_=>"Google"};
   string badge=fromCache?$"{provider} · Кэш (<1 мс)":
    fromFallback?(browserStartupMs>150?$"{fallbackLabel} · Браузер (резерв) · старт {browserStartupMs/1000.0:F1} с · сервис {svcMs} мс":$"{fallbackLabel} · Браузер (резерв) · {svcMs} мс"):
    browserStartupMs>150?$"{provider} · старт браузера {browserStartupMs/1000.0:F1} с · сервис {svcMs} мс":
    svcMs>0?$"{provider} · {svcMs} мс":provider;
   bool saved=TranslationLibrary.IsSavedQuick(input.Text,translated);
   if(!fromCache||synonyms!=null)variants=synonyms;
   window.SetTranslationExtras(synonyms,badge,saved);
   history.Record(input.Text,translated,LanguageCaption(),provider,fromCache?0:svcMs);
  }
  try {
   var pair=activePair??=TranslatorLanguages.Resolve(options,input.Text);
   if(translations.TryGetValue(tone,out string cached)) {ShowResult(cached,variants,0,true,false);return;}
   result=null;variants=null;
   if(input.Selection)SaveStatus(directory,$"Выделение получено. Способ перевода: {provider}.");
   Present("Перевод…",false,busy:true);
   TranslatorResult translated;
   if(firefox!=null)translated=await firefox.Translate(input.Text,pair.From,pair.To,work.Token,tone);
   else if(browserBridge!=null)translated=await browserBridge.Translate(input.Text,pair.From,pair.To,work.Token);
   else translated=await TranslateOne(input.Text,pair,tone,work.Token);
   if(!await WaitForBrowserFocus(input,work))return;
   if(input.Element!=null&&input.CanReplace&&!options.NoHook) {
    var latest=await Task.Run(()=>TranslatorInput.Capture(input.Selection,options.AutoAppFilterMode,allowed,excluded));
    if(!Current(work))return;
    canReplace=input.Matches(latest)&&TranslatorInput.GetForegroundWindow()==input.Window;
   }else {
    if(!Current(work))return;
    canReplace=false;
   }
   if(connection.LastError!=null)WriteConnection(connection=connection with {LastError=null});
   detectedLanguage=translated.SourceLanguage;
   ShowResult(translated.Text,translated.Synonyms,translated.ElapsedMs,translated.FromCache,translated.FromFallbackBrowser,translated.BrowserStartupMs,translated.ServiceLatencyMs);
   if(input.Selection)SaveStatus(directory,"Перевод получен и показан в плашке.");
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error)when(error is InvalidDataException or IOException or InvalidOperationException or ArgumentException or
   System.Net.Http.HttpRequestException or System.Text.Json.JsonException or OperationCanceledException) {
   if(!await WaitForBrowserFocus(input,work))return;
   if(TranslatorService.IsBrowser(options.Provider)&&error is IOException)
    WriteConnection(connection=connection with {LastError="site-no-response"});
   string message=error is System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException?
    "Сервис недоступен. Проверьте подключение и настройки.":error.Message;
   if(input.Selection)SaveStatus(directory,"Запрос перевода завершился ошибкой. Подробности в плашке.");
   Present(message,false,retry:error is not InvalidDataException,errorActions:true);
  }
 }
 async Task<bool> WaitForBrowserFocus(TranslatorInput input,CancellationTokenSource work) {
  if(browserBridge!=null) {
   for(int attempt=0;attempt<20&&Current(work)&&TranslatorInput.GetForegroundWindow()!=input.Window;attempt++)
    await Task.Delay(100);
  }
  return Current(work);
 }
 void Retry() {
  if(active is {} input&&pending==null)TranslateActive(input,attemptedTone);
 }
 void Expand() {
  if(active is not {} input||pending!=null||result==null)return;
  languagePopover?.HidePopover();
  activeLayout="expanded";
  TranslateActive(input,attemptedTone);
 }
 void Collapse() {
  if(active is not {} input||pending!=null||result==null)return;
  languagePopover?.HidePopover();
  activeLayout=options.Layout=="expanded"?"standard":options.Layout;
  TranslateActive(input,attemptedTone);
 }
 void Regenerate() {
  if(active is not {} input||pending!=null||!TranslatorLanguages.SupportsCustomInstruction(options.Provider))return;
  translations.Remove(attemptedTone);
  result=null;
  TranslateActive(input,attemptedTone);
 }
 void Tone(TranslatorTone tone) {
  if(active is not {} input||translations.Count==0||!TranslatorLanguages.SupportsStyles(options.Provider)||pending!=null)return;
  TranslateActive(input,tone);
 }
 void ToggleLanguagePopover(Rect pillRect,Rect overlayRect) {
  if(active==null||pending!=null)return;
  languagePopoverTarget="overlay";
  languagePopover??=new TranslatorLanguagePopover(ApplyLanguageChange,null);
  if(languagePopover.IsVisible){languagePopover.HidePopover();return;}
  string currentSource=options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:activePair?.From;
  string currentTarget=activePair?.To??options.TargetLanguage??"en";
  languagePopover.ImageMode=false;
  languagePopover.Open(pillRect,overlayRect,options.DirectionMode,currentSource,currentTarget,
   detectedLanguage,options.FavoritePairs,TranslatorLanguages.SupportsDetection(options.Provider),options.OverlayTheme=="light");
 }
 void ToggleImageLanguagePopover(Rect pillRect,Rect windowRect) {
  if(imagePending!=null)return;
  languagePopoverTarget="image";
  languagePopover??=new TranslatorLanguagePopover(ApplyLanguageChange,null);
  if(languagePopover.IsVisible){languagePopover.HidePopover();return;}
  string currentSource=options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:imageActivePair?.From;
  string currentTarget=imageActivePair?.To??options.TargetLanguage??"en";
  languagePopover.ImageMode=true;
  languagePopover.CheckPackages=change=>{
   if(lastImagePayload!=null)StartImageTranslation(lastImagePayload,change);
   else if(change.SourceLanguage!=null||TranslatorLanguages.SupportsDetection(options.Provider))ApplyLanguageChange(change);
  };
  languagePopover.Open(pillRect,windowRect,options.DirectionMode,currentSource,currentTarget,
   imageDetectedLanguage,options.FavoritePairs,TranslatorLanguages.SupportsDetection(options.Provider),options.OverlayTheme=="light");
 }
 void ToggleScreenLanguagePopover(Rect pillRect,Rect overlayRect) {
  if(screenPending!=null)return;
  languagePopoverTarget="screen";
  languagePopover??=new TranslatorLanguagePopover(ApplyLanguageChange,null);
  if(languagePopover.IsVisible){languagePopover.HidePopover();return;}
  string currentSource=options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:screenActivePair?.From;
  string currentTarget=screenActivePair?.To??options.TargetLanguage??"en";
  languagePopover.ImageMode=false;
  languagePopover.Open(pillRect,overlayRect,options.DirectionMode,currentSource,currentTarget,
   screenDetectedLanguage,options.FavoritePairs,TranslatorLanguages.SupportsDetection(options.Provider),options.OverlayTheme=="light");
 }
 void SwapLanguages() {
  if(active==null||pending!=null)return;
  string from=activePair?.From??detectedLanguage??options.SourceLanguage;
  string to=activePair?.To??options.TargetLanguage;
  if(string.IsNullOrEmpty(from)||string.IsNullOrEmpty(to)||from==to)return;
  languagePopoverTarget="overlay";
  ApplyLanguageChange(new(TranslatorLanguages.Fixed,to,from));
 }
 void SwapImageLanguages() {
  if(imagePending!=null)return;
  string from=imageActivePair?.From??imageDetectedLanguage??options.SourceLanguage;
  string to=imageActivePair?.To??options.TargetLanguage;
  if(string.IsNullOrEmpty(from)||string.IsNullOrEmpty(to)||from==to)return;
  languagePopoverTarget="image";
  ApplyLanguageChange(new(TranslatorLanguages.Fixed,to,from));
 }
 void SwapScreenLanguages() {
  if(screenPending!=null)return;
  string from=screenActivePair?.From??screenDetectedLanguage??options.SourceLanguage;
  string to=screenActivePair?.To??options.TargetLanguage;
  if(string.IsNullOrEmpty(from)||string.IsNullOrEmpty(to)||from==to)return;
  languagePopoverTarget="screen";
  ApplyLanguageChange(new(TranslatorLanguages.Fixed,to,from));
 }
 void ApplyLanguageChange(TranslatorLanguageChange change) {
  bool reread=change.DirectionMode!=options.DirectionMode||change.SourceLanguage!=options.SourceLanguage||change.TargetLanguage==options.TargetLanguage;
  string direction=change.DirectionMode==TranslatorLanguages.Fixed?(change.SourceLanguage,change.TargetLanguage) switch {
   ("ru","en")=>"ru-en",("en","ru")=>"en-ru",_=>options.Direction
  }:change.DirectionMode==TranslatorLanguages.Legacy?"auto":options.Direction;
  options=options with {
   SchemaVersion=TranslatorLanguages.Schema,
   DirectionMode=change.DirectionMode,
   SourceLanguage=change.SourceLanguage,
   TargetLanguage=change.TargetLanguage,
   Direction=direction
  };
  try {StudioPreferences.Current.UpdateTranslator(options);}
  catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException){}
  if(languagePopoverTarget=="screen"&&screenOverlay?.IsVisible==true) {
   screenActivePair=null;
   screenDetectedLanguage=null;
   UpdateScreenHeader();
   if(lastScreenBlocks.Length>0)RetranslateScreenBlocks();
   else if(lastScreenCapture!=null)StartScreenOcrAndTranslate(lastScreenCapture,null);
   return;
  }
  if(languagePopoverTarget=="image"&&imageWindow?.IsVisible==true) {
   imageActivePair=null;
   imageDetectedLanguage=null;
   imageTranslations.Clear();
   UpdateImageHeader();
   if(reread&&lastImagePayload!=null)StartImageTranslation(lastImagePayload);
   else if(!string.IsNullOrWhiteSpace(imageSourceText))TranslateImageText(imageSourceText,imageTone);
   else if(lastImagePayload!=null)StartImageTranslation(lastImagePayload);
   return;
  }
  if(active is not {} input||pending!=null)return;
  activePair=null;
  detectedLanguage=null;
  result=null;
  translations.Clear();
  TranslateActive(input,attemptedTone);
 }
 string FormatLanguageCaption(TranslatorPair? pair,string detected) {
  if(pair is {} p) {
   string from=p.From??detected;
   string left=from!=null?(p.From==null?"Авто ("+from.ToUpperInvariant()+")":from.ToUpperInvariant()):"Авто";
   return left+" → "+p.To.ToUpperInvariant();
  }
  if(options.DirectionMode==TranslatorLanguages.Legacy)return "Авто RU ↔ EN";
  if(options.DirectionMode==TranslatorLanguages.Detect)return "Авто → "+(options.TargetLanguage??"en").ToUpperInvariant();
  return (options.SourceLanguage??"ru").ToUpperInvariant()+" → "+(options.TargetLanguage??"en").ToUpperInvariant();
 }
 bool CanSwapPair(TranslatorPair? pair,string detected) {
  if(pair is {} p)return (p.From??detected) is {Length:>0} src&&src!=p.To;
  return options.DirectionMode==TranslatorLanguages.Fixed&&options.SourceLanguage!=options.TargetLanguage;
 }
 void UpdateImageHeader() {
  if(imageWindow==null)return;
  string provider=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  imageWindow.UpdateHeader(FormatLanguageCaption(imageActivePair,imageDetectedLanguage),provider,
   CanSwapPair(imageActivePair,imageDetectedLanguage),TranslatorSpeech.EngineCaption(options.Provider));
 }
 void OpenImageTranslator() {
  speech.Stop();
  languagePopover?.HidePopover();
  if(imageWindow==null) {
   imageWindow=new TranslatorImageWindow(
    StartImageTranslation,
    EditImageSource,
    ChangeImageTone,
    RetryImageTranslation,
    ()=>{CloseImageWindow();OpenSettings();},
    ToggleImageLanguagePopover,
    SwapImageLanguages,
    SpeakImageSource,
    SpeakImageResult,
    CloseImageWindow);
   imageWindow.ConfigureExtras(SnipScreenToImageWindow,
    (word,answer)=>TranslationLibrary.SaveQuick(word,answer,"",FormatLanguageCaption(imageActivePair,imageDetectedLanguage)),
    RetryImageWithCandidateLanguage,
    RetranslateSingleImageBlock);
  }
  imageTone=TranslatorLanguages.CoerceTone(options.Provider,options.DefaultTone);
  string provider=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  imageWindow.Open(FormatLanguageCaption(imageActivePair,imageDetectedLanguage),provider,
   CanSwapPair(imageActivePair,imageDetectedLanguage),options.OverlayTheme=="light",TranslatorSpeech.EngineCaption(options.Provider));
  if(options.AutoPasteImageOnOpen)imageWindow.TryAutoPasteFreshClipboard(ref lastAutoPastedImageHash);
 }
 async void SnipScreenToImageWindow() {
  if(closed)return;
  speech.Stop();
  languagePopover?.HidePopover();
  imageWindow?.Hide();
  await Task.Delay(55);
  if(closed)return;
  ScreenCaptureResult capture;
  try {
   using var source=new TranslationCapture(options.CaptureEngine);
   capture=await source.Grab(IntPtr.Zero,false,false,CancellationToken.None);
   if(closed)return;
  }catch(Exception error) {
   OpenImageTranslator();
   imageWindow?.ShowError("Не удалось захватить экран: "+error.Message,false,false);
   return;
  }
  var picked=await TranslatorLiveHud.SelectZoneAsync(
   capture.MonitorDipRect,capture.PixelWidth,capture.PixelHeight,
   "Выделите область для перевода · Esc - отмена",options.OverlayTheme=="light");
  if(closed)return;
  string provider=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  imageWindow?.Open(FormatLanguageCaption(imageActivePair,imageDetectedLanguage),provider,
   CanSwapPair(imageActivePair,imageDetectedLanguage),options.OverlayTheme=="light",TranslatorSpeech.EngineCaption(options.Provider));
  if(picked is not {} rect)return;
  byte[] croppedPng=TranslatorOcr.CropRegionAsPng(capture.Bitmap,rect,out _);
  string label=$"Область экрана · {rect.Width}×{rect.Height}";
  imageWindow?.ShowImagePreview(croppedPng,label);
  StartImageTranslation(new TranslatorImagePayload(croppedPng,"image/png",label));
 }
 void CloseImageWindow() {
  imagePending?.Cancel();imagePending=null;
  speech.Stop();
  if(languagePopoverTarget=="image")languagePopover?.HidePopover();
  lastImagePayload=null;
  lastTranslatedImageBytes=null;
  lastImageBlocks=[];
  imageTranslations.Clear();
  if(imageWindow!=null) {
   var win=imageWindow;
   imageWindow=null;
   try{win.Close();}catch{}
  }
  ScheduleIdleTrim(TimeSpan.FromSeconds(8));
 }
 void UpdateScreenHeader() {
  screenOverlay?.UpdateHeader(FormatLanguageCaption(screenActivePair,screenDetectedLanguage),
   CanSwapPair(screenActivePair,screenDetectedLanguage),TranslatorSpeech.EngineCaption(options.Provider));
 }
 async void TriggerScreenTranslator() {
  if(options.LiveScreen){wordWindow?.Hide();overlay?.Hide();ToggleLive();return;}
  speech.Stop();
  languagePopover?.HidePopover();
  overlay?.Hide();
  imageWindow?.Hide();
  bool wasOpen=screenOverlay?.IsVisible==true;
  if(wasOpen) {
   screenOverlay.Hide();
   await Task.Delay(55);
   if(closed)return;
  }
  ScreenCaptureResult capture;
  try {
   using var source=new TranslationCapture(options.CaptureEngine);
   capture=await source.Grab(options.WindowOnly?TranslatorInput.GetForegroundWindow():IntPtr.Zero,false,true,CancellationToken.None);
   if(closed)return;
  }catch(Exception error) {
   SaveStatus(directory,"Не удалось сделать снимок экрана: "+error.Message);
   return;
  }
  lastScreenCapture=capture;
  lastScreenBlocks=[];
  lastScreenWasRegion=false;
  screenActivePair=null;
  screenDetectedLanguage=null;
  if(screenOverlay==null) {
   screenOverlay=new TranslatorScreenOverlay(
    TriggerScreenTranslator,
    region=>StartScreenOcrAndTranslate(lastScreenCapture,region),
    ToggleScreenFreeze,
    ToggleScreenLanguagePopover,
    SwapScreenLanguages,
    SpeakScreenText,
    RetryScreenTranslation,
    CloseScreenOverlay);
   screenOverlay.ConfigureExtras(QuickTranslateScreenToAlt,ToggleScreenSeamless,options.ScreenSeamlessMode,options.ScreenBlockScale,options.ScreenPreventOverlap,options.ScreenSeamlessScale);
   screenOverlay.SetRetryMissingHandler(RetryMissingScreenBlocks);
  }else {
   screenOverlay.ConfigureExtras(QuickTranslateScreenToAlt,ToggleScreenSeamless,options.ScreenSeamlessMode,options.ScreenBlockScale,options.ScreenPreventOverlap,options.ScreenSeamlessScale);
   screenOverlay.SetRetryMissingHandler(RetryMissingScreenBlocks);
  }
  screenOverlay.OpenForCapture(capture,FormatLanguageCaption(screenActivePair,screenDetectedLanguage),
   CanSwapPair(screenActivePair,screenDetectedLanguage),options.ScreenFreezeFrame,
   options.OverlayTheme=="light",TranslatorSpeech.EngineCaption(options.Provider));
  StartScreenOcrAndTranslate(capture,null);
 }
 void CloseScreenOverlay() {
  liveWork?.Cancel();
  screenPending?.Cancel();screenPending=null;
  speech.Stop();
  if(languagePopoverTarget=="screen")languagePopover?.HidePopover();
  lastScreenCapture=null;
  lastScreenBlocks=[];
  if(screenOverlay!=null) {
   var win=screenOverlay;
   screenOverlay=null;
   try{win.Close();}catch{}
  }
  ScheduleIdleTrim(TimeSpan.FromSeconds(8));
 }
 void ToggleScreenFreeze(bool freeze) {
  options=options with {ScreenFreezeFrame=freeze};
  try {StudioPreferences.Current.UpdateTranslator(options);}
  catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException){}
 }
 void ToggleScreenSeamless(bool seamless) {
  options=options with {ScreenSeamlessMode=seamless};
  try {StudioPreferences.Current.UpdateTranslator(options);}
  catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException){}
 }
 async void SpeakScreenText(string text) {
  if(string.IsNullOrWhiteSpace(text))return;
  string lang=screenActivePair?.To??options.TargetLanguage??"ru";
  string error=await speech.ToggleOrSpeakAsync("screen",text,lang,options.Provider);
  if(error!=null)screenOverlay?.ShowError(error,false);
 }
 void RetryScreenTranslation() {
  if(lastScreenBlocks.Length>0)RetranslateScreenBlocks();
  else if(lastScreenCapture!=null)StartScreenOcrAndTranslate(lastScreenCapture,null);
 }
 async void StartScreenOcrAndTranslate(ScreenCaptureResult capture,Int32Rect? region) {
  if(capture==null)return;
  screenPending?.Cancel();
  var work=new CancellationTokenSource();
  screenPending=work;
  lastScreenWasRegion=region.HasValue;
  lastScreenBlocks=[];
  screenActivePair=null;
  screenDetectedLanguage=null;
  try {
   screenOverlay?.ShowBusy(region.HasValue?"Распознаём выделенную область…":"Распознаём текст на экране…");
   string preferredLang=options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:null;
   byte[] pngBytes;
   double upscale=1.0;
   double offsetX=0,offsetY=0;
   if(region is {} rect) {
    pngBytes=TranslatorOcr.CropRegionAsPng(capture.Bitmap,rect,out upscale);
    offsetX=rect.X;
    offsetY=rect.Y;
   }else {
    pngBytes=capture.PngBytes;
   }
   var ocr=await Recognize(pngBytes,preferredLang,work.Token,true);
   if(!CurrentScreen(work))return;
   if(ocr.Blocks.Length==0) {
    string avail=ocr.AvailableLanguages is {Length:>0} list?$" Доступные языки Windows OCR: {string.Join(", ",list)}.":"";
    screenOverlay?.ShowError("Текст не найден. Выделите нужную область мышью или смените язык."+avail,true);
    return;
   }
   var mapped=ocr.Blocks.Select(b=>new TranslatorOcrBlock(
    offsetX+b.X/upscale,offsetY+b.Y/upscale,b.Width/upscale,b.Height/upscale,b.Text){LineHeight=b.LineHeight>0?b.LineHeight/upscale:b.Height/upscale}).ToArray();
   lastScreenBlocks=mapped;
   screenDetectedLanguage=ocr.DetectedLanguage;
   await TranslateScreenBlocksCoreAsync(mapped,work);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error) {
   if(CurrentScreen(work))screenOverlay?.ShowError(error.Message,true);
  }finally {
   if(ReferenceEquals(screenPending,work))screenPending=null;
   work.Dispose();
  }
 }
 async void RetranslateScreenBlocks() {
  if(lastScreenBlocks.Length==0)return;
  screenPending?.Cancel();
  var work=new CancellationTokenSource();
  screenPending=work;
  try {
   await TranslateScreenBlocksCoreAsync(lastScreenBlocks,work);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error) {
   if(CurrentScreen(work))screenOverlay?.ShowError(error.Message,true);
  }finally {
   if(ReferenceEquals(screenPending,work))screenPending=null;
   work.Dispose();
  }
 }
 void QuickTranslateScreenToAlt() {
  if(lastScreenBlocks.Length==0||string.IsNullOrWhiteSpace(screenQuickAltTarget))return;
  string srcLang=screenActivePair?.To??options.TargetLanguage??"ru";
  screenActivePair=new TranslatorPair(srcLang,screenQuickAltTarget);
  screenDetectedLanguage=srcLang;
  UpdateScreenHeader();
  RetranslateScreenBlocks();
 }
 async Task TranslateScreenBlocksCoreAsync(TranslatorOcrBlock[] blocks,CancellationTokenSource work) {
  string providerCaption=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  string sample=string.Join(" ",blocks.Select(b=>b.Text));
  if(sample.Length>TranslatorInput.Limit)sample=sample[..TranslatorInput.Limit];
  var pair=screenActivePair??=TranslatorLanguages.Resolve(options,sample);
  UpdateScreenHeader();

  bool autoSkipTarget=pair.From==null||string.Equals(pair.From,pair.To,StringComparison.OrdinalIgnoreCase);
  bool cyrillicTarget=pair.To is "ru" or "uk";
  var translateIndices=new List<int>(blocks.Length);
  for(int i=0;i<blocks.Length;i++) {
   if((autoSkipTarget||cyrillicTarget)&&TranslatorOcr.IsAlreadyTargetLanguage(blocks[i].Text,pair.To,screenDetectedLanguage))continue;
   translateIndices.Add(i);
  }

  var translatedByIndex=new Dictionary<int,(string Text,bool Failed)>(translateIndices.Count);
  int alreadyTargetCount=blocks.Length-translateIndices.Count;
  bool mostlyTarget=(autoSkipTarget||cyrillicTarget)&&blocks.Length>0&&alreadyTargetCount>=Math.Max(1,(int)Math.Ceiling(blocks.Length*0.6));
  if(translateIndices.Count>0) {
   screenOverlay?.ShowBusy($"Переводим через {providerCaption}…");
   var tone=TranslatorLanguages.CoerceTone(options.Provider,options.DefaultTone);
   var toSend=translateIndices.Select(i=>blocks[i].Text).ToArray();
   var answers=await TranslateMany(toSend,pair,tone,work.Token);
   if(!CurrentScreen(work))return;
   if(!mostlyTarget)screenDetectedLanguage=answers.FirstOrDefault(a=>!string.IsNullOrWhiteSpace(a.SourceLanguage))?.SourceLanguage??screenDetectedLanguage;
   for(int j=0;j<translateIndices.Count;j++) {
    int origIdx=translateIndices[j];
    var ans=j<answers.Length?answers[j]:null;
    bool failed=ans==null||ans.Failed||string.IsNullOrWhiteSpace(ans.Text);
    translatedByIndex[origIdx]=(failed?"":ans.Text.Trim(),failed);
   }
  }
  if(mostlyTarget&&string.IsNullOrWhiteSpace(screenDetectedLanguage))screenDetectedLanguage=pair.To;

  var rendered=new ScreenTranslatedBlock[blocks.Length];
  var failedList=new List<int>();
  for(int i=0;i<blocks.Length;i++) {
   if(translatedByIndex.TryGetValue(i,out var entry)) {
    if(entry.Failed)failedList.Add(i);
    rendered[i]=new(blocks[i],entry.Failed?blocks[i].Text:entry.Text,entry.Failed);
   } else {
    rendered[i]=new(blocks[i],blocks[i].Text,false);
   }
  }
  lastScreenRendered=rendered;
  lastScreenFailedIndices=failedList.ToArray();
  UpdateScreenHeader();
  screenOverlay?.ShowBlocks(rendered,providerCaption,lastScreenWasRegion);
  if(mostlyTarget&&failedList.Count==0) {
   screenQuickAltTarget=string.Equals(pair.To,"ru",StringComparison.OrdinalIgnoreCase)?"en":"ru";
   string targetCaption=string.Equals(pair.To,"ru",StringComparison.OrdinalIgnoreCase)?"русский язык":pair.To.ToUpperInvariant();
   string hint=translateIndices.Count==0
    ?$"На экране уже {targetCaption} · {blocks.Length} бл."
    :$"{providerCaption} · {blocks.Length} бл. · основной текст уже на {targetCaption}";
   screenOverlay?.ShowSameLanguageHint(hint,$"Перевести на {screenQuickAltTarget.ToUpperInvariant()}");
  }
 }
 async void RetryMissingScreenBlocks() {
  if(lastScreenRendered.Length==0||lastScreenFailedIndices.Length==0)return;
  screenPending?.Cancel();
  var work=new CancellationTokenSource();
  screenPending=work;
  try {
   string providerCaption=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
   var pair=screenActivePair??TranslatorLanguages.Resolve(options,string.Join(" ",lastScreenFailedIndices.Select(i=>lastScreenRendered[i].Source.Text)));
   var tone=TranslatorLanguages.CoerceTone(options.Provider,options.DefaultTone);
   screenOverlay?.ShowBusy($"Повторяем {lastScreenFailedIndices.Length} пропущенных блоков…");
   var toRetry=lastScreenFailedIndices.Select(i=>lastScreenRendered[i].Source.Text).ToArray();
   var answers=await TranslateMany(toRetry,pair,tone,work.Token);
   if(!CurrentScreen(work))return;
   var updated=(ScreenTranslatedBlock[])lastScreenRendered.Clone();
   var stillFailed=new List<int>();
   for(int j=0;j<lastScreenFailedIndices.Length;j++) {
    int idx=lastScreenFailedIndices[j];
    var ans=j<answers.Length?answers[j]:null;
    bool failed=ans==null||ans.Failed||string.IsNullOrWhiteSpace(ans.Text);
    if(failed){stillFailed.Add(idx);updated[idx]=updated[idx] with {Failed=true};}
    else updated[idx]=new(updated[idx].Source,ans.Text.Trim(),false);
   }
   lastScreenRendered=updated;
   lastScreenFailedIndices=stillFailed.ToArray();
   screenOverlay?.ShowBlocks(updated,providerCaption,lastScreenWasRegion);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error){if(CurrentScreen(work))screenOverlay?.ShowError(error.Message,true);}
  finally{if(ReferenceEquals(screenPending,work))screenPending=null;work.Dispose();}
 }
 bool CurrentScreen(CancellationTokenSource work)=>!closed&&!work.IsCancellationRequested&&ReferenceEquals(screenPending,work);
 void RetryImageTranslation() {
  if(lastImagePayload!=null)StartImageTranslation(lastImagePayload);
  else if(!string.IsNullOrWhiteSpace(imageSourceText))TranslateImageText(imageSourceText,imageTone);
 }
 void EditImageSource(string edited) {
  if(string.IsNullOrWhiteSpace(edited))return;
  imageSourceText=edited.Trim();
  imageTranslations.Clear();
  if(options.DirectionMode!=TranslatorLanguages.Fixed)imageActivePair=null;
  TranslateImageText(imageSourceText,imageTone);
 }
 void ChangeImageTone(TranslatorTone tone) {
  imageTone=TranslatorLanguages.CoerceTone(options.Provider,tone);
  if(string.IsNullOrWhiteSpace(imageSourceText))return;
  TranslateImageText(imageSourceText,imageTone);
 }
 void StartImageTranslation(TranslatorImagePayload payload)=>StartImageTranslation(payload,null);
 async void StartImageTranslation(TranslatorImagePayload payload,TranslatorLanguageChange check) {
  imagePending?.Cancel();
  var work=new CancellationTokenSource();
  imagePending=work;
  lastImagePayload=payload;
  lastTranslatedImageBytes=null;
  lastImageBlocks=[];
  imageSourceText=null;
  imageDetectedLanguage=null;
  imageActivePair=null;
  imageTranslations.Clear();
  imageTone=TranslatorLanguages.CoerceTone(options.Provider,options.DefaultTone);
  string providerCaption=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  var supportedTones=TranslatorLanguages.SupportedTones(options.Provider);
  var clock=Stopwatch.StartNew();
  try {
   imageWindow?.ShowBusy("Распознаём текст на картинке…");
   string preferredLang=options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:null;
   string targetLang=check?.TargetLanguage??options.TargetLanguage??"ru";
   if(check!=null)preferredLang=check.SourceLanguage;

   // 1. If using Cloud/Local LLM, try direct Vision LLM first (falls back cleanly if text-only model).
   if(check==null&&(options.Provider=="local-llm"||options.AllowImageUpload&&options.Provider=="cloud-llm")) {
    try {
     var llmPair=new TranslatorPair(preferredLang,targetLang);
     var (llmSrc,llmTr)=await TranslatorService.TranslateImageWithLlmAsync(options,payload.Bytes,payload.MimeType,llmPair,imageTone,work.Token);
     if(!CurrentImage(work))return;
     if(!string.IsNullOrWhiteSpace(llmTr)) {
      imageSourceText=llmSrc;
      imageActivePair=llmPair;
      imageTranslations[imageTone]=llmTr;
      UpdateImageHeader();
      imageWindow?.ShowResult(llmSrc,llmTr,null,supportedTones,imageTone,options.TextSize);
      imageWindow?.SetImageExtras($"{Math.Max(1,clock.ElapsedMilliseconds)} мс · Vision",TranslationLibrary.IsSavedQuick(llmSrc,llmTr));
      return;
     }
    }catch(Exception)when(!work.IsCancellationRequested){}
   }

   // 2. If using Google Translate in background with upload allowed, optionally get Google Translate Images render.
   TranslatorImageResult googleImg=null;
   if(check==null&&options.AllowImageUpload&&options.Provider==FirefoxDesktopTranslator.Provider&&firefox!=null) {
    imageWindow?.ShowBusy("Отправляем картинку в Google Translate…");
    googleImg=await firefox.TranslateGoogleImage(payload.Bytes,payload.MimeType,preferredLang,targetLang,work.Token);
    if(!CurrentImage(work))return;
    lastTranslatedImageBytes=googleImg?.TranslatedImage;
   }

   // 3. Unified OCR routing consistent across file, clipboard, and screen capture.
   imageWindow?.ShowBusy($"Распознаём текст · {options.OcrEngine}…");
   TranslatorOcrLayoutResult layout=null;
   try {
    if(check!=null) {
     imageWindow?.ShowBusy("Распознаём текст · локальные языковые пакеты…");
     layout=await TranslationLibrary.Ocr("Local",payload.Bytes,preferredLang,work.Token,true);
    } else {
     layout=await Recognize(payload.Bytes,preferredLang,work.Token,true);
    }
   }catch(Exception)when(!work.IsCancellationRequested&&lastTranslatedImageBytes!=null){}
   if(!CurrentImage(work))return;

   var blocks=layout?.Blocks??[];
   string extracted=string.Join("\n\n",blocks.Select(b=>b.Text)).Trim();
   if(!string.IsNullOrWhiteSpace(googleImg?.TranslatedText)&&string.IsNullOrWhiteSpace(extracted)) {
    imageActivePair=new TranslatorPair(googleImg.SourceLanguage??preferredLang,targetLang);
    UpdateImageHeader();
    imageWindow?.ShowResult(null,googleImg.TranslatedText,lastTranslatedImageBytes,supportedTones,imageTone,options.TextSize);
    imageWindow?.SetImageExtras($"{Math.Max(1,clock.ElapsedMilliseconds)} мс",false);
    return;
   }
   if(string.IsNullOrWhiteSpace(extracted)) {
    if(lastTranslatedImageBytes!=null) {
     imageActivePair=new TranslatorPair(preferredLang,targetLang);
     UpdateImageHeader();
     imageWindow?.ShowResult(null,null,lastTranslatedImageBytes,supportedTones,imageTone,options.TextSize);
     return;
    }
    string avail=layout?.AvailableLanguages is {Length:>0} list?$" Доступные языки Windows OCR: {string.Join(", ",list)}.":"";
    imageWindow?.ShowError("Текст не распознан. Проверьте язык оригинала и установите нужный пакет в компонентах переводчика."+avail,true,false);
    return;
   }

   lastImageBlocks=blocks;
   imageSourceText=extracted.Length>TranslatorInput.Limit?extracted[..TranslatorInput.Limit]:extracted;
   imageDetectedLanguage=layout?.DetectedLanguage;

   if(blocks.Length>0) {
    if(check!=null){
     string from=preferredLang??(TranslatorLanguages.SupportsDetection(options.Provider)?null:imageDetectedLanguage);
     if(from==targetLang)throw new InvalidDataException("Текст уже на выбранном языке. Выберите другой язык перевода.");
     if(!TranslatorLanguages.Supports(options.Provider,targetLang)||from!=null&&!TranslatorLanguages.Supports(options.Provider,from))
      throw new InvalidDataException("Выбранный сервис не поддерживает распознанную пару.");
     imageActivePair=new(from,targetLang);
    }
    var pair=imageActivePair??=TranslatorLanguages.Resolve(options,imageSourceText);
    UpdateImageHeader();
    imageWindow?.ShowBusy($"Переводим {blocks.Length} бл. через {providerCaption}…");
    var texts=blocks.Select(b=>b.Text).ToArray();
    var answers=await TranslateMany(texts,pair,imageTone,work.Token);
    if(!CurrentImage(work))return;
    imageDetectedLanguage=answers.FirstOrDefault()?.SourceLanguage??imageDetectedLanguage;
    var rendered=new ScreenTranslatedBlock[blocks.Length];
    for(int i=0;i<blocks.Length;i++) {
     var ans=i<answers.Length?answers[i]:null;
     bool failed=ans==null||ans.Failed||string.IsNullOrWhiteSpace(ans.Text);
     string piece=failed?blocks[i].Text:ans.Text.Trim();
     rendered[i]=new(blocks[i],piece,failed);
    }
    lastImageRendered=rendered;
    if(lastTranslatedImageBytes==null) {
     try {
      var bmp=TranslatorOcr.DecodeImage(payload.Bytes);
      lastTranslatedImageBytes=TranslatorImageRenderer.Render(bmp,rendered);
     }catch{}
    }
    string joinedTranslation=string.Join("\n\n",rendered.Select(r=>r.Translated));
    imageTranslations[imageTone]=joinedTranslation;
    UpdateImageHeader();
    string ocrBadge=layout?.EngineUsed??options.OcrEngine;
    if(!string.IsNullOrWhiteSpace(layout?.FallbackReason)&&layout.FallbackReason.StartsWith("Резерв",StringComparison.Ordinal))
     ocrBadge+=" (резерв)";
    int okCount=rendered.Count(r=>!r.Failed);
    string statusBadge=okCount<rendered.Length
     ?$"{Math.Max(1,clock.ElapsedMilliseconds)} мс · OCR: {ocrBadge} · переведено {okCount} из {rendered.Length}"
     :$"{Math.Max(1,clock.ElapsedMilliseconds)} мс · OCR: {ocrBadge} · {blocks.Length} бл.";
    imageWindow?.ShowResult(imageSourceText,joinedTranslation,lastTranslatedImageBytes,supportedTones,imageTone,options.TextSize);
    imageWindow?.SetImageExtras(statusBadge,TranslationLibrary.IsSavedQuick(imageSourceText,joinedTranslation));
    imageWindow?.SetEditableBlocks(rendered);
    string altCand=layout?.CloseCandidates?.FirstOrDefault(c=>!string.Equals(c,imageDetectedLanguage,StringComparison.OrdinalIgnoreCase));
    imageWindow?.SetCloseCandidate(altCand);
    return;
   }

   await RunImageTextTranslationAsync(imageSourceText,imageTone,work,providerCaption,supportedTones);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error) {
   if(CurrentImage(work))imageWindow?.ShowError(error.Message,true,true);
  }finally {
   if(ReferenceEquals(imagePending,work))imagePending=null;
   work.Dispose();
  }
 }
 void RetryImageWithCandidateLanguage(string candidateLang) {
  if(lastImagePayload==null||string.IsNullOrWhiteSpace(candidateLang))return;
  string target=imageActivePair?.To??options.TargetLanguage??"ru";
  if(string.Equals(candidateLang,target,StringComparison.OrdinalIgnoreCase))target=candidateLang=="ru"?"en":"ru";
  StartImageTranslation(lastImagePayload,new TranslatorLanguageChange(TranslatorLanguages.Fixed,candidateLang,target));
 }
 async void RetranslateSingleImageBlock(int blockIndex,TranslatorOcrBlock updatedBlock) {
  if(lastImagePayload==null||blockIndex<0||blockIndex>=lastImageRendered.Length)return;
  imagePending?.Cancel();
  var work=new CancellationTokenSource();
  imagePending=work;
  var supportedTones=TranslatorLanguages.SupportedTones(options.Provider);
  try {
   var pair=imageActivePair??TranslatorLanguages.Resolve(options,updatedBlock.Text);
   var ans=await TranslateOne(updatedBlock.Text,pair,imageTone,work.Token);
   if(!CurrentImage(work))return;
   bool failed=ans.Failed||string.IsNullOrWhiteSpace(ans.Text);
   var nextBlocks=(TranslatorOcrBlock[])lastImageBlocks.Clone();
   if(blockIndex<nextBlocks.Length)nextBlocks[blockIndex]=updatedBlock;
   lastImageBlocks=nextBlocks;
   var nextRendered=(ScreenTranslatedBlock[])lastImageRendered.Clone();
   nextRendered[blockIndex]=new(updatedBlock,failed?updatedBlock.Text:ans.Text.Trim(),failed);
   lastImageRendered=nextRendered;
   try {
    var bmp=TranslatorOcr.DecodeImage(lastImagePayload.Bytes);
    lastTranslatedImageBytes=TranslatorImageRenderer.Render(bmp,nextRendered);
   }catch{}
   imageSourceText=string.Join("\n\n",nextRendered.Select(r=>r.Source.Text));
   string joinedTranslation=string.Join("\n\n",nextRendered.Select(r=>r.Translated));
   imageTranslations[imageTone]=joinedTranslation;
   imageWindow?.ShowResult(imageSourceText,joinedTranslation,lastTranslatedImageBytes,supportedTones,imageTone,options.TextSize);
   imageWindow?.SetEditableBlocks(nextRendered,blockIndex);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error){if(CurrentImage(work))imageWindow?.ShowError(error.Message,true,false);}
  finally{if(ReferenceEquals(imagePending,work))imagePending=null;work.Dispose();}
 }
 async void TranslateImageText(string text,TranslatorTone tone) {
  imagePending?.Cancel();
  var work=new CancellationTokenSource();
  imagePending=work;
  string providerCaption=TranslatorService.Providers.FirstOrDefault(item=>item.Value==options.Provider).Caption??"Переводчик";
  var supportedTones=TranslatorLanguages.SupportedTones(options.Provider);
  try {
   await RunImageTextTranslationAsync(text,tone,work,providerCaption,supportedTones);
  }catch(OperationCanceledException)when(work.IsCancellationRequested){}
  catch(Exception error) {
   if(CurrentImage(work))imageWindow?.ShowError(error.Message,true,true);
  }finally {
   if(ReferenceEquals(imagePending,work))imagePending=null;
   work.Dispose();
  }
 }
 async Task RunImageTextTranslationAsync(string text,TranslatorTone tone,CancellationTokenSource work,string providerCaption,TranslatorTone[] supportedTones) {
  tone=TranslatorLanguages.CoerceTone(options.Provider,tone);
  imageTone=tone;
  if(imageTranslations.TryGetValue(tone,out string cached)) {
   UpdateImageHeader();
   imageWindow?.ShowResult(text,cached,lastTranslatedImageBytes,supportedTones,tone,options.TextSize);
   return;
  }
  var pair=imageActivePair??=TranslatorLanguages.Resolve(options,text);
  UpdateImageHeader();
  imageWindow?.ShowBusy($"Переводим через {providerCaption}…");
  TranslatorResult translated;
  if(firefox!=null)translated=await firefox.Translate(text,pair.From,pair.To,work.Token,tone);
  else if(browserBridge!=null)translated=await browserBridge.Translate(text,pair.From,pair.To,work.Token);
  else translated=await TranslateOne(text,pair,tone,work.Token);
  if(!CurrentImage(work))return;
  imageDetectedLanguage=translated.SourceLanguage??imageDetectedLanguage;
  imageTranslations[tone]=translated.Text;
  UpdateImageHeader();
  imageWindow?.ShowResult(text,translated.Text,lastTranslatedImageBytes,supportedTones,tone,options.TextSize);
 }
 bool CurrentImage(CancellationTokenSource work)=>!closed&&!work.IsCancellationRequested&&ReferenceEquals(imagePending,work);
 void EditSource(string edited) {
  if(string.IsNullOrWhiteSpace(edited)||edited.Length>TranslatorInput.Limit)return;
  var current=active??new TranslatorInput(null,IntPtr.Zero,"",null,-1,Rect.Empty,true);
  pending?.Cancel();pending=null;
  languagePopover?.HidePopover();
  active=current with {Text=edited,Value=null,Offset=-1,Selection=true};
  if(options.DirectionMode!=TranslatorLanguages.Fixed) {
   activePair=null;
  }else if((options.SourceLanguage=="ru"&&options.TargetLanguage=="en")||(options.SourceLanguage=="en"&&options.TargetLanguage=="ru")) {
   bool hasCyr=edited.Any(c=>c is >= '\u0400' and <= '\u04ff');
   bool hasLat=edited.Any(c=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
   if(hasCyr&&!hasLat)activePair=new("ru","en");
   else if(hasLat&&!hasCyr)activePair=new("en","ru");
  }
  detectedLanguage=null;
  result=null;
  translations.Clear();
  TranslateActive(active,attemptedTone);
 }
 async void TranslateActive(TranslatorInput input,TranslatorTone tone) {
  var work=new CancellationTokenSource();pending=work;
  try{await Translate(input,tone,work);}
  catch(Exception error)when(TranslatorInput.IsExpected(error)){}
  finally{Finish(work);}
 }
 void OpenSettings() {
  try {
   RuntimeSession.OpenTranslatorSettings(owner,directory);
   Dismiss(true);
  }catch(Exception error)when(TranslatorInput.IsExpected(error)||error is IOException or InvalidDataException or System.Text.Json.JsonException) {
   string message=error is FileNotFoundException or DirectoryNotFoundException?
    "Файл проекта недоступен. Настройки переводчика не открыты.":"Не удалось открыть настройки переводчика для проекта Runtime.";
   overlay?.ShowActionError(message);
   SaveStatus(directory,message);
  }
 }
 bool Current(CancellationTokenSource work)=>!closed&&!work.IsCancellationRequested&&ReferenceEquals(pending,work);
 void Finish(CancellationTokenSource work) {
  if(ReferenceEquals(pending,work))pending=null;
  work.Dispose();
  if(!closed&&pending==null&&refreshFocusAfterBrowser) {
   refreshFocusAfterBrowser=false;
   TrackFocus();
  }
 }
 async void Apply() {
  if(changing||active is not {CanReplace:true} input||result is not {} value||overlay?.CanReplace!=true)return;
  changing=true;
  try {
   if(await Task.Run(()=>input.Replace(value,options.AutoAppFilterMode,allowed,excluded))) {
    if(ReferenceEquals(active,input))Dismiss(true);
    dismissed=input.Value!=null&&input.Offset>=0&&input.Offset+input.Text.Length<=input.Value.Length
     ?input.Value.Remove(input.Offset,input.Text.Length).Insert(input.Offset,value)
     :value;
   }else if(ReferenceEquals(active,input))overlay.ShowReplaceError("Исходный текст или выделение изменилось. Перевод можно скопировать.");
  }catch(Exception error)when(TranslatorInput.IsExpected(error)) {
   if(ReferenceEquals(active,input))overlay.ShowReplaceError("Не удалось заменить текст. Перевод можно скопировать.");
  }
  finally {changing=false;}
 }
 void Dismiss(bool remember=false) {
  if(remember&&active!=null)dismissed=active.Text;
  pending?.Cancel();pending=null;active=null;activePair=null;detectedLanguage=null;result=null;
  translations.Clear();
  speech.Stop();
  debounce.Stop();foreground.Stop();
  if(languagePopoverTarget=="overlay")languagePopover?.HidePopover();
  overlay?.Hide();
  ScheduleIdleTrim();
 }
 IntPtr Keyboard(int code,IntPtr message,IntPtr data) {
  if(code>=0&&!changing) {
   uint key=(uint)Marshal.ReadInt32(data);
   bool keyDown=message==new IntPtr(0x100)||message==new IntPtr(0x104);
   bool keyUp=message==new IntPtr(0x101)||message==new IntPtr(0x105);
   if(keyDown) {
    if(key is 0xA4 or 0xA5 or 0x12) {
     if(!Down(0x11)&&!Down(0x10)&&!Down(0x5B)&&!Down(0x5C)&&overlay?.IsVisible==true&&result!=null&&overlay.CanReplace)
      soloAltArmed=true;
    }else {
     soloAltArmed=false;
    }
   }else if(keyUp&&(key is 0xA4 or 0xA5 or 0x12)) {
    if(soloAltArmed) {
     soloAltArmed=false;
     if(overlay?.IsVisible==true&&result!=null&&overlay.CanReplace) {
      dispatcher.BeginInvoke(new Action(()=>overlay?.SetCanReplace(false)));
     }
    }
   }
  }
  if(code>=0&&!changing&&(message==new IntPtr(0x100)||message==new IntPtr(0x104))) {
   uint key=(uint)Marshal.ReadInt32(data);
   // Some UIA providers omit change events. Keystrokes only schedule a fresh guarded UIA read.
   if(automaticWindow!=IntPtr.Zero&&TranslatorInput.GetForegroundWindow()==automaticWindow&&
      !Down(0x11)&&!Down(0x12)&&!Down(0x5B)&&!Down(0x5C)&&
      (key is 8 or 32 or 46 or >=48 and <=90 or >=96 and <=111 or >=186 and <=226 or 231))
    QueueAutomatic();
   if((key is 9 or 27||shortcuts.Any(item=>item.Chord.Key==key))&&!Down(0x5B)&&!Down(0x5C)) {
    uint modifiers=(Down(0x12)?1u:0)|(Down(0x11)?2u:0)|(Down(0x10)?4u:0);
    if(modifiers==0) {
     if(key==27&&(overlay?.IsVisible==true||languagePopover?.IsVisible==true||imageWindow?.IsVisible==true||screenOverlay?.IsVisible==true)){
      dispatcher.BeginInvoke(new Action(()=>{
       if(languagePopover?.IsVisible==true)languagePopover.HidePopover();
       else if(screenOverlay?.IsVisible==true)CloseScreenOverlay();
       else if(imageWindow?.IsVisible==true&&IsOwnWindow(TranslatorInput.GetForegroundWindow()))CloseImageWindow();
       else if(overlay?.IsVisible==true)Dismiss(true);
       else CloseImageWindow();
      }));
      return new IntPtr(1);
     }
     if(key==9&&overlay?.IsVisible==true&&result!=null) {
      var fg=TranslatorInput.GetForegroundWindow();
      if(active is {} input&&fg==input.Window&&overlay.CanReplace) {
       dispatcher.BeginInvoke(new Action(Apply));
       return new IntPtr(1);
      }
      if(!overlay.CanReplace&&!overlay.HasLayoutHint&&((active is {} act&&fg==act.Window)||IsOwnWindow(fg))) {
       dispatcher.BeginInvoke(new Action(()=>overlay?.CopyCurrentResult()));
       return new IntPtr(1);
      }
     }
    }
    int action=shortcuts.FirstOrDefault(item=>item.Chord==new TranslatorChord(modifiers,key)).Id;
    if(action==5){dispatcher.BeginInvoke(new Action(Lookup));return new IntPtr(1);}
    if(action==3) {
     dispatcher.BeginInvoke(new Action(OpenImageTranslator));
     return new IntPtr(1);
    }
    if(action==4) {
     dispatcher.BeginInvoke(new Action(TriggerScreenTranslator));
     return new IntPtr(1);
    }
    if(action!=0) {
     if(action==1&&overlay?.IsVisible==true&&IsOwnWindow(TranslatorInput.GetForegroundWindow())&&active?.Element==null) {
      dispatcher.BeginInvoke(new Action(()=>Dismiss(true)));
      return new IntPtr(1);
     }
     var selected=selectionHint;
     if(selected==null||selected.Window!=TranslatorInput.GetForegroundWindow()) {
      if(shortcutCapture==null||shortcutCapture.IsCompleted)shortcutCapture=Task.Run(ReadSelection);
      selected=shortcutCapture.Wait(uiaSubscribed?95:145)?shortcutCapture.Result:null;
     }
     if(selected!=null) {
      lastEmptyTranslateTick=0;
      dispatcher.BeginInvoke(new Action(()=>{if(action==1)Request(true,selected);else Speak(selected);}));
      return new IntPtr(1);
     }
     if(action==1&&options.OpenOnEmptySelection) {
      if(string.Equals(options.EmptyTranslateMode,"double",StringComparison.OrdinalIgnoreCase)) {
       long now=Environment.TickCount64;
       if(now-lastEmptyTranslateTick<=360) {
        lastEmptyTranslateTick=0;
        dispatcher.BeginInvoke(new Action(OpenManualInput));
        return new IntPtr(1);
       }
       lastEmptyTranslateTick=now;
      }else {
       dispatcher.BeginInvoke(new Action(OpenManualInput));
       return new IntPtr(1);
      }
     }else if(action==1) {
      dispatcher.BeginInvoke(new Action(()=>SaveStatus(directory,
       "Сочетание распознано, но выделение недоступно для чтения. Запрос перевода не отправлен.")));
     }
    }
   }
  }
  return CallNextHookEx(hook,code,message,data);
 }
 public void Dispose() {
  closed=true;Dismiss();
  CloseImageWindow();
  CloseScreenOverlay();
  selectionRefresh.Stop();
  idleTrim.Stop();
  ownerWatch.Stop();
  if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
  UnregisterHotKey(messages.Handle,1);UnregisterHotKey(messages.Handle,2);UnregisterHotKey(messages.Handle,3);UnregisterHotKey(messages.Handle,4);UnregisterHotKey(messages.Handle,5);messages.Dispose();
  // An external UIA provider can block unsubscribe. Keep it off the shutdown thread.
  if(uiaSubscribed) {
   _=Task.Run(async()=>{
    await watchLock.WaitAsync().ConfigureAwait(false);
    try {
     Automation.RemoveAutomationFocusChangedEventHandler(FocusChanged);
     Unwatch();
    }catch(Exception error)when(TranslatorInput.IsExpected(error)){}
    finally {watchLock.Release();}
   });
  }
  browserBridge?.Dispose();
  lookupWork?.Cancel();wordWindow?.Close();
  reserve?.Dispose();
  firefox?.Dispose();
  speech.Dispose();
  TranslatorOcr.ShutdownWorker();
 }
 delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr window,int id);
 [DllImport("user32.dll")]static extern IntPtr SetWindowsHookEx(int type,Hook callback,IntPtr module,uint thread);
 [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr handle);
 [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr message,IntPtr data);
 static bool Down(int key)=>(GetAsyncKeyState(key)&0x8000)!=0;
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string name);
 static string ProcessImagePath(Process process) {
  var buffer=new System.Text.StringBuilder(1024);
  int length=buffer.Capacity;
  return QueryFullProcessImageName(process.Handle,0,buffer,ref length)?buffer.ToString(0,length):process.MainModule?.FileName;
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder name,ref int size);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool SetProcessWorkingSetSizeEx(IntPtr process,IntPtr min,IntPtr max,uint flags);
}
