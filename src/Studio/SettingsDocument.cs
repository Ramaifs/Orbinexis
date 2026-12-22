using System.IO;
using System.Text.Json.Nodes;
namespace Studio;

public static class SettingsDocument {
 public static JsonArray Array(JsonNode node,string name) => node?[name] as JsonArray ?? throw new InvalidDataException("Отсутствует массив: "+name);
 public static JsonObject Parse(string text) {
  var root=JsonNode.Parse(text) as JsonObject ?? throw new InvalidDataException("Ожидался объект JSON");
  if(root.ContainsKey("schemaVersion")) {
   if(root["schemaVersion"]?.GetValue<int>()!=1)throw new InvalidDataException("Версия документа не поддерживается");
   root=root["settings"] as JsonObject ?? throw new InvalidDataException("Отсутствуют настройки");
  }
  if(root["global"] is not JsonObject)throw new InvalidDataException("Отсутствует global");
  if(Array(root,"appProfiles").Count==0)throw new InvalidDataException("Нет профилей.");
  foreach(var p in Array(root,"appProfiles")) {
   if(p is not JsonObject || Array(p,"ahkHandles").Count==0 || Array(p,"ahkHandles").Any(h=>h is not JsonValue v||!v.TryGetValue<string>(out var handle)||string.IsNullOrWhiteSpace(handle)))throw new InvalidDataException("Некорректный контекст профиля.");
   foreach(var k in Array(p,"pieKeys")) {
    if(k is not JsonObject || k["hotkey"] is not JsonValue hotkey || !hotkey.TryGetValue<string>(out var key)||string.IsNullOrWhiteSpace(key))throw new InvalidDataException("Не указана горячая клавиша меню.");
    var menus=Array(k,"pieMenus");if(menus.Count==0)throw new InvalidDataException("Нет меню.");
    foreach(var m in menus) {
     var functions=Array(m,"functions");if(functions.Count==0)throw new InvalidDataException("Отсутствует центральный сектор.");
     foreach(var f in functions) {
      if(f is not JsonObject || f["label"] is not JsonValue v || !v.TryGetValue<string>(out _))throw new InvalidDataException("Некорректная подпись сектора");
      if(f["function"] is not JsonValue function || !function.TryGetValue<string>(out var name)||f["params"] is not JsonObject)throw new InvalidDataException("Некорректное действие сектора.");
      if(name=="submenu"&&(f["params"]["pieMenuNumber"] is not JsonValue number||!number.TryGetValue<int>(out var index)||index<0||index>=menus.Count))throw new InvalidDataException("Подменю ссылается на отсутствующее меню.");
      ActionParameters.Validate(name,f["params"].AsObject());
     }
    }
    Phase6Features.Validate(k.AsObject());
   }
  }
  ActionParameters.ValidatePlayer(root["global"]?["studioPlayer"]?["filePath"]?.ToString());
  MenuAppearance.NormalizeLegacy(root);
  MenuAppearance.Validate(root);
  ProfileRules.Validate(root);Phase6Features.ValidateGestureConflicts(root);AutomationModel.Validate(root);return root;
 }
 public static JsonObject Export(JsonObject settings,bool enableBuiltinActions=false,bool profileEngine=false,IReadOnlyDictionary<string,string> scriptApprovals=null) {
  var copy=profileEngine?ProfileRules.Materialize(settings):(JsonObject)settings.DeepClone();
  copy["global"].AsObject().Remove("studioBridge"); // Launch metadata is owned by Studio, never imported from a profile.
  foreach(var p in Array(copy,"appProfiles")) {
   // Runtime supports function-based contexts as well as action functions.
   if(Array(p,"ahkHandles").Any(h=>h?.ToString().EndsWith("Func",StringComparison.OrdinalIgnoreCase)==true))p["enable"]=false;
   foreach(JsonObject k in Array(p,"pieKeys"))foreach(var f in Phase6Features.Actions(k))AutomationModel.SanitizeAction(f,enableBuiltinActions,scriptApprovals);
  }
  AutomationModel.PrepareExport(copy,enableBuiltinActions,scriptApprovals);
  MenuAppearance.NormalizeLegacy(copy);
  MenuAppearance.Apply(copy);
  if(copy["global"]?["functionConfig"] is JsonObject config)config["custom"]=new JsonArray();
  // Never allow imported font/icon paths to load external resources in the test.
  if(copy["global"]?["globalAppearance"] is JsonObject appearance) {appearance["pieIconFolder"]="%A_ScriptDir%\\icons";appearance["font"]="Arial";}
  return copy;
 }
}
