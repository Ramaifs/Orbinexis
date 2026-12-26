using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
namespace Studio;
public sealed class RuntimeSession : IDisposable {
 const int InstanceInUse=23;
 const string AlreadyRunning="Orbinexis Runtime уже запущен. Откройте Studio из его значка или завершите текущую сессию.";
 Process process;
 int processId;
 readonly string assetsRoot;
 public RuntimeSession(string assetsRoot=null){this.assetsRoot=assetsRoot;}
 public int Id=>processId;
 public bool IsRunning=>process!=null&&!process.HasExited;
 public bool BuiltinActionsEnabled {get;private set;}
 internal bool WithoutMenus {get;private set;}
 public string ConfigurationPath {get;private set;}
 public string ProjectPath {get;private set;}
 public string LoadedRevision {get;private set;}
 internal static string Revision(JsonObject settings)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(settings.ToJsonString())));
 public IReadOnlyList<string> ProfileNames {get;private set;}=Array.Empty<string>();
 public string Diagnostics()=>ConfigurationPath==null?"Runtime ещё не запущен.":File.Exists(Path.Combine(Path.GetDirectoryName(ConfigurationPath),"profile-diagnostics.json"))?File.ReadAllText(Path.Combine(Path.GetDirectoryName(ConfigurationPath),"profile-diagnostics.json")):"Диагностика профилей недоступна для исходного Runtime.";
 public void SelectProfile(int index) {
  SendCommand(0x8001,index);
 }
 void SendCommand(uint message,int value,int extra=0)=>SendCommand(process,message,value,extra);
 static void SendCommand(Process process,uint message,int value,int extra=0) {
  if(process==null||process.HasExited)throw new IOException("Сначала запустите меню.");
  bool sent=false,found=false;EnumWindows((window,_)=>{GetWindowThreadProcessId(window,out uint pid);if(pid==process.Id){var name=new System.Text.StringBuilder(80);GetClassName(window,name,80);if(name.ToString()=="AutoHotkey"){found=true;sent=SendMessageTimeout(window,message,(IntPtr)value,(IntPtr)extra,2,1000,out var result)!=IntPtr.Zero&&result==(IntPtr)1;}}return true;},IntPtr.Zero);
  if(!sent)throw new IOException(!found?"Не найдено окно управления Runtime.":message==0x8004?"Закройте радиальное меню или завершите цепочку и повторите запись сочетания.":"Runtime не подтвердил команду. Проверьте диагностику.");
 }
 public void OpenEditor()=>SendCommand(0x8003,0);
 internal static void OpenTranslatorSettings(Process owner,string directory) {
  var configuration=SettingsDocument.Parse(File.ReadAllText(Path.Combine(directory,"AHPSettings.json")));
  var projectPath=configuration["global"]?["studioBridge"]?["projectFile"]?.ToString();
  if(!File.Exists(projectPath))throw new FileNotFoundException("Файл проекта недоступен. Настройки переводчика не открыты.");
  SendCommand(owner,0x8009,0);
 }
 public void SetHotkeysPaused(bool paused)=>SendCommand(0x8008,paused?1:0);
 public void PauseForRecording(bool paused) {
  if(process==null||process.HasExited)return;
  if(paused)SendCommand(0x8004,1,Environment.ProcessId);
  else try{SendCommand(0x8004,0);}catch(IOException){} // Foreground change also clears a stale recording lease.
 }
 string FindAssetsRoot() {
  var root=assetsRoot??AppContext.BaseDirectory;
  while(!File.Exists(Path.Combine(root,"runtime","PieMenu.exe"))&&!File.Exists(Path.Combine(root,"upstream","src","PieMenu.exe")))root=Directory.GetParent(root)?.FullName??throw new DirectoryNotFoundException("Не найден Runtime рядом с редактором.");
  return root;
 }
 string ModernAssets(string root)=>File.Exists(Path.Combine(root,"runtime","modern","PieMenu.exe"))?Path.Combine(root,"runtime","modern"):Path.Combine(root,"build","modern-runtime");
 static string ProjectRuntimeDirectory(WorkspaceDocument document)=>Path.GetFullPath(Path.Combine(Path.GetDirectoryName(document.FilePath),"runtime"));
 public bool IsRunningFor(WorkspaceDocument document)=>IsRunning&&document!=null&&
  string.Equals(ProjectPath,document.FilePath,StringComparison.OrdinalIgnoreCase);
 internal bool TryReadOtherProject(out string projectPath) {
  projectPath=null;
  using var other=FindExistingRuntime();
  if(other==null)return false;
  try {
   var directory=Path.GetDirectoryName(other.MainModule.FileName);
   var export=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"AHPSettings.json")));
   projectPath=export?["global"]?["studioBridge"]?["projectFile"]?.ToString();
  }catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException or
   System.ComponentModel.Win32Exception or System.Text.Json.JsonException){}
  return true;
 }
 public bool TryAttach(WorkspaceDocument document,string editorExecutable) {
  if(document==null||IsRunning)return IsRunningFor(document);
  using var existing=FindExistingRuntime(ProjectRuntimeDirectory(document));
  if(existing==null)return false;
  try {
   Attach(document,existing.Id,Path.GetDirectoryName(existing.MainModule.FileName),editorExecutable);
   return true;
  }catch(Exception error)when(error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or
   UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) {
   return false;
  }
 }
 public void Attach(WorkspaceDocument document,int pid,string runtimeDirectory) {
  Attach(document,pid,runtimeDirectory,null);
 }
 void Attach(WorkspaceDocument document,int pid,string runtimeDirectory,string editorExecutable,bool notifyEditor=true) {
  var directory=Path.GetFullPath(runtimeDirectory);var owner=ProjectRuntimeDirectory(document);
  if(!string.Equals(Directory.GetParent(directory)?.FullName,owner,StringComparison.OrdinalIgnoreCase)||!Guid.TryParseExact(Path.GetFileName(directory),"N",out _))throw new InvalidDataException("Runtime не принадлежит этому проекту.");
  var candidate=Process.GetProcessById(pid);
  try {
   var executable=Path.Combine(directory,"PieMenu.exe");
   if(candidate.HasExited||!string.Equals(candidate.MainModule.FileName,executable,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("PID не соответствует Runtime проекта.");
   var trusted=ModernAssets(FindAssetsRoot());var expected=File.ReadAllText(Path.Combine(trusted,"runtime.sha256")).Trim();
   if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable)))!=expected)throw new InvalidDataException("Runtime другой сборки. Завершите старое меню через трей и запустите текущее.");
   var config=Path.Combine(directory,"AHPSettings.json");var native=SettingsDocument.Parse(File.ReadAllText(config));
   var bridge=native["global"]?["studioBridge"];
   if(!string.Equals(bridge?["projectFile"]?.ToString(),document.FilePath,StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Runtime запущен для другого файла проекта.");
   var names=native["appProfiles"].AsArray().Select(p=>p["name"]?.ToString()??"Профиль").ToArray();
   bool actions=bridge?["builtinActionsEnabled"]?.GetValue<bool>()??false;
   // Only the Studio executable that the tray can reopen may become its editor.
   if(notifyEditor&&(editorExecutable==null||string.Equals(bridge?["editorPath"]?.ToString(),editorExecutable,StringComparison.OrdinalIgnoreCase)))
    SendCommand(candidate,0x8005,Environment.ProcessId);
   process?.Dispose();process=candidate;processId=pid;ConfigurationPath=config;ProjectPath=document.FilePath;
   ProfileNames=names;BuiltinActionsEnabled=actions;LoadedRevision=bridge?["projectRevision"]?.ToString();lastChainLog="{}";
   WithoutMenus=bridge?["withoutMenus"]?.GetValue<bool>()??false;
  }catch{if(!ReferenceEquals(process,candidate))candidate.Dispose();throw;}
 }
 delegate bool WindowCallback(IntPtr window,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumWindows(WindowCallback callback,IntPtr data);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int count);
 [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
 Process FindExistingRuntime(string projectRuntimeDirectory=null) {
  // Pre-mutex releases were started in per-project GUID directories.
  using var editor=Process.GetCurrentProcess();
  int sessionId=editor.SessionId;
  Process existing=null;
  foreach(var candidate in Process.GetProcessesByName("PieMenu")) {
   try {
    if(existing!=null||candidate.Id==processId||candidate.SessionId!=sessionId)continue;
    bool managed=false;
    try {
     var source=candidate.MainModule?.FileName;
     if(source==null)continue;
     var directory=Path.GetDirectoryName(source);
     if(!Guid.TryParseExact(Path.GetFileName(directory),"N",out _)||
        !string.Equals(Path.GetFileName(Path.GetDirectoryName(directory)),"runtime",StringComparison.OrdinalIgnoreCase))continue;
     if(projectRuntimeDirectory!=null&&
        !string.Equals(Path.GetDirectoryName(directory),projectRuntimeDirectory,StringComparison.OrdinalIgnoreCase))continue;
     string diagnostics=Path.Combine(directory,"profile-diagnostics.json");
     if(!File.Exists(diagnostics))continue;
     var state=JsonNode.Parse(File.ReadAllText(diagnostics));
     managed=string.Equals(state?["notificationIcon"]?["file"]?.ToString(),source,StringComparison.OrdinalIgnoreCase)&&!candidate.HasExited;
    } catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {}
    if(managed)existing=candidate;
   } catch(Exception error)when(error is System.ComponentModel.Win32Exception or InvalidOperationException) {}
   finally {if(!ReferenceEquals(existing,candidate))candidate.Dispose();}
  }
  return existing;
 }
 public bool Start(WorkspaceDocument document,bool enableBuiltinActions=false,string editorExecutable=null,
  IReadOnlyDictionary<string,string> scriptApprovals=null,Func<bool> confirmReplacement=null,Action prepareProject=null,bool withoutMenus=false)=>
  StartCore(document,enableBuiltinActions,editorExecutable,scriptApprovals,confirmReplacement,false,prepareProject,withoutMenus);
 internal void RestartSaved(WorkspaceDocument document,int pid,string directory,string editorExecutable) {
  using var mutex=new Mutex(false,@"Local\Orbinexis.Runtime.Restart."+pid);
  try {if(!mutex.WaitOne(0))return;}
  catch(AbandonedMutexException){} // The previous request already exited.
  try {
   Attach(document,pid,directory,editorExecutable,notifyEditor:false);
   var native=SettingsDocument.Parse(File.ReadAllText(ConfigurationPath));
   var bridge=native["global"]?["studioBridge"];
   if(!string.Equals(bridge?["editorPath"]?.ToString(),editorExecutable,StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Сессия Runtime принадлежит другой сборке Studio.");
   var approvals=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   if(bridge?["stagedScriptApprovals"] is JsonObject staged)
    foreach(var item in staged)
     if(item.Value is JsonValue value&&value.TryGetValue<string>(out string hash))approvals[item.Key]=hash;
   StartCore(document,BuiltinActionsEnabled,editorExecutable,approvals,null,true,null,bridge?["withoutMenus"]?.GetValue<bool>()??false);
  }finally{mutex.ReleaseMutex();}
 }
 bool StartCore(WorkspaceDocument document,bool enableBuiltinActions,string editorExecutable,
  IReadOnlyDictionary<string,string> scriptApprovals,Func<bool> confirmReplacement,bool restartCurrent,Action prepareProject,bool withoutMenus) {
  using var existing=restartCurrent||IsRunning?null:FindExistingRuntime(ProjectRuntimeDirectory(document))??FindExistingRuntime();
  if(existing!=null&&confirmReplacement==null)throw new IOException(AlreadyRunning);
  if((existing!=null||IsRunning)&&confirmReplacement!=null&&!confirmReplacement())return false;
  prepareProject?.Invoke();
  var root=FindAssetsRoot();
  var source=File.Exists(Path.Combine(root,"runtime","PieMenu.exe"))?Path.Combine(root,"runtime","PieMenu.exe"):Path.Combine(root,"upstream","src","PieMenu.exe");
  var hashFile=File.Exists(Path.Combine(root,"runtime","PieMenu.exe"))?Path.Combine(root,"runtime","runtime.sha256"):Path.Combine(root,"verification","runtime.sha256");
  var packagedModern=Path.Combine(root,"runtime","modern");
  // Keep the packaged engine selected when its executable is missing but its metadata remains.
  var modern=File.Exists(Path.Combine(packagedModern,"runtime.sha256"))||
   File.Exists(Path.Combine(packagedModern,"profile-engine.version"))?packagedModern:ModernAssets(root);
  if(((document.Settings["global"]?["modernAppearance"]?["enabled"]?.GetValue<bool>()??true)||File.Exists(Path.Combine(modern,"profile-engine.version"))) && Directory.Exists(modern)) {
   source=Path.Combine(modern,"PieMenu.exe");hashFile=Path.Combine(modern,"runtime.sha256");
   if(!File.Exists(source))throw new FileNotFoundException($"Современный Runtime недоступен. Файл {Path.GetRelativePath(root,source)} отсутствует. Проверьте журнал защиты Windows.",source);
  }
  var expected=File.ReadAllText(hashFile).Trim();
  if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)))!=expected)throw new InvalidDataException("Контрольная сумма Runtime не совпадает с закреплённой версией.");
  bool profileEngine=File.Exists(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version"));
  if(document.Settings["appProfiles"].AsArray().SelectMany(p=>SettingsDocument.Array(p,"pieKeys")).Any(k=>k["studioGestures"]?["enabled"]?.GetValue<bool>()==true||SettingsDocument.Array(k,"pieMenus").Any(m=>Phase6Features.RingsEnabled(m)||SettingsDocument.Array(m,"functions").Any(f=>f["studioDynamic"]?["enabled"]?.GetValue<bool>()==true)))) {
   if(!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int phase6Version)||phase6Version<6)throw new InvalidDataException("Для колец, динамики и жестов требуется Runtime Phase 6.");
   if(document.Settings["global"]?["modernAppearance"]?["enabled"]?.GetValue<bool>()==false)throw new InvalidDataException("Для функций Phase 6 включите современное оформление.");
  }
  if(!profileEngine&&ProfileRules.RequiresEngine(document.Settings))throw new InvalidDataException("Для правил профилей и действий нужен современный Runtime из актуального комплекта Orbinexis Studio.");
  if(AutomationModel.RequiresEngine(document.Settings)&&(!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int automationVersion)||automationVersion<7))throw new InvalidDataException("Для цепочек и условных действий требуется Phase combined: 6 & 5.");
  if(AutomationModel.Actions(document.Settings).Any(a=>a["function"]?.ToString()=="mediaControl")&&(!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int mediaVersion)||mediaVersion<8))throw new InvalidDataException("Для проигрывателя требуется обновлённый Runtime Combined (протокол 8).");
  var safe=SettingsDocument.Export(document.Settings,enableBuiltinActions,profileEngine,scriptApprovals);
  if(StudioPreferences.Current.LightweightRuntimeOverlay) {
   safe["global"]["modernAppearance"]??=new JsonObject();
   safe["global"]["modernAppearance"]["lightweightOverlay"]=true;
  }
  if(withoutMenus)
   foreach(var profile in safe["appProfiles"].AsArray()) {
    profile["pieKeys"]=new JsonArray();
    if(profile["pieEnableKey"] is JsonObject enable)enable["useEnableKey"]=false;
   }
  if((document.Settings["global"]?["modernAppearance"]?["palette"]!=null||document.Settings["global"]?["modernAppearance"]?["widgetStyle"]!=null||AutomationModel.Actions(document.Settings).Any(a=>a["function"]?.ToString()=="launchBatch"))&&(!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int appearanceVersion)||appearanceVersion<9))throw new InvalidDataException("Для оформления и BAT/CMD требуется Runtime Phase 6.5.");
  if((AutomationModel.Actions(document.Settings).Any(a=>a["function"]?.ToString() is "textSnippet" or "windowLayout" or "macroInput")||
      SettingsDocument.Array(document.Settings,"appProfiles").Any(p=>p["studioProfile"]?["when"]!=null||
       SettingsDocument.Array(p,"pieKeys").Any(k=>SettingsDocument.Array(k,"pieMenus").Any(m=>m["studioStyle"]!=null))))&&
     (!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int featureVersion)||featureVersion<10))
   throw new InvalidDataException("Для этого проекта нужен Runtime Phase 7.");
  if(editorExecutable!=null) {
   if(!profileEngine||!int.TryParse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source),"profile-engine.version")).Trim(),out int version)||version<5)throw new InvalidDataException("Для доступа к Studio через трей требуется обновлённый Runtime. Редактор остаётся открыт.");
   editorExecutable=Path.GetFullPath(editorExecutable);if(!File.Exists(editorExecutable)||!Path.GetExtension(editorExecutable).Equals(".exe",StringComparison.OrdinalIgnoreCase))throw new FileNotFoundException("Не найден исполняемый файл Studio.");
   safe["global"]["studioBridge"]=new JsonObject{["editorPath"]=editorExecutable,["projectFile"]=Path.GetFullPath(document.FilePath),["editorPid"]=Environment.ProcessId,["builtinActionsEnabled"]=enableBuiltinActions,["projectRevision"]=Revision(document.Settings)};
   if(withoutMenus)safe["global"]["studioBridge"]["withoutMenus"]=true;
  }
  var conflicts=ProfileRules.Conflicts(withoutMenus?safe:document.Settings).Where(c=>c.StartsWith("Ошибка:")).ToList();
  if(conflicts.Count>0)throw new InvalidDataException(string.Join(Environment.NewLine,conflicts));
  var directory=Path.Combine(Path.GetDirectoryName(document.FilePath),"runtime",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
  File.Copy(source,Path.Combine(directory,"PieMenu.exe"));
  var staged=StageScripts(safe,directory,root);
  if(editorExecutable!=null&&staged.Count>0)safe["global"]["studioBridge"]["stagedScriptApprovals"]=staged;
  IconFiles.Stage(safe,directory,Path.GetDirectoryName(document.FilePath),root);
  WorkspaceDocument.WriteAtomic(Path.Combine(directory,"AHPSettings.json"),safe);
  if(restartCurrent&&!IsRunning)throw new IOException("Исходная сессия Runtime уже завершилась.");
  var previous=existing!=null&&!existing.HasExited?Path.GetDirectoryName(existing.MainModule.FileName):
   IsRunning?Path.GetDirectoryName(ConfigurationPath):null;
  Stop(existing);Stop();process?.Dispose();process=null;lastChainLog="{}";
  try {
   process=Launch(directory);
   if(editorExecutable!=null)WaitForReady(process,directory);
   StartTranslator(process,editorExecutable,directory);
  }catch(Exception error)when(previous!=null) {
   var message="Новый Runtime не запустился: "+error.Message;
   Stop();
   process?.Dispose();process=null;
   try {
    // The old diagnostic file remains until the restored process writes its own PID.
    using var restored=Launch(previous);
    try {
     WaitForReady(restored,previous,restoring:true);
     var old=JsonNode.Parse(File.ReadAllText(Path.Combine(previous,"AHPSettings.json")));
     StartTranslator(restored,old?["global"]?["studioBridge"]?["editorPath"]?.ToString(),previous);
    }
    catch {Stop(restored);throw;}
   }catch(Exception restoreError) {
    Stop();
    throw new IOException(message+" Прежний Runtime не восстановлен: "+restoreError.Message,restoreError);
   }
   throw new IOException(message+" Восстановлено прежнее меню.",error);
  }catch{Stop();throw;}
  processId=process.Id;BuiltinActionsEnabled=enableBuiltinActions;
  WithoutMenus=withoutMenus;
  ProjectPath=document.FilePath;
  ConfigurationPath=Path.Combine(directory,"AHPSettings.json");
  LoadedRevision=safe["global"]?["studioBridge"]?["projectRevision"]?.ToString();
  ProfileNames=safe["appProfiles"].AsArray().Select(p=>p["name"]?.ToString()??"Профиль").ToArray();
  return true;
 }
 internal bool TryOpenEditorOnExistingRuntime(string editorExecutable,string[] args) {
  if(string.IsNullOrWhiteSpace(editorExecutable))return false;
  using var existing=FindExistingRuntime();
  if(existing==null)return false;
  try {
   var directory=Path.GetDirectoryName(existing.MainModule?.FileName);
   if(string.IsNullOrEmpty(directory))return false;
   var native=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"AHPSettings.json")));
   var bridge=native?["global"]?["studioBridge"];
   string bridgeEditor=bridge?["editorPath"]?.ToString();
   if(!string.Equals(bridgeEditor,Path.GetFullPath(editorExecutable),StringComparison.OrdinalIgnoreCase))return false;
   int mode=args.Contains("--translator-settings")?3:args.Contains("--gestures")?2:args.Contains("--settings")?1:0;
   SendCommand(existing,mode==3?0x8009u:0x8003u,mode);
   return true;
  }catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException or
   System.ComponentModel.Win32Exception or System.Text.Json.JsonException){return false;}
 }
 static void StartTranslator(Process runtime,string editorExecutable,string directory) {
  if(editorExecutable==null)return;
  try {
   if(!StudioPreferences.Load(StudioPreferences.DefaultPath).Translator.Enabled)return;
   // Spawn translator as a direct child of PieMenu.exe so Windows Task Manager groups
   // Orbinexis Runtime, Studio and Modules inside a single expandable process tree.
   try {
    SendCommand(runtime,0x800A,0);
    return;
   }catch(IOException) {}
   var start=new ProcessStartInfo(editorExecutable){UseShellExecute=false,WorkingDirectory=directory};
   start.ArgumentList.Add("--translator-runtime");
   start.ArgumentList.Add(runtime.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
   start.ArgumentList.Add(runtime.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
   using var child=Process.Start(start);
  }catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) {
   TranslatorRuntime.SaveStatus(directory,"Не удалось запустить переводчик.");
  }
 }
 static Process Launch(string directory) {
  var launched=Process.Start(new ProcessStartInfo(Path.Combine(directory,"PieMenu.exe")){WorkingDirectory=directory,UseShellExecute=false})
   ??throw new IOException("Не удалось запустить Runtime.");
  if(!launched.WaitForExit(300))return launched;
  using(launched)throw new IOException(launched.ExitCode==InstanceInUse?AlreadyRunning:"Runtime завершился при запуске. Проверьте конфигурацию.");
 }
 static void WaitForReady(Process launched,string directory,bool restoring=false) {
  string diagnostic=Path.Combine(directory,"profile-diagnostics.json");
  for(int attempt=0;attempt<60;attempt++) {
   if(launched.HasExited)throw new IOException("Runtime завершился при инициализации.");
   JsonNode state=null;
   try{if(File.Exists(diagnostic))state=JsonNode.Parse(File.ReadAllText(diagnostic));}
   catch(IOException){}catch(System.Text.Json.JsonException){}
   bool fresh=state!=null&&(state["runtimePid"]!=null?state["runtimePid"].GetValue<int>()==launched.Id:
    !restoring||File.GetLastWriteTimeUtc(diagnostic)>=launched.StartTime.ToUniversalTime());
   if(fresh) {
    var error=state["error"]?.ToString();
    if(!string.IsNullOrEmpty(error))throw new IOException("Runtime: "+error);
    if(state["hookActive"]?.GetValue<int>()==1&&(restoring||state["editorPid"]?.GetValue<int>()>0))return;
   }
   Thread.Sleep(50);
  }
  throw new IOException("Runtime не подтвердил готовность.");
 }
 static JsonObject StageScripts(JsonObject settings,string directory,string root) {
  string interpreter=Path.Combine(root,"runtime","tools","AutoHotkey.exe");
  if(!File.Exists(interpreter))interpreter=Path.Combine(root,"build","modern-runtime","script-tools","AutoHotkey.exe");
  string stagedInterpreter=Path.Combine(directory,"AutoHotkey.exe");
  string interpreterHash=null;
  var stagedScripts=new Dictionary<string,string>();
  var approvals=new JsonObject();
  AutomationModel.VisitActions(settings,action=>{
   if(action["function"]?.ToString()!="runScript"||action["params"]?["scriptHash"]==null)return;
   var parameters=action["params"].AsObject();
   string sourcePath=Path.GetFullPath(parameters["filePath"].ToString());
   byte[] source=File.ReadAllBytes(sourcePath);
   string hash=Convert.ToHexString(SHA256.HashData(source));
   if(hash!=parameters["scriptHash"].ToString())throw new InvalidDataException("Скрипт изменён после разрешения.");
   if(interpreterHash==null) {
    var expected=File.ReadAllText(Path.Combine(Path.GetDirectoryName(interpreter),"runtime.sha256")).Trim();
    interpreterHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(interpreter)));
    if(interpreterHash!=expected)throw new InvalidDataException("Контрольная сумма интерпретатора скриптов не совпадает.");
    File.Copy(interpreter,stagedInterpreter);
   }
   if(!stagedScripts.TryGetValue(hash,out string target)) {
    string scripts=Path.Combine(directory,"scripts");
    Directory.CreateDirectory(scripts);
    target=Path.Combine(scripts,"approved-"+(stagedScripts.Count+1)+".ahk");
    File.WriteAllBytes(target,source);
    stagedScripts[hash]=target;
   }
   approvals[sourcePath]=hash;
   parameters["filePath"]=target;
   parameters["interpreter"]=stagedInterpreter;
   parameters["interpreterHash"]=interpreterHash;
  });
  return approvals;
 }
 string lastChainLog="{}";
 public string ChainLog(){if(ConfigurationPath==null)return "{}";string file=Path.Combine(Path.GetDirectoryName(ConfigurationPath),"chain-log.json");try{using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);using var reader=new StreamReader(stream);string current=reader.ReadToEnd();JsonNode.Parse(current);lastChainLog=current;}catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Text.Json.JsonException){}return lastChainLog;}
 public void RunChain(string id,bool dryRun=false) {
  if(ConfigurationPath==null)throw new InvalidOperationException("Runtime не запущен.");var settings=JsonNode.Parse(File.ReadAllText(ConfigurationPath)).AsObject();int index=AutomationModel.Chains(settings).Select((c,i)=>(Id:c["id"]?.ToString(),Index:i+1)).FirstOrDefault(c=>c.Id==id).Index;if(index==0)throw new InvalidDataException("Цепочка не найдена в запущенной конфигурации.");
  for(int attempt=0;attempt<100;attempt++){try{if(JsonNode.Parse(Diagnostics())["hookActive"]?.GetValue<int>()==1)break;}catch(System.Text.Json.JsonException){}Thread.Sleep(30);}SendCommand(0x8006,index,dryRun?1:0);
 }
 public void CancelChain()=>SendCommand(0x8007,0);
 public void Stop()=>Stop(process);
 static void Stop(Process target) {
  if(target==null||target.HasExited)return;
  Mutex translator=null;
  try {Mutex.TryOpenExisting(TranslatorRuntime.LifetimeName(target.Id,target.StartTime.ToUniversalTime().Ticks),out translator);}
  catch(InvalidOperationException)when(target.HasExited){}
  using var lifetime=translator;
  try {SendCommand(target,0x8007,0);}catch(IOException){}
  try {if(!target.HasExited)target.Kill();}
  catch(InvalidOperationException)when(target.HasExited){}
  if(!target.WaitForExit(5000))throw new IOException("Runtime не завершился.");
  if(lifetime!=null) {
   try {
    if(!lifetime.WaitOne(TimeSpan.FromSeconds(8)))throw new IOException("Переводчик предыдущего Runtime ещё завершает работу.");
   }catch(AbandonedMutexException){} // The translator process has already exited.
   lifetime.ReleaseMutex();
  }
 }
 public void Dispose(){process?.Dispose();} // Closing Studio deliberately leaves Runtime alive.
}
