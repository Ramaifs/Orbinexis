using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using Studio;

partial class Program {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetCursorPos(int x,int y);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
 static int CheckInterfaceV31(string root) {
  Directory.CreateDirectory(root);Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",Path.GetFullPath(root));
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",Path.GetFullPath(root));
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new StudioWindow{Width=1280,Height=800,WindowStartupLocation=WindowStartupLocation.Manual,Left=SystemParameters.WorkArea.Left,Top=SystemParameters.WorkArea.Top};window.Show();Pump();
  object Call(string method,params object[] values)=>typeof(StudioWindow).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(window,values);
  T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(window);
  void Navigate(string name){Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),name));Pump();}
  void Click(string name){All<Button>(window).First(b=>b.IsVisible&&(b.Content?.ToString()==name||AutomationProperties.GetName(b)==name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
  Navigate("Home");
  Check(All<Button>(window).Count(b=>AutomationProperties.GetName(b).StartsWith("Страница состояния"))==3,"Home exposes three state pages");
  Click("Состояние системы · Нагрузка");System.Threading.Thread.Sleep(1000);Call("RefreshRuntimePresentation");Pump();
  Check(Field<TextBlock>("homeRam").Text.Contains("%")&&!Field<TextBlock>("homeRam").Text.StartsWith("0,00"),"Home shows live application memory");
  Check(Field<TextBlock>("homeCpu").Text.Contains("%"),"CPU becomes available after two samples");
  Click("RAM");Check(Field<FrameworkElement>("homeMemoryChart").IsVisible&&!Field<FrameworkElement>("homeResourceChart").IsVisible,"Home switches to the real RAM history");
  Screenshot(window,Path.Combine(root,"home-resources-empty.png"));
  var graph=Field<FrameworkElement>("homeMemoryChart");
  graph.BringIntoView();window.UpdateLayout();window.Activate();Pump();
  var samplePoint=graph.PointToScreen(new Point(graph.ActualWidth-12,36));
  var away=window.PointToScreen(new Point(40,65));
  var pinnedField=graph.GetType().GetField("pinned",BindingFlags.NonPublic|BindingFlags.Instance);
  var selectionField=graph.GetType().GetField("selected",BindingFlags.NonPublic|BindingFlags.Instance);
  void MoveTo(Point point){SetCursorPos((int)point.X,(int)point.Y);Thread.Sleep(75);Pump();}
  void MouseClick(){mouse_event(2,0,0,0,UIntPtr.Zero);Pump();mouse_event(4,0,0,0,UIntPtr.Zero);Pump();}
  MoveTo(away);MoveTo(new Point(samplePoint.X-12,samplePoint.Y));MoveTo(samplePoint);Check((int)selectionField.GetValue(graph)>=0,"Graph hover opens a reading at the pointer");
  MoveTo(away);Check((int)selectionField.GetValue(graph)==-1,"Unpinned reading disappears when pointer leaves");
  MoveTo(samplePoint);MouseClick();MoveTo(away);
  Check((bool)pinnedField.GetValue(graph),"Click pins the reading after leaving the graph");
  Screenshot(window,Path.Combine(root,"chart-pinned.png"));
  MouseClick();Check(!(bool)pinnedField.GetValue(graph),"Click outside clears the pinned reading");
  graph=Field<FrameworkElement>("homeMemoryChart");
  var system=All<Border>(window).Single(b=>b.Name=="HomeSystem");
  var next=All<Button>(system).Single(b=>AutomationProperties.GetName(b)=="Следующая страница");
  var prev=All<Button>(system).Single(b=>AutomationProperties.GetName(b)=="Предыдущая страница");
  system.BringIntoView();Pump();window.UpdateLayout();Pump();
  void HoverArrow(Button b)=>MoveTo(b.PointToScreen(new Point(b.ActualWidth/2,b.ActualHeight/2)));
  HoverArrow(next);
  Check(next.Opacity==1&&Field<int>("homeSystemPage")==2,"Hover reveals the right arrow without switching pages");
  Console.WriteLine($"Edges {prev.TranslatePoint(new Point(prev.ActualWidth,0),system).X} | {graph.TranslatePoint(new Point(),system).X} - {graph.TranslatePoint(new Point(graph.ActualWidth,0),system).X} | {next.TranslatePoint(new Point(),system).X}");
  Check(system.IsAncestorOf(graph)&&next.TranslatePoint(new Point(),system).X>=graph.TranslatePoint(new Point(graph.ActualWidth,0),system).X&&prev.TranslatePoint(new Point(prev.ActualWidth,0),system).X<=graph.TranslatePoint(new Point(),system).X,"Both arrows stay outside the resource graph");
  Screenshot(window,Path.Combine(root,"home-arrow.png"));
  MouseClick();Check(Field<int>("homeSystemPage")==0,"Clicking the right arrow advances exactly once");
  HoverArrow(prev);Check(prev.Opacity==1&&Field<int>("homeSystemPage")==0,"Hover on the left arrow keeps the Runtime page");
  MouseClick();Check(Field<int>("homeSystemPage")==2,"Clicking the left arrow returns to load");
  MoveTo(away);
  var doc=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"Projects"));
  var macro=MacroWindow.CreateChain("Проверка v3.1",new[]{new MacroWindow.MacroEvent{Kind="keyDown",Key=65,Delay=25},new MacroWindow.MacroEvent{Kind="keyUp",Key=65,Delay=40}});
  doc.Settings["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=new JsonArray(macro)};
  Call("Load",doc,true);Navigate("Home");Click("Состояние системы · Проект");
  Check(Field<TextBlock>("homeProjectState").IsVisible&&!Field<TextBlock>("homeCpu").IsVisible,"System switches content without losing project state");
  var quick=All<System.Windows.Controls.Border>(window).Single(b=>b.Name=="HomeQuickActions");
  Check(quick.IsVisible&&quick.TransformToAncestor(window).Transform(new Point(0,quick.ActualHeight)).Y<=window.ActualHeight,"Quick actions stay visible below the scrolling Home content");
  Screenshot(window,Path.Combine(root,"home-project.png"));
  Click("Изменить сочетание запуска Runtime");Check(Field<TabControl>("settingsTabs").SelectedIndex==1,"Home hotkey button opens Runtime settings");Check(All<Button>(window).Any(b=>b.IsVisible&&b.Content?.ToString()=="Изменить"),"Shortcut editing lives in Runtime settings");
  Screenshot(window,Path.Combine(root,"settings-shortcut.png"));
  Navigate("Menus");var sizes=new[]{(1280d,800d),(900d,730d),(680d,460d),(1280d,800d)};
  foreach(var (w,h) in sizes) {
   window.Width=w;window.Height=h;Pump();window.UpdateLayout();Pump();
   var cards=All<Border>(window).Where(b=>b.IsVisible&&b.Child is DockPanel).ToArray();
   Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Радиальные меню"),$"Editor title visible at {w}x{h}");
   Check(Field<ComboBox>("submenuTarget")!=null,"Selected sector model survives resize");
   Screenshot(window,Path.Combine(root,$"menus-{w}-{h}.png"));
  }
  var navigator=Field<MenuNavigator>("menus");var slices=Field<ListBox>("sectors");var stage=Field<Canvas>("preview");
  slices.SelectedIndex=1;Pump();Screenshot(window,Path.Combine(root,"editor-selected.png"));
  int initialCount=slices.Items.Count;var original=doc.Envelope.DeepClone().AsObject();
  bool EditorKey(Key k,ModifierKeys mod=ModifierKeys.None)=>(bool)Call("HandleEditorKey",k,mod,false);
  Field<TextBox>("label").Focus();Pump();Check(!EditorKey(Key.Delete)&&slices.Items.Count==initialCount,"Delete in the label editor cannot remove a sector");
  slices.Focus();Pump();
  Check(EditorKey(Key.Delete)&&slices.Items.Count==initialCount-1,"Delete removes the selected sector");
  Check(EditorKey(Key.Z,ModifierKeys.Control)&&slices.Items.Count==initialCount,"Ctrl+Z restores a removed sector");
  Check(EditorKey(Key.Y,ModifierKeys.Control)&&slices.Items.Count==initialCount-1,"Ctrl+Y repeats sector removal");
  EditorKey(Key.Z,ModifierKeys.Control);slices.SelectedIndex=2;Call("ActivateSector",slices.SelectedItem);Pump();
  Check(navigator.CanReturn,"Submenu opens from the selected sector");
  slices.SelectedIndex=1;Pump();Screenshot(window,Path.Combine(root,"editor-submenu.png"));
  var hub=stage.Children.OfType<Button>().First(b=>b.Tag is JsonObject);
  MoveTo(hub.PointToScreen(new Point(hub.ActualWidth/2,hub.ActualHeight/2)));MouseClick();MouseClick();Pump();
  Check(!navigator.CanReturn&&slices.Items.Count==initialCount,"Physical double click on the hub returns to the previous menu");
  Navigate("Icons");var iconsPage=Field<ContentControl>("secondaryWorkspace");
  Check(All<TextBlock>(iconsPage).Any(b=>b.Text=="Найдено · 38"),"All 38 HTML icons are available");
  var destination=All<ComboBox>(iconsPage).Single(b=>AutomationProperties.GetName(b)=="Меню и сектор");destination.SelectedIndex=1;Pump();
  Screenshot(window,Path.Combine(root,"icon-library.png"));Click("Назначить");
  Check(navigator.Current.Menu["functions"][1]["icon"]?["filePath"]?.ToString()=="Orbinexis/Файлы и текст/Папка.png","Assign writes the selected icon to the chosen sector");
  doc.Restore(original);Call("Load",doc,true);Navigate("Macros");
  Check(All<TextBlock>(window).Any(t=>t.Text=="Проверка v3.1"),"Macro detail uses the real chain");
  Screenshot(window,Path.Combine(root,"macros.png"));
  var tabs=All<TabControl>(window).First(t=>t.Items.OfType<TabItem>().Any(i=>i.Header?.ToString()=="Жесты"));tabs.SelectedIndex=1;Pump();
  var canvas=All<Canvas>(window).First(c=>c.GetType().Name=="GestureRouteCanvas");
  var type=canvas.GetType();void RouteCall(string name,params object[] values)=>type.GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(canvas,values);
  string Route()=>type.GetProperty("Route",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(canvas)?.ToString();
  Click("Компас: Вверх");Click("Компас: Вправо");Click("Компас: Вниз");Pump();
  Check(All<Button>(canvas).Count(b=>AutomationProperties.GetName(b).StartsWith("Компас: "))==8,"Compass exposes eight clickable directions before drawing");
  Check(Route()=="U,R,D","Gesture grows through multiple edits");
  var anchor=All<Button>(canvas).Single(b=>AutomationProperties.GetName(b)=="Продолжить с точки 1");anchor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));RouteCall("Append","L");Pump();
  Check(Route()=="U,L","A numbered point replaces only the continuation");
  Click("Отменить шаг маршрута");Check(Route()=="U,R,D","Undo restores the previous complete route");
  Screenshot(window,Path.Combine(root,"gestures.png"));
  // Real mouse strokes verify capture and release, including extending an existing route.
  canvas.BringIntoView();window.UpdateLayout();Pump();window.Activate();Pump();
  var location=canvas.PointToScreen(new Point(26,28));
  var horizontal=canvas.PointToScreen(new Point(108,28));
  var vertical=canvas.PointToScreen(new Point(36,110));
  var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
  Console.WriteLine($"Stroke canvas {canvas.ActualWidth:F0}x{canvas.ActualHeight:F0} at {location}; foreground={GetForegroundWindow()==handle}");
  void Stroke(int x1,int y1,int x2,int y2) {
   SetCursorPos(x1,y1);Pump();mouse_event(2,0,0,0,UIntPtr.Zero);Pump();
   for(int i=1;i<=12;i++){SetCursorPos(x1+(x2-x1)*i/12,y1+(y2-y1)*i/12);Pump();System.Threading.Thread.Sleep(8);}
   mouse_event(4,0,0,0,UIntPtr.Zero);Pump();
  }
  RouteCall("SetRoute","");Pump();Stroke((int)location.X,(int)location.Y,(int)horizontal.X,(int)horizontal.Y);
  string first=Route();Stroke((int)vertical.X,(int)location.Y,(int)vertical.X,(int)vertical.Y);
  Console.WriteLine($"Stroke routes: {first} / {Route()}");
  Check(!string.IsNullOrEmpty(first)&&Route().StartsWith(first+","),"Two physical mouse strokes extend a single gesture");
  Navigate("Diagnostics");System.Threading.Thread.Sleep(1100);Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Нагрузка Orbinexis"),"Diagnostics presents application totals");
  var performance=Field<ContentControl>("secondaryWorkspace");
  var buttons=new[]{"CPU","RAM","Runtime","Studio","Modules"}.Select(n=>All<Button>(performance).Single(b=>AutomationProperties.GetName(b)==n)).ToArray();
  var positions=buttons.Select(b=>b.TranslatePoint(new Point(),performance).Y).ToArray();
  Check(positions.Zip(positions.Skip(1)).All(p=>p.First<p.Second),"Five performance selectors are arranged vertically");
  foreach(var button in buttons){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
  Check(All<TextBlock>(performance).Any(t=>t.Text.StartsWith("RAM Модули")),"Modules selection updates the large graph");
  Screenshot(window,Path.Combine(root,"diagnostics.png"));
  var originalKey=doc.Settings["appProfiles"][0]["pieKeys"][0].AsObject();string originalJson=originalKey.ToJsonString();
  var rings=new Phase6Window(originalKey,0,1){Owner=window};rings.Show();Pump();
  Screenshot(rings,Path.Combine(root,"rings-wide.png"));
  rings.Width=660;rings.Height=530;Pump();Screenshot(rings,Path.Combine(root,"rings-narrow.png"));
  Check(All<Expander>(rings).Any(e=>e.Header?.ToString()=="Предпросмотр меню"&&!e.IsExpanded),"Narrow rings dialog offers an expandable preview");
  rings.SelectTab(2);Pump();var secondCanvas=All<Canvas>(rings).First(c=>c.GetType().Name=="GestureRouteCanvas");
  secondCanvas.GetType().GetMethod("Append",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(secondCanvas,new object[]{"R"});
  Check(All<TextBox>(rings).Any(t=>t.Text=="R"),"Rings dialog shares the editable gesture route");
  rings.Close();Check(originalKey.ToJsonString()==originalJson,"Closing rings dialog preserves the original model");
  var recorder=new MacroWindow{Owner=window};recorder.Show();Pump();
  Button RecorderButton(string text)=>All<Button>(recorder).Single(b=>b.Content?.ToString()==text);
  Check(!RecorderButton("Сохранить как цепочку").IsEnabled&&RecorderButton("Начать запись").IsEnabled,"Recorder starts ready with saving disabled for empty input");
  RecorderButton("Начать запись").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(!RecorderButton("Начать запись").IsEnabled&&RecorderButton("Остановить").IsEnabled,"Recorder exposes the countdown state");
  RecorderButton("Остановить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(RecorderButton("Начать запись").IsEnabled,"Recorder countdown can be cancelled before input hooks start");
  var captured=(System.Collections.ObjectModel.ObservableCollection<MacroWindow.MacroEvent>)typeof(MacroWindow).GetField("events",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(recorder);
  captured.Add(new MacroWindow.MacroEvent{Kind="keyDown",Key=65,Delay=0});captured.Add(new MacroWindow.MacroEvent{Kind="keyUp",Key=65,Delay=25});Pump();
  typeof(MacroWindow).GetMethod("EndRecording",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(recorder,new object[]{true});Pump();
  Check(RecorderButton("Сохранить как цепочку").IsEnabled,"Recorder enables saving when real event data is present");
  Screenshot(recorder,Path.Combine(root,"macro-recorder.png"));recorder.Close();
  Navigate("Diagnostics");var journal=Field<ContentControl>("secondaryWorkspace");
  var deadline=DateTime.UtcNow.AddSeconds(3);while(All<ListBox>(journal).Single().Items.Count==0&&DateTime.UtcNow<deadline){Thread.Sleep(40);Pump();}
  var journalSearch=All<TextBox>(window).Single(t=>AutomationProperties.GetName(t)=="Фильтр журнала диагностики");journalSearch.Text="несуществующее событие";Pump();
  Check(All<ListBox>(journal).Single().Items.Count==0,"Diagnostics filters actual observations without inventing events");
  journalSearch.Clear();Pump();Check(All<ListBox>(journal).Single().Items.Count>0,"Clearing the journal filter restores recorded observations");
  Screenshot(window,Path.Combine(root,"diagnostics-journal.png"));
  Navigate("Profiles");window.Width=680;window.Height=550;Pump();Screenshot(window,Path.Combine(root,"profiles-narrow.png"));
  Check(All<ScrollViewer>(Field<ContentControl>("secondaryWorkspace")).All(v=>v.ScrollableWidth==0),"Narrow Profiles retains vertically accessible fields without horizontal overflow");
  window.Width=1280;window.Height=800;Navigate("Chains");Screenshot(window,Path.Combine(root,"chains-library.png"));
  var library=All<Expander>(window).Single(e=>e.Header?.ToString()=="Библиотека цепочек");library.IsExpanded=true;Pump();
  Check(All<TextBox>(window).Any(t=>AutomationProperties.GetName(t)=="Поиск цепочек"),"Chains expose the compact searchable library");
  // The existing translator UI is still constructed by the original module.
  Navigate("Modules");Check(All<TabControl>(window).Any(t=>AutomationProperties.GetName(t)=="Настройки переводчика"),"Original translator settings remain in place");
  window.Close();Console.WriteLine($"Interface v3.1 failures: {failures}");return failures==0?0:1;
 }
}
