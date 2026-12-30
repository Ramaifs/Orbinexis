using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

/// <summary>
/// Kando-inspired studio workspace editing the shared Orbinexis WorkspaceDocument (studio.json):
/// embeds the authentic Orbinexis Runtime preview (MenuTestPreview / MenuVisuals), live Runtime controls,
/// and strictly isolated in-shell Modules (Translator) and Settings tabs that never fall back to Orbinexis.
/// </summary>
internal sealed class KandoShellView : DockPanel, IAltShellView {
 enum ActiveSection { Editor, Translator, Settings, Gestures }

 internal sealed record ChoiceOption(string Key,string Label) {
  public override string ToString()=>Label;
 }

 readonly StudioWindow host;
 readonly ColumnDefinition leftCol=new(){Width=new GridLength(264)};
 readonly ColumnDefinition rightCol=new(){Width=new GridLength(320)};
 readonly Grid editorBody=new();
 readonly ContentControl moduleViewHost=new(){Visibility=Visibility.Collapsed,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
 readonly TextBox searchBox=new(){Padding=new Thickness(10,7,10,7)};
 readonly StackPanel collectionsPanel=new();
 readonly StackPanel menusPanel=new();
 readonly MenuTestPreview runtimePreview=new();
 readonly TextBlock breadcrumbText=new(){FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
 readonly TextBlock previewFeedback=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
 readonly Button backLevelBtn=new(){Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,8,0),Visibility=Visibility.Collapsed};
 readonly StackPanel inspectorBody=new(){Margin=new Thickness(14,12,14,18)};
 readonly Ellipse runtimeDot=new(){Width=8,Height=8,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};
 readonly TextBlock runtimeStateText=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center};
 readonly Border runtimeStatusPill=new(){CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(10,4,10,4),Margin=new Thickness(4,0,6,0),VerticalAlignment=VerticalAlignment.Center};
 readonly Button runtimeActionBtn=new(){Padding=new Thickness(12,6,12,6),FontWeight=FontWeights.SemiBold};
 readonly Button saveBtn=new(){Padding=new Thickness(12,5,12,5),Margin=new Thickness(6,0,0,0)};
 readonly Button trashBtn=new(){Padding=new Thickness(10,6,10,6),Margin=new Thickness(6,2,0,2),FontSize=12};
 readonly Button tabEditorBtn,tabTranslatorBtn,tabSettingsBtn;
 readonly Button modeEditBtn,modeTestBtn;
 ActiveSection activeSection=ActiveSection.Editor;
 bool leftOpen=true,rightOpen=true,liveTestMode;
 int activeCollection=-1;
 int selectedProfileIndex,selectedKeyIndex,selectedMenuIndex,selectedSectorIndex=-1;
 string draggingItemType;

 JsonObject Settings=>host.ActiveDocument?.Settings;
 JsonArray Profiles=>Settings!=null?SettingsDocument.Array(Settings,"appProfiles"):new JsonArray();
 string ProjectDir=>host.ActiveDocument!=null?System.IO.Path.GetDirectoryName(host.ActiveDocument.FilePath):null;

 internal KandoShellView(StudioWindow owner) {
  host=owner;
  AltShellControls.ApplyPalette(this,"kando");
  AutomationProperties.SetName(this,"Интерфейс Kando Style");
  SetResourceReference(BackgroundProperty,"OrbitBackground");

  // --- Top Kando Headerbar ---
  var header=new Grid{Margin=new Thickness(8,4,8,4)};
  header.RowDefinitions.Add(new(){Height=GridLength.Auto});
  header.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var headerBar=new Border{Child=header,BorderThickness=new Thickness(0,0,0,1)};
  headerBar.SetResourceReference(Border.BackgroundProperty,"OrbitNavigation");
  headerBar.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(headerBar,Dock.Top);
  Children.Add(headerBar);

  // Left controls: sidebar toggle, undo/redo, save
  var leftTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var toggleLeft=VectorIconButton("M5 4 H19 A2 2 0 0 1 21 6 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 V6 A2 2 0 0 1 5 4 Z M9 4 V20","Скрыть или показать панель коллекций",()=>{
   leftOpen=!leftOpen;
   if(leftOpen&&ActualWidth<1010)rightOpen=false;
   LayoutSides(true);
  });
  var undoBtn=VectorIconButton("M9 7 L4 12 L9 17 M4 12 H15 A5 5 0 0 1 15 22","Отменить · Ctrl+Z",()=>{host.InvokeUndoRedo(false);RefreshAll();});
  var redoBtn=VectorIconButton("M15 7 L20 12 L15 17 M20 12 H9 A5 5 0 0 0 9 22","Повторить · Ctrl+Y",()=>{host.InvokeUndoRedo(true);RefreshAll();});
  saveBtn.Content="Сохранить";
  saveBtn.ToolTip="Сохранить проект · Ctrl+S";
  saveBtn.Click+=(_,_)=>{host.InvokeSave();RefreshSaveButton();};
  leftTools.Children.Add(toggleLeft);leftTools.Children.Add(undoBtn);leftTools.Children.Add(redoBtn);leftTools.Children.Add(saveBtn);
  leftTools.HorizontalAlignment=HorizontalAlignment.Left;header.Children.Add(leftTools);

  // Right controls: interface switcher, appearance, tutorial, live Runtime status & action, right panel toggle
  var rightTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var ifaceBox=BuildInterfaceSwitcher(owner,"kando");
  ifaceBox.Margin=new Thickness(0,0,6,0);
  rightTools.Children.Add(ifaceBox);
  var appearanceBtn=NavTabButton("Темы","M12 3 A9 9 0 1 0 21 12 C21 10 19 9 17 9 H16 A2 2 0 0 1 14 7 V5 Q14 3 12 3 Z",()=>{host.InvokeOpenAppearance();RefreshPreview();});
  AutomationProperties.SetName(appearanceBtn,"Темы меню");
  var tutorialBtn=VectorIconButton("M12 4 L2 9 L12 14 L22 9 Z M6 11.5 V17 C6 18.8 8.7 20 12 20 C15.3 20 18 18.8 18 17 V11.5","Визуальный туториал (3D)",()=>host.InvokeOpenTutorial());
  rightTools.Children.Add(tutorialBtn);

  var statusRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  runtimeDot.SetResourceReference(Shape.FillProperty,"OrbitMuted");
  runtimeStateText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  statusRow.Children.Add(runtimeDot);statusRow.Children.Add(runtimeStateText);
  runtimeStatusPill.Child=statusRow;
  runtimeStatusPill.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  runtimeStatusPill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  rightTools.Children.Add(runtimeStatusPill);

  runtimeActionBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  runtimeActionBtn.Margin=new Thickness(0,0,6,0);
  runtimeActionBtn.Click+=(_,_)=>{
   host.InvokeToggleRuntime();
   var s=host.ReadRuntimeSummary();
   RefreshRuntimeStatus(s.Running,s.Description,s.ColorKey,s.Profile);
  };
  rightTools.Children.Add(runtimeActionBtn);

  var toggleRight=VectorIconButton("M15 4 H19 A2 2 0 0 1 21 6 V18 A2 2 0 0 1 19 20 H15 M15 4 V20 M5 4 H15 V20 H5 A2 2 0 0 1 3 18 V6 A2 2 0 0 1 5 4 Z","Скрыть или показать свойства",()=>{
   rightOpen=!rightOpen;
   if(rightOpen&&ActualWidth<1010)leftOpen=false;
   LayoutSides(true);
  });
  rightTools.Children.Add(toggleRight);
  rightTools.HorizontalAlignment=HorizontalAlignment.Right;header.Children.Add(rightTools);

  // Center Segmented Workspace Switcher (Editor / Modules -> Translator / Settings) - strictly inside Kando Style
  var navPill=new Border {
   CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Padding=new Thickness(3),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
  };
  navPill.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  navPill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var navStack=new StackPanel{Orientation=Orientation.Horizontal};
  tabEditorBtn=NavTabButton("Редактор","M12 3 V12 H21 A9 9 0 1 1 12 3",()=>SwitchSection(ActiveSection.Editor));
  tabTranslatorBtn=NavTabButton("Модули · Переводчик","M3 6 H14 M8 3 V6 M5 6 C5 10 8 13 12 15 M13 21 L17 11 L21 21 M14 18 H20",()=>SwitchSection(ActiveSection.Translator));
  tabSettingsBtn=NavTabButton("Настройки","M3 6 H21 M3 12 H21 M3 18 H21 M8 3 V9 M16 9 V15 M10 15 V21",()=>SwitchSection(ActiveSection.Settings));
  AutomationProperties.SetName(tabEditorBtn,"Kando: Редактор");
  AutomationProperties.SetName(tabTranslatorBtn,"Kando: Модули и Переводчик");
  AutomationProperties.SetName(tabSettingsBtn,"Kando: Настройки");
  navStack.Children.Add(tabEditorBtn);navStack.Children.Add(tabTranslatorBtn);navStack.Children.Add(tabSettingsBtn);
  navStack.Children.Add(appearanceBtn);
  navPill.Child=navStack;
  SizeChanged+=(_,e)=>{
   double width=e.NewSize.Width;
   bool compact=width<1270;
   Grid.SetRow(navPill,compact?1:0);
   navPill.Margin=compact?new Thickness(0,4,0,0):new Thickness(0);
   runtimeStateText.Visibility=width<800?Visibility.Collapsed:Visibility.Visible;
   runtimeDot.Margin=new Thickness(0,0,width<800?0:6,0);
   navPill.HorizontalAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Left;
   if(!compact)navPill.Margin=new Thickness(Math.Max(224,Math.Min((width-478)*.50,width-962)),0,0,0);
   if((width<1010)!=(e.PreviousSize.Width<1010)||e.PreviousSize.Width==0){leftOpen=width>=1010;rightOpen=true;}
   LayoutSides(false);
  };
  header.Children.Add(navPill);

  // --- Body Host (Editor Grid OR isolated Module/Settings View) ---
  var bodyHost=new Grid();
  Children.Add(bodyHost);

  editorBody.ColumnDefinitions.Add(leftCol);
  editorBody.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  editorBody.ColumnDefinitions.Add(rightCol);
  bodyHost.Children.Add(editorBody);
  bodyHost.Children.Add(moduleViewHost);

  // Left Sidebar: Search + Collections + Menus + Create/Import
  var leftDock=new DockPanel{Margin=new Thickness(10)};
  var leftFrame=new Border{Child=leftDock,BorderThickness=new Thickness(0,0,1,0)};
  leftFrame.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  leftFrame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(leftFrame,0);editorBody.Children.Add(leftFrame);

  var leftBottom=new StackPanel{Margin=new Thickness(0,8,0,0)};
  var createMenuBtn=new Button{Content=LabelWithIcon("M12 5 V19 M5 12 H19","Создать меню",14,"OrbitAccentText"),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,6),HorizontalContentAlignment=HorizontalAlignment.Center};
  createMenuBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(createMenuBtn,"Создать меню в Kando Style");
  createMenuBtn.Click+=(_,_)=>CreateNewMenu();
  var importKandoBtn=new Button{Content=LabelWithIcon("M12 4 V15 M7 10 L12 15 L17 10 M4 19 H20","Импорт Kando menus.json",13),Padding=new Thickness(10,6,10,6),FontSize=12,HorizontalContentAlignment=HorizontalAlignment.Center};
  AutomationProperties.SetName(importKandoBtn,"Импорт Kando menus.json");
  importKandoBtn.Click+=(_,_)=>ImportFromKando();
  leftBottom.Children.Add(createMenuBtn);leftBottom.Children.Add(importKandoBtn);
  DockPanel.SetDock(leftBottom,Dock.Bottom);leftDock.Children.Add(leftBottom);

  var searchWrap=new StackPanel{Margin=new Thickness(0,0,0,10)};
  AutomationProperties.SetName(searchBox,"Поиск меню Kando");
  searchBox.ToolTip="Поиск меню по названию или клавише";
  searchBox.TextChanged+=(_,_)=>RefreshMenuList();
  var searchLabel=new TextBlock{Text="Поиск меню",FontSize=11.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,4)};
  searchLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  searchWrap.Children.Add(searchLabel);searchWrap.Children.Add(searchBox);
  DockPanel.SetDock(searchWrap,Dock.Top);leftDock.Children.Add(searchWrap);

  var leftScrollBody=new StackPanel();
  var colHead=new TextBlock{Text="Коллекции (профили)",FontSize=11.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,2,0,6)};
  colHead.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  leftScrollBody.Children.Add(colHead);
  leftScrollBody.Children.Add(collectionsPanel);
  var menuHead=new TextBlock{Text="Меню",FontSize=11.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,14,0,6)};
  menuHead.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  leftScrollBody.Children.Add(menuHead);
  leftScrollBody.Children.Add(menusPanel);
  leftDock.Children.Add(new ScrollViewer{Content=leftScrollBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

  // Center Area: Breadcrumb + Mode Toggle (Editor vs Live Runtime Preview) + Real MenuTestPreview + Bottom Add Dock
  var centerDock=new DockPanel();
  Grid.SetColumn(centerDock,1);editorBody.Children.Add(centerDock);

  var topCrumb=new DockPanel{Margin=new Thickness(10,8,10,5)};
  var modeSwitchRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var modePill=new Border{CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(2),Margin=new Thickness(0,0,8,0)};
  modePill.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  modePill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var modeInner=new StackPanel{Orientation=Orientation.Horizontal};
  modeEditBtn=new Button{Content="Редактор",Padding=new Thickness(10,4,10,4),FontSize=12,BorderThickness=new Thickness(0)};
  modeTestBtn=new Button{Content="Живой тест Runtime",Padding=new Thickness(10,4,10,4),FontSize=12,BorderThickness=new Thickness(0)};
  AutomationProperties.SetName(modeEditBtn,"Режим редактирования на холсте Runtime");
  AutomationProperties.SetName(modeTestBtn,"Режим живого теста Runtime");
  modeEditBtn.Click+=(_,_)=>{liveTestMode=false;UpdatePreviewModeUi();RefreshPreview();};
  modeTestBtn.Click+=(_,_)=>{liveTestMode=true;UpdatePreviewModeUi();RefreshPreview();};
  modeInner.Children.Add(modeEditBtn);modeInner.Children.Add(modeTestBtn);
  modePill.Child=modeInner;
  modeSwitchRow.Children.Add(modePill);

  var fullTestBtn=new Button{Content=LabelWithIcon("M8 5 L19 12 L8 19 Z","Окно теста",12),Padding=new Thickness(10,4,10,4),FontSize=12};
  AutomationProperties.SetName(fullTestBtn,"Окно теста");
  fullTestBtn.ToolTip="Открыть отдельную карточку тестирования Runtime";
  fullTestBtn.Click+=(_,_)=>{
   var (k,m)=CurrentKeyMenu();
   if(k!=null&&m!=null)host.InvokeOpenMenuTest(k,m);
  };
  modeSwitchRow.Children.Add(fullTestBtn);
  modeSwitchRow.HorizontalAlignment=HorizontalAlignment.Center;DockPanel.SetDock(modeSwitchRow,Dock.Bottom);topCrumb.Children.Add(modeSwitchRow);

  backLevelBtn.Content=LabelWithIcon("M15 6 L9 12 L15 18","Назад",13);
  AutomationProperties.SetName(backLevelBtn,"Назад к родительскому меню");
  backLevelBtn.Click+=(_,_)=>{runtimePreview.Back();};
  DockPanel.SetDock(backLevelBtn,Dock.Left);topCrumb.Children.Add(backLevelBtn);
  breadcrumbText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  breadcrumbText.Margin=new Thickness(0,2,0,7);breadcrumbText.TextWrapping=TextWrapping.Wrap;topCrumb.Children.Add(breadcrumbText);
  DockPanel.SetDock(topCrumb,Dock.Top);centerDock.Children.Add(topCrumb);

  // Bottom floating "Добавить элемент" dock + live feedback strip
  var bottomStack=new StackPanel{Margin=new Thickness(5,2,5,8)};
  previewFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  previewFeedback.HorizontalAlignment=HorizontalAlignment.Center;
  previewFeedback.Margin=new Thickness(0,0,0,6);
  previewFeedback.TextWrapping=TextWrapping.Wrap;
  bottomStack.Children.Add(previewFeedback);

  var dockWrap=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=8};
  AutomationProperties.SetName(dockWrap,"Добавить элементы меню");
  foreach(var (type,caption,svg) in new[]{
   ("submenu","Подменю","M3 7 H10 L12 9 H21 V19 H3 Z"),
   ("launchApplication","Команда","M4 6 H20 V18 H4 Z M8 10 L11 12.5 L8 15 M13 15 H16"),
   ("openURL","Сайт","M12 3 A9 9 0 1 0 12 21 A9 9 0 1 0 12 3 M3 12 H21 M12 3 C14.5 6 15.5 9 15.5 12 C15.5 15 14.5 18 12 21"),
   ("openFile","Файл","M6 3 H14 L19 8 V21 H6 Z M14 3 V8 H19"),
   ("sendKey","Клавиши","M3 7 H21 V17 H3 Z M7 11 H9 M11 11 H13 M15 11 H17 M8 14 H16"),
   ("textSnippet","Текст","M5 6 H19 M5 12 H15 M5 18 H12"),
   ("chain","Цепочка","M4 4 H10 V10 H4 Z M14 14 H20 V20 H14 Z M7 10 V17 H14")
  }) {
   string t=type;
   var chip=new Button{Content=VectorGlyph(svg,21),Padding=new Thickness(0),Margin=new Thickness(2),Cursor=Cursors.Hand,ToolTip="Добавить: "+caption};
   AutomationProperties.SetName(chip,"Добавить: "+caption);
   chip.Click+=(_,_)=>AddSectorOfType(t);
   Point? start=null;
   chip.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(chip);
   chip.PreviewMouseMove+=(_,e)=>{
    if(e.LeftButton!=MouseButtonState.Pressed||start==null||(e.GetPosition(chip)-start.Value).Length<5)return;
    start=null;
    draggingItemType=t;
    try{DragDrop.DoDragDrop(chip,new DataObject("Studio.MenuItem",t),DragDropEffects.Copy);}finally{draggingItemType=null;}
   };
   dockWrap.Children.Add(chip);
  }
  trashBtn.Content=VectorGlyph("M5 7 H19 M9 7 V4 H15 V7 M7 7 L8 20 H16 L17 7",21,"OrbitError");
  trashBtn.Padding=new Thickness(0);trashBtn.Margin=new Thickness(2);
  trashBtn.ToolTip="Удалить сектор";
  AutomationProperties.SetName(trashBtn,"Удалить сектор");
  trashBtn.AllowDrop=true;
  trashBtn.Click+=(_,_)=>DeleteSelectedSector();
  dockWrap.Children.Add(trashBtn);
  var floatingDock=new Border{Child=dockWrap,Padding=new Thickness(6,5,6,4),HorizontalAlignment=HorizontalAlignment.Center,
   Background=new RadialGradientBrush(Color.FromArgb(65,180,180,190),Colors.Transparent){Center=new Point(.5,0),GradientOrigin=new Point(.5,0),RadiusX=.58,RadiusY=1}};
  var dockTitle=new TextBlock{Text="Добавить элементы меню",FontSize=12,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,3)};
  var dockHeading=new Grid();
  var edge=StudioTheme.IsLight?Color.FromRgb(69,69,79):Color.FromRgb(200,200,210);
  var titlePlate=new Border{Child=dockTitle,HorizontalAlignment=HorizontalAlignment.Center,Padding=new Thickness(10,4,10,1),
   BorderBrush=new SolidColorBrush(edge),BorderThickness=new Thickness(1,1,1,0),CornerRadius=new CornerRadius(8,8,0,0)};
  dockHeading.Children.Add(titlePlate);
  foreach(bool left in new[]{true,false}) {
   var line=new Border{Height=1,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right,
    Background=new LinearGradientBrush(Colors.Transparent,edge,left?0:180)};
   dockHeading.SizeChanged+=(_,_)=>line.Width=Math.Max(0,(dockHeading.ActualWidth-titlePlate.ActualWidth)/2);
   dockHeading.Children.Add(line);
  }
  bottomStack.Children.Add(dockHeading);
  bottomStack.Children.Add(floatingDock);
  DockPanel.SetDock(bottomStack,Dock.Bottom);centerDock.Children.Add(bottomStack);
  Style circleStyle=null;
  foreach(Button b in dockWrap.Children) {
   b.Background=new SolidColorBrush(StudioTheme.IsLight?Color.FromArgb(45,34,34,38):Color.FromArgb(65,250,250,251));
   b.BorderThickness=new Thickness(0);
   b.Style=circleStyle??=(Style)System.Windows.Markup.XamlReader.Parse("""
    <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
     <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <Border Name="circle" CornerRadius="30" Background="{TemplateBinding Background}">
       <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Center"/>
      </Border>
      <ControlTemplate.Triggers>
       <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="circle" Property="Background" Value="{DynamicResource OrbitSelection}"/></Trigger>
       <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="circle" Property="BorderBrush" Value="{DynamicResource OrbitAccent}"/><Setter TargetName="circle" Property="BorderThickness" Value="1"/></Trigger>
       <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".55"/></Trigger>
      </ControlTemplate.Triggers>
     </ControlTemplate></Setter.Value></Setter>
    </Style>
    """);
  }
  centerDock.SizeChanged+=(_,e)=>{
   double w=e.NewSize.Width;
   foreach(Button b in dockWrap.Children)b.Width=b.Height=Math.Clamp(Math.Floor((w-32)/8)-5,26,48);
   modeSwitchRow.LayoutTransform=new ScaleTransform(Math.Min(1,(Math.Max(200,w)-20)/334),Math.Min(1,(Math.Max(200,w)-20)/334));
  };
  Point? origin=null;
  int moving=-1;
  runtimePreview.PreviewMouseLeftButtonDown+=(_,e)=>{
   origin=null;
   if(liveTestMode)return;
   for(var v=e.OriginalSource as DependencyObject;v is Visual&&v!=runtimePreview;v=VisualTreeHelper.GetParent(v)) {
    if(v is Button{Tag:int index}){moving=index;origin=e.GetPosition(runtimePreview);break;}
   }
  };
  runtimePreview.PreviewMouseMove+=(_,e)=>{
   if(origin==null||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(runtimePreview)-origin.Value).Length<6)return;
   origin=null;selectedSectorIndex=moving;RefreshInspector();UpdateTrashState();
   if(!trashBtn.IsEnabled)return;
   dockTitle.Text="Перетащите сектор в корзину";
   var normal=trashBtn.Background;
   try{DragDrop.DoDragDrop(runtimePreview,new DataObject("Studio.Sector",moving),DragDropEffects.Move);}
   finally{moving=-1;trashBtn.Background=normal;dockTitle.Text="Добавить элементы меню";RefreshPreview();}
  };
  var trashBackground=trashBtn.Background;
  trashBtn.DragOver+=(_,e)=>{
   bool valid=moving>0&&e.Data.GetDataPresent("Studio.Sector");
   e.Effects=valid?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;
   if(valid){trashBtn.Background=StudioTheme.Brush("#8A2738");dockTitle.Text="Отпустите, чтобы удалить";}
  };
  trashBtn.DragLeave+=(_,_)=>{trashBtn.Background=trashBackground;dockTitle.Text="Перетащите сектор в корзину";};
  trashBtn.Drop+=(_,e)=>{if(moving>0&&e.Data.GetDataPresent("Studio.Sector"))DeleteSelectedSector();e.Handled=true;};
  // Authentic Orbinexis Runtime Preview canvas in the center!
  runtimePreview.EditorSelectionMode=true;
  runtimePreview.AllowDrop=true;
  runtimePreview.DragOver+=(_,e)=>{e.Effects=draggingItemType!=null?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
  runtimePreview.Drop+=(_,_)=>{if(!string.IsNullOrEmpty(draggingItemType))AddSectorOfType(draggingItemType);};
  runtimePreview.SectorSelected+=idx=>{
   if(idx>0&&!rightOpen){rightOpen=true;if(ActualWidth<1010)leftOpen=false;LayoutSides(true);}
   selectedSectorIndex=idx;
   RefreshInspector();
   UpdateTrashState();
  };
  runtimePreview.SubmenuIndexChanged+=nextIdx=>{
   selectedMenuIndex=nextIdx;
   host.SelectAltMenu(CurrentTriple().Key,nextIdx);
   selectedSectorIndex=-1;
   RefreshBreadcrumb();
   RefreshInspector();
   UpdateTrashState();
  };
  runtimePreview.StatusChanged+=msg=>{previewFeedback.Text=msg;};

  var previewFrame=new Border {
   Child=runtimePreview,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),
   Margin=new Thickness(16,0,16,6),ClipToBounds=true
  };
  previewFrame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  centerDock.Children.Add(previewFrame);

  // Right Inspector: Properties / Behavior / Conditions
  var rightScroll=new ScrollViewer{Content=inspectorBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var rightFrame=new Border{Child=rightScroll,BorderThickness=new Thickness(1,0,0,0)};
  rightFrame.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  rightFrame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(rightFrame,2);editorBody.Children.Add(rightFrame);

  leftFrame.ClipToBounds=rightFrame.ClipToBounds=true;
  UpdateNavTabStyles();
  UpdatePreviewModeUi();
  RefreshAll();
 }

 void LayoutSides(bool animate) {
  void Slide(ColumnDefinition col,double width) {
   double start=col.ActualWidth;
   col.BeginAnimation(ColumnDefinition.MaxWidthProperty,null);
   col.Width=new GridLength(Math.Max(width,start));
   col.MaxWidth=width;
   if(animate&&SystemParameters.ClientAreaAnimation&&Math.Abs(start-width)>1) {
    var motion=new System.Windows.Media.Animation.DoubleAnimation(start,width,TimeSpan.FromMilliseconds(185)){
     EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}};
    col.BeginAnimation(ColumnDefinition.MaxWidthProperty,motion);
   }
  }
  Slide(leftCol,leftOpen?Math.Clamp(ActualWidth*.22,250,370):0);
  Slide(rightCol,rightOpen?Math.Clamp(ActualWidth*.265,304,370):0);
 }
 internal void OpenEditor()=>SwitchSection(ActiveSection.Editor);
 internal void OpenGestures(UIElement content)=>SwitchSection(ActiveSection.Gestures,content);
 public void OpenTranslatorModule()=>SwitchSection(ActiveSection.Translator);
 public void OpenSettingsView()=>SwitchSection(ActiveSection.Settings);
 public void DetachSharedControls(){moduleViewHost.Content=null;}

 public void RefreshRuntimeStatus(bool running,string statusText,string colorKey,string profile) {
  RefreshSaveButton();
  runtimeDot.SetResourceReference(Shape.FillProperty,string.IsNullOrEmpty(colorKey)?"OrbitMuted":colorKey);
  runtimeStateText.Text=running?"Активен":"Остановлен";
  AutomationProperties.SetName(runtimeActionBtn,running?"Остановить Runtime":"Запустить Runtime");
  runtimeStatusPill.ToolTip=string.IsNullOrWhiteSpace(profile)?runtimeStateText.Text:$"{runtimeStateText.Text} · {profile}";
  runtimeActionBtn.Content=LabelWithIcon(
   running?"M7 7 H17 V17 H7 Z":"M8 5 L19 12 L8 19 Z",
   running?"Остановить":"Запустить",13,running?"OrbitAccentText":"OrbitAccentText");
  runtimeActionBtn.IsEnabled=running||Settings!=null;
  runtimeActionBtn.ToolTip=running?"Остановить активный Runtime":"Сохранить проект и запустить Runtime";
 }

 public void RefreshAll() {
  CurrentTriple();
  RefreshSaveButton();
  var s=host.ReadRuntimeSummary();
  RefreshRuntimeStatus(s.Running,s.Description,s.ColorKey,s.Profile);
  RefreshCollections();
  RefreshMenuList();
  RefreshPreview();
  RefreshInspector();
 }

 void SwitchSection(ActiveSection next,UIElement gestures=null) {
  if(activeSection==next&&next!=ActiveSection.Gestures)return;
  if(activeSection==ActiveSection.Settings&&next!=ActiveSection.Settings)moduleViewHost.Content=null;
  activeSection=next;
  UpdateNavTabStyles();
  if(next==ActiveSection.Editor) {
   moduleViewHost.Visibility=Visibility.Collapsed;
   moduleViewHost.Content=null;
   editorBody.Visibility=Visibility.Visible;
   RefreshAll();
   return;
  }
  editorBody.Visibility=Visibility.Collapsed;
  moduleViewHost.Visibility=Visibility.Visible;
  var inner=gestures??(next==ActiveSection.Translator?host.BuildTranslatorModuleView():host.AcquireSharedSettingsPage());
  moduleViewHost.Content=WrapAltSection(inner);
 }

 UIElement WrapAltSection(UIElement inner) {
  var dock=new DockPanel();
  dock.Margin=new Thickness(16,10,16,0);
  dock.Children.Add(inner);
  return dock;
 }

 void UpdateNavTabStyles() {
  void Paint(Button b,bool active) {
   b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
   b.SetResourceReference(Control.ForegroundProperty,active?"OrbitText":"OrbitMuted");
   b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
  }
  Paint(tabEditorBtn,activeSection==ActiveSection.Editor);
  Paint(tabTranslatorBtn,activeSection==ActiveSection.Translator);
  Paint(tabSettingsBtn,activeSection==ActiveSection.Settings);
 }

 void UpdatePreviewModeUi() {
  modeEditBtn.SetResourceReference(Control.BackgroundProperty,!liveTestMode?"OrbitSelection":"OrbitSurface");
  modeEditBtn.SetResourceReference(Control.ForegroundProperty,!liveTestMode?"OrbitText":"OrbitMuted");
  modeEditBtn.FontWeight=!liveTestMode?FontWeights.SemiBold:FontWeights.Normal;
  modeTestBtn.SetResourceReference(Control.BackgroundProperty,liveTestMode?"OrbitSelection":"OrbitSurface");
  modeTestBtn.SetResourceReference(Control.ForegroundProperty,liveTestMode?"OrbitText":"OrbitMuted");
  modeTestBtn.FontWeight=liveTestMode?FontWeights.SemiBold:FontWeights.Normal;
  runtimePreview.EditorSelectionMode=!liveTestMode;
  previewFeedback.Text=liveTestMode
   ?"Живой тест без выполнения команд"
   :"Двойной щелчок открывает подменю";
 }

 void RefreshSaveButton() {
  saveBtn.Content=host.IsDirty?"Сохранить *":"Сохранить";
 }

 (JsonObject Profile,JsonObject Key,JsonObject Menu) CurrentTriple() {
  if(Profiles.Count==0)return (null,null,null);
  selectedProfileIndex=Math.Clamp(selectedProfileIndex,0,Profiles.Count-1);
  var prof=Profiles[selectedProfileIndex].AsObject();
  var keys=SettingsDocument.Array(prof,"pieKeys");
  if(keys.Count==0) {
   for(int i=0;i<Profiles.Count;i++) {
    var altKeys=SettingsDocument.Array(Profiles[i],"pieKeys");
    if(altKeys.Count>0) {
     selectedProfileIndex=i;
     selectedKeyIndex=0;
     selectedMenuIndex=0;
     prof=Profiles[i].AsObject();
     keys=altKeys;
     break;
    }
   }
  }
  if(keys.Count==0)return (prof,null,null);
  selectedKeyIndex=Math.Clamp(selectedKeyIndex,0,keys.Count-1);
  var key=keys[selectedKeyIndex].AsObject();
  var menus=SettingsDocument.Array(key,"pieMenus");
  if(menus.Count==0)return (prof,key,null);
  selectedMenuIndex=Math.Clamp(selectedMenuIndex,0,menus.Count-1);
  return (prof,key,menus[selectedMenuIndex].AsObject());
 }

 (JsonObject Key,JsonObject Menu) CurrentKeyMenu() {
  var (_,k,m)=CurrentTriple();
  return (k,m);
 }

 void RefreshCollections() {
  collectionsPanel.Children.Clear();
  void AddCol(int idx,string title,int count) {
   var row=new DockPanel();
   var badge=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(6,1,6,1),VerticalAlignment=VerticalAlignment.Center};
   badge.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
   var cnt=new TextBlock{Text=count.ToString(),FontSize=11,FontWeight=FontWeights.SemiBold};
   cnt.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   badge.Child=cnt;
   DockPanel.SetDock(badge,Dock.Right);row.Children.Add(badge);
   row.Children.Add(new TextBlock{Text=title,FontSize=12.5,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
   var b=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,4)};
   bool active=activeCollection==idx;
   b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitControl");
   b.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   AutomationProperties.SetName(b,title+", меню: "+count);
   b.Click+=(_,_)=>{activeCollection=idx;RefreshCollections();RefreshMenuList();};
   collectionsPanel.Children.Add(b);
  }
  int total=Profiles.Sum(p=>SettingsDocument.Array(p,"pieKeys").Count);
  AddCol(-1,"Все меню",total);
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
    if(query.Length>0&&!title.Contains(query,StringComparison.OrdinalIgnoreCase)&&
       !hk.Replace(" ","").Contains(query.Replace(" ",""),StringComparison.OrdinalIgnoreCase)&&
       !(key["hotkey"]?.ToString()??"").Contains(query,StringComparison.OrdinalIgnoreCase))continue;
    int capP=pi,capK=ki;
    bool active=pi==selectedProfileIndex&&ki==selectedKeyIndex;
    var stack=new StackPanel();
    stack.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
    var sub=new TextBlock{Text=$"{hk} · {Profiles[pi]["name"]}",FontSize=11.5,TextTrimming=TextTrimming.CharacterEllipsis};
    sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    stack.Children.Add(sub);
    bool enabled=ProfileRules.Enabled(Profiles[pi].AsObject())&&key["enable"]?.ToString()!="false";
    bool conflict=enabled&&keys.Any(k=>k!=key&&k["enable"]?.ToString()!="false"&&ProfileRules.NormalizeHotkey(k["hotkey"]?.ToString()??"")==ProfileRules.NormalizeHotkey(key["hotkey"]?.ToString()??""));
    var row=new DockPanel();
    var dot=new Ellipse{Width=8,Height=8,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
    dot.Fill=StudioTheme.Brush(conflict?"#FF7979":enabled?"#51CEAC":"#9A9AA3");
    row.Children.Add(dot);row.Children.Add(stack);
    var b=new Button{Content=row,ToolTip=conflict?"Конфликт сочетаний":enabled?"Меню включено":"Меню отключено",HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,5)};
    b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitControl");
    b.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    AutomationProperties.SetName(b,$"{title}, {hk}, {b.ToolTip}");
    b.Click+=(_,_)=>{
     selectedProfileIndex=capP;selectedKeyIndex=capK;selectedMenuIndex=0;selectedSectorIndex=-1;
     RefreshMenuList();RefreshPreview();RefreshInspector();
    };
    menusPanel.Children.Add(b);
   }
  }
 }

 void RefreshBreadcrumb() {
  var (prof,key,menu)=CurrentTriple();
  if(key==null||menu==null){breadcrumbText.Text="Нет открытого меню";backLevelBtn.Visibility=Visibility.Collapsed;return;}
  backLevelBtn.Visibility=selectedMenuIndex>0?Visibility.Visible:Visibility.Collapsed;
  var trail=new Stack<string>();
  var levels=key["pieMenus"].AsArray();
  var seen=new HashSet<int>();
  for(int n=selectedMenuIndex;n>0&&seen.Add(n);) {
   var link=levels.SelectMany((level,i)=>level["functions"].AsArray().Select(f=>(i,f))).FirstOrDefault(p=>
    p.f["function"]?.ToString()=="submenu"&&p.f["params"]?["isBack"]?.ToString()!="true"&&p.f["params"]?["pieMenuNumber"]?.ToString()==n.ToString());
   trail.Push(link.f?["label"]?.ToString()??$"Подменю {n}");n=link.i;
  }
  trail.Push(key["name"]?.ToString()??"Меню");trail.Push(prof["name"]?.ToString()??"Профиль");
  breadcrumbText.Text=string.Join("  ›  ",trail);
 }

 void UpdateTrashState() {
  var (_,menu)=CurrentKeyMenu();
  trashBtn.IsEnabled=!liveTestMode&&menu!=null&&selectedSectorIndex>0&&SettingsDocument.Array(menu,"functions").Count>2;
 }

 void RefreshPreview() {
  RefreshBreadcrumb();
  UpdateTrashState();
  var (prof,key,menu)=CurrentTriple();
  if(Settings==null||key==null||menu==null){runtimePreview.Show(null,null,null,null,null);return;}
  host.SelectAltMenu(key,selectedMenuIndex);
  runtimePreview.EditorSelectionMode=!liveTestMode;
  runtimePreview.Show(Settings,key,menu,ProjectDir,prof,simulate:liveTestMode,showSelection:!liveTestMode&&selectedSectorIndex>0);
  if(!liveTestMode)runtimePreview.SetSelectedSector(selectedSectorIndex);
 }

 void RefreshInspector() {
  inspectorBody.Children.Clear();
  var (prof,key,menu)=CurrentTriple();
  if(key==null||menu==null){
   inspectorBody.Children.Add(SectionHeading("Нет открытого меню"));
   inspectorBody.Children.Add(new TextBlock{Text="Создайте меню или импортируйте файл Kando.",TextWrapping=TextWrapping.Wrap});
   return;
  }
  var funcs=SettingsDocument.Array(menu,"functions");

  if(selectedSectorIndex>0&&selectedSectorIndex<funcs.Count) {
   var sector=funcs[selectedSectorIndex].AsObject();
   var backProps=new Button{Content=LabelWithIcon("M15 6 L9 12 L15 18","Свойства меню",12),Padding=new Thickness(8,4,8,4),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
   AutomationProperties.SetName(backProps,"Свойства меню");
   backProps.SetResourceReference(StyleProperty,"OrbitGhostButton");
   backProps.Click+=(_,_)=>{selectedSectorIndex=-1;RefreshPreview();RefreshInspector();};
   inspectorBody.Children.Add(backProps);
   inspectorBody.Children.Add(SectionHeading($"Сектор #{selectedSectorIndex}"));

   var nameBox=new TextBox{Text=sector["label"]?.ToString()??""};
   nameBox.TextChanged+=(_,_)=>{sector["label"]=nameBox.Text;host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();};
   AddField("Название",nameBox);

   AltShellControls.SectorFields(host,inspectorBody,key,menu,selectedSectorIndex,
    ()=>{RefreshSaveButton();RefreshPreview();},RefreshAll,
    target=>{selectedMenuIndex=target;selectedSectorIndex=-1;RefreshAll();});

   // Individual sector accent color swatches
   var swatchRow=new WrapPanel{Margin=new Thickness(0,4,0,0)};
   foreach(string hex in new[]{"#AF9BFF","#78B6FF","#74DEBF","#F2C879","#EE92B6","#FF7B72"}) {
    string c=hex;
    var sw=new Button{
     Width=26,Height=26,Padding=new Thickness(2),Margin=new Thickness(0,0,6,4),
     Content=new Ellipse{Width=16,Height=16,Fill=StudioTheme.Brush(c)},ToolTip=c
    };
    AutomationProperties.SetName(sw,"Цвет карточки "+c);
    sw.Click+=(_,_)=>{sector["cardColor"]=c;host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();};
    swatchRow.Children.Add(sw);
   }
   var resetCol=new Button{Content="Как у меню",FontSize=11.5,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,0,0,4)};
   resetCol.Click+=(_,_)=>{sector.Remove("cardColor");host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();};
   swatchRow.Children.Add(resetCol);
   AddField("Цвет карточки",swatchRow);

   // Sector angle lock with live degree readout
   bool hasLock=sector["fixedAngle"] is JsonValue;
   double initAngle=hasLock?Phase6Features.Number(sector["fixedAngle"]):(selectedSectorIndex-1)*(360.0/Math.Max(1,funcs.Count-1));
   var angleReadout=new TextBlock{Text=$"{Math.Round(initAngle)}°",FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
   angleReadout.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
   var lockRow=new DockPanel{Margin=new Thickness(0,12,0,4)};
   DockPanel.SetDock(angleReadout,Dock.Right);lockRow.Children.Add(angleReadout);
   var lockCheck=new CheckBox{Content="Зафиксировать угол сектора",IsChecked=hasLock};
   StudioTheme.UseSwitch(lockCheck);
   lockRow.Children.Add(lockCheck);
   var angleSlider=new Slider{Minimum=0,Maximum=359,Value=initAngle,IsEnabled=hasLock};
   lockCheck.Checked+=(_,_)=>{sector["fixedAngle"]=Math.Round(angleSlider.Value);angleSlider.IsEnabled=true;angleReadout.Text=$"{Math.Round(angleSlider.Value)}°";host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();};
   lockCheck.Unchecked+=(_,_)=>{sector.Remove("fixedAngle");angleSlider.IsEnabled=false;host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();};
   angleSlider.ValueChanged+=(_,_)=>{
    angleReadout.Text=$"{Math.Round(angleSlider.Value)}°";
    if(lockCheck.IsChecked==true){sector["fixedAngle"]=Math.Round(angleSlider.Value);host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();}
   };
   inspectorBody.Children.Add(lockRow);
   AutomationProperties.SetName(angleSlider,"Угол сектора в градусах");
   inspectorBody.Children.Add(angleSlider);
   return;
  }

  // Menu Properties + Behavior + Conditions
  inspectorBody.Children.Add(SectionHeading("Свойства меню"));
  var mName=new TextBox{Text=key["name"]?.ToString()??""};
  mName.TextChanged+=(_,_)=>{key["name"]=mName.Text;host.InvokeMarkDirty();RefreshSaveButton();RefreshMenuList();RefreshBreadcrumb();};
  AddField("Название меню",mName);

  var hkRec=new StudioHotkeyRecorder(key["hotkey"]?.ToString()??"^space",showExamples:false){Margin=new Thickness(0,4,0,6)};
  hkRec.HotkeyChanged+=hk=>{key["hotkey"]=hk;host.InvokeMarkDirty();RefreshSaveButton();RefreshMenuList();RefreshBreadcrumb();};
  AddField("Сочетание клавиш",hkRec);

  inspectorBody.Children.Add(SectionHeading("Поведение Runtime"));
  string curT=ProfileRules.ReadTriggerMode(key["activationMode"]);
  string curS=ProfileRules.ReadSelectionMode(key["activationMode"]);
  var tBox=new ComboBox {
   ItemsSource=new[]{new ChoiceOption("oneshot","Одноразовое нажатие"),new ChoiceOption("toggle","Переключение (вкл/выкл)"),new ChoiceOption("hold","Удержание")},
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=curT
  };
  var sBox=new ComboBox {
   ItemsSource=new[]{new ChoiceOption("click","По клику"),new ChoiceOption("hover","По наведению"),new ChoiceOption("hoverFurther","При наведении дальше")},
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=curS
  };
  void SaveModes(){ProfileRules.WriteActivationModes(key,tBox.SelectedValue as string??"oneshot",sBox.SelectedValue as string??"click");host.InvokeMarkDirty();RefreshSaveButton();RefreshPreview();}
  tBox.SelectionChanged+=(_,_)=>SaveModes();
  sBox.SelectionChanged+=(_,_)=>SaveModes();
  AddField("Режим клавиши",tBox);
  AddField("Выбор опций",sBox);

  var centerCheck=new CheckBox{Content="Открывать по центру экрана",IsChecked=key["activationMode"]?["openMenuInCenter"]?.GetValue<bool>()==true,Margin=new Thickness(0,10,0,6)};
  StudioTheme.UseSwitch(centerCheck);
  centerCheck.Checked+=(_,_)=>{var am=key["activationMode"] as JsonObject??new JsonObject();key["activationMode"]=am;am["openMenuInCenter"]=true;host.InvokeMarkDirty();RefreshSaveButton();};
  centerCheck.Unchecked+=(_,_)=>{var am=key["activationMode"] as JsonObject??new JsonObject();key["activationMode"]=am;am["openMenuInCenter"]=false;host.InvokeMarkDirty();RefreshSaveButton();};
  inspectorBody.Children.Add(centerCheck);

  inspectorBody.Children.Add(SectionHeading("Условия открытия"));
  var actionsRow=new StackPanel{Margin=new Thickness(0,4,0,0)};
  var styleBtn=new Button{Content="Оформление меню…",Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,6),HorizontalContentAlignment=HorizontalAlignment.Left};
  styleBtn.Click+=(_,_)=>{host.EditAltMenu(key,menu);RefreshPreview();};
  var condBtn=new Button{Content="Условия и профили приложений…",Padding=new Thickness(10,7,10,7),HorizontalContentAlignment=HorizontalAlignment.Left};
  condBtn.Click+=(_,_)=>{host.EditAltProfile(selectedProfileIndex);RefreshAll();};
  actionsRow.Children.Add(condBtn);styleBtn.Margin=new Thickness(0,6,0,0);actionsRow.Children.Add(styleBtn);
  inspectorBody.Children.Add(actionsRow);
 }

 void AddSectorOfType(string func) {
  var (key,menu)=CurrentKeyMenu();
  if(key==null||menu==null)return;
  if(liveTestMode){liveTestMode=false;UpdatePreviewModeUi();}
  var funcs=SettingsDocument.Array(menu,"functions");
  if(funcs.Count>=13){previewFeedback.Text="В меню уже 12 секторов";return;}
  var p=ActionParameters.Defaults(func);
  string label=func switch{"submenu"=>"Подменю","launchApplication"=>"Команда","openURL"=>"Сайт","openFile"=>"Файл","sendKey"=>"Клавиши","textSnippet"=>"Текст","chain"=>"Цепочка",_=>"Сектор"};
  funcs.Add(new JsonObject {
   ["label"]=label,["function"]=func,["params"]=p,["hotkey"]="",["enable"]=true,["enabled"]=true,["visible"]=true,
   ["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}
  });
  selectedSectorIndex=funcs.Count-1;
  if(func=="submenu")MenuEditing.CreateSubmenu(key,menu,selectedSectorIndex);
  host.InvokeMarkDirty();
  RefreshSaveButton();
  RefreshPreview();
  RefreshInspector();
 }

 void DeleteSelectedSector() {
  var (_,menu)=CurrentKeyMenu();
  if(menu==null||selectedSectorIndex<=0)return;
  var funcs=SettingsDocument.Array(menu,"functions");
  if(selectedSectorIndex>=funcs.Count||funcs.Count<=2)return;
  MenuEditing.Remove(menu,selectedSectorIndex);
  selectedSectorIndex=-1;
  host.InvokeMarkDirty();
  RefreshSaveButton();
  RefreshPreview();
  RefreshInspector();
 }

 void CreateNewMenu() {
  if(Profiles.Count==0)return;
  int targetProf=activeCollection>=0&&activeCollection<Profiles.Count?activeCollection:selectedProfileIndex;
  var keys=SettingsDocument.Array(Profiles[targetProf],"pieKeys");
  searchBox.Clear();
  var used=keys.Select(k=>ProfileRules.NormalizeHotkey(k["hotkey"]?.ToString()??"")).ToHashSet(StringComparer.OrdinalIgnoreCase);
  string freeHk=new[]{"!q","!w","!e","!z","^!f1","^!f2","^!f3","f8","f9"}.FirstOrDefault(h=>!used.Contains(h))??"^!f10";
  var newKey=MenuEditing.CreateKey($"Новое меню {keys.Count+1}",freeHk);
  keys.Add(newKey);
  selectedProfileIndex=targetProf;selectedKeyIndex=keys.Count-1;selectedMenuIndex=0;selectedSectorIndex=-1;
  host.InvokeMarkDirty();
  RefreshAll();
 }

 void ImportFromKando() {
  host.ImportKandoMenus();
  activeCollection=-1;searchBox.Clear();RefreshAll();
 }

 void AddField(string caption,UIElement control) {
  var lbl=new TextBlock{Text=caption,FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,4)};
  lbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  AutomationProperties.SetName(control,caption);
  inspectorBody.Children.Add(lbl);
  inspectorBody.Children.Add(control);
 }

 static TextBlock SectionHeading(string text)=>new(){Text=text,FontSize=14.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,4)};

 internal static UIElement VectorGlyph(string pathData,double size=15,string brushKey="OrbitText") {
  var p=new System.Windows.Shapes.Path {
   Data=Geometry.Parse(pathData),StrokeThickness=1.65,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round
  };
  p.SetResourceReference(Shape.StrokeProperty,brushKey);
  var c=new Canvas{Width=24,Height=24};c.Children.Add(p);
  return new Viewbox{Width=size,Height=size,Child=c,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
 }

 internal static UIElement LabelWithIcon(string pathData,string text,double iconSize=14,string brushKey="OrbitText") {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var g=VectorGlyph(pathData,iconSize,brushKey);
  if(g is FrameworkElement fe)fe.Margin=new Thickness(0,0,6,0);
  row.Children.Add(g);
  row.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center});
  return row;
 }

 static Button VectorIconButton(string pathData,string tip,Action click) {
  var b=new Button{Content=VectorGlyph(pathData,16),ToolTip=tip,Width=34,Height=32,Padding=new Thickness(0),Margin=new Thickness(0,0,4,0)};
  AutomationProperties.SetName(b,tip);
  b.Click+=(_,_)=>click();
  return b;
 }

 static Button NavTabButton(string label,string pathData,Action click) {
  var b=new Button{Content=LabelWithIcon(pathData,label,13.5),Padding=new Thickness(11,5,11,5),BorderThickness=new Thickness(0),FontSize=12.5};
  b.Click+=(_,_)=>click();
  return b;
 }

 internal static ComboBox BuildInterfaceSwitcher(StudioWindow owner,string current) {
  var box=new ComboBox {
   ItemsSource=new[]{
    new ChoiceOption("orbinexis","Orbinexis"),
    new ChoiceOption("kando","Kando Style"),
    new ChoiceOption("autohotpie","AutoHotPie Classic")
   },
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=current,Width=166
  };
  AutomationProperties.SetName(box,"Переключатель режима интерфейса");
  box.SelectionChanged+=(_,_)=>{
   if(box.SelectedValue is string mode&&mode!=current)owner.ApplyInterfaceMode(mode);
  };
  return box;
 }
}
