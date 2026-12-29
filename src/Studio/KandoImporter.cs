using System.IO;
using System.Text.Json.Nodes;

namespace Studio;

public sealed record KandoImportSummary(int MenusImported,int ItemsImported,int SubmenusImported,string SourcePath);

public static class KandoImporter {
 public static string DefaultKandoMenusPath=>
  Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"kando","menus.json");

 public static bool HasDefaultKandoMenus()=>File.Exists(DefaultKandoMenusPath);

 public static (bool Found,int MenuCount,string Path) InspectDefault() {
  string path=DefaultKandoMenusPath;
  if(!File.Exists(path))return (false,0,path);
  try {
   var node=JsonNode.Parse(File.ReadAllText(path));
   int count=(node?["menus"] as JsonArray)?.Count??0;
   return (true,count,path);
  } catch {
   return (true,0,path);
  }
 }

 public static string ConvertShortcut(string kandoShortcut) {
  if(string.IsNullOrWhiteSpace(kandoShortcut))return "^space";
  var parts=kandoShortcut.Split('+',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  string mods="";
  string mainKey="";
  foreach(string raw in parts) {
   string lower=raw.ToLowerInvariant();
   if(lower is "control" or "ctrl" or "commandorcontrol" or "cmdorctrl"){if(!mods.Contains('^'))mods+="^";}
   else if(lower is "alt" or "option"){if(!mods.Contains('!'))mods+="!";}
   else if(lower is "shift"){if(!mods.Contains('+'))mods+="+";}
   else if(lower is "super" or "meta" or "win" or "windows" or "command"){if(!mods.Contains('#'))mods+="#";}
   else mainKey=lower switch {
    "space" or "spacebar"=>"space",
    "return" or "enter"=>"enter",
    "escape" or "esc"=>"esc",
    "backspace"=>"backspace",
    "delete" or "del"=>"delete",
    "insert" or "ins"=>"insert",
    "pageup"=>"pgup",
    "pagedown"=>"pgdn",
    "arrowup" or "up"=>"up",
    "arrowdown" or "down"=>"down",
    "arrowleft" or "left"=>"left",
    "arrowright" or "right"=>"right",
    _=>lower.StartsWith("key",StringComparison.Ordinal)&&lower.Length==4?lower[3..]:
      lower.StartsWith("digit",StringComparison.Ordinal)&&lower.Length==6?lower[5..]:lower
   };
  }
  if(string.IsNullOrWhiteSpace(mainKey))return "^space";
  return ProfileRules.NormalizeHotkey(mods+mainKey);
 }

 public static KandoImportSummary ImportIntoSettings(JsonObject targetSettings,string menusJsonPath) {
  if(!File.Exists(menusJsonPath))throw new FileNotFoundException("Файл Kando menus.json не найден.",menusJsonPath);
  var rootNode=JsonNode.Parse(File.ReadAllText(menusJsonPath)) as JsonObject
   ??throw new InvalidDataException("Файл Kando menus.json имеет неверный формат.");
  var kandoMenus=rootNode["menus"] as JsonArray??new JsonArray();
  var profiles=SettingsDocument.Array(targetSettings,"appProfiles");
  if(profiles.Count==0) {
   profiles.Add(new JsonObject {
    ["name"]="Default Profile",["enable"]=true,
    ["ahkHandles"]=new JsonArray("ahk_group regApps"),
    ["pieKeys"]=new JsonArray(),
    ["pieEnableKey"]=new JsonObject{["useEnableKey"]=false,["enableKey"]="capslock",["toggle"]=true,["sendOriginalFunc"]=false},
    ["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0}
   });
  }
  int menusAdded=0,itemsAdded=0,submenusAdded=0;
  var usedKeys=new HashSet<string>(
   profiles.SelectMany(p=>SettingsDocument.Array(p,"pieKeys")).Select(k=>ProfileRules.NormalizeHotkey(k["hotkey"]?.ToString()??"")),
   StringComparer.OrdinalIgnoreCase);

  foreach(var mNode in kandoMenus) {
   if(mNode is not JsonObject km)continue;
   var kRoot=km["root"] as JsonObject;
   if(kRoot==null)continue;

   string menuName=kRoot["name"]?.ToString();
   if(string.IsNullOrWhiteSpace(menuName))menuName=$"Меню Kando {menusAdded+1}";
   string hotkey=ConvertShortcut(km["shortcut"]?.ToString());
   if(usedKeys.Contains(hotkey)) {
    foreach(string candidate in new[]{"!q","!w","!e","!z","^!f1","^!f2","^!f3","^!f4","^!f5","^!f6"}) {
     if(!usedKeys.Contains(candidate)){hotkey=candidate;break;}
    }
   }
   usedKeys.Add(hotkey);

   var pieMenus=new JsonArray();
   int rootIdx=BuildMenuTree(kRoot,pieMenus,-1,ref itemsAdded,ref submenusAdded);
   if(rootIdx!=0)continue;

   var pieKey=new JsonObject {
    ["name"]=menuName,
    ["hotkey"]=hotkey,
    ["enable"]=true,
    ["globalMenu"]=false,
    ["labelDelay"]=0,
    ["activationMode"]=new JsonObject {
     ["submenuMode"]=km["hoverMode"]?.GetValue<bool>()==true?3:4,
     ["triggerMode"]="oneshot",
     ["selectionMode"]=km["hoverMode"]?.GetValue<bool>()==true?"hover":"click",
     ["pieKeyAction"]="Exit Menu",
     ["clickableFunctions"]=true,
     ["openMenuInCenter"]=km["centered"]?.GetValue<bool>()==true,
     ["decoupleMouse"]=false,
     ["escapeRadius"]=new JsonObject{["enable"]=false,["radius"]=280}
    },
    ["pieMenus"]=pieMenus
   };

   // Map Kando conditions (appName, windowName, screenArea) into a dedicated profile if present.
   var cond=km["conditions"] as JsonObject;
   string appName=cond?["appName"]?.ToString()?.Trim();
   string winName=cond?["windowName"]?.ToString()?.Trim();
   var area=cond?["screenArea"] as JsonObject;
   bool hasArea=area!=null&&area["xMin"]!=null&&area["xMax"]!=null&&area["yMin"]!=null&&area["yMax"]!=null;

   if(!string.IsNullOrWhiteSpace(appName)||!string.IsNullOrWhiteSpace(winName)||hasArea) {
    var handles=new JsonArray();
    if(!string.IsNullOrWhiteSpace(appName)) {
     string exe=appName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?appName:appName+".exe";
     handles.Add("ahk_exe "+exe);
    } else {
     handles.Add("ahk_group regApps");
    }
    var condChildren=new JsonArray();
    if(!string.IsNullOrWhiteSpace(winName))
     condChildren.Add(new JsonObject{["kind"]="title",["value"]=winName});
    if(hasArea) {
     string areaVal=$"{area["xMin"]},{area["yMin"]},{area["xMax"]},{area["yMax"]}";
     condChildren.Add(new JsonObject{["kind"]="screenArea",["value"]=areaVal});
    }
    var meta=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=10};
    if(condChildren.Count==1)meta["when"]=condChildren[0].DeepClone();
    else if(condChildren.Count>1)meta["when"]=new JsonObject{["op"]="all",["children"]=condChildren};

    profiles.Add(new JsonObject {
     ["name"]=$"Kando · {menuName}",
     ["enable"]=true,
     ["ahkHandles"]=handles,
     ["pieKeys"]=new JsonArray{pieKey},
     ["pieEnableKey"]=new JsonObject{["useEnableKey"]=false,["enableKey"]="capslock",["toggle"]=true,["sendOriginalFunc"]=false},
     ["studioProfile"]=meta
    });
   } else {
    SettingsDocument.Array(profiles[0],"pieKeys").Add(pieKey);
   }
   menusAdded++;
  }
  return new(menusAdded,itemsAdded,submenusAdded,menusJsonPath);
 }

 public static WorkspaceDocument CreateProjectFromKando(string menusJsonPath,string projectsRoot) {
  var doc=StarterProfiles.CreateCleanProject(projectsRoot:projectsRoot,folderName:"Kando Import");
  var profiles=SettingsDocument.Array(doc.Settings,"appProfiles");
  if(profiles.Count>0)SettingsDocument.Array(profiles[0],"pieKeys").Clear();
  var summary=ImportIntoSettings(doc.Settings,menusJsonPath);
  if(summary.MenusImported==0&&profiles.Count>0&&SettingsDocument.Array(profiles[0],"pieKeys").Count==0) {
   return StarterProfiles.CreateCleanProject(projectsRoot:projectsRoot,folderName:"Kando Import");
  }
  doc.Save();
  return doc;
 }

 static int BuildMenuTree(JsonObject kNode,JsonArray pieMenus,int parentMenuIndex,ref int itemsAdded,ref int submenusAdded) {
  int myIndex=pieMenus.Count;
  var functions=new JsonArray {
   new JsonObject {
    ["label"]=parentMenuIndex>=0?"Назад":"Закрыть",
    ["function"]=parentMenuIndex>=0?"submenu":"none",
    ["params"]=parentMenuIndex>=0?new JsonObject{["pieMenuNumber"]=parentMenuIndex,["isBack"]=true}:new JsonObject(),
    ["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}
   }
  };
  var menuObj=new JsonObject {
   ["backgroundColor"]=new JsonArray(32,36,42,245),
   ["selectionColor"]=new JsonArray(119,121,238,255),
   ["fontColor"]=new JsonArray(237,240,244,255),
   ["radius"]=34,
   ["thickness"]=8,
   ["labelRadius"]=72,
   ["pieAngle"]=0,
   ["functions"]=functions
  };
  pieMenus.Add(menuObj);

  if(kNode["children"] is JsonArray children) {
   foreach(var childNode in children) {
    if(childNode is not JsonObject child)continue;
    string type=child["type"]?.ToString()??"empty";
    string label=child["name"]?.ToString()??"Действие";
    var data=child["data"] as JsonObject??new JsonObject();
    JsonObject sector;
    if(type=="submenu") {
     int subIdx=BuildMenuTree(child,pieMenus,myIndex,ref itemsAdded,ref submenusAdded);
     submenusAdded++;
     sector=MakeSector(label,"submenu",new JsonObject{["pieMenuNumber"]=subIdx,["isBack"]=false});
    } else if(type=="uri") {
     string uri=data["uri"]?.ToString()??"https://";
     sector=MakeSector(label,"openURL",new JsonObject{["url"]=uri});
    } else if(type=="file") {
     string path=data["path"]?.ToString()??"";
     bool isFolder=Directory.Exists(path);
     sector=MakeSector(label,isFolder?"openFolder":"openFile",new JsonObject{["filePath"]=path});
    } else if(type=="command") {
     string cmd=data["command"]?.ToString()??"";
     sector=MakeSector(label,"launchApplication",new JsonObject{["filePath"]=cmd});
    } else if(type=="hotkey") {
     string hk=ConvertShortcut(data["hotkey"]?.ToString());
     sector=MakeSector(label,"sendKey",new JsonObject{["keys"]=hk});
    } else if(type=="text") {
     string txt=data["text"]?.ToString()??"";
     sector=MakeSector(label,"textSnippet",new JsonObject{["template"]=txt});
    } else {
     sector=MakeSector(label,"none",new JsonObject());
    }
    if(child["angle"] is JsonValue ang&&ang.TryGetValue<double>(out double deg)) {
     sector["fixedAngle"]=deg;
    }
    functions.Add(sector);
    itemsAdded++;
   }
  }
  if(functions.Count==1) {
   functions.Add(MakeSector("Новое действие","none",new JsonObject()));
  }
  return myIndex;
 }

 static JsonObject MakeSector(string label,string func,JsonObject parameters)=>new() {
  ["label"]=label,
  ["function"]=func,
  ["params"]=parameters,
  ["hotkey"]="",
  ["enable"]=true,
  ["enabled"]=true,
  ["visible"]=true,
  ["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}
 };
}
