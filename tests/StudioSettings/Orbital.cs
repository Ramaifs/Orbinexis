using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Studio;

partial class Program {
 static int CheckOrbital(string folder,string measurement) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  string output=Path.GetFullPath(folder);
  string settings=Path.Combine(output,"isolated");
  Directory.CreateDirectory(settings);
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",settings);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",settings);
  string diagnostics=Path.Combine(settings,"profile-diagnostics.json");
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var window=new StudioWindow();
  var doc=WorkspaceDocument.Import(Path.GetFullPath("dist/examples/AHPSettings.json"),Path.Combine(settings,"Projects"));
  var projectBytes=File.ReadAllBytes(doc.FilePath);
  string envelope=doc.Envelope.ToJsonString();
  object Call(string method,params object[] args)=>typeof(StudioWindow).GetMethod(method,members).Invoke(window,args);
  T Field<T>(string field)=>(T)typeof(StudioWindow).GetField(field,members).GetValue(window);
  void Navigate(string page) {
   Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),page));
   Pump();
  }
  window.Show();Call("Load",doc,true);Navigate("Menus");Navigate("Profiles");Navigate("Home");window.UpdateLayout();
  var orbit=All<FrameworkElement>(window).FirstOrDefault(element=>element.Name=="HomeRuntimeOrbit");
  if(orbit==null) {
   Screenshot(window,Path.Combine(output,"home-before.png"));
   Check(false,"Home has a native Runtime orbit visual");
   window.Close();app.Shutdown();return 1;
  }
  var orbitType=orbit.GetType();
  double Phase(FrameworkElement element)=>(double)orbitType.GetProperty("Phase",members).GetValue(element);
  bool Moving(FrameworkElement element)=>(bool)orbitType.GetProperty("IsAnimating",members).GetValue(element);
  var runtime=Field<RuntimeSession>("runtime");
  var processField=typeof(RuntimeSession).GetField("process",members);
  var configProperty=typeof(RuntimeSession).GetProperty(nameof(RuntimeSession.ConfigurationPath));
  using var process=Process.GetCurrentProcess();
  processField.SetValue(runtime,process);
  configProperty.SetValue(runtime,Path.Combine(settings,"AHPSettings.json"));
  void Feed(string json) {
   File.WriteAllText(diagnostics,json);
   Call("RefreshRuntimePresentation");Pump();
  }
  void State(string expected,bool animate) {
   Check(Field<TextBlock>("homeHeroState").Text==expected&&Moving(orbit)==animate,expected+" matches status and animation");
  }
  void Capture(string name) {
   Screenshot(window,Path.Combine(output,name+"-home.png"));
   CaptureOrbit(orbit,Path.Combine(output,name+".png"));
  }
  try {
   Feed(measurement=="paused"?"{\"hotkeysPaused\":1}":"{\"hotkeysPaused\":0,\"hookActive\":1}");
   if(measurement!=null) {
    Check(Moving(orbit)==(measurement=="active"),"measurement shows the requested motion state");
    WaitFor(300);
    File.WriteAllText(Path.Combine(output,"ready.txt"),process.Id.ToString());
    var before=process.TotalProcessorTime;
    var timer=Stopwatch.StartNew();
    WaitFor(7500);
    process.Refresh();
    File.WriteAllText(Path.Combine(output,"performance.json"),new JsonObject{
     ["state"]=measurement,["wallMs"]=timer.Elapsed.TotalMilliseconds,
     ["cpuMs"]=(process.TotalProcessorTime-before).TotalMilliseconds,["workingSetBytes"]=process.WorkingSet64,
     ["privateBytes"]=process.PrivateMemorySize64
    }.ToJsonString());
   } else {
    State("Runtime активен",true);
    Check(Field<TextBlock>("homeRuntimeState").Text=="Runtime активен","the system card confirms the active Runtime");
    WaitFor(300);
    Check(Phase(orbit)>0,$"Studio animates with Windows ClientAreaAnimation={SystemParameters.ClientAreaAnimation}");
    Capture("active");
    Feed("{\"hotkeysPaused\":1}");double frozen=Phase(orbit);WaitFor(180);
    State("Сочетания на паузе",false);
    Check(Phase(orbit)==frozen&&frozen>0,"pause preserves the last phase");Capture("paused");
    Feed("{\"hotkeysPaused\":0,\"hookActive\":1}");WaitFor(180);
    Check(Phase(orbit)>frozen&&Phase(orbit)-frozen<.4,"resume continues without adding paused time");
    double activeStart=Phase(orbit);WaitFor(400);double activeStep=Phase(orbit)-activeStart;
    Feed("{\"hotkeysPaused\":false,\"hookActive\":true,\"chainActive\":true}");
    double chainStart=Phase(orbit);WaitFor(400);double chainStep=Phase(orbit)-chainStart;
    State("Выполняется цепочка",true);
    Check(chainStep>activeStep*1.35&&chainStep<activeStep*2.35,"chain phase advances at approximately 1.8 times active speed");
    Capture("chain");
    Feed("{\"hotkeysPaused\":0,\"chainActive\":1,\"error\":\"Диагностика: ошибка проверки\"}");
    State("Ошибка Runtime",false);Capture("error");
    Feed("{}");State("Ожидание диагностики",false);
    Feed("{broken");State("Ожидание диагностики",false);
    Feed("{\"hotkeysPaused\":0,\"hookActive\":0}");State("Сочетания отключены",false);
    Feed("{\"hotkeysPaused\":0,\"hookActive\":1}");
    window.WindowState=WindowState.Minimized;Pump();Check(!Moving(orbit),"minimizing detaches rendering");
    window.WindowState=WindowState.Normal;Pump();Check(Moving(orbit),"restoring resumes rendering");
    window.Hide();Pump();Check(!Moving(orbit),"hiding Studio detaches rendering");
    window.Show();Pump();Check(Moving(orbit),"showing Studio resumes rendering");
    var viewport=All<ScrollViewer>(window).First(view=>view.Content is StackPanel&&All<FrameworkElement>(view).Contains(orbit));
    window.Height=460;window.Width=680;Pump();
    Check(orbit.ActualWidth>0&&orbit.ActualHeight>0,"the visualization remains available in a narrow window");
    Capture("narrow");viewport.ScrollToBottom();Pump();
    Check(!Moving(orbit),"scrolling the visualization off screen detaches rendering");
    viewport.ScrollToTop();Pump();Check(Moving(orbit),"scrolling back resumes rendering");
    Navigate("Settings");Check(!Moving(orbit),"leaving Home detaches rendering");
    Field<CheckBox>("settingsRuntimeAnimation").IsChecked=false;
    Check(JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))["animateRuntime"].GetValue<bool>()==false,
     "disabling animation is saved in the Studio preferences");
    Navigate("Home");var rebuilt=All<FrameworkElement>(window).Single(e=>e.Name=="HomeRuntimeOrbit");
    Check(!Moving(orbit)&&!Moving(rebuilt),"a rebuilt Home honors the user's animation preference");
    RunOrbitThemes();
    void RunOrbitThemes() {
     foreach(string theme in new[]{"orbital","classic","dark","light","system","amoled","graphite","custom"}) {
      StudioTheme.SetTheme(theme);Pump();
      CaptureOrbit(rebuilt,Path.Combine(output,"theme-"+theme+".png"));
     }
     Check(doc.Envelope.ToJsonString()==envelope&&File.ReadAllBytes(doc.FilePath).SequenceEqual(projectBytes),
      "eight Studio themes and animation settings preserve the loaded project and its saved bytes");
    }
    Navigate("Settings");
    Field<CheckBox>("settingsRuntimeAnimation").IsChecked=true;
    Navigate("Home");orbit=All<FrameworkElement>(window).Single(e=>e.Name=="HomeRuntimeOrbit");
    Check(Moving(orbit),"enabling animation in Studio resumes the active visualization");
   }
  } finally {
   processField.SetValue(runtime,null);
   configProperty.SetValue(runtime,null);
   window.Close();Check(!Moving(orbit),"closing Studio detaches rendering");app.Shutdown();
  }
  return failures==0?0:1;
 }
 static void CaptureOrbit(FrameworkElement element,string path) {
  element.UpdateLayout();
  var dpi=VisualTreeHelper.GetDpi(element);
  int width=(int)Math.Ceiling(element.ActualWidth*dpi.DpiScaleX);
  int height=(int)Math.Ceiling(element.ActualHeight*dpi.DpiScaleY);
  var bitmap=new RenderTargetBitmap(width,height,dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  bitmap.Render((Visual)VisualTreeHelper.GetChild(element,0));
  var color=new byte[4];
  bitmap.CopyPixels(new Int32Rect(width/2,height/2,1,1),color,4,0);
  Check(color[3]==255&&color.Take(3).Any(channel=>channel>0),Path.GetFileName(path)+" contains a rendered center");
  var encoder=new PngBitmapEncoder();
  encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using var file=File.Create(path);
  encoder.Save(file);
 }
 static void WaitFor(int milliseconds) {
  var frame=new DispatcherFrame();
  // Bound measurements by wall time even when WPF deprioritizes background timers.
  using var timer=new System.Threading.Timer(_=>frame.Continue=false,null,milliseconds,Timeout.Infinite);
  Dispatcher.PushFrame(frame);
 }
}
