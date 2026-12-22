using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Studio;

partial class Program {
 [STAThread] static int CaptureVisualFidelity(string output) {
  string root=Path.GetFullPath(output);Directory.CreateDirectory(root);
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",root);Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",root);
  File.WriteAllText(Path.Combine(root,"Studio.layout.json"),"{\"mode\":\"Standard\",\"left\":248,\"right\":316,\"list\":350,\"treeOpen\":true,\"inspectorOpen\":true,\"zoom\":1}");
  MenuVisuals.AssetsRoot=Path.GetFullPath(".");
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new StudioWindow{Width=1295,Height=837,ShowActivated=false,IsHitTestVisible=false,ShowInTaskbar=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};window.Show();Pump();
  object Call(string method,params object[] values)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,values);
  void Navigate(string page){Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),page));Pump();window.UpdateLayout();Pump();}
  var doc=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"Projects"));
  var macro=MacroWindow.CreateChain("Копировать и вставить",new[]{new MacroWindow.MacroEvent{Kind="keyDown",Key=17},new MacroWindow.MacroEvent{Kind="keyDown",Key=67},new MacroWindow.MacroEvent{Kind="keyUp",Key=67},new MacroWindow.MacroEvent{Kind="keyUp",Key=17},
   new MacroWindow.MacroEvent{Kind="keyDown",Key=17,Delay=360},new MacroWindow.MacroEvent{Kind="keyDown",Key=86},new MacroWindow.MacroEvent{Kind="keyUp",Key=86},new MacroWindow.MacroEvent{Kind="keyUp",Key=17}});
  var automationOnly=Environment.GetEnvironmentVariable("ORBINEXIS_CAPTURE_AUTOMATION")=="1";
  var chains=new JsonArray(macro);
  if(automationOnly){
   var flow=AutomationModel.Create("Быстрая заметка");var graph=flow["nodes"].AsArray();var insert=AutomationModel.Node("Action",100,200);
   insert["name"]="Вставить текст";insert["action"]="sendText";insert["params"]=new JsonObject{["text"]=new JsonArray("Заметка")};insert["next"]=graph[1]["id"].ToString();
   var pause=AutomationModel.Node("Delay",100,350);pause["next"]=insert["id"].ToString();graph[0]["next"]=pause["id"].ToString();graph.Insert(1,pause);graph.Insert(2,insert);chains.Insert(0,flow);
   var profile=doc.Settings["appProfiles"][0];profile["name"]="Рабочий стол";
   var key=profile["pieKeys"][0];key["name"]="Главное меню";
   var sectors=key["pieMenus"][0]["functions"].AsArray();var assigned=new JsonArray();int ix=0;
   foreach(var item in sectors.Where(n=>n["function"]?.ToString()!="submenu").Take(4)){
    item["studioSectorId"]="sample"+ix;item["label"]=new[]{"Новая заметка","Ответ","Сайт","Проверка"}[ix];
    assigned.Add(new JsonObject{["directions"]=new[]{"U,R","D,R","L","UR,L"}[ix],["targetId"]="sample"+ix});ix++;
   }
   sectors[0]["function"]="chain";sectors[0]["params"]=new JsonObject{["chainId"]=flow["id"].ToString()};
   key["studioGestures"]=new JsonObject{["items"]=assigned,["hotkey"]="RButton",["enabled"]=false,["minDistance"]=24,["tolerance"]=20};
  }
  doc.Settings["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=chains};
  doc.Settings["global"]["studioLibrary"]=new JsonObject{["templates"]=new JsonArray(new JsonObject{["name"]="Ответ",["category"]="Работа",["text"]="Добрый день!"})};
  Call("Load",doc,true);Navigate("Menus");Navigate("Profiles");Navigate("Templates");Navigate("Chains");Navigate("Home");
  var captures=new List<object>();
  foreach(var dimensions in new[]{(1280d,800d)}) {
   var content=(FrameworkElement)window.Content;
   for(int i=0;i<3;i++){window.Width+=dimensions.Item1-content.ActualWidth;window.Height+=dimensions.Item2-content.ActualHeight;Pump();window.UpdateLayout();Pump();}
   foreach(string page in automationOnly?new[]{"Profiles","Chains","Macros"}:new[]{"Home","Menus","Profiles","Chains","Macros","Templates","Icons","Diagnostics","Settings","Help","Modules"}) {
    Navigate(page);
    if(page=="Menus"){
     var navigator=(MenuNavigator)typeof(StudioWindow).GetField("menus",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
     var slices=(ListBox)typeof(StudioWindow).GetField("sectors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
     var menu=navigator.Current.Menu;var previous=menu["pieAngle"]?.DeepClone();
     menu["pieAngle"]=-45;slices.SelectedIndex=1;Pump();Screenshot(window,Path.Combine(root,"dial-cardinal.png"));
     menu["pieAngle"]=previous;Call("DrawPreview");Pump();
    }
    if(page=="Diagnostics"){var until=DateTime.UtcNow.AddSeconds(36);while(DateTime.UtcNow<until){Thread.Sleep(100);Pump();}}
    string file=Path.Combine(root,"wpf-"+page.ToLowerInvariant()+"-1280.png");Screenshot(window,file);
    if(page=="Home") {
     void HomeClick(string label){All<Button>(window).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
     void SystemShot(string name){All<Border>(window).First(b=>b.Name=="HomeSystem").BringIntoView();Pump();Screenshot(window,Path.Combine(root,name+".png"));}
     SystemShot("home-runtime");HomeClick("Состояние системы · Проект");SystemShot("home-project");
     HomeClick("Состояние системы · Нагрузка");HomeClick("Studio");
     var end=DateTime.UtcNow.AddSeconds(4);while(DateTime.UtcNow<end){Thread.Sleep(75);Pump();}
     SystemShot("home-load");HomeClick("Настроить плитки");Screenshot(window,Path.Combine(root,"home-tiles.png"));
    }
    if(page=="Macros") {
     var tabs=All<TabControl>(window).First(t=>t.Items.OfType<TabItem>().Any(i=>i.Header?.ToString()=="Жесты"));
     tabs.SelectedIndex=1;Pump();
     if(automationOnly){All<Button>(window).First(b=>System.Windows.Automation.AutomationProperties.GetName(b).EndsWith(" · U,R")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
     Screenshot(window,Path.Combine(root,"wpf-gestures-1280.png"));
    }
    if(page=="Settings") {
     var tabs=All<TabControl>(window).First(t=>t.Items.OfType<TabItem>().Any(i=>i.Header?.ToString()=="Оптимизация"));
     tabs.SelectedIndex=1;Pump();Screenshot(window,Path.Combine(root,"wpf-shortcuts-1280.png"));
     tabs.SelectedIndex=2;Pump();Screenshot(window,Path.Combine(root,"wpf-optimization-1280.png"));
     tabs.SelectedIndex=0;Pump();
    }
    var blocks=All<TextBlock>(window).Where(t=>t.IsVisible&&t.FontSize>=17).Select(t=>new{text=t.Text,font=t.FontSize,fontFamily=t.FontFamily.Source,x=t.TranslatePoint(new Point(),content).X,y=t.TranslatePoint(new Point(),content).Y,w=t.ActualWidth,h=t.ActualHeight}).Take(24).ToArray();
    captures.Add(new{page,width=content.ActualWidth,height=content.ActualHeight,dpi=VisualTreeHelper.GetDpi(content).DpiScaleX,headings=blocks});Console.WriteLine("CAPTURE "+page+" "+content.ActualWidth+"x"+content.ActualHeight);
   }
  }
  File.WriteAllText(Path.Combine(root,"wpf-measurements.json"),JsonSerializer.Serialize(captures,new JsonSerializerOptions{WriteIndented=true}));
  window.Close();app.Shutdown();return 0;
 }
}
