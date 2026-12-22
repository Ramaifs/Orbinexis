using System.IO;
using System.Text.Json.Nodes;
namespace Studio;
public static class ActionParameters {
 public static readonly HashSet<string> Supported=new(){"launchBatch","mediaControl","none","submenu","sendText","sendKey","mouseClick","openURL","openFolder","switchApplication","launchApplication","activateApplication","moveWindow","resizeWindow","menuSelect","repeatLastFunction","chain","conditional","openFile","setVolume","muteVolume","waitEvent","runScript","textSnippet","windowLayout","macroInput"};
 public static JsonObject Defaults(string action)=>action switch {
  "launchBatch"=>new(){["filePath"]=""},
  "mediaControl"=>new(){["command"]="playPause",["playerExe"]=""},
  "submenu"=>new(){["pieMenuNumber"]=0,["isBack"]=false},
  "launchApplication" or "switchApplication"=>new(){["filePath"]="",["multipleInstanceApplication"]=false},
  "activateApplication"=>new(){["target"]="ahk_exe notepad.exe"},
  "moveWindow"=>new(){["target"]="active",["x"]=100,["y"]=100},
  "resizeWindow"=>new(){["target"]="active",["width"]=800,["height"]=600},
  "mouseClick"=>new(){["button"]="right",["shift"]=false,["ctrl"]=false,["alt"]=false,["drag"]=false},
  "menuSelect"=>new(){["menuPath"]=new JsonArray()},
  "repeatLastFunction"=>new(){["timeout"]=1},
  "windowLayout"=>new(){["target"]="active",["layout"]="maximize",["monitor"]=1},
  "textSnippet"=>new(){["template"]=""},
  "chain"=>new(){["chainId"]=""},
  "conditional"=>new(){["when"]=ConditionRules.Always(),["then"]=new JsonObject{["function"]="none",["params"]=new JsonObject()},["else"]=new JsonObject{["function"]="none",["params"]=new JsonObject()}},
  "waitEvent"=>new(){["when"]=new JsonObject{["kind"]="windowExists",["value"]="active"},["timeoutMs"]=5000},
  "openFile" or "runScript"=>new(){["filePath"]=""},"setVolume"=>new(){["volume"]=50},"muteVolume"=>new(){["state"]="toggle"},_=>new()
 };
 public static void Validate(string action,JsonObject p)=>AutomationModel.ValidateAction(action,p);
 public static void ValidateLegacy(string action,JsonObject p) {
  if(action=="launchBatch"&&!BatchPath(p["filePath"]?.ToString()))throw new InvalidDataException("Укажите BAT/CMD без кавычек, процентов и переносов строки.");
  if(action=="mediaControl"){
   if(p["command"]?.ToString() is not ("next" or "previous" or "playPause" or "stop" or "open"))throw new InvalidDataException("Неизвестная команда проигрывателя.");
   ValidatePlayer(p["playerExe"]?.ToString());
  }
  if(action is "activateApplication" or "moveWindow" or "resizeWindow" or "windowLayout") {
   var target=p["target"]?.ToString()??"active";
   if(target!="active"&&!target.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)&&!target.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Цель: active, ahk_exe имя.exe или ahk_class класс.");
   if(target.Contains('\n')||target.Contains('\r'))throw new InvalidDataException("Некорректная цель окна.");
  }
  if(action=="windowLayout"&&(p["layout"]?.ToString() is not ("maximize" or "minimize" or "restore" or "left" or "right" or "monitor")
     ||p["monitor"] is not JsonValue monitor||!monitor.TryGetValue<int>(out int display)||display is <1 or >64))
   throw new InvalidDataException("Выберите состояние окна и номер монитора от 1 до 64.");
  if(action=="textSnippet"&&(p["template"] is not JsonValue template||!template.TryGetValue<string>(out string text)||text.Length>32768))
   throw new InvalidDataException("Шаблон должен содержать до 32 768 символов.");
  if(action=="macroInput") {
   string kind=p["kind"]?.ToString();
   if(kind is "keyDown" or "keyUp") {
    if(!Number("key",1,254))throw new InvalidDataException("Некорректная клавиша макроса.");
   }else if(kind is "mouseDown" or "mouseUp" or "mouseMove" or "wheel") {
    if(!Number("x",-100000,100000)||!Number("y",-100000,100000)||
       (kind is "mouseDown" or "mouseUp")&&p["button"]?.ToString() is not ("Left" or "Right" or "Middle")||
       kind=="wheel"&&!Number("delta",-2400,2400))
     throw new InvalidDataException("Некорректное действие мыши в макросе.");
   }else throw new InvalidDataException("Неизвестный шаг макроса.");
   bool Number(string field,int min,int max)=>p[field] is JsonValue value&&value.TryGetValue<int>(out int number)&&number>=min&&number<=max;
  }
  foreach(var name in new[]{"x","y","width","height"})if(p[name]!=null) {
   if(p[name] is not JsonValue v||!v.TryGetValue<int>(out int value)||Math.Abs((long)value)>100000||(name is "width" or "height")&&value<1)throw new InvalidDataException("Некорректная координата/размер: "+name);
  }
  if(action=="moveWindow"&&(p.ContainsKey("x")!=p.ContainsKey("y")))throw new InvalidDataException("Укажите x и y вместе.");
  if(action=="resizeWindow"&&(p.ContainsKey("width")!=p.ContainsKey("height")))throw new InvalidDataException("Укажите width и height вместе.");
 }
 public static bool Executable(JsonObject p)=>File.Exists(p["filePath"]?.ToString())&&Path.GetExtension(p["filePath"].ToString()).Equals(".exe",StringComparison.OrdinalIgnoreCase);
 public static bool BatchPath(string file)=>!string.IsNullOrWhiteSpace(file)&&Path.IsPathFullyQualified(file)&&(file.EndsWith(".bat",StringComparison.OrdinalIgnoreCase)||file.EndsWith(".cmd",StringComparison.OrdinalIgnoreCase))&&file.IndexOfAny(new[]{'"','%','\r','\n'})<0;
 public static void ValidatePlayer(string path){if(!string.IsNullOrEmpty(path)&&(!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||path.IndexOfAny(new[]{'\r','\n','\"'})>=0||path.Contains("${")))throw new InvalidDataException("Проигрыватель: путь к EXE или пустое значение для медиаклавиш Windows.");}
}
