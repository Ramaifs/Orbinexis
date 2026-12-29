using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json;
using Microsoft.Win32;

namespace Studio;

// Editor preferences belong to the user; menu appearance stays in the project.
public sealed class StudioPreferences {
 public static string DefaultRoot {
  get {
   if(Environment.GetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT") is {Length:>0} configured)return configured;
   string portable=Path.Combine(AppContext.BaseDirectory,"Settings");
   if(Directory.Exists(portable))return portable;
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Orbinexis Studio");
  }
 }
 public static string DefaultPath=>Path.Combine(DefaultRoot,"settings.json");
 static readonly Lazy<StudioPreferences> current=new(()=>Load(DefaultPath));
 public static StudioPreferences Current=>current.Value;
 readonly string path;
 JsonObject values=new();
 public string Error {get;private set;}
 public string Theme {
  get {
   string mode=values["theme"]?.ToString()??"classic";
   return mode=="dark"&&values["appearanceVersion"]==null?"classic":mode;
  }
 }
 public string AccentOverride=>values["accent"]?.ToString().ToUpperInvariant();
 internal StudioPalette CustomPalette {get;private set;}
 public bool ShowRuntimeStatus=>values["showRuntimeStatus"]?.GetValue<bool>()??true;
 public bool AnimateRuntime=>values["animateRuntime"]?.GetValue<bool>()??true;
 public bool ReduceBackgroundUsage=>values["reduceBackgroundUsage"]?.GetValue<bool>()??true;
 public bool AutoTrimIconCache=>values["autoTrimIconCache"]?.GetValue<bool>()??true;
 public bool LightweightRuntimeOverlay=>values["lightweightRuntimeOverlay"]?.GetValue<bool>()??false;
 public bool LowPowerWindowPolling=>values["lowPowerWindowPolling"]?.GetValue<bool>()??false;
 public bool OnboardingCompleted=>values["onboardingCompleted"]?.GetValue<bool>()??false;
 public int LaunchCount=>values["launchCount"] is JsonValue lc&&lc.TryGetValue<int>(out int count)&&count>=0?count:0;
 public bool AutoCheckUpdates=>values["autoCheckUpdates"]?.GetValue<bool>()??true;
 public string UpdateSourceUrl=>values["updateSourceUrl"]?.ToString();
 public string DismissedUpdateVersion=>values["dismissedUpdateVersion"]?.ToString();
 public string LastProjectPath=>values["lastProjectPath"]?.ToString();
 public string BackgroundImage=>values["backgroundImage"]?.ToString();
 public double BackgroundOpacity=>values["backgroundOpacity"] is JsonValue bv&&bv.TryGetValue<double>(out double bo)?Math.Clamp(bo,0.08,0.85):0.30;
 public string InterfaceMode {
  get {
   string raw=values["interfaceMode"]?.ToString()??"orbinexis";
   return raw is "orbinexis" or "kando" or "autohotpie"?raw:"orbinexis";
  }
 }
 public bool ShowTutorialOnStartup=>values["showTutorialOnStartup"]?.GetValue<bool>()??false;
 internal static readonly string[] DefaultHomeTiles=["menus","profiles","macros","templates","translator"];
 internal static readonly HashSet<string> AllowedHomeTiles=new(StringComparer.Ordinal){"menus","profiles","chains","templates","translator","diagnostics","settings","macros","icons"};
 public string[] HomeTiles {
  get {
   if(values["homeTiles"] is JsonArray list) {
    var result=list.Select(item=>item?.ToString()).Where(id=>!string.IsNullOrEmpty(id)&&AllowedHomeTiles.Contains(id)).Distinct(StringComparer.Ordinal).ToArray();
    if(result.Length>0)return result;
   }
   return [..DefaultHomeTiles];
  }
 }
 internal TranslatorPreferences Translator {
  get {
   try {
    var module=values["translator"]?.Deserialize<TranslatorPreferences>()??DefaultTranslator();
    if(values["translator"] is JsonObject saved) {
     if(module.SchemaVersion==0) {
      if(saved["Automatic"]==null)module=module with {Automatic=true};
      if(saved["Provider"]==null)module=module with {Provider=TranslatorBrowserBridge.Provider};
     }
     if(saved["AutoAppFilterMode"]==null&&!string.IsNullOrWhiteSpace(module.Apps)) {
      module=module with {AutoAppFilterMode=TranslatorInput.FilterWhitelist};
     }
    }
    if(module.Provider=="demo")module=module with {Provider=TranslatorBrowserBridge.Provider};
    return TranslatorLanguages.Migrate(module);
   }
   catch(JsonException){return new();}
  }
 }
 static TranslatorPreferences DefaultTranslator() {
  var defaults=new TranslatorPreferences {Provider="google-http",GoogleMethod="google-http",MicrosoftMethod="microsoft-http",YandexMethod="yandex-http",BackgroundBrowser=TranslatorBrowser.Windows,ExtensionBrowser=TranslatorBrowser.Windows};
  if(TranslatorBrowser.Resolve(TranslatorBrowser.Windows,true)!=null)return defaults;
  if(FirefoxDesktopTranslator.FindExecutable() is string firefox)return defaults with {BackgroundBrowser=firefox};
  if(TranslatorBrowser.Installed().FirstOrDefault(browser=>TranslatorBrowser.SupportsBackground(browser.Family)) is {} background)
   return defaults with {BackgroundBrowser=background.Executable};
  return defaults with {Provider=TranslatorBrowser.Resolve(TranslatorBrowser.Windows,false)!=null?TranslatorBrowserBridge.Provider:"google"};
 }
 StudioPreferences(string path){this.path=Path.GetFullPath(path);}
 public static StudioPreferences Load(string path) {
  var result=new StudioPreferences(path);
  try {
   if(File.Exists(path)) {
    var values=JsonNode.Parse(File.ReadAllText(path)) as JsonObject??throw new InvalidDataException("Ожидался объект настроек.");
    result.CustomPalette=Validate(values);result.values=values;
   }
  } catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException) {
   result.Error="Не удалось прочитать настройки Studio: "+path+". "+error.Message;
  }
  return result;
 }
 static StudioPalette Validate(JsonObject values) {
  if(values["theme"]!=null&&!StudioPalettes.Supports(values["theme"].ToString()))throw new InvalidDataException("Неизвестная тема Studio.");
  if(values["accent"]!=null&&!StudioColor.IsHex(values["accent"].ToString()))throw new InvalidDataException("Цвет задаётся как #RRGGBB.");
  if(values["showRuntimeStatus"] is JsonNode status&&(status is not JsonValue value||!value.TryGetValue<bool>(out _)))throw new InvalidDataException("Некорректная настройка состояния Runtime.");
  if(values["animateRuntime"] is JsonNode animate&&(animate is not JsonValue flag||!flag.TryGetValue<bool>(out _)))throw new InvalidDataException("Некорректная настройка анимации Runtime.");
  foreach(var key in new[]{"reduceBackgroundUsage","autoTrimIconCache","lightweightRuntimeOverlay","lowPowerWindowPolling","onboardingCompleted","autoCheckUpdates","showTutorialOnStartup"})
   if(values[key] is JsonNode node&&(node is not JsonValue b||!b.TryGetValue<bool>(out _)))throw new InvalidDataException($"Некорректное логическое значение: {key}.");
  if(values["interfaceMode"] is JsonNode imNode&&imNode.ToString() is not ("orbinexis" or "kando" or "autohotpie"))
   throw new InvalidDataException("Неизвестный режим интерфейса Studio.");
  if(values["launchCount"] is JsonNode countNode&&(countNode is not JsonValue cv||!cv.TryGetValue<int>(out int n)||n<0))
   throw new InvalidDataException("Некорректный счётчик запусков.");
  if(values["homeTiles"] is JsonNode tilesNode) {
   if(tilesNode is not JsonArray tilesArray||tilesArray.Any(item=>item is not JsonValue v||!v.TryGetValue<string>(out _)))
    throw new InvalidDataException("Некорректный список плиток главной страницы.");
  }
  if(values["backgroundOpacity"] is JsonNode bgOp&&(bgOp is not JsonValue bvo||!bvo.TryGetValue<double>(out double opVal)||opVal<0.05||opVal>1.0))
   throw new InvalidDataException("Некорректная прозрачность фона Studio.");
  return values["customPalette"] is JsonNode palette?StudioPalette.Parse(palette):null;
 }
 public void Update(string theme=null,string accent=null,bool? showRuntimeStatus=null,bool resetAccent=false,bool? animateRuntime=null,
  string[] homeTiles=null,bool? reduceBackgroundUsage=null,bool? autoTrimIconCache=null,bool? lightweightRuntimeOverlay=null,bool? lowPowerWindowPolling=null)
  =>Write(theme,accent,showRuntimeStatus,resetAccent,null,animateRuntime,homeTiles:homeTiles,reduceBackgroundUsage:reduceBackgroundUsage,
   autoTrimIconCache:autoTrimIconCache,lightweightRuntimeOverlay:lightweightRuntimeOverlay,lowPowerWindowPolling:lowPowerWindowPolling);
 internal void ApplyCustomPalette(StudioPalette palette)=>Write("custom",null,null,true,palette.ToJson(),null);
 internal void UpdateTranslator(TranslatorPreferences settings)=>Write(null,null,null,false,null,null,settings);
 internal void SetTranslatorEnabled(bool enabled)=>Write(null,null,null,false,null,null,translatorEnabled:enabled);
 internal void UpdateTranslatorOptimization(string speedMode=null,double? idleMinutes=null,bool? automatic=null,bool? screenFreezeFrame=null)
  =>Write(null,null,null,false,null,null,translatorOptSpeed:speedMode,translatorOptIdle:idleMinutes,translatorOptAuto:automatic,translatorOptFreeze:screenFreezeFrame);
 public void CompleteOnboarding(string lastProjectPath=null)=>Write(null,null,null,false,null,null,onboardingCompleted:true,lastProjectPath:lastProjectPath);
 public void RememberLastProject(string lastProjectPath)=>Write(null,null,null,false,null,null,lastProjectPath:lastProjectPath??"");
 public int RecordLaunch(){Write(null,null,null,false,null,null,incrementLaunch:true);return LaunchCount;}
 public void UpdateUpdater(bool? autoCheck=null,string sourceUrl=null,string dismissedVersion=null)
  =>Write(null,null,null,false,null,null,autoCheckUpdates:autoCheck,updateSourceUrl:sourceUrl,dismissedUpdateVersion:dismissedVersion);
 public void UpdateBackground(string imagePath=null,double? opacity=null)
  =>Write(null,null,null,false,null,null,backgroundImage:imagePath,backgroundOpacity:opacity);
 public void UpdateInterfaceMode(string mode)
  =>Write(null,null,null,false,null,null,interfaceMode:mode is "orbinexis" or "kando" or "autohotpie"?mode:"orbinexis");
 public void UpdateTutorialOnStartup(bool show)
  =>Write(null,null,null,false,null,null,showTutorialOnStartup:show);
 void Write(string theme,string accent,bool? showRuntimeStatus,bool resetAccent,JsonObject custom,bool? animateRuntime,
  TranslatorPreferences translator=null,bool? translatorEnabled=null,string[] homeTiles=null,
  bool? reduceBackgroundUsage=null,bool? autoTrimIconCache=null,bool? lightweightRuntimeOverlay=null,bool? lowPowerWindowPolling=null,
  string translatorOptSpeed=null,double? translatorOptIdle=null,bool? translatorOptAuto=null,bool? translatorOptFreeze=null,
  bool? onboardingCompleted=null,bool incrementLaunch=false,bool? autoCheckUpdates=null,string updateSourceUrl=null,string dismissedUpdateVersion=null,string lastProjectPath=null,
  string backgroundImage=null,double? backgroundOpacity=null,string interfaceMode=null,bool? showTutorialOnStartup=null) {
  // The same preferences file can be open in multiple Studio processes.
  string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
  using var writeLock=new Mutex(false,@"Global\Orbinexis.Studio.Preferences."+key);
  try {
   if(!writeLock.WaitOne(TimeSpan.FromSeconds(2)))throw new IOException("Настройки Studio заняты другим экземпляром.");
  } catch(AbandonedMutexException) {
   // The previous writer exited. Atomic replacement leaves the last complete file.
  }
  try {
   var latest=Load(path);
   if(latest.Error!=null)throw new IOException(latest.Error+" Исправьте файл настроек перед сохранением.");
   var next=latest.values;
   if(theme!=null){next["theme"]=theme;next["appearanceVersion"]=1;}
   if(resetAccent)next.Remove("accent");
   if(accent!=null)next["accent"]=accent.ToUpperInvariant();
   if(custom!=null)next["customPalette"]=custom;
   if(showRuntimeStatus.HasValue)next["showRuntimeStatus"]=showRuntimeStatus.Value;
   if(animateRuntime.HasValue)next["animateRuntime"]=animateRuntime.Value;
   if(reduceBackgroundUsage.HasValue)next["reduceBackgroundUsage"]=reduceBackgroundUsage.Value;
   if(autoTrimIconCache.HasValue)next["autoTrimIconCache"]=autoTrimIconCache.Value;
   if(lightweightRuntimeOverlay.HasValue)next["lightweightRuntimeOverlay"]=lightweightRuntimeOverlay.Value;
   if(lowPowerWindowPolling.HasValue)next["lowPowerWindowPolling"]=lowPowerWindowPolling.Value;
   if(onboardingCompleted.HasValue)next["onboardingCompleted"]=onboardingCompleted.Value;
   if(incrementLaunch)next["launchCount"]=latest.LaunchCount+1;
   if(autoCheckUpdates.HasValue)next["autoCheckUpdates"]=autoCheckUpdates.Value;
   if(updateSourceUrl!=null){if(string.IsNullOrWhiteSpace(updateSourceUrl))next.Remove("updateSourceUrl");else next["updateSourceUrl"]=updateSourceUrl.Trim();}
   if(dismissedUpdateVersion!=null){if(string.IsNullOrWhiteSpace(dismissedUpdateVersion))next.Remove("dismissedUpdateVersion");else next["dismissedUpdateVersion"]=dismissedUpdateVersion.Trim();}
   if(lastProjectPath!=null){if(string.IsNullOrWhiteSpace(lastProjectPath))next.Remove("lastProjectPath");else next["lastProjectPath"]=lastProjectPath;}
   if(backgroundImage!=null){if(string.IsNullOrWhiteSpace(backgroundImage))next.Remove("backgroundImage");else next["backgroundImage"]=backgroundImage.Trim();}
   if(backgroundOpacity.HasValue)next["backgroundOpacity"]=Math.Round(Math.Clamp(backgroundOpacity.Value,0.08,0.85),2);
   if(interfaceMode!=null)next["interfaceMode"]=interfaceMode;
   if(showTutorialOnStartup.HasValue)next["showTutorialOnStartup"]=showTutorialOnStartup.Value;
   if(homeTiles!=null) {
    var cleanTiles=homeTiles.Where(id=>!string.IsNullOrEmpty(id)&&AllowedHomeTiles.Contains(id)).Distinct(StringComparer.Ordinal).ToArray();
    var array=new JsonArray();foreach(var tile in cleanTiles.Length>0?cleanTiles:DefaultHomeTiles)array.Add(tile);
    next["homeTiles"]=array;
   }
   if(translator!=null) {
    var saved=next["translator"] as JsonObject??new JsonObject();
    var updates=JsonSerializer.SerializeToNode(translator with {Enabled=latest.Translator.Enabled}).AsObject();
    foreach(var field in updates)saved[field.Key]=field.Value?.DeepClone();
    next["translator"]=saved;
   }
   if(translatorOptSpeed!=null||translatorOptIdle.HasValue||translatorOptAuto.HasValue||translatorOptFreeze.HasValue) {
    var currentTr=latest.Translator;
    var updatedTr=currentTr with {
     BackgroundSpeedMode=translatorOptSpeed??currentTr.BackgroundSpeedMode,
     BackgroundIdleMinutes=translatorOptIdle??currentTr.BackgroundIdleMinutes,
     Automatic=translatorOptAuto??currentTr.Automatic,
     ScreenFreezeFrame=translatorOptFreeze??currentTr.ScreenFreezeFrame
    };
    var saved=next["translator"] as JsonObject??new JsonObject();
    var updates=JsonSerializer.SerializeToNode(updatedTr).AsObject();
    foreach(var field in updates)saved[field.Key]=field.Value?.DeepClone();
    next["translator"]=saved;
   }
   if(translatorEnabled.HasValue) {
    if(next["translator"] is not JsonObject module)
     next["translator"]=module=new JsonObject{[nameof(TranslatorPreferences.SchemaVersion)]=TranslatorLanguages.Schema,
      [nameof(TranslatorPreferences.Provider)]=DefaultTranslator().Provider,[nameof(TranslatorPreferences.GoogleMethod)]="google-http",
      [nameof(TranslatorPreferences.MicrosoftMethod)]="microsoft-http",[nameof(TranslatorPreferences.YandexMethod)]="yandex-http"};
    module[nameof(TranslatorPreferences.Enabled)]=translatorEnabled.Value;
   }
   var palette=Validate(next);
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   WorkspaceDocument.WriteAtomic(path,next);values=next;CustomPalette=palette;Error=null;
  } finally {writeLock.ReleaseMutex();}
 }
}

public static class StudioStartup {
 public const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 public const string ValueName="Orbinexis Studio";
 public static string Command(string executable,string project) {
  foreach(var path in new[]{executable,project})
   if(string.IsNullOrWhiteSpace(path)||path.Contains('"')||!Path.IsPathFullyQualified(path)||!File.Exists(path))throw new InvalidDataException("Для автозапуска нужны существующие Studio.exe и сохранённый проект.");
  if(!string.Equals(Path.GetFileName(executable),"Studio.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Настройте автозапуск из опубликованного Studio.exe.");
  return $"\"{executable}\" --startup --project \"{project}\"";
 }
 public static string Read(string keyPath=RunKey,string valueName=ValueName) {
  using var key=Registry.CurrentUser.OpenSubKey(keyPath);
  return key?.GetValue(valueName) as string;
 }
 public static void Set(string command,string keyPath=RunKey,string valueName=ValueName) {
  using var key=Registry.CurrentUser.CreateSubKey(keyPath,true)??throw new IOException("Не удалось открыть автозапуск текущего пользователя.");
  if(command==null)key.DeleteValue(valueName,false);else key.SetValue(valueName,command,RegistryValueKind.String);
  if(Read(keyPath,valueName)!=command)throw new IOException("Windows не подтвердила изменение автозапуска.");
 }
 public static void ApplyTrayCommand(string[] args,string executable,string keyPath=RunKey) {
  string command=args switch {
   ["--set-startup","on","--project",var project]=>Command(executable,project),
   ["--set-startup","off"]=>null,
   _=>throw new InvalidDataException("Укажите сохранённый проект для включения автозагрузки.")
  };
  Set(command,keyPath);
 }
 public static void Launch(string project) {
  var document=WorkspaceDocument.Open(project);
  using var session=new RuntimeSession();
  session.Start(document,true,Environment.ProcessPath);
 }
}
