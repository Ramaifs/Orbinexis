using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Studio;

class Program {
 static int failures;
 [STAThread] static int Main() {
  var preferences=Path.Combine(Path.GetTempPath(),"Orbinexis-StudioRegressions-"+Guid.NewGuid().ToString("N"));
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",preferences);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",preferences);
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new StudioWindow();window.Show();
  object Call(string method,params object[] args)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,args);
  T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
  void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
  WorkspaceDocument Fresh(){var d=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine("verification","studio-regressions",Guid.NewGuid().ToString("N")));var f=d.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();for(int i=0;i<f.Count;i++)f[i]["label"]="Sector "+i;Call("Load",d,true);window.UpdateLayout();Pump();Field<ListBox>("sectors").SelectedIndex=1;return d;}
  void Click(string text){var button=Find(window,text);if(button==null){Check(false,"button exists: "+text);return;}button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();Pump();}
  int VisibleCount()=>Field<Canvas>("preview").Children.OfType<Button>().Count();
  // These legacy preview assertions exercise individual connector and halo shapes.
  typeof(StudioWindow).GetField("editorCanvasGuides",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(window,false);
  var creation=Fresh();
  var originalKeys=creation.Settings["appProfiles"][0]["pieKeys"].AsArray().ToJsonString();
  int keyCount=creation.Settings["appProfiles"][0]["pieKeys"].AsArray().Count;
  Click("+ Меню");
  var createdKey=Field<MenuNavigator>("menus").Current.Key;
  Check(creation.Settings["appProfiles"][0]["pieKeys"].AsArray().Count==keyCount+1
   &&createdKey["pieMenus"].AsArray().Count==1&&createdKey["pieMenus"][0]["functions"].AsArray().Count==5,
   "new root menu is selected with a centre and four independent sectors");
  Check(!ProfileRules.Conflicts(creation.Settings).Any(c=>c.StartsWith("Ошибка:")),"new root receives a nonconflicting shortcut");
  var nameField=Field<TextBox>("menuName");nameField.Text="Моё новое меню";Call("EndTextEdit");
  Check(Field<MenuNavigator>("menus").Current.KeyName.StartsWith("Моё новое меню"),"renaming updates tree caption immediately");
  Call("Save");
  var reopened=WorkspaceDocument.Open(creation.FilePath);
  var exportedRoot=SettingsDocument.Export(reopened.Settings,false,true)["appProfiles"][0]["pieKeys"][keyCount];
  Check(exportedRoot["name"].ToString()=="Моё новое меню"&&ProfileRules.NormalizeHotkey(exportedRoot["hotkey"].ToString())==ProfileRules.NormalizeHotkey(createdKey["hotkey"].ToString()),
   "root name and shortcut survive save, reopen and Runtime export");
  Call("RestoreHistory",false);Call("RestoreHistory",false);
  Check(creation.Settings["appProfiles"][0]["pieKeys"].ToJsonString()==originalKeys,"Undo creation and rename restores pre-existing menus");
  Field<TabControl>("propertyTabs").SelectedIndex=0;
  var document=Fresh();var functions=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();Click("+ Сектор");Check(VisibleCount()==functions.Count,"add immediately refreshes radial cards without navigating away");Check(Field<ListBox>("sectors").Items.Count==functions.Count,"add immediately refreshes sector list");
  Call("SelectMenu");window.UpdateLayout();Check(VisibleCount()==functions.Count,"explicit selection refresh repairs stale preview");
  document=Fresh();functions=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();Click("Копировать сектор");Check(VisibleCount()==functions.Count,"copy immediately refreshes radial cards");
  document=Fresh();functions=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();Click("Удалить сектор");Check(VisibleCount()==functions.Count,"delete immediately refreshes radial cards");
  document=Fresh();functions=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();var moved=functions[1];var originalButton=Field<Canvas>("preview").Children.OfType<Button>().First(b=>b.Content?.ToString()=="Sector 1");var previous=(Canvas.GetLeft(originalButton),Canvas.GetTop(originalButton));Click("→");var after=Field<Canvas>("preview").Children.OfType<Button>().First(b=>b.Content?.ToString()=="Sector 1");Check(ReferenceEquals(functions[2],moved),"move changes model order");Check((Canvas.GetLeft(after),Canvas.GetTop(after))!=previous,"move immediately changes card position");Check(Field<TextBox>("label").Text=="Sector 1","move keeps moved sector selected");
  document=Fresh();var edit=Field<TextBox>("label");edit.RaiseEvent(new RoutedEventArgs(UIElement.GotFocusEvent));edit.Text="One";edit.Text="One grouped";edit.Text="One grouped edit";edit.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Call("RestoreHistory",false);Check(Field<TextBox>("label").Text=="Sector 1","one Undo restores entire field edit");
  document=Fresh();edit=Field<TextBox>("label");edit.Focus();Pump();edit.Text="First group";Call("RestoreHistory",false);edit.Text="Second";edit.Text="Second group";Call("RestoreHistory",false);Check(Field<TextBox>("label").Text=="Sector 1","typing after Undo starts a fresh grouped edit while field retains focus");
  document=Fresh();var key=document.Settings["appProfiles"][0]["pieKeys"][0].AsObject();int initial=key["pieMenus"].AsArray().Count;Click("+ Подменю");Field<MenuNavigator>("menus").SelectedIndex=Field<MenuNavigator>("menus").MenuCount-1;Click("Удалить подменю");Check(key["pieMenus"].AsArray().Count==initial,"submenu can be deleted");
  Call("RestoreHistory",false);Check(Field<MenuNavigator>("menus").MenuCount==initial+1,"Undo restores deleted submenu and incoming links");Call("RestoreHistory",true);SettingsDocument.Parse(document.Envelope.ToJsonString());Check(Field<MenuNavigator>("menus").MenuCount==initial,"Redo deletes submenu with valid remaining references");
  document=Fresh();key=document.Settings["appProfiles"][0]["pieKeys"][0].AsObject();var all=key["pieMenus"].AsArray();var main=all[0].AsObject();var newIndex=MenuEditing.CreateSubmenu(key,main,1);MenuEditing.DeleteSubmenu(key,all[1].AsObject());SettingsDocument.Parse(document.Envelope.ToJsonString());Check(main["functions"][1]["params"]["pieMenuNumber"].GetValue<int>()==newIndex-1&&main["functions"][2]["function"].ToString()=="none","deleting middle submenu removes incoming links and remaps higher indices");
  bool rootProtected=false;try{MenuEditing.DeleteSubmenu(key,main);}catch{rootProtected=true;}Check(rootProtected,"root menu cannot be deleted as submenu");
  document=Fresh();functions=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"].AsArray();var unchanged=document.Envelope.ToJsonString();var neighbor=Field<Canvas>("preview").Children.OfType<Button>().First(b=>b.Content?.ToString()=="Sector 2");var neighborPosition=(Canvas.GetLeft(neighbor),Canvas.GetTop(neighbor));
  Call("ShowDragPreview",1,3);PumpFor(180);var shifted=Field<Canvas>("preview").Children.OfType<Button>().First(b=>b.Content?.ToString()=="Sector 2");Check((Canvas.GetLeft(shifted),Canvas.GetTop(shifted))!=neighborPosition,"insertion preview shifts neighboring cards");Check(document.Envelope.ToJsonString()==unchanged,"insertion preview does not mutate document");
  Check(!Field<Canvas>("preview").Children.OfType<Button>().Any(b=>b.Content?.ToString()=="Sector 1"),"dragged sector no longer occupies a menu slot");
  Call("ClearDragPreview");Check(document.Envelope.ToJsonString()==unchanged,"cancelled drag leaves data unchanged");Call("CommitSectorMove",1,3);Check(functions[3]["label"].ToString()=="Sector 1"&&Field<TextBox>("label").Text=="Sector 1","drop inserts sector at target and retains selection");Call("RestoreHistory",false);Check(document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"][1]["label"].ToString()=="Sector 1","one Undo restores entire drag insertion");
  Check(HotkeyCapture.Format(Key.F11,ModifierKeys.Control|ModifierKeys.Alt)=="^!F11"&&HotkeyCapture.Format(Key.LeftCtrl,ModifierKeys.Control)==null,"hotkey capture encodes modifiers and ignores modifier-only presses");
  window.Activate();Pump();Call("BeginHotkeyCapture");window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.F10){RoutedEvent=Keyboard.PreviewKeyDownEvent});Check(Field<TextBox>("hotkey").Text=="F10","hotkey capture updates menu without typing AHK syntax (actual: "+Field<TextBox>("hotkey").Text+")");
  window.Activate();Pump();Call("BeginHotkeyCapture");window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Check(Field<TextBox>("hotkey").Text=="F10","Escape cancels hotkey recording without changing binding (actual: "+Field<TextBox>("hotkey").Text+")");
  var sample=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine("verification","phase5-preview",Guid.NewGuid().ToString("N")));Call("Load",sample,true);Field<ListBox>("sectors").SelectedIndex=1;window.UpdateLayout();Pump();
  var actionBox=Field<ComboBox>("action");var selectionLabel=actionBox.Template.FindName("SelectionLabel",actionBox) as ContentPresenter;Check(selectionLabel?.Content?.ToString()=="Вставить текст","action selector displays user-facing name rather than record internals");
  actionBox.IsDropDownOpen=true;Pump();var popup=actionBox.Template.FindName("PART_Popup",actionBox) as System.Windows.Controls.Primitives.Popup;Check(popup?.IsOpen==true&&popup.Child?.RenderSize.Height>0,"styled action dropdown opens with visible content");actionBox.IsDropDownOpen=false;Pump();
  Screenshot(window,"verification/phase73-preview/studio-workspace.png");Call("ShowDragPreview",1,3);PumpFor(180);Screenshot(window,"verification/phase73-preview/studio-insertion.png");Call("ClearDragPreview");window.Width=1180;window.Height=720;window.UpdateLayout();Pump();Screenshot(window,"verification/phase73-preview/studio-compact.png");
  var previewRect=Field<Canvas>("preview").TransformToAncestor(window).TransformBounds(new Rect(Field<Canvas>("preview").RenderSize));var sectorRect=Field<ListBox>("sectors").TransformToAncestor(window).TransformBounds(new Rect(Field<ListBox>("sectors").RenderSize));Check(!previewRect.IntersectsWith(sectorRect),"compact layout keeps preview and sector list separate");
  Check(ScrollViewer.GetHorizontalScrollBarVisibility(Field<MenuNavigator>("menus"))==ScrollBarVisibility.Disabled&&Field<MenuNavigator>("menus").ActualWidth>=145,"profile tree is wide and does not scroll horizontally");
  Check(System.Windows.Documents.AdornerLayer.GetAdornerLayer(Field<Canvas>("preview"))!=null,"drag ghost has a visible adorner layer");
  var orbitCanvas=Field<Canvas>("preview");
  var intensity=Field<Slider>("directionHighlight");
  var connectorToggle=Field<CheckBox>("connectorVisible");
  var glowToggle=Field<CheckBox>("connectorGlow");
  RadialGradientBrush[] Halos()=>orbitCanvas.Children.OfType<System.Windows.Shapes.Ellipse>()
   .Select(ellipse=>ellipse.Fill).OfType<RadialGradientBrush>().ToArray();
  intensity.Value=0;connectorToggle.IsChecked=true;glowToggle.IsChecked=false;
  Check(Halos().Length==0&&orbitCanvas.Children.OfType<System.Windows.Shapes.Line>().Count()==1,"zero halo leaves the independent connector");
  var stroke=orbitCanvas.Children.OfType<System.Windows.Shapes.Line>().Single();
  var ring=orbitCanvas.Children.OfType<System.Windows.Shapes.Ellipse>().First();
  var hub=new Point(Canvas.GetLeft(ring)+ring.Width/2,Canvas.GetTop(ring)+ring.Height/2);
  var selectedBounds=Field<List<(int Slot,Rect Bounds)>>("previewSlots")[Field<ListBox>("sectors").SelectedIndex].Bounds;
  double edge=Math.Min(Math.Min(Math.Abs(stroke.X2-selectedBounds.Left),Math.Abs(stroke.X2-selectedBounds.Right)),
   Math.Min(Math.Abs(stroke.Y2-selectedBounds.Top),Math.Abs(stroke.Y2-selectedBounds.Bottom)));
  Check(Math.Abs((new Point(stroke.X1,stroke.Y1)-hub).Length-ring.Width/2)<.01&&edge<.01,"preview connector touches ring and card");
  glowToggle.IsChecked=true;
  Check(orbitCanvas.Children.OfType<System.Windows.Shapes.Line>().Count()==3,"glow adds two layers to the connector");
  connectorToggle.IsChecked=false;intensity.Value=12;
  var halos=Halos();
  Check(!orbitCanvas.Children.OfType<System.Windows.Shapes.Line>().Any()&&halos.Length==1
   &&halos[0].GradientStops[0].Color.A==31&&halos[0].GradientStops[^1].Color.A==0,
   "12 percent draws a soft halo with the connector disabled");
  connectorToggle.IsChecked=true;var inspectorTabs=Field<TabControl>("propertyTabs");
  inspectorTabs.SelectedIndex=2;window.UpdateLayout();Pump();
  Screenshot(window,"verification/phase73-preview/studio-orbit.png");
  inspectorTabs.SelectedIndex=0;
  var activeMenu=Field<MenuNavigator>("menus").Current.Menu;
  var orbitSettings=SettingsDocument.Export(sample.Settings,true,true);
  File.WriteAllText("verification/phase73-preview/orbit-fixture.json",orbitSettings.ToJsonString());
  var finalRing=orbitCanvas.Children.OfType<System.Windows.Shapes.Ellipse>().First();
  var fit=(finalRing.Width/2)/(Phase6Features.Number(activeMenu["radius"])+Phase6Features.Number(activeMenu["thickness"]));
  double cx=Canvas.GetLeft(finalRing)+finalRing.Width/2,cy=Canvas.GetTop(finalRing)+finalRing.Height/2;
  File.WriteAllLines("verification/phase73-preview/studio-geometry.csv",new[]{"Index,X,Y,Width,Height"}.Concat(
   Field<List<(int Slot,Rect Bounds)>>("previewSlots").Skip(1).Select(slot=>FormattableString.Invariant(
    $"{slot.Slot},{(slot.Bounds.X-cx)/fit},{(slot.Bounds.Y-cy)/fit},{slot.Bounds.Width/fit},{slot.Bounds.Height/fit}"))));

  Call("ClearDragPreview");
  var slots=Field<List<(int Slot,Rect Bounds)>>("previewSlots").ToArray();
  Call("ShowDragPreview",1,3);
  bool stable=true;
  foreach(int target in new[]{2,3,1,3,2,1}) {
   Call("ShowDragPreview",1,target);
   stable&=slots.SequenceEqual(Field<List<(int Slot,Rect Bounds)>>("previewSlots"));
  }
  Check(stable,"every insertion target retains the same slot geometry throughout a drag");
  Call("ClearDragPreview");
  var toolsButton=Find(window,"Обмен меню");
  var toolPopup=(System.Windows.Controls.Primitives.Popup)toolsButton.Tag;
  double beforeHeight=Field<Canvas>("preview").ActualHeight;
  toolsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();Pump();
  Check(toolPopup.IsOpen&&toolPopup.Child.RenderSize.Height>0&&beforeHeight==Field<Canvas>("preview").ActualHeight,"menu exchange opens visibly without resizing the preview");
  toolPopup.IsOpen=false;
  Check(System.Windows.Documents.AdornerLayer.GetAdornerLayer(Field<Canvas>("preview"))!=null,"preview used for drag feedback has an adorner layer");
  var slider=new Slider{Minimum=0,Maximum=100,Value=30,Width=200};Field<StackPanel>("inspector").Children.Add(slider);window.UpdateLayout();slider.ApplyTemplate();Check(slider.Template.FindName("PART_Track",slider)!=null,"modern slider exposes functional track");
  var selectedSector=Field<ListBox>("sectors").SelectedIndex;
  Click("Диагностика");
  var diagnostics=Field<ContentControl>("secondaryWorkspace");
  bool ChartVisible(string name)=>Descendants(diagnostics).OfType<FrameworkElement>()
   .Any(element=>element.IsVisible&&element.ActualWidth>0&&element.ActualHeight>0&&AutomationProperties.GetName(element)==name);
  Check(Field<DockPanel>("menuWorkspace").Visibility==Visibility.Collapsed&&
   ChartVisible("all RAM")&&ChartVisible("system CPU"),"sidebar diagnostics opens application and system charts");
  Click("Процессор");
  Check(ChartVisible("all CPU")&&!ChartVisible("all RAM")&&ChartVisible("system CPU"),
   "switching the application metric keeps the system chart visible");
  Click("Радиальные меню");
  Check(Field<DockPanel>("menuWorkspace").IsVisible&&Field<ListBox>("sectors").SelectedIndex==selectedSector,"returning to the menu preserves sector selection");
  Click("◐");
  Check(StudioTheme.IsLight&&((SolidColorBrush)window.Background).Color==Color.FromRgb(244,245,247),"theme switch updates shared shell background");
  Screenshot(window,"verification/phase73-preview/studio-light.png");
  Click("◐");
  Check(Find(window,"Оформление меню…")!=null&&Find(window,"Справка")!=null,"appearance and help remain reachable");
  bool VerifyDialog(string title,Action open,Action<Window> verify,bool report=true) {
   Exception error=null;
   bool inspected=false;
   var watch=System.Diagnostics.Stopwatch.StartNew();
   var probe=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
   probe.Tick+=(_,_)=>{
    var child=app.Windows.OfType<Window>().FirstOrDefault(candidate=>candidate.Owner==window&&candidate.IsVisible);
    if(child==null&&watch.Elapsed<TimeSpan.FromSeconds(4))return;
    probe.Stop();
    if(child==null)return;
    try {if(child.Title==title){verify(child);inspected=true;}}
    catch(Exception failure){error=failure;}
    finally {if(child.IsVisible)child.Close();}
   };
   probe.Start();
   try {open();}
   finally {probe.Stop();}
   if(error!=null)throw error;
   if(report)Check(inspected,"opens and closes "+title);
   return inspected;
  }
  VerifyDialog("Цепочки действий · Orbinexis Studio",()=>Call("EditChains"),dialog=>{
   Screenshot(dialog,"verification/phase73-preview/studio-chains.png");
   var tools=Descendants(dialog).OfType<Expander>().FirstOrDefault(e=>e.Header?.ToString()=="Инструменты графа");
   Check(tools is {IsVisible:true,IsEnabled:true},"graph tools expander is reachable on modal open");
   if(tools==null)return;
   tools.IsExpanded=true;
   dialog.UpdateLayout();
   Pump();
   var zoomIn=Find(tools,"+");
   var fit=Find(tools,"Показать граф");
   Check(zoomIn is {IsVisible:true,IsEnabled:true}&&fit is {IsVisible:true,IsEnabled:true},
    "expanding graph tools exposes zoom and fit");
   if(zoomIn==null||fit==null)return;
   var scale=Descendants(dialog).OfType<Canvas>().Where(canvas=>canvas.IsVisible)
    .Select(canvas=>canvas.LayoutTransform).OfType<ScaleTransform>().Single();
   double initial=scale.ScaleX;
   zoomIn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Pump();
   double enlarged=scale.ScaleX;
   fit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Pump();
   Check(enlarged>initial&&scale.ScaleX<enlarged&&scale.ScaleX==scale.ScaleY,
    "zoom enlarges the graph and fit restores a uniform overview");
   Screenshot(dialog,"verification/translation-ui-fix/graph-tools.png");
  });
  MenuVisuals.AssetsRoot=Path.GetFullPath("dist/OrbinexisStudio-Phase7.3");
  var beforeIcon=Field<MenuNavigator>("menus").Current.Menu.ToJsonString();
  VerifyDialog("Библиотека иконок · Orbinexis Studio",()=>Call("EditSectorIcon"),dialog=>{
   var category=Descendants(dialog).OfType<ComboBox>().Single(box=>System.Windows.Automation.AutomationProperties.GetName(box)=="Категория иконок");
   var results=Descendants(dialog).OfType<ListBox>().Single();
   Check(category.Items.Count>1&&results.Items.Count>0&&Find(dialog,"Назначить")?.IsVisible==true,"packaged icons load with categories and an assignment command");
   category.SelectedIndex=1;dialog.UpdateLayout();
   Check(results.Items.Count>0&&results.SelectedItem is string[] row&&row.Length>0,"sector picker uses the same filtered tile grid as the library");
   var resultsFile=Environment.GetEnvironmentVariable("ORBINEXIS_ICON_PICKER_SCREENSHOT");
   if(resultsFile!=null)Screenshot(dialog,resultsFile);
   Find(dialog,"Отмена").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Screenshot(dialog,"verification/phase73-preview/studio-icons.png");
  });
  Check(Field<MenuNavigator>("menus").Current.Menu.ToJsonString()==beforeIcon,"cancelling the sector picker preserves the menu");
  if(Environment.GetCommandLineArgs().Contains("--repeat-dialogs")) {
   using var process=System.Diagnostics.Process.GetCurrentProcess();
   var cycleFile=Environment.GetEnvironmentVariable("ORBINEXIS_CYCLE_METRICS")??"verification/phase73-preview/modal-cycles.csv";
   using var metrics=new StreamWriter(cycleFile);
   metrics.WriteLine("Cycle,WorkingSetBytes,PrivateBytes,Handles");
   var closedDialogs=new List<WeakReference>();
   void Track(Window dialog)=>closedDialogs.Add(new WeakReference(dialog));
   bool cyclesPassed=true;
   for(int cycle=1;cycle<=30;cycle++) {
    cyclesPassed&=VerifyDialog("Цепочки действий · Orbinexis Studio",()=>Call("EditChains"),Track,false);
    cyclesPassed&=VerifyDialog("Библиотека иконок · Orbinexis Studio",()=>Call("EditSectorIcon"),Track,false);
    Pump();process.Refresh();
    metrics.WriteLine(FormattableString.Invariant($"{cycle},{process.WorkingSet64},{process.PrivateMemorySize64},{process.HandleCount}"));
   }
   Check(cyclesPassed,"30 graph and icon dialog cycles return to the editor");
   PumpFor(350);
   GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
   Console.WriteLine($"Closed dialog instances reachable after diagnostic collection: {closedDialogs.Count(reference=>reference.IsAlive)}/{closedDialogs.Count}");
  }
  var nav=Field<MenuNavigator>("menus");var currentKey=nav.Current.Key;var named=MenuNavigator.ForKey(currentKey,nav.Current.ProfileName).ToList();Check(named.Count==currentKey["pieMenus"].AsArray().Count,"shared submenu names cover every menu");
  var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};bool helpChecked=false;timer.Tick+=(_,_)=>{var help=app.Windows.OfType<Window>().FirstOrDefault(w=>w.Title=="Справка Orbinexis Studio");if(help==null)return;helpChecked=true;timer.Stop();help.Close();};timer.Start();Call("ShowHelp");Check(helpChecked,"searchable help opens and closes");
  document=Fresh();
  var snapshot=document.Envelope.ToJsonString();
  double baseWidth=Field<Canvas>("preview").Children.OfType<Button>().First(b=>b.Tag is JsonObject node&&node["label"]?.ToString()=="Sector 1").ActualWidth;
  Call("SetPreviewZoom",1.3);window.UpdateLayout();Pump();
  Check(((ScaleTransform)Field<Canvas>("preview").LayoutTransform).ScaleX==1.3,"manual zoom changes preview transform");
  Click("Подогнать");Check(((ScaleTransform)Field<Canvas>("preview").LayoutTransform).ScaleX==1&&document.Envelope.ToJsonString()==snapshot,"fit restores preview scale without editing the project");
  var rootMenu=document.Settings["appProfiles"][0]["pieKeys"][0]["pieMenus"][0].AsObject();
  var testKey=document.Settings["appProfiles"][0]["pieKeys"][0].AsObject();
  int childMenu=MenuEditing.CreateSubmenu(testKey,rootMenu,1);
  rootMenu["functions"][1]["label"]="Переход теста";rootMenu["functions"][2]["label"]="Команда теста";
  Call("Load",document,true);
  VerifyDialog("Тест меню · Orbinexis Studio",()=>Call("TestMenu"),dialog=>{
   var forward=Find(dialog,"Переход теста");forward.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));dialog.UpdateLayout();Pump();
   Check(Find(dialog,"Назад")!=null,"menu simulation opens a submenu");
   var centerBack=Find(dialog,"←");
   Check(centerBack!=null,"submenu simulation shows its center back arrow");
   if(centerBack!=null&&Environment.GetEnvironmentVariable("ORBINEXIS_CENTER_SCREENSHOT") is {Length:>0} screenshot) {
    var bitmap=new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth),(int)Math.Ceiling(dialog.ActualHeight),96,96,PixelFormats.Pbgra32);
    bitmap.Render(dialog);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
    using var stream=File.Create(screenshot);png.Save(stream);
   }
   centerBack?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));dialog.UpdateLayout();Pump();
   Check(Find(dialog,"Переход теста")!=null,"menu simulation returns to its parent");
   Check(Find(dialog,"←")==null,"root menu has no center back arrow");
   Find(dialog,"Команда теста").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(Field<RuntimeSession>("runtime").Id==0,"simulated selection does not launch Runtime");
  });
  var pageType=typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic);
  void NavigatePage(string name){Call("Navigate",Enum.Parse(pageType,name));window.UpdateLayout();Pump();}
  foreach(var page in new[]{"Chains","Profiles","Templates","Icons","Diagnostics"}) {
   NavigatePage(page);
   Check(Field<ContentControl>("secondaryWorkspace").Content is FrameworkElement
    &&app.Windows.OfType<Window>().All(w=>w==window||!w.IsVisible),"sidebar embeds "+page+" into the Studio window");
   Screenshot(window,"verification/phase73-mechanics/"+page+".png");
   NavigatePage("Menus");
  }
  // Verify StarterProfiles (Clean vs Standard), StudioDistribution (Portable vs Installed & GitHub release parser), and 4-step Onboarding Wizard
  string onboardingProjects=Path.Combine(preferences,"OnboardingProjects");
  var cleanProj=StarterProfiles.CreateCleanProject(onboardingProjects,"CleanTest","Моё меню","!q");
  var standardProj=StarterProfiles.CreateStandardStarterProject(onboardingProjects,"StarterTest","^space");
  Check(File.Exists(cleanProj.FilePath)&&SettingsDocument.Array(cleanProj.Settings,"appProfiles")[0]["pieKeys"].AsArray().Count==1,
   "clean starter creates a valid single-menu studio.json without preset examples");
  Check(File.Exists(standardProj.FilePath)&&SettingsDocument.Array(standardProj.Settings,"appProfiles")[0]["pieKeys"].AsArray().Count==2,
   "standard starter creates neutral Quick Actions and Navigation & Media menus");

  Check(StudioDistribution.DefaultGitHubRepoUrl=="https://github.com/Ramaifs/Orbinexis",
   "StudioDistribution points default GitHub auto-updates to https://github.com/Ramaifs/Orbinexis");
  string ghSample="""{"tag_name":"v3.2.0","html_url":"https://github.com/Ramaifs/Orbinexis/releases/tag/v3.2.0","body":"Release notes","assets":[{"name":"OrbinexisStudio-v3.2.0-Setup.exe","browser_download_url":"https://github.com/Ramaifs/Orbinexis/releases/download/v3.2.0/OrbinexisStudio-v3.2.0-Setup.exe"}]}""";
  var parsedUpdate=StudioDistribution.ParseReleasePayload(ghSample,"https://github.com/Ramaifs/Orbinexis/releases","3.1.0");
  Check(parsedUpdate.HasUpdate&&parsedUpdate.LatestVersion=="3.2.0"&&parsedUpdate.InstallerDownloadUrl.EndsWith("Setup.exe"),
   "release payload parser detects newer GitHub version and extracts single-file Setup.exe asset");
  var currentUpdate=StudioDistribution.ParseReleasePayload(ghSample,"https://github.com/Ramaifs/Orbinexis/releases","3.2.0");
  Check(!currentUpdate.HasUpdate,"release payload parser treats matching version as up to date");

  // Verify v3.1 Translator upgrades: direct Google HTTP, layout detector, blacklist/whitelist, setup wizard & session history
  const BindingFlags internalStatic=BindingFlags.Static|BindingFlags.NonPublic;
  var studioAsm=typeof(StudioWindow).Assembly;
  var svcType=studioAsm.GetType("Studio.TranslatorService",true);
  Check((bool)svcType.GetProperty("DirectAllowed",internalStatic).GetValue(null),
   "direct Google HTTP is enabled by default without hidden env-var gate");
  var singleJson=JsonNode.Parse("""{"sentences":[{"trans":"расписание","orig":"schedule"}],"src":"en","dict":[{"pos":"noun","terms":["расписание","график","план"]}]}""");
  var pairType=studioAsm.GetType("Studio.TranslatorPair",true);
  var enRuPair=Activator.CreateInstance(pairType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,["en","ru"],null);
  var parsedSingle=svcType.GetMethod("ParseGoogleSingle",internalStatic).Invoke(null,[singleJson,enRuPair]);
  var singleSynonyms=(Array)parsedSingle.GetType().GetProperty("Synonyms").GetValue(parsedSingle);
  Check(parsedSingle.GetType().GetProperty("Text").GetValue(parsedSingle).ToString()=="расписание"&&singleSynonyms!=null&&singleSynonyms.Length==1,
   "Google single HTTP parser extracts translation and dictionary synonym groups");

  var layoutType=studioAsm.GetType("Studio.TranslatorLayoutHelper",true);
  var suggestMethod=layoutType.GetMethod("TrySuggestCorrection",internalStatic);
  string Suggest(string input){var s=suggestMethod.Invoke(null,[input]);return s?.GetType().GetProperty("SuggestedText").GetValue(s)?.ToString();}
  Check(Suggest("ghbdtn")=="привет"&&Suggest("rfr ltkf")=="как дела"&&Suggest("[jhjij")=="хорошо"&&Suggest("ntcn")=="тест",
   "layout helper detects Russian text typed in English layout");
  Check(Suggest("руддщ")=="hello"&&Suggest("цщкдв")=="world"&&Suggest("ысрувгду")=="schedule"&&Suggest("еуые")=="test",
   "layout helper detects English text typed in Russian layout");
  Check(Suggest("hello")==null&&Suggest("schedule")==null&&Suggest("привет")==null&&Suggest("переводчик")==null&&Suggest("https://github.com/Ramaifs/Orbinexis")==null,
   "layout helper produces zero false positives on valid English, Russian, and URLs");

  var inputType=studioAsm.GetType("Studio.TranslatorInput",true);
  var watchableProc=inputType.GetMethod("IsProcessWatchable",internalStatic);
  var bl=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"KeePass.exe","cs2"};
  var wl=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"notepad.exe"};
  Check((bool)watchableProc.Invoke(null,["telegram","blacklist",wl,bl])&&
   !(bool)watchableProc.Invoke(null,["KeePass","blacklist",wl,bl])&&
   !(bool)watchableProc.Invoke(null,["cs2.exe","blacklist",wl,bl]),
   "blacklist auto-filter allows general apps and excludes listed processes");
  Check((bool)watchableProc.Invoke(null,["notepad","whitelist",wl,bl])&&
   !(bool)watchableProc.Invoke(null,["chrome","whitelist",wl,bl]),
   "whitelist auto-filter allows only explicitly listed processes");

  var richCheck=inputType.GetMethod("IsRichEditorClassOrProcess",internalStatic);
  Check((bool)richCheck.Invoke(null,["Chrome_WidgetWin_1","Discord"])&&
   (bool)richCheck.Invoke(null,["","Discord.exe"])&&
   (bool)richCheck.Invoke(null,["MozillaWindowClass","firefox"])&&
   !(bool)richCheck.Invoke(null,["Edit","notepad"]),
   "rich-editor detector routes Discord/Chromium/Electron to safe paste replacement and keeps native Notepad on ValuePattern");
  int inputStructSize=(int)inputType.GetProperty("NativeInputByteSize",internalStatic).GetValue(null);
  Check(inputStructSize==40,$"Win32 SendInput x64 NativeInput struct size is exact 40 bytes (actual: {inputStructSize})");

  var wizType=studioAsm.GetType("Studio.TranslatorSetupWizard",true);
  var prefsType=studioAsm.GetType("Studio.TranslatorPreferences",true);
  var basePrefs=Activator.CreateInstance(prefsType);
  var antiCheatPrefs=wizType.GetMethod("ApplyAnswers",internalStatic).Invoke(null,[basePrefs,2,1,1,0]);
  Check((bool)prefsType.GetProperty("LiveScreen").GetValue(antiCheatPrefs)&&
   (bool)prefsType.GetProperty("NoHook").GetValue(antiCheatPrefs)&&
   (string)prefsType.GetProperty("CaptureEngine").GetValue(antiCheatPrefs)=="WGC"&&
   (bool)prefsType.GetProperty("Automatic").GetValue(antiCheatPrefs)&&
   (string)prefsType.GetProperty("AutoAppFilterMode").GetValue(antiCheatPrefs)=="blacklist"&&
   (bool)prefsType.GetProperty("WordLookup").GetValue(antiCheatPrefs)&&
   (string)prefsType.GetProperty("WordLookupKey").GetValue(antiCheatPrefs)=="Ctrl + Alt + D"&&
   (string)prefsType.GetProperty("Provider").GetValue(antiCheatPrefs)=="google-http",
   "setup wizard applies anti-cheat gaming, blacklist auto-typing, word lookup and Google HTTP presets");

  var histType=studioAsm.GetType("Studio.TranslatorHistory",true);
  var hist=Activator.CreateInstance(histType,true);
  var recMethod=histType.GetMethod("Record",BindingFlags.Instance|BindingFlags.NonPublic);
  for(int i=0;i<12;i++)recMethod.Invoke(hist,[$"word{i}",$"слово{i}","EN → RU","Google HTTP",(long)(50+i)]);
  var histItems=(System.Collections.ICollection)histType.GetProperty("Items",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hist);
  Check(histItems.Count==10,"session translation history caps cleanly at 10 most recent entries");

  // Live stabilizer, adaptive contrast, watch zone persistence, and local in-image renderer checks
  var stabType=studioAsm.GetType("Studio.TranslatorLiveStabilizer",true);
  var simMethod=stabType.GetMethod("Similarity",internalStatic);
  Check((double)simMethod.Invoke(null,["Press E to open","Press E to open."])>=0.86&&
   (double)simMethod.Invoke(null,["Hello world","Completely different text"])<0.5,
   "live stabilizer fuzzy similarity absorbs minor OCR jitter and distinguishes real text changes");

  var ocrBlkType=studioAsm.GetType("Studio.TranslatorOcrBlock",true);
  var b1=Activator.CreateInstance(ocrBlkType,[100.0,200.0,220.0,36.0,"Quest title"]);
  var b2=Activator.CreateInstance(ocrBlkType,[104.0,202.0,218.0,36.0,"Quest title."]);
  var b3=Activator.CreateInstance(ocrBlkType,[500.0,40.0,120.0,30.0,"Other"]);
  var ovMethod=stabType.GetMethod("OverlapScore",internalStatic);
  Check((double)ovMethod.Invoke(null,[b1,b2])>=0.60&&(double)ovMethod.Invoke(null,[b1,b3])==0.0,
   "live stabilizer bounding-box overlap matches jittered blocks and separates distinct regions");

  var sampleMethod=stabType.GetMethod("SampleAdaptiveColors",internalStatic);
  var contrastMethod=stabType.GetMethod("ContrastRatio",internalStatic);
  var darkPx=new byte[320*160*4];
  for(int i=0;i<darkPx.Length;i+=4){darkPx[i]=24;darkPx[i+1]=18;darkPx[i+2]=16;darkPx[i+3]=255;}
  var darkColors=sampleMethod.Invoke(null,[darkPx,320,160,320*4,Activator.CreateInstance(ocrBlkType,[40.0,40.0,180.0,30.0,"Dark"])]);
  var darkBg=(Color)darkColors.GetType().GetProperty("Background").GetValue(darkColors);
  var darkFg=(Color)darkColors.GetType().GetProperty("Foreground").GetValue(darkColors);
  Check((double)contrastMethod.Invoke(null,[darkBg,darkFg])>=7.0&&darkFg.R>200,
   "adaptive color sampler picks high-contrast light text on dark game frames");

  var lightPx=new byte[320*160*4];
  for(int i=0;i<lightPx.Length;i+=4){lightPx[i]=245;lightPx[i+1]=242;lightPx[i+2]=240;lightPx[i+3]=255;}
  var lightColors=sampleMethod.Invoke(null,[lightPx,320,160,320*4,Activator.CreateInstance(ocrBlkType,[40.0,40.0,180.0,30.0,"Light"])]);
  var lightBg=(Color)lightColors.GetType().GetProperty("Background").GetValue(lightColors);
  var lightFg=(Color)lightColors.GetType().GetProperty("Foreground").GetValue(lightColors);
  Check((double)contrastMethod.Invoke(null,[lightBg,lightFg])>=7.0&&lightFg.R<60,
   "adaptive color sampler picks high-contrast dark text on bright pages");

  var zoneStoreType=studioAsm.GetType("Studio.LiveZoneStore",true);
  string tmpZoneFile=Path.Combine(Path.GetTempPath(),"orbinexis-live-zones-test.json");
  if(File.Exists(tmpZoneFile))File.Delete(tmpZoneFile);
  var fromPx=stabType.GetMethod("FromPixelRect",internalStatic);
  var toPx=stabType.GetMethod("ToPixelRect",internalStatic);
  var normZone=fromPx.Invoke(null,[new Int32Rect(200,700,800,180),1920,1080]);
  zoneStoreType.GetMethod("Save",internalStatic).Invoke(null,["TestGame.exe",normZone,tmpZoneFile]);
  var loadedZone=zoneStoreType.GetMethod("Load",internalStatic).Invoke(null,["testgame.exe",tmpZoneFile]);
  var backRect=(Int32Rect)toPx.Invoke(null,[loadedZone,1920,1080]);
  Check(loadedZone!=null&&Math.Abs(backRect.X-200)<=2&&Math.Abs(backRect.Width-800)<=2,
   "live watch zone persists per process name and maps cleanly across pixel coordinates");
  zoneStoreType.GetMethod("Clear",internalStatic).Invoke(null,["testgame.exe",tmpZoneFile]);
  Check(zoneStoreType.GetMethod("Load",internalStatic).Invoke(null,["testgame.exe",tmpZoneFile])==null,
   "clearing live watch zone removes process entry cleanly");

  var runtimeType=studioAsm.GetType("Studio.TranslatorRuntime",true);
  var changesZone=runtimeType.GetMethod("ChangesInZone",internalStatic);
  var prevFrame=new byte[200*100*4];
  var nextFrame=new byte[200*100*4];
  nextFrame[5*200*4+10*4]=255; // change outside zone (10,5)
  var watchZone=new Int32Rect(60,40,100,40);
  var emptyDiff=(Int32Rect)changesZone.Invoke(null,[prevFrame,nextFrame,200,100,200*4,(Int32Rect?)watchZone]);
  nextFrame[55*200*4+90*4]=255; // change inside zone (90,55)
  var hitDiff=(Int32Rect)changesZone.Invoke(null,[prevFrame,nextFrame,200,100,200*4,(Int32Rect?)watchZone]);
  Check(emptyDiff.IsEmpty&&!hitDiff.IsEmpty&&hitDiff.X>=watchZone.X&&hitDiff.Y>=watchZone.Y,
   "watch-zone diff ignores background motion outside zone and isolates changes inside zone");

  var rendererType=studioAsm.GetType("Studio.TranslatorImageRenderer",true);
  var screenBlkType=studioAsm.GetType("Studio.ScreenTranslatedBlock",true);
  var synthBmp=BitmapSource.Create(320,160,96,96,PixelFormats.Bgra32,null,darkPx,320*4);
  synthBmp.Freeze();
  var blockArr=Array.CreateInstance(screenBlkType,1);
  blockArr.SetValue(Activator.CreateInstance(screenBlkType,[Activator.CreateInstance(ocrBlkType,[30.0,50.0,220.0,34.0,"Press Start"]),"Нажмите Старт"]),0);
  var renderedPng=(byte[])rendererType.GetMethod("Render",internalStatic).Invoke(null,[synthBmp,blockArr]);
  var ocrType=studioAsm.GetType("Studio.TranslatorOcr",true);
  var decodedRendered=(BitmapImage)ocrType.GetMethod("DecodeImage",internalStatic).Invoke(null,[renderedPng]);
  Check(renderedPng!=null&&renderedPng.Length>400&&decodedRendered.PixelWidth==320&&decodedRendered.PixelHeight==160,
   "local in-image renderer paints translated blocks into a native-resolution PNG without cloud upload");
  object[] enhanceArgs=[renderedPng,0.0];
  var enhancedPng=(byte[])ocrType.GetMethod("EnhanceImageForOcr",internalStatic).Invoke(null,enhanceArgs);
  Check(enhancedPng!=null&&enhancedPng.Length>200&&(double)enhanceArgs[1]>1.0,
   "low-contrast OCR fallback upscales and normalizes small dark frames");

  var scoreOcr=ocrType.GetMethod("ScoreOcrCandidate",internalStatic);
  double ruClean=(double)scoreOcr.Invoke(null,["Главная Шорты Смотреть позже Подписки Сохранить www.youtube.com/shorts/abc Orbinexis","ru"]);
  double enGibberish=(double)scoreOcr.Invoke(null,["rnaBHa9 WopTb1 CMOTPeTb nogxe nenncKM CoxpaHViTb www.youtube.com/shorts/abc Orbinexis","en-US"]);
  Check(ruClean>0&&enGibberish<0&&ruClean>enGibberish+200,
   $"word-quality OCR scorer prefers ru ({ruClean:F1}) over garbled en-US ({enGibberish:F1}) on Russian screens with URLs");
  double enClean=(double)scoreOcr.Invoke(null,["Quest: Ancient Ruins. Press E to open the gate.","en-US"]);
  double ruOnEn=(double)scoreOcr.Invoke(null,["Quest: Ancient Ruins. Press E to open the gate.","ru"]);
  Check(enClean>ruOnEn,"word-quality OCR scorer still prefers en-US on pure English game screens");

  var isTargetLang=ocrType.GetMethod("IsAlreadyTargetLanguage",internalStatic);
  Check((bool)isTargetLang.Invoke(null,["Смотреть позже","ru","ru"])&&
   (bool)isTargetLang.Invoke(null,["www.youtube.com/shorts/demo","ru","ru"])&&
   (bool)isTargetLang.Invoke(null,["164","ru","ru"])&&
   !(bool)isTargetLang.Invoke(null,["Welcome to Orbinexis Studio","ru","ru"]),
   "target-language filter preserves Russian UI, URLs, and numbers while passing English text for translation");

  // Verify 24-block cap is lifted (40 distinct blocks stay intact)
  var manyLines=Array.CreateInstance(ocrBlkType,40);
  for(int mi=0;mi<40;mi++)
   manyLines.SetValue(Activator.CreateInstance(ocrBlkType,[20.0+(mi%4)*260.0,20.0+(mi/4)*80.0,180.0,24.0,$"Block line {mi+1}"]),mi);
  var groupedMany=(Array)ocrType.GetMethod("GroupLinesIntoBlocks",internalStatic).Invoke(null,[manyLines]);
  Check(groupedMany.Length==40,$"GroupLinesIntoBlocks preserves 40 distinct screen blocks without truncating at 24 (actual: {groupedMany.Length})");

  // Verify multi-line grouped block preserves true single-line height (LineHeight) so font size doesn't blow up
  var multiLines=Array.CreateInstance(ocrBlkType,3);
  multiLines.SetValue(Activator.CreateInstance(ocrBlkType,[40.0,100.0,300.0,18.0,"Первая строка"]),0);
  multiLines.SetValue(Activator.CreateInstance(ocrBlkType,[40.0,124.0,300.0,18.0,"Вторая строка"]),1);
  multiLines.SetValue(Activator.CreateInstance(ocrBlkType,[40.0,148.0,260.0,18.0,"Третья строка"]),2);
  var groupedMulti=(Array)ocrType.GetMethod("GroupLinesIntoBlocks",internalStatic).Invoke(null,[multiLines]);
  double multiLineH=(double)ocrBlkType.GetProperty("LineHeight",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(groupedMulti.GetValue(0));
  double multiTotalH=(double)ocrBlkType.GetProperty("Height").GetValue(groupedMulti.GetValue(0));
  Check(groupedMulti.Length==1&&Math.Abs(multiLineH-18.0)<0.5&&multiTotalH>=60.0,
   $"multi-line OCR group keeps true single-line height ({multiLineH:F1} px) instead of total block height ({multiTotalH:F1} px)");

  // Verify same-line horizontal fragments (RU text + inline EN code chips) merge into one line while distant columns stay separate
  var sameRowLines=Array.CreateInstance(ocrBlkType,4);
  sameRowLines.SetValue(Activator.CreateInstance(ocrBlkType,[20.0,300.0,140.0,18.0,"Боковая панель"]),0);
  sameRowLines.SetValue(Activator.CreateInstance(ocrBlkType,[340.0,300.0,90.0,18.0,"Запустите"]),1);
  sameRowLines.SetValue(Activator.CreateInstance(ocrBlkType,[442.0,299.0,160.0,19.0,"Studio.exe"]),2);
  sameRowLines.SetValue(Activator.CreateInstance(ocrBlkType,[614.0,300.0,120.0,18.0,"и проверьте"]),3);
  var groupedSameRow=(Array)ocrType.GetMethod("GroupLinesIntoBlocks",internalStatic).Invoke(null,[sameRowLines]);
  var rowTexts=groupedSameRow.Cast<object>().Select(b=>ocrBlkType.GetProperty("Text").GetValue(b)?.ToString()??"").ToArray();
  Check(groupedSameRow.Length==2&&rowTexts.Contains("Запустите Studio.exe и проверьте")&&rowTexts.Contains("Боковая панель"),
   $"same-line RU+EN fragments merge cleanly into one block while distant sidebar stays separate (got {groupedSameRow.Length}: {string.Join(" | ",rowTexts)})");

  // Verify OCR Latin-digit cleanup repairs ru OCR hallucinations without touching real version numbers or hex hashes
  var cleanOcr=ocrType.GetMethod("CleanOcrLineText",internalStatic);
  string cleaned=(string)cleanOcr.Invoke(null,["Res01veB10ckOver1aps dist/Re1ease-v3.1/ SHA256 D106ACDA Userprofi1e"]);
  Check(cleaned=="ResolveBlockOverlaps dist/Release-v3.1/ SHA256 D106ACDA Userprofile",
   $"OCR text sanitizer repairs mixed-language 1/0 glitches while preserving hashes/versions (actual: '{cleaned}')");

  // Verify smart anti-overlap de-collision shifts colliding same-row and stacked blocks cleanly
  var screenOverlayType=studioAsm.GetType("Studio.TranslatorScreenOverlay",true);
  var resolveOverlap=screenOverlayType.GetMethod("ResolveBlockOverlaps",internalStatic);
  var origRects=new[]{new Rect(100,100,220,24),new Rect(280,100,180,24),new Rect(100,118,220,24)};
  var resolved=(Rect[])resolveOverlap.Invoke(null,[origRects,origRects,1280.0,720.0,4.0]);
  Check(resolved[1].Left>=resolved[0].Right+3&&resolved[2].Top>=resolved[0].Bottom+2,
   $"anti-overlap layout separates same-row ({resolved[0].Right:F0}->{resolved[1].Left:F0}) and stacked ({resolved[0].Bottom:F0}->{resolved[2].Top:F0}) blocks cleanly");

  // Verify Lookupper-style seamless median background + interior text color sampler
  var gamePx=new byte[320*120*4];
  for(int y=0;y<120;y++)for(int x=0;x<320;x++) {
   int p=y*320*4+x*4;
   gamePx[p]=10;gamePx[p+1]=8;gamePx[p+2]=8;gamePx[p+3]=255; // #08080A dark game bg
  }
  // Draw bright warm golden strokes inside block (40..240, 40..76)
  for(int y=46;y<70;y+=3)for(int x=50;x<220;x+=4) {
   int p=y*320*4+x*4;
   gamePx[p]=107;gamePx[p+1]=215;gamePx[p+2]=246;gamePx[p+3]=255; // #F6D76B gold text
  }
  var seamlessMethod=stabType.GetMethod("SampleSeamlessColors",internalStatic);
  var seamlessRes=seamlessMethod.Invoke(null,[gamePx,320,120,320*4,Activator.CreateInstance(ocrBlkType,[40.0,40.0,200.0,36.0,"Good boy"])]);
  var smBg=(Color)seamlessRes.GetType().GetField("Item1").GetValue(seamlessRes);
  var smFg=(Color)seamlessRes.GetType().GetField("Item2").GetValue(seamlessRes);
  Check(smBg.A==255&&smBg.R<=12&&smBg.G<=12&&smBg.B<=14&&smFg.R>=220&&smFg.G>=190,
   $"seamless sampler extracts exact opaque game background (#{smBg.R:X2}{smBg.G:X2}{smBg.B:X2}) and original text color (#{smFg.R:X2}{smFg.G:X2}{smFg.B:X2})");

  bool portableBlocked=false;
  try {
   var portableDist=new StudioDistribution{Mode=StudioDistribution.ModePortable};
   portableDist.DownloadInstallerAsync(parsedUpdate,null,CancellationToken.None).GetAwaiter().GetResult();
  } catch(InvalidOperationException) {portableBlocked=true;}
  Check(portableBlocked,"portable ZIP distribution blocks automatic self-update download");

  Call("PresentUpdateBanner",parsedUpdate);Pump();
  Check(Field<Border>("shellUpdateBanner").Visibility==Visibility.Visible&&
   Field<Button>("shellUpdateAutoBtn").Visibility==Visibility.Collapsed&&
   Field<Button>("shellUpdateGithubBtn").Visibility==Visibility.Visible,
   "portable mode update prompt hides auto-update button and exposes GitHub redirect");

  VerifyDialog("Первоначальная настройка · Orbinexis Studio",()=>Call("OpenOnboardingWizard",false),wiz=>{
   Find(wiz,"Далее").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));wiz.UpdateLayout();Pump();
   Find(wiz,"Далее").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));wiz.UpdateLayout();Pump();
   Find(wiz,"Далее").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));wiz.UpdateLayout();Pump();
   var finishBtn=Find(wiz,"Завершить настройку");
   Check(finishBtn!=null,"onboarding wizard reaches step 4 of 4 and exposes Finish button");
   finishBtn?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));wiz.UpdateLayout();Pump();
  });
  Check(StudioPreferences.Load(StudioPreferences.DefaultPath).OnboardingCompleted,
   "completing onboarding wizard persists onboardingCompleted in settings.json");

  document=Fresh();
  Call("Save");window.Close();app.Shutdown();Console.WriteLine("Failures: "+failures);return failures==0?0:1;
 }
 static IEnumerable<DependencyObject> Descendants(DependencyObject node) {
  foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) {
   yield return child;
   foreach(var descendant in Descendants(child))yield return descendant;
  }
 }
 static void Pump(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
 static void PumpFor(int ms){var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);}
 static void Screenshot(Window window,string path){var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));Directory.CreateDirectory(Path.GetDirectoryName(path));using var stream=File.Create(path);encoder.Save(stream);}
 static Button Find(DependencyObject node,string text){if(node is Button b&&(b.Content?.ToString()==text||System.Windows.Automation.AutomationProperties.GetName(b)==text))return b;if(node is Button{Tag:System.Windows.Controls.Primitives.Popup menu}&&menu.Child!=null){var found=Find(menu.Child,text);if(found!=null)return found;}foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()){var result=Find(child,text);if(result!=null)return result;}return null;}
}
