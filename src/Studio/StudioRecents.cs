using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Studio;

public sealed partial class StudioWindow {
 const int RecentLimit=8;
 bool loadingProject,menuVisited;

 string RecentPath=>Path.Combine(Path.GetDirectoryName(StudioPreferences.DefaultPath),"Recent",
  Hash(document.FilePath.ToUpperInvariant())+".json");

 static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

 static string RecentId(StudioPage page,JsonNode node) {
  string id=page switch {
   StudioPage.Chains=>node["id"]?.ToString(),
   StudioPage.Profiles=>node["studioProfile"]?["id"]?.ToString(),
   _=>null
  };
  if(!string.IsNullOrWhiteSpace(id))return page+":id:"+Hash(id);

  // Legacy objects lack an ID. Match their contents and scope exactly, and skip ambiguous matches.
  JsonNode key=page==StudioPage.Menus?node.Parent?.Parent:null;
  JsonNode owner=key?.Parent?.Parent;
  string scope=key==null?"":string.Join('\n',owner?["studioProfile"]?["id"]?.ToString()??owner?["name"]?.ToString(),
   owner?["ahkHandles"]?.ToJsonString(),key["hotkey"]?.ToString(),key["name"]?.ToString());
  return page+":legacy:"+Hash(scope+"\n"+node.ToJsonString());
 }

 static IEnumerable<string> ReadRecentIds(string path) {
  try {
   if(File.Exists(path)&&new FileInfo(path).Length<=4096&&JsonNode.Parse(File.ReadAllText(path)) is JsonArray values)
    return values.OfType<JsonValue>().Select(value=>value.TryGetValue<string>(out string id)?id:null)
     .Where(id=>id is { Length: >0 and <=100 }).Distinct(StringComparer.Ordinal).Take(RecentLimit).ToArray();
  } catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException) {
   System.Diagnostics.Debug.WriteLine(error.Message);
  }
  return Array.Empty<string>();
 }

 void RememberRecent(StudioPage page,JsonNode node) {
  if(node is not JsonObject||document==null)return;
  string path=RecentPath,id=RecentId(page,node);
  var recent=ReadRecentIds(path).ToArray();
  if(recent.FirstOrDefault()==id)return;
  try {
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   WorkspaceDocument.WriteAtomic(path,new JsonArray(recent.Prepend(id).Distinct(StringComparer.Ordinal)
    .Take(RecentLimit).Select(value=>(JsonNode)JsonValue.Create(value)).ToArray()));
  } catch(Exception error)when(error is IOException or UnauthorizedAccessException) {
   System.Diagnostics.Debug.WriteLine(error.Message);
  }
 }

 void RememberSelectedMenu() {
  if(!loadingProject&&currentPage==StudioPage.Menus&&menus.Current is MenuChoice menu) {
   menuVisited=true;
   RememberRecent(StudioPage.Menus,menu.Menu);
  }
 }

 IEnumerable<RecentDestination> RecentDestinations() {
  foreach(var menu in ProjectMenus()) {
   int index=SettingsDocument.Array(menu.Key,"pieMenus").IndexOf(menu.Menu);
   yield return new(RecentId(StudioPage.Menus,menu.Menu),StudioPage.Menus,index==0?menu.Key["name"]?.ToString()??menu.Name:menu.Name,"Меню",()=>{
    ShowPage(StudioPage.Menus);menus.Open(menu.Key,index);RememberSelectedMenu();
   },$"Радиальное меню · {Math.Max(0,SettingsDocument.Array(menu.Menu,"functions").Count-1)} сект. · {HotkeyText.Display(menu.Key["hotkey"]?.ToString())}");
  }
  foreach(var (profile,index) in SettingsDocument.Array(document.Settings,"appProfiles").Select((value,index)=>(value,index)))
   yield return new(RecentId(StudioPage.Profiles,profile),StudioPage.Profiles,profile["name"]?.ToString()??"Профиль","Профиль",()=>ShowPage(StudioPage.Profiles,index),"Профиль · "+string.Join(", ",SettingsDocument.Array(profile,"ahkHandles").Select(h=>h.ToString().Replace("ahk_exe ","").Replace("ahk_group regApps","Для всех приложений"))));
  foreach(var chain in AutomationModel.Chains(document.Settings).OfType<JsonObject>()) {
   string id=chain["id"]?.ToString();
   if(!string.IsNullOrWhiteSpace(id))
    yield return new(RecentId(StudioPage.Chains,chain),StudioPage.Chains,chain["name"]?.ToString()??"Цепочка","Цепочка",()=>ShowPage(StudioPage.Chains,chainId:id),ChainDetails(chain));
  }
  foreach(var (template,index) in Templates(document.Settings).Select((value,index)=>(value,index)))
   if(template is JsonObject)
    yield return new(RecentId(StudioPage.Templates,template),StudioPage.Templates,template["name"]?.ToString()??"Шаблон","Шаблон",()=>ShowPage(StudioPage.Templates,index),"Шаблон текста"+(template["category"] is JsonNode c?" · "+c:""));
 }

 IEnumerable<RecentDestination> RecentObjects() {
  if(document==null)yield break;
  var ids=ReadRecentIds(RecentPath).ToArray();
  if(ids.Length==0)yield break;
  var objects=RecentDestinations().Where(item=>ids.Contains(item.Id)).ToLookup(item=>item.Id);
  foreach(string id in ids) {
   var matches=objects[id];
   if(matches.Count()==1)yield return matches.Single();
  }
 }

 static string ChainDetails(JsonObject chain) {
  var nodes=SettingsDocument.Array(chain,"nodes");int delay=nodes.Where(n=>n?["type"]?.ToString()=="Delay").Sum(n=>n["delayMs"]?.GetValue<int>()??0);
  return $"Цепочка действий · {nodes.Count} шаг."+(delay>0?$" · Пауза {delay} мс":"");
 }
 sealed record RecentDestination(string Id,StudioPage Page,string Name,string Kind,Action Open,string Detail=null);
}
