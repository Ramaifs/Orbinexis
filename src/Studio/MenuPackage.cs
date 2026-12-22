using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Studio;

public static class MenuPackage {
 const int MaxPackageBytes=32*1024*1024;
 static IEnumerable<JsonObject> Actions(JsonArray menus)=>menus.SelectMany(Phase6Features.MenuActions);

 public static JsonArray ReferencedChains(IEnumerable<JsonObject> actions,JsonArray chains) {
  var byId=chains.ToDictionary(c=>c["id"].ToString());
  var visited=new HashSet<string>();
  var result=new JsonArray();
  Visit(actions);
  return result;
  void Visit(IEnumerable<JsonObject> roots) {
   foreach(var action in roots.SelectMany(a=>AutomationModel.NestedActions(a))) {
    if(action["function"]?.ToString()!="chain")continue;
    string id=action["params"]["chainId"].ToString();
    if(!visited.Add(id))continue;
    if(!byId.TryGetValue(id,out var chain))throw new InvalidDataException("Не найдена зависимая цепочка.");
    result.Add(chain.DeepClone());
    Visit(ChainActions(chain));
   }
  }
 }
 static IEnumerable<JsonObject> ChainActions(JsonNode chain)=>SettingsDocument.Array(chain,"nodes")
  .Where(n=>n["type"]?.ToString()=="Action")
  .Select(n=>new JsonObject{["function"]=n["action"]?.DeepClone(),["params"]=n["params"]?.DeepClone()});

 public static JsonObject ExportMenu(JsonObject settings,JsonObject key,JsonObject menu,string directory,string assetsRoot) {
  var package=MenuEditing.Export(key,menu,true);
  package["version"]=2;
  Seal(package,Actions(SettingsDocument.Array(package,"menus")),settings,directory,assetsRoot);
  return package;
 }
 public static JsonObject ExportProfile(JsonObject settings,int index,string directory,string assetsRoot) {
  var profiles=SettingsDocument.Array(settings,"appProfiles");
  var profile=profiles[index].DeepClone().AsObject();
  profile["pieKeys"]=ProfileRules.EffectiveKeys(profiles,index);
  profile["studioProfile"]?.AsObject().Remove("parentId");
  var package=new JsonObject{["format"]="AutoHotPie.Profile",["version"]=2,["profile"]=profile};
  Seal(package,SettingsDocument.Array(profile,"pieKeys").SelectMany(key=>Phase6Features.Actions(key.AsObject())),settings,directory,assetsRoot);
  return package;
 }
 static void Seal(JsonObject package,IEnumerable<JsonObject> source,JsonObject settings,string directory,string assetsRoot) {
  var actions=source.ToList();
  package["chains"]=ReferencedChains(actions,AutomationModel.Chains(settings));
  var icons=new JsonObject();int bytes=0;
  foreach(var action in actions) {
   if(action["icon"] is not JsonObject icon)continue;
   string path=IconFiles.Resolve(directory,assetsRoot,icon["filePath"]?.ToString());
   if(path==null||!IconFiles.Png(path)){icon["filePath"]="";continue;}
   byte[] content=File.ReadAllBytes(path);
   string file=IconName(content);
   if(!icons.ContainsKey(file)){
    bytes+=content.Length;if(bytes>MaxPackageBytes/2)throw new InvalidDataException("Слишком большой набор иконок.");
    icons[file]=Convert.ToBase64String(content);
   }
   icon["filePath"]=file;
  }
  package["icons"]=icons;
 }
 static string IconName(byte[] content)=>"shared/"+Convert.ToHexString(SHA256.HashData(content))+".png";

 public static int ImportMenu(JsonObject settings,JsonObject key,string path,string directory,int parent=0) {
  var package=Read(path);
  if(package["version"]?.ToString()=="1")return MenuEditing.Import(key,package.ToJsonString());
  if(package["format"]?.ToString()!="AutoHotPie.Menu")throw new InvalidDataException("Выберите пакет меню.");
  var payload=SettingsDocument.Array(package,"menus");
  var chains=PrepareChains(settings,package,Actions(payload));
  var copy=(JsonObject)key.DeepClone();
  package["version"]=1;
  int index=MenuEditing.Import(copy,package.ToJsonString(),chains);
  MenuEditing.AttachReturn(copy,index,parent);
  SaveIcons(package,directory);
  InstallChains(settings,chains);
  key["pieMenus"]=copy["pieMenus"]?.DeepClone();
  return index;
 }
 public static void ImportProfile(JsonObject settings,string path,string directory) {
  var package=Read(path);
  if(package["version"]?.ToString()!="2"||package["format"]?.ToString()!="AutoHotPie.Profile"||package["profile"] is not JsonObject profile)
   throw new InvalidDataException("Выберите пакет профиля.");
  var chains=PrepareChains(settings,package,SettingsDocument.Array(profile,"pieKeys").SelectMany(key=>Phase6Features.Actions(key.AsObject())));
  profile["studioProfile"]??=new JsonObject();
  profile["studioProfile"]["id"]=Guid.NewGuid().ToString("N");profile["studioProfile"].AsObject().Remove("parentId");
  var candidate=(JsonObject)settings.DeepClone();
  SettingsDocument.Array(candidate,"appProfiles").Add(profile.DeepClone());
  InstallChains(candidate,chains);
  SettingsDocument.Parse(candidate.ToJsonString());
  SaveIcons(package,directory);
  InstallChains(settings,chains);
  SettingsDocument.Array(settings,"appProfiles").Add(profile.DeepClone());
 }
 static JsonObject Read(string path) {
  if(new FileInfo(path).Length>MaxPackageBytes)throw new InvalidDataException("Пакет превышает 32 МиБ.");
  var package=JsonNode.Parse(File.ReadAllText(path)) as JsonObject??throw new InvalidDataException("Некорректный пакет.");
  if(package["version"]?.ToString() is not ("1" or "2"))throw new InvalidDataException("Неизвестная версия пакета.");
  return package;
 }
 static JsonArray PrepareChains(JsonObject settings,JsonObject package,IEnumerable<JsonObject> roots) {
  var imported=SettingsDocument.Array(package,"chains");
  var ids=imported.ToDictionary(c=>c["id"].ToString(),_=>Guid.NewGuid().ToString("N"));
  void Remap(JsonObject action) {
   if(action["function"]?.ToString()!="chain")return;
   if(!ids.TryGetValue(action["params"]?["chainId"]?.ToString()??"",out var id))
    throw new InvalidDataException("Не найдена цепочка из пакета.");
   action["params"]["chainId"]=id;
  }
  foreach(var action in roots.SelectMany(x=>AutomationModel.NestedActions(x)))Remap(action);
  var result=(JsonArray)AutomationModel.Chains(settings).DeepClone();
  foreach(var chain in imported) {
   chain["id"]=ids[chain["id"].ToString()];
   foreach(var step in SettingsDocument.Array(chain,"nodes").Where(n=>n["type"]?.ToString()=="Action")) {
    var action=new JsonObject{["function"]=step["action"]?.DeepClone(),["params"]=step["params"]?.DeepClone()};
    foreach(var item in AutomationModel.NestedActions(action))Remap(item);
    step["params"]=action["params"]?.DeepClone();
   }
   result.Add(chain.DeepClone());
  }
  return result;
 }
 static void InstallChains(JsonObject settings,JsonArray chains) {
  if(chains.Count==0&&settings["global"]["studioAutomation"]==null)return;
  settings["global"]["studioAutomation"]??=new JsonObject{["version"]=1};
  settings["global"]["studioAutomation"]["chains"]=chains.DeepClone();
 }
 static void SaveIcons(JsonObject package,string directory) {
  var contents=new Dictionary<string,byte[]>();
  foreach(var icon in package["icons"] as JsonObject??new JsonObject()) {
   byte[] data=Convert.FromBase64String(icon.Value?.ToString()??"");
   if(data.Length>8*1024*1024||icon.Key!=IconName(data)||!IconFiles.PngHeader(data))
    throw new InvalidDataException("Повреждённая иконка пакета.");
   contents.Add(icon.Key,data);
  }
  foreach(var icon in contents) {
   string path=Path.Combine(directory,"resources","icons",icon.Key);
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   if(File.Exists(path)) {
    if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(icon.Value))throw new IOException("Ресурс с таким именем уже существует.");
    continue;
   }
   using var stream=new FileStream(path,FileMode.CreateNew);
   stream.Write(icon.Value);
  }
 }
}
