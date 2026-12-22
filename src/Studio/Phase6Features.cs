using System.IO;
using System.Text.Json.Nodes;
namespace Studio;

public sealed record SectorContext(string Exe="",string WindowClass="",string Title="",bool ClipboardText=false,Func<string,bool> AppRunning=null,Func<string,bool> FileExists=null);
public static class Phase6Features {
 public static readonly string[] ConditionKinds={"exe","class","title","clipboardText","appRunning","fileExists"};
 public static readonly string[] Directions={"U","UR","R","DR","D","DL","L","UL"};
 public static bool RingsEnabled(JsonNode menu)=>menu["studioRings"]?["enabled"]?.GetValue<bool>()==true;
 public static double Number(JsonNode value)=>double.Parse(value.ToJsonString(),System.Globalization.CultureInfo.InvariantCulture);
 public static double[] Radii(JsonNode menu)=>(menu["studioRings"]?["radii"] as JsonArray??new JsonArray(160.0)).Select(Number).ToArray();
 public static int Ring(JsonNode sector)=>sector["studioRing"]?.GetValue<int>()??0;
 public static IEnumerable<JsonObject> Actions(JsonObject key) {
  foreach(var menu in SettingsDocument.Array(key,"pieMenus"))foreach(var sector in MenuActions(menu))yield return sector;
 }
 public static IEnumerable<JsonObject> MenuActions(JsonNode menu) {
  foreach(JsonObject sector in SettingsDocument.Array(menu,"functions")) {
   yield return sector;
   if(sector["studioDynamic"]?["variants"] is JsonArray variants)foreach(var variant in variants)yield return variant["sector"].AsObject();
  }
 }
 public static void Validate(JsonObject key) {
  int menus=SettingsDocument.Array(key,"pieMenus").Count;
  foreach(var menu in SettingsDocument.Array(key,"pieMenus")) {
   var radii=Radii(menu);if(radii.Length is <1 or >4||radii.Any(r=>!double.IsFinite(r)||r<80||r>800)||radii.Zip(radii.Skip(1)).Any(pair=>pair.Second-pair.First<80))throw new InvalidDataException("Кольца: 1–4 радиуса от 80 до 800 с промежутком от 80.");
   string transition=menu["studioRings"]?["transition"]?.ToString()??"nearest";if(transition is not ("nearest" or "gap"))throw new InvalidDataException("Неизвестный переход между кольцами.");
   if(RingsEnabled(menu)&&radii[0]<=(menu["radius"]?.GetValue<double>()??30)+20)throw new InvalidDataException("Первое кольцо должно быть дальше центра минимум на 20 DIP.");
   if(RingsEnabled(menu)&&(key["activationMode"]?["submenuMode"]?.GetValue<int>()??1) is <1 or >4)throw new InvalidDataException("Для нескольких колец выберите один из четырёх способов выбора в Studio.");
   int index=0;
   foreach(JsonObject sector in SettingsDocument.Array(menu,"functions")) {
    int ring=Ring(sector);if(ring<0||ring>3||RingsEnabled(menu)&&ring>=radii.Length)throw new InvalidDataException("Сектор ссылается на отсутствующее кольцо.");
    if(index++==0&&ring!=0)throw new InvalidDataException("Центр не относится к внешнему кольцу.");
    if(sector["studioDynamic"] is JsonObject dynamic) {
     if(dynamic["variants"] is not JsonArray variants||variants.Count>32)throw new InvalidDataException("Динамический сектор: до 32 вариантов.");
     foreach(var variant in variants) {
      ConditionRules.Validate(variant["when"]);
      string kind=variant["when"]?["kind"]?.ToString();string value=variant["when"]?["value"]?.ToString()??"";
      ValidateAction(variant["sector"]?.AsObject()??throw new InvalidDataException("Нет действия варианта."),menus);
      if(variant["sector"]["studioDynamic"]!=null)throw new InvalidDataException("Вложенные динамические варианты не поддерживаются.");
     }
    }
   }
  }
  if(key["studioGestures"] is JsonObject gestures) {
   if(gestures["minDistance"]?.GetValue<int>() is not (>=8 and <=200)||gestures["tolerance"]==null||Number(gestures["tolerance"]) is not (>=5 and <=22.5))throw new InvalidDataException("Жесты: шаг 8–200 px, допуск 5–22.5 градусов.");
   if(gestures["items"] is not JsonArray items||items.Count>64)throw new InvalidDataException("Допускается до 64 жестов.");
   var paths=new HashSet<string>();
   foreach(var item in items) {
    string path=item["directions"]?.ToString()??"";var parts=path.Split(',');
    if(parts.Length is <1 or >32||parts.Any(d=>!Directions.Contains(d))||parts.Zip(parts.Skip(1)).Any(p=>p.First==p.Second)||!paths.Add(path))throw new InvalidDataException("Жест: уникальная последовательность U, UR, R, DR, D, DL, L, UL без повторения соседних направлений.");
    string id=item["targetId"]?.ToString();if(string.IsNullOrEmpty(id)||BaseSectors(key).Count(s=>s["studioSectorId"]?.ToString()==id)!=1)throw new InvalidDataException("Жест ссылается на отсутствующий или неоднозначный сектор.");
    if(BaseSectors(key).First(s=>s["studioSectorId"]?.ToString()==id)["function"]?.ToString()=="submenu")throw new InvalidDataException("Жест выполняет действие, а не переход в подменю.");
   }
   if(gestures["enabled"]?.GetValue<bool>()==true) {
    string hotkey=gestures["hotkey"]?.ToString()??"";
    if(!System.Text.RegularExpressions.Regex.IsMatch(hotkey,@"^[\^!+#]*(?:[A-Za-z0-9]|F(?:[1-9]|1[0-9]|2[0-4])|Space|Tab|RButton|MButton)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new InvalidDataException("Запишите сочетание жеста; поддерживаются клавиши, Space, Tab, F1–F24, RButton и MButton.");
   }
  }
 }
 public static IEnumerable<JsonObject> BaseSectors(JsonObject key)=>SettingsDocument.Array(key,"pieMenus").SelectMany(m=>SettingsDocument.Array(m,"functions")).Cast<JsonObject>();
 public static void PruneGestures(JsonObject key) {
  if(key["studioGestures"]?["items"] is not JsonArray items)return;
  for(int i=items.Count-1;i>=0;i--)if(!BaseSectors(key).Any(s=>s["studioSectorId"]?.ToString()==items[i]["targetId"]?.ToString()))items.RemoveAt(i);
 }
 static void ValidateAction(JsonObject sector,int menus) {
  if(sector["label"] is not JsonValue label||!label.TryGetValue<string>(out _)||sector["function"] is not JsonValue action||!action.TryGetValue<string>(out string code)||sector["params"] is not JsonObject p)throw new InvalidDataException("Некорректное действие варианта.");
  ActionParameters.Validate(code,p);
  if(code=="submenu"&&(p["pieMenuNumber"]?.GetValue<int>() is not int target||target<0||target>=menus))throw new InvalidDataException("Вариант ссылается на отсутствующее подменю.");
 }
 public static bool Matches(JsonNode condition,SectorContext context) {
  if(condition["op"]!=null||!ConditionKinds.Contains(condition["kind"]?.ToString()))return ConditionRules.Match(condition,new(context.Exe,context.WindowClass,context.Title,context.ClipboardText?"text":"",AppRunning:context.AppRunning,FileExists:context.FileExists));
  string value=condition["value"]?.ToString()??"";
  return condition["kind"]?.ToString() switch {
   "exe"=>string.Equals(context.Exe,value,StringComparison.OrdinalIgnoreCase),"class"=>string.Equals(context.WindowClass,value,StringComparison.OrdinalIgnoreCase),"title"=>context.Title.Contains(value,StringComparison.OrdinalIgnoreCase),
   "clipboardText"=>context.ClipboardText,"appRunning"=>context.AppRunning?.Invoke(value)==true,"fileExists"=>context.FileExists?.Invoke(value)==true,_=>false};
 }
 public static JsonObject Resolve(JsonObject sector,SectorContext context) {
  JsonObject result=(JsonObject)sector.DeepClone();
  if(sector["studioDynamic"]?["enabled"]?.GetValue<bool>()==true&&sector["studioDynamic"]["variants"] is JsonArray variants)foreach(var variant in variants)if(Matches(variant["when"],context)){result=(JsonObject)variant["sector"].DeepClone();break;}
  if(result["visible"]?.GetValue<bool>()==false){result["function"]="none";result["params"]=new JsonObject();}return result;
 }
 public static void ValidateGestureConflicts(JsonObject settings) {
  foreach(JsonObject profile in SettingsDocument.Array(ProfileRules.Materialize(settings),"appProfiles")) {
   if(profile["enable"]?.GetValue<bool>()==false)continue;
   var keys=SettingsDocument.Array(profile,"pieKeys").Where(k=>k["enable"]?.GetValue<bool>()!=false).ToList();var gestureKeys=new List<string>();
   foreach(var key in keys.Where(k=>k["studioGestures"]?["enabled"]?.GetValue<bool>()==true)) {
    string hotkey=key["studioGestures"]["hotkey"].ToString();
    if(keys.Any(k=>ProfileRules.HotkeysOverlap(hotkey,k["hotkey"].ToString()))||gestureKeys.Any(k=>ProfileRules.HotkeysOverlap(k,hotkey))||profile["pieEnableKey"]?["useEnableKey"]?.GetValue<bool>()==true&&ProfileRules.HotkeysOverlap(hotkey,profile["pieEnableKey"]["enableKey"].ToString()))throw new InvalidDataException("Сочетание жестов конфликтует с меню, включением профиля или другим набором жестов: "+HotkeyText.Display(hotkey));
    gestureKeys.Add(hotkey);
   }
  }
 }
 public static int Region(JsonObject menu,double distance,double angle,double scale=1) {
  if(distance<= (menu["radius"]?.GetValue<double>()??30)*scale)return 0;
  var sectors=SettingsDocument.Array(menu,"functions");var radii=Radii(menu);int ring=0;
  for(int i=1;i<radii.Length;i++){double boundary=(radii[i-1]+radii[i])/2*scale;if(menu["studioRings"]?["transition"]?.ToString()=="gap"&&Math.Abs(distance-boundary)<10*scale)return 0;if(distance>=boundary)ring=i;}
  var indices=Enumerable.Range(1,sectors.Count-1).Where(i=>Ring(sectors[i])==ring).ToArray();if(indices.Length==0)return 0;
  double offset=menu["pieAngle"]?.GetValue<double>()??0;int slot=(int)Math.Floor(((angle-offset)%360+360)%360/(360.0/indices.Length));return indices[slot];
 }
 public static string Recognize(IReadOnlyList<(double X,double Y)> points,int minDistance,double tolerance) {
  if(points.Count<2||points.Count>4096)return "";var anchor=points[0];var path=new List<string>();
  foreach(var point in points.Skip(1)) {
   double dx=point.X-anchor.X,dy=point.Y-anchor.Y;if(dx*dx+dy*dy<minDistance*minDistance)continue;
   double angle=(Math.Atan2(dx,-dy)*180/Math.PI+360)%360;int direction=(int)Math.Round(angle/45)%8;
   double delta=Math.Abs(((angle-direction*45+540)%360)-180);if(delta>tolerance||delta>=22.49999)return "";
   string token=Directions[direction];if(path.LastOrDefault()!=token)path.Add(token);if(path.Count>32)return "";anchor=point;
  }
  return string.Join(',',path);
 }
}
