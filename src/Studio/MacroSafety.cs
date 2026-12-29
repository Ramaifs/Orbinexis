using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace Studio;

public sealed record MacroSideEffectSummary(
 string MacroName,
 string TargetWindowTitle,
 string TargetProcessName,
 IReadOnlyList<string> ExternalActions,
 int TotalSteps,
 bool HasExternalEffects
);

public static class MacroSafety {
 public static MacroSideEffectSummary Analyze(JsonObject chain,string targetWindowTitle="",string targetProcessName="") {
  string name=chain?["name"]?.ToString()??"Макрос";
  var nodes=SettingsDocument.Array(chain,"nodes").OfType<JsonObject>().ToList();
  var effects=new List<string>();
  int inputCount=0;
  int totalSteps=0;
  foreach(var node in nodes) {
   string type=node["type"]?.ToString();
   if(type is "Trigger" or "End" or "Delay")continue;
   totalSteps++;
   if(type!="Action")continue;
   string fn=node["action"]?.ToString()??"";
   var p=node["params"] as JsonObject;
   switch(fn) {
    case "macroInput":
     inputCount++;
     break;
    case "sendKey":
     effects.Add("Отправка сочетания клавиш: "+string.Join(", ",(p?["keys"] as JsonArray??new()).Select(k=>k?.ToString())));
     break;
    case "sendText":
     effects.Add("Ввод текста в активное окно");
     break;
    case "textSnippet":
     effects.Add("Вставка текстового шаблона в активное окно");
     break;
    case "mouseClick":
     effects.Add("Клик мышью по экрану");
     break;
    case "runFile":
    case "launchApplication":
     effects.Add("Запуск программы/файла: "+(p?["filePath"]?.ToString()??"(не указан)"));
     break;
    case "openFolder":
     effects.Add("Открытие папки: "+(p?["filePath"]?.ToString()??""));
     break;
    case "openURL":
     effects.Add("Открытие ссылки: "+(p?["url"]?.ToString()??""));
     break;
    case "switchApplication":
    case "activateApplication":
    case "windowAction":
     effects.Add("Управление окнами системы ("+fn+")");
     break;
    case "script":
     effects.Add("Выполнение пользовательского скрипта");
     break;
    case "mediaControl":
     effects.Add("Управление мультимедиа");
     break;
    case "none":
    case "":
     break;
    default:
     effects.Add("Внешняя команда: "+fn);
     break;
   }
  }
  if(inputCount>0)effects.Insert(0,$"Ввод клавиатуры и мыши в активное окно ({inputCount} событий)");
  var distinct=effects.Distinct().ToList();
  return new(name,targetWindowTitle??"",targetProcessName??"",distinct,totalSteps,distinct.Count>0);
 }

 public static (IntPtr Handle,string Title,string ProcessName) GetForegroundInfo() {
  IntPtr hwnd=GetForegroundWindow();
  if(hwnd==IntPtr.Zero)return (IntPtr.Zero,"","");
  var sb=new StringBuilder(256);
  GetWindowText(hwnd,sb,sb.Capacity);
  GetWindowThreadProcessId(hwnd,out uint pid);
  string proc="";
  if(pid!=0) {
   try {using var p=Process.GetProcessById((int)pid);proc=p.ProcessName+".exe";}
   catch {}
  }
  return (hwnd,sb.ToString(),proc);
 }

 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxLength);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
}

public sealed class ForegroundWindowGuard {
 readonly Func<IntPtr> reader;
 public IntPtr InitialHandle {get;private set;}
 public string InitialTitle {get;private set;}="";
 public string InitialProcess {get;private set;}="";
 public bool Armed {get;private set;}

 public ForegroundWindowGuard(Func<IntPtr> customReader=null) {
  reader=customReader??(()=>MacroSafety.GetForegroundInfo().Handle);
 }

 public void CaptureCurrent() {
  if(reader!=null&&InitialHandle==IntPtr.Zero) {
   var info=MacroSafety.GetForegroundInfo();
   InitialHandle=reader();
   InitialTitle=info.Title;
   InitialProcess=info.ProcessName;
   Armed=InitialHandle!=IntPtr.Zero;
  } else {
   InitialHandle=reader();
   Armed=InitialHandle!=IntPtr.Zero;
  }
 }

 public bool HasWindowChanged() {
  if(!Armed)return false;
  IntPtr now=reader();
  return now!=IntPtr.Zero&&now!=InitialHandle;
 }
}
