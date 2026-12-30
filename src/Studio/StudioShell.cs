using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

internal interface IAltShellView {
 void RefreshAll();
 void RefreshRuntimeStatus(bool running,string statusText,string colorKey,string profile);
 void OpenTranslatorModule();
 void OpenSettingsView();
 void DetachSharedControls();
}

public sealed partial class StudioWindow {
 enum StudioPage { Home, Menus, Profiles, Chains, Templates, Icons, Macros, Diagnostics, Settings, Help, Modules }

 static readonly (StudioPage Page,string Title,string Icon)[] destinations=[
  (StudioPage.Home,"Главная","\uE80F"),(StudioPage.Menus,"Радиальные меню","\uE916"),
  (StudioPage.Profiles,"Профили","\uE77B"),(StudioPage.Chains,"Цепочки действий","\uE8C8"),
  (StudioPage.Macros,"Макросы",null),(StudioPage.Templates,"Шаблоны текста",null),
  (StudioPage.Icons,"Библиотека иконок","\uEB9F"),(StudioPage.Modules,"Переводчик","\uE74C"),(StudioPage.Diagnostics,"Диагностика","\uE9D9"),
  (StudioPage.Settings,"Настройки","\uE713"),(StudioPage.Help,"Справка","\uE897")
 ];

 readonly DockPanel menuWorkspace=new();
 readonly ContentControl secondaryWorkspace=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
 readonly Dictionary<StudioPage,(Button Button,TextBlock Label,Border Indicator)> navigation=new();
 Button runtimeStatus,railChangesButton,shellDraftButton;
 TextBlock railChangesLabel,shellDraftText;
 Ellipse shellDraftDot,shellRuntimeDot;
 TextBlock shellRuntimeText;
 readonly Grid railRuntimeState=new();
 readonly Ellipse railRuntimeDot=new(){Width=8,Height=8,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center};
 readonly TextBlock railRuntimeLabel=new(){FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis};
 readonly TextBlock railRuntimeProfile=new(){FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis};
 bool compactRail;
 Grid shellBody;
 Border studioBgLayer;
 DockPanel orbinexisShellRoot;
 ContentControl altShellHost;
 string activeInterfaceMode="orbinexis";
 public StudioModalHost ModalHost {get;private set;}
 public string CurrentInterfaceMode=>activeInterfaceMode;
 internal WorkspaceDocument ActiveDocument=>document;
 internal bool IsDirty=>dirty;
 internal bool IsRuntimeRunning=>runtime.IsRunning;
 internal (bool Running,string Description,string ColorKey,string Profile) ReadRuntimeSummary() {
  var s=ReadRuntimeState();
  return (s.Running,s.Description,s.ColorKey,s.Profile??"");
 }
 internal void InvokeSave()=>Guard(Save);
 internal void InvokeUndoRedo(bool redo)=>Guard(()=>RestoreHistory(redo));
 internal void InvokeToggleRuntime()=>Guard(ToggleRuntimeFromStudio);
 internal void InvokeRestartRuntime()=>Guard(Run);
 internal void InvokeOpenAppearance()=>Guard(EditAppearance);
 internal void EditAltMenu(JsonObject key,JsonObject menu)=>Guard(()=>{
  var choice=MenuNavigator.ForKey(key,key.Parent?.Parent?["name"]?.ToString()??"").First(x=>ReferenceEquals(x.Menu,menu));
  OpenAppearance(MenuAppearanceWindow.Scope.Menu,0,choice);
 });
 internal void EditAltIcon(JsonObject node,int index)=>Guard(()=>ShowIconLibrary(new Sector(node,index)));
 internal void EditAltProfile(int index)=>Guard(()=>EditProfileAt(index));
 internal void SelectAltMenu(JsonObject key,int level) {
  if(key==null||key["pieMenus"]?[level]==menus.Current?.Menu)return;
  if(!menus.Choices.Any(c=>c.Menu==key["pieMenus"][level]))Load(document,false);
  menus.Open(key,level);
 }
 internal void ImportKandoMenus() {
  var chooser=new Microsoft.Win32.OpenFileDialog{Title="Импорт меню Kando",Filter="Меню Kando|*.json"};
  if(KandoImporter.HasDefaultKandoMenus())chooser.InitialDirectory=System.IO.Path.GetDirectoryName(KandoImporter.DefaultKandoMenusPath);
  if(StudioPathPicker.Pick(chooser,this)!=true)return;
  try {
   if(document==null)Load(KandoImporter.CreateProjectFromKando(chooser.FileName,WorkspaceDocument.DefaultProjectsRoot));
   else {
    var prepared=(JsonObject)document.Settings.DeepClone();
    var summary=KandoImporter.ImportIntoSettings(prepared,chooser.FileName);
    if(summary.MenusImported==0)throw new System.IO.InvalidDataException("В файле нет меню Kando.");
    SettingsDocument.Parse(prepared.ToJsonString());
    document.Settings["appProfiles"]=prepared["appProfiles"].DeepClone();
    Load(document,false);MarkDirty();
    status.Text=$"Импортировано меню: {summary.MenusImported}.";
   }
  }catch(Exception error){StudioModalHost.Notify(this,error.Message,"Не удалось импортировать меню");}
 }
 internal void EditAltChains()=>Guard(EditChains);
 internal void SaveAndRunAlt()=>Guard(Run);
 internal void OpenAlternateCommands() {
  var list=new StackPanel{Margin=new Thickness(14)};
  Action run=null;
  void Add(string name,Action action) {
   var button=new Button{Content=name,Margin=new Thickness(2),HorizontalContentAlignment=HorizontalAlignment.Left};
   button.Click+=(_,_)=>{run=action;ModalHost.CloseTop(true);};list.Children.Add(button);
  }
  Add("Редактор",()=>RoutePageToActiveInterface(StudioPage.Menus));
  Add("Профили",InvokeOpenProfilesModal);
  Add("Оформление меню",InvokeOpenAppearance);
  Add("Жесты",()=>RouteLaunchPage(["--gestures"]));
  Add("Цепочки действий",()=>Guard(EditChains));
  Add("Модули · Переводчик",InvokeOpenTranslatorFromAlt);
  Add("Настройки",InvokeOpenSettingsFromAlt);
  if(ModalHost.ShowElement("Команды",list,400,closeOnBackdropClick:true)==true)run?.Invoke();
 }
 internal void InvokeOpenTutorial() {
  string hk=document!=null&&SettingsDocument.Array(document.Settings,"appProfiles").FirstOrDefault() is JsonObject p&&SettingsDocument.Array(p,"pieKeys").FirstOrDefault() is JsonObject k
   ?HotkeyText.Display(k["hotkey"]?.ToString()??"^space"):"Ctrl + Space";
  StudioTutorialOverlay.Show(this,hk,()=>OpenOnboardingWizard());
 }
 internal UIElement AcquireSharedSettingsPage() {
  var page=BuildSettingsPage();
  if(ReferenceEquals(secondaryWorkspace.Content,page))secondaryWorkspace.Content=null;
  if(page is FrameworkElement fe&&fe.Parent is ContentControl cc)cc.Content=null;
  if(page is FrameworkElement fe2&&fe2.Parent is Decorator dec)dec.Child=null;
  if(page is FrameworkElement fe3&&fe3.Parent is Panel panel)panel.Children.Remove(fe3);
  AltShellControls.SettingsLayout(settingsTabs,activeInterfaceMode);
  RefreshStudioSettings();
  return page;
 }
 internal UIElement BuildTranslatorModuleView()=>BuildModulesPage();
 internal void InvokeOpenSettingsFromAlt() {
  if(activeInterfaceMode!="orbinexis"&&altShellHost?.Content is IAltShellView alt){alt.OpenSettingsView();return;}
  Navigate(StudioPage.Settings);
 }
 internal void InvokeOpenTranslatorFromAlt() {
  if(activeInterfaceMode!="orbinexis"&&altShellHost?.Content is IAltShellView alt){alt.OpenTranslatorModule();return;}
  Navigate(StudioPage.Modules);
 }
 void RoutePageToActiveInterface(StudioPage page) {
  if(activeInterfaceMode!="orbinexis"&&altShellHost?.Content is IAltShellView alt) {
   if(page==StudioPage.Modules){alt.OpenTranslatorModule();return;}
   if(page==StudioPage.Settings){alt.OpenSettingsView();return;}
   if(page==StudioPage.Macros&&document!=null){
    var gestures=BuildMacrosPage();
    if(alt is KandoShellView k)k.OpenGestures(gestures);
    if(alt is AutoHotPieShellView a)a.OpenGestures(gestures);
    return;
   }
   if(page==StudioPage.Menus){
    if(alt is KandoShellView k)k.OpenEditor();
    if(alt is AutoHotPieShellView a)a.OpenEditor();
   }
   if(page==StudioPage.Profiles)InvokeOpenProfilesModal();
   if(page==StudioPage.Chains)Guard(EditChains);
   if(page==StudioPage.Templates)Guard(EditTemplates);
   return;
  }
  Navigate(page);
 }
 internal void InvokeOpenProfilesModal()=>Guard(()=>{EditProfiles();(altShellHost?.Content as IAltShellView)?.RefreshAll();});
 internal void InvokeOpenMenuTest(JsonObject key,JsonObject menu) {
  if(document==null||key==null||menu==null)return;
  StudioModalHost.Show(this,new MenuTestWindow(document.Settings,key,menu,System.IO.Path.GetDirectoryName(document.FilePath),true){Owner=this});
 }
 internal void InvokeMarkDirty()=>MarkDirty();
 internal void SetStatusMessage(string text){status.Text=text;}

 public void ApplyInterfaceMode(string mode) {
  string target=mode is "kando" or "autohotpie"?mode:"orbinexis";
  if(target!="orbinexis"&&activeInterfaceMode=="orbinexis")ReleaseWorkspace(true);
  if(altShellHost?.Content is IAltShellView prevAlt)prevAlt.DetachSharedControls();
  activeInterfaceMode=target;
  try{StudioPreferences.Current.UpdateInterfaceMode(target);}catch{}
  if(orbinexisShellRoot==null||altShellHost==null)return;
  if(target=="orbinexis") {
   AltShellControls.SettingsLayout(settingsTabs,target);
   altShellHost.Content=null;
   altShellHost.Visibility=Visibility.Collapsed;
   orbinexisShellRoot.Visibility=Visibility.Visible;
   if(document!=null){Load(document,false);}
   if(currentPage==StudioPage.Settings)secondaryWorkspace.Content=AcquireSharedSettingsPage();
   RefreshStudioSettings();
   return;
  }
  if(ReferenceEquals(secondaryWorkspace.Content,settingsPage))secondaryWorkspace.Content=null;
  orbinexisShellRoot.Visibility=Visibility.Collapsed;
  IAltShellView nextAlt=target=="kando"?new KandoShellView(this):new AutoHotPieShellView(this);
  altShellHost.Content=nextAlt;
  altShellHost.Visibility=Visibility.Visible;
  var summary=ReadRuntimeSummary();
  nextAlt.RefreshRuntimeStatus(summary.Running,summary.Description,summary.ColorKey,summary.Profile);
 }
 Action refreshEditorRail;
 StudioPage currentPage;
 WorkspaceEditorWindow workspaceEditor;
 Action applyWorkspace;
 void ReleaseWorkspace(bool apply) {
  if(workspaceEditor==null)return;
  if(apply){workspaceEditor.ApplyPending?.Invoke();applyWorkspace?.Invoke();}
  var editor=workspaceEditor;workspaceEditor=null;applyWorkspace=null;
  secondaryWorkspace.Content=null;editor.Completion=null;editor.Close();
 }
 void PresentWorkspace(WorkspaceEditorWindow editor,Action apply=null) {
  workspaceEditor=editor;applyWorkspace=apply;
  var content=(FrameworkElement)editor.Content;editor.Content=null;
  content.MinWidth=0;content.MinHeight=0;StudioV31Theme.AlignWorkspaceHeader(content);
  editor.Completion=accepted=>Guard(()=>{
   if(accepted){editor.ApplyPending?.Invoke();applyWorkspace?.Invoke();}
   ReleaseWorkspace(false);Navigate(StudioPage.Menus);
  });
  secondaryWorkspace.Content=content;content.UpdateLayout();
  if(editor is ChainWindow chain)Dispatcher.BeginInvoke(new Action(chain.FitWorkspace));
 }
 void OpenWorkspacePage(StudioPage page,int index,string chainId) {
  switch(page) {
   case StudioPage.Chains: OpenChainsWorkspace(chainId);break;
   case StudioPage.Profiles: OpenProfilesWorkspace(index);break;
   case StudioPage.Icons:
    if(document==null||sectors.SelectedItem is not Sector selected)throw new InvalidOperationException("Сначала выберите сектор.");
    ShowIconLibrary(selected,true);break;
   case StudioPage.Templates: OpenTemplatesWorkspace(index);break;
   case StudioPage.Diagnostics: BuildPerformance(true);break;
  }
 }

 DockPanel BuildShell() {
  UseLayoutRounding=true;
  var root=new DockPanel{Background=Brushes.Transparent};
  orbinexisShellRoot=root;
  studioBgLayer=new Border{IsHitTestVisible=false,Visibility=Visibility.Collapsed};
  altShellHost=new ContentControl{Visibility=Visibility.Collapsed,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
  var shellContentHost=new Grid();
  shellContentHost.Children.Add(studioBgLayer);
  shellContentHost.Children.Add(root);
  shellContentHost.Children.Add(altShellHost);
  var modalLayer=new Grid{Name="StudioModalHostLayer",Visibility=Visibility.Collapsed};
  var shellFrame=new Grid();
  shellFrame.Children.Add(shellContentHost);
  shellFrame.Children.Add(modalLayer);
  ModalHost=new StudioModalHost(this,shellContentHost,modalLayer);
  Content=new System.Windows.Documents.AdornerDecorator{Child=shellFrame};

  var top=new DockPanel{MinHeight=56,Margin=new Thickness(22,0,22,0)};
  var topSurface=ShellBar(top,Dock.Top);
  root.Children.Add(topSurface);
  root.Children.Add(BuildUpdateBanner());
  var brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var orbit=new System.Windows.Shapes.Path{
   Data=Geometry.Parse("M 19,5 A 11,11 0 1 0 22,14 M 16,13 A 3,3 0 1 1 10,13 A 3,3 0 1 1 16,13 M 15,11 L 23,3 M 22,3 L 24,3"),
   StrokeThickness=1.6,Width=26,Height=26,Margin=new Thickness(0,0,8,0)
  };
  orbit.SetResourceReference(Shape.StrokeProperty,"OrbitControlFocus");
  brand.Children.Add(orbit);
  var brandLabel=new TextBlock{FontFamily=new FontFamily("Segoe UI Variable Text"),FontSize=16,VerticalAlignment=VerticalAlignment.Center};
  brandLabel.Inlines.Add(new System.Windows.Documents.Run("Orbinexis"){FontWeight=FontWeights.SemiBold});
  var studioLabel=new System.Windows.Documents.Run(" Studio"){FontWeight=FontWeights.Normal};studioLabel.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty,"OrbitMuted");brandLabel.Inlines.Add(studioLabel);brand.Children.Add(brandLabel);
  top.Children.Add(brand);
  var commands=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,5,0,0)};
  top.Children.Add(commands);
  var search=Command(commands,"",OpenCommandPalette);
  var searchRow=new DockPanel{MinWidth=290};
  var searchIcon=SearchIcon();searchIcon.Margin=new Thickness(0,0,8,0);searchIcon.VerticalAlignment=VerticalAlignment.Center;
  DockPanel.SetDock(searchIcon,Dock.Left);searchRow.Children.Add(searchIcon);
  var kbdText=new TextBlock{Text="Ctrl K",FontSize=11,FontFamily=new FontFamily("Consolas")};
  kbdText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var kbdChip=new Border{CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),Padding=new Thickness(6,1,6,1),Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,Child=kbdText};
  kbdChip.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  kbdChip.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(kbdChip,Dock.Right);searchRow.Children.Add(kbdChip);
  var searchHint=new TextBlock{Text="Найти команду или настройку",FontSize=12.5,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
  searchHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  searchRow.Children.Add(searchHint);
  search.Content=searchRow;
  search.Padding=new Thickness(10,5,8,5);
  search.SetResourceReference(BackgroundProperty,"OrbitBackground");
  search.SetResourceReference(BorderBrushProperty,"OrbitStroke");
  search.ToolTip="Поиск команд · Ctrl + K";
  AutomationProperties.SetName(search,"Поиск команд");
  var draftRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  shellDraftDot=new Ellipse{Width=7,Height=7,Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
  shellDraftDot.SetResourceReference(Shape.FillProperty,"OrbitMuted");
  shellDraftText=new TextBlock{Text="Без проекта",FontSize=12.5,VerticalAlignment=VerticalAlignment.Center};
  shellDraftText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  draftRow.Children.Add(shellDraftDot);draftRow.Children.Add(shellDraftText);
  shellDraftButton=Command(commands,"",OpenChangesDialog);
  shellDraftButton.SetResourceReference(StyleProperty,"OrbitGhostButton");
  shellDraftButton.Content=draftRow;
  shellDraftButton.IsEnabled=false;
  shellDraftButton.ToolTip="Состояние черновика и история изменений";
  AutomationProperties.SetName(shellDraftButton,"Состояние черновика");
  var runtimeTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  void UpdateRuntimeTimer() {
   if(!IsLoaded)return;
   runtimeTimer.Interval=StudioPreferences.Current.ReduceBackgroundUsage&&(!IsVisible||WindowState==WindowState.Minimized)
    ?TimeSpan.FromSeconds(5):TimeSpan.FromSeconds(1);
  }
  runtimeTimer.Tick+=(_,_)=>{UpdateRuntimeTimer();RefreshRuntimePresentation();};
  Loaded+=(_,_)=>{UpdateRuntimeTimer();RefreshRuntimePresentation();runtimeTimer.Start();};
  StateChanged+=(_,_)=>{
   UpdateRuntimeTimer();
   if(WindowState==WindowState.Minimized) {
    if(StudioPreferences.Current.AutoTrimIconCache)MenuVisuals.ClearPreviewCache();
    if(StudioPreferences.Current.ReduceBackgroundUsage){GC.Collect(1,GCCollectionMode.Optimized,false);TranslatorRuntime.TrimWorkingSet();}
   }
  };
  IsVisibleChanged+=(_,_)=>{
   UpdateRuntimeTimer();
   if(!IsVisible) {
    if(StudioPreferences.Current.AutoTrimIconCache)MenuVisuals.ClearPreviewCache();
    if(StudioPreferences.Current.ReduceBackgroundUsage){GC.Collect(1,GCCollectionMode.Optimized,false);TranslatorRuntime.TrimWorkingSet();}
   }
  };
  Closed+=(_,_)=>runtimeTimer.Stop();
  var theme=Command(commands,"◐",()=>{StudioTheme.Toggle(this);RefreshCanvasBackdrop();});
  theme.SetResourceReference(StyleProperty,"OrbitIconButton");
  theme.ToolTip="Переключить тему Studio";
  AutomationProperties.SetName(theme,"Переключить тему Studio");
  save.Margin=run.Margin=new Thickness(0,0,6,6);
  save.ToolTip="Сохранить проект на диск · Ctrl+S (не перезапускает Runtime)";
  var runRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  shellRuntimeDot=new Ellipse{Width=7,Height=7,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
  shellRuntimeDot.SetResourceReference(Shape.FillProperty,"OrbitMuted");
  shellRuntimeText=new TextBlock{Text="Запустить меню",VerticalAlignment=VerticalAlignment.Center};
  runRow.Children.Add(shellRuntimeDot);runRow.Children.Add(shellRuntimeText);
  run.Content=runRow;
  AutomationProperties.SetName(run,"Запустить меню");
  commands.Children.Add(run);
  save.Visibility=Visibility.Collapsed;
  theme.Visibility=Visibility.Collapsed;
  top.SizeChanged+=(_,e)=>{
   search.Visibility=e.NewSize.Width>=1000?Visibility.Visible:Visibility.Collapsed;
   shellDraftButton.Visibility=e.NewSize.Width>=780?Visibility.Visible:Visibility.Collapsed;
  };
  save.Click+=(_,_)=>Guard(Save);
  run.Click+=(_,_)=>Guard(Run);

  var footer=new DockPanel{Margin=new Thickness(14,6,14,6)};
  root.Children.Add(ShellBar(footer,Dock.Bottom));
  project.Margin=new Thickness(0,0,16,0);
  project.MaxWidth=220;project.FontSize=12;
  project.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("Text"){Source=project});
  project.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  footer.Children.Add(project);
  status.FontSize=12;status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
  status.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("Text"){Source=status});
  footer.Children.Add(status);

  var links=new StackPanel{Margin=new Thickness(8,8,8,6)};
  var railGrid=new Grid();
  railGrid.RowDefinitions.Add(new());
  railGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var categoryScroll=InspectorScroll(links);
  categoryScroll.Name="NavigationCategories";
  railGrid.Children.Add(categoryScroll);
  var runtimePanel=new StackPanel{Margin=new Thickness(8,6,8,6)};
  var changesRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var changesIconPath=new System.Windows.Shapes.Path{
   Data=Geometry.Parse("M12 8 V12 L15 14 M3 12 A9 9 0 1 0 6 5.6 L3 8 M3 3 V8 H8"),
   StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
  };
  changesIconPath.SetResourceReference(Shape.StrokeProperty,"OrbitMuted");
  var changesCanvas=new Canvas{Width=24,Height=24};changesCanvas.Children.Add(changesIconPath);
  changesRow.Children.Add(new Viewbox{Width=15,Height=15,Margin=new Thickness(2,0,9,0),VerticalAlignment=VerticalAlignment.Center,Child=changesCanvas,IsHitTestVisible=false});
  railChangesLabel=new TextBlock{Text="Изменения",FontSize=12.5,VerticalAlignment=VerticalAlignment.Center};
  railChangesLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  changesRow.Children.Add(railChangesLabel);
  railChangesButton=Command(runtimePanel,"",OpenChangesDialog);
  railChangesButton.Content=changesRow;
  railChangesButton.Margin=new Thickness(0,0,0,4);
  railChangesButton.MinHeight=32;
  railChangesButton.Padding=new Thickness(6,4,6,4);
  railChangesButton.BorderThickness=new Thickness(0);
  railChangesButton.Background=Brushes.Transparent;
  railChangesButton.HorizontalContentAlignment=HorizontalAlignment.Left;
  railChangesButton.ToolTip="Сравнить черновик, сохранённый проект и историю";
  AutomationProperties.SetName(railChangesButton,"Изменения проекта");
  var changesSep=new Border{Height=1,Margin=new Thickness(2,0,2,4)};
  changesSep.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  runtimePanel.Children.Add(changesSep);
  var runtimeBlock=ShellBar(runtimePanel,Dock.Bottom);
  runtimeBlock.BorderThickness=new Thickness(0,1,0,0);
  Grid.SetRow(runtimeBlock,1);
  railGrid.Children.Add(runtimeBlock);
  railRuntimeState.Margin=new Thickness(5,3,5,6);
  runtimePanel.Children.Add(railRuntimeState);
  runtimeStatus=Command(runtimePanel,"Runtime",ToggleRuntimeFromStudio);
  ToolTipService.SetShowsToolTipOnKeyboardFocus(runtimeStatus,true);
  runtimeStatus.HorizontalContentAlignment=HorizontalAlignment.Center;
  runtimeStatus.Margin=new Thickness(0);
  runtimeStatus.MinHeight=44;
  runtimeStatus.Padding=new Thickness(6,4,6,4);
  runtimeStatus.BorderThickness=new Thickness(0);
  runtimeStatus.SetResourceReference(BackgroundProperty,"OrbitControl");
  railRuntimeState.ColumnDefinitions.Add(new(){Width=new GridLength(20)});
  railRuntimeState.ColumnDefinitions.Add(new());
  railRuntimeState.Children.Add(railRuntimeDot);
  var runtimeLabels=new StackPanel();
  runtimeLabels.Children.Add(railRuntimeLabel);
  railRuntimeProfile.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  runtimeLabels.Children.Add(railRuntimeProfile);
  Grid.SetColumn(runtimeLabels,1);
  railRuntimeState.Children.Add(runtimeLabels);
  var rail=ShellBar(railGrid,Dock.Left);
  rail.BorderThickness=new Thickness(0,0,1,0);
  root.Children.Add(rail);
  var categories=new List<(TextBlock Heading,Border Divider)>();
  foreach(var destination in destinations) {
   string group=destination.Page switch {
    StudioPage.Menus=>"РАБОЧАЯ ОБЛАСТЬ",StudioPage.Templates=>"РЕСУРСЫ",StudioPage.Modules=>"МОДУЛИ",StudioPage.Diagnostics=>"СИСТЕМА",_=>null
   };
   if(group!=null) {
    var heading=new TextBlock{Text=group,FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(8,10,0,4),Opacity=0.78};
    heading.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    var divider=new Border{
     Height=1,Margin=new Thickness(8,5,8,5),SnapsToDevicePixels=true,IsHitTestVisible=false
    };
    divider.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
    links.Children.Add(heading);links.Children.Add(divider);
    categories.Add((heading,divider));
   }
   var row=new DockPanel();
   var indicator=new Border{Width=3,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,1,8,1)};
   row.Children.Add(indicator);
   row.Children.Add(NavigationIcon(destination.Page,destination.Icon));
   var caption=new TextBlock{Text=destination.Title,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
   row.Children.Add(caption);
   var button=new Button{Content=row,ToolTip=destination.Title};
   if(destination.Page==StudioPage.Modules)button.Opacity=StudioPreferences.Current.Translator.Enabled?1:.4;
   button.SetResourceReference(StyleProperty,"OrbitNavigationButton");
   AutomationProperties.SetName(button,destination.Title);
   button.Click+=(_,_)=>Guard(()=>Navigate(destination.Page));
   links.Children.Add(button);
   navigation.Add(destination.Page,(button,caption,indicator));
   if(destination.Page==StudioPage.Chains)button.Visibility=Visibility.Collapsed;
  }
  var routeButtons=destinations.Where(item=>item.Page!=StudioPage.Chains).Select(destination=>navigation[destination.Page].Button).ToArray();
  links.PreviewKeyDown+=(_,eventArgs)=>{
   int selected=Array.IndexOf(routeButtons,Keyboard.FocusedElement as Button);
   if(selected<0||Keyboard.Modifiers!=ModifierKeys.None)return;
   int index=eventArgs.Key switch {
    Key.Up=>Math.Max(0,selected-1),Key.Down=>Math.Min(routeButtons.Length-1,selected+1),
    Key.Home=>0,Key.End=>routeButtons.Length-1,_=>-1
   };
   if(index<0)return;
   eventArgs.Handled=true;
   routeButtons[index].Focus();routeButtons[index].BringIntoView();
  };
  void AdaptRail(double width) {
   compactRail=width<1025||currentPage==StudioPage.Menus;
   rail.Width=compactRail?68:218;
   if(shellBody!=null){double pad=currentPage==StudioPage.Menus?18:Math.Clamp(width*.021,16,36);shellBody.Margin=new Thickness(pad,0,pad,12);}
   var visibility=compactRail?Visibility.Collapsed:Visibility.Visible;
   links.Margin=compactRail?new Thickness(4,8,4,6):new Thickness(8,8,8,6);
   foreach(var entry in navigation.Values) {
    entry.Label.Visibility=visibility;
    entry.Button.Padding=compactRail?new Thickness(2,7,0,7):new Thickness(10,8,10,8);
    entry.Button.HorizontalContentAlignment=compactRail?HorizontalAlignment.Center:HorizontalAlignment.Stretch;
    entry.Indicator.Margin=compactRail?new Thickness(0,1,4,1):new Thickness(0,1,8,1);
   }
   foreach(var (heading,divider) in categories) {
    heading.Visibility=visibility;
    divider.Visibility=compactRail?Visibility.Visible:Visibility.Collapsed;
   }
   if(railChangesLabel!=null)railChangesLabel.Visibility=visibility;
   if(railChangesButton!=null) {
    railChangesButton.HorizontalContentAlignment=compactRail?HorizontalAlignment.Center:HorizontalAlignment.Left;
    railChangesButton.IsEnabled=document!=null;
   }
   RefreshRailRuntimeStatus();
  }
  SizeChanged+=(_,eventArgs)=>AdaptRail(eventArgs.NewSize.Width);
  refreshEditorRail=()=>AdaptRail(IsLoaded?ActualWidth:Width);
  refreshEditorRail();

  var main=shellBody=new Grid{Margin=new Thickness(27,0,27,12)};
  root.Children.Add(main);
  var backdrop=new InterfaceBackdrop{IsHitTestVisible=false};main.Children.Add(backdrop);
  void RefreshBackdrop(){backdrop.Visibility=currentPage==StudioPage.Modules?Visibility.Collapsed:Visibility.Visible;backdrop.InvalidateVisual();}
  main.LayoutUpdated+=(_,_)=>{var visibility=currentPage==StudioPage.Modules?Visibility.Collapsed:Visibility.Visible;if(backdrop.Visibility!=visibility)backdrop.Visibility=visibility;};
  StudioTheme.Changed+=RefreshBackdrop;Closed+=(_,_)=>StudioTheme.Changed-=RefreshBackdrop;
  main.Children.Add(menuWorkspace);main.Children.Add(secondaryWorkspace);
  RefreshStudioBackground();
  Navigate(StudioPage.Menus);
  return menuWorkspace;
 }

 void RefreshStudioBackground() {
  if(studioBgLayer==null)return;
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  var bmp=ImageCropWindow.LoadImageNoLock(prefs.BackgroundImage);
  if(bmp==null) {
   studioBgLayer.Background=null;
   studioBgLayer.Visibility=Visibility.Collapsed;
   return;
  }
  var brush=new ImageBrush(bmp){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center};
  RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);
  brush.Freeze();
  studioBgLayer.Background=brush;
  studioBgLayer.Opacity=prefs.BackgroundOpacity;
  studioBgLayer.Visibility=Visibility.Visible;
 }

 static UIElement RuntimeActionGlyph(bool active) {
  var canvas=new Canvas{Width=24,Height=24};
  var ring=new Ellipse{Width=19,Height=19,StrokeThickness=1.7};
  ring.SetResourceReference(Shape.StrokeProperty,active?"OrbitError":"OrbitRuntimeActive");
  Canvas.SetLeft(ring,2.5);Canvas.SetTop(ring,2.5);
  canvas.Children.Add(ring);
  if(active) {
   var inner=new Rectangle{Width=7.5,Height=7.5,RadiusX=2,RadiusY=2};
   inner.SetResourceReference(Shape.FillProperty,"OrbitError");
   Canvas.SetLeft(inner,8.25);Canvas.SetTop(inner,8.25);
   canvas.Children.Add(inner);
  } else {
   var play=new Path{Data=Geometry.Parse("M10 8.2 L16.4 12 L10 15.8 Z")};
   play.SetResourceReference(Shape.FillProperty,"OrbitRuntimeActive");
   canvas.Children.Add(play);
  }
  return new Viewbox{Width=17,Height=17,Child=canvas,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
 }

 UIElement NavigationIcon(StudioPage page,string glyph) {
  string data=page switch {
   StudioPage.Home=>"M3 10 L12 3 L21 10 V21 H15 V14 H9 V21 H3 Z",
   StudioPage.Menus=>"M12 3 V12 H21 A9 9 0 1 1 12 3 M15 3 A7 7 0 0 1 21 9 H15 Z",
   StudioPage.Profiles=>"M8 7 A4 4 0 1 0 16 7 A4 4 0 1 0 8 7 M4 21 V19 A8 6 0 0 1 20 19 V21",
   StudioPage.Chains=>"M4 4 H10 V10 H4 Z M14 14 H20 V20 H14 Z M7 10 V17 H14",
   StudioPage.Macros=>"M4 3 L10 20 L12 13 L20 10 Z M16 3 V7 M14 5 H19",
   StudioPage.Templates=>"M5 3 H15 L20 8 V21 H5 Z M15 3 V8 H20 M8 12 H16 M8 16 H16",
   StudioPage.Icons=>"M3 3 H9 V9 H3 Z M15 3 H21 V9 H15 Z M3 15 H9 V21 H3 Z M15 15 H21 V21 H15 Z",
   StudioPage.Modules=>"M3 6 H14 M8 3 V6 M5 6 C5 10 8 13 12 15 M12 6 C11 10 8 13 4 15 M13 21 L17 11 L21 21 M14 18 H20",
   StudioPage.Diagnostics=>"M2 12 H6 L9 5 L13 19 L17 9 L19 12 H22",
   StudioPage.Settings=>"M3 6 H21 M3 12 H21 M3 18 H21 M8 3 V9 M16 9 V15 M10 15 V21",
   _=>"M12 3 A9 9 0 1 0 12 21 A9 9 0 1 0 12 3 M9 9 A3 3 0 0 1 15 9 C15 11 12 11 12 14 M12 17 V18"
  };
  var icon=new Path{Data=Geometry.Parse(data),StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
  icon.SetBinding(Shape.StrokeProperty,new Binding("Foreground"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(Button),1)});
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(icon);
  var iconBox=new Viewbox{Width=18,Height=18,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,Child=canvas};
  return new Border{Width=24,Child=iconBox};
 }

 void RefreshRailRuntimeStatus()=>RenderRailRuntime(ReadRuntimeState());
 void RenderRailRuntime(RuntimeState runtimeState) {
  if(runtimeStatus==null)return;
  bool active=runtimeState.Running;
  var state=runtimeState.Description;
  var command=active?"Остановить Runtime":"Запустить Runtime";
  bool showState=StudioPreferences.Current.ShowRuntimeStatus;
  string profile=showState?runtimeState.Profile:null;
  railRuntimeState.Visibility=showState?Visibility.Visible:Visibility.Collapsed;
  if(showState) {
   railRuntimeState.ColumnDefinitions[0].Width=compactRail?new GridLength(1,GridUnitType.Star):new GridLength(20);
   railRuntimeState.ColumnDefinitions[1].Width=compactRail?new GridLength(0):new GridLength(1,GridUnitType.Star);
   railRuntimeDot.SetResourceReference(Shape.FillProperty,runtimeState.ColorKey);
   railRuntimeDot.Margin=new Thickness(0,compactRail?0:4,0,0);
   railRuntimeLabel.Text=state;
   railRuntimeLabel.Visibility=compactRail?Visibility.Collapsed:Visibility.Visible;
   railRuntimeProfile.Text=profile??"";
   railRuntimeProfile.Visibility=compactRail||string.IsNullOrWhiteSpace(profile)?Visibility.Collapsed:Visibility.Visible;
  }
  if(runtimeStatus.Tag as string!=command+compactRail) {
   runtimeStatus.Tag=command+compactRail;
   var glyph=RuntimeActionGlyph(active);
   if(compactRail) {
    runtimeStatus.Content=glyph;
   } else {
    var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    row.Children.Add(glyph);
    row.Children.Add(new TextBlock{Text=command,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold});
    runtimeStatus.Content=row;
   }
  }
  runtimeStatus.IsEnabled=active||document!=null;
  if(railChangesButton!=null)railChangesButton.IsEnabled=document!=null;
  string statusText=string.IsNullOrWhiteSpace(profile)?state:state+" · "+profile;
  railRuntimeState.ToolTip=statusText;
  AutomationProperties.SetName(railRuntimeState,statusText);
  runtimeStatus.ToolTip=command;
  ToolTipService.SetShowOnDisabled(runtimeStatus,true);
  AutomationProperties.SetName(runtimeStatus,command);
  AutomationProperties.SetHelpText(runtimeStatus,showState?statusText:"");
  RefreshShellSessionState(runtimeState);
 }
 void RefreshShellSessionState()=>RefreshShellSessionState(ReadRuntimeState());
 void RefreshShellSessionState(RuntimeState runtimeState) {
  if(shellDraftButton!=null) {
   shellDraftButton.IsEnabled=document!=null;
   if(document==null) {
    shellDraftText.Text="Без проекта";
    shellDraftDot.SetResourceReference(Shape.FillProperty,"OrbitMuted");
    shellDraftText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    shellDraftButton.ToolTip="Откройте проект, чтобы отслеживать черновик и историю";
   } else if(dirty) {
    shellDraftText.Text="Черновик";
    shellDraftDot.SetResourceReference(Shape.FillProperty,"OrbitHomeStatusWarning");
    shellDraftText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
    shellDraftButton.ToolTip="Есть несохранённые правки · Нажмите, чтобы открыть «Изменения»";
   } else {
    shellDraftText.Text="Сохранено";
    shellDraftDot.SetResourceReference(Shape.FillProperty,"OrbitHomeStatusOk");
    shellDraftText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
    shellDraftButton.ToolTip="Изменения сохранены на диск (отдельно от запущенного Runtime) · Открыть «Изменения»";
   }
  }
  if(shellRuntimeText!=null&&shellRuntimeDot!=null) {
   shellRuntimeDot.SetResourceReference(Shape.FillProperty,runtimeState.ColorKey);
   shellRuntimeText.Text=runtimeState.Description;
   string action=runtimeState.Running?"Заменить Runtime":"Запустить меню";
   run.ToolTip=runtimeState.Description+" · "+(runtimeState.Running?
    "Заменить Runtime текущим проектом после подтверждения":"Сохранить проект и запустить меню");
   AutomationProperties.SetName(run,action);
   AutomationProperties.SetHelpText(run,runtimeState.Description);
  }
 }

 static Border ShellBar(UIElement content,Dock dock) {
  var border=new Border{Child=content,BorderThickness=new Thickness(0,0,0,1)};
  DockPanel.SetDock(border,dock);
  border.SetResourceReference(Border.BackgroundProperty,"OrbitNavigation");
  border.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  return border;
 }

 void Navigate(StudioPage page) {
  ShowPage(page);
  if(page==StudioPage.Menus)RememberSelectedMenu();
 }
 void ShowPage(StudioPage page,int index=0,string chainId=null) {
  if(altShellHost?.Content is IAltShellView){RoutePageToActiveInterface(page);return;}
  ReleaseWorkspace(true);
  EndTextEdit();
  if(page!=StudioPage.Menus&&menuVisited)RememberSelectedMenu();
  currentPage=page;
  StudioV31Theme.PreserveTranslator(secondaryWorkspace,page==StudioPage.Modules);
  refreshEditorRail();
  foreach(var (destination,entry) in navigation) {
   if(destination==StudioPage.Modules)entry.Button.Opacity=StudioPreferences.Current.Translator.Enabled?1:.4;
   bool selected=destination==page||page==StudioPage.Chains&&destination==StudioPage.Macros;
   entry.Button.SetResourceReference(ForegroundProperty,selected?"OrbitV31Link":"OrbitMuted");
   if(selected) {
    entry.Button.SetResourceReference(BackgroundProperty,"OrbitNavigationActiveBrush");entry.Button.BorderThickness=new Thickness(1);entry.Button.SetResourceReference(BorderBrushProperty,"OrbitStroke");
    entry.Indicator.SetResourceReference(Border.BackgroundProperty,"OrbitControlFocus");
   } else {
    entry.Button.Background=Brushes.Transparent;entry.Button.BorderThickness=new Thickness(1);entry.Button.BorderBrush=Brushes.Transparent;
    entry.Indicator.Background=Brushes.Transparent;
   }
  }
  menuWorkspace.Visibility=page==StudioPage.Menus?Visibility.Visible:Visibility.Collapsed;
  secondaryWorkspace.Content=page is StudioPage.Menus or StudioPage.Diagnostics?null:BuildSection(page);
  if(document!=null||page==StudioPage.Diagnostics)OpenWorkspacePage(page,index,chainId);
 }

 UIElement BuildSection(StudioPage page) {
  if(page==StudioPage.Settings)return AcquireSharedSettingsPage();
  if(page==StudioPage.Macros)return BuildMacrosPage();
  if(page==StudioPage.Home)return BuildHomePage();
  if(page==StudioPage.Modules)return BuildModulesPage();
  if(page==StudioPage.Help)return BuildHelpPageV31();
  var content=new StackPanel{MaxWidth=920,HorizontalAlignment=HorizontalAlignment.Stretch};
  var accent=new TextBlock{Text="Orbinexis Studio",FontSize=12,Margin=new Thickness(0,0,0,4)};
  accent.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  content.Children.Add(accent);
  content.Children.Add(new TextBlock{Text=destinations.First(item=>item.Page==page).Title,FontSize=26,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,16)});
  var fields=new StackPanel{Margin=new Thickness(16)};
  content.Children.Add(Card(fields,"OrbitSurface"));
  void Section(string title,params (string Label,Action Run)[] actions) {
   fields.Children.Add(Heading(title));
   var buttons=new WrapPanel{Margin=new Thickness(0,0,0,12)};
   fields.Children.Add(buttons);
   foreach(var action in actions)Command(buttons,action.Label,action.Run);
  }
  switch(page) {
   case StudioPage.Profiles:
    Section("Контекстные правила",("Открыть редактор профилей",EditProfiles),("Обмен профилями…",ShareProfiles));
    break;
   case StudioPage.Chains:
    Section("Граф действий",("Открыть редактор цепочек",EditChains));
    break;
   case StudioPage.Templates:
    Section("Библиотека проекта",("Управлять шаблонами",EditTemplates));
    break;
   case StudioPage.Icons:
    Section("Иконка выбранного сектора",("Открыть библиотеку",()=> {
     if(sectors.SelectedItem is not Sector)throw new InvalidOperationException("Сначала выберите сектор радиального меню.");
     EditSectorIcon();
    }));
    var selection=new TextBlock{TextWrapping=TextWrapping.Wrap};
    selection.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("SelectedItem.Name"){Source=sectors,FallbackValue="Сектор не выбран"});
    fields.Children.Add(selection);
    break;
   case StudioPage.Diagnostics:
    Section("Сессия меню",("Мониторинг…",ShowPerformance),("Остановить меню",()=>{runtime.Stop();status.Text="Меню этой сессии остановлено.";}),
     ("Отменить команду",()=>actionCancellation?.Cancel()));
    break;
   case StudioPage.Help:
    Section("Работа со Studio",("Открыть руководство",ShowHelp));
    break;
  }
  var scroller=InspectorScroll(content);
  return scroller;
 }
}
