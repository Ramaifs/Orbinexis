using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
namespace Studio;

public sealed record ConditionContext(string Exe="",string WindowClass="",string Title="",string Clipboard="",DateTime? Clock=null,
 IReadOnlyDictionary<string,string> Variables=null,bool LastResult=true,Func<string,bool> WindowExists=null,
 Func<string,bool> KeyDown=null,Func<string,bool> AppRunning=null,Func<string,bool> FileExists=null,Func<string,bool> FolderExists=null,
 int? PointerX=null,int? PointerY=null);

public static class ConditionRules {
 public static readonly string[] Kinds={"always","exe","class","title","windowExists","key","variable","fileExists","folderExists","clipboardText","clipboardContains","appRunning","timeRange","lastResult","screenArea"};
 public static JsonObject Always()=>new(){["kind"]="always",["value"]="true"};
 public static void Validate(JsonNode node,int depth=0) {
  if(depth>12||node is not JsonObject)throw new InvalidDataException("Условие: слишком большая глубина или неверный формат.");
  if(node["op"] is JsonNode op) {
   string mode=op.ToString();if(mode is not ("all" or "any" or "not")||node["children"] is not JsonArray children||children.Count is <1 or >16||mode=="not"&&children.Count!=1)throw new InvalidDataException("Условие AND/OR/NOT: проверьте число вложенных условий.");
   foreach(var child in children)Validate(child,depth+1);return;
  }
  string kind=node["kind"]?.ToString(),value=node["value"]?.ToString()??"";
  if(!Kinds.Contains(kind)||value.Length>4096)throw new InvalidDataException("Неизвестный тип или слишком длинное значение условия.");
  if(kind is not ("always" or "clipboardText" or "lastResult" or "variable")&&string.IsNullOrWhiteSpace(value))throw new InvalidDataException("Укажите значение условия.");
  if(kind=="variable"&&!VariableName(node["name"]?.ToString()))throw new InvalidDataException("Укажите имя переменной условия.");
  if(kind=="variable"&&(node["operator"]?.ToString()??"eq") is not ("eq" or "ne" or "contains" or "gt" or "gte" or "lt" or "lte"))throw new InvalidDataException("Неизвестное сравнение переменной.");
  if(kind=="timeRange"){var range=value.Split('-');if(range.Length!=2||!TimeOnly.TryParseExact(range[0],"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)||!TimeOnly.TryParseExact(range[1],"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))throw new InvalidDataException("Диапазон времени: HH:mm-HH:mm.");}
  if(kind=="screenArea"){if(!TryParseScreenArea(value,out int x1,out int y1,out int x2,out int y2)||x1>=x2||y1>=y2)throw new InvalidDataException("Область экрана: xMin,yMin,xMax,yMax (например 0,0,960,1080).");}
  if(kind=="windowExists"&&value!="active"&&!value.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)&&!value.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase)&&!value.StartsWith("title ",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Окно: active, ahk_exe имя.exe, ahk_class класс или title заголовок.");
 }
 public static bool TryParseScreenArea(string value,out int x1,out int y1,out int x2,out int y2) {
  x1=y1=x2=y2=0;
  var p=(value??"").Split(',',StringSplitOptions.TrimEntries);
  return p.Length==4&&int.TryParse(p[0],out x1)&&int.TryParse(p[1],out y1)&&int.TryParse(p[2],out x2)&&int.TryParse(p[3],out y2);
 }
 public static bool VariableName(string value)=>value!=null&&System.Text.RegularExpressions.Regex.IsMatch(value,@"^[A-Za-z_][A-Za-z0-9_]{0,31}$");
 public static string Expand(string value,IReadOnlyDictionary<string,string> variables)=>System.Text.RegularExpressions.Regex.Replace(value??"",@"\$\{([A-Za-z_][A-Za-z0-9_]{0,31})\}",m=>variables!=null&&variables.TryGetValue(m.Groups[1].Value,out var result)?result:"");
 public static bool Match(JsonNode node,ConditionContext context) {
  if(node["op"] is JsonNode op){var children=node["children"].AsArray();return op.ToString() switch{"all"=>children.All(n=>Match(n,context)),"any"=>children.Any(n=>Match(n,context)),"not"=>!Match(children[0],context),_=>false};}
  string value=Expand(node["value"]?.ToString(),context.Variables),kind=node["kind"]?.ToString();
  bool Expected(bool actual)=>actual!=(value.Equals("false",StringComparison.OrdinalIgnoreCase)||value=="0");
  switch(kind){
   case "always":return Expected(true);
   case "exe":return string.Equals(context.Exe,value,StringComparison.OrdinalIgnoreCase);
   case "class":return string.Equals(context.WindowClass,value,StringComparison.OrdinalIgnoreCase);
   case "title":return context.Title.Contains(value,StringComparison.OrdinalIgnoreCase);
   case "windowExists":return context.WindowExists?.Invoke(value)==true;
   case "key":return context.KeyDown?.Invoke(value)==true;
   case "fileExists":return context.FileExists?.Invoke(value)==true;
   case "folderExists":return context.FolderExists?.Invoke(value)==true;
   case "appRunning":return context.AppRunning?.Invoke(value)==true;
   case "clipboardText":return Expected(!string.IsNullOrEmpty(context.Clipboard));
   case "clipboardContains":return context.Clipboard.Contains(value,StringComparison.OrdinalIgnoreCase);
   case "lastResult":return Expected(context.LastResult);
   case "screenArea":
    if(!TryParseScreenArea(value,out int x1,out int y1,out int x2,out int y2))return false;
    if(context.PointerX is not int px||context.PointerY is not int py)return false;
    return px>=x1&&px<=x2&&py>=y1&&py<=y2;
   case "timeRange":var parts=value.Split('-');var begin=TimeOnly.ParseExact(parts[0],"HH:mm",CultureInfo.InvariantCulture);var end=TimeOnly.ParseExact(parts[1],"HH:mm",CultureInfo.InvariantCulture);var now=TimeOnly.FromDateTime(context.Clock??DateTime.Now);return begin<=end?now>=begin&&now<=end:now>=begin||now<=end;
   case "variable":
    if(context.Variables==null||!context.Variables.TryGetValue(node["name"].ToString(),out var actual))return false;
    string compare=node["operator"]?.ToString()??"eq";
    if(compare=="eq")return string.Equals(actual,value,StringComparison.OrdinalIgnoreCase);if(compare=="ne")return !string.Equals(actual,value,StringComparison.OrdinalIgnoreCase);if(compare=="contains")return actual.Contains(value,StringComparison.OrdinalIgnoreCase);
    if(!double.TryParse(actual,NumberStyles.Float,CultureInfo.InvariantCulture,out double a)||!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double b))return false;
    return compare switch{"gt"=>a>b,"gte"=>a>=b,"lt"=>a<b,"lte"=>a<=b,_=>false};
  }return false;
 }
 public static string Describe(JsonNode node) {
  if(node==null)return "Условие не задано";
  if(node["op"] is JsonNode op)return (op.ToString() switch{"all"=>"AND","any"=>"OR",_=>"NOT"})+" ("+string.Join("; ",node["children"].AsArray().Select(Describe))+")";
  return node["kind"]+" "+(node["name"]?.ToString()??"")+" "+node["value"];
 }
}
