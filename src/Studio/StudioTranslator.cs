using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Studio;

internal sealed record TranslatorPreferences {
 public const string DefaultExcludedApps="KeePass.exe, Bitwarden.exe, 1Password.exe, WindowsTerminal.exe, powershell.exe, cmd.exe";
 public bool Enabled {get;init;}
 public bool Automatic {get;init;}
 public bool AutomaticCloud {get;init;}
 public int Delay {get;init;}=600;
 public string Apps {get;init;}="";
 public string AutoAppFilterMode {get;init;}=TranslatorInput.FilterBlacklist;
 public string ExcludedApps {get;init;}=DefaultExcludedApps;
 public bool OpenOnEmptySelection {get;init;}=true;
 public string EmptyTranslateMode {get;init;}="single";
 public string TranslateKey {get;init;}="Ctrl + E";
 public string SpeakKey {get;init;}="Ctrl + Y";
 public string ImageKey {get;init;}="Ctrl + Shift + E";
 public string ScreenKey {get;init;}="Ctrl + Shift + Y";
 public string WordLookupKey {get;init;}="Ctrl + Alt + D";
 public string CaptureEngine {get;init;}="GDI";
 public bool LiveScreen {get;init;}
 public bool WindowOnly {get;init;}
 public bool AllowImageUpload {get;init;}
 public bool AutoPasteImageOnOpen {get;init;}=true;
 public bool NoHook {get;init;}
 public bool WordLookup {get;init;}
 public string OcrEngine {get;init;}="Windows";
 public bool ScreenFreezeFrame {get;init;}=true;
 public bool ScreenSeamlessMode {get;init;}
 public int ScreenBlockScale {get;init;}=100;
 public int ScreenSeamlessScale {get;init;}=110;
 public bool ScreenPreventOverlap {get;init;}
 public string Direction {get;init;}="auto";
 public int SchemaVersion {get;init;}
 public string DirectionMode {get;init;}
 public string SourceLanguage {get;init;}
 public string TargetLanguage {get;init;}
 public string[] FavoritePairs {get;init;}=["ru:en","en:ru","de:ru"];
 public string Layout {get;init;}="standard";
 public TranslatorTone DefaultTone {get;init;}
 public string CustomInstruction {get;init;}="";
 public int TextSize {get;init;}=20;
 public string OverlayTheme {get;init;}="dark";
 public bool UseOverlayImage {get;init;}=true;
 public string OverlayBackgroundImage {get;init;}="";
 public double OverlayBackgroundOpacity {get;init;}=0.32;
 public bool ShowOriginal {get;init;}=true;
 public string Provider {get;init;}=FirefoxDesktopTranslator.Provider;
 public string GoogleMethod {get;init;}
 public string MicrosoftMethod {get;init;}
 public string DeepLMethod {get;init;}
 public string YandexMethod {get;init;}
 public string BackgroundBrowser {get;init;}
 public string BackgroundSpeedMode {get;init;}=FirefoxDesktopTranslator.SpeedNormal;
 public double BackgroundIdleMinutes {get;init;}=FirefoxDesktopTranslator.DefaultIdleMinutes;
 public string ExtensionBrowser {get;init;}
 public string CloudModel {get;init;}="";
 public string LocalModel {get;init;}="";
 public string CloudEndpoint {get;init;}="https://api.openai.com/v1/chat/completions";
 public string LocalEndpoint {get;init;}="http://127.0.0.1:11434/v1/chat/completions";
}

internal readonly record struct TranslatorChord(uint Modifiers,uint Key) {
 static readonly (string Name,uint Vk)[] NamedKeys=[
  ("SPACE",0x20),("INSERT",0x2D),("DELETE",0x2E),("HOME",0x24),("END",0x23),("PGUP",0x21),("PGDN",0x22),
  ("F1",0x70),("F2",0x71),("F3",0x72),("F4",0x73),("F5",0x74),("F6",0x75),
  ("F7",0x76),("F8",0x77),("F9",0x78),("F10",0x79),("F11",0x7A),("F12",0x7B)
 ];
 internal static readonly string[] AllKeyNames=
  Enumerable.Range('A',26).Select(c=>((char)c).ToString())
  .Concat(Enumerable.Range('0',10).Select(c=>((char)c).ToString()))
  .Concat(NamedKeys.Select(k=>FormatKeyName(k.Vk))).ToArray();

 static string FormatKeyName(uint vk)=>vk switch {
  >=0x41 and <=0x5A=>((char)vk).ToString(),
  >=0x30 and <=0x39=>((char)vk).ToString(),
  >=0x70 and <=0x7B=>"F"+(vk-0x6F),
  0x20=>"Space",0x21=>"PageUp",0x22=>"PageDown",0x23=>"End",0x24=>"Home",0x2D=>"Insert",0x2E=>"Delete",
  _=>((char)vk).ToString()
 };

 static bool TryParseKeyName(string raw,out uint vk) {
  vk=0;
  if(string.IsNullOrWhiteSpace(raw))return false;
  string up=raw.Trim().ToUpperInvariant().Replace(" ","");
  if(up.Length==1&&(up[0] is >='A' and <='Z' or >='0' and <='9')){vk=up[0];return true;}
  if(up is "PAGEUP" or "PGUP"){vk=0x21;return true;}
  if(up is "PAGEDOWN" or "PGDN"){vk=0x22;return true;}
  foreach(var item in NamedKeys)if(item.Name==up){vk=item.Vk;return true;}
  return false;
 }

 internal static TranslatorChord Parse(string text) {
  uint modifiers=0;
  var parts=(text??"").ToUpperInvariant().Split('+',StringSplitOptions.TrimEntries);
  if(parts.Length<2||!TryParseKeyName(parts[^1],out uint key))
   throw new InvalidDataException("Сочетание должно содержать Ctrl или Alt и клавишу (A-Z, 0-9, F1-F12, Space и др.).");
  foreach(var part in parts[..^1]) {
   uint flag=part switch {"ALT"=>1,"CTRL"=>2,"SHIFT"=>4,_=>0};
   if(flag==0||(modifiers&flag)!=0)throw new InvalidDataException("Допустимы Ctrl, Alt и Shift без повторов.");
   modifiers|=flag;
  }
  if((modifiers&3)==0)throw new InvalidDataException("Добавьте Ctrl или Alt.");
  return new(modifiers,key);
 }

 internal static bool TryFromKeyEvent(System.Windows.Input.KeyEventArgs e,out TranslatorChord chord,out string error) {
  chord=default;error=null;
  var key=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
  if(key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl
     or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
     or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift
     or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin) {
   return false;
  }
  var mods=System.Windows.Input.Keyboard.Modifiers;
  uint m=0;
  if((mods&System.Windows.Input.ModifierKeys.Alt)!=0)m|=1;
  if((mods&System.Windows.Input.ModifierKeys.Control)!=0)m|=2;
  if((mods&System.Windows.Input.ModifierKeys.Shift)!=0)m|=4;
  if((m&3)==0){error="Добавьте Ctrl или Alt к выбранной клавише.";return false;}
  int vk=System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
  if(vk is >=0x41 and <=0x5A or >=0x30 and <=0x39 or >=0x70 and <=0x7B
     or 0x20 or 0x21 or 0x22 or 0x23 or 0x24 or 0x2D or 0x2E) {
   chord=new(m,(uint)vk);
   return true;
  }
  error="Эта клавиша не поддерживается - выберите букву, цифру, F1-F12 или Space.";
  return false;
 }

 public override string ToString()=>string.Join(" + ",new[]{
  (Modifiers&2)!=0?"Ctrl":null,(Modifiers&1)!=0?"Alt":null,(Modifiers&4)!=0?"Shift":null,FormatKeyName(Key)
 }.Where(value=>value!=null));
}

public sealed partial class StudioWindow {
 UIElement BuildModulesPage() {
  var preferences=StudioPreferences.Load(StudioPreferences.DefaultPath).Translator;
  string themeValue=TranslationCardTheme.Find(preferences.OverlayTheme).Id;
  bool useImage=preferences.UseOverlayImage&&File.Exists(preferences.OverlayBackgroundImage);
  string overlayBgImage=preferences.OverlayBackgroundImage??"";
  double overlayBgOpacity=Math.Clamp(preferences.OverlayBackgroundOpacity<=0?0.32:preferences.OverlayBackgroundOpacity,0.08,0.85);
  Action markDraft=()=>{};
  var root=new StackPanel{MaxWidth=1310,Margin=new(12,2,12,10)};
  root.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Studio;component/TranslatorPrototypeTheme.xaml")});
  void SyncModuleTheme() {
   TranslatorSurface.Apply(root,activeInterfaceMode!="autohotpie"&&StudioTheme.IsLight);
   var p=StudioTheme.Palette;
   if(p!=null) {
    root.Resources["OrbitAccent"]=StudioTheme.Brush(p.Accent);
    root.Resources["OrbitFocus"]=StudioTheme.Brush(p.Accent);
    root.Resources["OrbitControlFocus"]=StudioTheme.Brush(p.Accent);
    root.Resources["OrbitAccentText"]=StudioTheme.Brush(StudioColor.OnAccent(p.Accent));
    root.Resources["OrbitSurface"]=StudioTheme.Brush(p.Surface);
    root.Resources["OrbitControl"]=StudioTheme.Brush(p.Control);
    root.Resources["OrbitStroke"]=StudioTheme.Brush(p.Border);
    root.Resources["OrbitControlStroke"]=StudioTheme.Brush(p.Border);
    root.Resources["OrbitText"]=StudioTheme.Brush(p.Text);
    root.Resources["OrbitMuted"]=StudioTheme.Brush(p.Muted);
    root.Resources["OrbitCanvas"]=StudioTheme.Brush(p.Canvas);
    root.Resources["TranslatorWell"]=StudioTheme.Brush(StudioColor.Mix(p.Canvas,p.Surface,.45));
    AltShellControls.ApplyPalette(root,activeInterfaceMode);
   }
   bool hasAppBg=!string.IsNullOrWhiteSpace(StudioPreferences.Current.BackgroundImage)&&File.Exists(StudioPreferences.Current.BackgroundImage);
   if(hasAppBg)root.Background=Brushes.Transparent;
   else root.SetResourceReference(Panel.BackgroundProperty,"OrbitCanvas");
  }
  SyncModuleTheme();
  root.Loaded+=(_,_)=>{StudioTheme.Changed+=SyncModuleTheme;SyncModuleTheme();};
  root.Unloaded+=(_,_)=>StudioTheme.Changed-=SyncModuleTheme;
  var page=new StackPanel{Margin=new(0,0,0,12)};
  var header=new Grid{Margin=new(0,0,0,17)};
  header.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  header.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  var heading=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  heading.Children.Add(new TextBlock{Text="Переводчик",FontSize=32,FontWeight=FontWeights.SemiBold,Margin=new(0,0,14,0)});
  var enabled=new CheckBox{Content="Включить переводчик",IsChecked=preferences.Enabled,VerticalAlignment=VerticalAlignment.Center};
  enabled.SetResourceReference(StyleProperty,"TranslatorPower");
  AutomationProperties.SetName(enabled,"Включить переводчик");
  heading.Children.Add(enabled);
  header.Children.Add(heading);
  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  header.Children.Add(actions);
  header.SizeChanged+=(_,change)=>Grid.SetRow(actions,change.NewSize.Width<660?1:0);
  page.Children.Add(header);
  root.Children.Add(page);
  var tabs=new TabControl();
  tabs.SetResourceReference(StyleProperty,"TranslatorTabs");
  AutomationProperties.SetName(tabs,"Настройки переводчика");
  StackPanel Tab(string name,string iconName) {
   var content=new StackPanel{Margin=new(19,17,19,17)};
   tabs.Items.Add(new TabItem{Header=name,Tag=TranslatorIcons.GeometryOf(iconName),Content=content});
   return content;
  }
  var pairTab=Tab("Перевод","lang");
  var startupTab=Tab("Запуск","launch");
  var windowTab=Tab("Окно","window");
  var shortcutsTab=Tab("Клавиши","keys");
  var packagesTab=Tab("Пакеты","download");
  packagesTab.Children.Add(TranslatorSurface.Text("Языковые пакеты",20,true));
  packagesTab.Children.Add(TranslatorSurface.Text("Для онлайн-перевода текста скачивать ничего не нужно.",13,false,"OrbitMuted"));
  var packageMode=Segments(packagesTab,"Назначение пакетов","ocr",("ocr","Текст на изображениях"),("model","Перевод без интернета"));
  var imagePackages=new StackPanel{Margin=new(0,12,0,0)};
  var offlinePackages=new StackPanel{Margin=new(0,12,0,0),Visibility=Visibility.Collapsed};
  packagesTab.Children.Add(imagePackages);packagesTab.Children.Add(offlinePackages);
  packageMode.SelectionChanged+=(_,_)=>{
   bool images=packageMode.SelectedIndex==0;
   imagePackages.Visibility=images?Visibility.Visible:Visibility.Collapsed;
   offlinePackages.Visibility=images?Visibility.Collapsed:Visibility.Visible;
  };
  var cards=new Grid();
  cards.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  cards.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  var leftCard=new ColumnDefinition();
  var gutter=new ColumnDefinition();
  var rightCard=new ColumnDefinition();
  cards.ColumnDefinitions.Add(leftCard);cards.ColumnDefinitions.Add(gutter);cards.ColumnDefinitions.Add(rightCard);
  cards.Children.Add(TranslatorSurface.Card(tabs));
  page.Children.Add(cards);
  StackPanel section=null;
  void Section(Panel parent,string title) {
   section=new StackPanel();
   section.Children.Add(TranslatorSurface.Text(title,17,true));
   parent.Children.Add(section);
  }
  CheckBox Flag(string label,bool value) {
   var box=new CheckBox{Content=label,IsChecked=value,Margin=new(0,5,0,6)};
   box.SetResourceReference(StyleProperty,"TranslatorPower");
   section.Children.Add(box);
   return box;
  }
  void Field(Panel parent,string label,Control input) {
   AutomationProperties.SetName(input,label);
   var caption=new Label{Content=label,Target=input,FontSize=13,Padding=new(0,8,0,4)};
   caption.SetResourceReference(ForegroundProperty,"OrbitMuted");
   parent.Children.Add(caption);
   parent.Children.Add(input);
  }
  TextBox Text(Panel parent,string label,string value) {
   var box=new TextBox{Text=value};
   Field(parent,label,box);
   return box;
  }
  ListBox Segments(Panel parent,string label,string current,params (string Value,string Caption)[] options) {
   var list=new ListBox{DisplayMemberPath="Caption",SelectedValuePath="Value",Margin=new(0,8,0,2)};
   list.SetResourceReference(StyleProperty,"TranslatorSegments");
   list.ItemsSource=options.Select(option=>new TranslatorChoice(option.Value,option.Caption)).ToArray();
   list.SelectedValue=current;
   if(list.SelectedIndex<0)list.SelectedIndex=0;
   AutomationProperties.SetName(list,label);
   parent.Children.Add(list);
   return list;
  }
  Section(startupTab,"Вызов переводчика");
  var shortcutLink=new DockPanel{Margin=new(0,12,0,0)};
  var shortcutButton=TranslatorSurface.Button(preferences.TranslateKey,()=>tabs.SelectedIndex=3);
  DockPanel.SetDock(shortcutButton,Dock.Right);shortcutLink.Children.Add(shortcutButton);
  shortcutLink.Children.Add(TranslatorSurface.Text("Перевести выделенное"));
  section.Children.Add(shortcutLink);
  var imageShortcutLink=new DockPanel{Margin=new(0,8,0,0)};
  var imageShortcutButton=TranslatorSurface.Button(string.IsNullOrWhiteSpace(preferences.ImageKey)?"Ctrl + Shift + E":preferences.ImageKey,()=>tabs.SelectedIndex=3);
  DockPanel.SetDock(imageShortcutButton,Dock.Right);imageShortcutLink.Children.Add(imageShortcutButton);
  imageShortcutLink.Children.Add(TranslatorSurface.Text("Перевести картинку"));
  section.Children.Add(imageShortcutLink);
  var screenShortcutLink=new DockPanel{Margin=new(0,8,0,0)};
  var screenShortcutButton=TranslatorSurface.Button(string.IsNullOrWhiteSpace(preferences.ScreenKey)?"Ctrl + Shift + Y":preferences.ScreenKey,()=>tabs.SelectedIndex=3);
  DockPanel.SetDock(screenShortcutButton,Dock.Right);screenShortcutLink.Children.Add(screenShortcutButton);
  screenShortcutLink.Children.Add(TranslatorSurface.Text("Перевести экран (игры)"));
  section.Children.Add(screenShortcutLink);
  var lookupShortcutLink=new DockPanel{Margin=new(0,8,0,0),Visibility=preferences.WordLookup?Visibility.Visible:Visibility.Collapsed};
  var lookupShortcutButton=TranslatorSurface.Button(string.IsNullOrWhiteSpace(preferences.WordLookupKey)?"Ctrl + Alt + D":preferences.WordLookupKey,()=>tabs.SelectedIndex=3);
  DockPanel.SetDock(lookupShortcutButton,Dock.Right);lookupShortcutLink.Children.Add(lookupShortcutButton);
  lookupShortcutLink.Children.Add(TranslatorSurface.Text("Слово под курсором"));
  section.Children.Add(lookupShortcutLink);

  section.Children.Add(TranslatorSurface.Rule());
  var openOnEmpty=Flag("Открывать окно ввода, если текст не выделен",preferences.OpenOnEmptySelection);
  var emptyModePanel=new StackPanel{Margin=new(0,2,0,0)};
  section.Children.Add(emptyModePanel);
  var emptyModeSegments=Segments(emptyModePanel,"Режим вызова без выделения",
   string.Equals(preferences.EmptyTranslateMode,"double",StringComparison.OrdinalIgnoreCase)?"double":"single",
   ("single","Сразу по клавише"),("double","По двойному нажатию"));
  var emptyModeHint=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  emptyModeHint.Margin=new(0,6,0,0);
  emptyModePanel.Children.Add(emptyModeHint);

  section.Children.Add(TranslatorSurface.Rule());
  var automatic=Flag("Показывать после паузы ввода",preferences.Automatic);
  var autoDetails=new StackPanel();
  section.Children.Add(autoDetails);
  var delayLabel=new DockPanel{Margin=new(0,7,0,0)};
  var delayValue=TranslatorSurface.Text("",14,true);
  DockPanel.SetDock(delayValue,Dock.Right);delayLabel.Children.Add(delayValue);
  delayLabel.Children.Add(TranslatorSurface.Text("Пауза"));
  autoDetails.Children.Add(delayLabel);
  var delay=new Slider{Minimum=200,Maximum=5000,TickFrequency=1,SmallChange=50,LargeChange=250,
   IsSnapToTickEnabled=true,Value=Math.Clamp(preferences.Delay,200,5000)};
  AutomationProperties.SetName(delay,"Пауза в миллисекундах");
  autoDetails.Children.Add(delay);

  var appFilterMode=Segments(autoDetails,"Режим фильтрации приложений",
   string.Equals(preferences.AutoAppFilterMode,TranslatorInput.FilterWhitelist,StringComparison.OrdinalIgnoreCase)?TranslatorInput.FilterWhitelist:TranslatorInput.FilterBlacklist,
   (TranslatorInput.FilterBlacklist,"Все, кроме чёрного списка"),(TranslatorInput.FilterWhitelist,"Только разрешённые"));
  var allowedApps=(preferences.Apps??"").Split(new[]{',',';','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
   .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  var excludedApps=(preferences.ExcludedApps??"").Split(new[]{',',';','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
   .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  bool IsBlacklistMode()=>string.Equals(appFilterMode.SelectedValue as string,TranslatorInput.FilterBlacklist,StringComparison.OrdinalIgnoreCase);
  List<string> ActiveAppList()=>IsBlacklistMode()?excludedApps:allowedApps;

  var appListHeader=new DockPanel{Margin=new(0,10,0,0)};
  var appListTitle=TranslatorSurface.Text("",15,true);
  var appChips=new WrapPanel{Margin=new(0,7,0,0)};
  Button resetBlacklist=null;
  void RefreshAppChips() {
   bool blacklist=IsBlacklistMode();
   appListTitle.Text=blacklist?"Чёрный список (исключения)":"Разрешённые приложения";
   if(resetBlacklist!=null)resetBlacklist.Visibility=blacklist?Visibility.Visible:Visibility.Collapsed;
   appChips.Children.Clear();
   var targetList=ActiveAppList();
   foreach(string app in targetList) {
    string appCopy=app;
    appChips.Children.Add(TranslatorSurface.Button(appCopy+"  ×",()=>{
     targetList.Remove(appCopy);RefreshAppChips();markDraft();
    },tip:"Исключить "+appCopy));
   }
  }
  resetBlacklist=TranslatorSurface.Button("Сбросить список",()=>{
   excludedApps.Clear();
   excludedApps.AddRange(TranslatorPreferences.DefaultExcludedApps.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries));
   RefreshAppChips();markDraft();
  },tip:"Восстановить защитный чёрный список по умолчанию");
  resetBlacklist.Padding=new(8,3,8,3);resetBlacklist.FontSize=11.5;
  DockPanel.SetDock(resetBlacklist,Dock.Right);
  appListHeader.Children.Add(resetBlacklist);
  appListHeader.Children.Add(appListTitle);
  autoDetails.Children.Add(appListHeader);

  var addRow=new DockPanel{Margin=new(0,8,0,0)};
  var appInput=new TextBox{MaxLength=70,ToolTip="Например, chrome.exe или notepad.exe",Margin=new(0,0,7,0)};
  AutomationProperties.SetName(appInput,"Имя программы");
  void AddAppName(string raw) {
   string app=raw.Trim();
   if(string.IsNullOrEmpty(app))return;
   if(app.IndexOfAny(Path.GetInvalidFileNameChars())>=0||app.Any(character=>character is ',' or ';'))
    throw new InvalidDataException("Укажите имя программы, например notepad.exe.");
   var targetList=ActiveAppList();
   if(!targetList.Contains(app,StringComparer.OrdinalIgnoreCase))targetList.Add(app);
   RefreshAppChips();markDraft();
  }
  void AddApp() {
   AddAppName(appInput.Text);
   appInput.Clear();
  }
  var addApp=TranslatorSurface.Button("Добавить",()=>Guard(AddApp));
  appInput.KeyDown+=(_,key)=>{if(key.Key==Key.Enter){Guard(AddApp);key.Handled=true;}};
  DockPanel.SetDock(addApp,Dock.Right);addRow.Children.Add(addApp);addRow.Children.Add(appInput);
  autoDetails.Children.Add(addRow);

  var runningPickerRow=new DockPanel{Margin=new(0,7,0,0)};
  var runningPicker=new ComboBox{MinHeight=32};
  runningPicker.SetResourceReference(BackgroundProperty,"TranslatorWell");
  AutomationProperties.SetName(runningPicker,"Добавить из запущенных окон");
  void PopulateRunningApps() {
   var names=new List<string>{"+ Добавить из запущенных программ…"};
   try {
    int selfPid=Environment.ProcessId;
    var found=Process.GetProcesses()
     .Where(p=>{try{return p.Id!=selfPid&&p.MainWindowHandle!=IntPtr.Zero&&!string.IsNullOrWhiteSpace(p.ProcessName);}catch{return false;}})
     .Select(p=>{try{return p.ProcessName+".exe";}catch{return null;}})
     .Where(n=>!string.IsNullOrEmpty(n))
     .Distinct(StringComparer.OrdinalIgnoreCase)
     .OrderBy(n=>n,StringComparer.OrdinalIgnoreCase);
    names.AddRange(found);
   }catch{}
   runningPicker.ItemsSource=names;
   runningPicker.SelectedIndex=0;
  }
  PopulateRunningApps();
  runningPicker.DropDownOpened+=(_,_)=>PopulateRunningApps();
  runningPicker.SelectionChanged+=(_,_)=>{
   if(runningPicker.SelectedIndex<=0||runningPicker.SelectedItem is not string chosen)return;
   Guard(()=>AddAppName(chosen));
   runningPicker.SelectedIndex=0;
  };
  runningPickerRow.Children.Add(runningPicker);
  autoDetails.Children.Add(runningPickerRow);
  autoDetails.Children.Add(appChips);
  var cloud=new CheckBox{Content="Разрешить автоматическую отправку в облачный сервис",
   IsChecked=preferences.AutomaticCloud,Margin=new(0,8,0,0)};
  cloud.SetResourceReference(StyleProperty,"TranslatorPower");
  autoDetails.Children.Add(cloud);
  RefreshAppChips();
  var automaticStatus=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,0)};
  section.Children.Add(automaticStatus);

  Section(shortcutsTab,"Горячие клавиши");
  string translateKey=preferences.TranslateKey;
  string speechKey=preferences.SpeakKey;
  string imageKey=string.IsNullOrWhiteSpace(preferences.ImageKey)?"Ctrl + Shift + E":preferences.ImageKey;
  string screenKey=string.IsNullOrWhiteSpace(preferences.ScreenKey)?"Ctrl + Shift + Y":preferences.ScreenKey;
  string wordLookupKey=string.IsNullOrWhiteSpace(preferences.WordLookupKey)?"Ctrl + Alt + D":preferences.WordLookupKey;
  Window ModuleDialog(string title,double width) {
   var dialog=new Window{Owner=this,Title=title,Width=width,MaxHeight=680,SizeToContent=SizeToContent.Height,
    WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize};
   StudioTheme.Apply(dialog);
   dialog.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Studio;component/TranslatorPrototypeTheme.xaml")});
   TranslatorSurface.Apply(dialog,StudioTheme.IsLight);
   dialog.SetResourceReference(BackgroundProperty,"OrbitSurface");
   return dialog;
  }
  Button Shortcut(Panel parent,string title,string current,Action<Button> change) {
   var row=new DockPanel{Margin=new(0,11,0,0)};
   Button button=null;
   button=TranslatorSurface.Button(current,()=>change(button),tip:title);
   DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
   row.Children.Add(TranslatorSurface.Text(title));
   parent.Children.Add(row);
   return button;
  }
  void BindShortcut(Button button,int kind) {
   string current=kind switch {0=>translateKey,1=>speechKey,2=>imageKey,3=>screenKey,_=>wordLookupKey};
   string title=kind switch {0=>"Перевод выделения",1=>"Озвучивание выделения",2=>"Перевод картинки",3=>"Игровой перевод экрана",_=>"Слово под курсором"};
   var dialog=ModuleDialog(title,430);
   var panel=new StackPanel{Margin=new(18)};
   panel.Children.Add(TranslatorSurface.Text("Нажмите нужное сочетание клавиш на клавиатуре.\nМожно также выбрать модификатор и клавишу вручную ниже.",12.5,false,"OrbitMuted"));

   string capturedValue=current;
   var captureKeyText=new TextBlock{Text=current,FontSize=20,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,2,0,4)};
   captureKeyText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
   var captureSub=TranslatorSurface.Text("Кликните сюда и нажмите комбинацию (например, Ctrl + Q или Alt + F2)",11.5,false,"OrbitMuted");
   captureSub.HorizontalAlignment=HorizontalAlignment.Center;
   var captureInner=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
   captureInner.Children.Add(captureKeyText);
   captureInner.Children.Add(captureSub);
   var captureBox=new Border {
    CornerRadius=new(11),BorderThickness=new(1.5),Padding=new(14,14,14,14),Margin=new(0,10,0,12),
    Child=captureInner,Focusable=true,Cursor=System.Windows.Input.Cursors.Hand
   };
   captureBox.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
   captureBox.SetResourceReference(Border.BorderBrushProperty,"OrbitAccent");
   AutomationProperties.SetName(captureBox,"Поле захвата сочетания клавиш");
   panel.Children.Add(captureBox);

   var mod=new ComboBox{ItemsSource=new[]{"Ctrl","Alt","Ctrl + Alt","Ctrl + Shift","Alt + Shift","Ctrl + Alt + Shift"}};
   var letter=new ComboBox{ItemsSource=TranslatorChord.AllKeyNames};
   bool syncingBoxes=false;
   void SyncBoxesFromString(string raw) {
    syncingBoxes=true;
    try {
     var parts=raw.Split(" + ",StringSplitOptions.TrimEntries);
     mod.SelectedItem=string.Join(" + ",parts.SkipLast(1));
     letter.SelectedItem=parts.LastOrDefault();
     if(mod.SelectedIndex<0)mod.SelectedIndex=0;
     if(letter.SelectedIndex<0)letter.SelectedIndex=0;
    } finally {syncingBoxes=false;}
   }
   SyncBoxesFromString(current);
   var conflict=TranslatorSurface.Text("",12.5);
   conflict.Margin=new(0,6,0,0);

   bool IsTaken(string value)=>
    (kind!=0&&value==translateKey)||(kind!=1&&value==speechKey)||(kind!=2&&value==imageKey)||
    (kind!=3&&value==screenKey)||(kind!=4&&value==wordLookupKey);

   void ApplyCandidate(string value) {
    capturedValue=value;
    captureKeyText.Text=value;
    SyncBoxesFromString(value);
    if(IsTaken(value)) {
     conflict.Text="Сочетание уже назначено другому действию переводчика.";
     conflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
    } else {
     conflict.Text="Сочетание свободно - нажмите «Назначить».";
     conflict.SetResourceReference(TextBlock.ForegroundProperty,"TranslatorMint");
    }
   }

   captureBox.MouseLeftButtonDown+=(_,_)=>captureBox.Focus();
   captureBox.GotKeyboardFocus+=(_,_)=>captureSub.Text="Ожидание нажатия… (нажмите Ctrl/Alt + клавиша, Esc - отмена)";
   captureBox.LostKeyboardFocus+=(_,_)=>captureSub.Text="Кликните сюда и нажмите комбинацию (например, Ctrl + Q или Alt + F2)";
   captureBox.PreviewKeyDown+=(_,e)=>{
    var k=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
    if(k==System.Windows.Input.Key.Escape){StudioModalHost.Close(dialog,false);e.Handled=true;return;}
    if(k==System.Windows.Input.Key.Tab)return;
    e.Handled=true;
    if(TranslatorChord.TryFromKeyEvent(e,out var chord,out string err)) {
     ApplyCandidate(chord.ToString());
    } else if(!string.IsNullOrEmpty(err)) {
     conflict.Text=err;
     conflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
    }
   };

   var manualGrid=new Grid();
   manualGrid.ColumnDefinitions.Add(new(){Width=new GridLength(1.2,GridUnitType.Star)});
   manualGrid.ColumnDefinitions.Add(new(){Width=new GridLength(10)});
   manualGrid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
   var modWrap=new StackPanel();Field(modWrap,"Модификатор",mod);Grid.SetColumn(modWrap,0);manualGrid.Children.Add(modWrap);
   var keyWrap=new StackPanel();Field(keyWrap,"Клавиша",letter);Grid.SetColumn(keyWrap,2);manualGrid.Children.Add(keyWrap);
   panel.Children.Add(manualGrid);
   mod.SelectionChanged+=(_,_)=>{if(!syncingBoxes&&mod.SelectedItem!=null&&letter.SelectedItem!=null)ApplyCandidate(TranslatorChord.Parse(mod.SelectedItem+" + "+letter.SelectedItem).ToString());};
   letter.SelectionChanged+=(_,_)=>{if(!syncingBoxes&&mod.SelectedItem!=null&&letter.SelectedItem!=null)ApplyCandidate(TranslatorChord.Parse(mod.SelectedItem+" + "+letter.SelectedItem).ToString());};

   panel.Children.Add(conflict);
   var footerBtns=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};
   var cancelBtn=TranslatorSurface.Button("Отмена",()=>StudioModalHost.Close(dialog,false));cancelBtn.IsCancel=true;cancelBtn.Margin=new(0,0,8,0);
   var confirm=TranslatorSurface.Button("Назначить",()=>{
    string value=TranslatorChord.Parse(capturedValue).ToString();
    if(IsTaken(value)){conflict.Text="Сочетание уже назначено другому действию переводчика.";conflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");return;}
    if(kind==0)translateKey=value;else if(kind==1)speechKey=value;else if(kind==2)imageKey=value;else if(kind==3)screenKey=value;else wordLookupKey=value;
    button.Content=value;markDraft();StudioModalHost.Close(dialog,true);
   },true);
   confirm.Margin=new(0);
   footerBtns.Children.Add(cancelBtn);
   footerBtns.Children.Add(confirm);
   panel.Children.Add(footerBtns);
   dialog.Content=panel;
   panel.Loaded+=(_,_)=>captureBox.Focus();
   StudioModalHost.Show(this,dialog);
  }
  Shortcut(section,"Перевести выделенное",translateKey,button=>BindShortcut(button,0));
  Shortcut(section,"Перевести картинку",imageKey,button=>BindShortcut(button,2));
  Shortcut(section,"Перевести экран (игры)",screenKey,button=>BindShortcut(button,3));
  Shortcut(section,"Озвучить выделенное",speechKey,button=>BindShortcut(button,1));
  var lookupRow=new DockPanel{Margin=new(0,11,0,0)};
  Button lookupKeyButton=null;
  lookupKeyButton=TranslatorSurface.Button(wordLookupKey,()=>BindShortcut(lookupKeyButton,4),tip:"Слово под курсором");
  DockPanel.SetDock(lookupKeyButton,Dock.Right);
  lookupRow.Children.Add(lookupKeyButton);
  var lookup=new CheckBox{Content="Слово под курсором",IsChecked=preferences.WordLookup,VerticalAlignment=VerticalAlignment.Center};
  lookup.SetResourceReference(StyleProperty,"TranslatorPower");
  lookupRow.Children.Add(lookup);
  section.Children.Add(lookupRow);

  // Dictionary tools card (shown cleanly when learning / word lookup is active)
  var dictCardBody=new StackPanel();
  dictCardBody.Children.Add(TranslatorSurface.Text("Словарь и обучение",14.5,true));
  TranslationLibrary.AddDictionaryControls(dictCardBody);
  var dictionarySection=new Border {
   CornerRadius=new(11),BorderThickness=new(1),Padding=new(12,10,12,10),Margin=new(0,12,0,0),
   Child=dictCardBody,Visibility=preferences.WordLookup?Visibility.Visible:Visibility.Collapsed
  };
  dictionarySection.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  dictionarySection.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  section.Children.Add(dictionarySection);

  section.Children.Add(TranslatorSurface.Rule());

  // Collapsible Advanced Parameters & Components (clean progressive disclosure, stays in WPF visual tree!)
  bool advancedExpanded=false;
  var advancedBody=new StackPanel{Visibility=Visibility.Collapsed,Margin=new(0,8,0,0)};
  var advChevron=TranslatorIcons.Create("chevron-right",14,colorResource:"OrbitAccent");
  advChevron.Margin=new(0,0,8,0);
  var advHeaderInner=new DockPanel();
  DockPanel.SetDock(advChevron,Dock.Left);
  advHeaderInner.Children.Add(advChevron);
  var advTitleStack=new StackPanel();
  advTitleStack.Children.Add(TranslatorSurface.Text("Расширенные параметры и компоненты",14,true));
  advTitleStack.Children.Add(TranslatorSurface.Text("Захват игр (GDI / WGC / DXGI), режим без хука и модули",12,false,"OrbitMuted"));
  advHeaderInner.Children.Add(advTitleStack);
  var advancedToggle=new Button {
   Content=advHeaderInner,HorizontalContentAlignment=HorizontalAlignment.Stretch,
   Padding=new(11,9,11,9),BorderThickness=new(1)
  };
  advancedToggle.SetResourceReference(BackgroundProperty,"TranslatorWell");
  advancedToggle.SetResourceReference(BorderBrushProperty,"OrbitStroke");
  AutomationProperties.SetName(advancedToggle,"Расширенные параметры и компоненты");
  void SetAdvancedExpanded(bool open) {
   advancedExpanded=open;
   advancedBody.Visibility=advancedExpanded?Visibility.Visible:Visibility.Collapsed;
   var nextIcon=TranslatorIcons.Create(advancedExpanded?"chevron-down":"chevron-right",14,colorResource:"OrbitAccent");
   var inner=nextIcon.Child;
   nextIcon.Child=null;
   advChevron.Child=inner;
  }
  advancedToggle.Click+=(_,_)=>SetAdvancedExpanded(!advancedExpanded);
  section.Children.Add(advancedToggle);
  section.Children.Add(advancedBody);

  CheckBox AdvFlag(string label,bool value) {
   var box=new CheckBox{Content=label,IsChecked=value,Margin=new(0,5,0,6)};
   box.SetResourceReference(StyleProperty,"TranslatorPower");
   advancedBody.Children.Add(box);
   return box;
  }
  var screenFreeze=AdvFlag("Замораживать кадр игры при переводе экрана",preferences.ScreenFreezeFrame);
  var live=AdvFlag("Живой перевод · повторное нажатие останавливает",preferences.LiveScreen);
  var windowOnly=AdvFlag("Активное окно · WGC изолирует, GDI и DXGI обрезают экран",preferences.WindowOnly);
  var noHook=AdvFlag("Без клавиатурного хука · без замены по Tab",preferences.NoHook);
  var autoPasteImage=AdvFlag("Автовставка свежего скриншота при открытии перевода картинок",preferences.AutoPasteImageOnOpen);
  var upload=AdvFlag("Разрешить отправку картинок выбранному сервису",preferences.AllowImageUpload);
  var captureEngine=new ComboBox{ItemsSource=new[]{"GDI","WGC","DXGI"},SelectedItem=preferences.CaptureEngine};
  Field(advancedBody,"Захват монитора",captureEngine);
  var ocrEngine=new ComboBox{ItemsSource=new[]{"Auto","Windows","Local","PaddleOCR","Tesseract"},SelectedItem=string.IsNullOrWhiteSpace(preferences.OcrEngine)?"Windows":preferences.OcrEngine};
  var packageState=TranslatorSurface.Text("",12,true);
  var engineRow=new WrapPanel();
  engineRow.Children.Add(TranslatorSurface.Text("Распознавание текста   ",13,true));
  engineRow.Children.Add(ocrEngine);
  AutomationProperties.SetName(ocrEngine,"Распознавание текста (движок OCR)");
  var activateLocal=TranslatorSurface.Button("Выбрать Auto",()=>{ocrEngine.SelectedItem="Auto";markDraft();});
  activateLocal.Margin=new(8,0,0,0);
  void CheckEngine(){
   activateLocal.Visibility=ocrEngine.SelectedItem as string is "Auto" or "Local"?Visibility.Collapsed:Visibility.Visible;
  }
  engineRow.Children.Add(activateLocal);CheckEngine();
  ocrEngine.SelectionChanged+=(_,_)=>CheckEngine();
  imagePackages.Children.Add(engineRow);
  imagePackages.Children.Add(TranslatorSurface.Text("Выберите Auto для локальных пакетов с резервом на Windows. После смены режима сохраните настройки и перезапустите Runtime.",12,false,"OrbitMuted"));
  OcrPackages.Controls(imagePackages,packageState,CheckEngine);
  imagePackages.Children.Add(packageState);
  imagePackages.Children.Add(TranslatorSurface.Text("Auto выбирает локальные пакеты при их наличии с резервом на Windows OCR.\nЯвный выбор (Windows / Local / PaddleOCR / Tesseract) фиксирует движок для файлов, буфера и экрана.",11.5,false,"OrbitMuted"));
  TranslationLibrary.AddComponentInstallControls(advancedBody,false);
  var screenHint=TranslatorSurface.Text("Для полноэкранных игр используйте режим «Окно без рамок» (Borderless).\nВ открытом оверлее можно выделить нужную область мышью.",12.5,false,"OrbitMuted");
  screenHint.Margin=new(0,6,0,4);
  advancedBody.Children.Add(screenHint);

  section.Children.Add(TranslatorSurface.Rule());
  section.Children.Add(TranslatorSurface.Text("Заменить выделение   ·   Tab"));
  section.Children.Add(TranslatorSurface.Text("Вставить картинку в окне   ·   Ctrl + V"));
  section.Children.Add(TranslatorSurface.Text("Выделить область экрана   ·   перетягивание мышью"));
  section.Children.Add(TranslatorSurface.Text("Закрыть окно   ·   Esc"));

  var searchHeader=new DockPanel();
  var filter=new TextBox{Visibility=Visibility.Collapsed,Margin=new(0,7,0,1)};
  AutomationProperties.SetName(filter,"Поиск языков · название или код");
  var search=TranslatorSurface.IconButton("search",()=>{
   if(filter.IsVisible){filter.Clear();filter.Visibility=Visibility.Collapsed;}
   else{filter.Visibility=Visibility.Visible;filter.Focus();}
  },"Поиск языков",14);
  search.Margin=new(0);
  DockPanel.SetDock(search,Dock.Right);searchHeader.Children.Add(search);
  searchHeader.Children.Add(TranslatorSurface.Text("Языки",17,true));
  pairTab.Children.Add(searchHeader);pairTab.Children.Add(filter);
  var sourceLanguage=new ComboBox{DisplayMemberPath="Caption",SelectedValuePath="Value"};
  var targetLanguage=new ComboBox{DisplayMemberPath="Caption",SelectedValuePath="Value"};
  foreach(var box in new[]{sourceLanguage,targetLanguage})box.SetResourceReference(BackgroundProperty,"TranslatorWell");
  var languageRow=new Grid();
  languageRow.ColumnDefinitions.Add(new ColumnDefinition());
  languageRow.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  languageRow.ColumnDefinitions.Add(new ColumnDefinition());
  var fromPanel=new StackPanel();var toPanel=new StackPanel();
  Field(fromPanel,"Исходный язык",sourceLanguage);Field(toPanel,"Язык перевода",targetLanguage);
  Grid.SetColumn(toPanel,2);languageRow.Children.Add(fromPanel);languageRow.Children.Add(toPanel);
  pairTab.Children.Add(languageRow);
  var pairButtons=new WrapPanel{Margin=new(0,10,0,0)};
  pairTab.Children.Add(pairButtons);
  var favoriteValues=(preferences.FavoritePairs??Array.Empty<string>()).Where(PairIsKnown).Distinct().Take(12).ToList();
  var favorites=new WrapPanel();
  pairButtons.Children.Add(favorites);
  var pairNoticeRow=new DockPanel{Margin=new(0,9,0,0)};
  var quickPairAction=TranslatorSurface.Button("",()=>{});
  quickPairAction.Padding=new(9,4,9,4);quickPairAction.FontSize=12;quickPairAction.Margin=new(8,0,0,0);
  quickPairAction.Visibility=Visibility.Collapsed;
  DockPanel.SetDock(quickPairAction,Dock.Right);
  pairNoticeRow.Children.Add(quickPairAction);
  var pairNoticeIcon=TranslatorIcons.Create("info",14,colorResource:"OrbitMuted");
  pairNoticeIcon.Margin=new(0,0,6,0);
  DockPanel.SetDock(pairNoticeIcon,Dock.Left);
  pairNoticeRow.Children.Add(pairNoticeIcon);
  var pairNotice=TranslatorSurface.Text("",13,false,"OrbitMuted");
  pairNoticeRow.Children.Add(pairNotice);
  pairTab.Children.Add(pairNoticeRow);
  pairTab.Children.Add(TranslatorSurface.Rule());

  var providerHeading=new DockPanel();
  pairTab.Children.Add(providerHeading);
  var provider=new ComboBox{DisplayMemberPath="Caption",SelectedValuePath="Value",MinHeight=58,Margin=new(0,8,0,0)};
  provider.SetResourceReference(StyleProperty,"TranslatorProviders");

  static string MethodName(string value)=>value switch {
   FirefoxDesktopTranslator.Provider or FirefoxDesktopTranslator.MicrosoftWebProvider
    or FirefoxDesktopTranslator.DeepLWebProvider or FirefoxDesktopTranslator.YandexWebProvider=>"В фоне",
   "google-http" or "microsoft-http" or "yandex-http"=>"HTTP + резерв",
   TranslatorBrowserBridge.Provider=>"В моём браузере",
   "google" or "microsoft" or "deepl" or "yandex"=>"Через API",
   _=>""
  };
  static (string Value,string Caption)[] GroupMethods(string group)=>group switch {
   "google"=>[("google-http","HTTP + резерв"),(FirefoxDesktopTranslator.Provider,"В фоне"),(TranslatorBrowserBridge.Provider,"В моём браузере"),("google","Через API")],
   "microsoft"=>[("microsoft-http","HTTP + резерв"),(FirefoxDesktopTranslator.MicrosoftWebProvider,"В фоне"),("microsoft","Через API")],
   "deepl"=>[(FirefoxDesktopTranslator.DeepLWebProvider,"В фоне"),("deepl","Через API")],
   "yandex"=>[("yandex-http","HTTP + резерв"),(FirefoxDesktopTranslator.YandexWebProvider,"В фоне"),("yandex","Через API")],
   _=>Array.Empty<(string,string)>()
  };

  string googleMethod=TranslatorService.ServiceGroup(preferences.Provider)=="google"?preferences.Provider:
   TranslatorService.ServiceGroup(preferences.GoogleMethod)=="google"?preferences.GoogleMethod:"google-http";
  string microsoftMethod=TranslatorService.ServiceGroup(preferences.Provider)=="microsoft"?preferences.Provider:
   TranslatorService.ServiceGroup(preferences.MicrosoftMethod)=="microsoft"?preferences.MicrosoftMethod:"microsoft-http";
  string deeplMethod=TranslatorService.ServiceGroup(preferences.Provider)=="deepl"?preferences.Provider:
   TranslatorService.ServiceGroup(preferences.DeepLMethod)=="deepl"?preferences.DeepLMethod:FirefoxDesktopTranslator.DeepLWebProvider;
  string yandexMethod=TranslatorService.ServiceGroup(preferences.Provider)=="yandex"?preferences.Provider:
   TranslatorService.ServiceGroup(preferences.YandexMethod)=="yandex"?preferences.YandexMethod:"yandex-http";
  string backgroundBrowser=preferences.BackgroundBrowser;
  string backgroundSpeedMode=preferences.BackgroundSpeedMode is FirefoxDesktopTranslator.SpeedFast or FirefoxDesktopTranslator.SpeedRelease
   ?preferences.BackgroundSpeedMode:FirefoxDesktopTranslator.SpeedNormal;
  double backgroundIdleMinutes=Math.Clamp(preferences.BackgroundIdleMinutes<=0?FirefoxDesktopTranslator.DefaultIdleMinutes:preferences.BackgroundIdleMinutes,0.5,30.0);
  string extensionBrowser=preferences.ExtensionBrowser;
  bool awaitingExtensionConfirm=false;
  static string FormatMinutes(double minutes)=>minutes.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" мин";
  static string SpeedLabel(string mode,double minutes)=>mode switch {
   FirefoxDesktopTranslator.SpeedFast=>"Быстрый",
   FirefoxDesktopTranslator.SpeedRelease=>"Освобождение",
   _=>$"Обычный ({FormatMinutes(minutes)})"
  };

  string MethodForGroup(string group)=>group switch {
   "google"=>googleMethod,"microsoft"=>microsoftMethod,"deepl"=>deeplMethod,"yandex"=>yandexMethod,_=>group
  };
  void SetMethodForGroup(string group,string value) {
   switch(group) {
    case "google":googleMethod=value;break;
    case "microsoft":microsoftMethod=value;break;
    case "deepl":deeplMethod=value;break;
    case "yandex":yandexMethod=value;break;
   }
  }
  string SelectedProvider()=>MethodForGroup(provider.SelectedValue as string);

  provider.ItemsSource=new TranslatorProviderChoice[] {
   new("google","Google Translate","HTTP (~60-150 мс), браузер или API",TranslatorIcons.GeometryOf("globe")),
   new("microsoft","Microsoft Translator","HTTP (~115-170 мс, 3 стиля и варианты), в фоне или API",TranslatorIcons.GeometryOf("globe")),
   new("deepl","DeepL","API (быстрее всего, :fx бесплатно) или в фоне",TranslatorIcons.GeometryOf("globe")),
   new("yandex","Яндекс Переводчик","HTTP (~125-380 мс), в фоне или API",TranslatorIcons.GeometryOf("globe")),
   new("cloud-llm","LLM через API","Облачная модель · 7 режимов",TranslatorIcons.GeometryOf("globe")),
   new("opus","OPUS-MT","Офлайн · русский и английский (~100-400 мс)",TranslatorIcons.GeometryOf("cpu")),
   new("gemma","TranslateGemma 4B","Офлайн · через Ollama",TranslatorIcons.GeometryOf("cpu")),
   new("local-llm","Локальная LLM","На этом компьютере · 7 режимов",TranslatorIcons.GeometryOf("cpu"))
  };
  provider.SelectedValue=TranslatorService.ServiceGroup(preferences.Provider);
  if(provider.SelectedIndex<0)provider.SelectedIndex=0;
  AutomationProperties.SetName(provider,"Сервис перевода");
  pairTab.Children.Add(provider);
  var downloads=new StackPanel{Margin=new(0,8,0,8)};
  pairTab.Children.Add(downloads);
  var modelInfo=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  downloads.Children.Add(modelInfo);
  var download=new Button{Content="Загрузить модель",Padding=new(12,6,12,6),HorizontalAlignment=HorizontalAlignment.Left};
  downloads.Children.Add(download);
  CancellationTokenSource downloading=null;
  offlinePackages.Children.Add(TranslatorSurface.Text("После установки выберите модель на вкладке «Перевод».",13,false,"OrbitMuted"));
  var offlineStatus=TranslatorSurface.Text("",13,true);
  Button opusButton=new(),gemmaButton=new();
  var removeOpus=new Button{Content="Удалить"};
  void ModelRow(string name,string hint,Button button,Button remove=null){
   var row=new StackPanel{Margin=new(0,18,0,8)};
   row.Children.Add(TranslatorSurface.Text(name,16,true));
   row.Children.Add(TranslatorSurface.Text(hint,12,false,"OrbitMuted"));
   var actions=new WrapPanel{Margin=new(0,8,0,0)};
   actions.Children.Add(button);
   if(remove!=null){remove.Margin=new(8,0,0,0);actions.Children.Add(remove);}
   row.Children.Add(actions);offlinePackages.Children.Add(row);
  }
  ModelRow("OPUS-MT","Русский ↔ Английский · около 235 МБ + окружение Python 3.12",opusButton,removeOpus);
  ModelRow("TranslateGemma 4B","Около 3 ГБ · общая модель Ollama. Удаляется через Ollama.",gemmaButton);
  offlinePackages.Children.Add(offlineStatus);
  bool? gemmaReady=null;
  void ModelState(){
   bool ready=TranslationModels.OpusInstalled;
   opusButton.Content=ready?"Установлено · проверить":"Скачать OPUS-MT";
   removeOpus.Visibility=TranslationModels.OpusFiles(TranslationModels.Root).Length>0?Visibility.Visible:Visibility.Collapsed;
   gemmaButton.Content=gemmaReady switch{true=>"Установлено · обновить",false=>"Скачать TranslateGemma",null=>"Проверить и скачать через Ollama"};
  }
  offlinePackages.IsVisibleChanged+=async (_,_)=>{
   if(!offlinePackages.IsVisible||downloading!=null)return;
   ModelState();
   var found=await TranslationModels.GemmaInstalled();
   if(!Dispatcher.HasShutdownStarted)_=Dispatcher.BeginInvoke(new Action(()=>{if(downloading==null&&offlinePackages.IsVisible){gemmaReady=found;ModelState();}}));
  };
  removeOpus.Click+=(_,_)=>{
   if(downloading!=null||StudioModalHost.Notify(this,"Удалить модели OPUS-MT? Окружение Python и настройки останутся.","Удаление моделей",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   try{
    TranslationModels.RemoveOpus(TranslationModels.Root);
    offlineStatus.Text="Модели OPUS-MT удалены.";ModelState();
    if(SelectedProvider()=="opus")download.Content="Загрузить модель";
   }catch(Exception e){offlineStatus.Text=e.Message;}
  };
  download.Click+=async (_,_)=>await InstallOffline(SelectedProvider(),download,modelInfo);
  opusButton.Click+=async (_,_)=>await InstallOffline("opus",opusButton,offlineStatus);
  gemmaButton.Click+=async (_,_)=>await InstallOffline("gemma",gemmaButton,offlineStatus);
  async Task InstallOffline(string id,Button trigger,TextBlock progressLabel){
   if(downloading!=null){downloading.Cancel();return;}
   using var work=new CancellationTokenSource();
   downloading=work;
   foreach(var b in new[]{download,opusButton,gemmaButton,removeOpus})b.IsEnabled=b==trigger;
   trigger.Content="Отменить загрузку";
   provider.IsEnabled=false;
   try {
    progressLabel.Text="Подготовка…";
    Func<string,bool> askManual=installerPath=>Dispatcher.Invoke(()=>
     StudioModalHost.Notify(this,
      "Автоматическая установка Python 3.12 не завершилась.\nЗапустить официальный установщик Python 3.12 в интерактивном режиме?",
      "Установка Python 3.12",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.Yes)==MessageBoxResult.Yes);
    await TranslationModels.Install(id,new Progress<string>(message=>{if(downloading==work)progressLabel.Text=message;}),work.Token,askManual);
    if(id=="gemma")gemmaReady=true;
    progressLabel.Text="Модель готова. Сохраните настройки переводчика.";
   }catch(OperationCanceledException){progressLabel.Text="Загрузка отменена.";}
   catch(PythonSetupRequiredException e) {
    progressLabel.Text=e.Message;
    if(StudioModalHost.Notify(this,e.Message+"\n\nОткрыть страницу загрузки Python 3.12 (x64) в браузере?",
     "Требуется Python 3.12",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.Yes)==MessageBoxResult.Yes) {
     try{using var _=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.DownloadUrl){UseShellExecute=true});}catch{}
    }
   }
   catch(Exception e){
    progressLabel.Text=id=="gemma"?"Проверьте Ollama: "+e.Message:"Ошибка установки: "+e.Message;
    if(id=="gemma"&&PythonRuntime.FindOllama()==null&&
       StudioModalHost.Notify(this,"Ollama не найдена на компьютере.\nОткрыть официальную страницу загрузки Ollama для Windows?",
        "Требуется Ollama",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.Yes)==MessageBoxResult.Yes) {
     try{using var _=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PythonRuntime.OllamaDownloadPageUrl){UseShellExecute=true});}catch{}
    }
   }
   finally{
    downloading=null;provider.IsEnabled=true;
    ModelState();
    foreach(var item in new[]{download,opusButton,gemmaButton,removeOpus})item.IsEnabled=true;
    bool ready=SelectedProvider()=="opus"&&File.Exists(Path.Combine(TranslationModels.Root,"opus-env","ready"));
    download.Content=ready?"Проверить и обновить":"Загрузить модель";
   }
  }
  provider.SetResourceReference(BackgroundProperty,"TranslatorWell");
  var activeConnection=TranslatorSurface.Text("",13,false,"OrbitMuted");
  activeConnection.Margin=new(0,8,0,0);pairTab.Children.Add(activeConnection);
  var capabilityCardBody=new StackPanel();
  var capabilitySummaryText=TranslatorSurface.Text("",12,false,"OrbitMuted");
  var capabilitySpeedText=TranslatorSurface.Text("",12,false,"OrbitText");
  capabilitySpeedText.Margin=new(0,4,0,0);
  AutomationProperties.SetName(capabilitySpeedText,"Рекомендация по скорости перевода");
  var capabilityKeyBadge=TranslatorSurface.Text("",12,true,"TranslatorMint");
  capabilityKeyBadge.Margin=new(0,4,0,0);
  var controlCheckRow=new WrapPanel{Margin=new(0,8,0,0)};
  var controlCheckStatus=TranslatorSurface.Text("",12,false,"OrbitMuted");
  controlCheckStatus.Margin=new(0,5,0,0);
  var controlCheckBtn=TranslatorSurface.ActionButton("play","Контрольный перевод",()=>{},tip:"Проверить ключ API, сеть и защиту от капчи",iconSize:13);
  controlCheckBtn.Margin=new(0,0,8,0);
  controlCheckRow.Children.Add(controlCheckBtn);
  var openStorageBtn=TranslatorSurface.ActionButton("download","Языковые пакеты",()=>{
   tabs.SelectedIndex=4;
   packageMode.SelectedIndex=SelectedProvider() is "opus" or "gemma"?1:0;
   Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>packageMode.BringIntoView()));
  },tip:"Скачать или удалить языки для изображений и офлайн-модели",iconSize:14);
  openStorageBtn.Margin=new(0);
  controlCheckRow.Children.Add(openStorageBtn);
  capabilityCardBody.Children.Add(capabilitySummaryText);
  capabilityCardBody.Children.Add(capabilitySpeedText);
  capabilityCardBody.Children.Add(capabilityKeyBadge);
  capabilityCardBody.Children.Add(controlCheckRow);
  capabilityCardBody.Children.Add(controlCheckStatus);
  var capabilityCard=new Border{CornerRadius=new(10),BorderThickness=new(1),Padding=new(12,9,12,9),Margin=new(0,8,0,4),Child=capabilityCardBody};
  capabilityCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  capabilityCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  pairTab.Children.Add(capabilityCard);
  var privacyRow=new DockPanel{Margin=new(0,9,0,0)};
  var privacyIcon=TranslatorIcons.Create("shield",14,colorResource:"TranslatorMint");
  privacyIcon.Margin=new(0,0,6,0);
  DockPanel.SetDock(privacyIcon,Dock.Left);
  privacyRow.Children.Add(privacyIcon);
  var privacy=TranslatorSurface.Text("",13,false,"TranslatorMint");
  privacyRow.Children.Add(privacy);
  pairTab.Children.Add(privacyRow);
  pairTab.Children.Add(TranslatorSurface.Rule());

  var stylesPanel=new StackPanel();
  pairTab.Children.Add(stylesPanel);
  stylesPanel.Children.Add(TranslatorSurface.Text("Стиль и режим по умолчанию",15,true));
  var toneSegments=Segments(stylesPanel,"Стиль по умолчанию",preferences.DefaultTone.ToString(),
   (nameof(TranslatorTone.Neutral),"Обычный"),(nameof(TranslatorTone.Conversational),"Разговорный"),(nameof(TranslatorTone.Business),"Деловой"));
  var tonePicker=new ComboBox{DisplayMemberPath="Caption",SelectedValuePath="Value",Margin=new(0,8,0,2),MinHeight=34};
  tonePicker.SetResourceReference(BackgroundProperty,"TranslatorWell");
  tonePicker.ItemsSource=TranslatorLanguages.AllTones.Select(item=>new TranslatorChoice(item.ToString(),TranslatorLanguages.ToneName(item))).ToArray();
  tonePicker.SelectedValue=preferences.DefaultTone.ToString();
  if(tonePicker.SelectedIndex<0)tonePicker.SelectedIndex=0;
  AutomationProperties.SetName(tonePicker,"Режим обработки по умолчанию");
  stylesPanel.Children.Add(tonePicker);
  var customInstructionPanel=new StackPanel{Margin=new(0,6,0,0)};
  var customInstruction=Text(customInstructionPanel,"Инструкция для LLM (режим «Своя инструкция»)",preferences.CustomInstruction??"");
  customInstruction.MaxLength=400;
  customInstruction.ToolTip="Например: переводи лаконично и оставляй технические термины на английском";
  stylesPanel.Children.Add(customInstructionPanel);
  var toneHintRow=new WrapPanel{Margin=new(0,8,0,0),VerticalAlignment=VerticalAlignment.Center};
  var toneHint=TranslatorSurface.Text("",13,false,"OrbitMuted");
  toneHintRow.Children.Add(toneHint);
  var quickStyleSwitches=new WrapPanel{Margin=new(0,7,0,0)};
  var switchToBing=TranslatorSurface.Button("Microsoft Translator (3 стиля без ключа)",()=>{
   microsoftMethod="microsoft-http";
   provider.SelectedValue="microsoft";
  });
  switchToBing.Padding=new(9,4,9,4);switchToBing.FontSize=12;switchToBing.Margin=new(0,0,6,5);
  var switchToLlm=TranslatorSurface.Button("Локальная LLM (7 режимов)",()=>{
   provider.SelectedValue="local-llm";
  });
  switchToLlm.Padding=new(9,4,9,4);switchToLlm.FontSize=12;switchToLlm.Margin=new(0,0,0,5);
  quickStyleSwitches.Children.Add(switchToBing);
  quickStyleSwitches.Children.Add(switchToLlm);
  stylesPanel.Children.Add(toneHintRow);
  stylesPanel.Children.Add(quickStyleSwitches);

  TranslatorTone selectedDefaultTone=preferences.DefaultTone;
  bool updatingToneControls=false;
  void SyncToneControls() {
   var supported=TranslatorLanguages.SupportedTones(SelectedProvider());
   bool many=supported.Length>3;
   bool three=supported.Length==3;
   bool single=supported.Length<=1;
   toneSegments.Visibility=many?Visibility.Collapsed:Visibility.Visible;
   toneSegments.IsEnabled=three;
   toneSegments.Opacity=three?1.0:0.48;
   tonePicker.Visibility=many?Visibility.Visible:Visibility.Collapsed;
   quickStyleSwitches.Visibility=single?Visibility.Visible:Visibility.Collapsed;
   var effective=TranslatorLanguages.CoerceTone(SelectedProvider(),selectedDefaultTone);
   updatingToneControls=true;
   if(!many)toneSegments.SelectedValue=effective.ToString();
   if(many)tonePicker.SelectedValue=effective.ToString();
   updatingToneControls=false;
   customInstructionPanel.Visibility=TranslatorLanguages.SupportsCustomInstruction(SelectedProvider())&&effective==TranslatorTone.Custom
    ?Visibility.Visible:Visibility.Collapsed;
   toneHint.Text=many
    ?TranslatorLanguages.ToneDescription(effective)+"\nРежим можно менять прямо в окне перевода."
    :three
     ?TranslatorLanguages.ToneDescription(effective)+"\nСтили Обычный, Разговорный и Деловой можно переключать прямо в окне перевода."
     :"Выбранный сервис возвращает один вариант. Чтобы выбирать стили без API-ключа, переключитесь на Microsoft Translator (в фоне) или Локальную LLM.";
  }

  bool loadingLanguages=false;
  string SourceSelection()=>(string)sourceLanguage.SelectedValue;
  string DirectionMode()=>SourceSelection() switch {
   TranslatorLanguages.Legacy=>TranslatorLanguages.Legacy,
   TranslatorLanguages.Detect=>TranslatorLanguages.Detect,
   _=>TranslatorLanguages.Fixed
  };
  string SourceCode()=>DirectionMode()==TranslatorLanguages.Fixed?SourceSelection():null;
  string TargetCode()=>(string)targetLanguage.SelectedValue;
  bool PairIsKnown(string value) {
   var codes=value?.Split(':');
   return codes is {Length:2}&&codes[0]!=codes[1]&&TranslatorLanguages.Find(codes[0])!=null&&TranslatorLanguages.Find(codes[1])!=null;
  }
  void RefreshLanguageList(string sourceChoice,string targetCode) {
   loadingLanguages=true;
   string query=filter.Text.Trim();
   var matches=TranslatorLanguages.Catalog.Where(language=>
    TranslatorLanguages.Supports(SelectedProvider(),language.Code)&&language.Caption.Contains(query,StringComparison.CurrentCultureIgnoreCase))
    .Select(language=>new TranslatorChoice(language.Code,language.Name)).ToList();
   void Reset(ComboBox box,string code,bool source) {
    var items=new List<TranslatorChoice>();
    if(source) {
     items.Add(new(TranslatorLanguages.Legacy,"Автопара RU ↔ EN"));
     if(TranslatorLanguages.SupportsDetection(SelectedProvider())||code==TranslatorLanguages.Detect)
      items.Add(new(TranslatorLanguages.Detect,"Определить автоматически"));
    }
    items.AddRange(matches);
    var selected=TranslatorLanguages.Find(code);
    if(selected!=null&&!items.Any(item=>item.Value==code))items.Add(new(code,selected.Name));
    box.ItemsSource=items;
    box.SelectedValue=code;
   }
   Reset(sourceLanguage,sourceChoice,true);
   Reset(targetLanguage,targetCode,false);
   loadingLanguages=false;
  }
  Button favoriteButton=null;
  Button swap=null;
  Action quickPairHandler=()=>{};
  quickPairAction.Click+=(_,_)=>quickPairHandler();
  string PairKey()=>SourceCode()+":"+TargetCode();
  void RefreshPairs() {
   favorites.Children.Clear();
   foreach(string value in favoriteValues) {
    var codes=value.Split(':');
    var chip=TranslatorSurface.Button(codes[0].ToUpperInvariant()+"  →  "+codes[1].ToUpperInvariant(),
     ()=>{RefreshLanguageList(codes[0],codes[1]);RefreshPair();markDraft();},
     tip:TranslatorLanguages.Find(codes[0]).Name+" → "+TranslatorLanguages.Find(codes[1]).Name);
    chip.IsEnabled=codes.All(code=>TranslatorLanguages.Supports(SelectedProvider(),code));
    chip.FontSize=12;
    if(value==PairKey()) {
     chip.SetResourceReference(BackgroundProperty,"OrbitSelection");
     chip.SetResourceReference(ForegroundProperty,"OrbitAccent");
    }
    favorites.Children.Add(chip);
   }
  }
  void RefreshPair() {
   if(loadingLanguages)return;
   bool fixedMode=DirectionMode()==TranslatorLanguages.Fixed;
   targetLanguage.IsEnabled=DirectionMode()!=TranslatorLanguages.Legacy;
   bool known=PairIsKnown(PairKey());
   swap.IsEnabled=favoriteButton.IsEnabled=fixedMode&&known;
   bool favorite=favoriteValues.Contains(PairKey());
   favoriteButton.Content=TranslatorIcons.Create("star",14,filled:favorite);
   favoriteButton.ToolTip=favorite?"Убрать из избранного":"Добавить в избранное";
   AutomationProperties.SetName(favoriteButton,(string)favoriteButton.ToolTip);
   var settings=preferences with {Provider=SelectedProvider(),DirectionMode=DirectionMode(),SourceLanguage=SourceCode(),TargetLanguage=TargetCode()};
   try {
    TranslatorLanguages.Validate(settings);
    pairNotice.Text=DirectionMode() switch {
     TranslatorLanguages.Legacy=>"Направление определяется по алфавиту RU или EN.",
     TranslatorLanguages.Detect=>"Исходный язык определит сервис.",
     _=>"Используется выбранная языковая пара."
    };
   }catch(InvalidDataException error){pairNotice.Text=error.Message;}
   if(DirectionMode()==TranslatorLanguages.Legacy) {
    quickPairAction.Content="Фиксированная пара";
    quickPairAction.ToolTip="Перейти от автопары RU ↔ EN к выбору любых языков";
    quickPairAction.Visibility=Visibility.Visible;
    quickPairHandler=()=>{RefreshLanguageList("ru",TargetCode() is {Length:>0} t&&t!="ru"?t:"en");RefreshPair();markDraft();};
   }else if(DirectionMode()==TranslatorLanguages.Fixed&&TranslatorLanguages.SupportsDetection(SelectedProvider())) {
    quickPairAction.Content="Определять авто";
    quickPairAction.ToolTip="Переключить на автоматическое определение исходного языка";
    quickPairAction.Visibility=Visibility.Visible;
    quickPairHandler=()=>{RefreshLanguageList(TranslatorLanguages.Detect,TargetCode()??"ru");RefreshPair();markDraft();};
   }else {
    quickPairAction.Visibility=Visibility.Collapsed;
   }
   RefreshPairs();
  }
  swap=TranslatorSurface.IconButton("swap",()=>{RefreshLanguageList(TargetCode(),SourceCode());RefreshPair();markDraft();},"Поменять языки",14);
  swap.Margin=new(7,22,7,0);swap.VerticalAlignment=VerticalAlignment.Center;
  Grid.SetColumn(swap,1);languageRow.Children.Add(swap);
  favoriteButton=TranslatorSurface.IconButton("star",()=>Guard(()=>{
   string key=PairKey();
   if(!favoriteValues.Remove(key)) {
    if(favoriteValues.Count>=12)throw new InvalidDataException("Удалите одну из 12 избранных пар.");
    favoriteValues.Add(key);
   }
   RefreshPair();markDraft();
  }),"Добавить в избранное",14);
  pairButtons.Children.Add(favoriteButton);
  filter.TextChanged+=(_,_)=>RefreshLanguageList(SourceSelection(),TargetCode());
  sourceLanguage.SelectionChanged+=(_,_)=>RefreshPair();
  targetLanguage.SelectionChanged+=(_,_)=>RefreshPair();
  RefreshLanguageList(preferences.DirectionMode==TranslatorLanguages.Fixed?preferences.SourceLanguage:preferences.DirectionMode,
   preferences.TargetLanguage??"en");
  RefreshPair();

  var connection=new StackPanel{Margin=new(2,0,2,4)};
  var dialogHead=new DockPanel{Margin=new(0,0,0,12)};
  var dialogIconBox=new Border{Width=38,Height=38,CornerRadius=new(10),Margin=new(0,0,12,0)};
  dialogIconBox.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
  DockPanel.SetDock(dialogIconBox,Dock.Left);
  dialogHead.Children.Add(dialogIconBox);
  var dialogTitles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var dialogServiceName=TranslatorSurface.Text("",17,true);
  var dialogServiceHint=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  dialogServiceHint.Margin=new(0,2,0,0);
  dialogTitles.Children.Add(dialogServiceName);dialogTitles.Children.Add(dialogServiceHint);
  dialogHead.Children.Add(dialogTitles);
  connection.Children.Add(dialogHead);
  var dialogRule=new Border{Height=1,Margin=new(0,0,0,12)};
  dialogRule.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  connection.Children.Add(dialogRule);

  var apiKey=new PasswordBox{MaxLength=1280};
  CancellationTokenSource connectionTest=null;
  Action refreshConnection=()=>{};
  Action methodChanged=()=>{};
  var footerLeft=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  void OpenConnection() {
   var original=(googleMethod,microsoftMethod,deeplMethod,yandexMethod,backgroundBrowser,backgroundSpeedMode,backgroundIdleMinutes,extensionBrowser);
   string group=provider.SelectedValue as string;
   var dialog=ModuleDialog(TranslatorService.HasMethods(group)?"Способ перевода":"Подключение сервиса",596);
   var content=new DockPanel();
   var footerBar=new DockPanel{Margin=new(0,14,0,0)};
   var footerRule=new Border{Height=1,Margin=new(0,14,0,0)};
   footerRule.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
   var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
   var cancel=TranslatorSurface.Button("Отмена",()=>StudioModalHost.Close(dialog,false));cancel.IsCancel=true;cancel.Margin=new(0,0,7,0);
   var done=TranslatorSurface.Button("Готово",()=>StudioModalHost.Close(dialog,true),true);done.Margin=new(0);done.Padding=new(16,7,16,7);
   buttons.Children.Add(cancel);buttons.Children.Add(done);
   DockPanel.SetDock(buttons,Dock.Right);
   footerBar.Children.Add(buttons);
   footerBar.Children.Add(footerLeft);
   DockPanel.SetDock(footerBar,Dock.Bottom);content.Children.Add(footerBar);
   DockPanel.SetDock(footerRule,Dock.Bottom);content.Children.Add(footerRule);
   var scroll=InspectorScroll(connection);
   content.Children.Add(scroll);dialog.Content=new Border{Padding=new(20,18,20,18),Child=content};
   refreshConnection();
   try {
    bool accepted=StudioModalHost.Show(this,dialog)==true;
    var current=(googleMethod,microsoftMethod,deeplMethod,yandexMethod,backgroundBrowser,backgroundSpeedMode,backgroundIdleMinutes,extensionBrowser);
    if(current==original)return;
    if(!accepted) {
     (googleMethod,microsoftMethod,deeplMethod,yandexMethod,backgroundBrowser,backgroundSpeedMode,backgroundIdleMinutes,extensionBrowser)=original;
     refreshConnection();
    }else if(MethodForGroup(group)!=original switch {
     _ when group=="google"=>original.googleMethod,
     _ when group=="microsoft"=>original.microsoftMethod,
     _ when group=="deepl"=>original.deeplMethod,
     _ when group=="yandex"=>original.yandexMethod,
     _=>group
    })methodChanged();
    else markDraft();
   }
   finally{connectionTest?.Cancel();apiKey.Clear();scroll.Content=null;footerBar.Children.Remove(footerLeft);}
  }
  var configure=TranslatorSurface.ActionButton("sliders","Способ перевода",OpenConnection,tip:"Подключение сервиса",iconSize:14);
  configure.Margin=new(0);
  DockPanel.SetDock(configure,Dock.Right);providerHeading.Children.Add(configure);
  providerHeading.Children.Add(TranslatorSurface.Text("Сервис перевода",16,true));

  var methodFields=new StackPanel{Margin=new(0,0,0,12)};connection.Children.Add(methodFields);
  var methodsLabel=TranslatorSurface.Text("Способ перевода",12.5,true,"OrbitMuted");
  methodFields.Children.Add(methodsLabel);
  var methods=new ListBox{DisplayMemberPath="Caption",SelectedValuePath="Value",Margin=new(0,6,0,0)};
  methods.SetResourceReference(StyleProperty,"TranslatorSegments");
  AutomationProperties.SetName(methods,"Способ перевода");
  methodFields.Children.Add(methods);

  var speedGuideTitle=TranslatorSurface.Text("",12.5,true,"OrbitAccent");
  var speedGuideLines=new StackPanel{Margin=new(0,5,0,0)};
  var speedGuideBody=new StackPanel();
  speedGuideBody.Children.Add(speedGuideTitle);
  speedGuideBody.Children.Add(speedGuideLines);
  var speedGuideCard=new Border{CornerRadius=new(10),BorderThickness=new(1),Padding=new(12,9,12,9),Margin=new(0,0,0,12),Child=speedGuideBody};
  speedGuideCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  speedGuideCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  AutomationProperties.SetName(speedGuideCard,"Рекомендации по скорости способов перевода");
  connection.Children.Add(speedGuideCard);

  var browserCardBody=new StackPanel();
  var browserFields=new Border{CornerRadius=new(12),BorderThickness=new(1),Padding=new(14,10,14,12),Margin=new(0,0,0,12),Child=browserCardBody};
  browserFields.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  browserFields.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  connection.Children.Add(browserFields);
  var browsers=new ComboBox{DisplayMemberPath="Caption",SelectedValuePath="Value",MinHeight=36};
  Field(browserCardBody,"Браузер",browsers);

  var speedFields=new StackPanel{Margin=new(0,12,0,0)};
  browserCardBody.Children.Add(speedFields);
  var speedHeader=new DockPanel();
  var speedWarningBadge=new Border{CornerRadius=new(6),Padding=new(7,2,7,2),Background=TranslatorSurface.Color("#33E5A04B"),
   BorderBrush=TranslatorSurface.Color("#88E5A04B"),BorderThickness=new(1),Visibility=Visibility.Collapsed};
  var speedWarningText=new TextBlock{Text="Не рекомендуется",FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=TranslatorSurface.Color("#F3B76B")};
  speedWarningBadge.Child=speedWarningText;
  DockPanel.SetDock(speedWarningBadge,Dock.Right);
  speedHeader.Children.Add(speedWarningBadge);
  speedHeader.Children.Add(TranslatorSurface.Text("Режим скорости перевода",12.5,true,"OrbitMuted"));
  speedFields.Children.Add(speedHeader);
  var speedModeBox=new ListBox{DisplayMemberPath="Caption",SelectedValuePath="Value",Margin=new(0,7,0,0),ItemsSource=new[]{
   new TranslatorChoice(FirefoxDesktopTranslator.SpeedFast,"Быстрый"),
   new TranslatorChoice(FirefoxDesktopTranslator.SpeedNormal,"Обычный"),
   new TranslatorChoice(FirefoxDesktopTranslator.SpeedRelease,"Освобождение")
  }};
  speedModeBox.SetResourceReference(StyleProperty,"TranslatorSegments");
  AutomationProperties.SetName(speedModeBox,"Режим скорости перевода");
  speedFields.Children.Add(speedModeBox);
  var idlePanel=new StackPanel{Margin=new(0,10,0,0)};
  var idleLabelRow=new DockPanel();
  var idleValueText=TranslatorSurface.Text("",13,true,"OrbitAccent");
  DockPanel.SetDock(idleValueText,Dock.Right);idleLabelRow.Children.Add(idleValueText);
  idleLabelRow.Children.Add(TranslatorSurface.Text("Закрывать браузер через",13,false,"OrbitMuted"));
  idlePanel.Children.Add(idleLabelRow);
  var idleSlider=new Slider{Minimum=0.5,Maximum=15.0,TickFrequency=0.5,SmallChange=0.5,LargeChange=1.0,
   IsSnapToTickEnabled=true,Value=Math.Clamp(backgroundIdleMinutes,0.5,15.0)};
  AutomationProperties.SetName(idleSlider,"Время простоя браузера в минутах");
  idlePanel.Children.Add(idleSlider);
  speedFields.Children.Add(idlePanel);
  var speedHint=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  speedHint.Margin=new(0,7,0,0);
  speedFields.Children.Add(speedHint);

  var details=new StackPanel();connection.Children.Add(details);
  var cloudFields=new StackPanel{Margin=new(0,0,0,10)};details.Children.Add(cloudFields);
  var cloudModel=Text(cloudFields,"Модель API",preferences.CloudModel);
  var cloudEndpoint=Text(cloudFields,"Адрес Chat Completions API",preferences.CloudEndpoint);
  var localFields=new StackPanel{Margin=new(0,0,0,10)};details.Children.Add(localFields);
  var localModel=Text(localFields,"Локальная модель",preferences.LocalModel);
  var localEndpoint=Text(localFields,"Адрес локального Chat Completions API",preferences.LocalEndpoint);

  var providerHint=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  providerHint.Margin=new(0,0,0,10);
  connection.Children.Add(providerHint);

  var browserActions=new WrapPanel{Margin=new(0,0,0,10)};
  connection.Children.Add(browserActions);

  var extensionGuideTitle=TranslatorSurface.Text("Инструкция подключения",13,true);
  var extensionGuideSteps=new StackPanel{Margin=new(0,8,0,0)};
  var extensionGuideBody=new StackPanel();
  var extensionGuideHead=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var guideIcon=TranslatorIcons.Create("book",14,colorResource:"OrbitAccent");
  guideIcon.Margin=new(0,0,7,0);
  extensionGuideHead.Children.Add(guideIcon);
  extensionGuideHead.Children.Add(extensionGuideTitle);
  extensionGuideBody.Children.Add(extensionGuideHead);
  extensionGuideBody.Children.Add(extensionGuideSteps);
  var extensionGuideCard=new Border{CornerRadius=new(12),BorderThickness=new(1),Padding=new(14,11,14,12),Margin=new(0,0,0,10),
   Child=extensionGuideBody,Visibility=Visibility.Collapsed};
  extensionGuideCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  extensionGuideCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  AutomationProperties.SetName(extensionGuideCard,"Инструкция подключения расширения");
  connection.Children.Add(extensionGuideCard);

  void RefreshExtensionGuide(TranslatorBrowser browser) {
   extensionGuideSteps.Children.Clear();
   string family=browser?.Family;
   string title=family switch {
    "firefox"=>"Инструкция для Firefox",
    "edge"=>"Инструкция для Microsoft Edge",
    "chrome"=>"Инструкция для Google Chrome",
    "opera"=>"Инструкция для Opera",
    _=>"Инструкция подключения расширения"
   };
   extensionGuideTitle.Text=title;
   string[] steps=family switch {
    "firefox"=>[
     "Нажмите «Подключить браузер» - откроется about:debugging#/runtime/this-firefox.",
     "Нажмите «Загрузить временное дополнение…» (Load Temporary Add-on…).",
     "Откройте папку расширения (кнопка выше) и выберите файл manifest.json.",
     "Нажмите на значок расширения Orbinexis на панели Firefox и выберите «Подключить Runtime».",
     "Сохраните настройки, запустите Runtime и нажмите «Проверить подключение»."
    ],
    "edge"=>[
     "Нажмите «Подключить браузер» - откроется страница edge://extensions.",
     "В левом меню Edge включите переключатель «Режим разработчика» (Developer mode).",
     "Нажмите «Загрузить распакованное расширение» и укажите папку BrowserExtension (кнопка «Открыть папку расширения» покажет её).",
     "Нажмите на значок расширения Orbinexis на панели Edge и выберите «Подключить Runtime».",
     "Сохраните настройки, запустите Runtime и нажмите «Проверить подключение»."
    ],
    "chrome"=>[
     "Нажмите «Подключить браузер» - откроется страница chrome://extensions.",
     "В правом верхнем углу Chrome включите «Режим разработчика» (Developer mode).",
     "Нажмите «Загрузить распакованное расширение» и укажите папку BrowserExtension (кнопка «Открыть папку расширения» покажет её).",
     "Откройте значок расширения Orbinexis в меню расширений Chrome и нажмите «Подключить Runtime».",
     "Сохраните настройки, запустите Runtime и нажмите «Проверить подключение»."
    ],
    "opera"=>[
     "Нажмите «Подключить браузер» - откроется страница opera://extensions.",
     "В правом верхнем углу Opera включите «Режим разработчика» (Developer mode).",
     "Нажмите «Загрузить распакованное расширение» и укажите папку BrowserExtension (кнопка «Открыть папку расширения» покажет её).",
     "Откройте значок расширения Orbinexis на панели расширений Opera и нажмите «Подключить Runtime».",
     "Сохраните настройки, запустите Runtime и нажмите «Проверить подключение»."
    ],
    _=>[
     "Выберите конкретный браузер выше (Firefox, Edge, Chrome или Opera), чтобы увидеть точную пошаговую инструкцию."
    ]
   };
   for(int i=0;i<steps.Length;i++) {
    var row=new DockPanel{Margin=new(0,i==0?0:6,0,0)};
    if(family!=null) {
     var badge=new Border{Width=20,Height=20,CornerRadius=new(10),Margin=new(0,0,9,0),VerticalAlignment=VerticalAlignment.Top};
     badge.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
     var num=TranslatorSurface.Text((i+1).ToString(),11,true,"OrbitAccent");
     num.HorizontalAlignment=HorizontalAlignment.Center;
     badge.Child=num;
     DockPanel.SetDock(badge,Dock.Left);
     row.Children.Add(badge);
    }
    row.Children.Add(TranslatorSurface.Text(steps[i],12.5,false,"OrbitMuted"));
    extensionGuideSteps.Children.Add(row);
   }
  }

  var statusCardRow=new DockPanel();
  var statusDot=new Border{Width=8,Height=8,CornerRadius=new(4),Margin=new(0,5,9,0),VerticalAlignment=VerticalAlignment.Top};
  statusDot.SetResourceReference(Border.BackgroundProperty,"TranslatorMint");
  DockPanel.SetDock(statusDot,Dock.Left);
  statusCardRow.Children.Add(statusDot);
  var browserStatus=TranslatorSurface.Text("",13,false,"OrbitText");
  statusCardRow.Children.Add(browserStatus);
  var browserStatusCard=new Border{CornerRadius=new(10),BorderThickness=new(1),Padding=new(12,9,12,9),Margin=new(0,0,0,8),Child=statusCardRow};
  browserStatusCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  browserStatusCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  connection.Children.Add(browserStatusCard);

  Button connectBrowser=null,test=null;
  connectBrowser=Command(browserActions,"Подключить браузер",()=>{
   var selected=TranslatorBrowser.Resolve(extensionBrowser,false);
   if(selected==null&&extensionBrowser is not (null or TranslatorBrowser.Legacy))
    throw new InvalidOperationException("Выберите установленный браузер с поддержкой расширения.");
   TranslatorBrowserBridge.Register(selected?.Family);
   var state=TranslatorRuntime.ReadConnection(runtime.IsRunning?runtime.ConfigurationPath:null);
   if(state?.Connected==true&&state.Provider==TranslatorBrowserBridge.Provider&&state.BrowserChoice==extensionBrowser) {
    awaitingExtensionConfirm=false;
    RefreshConnectionStatus();return;
   }
   awaitingExtensionConfirm=true;
   if(selected!=null) {
    string uri=selected.Family switch {"firefox"=>"about:debugging#/runtime/this-firefox","chrome"=>"chrome://extensions","edge"=>"edge://extensions","opera"=>"opera://extensions",_=>null};
    var launch=new System.Diagnostics.ProcessStartInfo(selected.Executable){UseShellExecute=false};
    launch.ArgumentList.Add(uri);
    using var opened=System.Diagnostics.Process.Start(launch);
   }
   browserStatus.Text=(runtime.IsRunning?"Ожидает подтверждения. ":"Runtime выключен. ")+
    "Связь зарегистрирована. Если расширение отсутствует, загрузите его из папки комплекта и нажмите «Подключить Runtime».";
  });
  Command(browserActions,"Открыть папку расширения",()=>{
   var directory=Path.Combine(AppContext.BaseDirectory,"BrowserExtension");
   if(!Directory.Exists(directory))throw new IOException("Папка расширения отсутствует в комплекте.");
   using var opened=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(directory){UseShellExecute=true});
  });

  var credentialsBody=new StackPanel();
  var credentials=new Border{CornerRadius=new(12),BorderThickness=new(1),Padding=new(14,8,14,12),Margin=new(0,0,0,10),Child=credentialsBody};
  credentials.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  credentials.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  connection.Children.Add(credentials);
  Field(credentialsBody,"API-ключ",apiKey);
  var keyState=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  keyState.Margin=new(0,7,0,8);
  credentialsBody.Children.Add(keyState);
  var keyActions=new WrapPanel();
  credentialsBody.Children.Add(keyActions);

  var checkConnection=TranslatorSurface.ActionButton("refresh","Проверить подключение",()=>Guard(()=>RefreshConnectionStatus()),iconSize:13);
  footerLeft.Children.Add(checkConnection);
  test=TranslatorSurface.ActionButton("play","Проверить работу",()=>{},iconSize:13);
  footerLeft.Children.Add(test);
  var testResult=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
  testResult.Margin=new(2,2,2,0);
  connection.Children.Add(testResult);
  test.Click+=async(_,_)=>{
   const string phrase="Good morning!";
   string activeProvider=SelectedProvider();
   string site=FirefoxDesktopTranslator.SiteName(activeProvider);
   if(StudioModalHost.Notify(Window.GetWindow(test)??this,$"Отправить тестовую фразу «{phrase}» в {site}?","Проверка перевода",
    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   test.IsEnabled=false;
   using var cancellation=new CancellationTokenSource();
   connectionTest=cancellation;
   testResult.Text=$"Проверяю перевод ({site})…";
   var foregroundWindow=TranslatorInput.GetForegroundWindow();
   string desktop=FirefoxDesktopProcess.InputDesktopName();
   bool focusChanged=false,desktopChanged=false;
   var sample=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(75)};
   sample.Tick+=(_,_)=>{
    focusChanged|=TranslatorInput.GetForegroundWindow()!=foregroundWindow;
    desktopChanged|=FirefoxDesktopProcess.InputDesktopName()!=desktop;
   };
   try {
    sample.Start();
    using var driver=new FirefoxDesktopTranslator(backgroundBrowser,activeProvider);
    var first=await driver.Translate(phrase,"en","ru",cancellation.Token);
    var second=await driver.Translate(phrase,"en","ru",cancellation.Token);
    string firstTiming=first.BrowserStartupMs>0
     ?$"старт браузера {first.BrowserStartupMs/1000.0:F1} с + сервис {first.ServiceLatencyMs} мс"
     :$"сервис {first.ServiceLatencyMs} мс";
    string secondTiming=second.FromCache?"из кэша (<1 мс)":$"сервис {second.ServiceLatencyMs} мс";
    testResult.Text=$"Ответ: {first.Text} · {second.Text}\nПервый запрос: {firstTiming} · повторный: {secondTiming}.\n"+
     (focusChanged?"Активное окно менялось.":"Активное окно сохранилось.")+" "+
     (desktop==null?"Активный рабочий стол определить не удалось.":desktopChanged?"Рабочий стол менялся.":"Рабочий стол сохранился.");
   }catch(OperationCanceledException)when(cancellation.IsCancellationRequested) {
    testResult.Text="Проверка отменена.";
   }catch(Exception error)when(error is IOException or InvalidOperationException) {
    testResult.Text=error.Message;
   }finally {sample.Stop();connectionTest=null;test.IsEnabled=true;}
  };

  Button removeKey=null;
  void RefreshCredential() {
   string selected=SelectedProvider();
   bool supported=TranslatorService.KeyVariable(selected)!=null;
   credentials.Visibility=supported?Visibility.Visible:Visibility.Collapsed;
   if(!supported){removeKey.IsEnabled=false;return;}
   try {
    bool stored=TranslatorCredentials.Has(selected,cloudEndpoint.Text.Trim());
    removeKey.IsEnabled=stored;
    keyState.Text=stored?"Ключ сохранён в Диспетчере учётных данных Windows.":
     TranslatorService.HasEnvironmentKey(selected)?"Используется ключ из переменной среды.":"Нет API-ключа.";
   }catch(IOException error) {
    removeKey.IsEnabled=false;
    keyState.Text=error.Message;
   }
  }
  credentialsBody.Children.Add(TranslatorSurface.Text("В Google, Microsoft и Яндекс без ключа быстрее всего «HTTP + резерв»; в DeepL API-ключ (:fx бесплатно) быстрее фонового браузера. Проверка ключа может расходовать квоту.",12,false,"OrbitMuted"));
  var verifyKey=Command(keyActions,"Проверить API-ключ",()=>{});
  verifyKey.Click+=async (_,_)=>{
   var current=SelectedProvider();
   verifyKey.IsEnabled=false;
   keyState.Text="Проверяем…";
   try{
    await TranslatorService.TestKey(preferences with {Provider=current,CloudEndpoint=cloudEndpoint.Text.Trim(),CloudModel=cloudModel.Text.Trim()},apiKey.Password,CancellationToken.None);
    if(current==SelectedProvider())keyState.Text="Ключ работает.";
   }catch(Exception e){if(current==SelectedProvider())keyState.Text=e is OperationCanceledException?"Нет ответа от сервиса.":e.Message;}
   finally{verifyKey.IsEnabled=true;}
  };
  var storeKey=Command(keyActions,"Сохранить ключ",()=>{
   TranslatorCredentials.Save(SelectedProvider(),cloudEndpoint.Text.Trim(),apiKey.Password);
   apiKey.Clear();
   RefreshCredential();
  });
  storeKey.IsEnabled=false;
  apiKey.PasswordChanged+=(_,_)=>{
   using var password=apiKey.SecurePassword;
   storeKey.IsEnabled=password.Length>0;
  };
  removeKey=Command(keyActions,"Удалить сохранённый ключ",()=>{
   TranslatorCredentials.Remove(SelectedProvider(),cloudEndpoint.Text.Trim());
   apiKey.Clear();
   RefreshCredential();
  });
  bool updatingConnection=false;
  string BrowserChoice(string selected)=>TranslatorService.IsBackground(selected)?backgroundBrowser:
   selected==TranslatorBrowserBridge.Provider?extensionBrowser:null;
  void RefreshConnectionStatus() {
   string selected=SelectedProvider();
   bool background=TranslatorService.IsBackground(selected);
   string choice=BrowserChoice(selected);
   var browser=TranslatorService.IsBrowser(selected)?TranslatorBrowser.Resolve(choice,background):null;
   var state=TranslatorRuntime.ReadConnection(runtime.IsRunning?runtime.ConfigurationPath:null);
   string saved=MethodName(preferences.Provider);
   string draft=MethodName(selected);
   if(background)draft+=" · "+SpeedLabel(backgroundSpeedMode,backgroundIdleMinutes);
   if(browser!=null)draft+=" · "+browser.Name+(choice==TranslatorBrowser.Windows?" · Из Windows":"");
   if(state!=null) {
    string running=TranslatorService.Providers.FirstOrDefault(item=>item.Value==state.Provider).Caption??state.Provider;
    if(state.Browser!=null)running+=" · "+state.Browser;
    string savedBrowser=TranslatorService.IsBackground(preferences.Provider)?preferences.BackgroundBrowser:
     preferences.Provider==TranslatorBrowserBridge.Provider?preferences.ExtensionBrowser:null;
    string statusTag=state.LastError=="site-no-response"?" · Сайт не ответил"
     :state.Provider==TranslatorBrowserBridge.Provider?(state.Connected?" · Подключено":" · Ожидает подтверждения"):"";
    activeConnection.Text="Сейчас: "+running+statusTag+
     (state.Provider!=preferences.Provider||state.BrowserChoice!=savedBrowser?" · после перезапуска: "+(saved.Length>0?saved:"другой сервис"):"");
   }else activeConnection.Text=runtime.IsRunning?"Способ активного Runtime не подтверждён.":"Runtime выключен.";
   if(draft.Length>0)activeConnection.Text=draft+"\n"+activeConnection.Text;
   if(background) {
    bool ok=browser!=null&&state?.LastError!="site-no-response";
    statusDot.Background=ok?TranslatorSurface.Color("#51C796"):TranslatorSurface.Color("#E5A04B");
    browserStatus.Text=browser==null
     ?"Фоновый перевод доступен в Firefox, Edge, Chrome и Opera. Выберите установленный браузер."
     :state?.Provider==selected&&state.LastError=="site-no-response"
      ?"Сайт не ответил. Повторите проверку или выберите другой сервис."
      :"Готов к работе · "+browser.Name+" · вызов по "+translateKey+".";
   }else if(selected==TranslatorBrowserBridge.Provider) {
    bool ok=state?.Provider==selected&&state.BrowserChoice==choice&&state.Connected&&state.LastError!="site-no-response";
    statusDot.Background=ok?TranslatorSurface.Color("#51C796"):TranslatorSurface.Color("#E5A04B");
    if(choice is not (null or TranslatorBrowser.Legacy)&&browser==null)
     browserStatus.Text="Нужно расширение. Для этого браузера нет проверенного расширения - выберите Firefox, Chrome, Edge или Opera.";
    else if(!runtime.IsRunning)
     browserStatus.Text="Runtime выключен. Сначала сохраните настройки и запустите Runtime.";
    else if(state?.Provider!=selected||state.BrowserChoice!=choice)
     browserStatus.Text="Ожидает подтверждения. Сохраните способ и перезапустите Runtime для проверки связи.";
    else if(state.LastError=="site-no-response")
     browserStatus.Text="Сайт не ответил. Проверьте доступность Google Translate и повторите запрос.";
    else if(state.Connected) {
     awaitingExtensionConfirm=false;
     browserStatus.Text="Подключено. Расширение связано с Runtime.";
    }else if(awaitingExtensionConfirm)
     browserStatus.Text="Ожидает подтверждения. В расширении браузера нажмите «Подключить Runtime».";
    else
     browserStatus.Text="Нужно расширение. Установите его из папки комплекта и нажмите «Подключить Runtime».";
   }else browserStatus.Text="";
   if(selected==TranslatorBrowserBridge.Provider)RefreshExtensionGuide(browser);
   test.IsEnabled=background&&browser!=null&&connectionTest==null;
   connectBrowser.IsEnabled=browser!=null||choice is null or TranslatorBrowser.Legacy;
  }
  void RefreshProvider() {
   string group=provider.SelectedValue as string;
   string selected=SelectedProvider();
   bool background=TranslatorService.IsBackground(selected);
   bool extension=selected==TranslatorBrowserBridge.Provider;
   bool hasMethods=TranslatorService.HasMethods(group);
   downloads.Visibility=selected is "opus" or "gemma"?Visibility.Visible:Visibility.Collapsed;
   if(downloading==null) {
    modelInfo.Text=selected=="opus"?"RU ↔ EN · 235 МБ + зависимости Python 3.12 · Hugging Face":"Около 3 ГБ · требуется запущенная Ollama";
    download.Content=selected=="opus"&&File.Exists(Path.Combine(TranslationModels.Root,"opus-env","ready"))?"Проверить установку":"Загрузить модель";
   }
   var currentChoice=provider.SelectedItem as TranslatorProviderChoice;
   dialogServiceName.Text=currentChoice?.Caption??"Сервис перевода";
   dialogServiceHint.Text=currentChoice?.Hint??"";
   dialogIconBox.Child=TranslatorIcons.Create(group=="local-llm"?"cpu":"globe",18,colorResource:"OrbitAccent");
   configure.Content=TranslatorIcons.WithText("sliders",hasMethods?"Способ перевода":"Настроить",14,gap:6);
   methodFields.Visibility=hasMethods?Visibility.Visible:Visibility.Collapsed;
   browserFields.Visibility=background||extension?Visibility.Visible:Visibility.Collapsed;
   speedFields.Visibility=background?Visibility.Visible:Visibility.Collapsed;
   updatingConnection=true;
   try {
    if(hasMethods) {
     methods.ItemsSource=GroupMethods(group).Select(item=>new TranslatorChoice(item.Value,item.Caption)).ToArray();
     methods.SelectedValue=selected;
    }
    if(background) {
     speedModeBox.SelectedValue=backgroundSpeedMode;
     idleSlider.Value=Math.Clamp(backgroundIdleMinutes,0.5,15.0);
     idleValueText.Text=FormatMinutes(backgroundIdleMinutes);
     idlePanel.Visibility=backgroundSpeedMode==FirefoxDesktopTranslator.SpeedNormal?Visibility.Visible:Visibility.Collapsed;
     speedWarningBadge.Visibility=backgroundSpeedMode==FirefoxDesktopTranslator.SpeedRelease?Visibility.Visible:Visibility.Collapsed;
     speedHint.Text=backgroundSpeedMode switch {
      FirefoxDesktopTranslator.SpeedFast=>"Браузер запускается вместе с Runtime и остаётся открытым на отдельном рабочем столе, пока переводчик работает.",
      FirefoxDesktopTranslator.SpeedRelease=>"Не рекомендуется: браузер открывается на отдельном рабочем столе и закрывается сразу после перевода, поэтому каждый запрос выполняется дольше.",
      _=>$"Браузер открывается на отдельном рабочем столе при первом переводе и закрывается через {FormatMinutes(backgroundIdleMinutes)} бездействия."
     };
    }
    if(background||extension) {
     string value=BrowserChoice(selected)??TranslatorBrowser.Legacy;
     var choices=new List<TranslatorChoice> {new(TranslatorBrowser.Windows,"Как в Windows · "+TranslatorBrowser.WindowsName)};
     if(value==TranslatorBrowser.Legacy)choices.Add(new(value,background?"Firefox или Edge (прежний выбор)":"Подключённое расширение (прежний выбор)"));
     choices.AddRange(TranslatorBrowser.Installed().Select(item=>new TranslatorChoice(item.Executable,item.Name+
      ((background?TranslatorBrowser.SupportsBackground(item.Family):TranslatorBrowser.SupportsExtension(item.Family))?"":" · способ недоступен"))));
     if(choices.All(item=>item.Value!=value))choices.Add(new(value,Path.GetFileName(value)+" · браузер недоступен"));
     browsers.ItemsSource=choices;browsers.SelectedValue=value;
    }
   }finally{updatingConnection=false;}
   cloudFields.Visibility=selected=="cloud-llm"?Visibility.Visible:Visibility.Collapsed;
   localFields.Visibility=selected=="local-llm"?Visibility.Visible:Visibility.Collapsed;
   browserActions.Visibility=extension?Visibility.Visible:Visibility.Collapsed;
   extensionGuideCard.Visibility=extension?Visibility.Visible:Visibility.Collapsed;
   browserStatusCard.Visibility=TranslatorService.IsBrowser(selected)?Visibility.Visible:Visibility.Collapsed;
   checkConnection.Visibility=extension?Visibility.Visible:Visibility.Collapsed;
   test.Visibility=background?Visibility.Visible:Visibility.Collapsed;
   testResult.Text="";
   providerHint.Text=background?"":TranslatorService.Hint(selected);
   providerHint.Visibility=string.IsNullOrEmpty(providerHint.Text)?Visibility.Collapsed:Visibility.Visible;
   var (guideHeading,guideItems)=TranslatorDiagnostics.SpeedGuide(selected);
   speedGuideTitle.Text=guideHeading;
   speedGuideLines.Children.Clear();
   for(int i=0;i<guideItems.Length;i++) {
    var line=TranslatorSurface.Text(guideItems[i],12,i==0,i==0?"OrbitText":"OrbitMuted");
    if(i>0)line.Margin=new(0,4,0,0);
    speedGuideLines.Children.Add(line);
   }
   speedGuideCard.Visibility=guideItems.Length>0?Visibility.Visible:Visibility.Collapsed;
   apiKey.Clear();
   RefreshCredential();
   RefreshConnectionStatus();
  }
  refreshConnection=RefreshProvider;
  methods.SelectionChanged+=(_,_)=>{
   if(updatingConnection||methods.SelectedValue is not string value)return;
   SetMethodForGroup(provider.SelectedValue as string,value);
   RefreshProvider();
  };
  browsers.SelectionChanged+=(_,_)=>{
   if(updatingConnection||browsers.SelectedValue is not string value)return;
   if(TranslatorService.IsBackground(SelectedProvider()))backgroundBrowser=value;
   else extensionBrowser=value;
   RefreshConnectionStatus();
  };
  speedModeBox.SelectionChanged+=(_,_)=>{
   if(updatingConnection||speedModeBox.SelectedValue is not string value)return;
   backgroundSpeedMode=value;
   RefreshProvider();
  };
  idleSlider.ValueChanged+=(_,_)=>{
   if(updatingConnection)return;
   backgroundIdleMinutes=Math.Round(idleSlider.Value*2.0)/2.0;
   idleValueText.Text=FormatMinutes(backgroundIdleMinutes);
   speedHint.Text=$"Браузер открывается на отдельном рабочем столе при первом переводе и закрывается через {FormatMinutes(backgroundIdleMinutes)} бездействия.";
   RefreshConnectionStatus();
  };
  provider.SelectionChanged+=(_,_)=>RefreshProvider();RefreshProvider();

  Section(windowTab,"Вид окна");
  var layout=Segments(section,"Вид окна",preferences.Layout,("standard","Обычный"),("minimal","Компактный"),("expanded","Расширенный"));
  var layoutHint=TranslatorSurface.Text("",13,false,"OrbitMuted");
  layoutHint.Margin=new(0,8,0,0);section.Children.Add(layoutHint);
  section.Children.Add(TranslatorSurface.Rule());

  section.Children.Add(TranslatorSurface.Text("Плашки перевода",16,true));
  section.Children.Add(TranslatorSurface.Text("Выберите тему для результата перевода. Оформление Studio останется прежним.",12,false,"OrbitMuted"));
  var gallery=new UniformGrid{Columns=3,Margin=new(-4,8,-4,4)};
  gallery.SizeChanged+=(_,e)=>gallery.Columns=e.NewSize.Width>=610?3:e.NewSize.Width>=380?2:1;
  var photoBar=new WrapPanel{Margin=new(0,8,0,0)};
  section.Children.Add(photoBar);
  section.Children.Add(gallery);
  var tiles=new List<(Button Button,TextBlock Caption,Border Pattern,TranslationCardTheme Theme)>();
  var overlayThemeStack=new StackPanel();
  section.Children.Add(overlayThemeStack);
  var miniOverlayTitle=new TextBlock{Text="EN → RU · Google",FontSize=10.5,FontWeight=FontWeights.SemiBold};
  var miniOverlaySrc=new TextBlock{Text="Good morning",FontSize=11,Opacity=.78,Margin=new(0,3,0,2)};
  var miniOverlayRes=new TextBlock{Text="Доброе утро",FontSize=13,FontWeight=FontWeights.SemiBold};
  var miniOverlayContent=new StackPanel{Margin=new(10,7,10,7)};
  miniOverlayContent.Children.Add(miniOverlayTitle);miniOverlayContent.Children.Add(miniOverlaySrc);miniOverlayContent.Children.Add(miniOverlayRes);
  var miniOverlayBgLayer=new Border{CornerRadius=new(8),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
  var miniOverlayInner=new Grid();
  miniOverlayInner.Children.Add(miniOverlayBgLayer);
  miniOverlayInner.Children.Add(miniOverlayContent);
  var miniOverlayCard=new Border{CornerRadius=new(9),BorderThickness=new(1),Margin=new(0,8,0,0),Child=miniOverlayInner};
  overlayThemeStack.Children.Add(miniOverlayCard);
  var imageToggle=TranslatorSurface.Button("Своё фото",()=>{},tip:"Вернуть сохранённое фото на фон плашки");
  System.Windows.Media.Imaging.BitmapSource backgroundBitmap=ImageCropWindow.LoadImageNoLock(overlayBgImage);
  bool newPhoto=false;
  var overlayBgStack=new StackPanel();
  overlayBgStack.Children.Add(TranslatorSurface.Text("Фон плашки переводчика",13.5,true));
  var overlayBgStatus=TranslatorSurface.Text("",12,false,"OrbitMuted");
  overlayBgStatus.Margin=new(0,3,0,8);
  overlayBgStack.Children.Add(overlayBgStatus);
  var overlayBgBtns=new WrapPanel();
  Button overlayBgClearBtn=null;
  Slider overlayBgOpacityBox=null;
  TextBlock overlayBgOpacityVal=null;
  void RefreshMiniOverlayTheme() {
   var current=TranslationCardTheme.Find(themeValue);
   bool light=themeValue=="light",hasImg=backgroundBitmap!=null;
   bool custom=hasImg&&useImage;
   foreach(var tile in tiles){
    bool active=!custom&&current==tile.Theme;
    tile.Caption.Text=tile.Theme.Name;
    tile.Button.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    tile.Button.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"TranslatorWell");
    tile.Pattern.Opacity=overlayBgOpacity;
   }
   miniOverlayCard.Background=current.Surface;
   miniOverlayCard.BorderBrush=TranslatorSurface.Color(current.Accent);
   miniOverlayTitle.Foreground=TranslatorSurface.Color(current.Accent);
   miniOverlaySrc.Foreground=TranslatorSurface.Color(light?"#40445A":"#D0D3E5");
   miniOverlayRes.Foreground=TranslatorSurface.Color(light?"#202133":"#F4F4FB");
   miniOverlayBgLayer.Background=custom?new ImageBrush(backgroundBitmap){Stretch=Stretch.UniformToFill}:current.Pattern;
   miniOverlayBgLayer.Opacity=overlayBgOpacity;
   miniOverlayBgLayer.Visibility=miniOverlayBgLayer.Background==null?Visibility.Collapsed:Visibility.Visible;
   overlayBgStatus.Text=custom?"Используется своё изображение.":hasImg?"Изображение сохранено. Вы можете вернуть его в любой момент.":"Можно выбрать изображение с компьютера и обрезать его.";
   imageToggle.Visibility=hasImg&&!custom?Visibility.Visible:Visibility.Collapsed;
   if(overlayBgClearBtn!=null)overlayBgClearBtn.IsEnabled=hasImg||!string.IsNullOrEmpty(overlayBgImage);
   if(overlayBgOpacityBox!=null)overlayBgOpacityBox.IsEnabled=custom||current.Pattern!=null;
   if(overlayBgOpacityVal!=null)overlayBgOpacityVal.Text=$"{(int)Math.Round(overlayBgOpacity*100)}%";
  }
  void ChoosePhoto(bool paste){
   System.Windows.Media.Imaging.BitmapSource source;
   if(paste){
    source=Clipboard.ContainsImage()?Clipboard.GetImage():null;
    if(source==null&&Clipboard.ContainsFileDropList()&&Clipboard.GetFileDropList() is {Count:>0} files)
     source=ImageCropWindow.LoadImageNoLock(files[0]);
    if(source==null)throw new InvalidDataException("Скопируйте фотографию или файл изображения в буфер обмена.");
   }else{
    var picker=new Microsoft.Win32.OpenFileDialog{Title="Фото для фона плашки",Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы|*.*"};
    if(StudioPathPicker.Pick(picker,this)!=true)return;
    source=ImageCropWindow.LoadImageNoLock(picker.FileName);
   }
   var cropper=new ImageCropWindow(this,source,"Фото на фоне плашки перевода",1.6);
   if(StudioModalHost.Show(this,cropper)!=true)return;
   backgroundBitmap=ImageCropWindow.Crop(source,cropper.SelectedPixelRect,1280);
   newPhoto=true;useImage=true;
   RefreshMiniOverlayTheme();markDraft();
  }
  var overlayBgPickBtn=TranslatorSurface.ActionButton("image","Выбрать фото…",()=>Guard(()=>ChoosePhoto(false)),tip:"Выбрать и обрезать фото для фона плашки");
  photoBar.Children.Add(overlayBgPickBtn);
  photoBar.Children.Add(TranslatorSurface.Button("Фон из буфера",()=>Guard(()=>ChoosePhoto(true)),tip:"Вставить фото на фон плашки · Ctrl + V"));
  windowTab.PreviewKeyDown+=(_,e)=>{
   if(e.Key!=Key.V||Keyboard.Modifiers!=ModifierKeys.Control||e.OriginalSource is TextBoxBase)return;
   e.Handled=true;Guard(()=>ChoosePhoto(true));
  };
  overlayBgClearBtn=TranslatorSurface.Button("Убрать фон",()=>{
   overlayBgImage="";backgroundBitmap=null;useImage=false;newPhoto=false;
   RefreshMiniOverlayTheme();
   markDraft();
  },tip:"Убрать фон плашки переводчика");
  foreach(var theme in TranslationCardTheme.All){
   var caption=TranslatorSurface.Text(theme.Name,12.5,true);
   caption.Margin=new(4,6,0,1);
   var panel=new StackPanel();
   var face=new Grid();
   var pattern=new Border{Background=theme.Pattern,CornerRadius=new(8),IsHitTestVisible=false};
   face.Children.Add(pattern);
   var words=new StackPanel{Margin=new(9,8,7,9)};
   var ink=TranslatorSurface.Color(theme.Id=="light"?"#191B24":"#F4F4FB");
   words.Children.Add(new TextBlock{Text="EN → RU  ·  Google",Foreground=TranslatorSurface.Color(theme.Accent),FontSize=11,FontWeight=FontWeights.SemiBold});
   words.Children.Add(new TextBlock{Text="Good morning",Foreground=ink,Opacity=.8,Margin=new(0,9,0,2),FontSize=11});
   words.Children.Add(new TextBlock{Text="Доброе утро",Foreground=ink,FontSize=14,FontWeight=FontWeights.SemiBold});
   face.Children.Add(words);
   panel.Children.Add(new Border{Child=face,CornerRadius=new(8),Background=theme.Surface});
   panel.Children.Add(caption);
   var tile=new Button{Content=panel,Padding=new(6),BorderThickness=new(2),Margin=new(4),HorizontalContentAlignment=HorizontalAlignment.Stretch};
   AutomationProperties.SetName(tile,"Плашка · "+theme.Name);
   tile.Click+=(_,_)=>{
    if(TranslationCardTheme.Find(themeValue).Pattern==null&&!useImage&&theme.Pattern!=null)overlayBgOpacityBox.Value=70;
    themeValue=theme.Id;useImage=false;RefreshMiniOverlayTheme();markDraft();
   };
   tiles.Add((tile,caption,pattern,theme));gallery.Children.Add(tile);
  }
  imageToggle.Click+=(_,_)=>{useImage=true;RefreshMiniOverlayTheme();markDraft();};
  photoBar.Children.Add(imageToggle);
  overlayBgBtns.Children.Add(overlayBgClearBtn);
  overlayBgStack.Children.Add(overlayBgBtns);
  var overlayBgOpHead=new DockPanel{Margin=new(0,10,0,0)};
  overlayBgOpacityVal=TranslatorSurface.Text("",12.5,true,"OrbitAccent");
  DockPanel.SetDock(overlayBgOpacityVal,Dock.Right);
  overlayBgOpHead.Children.Add(overlayBgOpacityVal);
  overlayBgOpHead.Children.Add(TranslatorSurface.Text("Яркость фона плашки",12.5));
  overlayBgStack.Children.Add(overlayBgOpHead);
  overlayBgOpacityBox=new Slider{Minimum=10,Maximum=85,TickFrequency=5,IsSnapToTickEnabled=true,Value=Math.Clamp((int)Math.Round(overlayBgOpacity*100),10,85),Margin=new(0,4,0,0)};
  AutomationProperties.SetName(overlayBgOpacityBox,"Яркость фона плашки переводчика");
  overlayBgOpacityBox.ValueChanged+=(_,_)=>{
   overlayBgOpacity=Math.Round(overlayBgOpacityBox.Value/100.0,2);
   RefreshMiniOverlayTheme();
   markDraft();
  };
  overlayBgStack.Children.Add(overlayBgOpacityBox);
  var overlayBgCard=new Border{CornerRadius=new(10),BorderThickness=new(1),Padding=new(11,9,11,9),Margin=new(0,8,0,0),Child=overlayBgStack};
  overlayBgCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  overlayBgCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  section.Children.Add(overlayBgCard);
  RefreshMiniOverlayTheme();
  section.Children.Add(TranslatorSurface.Rule());
  var textSizeBox=new Slider{Minimum=14,Maximum=32,TickFrequency=1,IsSnapToTickEnabled=true,Value=Math.Clamp(preferences.TextSize,14,32)};
  var fontSize=TranslatorSurface.Text("",14,true);
  var fontLabel=new DockPanel();
  DockPanel.SetDock(fontSize,Dock.Right);fontLabel.Children.Add(fontSize);
  fontLabel.Children.Add(TranslatorSurface.Text("Размер текста перевода"));
  AutomationProperties.SetName(textSizeBox,"Размер текста перевода");
  section.Children.Add(fontLabel);section.Children.Add(textSizeBox);
  var showOriginal=Flag("Показывать исходный текст",preferences.ShowOriginal);
  section.Children.Add(TranslatorSurface.Rule());
  section.Children.Add(TranslatorSurface.Text("Перевод экрана",15,true));
  var screenScaleBox=new Slider{Minimum=70,Maximum=150,TickFrequency=5,SmallChange=5,LargeChange=10,
   IsSnapToTickEnabled=true,Value=Math.Clamp(preferences.ScreenBlockScale<=0?100:preferences.ScreenBlockScale,70,150)};
  var screenScaleVal=TranslatorSurface.Text("",14,true);
  var screenScaleLabel=new DockPanel{Margin=new(0,8,0,0)};
  DockPanel.SetDock(screenScaleVal,Dock.Right);screenScaleLabel.Children.Add(screenScaleVal);
  screenScaleLabel.Children.Add(TranslatorSurface.Text("Размер текста в блоках"));
  AutomationProperties.SetName(screenScaleBox,"Размер текста в блоках");
  section.Children.Add(screenScaleLabel);section.Children.Add(screenScaleBox);
  var screenSeamlessScaleBox=new Slider{Minimum=70,Maximum=150,TickFrequency=5,SmallChange=5,LargeChange=10,
   IsSnapToTickEnabled=true,Value=Math.Clamp(preferences.ScreenSeamlessScale<=0?110:preferences.ScreenSeamlessScale,70,150)};
  var screenSeamlessScaleVal=TranslatorSurface.Text("",14,true);
  var screenSeamlessScaleLabel=new DockPanel{Margin=new(0,8,0,0)};
  DockPanel.SetDock(screenSeamlessScaleVal,Dock.Right);screenSeamlessScaleLabel.Children.Add(screenSeamlessScaleVal);
  screenSeamlessScaleLabel.Children.Add(TranslatorSurface.Text("Размер текста в режиме «В тексте»"));
  AutomationProperties.SetName(screenSeamlessScaleBox,"Размер текста в режиме «В тексте»");
  section.Children.Add(screenSeamlessScaleLabel);section.Children.Add(screenSeamlessScaleBox);
  section.Children.Add(TranslatorSurface.Text("Для режима «В тексте» 100% повторяет высоту исходных букв, 110% делает текст чуть крупнее и читаемее.",12.5,false,"OrbitMuted"));
  var screenPreventOverlap=Flag("Смещать блоки, чтобы они не перекрывали друг друга",preferences.ScreenPreventOverlap);
  section.Children.Add(TranslatorSurface.Rule());
  section.Children.Add(TranslatorSurface.Text("Закрытие окна",15,true));
  section.Children.Add(TranslatorSurface.Text("Окно не закрывается от случайных кликов и закрывается по Esc, кнопке × или после замены.\nЗаменить текст можно, пока выделение сохраняется.",13,false,"OrbitMuted"));
  var preview=new TranslatorStudioPreview(value=>layout.SelectedValue=value,()=>tabs.SelectedIndex=2,
   ()=>{tabs.SelectedIndex=0;OpenConnection();},()=>enabled.IsChecked=true);
  preview.VerticalAlignment=VerticalAlignment.Top;
  cards.Children.Add(preview);
  void ArrangeCards(double width) {
   bool full=tabs.SelectedIndex==4;
   preview.Visibility=full?Visibility.Collapsed:Visibility.Visible;
   bool sideBySide=width>=900&&!full;
   leftCard.Width=sideBySide?new(.87,GridUnitType.Star):new(1,GridUnitType.Star);
   gutter.Width=sideBySide?new(17):new(0);
   rightCard.Width=sideBySide?new(1.13,GridUnitType.Star):new(0);
   Grid.SetColumn(preview,sideBySide?2:0);Grid.SetRow(preview,sideBySide?0:1);
   preview.Margin=sideBySide?new(0):new(0,16,0,0);
  }
  tabs.SelectionChanged+=(_,e)=>{if(e.OriginalSource==tabs)ArrangeCards(cards.ActualWidth);};
  ArrangeCards(0);
  cards.SizeChanged+=(_,change)=>ArrangeCards(change.NewSize.Width);
  void RefreshPreview() {
   string mode=(string)layout.SelectedValue;
   fontSize.Text=$"{(int)textSizeBox.Value} px";
   int sc=(int)screenScaleBox.Value;
   screenScaleVal.Text=sc==100?"100% (по умолчанию)":$"{sc}%";
   int ssc=(int)screenSeamlessScaleBox.Value;
   screenSeamlessScaleVal.Text=ssc==110?"110% (по умолчанию)":ssc==100?"100% (оригинал)":$"{ssc}%";
   layoutHint.Text=mode switch {
    "minimal"=>"Одна строка действий для быстрого копирования или замены.",
    "expanded"=>"Сравнение формулировок и оригинала для длинных текстов.",
    _=>"Карточка рядом с выделением. Язык и режим можно менять прямо в окне."
   };
   showOriginal.IsEnabled=mode!="minimal";
   delayValue.Text=$"{(int)delay.Value} мс";
   shortcutButton.Content=translateKey;
   imageShortcutButton.Content=imageKey;
   screenShortcutButton.Content=screenKey;
   lookupShortcutButton.Content=wordLookupKey;
   lookupShortcutLink.Visibility=lookup.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
   dictionarySection.Visibility=lookup.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
   lookupKeyButton.IsEnabled=lookup.IsChecked==true;
   emptyModePanel.Visibility=openOnEmpty.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
   emptyModeHint.Text=string.Equals(emptyModeSegments.SelectedValue as string,"double",StringComparison.OrdinalIgnoreCase)
    ?$"Одиночное {translateKey} без выделения не мешает браузеру и Word.\nБыстрое двойное нажатие открывает ручной ввод."
    :$"Если текст не выделен, {translateKey} сразу откроет окно ввода для своего слова или вставки (Ctrl + V).";
   bool auto=automatic.IsChecked==true&&(IsBlacklistMode()||allowedApps.Count>0)&&
    (!TranslatorService.IsCloud(SelectedProvider())||cloud.IsChecked==true);
   preview.SetCard(themeValue,miniOverlayBgLayer.Background,overlayBgOpacity);
   preview.Present(new(enabled.IsChecked==true,SelectedProvider(),DirectionMode(),SourceCode(),TargetCode()??"en",
    mode,TranslatorLanguages.CoerceTone(SelectedProvider(),selectedDefaultTone),(int)textSizeBox.Value,showOriginal.IsChecked==true,
    translateKey,auto,(int)delay.Value,customInstruction.Text.Trim(),
    ()=>preferences with {
     Provider=SelectedProvider(),DirectionMode=DirectionMode(),SourceLanguage=SourceCode(),TargetLanguage=TargetCode()??"en",
     DefaultTone=TranslatorLanguages.CoerceTone(SelectedProvider(),selectedDefaultTone),CustomInstruction=customInstruction.Text.Trim(),
     LocalModel=localModel.Text.Trim(),CloudModel=cloudModel.Text.Trim(),LocalEndpoint=localEndpoint.Text.Trim(),CloudEndpoint=cloudEndpoint.Text.Trim()
    }));
  }
  void RefreshEnabled() {
   bool on=enabled.IsChecked==true;
   enabled.Content=on?"Включён":"Выключен";
   navigation[StudioPage.Modules].Button.Opacity=on?1:.4;
   bool browser=TranslatorService.IsBrowser(SelectedProvider());
   automatic.IsEnabled=!browser;
   autoDetails.Visibility=!browser&&automatic.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
   cloud.IsEnabled=!browser&&TranslatorService.IsCloud(SelectedProvider());
   cloud.Visibility=cloud.IsEnabled?Visibility.Visible:Visibility.Collapsed;
   bool isBlacklist=IsBlacklistMode();
   automaticStatus.Text=browser?"Браузерный перевод вызывается горячей клавишей.":
    automatic.IsChecked!=true?"Модуль ждёт сочетания клавиш. Отслеживание ввода выключено.":
    !isBlacklist&&allowedApps.Count==0?"Укажите программы для автопоказа.":
    cloud.IsEnabled&&cloud.IsChecked!=true?"Для автопоказа требуется согласие на облачную отправку.":
    isBlacklist?"Автопоказ после паузы во всех программах, кроме чёрного списка (поля паролей защищены всегда).":
    "Автопоказ после паузы в указанных программах.";
   SyncToneControls();
   privacy.Text=SelectedProvider() switch {
    "local-llm" or "opus" or "gemma"=>"Текст остаётся на устройстве",
    FirefoxDesktopTranslator.Provider=>"Вручную · Google Translate во временном профиле фонового браузера",
    FirefoxDesktopTranslator.MicrosoftWebProvider=>"Вручную · Bing Translator во временном профиле фонового браузера",
    FirefoxDesktopTranslator.DeepLWebProvider=>"Вручную · DeepL во временном профиле фонового браузера",
    FirefoxDesktopTranslator.YandexWebProvider=>"Вручную · Яндекс Переводчик во временном профиле фонового браузера",
    TranslatorBrowserBridge.Provider=>"Вручную · текст может сохраниться в истории браузера",
    _=>"Текст отправляется в облачный сервис"
   };
   var capSnapshot=TranslatorDiagnostics.DescribeCapabilities(preferences with {Provider=SelectedProvider(),CloudEndpoint=cloudEndpoint.Text.Trim()});
   capabilitySummaryText.Text=$"Способы: {string.Join(" · ",capSnapshot.Methods)}\nЯзыки: {capSnapshot.LanguageSupport} · Стили: {(capSnapshot.SupportsStyles?"поддерживаются":"1 вариант")}";
   string speedSummary=TranslatorDiagnostics.SpeedSummary(SelectedProvider());
   capabilitySpeedText.Text=string.IsNullOrEmpty(speedSummary)?"":"Скорость\n"+speedSummary.Replace('–','-').Replace('—','-');
   capabilitySpeedText.Visibility=string.IsNullOrEmpty(speedSummary)?Visibility.Collapsed:Visibility.Visible;
   capabilityKeyBadge.Text=!capSnapshot.NeedsApiKey?"API-ключ не требуется":capSnapshot.ApiKeyConfigured?"API-ключ настроен":"Требуется API-ключ (нажмите «Способ перевода»)";
   capabilityKeyBadge.SetResourceReference(TextBlock.ForegroundProperty,!capSnapshot.NeedsApiKey||capSnapshot.ApiKeyConfigured?"TranslatorMint":"OrbitError");
   RefreshPreview();
  }
  controlCheckBtn.Click+=async (_,_)=>{
   controlCheckBtn.IsEnabled=false;
   controlCheckStatus.Text="Выполняем контрольный перевод «Hello» (EN → RU)…";
   var checkOpts=preferences with {
    Provider=SelectedProvider(),BackgroundBrowser=backgroundBrowser,BackgroundSpeedMode=backgroundSpeedMode,
    CloudModel=cloudModel.Text.Trim(),LocalModel=localModel.Text.Trim(),
    CloudEndpoint=cloudEndpoint.Text.Trim(),LocalEndpoint=localEndpoint.Text.Trim()
   };
   var sw=System.Diagnostics.Stopwatch.StartNew();
   try {
    using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(25));
    TranslatorResult res;
    if(TranslatorService.IsBackground(checkOpts.Provider)) {
     using var drv=new FirefoxDesktopTranslator(checkOpts.BackgroundBrowser,checkOpts.Provider);
     res=await drv.Translate("Hello","en","ru",cts.Token);
    } else if(checkOpts.Provider==TranslatorBrowserBridge.Provider) {
     throw new InvalidDataException("Для «В моём браузере» используйте кнопку «Проверить подключение» в диалоге подключения.");
    } else {
     res=(await TranslationEngine.Run(checkOpts,["Hello"],new TranslatorPair("en","ru"),TranslatorTone.Neutral,cts.Token))[0];
    }
    string timing=res.FromCache?"из кэша (<1 мс)":res.BrowserStartupMs>0?$"старт {res.BrowserStartupMs/1000.0:F1} с + сервис {res.ServiceLatencyMs} мс":$"{Math.Max(1,sw.ElapsedMilliseconds)} мс";
    controlCheckStatus.Text=$"Контрольный перевод: «{res.Text}» ({timing})";
    controlCheckStatus.SetResourceReference(TextBlock.ForegroundProperty,"TranslatorMint");
   } catch(Exception ex) {
    var diag=TranslatorDiagnostics.ClassifyError(ex,checkOpts);
    controlCheckStatus.Text=$"{diag.Title}: {diag.Detail}";
    controlCheckStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
   } finally {controlCheckBtn.IsEnabled=true;}
  };
  void ApplyProviderChange() {
   cloud.IsChecked=false;
   RefreshLanguageList(SourceSelection(),TargetCode());RefreshPair();RefreshEnabled();
  }
  methodChanged=()=>{RefreshProvider();ApplyProviderChange();markDraft();};
  provider.SelectionChanged+=(_,_)=>ApplyProviderChange();
  cloudEndpoint.TextChanged+=(_,_)=>{cloud.IsChecked=false;apiKey.Clear();RefreshCredential();};
  automatic.Checked+=(_,_)=>RefreshEnabled();
  automatic.Unchecked+=(_,_)=>RefreshEnabled();
  cloud.Checked+=(_,_)=>RefreshEnabled();
  cloud.Unchecked+=(_,_)=>RefreshEnabled();
  toneSegments.SelectionChanged+=(_,_)=>{
   if(updatingToneControls||toneSegments.SelectedValue is not string value)return;
   selectedDefaultTone=Enum.Parse<TranslatorTone>(value);
   markDraft();
  };
  tonePicker.SelectionChanged+=(_,_)=>{
   if(updatingToneControls||tonePicker.SelectedValue is not string value)return;
   selectedDefaultTone=Enum.Parse<TranslatorTone>(value);
   markDraft();
  };
  RefreshEnabled();

  var feedback=TranslatorSurface.Text("",13,false,"OrbitMuted");
  feedback.Margin=new(0,11,0,0);
  var undo=TranslatorSurface.Button("Отменить",()=>Navigate(StudioPage.Modules));
  undo.IsEnabled=false;
  markDraft=()=>{
   feedback.Text="Есть изменения";
   undo.IsEnabled=true;
   RefreshEnabled();
  };
  foreach(Selector box in new Selector[]{provider,sourceLanguage,targetLanguage,layout,ocrEngine,captureEngine,emptyModeSegments})
   box.SelectionChanged+=(_,_)=>{if(!loadingLanguages)markDraft();};
  appFilterMode.SelectionChanged+=(_,_)=>{RefreshAppChips();markDraft();};
  foreach(var box in new[]{cloudModel,cloudEndpoint,localModel,localEndpoint,customInstruction})
   box.TextChanged+=(_,_)=>markDraft();
  foreach(var box in new[]{automatic,cloud,showOriginal,screenPreventOverlap,screenFreeze,live,windowOnly,lookup,noHook,autoPasteImage,upload,openOnEmpty}) {
   box.Checked+=(_,_)=>markDraft();box.Unchecked+=(_,_)=>markDraft();
  }
  textSizeBox.ValueChanged+=(_,_)=>markDraft();
  screenScaleBox.ValueChanged+=(_,_)=>markDraft();
  screenSeamlessScaleBox.ValueChanged+=(_,_)=>markDraft();
  delay.ValueChanged+=(_,_)=>markDraft();
  var setupForMe=TranslatorSurface.ActionButton("sparkles","Настроить под меня",()=>{
   var wizard=new TranslatorSetupWizard(this,preferences with {
    Enabled=enabled.IsChecked==true,Automatic=automatic.IsChecked==true,AutomaticCloud=cloud.IsChecked==true,
    Provider=SelectedProvider(),TranslateKey=translateKey,SpeakKey=speechKey,ImageKey=imageKey,ScreenKey=screenKey,
    WordLookup=lookup.IsChecked==true,WordLookupKey=wordLookupKey,
    LiveScreen=live.IsChecked==true,WindowOnly=windowOnly.IsChecked==true,NoHook=noHook.IsChecked==true,
    CaptureEngine=captureEngine.SelectedItem as string??"GDI",OcrEngine=ocrEngine.SelectedItem as string??"Windows",
    ScreenFreezeFrame=screenFreeze.IsChecked==true
   },themeValue=="light");
   if(StudioModalHost.Show(this,wizard)==true&&wizard.Applied&&wizard.Result!=null) {
    Guard(()=>{
     StudioPreferences.Current.UpdateTranslator(wizard.Result);
     Navigate(StudioPage.Modules);
    });
   }
  },tip:"Настроить под меня",iconSize:14);
  setupForMe.SetResourceReference(BackgroundProperty,"OrbitSelection");
  setupForMe.SetResourceReference(BorderBrushProperty,"OrbitAccent");
  actions.Children.Add(setupForMe);actions.Children.Add(undo);
  if(runtime.ConfigurationPath is string config) {
   var path=Path.Combine(Path.GetDirectoryName(config),TranslatorRuntime.StatusFile);
   if(File.Exists(path))feedback.Text=File.ReadAllText(path);
  }
  page.Children.Add(feedback);
  void ChangeEnabled() {
   bool on=enabled.IsChecked==true;
   if(on==preferences.Enabled)return;
   Guard(()=>{
    try {
     StudioPreferences.Current.SetTranslatorEnabled(on);
     preferences=preferences with {Enabled=on};
    } finally {
     enabled.IsChecked=preferences.Enabled;
     RefreshEnabled();
    }
    feedback.Text=on?"Переводчик включён. Если Runtime уже работает, перезапустите его.":"Переводчик выключен.";
   });
  }
  enabled.Checked+=(_,_)=>ChangeEnabled();
  enabled.Unchecked+=(_,_)=>ChangeEnabled();
  void SaveModule() {
   var first=TranslatorChord.Parse(translateKey);
   var second=TranslatorChord.Parse(speechKey);
   var third=TranslatorChord.Parse(imageKey);
   var fourth=TranslatorChord.Parse(screenKey);
   var fifth=TranslatorChord.Parse(wordLookupKey);
   var uniqueChords=new HashSet<TranslatorChord>{first,second,third,fourth};
   if(lookup.IsChecked==true&&!uniqueChords.Add(fifth))throw new InvalidDataException($"{fifth} уже занято другим действием.");
   if(uniqueChords.Count<(lookup.IsChecked==true?5:4))throw new InvalidDataException("Назначьте разные сочетания для всех действий переводчика.");
   var next=preferences with {
    Enabled=enabled.IsChecked==true,Automatic=automatic.IsChecked==true,AutomaticCloud=cloud.IsChecked==true,Delay=(int)delay.Value,
    Apps=string.Join(", ",allowedApps),AutoAppFilterMode=IsBlacklistMode()?TranslatorInput.FilterBlacklist:TranslatorInput.FilterWhitelist,
    ExcludedApps=string.Join(", ",excludedApps),OpenOnEmptySelection=openOnEmpty.IsChecked==true,
    EmptyTranslateMode=string.Equals(emptyModeSegments.SelectedValue as string,"double",StringComparison.OrdinalIgnoreCase)?"double":"single",
    TranslateKey=first.ToString(),SpeakKey=second.ToString(),ImageKey=third.ToString(),
    ScreenKey=fourth.ToString(),WordLookupKey=fifth.ToString(),LiveScreen=live.IsChecked==true,WindowOnly=windowOnly.IsChecked==true,
    NoHook=noHook.IsChecked==true,WordLookup=lookup.IsChecked==true,AllowImageUpload=upload.IsChecked==true,AutoPasteImageOnOpen=autoPasteImage.IsChecked==true,
    CaptureEngine=captureEngine.SelectedItem as string??"GDI",OcrEngine=ocrEngine.SelectedItem as string??"Windows",
    ScreenFreezeFrame=screenFreeze.IsChecked==true,ScreenBlockScale=(int)screenScaleBox.Value,
    ScreenSeamlessScale=(int)screenSeamlessScaleBox.Value,ScreenPreventOverlap=screenPreventOverlap.IsChecked==true,Provider=SelectedProvider(),
    GoogleMethod=googleMethod,MicrosoftMethod=microsoftMethod,DeepLMethod=deeplMethod,YandexMethod=yandexMethod,
    BackgroundBrowser=backgroundBrowser,BackgroundSpeedMode=backgroundSpeedMode,BackgroundIdleMinutes=backgroundIdleMinutes,
    ExtensionBrowser=extensionBrowser,
    Direction=DirectionMode()==TranslatorLanguages.Fixed?(SourceCode(),TargetCode()) switch {
     ("ru","en")=>"ru-en",("en","ru")=>"en-ru",_=>preferences.Direction
    }:DirectionMode()==TranslatorLanguages.Legacy?"auto":preferences.Direction,
    SchemaVersion=TranslatorLanguages.Schema,DirectionMode=DirectionMode(),SourceLanguage=SourceCode(),TargetLanguage=TargetCode(),
    FavoritePairs=favoriteValues.ToArray(),Layout=(string)layout.SelectedValue,OverlayTheme=themeValue,
    UseOverlayImage=useImage,OverlayBackgroundImage=overlayBgImage,OverlayBackgroundOpacity=overlayBgOpacity,
    DefaultTone=TranslatorLanguages.CoerceTone(SelectedProvider(),selectedDefaultTone),CustomInstruction=customInstruction.Text.Trim(),
    TextSize=(int)textSizeBox.Value,ShowOriginal=showOriginal.IsChecked==true,
    LocalModel=localModel.Text.Trim(),CloudModel=cloudModel.Text.Trim(),LocalEndpoint=localEndpoint.Text.Trim(),
    CloudEndpoint=cloudEndpoint.Text.Trim()
   };
   if(preferences.SchemaVersion>TranslatorLanguages.Schema)TranslatorLanguages.Validate(preferences);
   TranslatorService.Validate(next);
   if(newPhoto&&backgroundBitmap!=null){
    string folder=Path.Combine(StudioPreferences.DefaultRoot,"Backgrounds");
    string path=Path.Combine(folder,"translator-photo-1.png");
    if(string.Equals(path,preferences.OverlayBackgroundImage,StringComparison.OrdinalIgnoreCase))
     path=Path.Combine(folder,"translator-photo-2.png");
    ImageCropWindow.SaveBackground(backgroundBitmap,path);
    next=next with {OverlayBackgroundImage=path};
   }
   StudioPreferences.Current.UpdateTranslator(next);
   newPhoto=false;overlayBgImage=next.OverlayBackgroundImage;
   preferences=StudioPreferences.Current.Translator;
   enabled.IsChecked=preferences.Enabled;
   RefreshEnabled();
   RefreshConnectionStatus();
   undo.IsEnabled=false;
   feedback.Text=preferences.Enabled?"Настройки сохранены. Для применения перезапустите Runtime.":"Настройки сохранены. Переводчик выключен.";
  }
  var moduleSave=TranslatorSurface.Button("Сохранить",()=>Guard(SaveModule),true);
  if(activeInterfaceMode!="orbinexis") {
   moduleSave.SetResourceReference(Control.BackgroundProperty,"OrbitAccent");
   moduleSave.SetResourceReference(Control.ForegroundProperty,"OrbitAccentText");
  }
  actions.Children.Add(moduleSave);
  startupTab.Children.Add(TranslatorSurface.Rule());
  startupTab.Children.Add(TranslatorSurface.Text("Runtime",15,true));
  var runtimeActions=new WrapPanel{Margin=new(0,8,0,0)};
  startupTab.Children.Add(runtimeActions);
  runtimeActions.Children.Add(TranslatorSurface.ActionButton("play","Запуск без радиального меню",()=>Guard(()=>{
   if(enabled.IsChecked!=true)throw new InvalidOperationException("Сначала включите переводчик.");
   SaveModule();
   var selected=document??WorkspaceDocument.TranslatorProject();
   bool started=runtime.Start(selected,editorExecutable:Environment.ProcessPath,
    confirmReplacement:()=>StudioModalHost.Confirm(this,"Запустить Runtime","Заменить текущую сессию Runtime сессией без радиальных меню?","Заменить","Отмена")==MessageBoxResult.Yes,
    prepareProject:document==null?null:Save,withoutMenus:true);
   feedback.Text=started?"Runtime запущен без радиального меню.":"Запуск отменён.";
  }),iconSize:13));
  return InspectorScroll(root);
 }
 sealed record TranslatorChoice(string Value,string Caption) {
  public override string ToString()=>Caption;
 }
 sealed record TranslatorProviderChoice(string Value,string Caption,string Hint,Geometry Icon) {
  public override string ToString()=>Caption;
 }
}
