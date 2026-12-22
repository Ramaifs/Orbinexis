using System.IO;
using System.Text.Json.Nodes;

namespace Studio;

public static class StarterProfiles {
 public const string StarterFolderName="Starter";
 public const string CleanFolderName="Main";

 public static string FindDefaultProjectPath(string projectsRoot=null) {
  string root=projectsRoot??WorkspaceDocument.DefaultProjectsRoot;
  string last=StudioPreferences.Load(StudioPreferences.DefaultPath).LastProjectPath;
  if(!string.IsNullOrWhiteSpace(last)&&File.Exists(last)) {
   string fullLast=Path.GetFullPath(last);
   string fullRoot=Path.GetFullPath(root)+Path.DirectorySeparatorChar;
   if(fullLast.StartsWith(fullRoot,StringComparison.OrdinalIgnoreCase))return fullLast;
  }
  if(!Directory.Exists(root))return null;
  foreach(string preferred in new[]{"UserProfile",StarterFolderName,CleanFolderName}) {
   string candidate=Path.Combine(root,preferred,"studio.json");
   if(File.Exists(candidate))return candidate;
  }
  try {
   return Directory.GetDirectories(root)
    .Where(d=>!string.Equals(Path.GetFileName(d),"ModuleTranslator",StringComparison.OrdinalIgnoreCase))
    .Select(d=>Path.Combine(d,"studio.json"))
    .Where(File.Exists)
    .OrderByDescending(File.GetLastWriteTimeUtc)
    .FirstOrDefault();
  } catch(Exception error)when(error is IOException or UnauthorizedAccessException) {
   return null;
  }
 }

 public static WorkspaceDocument CreateCleanProject(string projectsRoot=null,string folderName=CleanFolderName,string menuName="Главное меню",string hotkey="!q") {
  string root=projectsRoot??WorkspaceDocument.DefaultProjectsRoot;
  string dir=ResolveUniqueProjectFolder(root,folderName);
  Directory.CreateDirectory(dir);
  var settings=BuildCleanSettings(menuName,hotkey);
  var envelope=new JsonObject{["schemaVersion"]=1,["settings"]=settings};
  string studioPath=Path.Combine(dir,"studio.json");
  WorkspaceDocument.WriteAtomic(Path.Combine(dir,"original.json"),(JsonObject)settings.DeepClone());
  WorkspaceDocument.WriteAtomic(studioPath,envelope);
  return WorkspaceDocument.Open(studioPath);
 }

 public static WorkspaceDocument CreateStandardStarterProject(string projectsRoot=null,string folderName=StarterFolderName,string primaryHotkey="^space") {
  string root=projectsRoot??WorkspaceDocument.DefaultProjectsRoot;
  string dir=ResolveUniqueProjectFolder(root,folderName);
  Directory.CreateDirectory(dir);
  var settings=BuildStandardStarterSettings(primaryHotkey);
  var envelope=new JsonObject{["schemaVersion"]=1,["settings"]=settings};
  string studioPath=Path.Combine(dir,"studio.json");
  WorkspaceDocument.WriteAtomic(Path.Combine(dir,"original.json"),(JsonObject)settings.DeepClone());
  WorkspaceDocument.WriteAtomic(studioPath,envelope);
  return WorkspaceDocument.Open(studioPath);
 }

 static string ResolveUniqueProjectFolder(string root,string preferredName) {
  string baseName=string.IsNullOrWhiteSpace(preferredName)?CleanFolderName:preferredName.Trim();
  string dir=Path.Combine(root,baseName);
  if(!File.Exists(Path.Combine(dir,"studio.json")))return dir;
  for(int i=2;i<100;i++) {
   string next=Path.Combine(root,$"{baseName}-{i}");
   if(!File.Exists(Path.Combine(next,"studio.json")))return next;
  }
  return Path.Combine(root,Guid.NewGuid().ToString("N"));
 }

 static JsonObject BaseGlobal()=>new() {
  ["pieTips"]=false,
  ["enableEscapeKeyMenuCancel"]=true,
  ["modernAppearance"]=new JsonObject {
   ["enabled"]=true,
   ["highlight"]=true,
   ["palette"]="orbinexis",
   ["widgetStyle"]="rounded"
  },
  ["startup"]=new JsonObject {
   ["runOnStartup"]=false,
   ["runAHKPieMenus"]=false,
   ["runOnAppQuit"]=false,
   ["alwaysRunOnAppQuit"]=false
  },
  ["globalAppearance"]=new JsonObject {
   ["font"]="Arial",
   ["fontSize"]=14,
   ["fontColors"]=new JsonObject {
    ["white"]=new JsonArray(255,255,255),
    ["grey"]=new JsonArray(180,180,180),
    ["black"]=new JsonArray(35,35,35)
   },
   ["minimumLabelWidth"]=0,
   ["pieIconFolder"]="%A_ScriptDir%\\icons",
   ["iconSize"]=24,
   ["safetyStrokeColor"]=new JsonArray(123,123,123,255),
   ["labelStrokeThickness"]=1
  }
 };

 static JsonObject BaseMenuShell(JsonArray functions)=>new() {
  ["backgroundColor"]=new JsonArray(35,35,35,255),
  ["selectionColor"]=new JsonArray(119,121,238,255),
  ["fontColor"]=new JsonArray(255,255,255,255),
  ["radius"]=22,
  ["thickness"]=10,
  ["labelRadius"]=86,
  ["labelRoundness"]=10,
  ["pieAngle"]=0,
  ["functions"]=functions
 };

 static JsonObject BaseActivation()=>new() {
  ["submenuMode"]=4,
  ["pieKeyAction"]="Exit Menu",
  ["clickableFunctions"]=true,
  ["escapeRadius"]=new JsonObject{["enable"]=false,["radius"]=150},
  ["openMenuInCenter"]=false,
  ["decoupleMouse"]=false,
  ["keyReleaseDelay"]=true
 };

 static JsonObject KeySector(string label,string keys,string iconPath="",string sectorKey="") {
  var sector=MenuEditing.NewSector(label);
  sector["function"]="sendKey";
  sector["params"]=new JsonObject {
   ["keys"]=new JsonArray(JsonValue.Create(keys)),
   ["keyDelay"]=20,
   ["delayKeyRelease"]=false
  };
  sector["hotkey"]=sectorKey??"";
  sector["icon"]=new JsonObject{["filePath"]=iconPath??"",["WBOnly"]=false};
  return sector;
 }

 public static JsonObject BuildCleanSettings(string menuName="Главное меню",string hotkey="!q") {
  string safeHotkey=string.IsNullOrWhiteSpace(hotkey)?"!q":hotkey.Trim();
  var menu=BaseMenuShell(new JsonArray(
   MenuEditing.NewSector("Центр"),
   MenuEditing.NewSector("Сектор 1"),
   MenuEditing.NewSector("Сектор 2"),
   MenuEditing.NewSector("Сектор 3"),
   MenuEditing.NewSector("Сектор 4")));
  var pieKey=new JsonObject {
   ["name"]=string.IsNullOrWhiteSpace(menuName)?"Главное меню":menuName.Trim(),
   ["hotkey"]=safeHotkey,
   ["enable"]=true,
   ["labelDelay"]=0,
   ["globalMenu"]=false,
   ["activationMode"]=BaseActivation(),
   ["pieMenus"]=new JsonArray(menu)
  };
  var profile=new JsonObject {
   ["name"]="Основной профиль",
   ["ahkHandles"]=new JsonArray("ahk_group regApps"),
   ["enable"]=true,
   ["pieEnableKey"]=new JsonObject {
    ["useEnableKey"]=false,
    ["enableKey"]="capslock",
    ["toggle"]=false,
    ["sendOriginalFunc"]=false
   },
   ["pieKeys"]=new JsonArray(pieKey)
  };
  var root=new JsonObject {
   ["global"]=BaseGlobal(),
   ["appProfiles"]=new JsonArray(profile)
  };
  SettingsDocument.Parse(root.ToJsonString());
  return root;
 }

 public static JsonObject BuildStandardStarterSettings(string primaryHotkey="^space") {
  string mainKey=string.IsNullOrWhiteSpace(primaryHotkey)?"^space":primaryHotkey.Trim();
  string secondKey=ProfileRules.HotkeysOverlap(mainKey,"^!m")?"^!F1":"^!m";

  var toolsSub=MenuEditing.NewSector("Инструменты");
  toolsSub["function"]="submenu";
  toolsSub["params"]=new JsonObject{["pieMenuNumber"]=1,["isBack"]=false};
  toolsSub["icon"]=new JsonObject{["filePath"]="Orbinexis/Приложения/Приложения.png",["WBOnly"]=false};

  var backSector=MenuEditing.NewSector("Назад");
  backSector["function"]="submenu";
  backSector["params"]=new JsonObject{["pieMenuNumber"]=0,["isBack"]=true};
  backSector["hotkey"]="Backspace";
  backSector["icon"]=new JsonObject{["filePath"]="Orbinexis/Система/История.png",["WBOnly"]=false};

  var quickRoot=BaseMenuShell(new JsonArray(
   MenuEditing.NewSector("Центр"),
   KeySector("Копировать","^c","Orbinexis/Файлы и текст/Копирование.png","c"),
   KeySector("Вставить","^v","Orbinexis/Файлы и текст/Текст.png","v"),
   KeySector("Отменить","^z","Orbinexis/Система/История.png","z"),
   KeySector("Поиск","^f","Orbinexis/Управление/Поиск.png","f"),
   KeySector("Снимок области","#+s","Orbinexis/Приложения/Снимок.png","s"),
   toolsSub));

  var quickTools=BaseMenuShell(new JsonArray(
   MenuEditing.NewSector("Инструменты"),
   backSector,
   KeySector("Выделить всё","^a","Orbinexis/Файлы и текст/Слои.png","a"),
   KeySector("Проводник","#e","Orbinexis/Файлы и текст/Папка.png","e"),
   KeySector("Диспетчер задач","^+{Esc}","Orbinexis/Система/Нагрузка.png","t")));

  var quickPieKey=new JsonObject {
   ["name"]="Быстрые действия",
   ["hotkey"]=mainKey,
   ["enable"]=true,
   ["labelDelay"]=0,
   ["globalMenu"]=false,
   ["activationMode"]=BaseActivation(),
   ["pieMenus"]=new JsonArray(quickRoot,quickTools)
  };

  var mediaMenu=BaseMenuShell(new JsonArray(
   MenuEditing.NewSector("Центр"),
   KeySector("Назад","!{Left}","Orbinexis/Система/История.png","1"),
   KeySector("Вперёд","!{Right}","Orbinexis/Управление/Курсор.png","2"),
   KeySector("Пауза / Пуск","{Media_Play_Pause}","Orbinexis/Мультимедиа/Пауза.png","Space"),
   KeySector("Громче","{Volume_Up}","Orbinexis/Мультимедиа/Громкость.png","w"),
   KeySector("Тише","{Volume_Down}","Orbinexis/Мультимедиа/Музыка.png","s"),
   KeySector("Закрыть вкладку","^w","Orbinexis/Система/Фокус.png","q")));

  var mediaPieKey=new JsonObject {
   ["name"]="Навигация и медиа",
   ["hotkey"]=secondKey,
   ["enable"]=true,
   ["labelDelay"]=0,
   ["globalMenu"]=false,
   ["activationMode"]=BaseActivation(),
   ["pieMenus"]=new JsonArray(mediaMenu)
  };

  var profile=new JsonObject {
   ["name"]="Основной профиль",
   ["ahkHandles"]=new JsonArray("ahk_group regApps"),
   ["enable"]=true,
   ["pieEnableKey"]=new JsonObject {
    ["useEnableKey"]=false,
    ["enableKey"]="capslock",
    ["toggle"]=false,
    ["sendOriginalFunc"]=false
   },
   ["pieKeys"]=new JsonArray(quickPieKey,mediaPieKey)
  };

  var root=new JsonObject {
   ["global"]=BaseGlobal(),
   ["appProfiles"]=new JsonArray(profile)
  };
  SettingsDocument.Parse(root.ToJsonString());
  return root;
 }
}
