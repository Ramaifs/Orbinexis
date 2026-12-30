using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text.Json.Nodes;
namespace Studio;

public sealed partial class StudioWindow {
 enum EditorViewMode { Editor, Preview, List }
 sealed record EditorPanels(double Left,double Right,double ListHeight,bool TreeOpen=true,bool InspectorOpen=true,double Zoom=1.0);
 sealed record LayoutPresetItem(string Name,bool BuiltIn,bool Modified) {
  public string Label=>Modified?Name+" *":Name;
  public override string ToString()=>Label;
 }
 sealed record CanvasMenuItem(int Index,string Label);
 sealed record SectorKeyOption(string Value,string Label);
 static readonly EditorPanels standardPanels=new(248,316,300);
 static readonly (string Name,EditorPanels Panels)[] BuiltInLayoutPresets=[
  ("Standard",standardPanels),
  ("Compact",new EditorPanels(164,244,120)),
  ("Comfort",standardPanels with {TreeOpen=false,InspectorOpen=false}),
  ("Expert",new EditorPanels(178,268,180))
 ];
 static readonly HashSet<string> BuiltInPresetNames=new(BuiltInLayoutPresets.Select(p=>p.Name),StringComparer.OrdinalIgnoreCase);
 static readonly SectorKeyOption[] standardSectorKeys=[
  new("","Без клавиши"),
  new("1","1"),new("2","2"),new("3","3"),new("4","4"),new("5","5"),
  new("6","6"),new("7","7"),new("8","8"),new("9","9"),new("0","0"),
  new("q","Q"),new("w","W"),new("e","E"),new("r","R"),new("t","T"),
  new("a","A"),new("s","S"),new("d","D"),new("f","F"),
  new("z","Z"),new("x","X"),new("c","C"),new("v","V"),
  new("Backspace","Backspace"),new("Space","Space"),new("Tab","Tab"),new("Enter","Enter")
 ];
 string activeLayoutPreset="Standard";
 EditorViewMode editorViewMode=EditorViewMode.Editor;
 readonly TextBlock breadcrumb=new(){FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis};
 readonly ComboBox submenuTarget=new(){DisplayMemberPath="Name"};
 readonly Button captureKey=new(){Content="Записать сочетание"},browseArgument=new(){Content="Выбрать…"};
 readonly TabControl propertyTabs=new(){BorderThickness=new Thickness(0)};
 bool capturingHotkey;string hotkeyBeforeCapture;
 Button deleteSubmenuButton;
 readonly WrapPanel editingToolbar=new(){IsEnabled=false};
 readonly TextBlock previewZoomLabel=new(){Text="100%",FontSize=12.5,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0),MinWidth=38,TextAlignment=TextAlignment.Center};
 ScrollViewer previewViewport,sectorInspectorScroll;
 ComboBox canvasMenuPicker,sectorHotkeyBox;
 WrapPanel submenuBreadcrumbBar;
 TextBlock canvasHotkeyText,canvasStatusCount,canvasStatusConflict,sectorHotkeyStatus,inspectorAppearanceSource,inspectorUsageCount;
 Border canvasHotkeyChip,floatingZoomBar,floatingSectorBar,sectorHotkeyConflictBar;
 ContentControl sectorIconPreviewHost;
 Button sectorIconPreviewButton,sectorHotkeyFixBtn,inspectorMoveBack,inspectorMoveNext,inspectorDuplicateBtn,inspectorDeleteBtn,inspectorUsageBtn,sectorCardColorSwatch,sectorCardColorReset;
 TextBlock sectorCardColorLabel;
 Border sectorCardColorSection;
 StackPanel inspectorUsageList;
 Popup inspectorUsagePopup;
 bool syncingCanvasMenu,syncingSectorHotkey;
 string pendingFreeSectorKey;
 double previewZoom=1;

 void RefreshCanvasBackdrop() {
  if(previewViewport!=null)previewViewport.Background=StudioTheme.DotGrid();
 }
 void SetPreviewZoom(double value) {
  previewZoom=Math.Round(Math.Clamp(value,.45,1.5),2);
  preview.LayoutTransform=new ScaleTransform(previewZoom,previewZoom);
  previewZoomLabel.Text=$"{previewZoom:P0}";
  CenterPreviewViewport();
  Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(CenterPreviewViewport));
 }
 internal double ComputeFitZoom() {
  if(previewViewport==null||previewContentBounds is not Rect bounds||bounds.Width<1||bounds.Height<1)return 1.0;
  double vpW=previewViewport.ViewportWidth>16?previewViewport.ViewportWidth:previewViewport.ActualWidth;
  double vpH=previewViewport.ViewportHeight>16?previewViewport.ViewportHeight:previewViewport.ActualHeight;
  if(vpW<32||vpH<32)return 1.0;
  double availW=Math.Max(64,vpW-28);
  double availH=Math.Max(64,vpH-76);
  double contentW=Math.Max(bounds.Width+24,1);
  double contentH=Math.Max(bounds.Height+24,1);
  double fit=Math.Min(availW/contentW,availH/contentH);
  return Math.Round(Math.Clamp(fit,.45,1.5),2);
 }
 internal void FitPreviewToBounds() {
  SetPreviewZoom(ComputeFitZoom());
  if(previewViewport!=null&&previewContentBounds is Rect bounds&&previewZoom>1.01) {
   previewViewport.UpdateLayout();
   double vpW=previewViewport.ViewportWidth>16?previewViewport.ViewportWidth:previewViewport.ActualWidth;
   double vpH=previewViewport.ViewportHeight>16?previewViewport.ViewportHeight:previewViewport.ActualHeight;
   double cx=(bounds.Left+bounds.Width/2)*previewZoom;
   double cy=(bounds.Top+bounds.Height/2)*previewZoom;
   double maxX=Math.Max(0,preview.ActualWidth*previewZoom-vpW);
   double maxY=Math.Max(0,preview.ActualHeight*previewZoom-vpH);
   previewViewport.ScrollToHorizontalOffset(Math.Clamp(cx-vpW/2,0,maxX));
   previewViewport.ScrollToVerticalOffset(Math.Clamp(cy-vpH/2,0,maxY));
  }
 }
 void CenterPreviewViewport() {
  if(previewViewport==null)return;
  if(previewZoom<=1.01) {
   previewViewport.ScrollToHorizontalOffset(0);
   previewViewport.ScrollToVerticalOffset(0);
   return;
  }
  previewViewport.UpdateLayout();
  double vpW=previewViewport.ViewportWidth>16?previewViewport.ViewportWidth:previewViewport.ActualWidth;
  double vpH=previewViewport.ViewportHeight>16?previewViewport.ViewportHeight:previewViewport.ActualHeight;
  double scaledW=preview.ActualWidth*previewZoom,scaledH=preview.ActualHeight*previewZoom;
  double maxX=Math.Max(0,scaledW-vpW),maxY=Math.Max(0,scaledH-vpH);
  double centerX=scaledW/2,centerY=Math.Max(16,(preview.ActualHeight-(preview.ActualHeight>220?54:0))*previewZoom/2);
  double targetX=centerX-vpW/2,targetY=centerY-vpH/2;
  if(selectedPreviewBounds is Rect sel) {
   double sLeft=sel.Left*previewZoom,sTop=sel.Top*previewZoom,sRight=sel.Right*previewZoom,sBottom=sel.Bottom*previewZoom;
   double focusX=(centerX+(sLeft+sRight)/2)/2,focusY=(centerY+(sTop+sBottom)/2)/2;
   targetX=focusX-vpW/2;targetY=focusY-vpH/2;
   const double padX=14,padTop=14,padBottom=58;
   if(sRight+padX>targetX+vpW)targetX=sRight+padX-vpW;
   if(sLeft-padX<targetX)targetX=sLeft-padX;
   if(sBottom+padBottom>targetY+vpH)targetY=sBottom+padBottom-vpH;
   if(sTop-padTop<targetY)targetY=sTop-padTop;
  }
  previewViewport.ScrollToHorizontalOffset(Math.Clamp(targetX,0,maxX));
  previewViewport.ScrollToVerticalOffset(Math.Clamp(targetY,0,maxY));
 }
 void TestMenu()=>ShowMenuPreview(true);
 void PreviewMenu()=>ShowMenuPreview(false);
 void ShowMenuPreview(bool simulate) {
  if(document==null||menus.Current is not MenuChoice selected)throw new InvalidOperationException("Выберите меню для проверки.");
  StudioModalHost.Show(this,new MenuTestWindow(document.Settings,selected.Key,selected.Menu,System.IO.Path.GetDirectoryName(document.FilePath),simulate){Owner=this});
 }
 static UIElement SvgGlyph(string pathData,double size=15,string brushResource="OrbitText") {
  var path=new System.Windows.Shapes.Path{
   Data=Geometry.Parse(pathData),StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
  };
  if(brushResource!=null)path.SetResourceReference(Shape.StrokeProperty,brushResource);
  else path.SetBinding(Shape.StrokeProperty,new Binding("Foreground"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(Button),1)});
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(path);
  return new Viewbox{Width=size,Height=size,Child=canvas,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center};
 }
 static string FormatMenuBreadcrumb(MenuChoice current) {
  if(current==null)return "";
  string keyTitle=current.Key["name"]?.ToString();
  if(string.IsNullOrWhiteSpace(keyTitle))keyTitle=current.Name;
  int menuIndex=SettingsDocument.Array(current.Key,"pieMenus").IndexOf(current.Menu);
  return menuIndex<=0?$"{current.ProfileName}  ›  {keyTitle}":$"{current.ProfileName}  ›  {keyTitle}  ›  {current.Name}";
 }

 void BuildWorkspace() {
  StudioTheme.Apply(this,constrainToWorkArea:false);
  var main=BuildShell();

  // Single-row compact editor header: title + path on left, layout/panels/history/test on right.
  var header=new Grid{MinHeight=74,Margin=new Thickness(0,0,0,10)};
  header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  header.RowDefinitions.Add(new());header.RowDefinitions.Add(new(){Height=GridLength.Auto});DockPanel.SetDock(header,Dock.Top);main.Children.Add(header);
  var headerTools=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  Grid.SetColumn(headerTools,1);header.Children.Add(headerTools);
  var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
  title.Children.Add(new TextBlock{Text="Радиальные меню",FontSize=23,FontWeight=FontWeights.SemiBold});
  breadcrumb.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  breadcrumb.Margin=new Thickness(0,1,0,0);
  title.Children.Add(breadcrumb);
  header.Children.Add(title);

  const double minLeft=145,minRight=232,minPreview=170,dividerWidth=12;
  var columns=new Grid();
  var leftColumn=new ColumnDefinition();
  var rightColumn=new ColumnDefinition();
  columns.ColumnDefinitions.Add(leftColumn);
  columns.ColumnDefinitions.Add(new());
  columns.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=minPreview});
  columns.ColumnDefinitions.Add(new());
  columns.ColumnDefinitions.Add(rightColumn);
  var workspaceScroll=new ScrollViewer{Content=columns,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};main.Children.Add(workspaceScroll);
  columns.MinHeight=180;
  double leftWidth=standardPanels.Left,rightWidth=standardPanels.Right;
  double displayedLeft=0,displayedRight=0;
  bool treeOpen=true,inspectorOpen=true,effectiveTree=true,effectiveInspector=true,peekTree=false,peekInspector=false;
  Border menuCardForSizing=null,inspectorCardForSizing=null;GridSplitter leftDividerForSizing=null,rightDividerForSizing=null;Action refreshPanelLabels=null;
  void SizeWorkspace() {
   double available=workspaceScroll.ActualWidth;
   effectiveTree=treeOpen&&(available>=820||peekTree);
   effectiveInspector=inspectorOpen&&(available>=610||peekInspector);
   menuCardForSizing?.SetCurrentValue(VisibilityProperty,effectiveTree?Visibility.Visible:Visibility.Collapsed);
   inspectorCardForSizing?.SetCurrentValue(VisibilityProperty,effectiveInspector?Visibility.Visible:Visibility.Collapsed);
   leftDividerForSizing?.SetCurrentValue(VisibilityProperty,effectiveTree?Visibility.Visible:Visibility.Collapsed);
   rightDividerForSizing?.SetCurrentValue(VisibilityProperty,effectiveInspector?Visibility.Visible:Visibility.Collapsed);
   bool narrowHeader=available<850;
   Grid.SetColumn(headerTools,narrowHeader?0:1);Grid.SetRow(headerTools,narrowHeader?1:0);Grid.SetColumnSpan(headerTools,narrowHeader?2:1);
   headerTools.HorizontalAlignment=narrowHeader?HorizontalAlignment.Left:HorizontalAlignment.Right;
   breadcrumb.Visibility=available<620?Visibility.Collapsed:Visibility.Visible;
   double leftMin=effectiveTree?minLeft:0,rightMin=effectiveInspector?minRight:0;
   double leftExtra=effectiveTree?leftWidth-minLeft:0,rightExtra=effectiveInspector?rightWidth-minRight:0;
   double leftDivider=effectiveTree?dividerWidth:0,rightDivider=effectiveInspector?dividerWidth:0;
   double minimum=leftMin+rightMin+minPreview+leftDivider+rightDivider;
   double height=workspaceScroll.ActualHeight;
   // Use the arranged viewport, not the last measured extent, to avoid sticky scrollbars after resizing.
   bool vertical=height<columns.MinHeight;
   double viewportWidth=Math.Max(0,available-(vertical?8:0));
   bool horizontal=viewportWidth<minimum;
   workspaceScroll.VerticalScrollBarVisibility=vertical?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
   workspaceScroll.HorizontalScrollBarVisibility=horizontal?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
   double width=Math.Max(minimum,viewportWidth);
   double scale=leftExtra+rightExtra>0?Math.Min(1,(width-minimum)/(leftExtra+rightExtra)):0;
   displayedLeft=leftMin+leftExtra*scale;displayedRight=rightMin+rightExtra*scale;
   leftColumn.MinWidth=leftMin;leftColumn.Width=new GridLength(displayedLeft);
   rightColumn.MinWidth=rightMin;rightColumn.Width=new GridLength(displayedRight);
   columns.ColumnDefinitions[1].Width=new GridLength(leftDivider);
   columns.ColumnDefinitions[3].Width=new GridLength(rightDivider);
   columns.Width=width;
   columns.Height=Math.Max(columns.MinHeight,height-(horizontal?10:0));
   refreshPanelLabels?.Invoke();
  }
  workspaceScroll.SizeChanged+=(_,_)=>{peekTree=peekInspector=false;SizeWorkspace();};
  GridSplitter Divider(int column,string hint){var divider=new GridSplitter{Width=dividerWidth,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,ResizeBehavior=GridResizeBehavior.PreviousAndNext,ResizeDirection=GridResizeDirection.Columns,ToolTip=hint};AutomationProperties.SetName(divider,hint);divider.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='GridSplitter'><Grid Background='Transparent'><Border Width='2' Height='36' CornerRadius='1' Background='{DynamicResource OrbitStroke}'/></Grid></ControlTemplate>");Grid.SetColumn(divider,column);columns.Children.Add(divider);return divider;}
  var leftSplitter=Divider(1,"Изменить ширину профилей и предпросмотра");
  var rightSplitter=Divider(3,"Изменить ширину предпросмотра и настроек");
  leftDividerForSizing=leftSplitter;rightDividerForSizing=rightSplitter;

  // Left navigation tree + sectors card.
  var menuPanel=new DockPanel();var menuCard=Card(menuPanel,"OrbitSurface");menuCard.CornerRadius=new CornerRadius(14);columns.Children.Add(menuCard);menuCardForSizing=menuCard;
  var menuHeader=new TextBlock{Text="П Р О Ф И Л Ь",FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(12,10,12,6),TextWrapping=TextWrapping.Wrap};
  menuHeader.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(menuHeader,Dock.Top);menuPanel.Children.Add(menuHeader);
  var transfer=new WrapPanel{Margin=new Thickness(8,6,8,2)};DockPanel.SetDock(transfer,Dock.Bottom);menuPanel.Children.Add(transfer);
  var exchange=new StackPanel();Command(exchange,"Экспорт меню",ExportMenu);Command(exchange,"Импорт меню",ImportMenu);
  Command(transfer,"+ Меню",CreateRootMenu);
  Dropdown(transfer,"Обмен меню",exchange);

  // Center radial canvas card.
  var center=new DockPanel();var centerCard=Card(center,"OrbitCanvas");centerCard.CornerRadius=new CornerRadius(14);Grid.SetColumn(centerCard,2);columns.Children.Add(centerCard);

  // Compact top bar inside canvas card: responsive menu switcher + hotkey chip and 3 view modes (wraps cleanly when narrow).
  var canvasTopBar=new Grid{Margin=new Thickness(12,10,12,8)};
  canvasTopBar.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  canvasTopBar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  canvasTopBar.RowDefinitions.Add(new(){Height=GridLength.Auto});
  canvasTopBar.RowDefinitions.Add(new(){Height=GridLength.Auto});
  canvasTopBar.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var modeGroup=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  var modeCard=new Border{Child=modeGroup,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
  modeCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  modeCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(modeCard,1);canvasTopBar.Children.Add(modeCard);

  var canvasMenuRow=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  canvasMenuPicker=new ComboBox{DisplayMemberPath="Label",MinWidth=120,MaxWidth=210,MinHeight=30,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,ToolTip="Переключить активное меню"};
  AutomationProperties.SetName(canvasMenuPicker,"Выбор меню");
  canvasMenuPicker.SelectionChanged+=(_,_)=>{
   if(syncingCanvasMenu||canvasMenuPicker.SelectedItem is not CanvasMenuItem chosen)return;
   if(chosen.Index>=0&&chosen.Index<menus.MenuCount)menus.SelectedIndex=chosen.Index;
  };
  canvasMenuRow.Children.Add(canvasMenuPicker);
  canvasHotkeyText=new TextBlock{FontSize=11.5,FontFamily=new FontFamily("Consolas"),VerticalAlignment=VerticalAlignment.Center};
  canvasHotkeyText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  canvasHotkeyChip=new Border{CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),Padding=new Thickness(7,3,7,3),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed,Child=canvasHotkeyText,ToolTip="Горячая клавиша вызова меню"};
  canvasHotkeyChip.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  canvasHotkeyChip.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  canvasMenuRow.Children.Add(canvasHotkeyChip);
  Grid.SetColumn(canvasMenuRow,0);canvasTopBar.Children.Add(canvasMenuRow);
  submenuBreadcrumbBar=new WrapPanel{Margin=new Thickness(0,6,0,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
  Grid.SetRow(submenuBreadcrumbBar,2);Grid.SetColumnSpan(submenuBreadcrumbBar,2);
  canvasTopBar.Children.Add(submenuBreadcrumbBar);
  DockPanel.SetDock(canvasTopBar,Dock.Top);center.Children.Add(canvasTopBar);

  // Compact bottom status line inside canvas card (sector counts + hotkey conflict state).
  var canvasStatusRow=new DockPanel{Margin=new Thickness(12,4,12,8)};
  canvasStatusConflict=new TextBlock{FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,TextTrimming=TextTrimming.CharacterEllipsis,Cursor=Cursors.Hand};
  canvasStatusConflict.MouseLeftButtonUp+=(_,_)=>Guard(ShowHotkeyConflictsDialog);
  DockPanel.SetDock(canvasStatusConflict,Dock.Right);canvasStatusRow.Children.Add(canvasStatusConflict);
  canvasStatusCount=new TextBlock{FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
  canvasStatusCount.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  canvasStatusRow.Children.Add(canvasStatusCount);
  DockPanel.SetDock(canvasStatusRow,Dock.Bottom);center.Children.Add(canvasStatusRow);

  // Expert context line (kept intact for Expert mode).
  var expertContext=new TextBlock {
   Name="ExpertSectorContext",Margin=new Thickness(12,2,12,4),FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis
  };
  expertContext.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var expertBinding=new MultiBinding{StringFormat="{0}  ·  {1}",FallbackValue="Выберите сектор"};
  expertBinding.Bindings.Add(new Binding(nameof(TextBlock.Text)){Source=details});
  expertBinding.Bindings.Add(new Binding("SelectedItem.Name"){Source=action});
  expertContext.SetBinding(TextBlock.TextProperty,expertBinding);
  expertContext.SetBinding(ToolTipProperty,new Binding(nameof(TextBlock.Text)){Source=expertContext});
  DockPanel.SetDock(expertContext,Dock.Bottom);center.Children.Add(expertContext);

  // Sector action tools (used both in dropdown & right-click context menu).
  var sectorTools=new StackPanel();
  Command(sectorTools,"Копировать сектор",()=>Edit(menu=>MenuEditing.Duplicate(menu,SelectedSector())));
  Command(sectorTools,"Удалить сектор",()=>Edit(menu=>MenuEditing.Remove(menu,SelectedSector())));
  Command(sectorTools,"←",()=>MoveSelected(-1)).ToolTip="Переместить выбранный сектор назад";
  Command(sectorTools,"→",()=>MoveSelected(1)).ToolTip="Переместить выбранный сектор вперёд";
  Command(sectorTools,"Перенести или обменять…",EditSectorTransfer);
  Command(sectorTools,"Групповая правка…",OpenGroupSectorEditDialog);
  Command(sectorTools,"+ Подменю",()=>Edit(menu=>MenuEditing.CreateSubmenu(menus.Current.Key,menu,SelectedSector())));
  Command(sectorTools,"Открыть подменю",OpenSelectedSubmenu);
  deleteSubmenuButton=Command(sectorTools,"Удалить подменю",DeleteSubmenu);deleteSubmenuButton.IsEnabled=false;

  var sectorContext=new ContextMenu();
  foreach(var command in sectorTools.Children.OfType<Button>()) {
   var item=new MenuItem{Header=command.ToolTip as string??command.Content};
   item.Click+=(_,_)=>command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   sectorContext.Items.Add(item);
  }
  sectorContext.Opened+=(_,_)=>{
   var buttons=sectorTools.Children.OfType<Button>().ToArray();
   for(int index=0;index<buttons.Length;index++)
    ((MenuItem)sectorContext.Items[index]).IsEnabled=CanUseSectorCommand(buttons[index].Content.ToString());
  };
  sectors.ContextMenu=sectorContext;
  sectors.PreviewMouseRightButtonDown+=(_,eventArgs)=>{
   if(eventArgs.OriginalSource is DependencyObject source&&ItemsControl.ContainerFromElement(sectors,source) is ListBoxItem item)
    item.IsSelected=true;
  };

  // Left tree & sector list split.
  sectors.BorderThickness=new Thickness(0);sectors.Background=System.Windows.Media.Brushes.Transparent;
  ScrollViewer.SetHorizontalScrollBarVisibility(sectors,ScrollBarVisibility.Disabled);
  var sectorRowRoot=new FrameworkElementFactory(typeof(DockPanel));
  var sectorImage=new FrameworkElementFactory(typeof(ContentPresenter));
  sectorImage.SetBinding(ContentPresenter.ContentProperty,new Binding("."){Converter=new SectorImageConverter(this)});
  sectorImage.SetValue(MarginProperty,new Thickness(0,0,11,0));sectorRowRoot.AppendChild(sectorImage);
  var sectorTitle=new FrameworkElementFactory(typeof(TextBlock));sectorTitle.SetBinding(TextBlock.TextProperty,new Binding("Caption"));
  sectorTitle.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);sectorTitle.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  sectorRowRoot.AppendChild(sectorTitle);sectors.ItemTemplate=new DataTemplate{VisualTree=sectorRowRoot};
  sectors.MaxHeight=double.PositiveInfinity;sectors.Margin=new Thickness(8,0,8,6);
  var navigationArea=new Grid();
  const double minTreeHeight=95,minListHeight=70,listDividerHeight=6;
  navigationArea.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star),MinHeight=minTreeHeight});
  navigationArea.RowDefinitions.Add(new(){Height=new GridLength(listDividerHeight)});
  var sectorRow=new RowDefinition{Height=new GridLength(standardPanels.ListHeight),MinHeight=minListHeight};
  navigationArea.RowDefinitions.Add(sectorRow);
  void RefreshWorkspaceTreePalette() {
   var sel=StudioTheme.Brush(StudioColor.Mix(StudioTheme.Palette.Surface,StudioTheme.Palette.Accent,.18));
   sel.Freeze();
   foreach(var host in new ItemsControl[]{menus,sectors}) {
    host.Resources.Remove("OrbitStroke");
    host.Resources["OrbitSelection"]=sel;
   }
  }
  RefreshWorkspaceTreePalette();
  StudioTheme.Changed+=RefreshWorkspaceTreePalette;
  Closed+=(_,_)=>StudioTheme.Changed-=RefreshWorkspaceTreePalette;
  navigationArea.Children.Add(menus);
  var sectorPanel=new DockPanel();
  var sectorHeading=new TextBlock{Text="С Е К Т О Р Ы",FontSize=10.5,Margin=new Thickness(12,6,10,4),FontWeight=FontWeights.SemiBold};
  sectorHeading.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(sectorHeading,Dock.Top);sectorPanel.Children.Add(sectorHeading);sectorPanel.Children.Add(sectors);
  Grid.SetRow(sectorPanel,2);navigationArea.Children.Add(sectorPanel);
  var listDivider=new GridSplitter{Height=listDividerHeight,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,
   ResizeDirection=GridResizeDirection.Rows,ResizeBehavior=GridResizeBehavior.PreviousAndNext,ToolTip="Изменить высоту дерева меню и списка секторов"};
  listDivider.SetResourceReference(BackgroundProperty,"OrbitStroke");listDivider.Opacity=.55;
  Grid.SetRow(listDivider,1);navigationArea.Children.Add(listDivider);menuPanel.Children.Add(navigationArea);
  double requestedListHeight=standardPanels.ListHeight,displayedListHeight=requestedListHeight;
  void SizeSectorList() {
   double remaining=menuPanel.ActualHeight-menuHeader.ActualHeight-transfer.ActualHeight-
    menuHeader.Margin.Top-menuHeader.Margin.Bottom-transfer.Margin.Top-transfer.Margin.Bottom-minTreeHeight-listDividerHeight;
   displayedListHeight=Math.Min(requestedListHeight,Math.Max(minListHeight,remaining));
   sectorRow.Height=new GridLength(displayedListHeight);
  }
  menuPanel.SizeChanged+=(_,_)=>SizeSectorList();
  menuHeader.SizeChanged+=(_,_)=>SizeSectorList();
  transfer.SizeChanged+=(_,_)=>SizeSectorList();

  // Canvas stage with floating bottom-left zoom pill and bottom-right sector pill.
  previewViewport=new ScrollViewer{Content=preview,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  RefreshCanvasBackdrop();
  previewViewport.SizeChanged+=(_,_)=>{
   preview.Width=Math.Max(16,previewViewport.ActualWidth-SystemParameters.VerticalScrollBarWidth);
   preview.Height=Math.Max(16,previewViewport.ActualHeight-SystemParameters.HorizontalScrollBarHeight);
   if(previewZoom>1.01)CenterPreviewViewport();
  };
  var listView=new ListBox{ItemTemplate=sectors.ItemTemplate,BorderThickness=new Thickness(0),Margin=new Thickness(12,0,12,56),Visibility=Visibility.Collapsed};
  listView.SetBinding(ItemsControl.ItemsSourceProperty,new Binding("ItemsSource"){Source=sectors});
  listView.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty,new Binding("SelectedIndex"){Source=sectors,Mode=BindingMode.TwoWay});

  var zoomRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var zoomOut=Command(zoomRow,"−",()=>SetPreviewZoom(previewZoom-.1));
  zoomOut.SetResourceReference(StyleProperty,"OrbitGhostButton");zoomOut.MinWidth=28;zoomOut.MinHeight=28;zoomOut.Padding=new Thickness(6,2,6,2);zoomOut.Margin=new Thickness(0);
  zoomOut.ToolTip="Уменьшить масштаб";AutomationProperties.SetName(zoomOut,"Уменьшить масштаб");
  zoomRow.Children.Add(previewZoomLabel);
  var zoomIn=Command(zoomRow,"+",()=>SetPreviewZoom(previewZoom+.1));
  zoomIn.SetResourceReference(StyleProperty,"OrbitGhostButton");zoomIn.MinWidth=28;zoomIn.MinHeight=28;zoomIn.Padding=new Thickness(6,2,6,2);zoomIn.Margin=new Thickness(0,0,2,0);
  zoomIn.ToolTip="Увеличить масштаб";AutomationProperties.SetName(zoomIn,"Увеличить масштаб");
  var zoomSep=new Border{Width=1,Height=16,Margin=new Thickness(3,0,4,0),VerticalAlignment=VerticalAlignment.Center};
  zoomSep.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");zoomRow.Children.Add(zoomSep);
  var fitBtn=Command(zoomRow,"",FitPreviewToBounds);
  fitBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");fitBtn.MinWidth=28;fitBtn.MinHeight=28;fitBtn.Padding=new Thickness(6,2,6,2);fitBtn.Margin=new Thickness(0,0,2,0);
  fitBtn.Content=SvgGlyph("M4 9 V4 H9 M15 4 H20 V9 M20 15 V20 H15 M9 20 H4 V15",14,null);
  fitBtn.ToolTip="Подогнать масштаб под все видимые секторы";
  AutomationProperties.SetName(fitBtn,"Подогнать");
  var resetZoomBtn=Command(zoomRow,"100%",()=>SetPreviewZoom(1));
  resetZoomBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");resetZoomBtn.MinWidth=38;resetZoomBtn.MinHeight=28;resetZoomBtn.Padding=new Thickness(6,2,6,2);resetZoomBtn.Margin=new Thickness(0);resetZoomBtn.FontSize=11.5;
  resetZoomBtn.ToolTip="Сбросить масштаб до 100%";
  AutomationProperties.SetName(resetZoomBtn,"Сбросить масштаб 100%");
  floatingZoomBar=new Border{
   Child=zoomRow,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Padding=new Thickness(4,3,4,3),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(12,0,0,10)
  };
  floatingZoomBar.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  floatingZoomBar.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  floatingZoomBar.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=editingToolbar});
  Panel.SetZIndex(floatingZoomBar,10);

  editingToolbar.Margin=new Thickness(0);
  var addSectorBtn=Command(editingToolbar,"+ Сектор",()=>Edit(menu=>MenuEditing.Add(menu)));
  addSectorBtn.Margin=new Thickness(0,0,4,0);addSectorBtn.MinHeight=28;addSectorBtn.Padding=new Thickness(10,4,10,4);
  var sectorMenuBtn=Dropdown(editingToolbar,"Сектор ⌄",sectorTools,"Сектор");
  sectorMenuBtn.Margin=new Thickness(0);sectorMenuBtn.MinHeight=28;sectorMenuBtn.Padding=new Thickness(9,4,9,4);
  sectorMenuBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  floatingSectorBar=new Border{
   Child=editingToolbar,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Padding=new Thickness(4,3,4,3),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,12,10)
  };
  floatingSectorBar.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  floatingSectorBar.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Panel.SetZIndex(floatingSectorBar,10);

  var modeEditBtn=Command(modeGroup,"Редактор",null);
  var modePreviewBtn=Command(modeGroup,"Просмотр",null);
  var modeListBtn=Command(modeGroup,"Список",null);
  foreach(var btn in new[]{modeEditBtn,modePreviewBtn,modeListBtn})btn.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
  void SetCenterMode(EditorViewMode nextMode) {
   editorViewMode=nextMode;
   bool isList=nextMode==EditorViewMode.List;
   editorCanvasGuides=nextMode==EditorViewMode.Editor;
   previewViewport.Visibility=isList?Visibility.Collapsed:Visibility.Visible;
   listView.Visibility=isList?Visibility.Visible:Visibility.Collapsed;
   floatingZoomBar.Visibility=isList?Visibility.Collapsed:Visibility.Visible;
   modeEditBtn.Tag=nextMode==EditorViewMode.Editor?"Active":null;
   modePreviewBtn.Tag=nextMode==EditorViewMode.Preview?"Active":null;
   modeListBtn.Tag=nextMode==EditorViewMode.List?"Active":null;
   if(!isList)DrawPreview();
  }
  modeEditBtn.Click+=(_,_)=>SetCenterMode(EditorViewMode.Editor);
  modePreviewBtn.Click+=(_,_)=>SetCenterMode(EditorViewMode.Preview);
  modeListBtn.Click+=(_,_)=>SetCenterMode(EditorViewMode.List);
  SetCenterMode(EditorViewMode.Editor);

  var centerStage=new Grid();
  centerStage.Children.Add(previewViewport);
  centerStage.Children.Add(listView);
  var bottomOverlay=new Grid{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(12,0,12,10)};
  bottomOverlay.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  bottomOverlay.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  bottomOverlay.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  bottomOverlay.RowDefinitions.Add(new(){Height=GridLength.Auto});
  bottomOverlay.RowDefinitions.Add(new(){Height=GridLength.Auto});
  floatingZoomBar.Margin=new Thickness(0);floatingZoomBar.HorizontalAlignment=HorizontalAlignment.Left;
  floatingSectorBar.Margin=new Thickness(0);floatingSectorBar.HorizontalAlignment=HorizontalAlignment.Right;
  Grid.SetColumn(floatingZoomBar,0);Grid.SetColumn(floatingSectorBar,2);
  bottomOverlay.Children.Add(floatingZoomBar);
  bottomOverlay.Children.Add(floatingSectorBar);
  Panel.SetZIndex(bottomOverlay,10);
  centerStage.Children.Add(bottomOverlay);
  centerCard.SizeChanged+=(_,e)=>{
   bool narrowTop=e.NewSize.Width<470;
   Grid.SetRow(modeCard,narrowTop?1:0);
   Grid.SetColumn(modeCard,narrowTop?0:1);
   Grid.SetColumnSpan(modeCard,narrowTop?2:1);
   Grid.SetColumnSpan(canvasMenuRow,narrowTop?2:1);
   modeCard.HorizontalAlignment=narrowTop?HorizontalAlignment.Left:HorizontalAlignment.Right;
   modeCard.Margin=narrowTop?new Thickness(0,6,0,0):new Thickness(8,0,0,0);
   foreach(var b in new[]{modeEditBtn,modePreviewBtn,modeListBtn})b.Padding=narrowTop?new Thickness(7,3,7,3):new Thickness(11,4,11,4);
   bool narrowBottom=e.NewSize.Width<380;
   Grid.SetRow(floatingSectorBar,narrowBottom?1:0);
   Grid.SetColumn(floatingSectorBar,narrowBottom?0:2);
   Grid.SetColumnSpan(floatingSectorBar,narrowBottom?3:1);
   Grid.SetColumnSpan(floatingZoomBar,narrowBottom?3:1);
   floatingSectorBar.HorizontalAlignment=narrowBottom?HorizontalAlignment.Left:HorizontalAlignment.Right;
   floatingSectorBar.Margin=narrowBottom?new Thickness(0,6,0,0):new Thickness(0);
  };
  center.Children.Add(centerStage);

  // Restore / save Adobe-style workspace presets (Studio.layout.json).
  string previousLayout=System.IO.Path.Combine(AppContext.BaseDirectory,"Studio.layout.json");
  string portableSettingsDir=System.IO.Path.Combine(AppContext.BaseDirectory,"Settings");
  string layoutPath=System.IO.Path.Combine(Environment.GetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT")
   ??Environment.GetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT")
   ??(System.IO.Directory.Exists(portableSettingsDir)?portableSettingsDir:AppContext.BaseDirectory),"Studio.layout.json");
  JsonObject savedLayout=null;
  var userPresets=new Dictionary<string,EditorPanels>(StringComparer.OrdinalIgnoreCase);
  var workingOverrides=new Dictionary<string,EditorPanels>(StringComparer.OrdinalIgnoreCase);
  static EditorPanels BuiltInDefault(string name)=>
   BuiltInLayoutPresets.FirstOrDefault(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase)).Panels??standardPanels;
  EditorPanels BaselinePanels(string name)=>
   BuiltInPresetNames.Contains(name)?BuiltInDefault(name):userPresets.TryGetValue(name,out var saved)?saved:standardPanels;
  EditorPanels ActivePanels()=>
   workingOverrides.TryGetValue(activeLayoutPreset,out var modified)?modified:BaselinePanels(activeLayoutPreset);
  static bool PanelsEqual(EditorPanels a,EditorPanels b)=>
   Math.Abs(a.Left-b.Left)<.5&&Math.Abs(a.Right-b.Right)<.5&&Math.Abs(a.ListHeight-b.ListHeight)<.5&&
   a.TreeOpen==b.TreeOpen&&a.InspectorOpen==b.InspectorOpen;
  bool IsPresetModified(string name)=>
   workingOverrides.TryGetValue(name,out var modified)&&!PanelsEqual(modified,BaselinePanels(name));
  static EditorPanels ReadPanelsObj(JsonObject obj,EditorPanels fallback) {
   double ReadSize(string field,double fb,double min,double max)=>
    obj[field] is JsonValue value&&value.TryGetValue<double>(out var number)&&double.IsFinite(number)?Math.Clamp(number,min,max):fb;
   bool ReadVisibility(string field,bool fb)=>obj[field] is JsonValue value&&value.TryGetValue<bool>(out var open)?open:fb;
   return new(ReadSize("left",fallback.Left,minLeft,1200),ReadSize("right",fallback.Right,minRight,1200),
    ReadSize("list",fallback.ListHeight,minListHeight,600),ReadVisibility("treeOpen",fallback.TreeOpen),
    ReadVisibility("inspectorOpen",fallback.InspectorOpen),ReadSize("zoom",fallback.Zoom,.6,1.5));
  }
  static JsonObject WritePanelsObj(EditorPanels p)=>new() {
   ["left"]=Math.Round(p.Left,1),["right"]=Math.Round(p.Right,1),["list"]=Math.Round(p.ListHeight,1),
   ["treeOpen"]=p.TreeOpen,["inspectorOpen"]=p.InspectorOpen,["zoom"]=Math.Round(p.Zoom,2)
  };
  JsonObject CurrentLayout() {
   var live=ActivePanels() with {Zoom=previewZoom};
   var obj=new JsonObject {
    ["activePreset"]=activeLayoutPreset,["mode"]=activeLayoutPreset,
    ["left"]=live.Left,["right"]=live.Right,["list"]=live.ListHeight,
    ["treeOpen"]=live.TreeOpen,["inspectorOpen"]=live.InspectorOpen,["zoom"]=previewZoom
   };
   var userNode=new JsonObject();
   foreach(var (name,panels) in userPresets)userNode[name]=WritePanelsObj(panels);
   obj["userPresets"]=userNode;
   var workNode=new JsonObject();
   foreach(var (name,panels) in workingOverrides)if(!PanelsEqual(panels,BaselinePanels(name)))workNode[name]=WritePanelsObj(panels);
   obj["working"]=workNode;
   return obj;
  }
  bool customLayoutRoot=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT"))||
   !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT"));
  try {
   string source=System.IO.File.Exists(layoutPath)||customLayoutRoot?layoutPath:previousLayout;
   if(System.IO.File.Exists(source)&&JsonNode.Parse(System.IO.File.ReadAllText(source)) is JsonObject saved) {
    if(saved["userPresets"] is JsonObject savedUsers) {
     foreach(var kv in savedUsers) {
      if(!string.IsNullOrWhiteSpace(kv.Key)&&!BuiltInPresetNames.Contains(kv.Key)&&kv.Value is JsonObject po)
       userPresets[kv.Key.Trim()]=ReadPanelsObj(po,standardPanels);
     }
    }
    if(saved["working"] is JsonObject savedWork) {
     foreach(var kv in savedWork) {
      if(kv.Value is JsonObject wo) {
       string mappedKey=string.Equals(kv.Key,"Focus",StringComparison.OrdinalIgnoreCase)?"Comfort":kv.Key;
       workingOverrides[mappedKey]=ReadPanelsObj(wo,BaselinePanels(mappedKey));
      }
     }
    }
    var legacyPanels=ReadPanelsObj(saved,standardPanels);
    string rawMode=saved["activePreset"]?.ToString()??saved["mode"]?.ToString();
    if(string.Equals(rawMode,"Focus",StringComparison.OrdinalIgnoreCase))rawMode="Comfort";
    if(string.Equals(rawMode,"Custom",StringComparison.OrdinalIgnoreCase)) {
     if(!userPresets.ContainsKey("Custom"))userPresets["Custom"]=legacyPanels;
     activeLayoutPreset="Custom";
    } else if(!string.IsNullOrWhiteSpace(rawMode)&&(BuiltInPresetNames.Contains(rawMode)||userPresets.ContainsKey(rawMode))) {
     activeLayoutPreset=BuiltInLayoutPresets.FirstOrDefault(p=>string.Equals(p.Name,rawMode,StringComparison.OrdinalIgnoreCase)).Name
      ??userPresets.Keys.First(k=>string.Equals(k,rawMode,StringComparison.OrdinalIgnoreCase));
     if(saved["working"]==null&&!PanelsEqual(legacyPanels,BaselinePanels(activeLayoutPreset)))
      workingOverrides[activeLayoutPreset]=legacyPanels;
    } else if(!PanelsEqual(legacyPanels,standardPanels)) {
     userPresets["Custom"]=legacyPanels;
     activeLayoutPreset="Custom";
    } else {
     activeLayoutPreset="Standard";
    }
    SetPreviewZoom(legacyPanels.Zoom);
    savedLayout=saved;
   }
  } catch(Exception error)when(error is System.IO.IOException or System.UnauthorizedAccessException or System.Text.Json.JsonException){}
  var initialLayout=CurrentLayout();
  void PersistLayoutNow() {
   try {
    var layout=CurrentLayout();
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(layoutPath)));
    var next=savedLayout??new JsonObject();
    foreach(var field in layout)next[field.Key]=field.Value?.DeepClone();
    WorkspaceDocument.WriteAtomic(layoutPath,next);
    savedLayout=next;
    initialLayout=(JsonObject)layout.DeepClone();
   } catch(Exception error)when(error is System.IO.IOException or System.UnauthorizedAccessException){}
  }
  Closed+=(_,_)=>{
   var layout=CurrentLayout();
   if(System.IO.File.Exists(layoutPath)&&JsonNode.DeepEquals(initialLayout,layout))return;
   PersistLayoutNow();
  };

  // Right inspector card (no redundant "Инспектор" heading above tabs).
  var right=new DockPanel();var inspectorCard=Card(right,"OrbitSurface");inspectorCard.CornerRadius=new CornerRadius(14);Grid.SetColumn(inspectorCard,4);columns.Children.Add(inspectorCard);

  // Header controls: Adobe-style workspace preset picker, reset button, save/manage menu, panel toggles, undo/redo, safe test menu.
  var layoutPicker=new ComboBox{MinWidth=118,MinHeight=32,Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center,ToolTip="Профиль компоновки окон (можно изменять размеры перетаскиванием разделителей)"};
  AutomationProperties.SetName(layoutPicker,"Компоновка редактора");
  headerTools.Children.Add(layoutPicker);

  bool syncingLayoutPicker=false;
  Button resetLayoutBtn=null,manageLayoutBtn=null;
  var layoutManagePanel=new StackPanel{MinWidth=225};
  Button saveNewPresetItem=null,updatePresetItem=null,resetPresetMenuItem=null,deletePresetItem=null;
  Action refreshLayoutPicker=null;
  Action applyLayoutAction=null;

  void UpdateWorkingPanels(Func<EditorPanels,EditorPanels> mutator) {
   var next=mutator(ActivePanels());
   if(PanelsEqual(next,BaselinePanels(activeLayoutPreset)))workingOverrides.Remove(activeLayoutPreset);
   else workingOverrides[activeLayoutPreset]=next;
   refreshLayoutPicker?.Invoke();
  }

  void ResetActivePreset() {
   workingOverrides.Remove(activeLayoutPreset);
   applyLayoutAction?.Invoke();
   PersistLayoutNow();
   status.Text=$"Профиль «{activeLayoutPreset}» сброшен к значениям по умолчанию.";
  }

  void SaveAsNewLayoutPreset() {
   var dialog=CatalogWindow("Сохранить профиль компоновки",430,235);
   StudioTheme.Apply(dialog);
   var panel=new StackPanel{Margin=new Thickness(20)};
   dialog.Content=panel;
   panel.Children.Add(new TextBlock{Text="Новый профиль компоновки",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
   var hint=new TextBlock{Text="Сохранит текущие ширины панелей, высоту списка секторов, их видимость и масштаб. Встроенные профили останутся неизменными.",FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
   hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   panel.Children.Add(hint);
   var nameBox=new TextBox{Text=""};
   StudioV31Theme.SetHint(nameBox,"Например: Монитор 2K или Компактный");
   AutomationProperties.SetName(nameBox,"Название нового пресета компоновки");
   panel.Children.Add(nameBox);
   var err=new TextBlock{FontSize=12,Margin=new Thickness(0,6,0,0),Visibility=Visibility.Collapsed};
   err.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
   panel.Children.Add(err);
   var btns=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
   Command(btns,"Отмена",()=>StudioModalHost.Close(dialog,false)).IsCancel=true;
   var saveBtn=Command(btns,"Сохранить",()=>{
    string name=nameBox.Text.Trim();
    if(string.IsNullOrWhiteSpace(name)){err.Text="Введите название пресета.";err.Visibility=Visibility.Visible;return;}
    if(BuiltInPresetNames.Contains(name)){err.Text="Встроенные профили (Standard, Compact, Comfort, Expert) нельзя перезаписывать. Выберите другое имя.";err.Visibility=Visibility.Visible;return;}
    if(name.Length>40){err.Text="Название должно быть не длиннее 40 символов.";err.Visibility=Visibility.Visible;return;}
    var snapshot=new EditorPanels(leftWidth,rightWidth,requestedListHeight,treeOpen,inspectorOpen,previewZoom);
    userPresets[name]=snapshot;
    workingOverrides.Remove(name);
    activeLayoutPreset=name;
    refreshLayoutPicker?.Invoke();
    PersistLayoutNow();
    status.Text=$"Профиль компоновки «{name}» сохранён.";
    StudioModalHost.Close(dialog,true);
   });
   saveBtn.IsDefault=true;
   saveBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   panel.Children.Add(btns);
   nameBox.Loaded+=(_,_)=>nameBox.Focus();
   StudioModalHost.Show(this,dialog);
  }

  void UpdateCurrentUserPreset() {
   if(BuiltInPresetNames.Contains(activeLayoutPreset))return;
   userPresets[activeLayoutPreset]=new EditorPanels(leftWidth,rightWidth,requestedListHeight,treeOpen,inspectorOpen,previewZoom);
   workingOverrides.Remove(activeLayoutPreset);
   refreshLayoutPicker?.Invoke();
   PersistLayoutNow();
   status.Text=$"Изменения сохранены в профиль «{activeLayoutPreset}».";
  }

  void DeleteCurrentUserPreset() {
   if(BuiltInPresetNames.Contains(activeLayoutPreset))return;
   string removed=activeLayoutPreset;
   userPresets.Remove(removed);
   workingOverrides.Remove(removed);
   activeLayoutPreset="Standard";
   applyLayoutAction?.Invoke();
   PersistLayoutNow();
   status.Text=$"Пользовательский профиль «{removed}» удалён.";
  }

  resetLayoutBtn=Command(headerTools,"",ResetActivePreset);
  resetLayoutBtn.SetResourceReference(StyleProperty,"OrbitIconButton");
  resetLayoutBtn.Content=SvgGlyph("M3 12 A9 9 0 1 0 6 5.6 L3 8 M3 3 V8 H8",14,null);
  resetLayoutBtn.Margin=new Thickness(0,0,4,0);
  resetLayoutBtn.ToolTip="Сбросить профиль компоновки к значениям по умолчанию";
  AutomationProperties.SetName(resetLayoutBtn,"Сбросить профиль");

  saveNewPresetItem=Command(layoutManagePanel,"Сохранить как новый пресет…",SaveAsNewLayoutPreset);
  updatePresetItem=Command(layoutManagePanel,"Обновить текущий пресет",UpdateCurrentUserPreset);
  resetPresetMenuItem=Command(layoutManagePanel,"Сбросить профиль по умолчанию",ResetActivePreset);
  deletePresetItem=Command(layoutManagePanel,"Удалить пресет",DeleteCurrentUserPreset);
  deletePresetItem.SetResourceReference(StyleProperty,"OrbitDangerButton");
  foreach(var item in new[]{saveNewPresetItem,updatePresetItem,resetPresetMenuItem,deletePresetItem}) {
   item.HorizontalAlignment=HorizontalAlignment.Stretch;item.Margin=new Thickness(0,0,0,4);
  }
  manageLayoutBtn=Dropdown(headerTools,"",layoutManagePanel,"Управление пресетами компоновки");
  manageLayoutBtn.SetResourceReference(StyleProperty,"OrbitIconButton");
  manageLayoutBtn.Content=SvgGlyph("M12 5 V19 M5 12 H19",14,null);
  manageLayoutBtn.Margin=new Thickness(0,0,6,0);
  manageLayoutBtn.ToolTip="Сохранить как новый пресет или управлять профилями компоновки";

  refreshLayoutPicker=()=>{
   syncingLayoutPicker=true;
   try {
    var list=new List<LayoutPresetItem>();
    foreach(var p in BuiltInLayoutPresets)
     list.Add(new(p.Name,true,IsPresetModified(p.Name)));
    foreach(var name in userPresets.Keys.OrderBy(k=>k,StringComparer.CurrentCultureIgnoreCase))
     list.Add(new(name,false,IsPresetModified(name)));
    layoutPicker.ItemsSource=list;
    layoutPicker.SelectedItem=list.FirstOrDefault(i=>string.Equals(i.Name,activeLayoutPreset,StringComparison.OrdinalIgnoreCase))??list[0];
    bool isBuiltIn=BuiltInPresetNames.Contains(activeLayoutPreset);
    bool modified=IsPresetModified(activeLayoutPreset);
    resetLayoutBtn.IsEnabled=modified;
    resetLayoutBtn.ToolTip=modified
     ?$"Сбросить «{activeLayoutPreset}» к значениям по умолчанию"
     :$"Профиль «{activeLayoutPreset}» соответствует исходным настройкам";
    updatePresetItem.IsEnabled=!isBuiltIn&&modified;
    updatePresetItem.Content=isBuiltIn?"Встроенный профиль нельзя перезаписать":$"Обновить «{activeLayoutPreset}»";
    resetPresetMenuItem.IsEnabled=modified;
    deletePresetItem.IsEnabled=!isBuiltIn;
    deletePresetItem.Visibility=isBuiltIn?Visibility.Collapsed:Visibility.Visible;
   } finally {syncingLayoutPicker=false;}
  };

  var panelOffsets=new Dictionary<Border,(ScrollViewer View,double Left,double Top)[]>();
  static IEnumerable<ScrollViewer> ScrollViews(DependencyObject node) {
   if(node is ScrollViewer view)yield return view;
   for(int index=0;index<VisualTreeHelper.GetChildrenCount(node);index++)
    foreach(var child in ScrollViews(VisualTreeHelper.GetChild(node,index)))yield return child;
  }
  void RememberOffsets(Border panel)=>panelOffsets[panel]=ScrollViews(panel).Select(view=>(view,view.HorizontalOffset,view.VerticalOffset)).ToArray();
  void RestoreOffsets(Border panel) {
   if(!panelOffsets.Remove(panel,out var offsets))return;
   Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
    if(panel.Visibility!=Visibility.Visible)return;
    foreach(var (view,left,top) in offsets){view.ScrollToHorizontalOffset(left);view.ScrollToVerticalOffset(top);}
   }));
  }
  Button toggleTree=null,toggleInspector=null;
  toggleTree=Command(headerTools,"",()=>{peekTree=!effectiveTree;SetPanels(!effectiveTree,inspectorOpen,true);});
  toggleTree.SetResourceReference(StyleProperty,"OrbitIconButton");
  toggleTree.Content=SvgGlyph("M3 5 H21 V19 H3 Z M9 5 V19",15,null);
  toggleTree.Margin=new Thickness(0,0,4,0);
  toggleTree.ToolTip="Профили и меню · Ctrl+Shift+F1";

  toggleInspector=Command(headerTools,"",()=>{peekInspector=!effectiveInspector;SetPanels(treeOpen,!effectiveInspector,true);});
  toggleInspector.SetResourceReference(StyleProperty,"OrbitIconButton");
  toggleInspector.Content=SvgGlyph("M3 5 H21 V19 H3 Z M15 5 V19",15,null);
  toggleInspector.Margin=new Thickness(0,0,8,0);
  toggleInspector.ToolTip="Инспектор · Ctrl+Shift+F2";

  var headerSep=new Border{Width=1,Height=20,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
  headerSep.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  headerTools.Children.Add(headerSep);

  var undo=Command(headerTools,"↶",()=>RestoreHistory(false));
  undo.SetResourceReference(StyleProperty,"OrbitIconButton");
  undo.Margin=new Thickness(0,0,4,0);undo.ToolTip="Отменить · Ctrl+Z";
  AutomationProperties.SetName(undo,"Отменить");

  var redo=Command(headerTools,"↷",()=>RestoreHistory(true));
  redo.SetResourceReference(StyleProperty,"OrbitIconButton");
  redo.Margin=new Thickness(0,0,8,0);redo.ToolTip="Повторить · Ctrl+Y";
  AutomationProperties.SetName(redo,"Повторить");

  var testMenuBtn=Command(headerTools,"",TestMenu);
  testMenuBtn.Content=InlineIconButtonContent("M7 5 L19 12 L7 19 Z","Тест меню");
  testMenuBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  testMenuBtn.Margin=new Thickness(0);testMenuBtn.Padding=new Thickness(12,6,12,6);
  testMenuBtn.ToolTip="Безопасная симуляция меню без выполнения команд (Esc — выход)";
  AutomationProperties.SetName(testMenuBtn,"Тест меню");
  testMenuBtn.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=editingToolbar});

  refreshPanelLabels=()=>{
   toggleTree.Tag=effectiveTree?"Active":null;
   toggleInspector.Tag=effectiveInspector?"Active":null;
   string treeName=effectiveTree?"Скрыть дерево меню":"Показать дерево меню";
   string inspName=effectiveInspector?"Скрыть инспектор":"Показать инспектор";
   AutomationProperties.SetName(toggleTree,treeName);
   AutomationProperties.SetName(toggleInspector,inspName);
   toggleTree.ToolTip=treeName+" · Ctrl+Shift+F1";
   toggleInspector.ToolTip=inspName+" · Ctrl+Shift+F2";
  };
  void SetPanels(bool showTree,bool showInspector,bool userAction) {
   if(treeOpen!=showTree) {
    if(showTree)RestoreOffsets(menuCard);else RememberOffsets(menuCard);
   }
   if(inspectorOpen!=showInspector) {
    if(showInspector)RestoreOffsets(inspectorCard);else RememberOffsets(inspectorCard);
   }
   treeOpen=showTree;inspectorOpen=showInspector;
   if(!userAction)peekTree=peekInspector=false;
   if(userAction)
    UpdateWorkingPanels(p=>p with {TreeOpen=treeOpen,InspectorOpen=inspectorOpen});
   RefreshPanels();
  }
  void RefreshPanels() {
   inspectorCardForSizing=inspectorCard;
   menuCard.Visibility=leftSplitter.Visibility=treeOpen?Visibility.Visible:Visibility.Collapsed;
   inspectorCard.Visibility=rightSplitter.Visibility=inspectorOpen?Visibility.Visible:Visibility.Collapsed;
   SizeWorkspace();
  }
  void ApplyLayout() {
   var panels=ActivePanels();
   leftWidth=panels.Left;rightWidth=panels.Right;
   requestedListHeight=panels.ListHeight;
   SizeSectorList();
   // Adobe-style workspaces: splitters are always adjustable in every preset.
   leftSplitter.IsEnabled=rightSplitter.IsEnabled=listDivider.IsEnabled=true;
   bool isExpert=string.Equals(activeLayoutPreset,"Expert",StringComparison.OrdinalIgnoreCase);
   bool dense=isExpert||string.Equals(activeLayoutPreset,"Compact",StringComparison.OrdinalIgnoreCase);
   expertContext.Visibility=isExpert?Visibility.Visible:Visibility.Collapsed;
   header.Margin=new Thickness(0,0,0,dense?6:10);
   menuHeader.Margin=dense?new Thickness(10,8,10,4):new Thickness(12,10,12,6);
   canvasTopBar.Margin=dense?new Thickness(10,7,10,5):new Thickness(12,10,12,8);
   SetPanels(panels.TreeOpen,panels.InspectorOpen,false);
   refreshLayoutPicker?.Invoke();
   refreshEditorRail();
  }
  applyLayoutAction=ApplyLayout;
  // Save the requested dimensions separately from the widths squeezed into a narrow viewport.
  void SaveWidth(ColumnDefinition column,bool left) {
   double width=column.Width.Value;
   if(Math.Abs(width-(left?displayedLeft:displayedRight))<.01)return;
   if(left) {displayedLeft=width;leftWidth=Math.Clamp(width,minLeft,1200);UpdateWorkingPanels(p=>p with {Left=leftWidth});}
   else {displayedRight=width;rightWidth=Math.Clamp(width,minRight,1200);UpdateWorkingPanels(p=>p with {Right=rightWidth});}
  }
  void TrackResize(GridSplitter splitter,Action remember) {
   splitter.DragCompleted+=(_,e)=>{if(splitter.IsEnabled&&!e.Canceled)remember();};
   splitter.KeyUp+=(_,e)=>{if(splitter.IsEnabled&&e.Key is Key.Left or Key.Right or Key.Up or Key.Down)remember();};
  }
  TrackResize(leftSplitter,()=>SaveWidth(leftColumn,true));
  TrackResize(rightSplitter,()=>SaveWidth(rightColumn,false));
  TrackResize(listDivider,()=>{
   if(Math.Abs(sectorRow.Height.Value-displayedListHeight)<.01)return;
   displayedListHeight=sectorRow.Height.Value;
   requestedListHeight=Math.Clamp(displayedListHeight,minListHeight,600);
   UpdateWorkingPanels(p=>p with {ListHeight=requestedListHeight});
  });
  layoutPicker.SelectionChanged+=(_,_)=>{
   if(syncingLayoutPicker||layoutPicker.SelectedItem is not LayoutPresetItem selected)return;
   if(string.Equals(selected.Name,activeLayoutPreset,StringComparison.OrdinalIgnoreCase))return;
   activeLayoutPreset=selected.Name;
   ApplyLayout();
  };
  PreviewKeyDown+=(_,e)=>{
   if(currentPage!=StudioPage.Menus||capturingHotkey||Keyboard.Modifiers!=(ModifierKeys.Control|ModifierKeys.Shift))return;
   if(e.Key==Key.F1){e.Handled=true;peekTree=!effectiveTree;SetPanels(!effectiveTree,inspectorOpen,true);toggleTree.Focus();}
   if(e.Key==Key.F2){e.Handled=true;peekInspector=!effectiveInspector;SetPanels(treeOpen,!effectiveInspector,true);toggleInspector.Focus();}
  };
  ApplyLayout();

  // Docked inspector footer bar for quick sector actions (reorder, duplicate, delete).
  var inspectorFooterBar=new Border{BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(10,7,10,7)};
  inspectorFooterBar.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var footerDock=new DockPanel();
  inspectorDeleteBtn=Command(footerDock,"",()=>Edit(menu=>MenuEditing.Remove(menu,SelectedSector())));
  inspectorDeleteBtn.SetResourceReference(StyleProperty,"OrbitDangerButton");
  inspectorDeleteBtn.Content=SvgGlyph("M4 7 H20 M9 7 V4 H15 V7 M7 7 L8 20 H16 L17 7",14,null);
  inspectorDeleteBtn.MinWidth=30;inspectorDeleteBtn.MinHeight=30;inspectorDeleteBtn.Padding=new Thickness(6);inspectorDeleteBtn.Margin=new Thickness(0);
  inspectorDeleteBtn.ToolTip="Удалить выбранный сектор";
  AutomationProperties.SetName(inspectorDeleteBtn,"Удалить сектор");
  DockPanel.SetDock(inspectorDeleteBtn,Dock.Right);
  var footerLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  inspectorMoveBack=Command(footerLeft,"‹",()=>MoveSelected(-1));
  inspectorMoveBack.SetResourceReference(StyleProperty,"OrbitGhostButton");inspectorMoveBack.MinWidth=28;inspectorMoveBack.MinHeight=28;inspectorMoveBack.Padding=new Thickness(6,2,6,2);inspectorMoveBack.Margin=new Thickness(0,0,2,0);
  inspectorMoveBack.ToolTip="Переместить сектор назад";AutomationProperties.SetName(inspectorMoveBack,"Переместить сектор назад");
  inspectorMoveNext=Command(footerLeft,"›",()=>MoveSelected(1));
  inspectorMoveNext.SetResourceReference(StyleProperty,"OrbitGhostButton");inspectorMoveNext.MinWidth=28;inspectorMoveNext.MinHeight=28;inspectorMoveNext.Padding=new Thickness(6,2,6,2);inspectorMoveNext.Margin=new Thickness(0,0,6,0);
  inspectorMoveNext.ToolTip="Переместить сектор вперёд";AutomationProperties.SetName(inspectorMoveNext,"Переместить сектор вперёд");
  inspectorDuplicateBtn=Command(footerLeft,"Дублировать",()=>Edit(menu=>MenuEditing.Duplicate(menu,SelectedSector())));
  inspectorDuplicateBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");inspectorDuplicateBtn.MinHeight=28;inspectorDuplicateBtn.Padding=new Thickness(8,3,8,3);inspectorDuplicateBtn.Margin=new Thickness(0);
  inspectorDuplicateBtn.ToolTip="Создать копию сектора";
  footerDock.Children.Add(footerLeft);
  inspectorFooterBar.Child=footerDock;
  inspectorFooterBar.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=inspector});
  DockPanel.SetDock(inspectorFooterBar,Dock.Bottom);right.Children.Add(inspectorFooterBar);

  propertyTabs.Margin=new Thickness(10,6,10,0);right.Children.Add(propertyTabs);
  propertyTabs.SelectionChanged+=(_,_)=>{
   inspectorFooterBar.Visibility=propertyTabs.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
  };
  inspector.Margin=new Thickness(6,2,14,10);
  sectorInspectorScroll=InspectorScroll(inspector);
  propertyTabs.Items.Add(new TabItem{Header="Сектор",Content=sectorInspectorScroll});
  var menuFields=new StackPanel{Margin=new Thickness(6,2,14,10)};
  propertyTabs.Items.Add(new TabItem{Header="Меню",Content=InspectorScroll(menuFields)});
  menuFields.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=inspector});
  menuFields.Children.Add(new TextBlock{Text="Активация меню",FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  Field(menuFields,"Название меню",menuName);
  var shortcutSettings=Command(menuFields,"Сочетание запуска · Настройки",OpenLaunchHotkeySettings);
  shortcutSettings.ToolTip="Настройки → Studio → Сочетания клавиш";
  captureKey.Margin=new Thickness(0,6,0,0);captureKey.Click+=(_,_)=>Guard(BeginHotkeyCapture);
  menuConflictText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  menuConflictPanel.Children.Add(menuConflictText);
  var pickFreeBtn=Command(menuConflictPanel,"Подобрать свободное",PickFreeMenuHotkey);
  System.Windows.Automation.AutomationProperties.SetName(pickFreeBtn,"Подобрать свободное сочетание меню");
  var allConflictsBtn=Command(menuConflictPanel,"Все конфликты…",ShowHotkeyConflictsDialog);
  allConflictsBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  menuFields.Children.Add(menuConflictPanel);
  triggerModeBox.ItemsSource=triggerModes;
  System.Windows.Automation.AutomationProperties.SetName(triggerModeBox,"Режим клавиши меню");
  Field(menuFields,"Режим клавиши",triggerModeBox);
  selectionModeBox.ItemsSource=selectionModes;
  System.Windows.Automation.AutomationProperties.SetName(selectionModeBox,"Выбор опций меню");
  Field(menuFields,"Выбор опций",selectionModeBox);
  selectionModeHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  menuFields.Children.Add(selectionModeHint);
  mode.ItemsSource=modes;
  var menuFeatures=new WrapPanel{Margin=new Thickness(0,12,0,0)};menuFields.Children.Add(menuFeatures);
  Command(menuFeatures,"Кольца",()=>OpenPhase6(0));Command(menuFeatures,"Динамика",()=>OpenPhase6(1));Command(menuFeatures,"Жесты",()=>OpenPhase6(2));
  var appearance=new StackPanel{Margin=new Thickness(6,2,14,10)};
  propertyTabs.Items.Add(new TabItem{Header="Вид",Content=InspectorScroll(appearance)});
  BuildPreviewStyle(appearance);
  Command(appearance,"Переопределения меню…",EditMenuAppearance);
  Command(appearance,"Оформление меню…",EditAppearance);
  Command(appearance,"Размеры и угол…",EditGeometry);

  // Structured Sector tab: header row (title + enabled toggle), label + icon, action + target, sector hotkey + conflict, links.
  var sectorTopRow=new DockPanel{Margin=new Thickness(0,0,0,6)};
  sectorEnabled.Content="Включён";
  sectorEnabled.Margin=new Thickness(6,0,0,0);
  sectorEnabled.Padding=new Thickness(4,2,0,2);
  AutomationProperties.SetName(sectorEnabled,"Сектор доступен");
  DockPanel.SetDock(sectorEnabled,Dock.Right);sectorTopRow.Children.Add(sectorEnabled);
  details.FontSize=15.5;details.FontWeight=FontWeights.SemiBold;details.VerticalAlignment=VerticalAlignment.Center;
  details.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  sectorTopRow.Children.Add(details);
  inspector.Children.Add(sectorTopRow);

  var labelCaption=new TextBlock{Text="Подпись и иконка",FontSize=12,Margin=new Thickness(0,4,0,4)};
  labelCaption.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  inspector.Children.Add(labelCaption);
  var labelIconRow=new Grid();
  labelIconRow.ColumnDefinitions.Add(new(){Width=new GridLength(40)});
  labelIconRow.ColumnDefinitions.Add(new(){Width=new GridLength(8)});
  labelIconRow.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  sectorIconPreviewHost=new ContentControl{Width=22,Height=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
  sectorIconPreviewButton=new Button{
   Content=sectorIconPreviewHost,Width=40,Height=36,Padding=new Thickness(4),
   ToolTip="Выбрать иконку сектора (Библиотека иконок…)"
  };
  sectorIconPreviewButton.SetResourceReference(StyleProperty,"OrbitIconButton");
  AutomationProperties.SetName(sectorIconPreviewButton,"Библиотека иконок…");
  sectorIconPreviewButton.Click+=(_,_)=>Guard(EditSectorIcon);
  labelIconRow.Children.Add(sectorIconPreviewButton);
  AutomationProperties.SetName(label,"Подпись");
  Grid.SetColumn(label,2);labelIconRow.Children.Add(label);
  inspector.Children.Add(labelIconRow);

  Field("Действие",action);
  argument.MinHeight=56;
  Field("Параметры действия",argument);inspector.Children.Add(browseArgument);browseArgument.Margin=new Thickness(0,6,0,0);browseArgument.Click+=(_,_)=>Guard(BrowseArgument);
  Field("Переход в меню",submenuTarget);inspector.Children.Add(windowAction);
  submenuTarget.SelectionChanged+=(_,_)=>{if(loading||sectors.SelectedItem is not Sector selected||submenuTarget.SelectedItem is not SubmenuChoice target)return;selected.Node["params"]["pieMenuNumber"]=target.Index;selected.Node["params"]["isBack"]=false;MarkDirty();};
  inspector.Children.Add(automationActionButton);inspector.Children.Add(automationSummary);automationActionButton.Click+=(_,_)=>Guard(EditAutomationAction);

  // Sector hotkey field (AHK slice hotkey, Protocol 10 compatible) with inline conflict check + one-click fix.
  sectorHotkeyBox=new ComboBox{DisplayMemberPath="Label",ItemsSource=standardSectorKeys};
  Field("Клавиша сектора",sectorHotkeyBox);
  sectorHotkeyBox.SelectionChanged+=(_,_)=>{
   if(loading||syncingSectorHotkey||sectors.SelectedItem is not Sector selected||sectorHotkeyBox.SelectedItem is not SectorKeyOption chosen)return;
   string currentKey=selected.Node["hotkey"]?.ToString()??"";
   if(string.Equals(currentKey,chosen.Value,StringComparison.Ordinal))return;
   int idx=selected.Index;
   Edit(menu=>SettingsDocument.Array(menu,"functions")[idx]["hotkey"]=chosen.Value);
   status.Text=string.IsNullOrEmpty(chosen.Value)?"Клавиша сектора очищена.":"Назначена клавиша сектора: "+chosen.Label;
  };
  sectorHotkeyStatus=new TextBlock{FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
  inspector.Children.Add(sectorHotkeyStatus);
  var conflictStack=new StackPanel();
  sectorHotkeyFixBtn=Command(conflictStack,"Выбрать свободную",ApplyFreeSectorHotkey);
  sectorHotkeyFixBtn.Margin=new Thickness(0,4,0,0);sectorHotkeyFixBtn.MinHeight=28;sectorHotkeyFixBtn.Padding=new Thickness(9,3,9,3);
  AutomationProperties.SetName(sectorHotkeyFixBtn,"Выбрать свободную клавишу сектора");
  sectorHotkeyConflictBar=new Border{
   Child=conflictStack,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
   Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,5,0,0),Visibility=Visibility.Collapsed
  };
  sectorHotkeyConflictBar.SetResourceReference(Border.BackgroundProperty,"OrbitBackground");
  sectorHotkeyConflictBar.SetResourceReference(Border.BorderBrushProperty,"OrbitError");
  inspector.Children.Add(sectorHotkeyConflictBar);

  // Per-sector individual card color picker (optional override independent of menu/submenu color)
  var cardColorBody=new StackPanel();
  var cardColorHead=new DockPanel{Margin=new Thickness(0,0,0,5)};
  sectorCardColorReset=Command(cardColorHead,"Как у меню",()=>SetSectorCardColor(null));
  sectorCardColorReset.SetResourceReference(StyleProperty,"OrbitGhostButton");
  sectorCardColorReset.MinHeight=22;sectorCardColorReset.Padding=new Thickness(6,1,6,1);sectorCardColorReset.Margin=new Thickness(0);sectorCardColorReset.FontSize=11.5;
  DockPanel.SetDock(sectorCardColorReset,Dock.Right);
  sectorCardColorLabel=new TextBlock{Text="Цвет карточки",FontSize=12,VerticalAlignment=VerticalAlignment.Center};
  sectorCardColorLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  cardColorHead.Children.Add(sectorCardColorLabel);
  cardColorBody.Children.Add(cardColorHead);
  var cardColorWrap=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  sectorCardColorSwatch=ColorSwatch("Выбрать индивидуальный цвет карточки",EditSectorCardColor);
  sectorCardColorSwatch.Width=26;sectorCardColorSwatch.Height=26;sectorCardColorSwatch.MinWidth=26;sectorCardColorSwatch.MinHeight=26;sectorCardColorSwatch.Margin=new Thickness(0,0,6,4);
  cardColorWrap.Children.Add(sectorCardColorSwatch);
  foreach(string hex in new[]{"#AF9BFF","#58B6FF","#51C796","#9BEA42","#FFBD59","#F07592","#FF6B6B"}) {
   string c=hex;
   var dot=new Button{
    Content=new Ellipse{Width=14,Height=14,Fill=StudioTheme.Brush(c)},
    Width=24,Height=24,MinWidth=24,MinHeight=24,Padding=new Thickness(2),Margin=new Thickness(0,0,5,4),ToolTip="Цвет карточки "+c
   };
   AutomationProperties.SetName(dot,"Цвет карточки "+c);
   dot.Click+=(_,_)=>SetSectorCardColor(c);
   cardColorWrap.Children.Add(dot);
  }
  cardColorBody.Children.Add(cardColorWrap);
  sectorCardColorSection=new Border{Margin=new Thickness(0,10,0,0),Child=cardColorBody};
  inspector.Children.Add(sectorCardColorSection);

  // Compact summary links: appearance inheritance source + usage jump list.
  var linksDivider=new Border{Height=1,Margin=new Thickness(0,12,0,8)};
  linksDivider.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  inspector.Children.Add(linksDivider);

  var appearanceRow=new DockPanel();
  inspectorAppearanceSource=new TextBlock{FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0),MaxWidth=112,TextTrimming=TextTrimming.CharacterEllipsis};
  inspectorAppearanceSource.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(inspectorAppearanceSource,Dock.Right);appearanceRow.Children.Add(inspectorAppearanceSource);
  var appearanceLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  appearanceLeft.Children.Add(SvgGlyph("M4 7 H20 M8 7 A2 2 0 1 1 8 6.9 M4 17 H20 M16 17 A2 2 0 1 1 16 16.9",14,"OrbitMuted"));
  appearanceLeft.Children.Add(new TextBlock{Text="Оформление",Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center});
  appearanceRow.Children.Add(appearanceLeft);
  var appearanceLinkBtn=Command(inspector,"",EditMenuAppearance);
  appearanceLinkBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  appearanceLinkBtn.Content=appearanceRow;appearanceLinkBtn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  appearanceLinkBtn.Margin=new Thickness(0,0,0,2);appearanceLinkBtn.Padding=new Thickness(6,6,6,6);
  appearanceLinkBtn.ToolTip="Открыть настройки оформления меню и источник наследования";
  AutomationProperties.SetName(appearanceLinkBtn,"Источник оформления меню");

  var usageRow=new DockPanel();
  inspectorUsageCount=new TextBlock{FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0)};
  inspectorUsageCount.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(inspectorUsageCount,Dock.Right);usageRow.Children.Add(inspectorUsageCount);
  var usageLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  usageLeft.Children.Add(SvgGlyph("M10 14 L14 10 M7 17 A4 4 0 0 1 7 11 L9 9 M17 7 A4 4 0 0 1 17 13 L15 15",14,"OrbitMuted"));
  usageLeft.Children.Add(new TextBlock{Text="Где используется",Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center});
  usageRow.Children.Add(usageLeft);
  inspectorUsageList=new StackPanel{MinWidth=220,MaxWidth=300};
  inspectorUsagePopup=new Popup{Placement=PlacementMode.Left,StaysOpen=false,AllowsTransparency=true};
  var usageCard=Card(inspectorUsageList,"OrbitSurface");usageCard.Padding=new Thickness(10);inspectorUsagePopup.Child=usageCard;
  inspectorUsageBtn=Command(inspector,"",()=>{if(inspectorUsagePopup.IsOpen)inspectorUsagePopup.IsOpen=false;else{RebuildSectorUsageList();inspectorUsagePopup.IsOpen=true;}});
  inspectorUsageBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  inspectorUsageBtn.Content=usageRow;inspectorUsageBtn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  inspectorUsageBtn.Margin=new Thickness(0);inspectorUsageBtn.Padding=new Thickness(6,6,6,6);
  inspectorUsageBtn.ToolTip="Показать связи и переходы для выбранного сектора";
  AutomationProperties.SetName(inspectorUsageBtn,"Где используется сектор");
  inspectorUsagePopup.PlacementTarget=inspectorUsageBtn;
  Closed+=(_,_)=>inspectorUsagePopup.IsOpen=false;

  inspector.IsEnabled=false;
  ConfigureDrag();
 }

 void RefreshCanvasMenuSwitcher() {
  if(canvasMenuPicker==null)return;
  syncingCanvasMenu=true;
  try {
   var list=menus.Choices.Select((c,i)=>new CanvasMenuItem(i,c.Name)).ToList();
   canvasMenuPicker.ItemsSource=list;
   canvasMenuPicker.SelectedIndex=menus.SelectedIndex>=0&&menus.SelectedIndex<list.Count?menus.SelectedIndex:-1;
   canvasMenuPicker.IsEnabled=list.Count>0;
   if(menus.Current is MenuChoice current) {
    string hk=HotkeyText.Display(current.Key["hotkey"]?.ToString());
    canvasHotkeyText.Text=hk;
    canvasHotkeyChip.Visibility=string.IsNullOrWhiteSpace(hk)?Visibility.Collapsed:Visibility.Visible;
   } else {
    canvasHotkeyChip.Visibility=Visibility.Collapsed;
   }
  } finally {syncingCanvasMenu=false;}
 }

 void RefreshSectorInspectorMeta() {
  if(document==null||menus.Current is not MenuChoice current)return;
  var selected=sectors.SelectedItem as Sector;
  if(sectorIconPreviewHost!=null&&selected!=null) {
   string uiIconColor=StudioTheme.Palette?.Text??"#F1F2FA";
   var icon=MenuVisuals.Image(selected.Node,uiIconColor,System.IO.Path.GetDirectoryName(document.FilePath));
   icon.Width=20;icon.Height=20;
   sectorIconPreviewHost.Content=icon;
   string iconFile=selected.Node["icon"]?["filePath"]?.ToString();
   sectorIconPreviewButton.ToolTip=string.IsNullOrWhiteSpace(iconFile)?"Выбрать иконку сектора (Библиотека иконок…)":$"Иконка: {iconFile} · Нажмите для выбора";
  }
  RefreshSectorHotkey(current,selected);
  RefreshSectorCardColor(current,selected);
  if(inspectorAppearanceSource!=null) {
   var ownerProfile=current.Key.Parent?.Parent as JsonObject;
   var resolved=MenuAppearance.ResolveWithSources(document.Settings,current.Menu,ownerProfile,true,true);
   string src=resolved.Sources.TryGetValue("palette",out var pSrc)?pSrc:"По умолчанию";
   if(resolved.Sources.TryGetValue("accent",out var aSrc)&&aSrc=="Из меню")src="Из меню";
   else if(src.StartsWith("Из профиля",StringComparison.Ordinal))src="Из профиля";
   else if(src=="Из стандартных настроек")src="По умолчанию";
   inspectorAppearanceSource.Text=src;
   inspectorAppearanceSource.ToolTip=resolved.Sources.TryGetValue("palette",out var fullSrc)?fullSrc:src;
  }
  if(inspectorUsageCount!=null&&selected!=null) {
   int links=CollectSectorUsages(current,selected).Count;
   inspectorUsageCount.Text=links==0?"0 связей":links==1?"1 связь":links is >=2 and <=4?$"{links} связи":$"{links} связей";
  }
  if(inspectorMoveBack!=null) {
   inspectorMoveBack.IsEnabled=CanUseSectorCommand("←");
   inspectorMoveNext.IsEnabled=CanUseSectorCommand("→");
   inspectorDuplicateBtn.IsEnabled=CanUseSectorCommand("Копировать сектор");
   inspectorDeleteBtn.IsEnabled=CanUseSectorCommand("Удалить сектор");
  }
  RefreshCanvasStatusSummary(current);
 }

 void RefreshCanvasStatusSummary(MenuChoice current) {
  if(canvasStatusCount==null)return;
  var functions=SettingsDocument.Array(current.Menu,"functions");
  int outer=Math.Max(0,functions.Count-1);
  int enabled=Enumerable.Range(1,outer).Count(i=>functions[i]["enabled"]?.ToString()!="false");
  canvasStatusCount.Text=$"{outer} секторов · Включено {enabled}";
  var seen=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  var dupes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  for(int i=1;i<functions.Count;i++) {
   string k=functions[i]["hotkey"]?.ToString()?.Trim()??"";
   if(string.IsNullOrEmpty(k))continue;
   if(!seen.TryAdd(k,i))dupes.Add(k);
  }
  if(dupes.Count>0) {
   canvasStatusConflict.Text="⚠ Повтор клавиш: "+string.Join(", ",dupes);
   canvasStatusConflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  } else {
   canvasStatusConflict.Text="✓ Нет повторов клавиш";
   canvasStatusConflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
  }
 }

 void SetSectorCardColor(string hex) {
  if(sectors.SelectedItem is not Sector selected||selected.Index<=0)return;
  int idx=selected.Index;
  Edit(menu=>{
   var fn=SettingsDocument.Array(menu,"functions")[idx].AsObject();
   if(string.IsNullOrWhiteSpace(hex))fn.Remove("cardColor");
   else fn["cardColor"]=hex.ToUpperInvariant();
  });
  status.Text=string.IsNullOrWhiteSpace(hex)?"Цвет карточки сброшен к цвету меню.":"Задан индивидуальный цвет карточки: "+hex.ToUpperInvariant();
 }

 void EditSectorCardColor() {
  if(document==null||menus.Current is not MenuChoice current||sectors.SelectedItem is not Sector selected||selected.Index<=0)return;
  var colors=MenuAppearance.Resolve(document.Settings,current.Menu);
  string currentHex=MenuAppearance.SectorAccent(selected.Node,colors);
  EditAccent("Цвет карточки сектора",currentHex,colors.Accent,color=>SetSectorCardColor(color));
 }

 void RefreshSectorCardColor(MenuChoice current,Sector selected) {
  if(sectorCardColorSection==null)return;
  bool outer=selected!=null&&selected.Index>0;
  sectorCardColorSection.Visibility=outer?Visibility.Visible:Visibility.Collapsed;
  if(!outer)return;
  var colors=MenuAppearance.Resolve(document.Settings,current.Menu);
  bool hasOwn=MenuAppearance.HasSectorColor(selected.Node);
  string activeHex=MenuAppearance.SectorAccent(selected.Node,colors);
  sectorCardColorSwatch.Background=StudioTheme.Brush(activeHex);
  sectorCardColorReset.IsEnabled=hasOwn;
  sectorCardColorLabel.Text=hasOwn?$"Цвет карточки · {activeHex}":"Цвет карточки · как у меню";
 }

 void RefreshSectorHotkey(MenuChoice current,Sector selected) {
  if(sectorHotkeyBox==null)return;
  syncingSectorHotkey=true;
  pendingFreeSectorKey=null;
  try {
   bool isOuter=selected!=null&&selected.Index>0;
   sectorHotkeyBox.IsEnabled=isOuter;
   if(!isOuter) {
    sectorHotkeyBox.ItemsSource=standardSectorKeys;
    sectorHotkeyBox.SelectedIndex=0;
    sectorHotkeyStatus.Text="Для центрального сектора клавиша не назначается.";
    sectorHotkeyStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    sectorHotkeyConflictBar.Visibility=Visibility.Collapsed;
    return;
   }
   string key=selected.Node["hotkey"]?.ToString()?.Trim()??"";
   var options=standardSectorKeys.ToList();
   var match=options.FirstOrDefault(o=>string.Equals(o.Value,key,StringComparison.OrdinalIgnoreCase));
   if(match==null&&!string.IsNullOrEmpty(key)) {
    match=new SectorKeyOption(key,key);
    options.Add(match);
   }
   sectorHotkeyBox.ItemsSource=options;
   sectorHotkeyBox.SelectedItem=match??options[0];
   if(string.IsNullOrEmpty(key)) {
    sectorHotkeyStatus.Text="Быстрый выбор клавишей при открытом меню.";
    sectorHotkeyStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    sectorHotkeyConflictBar.Visibility=Visibility.Collapsed;
    return;
   }
   var functions=SettingsDocument.Array(current.Menu,"functions");
   int conflictIdx=Enumerable.Range(1,functions.Count-1).FirstOrDefault(i=>
    i!=selected.Index&&string.Equals(functions[i]["hotkey"]?.ToString()?.Trim(),key,StringComparison.OrdinalIgnoreCase),-1);
   var ownerProfile=current.Key.Parent?.Parent as JsonObject;
   var profileKeys=ownerProfile!=null?SettingsDocument.Array(ownerProfile,"pieKeys"):null;
   var collidingMenu=profileKeys?.FirstOrDefault(k=>ProfileRules.Enabled(k)&&ProfileRules.HotkeysOverlap(key,k["hotkey"]?.ToString()??""));
   string FindFreeKey() {
    var used=Enumerable.Range(1,functions.Count-1).Select(i=>functions[i]["hotkey"]?.ToString()?.Trim()??"").ToHashSet(StringComparer.OrdinalIgnoreCase);
    return standardSectorKeys.Skip(1).Select(o=>o.Value).FirstOrDefault(c=>
     !used.Contains(c)&&(profileKeys==null||!profileKeys.Any(k=>ProfileRules.Enabled(k)&&ProfileRules.HotkeysOverlap(c,k["hotkey"]?.ToString()??""))));
   }
   if(conflictIdx>0) {
    string otherLabel=functions[conflictIdx]["label"]?.ToString()??$"Сектор {conflictIdx}";
    sectorHotkeyStatus.Text=$"Конфликт: клавиша «{key}» уже у сектора {conflictIdx} («{otherLabel}»).";
    sectorHotkeyStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
    pendingFreeSectorKey=FindFreeKey();
    sectorHotkeyFixBtn.Content=pendingFreeSectorKey!=null?$"Выбрать свободную («{pendingFreeSectorKey}»)":"Очистить клавишу";
    sectorHotkeyConflictBar.Visibility=Visibility.Visible;
   } else if(collidingMenu!=null) {
    sectorHotkeyStatus.Text=$"Совпадает с клавишей меню «{collidingMenu["name"]}» · в AHK будет пропущена.";
    sectorHotkeyStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
    pendingFreeSectorKey=FindFreeKey();
    sectorHotkeyFixBtn.Content=pendingFreeSectorKey!=null?$"Выбрать свободную («{pendingFreeSectorKey}»)":"Очистить клавишу";
    sectorHotkeyConflictBar.Visibility=Visibility.Visible;
   } else {
    sectorHotkeyStatus.Text="✓ Клавиша свободна в этом меню";
    sectorHotkeyStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
    sectorHotkeyConflictBar.Visibility=Visibility.Collapsed;
   }
  } finally {syncingSectorHotkey=false;}
 }

 void ApplyFreeSectorHotkey() {
  if(sectors.SelectedItem is not Sector selected||selected.Index<=0)return;
  string replacement=pendingFreeSectorKey??"";
  int idx=selected.Index;
  Edit(menu=>SettingsDocument.Array(menu,"functions")[idx]["hotkey"]=replacement);
  status.Text=string.IsNullOrEmpty(replacement)?"Клавиша сектора очищена.":"Назначена свободная клавиша сектора: "+replacement;
 }

 List<(string Label,Action Jump)> CollectSectorUsages(MenuChoice current,Sector selected) {
  var results=new List<(string,Action)>();
  string fn=selected.Node["function"]?.ToString();
  if(fn=="submenu"&&selected.Node["params"]?["pieMenuNumber"] is JsonValue subVal&&subVal.TryGetValue<int>(out int targetIdx)) {
   var targetName=MenuNavigator.ForKey(current.Key,current.ProfileName).ElementAtOrDefault(targetIdx)?.Name??$"Подменю {targetIdx}";
   results.Add(($"Переходит в меню: {targetName}",()=>menus.Open(current.Key,targetIdx)));
  }
  if(fn=="chain"&&selected.Node["params"]?["chainId"]?.ToString() is {Length:>0} cid) {
   var chain=AutomationModel.Chains(document.Settings).OfType<JsonObject>().FirstOrDefault(c=>c["id"]?.ToString()==cid);
   results.Add(($"Цепочка: {chain?["name"]?.ToString()??cid}",()=>ShowPage(StudioPage.Chains,chainId:cid)));
  }
  if(fn=="textSnippet"&&selected.Node["params"]?["snippetId"]?.ToString() is {Length:>0} sid) {
   var list=Templates(document.Settings);
   int sIdx=Enumerable.Range(0,list.Count).FirstOrDefault(i=>list[i]?["id"]?.ToString()==sid,-1);
   results.Add(($"Шаблон: {(sIdx>=0?list[sIdx]?["name"]?.ToString():sid)}",()=>ShowPage(StudioPage.Templates,index:Math.Max(0,sIdx))));
  }
  if(current.Key["studioGestures"]?["items"] is JsonArray gestures) {
   string sectorId=selected.Node["studioSectorId"]?.ToString();
   foreach(var g in gestures.OfType<JsonObject>()) {
    if((!string.IsNullOrEmpty(sectorId)&&g["sectorId"]?.ToString()==sectorId)||
       (g["sectorIndex"] is JsonValue sv&&sv.TryGetValue<int>(out int gi)&&gi==selected.Index)) {
     results.Add(($"Жест: {g["directions"]?.ToString()??"маршрут"}",()=>Navigate(StudioPage.Macros)));
    }
   }
  }
  int currentMenuIdx=SettingsDocument.Array(current.Key,"pieMenus").IndexOf(current.Menu);
  if(currentMenuIdx>0) {
   var allMenus=SettingsDocument.Array(current.Key,"pieMenus");
   for(int m=0;m<allMenus.Count;m++) {
    var funcs=SettingsDocument.Array(allMenus[m],"functions");
    for(int f=0;f<funcs.Count;f++) {
     if(funcs[f]["function"]?.ToString()=="submenu"&&funcs[f]["params"]?["isBack"]?.ToString()!="true"&&
        funcs[f]["params"]?["pieMenuNumber"] is JsonValue pv&&pv.TryGetValue<int>(out int pi)&&pi==currentMenuIdx) {
      int capturedM=m,capturedF=f;
      results.Add(($"Вызов этого подменю из: {funcs[f]["label"]}",()=>{menus.Open(current.Key,capturedM);sectors.SelectedIndex=capturedF;}));
     }
    }
   }
  }
  string iconPath=selected.Node["icon"]?["filePath"]?.ToString();
  if(!string.IsNullOrWhiteSpace(iconPath)) {
   int iconUses=0;
   foreach(var p in SettingsDocument.Array(document.Settings,"appProfiles"))
    foreach(var k in SettingsDocument.Array(p,"pieKeys"))
     foreach(var m in SettingsDocument.Array(k,"pieMenus"))
      foreach(var f in SettingsDocument.Array(m,"functions"))
       if(string.Equals(f["icon"]?["filePath"]?.ToString(),iconPath,StringComparison.OrdinalIgnoreCase))iconUses++;
   if(iconUses>1)results.Add(($"Иконка «{System.IO.Path.GetFileName(iconPath)}» · {iconUses} секторов",EditSectorIcon));
  }
  return results;
 }

 void RebuildSectorUsageList() {
  inspectorUsageList.Children.Clear();
  if(document==null||menus.Current is not MenuChoice current||sectors.SelectedItem is not Sector selected)return;
  var header=new TextBlock{Text="Связи и использование",FontWeight=FontWeights.SemiBold,FontSize=13,Margin=new Thickness(0,0,0,6)};
  inspectorUsageList.Children.Add(header);
  var items=CollectSectorUsages(current,selected);
  if(items.Count==0) {
   var empty=new TextBlock{Text="У выбранного сектора нет связанных переходов, жестов или общих иконок.",FontSize=12,TextWrapping=TextWrapping.Wrap};
   empty.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   inspectorUsageList.Children.Add(empty);
   return;
  }
  foreach(var (caption,jump) in items) {
   var btn=Command(inspectorUsageList,caption,()=>{inspectorUsagePopup.IsOpen=false;jump();});
   btn.SetResourceReference(StyleProperty,"OrbitGhostButton");
   btn.HorizontalContentAlignment=HorizontalAlignment.Left;btn.Margin=new Thickness(0,0,0,2);
  }
 }

 Button Dropdown(Panel panel,string title,Panel commands,string logicalName=null) {
  var popup=new Popup {
   Placement=PlacementMode.Top,StaysOpen=false,AllowsTransparency=true
  };
  var flyout=Card(commands,"OrbitSurface");
  flyout.Padding=new Thickness(10);popup.Child=flyout;
  string key=logicalName??title;
  var button=Command(panel,title,()=>{
   if(key=="Сектор")foreach(var item in commands.Children.OfType<Button>())item.IsEnabled=CanUseSectorCommand(item.Content.ToString());
   popup.IsOpen=!popup.IsOpen;
  });
  if(logicalName!=null)AutomationProperties.SetName(button,logicalName);
  button.Tag=popup;
  popup.PlacementTarget=button;
  commands.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>popup.IsOpen=false));
  Closed+=(_,_)=>popup.IsOpen=false;
  return button;
 }
 bool CanUseSectorCommand(string command) {
  int index=sectors.SelectedIndex;
  return command switch {
   "Удалить сектор"=>index>0&&sectors.Items.Count>2,
   "←"=>index>1,
   "→"=>index>0&&index<sectors.Items.Count-1,
   "Перенести или обменять…"=>index>0,
   "Удалить подменю"=>menus.Current is MenuChoice menu&&SettingsDocument.Array(menu.Key,"pieMenus").IndexOf(menu.Menu)>0,
   "Открыть подменю"=>SelectedSubmenu()>=0,
   _=>index>=0
  };
 }
 int SelectedSubmenu() {
  if(menus.Current is not MenuChoice menu||sectors.SelectedItem is not Sector sector||!MenuVisuals.HasChevron(sector.Node)||
     sector.Node["params"]?["pieMenuNumber"] is not JsonValue target||!target.TryGetValue<int>(out int index))
   return -1;
  return index>0&&index<SettingsDocument.Array(menu.Key,"pieMenus").Count?index:-1;
 }
 void OpenSelectedSubmenu() {
  if(menus.Current is MenuChoice menu)
   menus.Follow(SelectedSubmenu(),Math.Max(0,sectors.SelectedIndex),previewZoom,sectorInspectorScroll?.VerticalOffset??0);
 }
 void RefreshSubmenuBreadcrumb() {
  if(submenuBreadcrumbBar==null)return;
  submenuBreadcrumbBar.Children.Clear();
  if(menus.Current==null||!menus.CanReturn) {
   submenuBreadcrumbBar.Visibility=Visibility.Collapsed;
   return;
  }
  var backBtn=Command(submenuBreadcrumbBar,"← Назад",()=>menus.ReturnToParent());
  backBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  backBtn.MinHeight=24;backBtn.Padding=new Thickness(7,2,7,2);backBtn.Margin=new Thickness(0,0,6,2);backBtn.FontSize=11.5;
  AutomationProperties.SetName(backBtn,"Вернуться в родительское меню");
  var path=menus.BreadcrumbPath();
  for(int i=0;i<path.Count;i++) {
   if(i>0) {
    var sep=new TextBlock{Text="›",FontSize=12,Margin=new Thickness(2,0,4,2),VerticalAlignment=VerticalAlignment.Center};
    sep.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    submenuBreadcrumbBar.Children.Add(sep);
   }
   bool isLast=i==path.Count-1;
   var (menuIdx,menuTitle)=path[i];
   if(isLast) {
    var currentChip=new TextBlock{Text=menuTitle,FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,2,2)};
    currentChip.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
    submenuBreadcrumbBar.Children.Add(currentChip);
   } else {
    int targetIdx=menuIdx;
    var crumbBtn=Command(submenuBreadcrumbBar,menuTitle,()=>menus.JumpToBreadcrumb(targetIdx));
    crumbBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
    crumbBtn.MinHeight=24;crumbBtn.Padding=new Thickness(6,2,6,2);crumbBtn.Margin=new Thickness(0,0,2,2);crumbBtn.FontSize=11.5;
    AutomationProperties.SetName(crumbBtn,"Перейти в меню "+menuTitle);
   }
  }
  submenuBreadcrumbBar.Visibility=Visibility.Visible;
 }
 void OpenGroupSectorEditDialog() {
  if(document==null||menus.Current is not MenuChoice current)return;
  var functions=SettingsDocument.Array(current.Menu,"functions");
  if(functions.Count<=1){status.Text="В этом меню нет внешних секторов для групповой правки.";return;}
  var dialog=CatalogWindow("Групповая правка секторов",600,620);
  StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(18)};dialog.Content=root;
  var headerStack=new StackPanel{Margin=new Thickness(0,0,0,10)};
  headerStack.Children.Add(new TextBlock{Text="Групповая правка секторов",FontSize=20,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock{Text="Изменения применятся ко всем выбранным секторам одним шагом — отмена по Ctrl+Z вернёт всё сразу.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  headerStack.Children.Add(sub);
  DockPanel.SetDock(headerStack,Dock.Top);root.Children.Add(headerStack);

  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var errorText=new TextBlock{FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
  errorText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  var btns=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(btns,Dock.Right);footer.Children.Add(btns);footer.Children.Add(errorText);
  DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);

  var body=new StackPanel();
  root.Children.Add(InspectorScroll(body));

  // Sector multi-select list with inherited vs local indicators
  var selectRow=new DockPanel{Margin=new Thickness(0,0,0,6)};
  var selectTools=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(selectTools,Dock.Right);selectRow.Children.Add(selectTools);
  selectRow.Children.Add(new TextBlock{Text="Выберите секторы",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
  body.Children.Add(selectRow);
  var checks=new List<(int Index,CheckBox Box)>();
  var sectorListPanel=new StackPanel();
  for(int i=1;i<functions.Count;i++) {
   var node=functions[i].AsObject();
   string cap=node["label"]?.ToString();
   if(string.IsNullOrWhiteSpace(cap))cap=$"Сектор {i}";
   string colorTag=MenuAppearance.HasSectorColor(node)?$"цвет: свой ({node["cardColor"]})":"цвет: от меню";
   string sizeTag=node["icon"]?["size"] is JsonNode sz?$"иконка: {sz} px (свой)":"иконка: по умолчанию";
   string fileTag=node["icon"]?["filePath"]?.ToString() is {Length:>0} fp?System.IO.Path.GetFileName(fp):"без иконки";
   var cb=new CheckBox{
    Content=$"{i}. {cap}  ·  {colorTag}  ·  {sizeTag}  ·  {fileTag}",
    IsChecked=i==sectors.SelectedIndex||sectors.SelectedIndex<=0,
    Margin=new Thickness(0,3,0,3)
   };
   checks.Add((i,cb));
   sectorListPanel.Children.Add(cb);
  }
  Command(selectTools,"Выбрать все",()=>{foreach(var c in checks)c.Box.IsChecked=true;}).SetResourceReference(StyleProperty,"OrbitGhostButton");
  Command(selectTools,"Снять выбор",()=>{foreach(var c in checks)c.Box.IsChecked=false;}).SetResourceReference(StyleProperty,"OrbitGhostButton");
  var listCard=Card(sectorListPanel,"OrbitCanvas");listCard.Padding=new Thickness(12,8,12,8);listCard.Margin=new Thickness(0,0,0,12);
  body.Children.Add(listCard);

  // Batch fields
  var fieldsPanel=new StackPanel();
  var changeIcon=new CheckBox{Content="Изменить иконку",Margin=new Thickness(0,4,0,4)};
  var iconMode=new ComboBox{ItemsSource=new[]{"Указать путь к иконке","Очистить иконку"},SelectedIndex=0,IsEnabled=false,Margin=new Thickness(20,0,0,4)};
  var iconPathRow=new DockPanel{Margin=new Thickness(20,0,0,8),IsEnabled=false};
  var iconPathBox=new TextBox{Text=sectors.SelectedItem is Sector sel?sel.Node["icon"]?["filePath"]?.ToString()??"":"Orbinexis/Файлы и текст/Папка.png"};
  var browseIconBtn=Command(iconPathRow,"Выбрать файл…",()=>{
   var picker=new Microsoft.Win32.OpenFileDialog{Filter="Иконки PNG|*.png"};
   string projIcons=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(document.FilePath),"resources","icons");
   if(System.IO.Directory.Exists(projIcons))picker.InitialDirectory=projIcons;
   if(StudioPathPicker.Pick(picker,this)==true) {
    iconPathBox.Text=IconImport.Copy(picker.FileName,projIcons);
   }
  });
  DockPanel.SetDock(browseIconBtn,Dock.Right);iconPathRow.Children.Add(iconPathBox);
  void SyncIconControls(){bool on=changeIcon.IsChecked==true;iconMode.IsEnabled=on;iconPathRow.IsEnabled=on&&iconMode.SelectedIndex==0;}
  changeIcon.Checked+=(_,_)=>SyncIconControls();changeIcon.Unchecked+=(_,_)=>SyncIconControls();
  iconMode.SelectionChanged+=(_,_)=>SyncIconControls();
  fieldsPanel.Children.Add(changeIcon);fieldsPanel.Children.Add(iconMode);fieldsPanel.Children.Add(iconPathRow);

  var changeSize=new CheckBox{Content="Изменить размер иконки (12–32 px)",Margin=new Thickness(0,4,0,4)};
  var sizeMode=new ComboBox{ItemsSource=new[]{"Задать размер","Сбросить к значению по умолчанию"},SelectedIndex=0,IsEnabled=false,Margin=new Thickness(20,0,0,4)};
  var sizeBox=new TextBox{Text="24",Width=90,HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=false,Margin=new Thickness(20,0,0,8)};
  void SyncSizeControls(){bool on=changeSize.IsChecked==true;sizeMode.IsEnabled=on;sizeBox.IsEnabled=on&&sizeMode.SelectedIndex==0;}
  changeSize.Checked+=(_,_)=>SyncSizeControls();changeSize.Unchecked+=(_,_)=>SyncSizeControls();
  sizeMode.SelectionChanged+=(_,_)=>SyncSizeControls();
  fieldsPanel.Children.Add(changeSize);fieldsPanel.Children.Add(sizeMode);fieldsPanel.Children.Add(sizeBox);

  var changeColor=new CheckBox{Content="Изменить цвет карточки",Margin=new Thickness(0,4,0,4)};
  var colorMode=new ComboBox{ItemsSource=new[]{"Задать свой цвет (#RRGGBB)","Сбросить (наследовать от меню)"},SelectedIndex=0,IsEnabled=false,Margin=new Thickness(20,0,0,4)};
  var colorRow=new WrapPanel{Margin=new Thickness(20,0,0,6),IsEnabled=false};
  var colorBox=new TextBox{Text="#AF9BFF",Width=105,Margin=new Thickness(0,0,8,4)};
  colorRow.Children.Add(colorBox);
  foreach(string hex in new[]{"#AF9BFF","#58B6FF","#51C796","#9BEA42","#FFBD59","#F07592","#FF6B6B"}) {
   string c=hex;
   var dot=new Button{Content=new Ellipse{Width=14,Height=14,Fill=StudioTheme.Brush(c)},Width=24,Height=24,MinWidth=24,MinHeight=24,Padding=new Thickness(2),Margin=new Thickness(0,0,4,4),ToolTip=c};
   dot.Click+=(_,_)=>colorBox.Text=c;
   colorRow.Children.Add(dot);
  }
  void SyncColorControls(){bool on=changeColor.IsChecked==true;colorMode.IsEnabled=on;colorRow.IsEnabled=on&&colorMode.SelectedIndex==0;}
  changeColor.Checked+=(_,_)=>SyncColorControls();changeColor.Unchecked+=(_,_)=>SyncColorControls();
  colorMode.SelectionChanged+=(_,_)=>SyncColorControls();
  fieldsPanel.Children.Add(changeColor);fieldsPanel.Children.Add(colorMode);fieldsPanel.Children.Add(colorRow);

  var fieldsCard=Card(fieldsPanel,"OrbitSurface");fieldsCard.Padding=new Thickness(14);
  body.Children.Add(fieldsCard);

  Command(btns,"Отмена",()=>StudioModalHost.Close(dialog,false)).IsCancel=true;
  var applyBtn=Command(btns,"Применить",()=>{
   var selectedIndices=checks.Where(c=>c.Box.IsChecked==true).Select(c=>c.Index).ToList();
   if(selectedIndices.Count==0){errorText.Text="Выберите хотя бы один сектор.";return;}
   if(changeIcon.IsChecked!=true&&changeSize.IsChecked!=true&&changeColor.IsChecked!=true){errorText.Text="Отметьте хотя бы один параметр для изменения.";return;}
   string iconPath=null;bool clearIcon=false;
   if(changeIcon.IsChecked==true) {
    if(iconMode.SelectedIndex==1)clearIcon=true;
    else {
     iconPath=iconPathBox.Text.Trim();
     if(!IconFiles.Safe(iconPath)){errorText.Text="Укажите корректный путь к PNG-иконке.";return;}
    }
   }
   int? iconSz=null;bool resetSz=false;
   if(changeSize.IsChecked==true) {
    if(sizeMode.SelectedIndex==1)resetSz=true;
    else {
     if(!int.TryParse(sizeBox.Text.Trim(),out int parsed)||parsed is <12 or >32){errorText.Text="Размер иконки должен быть от 12 до 32 px.";return;}
     iconSz=parsed;
    }
   }
   string colorHex=null;bool resetColor=false;
   if(changeColor.IsChecked==true) {
    if(colorMode.SelectedIndex==1)resetColor=true;
    else {
     colorHex=colorBox.Text.Trim();
     if(!MenuAppearance.Color(colorHex)){errorText.Text="Цвет задаётся в формате #RRGGBB.";return;}
    }
   }
   int keepSector=Math.Max(0,sectors.SelectedIndex);
   int updated=0;
   Edit(menu=>updated=MenuEditing.ApplyBatch(menu,selectedIndices,iconPath,clearIcon,iconSz,resetSz,colorHex,resetColor));
   if(sectors.Items.Count>0)sectors.SelectedIndex=Math.Clamp(keepSector,0,sectors.Items.Count-1);
   status.Text=$"Групповая правка применена к {updated} секторам (Ctrl+Z отменяет целиком).";
   StudioModalHost.Close(dialog,true);
  });
  applyBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  applyBtn.IsDefault=true;
  StudioModalHost.Show(this,dialog);
 }
 void ShowHotkeyConflictsDialog() {
  if(document==null)return;
  var dialog=CatalogWindow("Таблица конфликтов горячих клавиш",760,560);
  StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(20)};dialog.Content=root;
  var head=new StackPanel{Margin=new Thickness(0,0,0,12)};
  head.Children.Add(new TextBlock{Text="Конфликты горячих клавиш",FontSize=22,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock{Text="Единая проверка меню, клавиш включения профилей, жестов и переводчика.",FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  head.Children.Add(sub);
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);

  var foot=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var note=new TextBlock{FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
  note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var closeWrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(closeWrap,Dock.Right);foot.Children.Add(closeWrap);foot.Children.Add(note);
  Command(closeWrap,"Закрыть",()=>StudioModalHost.Close(dialog,false)).IsCancel=true;
  DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);

  var listPanel=new StackPanel();
  root.Children.Add(InspectorScroll(listPanel));

  void JumpToBinding(HotkeyBinding binding) {
   StudioModalHost.Close(dialog,true);
   if(binding.Kind==HotkeySourceKind.Menu&&binding.ProfileIndex>=0&&binding.KeyIndex>=0) {
    var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
    if(binding.ProfileIndex<profiles.Count) {
     var keys=SettingsDocument.Array(profiles[binding.ProfileIndex],"pieKeys");
     if(binding.KeyIndex<keys.Count) {
      Navigate(StudioPage.Menus);
      menus.Open(keys[binding.KeyIndex].AsObject(),0);
      propertyTabs.SelectedIndex=1;
     }
    }
   } else if(binding.Kind==HotkeySourceKind.ProfileEnableKey) {
    Navigate(StudioPage.Profiles);
   } else if(binding.Kind==HotkeySourceKind.Gesture) {
    macroTabIndex=1;Navigate(StudioPage.Macros);
   } else if(binding.Kind==HotkeySourceKind.Translator) {
    Navigate(StudioPage.Modules);
   }
  }

  void Rebuild() {
   listPanel.Children.Clear();
   var tr=StudioPreferences.Current.Translator;
   var conflicts=HotkeyConflicts.FindConflicts(document.Settings,tr);
   if(conflicts.Count==0) {
    note.Text="Все активные сочетания свободны.";
    var ok=new TextBlock{Text="✓ Конфликтов горячих клавиш между меню, профилями, жестами и переводчиком не найдено.",FontSize=14,FontWeight=FontWeights.Medium,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,12)};
    ok.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
    listPanel.Children.Add(ok);
    return;
   }
   note.Text=$"Найдено конфликтов: {conflicts.Count}. Нажмите на любую команду, чтобы перейти к её настройке.";
   foreach(var conflict in conflicts) {
    var box=new StackPanel();
    var topRow=new DockPanel{Margin=new Thickness(0,0,0,6)};
    var badge=Card(new TextBlock{Text=conflict.First.DisplayHotkey,FontFamily=new FontFamily("Consolas"),FontSize=12,FontWeight=FontWeights.SemiBold},"OrbitControl");
    badge.Padding=new Thickness(8,3,8,3);badge.CornerRadius=new CornerRadius(6);
    DockPanel.SetDock(badge,Dock.Right);topRow.Children.Add(badge);
    var sev=new TextBlock{Text=(conflict.Severity=="Ошибка"?"⚠ Ошибка: ":"ℹ Пересечение: ")+conflict.Explanation,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    sev.SetResourceReference(TextBlock.ForegroundProperty,conflict.Severity=="Ошибка"?"OrbitError":"OrbitHomeStatusWarning");
    topRow.Children.Add(sev);
    box.Children.Add(topRow);

    var pair=new TextBlock{Text=$"1) {conflict.First.Title} ({conflict.First.Scope})\n2) {conflict.Second.Title} ({conflict.Second.Scope})",FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
    box.Children.Add(pair);

    var actionsRow=new WrapPanel();
    var b1=Command(actionsRow,$"Перейти к 1-й ({conflict.First.Scope})",()=>JumpToBinding(conflict.First));
    b1.SetResourceReference(StyleProperty,"OrbitGhostButton");
    var b2=Command(actionsRow,$"Перейти ко 2-й ({conflict.Second.Scope})",()=>JumpToBinding(conflict.Second));
    b2.SetResourceReference(StyleProperty,"OrbitGhostButton");
    var menuTarget=conflict.First.Kind==HotkeySourceKind.Menu?conflict.First:conflict.Second.Kind==HotkeySourceKind.Menu?conflict.Second:null;
    if(menuTarget!=null) {
     string suggestion=HotkeyConflicts.SuggestFreeAhkHotkey(document.Settings,tr,menuTarget);
     if(suggestion!=null) {
      var fixBtn=Command(actionsRow,$"Заменить меню на {HotkeyText.Display(suggestion)}",()=>{
       if(!HotkeyConflicts.IsHotkeyFree(document.Settings,StudioPreferences.Current.Translator,suggestion,menuTarget)) {
        note.Text="Сочетание уже занято. Повторите проверку.";Rebuild();return;
       }
       var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
       var keyObj=SettingsDocument.Array(profiles[menuTarget.ProfileIndex],"pieKeys")[menuTarget.KeyIndex].AsObject();
       Edit(_=>keyObj["hotkey"]=suggestion);
       status.Text=$"Сочетание «{keyObj["name"]}» заменено на {HotkeyText.Display(suggestion)}.";
       Rebuild();
      });
      fixBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
     }
    }
    box.Children.Add(actionsRow);
    var card=Card(box,"OrbitSurface");card.Padding=new Thickness(14);card.Margin=new Thickness(0,0,0,10);
    listPanel.Children.Add(card);
   }
  }
  Rebuild();
  StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
 Button Command(Panel panel,string title,Action handler){var button=new Button{Content=title,Margin=new Thickness(0,0,6,6),HorizontalContentAlignment=HorizontalAlignment.Left};button.Click+=(_,_)=>Guard(handler);panel.Children.Add(button);return button;}
 static Border Card(UIElement content,string token) {
  var card=new Border{Child=content};
  card.SetResourceReference(StyleProperty,"OrbitCard");
  card.SetResourceReference(Border.BackgroundProperty,token);
  return card;
 }
 static ScrollViewer InspectorScroll(UIElement content)=>new(){Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 void Field(string text,Control control)=>Field(inspector,text,control);
 static void Field(Panel fields,string text,Control control){System.Windows.Automation.AutomationProperties.SetName(control,text);var caption=new TextBlock{Text=text,FontSize=12,Margin=new Thickness(0,8,0,4),TextWrapping=TextWrapping.Wrap};caption.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");caption.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=control});fields.Children.Add(caption);fields.Children.Add(control);}
 sealed record SubmenuChoice(int Index,string Name);
}
