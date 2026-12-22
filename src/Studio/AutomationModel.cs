using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
namespace Studio;

public static class AutomationModel {
 public const string CombinedName="Phase 6.5";
 public static readonly string[] NodeTypes={"Trigger","Action","Condition","Delay","Variable","Branch","Loop","End"};
 public static readonly string[] ExtraActions={"launchBatch","mediaControl","chain","conditional","openFile","setVolume","muteVolume","waitEvent","runScript","textSnippet","windowLayout","macroInput"};
 public static JsonArray Chains(JsonObject settings)=>settings["global"]?["studioAutomation"]?["chains"] as JsonArray??new JsonArray();
 public static bool RequiresEngine(JsonObject settings)=>Chains(settings).Count>0||Actions(settings).Any(a=>ExtraActions.Contains(a["function"]?.ToString()))||SettingsDocument.Array(settings,"appProfiles").SelectMany(p=>SettingsDocument.Array(p,"pieKeys")).SelectMany(k=>SettingsDocument.Array(k,"pieMenus")).SelectMany(m=>SettingsDocument.Array(m,"functions")).Any(s=>(s["studioDynamic"]?["variants"] as JsonArray??new()).Any(v=>v["when"]?["op"]!=null||!Phase6Features.ConditionKinds.Contains(v["when"]?["kind"]?.ToString())));
 public static JsonObject Create(string name="Новая цепочка") {
  var trigger=Node("Trigger",100,80);var end=Node("End",100,300);trigger["next"]=end["id"].ToString();
  return new(){["id"]=Guid.NewGuid().ToString("N"),["name"]=name,["entry"]=trigger["id"].ToString(),["timeoutMs"]=30000,["maxSteps"]=2048,["nodes"]=new JsonArray(trigger,end)};
 }
 public static JsonObject Node(string type,double x,double y) {
  var node=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["type"]=type,["name"]=type,["x"]=x,["y"]=y};
  if(type=="Action"){node["action"]="none";node["params"]=new JsonObject();}
  if(type is "Condition" or "Branch")node["outputs"]=new JsonArray(new JsonObject{["label"]="Да",["when"]=ConditionRules.Always(),["target"]=""});
  if(type=="Delay")node["delayMs"]=250;if(type=="Variable"){node["variable"]="value";node["operation"]="set";node["value"]="1";}if(type=="Loop")node["count"]=3;return node;
 }
 internal readonly record struct Connection(string Port, int Output, string Label, string Target);

 internal static IEnumerable<Connection> Connections(JsonObject node) {
  foreach (string port in new[] { "next", "after", "onError" }) {
   string target = node[port]?.ToString();
   if (!string.IsNullOrWhiteSpace(target)) yield return new(port, -1, port, target);
  }
  if (node["outputs"] is not JsonArray outputs) yield break;
  for (int i = 0; i < outputs.Count; i++) {
   string target = outputs[i]["target"]?.ToString();
   if (!string.IsNullOrWhiteSpace(target))
    yield return new("output", i, outputs[i]["label"]?.ToString() ?? "Ветка", target);
  }
 }

 public static IEnumerable<(string Port, string Target)> Edges(JsonObject node) =>
  Connections(node).Select(edge => (edge.Label, edge.Target));
 public static IEnumerable<JsonObject> Actions(JsonObject settings) {
  foreach(JsonObject profile in SettingsDocument.Array(settings,"appProfiles"))foreach(JsonObject key in SettingsDocument.Array(profile,"pieKeys"))foreach(var sector in Phase6Features.Actions(key))foreach(var action in NestedActions(sector))yield return action;
  foreach(var chain in Chains(settings))foreach(var node in SettingsDocument.Array(chain,"nodes"))if(node["type"]?.ToString()=="Action")foreach(var action in NestedActions(new JsonObject{["function"]=node["action"]?.DeepClone(),["params"]=node["params"]?.DeepClone()}))yield return action;
 }
 public static IEnumerable<JsonObject> NestedActions(JsonObject root,int depth=0){if(depth>12)throw new InvalidDataException("Слишком глубокие условные действия.");yield return root;if(root["function"]?.ToString()=="conditional"&&root["params"] is JsonObject p)foreach(string field in new[]{"then","else"})if(p[field] is JsonObject child)foreach(var item in NestedActions(child,depth+1))yield return item;}
 public static void Validate(JsonObject settings) {
  if(settings["global"]?["studioAutomation"] is JsonNode meta&&(meta is not JsonObject||meta["version"]?.GetValue<int>()!=1||meta["chains"] is not JsonArray))throw new InvalidDataException("Неизвестный формат Action Chains.");
  var chains=Chains(settings);if(chains.Count>128)throw new InvalidDataException("Допускается до 128 цепочек.");var ids=new HashSet<string>();foreach(var chain in chains)if(string.IsNullOrWhiteSpace(chain["id"]?.ToString())||!ids.Add(chain["id"].ToString()))throw new InvalidDataException("Повторный или пустой ID цепочки.");
  if(chains.ToJsonString().Length>2000000)throw new InvalidDataException("Суммарные данные цепочек превышают 2 миллиона символов.");
  foreach(JsonObject chain in chains)ValidateChain(chain,ids);
  var dependencies=chains.ToDictionary(c=>c["id"].ToString(),c=>SettingsDocument.Array(c,"nodes").Where(n=>n["type"]?.ToString()=="Action").SelectMany(n=>NestedActions(new JsonObject{["function"]=n["action"]?.DeepClone(),["params"]=n["params"]?.DeepClone()})).Where(a=>a["function"]?.ToString()=="chain").Select(a=>a["params"]["chainId"].ToString()).ToList());
  var visiting=new HashSet<string>();var done=new HashSet<string>();void Visit(string id){if(done.Contains(id))return;if(!visiting.Add(id))throw new InvalidDataException("Рекурсивный вызов цепочек запрещён.");foreach(string child in dependencies[id])Visit(child);visiting.Remove(id);done.Add(id);}foreach(string id in ids)Visit(id);
  foreach(JsonObject profile in SettingsDocument.Array(settings,"appProfiles"))foreach(JsonObject key in SettingsDocument.Array(profile,"pieKeys"))foreach(var sector in Phase6Features.Actions(key))ValidateAction(sector["function"].ToString(),sector["params"].AsObject(),ids);
 }
 public static void ValidateAction(string code,JsonObject p,HashSet<string> chainIds=null,int depth=0) {
  if(depth>12)throw new InvalidDataException("Слишком глубокое условное действие.");
  if(code=="chain"&&chainIds!=null&&!chainIds.Contains(p["chainId"]?.ToString()??""))throw new InvalidDataException("Действие ссылается на отсутствующую цепочку.");
  if(code=="conditional") {ConditionRules.Validate(p["when"]);foreach(string port in new[]{"then","else"}){if(p[port] is not JsonObject action||action["params"] is not JsonObject data||action["function"] is not JsonValue)throw new InvalidDataException("Задайте обе ветки условного действия.");ValidateAction(action["function"].ToString(),data,chainIds,depth+1);}}
  if(code=="waitEvent"){ConditionRules.Validate(p["when"]);Bound(p,"timeoutMs",1,600000);}
  if(code=="setVolume")Bound(p,"volume",0,100);
  if(code=="muteVolume"&&(p["state"]?.ToString()??"toggle") is not ("on" or "off" or "toggle"))throw new InvalidDataException("Состояние звука: on, off или toggle.");
  if(code is "openFile" or "runScript"&&string.IsNullOrWhiteSpace(p["filePath"]?.ToString()))throw new InvalidDataException("Укажите путь к файлу.");
  ActionParameters.ValidateLegacy(code,p);
 }
 static void Bound(JsonNode node,string field,int min,int max){if(node[field] is not JsonValue value||!value.TryGetValue<int>(out int n)||n<min||n>max)throw new InvalidDataException($"{field}: допустимо от {min} до {max}.");}
 public static void ValidateChain(JsonObject chain,HashSet<string> chainIds) {
  Bound(chain,"timeoutMs",1,600000);Bound(chain,"maxSteps",1,100000);var nodes=SettingsDocument.Array(chain,"nodes");if(nodes.Count is <2 or >256)throw new InvalidDataException("В цепочке должно быть 2–256 узлов.");
  var map=new Dictionary<string,JsonObject>();foreach(JsonObject node in nodes){string id=node["id"]?.ToString();if(string.IsNullOrEmpty(id)||!map.TryAdd(id,node)||!NodeTypes.Contains(node["type"]?.ToString()))throw new InvalidDataException("Некорректный ID или тип узла.");foreach(string axis in new[]{"x","y"})if(node[axis]==null||!double.IsFinite(Phase6Features.Number(node[axis]))||Math.Abs(Phase6Features.Number(node[axis]))>100000)throw new InvalidDataException("Некорректная позиция узла.");}
  string entry=chain["entry"]?.ToString()??"";if(!map.ContainsKey(entry)||map[entry]["type"].ToString()!="Trigger"||nodes.Count(n=>n["type"].ToString()=="Trigger")!=1)throw new InvalidDataException("Нужен один вход Trigger.");
  foreach(var node in map.Values){string type=node["type"].ToString();foreach(var edge in Edges(node))if(!map.ContainsKey(edge.Target))throw new InvalidDataException("Связь указывает на отсутствующий узел.");
   if(type=="End"&&Edges(node).Any()||type!="Loop"&&!string.IsNullOrEmpty(node["after"]?.ToString())||type!="Action"&&!string.IsNullOrEmpty(node["onError"]?.ToString()))throw new InvalidDataException("Выход не поддерживается этим типом узла.");
   if(type!="End"&&string.IsNullOrEmpty(node["next"]?.ToString()))throw new InvalidDataException("Соедините выход узла: "+node["name"]);
   if(type=="Action"){string action=node["action"]?.ToString();if(action=="submenu"||!ActionParameters.Supported.Contains(action??""))throw new InvalidDataException("Неизвестное действие узла или переход в подменю.");ValidateAction(action,node["params"]?.AsObject()??new(),chainIds);}
   if(type=="Delay")Bound(node,"delayMs",0,600000);
   if(type=="Loop"){Bound(node,"count",0,1000);if(string.IsNullOrEmpty(node["after"]?.ToString()))throw new InvalidDataException("Соедините выход после цикла.");}
   if(type=="Variable"&&(!ConditionRules.VariableName(node["variable"]?.ToString())||(node["operation"]?.ToString()??"set") is not ("set" or "add" or "toggle")))throw new InvalidDataException("Некорректная переменная или операция.");
   if(type is "Condition" or "Branch"){if(node["outputs"] is not JsonArray outputs||outputs.Count is <1 or >16)throw new InvalidDataException("У ветвления должно быть 1–16 условных выходов и выход по умолчанию.");foreach(var output in outputs){ConditionRules.Validate(output["when"]);if(string.IsNullOrEmpty(output["target"]?.ToString()))throw new InvalidDataException("Соедините условный выход.");}}
  }
  var reached=new HashSet<string>();void Walk(string id){if(!reached.Add(id))return;foreach(var e in Edges(map[id]))Walk(e.Target);}Walk(entry);if(reached.Count!=nodes.Count)throw new InvalidDataException("Есть узлы, недоступные от Trigger.");if(!map.Values.Any(n=>n["type"].ToString()=="End"))throw new InvalidDataException("Добавьте End.");
  var stack=new HashSet<string>();var finished=new HashSet<string>();void Cycle(string id){if(finished.Contains(id))return;if(!stack.Add(id))throw new InvalidDataException("Цикл должен возвращаться в узел Loop с ограничением повторов.");foreach(var edge in Edges(map[id]))if(map[edge.Target]["type"].ToString()!="Loop")Cycle(edge.Target);stack.Remove(id);finished.Add(id);}foreach(string id in map.Keys)Cycle(id);
  foreach(string start in map.Keys){var seen=new HashSet<string>();bool End(string id){if(!seen.Add(id))return false;if(map[id]["type"].ToString()=="End")return true;return Edges(map[id]).Any(e=>End(e.Target));}if(!End(start))throw new InvalidDataException("Узел не имеет пути к End.");}
 }
 public static bool SafeDocument(string path)=>new[]{".txt",".md",".pdf",".doc",".docx",".xls",".xlsx",".ppt",".pptx",".csv",".png",".jpg",".jpeg",".svg",".ico",".mp3",".wav",".mp4",".zip"}.Contains(Path.GetExtension(path??"").ToLowerInvariant());
 public static bool IsScriptApproved(string path,IReadOnlyDictionary<string,string> approvals)=>File.Exists(path)&&Path.GetExtension(path).Equals(".ahk",StringComparison.OrdinalIgnoreCase)&&approvals!=null&&approvals.TryGetValue(Path.GetFullPath(path),out string hash)&&Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))==hash;
 public static void SanitizeAction(JsonObject f,bool enabled,IReadOnlyDictionary<string,string> approvals=null,bool chainNode=false) {
  string code=f["function"]?.ToString();var p=f["params"] as JsonObject??new();p.Remove("scriptHash");p.Remove("interpreter");p.Remove("interpreterHash");p.Remove("_blocked");
  bool allowed=code is "none" or "submenu"||enabled&&ActionParameters.Supported.Contains(code??"");
  if(enabled&&code=="launchBatch")allowed=ActionParameters.BatchPath(p["filePath"]?.ToString())&&File.Exists(p["filePath"].ToString());
  if(enabled&&code is "launchApplication" or "switchApplication")allowed=ActionParameters.Executable(p)||p["filePath"]?.ToString().Contains("${")==true;
  if(enabled&&chainNode&&code is "launchApplication" or "switchApplication")allowed=Path.GetExtension(p["filePath"]?.ToString()).Equals(".exe",StringComparison.OrdinalIgnoreCase)||p["filePath"]?.ToString().Contains("${")==true;
  if(enabled&&code=="openURL")allowed=(p["url"]?.ToString().Contains("${")==true)||Uri.TryCreate(p["url"]?.ToString(),UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https";
  if(enabled&&code=="openFolder")allowed=Directory.Exists(p["filePath"]?.ToString())||p["filePath"]?.ToString().Contains("${")==true;
  if(enabled&&chainNode&&code=="openFolder")allowed=!string.IsNullOrWhiteSpace(p["filePath"]?.ToString());
  if(enabled&&code=="openFile")allowed=File.Exists(p["filePath"]?.ToString())&&SafeDocument(p["filePath"]?.ToString())||p["filePath"]?.ToString().Contains("${")==true;
  if(enabled&&chainNode&&code=="openFile")allowed=SafeDocument(p["filePath"]?.ToString())||p["filePath"]?.ToString().Contains("${")==true;
  if(enabled&&code=="runScript"){allowed=IsScriptApproved(p["filePath"]?.ToString(),approvals);if(allowed)p["scriptHash"]=approvals[Path.GetFullPath(p["filePath"].ToString())];}
  if(code=="conditional")foreach(string port in new[]{"then","else"})if(p[port] is JsonObject child)SanitizeAction(child,enabled,approvals,chainNode);
  if(!allowed){if(chainNode){p["_blocked"]="Действие отключено или не разрешено";}else{f["function"]="none";p=new();}}
  if(p.Parent!=f)f["params"]=p.DeepClone();var icon=f["icon"];string symbol=icon?["symbol"]?.ToString(),image=icon?["filePath"]?.ToString();bool tint=icon?["WBOnly"]?.ToString().Equals("true",StringComparison.OrdinalIgnoreCase)==true;f["icon"]=new JsonObject{["filePath"]=IconFiles.Safe(image)?image:"",["WBOnly"]=tint};if(symbol is "openFolder" or "openURL" or "submenu" or "none")f["icon"]["symbol"]=symbol;
  if(icon?["size"] is JsonValue size&&size.TryGetValue<int>(out int pixels)&&pixels is >=12 and <=32)f["icon"]["size"]=pixels;
  if(tint&&MenuAppearance.Color(icon?["tintColor"]?.ToString()))
   f["icon"]["tintArgb"]=Convert.ToInt64(icon["tintColor"].ToString()[1..],16)|0xFF000000L;
 }
 public static void PrepareExport(JsonObject settings,bool enabled,IReadOnlyDictionary<string,string> approvals) {
  if(settings["global"]?["studioAutomation"] is not JsonObject)settings["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=new JsonArray()};
  var automation=settings["global"]["studioAutomation"].AsObject();
  automation["actionsEnabled"]=enabled;automation.Remove("scriptApprovals");
  foreach(var chain in Chains(settings))foreach(var node in SettingsDocument.Array(chain,"nodes"))if(node["type"]?.ToString()=="Action") {
   var action=new JsonObject{["function"]=node["action"]?.DeepClone(),["params"]=node["params"]?.DeepClone()??new JsonObject()};SanitizeAction(action,enabled,approvals,true);node["action"]=action["function"]?.DeepClone();node["params"]=action["params"]?.DeepClone();
  }
 }
 public static void VisitActions(JsonObject settings,Action<JsonObject> visit) {
  foreach(JsonObject profile in SettingsDocument.Array(settings,"appProfiles"))foreach(JsonObject key in SettingsDocument.Array(profile,"pieKeys"))foreach(var sector in Phase6Features.Actions(key))foreach(var action in NestedActions(sector))visit(action);
  foreach(var chain in Chains(settings))foreach(var node in SettingsDocument.Array(chain,"nodes"))if(node["type"]?.ToString()=="Action") {var root=new JsonObject{["function"]=node["action"]?.DeepClone(),["params"]=node["params"]?.DeepClone()};foreach(var action in NestedActions(root))visit(action);node["params"]=root["params"]?.DeepClone();}
 }
}
