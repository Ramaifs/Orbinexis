using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Studio;

public static class ProfileRules {
 public static readonly string[] ConditionKinds={"always","exe","class","title","appRunning","screenArea"};
 public static void ValidateCondition(JsonNode condition) {
  ConditionRules.Validate(condition);
  int leaves=0;
  Check(condition);
  void Check(JsonNode node) {
   if(node["children"] is JsonArray children){foreach(var child in children)Check(child);return;}
   if(++leaves>64||!ConditionKinds.Contains(node["kind"]?.ToString())||node["value"]?.ToString().Contains("${")==true)
    throw new InvalidDataException("Профиль поддерживает до 64 проверок приложения, класса, заголовка или запущенного процесса.");
  }
 }
 public static string Id(JsonNode profile,int index)=>profile["studioProfile"]?["id"]?.ToString()??"legacy-"+index;
 public static int Priority(JsonNode profile)=>profile["studioProfile"]?["priority"]?.GetValue<int>()??0;
 public static bool Enabled(JsonNode node)=>node["enable"]?.GetValue<bool>()??true;
 public static string ReadTriggerMode(JsonNode activation) {
  string raw=activation?["triggerMode"]?.ToString();
  if(raw is "oneshot" or "toggle" or "hold")return raw;
  int legacy=activation?["submenuMode"]?.GetValue<int>()??4;
  return legacy<=2?"hold":"oneshot";
 }
 public static string ReadSelectionMode(JsonNode activation) {
  string raw=activation?["selectionMode"]?.ToString();
  if(raw is "click" or "hover" or "hoverFurther")return raw;
  int legacy=activation?["submenuMode"]?.GetValue<int>()??4;
  return legacy==4?"click":"hover";
 }
 public static void WriteActivationModes(JsonObject key,string triggerMode,string selectionMode) {
  var act=key["activationMode"] as JsonObject??new JsonObject();
  key["activationMode"]=act;
  string t=triggerMode is "oneshot" or "toggle" or "hold"?triggerMode:"oneshot";
  string s=selectionMode is "click" or "hover" or "hoverFurther"?selectionMode:"click";
  act["triggerMode"]=t;
  act["selectionMode"]=s;
  act["submenuMode"]=s=="hover"?(t=="hold"?1:3):4;
  act["pieKeyAction"]="Exit Menu";
 }
 public static string TriggerModeLabel(string mode)=>mode switch {
  "toggle"=>"Переключение",
  "hold"=>"Зажатие",
  _=>"Одноразовое нажатие"
 };
 public static string SelectionModeLabel(string mode)=>mode switch {
  "hover"=>"По наведению",
  "hoverFurther"=>"При наведении дальше",
  _=>"По клику"
 };
 public static string NormalizeHotkey(string key) {
  key=key.Trim().ToLowerInvariant();var modifiers="";
  while(key.Length>0&&"^!+#<>~*$".Contains(key[0])) {modifiers+=key[0];key=key[1..];}
  key=key switch{"escape"=>"esc","return"=>"enter","prior"=>"pgup","next"=>"pgdn","del"=>"delete","ins"=>"insert",_=>key};
  // Keep sided modifiers distinct; ignore hook and passthrough flags for collision checks.
  var tokens=Regex.Matches(modifiers,@"[<>]?[\^!+#]|[~*$]").Select(m=>m.Value).Where(t=>t!="~"&&t!="$");
  return string.Concat(tokens.Order(StringComparer.Ordinal))+key;
 }
 public static string Handle(string handle) {
  handle=handle.Trim();
  if(handle=="ahk_group regApps"||handle.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase)||handle.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)||handle.EndsWith("Func",StringComparison.OrdinalIgnoreCase))return handle;
  return handle.Equals("explorer.exe",StringComparison.OrdinalIgnoreCase)?"ahk_class CabinetWClass":"ahk_exe "+handle;
 }
 public static bool HotkeysOverlap(string first,string second) {
  first=NormalizeHotkey(first);second=NormalizeHotkey(second);if(first==second)return true;
  string Base(string k)=>Regex.Replace(k,@"^[<>\^!+#*]+","");
  if(Base(first)!=Base(second))return false;
  HashSet<char> Mods(string k)=>k[..(k.Length-Base(k).Length)].Where(c=>"^!+#".Contains(c)).ToHashSet();
  var a=Mods(first);var b=Mods(second);
  return first.Contains('*')&&second.Contains('*')||first.Contains('*')&&a.IsSubsetOf(b)||second.Contains('*')&&b.IsSubsetOf(a)||a.SetEquals(b);
 }
 public static bool RequiresEngine(JsonObject settings)=>SettingsDocument.Array(settings,"appProfiles").Any(p=>p["studioProfile"]!=null||SettingsDocument.Array(p,"ahkHandles").Any(h=>h.ToString().StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase))||SettingsDocument.Array(p,"pieKeys").Any(k=>SettingsDocument.Array(k,"pieMenus").Any(m=>SettingsDocument.Array(m,"functions").Any(f=>f["function"]?.ToString() is "launchApplication" or "activateApplication"||f["params"]?["target"]!=null||f["params"]?["x"]!=null||f["params"]?["width"]!=null))));
 public static void Validate(JsonObject settings) {
  var profiles=SettingsDocument.Array(settings,"appProfiles");var ids=new HashSet<string>(StringComparer.Ordinal);
  for(int i=0;i<profiles.Count;i++) {
   var profile=profiles[i];if(!ids.Add(Id(profile,i)))throw new InvalidDataException("Повторный ID профиля.");
   if(profile["studioProfile"] is JsonNode meta) {
    if(meta is not JsonObject||string.IsNullOrWhiteSpace(Id(profile,i)))throw new InvalidDataException("Некорректные данные профиля.");
    _=Priority(profile);
    if(meta["when"] is JsonNode condition)ValidateCondition(condition);
   }
   foreach(var handle in SettingsDocument.Array(profile,"ahkHandles").Select(h=>Handle(h.ToString())))
    if(!handle.EndsWith("Func",StringComparison.OrdinalIgnoreCase)&&handle!="ahk_group regApps"&&!Regex.IsMatch(handle,@"^ahk_(exe|class) [^\r\n]+$",RegexOptions.IgnoreCase))throw new InvalidDataException("Профиль поддерживает EXE или класс окна.");
  }
  for(int i=0;i<profiles.Count;i++)_ = EffectiveKeys(profiles,i,new HashSet<int>());
 }
 public static JsonArray EffectiveKeys(JsonArray profiles,int index,HashSet<int> visiting=null)=>
  new(EffectiveKeySources(profiles,index,visiting).Select(key=>key.DeepClone()).ToArray());
 internal static List<JsonNode> RuntimeKeySources(JsonArray profiles,int index) {
  var keys=EffectiveKeySources(profiles,index);
  if(index>0)foreach(var key in SettingsDocument.Array(profiles[0],"pieKeys").Where(k=>k["globalMenu"]?.GetValue<bool>()==true))
   if(!keys.Any(local=>NormalizeHotkey(local["hotkey"].ToString())==NormalizeHotkey(key["hotkey"].ToString())))keys.Add(key);
  return keys;
 }
 static List<JsonNode> EffectiveKeySources(JsonArray profiles,int index,HashSet<int> visiting=null) {
  visiting??=new();if(!visiting.Add(index))throw new InvalidDataException("Цикл наследования профилей.");
  var profile=profiles[index];var result=new List<JsonNode>();var parent=profile["studioProfile"]?["parentId"]?.ToString();
  if(!string.IsNullOrWhiteSpace(parent)) {
   int parentIndex=Enumerable.Range(0,profiles.Count).FirstOrDefault(i=>Id(profiles[i],i)==parent,-1);
   if(parentIndex<0)throw new InvalidDataException("Не найден родитель профиля: "+parent);
   result=EffectiveKeySources(profiles,parentIndex,visiting);
  }
  // A local key overrides the parent's whole key, including all submenus. Disabled overrides suppress inheritance.
  var local=SettingsDocument.Array(profile,"pieKeys");
  foreach(var key in local) {
   var normalized=NormalizeHotkey(key["hotkey"].ToString());
   for(int j=result.Count-1;j>=0;j--)if(NormalizeHotkey(result[j]["hotkey"].ToString())==normalized)result.RemoveAt(j);
  }
  result.AddRange(local);
  visiting.Remove(index);return result;
 }
 public static JsonObject Materialize(JsonObject settings) {
  Validate(settings);var copy=(JsonObject)settings.DeepClone();var profiles=SettingsDocument.Array(copy,"appProfiles");var source=SettingsDocument.Array(settings,"appProfiles");
  for(int i=0;i<profiles.Count;i++) {
   var p=profiles[i];p["pieKeys"]=new JsonArray(RuntimeKeySources(source,i).Select(key=>key.DeepClone()).ToArray());
   p["enable"]??=true;p["pieEnableKey"]??=new JsonObject{["useEnableKey"]=false};
   p["studioProfile"]??=new JsonObject();p["studioProfile"]["id"]=Id(source[i],i);
   p["studioProfile"]["priority"]=Priority(source[i]);
   string pTrig=p["studioProfile"]["profileTriggerKey"]?.ToString()??"";
   if(!string.IsNullOrWhiteSpace(pTrig)) {
    p["studioProfile"]["profileTriggerKey"]=(pTrig.Contains('~')?"~":"")+(pTrig.Contains('$')?"$":"")+NormalizeHotkey(pTrig);
    string pMode=p["studioProfile"]["profileTriggerMode"]?.ToString();
    p["studioProfile"]["profileTriggerMode"]=pMode is "oneshot" or "toggle" or "hold"?pMode:"oneshot";
   }
   var parentId=source[i]["studioProfile"]?["parentId"]?.ToString();int parentIndex=Enumerable.Range(0,source.Count).FirstOrDefault(n=>Id(source[n],n)==parentId,-1);p["studioProfile"]["parentName"]=parentIndex<0?"":source[parentIndex]["name"]?.ToString();
   p["ahkHandles"]=new JsonArray(SettingsDocument.Array(p,"ahkHandles").Select(h=>(JsonNode)JsonValue.Create(Handle(h.ToString()))).ToArray());
   foreach(var key in SettingsDocument.Array(p,"pieKeys")) {
    key["enable"]??=true;
    var hotkey=key["hotkey"].ToString();
    key["hotkey"]=(hotkey.Contains('~')?"~":"")+(hotkey.Contains('$')?"$":"")+NormalizeHotkey(hotkey);
    if(key["activationMode"] is JsonObject act) {
     if(act["triggerMode"]!=null||act["selectionMode"]!=null) {
      act["triggerMode"]=ReadTriggerMode(act);
      act["selectionMode"]=ReadSelectionMode(act);
     }
    }
   }
  }
  foreach(var profile in profiles)foreach(var key in SettingsDocument.Array(profile,"pieKeys"))if(key["studioGestures"]?["enabled"]?.GetValue<bool>()==true)key["studioGestures"]["hotkey"]=NormalizeHotkey(key["studioGestures"]["hotkey"].ToString());
  return copy;
 }
 public static List<string> Conflicts(JsonObject settings,Func<string,string> display=null) {
  display??=key=>key;
  var result=new List<string>();var profiles=SettingsDocument.Array(Materialize(settings),"appProfiles");
  for(int i=0;i<profiles.Count;i++) {
   var p=profiles[i];if(!Enabled(p))continue;
   var keys=SettingsDocument.Array(p,"pieKeys").Where(Enabled).ToList();
   foreach(var group in keys.GroupBy(k=>NormalizeHotkey(k["hotkey"].ToString())).Where(g=>g.Count()>1))result.Add($"Ошибка: {p["name"]}: повтор клавиши {display(group.Key)}.");
   for(int a=0;a<keys.Count;a++)for(int b=0;b<a;b++)if(NormalizeHotkey(keys[a]["hotkey"].ToString())!=NormalizeHotkey(keys[b]["hotkey"].ToString())&&HotkeysOverlap(keys[a]["hotkey"].ToString(),keys[b]["hotkey"].ToString()))result.Add($"Ошибка: {p["name"]}: пересечение {display(keys[a]["hotkey"].ToString())} / {display(keys[b]["hotkey"].ToString())}.");
   if(p["pieEnableKey"]?["useEnableKey"]?.GetValue<bool>()==true&&keys.Any(k=>HotkeysOverlap(k["hotkey"].ToString(),p["pieEnableKey"]["enableKey"].ToString())))result.Add($"Ошибка: {p["name"]}: клавиша включения совпадает с меню.");
   string myTrig=p["studioProfile"]?["profileTriggerKey"]?.ToString()??"";
   for(int j=0;j<i;j++) {
    var other=profiles[j];if(!Enabled(other))continue;
    string otherTrig=other["studioProfile"]?["profileTriggerKey"]?.ToString()??"";
    if(!string.IsNullOrWhiteSpace(myTrig)&&!string.IsNullOrWhiteSpace(otherTrig)&&HotkeysOverlap(myTrig,otherTrig))
     result.Add($"Ошибка: {p["name"]} / {other["name"]}: совпадает клавиша вызова профиля {display(myTrig)}.");
    var a=SettingsDocument.Array(p,"ahkHandles").Select(h=>h.ToString()).ToList();var b=SettingsDocument.Array(other,"ahkHandles").Select(h=>h.ToString()).ToList();
    bool fallback=a.Contains("ahk_group regApps")||b.Contains("ahk_group regApps");
    bool overlap=a.Intersect(b,StringComparer.OrdinalIgnoreCase).Any()||a.Any(x=>x.StartsWith("ahk_class "))&&b.Any(x=>x.StartsWith("ahk_exe "))||b.Any(x=>x.StartsWith("ahk_class "))&&a.Any(x=>x.StartsWith("ahk_exe "));
    if(fallback||!overlap)continue;
    var shared=keys.Select(k=>NormalizeHotkey(k["hotkey"].ToString())).Where(key=>SettingsDocument.Array(other,"pieKeys").Where(Enabled).Any(k=>HotkeysOverlap(key,k["hotkey"].ToString())));
    foreach(var key in shared)result.Add($"Пересечение: {p["name"]} / {other["name"]}: {display(key)}; выбор по приоритету, затем порядку профилей.");
   }
  }
  return result;
 }
 public static List<string> Compatibility(JsonObject settings) {
  var messages=new List<string>();
  foreach(var p in SettingsDocument.Array(settings,"appProfiles")) {
   if(SettingsDocument.Array(p,"ahkHandles").Any(h=>h.ToString().EndsWith("Func",StringComparison.OrdinalIgnoreCase)))messages.Add($"{p["name"]}: функциональный контекст отключён при запуске; исходные данные сохранены.");
   foreach(var key in SettingsDocument.Array(p,"pieKeys"))foreach(var menu in SettingsDocument.Array(key,"pieMenus"))foreach(var f in SettingsDocument.Array(menu,"functions"))
    if(!ActionParameters.Supported.Contains(f["function"].ToString()))messages.Add($"{p["name"]} / {f["label"]}: {f["function"]} отключено при запуске; исходные данные сохранены.");
  }
  return messages.Distinct().ToList();
 }
}
