using System.IO;
using System.Text.Json.Nodes;
namespace Studio;

public static class MenuEditing {
 public static JsonObject CreateRoot(JsonObject settings,JsonObject profile,JsonObject template) {
  var used=SettingsDocument.Array(settings,"appProfiles").SelectMany(p=>SettingsDocument.Array(p,"pieKeys"))
   .SelectMany(k=>new[]{k["hotkey"]?.ToString(),k["studioGestures"]?["hotkey"]?.ToString()})
   .Where(value=>!string.IsNullOrWhiteSpace(value)).ToArray();
  string hotkey=Enumerable.Range(13,12).Select(number=>"^!+"+"F"+number)
   .FirstOrDefault(candidate=>used.All(value=>!ProfileRules.HotkeysOverlap(candidate,value)))
   ??throw new InvalidDataException("Нет свободного сочетания Ctrl+Alt+Shift+F13–F24. Освободите одно сочетание перед созданием меню.");
  var menu=(JsonObject)SettingsDocument.Array(template,"pieMenus")[0].DeepClone();
  menu.Remove("studioRings");menu.Remove("studioAppearance");
  menu["functions"]=new JsonArray(NewSector("Центр"),NewSector("Сектор 1"),NewSector("Сектор 2"),NewSector("Сектор 3"),NewSector("Сектор 4"));
  var names=SettingsDocument.Array(profile,"pieKeys").Select(k=>k["name"]?.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
  string name="Новое меню";
  for(int suffix=2;names.Contains(name);suffix++)name="Новое меню "+suffix;
  var key=new JsonObject{["name"]=name,["hotkey"]=hotkey,["enable"]=true,["labelDelay"]=0,["globalMenu"]=false,
   ["activationMode"]=new JsonObject{["submenuMode"]=4,["pieKeyAction"]="Exit Menu",["clickableFunctions"]=true,
    ["escapeRadius"]=new JsonObject{["enable"]=false,["radius"]=150},["openMenuInCenter"]=false,["decoupleMouse"]=false,["keyReleaseDelay"]=true},
   ["pieMenus"]=new JsonArray(menu)};
  SettingsDocument.Array(profile,"pieKeys").Add(key);
  return key;
 }
 public static JsonObject CreateKey(string name,string hotkey) {
  var menu=new JsonObject {
   ["backgroundColor"]=new JsonArray(32,36,42,245),["selectionColor"]=new JsonArray(119,121,238,255),["fontColor"]=new JsonArray(237,240,244,255),
   ["radius"]=34,["thickness"]=8,["labelRadius"]=72,["pieAngle"]=0,
   ["functions"]=new JsonArray(NewSector("Центр"),NewSector("Сектор 1"),NewSector("Сектор 2"),NewSector("Сектор 3"),NewSector("Сектор 4"))
  };
  return new JsonObject {
   ["name"]=string.IsNullOrWhiteSpace(name)?"Новое меню":name,
   ["hotkey"]=string.IsNullOrWhiteSpace(hotkey)?"^space":ProfileRules.NormalizeHotkey(hotkey),
   ["enable"]=true,["labelDelay"]=0,["globalMenu"]=false,
   ["activationMode"]=new JsonObject{["submenuMode"]=4,["triggerMode"]="oneshot",["selectionMode"]="click",["pieKeyAction"]="Exit Menu",["clickableFunctions"]=true,
    ["escapeRadius"]=new JsonObject{["enable"]=false,["radius"]=150},["openMenuInCenter"]=false,["decoupleMouse"]=false,["keyReleaseDelay"]=true},
   ["pieMenus"]=new JsonArray(menu)
  };
 }
 public static JsonObject NewSector(string label="Новый сектор")=>new(){["label"]=label,["function"]="none",["params"]=new JsonObject(),["hotkey"]="",["clickable"]=false,["returnMousePos"]=false,["icon"]=new JsonObject{["filePath"]="",["WBOnly"]=false}};
 public static void Move(JsonObject menu,int from,int to){var a=SettingsDocument.Array(menu,"functions");if(from<=0||to<=0||from>=a.Count||to>=a.Count)throw new InvalidDataException("Центр не перемещается. Выберите два внешних сектора.");if(from==to)return;var node=a[from];a.RemoveAt(from);a.Insert(to,node);}
 public static void Add(JsonObject menu)=>SettingsDocument.Array(menu,"functions").Add(NewSector());
 public static void EnsureBackLinks(JsonObject key){var menus=SettingsDocument.Array(key,"pieMenus");var parents=new Dictionary<int,int>();var queue=new Queue<int>();queue.Enqueue(0);var seen=new HashSet<int>{0};while(queue.Count>0){int parent=queue.Dequeue();foreach(var s in SettingsDocument.Array(menus[parent],"functions"))if(s["function"]?.ToString()=="submenu"&&s["params"]?["isBack"]?.GetValue<bool>()!=true){int child=s["params"]["pieMenuNumber"].GetValue<int>();if(child>0&&child<menus.Count&&seen.Add(child)){parents[child]=parent;queue.Enqueue(child);}}}for(int i=1;i<menus.Count;i++){int parent=parents.GetValueOrDefault(i,0);var sectors=SettingsDocument.Array(menus[i],"functions");if(sectors.Any(s=>s["function"]?.ToString()=="submenu"&&s["params"]?["isBack"]?.GetValue<bool>()==true))continue;var back=NewSector("Назад");back["function"]="submenu";back["params"]=new JsonObject{["pieMenuNumber"]=parent,["isBack"]=true};back["hotkey"]="Backspace";back["icon"]=new JsonObject{["filePath"]="SubmenuBack.png",["WBOnly"]=true};sectors.Add(back);}}
 public static void Duplicate(JsonObject menu,int index){var a=SettingsDocument.Array(menu,"functions");var copy=a[index].DeepClone();copy.AsObject().Remove("studioSectorId");a.Insert(index+1,copy);}
 public static void Remove(JsonObject menu,int index){var a=SettingsDocument.Array(menu,"functions");if(index<=0||index>=a.Count||a.Count<=2)throw new InvalidDataException("Нельзя удалить центр или последний внешний сектор.");a.RemoveAt(index);}
 public static int ApplyBatch(JsonObject menu,IReadOnlyCollection<int> indices,string iconPath=null,bool clearIcon=false,int? iconSize=null,bool resetIconSize=false,string cardColor=null,bool resetCardColor=false) {
  if(menu==null||indices==null||indices.Count==0)return 0;
  var functions=SettingsDocument.Array(menu,"functions");
  int changed=0;
  foreach(int idx in indices.Distinct()) {
   if(idx<=0||idx>=functions.Count)continue;
   var sector=functions[idx].AsObject();
   sector["icon"]??=new JsonObject{["filePath"]="",["WBOnly"]=false};
   var icon=sector["icon"].AsObject();
   if(clearIcon)icon["filePath"]="";
   else if(iconPath!=null)icon["filePath"]=iconPath;
   if(resetIconSize)icon.Remove("size");
   else if(iconSize is int sz)icon["size"]=Math.Clamp(sz,12,32);
   if(resetCardColor)sector.Remove("cardColor");
   else if(!string.IsNullOrWhiteSpace(cardColor)&&MenuAppearance.Color(cardColor.Trim()))sector["cardColor"]=cardColor.Trim().ToUpperInvariant();
   changed++;
  }
  return changed;
 }
 public static int Transfer(JsonObject sourceKey,JsonObject sourceMenu,int sourceIndex,JsonObject targetKey,JsonObject targetMenu,int? exchangeIndex,JsonArray chains=null) {
  var source=SettingsDocument.Array(sourceMenu,"functions");
  var target=SettingsDocument.Array(targetMenu,"functions");
  if(ReferenceEquals(source,target)||sourceIndex<=0||sourceIndex>=source.Count||
     exchangeIndex is int index&&(index<=0||index>=target.Count))
   throw new InvalidDataException("Выберите внешние секторы двух разных меню.");
  if(exchangeIndex==null&&source.Count<=2)throw new InvalidDataException("В исходном меню должен остаться внешний сектор.");
  var outgoing=source[sourceIndex].AsObject();
  var incoming=exchangeIndex is int other?target[other].AsObject():null;
  Check(outgoing,sourceKey,targetKey,targetMenu);
  if(incoming!=null)Check(incoming,targetKey,sourceKey,sourceMenu);
  int destination=exchangeIndex??target.Count;
  var moved=Copy(outgoing,targetMenu);bool differentKey=!ReferenceEquals(sourceKey,targetKey);
  var swapped=incoming==null?null:Copy(incoming,sourceMenu);
  if(differentKey) {
   var targetCopy=(JsonObject)targetKey.DeepClone();var sourceCopy=(JsonObject)sourceKey.DeepClone();
   GraftBranches(moved,sourceKey,targetCopy,SettingsDocument.Array(targetKey,"pieMenus").IndexOf(targetMenu),chains);
   if(swapped!=null)GraftBranches(swapped,targetKey,sourceCopy,SettingsDocument.Array(sourceKey,"pieMenus").IndexOf(sourceMenu),chains);
   AppendMenus(targetKey,targetCopy);AppendMenus(sourceKey,sourceCopy);
  }
  if(incoming!=null) {
   source[sourceIndex]=swapped;target[destination]=moved;
   if(!differentKey)Reparent(swapped,sourceKey,targetMenu,sourceMenu);
  } else{source.RemoveAt(sourceIndex);target.Add(moved);}
  if(!differentKey)Reparent(moved,targetKey,sourceMenu,targetMenu);
  Phase6Features.PruneGestures(sourceKey);
  if(differentKey)Phase6Features.PruneGestures(targetKey);
  return destination;
  static JsonObject Copy(JsonObject sector,JsonObject menu) {
   var copy=(JsonObject)sector.DeepClone();
   if(Phase6Features.Ring(copy)>=Phase6Features.Radii(menu).Length)copy["studioRing"]=0;
   return copy;
  }
  static void AppendMenus(JsonObject key,JsonObject prepared) {
   var menus=SettingsDocument.Array(key,"pieMenus");
   foreach(var branch in SettingsDocument.Array(prepared,"pieMenus").Skip(menus.Count))menus.Add(branch.DeepClone());
  }
  static void GraftBranches(JsonObject sector,JsonObject origin,JsonObject receiver,int parent,JsonArray chains) {
   sector.Remove("studioSectorId");
   var originMenus=SettingsDocument.Array(origin,"pieMenus");
   var variants=sector["studioDynamic"]?["variants"] as JsonArray??new JsonArray();
   var actions=new[]{sector}.Concat(variants.Select(v=>v["sector"].AsObject()));
   var targets=new Dictionary<int,int>();
   foreach(var action in actions.Where(a=>a["function"]?.ToString()=="submenu")) {
    int from=action["params"]["pieMenuNumber"].GetValue<int>();
    if(!targets.TryGetValue(from,out int target)) {
     var branch=Export(origin,originMenus[from].AsObject(),true);
     target=Import(receiver,branch.ToJsonString(),chains);
     AttachReturn(receiver,target,parent);
     targets[from]=target;
    }
    action["params"]["pieMenuNumber"]=target;
   }
  }
  static void Check(JsonObject sector,JsonObject from,JsonObject to,JsonObject receiver) {
   foreach(var action in Phase6Features.MenuActions(new JsonObject{["functions"]=new JsonArray(sector.DeepClone())})) {
    if(action["function"]?.ToString()!="submenu")continue;
    if(action["params"]?["isBack"]?.GetValue<bool>()==true)throw new InvalidDataException("Переход «Назад» принадлежит своему подменю.");
    if(!ReferenceEquals(from,to))continue;
    var menus=SettingsDocument.Array(to,"pieMenus");
    int receiverIndex=menus.IndexOf(receiver);
    int root=action["params"]["pieMenuNumber"].GetValue<int>();
    var seen=new HashSet<int>();
    if(Reaches(root))throw new InvalidDataException("Перенос создаст циклический переход.");
    bool Reaches(int index)=>index==receiverIndex||seen.Add(index)&&Phase6Features.MenuActions(menus[index])
     .Any(s=>s["function"]?.ToString()=="submenu"&&s["params"]?["isBack"]?.GetValue<bool>()!=true&&Reaches(s["params"]["pieMenuNumber"].GetValue<int>()));
   }
  }
  static void Reparent(JsonObject sector,JsonObject key,JsonObject oldMenu,JsonObject newMenu) {
   if(sector["function"]?.ToString()!="submenu")return;
   var menus=SettingsDocument.Array(key,"pieMenus");
   int child=sector["params"]["pieMenuNumber"].GetValue<int>(),old=menus.IndexOf(oldMenu);
   if(child==0||old<0||Phase6Features.MenuActions(oldMenu).Any(f=>f["function"]?.ToString()=="submenu"&&
     f["params"]?["isBack"]?.GetValue<bool>()!=true&&f["params"]["pieMenuNumber"].GetValue<int>()==child))return;
   foreach(var back in Phase6Features.MenuActions(menus[child]))
    if(back["function"]?.ToString()=="submenu"&&back["params"]?["isBack"]?.GetValue<bool>()==true&&back["params"]["pieMenuNumber"].GetValue<int>()==old)
     back["params"]["pieMenuNumber"]=menus.IndexOf(newMenu);
  }
 }
 public static void AttachReturn(JsonObject key,int menuIndex,int parent) {
  var menu=SettingsDocument.Array(key,"pieMenus")[menuIndex];
  foreach(var sector in Phase6Features.MenuActions(menu)) {
   if(sector["studioImportedReturn"]?.ToString()!="true")continue;
   sector.Remove("studioImportedReturn");
   sector["function"]="submenu";
   sector["params"]=new JsonObject{["pieMenuNumber"]=parent,["isBack"]=true};
   sector["hotkey"]="Backspace";
  }
 }
 public static int CreateSubmenu(JsonObject key,JsonObject parent,int sector){var menus=SettingsDocument.Array(key,"pieMenus");var parentIndex=menus.IndexOf(parent);if(parentIndex<0)throw new InvalidDataException("Меню не найдено.");var source=SettingsDocument.Array(parent,"functions")[sector].AsObject();var menu=(JsonObject)parent.DeepClone();var back=NewSector("Назад");back["function"]="submenu";back["params"]=new JsonObject{["pieMenuNumber"]=parentIndex,["isBack"]=true};back["hotkey"]="Backspace";back["icon"]=new JsonObject{["filePath"]="SubmenuBack.png",["WBOnly"]=true};menu["functions"]=new JsonArray(NewSector("Центр"),back,NewSector());var target=menus.Count;menus.Add(menu);source["function"]="submenu";source["params"]=new JsonObject{["pieMenuNumber"]=target,["isBack"]=false};return target;}
 public static void DeleteSubmenu(JsonObject key,JsonObject menu) {
  var menus=SettingsDocument.Array(key,"pieMenus");int removed=menus.IndexOf(menu);
  if(removed<=0)throw new InvalidDataException("Основное меню нельзя удалить как подменю.");
  // Delete only this menu: other submenus may be shared. Remove incoming links and remap surviving indices.
  menus.RemoveAt(removed);
  foreach(var sector in Phase6Features.Actions(key)) {
   if(sector["function"]?.ToString()!="submenu")continue;
   int target=sector["params"]["pieMenuNumber"].GetValue<int>();
   if(target==removed){sector["function"]="none";sector["params"]=new JsonObject();}
   else if(target>removed)sector["params"]["pieMenuNumber"]=target-1;
  }
  Phase6Features.PruneGestures(key);
 }
 public static JsonObject Export(JsonObject key,JsonObject root,bool portable=false){var all=SettingsDocument.Array(key,"pieMenus");var first=all.IndexOf(root);if(first<0)throw new InvalidDataException("Меню не найдено.");var order=new List<int>{first};for(int i=0;i<order.Count;i++)foreach(var f in Phase6Features.MenuActions(all[order[i]]))if(f["function"]?.ToString()=="submenu"&&(!portable||f["params"]?["isBack"]?.ToString()!="true")){int target=f["params"]["pieMenuNumber"].GetValue<int>();if(target<0||target>=all.Count)throw new InvalidDataException("Некорректный переход.");if(!order.Contains(target))order.Add(target);}var exported=new JsonArray();foreach(var index in order){var copy=all[index].DeepClone();foreach(var f in Phase6Features.MenuActions(copy))if(f["function"]?.ToString()=="submenu"){var target=order.IndexOf(f["params"]["pieMenuNumber"].GetValue<int>());if(target>=0)f["params"]["pieMenuNumber"]=target;else{f["function"]="none";f["params"]=new JsonObject();f["hotkey"]="";f["studioImportedReturn"]=true;}}exported.Add(copy);}if(!portable&&exported.SelectMany(m=>Phase6Features.MenuActions(m)).SelectMany(a=>AutomationModel.NestedActions(a)).Any(a=>a["function"]?.ToString()=="chain"))throw new InvalidDataException("Меню с цепочками переносится вместе с проектом studio.json. Отдельный пакет меню не содержит графов.");return new JsonObject{["format"]="AutoHotPie.Menu",["version"]=1,["rootMenu"]=0,["menus"]=exported};}
 public static int Import(JsonObject key,string text,JsonArray chains=null){var bundle=JsonNode.Parse(text)?.AsObject()??throw new InvalidDataException("Некорректный файл меню.");if(bundle["format"]?.ToString()!="AutoHotPie.Menu"||bundle["version"]?.GetValue<int>()!=1)throw new InvalidDataException("Неизвестный формат меню.");var menus=SettingsDocument.Array(bundle,"menus");int root=bundle["rootMenu"]?.GetValue<int>()??-1;if(menus.Count==0||menus.Count>256||root<0||root>=menus.Count)throw new InvalidDataException("Некорректное корневое меню или слишком большой пакет.");var validation=new JsonObject{["global"]=new JsonObject{["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=chains?.DeepClone()??new JsonArray()}},["appProfiles"]=new JsonArray(new JsonObject{["ahkHandles"]=new JsonArray("ahk_group regApps"),["pieKeys"]=new JsonArray(new JsonObject{["hotkey"]="^!F11",["pieMenus"]=menus.DeepClone()})})};SettingsDocument.Parse(validation.ToJsonString());var destination=SettingsDocument.Array(key,"pieMenus");int offset=destination.Count;var prepared=new List<JsonNode>();foreach(var menu in menus){var copy=menu.DeepClone();foreach(var f in Phase6Features.MenuActions(copy))if(f["function"]?.ToString()=="submenu")f["params"]["pieMenuNumber"]=offset+f["params"]["pieMenuNumber"].GetValue<int>();foreach(var sector in Phase6Features.MenuActions(copy))sector.Remove("studioSectorId");prepared.Add(copy);}foreach(var menu in prepared)destination.Add(menu);return offset+root;}
}
