using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Studio;

/// <summary>
/// Faithful Kando 3.0-style interface mode editing the shared Orbinexis WorkspaceDocument (studio.json):
/// Top Headerbar, left Collections/Menus sidebar, center interactive radial editor with bottom
/// "Добавить элементы меню" dock & angle lock, and right Properties/Behavior/Conditions inspector.
/// </summary>
internal sealed class KandoShellView : DockPanel {
 readonly StudioWindow host;
 readonly ColumnDefinition leftCol=new(){Width=new GridLength(260)};
 readonly ColumnDefinition rightCol=new(){Width=new GridLength(316)};
 readonly TextBox searchBox=new(){Padding=new Thickness(10,6,10,6)};
 readonly StackPanel collectionsPanel=new();
 readonly StackPanel menusPanel=new();
 readonly Canvas radialCanvas=new(){ClipToBounds=true};
 readonly TextBlock breadcrumbText=new(){FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Button backLevelBtn=new(){Content="← Назад",Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,8,0),Visibility=Visibility.Collapsed};
 readonly StackPanel inspectorBody=new(){Margin=new Thickness(14)};
 readonly Button runtimeBtn=new(){Padding=new Thickness(12,6,12,6),FontWeight=FontWeights.SemiBold};
 readonly Button trashBtn=new(){Content="🗑 Удалить сектор",Padding=new Thickness(12,6,12,6),Margin=new Thickness(8,0,0,0)};
 bool leftOpen=true,rightOpen=true;
 int activeCollection=-1; // -1 = all profiles
 int selectedProfileIndex,selectedKeyIndex,selectedMenuIndex,selectedSectorIndex=-1;
 readonly Stack<int> submenuParents=new();
 string draggingItemType;

 JsonObject Settings=>host.ActiveDocument?.Settings;
 JsonArray Profiles=>Settings!=null?SettingsDocument.Array(Settings,"appProfiles"):new JsonArray();

 internal KandoShellView(StudioWindow owner) {
  host=owner;
  AutomationProperties.SetName(this,"Интерфейс Kando Style");
  SetResourceReference(BackgroundProperty,"OrbitBackground");

  // --- Top Kando Headerbar ---
  var header=new DockPanel{Height=54,Margin=new Thickness(12,0,12,0)};
  var headerBar=new Border{Child=header,BorderThickness=new Thickness(0,0,0,1)};
  headerBar.SetResourceReference(Border.BackgroundProperty,"OrbitNavigation");
  headerBar.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(headerBar,Dock.Top);
  Children.Add(headerBar);

  var leftTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var toggleLeft=IconBtn("☰","Скрыть/показать меню слева",()=>{leftOpen=!leftOpen;leftCol.Width=leftOpen?new GridLength(260):new GridLength(0);});
  var undoBtn=IconBtn("↶","Отменить (Ctrl+Z)",()=>{host.InvokeUndoRedo(false);RefreshAll();});
  var redoBtn=IconBtn("↷","Повторить (Ctrl+Y)",()=>{host.InvokeUndoRedo(true);RefreshAll();});
  var saveBtn=new Button{Content="Сохранить",Padding=new Thickness(12,5,12,5),Margin=new Thickness(6,0,0,0)};
  saveBtn.Click+=(_,_)=>host.InvokeSave();
  leftTools.Children.Add(toggleLeft);leftTools.Children.Add(undoBtn);leftTools.Children.Add(redoBtn);leftTools.Children.Add(saveBtn);
  DockPanel.SetDock(leftTools,Dock.Left);header.Children.Add(leftTools);

  var rightTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var ifaceBox=BuildInterfaceSwitcher(owner,"kando");
  ifaceBox.Margin=new Thickness(0,0,8,0);
  rightTools.Children.Add(ifaceBox);
  var themesBtn=IconBtn("🎨 Темы","Темы и оформление меню",()=>host.InvokeOpenAppearance());
  var tutorialBtn=IconBtn("🎓","Визуальный туториал (3D-карточки)",()=>host.InvokeOpenTutorial());
  var translatorBtn=IconBtn("🌐 Переводчик","Переводчик",()=>host.InvokeOpenTranslatorFromAlt());
  var settingsBtn=IconBtn("⚙ Настройки","Общие настройки Studio",()=>host.InvokeOpenSettingsFromAlt());
  runtimeBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  runtimeBtn.Margin=new Thickness(6,0,6,0);
  runtimeBtn.Click+=(_,_)=>{host.InvokeToggleRuntime();RefreshRuntimeButton();};
  var toggleRight=IconBtn("☰","Скрыть/показать свойства справа",()=>{rightOpen=!rightOpen;rightCol.Width=rightOpen?new GridLength(316):new GridLength(0);});
  rightTools.Children.Add(themesBtn);rightTools.Children.Add(tutorialBtn);rightTools.Children.Add(translatorBtn);
  rightTools.Children.Add(settingsBtn);rightTools.Children.Add(runtimeBtn);rightTools.Children.Add(toggleRight);
  DockPanel.SetDock(rightTools,Dock.Right);header.Children.Add(rightTools);

  var brandTitle=new TextBlock{Text="Orbinexis · Kando Style",FontSize=14.5,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  brandTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  header.Children.Add(brandTitle);

  // --- Main 3-Column Body ---
  var body=new Grid();
  body.ColumnDefinitions.Add(leftCol);
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  body.ColumnDefinitions.Add(rightCol);
  Children.Add(body);

  // Left Sidebar: Collections + Menus + Search + Create/Import
  var leftDock=new DockPanel{Margin=new Thickness(10)};
  var leftFrame=new Border{Child=leftDock,BorderThickness=new Thickness(0,0,1,0)};
  leftFrame.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  leftFrame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(leftFrame,0);body.Children.Add(leftFrame);

  var leftBottom=new StackPanel{Margin=new Thickness(0,8,0,0)};
  var createMenuBtn=new Button{Content="+ Создать меню",Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,6)};
  createMenuBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(createMenuBtn,"Создать меню в Kando Style");
  createMenuBtn.Click+=(_,_)=>CreateNewMenu();
  var importKandoBtn=new Button{Content="⬇ Импорт Kando menus.json",Padding=new Thickness(10,6,10,6),FontSize=12};
  importKandoBtn.Click+=(_,_)=>ImportFromKando();
  leftBottom.Children.Add(createMenuBtn);leftBottom.Children.Add(importKandoBtn);
  DockPanel.SetDock(leftBottom,Dock.Bottom);leftDock.Children.Add(leftBottom);

  var searchWrap=new StackPanel{Margin=new Thickness(0,0,0,10)};
  AutomationProperties.SetName(searchBox,"Поиск меню Kando");
  searchBox.ToolTip="Поиск меню по названию или клавише";
  searchBox.TextChanged+=(_,_)=>RefreshMenuList();
  var searchLabel=new TextBlock{Text="ПОИСК МЕНЮ",FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,4)};
  searchLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  searchWrap.Children.Add(searchLabel);searchWrap.Children.Add(searchBox);
  DockPanel.SetDock(searchWrap,Dock.Top);leftDock.Children.Add(searchWrap);

  var leftScrollBody=new StackPanel();
  var colHead=new TextBlock{Text="КОЛЛЕКЦИИ (ПРОФИЛИ)",FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,2,0,6)};
  colHead.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  leftScrollBody.Children.Add(colHead);
  leftScrollBody.Children.Add(collectionsPanel);
  var menuHead=new TextBlock{Text="МЕНЮ",FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,12,0,6)};
  menuHead.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  leftScrollBody.Children.Add(menuHead);
  leftScrollBody.Children.Add(menusPanel);
  leftDock.Children.Add(new ScrollViewer{Content=leftScrollBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

  // Center Area: Breadcrumb + Interactive Radial Canvas + Floating Bottom Add-Items Dock
  var centerDock=new DockPanel();
  Grid.SetColumn(centerDock,1);body.Children.Add(centerDock);

  var topCrumb=new DockPanel{Margin=new Thickness(16,12,16,4)};
  var testBtn=new Button{Content="▶ Тест меню",Padding=new Thickness(10,4,10,4)};
  testBtn.Click+=(_,_)=>{
   var (k,m)=CurrentKeyMenu();
   if(k!=null&&m!=null)host.InvokeOpenMenuTest(k,m);
  };
  DockPanel.SetDock(testBtn,Dock.Right);topCrumb.Children.Add(testBtn);
  backLevelBtn.Click+=(_,_)=>{
   if(submenuParents.Count>0){selectedMenuIndex=submenuParents.Pop();selectedSectorIndex=-1;RefreshCanvas();RefreshInspector();}
  };
  DockPanel.SetDock(backLevelBtn,Dock.Left);topCrumb.Children.Add(backLevelBtn);
  breadcrumbText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  topCrumb.Children.Add(breadcrumbText);
  DockPanel.SetDock(topCrumb,Dock.Top);centerDock.Children.Add(topCrumb);

  // Bottom floating "Добавить элементы меню" Dock + Trash Drop Zone (K5)
  var dockWrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var dockLabel=new TextBlock{Text="Добавить элементы меню:",FontSize=11.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,8,0)};
  dockLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  dockWrap.Children.Add(dockLabel);
  foreach(var (type,caption) in new[]{
   ("submenu","📁 Подменю"),("launchApplication","⚙ Команда"),("openURL","🌐 Сайт"),
   ("openFile","📄 Файл"),("sendKey","⌨ Клавиши"),("textSnippet","📝 Текст"),("chain","🔗 Цепочка")}) {
   string t=type;
   var chip=new Button{Content=caption,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,2,6,2),FontSize=12,Cursor=Cursors.Hand};
   chip.Click+=(_,_)=>AddSectorOfType(t);
   chip.PreviewMouseMove+=(_,e)=>{
    if(e.LeftButton==MouseButtonState.Pressed){
     draggingItemType=t;
     try{DragDrop.DoDragDrop(chip,t,DragDropEffects.Copy);}finally{draggingItemType=null;}
    }
   };
   dockWrap.Children.Add(chip);
  }
  trashBtn.SetResourceReference(Control.ForegroundProperty,"OrbitError");
  trashBtn.AllowDrop=true;
  trashBtn.Drop+=(_,_)=>{DeleteSelectedSector();};
  trashBtn.Click+=(_,_)=>DeleteSelectedSector();
  dockWrap.Children.Add(trashBtn);

  var floatingDock=new Border {
   Child=dockWrap,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),
   Padding=new Thickness(12,8,12,8),Margin=new Thickness(16,4,16,14),HorizontalAlignment=HorizontalAlignment.Center
  };
  floatingDock.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  floatingDock.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(floatingDock,Dock.Bottom);centerDock.Children.Add(floatingDock);

  radialCanvas.Background=StudioTheme.DotGrid();
  radialCanvas.AllowDrop=true;
  radialCanvas.Drop+=(_,_)=>{if(!string.IsNullOrEmpty(draggingItemType))AddSectorOfType(draggingItemType);};
  radialCanvas.SizeChanged+=(_,_)=>RefreshCanvas();
  centerDock.Children.Add(radialCanvas);

  // Right Sidebar: Properties / Behavior / Conditions
  var rightScroll=new ScrollViewer{Content=inspectorBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var rightFrame=new Border{Child=rightScroll,BorderThickness=new Thickness(1,0,0,0)};
  rightFrame.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  rightFrame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(rightFrame,2);body.Children.Add(rightFrame);

  RefreshAll();
 }

 internal void RefreshAll() {
  RefreshRuntimeButton();
  RefreshCollections();
  RefreshMenuList();
  RefreshCanvas();
  RefreshInspector();
 }

 void RefreshRuntimeButton() {
  bool running=host.IsRuntimeRunning;
  runtimeBtn.Content=running?"⏹ Стоп Runtime":"▶ Запустить";
 }

 (JsonObject Key,JsonObject Menu) CurrentKeyMenu() {
  if(Profiles.Count==0)return (null,null);
  selectedProfileIndex=Math.Clamp(selectedProfileIndex,0,Profiles.Count-1);
  var keys=SettingsDocument.Array(Profiles[selectedProfileIndex],"pieKeys");
  if(keys.Count==0)return (null,null);
  selectedKeyIndex=Math.Clamp(selectedKeyIndex,0,keys.Count-1);
  var key=keys[selectedKeyIndex].AsObject();
  var menus=SettingsDocument.Array(key,"pieMenus");
  if(menus.Count==0)return (key,null);
  selectedMenuIndex=Math.Clamp(selectedMenuIndex,0,menus.Count-1);
  return (key,menus[selectedMenuIndex].AsObject());
 }

 void RefreshCollections() {
  collectionsPanel.Children.Clear();
  void AddCol(int idx,string title,int count) {
   var row=new DockPanel();
   var cnt=new TextBlock{Text=count.ToString(),FontSize=11.5,VerticalAlignment=VerticalAlignment.Center};
   cnt.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   DockPanel.SetDock(cnt,Dock.Right);row.Children.Add(cnt);
   row.Children.Add(new TextBlock{Text=title,FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis});
   var b=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,4)};
   bool active=activeCollection==idx;
   b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitCanvas");
   b.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   b.Click+=(_,_)=>{activeCollection=idx;RefreshCollections();RefreshMenuList();};
   collectionsPanel.Children.Add(b);
  }
  int total=Profiles.Sum(p=>SettingsDocument.Array(p,"pieKeys").Count);
  AddCol(-1,"★ Все меню",total);
  for(int i=0;i<Profiles.Count;i++) {
   AddCol(i,Profiles[i]["name"]?.ToString()??$"Профиль {i+1}",SettingsDocument.Array(Profiles[i],"pieKeys").Count);
  }
 }

 void RefreshMenuList() {
  menusPanel.Children.Clear();
  string query=(searchBox.Text??"").Trim();
  for(int pi=0;pi<Profiles.Count;pi++) {
   if(activeCollection>=0&&activeCollection!=pi)continue;
   var keys=SettingsDocument.Array(Profiles[pi],"pieKeys");
   for(int ki=0;ki<keys.Count;ki++) {
    var key=keys[ki].AsObject();
    string title=key["name"]?.ToString()??$"Меню {ki+1}";
    string hk=HotkeyText.Display(key["hotkey"]?.ToString()??"");
    if(query.Length>0&&!title.Contains(query,StringComparison.OrdinalIgnoreCase)&&!hk.Contains(query,StringComparison.OrdinalIgnoreCase))continue;
    int capP=pi,capK=ki;
    bool active=pi==selectedProfileIndex&&ki==selectedKeyIndex;
    var stack=new StackPanel();
    stack.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
    var sub=new TextBlock{Text=$"{hk} · {Profiles[pi]["name"]}",FontSize=11.5,TextTrimming=TextTrimming.CharacterEllipsis};
    sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    stack.Children.Add(sub);
    var b=new Button{Content=stack,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,5)};
    b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitCanvas");
    b.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    b.Click+=(_,_)=>{
     selectedProfileIndex=capP;selectedKeyIndex=capK;selectedMenuIndex=0;selectedSectorIndex=-1;submenuParents.Clear();
     RefreshMenuList();RefreshCanvas();RefreshInspector();
    };
    menusPanel.Children.Add(b);
   }
  }
 }

 void RefreshCanvas() {
  radialCanvas.Children.Clear();
  var (key,menu)=CurrentKeyMenu();
  if(key==null||menu==null) {
   breadcrumbText.Text="Нет открытого меню";
   backLevelBtn.Visibility=Visibility.Collapsed;
   return;
  }
  backLevelBtn.Visibility=submenuParents.Count>0?Visibility.Visible:Visibility.Collapsed;
  string menuTitle=selectedMenuIndex==0?(key["name"]?.ToString()??"Меню"):$"Подменю #{selectedMenuIndex}";
  breadcrumbText.Text=$"{Profiles[selectedProfileIndex]["name"]}  ›  {menuTitle}  ({HotkeyText.Display(key["hotkey"]?.ToString())})";
  trashBtn.IsEnabled=selectedSectorIndex>0;

  double w=radialCanvas.ActualWidth,h=radialCanvas.ActualHeight;
  if(w<80||h<80)return;
  double cx=w/2,cy=h/2;
  var colors=MenuAppearance.Resolve(Settings,menu,profile:Profiles[selectedProfileIndex].AsObject());
  var accent=StudioTheme.Brush(colors.Accent);
  var funcs=SettingsDocument.Array(menu,"functions");
  int count=Math.Max(0,funcs.Count-1);
  double dist=Math.Min(Math.Min(w,h)*0.34,175);

  var outerRing=new Ellipse{Width=dist*2,Height=dist*2,Stroke=accent,StrokeThickness=1.2,Opacity=0.25,StrokeDashArray=new DoubleCollection{5,5},IsHitTestVisible=false};
  Canvas.SetLeft(outerRing,cx-dist);Canvas.SetTop(outerRing,cy-dist);radialCanvas.Children.Add(outerRing);

  // Center Hub Button (selects Menu Properties)
  var hubBtn=new Button {
   Content=submenuParents.Count>0?"←":"◎",Width=62,Height=62,FontSize=20,FontWeight=FontWeights.Bold,
   ToolTip=submenuParents.Count>0?"Вернуться в родительское меню":"Свойства меню"
  };
  hubBtn.SetResourceReference(Control.BackgroundProperty,selectedSectorIndex<0?"OrbitSelection":"OrbitSurface");
  hubBtn.SetResourceReference(Control.BorderBrushProperty,"OrbitAccent");
  hubBtn.BorderThickness=new Thickness(selectedSectorIndex<0?2.2:1.4);
  hubBtn.Click+=(_,_)=>{selectedSectorIndex=-1;RefreshCanvas();RefreshInspector();};
  Canvas.SetLeft(hubBtn,cx-31);Canvas.SetTop(hubBtn,cy-31);radialCanvas.Children.Add(hubBtn);

  for(int i=1;i<=count;i++) {
   var sector=funcs[i].AsObject();
   bool active=i==selectedSectorIndex;
   bool locked=sector["fixedAngle"] is JsonValue;
   double angleDeg=sector["fixedAngle"] is JsonValue av&&av.TryGetValue<double>(out double fa)?fa:(i-1)*(360.0/count)+Phase6Features.Number(menu["pieAngle"]);
   double rad=(angleDeg-90)*Math.PI/180.0;
   double sx=cx+dist*Math.Cos(rad),sy=cy+dist*Math.Sin(rad);
   if(active) {
    var line=new Line{X1=cx,Y1=cy,X2=sx,Y2=sy,Stroke=accent,StrokeThickness=2.4,IsHitTestVisible=false};
    radialCanvas.Children.Add(line);
   }
   string lbl=sector["label"]?.ToString()??$"Сектор {i}";
   bool isSub=sector["function"]?.ToString()=="submenu";
   string badge=(locked?"🔒 ":"")+(isSub?"📁 ":"")+lbl;
   var nodeBtn=new Button {
    Content=badge,MinWidth=112,MaxWidth=170,Height=38,Padding=new Thickness(12,4,12,4),
    FontWeight=active?FontWeights.SemiBold:FontWeights.Normal
   };
   nodeBtn.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
   nodeBtn.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   nodeBtn.BorderThickness=new Thickness(active?2:1);
   int sectorIdx=i;
   nodeBtn.Click+=(_,_)=>{selectedSectorIndex=sectorIdx;RefreshCanvas();RefreshInspector();};
   nodeBtn.MouseDoubleClick+=(_,_)=>{
    if(isSub&&sector["params"]?["pieMenuNumber"]?.GetValue<int>() is int subIdx&&subIdx>=0&&subIdx<SettingsDocument.Array(key,"pieMenus").Count) {
     submenuParents.Push(selectedMenuIndex);
     selectedMenuIndex=subIdx;selectedSectorIndex=-1;
     RefreshCanvas();RefreshInspector();
    }
   };
   Canvas.SetLeft(nodeBtn,sx-64);Canvas.SetTop(nodeBtn,sy-19);radialCanvas.Children.Add(nodeBtn);
  }
 }

 void RefreshInspector() {
  inspectorBody.Children.Clear();
  var (key,menu)=CurrentKeyMenu();
  if(key==null||menu==null)return;
  var funcs=SettingsDocument.Array(menu,"functions");

  if(selectedSectorIndex>0&&selectedSectorIndex<funcs.Count) {
   var sector=funcs[selectedSectorIndex].AsObject();
   var backProps=new Button{Content="‹ Свойства меню",Padding=new Thickness(8,4,8,4),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,10)};
   backProps.SetResourceReference(StyleProperty,"OrbitGhostButton");
   backProps.Click+=(_,_)=>{selectedSectorIndex=-1;RefreshCanvas();RefreshInspector();};
   inspectorBody.Children.Add(backProps);
   inspectorBody.Children.Add(SectionHeading($"Сектор #{selectedSectorIndex}"));

   var nameBox=new TextBox{Text=sector["label"]?.ToString()??""};
   nameBox.TextChanged+=(_,_)=>{sector["label"]=nameBox.Text;host.InvokeMarkDirty();RefreshCanvas();};
   AddField("Название",nameBox);

   string curFunc=sector["function"]?.ToString()??"none";
   var funcBox=new ComboBox {
    ItemsSource=new[]{
     new KeyValuePair<string,string>("none","Без действия"),
     new KeyValuePair<string,string>("submenu","Подменю"),
     new KeyValuePair<string,string>("launchApplication","Команда / приложение"),
     new KeyValuePair<string,string>("openURL","Открыть сайт / URI"),
     new KeyValuePair<string,string>("openFile","Открыть файл"),
     new KeyValuePair<string,string>("openFolder","Открыть папку"),
     new KeyValuePair<string,string>("sendKey","Нажать клавиши"),
     new KeyValuePair<string,string>("textSnippet","Вставить текст / шаблон"),
     new KeyValuePair<string,string>("chain","Цепочка действий")
    },DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=curFunc
   };
   funcBox.SelectionChanged+=(_,_)=>{
    if(funcBox.SelectedValue is string fn&&fn!=sector["function"]?.ToString()) {
     sector["function"]=fn;
     sector["params"]=ActionParameters.Defaults(fn);
     host.InvokeMarkDirty();RefreshCanvas();RefreshInspector();
    }
   };
   AddField("Тип элемента",funcBox);

   string paramKey=curFunc switch{"openURL"=>"url","sendKey"=>"keys","textSnippet"=>"template","chain"=>"chainId",_=>"filePath"};
   if(curFunc is not ("none" or "submenu")) {
    var paramObj=sector["params"] as JsonObject??new JsonObject();
    sector["params"]=paramObj;
    var valBox=new TextBox{Text=paramObj[paramKey]?.ToString()??"",TextWrapping=TextWrapping.Wrap,AcceptsReturn=curFunc=="textSnippet",MinHeight=curFunc=="textSnippet"?64:32};
    valBox.TextChanged+=(_,_)=>{paramObj[paramKey]=valBox.Text;host.InvokeMarkDirty();};
    AddField("Параметр / команда",valBox);

    var varRow=new WrapPanel{Margin=new Thickness(0,6,0,0)};
    foreach(string token in new[]{"{{app_name}}","{{window_name}}","{{pointer_x}}","{{pointer_y}}"}) {
     string tok=token;
     var vb=new Button{Content=tok,FontSize=11,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,0,4,4)};
     vb.Click+=(_,_)=>{valBox.Text+=tok;};
     varRow.Children.Add(vb);
    }
    inspectorBody.Children.Add(varRow);
   } else if(curFunc=="submenu") {
    var openSub=new Button{Content="Открыть подменю для редактирования →",Margin=new Thickness(0,8,0,0),Padding=new Thickness(10,6,10,6)};
    openSub.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
    openSub.Click+=(_,_)=>{
     if(sector["params"]?["pieMenuNumber"]?.GetValue<int>() is int subIdx&&subIdx>=0&&subIdx<SettingsDocument.Array(key,"pieMenus").Count) {
      submenuParents.Push(selectedMenuIndex);selectedMenuIndex=subIdx;selectedSectorIndex=-1;RefreshCanvas();RefreshInspector();
     }
    };
    inspectorBody.Children.Add(openSub);
   }

   // K5: Sector angle lock
   bool hasLock=sector["fixedAngle"] is JsonValue;
   var lockCheck=new CheckBox{Content="🔒 Зафиксировать угол сектора",IsChecked=hasLock,Margin=new Thickness(0,12,0,4)};
   StudioTheme.UseSwitch(lockCheck);
   var angleSlider=new Slider{Minimum=0,Maximum=359,Value=hasLock?sector["fixedAngle"].GetValue<double>():(selectedSectorIndex-1)*(360.0/Math.Max(1,funcs.Count-1)),IsEnabled=hasLock};
   lockCheck.Checked+=(_,_)=>{sector["fixedAngle"]=Math.Round(angleSlider.Value);angleSlider.IsEnabled=true;host.InvokeMarkDirty();RefreshCanvas();};
   lockCheck.Unchecked+=(_,_)=>{sector.Remove("fixedAngle");angleSlider.IsEnabled=false;host.InvokeMarkDirty();RefreshCanvas();};
   angleSlider.ValueChanged+=(_,_)=>{if(lockCheck.IsChecked==true){sector["fixedAngle"]=Math.Round(angleSlider.Value);host.InvokeMarkDirty();RefreshCanvas();}};
   inspectorBody.Children.Add(lockCheck);
   inspectorBody.Children.Add(angleSlider);
   return;
  }

  // Menu Properties + Behavior + Conditions
  inspectorBody.Children.Add(SectionHeading("Свойства меню"));
  var mName=new TextBox{Text=key["name"]?.ToString()??""};
  mName.TextChanged+=(_,_)=>{key["name"]=mName.Text;host.InvokeMarkDirty();RefreshMenuList();RefreshCanvas();};
  AddField("Название меню",mName);

  var hkRec=new StudioHotkeyRecorder(key["hotkey"]?.ToString()??"^space",showExamples:false){Margin=new Thickness(0,6,0,8)};
  hkRec.HotkeyChanged+=hk=>{key["hotkey"]=hk;host.InvokeMarkDirty();RefreshMenuList();RefreshCanvas();};
  AddField("Сочетание клавиш",hkRec);

  inspectorBody.Children.Add(SectionHeading("Поведение меню"));
  string curT=ProfileRules.ReadTriggerMode(key["activationMode"]);
  string curS=ProfileRules.ReadSelectionMode(key["activationMode"]);
  var tBox=new ComboBox {
   ItemsSource=new[]{new KeyValuePair<string,string>("oneshot","Одноразовое нажатие"),new KeyValuePair<string,string>("toggle","Переключение (вкл/выкл)"),new KeyValuePair<string,string>("hold","Зажатие (отжал — скрыть)")},
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=curT
  };
  var sBox=new ComboBox {
   ItemsSource=new[]{new KeyValuePair<string,string>("click","По клику"),new KeyValuePair<string,string>("hover","По наведению"),new KeyValuePair<string,string>("hoverFurther","При наведении дальше")},
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=curS
  };
  void SaveModes(){ProfileRules.WriteActivationModes(key,tBox.SelectedValue as string??"oneshot",sBox.SelectedValue as string??"click");host.InvokeMarkDirty();}
  tBox.SelectionChanged+=(_,_)=>SaveModes();
  sBox.SelectionChanged+=(_,_)=>SaveModes();
  AddField("Режим клавиши",tBox);
  AddField("Выбор опций",sBox);

  var centerCheck=new CheckBox{Content="Открывать по центру экрана",IsChecked=key["activationMode"]?["openMenuInCenter"]?.GetValue<bool>()==true,Margin=new Thickness(0,10,0,6)};
  StudioTheme.UseSwitch(centerCheck);
  centerCheck.Checked+=(_,_)=>{(key["activationMode"] as JsonObject)["openMenuInCenter"]=true;host.InvokeMarkDirty();};
  centerCheck.Unchecked+=(_,_)=>{(key["activationMode"] as JsonObject)["openMenuInCenter"]=false;host.InvokeMarkDirty();};
  inspectorBody.Children.Add(centerCheck);

  inspectorBody.Children.Add(SectionHeading("Условия открытия (профиль)"));
  var condBtn=new Button{Content="Настроить условия профиля…",Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,4,0,0)};
  condBtn.Click+=(_,_)=>{host.InvokeOpenProfilesModal();RefreshAll();};
  inspectorBody.Children.Add(condBtn);
 }

 void AddSectorOfType(string func) {
  var (key,menu)=CurrentKeyMenu();
  if(key==null||menu==null)return;
  var funcs=SettingsDocument.Array(menu,"functions");
  if(funcs.Count>=13)return;
  JsonObject p;
  if(func=="submenu") {
   var menus=SettingsDocument.Array(key,"pieMenus");
   int nextIdx=menus.Count;
   menus.Add(new JsonObject {
    ["backgroundColor"]=new JsonArray(32,36,42,245),["selectionColor"]=new JsonArray(119,121,238,255),["fontColor"]=new JsonArray(237,240,244,255),
    ["radius"]=34,["thickness"]=8,["labelRadius"]=72,["pieAngle"]=0,
    ["functions"]=new JsonArray {
     new JsonObject{["label"]="Назад",["function"]="submenu",["params"]=new JsonObject{["pieMenuNumber"]=selectedMenuIndex,["isBack"]=true},["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}},
     new JsonObject{["label"]="Новое действие",["function"]="none",["params"]=new JsonObject(),["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}}
    }
   });
   p=new JsonObject{["pieMenuNumber"]=nextIdx,["isBack"]=false};
  } else {
   p=ActionParameters.Defaults(func);
  }
  string label=func switch{"submenu"=>"Подменю","launchApplication"=>"Команда","openURL"=>"Сайт","openFile"=>"Файл","sendKey"=>"Клавиши","textSnippet"=>"Текст","chain"=>"Цепочка",_=>"Сектор"};
  funcs.Add(new JsonObject {
   ["label"]=label,["function"]=func,["params"]=p,["hotkey"]="",["enable"]=true,["enabled"]=true,["visible"]=true,
   ["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}
  });
  selectedSectorIndex=funcs.Count-1;
  host.InvokeMarkDirty();
  RefreshCanvas();
  RefreshInspector();
 }

 void DeleteSelectedSector() {
  var (_,menu)=CurrentKeyMenu();
  if(menu==null||selectedSectorIndex<=0)return;
  var funcs=SettingsDocument.Array(menu,"functions");
  if(selectedSectorIndex>=funcs.Count||funcs.Count<=2)return;
  funcs.RemoveAt(selectedSectorIndex);
  selectedSectorIndex=-1;
  host.InvokeMarkDirty();
  RefreshCanvas();
  RefreshInspector();
 }

 void CreateNewMenu() {
  if(Profiles.Count==0)return;
  int targetProf=activeCollection>=0&&activeCollection<Profiles.Count?activeCollection:selectedProfileIndex;
  var keys=SettingsDocument.Array(Profiles[targetProf],"pieKeys");
  var used=keys.Select(k=>ProfileRules.NormalizeHotkey(k["hotkey"]?.ToString()??"")).ToHashSet(StringComparer.OrdinalIgnoreCase);
  string freeHk=new[]{"!q","!w","!e","!z","^!f1","^!f2","^!f3","f8","f9"}.FirstOrDefault(h=>!used.Contains(h))??"^!f10";
  var newKey=MenuEditing.CreateKey($"Новое меню {keys.Count+1}",freeHk);
  keys.Add(newKey);
  selectedProfileIndex=targetProf;selectedKeyIndex=keys.Count-1;selectedMenuIndex=0;selectedSectorIndex=-1;submenuParents.Clear();
  host.InvokeMarkDirty();
  RefreshAll();
 }

 void ImportFromKando() {
  string path=KandoImporter.HasDefaultKandoMenus()?KandoImporter.DefaultKandoMenusPath:null;
  if(path==null) {
   var dlg=new OpenFileDialog{Title="Выберите Kando menus.json",Filter="Kando menus.json|*.json"};
   if(dlg.ShowDialog(host)!=true)return;
   path=dlg.FileName;
  }
  if(Settings==null)return;
  var summary=KandoImporter.ImportIntoSettings(Settings,path);
  host.InvokeMarkDirty();
  RefreshAll();
  host.SetStatusMessage($"Импортировано из Kando: меню — {summary.MenusImported}, элементов — {summary.ItemsImported}.");
 }

 void AddField(string caption,UIElement control) {
  var lbl=new TextBlock{Text=caption,FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,4)};
  lbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  inspectorBody.Children.Add(lbl);
  inspectorBody.Children.Add(control);
 }

 static TextBlock SectionHeading(string text)=>new(){Text=text,FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,4)};

 static Button IconBtn(string content,string tip,Action click) {
  var b=new Button{Content=content,ToolTip=tip,Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,5,0)};
  b.Click+=(_,_)=>click();
  return b;
 }

 internal static ComboBox BuildInterfaceSwitcher(StudioWindow owner,string current) {
  var box=new ComboBox {
   ItemsSource=new[]{
    new KeyValuePair<string,string>("orbinexis","Интерфейс: Orbinexis"),
    new KeyValuePair<string,string>("kando","Интерфейс: Kando Style"),
    new KeyValuePair<string,string>("autohotpie","Интерфейс: AutoHotPie Classic")
   },
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=current,MinWidth=180
  };
  AutomationProperties.SetName(box,"Переключатель режима интерфейса");
  box.SelectionChanged+=(_,_)=>{
   if(box.SelectedValue is string mode&&mode!=current)owner.ApplyInterfaceMode(mode);
  };
  return box;
 }
}
