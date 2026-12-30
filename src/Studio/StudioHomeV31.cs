using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

public sealed partial class StudioWindow {
 readonly AppResourceMonitor appResources=new();
 int homeSystemPage;
 readonly List<FrameworkElement> homeSystemViews=new();
 readonly List<Button> homeSystemTabs=new(),homeSystemDots=new();
 TextBlock homeCpu,homeRam,homeProcessCount,homeActiveProfile;
 ResourceHistoryChart homeResourceChart,homeMemoryChart;
 DateTime homeSampleTime;

 readonly SystemResourceMonitor homeSystemSampler=new();
 readonly Dictionary<string,(ResourceHistoryChart Chart,Button Button,TextBlock Value)> homeMetrics=new();
 string homeMetric="Runtime";
 TextBlock homeMetricTitle,homeMetricValue;
 static readonly Dictionary<string,string> MetricColors=new(){["Runtime"]="#79DFBF",["Studio"]="#B9A6FF",["Modules"]="#85BAFF",["CPU"]="#F7BF79",["RAM"]="#C2ACFF",["PCcpu"]="#76C9F6",["PCram"]="#74DFBC"};
 static Brush MetricBrush(string metric)=>StudioTheme.Brush(StudioTheme.IsLight?StudioColor.Mix(MetricColors[metric],"#142133",.55):MetricColors[metric]);

 Border BuildHomeSystemV31() {
  homeSystemViews.Clear();homeSystemTabs.Clear();homeSystemDots.Clear();homeMetrics.Clear();homeSampleTime=default;
  var panel=new StackPanel{Margin=new Thickness(20)};
  panel.Children.Add(Heading("Состояние системы"));
  var tabs=new WrapPanel{Margin=new Thickness(0,0,0,10)};panel.Children.Add(tabs);
  string[] titles=["Runtime","Проект","Нагрузка"];
  for(int i=0;i<titles.Length;i++) {
   int index=i;var button=Command(tabs,titles[i],()=>SelectHomeSystem(index));
   button.SetResourceReference(StyleProperty,"OrbitSegmentedButton");homeSystemTabs.Add(button);
   AutomationProperties.SetName(button,"Состояние системы · "+titles[i]);
  }
  StackPanel Page(){var view=new StackPanel{MinHeight=218};homeSystemViews.Add(view);panel.Children.Add(view);return view;}
  TextBlock Muted(string text=""){var value=new TextBlock{Text=text,FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};value.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");return value;}
  TextBlock Strong(string text="")=>new(){Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  void Row(Panel view,string title,TextBlock detail,UIElement trailing,bool divider=true) {
   var row=new DockPanel{Margin=new Thickness(0,10,0,10)};view.Children.Add(row);
   DockPanel.SetDock(trailing,Dock.Right);row.Children.Add(trailing);
   var copy=new StackPanel{Margin=new Thickness(0,0,9,0)};copy.Children.Add(Strong(title));copy.Children.Add(detail);row.Children.Add(copy);
   if(divider){var line=new Border{Height=1};line.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");view.Children.Add(line);}
  }
  Border Badge(TextBlock text){var badge=Card(text,"OrbitControl");badge.VerticalAlignment=VerticalAlignment.Center;badge.Padding=new Thickness(9,5,9,5);badge.BorderThickness=new Thickness(0);badge.CornerRadius=new CornerRadius(6);return badge;}
  Button Link(string title,Action action){var button=new Button{Content=title,Padding=new Thickness(8,4,8,4),MinHeight=31,VerticalAlignment=VerticalAlignment.Center};button.Click+=(_,_)=>Guard(action);return button;}
  void Footer(Panel view,UIElement action){var row=new DockPanel{Margin=new Thickness(0,12,0,0)};view.Children.Add(row);var diag=Link("Диагностика",()=>Navigate(StudioPage.Diagnostics));diag.SetResourceReference(ForegroundProperty,"OrbitV31Link");diag.SetResourceReference(StyleProperty,"OrbitGhostButton");DockPanel.SetDock(diag,Dock.Right);row.Children.Add(diag);if(action is Button button)button.HorizontalAlignment=HorizontalAlignment.Left;row.Children.Add(action);}
  var runtimePage=Page();homeRuntimeState=Strong();homeRuntimeDetail=Muted();
  Row(runtimePage,"Состояние",homeRuntimeDetail,Badge(homeRuntimeState));
  var profileButton=Link("Профили",()=>Navigate(StudioPage.Profiles));homeProfileButton=profileButton;
  homeActiveProfile=Muted();Row(runtimePage,"Активный профиль",homeActiveProfile,profileButton);
  var projectPage=Page();homeProjectState=Strong();
  int menuCount=menus.MenuCount,sectorCount=menus.Choices.Sum(c=>Math.Max(0,SettingsDocument.Array(c.Menu,"functions").Count-1));
  Row(projectPage,menus.Current?.ProfileName??"Проект",Muted(document==null?"Откройте проект":$"{menuCount} меню · {sectorCount} сект."),Badge(homeProjectState));
  homeRuntimeRevision=Muted();var compare=Link("Сравнить",OpenChangesDialog);compare.IsEnabled=document!=null;Row(projectPage,"Версия в Runtime",homeRuntimeRevision,compare);
  void Conflicts(Panel view) {
   var legacy=document==null?null:ProfileRules.Conflicts(document.Settings,HotkeyText.Display);
   var unified=document==null?null:HotkeyConflicts.FindConflicts(document.Settings,StudioPreferences.Current.Translator);
   int count=document==null?0:Math.Max(legacy.Count,unified.Count);
   string text=document==null?"Нет данных":count==0?"✓ Нет конфликтов":$"Есть конфликты · {count}";
   string tooltip=document==null?null:count==0?"Конфликтов между меню, профилями, жестами и переводчиком нет":
    string.Join(Environment.NewLine,legacy.Concat(unified.Select(c=>$"{c.First.Title} ↔ {c.Second.Title} ({c.First.DisplayHotkey})")).Distinct());
   var label=Strong(text);
   label.ToolTip=tooltip;
   label.Foreground=StudioTheme.Brush(document==null?StudioTheme.Palette.Muted:count==0?"#79DFBF":"#FF8A8A");
   var btn=Link(text,ShowHotkeyConflictsDialog);
   btn.Content=label;
   btn.SetResourceReference(StyleProperty,"OrbitGhostButton");
   btn.IsEnabled=document!=null;
   btn.ToolTip=tooltip;
   Row(view,"Конфликты клавиш",Muted("Меню, профили, жесты и переводчик"),btn,false);
  }
  Conflicts(runtimePage);Conflicts(projectPage);
  Footer(runtimePage,Link("Управление Runtime",()=>OpenSettingsTab(1)));
  var check=Link("Проверить проект",()=>ShowHomeProjectCheck());check.IsEnabled=document!=null;Footer(projectPage,check);
  var loadPage=Page();var reading=new DockPanel();loadPage.Children.Add(reading);
  homeMetricValue=Strong();DockPanel.SetDock(homeMetricValue,Dock.Right);reading.Children.Add(homeMetricValue);homeMetricTitle=Strong();reading.Children.Add(homeMetricTitle);
  var graphs=new Grid{Height=140,Margin=new Thickness(0,10,0,8)};loadPage.Children.Add(graphs);
  var meters=new System.Windows.Controls.Primitives.UniformGrid{Columns=5};loadPage.Children.Add(meters);
  meters.SizeChanged+=(_,e)=>meters.Columns=e.NewSize.Width<320?3:5;
  foreach(string key in new[]{"Runtime","Studio","Modules","CPU","RAM"}) {
   var chart=new ResourceHistoryChart{SeriesName=key=="CPU"?"CPU Orbinexis":key+" · память",SeriesBrush=MetricBrush(key),MemoryMetric=key!="CPU"};graphs.Children.Add(chart);
   var copy=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};copy.Children.Add(Muted(key));var value=Strong("—");value.HorizontalAlignment=HorizontalAlignment.Center;copy.Children.Add(value);
   var button=Link(key,()=>SelectHomeMetric(key));button.SetResourceReference(StyleProperty,"OrbitMetricButton");button.Content=copy;AutomationProperties.SetName(button,key);button.Margin=new Thickness(1.5);button.Padding=new Thickness(3,6,3,6);
   button.MouseEnter+=(_,_)=>StyleHomeMeter(key);button.MouseLeave+=(_,_)=>StyleHomeMeter(key);
   meters.Children.Add(button);homeMetrics.Add(key,(chart,button,value));
  }
  homeResourceChart=homeMetrics["CPU"].Chart;homeMemoryChart=homeMetrics["RAM"].Chart;homeCpu=homeMetrics["CPU"].Value;homeRam=homeMetrics["RAM"].Value;
  homeProcessCount=Muted("Последняя минута");Footer(loadPage,homeProcessCount);
  var dots=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};panel.Children.Add(dots);
  for(int i=0;i<3;i++) {
   int index=i;var dot=Command(dots,"",()=>SelectHomeSystem(index));dot.SetResourceReference(StyleProperty,"OrbitGhostButton");dot.MinHeight=30;dot.Padding=new Thickness(9,5,9,5);dot.Margin=new Thickness(0);dot.BorderThickness=new Thickness(0);
   AutomationProperties.SetName(dot,$"Страница состояния {i+1} из 3");dot.ToolTip=titles[i];homeSystemDots.Add(dot);
  }
  // Reserve two gutters so navigation never covers readings, controls or the graph.
  var overlay=new Grid{Background=Brushes.Transparent};
  overlay.ColumnDefinitions.Add(new(){Width=new GridLength(25)});
  overlay.ColumnDefinitions.Add(new());
  overlay.ColumnDefinitions.Add(new(){Width=new GridLength(25)});
  panel.Margin=new Thickness(3,20,3,20);Grid.SetColumn(panel,1);overlay.Children.Add(panel);
  var card=Card(overlay,"OrbitSurface");card.Name="HomeSystem";card.CornerRadius=new CornerRadius(14);
  foreach(int direction in new[]{-1,1}) {
   bool previous=direction<0;
   var arrow=Link(previous?"‹":"›",()=>SelectHomeSystem((homeSystemPage+3+direction)%3));
   arrow.ToolTip=previous?"Предыдущая страница":"Следующая страница";
   AutomationProperties.SetName(arrow,(string)arrow.ToolTip);
   arrow.Content=SvgGlyph(previous?"M15 5 L8 12 15 19":"M9 5 L16 12 9 19",16);
   arrow.MinWidth=0;arrow.Width=23;arrow.Height=42;arrow.Margin=new Thickness(0);
   arrow.VerticalAlignment=VerticalAlignment.Center;arrow.HorizontalContentAlignment=HorizontalAlignment.Center;
   arrow.Padding=new Thickness(0);arrow.SetResourceReference(BackgroundProperty,"OrbitControl");
   Grid.SetColumn(arrow,previous?0:2);overlay.Children.Add(arrow);
   void Reveal(bool near) {
    arrow.IsHitTestVisible=near;
    arrow.Opacity=near||arrow.IsKeyboardFocusWithin?1:0;
   }
   void Track(object sender,MouseEventArgs e){
    double x=e.GetPosition(overlay).X;Reveal(previous?x<=42:x>=overlay.ActualWidth-42);
   }
   Reveal(false);card.MouseEnter+=Track;card.MouseMove+=Track;card.MouseLeave+=(_,_)=>Reveal(false);
   arrow.GotKeyboardFocus+=(_,_)=>arrow.Opacity=1;
   arrow.LostKeyboardFocus+=(_,_)=>arrow.Opacity=arrow.IsHitTestVisible?1:0;
  }
  SelectHomeMetric(homeMetric);SelectHomeSystem(homeSystemPage);return card;
 }
 Button homeProfileButton;
 void ShowHomeProjectCheck() {
  if(document==null)return;
  var issues=ProfileRules.Conflicts(document.Settings).Concat(ProfileRules.Compatibility(document.Settings)).ToArray();
  StudioModalHost.Notify(this,issues.Length==0?"Конфликтов и неподдерживаемых команд нет.":string.Join(Environment.NewLine,issues),"Проверка проекта",MessageBoxButton.OK);
 }
 void SelectHomeSystem(int index) {
  homeSystemPage=Math.Clamp(index,0,2);
  for(int i=0;i<homeSystemViews.Count;i++) {
   bool active=i==homeSystemPage;homeSystemViews[i].Visibility=active?Visibility.Visible:Visibility.Collapsed;homeSystemTabs[i].Tag=active?"Active":null;
   homeSystemDots[i].Content=new Border{Width=active?26:8,Height=8,CornerRadius=new CornerRadius(4),Background=StudioTheme.Brush(active?"#F4F5FF":"#8389A0")};
  }
  if(homeSystemPage==2)RefreshHomeResources();
 }
 void StyleHomeMeter(string key) {
  var meter=homeMetrics[key];bool active=homeMetric==key;
  if(active||meter.Button.IsMouseOver)meter.Button.BorderBrush=MetricBrush(key);else meter.Button.SetResourceReference(BorderBrushProperty,"OrbitStroke");
  meter.Button.SetResourceReference(BackgroundProperty,active?"OrbitControl":"OrbitCanvas");
  if(active)meter.Value.Foreground=MetricBrush(key);else meter.Value.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
 }
 void SelectHomeMetric(string key) {
  homeMetric=key;
  foreach(var (name,meter) in homeMetrics){meter.Chart.Visibility=name==key?Visibility.Visible:Visibility.Collapsed;StyleHomeMeter(name);}
  homeMetricTitle.Text=key+" · "+(key=="CPU"?"загрузка процессора":"память");homeMetricValue.Foreground=MetricBrush(key);
  homeMetricValue.Text=homeMetrics[key].Chart.LatestReading;
 }
 void RefreshHomeResources() {
  if(homeSystemPage!=2||homeMetrics.Count==0||DateTime.UtcNow-homeSampleTime<TimeSpan.FromMilliseconds(800))return;
  homeSampleTime=DateTime.UtcNow;var reading=appResources.Sample(runtime.IsRunning?runtime.Id:0,runtime.ConfigurationPath);
  double total=homeSystemSampler.Sample().MemoryTotal/1048576d;
  var values=new Dictionary<string,double?>{["CPU"]=reading.Cpu,["RAM"]=reading.Memory/1048576d,["Runtime"]=reading.Runtime.Processes>0?reading.Runtime.Memory/1048576d:null,["Studio"]=reading.Studio.Memory/1048576d,["Modules"]=reading.Modules.Memory/1048576d};
  foreach(var (key,value) in values) {
   var meter=homeMetrics[key];meter.Chart.CapacityMiB=total;
   if(value is {} measured)meter.Chart.Add(measured);else meter.Chart.ClearSamples();
   meter.Value.Text=value is {} v?(key=="CPU"?$"{v:F1}%":total>0?$"{v/total:P2}":$"{v:F1} МиБ"):"—";
  }
  homeMetricValue.Text=homeMetrics[homeMetric].Chart.LatestReading;
 }

 sealed record HomeAction(string Id,string Caption,string Description,Color Accent,Action Run,bool NeedsProject=false);
 List<HomeAction> HomeActionCatalog()=>[
  new("open","Открыть проект","Загрузить другой профиль",Color.FromRgb(140,200,255),OpenProjectFromHome),
  new("new","Создать проект","Новый пустой или стартовый",Color.FromRgb(116,222,191),CreateNewProjectDialog),
  new("onboarding","Мастер настройки","Тема, профиль и переводчик",Color.FromRgb(200,182,255),()=>OpenOnboardingWizard()),
  new("menu","Создать меню","Новое радиальное меню",Color.FromRgb(200,182,255),()=>{Navigate(StudioPage.Menus);CreateRootMenu();},true),
  new("chain","Цепочки действий","Последовательности команд",Color.FromRgb(116,222,191),()=>Navigate(StudioPage.Chains),true),
  new("macros","Макросы и жесты","Запись действий и маршруты",Color.FromRgb(255,173,143),()=>Navigate(StudioPage.Macros),true),
  new("import","Импорт JSON","Перенести из AutoHotPie",Color.FromRgb(140,200,255),()=>{Import();if(document!=null)Navigate(StudioPage.Home);}),
  new("map","Карта проекта","Структура всех меню и связей",Color.FromRgb(233,162,255),OpenOrbitMapDialog,true),
  new("presets","Библиотека пресетов","Готовые наборы команд",Color.FromRgb(246,199,107),OpenPresetLibraryDialog,true),
  new("changes","Сравнить изменения","Черновик и сохранённый файл",Color.FromRgb(195,199,216),OpenChangesDialog,true),
  new("test","Тест меню","Проверка без запуска программ",Color.FromRgb(246,199,107),TestMenu,true),
  new("settings","Настройки","Оформление, Runtime и память",Color.FromRgb(195,199,216),()=>Navigate(StudioPage.Settings)),
  new("diagnostics","Диагностика","CPU и RAM всех модулей",Color.FromRgb(116,222,191),()=>Navigate(StudioPage.Diagnostics))
 ];
 string HomeActionsPath=>System.IO.Path.Combine(System.IO.Path.GetDirectoryName(StudioPreferences.DefaultPath),"Home.actions.json");
 static List<string> DefaultHomeActions()=>["open","chain","test"];
 const int PinLimit=4;
 List<string> ReadHomeActions() {
  try {
   var values=JsonSerializer.Deserialize<List<string>>(File.ReadAllText(HomeActionsPath));
   if(values is {Count:0})return [];
   var ids=HomeActionCatalog().Select(a=>a.Id).ToHashSet();
   var valid=values?.Where(ids.Contains).Distinct().Take(PinLimit).ToList();
   if(valid is {Count:>0})return valid;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){}
  return DefaultHomeActions();
 }
 UIElement BuildHomeActionsV31() {
  var outer=new StackPanel{Margin=new Thickness(14,9,14,9)};
  var head=new DockPanel();
  var more=Command(head,"",OpenHomeActions);DockPanel.SetDock(more,Dock.Right);
  more.Content=InlineIconButtonContent("M4 6 H20 M4 12 H20 M4 18 H20 M8 3 V9 M16 9 V15 M10 15 V21","Настроить");
  more.SetResourceReference(StyleProperty,"OrbitGhostButton");AutomationProperties.SetName(more,"Настроить действия");more.Margin=new Thickness(6,0,0,0);
  var all=Command(head,"Все команды",OpenCommandList);
  DockPanel.SetDock(all,Dock.Right);all.Margin=new Thickness(0);
  AutomationProperties.SetName(all,"Все команды");
  var title=new TextBlock{Text="Закреплённые команды",FontWeight=FontWeights.SemiBold,FontSize=15,
   VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
  var start=homeStartCommand=Command(head,"Запустить Runtime",()=>{if(!runtime.IsRunning)Run();});
  start.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  start.Padding=new Thickness(10,5,10,5);start.Margin=new Thickness(0,0,8,0);
  start.HorizontalContentAlignment=HorizontalAlignment.Center;
  DockPanel.SetDock(start,Dock.Right);
  head.Children.Add(title);outer.Children.Add(head);

  var actions=new System.Windows.Controls.Primitives.UniformGrid{VerticalAlignment=VerticalAlignment.Center};
  var catalog=HomeActionCatalog();
  var pinned=ReadHomeActions();
  actions.Visibility=pinned.Count==0?Visibility.Collapsed:Visibility.Visible;
  actions.Margin=new Thickness(-3,6,-3,0);
  actions.Columns=Math.Max(1,pinned.Count);
  var fullCaption=more.Content;
  var settingsGlyph=SvgGlyph("M4 6 H20 M4 12 H20 M4 18 H20 M8 3 V9 M16 9 V15 M10 15 V21",16);
  more.ToolTip="Настроить закреплённые команды";
  void Fit() {
   double width=head.ActualWidth;
   bool compact=width<640;
   more.Content=compact?settingsGlyph:fullCaption;
   title.Text=compact&&start.IsVisible?"Закреплено":"Закреплённые команды";
   actions.Columns=pinned.Count switch {4 when width<810=>2,3 when width<600=>2,_=>Math.Max(1,pinned.Count)};
  }
  head.SizeChanged+=(_,_)=>Fit();
  start.IsVisibleChanged+=(_,_)=>Fit();
  foreach(string id in pinned) {
   var action=catalog.Single(a=>a.Id==id);
   var inner=new DockPanel();
   var badge=HomeTileBadge(HomeActionIcon(action.Id),action.Accent);
   badge.Width=32;badge.Height=32;badge.CornerRadius=new CornerRadius(8);badge.Margin=new Thickness(0,0,10,0);
   DockPanel.SetDock(badge,Dock.Left);inner.Children.Add(badge);
   var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   copy.Children.Add(new TextBlock{Text=action.Caption,FontWeight=FontWeights.SemiBold,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
   var desc=new TextBlock{Text=action.Description,FontSize=11.5,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,1,0,0)};
   desc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   copy.Children.Add(desc);
   inner.Children.Add(copy);

   var button=Command(actions,"",action.Run);
   button.IsEnabled=!action.NeedsProject||document!=null;
   AutomationProperties.SetName(button,action.Caption);
   button.Content=inner;
   button.ToolTip=action.Caption+" · "+action.Description;
   button.Padding=new Thickness(10,7,10,7);
   button.Margin=new Thickness(3);
   button.MinHeight=48;
   button.HorizontalAlignment=HorizontalAlignment.Stretch;
   button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   button.SetResourceReference(BackgroundProperty,"OrbitControl");
   button.SetResourceReference(BorderBrushProperty,"OrbitStroke");
  }
  outer.Children.Add(actions);
  var card=Card(outer,"OrbitSurface");card.Name="HomeQuickActions";card.CornerRadius=new CornerRadius(14);return card;
 }
 static string HomeActionIcon(string id)=>id switch {
  "open"=>"M3 19 V6 Q3 5 4 5 H9 L11 8 H19 Q20 8 20 9 V11 M3 19 L6 11 H22 L19 19 Z",
  "new"=>"M12 5 V19 M5 12 H19",
  "onboarding"=>"M12 3 L14.5 9.5 L21 12 L14.5 14.5 L12 21 L9.5 14.5 L3 12 L9.5 9.5 Z",
  "chain"=>"M5 5 H11 V11 H5 Z M13 13 H19 V19 H13 Z M8 11 V16 H13",
  "test"=>"M7 5 L19 12 L7 19 Z",
  "menu"=>"M12 3 A9 9 0 1 0 21 12 H12 Z M15 3 A7 7 0 0 1 21 9 H15 Z",
  "macros"=>"M4 3 L10 20 L12 13 L20 10 Z",
  "import"=>"M12 3 V15 M7 10 L12 15 L17 10 M4 20 H20",
  "changes"=>"M12 7 V12 L16 14 M4 6 A9 9 0 1 1 3 16 M3 3 V8 H8",
  "diagnostics"=>"M3 12 H7 L10 5 L14 19 L17 12 H21",
  "settings"=>"M4 6 H20 M4 12 H20 M4 18 H20 M8 3 V9 M16 9 V15 M10 15 V21",
  "map"=>"M12 3 V9 M6 15 L3 21 M18 15 L21 21 M9 9 H15 V15 H9 Z",
  _=>"M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z"
 };
 FrameworkElement HomeActionSummary(HomeAction action) {
  var row=new DockPanel{Margin=new Thickness(2,3,6,3)};
  var badge=HomeTileBadge(HomeActionIcon(action.Id),action.Accent);
  badge.Width=30;badge.Height=30;badge.CornerRadius=new CornerRadius(7);badge.Margin=new Thickness(0,0,10,0);
  row.Children.Add(badge);
  var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  copy.Children.Add(new TextBlock{Text=action.Caption,FontWeight=FontWeights.SemiBold,FontSize=13});
  var detail=new TextBlock{Text=action.Description,FontSize=11.5,TextWrapping=TextWrapping.Wrap};
  detail.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  copy.Children.Add(detail);row.Children.Add(copy);return row;
 }
 void OpenCommandList() {
  var dialog=CatalogWindow("Все команды",510,570);StudioTheme.Apply(dialog);
  var list=new StackPanel{Margin=new Thickness(16)};
  dialog.Content=InspectorScroll(list);
  foreach(var action in HomeActionCatalog()) {
   var button=Command(list,"",()=>{StudioModalHost.Close(dialog,true);Guard(action.Run);});
   button.Content=HomeActionSummary(action);
   button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   button.IsEnabled=!action.NeedsProject||document!=null;
   AutomationProperties.SetName(button,action.Caption);
  }
  StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
 void OpenHomeActions() {
  var dialog=CatalogWindow("Закреплённые команды",626,616);StudioTheme.Apply(dialog);
  dialog.MinWidth=460;dialog.MinHeight=320;
  var root=new DockPanel();dialog.Content=new Border{Child=root,Padding=new Thickness(20)};
  var header=new DockPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var count=new TextBlock{Name="PinnedCount",FontWeight=FontWeights.SemiBold,FontSize=15,VerticalAlignment=VerticalAlignment.Center};
  count.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  AutomationProperties.SetLiveSetting(count,AutomationLiveSetting.Polite);
  DockPanel.SetDock(count,Dock.Right);header.Children.Add(count);
  header.Children.Add(new TextBlock{Text="Команды на Главной",FontSize=20,FontWeight=FontWeights.SemiBold});
  var hint=new TextBlock{FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
  hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(hint,Dock.Top);root.Children.Add(hint);
  var foot=new DockPanel{Margin=new Thickness(0,12,0,0),LastChildFill=false};DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);
  var list=new StackPanel();root.Children.Add(InspectorScroll(list));
  var selected=ReadHomeActions();
  var catalog=HomeActionCatalog();
  void Move(string id,int delta) {
   int index=selected.IndexOf(id);
   if(index<0||index+delta<0||index+delta>=selected.Count)return;
   selected.RemoveAt(index);selected.Insert(index+delta,id);Refresh(id);
  }
  void Refresh(string focusId=null) {
   count.Text=$"{selected.Count} из {PinLimit}";
   hint.Text=(selected.Count==PinLimit?"Снимите отметку, чтобы добавить другую команду.":
    "Отметьте до четырёх команд. Можно снять все отметки.")+" Порядок меняют стрелки или Alt + ↑ / ↓.";
   list.Children.Clear();
   CheckBox focus=null;
   foreach(var action in catalog.OrderBy(a=>selected.Contains(a.Id)?selected.IndexOf(a.Id):PinLimit)) {
    int index=selected.IndexOf(action.Id);
    var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
    var pin=new CheckBox{IsChecked=index>=0,Content="Закрепить",VerticalAlignment=VerticalAlignment.Center,
     IsEnabled=index>=0||selected.Count<PinLimit,Margin=new Thickness(8,0,4,0)};
    AutomationProperties.SetName(pin,"Закрепить · "+action.Caption);
    StudioTheme.UseSwitch(pin);
    DockPanel.SetDock(pin,Dock.Right);row.Children.Add(pin);
    if(focusId==action.Id)focus=pin;
    void PinChanged(object sender,RoutedEventArgs args) {
     if(pin.IsChecked==true&&selected.Count<PinLimit)selected.Add(action.Id);
     else selected.Remove(action.Id);
     Refresh(action.Id);
    }
    pin.Checked+=PinChanged;pin.Unchecked+=PinChanged;
    if(index>=0) {
     void Arrow(string icon,int delta,string label) {
      var button=Command(row,icon,()=>Move(action.Id,delta));
      button.IsEnabled=index+delta>=0&&index+delta<selected.Count;
      button.Margin=new Thickness(3,0,0,0);button.Padding=new Thickness(8,2,8,2);
      button.VerticalAlignment=VerticalAlignment.Center;
      button.ToolTip=label+" · "+action.Caption;
      AutomationProperties.SetName(button,(string)button.ToolTip);
      DockPanel.SetDock(button,Dock.Right);
     }
     Arrow("↓",1,"Ниже");Arrow("↑",-1,"Выше");
     row.PreviewKeyDown+=(_,e)=>{
      var key=e.Key==Key.System?e.SystemKey:e.Key;
      if(Keyboard.Modifiers!=ModifierKeys.Alt||key is not (Key.Up or Key.Down))return;
      e.Handled=true;Move(action.Id,key==Key.Up?-1:1);
     };
    }
    row.Children.Add(HomeActionSummary(action));
    var card=Card(row,index>=0?"OrbitControl":"OrbitSurface");
    card.Padding=new Thickness(10,4,10,4);card.Margin=new Thickness(0,0,4,5);list.Children.Add(card);
   }
   if(focus!=null){focus.Focus();focus.BringIntoView();}
  }
  Refresh();
  var reset=Command(foot,"По умолчанию",()=>{selected=DefaultHomeActions();Refresh();});
  DockPanel.SetDock(reset,Dock.Left);
  var save=Command(foot,"Сохранить",()=>{
   try {
    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(HomeActionsPath));
    WorkspaceDocument.WriteAtomic(HomeActionsPath,JsonSerializer.SerializeToNode(selected));
   } catch(Exception e)when(e is IOException or UnauthorizedAccessException) {
    hint.Text="Сохранение не удалось. "+e.Message;return;
   }
   StudioModalHost.Close(dialog,true);Navigate(StudioPage.Home);
  });
  DockPanel.SetDock(save,Dock.Right);save.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  var cancel=Command(foot,"Отмена",()=>StudioModalHost.Close(dialog,false));cancel.IsCancel=true;DockPanel.SetDock(cancel,Dock.Right);
  StudioModalHost.Show(this,dialog);
 }
 Border launchShortcutSection;
 Button launchShortcutButton;
 ContentControl launchShortcutValue;
 UIElement BuildLaunchShortcutSection() {
  var panel=new StackPanel{Margin=new Thickness(14,10,14,10)};
  var row=new DockPanel();panel.Children.Add(row);
  launchShortcutButton=Command(row,"Изменить",()=>Guard(()=>{BeginHotkeyCapture();RefreshLaunchShortcut();}));
  DockPanel.SetDock(launchShortcutButton,Dock.Right);
  launchShortcutValue=new ContentControl{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,12,0)};
  DockPanel.SetDock(launchShortcutValue,Dock.Right);row.Children.Add(launchShortcutValue);
  row.Children.Add(new TextBlock{Text="Запуск Runtime · выбранное меню",TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
  var note=new TextBlock{Text="Изменение сохраняется в проекте. Для применения сохраните проект и перезапустите Runtime.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
  note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");panel.Children.Add(note);
  var help=new WrapPanel{Margin=new Thickness(0,8,0,0)};panel.Children.Add(help);
  Command(help,"Показать сочетания клавиш",OpenShortcutReference);
  Command(help,"Таблица конфликтов клавиш…",ShowHotkeyConflictsDialog);
  launchShortcutSection=Card(panel,"OrbitSurface");launchShortcutSection.Margin=new Thickness(0,0,0,18);RefreshLaunchShortcut();return launchShortcutSection;
 }
 void RefreshLaunchShortcut() {
  if(launchShortcutValue==null)return;
  string keys=HotkeyText.Display(menus.Current?.Key?["hotkey"]?.ToString()??"");
  launchShortcutValue.Content=capturingHotkey?new TextBlock{Text="Нажмите сочетание · Esc отменяет",TextWrapping=TextWrapping.Wrap}:ShortcutKeys(keys);
  launchShortcutButton.IsEnabled=document!=null&&!capturingHotkey;
 }
 static FrameworkElement ShortcutKeys(string keys) {
  var group=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  if(string.IsNullOrWhiteSpace(keys))return new TextBlock{Text="Не назначено",FontSize=12};
  foreach(string key in keys.Split(" + ",StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)) {
   var text=new TextBlock{Text=key,FontSize=12,FontWeight=FontWeights.Medium};
   var chip=Card(text,"OrbitControl");chip.CornerRadius=new CornerRadius(5);chip.Padding=new Thickness(6,2,6,2);chip.Margin=new Thickness(0,0,4,0);
   group.Children.Add(chip);
  }
  return group;
 }
 void OpenShortcutReference() {
  var dialog=CatalogWindow("Сочетания клавиш",760,540);StudioTheme.Apply(dialog);
  var panel=new StackPanel{Margin=new Thickness(24)};dialog.Content=InspectorScroll(panel);
  panel.Children.Add(new TextBlock{Text="Сочетания клавиш",FontSize=24,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
  var subtitle=new TextBlock{Text="Команды Studio и сочетание для запуска выбранного меню.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,18)};subtitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");panel.Children.Add(subtitle);
  var shortcuts=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};panel.Children.Add(shortcuts);
  shortcuts.SizeChanged+=(_,e)=>shortcuts.Columns=e.NewSize.Width<480?1:2;
  foreach(var item in new[]{("Ctrl + K","Найти команду или настройку"),("Ctrl + S","Сохранить проект"),("Ctrl + Z","Отменить изменение"),("Ctrl + Y","Повторить изменение"),("Ctrl + Shift + F1","Показать или скрыть дерево меню"),("Ctrl + Shift + F2","Показать или скрыть инспектор")}) {
   var tile=new StackPanel();tile.Children.Add(new TextBlock{Text=item.Item2,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});tile.Children.Add(ShortcutKeys(item.Item1));
   var card=Card(tile,"OrbitSurface");card.Padding=new Thickness(14);card.Margin=new Thickness(0,0,10,10);shortcuts.Children.Add(card);
  }
  var runtimeShortcut=new DockPanel();var keyRow=ShortcutKeys(HotkeyText.Display(menus.Current?.Key?["hotkey"]?.ToString()??""));DockPanel.SetDock(keyRow,Dock.Right);runtimeShortcut.Children.Add(keyRow);
  runtimeShortcut.Children.Add(new TextBlock{Text="Запуск выбранного меню Runtime",TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});var runtimeCard=Card(runtimeShortcut,"OrbitSurface");runtimeCard.Padding=new Thickness(14);panel.Children.Add(runtimeCard);
  var close=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};panel.Children.Add(close);Command(close,"Закрыть",()=>StudioModalHost.Close(dialog,false)).IsCancel=true;StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
 void OpenLaunchHotkeySettings() {
  Navigate(StudioPage.Settings);settingsTabs.SelectedIndex=1;
  Dispatcher.BeginInvoke(new Action(()=>{launchShortcutSection?.BringIntoView();launchShortcutButton?.Focus();}));
 }
}

internal sealed class ResourceHistoryChart : FrameworkElement {
 readonly List<(DateTime At,double Value)> history=new();
 internal bool Detailed {get;set;}
 internal bool Compact {get;set;}
 internal bool MemoryMetric {get;set;}
 internal Brush SeriesBrush {get;set;}
 internal string SeriesName {get;set;}="Замер";
 internal double CapacityMiB {get;set;}
 internal string LatestReading=>history.Count==0?"Нет данных":Value(history[^1].Value);
 Window host;
 internal void ClearSamples(){history.Clear();ClearProbe();}
 void ClearProbe(){pinned=false;pinnedSample=null;selected=-1;InvalidateVisual();}
 void OutsideClick(object sender,MouseButtonEventArgs e){if(pinned&&!IsMouseOver)ClearProbe();}
 int selected=-1;
 bool pinned;
 (DateTime At,double Value)? pinnedSample;
 internal ResourceHistoryChart() {
  Focusable=true;Cursor=Cursors.Cross;Loaded+=(_,_)=>{StudioTheme.Changed+=InvalidateVisual;host=Window.GetWindow(this);if(host!=null){host.PreviewMouseDown+=OutsideClick;host.Deactivated+=HostDeactivated;}};
  Unloaded+=(_,_)=>{StudioTheme.Changed-=InvalidateVisual;if(host!=null){host.PreviewMouseDown-=OutsideClick;host.Deactivated-=HostDeactivated;}host=null;ClearProbe();};
  IsVisibleChanged+=(_,_)=>{if(!IsVisible)ClearProbe();};
  AutomationProperties.SetName(this,"График ресурсов Orbinexis");
  void ProbePointer(object sender,MouseEventArgs e){if(!pinned)Select(e.GetPosition(this).X);}
  MouseEnter+=ProbePointer;MouseMove+=ProbePointer;
  MouseLeave+=(_,_)=>{if(!pinned)ClearProbe();};
  MouseLeftButtonDown+=(_,e)=>{Focus();Select(e.GetPosition(this).X);pinned=selected>=0;pinnedSample=pinned?history[selected]:null;e.Handled=true;};
  PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape){ClearProbe();e.Handled=true;}
   else if(e.Key is Key.Left or Key.Right&&history.Count>0){pinned=true;selected=Math.Clamp((selected<0?history.Count-1:selected)+(e.Key==Key.Right?1:-1),0,history.Count-1);pinnedSample=history[selected];ShowReading();e.Handled=true;}
  };
 }
 void HostDeactivated(object sender,EventArgs e)=>ClearProbe();
 void Select(double x) {
  if(history.Count==0)return;
  var at=DateTime.UtcNow-TimeSpan.FromSeconds(60*(1-Math.Clamp((x-42)/Math.Max(1,ActualWidth-42),0,1)));
  selected=Enumerable.Range(0,history.Count).MinBy(i=>Math.Abs((history[i].At-at).TotalSeconds));ShowReading();
 }
 string Value(double value)=>MemoryMetric?(CapacityMiB>0?$"{value:F1} МиБ · {value/CapacityMiB:P2}":$"{value:F1} МиБ"):$"{value:F1}%";
 double PlotValue(double value)=>MemoryMetric&&CapacityMiB>0?value/CapacityMiB*100:value;
 void ShowReading()=>InvalidateVisual();
 internal void Add(double value) {
  var now=DateTime.UtcNow;history.Add((now,Math.Max(0,value)));
  int remove=history.TakeWhile(p=>now-p.At>TimeSpan.FromSeconds(60)).Count();
  if(remove>0){history.RemoveRange(0,remove);selected-=remove;}
  InvalidateVisual();
 }
 protected override void OnRender(DrawingContext dc) {
  base.OnRender(dc);dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));double w=ActualWidth,h=ActualHeight-22;if(w<=47||h<=12)return;
  var palette=StudioTheme.Palette;
  var brush=SeriesBrush as SolidColorBrush??StudioTheme.Brush(palette.Accent);
  double maximum=Math.Max(.01,history.Select(p=>PlotValue(p.Value)*1.09).DefaultIfEmpty(1).Max());
  double unit=maximum<=.25?.05:maximum<=1?.2:maximum<5?.5:10;maximum=Math.Ceiling(maximum/unit)*unit;
  if(!MemoryMetric||CapacityMiB>0)maximum=Math.Min(100,maximum);
  if(Compact) {
   var bounds=new Rect(0,0,w,ActualHeight);var ink=brush.Color;
   dc.DrawRoundedRectangle(null,new Pen(new SolidColorBrush(Color.FromArgb(110,ink.R,ink.G,ink.B)),1),bounds,3,3);
   if(history.Count==0)return;
   var endTime=DateTime.UtcNow;
   Point Sample(int i)=>new(Math.Clamp(w-(endTime-history[i].At).TotalSeconds*w/60,0,w),ActualHeight-2-PlotValue(history[i].Value)/maximum*(ActualHeight-4));
   var path=new StreamGeometry();using(var g=path.Open()){
    g.BeginFigure(new Point(Sample(0).X,ActualHeight),true,true);
    for(int i=0;i<history.Count;i++)g.LineTo(Sample(i),i>0,false);
    g.LineTo(new Point(Sample(history.Count-1).X,ActualHeight),false,false);
   }
   dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(90,ink.R,ink.G,ink.B),Color.FromArgb(6,ink.R,ink.G,ink.B),90),new Pen(brush,1.3),path);
   dc.DrawEllipse(brush,null,Sample(history.Count-1),1.6,1.6);return;
  }
  const double left=42;double plotWidth=w-left-5;
  void Label(string text,double x,double y){var f=new FormattedText(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Variable Text"),10,StudioTheme.Brush(palette.Muted),VisualTreeHelper.GetDpi(this).PixelsPerDip);dc.DrawText(f,new Point(x,y));}
  var grid=new Pen(StudioTheme.Brush(palette.Border),1){DashStyle=new DashStyle(new double[]{2,4},0)};
  if(Detailed) {
   grid.DashStyle=DashStyles.Solid;
   for(int i=1;i<8;i++)dc.DrawLine(grid,new Point(left+plotWidth*i/8,0),new Point(left+plotWidth*i/8,h));
   for(int i=1;i<4;i+=2)dc.DrawLine(grid,new Point(left,h*i/4),new Point(w-5,h*i/4));
   var edge=brush.Clone();edge.Opacity=.43;dc.DrawRoundedRectangle(null,new Pen(edge,1),new Rect(left,0,plotWidth,h),3,3);
  }
  for(int i=0;i<=2;i++){double y=i*h/2;dc.DrawLine(grid,new Point(left,y),new Point(w,y));Label(MemoryMetric&&CapacityMiB<=0?$"{maximum*(2-i)/2:F0}":(maximum*(2-i)/2).ToString(maximum<=1?"F2":"F1")+"%",0,Math.Clamp(y-6,0,h-12));}
  Label("−60 с",left,h+6);Label("−30 с",left+plotWidth/2-15,h+6);Label(DateTime.Now.ToString("HH:mm:ss"),Math.Max(left,w-45),h+6);
  if(history.Count==0){Label("Ожидание замера",left+8,Math.Max(2,h/2-6));return;}
  var now=DateTime.UtcNow;
  Point AtSample((DateTime At,double Value) sample)=>new(Math.Max(left,w-5-(now-sample.At).TotalSeconds*plotWidth/60),h-3-Math.Clamp(PlotValue(sample.Value)/maximum,0,1)*(h-6));
  Point At(int i)=>AtSample(history[i]);
  var line=new StreamGeometry();var area=new StreamGeometry();
  using(var c=line.Open()){c.BeginFigure(At(0),false,false);for(int i=1;i<history.Count;i++)c.LineTo(At(i),true,false);}
  using(var c=area.Open()){c.BeginFigure(new Point(At(0).X,h),true,true);for(int i=0;i<history.Count;i++)c.LineTo(At(i),true,false);c.LineTo(new Point(At(history.Count-1).X,h),true,false);}
  var color=brush.Color;var fill=new LinearGradientBrush(Color.FromArgb(65,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B),90);
  dc.DrawGeometry(fill,null,area);dc.DrawGeometry(null,new Pen(brush,1.6),line);
  dc.DrawEllipse(brush,null,At(history.Count-1),3,3);
  var probe=pinnedSample??(selected>=0&&selected<history.Count?history[selected]:((DateTime At,double Value)?)null);
  if(probe is {} sample) {
   var point=AtSample(sample);
   var guide=new Pen(StudioTheme.Brush(palette.Muted),1){DashStyle=DashStyles.Dash};
   dc.DrawLine(guide,new Point(point.X,0),new Point(point.X,h));
   dc.DrawEllipse(brush,new Pen(StudioTheme.Brush(palette.Surface),2),point,5,5);
   var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
   FormattedText Text(string text,Brush ink)=>new(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Variable Text"),12,ink,dpi);
   var time=Text(sample.At.ToLocalTime().ToString("HH:mm:ss"),brush);
   var value=Text(SeriesName+"    "+Value(sample.Value),StudioTheme.Brush(palette.Text));
   double width=Math.Min(w-4,Math.Max(time.Width,value.Width)+24);
   double x=point.X+10+width<=w-2?point.X+10:Math.Max(2,point.X-width-10);
   double y=Math.Clamp(point.Y-56,1,Math.Max(1,h-51));
   dc.DrawRoundedRectangle(StudioTheme.Brush(palette.Canvas),new Pen(StudioTheme.Brush(palette.Border),1),new Rect(x,y,width,50),9,9);
   dc.PushClip(new RectangleGeometry(new Rect(x+8,y,width-16,50)));
   dc.DrawText(time,new Point(x+12,y+7));dc.DrawText(value,new Point(x+12,y+26));dc.Pop();
  }
 }
}
