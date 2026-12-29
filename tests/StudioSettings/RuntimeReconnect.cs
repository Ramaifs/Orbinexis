using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Studio;

partial class Program {
 static int CheckRuntimeReconnect(string project,int pid,string output) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
  Directory.CreateDirectory(output);
  string settings=Path.GetFullPath(Path.Combine(output,"settings"));
  Directory.CreateDirectory(settings);
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",settings);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",settings);
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  using var native=Process.GetProcessById(pid);
  var opened=WorkspaceDocument.Open(Path.GetFullPath(project));
  var original=File.ReadAllBytes(opened.FilePath);
  var config=Path.Combine(Path.GetDirectoryName(native.MainModule.FileName),"AHPSettings.json");
  var runtimeConfig=File.ReadAllBytes(config);
  var state=JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(config),"profile-diagnostics.json")));
  bool paused=state["hotkeysPaused"]?.ToString() is "true" or "1";
  var command=paused?"Возобновить горячие клавиши":"Приостановить горячие клавиши";
  Check(state["tray"].AsArray().Any(item=>item?.ToString()==command),"native tray action represents the current pause state");
  try {
   for(int attempt=0;attempt<2;attempt++) {
    var window=new StudioWindow();
    try {
     object Call(string method,params object[] args)=>typeof(StudioWindow).GetMethod(method,members).Invoke(window,args);
     T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,members).GetValue(window);
     Call("Load",WorkspaceDocument.Open(opened.FilePath),true);
     window.Show();
     Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),"Home"));
     WaitFor(1200);
     var runtime=Field<RuntimeSession>("runtime");
     Check(runtime.Id==pid&&runtime.IsRunning&&runtime.ConfigurationPath==config,"normal Studio open attaches to the existing native process and export");
     Check(AutomationProperties.GetName(Field<Button>("runtimeStatus"))=="Остановить Runtime","sidebar offers to stop the connected Runtime");
     Check(Field<TextBlock>("homeRuntimeState").Text.Contains("Сочетания на паузе")==paused,"Studio and the native tray agree on pause");
     Check(File.ReadAllBytes(opened.FilePath).SequenceEqual(original)&&File.ReadAllBytes(config).SequenceEqual(runtimeConfig),
      "reopening Studio leaves the project and Runtime export byte-identical");
    } finally {window.Close();}
    Check(!native.HasExited,"closing Studio leaves the Runtime in the tray");
   }
  } finally {app.Shutdown();}
  return failures==0?0:1;
 }
}
