using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
namespace Studio;
#pragma warning disable WPF0001
public class App : Application {
 [STAThread] public static void Main(string[] args){
  if(args.FirstOrDefault()==TranslatorBrowserBridge.Origin||(args.Length==2&&args[1]==TranslatorBrowserBridge.FirefoxId)) {
   TranslatorBrowserBridge.Host().GetAwaiter().GetResult();
   return;
  }
  if(args is ["--translator-runtime",var runtimePid,var runtimeStart]&&int.TryParse(runtimePid,out int parent)&&long.TryParse(runtimeStart,out long started)) {
   TranslatorRuntime.Run(parent,started);
   return;
  }
  if(args.FirstOrDefault()=="--set-startup") {
   try {StudioStartup.ApplyTrayCommand(args,Environment.ProcessPath);}
   catch(Exception error){MessageBox.Show("Не удалось изменить автозагрузку.\n"+error.Message,"Orbinexis Studio",MessageBoxButton.OK,MessageBoxImage.Error);}
   return;
  }
  if(args.FirstOrDefault()=="--startup") {
   try {
    if(args.Length!=3||args[1]!="--project")throw new InvalidDataException("Не указан проект автозапуска.");
    StudioStartup.Launch(args[2]);
   } catch(Exception error){MessageBox.Show("Не удалось запустить Runtime при входе в Windows.\n"+error.Message,"Orbinexis Studio",MessageBoxButton.OK,MessageBoxImage.Error);}
   return;
  }
  if(args.FirstOrDefault()=="--restart-runtime") {
   try {
    if(args is not ["--restart-runtime","--project",var project,"--runtime-pid",var rawPid,"--runtime-dir",var directory]||
       !int.TryParse(rawPid,out int pid)||pid<=0)throw new InvalidDataException("Некорректные параметры перезапуска.");
    using var session=new RuntimeSession();
    session.RestartSaved(WorkspaceDocument.Open(project),pid,directory,Environment.ProcessPath);
   }catch(Exception error){MessageBox.Show(error.Message,"Не удалось перезапустить Runtime",MessageBoxButton.OK,MessageBoxImage.Error);}
   return;
  }
  bool isolatedTest=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT"))||
   !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT"));
  bool realStudio=string.Equals(Path.GetFileName(Environment.ProcessPath),"Studio.exe",StringComparison.OrdinalIgnoreCase);
  StudioSingleInstance single=null;
  if(realStudio&&!isolatedTest) {
   single=StudioSingleInstance.TryAcquire(Environment.ProcessPath);
   if(single==null) {
    if(StudioSingleInstance.TryForward(Environment.ProcessPath,args))return;
   } else if(args.Length==0||(args.Length==1&&args[0] is "--settings" or "--gestures" or "--translator-settings")) {
    // If Runtime from this installation is already running, let it spawn Studio as its child
    // so Windows Task Manager groups Runtime, Studio and Modules under one expandable entry.
    using var probe=new RuntimeSession();
    if(probe.TryOpenEditorOnExistingRuntime(Environment.ProcessPath,args)) {
     single.Dispose();
     return;
    }
   }
  }
  using var instanceGuard=single;
  var app=new App();var window=new StudioWindow();
  instanceGuard?.Listen(forwarded=>window.Dispatcher.BeginInvoke(new Action(()=>window.HandleForwardedActivation(forwarded))));
  window.GuardStartup(args);app.Run(window);
 }
}
public sealed partial class StudioWindow : Window {
 WorkspaceDocument document;
 readonly DocumentHistory history=new();
 string savedState;
 Point dragStart;
 bool textEditing,textModified;
 readonly RuntimeSession runtime=new();
 readonly MenuNavigator menus=new();
 readonly ListBox sectors=new(){MaxHeight=180};
 readonly Canvas preview=new(){ClipToBounds=true};
 readonly TextBox label=new(),argument=new(){AcceptsReturn=true,MinHeight=80,TextWrapping=TextWrapping.Wrap},hotkey=new();
 readonly TextBox menuName=new();
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap},project=new(){Text="Проект не открыт",TextTrimming=TextTrimming.CharacterEllipsis},details=new(){TextWrapping=TextWrapping.Wrap};
 readonly ComboBox action=new(){DisplayMemberPath="Name"},mode=new(){DisplayMemberPath="Name"};
 readonly ComboBox triggerModeBox=new(){DisplayMemberPath="Name"},selectionModeBox=new(){DisplayMemberPath="Name"};
 readonly TextBlock selectionModeHint=new(){TextWrapping=TextWrapping.Wrap,FontSize=11.5,Margin=new Thickness(0,4,0,0)};
 readonly CheckBox execute=new(){Content="Выполнять встроенные команды",IsChecked=true,Margin=new Thickness(0,12,0,8)};
 readonly CheckBox modern=new(){Content="Современное оформление",IsChecked=true,Margin=new Thickness(0,12,0,8)};
 readonly CheckBox highlight=new(){Content="Выделять выбранную карточку",IsChecked=true,Margin=new Thickness(0,0,0,8)};
 readonly CheckBox sectorEnabled=new(){Content="Сектор доступен",ToolTip="Недоступный сектор остаётся видимым, но не выполняется."};
 readonly Button save=new(){Content="Сохранить",IsEnabled=false},run=new(){Content="Запустить меню",IsEnabled=false};
 readonly StackPanel inspector=new(),menuConflictPanel=new(){Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
 readonly TextBlock menuConflictText=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
 readonly WindowActionFields windowAction=new();
 readonly List<ModeChoice> modes=new(){new(4,"Щелчок · остаётся открытым"),new(1,"Удержание · выбор при отпускании"),new(2,"Отпускание, затем наведение"),new(3,"Выбор наведением")};
 readonly List<ActionChoice> triggerModes=new(){new("oneshot","Одноразовое нажатие (по умолчанию)"),new("toggle","Переключение (1-е — вкл, 2-е — выкл)"),new("hold","Зажатие (отжал — убрать меню)")};
 readonly List<ActionChoice> selectionModes=new(){new("click","По клику (по умолчанию)"),new("hover","По наведению"),new("hoverFurther","При наведении дальше (к краю)")};
 readonly List<ActionChoice> actions=new(){new("launchBatch","Запустить BAT / CMD"),new("textSnippet","Вставить шаблон"),new("windowLayout","Управление расположением окна"),new("mediaControl","Управление проигрывателем"),new("none","Без действия"),new("chain","Цепочка действий"),new("conditional","Действие по условию"),new("openFile","Открыть файл"),new("setVolume","Громкость"),new("muteVolume","Отключение звука"),new("waitEvent","Ожидать событие"),new("runScript","AutoHotkey-скрипт с разрешением"),new("sendText","Вставить текст"),new("sendKey","Нажать клавиши"),new("openURL","Открыть сайт"),new("openFolder","Открыть папку"),new("submenu","Подменю (сохранить переход)"),new("switchApplication","Запустить / активировать приложение"),new("launchApplication","Запустить новый экземпляр"),new("activateApplication","Активировать окно"),new("moveWindow","Переместить окно"),new("resizeWindow","Изменить размер окна"),new("mouseClick","Щелчок мыши"),new("menuSelect","Команда меню окна"),new("repeatLastFunction","Повторить действие")};
 bool dirty,loading,invalidArgument;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern int RegisterWindowMessage(string name);
 static readonly int OpenSettingsMessage=RegisterWindowMessage("Orbinexis.Studio.OpenSettings");
 static readonly int OpenGesturesMessage=RegisterWindowMessage("Orbinexis.Studio.OpenGestures");
 static readonly int OpenTranslatorSettingsMessage=RegisterWindowMessage("Orbinexis.Studio.OpenTranslatorSettings");
 public StudioWindow() {
  Title="Orbinexis Studio";MinWidth=680;MinHeight=460;Width=Math.Min(1480,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));Height=Math.Min(920,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));WindowStartupLocation=WindowStartupLocation.CenterScreen;ThemeMode=ThemeMode.Dark;
  Icon=BitmapFrame.Create(new Uri("pack://application:,,,/Studio;component/Assets/Orbinexis.ico"));
  StudioTheme.UseSwitch(modern,highlight,sectorEnabled,connectorVisible,connectorGlow);
  BuildWorkspace();InitializeHotkeyCapture();
  void OnStudioThemeChanged(){RefreshStudioSettings();RefreshCanvasBackdrop();RefreshSectorInspectorMeta();}
  StudioTheme.Changed+=OnStudioThemeChanged;
  Closed+=(_,_)=>StudioTheme.Changed-=OnStudioThemeChanged;
  SourceInitialized+=(_,_)=>((HwndSource)PresentationSource.FromVisual(this)).AddHook(HandleTrayMessage);
  AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler((_,e)=>{if(ModalHost.Depth>0)return;
   if(altShellHost?.Content is IAltShellView alt) {
    if(Keyboard.Modifiers!=ModifierKeys.Control)return;
    for(DependencyObject node=Keyboard.FocusedElement as DependencyObject;node is System.Windows.Media.Visual;node=System.Windows.Media.VisualTreeHelper.GetParent(node))
     if(node is StudioHotkeyRecorder{Recording:true})return;
    if(e.Key is Key.Z or Key.Y&&Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase) {
     e.Handled=true;InvokeUndoRedo(e.Key==Key.Y);alt.RefreshAll();
    } else if(e.Key==Key.S){e.Handled=true;InvokeSave();}
    else if(e.Key==Key.K){e.Handled=true;OpenAlternateCommands();}
    return;
   }
   if(capturingHotkey){CaptureHotkey(e);return;}if(Keyboard.FocusedElement is GestureRouteCanvas&&e.Key is Key.Z or Key.Y)return;if(currentPage==StudioPage.Menus&&HandleEditorKey(e.Key,Keyboard.Modifiers,e.IsRepeat)){e.Handled=true;return;}
   if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;if(e.Key is Key.Z or Key.Y && (currentPage==StudioPage.Menus||Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase))return;if(e.Key==Key.Z){e.Handled=true;Guard(()=>RestoreHistory(false));}if(e.Key==Key.Y){e.Handled=true;Guard(()=>RestoreHistory(true));}if(e.Key==Key.S){e.Handled=true;Guard(Save);}if(e.Key==Key.K){e.Handled=true;Guard(OpenCommandPalette);}}),true);
  windowAction.Changed+=(parameters,error)=>{if(loading||sectors.SelectedItem is not Sector selected)return;invalidArgument=error!=null;if(error!=null){status.Text=error;return;}if(Keyboard.FocusedElement is TextBox focused)PrepareFieldEdit(focused);selected.Node["params"]=parameters;MarkDirty();};
  inspector.AddHandler(UIElement.GotFocusEvent,new RoutedEventHandler((_,e)=>{if(e.OriginalSource is TextBox)BeginTextEdit();}));
  inspector.AddHandler(UIElement.LostFocusEvent,new RoutedEventHandler((_,e)=>{if(e.OriginalSource is TextBox)EndTextEdit();}));
  modern.Checked+=(_,_)=>UpdateAppearance();modern.Unchecked+=(_,_)=>UpdateAppearance();highlight.Checked+=(_,_)=>UpdateAppearance();highlight.Unchecked+=(_,_)=>UpdateAppearance();
  sectorEnabled.Checked+=(_,_)=>SetSectorEnabled(true);sectorEnabled.Unchecked+=(_,_)=>SetSectorEnabled(false);
  menus.SelectionChanged+=(_,_)=>{SelectMenu();RememberSelectedMenu();};sectors.SelectionChanged+=(_,_)=>SelectSector();preview.SizeChanged+=(_,_)=>DrawPreview();
  label.TextChanged+=(_,_)=>{if(!loading&&sectors.SelectedItem is Sector selected){PrepareFieldEdit(label);selected.Node["label"]=label.Text;selected.Changed();MarkDirty();DrawPreview();}};
  menuName.GotFocus+=(_,_)=>BeginTextEdit();
  menuName.LostFocus+=(_,_)=>EndTextEdit();
  menuName.TextChanged+=(_,_)=>{
   if(loading||menus.Current is not MenuChoice selected)return;
   PrepareFieldEdit(menuName);selected.Key["name"]=menuName.Text;MarkDirty();
  };
  argument.TextChanged+=(_,_)=>{if(!loading&&sectors.SelectedItem is Sector selected) {Guard(()=>{PrepareFieldEdit(argument);UpdateArgument(selected);MarkDirty();});}};
  mode.SelectionChanged+=(_,_)=>{if(!loading&&menus.Current is MenuChoice selected&&mode.SelectedItem is ModeChoice choice){var activation=selected.Key["activationMode"] as JsonObject??new JsonObject();if(selected.Key["activationMode"]==null)selected.Key["activationMode"]=activation;activation["submenuMode"]=choice.Code;activation["pieKeyAction"]="Exit Menu";document.Settings["global"]["enableEscapeKeyMenuCancel"]=true;MarkDirty();}};
  void SyncModernActivation() {
   if(loading||menus.Current is not MenuChoice selected)return;
   string t=(triggerModeBox.SelectedItem as ActionChoice)?.Code??"oneshot";
   string s=(selectionModeBox.SelectedItem as ActionChoice)?.Code??"click";
   ProfileRules.WriteActivationModes(selected.Key,t,s);
   document.Settings["global"]["enableEscapeKeyMenuCancel"]=true;
   UpdateSelectionModeHint(t,s);
   MarkDirty();
  }
  triggerModeBox.SelectionChanged+=(_,_)=>SyncModernActivation();
  selectionModeBox.SelectionChanged+=(_,_)=>SyncModernActivation();
  action.SelectionChanged+=(_,_)=>{if(!loading&&sectors.SelectedItem is Sector selected&&action.SelectedItem is ActionChoice choice){selected.Node["function"]=choice.Code;if(choice.Code!="submenu"||selected.Node["params"]?["pieMenuNumber"]==null)selected.Node["params"]=ActionParameters.Defaults(choice.Code);SelectSector();UpdateArgument(selected);MarkDirty();}};
  Closing+=(_,e)=>{if(ModalHost.Depth>0){e.Cancel=true;ModalHost.CloseTop();return;}if(actionRunning){actionCancellation?.Cancel();e.Cancel=true;return;}try {ReleaseWorkspace(true);if(!ConfirmChanges())e.Cancel=true;else if(menuVisited)RememberSelectedMenu();}catch(Exception error){status.Text=error.Message;e.Cancel=true;}};Closed+=(_,_)=>runtime.Dispose();
  status.Text="Откройте пример или импортируйте настройки. Проекты сохраняются рядом с приложением в Projects.";
  if(StudioPreferences.Current.Error!=null)status.Text=StudioPreferences.Current.Error;
 }
 static TextBlock Heading(string text)=>new(){Text=text,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)};
 void Guard(Action handler){try{handler();}catch(OperationCanceledException e){status.Text=e.Message;}catch(JsonException){status.Text="Некорректный JSON. Исходный файл не изменён.";}catch(Exception error){status.Text="Не удалось выполнить действие: "+error.Message;}}
 void PrepareFieldEdit(TextBox field){if(!loading&&!textEditing&&field.IsKeyboardFocused)BeginTextEdit();}
 void BeginTextEdit(){if(loading||document==null)return;if(!textEditing){history.Record(document.Envelope);textEditing=true;textModified=false;}}
 void EndTextEdit(){if(!textEditing)return;textEditing=false;if(textModified&&document!=null)history.Record(document.Envelope);textModified=false;}
 void MarkDirty(){if(document==null)return;menus.RefreshNames();if(menus.Current is MenuChoice current)breadcrumb.Text=FormatMenuBreadcrumb(current);RefreshCanvasMenuSwitcher();if(textEditing)textModified=true;else history.Record(document.Envelope);dirty=document.Envelope.ToJsonString()!=savedState;QueueRecovery();Title="Orbinexis Studio"+(dirty?" *":"");RefreshShellSessionState();}
 int SelectedSector()=>sectors.SelectedItem is Sector selected?selected.Index:throw new InvalidOperationException("Выберите сектор.");
 void Edit(Action<JsonObject> edit){if(menus.Current is not MenuChoice selected)return;EndTextEdit();int menuIndex=menus.SelectedIndex,sectorIndex=sectors.SelectedIndex;edit(selected.Menu);Phase6Features.PruneGestures(selected.Key);Load(document,false);menus.SelectedIndex=Math.Clamp(menuIndex,0,menus.MenuCount-1);SelectMenu();sectors.SelectedIndex=Math.Clamp(sectorIndex,0,sectors.Items.Count-1);MarkDirty();}
 void DeleteSubmenu(){if(menus.Current is not MenuChoice selected)return;Edit(_=>MenuEditing.DeleteSubmenu(selected.Key,selected.Menu));status.Text="Подменю удалено, входящие переходы отключены. Ctrl+Z восстанавливает меню и связи.";}
 void CreateRootMenu() {
  if(document==null||menus.Current is not MenuChoice selected)throw new InvalidOperationException("Откройте проект и выберите меню профиля.");
  EndTextEdit();
  var profile=selected.Key.Parent.Parent.AsObject();
  var created=MenuEditing.CreateRoot(document.Settings,profile,selected.Key);
  Load(document,false);menus.Open(created,0);MarkDirty();
  propertyTabs.SelectedIndex=1;menuName.Focus();menuName.SelectAll();
  status.Text="Меню создано. Назначено "+HotkeyText.Display(created["hotkey"].ToString())+". Сочетание можно изменить кнопкой записи.";
 }
 void MoveSelected(int direction){int from=SelectedSector();Edit(menu=>MenuEditing.Move(menu,from,from+direction));sectors.SelectedIndex=from+direction;}
 bool HandleEditorKey(Key key,ModifierKeys modifiers,bool repeat) {
  if(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox or ComboBox{IsDropDownOpen:true}||dragPreview!=null||carryingSector!=null)return false;
  if(modifiers==ModifierKeys.None&&key==Key.Delete&&CanUseSectorCommand("Удалить сектор")) {
   if(!repeat)Guard(()=>Edit(menu=>MenuEditing.Remove(menu,SelectedSector())));
   return true;
  }
  if(modifiers!=ModifierKeys.Control||key is not (Key.Z or Key.Y))return false;
  Guard(()=>RestoreHistory(key==Key.Y));return true;
 }
 void RestoreHistory(bool redo){if(document==null)return;EndTextEdit();var snapshot=redo?history.Redo():history.Undo();if(snapshot==null){status.Text="Нет изменений для "+(redo?"повтора.":"отмены.");return;}int menuIndex=menus.SelectedIndex,sectorIndex=sectors.SelectedIndex;document.Restore(snapshot);Load(document,false);menus.SelectedIndex=Math.Clamp(menuIndex,0,menus.MenuCount-1);sectors.SelectedIndex=Math.Clamp(sectorIndex,0,sectors.Items.Count-1);dirty=document.Envelope.ToJsonString()!=savedState;QueueRecovery();Title="Orbinexis Studio"+(dirty?" *":"");RefreshShellSessionState();status.Text=redo?"Изменение повторено.":"Изменение отменено.";}
 void ExportMenu(){if(menus.Current is not MenuChoice selected)return;var dialog=new SaveFileDialog{Title="Экспорт меню с подменю",Filter="Пакет меню|*.ahpmenu.json",FileName="menu.ahpmenu.json"};if(StudioPathPicker.Pick(dialog,this)!=true)return;WorkspaceDocument.WriteAtomic(dialog.FileName,MenuPackage.ExportMenu(document.Settings,selected.Key,selected.Menu,Path.GetDirectoryName(document.FilePath),MenuVisuals.AssetsRoot));status.Text="Меню экспортировано: "+dialog.FileName;}
 void ImportMenu(){if(menus.Current is not MenuChoice selected)return;var dialog=new OpenFileDialog{Title="Импорт меню",Filter="Пакет меню|*.ahpmenu.json|JSON|*.json"};if(StudioPathPicker.Pick(dialog,this)!=true)return;int imported=0;Edit(_=>imported=MenuPackage.ImportMenu(document.Settings,selected.Key,dialog.FileName,Path.GetDirectoryName(document.FilePath),SettingsDocument.Array(selected.Key,"pieMenus").IndexOf(selected.Menu)));menus.Open(selected.Key,imported);status.Text="Меню, подменю, доступные иконки и цепочки добавлены.";}
 bool ConfirmChanges(){if(!dirty)return true;var answer=ModalHost.ConfirmProjectChanges();if(answer==MessageBoxResult.Cancel)return false;if(answer==MessageBoxResult.No){ClearRecovery();return true;}try{Save();return true;}catch(Exception error){status.Text=error.Message;StudioModalHost.Notify(this,error.Message,"Не удалось сохранить проект");return false;}}
 void Import(){if(!ConfirmChanges())return;var dialog=new OpenFileDialog{Title="Импорт копии настроек",Filter="Настройки AutoHotPie|*.json"};if(StudioPathPicker.Pick(dialog,this)==true)Load(WorkspaceDocument.Import(dialog.FileName,WorkspaceDocument.DefaultProjectsRoot));}
 void Open(){if(!ConfirmChanges())return;var dialog=new OpenFileDialog{Title="Открыть проект",Filter="Проект Studio|studio.json|JSON|*.json",InitialDirectory=WorkspaceDocument.DefaultProjectsRoot};if(StudioPathPicker.Pick(dialog,this)==true){var opened=WorkspaceDocument.Open(dialog.FileName);var root=System.IO.Path.GetFullPath(WorkspaceDocument.DefaultProjectsRoot)+System.IO.Path.DirectorySeparatorChar;Load(opened.FilePath.StartsWith(root,StringComparison.OrdinalIgnoreCase)?opened:WorkspaceDocument.Import(dialog.FileName,WorkspaceDocument.DefaultProjectsRoot));}}
 void Example(){if(!ConfirmChanges())return;var path=System.IO.Path.Combine(AppContext.BaseDirectory,"examples","AHPSettings.json");if(!File.Exists(path))throw new FileNotFoundException("Пример не найден рядом с редактором.");Load(WorkspaceDocument.Import(path,WorkspaceDocument.DefaultProjectsRoot));}
 void Load(WorkspaceDocument next,bool resetHistory=true) {
  EndTextEdit();
  if(resetHistory)recoveryTimer?.Stop();
  document=next;
  if(resetHistory){menuVisited=false;scriptApprovals.Clear();sessionHistory.Clear();saveVersionCounter=1;history.Reset(next.Envelope);savedState=next.Envelope.ToJsonString();}
  LoadAppearance();dirty=!resetHistory&&next.Envelope.ToJsonString()!=savedState;Title="Orbinexis Studio"+(dirty?" *":"");
  var choices=ProjectMenus().ToList();
  loadingProject=true;
  try {menus.SetMenus(choices);if(choices.Count>0)menus.SelectedIndex=0;SelectMenu();}
  finally {loadingProject=false;}
  editingToolbar.IsEnabled=true;inspector.IsEnabled=save.IsEnabled=run.IsEnabled=true;project.Text=next.FilePath;RefreshShellSessionState();status.Text="Проект открыт. Исходный JSON сохранён отдельно.";
  if(resetHistory&&StudioPreferences.Load(StudioPreferences.DefaultPath).OnboardingCompleted)
   StudioPreferences.Current.RememberLastProject(next.FilePath);
  if(resetHistory){OfferRecovery();(altShellHost?.Content as IAltShellView)?.RefreshAll();}
 }
 void UpdateSelectionModeHint(string tCode,string sCode) {
  string tText=tCode switch{"toggle"=>"1-е нажатие запускает, 2-е выключает.","hold"=>"Отпускание клавиши сразу убирает меню Runtime.",_=>"Одно нажатие открывает меню."};
  string sText=sCode switch{"hover"=>"Наведение на сектор сразу открывает подменю или запускает опцию.","hoverFurther"=>"Наведение подсвечивает опцию, а движение ближе к краю разворачивает подменю или запускает действие.",_=>"Наведение подсвечивает, клик запускает."};
  selectionModeHint.Text=tText+"\n"+sText;
 }
 void SelectMenu(){EndTextEdit();loading=true;SubmenuReturnState restored=null;try{if(menus.Current is not MenuChoice selected){sectors.ItemsSource=null;deleteSubmenuButton.IsEnabled=false;menuConflictPanel.Visibility=Visibility.Collapsed;RefreshCanvasMenuSwitcher();RefreshSubmenuBreadcrumb();return;}restored=menus.ConsumeRestoredState();deleteSubmenuButton.IsEnabled=SettingsDocument.Array(selected.Key,"pieMenus").IndexOf(selected.Menu)>0;breadcrumb.Text=FormatMenuBreadcrumb(selected);hotkey.Text=HotkeyText.Display(selected.Key["hotkey"]?.ToString());menuName.Text=selected.Key["name"]?.ToString()??"Меню";var code=selected.Key["activationMode"]?["submenuMode"]?.GetValue<int>()??1;mode.SelectedItem=modes.FirstOrDefault(m=>m.Code==code);string tCode=ProfileRules.ReadTriggerMode(selected.Key["activationMode"]);string sCode=ProfileRules.ReadSelectionMode(selected.Key["activationMode"]);triggerModeBox.SelectedItem=triggerModes.FirstOrDefault(m=>m.Code==tCode)??triggerModes[0];selectionModeBox.SelectedItem=selectionModes.FirstOrDefault(m=>m.Code==sCode)??selectionModes[0];UpdateSelectionModeHint(tCode,sCode);sectors.ItemsSource=SettingsDocument.Array(selected.Menu,"functions").Select((n,i)=>new Sector(n.AsObject(),i)).ToList();RefreshCanvasMenuSwitcher();RefreshSubmenuBreadcrumb();}finally{loading=false;}if(sectors.Items.Count>0)sectors.SelectedIndex=restored!=null?Math.Clamp(restored.SelectedSector,0,sectors.Items.Count-1):0;if(restored!=null){SetPreviewZoom(restored.Zoom);double scrollTarget=restored.InspectorScroll;Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>sectorInspectorScroll?.ScrollToVerticalOffset(scrollTarget)));}RefreshMenuConflict();RefreshSectorInspectorMeta();DrawPreview();}
 void RefreshMenuConflict() {
  if(document==null||menus.Current is not MenuChoice selected||!ProfileRules.Enabled(selected.Key)) {
   menuConflictPanel.Visibility=Visibility.Collapsed;return;
  }
  string currentKey=selected.Key["hotkey"]?.ToString()??"";
  var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
  int pIndex=profiles.Select((p,i)=>(p,i)).FirstOrDefault(x=>SettingsDocument.Array(x.p,"pieKeys").Contains(selected.Key)).i;
  var profile=profiles[pIndex];
  int kIndex=SettingsDocument.Array(profile,"pieKeys").IndexOf(selected.Key);
  var other=SettingsDocument.Array(profile,"pieKeys").FirstOrDefault(k=>!ReferenceEquals(k,selected.Key)&&ProfileRules.Enabled(k)&&ProfileRules.HotkeysOverlap(currentKey,k["hotkey"]?.ToString()??""));
  if(other!=null) {
   menuConflictText.Text=$"Сочетание занято другим меню: «{other["name"]}» ({HotkeyText.Display(other["hotkey"]?.ToString())}).";
   menuConflictPanel.Visibility=Visibility.Visible;return;
  }
  if(profile["pieEnableKey"]?["useEnableKey"]?.GetValue<bool>()==true&&ProfileRules.HotkeysOverlap(currentKey,profile["pieEnableKey"]["enableKey"]?.ToString()??"")) {
   menuConflictText.Text="Сочетание совпадает с клавишей включения этого профиля.";
   menuConflictPanel.Visibility=Visibility.Visible;return;
  }
  var unified=HotkeyConflicts.FindConflicts(document.Settings,StudioPreferences.Current.Translator)
   .FirstOrDefault(c=>(c.First.Kind==HotkeySourceKind.Menu&&c.First.ProfileIndex==pIndex&&c.First.KeyIndex==kIndex)||
                      (c.Second.Kind==HotkeySourceKind.Menu&&c.Second.ProfileIndex==pIndex&&c.Second.KeyIndex==kIndex));
  if(unified!=null) {
   var peer=unified.First.Kind==HotkeySourceKind.Menu&&unified.First.ProfileIndex==pIndex&&unified.First.KeyIndex==kIndex?unified.Second:unified.First;
   menuConflictText.Text=$"Конфликт с «{peer.Title}» ({peer.DisplayHotkey}).";
   menuConflictPanel.Visibility=Visibility.Visible;return;
  }
  menuConflictPanel.Visibility=Visibility.Collapsed;
 }
 void PickFreeMenuHotkey() {
  if(document==null||menus.Current is not MenuChoice selected)return;
  var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
  int pIndex=profiles.Select((p,i)=>(p,i)).FirstOrDefault(x=>SettingsDocument.Array(x.p,"pieKeys").Contains(selected.Key)).i;
  var profile=profiles[pIndex];
  int kIndex=SettingsDocument.Array(profile,"pieKeys").IndexOf(selected.Key);
  var self=new HotkeyBinding(HotkeySourceKind.Menu,selected.Name,selected.ProfileName,selected.Key["hotkey"]?.ToString()??"",HotkeyConflicts.ToAhk(selected.Key["hotkey"]?.ToString()??""),"",pIndex,kIndex);
  string free=HotkeyConflicts.SuggestFreeAhkHotkey(document.Settings,StudioPreferences.Current.Translator,self);
  if(free==null)throw new InvalidOperationException("Свободных сочетаний Ctrl + Alt + F1..F24 или Ctrl + Shift + F1..F12 не найдено.");
  int menuIndex=menus.SelectedIndex,sectorIndex=sectors.SelectedIndex;
  Edit(_=>selected.Key["hotkey"]=free);
  menus.SelectedIndex=Math.Clamp(menuIndex,0,menus.MenuCount-1);
  sectors.SelectedIndex=Math.Clamp(sectorIndex,0,sectors.Items.Count-1);
  status.Text="Назначено свободное сочетание: "+HotkeyText.Display(free);
 }
 void SelectSector(){EndTextEdit();loading=true;try{if(sectors.SelectedItem is not Sector selected)return;sectorEnabled.IsChecked=selected.Node["enabled"]?.ToString()!="false";label.Text=selected.Node["label"]?.ToString()??"";details.Text=selected.Index==0?"Центральный сектор":"Сектор "+selected.Index;var code=selected.Node["function"]?.ToString()??"none";var choices=actions.Where(choice=>choice.Code!="mediaControl"||code=="mediaControl").ToList();if(!choices.Any(a=>a.Code==code))choices.Add(new(code,"Импортировано: "+code+" (отключено)"));action.ItemsSource=choices;action.SelectedItem=choices.First(a=>a.Code==code);var parameters=selected.Node["params"] as JsonObject??new JsonObject();selected.Node["params"]??=parameters;argument.Text=code switch{"sendText"=>string.Join(Environment.NewLine,(parameters["text"] as JsonArray??new()).Select(n=>n?.ToString())),"sendKey"=>string.Join(", ",(parameters["keys"] as JsonArray??new()).Select(n=>n?.ToString())),"openURL"=>parameters["url"]?.ToString()??"","openFolder" or "switchApplication" or "launchApplication"=>parameters["filePath"]?.ToString()??"",_=>ActionParameters.Supported.Contains(code)&&code is not "none" and not "submenu"?parameters.ToJsonString(new JsonSerializerOptions{WriteIndented=true}):""};windowAction.Load(code,parameters);argument.Visibility=windowAction.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;argument.IsEnabled=ActionParameters.Supported.Contains(code)&&code is not "none" and not "submenu";ConfigureActionEditor(code,parameters);invalidArgument=false;}finally{loading=false;}RefreshSectorInspectorMeta();DrawPreview();}
 void UpdateArgument(Sector sector){var code=sector.Node["function"]?.ToString();if(UsesActionDialog(code)||windowAction.Visibility==Visibility.Visible){invalidArgument=false;return;}var parameters=sector.Node["params"] as JsonObject??new JsonObject();sector.Node["params"]??=parameters;if(code=="sendText")parameters["text"]=new JsonArray(argument.Text.Replace("\r","").Split('\n').Select(t=>(JsonNode)JsonValue.Create(t)).ToArray());if(code=="sendKey"){parameters["keys"]=new JsonArray(argument.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(t=>(JsonNode)JsonValue.Create(t)).ToArray());parameters["keyDelay"]=20;parameters["delayKeyRelease"]=false;}if(code=="openURL")parameters["url"]=argument.Text;if(code is "openFolder" or "switchApplication" or "launchApplication")parameters["filePath"]=argument.Text;
  if(ActionParameters.Supported.Contains(code)&&code is not "none" and not "submenu" and not "sendText" and not "sendKey" and not "openURL" and not "openFolder" and not "switchApplication" and not "launchApplication") {
   invalidArgument=true;var parsed=JsonNode.Parse(argument.Text) as JsonObject??throw new InvalidDataException("Параметры должны быть объектом JSON.");ActionParameters.Validate(code,parsed);sector.Node["params"]=parsed;invalidArgument=false;
  }}
 void UpdateAppearance(){if(loading||document==null)return;document.Settings["global"]["modernAppearance"]??=new JsonObject();document.Settings["global"]["modernAppearance"]["enabled"]=modern.IsChecked==true;document.Settings["global"]["modernAppearance"]["highlight"]=highlight.IsChecked==true;MarkDirty();DrawPreview();}
 void LoadAppearance(){loading=true;try{modern.IsChecked=document.Settings["global"]?["modernAppearance"]?["enabled"]?.GetValue<bool>()??true;highlight.IsChecked=document.Settings["global"]?["modernAppearance"]?["highlight"]?.GetValue<bool>()??true;}finally{loading=false;}}
 void Save(){if(document==null)return;workspaceEditor?.ApplyPending?.Invoke();applyWorkspace?.Invoke();EndTextEdit();if(invalidArgument)throw new InvalidDataException("Исправьте JSON параметров выбранного действия.");SettingsDocument.Parse(document.Envelope.ToJsonString());
  try {document.Save();}
  catch(ProjectConflictException) {
   throw new OperationCanceledException(ResolveSaveConflict());
  }
  catch {FlushRecovery();throw;}
  ClearRecovery();
  if(!string.IsNullOrEmpty(savedState)&&document.Envelope.ToJsonString()!=savedState)RecordSessionSnapshot();
  savedState=document.Envelope.ToJsonString();dirty=false;Title="Orbinexis Studio";RefreshShellSessionState();status.Text="Сохранено: "+document.FilePath;}
 void EditProfiles()=>EditProfileAt(0);
 void EditProfileAt(int index){if(document==null)throw new InvalidOperationException("Откройте проект.");var dialog=new ProfileWindow(document.Settings,runtime,index,projectDirectory:System.IO.Path.GetDirectoryName(document.FilePath)){Owner=this};if(StudioModalHost.Show(this,dialog)!=true||!dialog.ChangedFrom(document.Settings))return;dialog.ApplyTo(document.Settings);Load(document,false);MarkDirty();status.Text="Профили изменены. Сохраните проект и перезапустите меню, чтобы применить правила.";}
 internal void GuardStartup(string[] args) {
  bool realStudioExe=string.Equals(Path.GetFileName(Environment.ProcessPath),"Studio.exe",StringComparison.OrdinalIgnoreCase);
  int launchNumber=0;
  if(realStudioExe) {
   try {launchNumber=StudioPreferences.Current.RecordLaunch();}
   catch(Exception error)when(error is IOException or UnauthorizedAccessException){}
  }
  if(args is ["--after-update",var projectFile]) {
   Guard(()=>{
    if(!Path.GetFullPath(projectFile).StartsWith(WorkspaceDocument.DefaultProjectsRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
     throw new InvalidDataException("Проверьте путь проекта после обновления.");
    OpenFromCommandLine(["--project",projectFile]);
    var mode=StudioPreferences.Load(StudioPreferences.DefaultPath).InterfaceMode;
    if(mode is "kando" or "autohotpie")ApplyInterfaceMode(mode);else Navigate(StudioPage.Home);
    RefreshRuntimePresentation();
    var state=ReadRuntimeState();
    string keys=!state.Running?"Меню остановлено. Для включения сочетаний нажмите «Запустить Runtime».":
     state.HookActive==true&&state.Paused==false&&string.IsNullOrEmpty(state.Error)?"Горячие клавиши активны.":
     state.Paused==true?"Сочетания на паузе.":"Проверьте состояние сочетаний в диагностике.";
    status.Text=$"Studio {StudioDistribution.CurrentVersion} · Открыт проект {document.FilePath}. {keys}";
   });
   return;
  }
  if(args is ["--onboarding"]) {
   Navigate(StudioPage.Home);
   Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>Guard(()=>OpenOnboardingWizard(true))));
   return;
  }
  if(args is ["--translator-settings" or "--settings" or "--gestures"]) {
   if(document==null&&StarterProfiles.FindDefaultProjectPath() is string existingTrProj)
    Guard(()=>Load(WorkspaceDocument.Open(existingTrProj)));
   var savedPrefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
   if(savedPrefs.InterfaceMode is "kando" or "autohotpie")ApplyInterfaceMode(savedPrefs.InterfaceMode);
   Guard(()=>RouteLaunchPage(args));
   if(realStudioExe)_=CheckUpdatesOnSubsequentStartupAsync(launchNumber);
   return;
  }
  if(args.Length>0) {
   Guard(()=>OpenFromCommandLine(args));
   var savedPrefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
   if(savedPrefs.InterfaceMode is "kando" or "autohotpie") {
    ApplyInterfaceMode(savedPrefs.InterfaceMode);
   }
   Guard(()=>RouteLaunchPage(args));
  } else if(realStudioExe) {
   var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
   if(!prefs.OnboardingCompleted) {
    Navigate(StudioPage.Home);
    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
     Guard(()=>OpenOnboardingWizard(true));
     _=CheckUpdatesOnSubsequentStartupAsync(launchNumber);
    }));
    return;
   }
   if(document==null&&StarterProfiles.FindDefaultProjectPath() is string defaultProj)
    Guard(()=>Load(WorkspaceDocument.Open(defaultProj)));
   if(prefs.InterfaceMode is "kando" or "autohotpie")
    ApplyInterfaceMode(prefs.InterfaceMode);
   if(prefs.ShowTutorialOnStartup)
    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>Guard(InvokeOpenTutorial)));
  }
  if(activeInterfaceMode=="orbinexis"&&currentPage is not (StudioPage.Settings or StudioPage.Modules or StudioPage.Macros))Navigate(StudioPage.Home);
  if(realStudioExe)_=CheckUpdatesOnSubsequentStartupAsync(launchNumber);
 }
 IntPtr HandleTrayMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled) {
  if(OpenSettingsMessage!=0&&message==OpenSettingsMessage) {
   handled=true;
   Dispatcher.BeginInvoke(new Action(()=>Guard(()=>RoutePageToActiveInterface(StudioPage.Settings))));
  }
  if(OpenGesturesMessage!=0&&message==OpenGesturesMessage) {
   handled=true;
   Dispatcher.BeginInvoke(new Action(()=>Guard(()=>{macroTabIndex=1;RoutePageToActiveInterface(StudioPage.Macros);})));
  }
  if(OpenTranslatorSettingsMessage!=0&&message==OpenTranslatorSettingsMessage) {
   handled=true;
   if(wParam.ToInt64()!=runtime.Id||!runtime.IsRunningFor(document))return IntPtr.Zero;
   Dispatcher.BeginInvoke(new Action(()=>Guard(()=>RoutePageToActiveInterface(StudioPage.Modules))));
   return new IntPtr(1);
  }
  return IntPtr.Zero;
 }
 void OpenFromCommandLine(string[] args) {
  bool openSettings=args.Length==7&&args[6]=="--settings"||args.Length==3&&args[2]=="--settings";
  bool openGestures=args.Length==7&&args[6]=="--gestures"||args.Length==3&&args[2]=="--gestures";
  bool openTranslator=args.Length==7&&args[6]=="--translator-settings"||args.Length==3&&args[2]=="--translator-settings";
  if((args.Length is not (2 or 6)&&!openSettings&&!openGestures&&!openTranslator)||args[0]!="--project")throw new InvalidDataException("Некорректные параметры запуска.");
  var opened=WorkspaceDocument.Open(args[1]);var localRoot=Path.GetFullPath(WorkspaceDocument.DefaultProjectsRoot)+Path.DirectorySeparatorChar;
  if(!opened.FilePath.StartsWith(localRoot,StringComparison.OrdinalIgnoreCase)) {
   if(args.Length<6)opened=WorkspaceDocument.Import(opened.FilePath,WorkspaceDocument.DefaultProjectsRoot);
   else if(!string.Equals(StudioStartup.Read(),StudioStartup.Command(Environment.ProcessPath,opened.FilePath),StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Подключить Runtime можно к локальному проекту Studio или к зарегистрированному проекту автозапуска.");
  }
  Load(opened);
  if(args.Length>=6) {
   if(args[2]!="--runtime-pid"||args[4]!="--runtime-dir"||!int.TryParse(args[3],out int pid)||pid<=0)throw new InvalidDataException("Некорректные параметры Runtime.");
   runtime.Attach(document,pid,args[5]);execute.IsChecked=runtime.BuiltinActionsEnabled;status.Text="Проект открыт из трея. Подключено работающее меню, PID "+pid+".";
  }
 }
 void RouteLaunchPage(string[] args) {
  if(args.Contains("--settings"))RoutePageToActiveInterface(StudioPage.Settings);
  else if(args.Contains("--gestures")){macroTabIndex=1;RoutePageToActiveInterface(StudioPage.Macros);}
  else if(args.Contains("--translator-settings"))RoutePageToActiveInterface(StudioPage.Modules);
 }
 internal void HandleForwardedActivation(string[] args) {
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
  if(!IsVisible)Show();
  Activate();
  Topmost=true;Topmost=false;Focus();
  if(args==null||args.Length==0)return;
  if(args.Contains("--translator-settings")){Guard(()=>RoutePageToActiveInterface(StudioPage.Modules));return;}
  if(args.Contains("--gestures")){Guard(()=>{macroTabIndex=1;RoutePageToActiveInterface(StudioPage.Macros);});return;}
  if(args.Contains("--settings")){Guard(()=>RoutePageToActiveInterface(StudioPage.Settings));return;}
  if(args.Contains("--onboarding")){Guard(()=>OpenOnboardingWizard(false));return;}
  if(args.Length>=2&&args[0]=="--project") {
   string requested=Path.GetFullPath(args[1]);
   if(document!=null&&string.Equals(Path.GetFullPath(document.FilePath),requested,StringComparison.OrdinalIgnoreCase)) {
    if(args.Length>=6&&args[2]=="--runtime-pid"&&args[4]=="--runtime-dir"&&int.TryParse(args[3],out int pid)&&pid>0&&!runtime.IsRunning)
     Guard(()=>runtime.Attach(document,pid,args[5]));
    RefreshRuntimePresentation();
    return;
   }
   if(ConfirmChanges())Guard(()=>OpenFromCommandLine(args));
  }
 }
 void Run(){
  bool started=runtime.Start(document,execute.IsChecked==true,Environment.ProcessPath,scriptApprovals,
   ()=>StudioModalHost.Confirm(this,"Заменить Runtime?","Остановить работающий Runtime и запустить версию из этой сборки Studio с текущим проектом?","Заменить","Отмена")==MessageBoxResult.Yes,
   prepareProject:Save);
  if(!started){status.Text="Запуск отменён.";return;}
  status.Text="Меню запущено, PID "+runtime.Id+". "+(mode.SelectedItem is ModeChoice choice&&choice.Code==4?"Нажмите и отпустите горячую клавишу; выбор — щелчком, отмена — Esc.":"Способ выбора задан в настройках меню.")+(execute.IsChecked==true?" Встроенные команды включены; скрипты требуют разрешения конкретного файла.":" Команды отключены.");
  if(altShellHost?.Content is IAltShellView)RefreshRuntimePresentation();else Close();
 }
 sealed record SectorDrag(JsonObject Menu,int Index);
 sealed record ModeChoice(int Code,string Name);
 sealed record ActionChoice(string Code,string Name);
 sealed class Sector : System.ComponentModel.INotifyPropertyChanged {public JsonObject Node{get;}public int Index{get;}public string Caption=>string.IsNullOrWhiteSpace(Node["label"]?.ToString())?(Index==0?"Центр":"Без названия"):Node["label"].ToString();public string Name=>$"{Index} · {Node["label"]}";public Sector(JsonObject node,int index){Node=node;Index=index;}public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;public void Changed(){PropertyChanged?.Invoke(this,new(nameof(Name)));PropertyChanged?.Invoke(this,new(nameof(Caption)));}}
}
