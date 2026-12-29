using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Studio;

partial class Program {
 static int failures;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
 static int CheckTrayStartup(string executable,string project) {
  executable=Path.GetFullPath(executable);
  project=Path.GetFullPath(project);
  string key=@"Software\Orbinexis Studio\Tests\"+Guid.NewGuid().ToString("N");
  try {
   StudioStartup.Set("keep",key,"Other application");
   StudioStartup.ApplyTrayCommand(["--set-startup","on","--project",project],executable,key);
   var registered=StudioStartup.Read(key);
   Check(registered==$"\"{executable}\" --startup --project \"{project}\"","tray registers the same quoted Runtime launch command as Studio");
   try {
    StudioStartup.ApplyTrayCommand(["--set-startup","on","--project",project+".missing"],executable,key);
    Check(false,"tray rejects registering a missing project");
   } catch(InvalidDataException) {
    Check(StudioStartup.Read(key)==registered,"tray rejects registering a missing project and preserves the existing setting");
   }
   StudioStartup.ApplyTrayCommand(["--set-startup","off"],executable,key);
   Check(StudioStartup.Read(key)==null&&StudioStartup.Read(key,"Other application")=="keep","tray removes only the Orbinexis startup value");
  } finally {Registry.CurrentUser.DeleteSubKeyTree(key,false);}
  return failures==0?0:1;
 }
 [STAThread] static int Main(string[] args) {
  Console.OutputEncoding=Encoding.UTF8;
  if(args.FirstOrDefault()=="--tray-startup")return CheckTrayStartup(args[1],args[2]);
  if(args.FirstOrDefault()=="--runtime-reconnect")return CheckRuntimeReconnect(args[1],int.Parse(args[2]),args[3]);
  if(args.FirstOrDefault()=="--menu-update")return CheckMenuUpdate(args[1],args[2]);
  if(args.FirstOrDefault()=="--appearance")return CheckAppearance(args[1],args[2]);
  if(args.FirstOrDefault()=="--orbital")return CheckOrbital(args[1],args.ElementAtOrDefault(2));
  if(args.FirstOrDefault()=="--read-preferences") {
   var value=StudioPreferences.Current;
   return value.Theme=="custom"&&value.AccentOverride=="#1267A8"&&!value.ShowRuntimeStatus?0:1;
  }
  var output=Path.GetFullPath(args.FirstOrDefault()??Path.Combine("verification/phase73-r8.1/settings",Guid.NewGuid().ToString("N")));
  var root=Path.Combine(output,"isolated");
  Directory.CreateDirectory(root);Directory.CreateDirectory(output);Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",root);
  var layoutFile=Path.Combine(root,"Studio.layout.json");
  const string layout="{\"left\":260,\"right\":330,\"list\":160,\"treeOpen\":true,\"inspectorOpen\":true,\"zoom\":1.2,\"futureLayout\":42}";
  File.WriteAllText(layoutFile,layout);
  Check(StudioPreferences.Load(Path.Combine(root,"first-launch.json")).Theme=="classic","first launch defaults to Classic V2");
  File.WriteAllText(StudioPreferences.DefaultPath,"{\"theme\":\"dark\",\"futurePreference\":12}");
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var maximized=new StudioWindow{WindowState=WindowState.Maximized};maximized.Show();Pump();
  var maximizedContent=(FrameworkElement)maximized.Content;
  var nativeClient=((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(maximized)).RootVisual as FrameworkElement;
  var clientOrigin=maximizedContent.TranslatePoint(new Point(),nativeClient);
  Console.WriteLine($"Maximized client {nativeClient.RenderSize}, content {maximizedContent.RenderSize}, origin {clientOrigin}, caps {maximized.MaxWidth}x{maximized.MaxHeight}");
  Check(maximized.WindowState==WindowState.Maximized&&Math.Abs(maximizedContent.ActualWidth-SystemParameters.WorkArea.Width)<1,
   "a maximized Studio starts with content spanning the monitor work area");
  Screenshot(maximized,Path.Combine(output,"maximized-start.png"));maximized.Close();
  var window=new StudioWindow();window.Show();Pump();
  window.Width=1200;window.Height=760;
  object Call(string method,params object[] values)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,values);
  T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
  void Navigate(string page){Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),page));Pump();}
  void Capture(string name)=>Screenshot(window,Path.Combine(output,name+".png"));
  string ColorOf(string key)=>((SolidColorBrush)window.FindResource(key)).Color.ToString()[3..].Insert(0,"#");
  void Click(DependencyObject target,string caption)=>All<Button>(target).Single(button=>button.Content?.ToString()==caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  void ClickNamed(string name)=>All<Button>(window).Single(button=>AutomationProperties.GetName(button)==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  void InDialog(string button,Action<FrameworkElement> test) {
   Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var card=window.ModalHost.TopCard;
    Check(card!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"in-app modal renders inside single window with blur");
    test(card);
   }));
   ClickNamed(button);Pump();
  }
  Navigate("Home");Call("RefreshRuntimePresentation");Pump();
  Check(!Field<Button>("homeStartCommand").IsVisible&&!Field<Button>("runtimeStatus").IsEnabled&&
   Field<TextBlock>("homeHeroState").Text=="Runtime остановлен","no project has no active launch command");
  var doc=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"Projects"));Call("Load",doc,true);
  Navigate("Settings");
  foreach(var exp in All<Expander>(window))exp.IsExpanded=true;
  Pump();
  Check(StudioPreferences.Current.Theme=="classic"&&ColorOf("OrbitBackground")=="#0E1016"&&ColorOf("OrbitAccent")=="#AF9BFF","legacy dark restores Classic with the V2 palette");
  var themeBox=Field<ComboBox>("settingsTheme");
  themeBox.SelectedValue="orbital";Pump();
  VerifyThemeHighlight(themeBox,output);
  var accentField=Field<TextBox>("settingsAccent");
  var savedProject=doc.Envelope.ToJsonString();
  var originalFile=File.ReadAllBytes(doc.FilePath);
  string Export()=>SettingsDocument.Export(doc.Settings,true,true).ToJsonString();
  var runtimeExport=Export();
  var metrics=new JsonObject();
  void Measure(string theme) {
   string[] tokens=["Background","Navigation","Surface","Control","Stroke","ControlStroke","Text","Muted","Accent","Canvas","Error",
    "Selection","Focus","ControlFocus","AccentText"];
   var colors=new JsonObject();
   foreach(string token in tokens)colors[token]=ColorOf("Orbit"+token);
   string[] surfaces=["Background","Navigation","Surface","Control","Canvas","Selection"];
   double Score(string color)=>surfaces.Min(surface=>Ratio(colors[color].ToString(),colors[surface].ToString()));
   double primary=Ratio(colors["Accent"].ToString(),colors["AccentText"].ToString());
   Check(new[]{"Text","Muted","Error","Focus"}.All(color=>Score(color)>=4.5)&&primary>=4.5&&
    Score("ControlFocus")>=3&&Score("ControlStroke")>=3,theme+" text, primary, focus and control-border contrast");
   metrics[theme]=new JsonObject{["colors"]=colors,["minimumTextRatio"]=new[]{"Text","Muted","Error","Focus"}.Min(Score),
    ["primaryTextRatio"]=primary,["minimumFocusRatio"]=Score("ControlFocus"),["minimumControlBorderRatio"]=Score("ControlStroke")};
  }
  var settingsTabs=Field<TabControl>("settingsTabs");
  Check(settingsTabs.Items.Count==4&&Field<ComboBox>("settingsTheme").IsVisible,"settings page shows 4 tabs and theme controls");
  settingsTabs.SelectedIndex=2;Pump();
  var cleanupButtons=All<Button>(settingsTabs).Where(b=>b.Content?.ToString() is "Старые сессии Runtime" or "Старые установщики").ToList();
  Check(cleanupButtons.Count==2&&cleanupButtons.All(b=>b.IsVisible&&b.IsEnabled),"optimization exposes separate cleanup actions");
  cleanupButtons.LastOrDefault()?.BringIntoView();Pump();Capture("storage");
  settingsTabs.BringIntoView();Pump();
  settingsTabs.SelectedIndex=1;Pump();
  Check(Field<CheckBox>("settingsLine").IsVisible,"Runtime tab shows menu line controls");
  settingsTabs.SelectedIndex=0;Pump();
  var runtimeSwitch=Field<CheckBox>("settingsRuntimeStatus");
  var consent=Field<CheckBox>("execute");
  Check(runtimeSwitch.Template.FindName("Thumb",runtimeSwitch) is System.Windows.Shapes.Ellipse&&consent.Template.FindName("Check",consent) is System.Windows.Shapes.Path,
   "settings use a switch while execution consent uses a checkbox");
  var togglePeer=UIElementAutomationPeer.CreatePeerForElement(runtimeSwitch);
  var toggle=(IToggleProvider)togglePeer.GetPattern(PatternInterface.Toggle);
  var originalToggle=toggle.ToggleState;
  toggle.Toggle();Pump();
  Check(togglePeer.GetName()=="Показывать состояние Runtime"&&toggle.ToggleState!=originalToggle&&runtimeSwitch.IsChecked==false,
   "the switch exposes a named native UIA toggle and changes the underlying setting");
  toggle.Toggle();Pump();
  foreach(var name in new[]{"orbital","classic","dark","light","system","amoled","graphite","custom"}) {
   themeBox.SelectedValue=name;Pump();Measure(name);Capture("theme-"+name);
  }
  Check(themeBox.Items.Count==8&&JsonNode.DeepEquals(doc.Envelope,JsonNode.Parse(savedProject))&&runtimeExport==Export()&&!Field<bool>("dirty"),
   "all eight theme choices leave the document, runtime export and dirty state unchanged");
  themeBox.SelectedValue="light";Pump();
  Check(StudioTheme.IsLight&&((SolidColorBrush)window.Background).Color==Color.FromRgb(244,245,247),"light theme immediately changes the real WPF window");
  var sampleFields=new StackPanel{Margin=new Thickness(18)};
  sampleFields.Children.Add(new TextBox{Text="Поле ввода"});
  sampleFields.Children.Add(new CheckBox{Content="Смешанное состояние",IsThreeState=true,IsChecked=null});
  sampleFields.Children.Add(new Button{Content="Недоступная команда",IsEnabled=false});
  var child=new Window{Width=440,Height=245,Title="Светлая тема · состояния",Owner=window,Content=sampleFields};
  StudioTheme.Apply(child);child.Show();Pump();
  Check(((SolidColorBrush)child.Background).Color==((SolidColorBrush)window.Background).Color,"new dialogs inherit the chosen theme");
  Screenshot(child,Path.Combine(output,"light-dialog.png"));child.Close();
  themeBox.SelectedValue="dark";Pump();
  Check(!StudioTheme.IsLight,"dark theme can be restored independently");
  themeBox.SelectedValue="system";Pump();
  Check(StudioTheme.IsLight==StudioTheme.SystemIsLight(),"system theme resolves the current Windows app theme");
  Field<CheckBox>("settingsRuntimeStatus").IsChecked=false;Pump();
  var indicator=Field<Grid>("railRuntimeState");
  Check(Field<Button>("runtimeStatus").IsVisible&&!indicator.IsVisible&&AutomationProperties.GetName(Field<Button>("runtimeStatus"))=="Запустить Runtime","hide status preserves the fixed Runtime command");
  Field<CheckBox>("settingsRuntimeStatus").IsChecked=true;Pump();
  var statusButton=Field<Button>("runtimeStatus");
  Check(statusButton.IsVisible&&All<System.Windows.Shapes.Ellipse>(indicator).Any()&&
   All<TextBlock>(indicator).Any(text=>text.Text=="Runtime остановлен"),"show status displays a status dot and the actual attached-session state");
  Button[] QuickCommands()=>All<Button>(All<Border>(window).Single(b=>b.Name=="HomeQuickActions")).Where(b=>b.IsVisible).ToArray();
  Navigate("Home");Call("RefreshRuntimePresentation");Pump();
  Check(QuickCommands().Any(b=>b.Content?.ToString()=="Запустить Runtime"),"Home can start a stopped Runtime");
  var pinsPath=Path.Combine(root,"Home.actions.json");
  List<string> Pins()=>(List<string>)Call("ReadHomeActions");
  Check(Pins().SequenceEqual(new[]{"open","chain","test"}),"missing pins use defaults");
  void Configure(Action<FrameworkElement> test)=>InDialog("Настроить действия",dlg=>{
   try {test(dlg);}
   finally {window.ModalHost.CloseCard(dlg,false);}
  });
  CheckBox Pin(DependencyObject dlg,string name)=>All<CheckBox>(dlg).Single(b=>AutomationProperties.GetName(b)=="Закрепить · "+name);
  Configure(dlg=>{
   Check(!All<Button>(dlg).Any(b=>AutomationProperties.GetName(b)=="Создать меню"),"pin editor cannot execute commands");
   Pin(dlg,"Создать меню").IsChecked=true;
   Check(Pin(dlg,"Открыть проект").IsEnabled&&!Pin(dlg,"Создать проект").IsEnabled&&
    All<TextBlock>(dlg).Any(t=>t.Text=="4 из 4"),"four selections lock only unpinned commands");
   Screenshot(window,Path.Combine(output,"pins-editor.png"));
   void MovePin(Key direction,int expected) {
    PinShortcut(Pin(dlg,"Создать меню"),direction);
    var pinned=All<CheckBox>(dlg).Where(p=>p.IsChecked==true).ToArray();
    Check(pinned[expected]==Pin(dlg,"Создать меню")&&pinned[expected].IsKeyboardFocused,
     "Alt+"+direction+" reorders pinned command and retains focus");
   }
   MovePin(Key.Up,2);
   MovePin(Key.Down,3);
   All<Button>(dlg).Single(b=>AutomationProperties.GetName(b)=="Выше · Создать меню").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Click(dlg,"Сохранить");
  });
  Check(Pins().SequenceEqual(new[]{"open","chain","menu","test"})&&QuickCommands().Any(b=>AutomationProperties.GetName(b)=="Создать меню"),"reordered pins saved without execution");
  Configure(dlg=>{Click(dlg,"По умолчанию");Click(dlg,"Отмена");});
  Check(Pins().Count==4,"cancel preserves previous order");
  Configure(dlg=>{
   foreach(var caption in new[]{"Создать меню","Тест меню","Цепочки действий","Открыть проект"})Pin(dlg,caption).IsChecked=false;
   Click(dlg,"Сохранить");
  });
  Navigate("Settings");Navigate("Home");Pump();
  Check(Pins().Count==0&&!QuickCommands().Any(b=>AutomationProperties.GetName(b)=="Тест меню"),"empty pins survive navigation");
  Capture("empty-pins");
  Configure(dlg=>{Click(dlg,"По умолчанию");Click(dlg,"Сохранить");});
  Check(Pins().SequenceEqual(new[]{"open","chain","test"})&&!Directory.GetFiles(root,"Home.actions.json.*.tmp").Any(),"reset and atomic save");
  var keys=doc.Settings["appProfiles"][0]["pieKeys"].AsArray();
  var duplicate=keys[0].DeepClone();keys.Add(duplicate);
  foreach(var (w,h) in new[]{(680,460),(900,730)}) {
   window.Width=w;window.Height=h;Navigate("Home");Pump();
   var conflict=All<TextBlock>(window).Single(t=>t.Name=="HomeHotkeyConflict");
   var shortcut=All<Button>(window).Single(b=>b.Name=="HomeHotkey");
   var orbit=All<FrameworkElement>(window).Single(b=>b.Name=="HomeRuntimeOrbit");
   bool OnScreen(FrameworkElement el)=>el.IsVisible&&el.ActualWidth>0&&el.TranslatePoint(new Point(0,el.ActualHeight),window).Y<window.ActualHeight-35;
   Check(OnScreen(conflict)&&!conflict.Text.Contains("!^")&&OnScreen(shortcut)&&orbit.ActualHeight is >0 and <=150,$"hotkey and conflict visible at {w}x{h}");
   Capture($"compact-{w}");
  }
  keys.Remove(duplicate);window.Width=1200;window.Height=760;
  Navigate("Settings");
  var runtimeFixture=Field<RuntimeSession>("runtime");
  var processField=typeof(RuntimeSession).GetField("process",BindingFlags.Instance|BindingFlags.NonPublic);
  var configurationProperty=typeof(RuntimeSession).GetProperty(nameof(RuntimeSession.ConfigurationPath));
  themeBox.SelectedValue="orbital";Pump();
  using(var peer=Process.GetCurrentProcess()) {
   File.WriteAllText(Path.Combine(root,"profile-diagnostics.json"),"{\"name\":\"Профиль проверки\",\"hotkeysPaused\":0,\"hookActive\":1}");
   processField.SetValue(runtimeFixture,peer);
   configurationProperty.SetValue(runtimeFixture,Path.Combine(root,"AHPSettings.json"));
   try {
    Navigate("Menus");Call("RefreshRailRuntimeStatus");Pump();
    Check(indicator.ToolTip?.ToString().Contains("Профиль проверки")==true&&
     !All<TextBlock>(indicator).Any(text=>text.Text=="Профиль проверки"&&text.IsVisible)&&
     All<System.Windows.Shapes.Ellipse>(indicator).Single().IsVisible,
     "compact Runtime indicator exposes profile in tooltip");
    Navigate("Home");Call("RefreshRailRuntimeStatus");Pump();
    Check(All<TextBlock>(indicator).Any(text=>text.Text=="Runtime активен"&&text.IsVisible)&&
     All<TextBlock>(indicator).Any(text=>text.Text=="Профиль проверки"&&text.IsVisible)&&
     ((SolidColorBrush)All<System.Windows.Shapes.Ellipse>(indicator).Single().Fill).Color==Color.FromRgb(81,199,150),
     "active Runtime footer displays the green dot and profile from diagnostics fixture");
    Capture("runtime-footer-active-fixture");
    Navigate("Home");Call("RefreshRuntimePresentation");Pump();
    Check(!QuickCommands().Any(b=>b.Content?.ToString() is "Остановить Runtime" or "Приостановить сочетания" or "Запустить Runtime"),"active Home quick actions exclude Runtime controls");
    Capture("home-active");
    File.WriteAllText(Path.Combine(root,"profile-diagnostics.json"),"{\"name\":\"Профиль проверки\",\"hotkeysPaused\":1}");
    Call("RefreshRuntimePresentation");Pump();
    Check(All<TextBlock>(indicator).Any(text=>text.Text=="Сочетания на паузе")&&
     Field<TextBlock>("homeRuntimeState").Text=="Сочетания на паузе"&&
     !QuickCommands().Any(b=>b.Content?.ToString() is "Остановить Runtime" or "Возобновить сочетания")&&
     AutomationProperties.GetName(statusButton)=="Остановить Runtime",
     "diagnostics pause is visible in both surfaces while the Runtime stop command remains available");
    Capture("runtime-paused-fixture");
    Check(indicator.Parent==statusButton.Parent&&!indicator.IsDescendantOf(statusButton)&&
     statusButton.ToolTip.ToString()=="Остановить Runtime","status and stop are independent hit targets");
    foreach(var (data,expected) in new[]{
     ("{}","Ожидание диагностики"),("{broken","Ожидание диагностики"),
     ("{\"hotkeysPaused\":0}","Ожидание диагностики"),
     ("{\"hotkeysPaused\":0,\"hookActive\":0}","Сочетания отключены"),
     ("{\"hotkeysPaused\":1,\"error\":\"Ошибка\"}","Ошибка Runtime"),
     ("{\"hotkeysPaused\":0,\"hookActive\":1,\"chainActive\":1}","Выполняется цепочка")}) {
     File.WriteAllText(Path.Combine(root,"profile-diagnostics.json"),data);
     Call("RefreshRuntimePresentation");Pump();
     Check(new[]{"homeRuntimeState","homeHeroState","railRuntimeLabel","shellRuntimeText"}.All(n=>Field<TextBlock>(n).Text==expected)
      &&!Field<Button>("homeStartCommand").IsVisible,"shared Runtime state "+expected);
     Check(!Field<TextBlock>("homeIntro").Text.Contains("Запустите Runtime"),"running session never suggests starting it");
     if(data=="{}")Capture("waiting");
     Navigate("Settings");Call("RefreshRuntimePresentation");Pump();
     Check(Field<TextBlock>("settingsOptRuntimeBadgeText").Text==expected,"settings reflect "+expected);Navigate("Home");
    }
    typeof(RuntimeSession).GetProperty("ProjectPath").SetValue(runtimeFixture,doc.FilePath);
    typeof(RuntimeSession).GetProperty("LoadedRevision").SetValue(runtimeFixture,"previous");
    File.WriteAllText(Path.Combine(root,"profile-diagnostics.json"),"{\"hotkeysPaused\":0,\"hookActive\":1}");
    Call("RefreshRuntimePresentation");Pump();
    Check(new[]{"homeRuntimeState","homeHeroState","railRuntimeLabel","shellRuntimeText"}.All(n=>Field<TextBlock>(n).Text=="Меню требует обновления"),"older saved revision distinct from stopped Runtime");
    typeof(RuntimeSession).GetProperty("ProjectPath").SetValue(runtimeFixture,null);
    typeof(RuntimeSession).GetProperty("LoadedRevision").SetValue(runtimeFixture,null);
   } finally {
    processField.SetValue(runtimeFixture,null);
    configurationProperty.SetValue(runtimeFixture,null);
    Call("RefreshRailRuntimeStatus");Navigate("Settings");
   }
  }
  var menu=Field<MenuNavigator>("menus").Current.Menu;var original=MenuAppearance.Resolve(doc.Settings,menu);
  themeBox.SelectedValue="orbital";Pump();Capture("independence-before");
  Field<TextBox>("settingsAccent").Text="#1267a8";Call("ApplySettingsAccent");Pump();
  var changed=MenuAppearance.Resolve(doc.Settings,menu);
  Check(changed==original&&doc.Envelope.ToJsonString()==savedProject&&Export()==runtimeExport&&
   File.ReadAllBytes(doc.FilePath).SequenceEqual(originalFile)&&!Field<bool>("dirty"),"Studio accent leaves Runtime palette, profiles, actions, project file and export byte-identical");
  Check(File.ReadAllText(layoutFile)==layout&&Field<double>("previewZoom")==1.2,"Studio appearance leaves Workspace preferences and zoom intact");
  Check(ColorOf("OrbitAccent")=="#1267A8"&&ColorOf("OrbitAccent")==accentField.Text,"accent updates shared shell resources");
  Measure("user-accent");Capture("independence-after");
  File.WriteAllText(Path.Combine(output,"runtime-export-validation.json"),new JsonObject{
   ["runtimeAccent"]=original.Accent,["studioAccent"]=ColorOf("OrbitAccent"),["exportIdentical"]=Export()==runtimeExport,
   ["exportSha256"]=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(runtimeExport)))
  }.ToJsonString());
  themeBox.SelectedValue="light";Pump();Check(ColorOf("OrbitAccent")=="#1267A8","explicit override survives theme changes");
  themeBox.SelectedValue="orbital";Pump();
  Navigate("Menus");Capture("orbital-workspace");
  string[] names=["Главная","Радиальные меню","Профили","Цепочки действий","Макросы","Шаблоны текста",
   "Библиотека иконок","Переводчик","Диагностика","Настройки","Справка"];
  var categories=All<ScrollViewer>(window).Single(view=>view.Name=="NavigationCategories");
  var nav=All<Button>(categories).ToArray();
  var visibleNav=nav.Where(button=>button.Visibility==Visibility.Visible).ToArray();
  Check(visibleNav.Select(AutomationProperties.GetName).SequenceEqual(names.Where(name=>name!="Цепочки действий"))&&
   visibleNav.All(button=>All<System.Windows.Shapes.Path>(button).Any(icon=>
    icon.IsVisible&&icon.Stroke is SolidColorBrush&&icon.Data!=null&&!icon.Data.IsEmpty())),
   "visible navigation routes have ordered accessible names and drawn vector icons");
  Check(nav.Skip(4).Take(2).All(button=>All<System.Windows.Shapes.Path>(button).Count()==1&&
   All<System.Windows.Shapes.Path>(button).Single().Stroke is SolidColorBrush),"both R8 path icons render with the themed native stroke");
  window.Width=900;window.Height=600;Pump();Capture("navigation-900x600");
  window.WindowState=WindowState.Normal;window.Width=680;window.Height=460;window.UpdateLayout();Pump();Thread.Sleep(60);Pump();categories.ScrollToTop();Pump();
  var railRuntime=Field<Button>("runtimeStatus");
  var firstIcon=All<Viewbox>(visibleNav[0]).First(v=>v.Child is Canvas);
  Check(firstIcon.ActualWidth>=17&&firstIcon.TranslatePoint(new Point(firstIcon.ActualWidth,0),visibleNav[0]).X<=visibleNav[0].ActualWidth,
   "compact navigation icon fits alongside the scrollbar");
  var fixedPosition=railRuntime.TranslatePoint(new Point(),window);
  var minimumRail=new JsonObject{["widthDips"]=window.ActualWidth,["heightDips"]=window.ActualHeight,
   ["runtimeTopDips"]=fixedPosition.Y,["runtimeHeightDips"]=railRuntime.ActualHeight,
   ["scrollableDips"]=categories.ScrollableHeight};
  File.WriteAllText(Path.Combine(output,"navigation-layout.json"),minimumRail.ToJsonString());
  Check(categories.ScrollableHeight>0&&railRuntime.IsVisible&&railRuntime.ActualHeight>=41&&
   fixedPosition.Y+railRuntime.ActualHeight<=window.ActualHeight,"minimum WPF window shows Runtime outside overflowing categories");
  Capture("navigation-680x460-top");categories.ScrollToBottom();Pump();Capture("navigation-680x460-bottom");
  Check(categories.VerticalOffset>0&&railRuntime.TranslatePoint(new Point(),window).Equals(fixedPosition)&&
   AutomationProperties.GetName(railRuntime)=="Запустить Runtime","category scrolling keeps the Runtime command fixed and named");
  window.Width=1200;window.Height=760;Pump();categories.ScrollToTop();Navigate("Settings");
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var picker=window.ModalHost.TopCard;
   Check(picker!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"accent picker renders inside blurred in-app modal");
   var inputs=All<TextBox>(picker).ToArray();
   inputs[1].Text="18 103 168";
   Check(inputs[0].Text=="#1267A8","RGB input updates the native HEX and preview");
   inputs[2].Text="180 100 100";
   Check(inputs[0].Text=="#00FFFF"&&inputs[1].Text=="0 255 255","HSV input updates the native HEX and RGB");
   inputs[1].Text="999 0 1";Click(picker,"Применить");
   Check(picker.IsVisible&&StudioTheme.IsLight==false&&ColorOf("OrbitAccent")=="#1267A8"&&StudioTheme.GetHasFieldError(inputs[1]),
    "out-of-range RGB leaves the applied accent intact");
   inputs[0].Text="#1267A8";Screenshot(window,Path.Combine(output,"accent-picker.png"));Click(picker,"Применить");
  }));
  ClickNamed("Выбрать акцент Studio");Pump();
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var paletteEditor=window.ModalHost.TopCard;
   Check(paletteEditor!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"palette editor renders inside blurred in-app modal");
   var inputs=All<TextBox>(paletteEditor).ToArray();
   inputs[5].Text=inputs[0].Text;Click(paletteEditor,"Применить");
   Check(paletteEditor.IsVisible&&StudioPreferences.Current.Theme=="orbital","Custom rejects low-contrast text before committing");
   inputs[5].Text="#EEE8F8";inputs[0].Text="#121022";inputs[7].Text="#51C796";
   Check(!All<TextBlock>(paletteEditor).Any(text=>text.Text.Contains("должен иметь контраст")),"editing the palette clears the previous validation message");
   Screenshot(window,Path.Combine(output,"palette-editor.png"));Click(paletteEditor,"Применить");
  }));
  Click(window,"Редактор палитры…");Pump();
  Check(StudioPreferences.Current.Theme=="custom"&&ColorOf("OrbitBackground")=="#121022"&&ColorOf("OrbitAccent")=="#51C796"&&
   StudioPreferences.Current.AccentOverride==null,"Custom applies its own accent and saves independently of project");
  Measure("custom-edited");Capture("custom-edited");
  accentField.Text="#1267A8";Call("ApplySettingsAccent");Pump();
  InDialog("Выбрать акцент Studio",dialog=>{
   Click(dialog,"По умолчанию");
   Check(All<TextBox>(dialog).First().Text=="#51C796"&&ColorOf("OrbitAccent")=="#1267A8","Studio reset previews the theme default before applying");
   Click(dialog,"Применить");
  });
  Check(ColorOf("OrbitAccent")=="#51C796","Studio reset removes the explicit override from the picker");
  accentField.Text="#1267A8";Call("ApplySettingsAccent");Pump();
  Check(doc.Envelope.ToJsonString()==savedProject&&Export()==runtimeExport&&!Field<bool>("dirty"),
   "Custom and picker activity retain the full Runtime settings");
  Check(original.Accent=="#7779EE","built-in Runtime accent is lighter");
  settingsTabs.SelectedIndex=1;Pump();
  InDialog("Выбрать акцент меню Runtime",dialog=>{
   All<TextBox>(dialog).First().Text="#AABBDD";
   Screenshot(window,Path.Combine(output,"runtime-accent-picker.png"));Click(dialog,"Применить");
  });
  Check(MenuAppearance.Resolve(doc.Settings,menu).Accent=="#AABBDD"&&
   Export().Contains((0xFFAABBDDL).ToString())&&ColorOf("OrbitAccent")=="#1267A8","selected menu accent reaches Runtime export independently of Studio");
  InDialog("Выбрать акцент меню Runtime",dialog=>{
   Click(dialog,"По умолчанию");
   Check(All<TextBox>(dialog).First().Text=="#7779EE"&&MenuAppearance.Resolve(doc.Settings,menu).Accent=="#AABBDD",
    "Runtime reset previews the inherited accent before applying");
   Click(dialog,"Применить");
  });
  Check(Export()==runtimeExport&&!Field<bool>("dirty"),"reset removes only the per-menu override");
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var dialog=window.ModalHost.TopCard;
   Check(dialog!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"appearance modal renders inside single window with blur");
   try {
    var tabs=All<TabControl>(dialog).Single();
    Check(tabs.Items.Count==3,"redesigned appearance dialog exposes 3 tabs (Style, Effects, Geometry)");
    tabs.SelectedIndex=0;dialog.UpdateLayout();Pump();
    Screenshot(window,Path.Combine(output,"appearance-v33-style.png"));
    All<Button>(dialog).Single(b=>AutomationProperties.GetName(b)=="Стиль карточек: Стекло").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    All<Button>(dialog).Single(b=>b.Content?.ToString()=="Обои").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    dialog.UpdateLayout();Pump();
    Screenshot(window,Path.Combine(output,"appearance-v33-glass.png"));
    tabs.SelectedIndex=1;dialog.UpdateLayout();Pump();
    Screenshot(window,Path.Combine(output,"appearance-v33-effects.png"));
    tabs.SelectedIndex=2;dialog.UpdateLayout();Pump();
    var angleSlider=All<Slider>(dialog).Single(s=>AutomationProperties.GetName(s)=="Поворот, градусы (ползунок)");
    var angleInput=All<TextBox>(dialog).Single(t=>AutomationProperties.GetName(t)=="Поворот, градусы");
    angleSlider.Value=112;dialog.UpdateLayout();Pump();
    Check(angleInput.Text=="112","Geometry slider updates numeric TextBox live (got '"+angleInput.Text+"')");
    Screenshot(window,Path.Combine(output,"appearance-v33-geometry.png"));
    tabs.SelectedIndex=0;dialog.UpdateLayout();Pump();
    All<Button>(dialog).Single(b=>AutomationProperties.GetName(b)=="Стиль карточек: Стандартная").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    All<Button>(dialog).Single(b=>b.Content?.ToString()=="Тёмный").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    All<Button>(dialog).Single(b=>AutomationProperties.GetName(b)=="Стиль Runtime: Классический AutoHotPie").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    dialog.UpdateLayout();Pump();
    Screenshot(window,Path.Combine(output,"appearance-autohotpie.png"));
    All<Button>(dialog).Single(b=>AutomationProperties.GetName(b)=="Стиль Runtime: Классический Orbinexis").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    All<ComboBox>(dialog).Single(combo=>AutomationProperties.GetName(combo)=="Пресет или палитра").SelectedValue="signature";
    var canvas=All<Canvas>(dialog).Single(item=>AutomationProperties.GetName(item)=="Предпросмотр Runtime");
    dialog.UpdateLayout();Pump();
    var accent=Color.FromRgb(0x47,0x48,0xC3);
    var shapes=canvas.Children.OfType<System.Windows.Shapes.Ellipse>().ToArray();
    bool Centered(System.Windows.Shapes.Ellipse shape)=>
     Math.Abs(Canvas.GetLeft(shape)+shape.Width/2-canvas.ActualWidth/2)<1&&
     Math.Abs(Canvas.GetTop(shape)+shape.Height/2-canvas.ActualHeight/2)<1;
    Check(shapes.Any(shape=>shape.Stroke is SolidColorBrush stroke&&stroke.Color==accent&&Centered(shape))&&
     shapes.Any(shape=>shape.Fill is SolidColorBrush fill&&fill.Color==accent&&shape.Width<=6&&Centered(shape))&&
     !All<TextBlock>(canvas).Any(label=>label.Text=="Центр"),
     "appearance dialog replaces the center card with the Signature ring and dot in Classic mode");
    Screenshot(window,Path.Combine(output,"appearance-signature-center.png"));
    Check(All<ComboBox>(dialog).Where(combo=>AutomationProperties.GetName(combo) is "Пресет или палитра" or "Форма карточек")
      .All(combo=>combo.Items.Cast<object>().All(item=>!item.ToString().Contains("compact",StringComparison.OrdinalIgnoreCase))),
     "appearance selectors omit the retired radial Compact preset and shape");
   } finally {window.ModalHost.CloseCard(dialog,false);}
  }));
  Click(window,"Оформление меню…");Pump();
  Navigate("Help");Pump();
  Capture("help-bordered");
  Navigate("Settings");Pump();
  var signatureSettings=(JsonObject)doc.Settings.DeepClone();
  signatureSettings["global"]["modernAppearance"]=new JsonObject{["palette"]="signature",["widgetStyle"]="rounded"};
  var signatureMenu=signatureSettings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0].AsObject();
  signatureMenu.Remove("studioStyle");
  MenuAppearance.Validate(signatureSettings);
  var signature=MenuAppearance.Resolve(signatureSettings,signatureMenu);
  var signatureRuntime=SettingsDocument.Export(signatureSettings,false,true)["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["studioAppearance"];
  Check(signature.Accent=="#4748C3"&&signature.FillAlpha==242&&signature.SelectedFillAlpha==242&&signature.SelectedAlpha==31&&
   signatureRuntime["accent"].GetValue<long>()==0xFF4748C3L&&signatureRuntime["fill"].GetValue<long>()==0xF220242AL&&
   signatureRuntime["selectedFill"].GetValue<long>()==0xF220242AL&&signatureRuntime["highlightAlpha"].GetValue<int>()==31,
   "Signature matches the WPF and Runtime accent, 95 percent fill, and 12 percent highlight");
  signatureMenu["studioStyle"]=new JsonObject{["highlightPercent"]=0,["lineEnabled"]=true,["lineGlow"]=false};
  signature=MenuAppearance.Resolve(signatureSettings,signatureMenu);
  Check(signature.SelectedAlpha==0&&signature.LineEnabled&&!signature.LineGlow,
   "Signature retains independent per-menu highlight, connector and connector glow");
  var statusToggle=Field<CheckBox>("settingsRuntimeStatus");
  var studioPanel=(Panel)statusToggle.Parent;
  Check(studioPanel.Children.IndexOf(statusToggle)<studioPanel.Children.Cast<UIElement>().ToList()
   .FindIndex(item=>item is WrapPanel group&&group.Children.OfType<Button>().Any(button=>button.Content?.ToString()=="Редактор палитры…")),
   "palette commands follow the Runtime status switch");
  Check(All<System.Windows.Shapes.Path>(All<Button>(window).Single(button=>AutomationProperties.GetName(button)=="Поиск команд")).Count()==1,
   "command search toolbar uses a single accessible icon");
  InDialog("Поиск команд",dialog=>{
   var filter=All<TextBox>(dialog).Single();
   Screenshot(window,Path.Combine(output,"search.png"));
   filter.Text="Профили";Pump();
   Check(All<ListBox>(dialog).Single().Items.Count>0,"native search field filters the existing results");
   window.ModalHost.CloseCard(dialog,false);
  });
  settingsTabs.SelectedIndex=1;Pump();
  Field<CheckBox>("settingsLine").IsChecked=false;Field<CheckBox>("settingsGlow").IsChecked=true;Pump();
  Check(!Field<CheckBox>("connectorVisible").IsChecked.Value&&Field<CheckBox>("connectorGlow").IsChecked.Value,"settings line and glow synchronize with existing inspector controls");
  Field<CheckBox>("connectorVisible").IsChecked=true;Field<CheckBox>("connectorGlow").IsChecked=false;Pump();
  Check(Field<CheckBox>("settingsLine").IsChecked==true&&Field<CheckBox>("settingsGlow").IsChecked==false,"inspector updates settings through the same menu model");
  Field<CheckBox>("settingsLine").IsChecked=false;Call("RestoreHistory",false);Pump();
  Check(Field<CheckBox>("settingsLine").IsChecked==true,"Undo restores menu settings and both entry points");
  Navigate("Menus");Navigate("Settings");Navigate("Menus");Navigate("Settings");
  settingsTabs.SelectedIndex=1;Pump();
  Check(Field<CheckBox>("settingsLine").IsVisible,"reopening settings preserves controls without duplicate parents");
  settingsTabs.SelectedIndex=2;Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Оптимизация Studio")&&
   All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Оптимизация Runtime")&&
   All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Оптимизация модуля · Переводчик"),
   "Optimization tab separates Studio, Runtime, and Translator Module optimization into 3 distinct cards");
  Screenshot(window,Path.Combine(output,"settings-optimization.png"));
  Field<CheckBox>("settingsOptTrayIdle").IsChecked=false;Pump();
  Field<CheckBox>("settingsOptLightOverlay").IsChecked=true;Pump();
  var optSpeed=Field<ComboBox>("settingsOptTrSpeed");
  optSpeed.SelectedValue="fast";Pump();
  var savedOpt=JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath));
  Check(!savedOpt["reduceBackgroundUsage"].GetValue<bool>()&&savedOpt["lightweightRuntimeOverlay"].GetValue<bool>()&&
   savedOpt["translator"]["BackgroundSpeedMode"].ToString()=="fast",
   "Optimization tab persists Studio, Runtime, and Translator speed preferences without mutating project");
  optSpeed.SelectedValue="normal";Pump();
  settingsTabs.SelectedIndex=0;Pump();
  InDialog("Поиск команд",dialog=>{
   var filter=All<TextBox>(dialog).Single();
   filter.Text="Оптимизация";Pump();
   var firstItem=All<ListBox>(dialog).Single().Items.Cast<object>().FirstOrDefault()?.ToString();
   Check(firstItem!=null&&firstItem.Contains("Оптимизация"),"Ctrl+K search finds Optimization tab entry");
   All<Button>(dialog).Single(b=>b.Content?.ToString()=="Перейти").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  });
  Pump();
  Check(settingsTabs.SelectedIndex==2,"Ctrl+K search jumps straight to Settings Optimization tab");
  settingsTabs.SelectedIndex=1;Pump();
  Check(Field<CheckBox>("settingsLine").IsVisible,"Runtime tab shows menu line controls again");
  settingsTabs.SelectedIndex=0;Pump();
  Field<TextBox>("settingsAccent").Text="#BADXYZ";
  bool rejected=false;try{Call("ApplySettingsAccent");}catch(TargetInvocationException e) when(e.InnerException is InvalidOperationException){rejected=true;}
  Check(rejected&&MenuAppearance.Resolve(doc.Settings,Field<MenuNavigator>("menus").Current.Menu).Accent==original.Accent&&
   ColorOf("OrbitAccent")=="#1267A8","invalid accent leaves both applied palettes unchanged");
  Check(StudioTheme.GetHasFieldError(accentField)&&Field<TextBlock>("settingsAccentError").IsVisible&&
   AutomationProperties.GetHelpText(accentField).Contains("#RRGGBB"),"accent validation exposes its inline error");
  double wide=window.Width;
  window.Width=900;Pump();Capture("settings-narrow-error");
  window.Width=wide;Pump();
  accentField.Text="#1267A8";Pump();
  Check(!StudioTheme.GetHasFieldError(accentField)&&!Field<TextBlock>("settingsAccentError").IsVisible,"editing clears the previous validation error");
  Call("Save");var reopened=WorkspaceDocument.Open(doc.FilePath);
  var exported=SettingsDocument.Export(reopened.Settings,true,true)["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["studioAppearance"];
  Check(exported["accent"].GetValue<long>()==Convert.ToInt64("FF"+original.Accent[1..],16)&&exported["lineEnabled"].GetValue<bool>()&&!exported["lineGlow"].GetValue<bool>(),
   "save, reopen and Runtime export preserve independent menu appearance");
  Field<CheckBox>("settingsRuntimeStatus").IsChecked=false;
  var next=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false};next.ArgumentList.Add("--read-preferences");
  using(var process=Process.Start(next)){process.WaitForExit(10000);Check(process.HasExited&&process.ExitCode==0,"a new process restores persisted editor preferences");}
  string invalid=Path.Combine(root,"invalid.json");File.WriteAllText(invalid,"{broken");var bad=StudioPreferences.Load(invalid);
  rejected=false;try{bad.Update(theme:"dark");}catch(IOException){rejected=true;}
  Check(bad.Error!=null&&rejected&&File.ReadAllText(invalid)=="{broken","malformed preference file is reported and preserved");
  string unknown=Path.Combine(root,"unknown.json");File.WriteAllText(unknown,"{\"future\":{\"keep\":12}}");StudioPreferences.Load(unknown).Update(theme:"light");
  Check(JsonNode.Parse(File.ReadAllText(unknown))["future"]["keep"].GetValue<int>()==12,"preference save preserves unknown fields");
  string shared=Path.Combine(root,"shared.json");
  var appearance=StudioPreferences.Load(shared);
  appearance.Update(theme:"dark");
  var anotherWindow=StudioPreferences.Load(shared);
  appearance.Update(theme:"orbital",accent:"#A88BFF");
  anotherWindow.Update(animateRuntime:false);
  var restored=StudioPreferences.Load(shared);
  Check(restored.Theme=="orbital"&&restored.AccentOverride=="#A88BFF"&&!restored.AnimateRuntime,
   "saving animation from a Studio open on Dark preserves the newer Orbital theme and accent on disk");
  var preferences=JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath));
  Check(preferences["futurePreference"].GetValue<int>()==12&&preferences["appearanceVersion"].GetValue<int>()==1&&
   preferences["customPalette"]["schemaVersion"].GetValue<int>()==1&&preferences["customPalette"]["colors"]["accent"].ToString()=="#51C796",
   "atomic preferences retain unknown legacy fields and a versioned independent palette");
  CheckPaletteExchange(root);
  string key=@"Software\Orbinexis Studio\Tests\"+Guid.NewGuid().ToString("N");
  try {
   string executable=Path.GetFullPath("src/Studio/bin/Release/net10.0-windows/Studio.exe");
   string command=StudioStartup.Command(executable,doc.FilePath);
   StudioStartup.Set(command,key);StudioStartup.Set("keep",key,"Other application");
   Check(StudioStartup.Read(key)==command&&command.Contains("--startup --project \""),"autostart writes and reads an exactly quoted command in an isolated registry key");
   StudioStartup.Set(null,key);
   Check(StudioStartup.Read(key)==null&&StudioStartup.Read(key,"Other application")=="keep","disable removes only the owned startup value");
   rejected=false;try{StudioStartup.Command(executable,Path.Combine(root,"missing.json"));}catch(InvalidDataException){rejected=true;}
   Check(rejected,"autostart rejects missing project before changing registry");
  } finally {Registry.CurrentUser.DeleteSubKeyTree(key,false);}
  Call("Save");window.Close();
  Check(File.ReadAllText(layoutFile)==layout,"closing after Studio appearance changes preserves layout file bytes");
  File.WriteAllText(pinsPath,"[]");
  var restarted=new StudioWindow();restarted.Show();Pump();
  Check(((List<string>)typeof(StudioWindow).GetMethod("ReadHomeActions",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(restarted,null)).Count==0,"empty pins survive new Studio window");
  Check(((SolidColorBrush)restarted.Background).Color==Color.FromRgb(18,16,34)&&
   ((SolidColorBrush)restarted.FindResource("OrbitAccent")).Color==Color.FromRgb(18,103,168),"reopened WPF window restores Custom surface and accent");
  Screenshot(restarted,Path.Combine(output,"reopened-studio.png"));restarted.Close();app.Shutdown();
  File.WriteAllText(Path.Combine(output,"contrast.json"),metrics.ToJsonString(new(){WriteIndented=true}));
  Console.WriteLine("Artifacts: "+output);return failures==0?0:1;
 }
 static void CheckPaletteExchange(string root) {
  var file=Path.Combine(root,"palette.json");
  var preferences=JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath));
  WorkspaceDocument.WriteAtomic(file,preferences["customPalette"]);
  var assembly=typeof(StudioTheme).Assembly;
  var type=assembly.GetType("Studio.StudioPalette");
  var parse=type.GetMethod("Parse",BindingFlags.Static|BindingFlags.NonPublic);
  var palette=parse.Invoke(null,[JsonNode.Parse(File.ReadAllText(file))]);
  Check(JsonNode.DeepEquals(preferences["customPalette"],(JsonNode)type.GetMethod("ToJson",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(palette,null)),
   "palette v1 round-trips via the production schema and atomic writer");
  var corrupt=JsonNode.Parse(File.ReadAllText(file));corrupt["schemaVersion"]=2;
  bool rejected=false;
  try {parse.Invoke(null,[corrupt]);}catch(TargetInvocationException ex) when(ex.InnerException is InvalidDataException){rejected=true;}
  Check(rejected&&JsonNode.DeepEquals(preferences,JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))),"an unsupported palette version leaves persisted preferences intact");
  var resolve=assembly.GetType("Studio.StudioPalettes").GetMethod("Resolve",BindingFlags.Static|BindingFlags.NonPublic);
  foreach(bool light in new[]{false,true}) {
   object system=resolve.Invoke(null,["system",null,light]);object expected=resolve.Invoke(null,[light?"light":"dark",null,false]);
   Check(system.Equals(expected),"System palette resolver uses "+(light?"Light":"Dark")+" for the corresponding OS mode");
  }
 }
 static IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject {
  if(root is T match)yield return match;
  for(int index=0;index<VisualTreeHelper.GetChildrenCount(root);index++)
   foreach(var child in All<T>(VisualTreeHelper.GetChild(root,index)))yield return child;
 }
 static double Ratio(string a,string b) {
  double Light(string code) {
   var color=(Color)ColorConverter.ConvertFromString(code);
   double Channel(byte component){double unit=component/255d;return unit<=.04045?unit/12.92:Math.Pow((unit+.055)/1.055,2.4);}
   return .2126*Channel(color.R)+.7152*Channel(color.G)+.0722*Channel(color.B);
  }
  var first=Light(a);var second=Light(b);
  return (Math.Max(first,second)+.05)/(Math.Min(first,second)+.05);
 }
 static void Pump(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
 [StructLayout(LayoutKind.Sequential)]
 struct CursorPoint { public int X,Y; }
 [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint point);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern bool GetKeyboardState([Out] byte[] state);
 [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
 static void PinShortcut(FrameworkElement pin,Key key) {
  // WPF queries the test UI thread's key state. Do not send input to other applications.
  pin.Focus();
  var saved=new byte[256];
  if(!GetKeyboardState(saved))throw new InvalidOperationException("No thread keyboard state");
  try {
   var alt=new byte[256];alt[0x12]=alt[0xa4]=0x80;
   if(!SetKeyboardState(alt))throw new InvalidOperationException("No Alt state");
   pin.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(pin),Environment.TickCount,key){
    RoutedEvent=Keyboard.PreviewKeyDownEvent
   });
  } finally {SetKeyboardState(saved);}
  Pump();
 }
 static void VerifyThemeHighlight(ComboBox themes,string output) {
  GetCursorPos(out var original);
  Window.GetWindow(themes).Activate();
  var hostWin=Window.GetWindow(themes);
  if(hostWin!=null){hostWin.Topmost=true;hostWin.Activate();hostWin.Topmost=false;}
  themes.BringIntoView();Pump();
  themes.Focus();themes.IsDropDownOpen=true;Pump();
  var popup=(Popup)themes.Template.FindName("PART_Popup",themes);
  var panel=(FrameworkElement)popup.Child;
  var light=(ComboBoxItem)themes.ItemContainerGenerator.ContainerFromIndex(3);
  int x=original.X,y=original.Y;
  bool ContrastsWithMenu(ComboBoxItem item) {
   var row=(Border)item.Template.FindName("Row",item);
   return row.BorderThickness.Left>0&&row.BorderBrush is SolidColorBrush outline&&outline.Color.A==255&&
    Ratio(outline.Color.ToString()[3..].Insert(0,"#"),((SolidColorBrush)((Border)panel).Background).Color.ToString()[3..].Insert(0,"#"))>=3;
  }
  try {
   var wait=Stopwatch.StartNew();
   while(!light.IsMouseOver&&wait.ElapsedMilliseconds<1200) {
    var point=light.PointToScreen(new Point(light.ActualWidth/2,light.ActualHeight/2));
    x=(int)Math.Round(point.X);y=(int)Math.Round(point.Y);
    SetCursorPos(x,y);
    Thread.Sleep(20);Mouse.Synchronize();Pump();
   }
   Check(light.IsMouseOver&&ContrastsWithMenu(light)&&themes.SelectedValue.Equals("orbital"),
    $"mouse hover outlines Light without applying the theme (IsMouseOver={light.IsMouseOver})");
   Screenshot(panel,((Border)panel).Background,Path.Combine(output,"theme-light-hover.png"));
   themes.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(themes),Environment.TickCount,Key.Down){RoutedEvent=Keyboard.KeyDownEvent});
   Pump();
   var system=(ComboBoxItem)themes.ItemContainerGenerator.ContainerFromIndex(4);
   Check(system.IsHighlighted&&ContrastsWithMenu(system)&&themes.SelectedValue.Equals("orbital"),
    $"Down arrow outlines the next item without applying the theme (IsHighlighted={system.IsHighlighted})");
  } finally {
   themes.IsDropDownOpen=false;Pump();
   if(GetCursorPos(out var current)&&current.X==x&&current.Y==y)SetCursorPos(original.X,original.Y);
  }
 }
 static void Screenshot(Window window,string path) {
  window.UpdateLayout();
  Screenshot((FrameworkElement)window.Content,window.Background,path);
 }
 static void Screenshot(FrameworkElement content,Brush background,string path) {
  content.UpdateLayout();
  var dpi=VisualTreeHelper.GetDpi(content);
  var bitmap=new RenderTargetBitmap((int)Math.Round(content.ActualWidth*dpi.DpiScaleX),(int)Math.Round(content.ActualHeight*dpi.DpiScaleY),
   dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  var visual=new DrawingVisual();
  using(var drawing=visual.RenderOpen()) {
   drawing.DrawRectangle(background,null,new Rect(content.RenderSize));
   drawing.DrawRectangle(new VisualBrush(content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(content.RenderSize)},
    null,new Rect(content.RenderSize));
  }
  bitmap.Render(visual);
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using var stream=File.Create(path);encoder.Save(stream);
 }
}
