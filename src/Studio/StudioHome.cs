using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Studio;

public sealed partial class StudioWindow {
 TextBlock homeIntro,homeRuntimeState,homeHeroState,homeHeroSaveState,homeRuntimeDetail,homeProjectState,homeRuntimeRevision;
 Border homeHeroSaveBadge;
 (string Path,DateTime Modified,long Length) observedProject;
 string observedProjectRevision;
 Ellipse homeHeroDot;
 OrbitalRuntimeVisualization homeOrbit;
 OrbitalRuntimeState homeOrbitState;
 Button homeStartCommand;
 StackPanel homeTilesHost;
 UniformGrid homeCountsGrid;
 readonly Dictionary<string,Button> homeTileButtons=new(StringComparer.Ordinal);
 bool homeEditTiles;
 readonly List<string> pendingFlyOffIds=new();
 bool? lastObservedTranslatorEnabled;

 sealed record HomeTileInfo(string Id,string Title,string Caption,string Value,Color Accent,StudioPage Page,bool RequiresProject,string IconData,bool Enabled=true);

 UIElement BuildHomePage() {
  var page=new StackPanel{MaxWidth=1160};
  var headerTop=new DockPanel{MinHeight=85,Margin=new Thickness(0)};
  var cmpBtn=new Button{Padding=new Thickness(12,6,12,6),VerticalAlignment=VerticalAlignment.Center,IsEnabled=document!=null};
  cmpBtn.Content=InlineIconButtonContent("M12 8 V12 L15 14 M3 12 A9 9 0 1 0 6 5.6 L3 8 M3 3 V8 H8","Сравнить изменения");
  AutomationProperties.SetName(cmpBtn,"Сравнить изменения");
  cmpBtn.Click+=(_,_)=>Guard(OpenChangesDialog);
  DockPanel.SetDock(cmpBtn,Dock.Right);headerTop.Children.Add(cmpBtn);
  var headerTitles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var breadcrumb=new TextBlock{Text=document==null?"Откройте проект для настройки меню":menus.Current?.ProfileName??"Текущий проект",FontSize=12,Margin=new Thickness(0,6,0,0)};
  breadcrumb.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  headerTitles.Children.Add(new TextBlock{Text="Главная",FontSize=27,FontWeight=FontWeights.SemiBold});headerTitles.Children.Add(breadcrumb);
  headerTop.Children.Add(headerTitles);
  page.Children.Add(headerTop);

  bool trEnabled=StudioPreferences.Load(StudioPreferences.DefaultPath).Translator.Enabled;
  if(lastObservedTranslatorEnabled==true&&!trEnabled)pendingFlyOffIds.Add("translator");
  lastObservedTranslatorEnabled=trEnabled;

  var scroll=InspectorScroll(page);
  scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
  scroll.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  page.HorizontalAlignment=HorizontalAlignment.Stretch;
  var hero=BuildHomeHero(scroll,out var illustrationColumn,out var copy,out var illustration,out var adaptHomeHero);
  hero.Margin=new Thickness(0,0,0,14);page.Children.Add(hero);
  homeTilesHost=new StackPanel{Margin=new Thickness(0,0,0,6)};
  page.Children.Add(homeTilesHost);
  RebuildHomeTiles();

  var overview=new Grid{Name="HomeOverview",Margin=new Thickness(0,4,0,14)};
  overview.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  overview.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  overview.RowDefinitions.Add(new(){Height=GridLength.Auto});
  overview.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var recent=BuildHomeRecents(out bool hasRecents);overview.Children.Add(recent);
  var system=BuildHomeSystem();overview.Children.Add(system);
  page.Children.Add(overview);
  var homeRoot=new DockPanel();
  var quickActions=BuildHomeActions(hasRecents);DockPanel.SetDock(quickActions,Dock.Bottom);homeRoot.Children.Add(quickActions);
  ((FrameworkElement)quickActions).Margin=new Thickness(0,10,7,0);
  homeRoot.Children.Add(scroll);

  void Adapt(double width) {
   bool shortPage=homeRoot.ActualHeight is >0 and <560;
   bool compact=width<880||shortPage;
   bool inScroll=shortPage||width<760;
   if(inScroll&&homeRoot.Children.Contains(quickActions)) {
    homeRoot.Children.Remove(quickActions);
    page.Children.Insert(2,quickActions);
   } else if(!inScroll&&page.Children.Contains(quickActions)) {
    page.Children.Remove(quickActions);
    homeRoot.Children.Insert(0,quickActions);
   }
   ((FrameworkElement)quickActions).Margin=inScroll?new Thickness(0,0,0,12):new Thickness(0,10,7,0);
   headerTop.MinHeight=compact?54:85;
   ((TextBlock)headerTitles.Children[0]).FontSize=compact?20:27;
   breadcrumb.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
   adaptHomeHero(compact);
   bool sideBySide=width>=470;
   illustrationColumn.Width=sideBySide?new GridLength(compact?.48:1,GridUnitType.Star):new GridLength(0);
   Grid.SetColumnSpan(copy,sideBySide?1:2);
   Grid.SetRow(illustration,sideBySide?0:1);
   Grid.SetColumn(illustration,sideBySide?1:0);
   Grid.SetColumnSpan(illustration,sideBySide?1:2);
   illustration.Height=compact?142:252;
   illustration.VerticalAlignment=VerticalAlignment.Center;
   illustration.Margin=sideBySide?new Thickness(0,0,8,0):new Thickness(12,0,12,12);
   bool wide=width>=720;
   if(homeCountsGrid!=null) {
    int count=Math.Max(1,homeCountsGrid.Children.Count);
    homeCountsGrid.Columns=wide?Math.Clamp(count,1,5):2;
   }
   Grid.SetColumnSpan(recent,wide?1:2);
   recent.Margin=wide?new Thickness(0,0,14,0):new Thickness(0,0,0,12);
   Grid.SetColumn(system,wide?1:0);Grid.SetRow(system,wide?0:1);Grid.SetColumnSpan(system,wide?1:2);
  }
  page.SizeChanged+=(_,eventArgs)=>Adapt(eventArgs.NewSize.Width);
  homeRoot.SizeChanged+=(_,_)=>Adapt(page.ActualWidth);
  Adapt(0);
  var state=ReadRuntimeState();
  RenderRailRuntime(state);RenderHomeRuntime(state);
  return homeRoot;
 }

 Border BuildHomeHero(ScrollViewer scroll,out ColumnDefinition illustrationColumn,out StackPanel copy,out OrbitalRuntimeVisualization illustration,out Action<bool> adaptHomeHero) {
  var layout=new Grid{MinHeight=264,ClipToBounds=true};
  layout.SizeChanged+=(_,e)=>layout.Clip=new RectangleGeometry(new Rect(0,0,e.NewSize.Width,e.NewSize.Height),16,16);
  layout.ColumnDefinitions.Add(new(){Width=new GridLength(1.15,GridUnitType.Star)});
  illustrationColumn=new ColumnDefinition();layout.ColumnDefinitions.Add(illustrationColumn);
  layout.RowDefinitions.Add(new(){Height=GridLength.Auto});
  layout.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var ground=new HomeHeroGround{IsHitTestVisible=false};Grid.SetColumnSpan(ground,2);Grid.SetRowSpan(ground,2);layout.Children.Add(ground);
  layout.MouseEnter+=(_,e)=>{if(StudioPreferences.Current.AnimateRuntime)ground.Move(e.GetPosition(layout));};
  layout.MouseMove+=(_,e)=>{if(StudioPreferences.Current.AnimateRuntime)ground.Move(e.GetPosition(layout));};
  layout.MouseLeave+=(_,_)=>ground.Move(null);

  copy=new StackPanel{Margin=new Thickness(32,26,12,26),VerticalAlignment=VerticalAlignment.Center};layout.Children.Add(copy);
  var badges=new WrapPanel{Margin=new Thickness(0,0,0,10)};copy.Children.Add(badges);
  var runtimePill=new Border{CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(0),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,8,4)};
  runtimePill.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  runtimePill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var session=new DockPanel();
  homeHeroDot=new Ellipse{Width=7,Height=7,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(homeHeroDot,Dock.Left);session.Children.Add(homeHeroDot);
  homeHeroState=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap};session.Children.Add(homeHeroState);
  AutomationProperties.SetLiveSetting(homeHeroState,AutomationLiveSetting.Polite);
  runtimePill.Child=session;badges.Children.Add(runtimePill);

  homeHeroSaveState=new TextBlock{FontSize=12,Text="Без проекта"};
  homeHeroSaveBadge=new Border{CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(0),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,0,4),Child=homeHeroSaveState};
  homeHeroSaveBadge.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  homeHeroSaveBadge.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  badges.Children.Add(homeHeroSaveBadge);

  var heroTitle=new TextBlock{Name="HomeMenuTitle",Text=document==null?"Твоё рабочее пространство":menus.Current?.Key?["name"]?.ToString()??"Главное меню",FontSize=32,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
  copy.Children.Add(heroTitle);
  string shortcut=HotkeyText.Display(menus.Current?.Key?["hotkey"]?.ToString()??"");
  var projectName=homeIntro=new TextBlock{
   Text=document==null?"Откройте проект, чтобы настроить меню, или используйте встроенные модули.":"Откройте редактор, чтобы настроить меню.",
   FontSize=16,LineHeight=25,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)
  };
  projectName.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");copy.Children.Add(projectName);

  var conflict=document==null?null:ProfileRules.Conflicts(document.Settings,HotkeyText.Display).FirstOrDefault(s=>s.StartsWith("Ошибка:"));
  if(conflict!=null) {
   var warning=new TextBlock{Name="HomeHotkeyConflict",Text="Конфликт · "+conflict["Ошибка:".Length..].Trim(),
    ToolTip=conflict,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,
    FontSize=13,LineHeight=18,MaxHeight=38,Margin=new Thickness(0,5,0,0)};
   warning.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
   AutomationProperties.SetLiveSetting(warning,AutomationLiveSetting.Polite);
   copy.Children.Add(warning);
  }
  var actions=new WrapPanel{Margin=new Thickness(0,16,0,0)};copy.Children.Add(actions);
  bool hasMenu=document!=null&&menus.Current!=null;
  if(document==null) {
   var wizardHero=Command(actions,"",()=>OpenOnboardingWizard());
   wizardHero.Content=InlineIconButtonContent("M12 3 L14.5 9.5 L21 12 L14.5 14.5 L12 21 L9.5 14.5 L3 12 L9.5 9.5 Z","Первоначальная настройка");
   AutomationProperties.SetName(wizardHero,"Первоначальная настройка на Главной");
   wizardHero.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   var newHero=Command(actions,"",CreateNewProjectDialog);
   newHero.Content=InlineIconButtonContent("M12 5 V19 M5 12 H19","Создать проект");
   AutomationProperties.SetName(newHero,"Создать проект на Главной");
   var openHero=Command(actions,"",OpenProjectFromHome);
   openHero.Content=InlineIconButtonContent("M3 19 V6 Q3 5 4 5 H9 L11 8 H19 Q20 8 20 9 V11 M3 19 L6 11 H22 L19 19 Z","Открыть проект");
   AutomationProperties.SetName(openHero,"Открыть проект на Главной");
   var importHero=Command(actions,"",()=>{Import();if(document!=null)Navigate(StudioPage.Home);});
   importHero.Content=InlineIconButtonContent("M12 3 V15 M7 10 L12 15 L17 10 M4 19 H20","Импортировать JSON");
   AutomationProperties.SetName(importHero,"Импортировать JSON на Главной");
  } else {
   var create=Command(actions,"",()=>Navigate(StudioPage.Menus));
   create.Content=InlineIconButtonContent("M12 3 A9 9 0 1 0 21 12 H12 Z M15 3 A7 7 0 0 1 21 9 H15 Z","Открыть редактор");
   AutomationProperties.SetName(create,"Открыть редактор меню");
   create.SetResourceReference(StyleProperty,"OrbitPrimaryButton");create.IsEnabled=hasMenu;
   var testBtn=Command(actions,"",TestMenu);testBtn.IsEnabled=hasMenu;
   testBtn.Content=InlineIconButtonContent("M7 5 L19 12 L7 19 Z","Тест меню");
   AutomationProperties.SetName(testBtn,"Тест меню");
  }

  illustration=homeOrbit=new OrbitalRuntimeVisualization(scroll);
  homeOrbit.OrbitClicked+=id=>Guard(()=>{
   if(id=="runtime")OpenSettingsTab(1);
   else if(BuildHomeTileCatalog().TryGetValue(id,out var tile)&&(!tile.RequiresProject||document!=null))Navigate(tile.Page);
  });
  layout.Children.Add(illustration);

  var orbitTipText=new TextBlock{FontSize=12,FontWeight=FontWeights.Medium};
  orbitTipText.Foreground=Brushes.White;
  var orbitTipBadge=new Border{
   CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Padding=new Thickness(11,5,11,5),
   HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,12,14,0),
   IsHitTestVisible=false,Visibility=Visibility.Collapsed,Child=orbitTipText
  };
  orbitTipBadge.Background=StudioTheme.Brush(StudioColor.Mix(StudioTheme.Palette.Surface,StudioTheme.Palette.Accent,.13));
  orbitTipBadge.BorderBrush=StudioTheme.Brush(StudioColor.Mix(StudioTheme.Palette.Border,StudioTheme.Palette.Accent,.46));
  Grid.SetColumn(orbitTipBadge,1);layout.Children.Add(orbitTipBadge);
  homeOrbit.OrbitHovered+=tip=>{
   if(string.IsNullOrWhiteSpace(tip))orbitTipBadge.Visibility=Visibility.Collapsed;
   else {orbitTipText.Text=tip;orbitTipBadge.Visibility=Visibility.Visible;}
  };
  homeOrbit.OrbitHoveredId+=id=>{
   foreach(var (tileId,btn) in homeTileButtons) {
    bool lit=id!=null&&string.Equals(tileId,id,StringComparison.Ordinal);
    btn.SetResourceReference(BorderBrushProperty,lit?"OrbitAccent":btn.Opacity<.9?"OrbitMuted":"OrbitStroke");
    btn.BorderThickness=new Thickness(lit?1.8:1);
   }
  };
  var heroCopy=copy;var saveBadge=homeHeroSaveBadge;
  string intro=projectName.Text;
  string activeHotkey=menus.Current?.Key?["hotkey"]?.ToString();
  if(!string.IsNullOrWhiteSpace(activeHotkey)) {
   var hkBadge=new Button {
    Name="HomeHotkey",Content=ShortcutKeys(shortcut),Padding=new Thickness(8,3,8,3),MinHeight=27,
    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,4),
    ToolTip="Изменить сочетание запуска Runtime · "+shortcut
   };
   hkBadge.SetResourceReference(BackgroundProperty,"OrbitCanvas");
   AutomationProperties.SetName(hkBadge,"Изменить сочетание запуска Runtime");
   hkBadge.Click+=(_,_)=>Guard(OpenLaunchHotkeySettings);
   hkBadge.Margin=new Thickness(0,0,8,4);badges.Children.Insert(1,hkBadge);
  }
  adaptHomeHero=compact=>{
   layout.MinHeight=compact?164:264;
   heroCopy.Margin=compact?new Thickness(16,12,4,8):new Thickness(32,26,12,26);
   badges.Margin=new Thickness(0,0,0,compact?3:10);
   heroTitle.FontSize=compact?21:32;
   heroTitle.TextTrimming=TextTrimming.CharacterEllipsis;
   heroTitle.TextWrapping=compact?TextWrapping.NoWrap:TextWrapping.Wrap;
   heroTitle.ToolTip=heroTitle.Text;
   saveBadge.Visibility=compact&&!dirty?Visibility.Collapsed:Visibility.Visible;
   if(document==null)projectName.Text=compact?"Откройте или создайте проект.":intro;
   projectName.Visibility=compact&&document!=null?Visibility.Collapsed:Visibility.Visible;
   actions.Margin=new Thickness(0,compact?8:16,0,0);
  };
  var card=Card(layout,"OrbitHomeBanner");
  card.CornerRadius=new CornerRadius(16);
  return card;
 }

 Dictionary<string,HomeTileInfo> BuildHomeTileCatalog() {
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  bool trOn=prefs.Translator.Enabled;
  int menuCount=menus.MenuCount;
  int profileCount=document==null?0:SettingsDocument.Array(document.Settings,"appProfiles").Count;
  int chainCount=document==null?0:AutomationModel.Chains(document.Settings).Count;
  int tplCount=document==null?0:Templates(document.Settings).Count;
  int macroCount=document==null?0:AutomationModel.Chains(document.Settings).Count(c=>c["studioMacro"]?.ToString()=="true");
  return new(StringComparer.Ordinal) {
   ["menus"]=new("menus","Меню","Радиальные меню",menuCount.ToString(),Color.FromRgb(200,182,255),StudioPage.Menus,true,
    "M12 3 A9 9 0 1 0 21 12 H12 Z M15 3 A7 7 0 0 1 21 9 H15 Z"),
   ["profiles"]=new("profiles","Профили","Профили",profileCount.ToString(),Color.FromRgb(140,200,255),StudioPage.Profiles,true,
    "M16 8 A4 4 0 1 1 8 8 A4 4 0 0 1 16 8 Z M4 20 V18 C4 15 7 14 12 14 C17 14 20 15 20 18 V20"),
   ["chains"]=new("chains","Цепочки","Цепочки",chainCount.ToString(),Color.FromRgb(116,222,191),StudioPage.Chains,true,
    "M10 7 L13 4 A5 5 0 0 1 20 11 L17 14 M7 10 L4 13 A5 5 0 0 0 11 20 L14 17 M9 15 L15 9"),
   ["templates"]=new("templates","Текстовые шаблоны","Шаблоны текста",tplCount.ToString(),Color.FromRgb(246,199,107),StudioPage.Templates,true,
    "M6 3 H14 L19 8 V21 H6 Z M14 3 V8 H19 M9 12 H16 M9 16 H16"),
   ["translator"]=new("translator","Переводчик","Переводчик",trOn?"Вкл":"Выкл",Color.FromRgb(233,162,255),StudioPage.Modules,false,
    "M4 6 H14 M9 4 V6 M6 6 C6 10 8.5 13 12 14.5 M12 6 C11 9.5 8.5 12 5 14 M13 20 L17 10 L21 20 M14.2 17 H19.8",trOn),
   ["diagnostics"]=new("diagnostics","Диагностика","Диагностика",runtime.IsRunning?"OK":"Стоп",Color.FromRgb(116,222,191),StudioPage.Diagnostics,false,
    "M3 12 H7 L10 5 L14 19 L17 12 H21"),
   ["settings"]=new("settings","Настройки","Настройки","4 разд.",Color.FromRgb(195,199,216),StudioPage.Settings,false,
    "M12 8.5 A3.5 3.5 0 1 0 12 15.5 A3.5 3.5 0 1 0 12 8.5 M12 3 V5 M12 19 V21 M3 12 H5 M19 12 H21 M5.6 5.6 L7 7 M17 17 L18.4 18.4 M18.4 5.6 L17 7 M7 17 L5.6 18.4"),
   ["macros"]=new("macros","Макросы","Макросы",macroCount.ToString(),Color.FromRgb(255,173,143),StudioPage.Macros,true,
    "M4 3 L10 20 L12.5 13 L19.5 10.5 L4 3 Z"),
   ["icons"]=new("icons","Библиотека иконок","Иконки","Каталог",Color.FromRgb(140,200,255),StudioPage.Icons,true,
    "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z")
  };
 }

 void RebuildHomeTiles() {
  if(homeTilesHost==null)return;
  homeTilesHost.Children.Clear();
  homeTileButtons.Clear();
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  var catalog=BuildHomeTileCatalog();
  var activeIds=prefs.HomeTiles;
  var activeTiles=activeIds.Where(catalog.ContainsKey).Select(id=>catalog[id]).ToArray();
  var availableToAdd=catalog.Values.Where(t=>!activeIds.Contains(t.Id,StringComparer.Ordinal)).ToArray();

  var header=new DockPanel{Margin=new Thickness(2,0,2,8)};
   var editToggle=new Button{
    Content=homeEditTiles?"Готово":"Настроить плитки",Padding=new Thickness(10,5,10,5),FontSize=12.5,VerticalAlignment=VerticalAlignment.Center
   };
  if(homeEditTiles)editToggle.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(editToggle,homeEditTiles?"Готово настройка плиток":"Настроить плитки");
  editToggle.Click+=(_,_)=>{homeEditTiles=!homeEditTiles;RebuildHomeTiles();};
  DockPanel.SetDock(editToggle,Dock.Right);header.Children.Add(editToggle);
  var headerNote=new TextBlock{
   Text=homeEditTiles?"Настройка плиток":"Разделы",
   FontSize=18,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap
  };
  headerNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  header.Children.Add(headerNote);
  homeTilesHost.Children.Add(header);

  bool wide=homeTilesHost.ActualWidth<=0||homeTilesHost.ActualWidth>=700;
  homeCountsGrid=new UniformGrid{
   Name="HomeCounts",Columns=wide?Math.Clamp(activeTiles.Length,1,5):2,Margin=new Thickness(-6,0,-6,4)
  };
  for(int idx=0;idx<activeTiles.Length;idx++) {
   var tile=activeTiles[idx];
   var badge=HomeTileBadge(tile.IconData,tile.Accent);
   badge.HorizontalAlignment=HorizontalAlignment.Center;
   badge.Margin=new Thickness(0,0,0,6);

   var valueText=new TextBlock{
    Text=tile.Value,FontSize=25,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,TextAlignment=TextAlignment.Center
   };
   valueText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");

   var captionText=new TextBlock{
    Text=tile.Caption,FontSize=12.5,HorizontalAlignment=HorizontalAlignment.Center,TextAlignment=TextAlignment.Center,
    TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,2,0,0)
   };
   captionText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");

   var stack=new DockPanel();
   DockPanel.SetDock(badge,Dock.Left);stack.Children.Add(badge);
   {
    badge.Margin=new Thickness(0,0,10,0);badge.VerticalAlignment=VerticalAlignment.Center;
    valueText.FontSize=21;valueText.HorizontalAlignment=HorizontalAlignment.Left;valueText.TextAlignment=TextAlignment.Left;
    captionText.HorizontalAlignment=HorizontalAlignment.Left;captionText.TextAlignment=TextAlignment.Left;captionText.TextWrapping=TextWrapping.Wrap;
    var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};copy.Children.Add(valueText);copy.Children.Add(captionText);stack.Children.Add(copy);
   }

   if(homeEditTiles) {
    int currentIndex=idx;
    Button Mini(string cap,string tip,bool can,Action run) {
     var b=new Button{Content=cap,Width=22,Height=24,MinHeight=24,Padding=new Thickness(0),IsEnabled=can,ToolTip=tip,FontSize=12};
     b.SetResourceReference(StyleProperty,"OrbitGhostButton");AutomationProperties.SetName(b,tip+" · "+tile.Title);
     b.Click+=(_,_)=>Guard(run);return b;
    }
    var arrangement=new Grid();stack.Margin=new Thickness(23,12,23,0);stack.VerticalAlignment=VerticalAlignment.Center;arrangement.Children.Add(stack);
    var left=Mini("‹","Влево",currentIndex>0,()=>MoveHomeTile(currentIndex,-1));left.HorizontalAlignment=HorizontalAlignment.Left;left.VerticalAlignment=VerticalAlignment.Center;arrangement.Children.Add(left);
    var right=Mini("›","Вправо",currentIndex<activeTiles.Length-1,()=>MoveHomeTile(currentIndex,1));right.HorizontalAlignment=HorizontalAlignment.Right;right.VerticalAlignment=VerticalAlignment.Center;arrangement.Children.Add(right);
    var remove=Mini("×","Убрать плитку",activeTiles.Length>1,()=>RemoveHomeTile(tile.Id));remove.HorizontalAlignment=HorizontalAlignment.Right;remove.VerticalAlignment=VerticalAlignment.Top;remove.Margin=new Thickness(0,2,3,0);arrangement.Children.Add(remove);
    var editCard=new Border{Child=arrangement,MinHeight=94,Margin=new Thickness(6,0,6,8),CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1)};
    editCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
    editCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
    editCard.MouseEnter+=(_,_)=>editCard.BorderBrush=new SolidColorBrush(tile.Accent);editCard.MouseLeave+=(_,_)=>editCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
    homeCountsGrid.Children.Add(editCard);
   } else {
    var tileGrid=new Grid{HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch};
    var chevron=new TextBlock{Text="›",FontSize=15,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-2,2,0),Opacity=0.65};
    chevron.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    tileGrid.Children.Add(chevron);
    stack.VerticalAlignment=VerticalAlignment.Center;
    tileGrid.Children.Add(stack);

    bool canClick=!tile.RequiresProject||document!=null;
    var button=new Button{
     Content=tileGrid,MinHeight=94,Margin=new Thickness(6,0,6,8),Padding=new Thickness(16,14,16,14),
     HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
     IsEnabled=canClick,ToolTip=tile.Title,Opacity=tile.Enabled?1:.48
    };
    button.SizeChanged+=(_,e)=>{
     bool small=e.NewSize.Width<170;
     button.Padding=small?new Thickness(8,9,8,9):new Thickness(16,14,16,14);
     badge.Width=badge.Height=small?28:36;
     badge.Margin=new Thickness(0,0,small?6:10,0);
     captionText.FontSize=small?11.5:12.5;
     chevron.Visibility=small?Visibility.Collapsed:Visibility.Visible;
    };
    button.SetResourceReference(BackgroundProperty,"OrbitSurface");
    button.SetResourceReference(BorderBrushProperty,tile.Enabled?"OrbitStroke":"OrbitMuted");
    AutomationProperties.SetName(button,tile.Title+": "+tile.Value);
    string tileId=tile.Id;
    button.MouseEnter+=(_,_)=>homeOrbit?.SetExternalHighlight(tileId);
    button.MouseLeave+=(_,_)=>homeOrbit?.SetExternalHighlight(null);
    button.Click+=(_,_)=>Guard(()=>Navigate(tile.Page));
    homeTileButtons[tileId]=button;
    homeCountsGrid.Children.Add(button);
   }
  }
  homeTilesHost.Children.Add(homeCountsGrid);

  if(homeEditTiles&&availableToAdd.Length>0) {
   var addWrap=new WrapPanel{Margin=new Thickness(0,4,0,6),VerticalAlignment=VerticalAlignment.Center};
   var addLbl=new TextBlock{Text="Добавить на орбиту:",FontSize=12.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,8,4)};
   addLbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   addWrap.Children.Add(addLbl);
   foreach(var t in availableToAdd) {
    var addBtn=new Button{Content="+ "+t.Caption,Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,6,4),FontSize=12.5};
    AutomationProperties.SetName(addBtn,"Добавить "+t.Title);
    string addId=t.Id;
    addBtn.Click+=(_,_)=>Guard(()=>AddHomeTile(addId));
    addWrap.Children.Add(addBtn);
   }
   homeTilesHost.Children.Add(addWrap);
  }
  RefreshHomeOrbit();
 }

 void MoveHomeTile(int index,int delta) {
  var list=StudioPreferences.Load(StudioPreferences.DefaultPath).HomeTiles.ToList();
  int next=index+delta;
  if(index<0||next<0||index>=list.Count||next>=list.Count)return;
  (list[index],list[next])=(list[next],list[index]);
  StudioPreferences.Current.Update(homeTiles:list.ToArray());
  RebuildHomeTiles();
 }

 void RemoveHomeTile(string id) {
  var list=StudioPreferences.Load(StudioPreferences.DefaultPath).HomeTiles.ToList();
  if(list.Count<=1||!list.Remove(id))return;
  pendingFlyOffIds.Add(id);
  StudioPreferences.Current.Update(homeTiles:list.ToArray());
  RebuildHomeTiles();
 }

 void AddHomeTile(string id) {
  var list=StudioPreferences.Load(StudioPreferences.DefaultPath).HomeTiles.ToList();
  if(list.Contains(id,StringComparer.Ordinal))return;
  list.Add(id);
  StudioPreferences.Current.Update(homeTiles:list.ToArray());
  RebuildHomeTiles();
 }

 static Border HomeTileBadge(string outline,Color accent) {
  var icon=new Path{
   Data=Geometry.Parse(outline),StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
  };
  icon.Stroke=new SolidColorBrush(accent);
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(icon);
  var vb=new Viewbox{Width=17,Height=17,Child=canvas,IsHitTestVisible=false};
  var fill=new SolidColorBrush(Color.FromArgb(0x24,accent.R,accent.G,accent.B));fill.Freeze();
  var stroke=new SolidColorBrush(Color.FromArgb(0x52,accent.R,accent.G,accent.B));stroke.Freeze();
  return new Border{
   Width=34,Height=34,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Background=fill,BorderBrush=stroke,Child=vb,IsHitTestVisible=false
  };
 }

 static StackPanel InlineIconButtonContent(string outline,string text) {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var path=new Path{
   Data=Geometry.Parse(outline),StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
  };
  path.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){
   RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Button),1)
  });
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(path);
  row.Children.Add(new Viewbox{Width=15,Height=15,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center,Child=canvas,IsHitTestVisible=false});
  row.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center});
  return row;
 }

 Border BuildHomeRecents(out bool hasRecents) {
  var recent=new StackPanel{Name="RecentObjects",Margin=new Thickness(16)};
  var recHead=new DockPanel{Margin=new Thickness(0,0,0,10)};
  recHead.Children.Add(Heading("Продолжить работу"));
  recent.Children.Add(recHead);
  var destinations=RecentObjects().ToArray();
  hasRecents=destinations.Length>0;
  if(!hasRecents)AddOpenProjectCommand(recent);
  foreach(var destination in destinations) {
   var row=new DockPanel();
   (string outline,Color accent)=destination.Page switch {
    StudioPage.Menus=>("M12 3 A9 9 0 1 0 21 12 H12 Z M15 3 A7 7 0 0 1 21 9 H15 Z",Color.FromRgb(200,182,255)),
    StudioPage.Profiles=>("M16 8 A4 4 0 1 1 8 8 A4 4 0 0 1 16 8 Z M4 20 V18 C4 15 7 14 12 14 C17 14 20 15 20 18 V20",Color.FromRgb(140,200,255)),
    StudioPage.Chains=>("M10 7 L13 4 A5 5 0 0 1 20 11 L17 14 M7 10 L4 13 A5 5 0 0 0 11 20 L14 17 M9 15 L15 9",Color.FromRgb(116,222,191)),
    _=>("M6 3 H14 L19 8 V21 H6 Z M14 3 V8 H19 M9 12 H16 M9 16 H16",Color.FromRgb(246,199,107))
   };
   var iconBox=HomeTileBadge(outline,accent);iconBox.Margin=new Thickness(0,0,10,0);
   DockPanel.SetDock(iconBox,Dock.Left);row.Children.Add(iconBox);
   var chevron=new TextBlock{Text="›",FontSize=17,Margin=new Thickness(10,0,2,0),VerticalAlignment=VerticalAlignment.Center};
   chevron.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   DockPanel.SetDock(chevron,Dock.Right);row.Children.Add(chevron);
   var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   copy.Children.Add(new TextBlock{Text=destination.Name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
   var kind=new TextBlock{Text=destination.Detail??destination.Kind,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=destination.Detail};
   kind.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   copy.Children.Add(kind);
   row.Children.Add(copy);
   var button=Command(recent,"",()=>{
    var match=RecentObjects().FirstOrDefault(item=>item.Id==destination.Id);
    if(match!=null)match.Open();
    else {Navigate(StudioPage.Home);status.Text="Объект больше недоступен.";}
   });
   button.Content=row;button.HorizontalAlignment=button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   button.Margin=new Thickness(0,0,0,6);button.Padding=new Thickness(10,8,10,8);
   button.SetResourceReference(BackgroundProperty,"OrbitSurface");
   button.BorderThickness=new Thickness(0);button.MinHeight=60;
   button.ToolTip=destination.Name;AutomationProperties.SetName(button,destination.Name+" · "+destination.Kind);
  }
  var card=Card(recent,"OrbitSurface");card.CornerRadius=new CornerRadius(14);card.VerticalAlignment=VerticalAlignment.Top;
  return card;
 }

 static Viewbox HomeIcon(string outline) {
  var icon=new Path{Data=Geometry.Parse(outline),StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
  icon.SetResourceReference(Shape.StrokeProperty,"OrbitFocus");
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(icon);
  return new Viewbox{Width=20,Height=20,Margin=new Thickness(0,0,6,0),
   VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,Child=canvas};
 }

 void AddOpenProjectCommand(Panel panel) {
  const string title="Открыть проект";
  var content=new StackPanel{Orientation=Orientation.Horizontal};
  content.Children.Add(HomeIcon("M3 19 V6 Q3 5 4 5 H9 L11 8 H19 Q20 8 20 9 V11 M3 19 L6 11 H22 L19 19 Z"));
  content.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center});
  var button=Command(panel,"",OpenProjectFromHome);
  button.Content=content;AutomationProperties.SetName(button,title);
 }

 Border BuildHomeSystem()=>BuildHomeSystemV31();
 UIElement BuildHomeActions(bool hasRecents)=>BuildHomeActionsV31();

 void OpenProjectFromHome(){Open();if(document!=null)Navigate(StudioPage.Home);}
 JsonObject ReadRuntimeDiagnostics() {
  if(!runtime.IsRunning)return null;
  try {
   string raw=runtime.Diagnostics();
   return raw.StartsWith('{')?JsonNode.Parse(raw) as JsonObject:null;
  } catch(Exception error)when(error is System.IO.IOException or UnauthorizedAccessException or JsonException){return null;}
 }
 RuntimeState ReadRuntimeState() {
  if(!runtime.IsRunning)return new(false,null,null);
  var diagnostics=ReadRuntimeDiagnostics();
  bool? Flag(string name)=>diagnostics?[name]?.ToString() switch {"1" or "true"=>true,"0" or "false"=>false,_=>null};
  var error=diagnostics?["error"] is JsonValue errorNode&&errorNode.TryGetValue<string>(out string message)?message:null;
  bool same=runtime.IsRunningFor(document);
  string saved=same&&runtime.LoadedRevision!=null?ReadSavedRuntimeRevision():null;
  return new(true,Flag("hotkeysPaused"),diagnostics?["name"]?.ToString(),Flag("chainActive")==true,error,
   Flag("hookActive"),saved==null?null:runtime.LoadedRevision==saved,
   document!=null&&runtime.ProjectPath!=null&&!same,runtime.WithoutMenus);
 }
 void RefreshRuntimePresentation() {
  ReconnectRuntime();
  var snapshot=ReadRuntimeState();
  RenderRailRuntime(snapshot);
  if(currentPage==StudioPage.Home&&homeRuntimeState!=null){RenderHomeRuntime(snapshot);RefreshHomeResources();}
  if(currentPage==StudioPage.Settings||settingsPage?.IsVisible==true)RenderSettingsRuntimeCommand(snapshot);
  if(altShellHost?.Content is IAltShellView alt)alt.RefreshRuntimeStatus(snapshot.Running,snapshot.Description,snapshot.ColorKey,snapshot.Profile??"");
  if(launchShortcutValue?.IsVisible==true)RefreshLaunchShortcut();
  if(settingsStartup?.IsVisible==true)RefreshStartupSettings();
 }
 bool ReconnectRuntime() {
  if(runtime.IsRunning)return runtime.IsRunningFor(document);
  if(!runtime.TryAttach(document,Environment.ProcessPath))return false;
  execute.IsChecked=runtime.BuiltinActionsEnabled;
  return true;
 }
 string ReadSavedRuntimeRevision() {
  try {
   var file=new System.IO.FileInfo(document.FilePath);
   var stamp=(file.FullName,file.LastWriteTimeUtc,file.Length);
   if(stamp!=observedProject) {
    observedProjectRevision=RuntimeSession.Revision(WorkspaceDocument.Open(file.FullName).Settings);
    observedProject=stamp;
   }
   return observedProjectRevision;
  }catch(Exception error)when(error is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or JsonException) {
   return null;
  }
 }
 void RenderHomeRuntime(RuntimeState snapshot) {
  homeOrbitState=snapshot.OrbitalState;
  string label=snapshot.Description;
  if(homeHeroState.Text!=label) {
   homeHeroState.Text=label;
   UIElementAutomationPeer.FromElement(homeHeroState)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
  }
  homeHeroState.ToolTip=homeOrbitState==OrbitalRuntimeState.Error?snapshot.Error:null;
  if(document!=null)homeIntro.Text=menus.Current==null?"Сначала добавьте меню в проект.":
   homeOrbitState switch {
    OrbitalRuntimeState.Error=>"Откройте диагностику, чтобы узнать причину ошибки.",
    OrbitalRuntimeState.Paused=>"Возобновить сочетания можно через значок Runtime в трее.",
    OrbitalRuntimeState.Stopped=>"Запустите Runtime для работы сочетаний или проверьте меню в тестовом режиме.",
    _ when snapshot.WithoutMenus=>"Сессия работает без радиальных меню.",
    OrbitalRuntimeState.Unknown when snapshot.HookActive==false=>"Проверьте доступность сочетаний в диагностике.",
    OrbitalRuntimeState.Unknown=>"Ожидаем данные от запущенного меню. Можно открыть редактор или проверить секторы.",
    _ when snapshot.OtherProject=>"Runtime использует другой проект. Замену нужно подтвердить.",
    _ when snapshot.Synced==false=>"В Runtime осталась прежняя версия. Для применения изменений перезапустите меню.",
    _ when dirty=>"В Runtime работает сохранённая версия. Правки пока видны только в редакторе.",
    _=>"Проверьте секторы в тестовом режиме или откройте меню его сочетанием."
   };
  if(homeHeroSaveState!=null) {
   homeHeroSaveState.Text=document==null?"Без проекта":dirty?"Есть правки":"Всё сохранено";
   homeHeroSaveState.SetResourceReference(TextBlock.ForegroundProperty,document==null?"OrbitMuted":dirty?"OrbitHomeStatusWarning":"OrbitHomeStatusOk");
  }
  homeRuntimeDetail.Text=homeOrbitState==OrbitalRuntimeState.Error?snapshot.Error:
   snapshot.Synced==false?"Загрузите сохранённые изменения повторным запуском меню.":"";
  homeRuntimeDetail.Visibility=string.IsNullOrWhiteSpace(homeRuntimeDetail.Text)?Visibility.Collapsed:Visibility.Visible;
  RefreshHomeOrbit();
  if(homeActiveProfile!=null)homeActiveProfile.Text=!snapshot.Running?"Нет активной сессии":string.IsNullOrEmpty(snapshot.Profile)?"Нет данных о профиле":"Профиль текущей сессии";
  if(homeProfileButton!=null)homeProfileButton.Content=(snapshot.Running?snapshot.Profile:menus.Current?.ProfileName)??"Профили";
  homeHeroDot.SetResourceReference(Shape.FillProperty,snapshot.ColorKey);
  homeRuntimeState.Text=label;
  homeRuntimeState.SetResourceReference(TextBlock.ForegroundProperty,snapshot.ColorKey);
  homeRuntimeState.ToolTip=homeOrbitState==OrbitalRuntimeState.Error?snapshot.Error:
   string.IsNullOrWhiteSpace(snapshot.Profile)?null:"Активный профиль · "+snapshot.Profile;
  homeProjectState.Text=document==null?"Проект не открыт":dirty?"Есть изменения":"Сохранено";
  homeProjectState.SetResourceReference(TextBlock.ForegroundProperty,document==null?"OrbitMuted":dirty?"OrbitHomeStatusWarning":"OrbitHomeStatusOk");
  bool sameProject=runtime.IsRunningFor(document);
  homeRuntimeRevision.Visibility=Visibility.Visible;
  bool known=snapshot.Synced.HasValue&&string.IsNullOrEmpty(snapshot.Error)&&snapshot.HookActive==true;
  bool applied=known&&snapshot.Synced==true;
  homeRuntimeRevision.Text=!sameProject?(snapshot.Running?"Открыт другой проект Runtime":"Будет загружена при запуске"):runtime.WithoutMenus?"Runtime запущен без радиального меню":!known?"Загруженная версия меню неизвестна":applied?"Сохранённое меню загружено в Runtime":
   "Сохранённые изменения ждут перезапуска Runtime";
  homeRuntimeRevision.SetResourceReference(TextBlock.ForegroundProperty,!known?"OrbitMuted":applied?"OrbitHomeStatusOk":"OrbitHomeStatusWarning");
  homeStartCommand.Visibility=snapshot.Running||document==null?Visibility.Collapsed:Visibility.Visible;
  homeStartCommand.IsEnabled=!snapshot.Running&&document!=null;
 }
 void RefreshHomeOrbit() {
  if(homeOrbit==null)return;
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  var catalog=BuildHomeTileCatalog();
  var specs=prefs.HomeTiles.Where(catalog.ContainsKey).Select(id=>{
   var t=catalog[id];
   return new HomeOrbitSpec(t.Id,t.Title,t.Accent,t.Enabled);
  }).ToArray();
  string[] flyOffs=pendingFlyOffIds.Count>0?pendingFlyOffIds.ToArray():null;
  pendingFlyOffIds.Clear();
  homeOrbit.UpdateOrbits(StudioTheme.Palette,homeOrbitState,prefs.AnimateRuntime,specs,flyOffs);
 }
 void ToggleRuntimeFromStudio() {
  if(!runtime.IsRunning){Run();return;}
  runtime.Stop();
  status.Text="Runtime остановлен.";
  RefreshRuntimePresentation();
 }
 readonly record struct RuntimeState(bool Running,bool? Paused,string Profile,bool ChainActive=false,string Error=null,
  bool? HookActive=null,bool? Synced=null,bool OtherProject=false,bool WithoutMenus=false) {
  public OrbitalRuntimeState OrbitalState=>!Running?OrbitalRuntimeState.Stopped:
   !string.IsNullOrWhiteSpace(Error)?OrbitalRuntimeState.Error:
   Paused==true?OrbitalRuntimeState.Paused:
   WithoutMenus||Paused==null||HookActive!=true?OrbitalRuntimeState.Unknown:
   ChainActive?OrbitalRuntimeState.Chain:OrbitalRuntimeState.Active;
  public string Description=>OrbitalState switch {
   OrbitalRuntimeState.Stopped=>"Runtime остановлен",
   OrbitalRuntimeState.Error=>"Ошибка Runtime",
   OrbitalRuntimeState.Paused=>"Сочетания на паузе",
   OrbitalRuntimeState.Unknown when WithoutMenus=>"Runtime без меню",
   OrbitalRuntimeState.Unknown when HookActive==false=>"Сочетания отключены",
   OrbitalRuntimeState.Unknown=>"Ожидание диагностики",
   OrbitalRuntimeState.Chain=>"Выполняется цепочка",
   _ when OtherProject=>"Запущен другой проект",
   _ when Synced==false=>"Меню требует обновления",
   _=>"Runtime активен"
  };
  public string ColorKey=>OrbitalState switch {
   OrbitalRuntimeState.Error=>"OrbitError",
   OrbitalRuntimeState.Paused=>"OrbitRuntimePaused",
   OrbitalRuntimeState.Unknown=>"OrbitHomeStatusWarning",
   OrbitalRuntimeState.Stopped=>"OrbitMuted",
   _ when Synced==false||OtherProject=>"OrbitHomeStatusWarning",
   _=>"OrbitRuntimeActive"
  };
 }
}
