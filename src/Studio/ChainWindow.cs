using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Studio;

public sealed partial class ChainWindow : WorkspaceEditorWindow {
 public JsonObject Result {get;private set;}
 public Dictionary<string,string> Approvals {get;}
 internal Action<string> MacroNavigationRequested {get;set;}
 internal Action<int,int,int,int> JumpToUsage {get;set;}
 readonly JsonNode originalEmptyAutomation;
 readonly JsonObject starterChain;
 readonly DocumentHistory history=new();readonly ListBox chainList=new(){DisplayMemberPath="Name",MinHeight=80,MaxHeight=180};
 readonly Canvas graph=new(){Width=2400,Height=1600,AllowDrop=true,Background=StudioTheme.Brush("#14171B")},links=new(){IsHitTestVisible=false},minimap=new(){Width=180,Height=105,Background=StudioTheme.Brush("#20242A")};
 readonly ScrollViewer viewport=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 readonly StackPanel inspector=new(){Margin=new Thickness(12)};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap},summary=new();
 readonly TextBox chainFilter=new(),chainName=new(),timeout=new(){Text="30000"},budget=new(){Text="2048"};readonly ListBox log=new(){MaxHeight=125};readonly CheckBox perform=new(){Content="Выполнять действия при тесте",IsChecked=false};
 readonly ScaleTransform scale=new(1,1);readonly DispatcherTimer poll=new(){Interval=TimeSpan.FromMilliseconds(200)};readonly RuntimeSession testRuntime=new();
 readonly RuntimeSession liveRuntime;bool viewLive,syncingViews;string lastLog="{}",chainViewMode="graph";
 string chainId,selectedId,executingId;bool loading,committing,dragged;Func<JsonObject> readInspector;string inspectorNode;
 Grid graphArea;
 Border chainListView,chainTimelineView,chainDebugView;
 ListBox chainNodeList,chainDebugList;
 StackPanel chainTimelineList,bottomLogBody,chainUsageList;
 TextBlock chainTimelineHeader,chainDebugSource;
 WrapPanel graphToolsBar;
 Button logToggleBtn;
 readonly TextBlock stepCounter=new(){FontSize=12,Margin=new Thickness(0,4,0,14)};
 readonly TextBlock stepName=new(){FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)};
 readonly TextBlock stepSummary=new(){TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 readonly TextBlock stepTimingBadge=new(){FontSize=11.5,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(0,0,0,8)};
 Expander nodePropertiesExpander;
 FrameworkElement primaryParamControl;
 ForegroundWindowGuard runWindowGuard;
 readonly Dictionary<string,long> nodeElapsedMs=new(StringComparer.Ordinal);
 Action refreshUsage;
 bool logExpanded;
 readonly Dictionary<string,Button> viewButtons=new();
 (string Node,string Port,int Output)? wire;Point dragStart,nodeStart,panStart;double panX,panY;bool panning;
 JsonObject Chain=>AutomationModel.Chains(Result).OfType<JsonObject>().FirstOrDefault(c=>c["id"]?.ToString()==chainId);
 JsonArray Nodes=>Chain?["nodes"] as JsonArray;
 JsonObject Selected=>Nodes?.OfType<JsonObject>().FirstOrDefault(n=>n["id"]?.ToString()==selectedId);
 internal string SelectedChainId=>chainId;
 public void SelectChain(string id) {
  var entry=chainList.Items.OfType<Choice>().FirstOrDefault(item=>item.Code==id);
  if(entry==null)throw new InvalidOperationException("Макрос не найден в графе.");
  chainList.SelectedItem=entry;
 }
 public void TestSelectedChain(){perform.IsChecked=false;StartTest();}
 public ChainWindow(JsonObject settings,IReadOnlyDictionary<string,string> approvals=null,RuntimeSession activeRuntime=null) {
  liveRuntime=activeRuntime;
  Result=(JsonObject)settings.DeepClone();Approvals=approvals==null?new(StringComparer.OrdinalIgnoreCase):new(approvals,StringComparer.OrdinalIgnoreCase);
  var chains=AutomationModel.Chains(Result);
  if(chains.Count==0)originalEmptyAutomation=Result["global"]["studioAutomation"]?.DeepClone();
  if(Result["global"]["studioAutomation"]==null)Result["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=new JsonArray()};
  chains=AutomationModel.Chains(Result);
  if(chains.Count==0) {
   var first=AutomationModel.Create();
   chains.Add(first);
   starterChain=first.DeepClone().AsObject();
  }
  chainId=chains[0]["id"].ToString();history.Reset(Result);
  selectedId=Nodes?.FirstOrDefault(n=>n?["type"]?.ToString()=="Action")?["id"]?.ToString();
  Title="Цепочки действий · Orbinexis Studio";Width=1450;Height=900;MinWidth=740;MinHeight=470;WindowStartupLocation=WindowStartupLocation.CenterOwner;StudioTheme.Apply(this);
  Width=Math.Min(Width,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));Height=Math.Min(Height,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));
  var root=new DockPanel{Margin=new Thickness(14)};Content=root;
  var header=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var controls=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(controls,Dock.Right);header.Children.Add(controls);
  header.SizeChanged+=(_,e)=>controls.MaxWidth=Math.Max(170,e.NewSize.Width-190);
  var headLeft=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
  headLeft.Children.Add(new TextBlock{Text="Макросы",FontSize=23,FontWeight=FontWeights.SemiBold});
  var headSub=new TextBlock{Text="Граф, Список, Шкала времени и Отладка работают с одной моделью",FontSize=12,Margin=new Thickness(0,1,0,0)};
  headSub.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=chainName,StringFormat="{0} · Выберите шаг, чтобы увидеть его параметры"});headSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  headLeft.Children.Add(headSub);
  header.Children.Add(headLeft);
  var undoButton=Button(controls,"Отменить",()=>Restore(false));undoButton.Content=WorkspaceGlyphs.Icon("История");undoButton.ToolTip="Отменить · Ctrl + Z";var redoButton=Button(controls,"Повторить",()=>Restore(true));var redoIcon=WorkspaceGlyphs.Icon("История");redoIcon.LayoutTransform=new ScaleTransform(-1,1);redoButton.Content=redoIcon;redoButton.ToolTip="Повторить · Ctrl + Y";Button(controls,"Проверить",()=>{CommitInspector();SaveChainFields();AutomationModel.Validate(Result);status.Text="Граф корректен.";});var applyChainBtn=Button(controls,"Сохранить цепочки",()=>{CommitInspector();SaveChainFields();AutomationModel.Validate(Result);Finish(true);});applyChainBtn.Content=WithGlyph("Сохранение","Сохранить");AutomationProperties.SetName(applyChainBtn,"Сохранить цепочки");Button(controls,"Закрыть без применения",()=>Finish(false));

  var macroNavigation=StudioV31Theme.WorkspaceTabs("chains",tab=>{if(tab!="chains")MacroNavigationRequested?.Invoke(tab);});DockPanel.SetDock(macroNavigation,Dock.Top);root.Children.Add(macroNavigation);
  var bottomStack=new StackPanel();
  var bottomBar=new DockPanel();
  logToggleBtn=new Button{Content="Журнал (0) ▴",Margin=new Thickness(8,2,0,2),Padding=new Thickness(9,4,9,4),VerticalAlignment=VerticalAlignment.Center};
  logToggleBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(logToggleBtn,"Раскрыть или свернуть журнал цепочки");
  DockPanel.SetDock(logToggleBtn,Dock.Right);bottomBar.Children.Add(logToggleBtn);
  var tests=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  var runTestBtn=Button(tests,"Тест цепочки",StartTest);runTestBtn.Content=WithGlyph("Пуск","Тест цепочки");AutomationProperties.SetName(runTestBtn,"Тест цепочки");tests.Children.Remove(runTestBtn);controls.Children.Add(runTestBtn);runTestBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  Button(tests,"Отменить выполнение",()=>{(viewLive?liveRuntime:testRuntime)?.CancelChain();status.Text="Отмена запрошена.";});
  perform.Margin=new Thickness(4,0,8,0);perform.VerticalAlignment=VerticalAlignment.Center;tests.Children.Add(perform);
  var liveLogBtn=Button(tests,"Журнал работающего меню",()=>{if(liveRuntime?.ConfigurationPath==null)throw new InvalidOperationException("Откройте Studio из трея работающего меню.");viewLive=true;poll.Start();ReadTestLog();});
  liveLogBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  var saveLogBtn=Button(tests,"Сохранить журнал…",()=>{var picker=new Microsoft.Win32.SaveFileDialog{Filter="Журнал JSON|*.json",FileName="chain-log.json"};if(StudioPathPicker.Pick(picker,DialogOwner)==true)File.WriteAllText(picker.FileName,lastLog);});
  saveLogBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  status.VerticalAlignment=VerticalAlignment.Center;status.Margin=new Thickness(8,0,0,0);status.FontSize=12;
  status.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  tests.Children.Add(status);
  bottomBar.Children.Add(tests);
  bottomStack.Children.Add(bottomBar);
  bottomLogBody=new StackPanel{Margin=new Thickness(0,6,0,0),Visibility=Visibility.Collapsed};
  summary.FontSize=12;summary.Margin=new Thickness(0,0,0,4);
  summary.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  foreach(var extra in new UIElement[]{perform,liveLogBtn,saveLogBtn}){tests.Children.Remove(extra);bottomLogBody.Children.Add(extra);}
  bottomLogBody.Children.Add(summary);
  bottomLogBody.Children.Add(log);
  bottomStack.Children.Add(bottomLogBody);
  logToggleBtn.Click+=(_,_)=>{
   logExpanded=!logExpanded;
   bottomLogBody.Visibility=logExpanded?Visibility.Visible:Visibility.Collapsed;
   int count=log.Items.Count;
   logToggleBtn.Content=$"Журнал ({count}) "+(logExpanded?"▾":"▴");
  };
  var bottom=new Border{Child=bottomStack,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,8,0,0)};
  bottom.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");bottom.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);

  var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new GridLength(300)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(17)});columns.ColumnDefinitions.Add(new());columns.RowDefinitions.Add(new());columns.RowDefinitions.Add(new(){Height=GridLength.Auto});root.Children.Add(columns);
  var library=new StackPanel{Margin=new Thickness(0,0,6,0)};
  var libCard=new Border{Child=new ScrollViewer{Content=library,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(12),Margin=new Thickness(0,0,10,0)};
  libCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  libCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var leftWorkspace=new StackPanel();var libraryDisclosure=new Expander{Header="Библиотека цепочек",Content=library,IsExpanded=false};libCard.Child=new ScrollViewer{Content=leftWorkspace,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};leftWorkspace.Children.Add(libraryDisclosure);columns.Children.Add(libCard);
  var libHead=new TextBlock{Text="Библиотека цепочек",FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,6),Opacity=0.78};
  libHead.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  library.Children.Add(libHead);
  chainFilter.Margin=new Thickness(0,0,0,8);chainFilter.ToolTip="Найти цепочку по имени";AutomationProperties.SetName(chainFilter,"Поиск цепочек");
  library.Children.Add(StudioV31Theme.SearchField(chainFilter,"Найти цепочку"));chainFilter.TextChanged+=(_,_)=>FilterChains();
  chainList.BorderThickness=new Thickness(0);library.Children.Add(chainList);
  var libBtns=new WrapPanel{Margin=new Thickness(0,4,0,2)};
  Button(libBtns,"+ Цепочка",()=>Change(()=>{var chain=AutomationModel.Create();AutomationModel.Chains(Result).Add(chain);chainId=chain["id"].ToString();selectedId=null;}));
  var delChainBtn=Button(libBtns,"Удалить",DeleteChain);
  delChainBtn.SetResourceReference(StyleProperty,"OrbitDangerButton");
  AutomationProperties.SetName(delChainBtn,"Удалить цепочку");
  library.Children.Add(libBtns);
  Field(library,"Название цепочки",chainName);
  var chainProps=new StackPanel{Margin=new Thickness(2,4,0,4)};
  Field(chainProps,"Общий тайм-аут, мс",timeout);Field(chainProps,"Предел шагов",budget);Button(chainProps,"Применить настройки",SaveChainFields);
  library.Children.Add(new Expander{Header="Свойства цепочки",Content=chainProps,IsExpanded=false,Margin=new Thickness(0,6,0,4)});
  var nodeTypes=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};library.Children.Add(new Expander{Header="Добавить узел",Content=nodeTypes,IsExpanded=false,Margin=new Thickness(0,8,0,0)});
  foreach(string type in AutomationModel.NodeTypes.Where(t=>t!="Trigger")){var button=Button(nodeTypes,TypeName(type),()=>AddNode(type,Selected==null?100:Number(Selected,"x"),Selected==null?100:Number(Selected,"y")+145));button.Content=WithGlyph(TypeGlyph(type),TypeName(type));AutomationProperties.SetName(button,TypeName(type));button.HorizontalContentAlignment=HorizontalAlignment.Left;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(2);button.Padding=new Thickness(8,7,8,7);button.SetResourceReference(StyleProperty,"OrbitGhostButton");button.ToolTip=TypeName(type)+" · нажмите или перетащите на граф";button.PreviewMouseLeftButtonDown+=(_,e)=>dragStart=e.GetPosition(button);button.PreviewMouseMove+=(_,e)=>{if(e.LeftButton!=MouseButtonState.Pressed)return;var point=e.GetPosition(button);if(Math.Abs(point.X-dragStart.X)>SystemParameters.MinimumHorizontalDragDistance||Math.Abs(point.Y-dragStart.Y)>SystemParameters.MinimumVerticalDragDistance)DragDrop.DoDragDrop(button,new DataObject("AutoHotPie.ChainNode",type),DragDropEffects.Copy);};}
  var center=new DockPanel{Margin=new Thickness(0),Background=StudioTheme.Brush(StudioTheme.Palette.Surface)};Grid.SetColumn(center,2);columns.Children.Add(center);
  var centerTop=new StackPanel{Margin=new Thickness(16,16,16,12)};
  var viewSwitchRow=new WrapPanel();
  var viewSwitchCard=new Border{Child=viewSwitchRow,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(2),HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};
  viewSwitchCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  viewSwitchCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  centerTop.Children.Add(viewSwitchCard);
  foreach(var (mode,caption) in new[]{("graph","Граф"),("list","Список"),("timeline","Шкала времени"),("debug","Отладка")}) {
   string targetMode=mode;
   var vb=Button(viewSwitchRow,caption,()=>SetChainView(targetMode));
   vb.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
   AutomationProperties.SetName(vb,"Вид цепочки: "+caption);
   viewButtons[mode]=vb;
  }
  var editGraph=Button(viewSwitchRow,"Изменить связи",null);
  editGraph.SetResourceReference(StyleProperty,"OrbitGhostButton");editGraph.ToolTip="Переключить между компактным видом и редактированием позиций и выходов";
  editGraph.Click+=(_,_)=>{compactGraph=!compactGraph;layoutPreview=null;editGraph.Content=compactGraph?"Изменить связи":"К предпросмотру";Draw();Fit();};
  var tools=graphToolsBar=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6)};
  Button(tools,"−",()=>Zoom(scale.ScaleX/1.2));Button(tools,"+",()=>Zoom(scale.ScaleX*1.2));Button(tools,"100%",()=>Zoom(1));Button(tools,"Показать граф",Fit);AddGraphTools(tools);
  DockPanel.SetDock(centerTop,Dock.Top);center.Children.Add(centerTop);
  var centerHost=new Grid();center.Children.Add(centerHost);
  graphArea=new Grid{ClipToBounds=true};
  graphArea.SetResourceReference(Panel.BackgroundProperty,"OrbitCanvas");
  centerHost.Children.Add(graphArea);

  // List view
  chainNodeList=new ListBox{ItemTemplate=WorkspaceGlyphs.Template(o=>{var item=(NodeListRow)o;return WithGlyph(WorkspaceGlyphs.Kind(Nodes?.FirstOrDefault(n=>n["id"]?.ToString()==item.Id)),item.Title);}),BorderThickness=new Thickness(0)};
  AutomationProperties.SetName(chainNodeList,"Список узлов цепочки");
  chainNodeList.SelectionChanged+=(_,_)=>{
   if(!syncingViews&&chainNodeList.SelectedItem is NodeListRow row)SelectNode(row.Id);
  };
  chainListView=new Border{Child=chainNodeList,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(8),Visibility=Visibility.Collapsed};
  chainListView.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  chainListView.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  centerHost.Children.Add(chainListView);

  // Timeline view
  var tlContainer=new DockPanel();
  chainTimelineHeader=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,2,4,10),FontSize=12.5};
  chainTimelineHeader.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(chainTimelineHeader,Dock.Top);tlContainer.Children.Add(chainTimelineHeader);
  chainTimelineList=new StackPanel();
  tlContainer.Children.Add(new ScrollViewer{Content=chainTimelineList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  chainTimelineView=new Border{Child=tlContainer,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12),Visibility=Visibility.Collapsed};
  chainTimelineView.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  chainTimelineView.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  centerHost.Children.Add(chainTimelineView);

  // Debug view
  var dbgContainer=new DockPanel();
  chainDebugSource=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,2,4,10),FontSize=12.5};
  chainDebugSource.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(chainDebugSource,Dock.Top);dbgContainer.Children.Add(chainDebugSource);
  chainDebugList=new ListBox{ItemTemplate=WorkspaceGlyphs.Template(o=>{var item=(DebugRow)o;return WithGlyph(WorkspaceGlyphs.Kind(Nodes?.FirstOrDefault(n=>n["id"]?.ToString()==item.NodeId)),item.Display);}),BorderThickness=new Thickness(0)};
  AutomationProperties.SetName(chainDebugList,"Журнал отладки цепочки");
  chainDebugList.SelectionChanged+=(_,_)=>{
   if(!syncingViews&&chainDebugList.SelectedItem is DebugRow row&&!string.IsNullOrEmpty(row.NodeId)&&
      Nodes?.OfType<JsonObject>().Any(n=>ChainGraph.NodeId(n)==row.NodeId)==true)SelectNodeAndFocusFault(row.NodeId,row.IsError);
  };
  log.DisplayMemberPath=nameof(DebugRow.Display);
  log.SelectionChanged+=(_,_)=>{
   if(!syncingViews&&log.SelectedItem is DebugRow row&&!string.IsNullOrEmpty(row.NodeId)&&
      Nodes?.OfType<JsonObject>().Any(n=>ChainGraph.NodeId(n)==row.NodeId)==true)SelectNodeAndFocusFault(row.NodeId,row.IsError);
  };
  dbgContainer.Children.Add(chainDebugList);
  chainDebugView=new Border{Child=dbgContainer,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12),Visibility=Visibility.Collapsed};
  chainDebugView.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  chainDebugView.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  centerHost.Children.Add(chainDebugView);

  SetChainView("graph");
  viewport.Content=graph;graph.LayoutTransform=scale;graphArea.Children.Add(viewport);graph.Children.Add(links);
  graph.Background=System.Windows.Media.Brushes.Transparent;graphArea.Background=StudioTheme.DotGrid();
  viewport.SizeChanged+=(_,_)=>{if(compactGraph)Dispatcher.BeginInvoke(new Action(Fit));};
  var miniBorder=new Border{Child=minimap,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,19,19),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};
  miniBorder.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  miniBorder.Visibility=Visibility.Collapsed;graphArea.Children.Add(miniBorder);
  var toolDisclosure=new Expander{Header="Инструменты графа",Content=tools,IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(16)};toolDisclosure.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");graphArea.Children.Add(toolDisclosure);
  leftWorkspace.Children.Clear();
  stepCounter.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");leftWorkspace.Children.Add(stepCounter);leftWorkspace.Children.Add(stepName);
  stepTimingBadge.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");leftWorkspace.Children.Add(stepTimingBadge);
  var summaryLine=new DockPanel();var infoIcon=WorkspaceGlyphs.Icon("Просмотр",17,StudioTheme.Palette.Accent);infoIcon.Margin=new Thickness(0,0,9,0);summaryLine.Children.Add(infoIcon);summaryLine.Children.Add(stepSummary);
  var summaryBox=new Border{Child=summaryLine,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(12),Margin=new Thickness(0,0,0,15)};
  summaryBox.SetResourceReference(Border.BackgroundProperty,"OrbitControl");summaryBox.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");leftWorkspace.Children.Add(summaryBox);
  leftWorkspace.Children.Add(new TextBlock{Text="Где используется",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,12)});
  chainUsageList=new StackPanel{Margin=new Thickness(0,0,0,18)};AutomationProperties.SetName(chainUsageList,"Где используется цепочка");leftWorkspace.Children.Add(chainUsageList);
  nodePropertiesExpander=new Expander{Header="Свойства узла",Content=inspector,Margin=new Thickness(0,0,0,8)};
  leftWorkspace.Children.Add(nodePropertiesExpander);
  leftWorkspace.Children.Add(libraryDisclosure);
  var usages=new List<(string Label,int P,int K,int M,int F)>();
  void RefreshChainUses() {
   usages.Clear();
   var profiles=SettingsDocument.Array(Result,"appProfiles");
   for(int p=0;p<profiles.Count;p++) {
    string pName=profiles[p]["name"]?.ToString()??$"Профиль {p+1}";
    var keys=SettingsDocument.Array(profiles[p],"pieKeys");
    for(int k=0;k<keys.Count;k++) {
     string kName=keys[k]["name"]?.ToString()??$"Меню {k+1}";
     var menus=SettingsDocument.Array(keys[k],"pieMenus");
     for(int m=0;m<menus.Count;m++) {
      var funcs=SettingsDocument.Array(menus[m],"functions");
      for(int f=0;f<funcs.Count;f++) {
       if(funcs[f]["function"]?.ToString()=="chain"&&funcs[f]["params"]?["chainId"]?.ToString()==chainId) {
        string sName=funcs[f]["label"]?.ToString()??$"Сектор {f}";
        usages.Add(($"{pName} › {kName} › {sName}",p,k,m,f));
       }
      }
     }
    }
   }
   chainUsageList.Children.Clear();
   if(usages.Count==0)chainUsageList.Children.Add(new TextBlock{Text="Цепочка не назначена секторам",TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)});
   foreach(var u in usages) {
    var b=Button(chainUsageList,u.Label,()=>JumpToUsage?.Invoke(u.P,u.K,u.M,u.F));
    var parts=u.Label.Split(" › ");b.Content=WorkspaceGlyphs.Row(parts[^1],string.Join(" / ",parts.SkipLast(1)),"Заметка","#EFB878");
    b.SetResourceReference(Control.BackgroundProperty,"OrbitCanvas");b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   }
  }
  refreshUsage=RefreshChainUses;
  columns.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=740;columns.ColumnDefinitions[0].Width=wide?new GridLength(Math.Clamp(e.NewSize.Width*.314,240,340)):new GridLength(0);columns.ColumnDefinitions[1].Width=new GridLength(wide?17:0);Grid.SetColumn(libCard,wide?0:2);Grid.SetRow(libCard,wide?0:1);libCard.MaxHeight=wide?double.PositiveInfinity:260;libCard.Margin=wide?new Thickness(0):new Thickness(0,17,0,0);};
  RefreshChainUses();

  chainList.SelectionChanged+=(_,_)=>{if(loading||chainList.SelectedItem is not Choice choice)return;Safe(()=>{CommitInspector();chainId=choice.Code;selectedId=Chain?["entry"]?.ToString();wire=null;Refresh();Fit();});};
  graph.DragOver+=(_,e)=>{e.Handled=true;e.Effects=!compactGraph&&!groupedView&&layoutPreview==null&&e.Data.GetDataPresent("AutoHotPie.ChainNode")?DragDropEffects.Copy:DragDropEffects.None;};graph.Drop+=(_,e)=>{if(!compactGraph&&!groupedView&&layoutPreview==null&&e.Data.GetData("AutoHotPie.ChainNode") is string type){var p=e.GetPosition(graph);Safe(()=>AddNode(type,p.X,p.Y));e.Handled=true;}};
  viewport.PreviewMouseWheel+=(_,e)=>{if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;Zoom(scale.ScaleX*(e.Delta>0?1.12:1/1.12));e.Handled=true;};
  viewport.PreviewMouseDown+=(_,e)=>{if(e.ChangedButton!=MouseButton.Middle)return;panning=true;panStart=e.GetPosition(viewport);panX=viewport.HorizontalOffset;panY=viewport.VerticalOffset;viewport.CaptureMouse();e.Handled=true;};viewport.PreviewMouseMove+=(_,e)=>{if(!panning)return;var p=e.GetPosition(viewport);viewport.ScrollToHorizontalOffset(panX+panStart.X-p.X);viewport.ScrollToVerticalOffset(panY+panStart.Y-p.Y);};viewport.PreviewMouseUp+=(_,e)=>{if(e.ChangedButton==MouseButton.Middle){panning=false;viewport.ReleaseMouseCapture();}};
  viewport.ScrollChanged+=(_,_)=>DrawMinimap();minimap.MouseLeftButtonDown+=(_,e)=>{var p=e.GetPosition(minimap);viewport.ScrollToHorizontalOffset(p.X/minimap.Width*graph.Width*scale.ScaleX-viewport.ViewportWidth/2);viewport.ScrollToVerticalOffset(p.Y/minimap.Height*graph.Height*scale.ScaleY-viewport.ViewportHeight/2);};
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){wire=null;status.Text="Соединение отменено.";}if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&Keyboard.FocusedElement is not TextBox){if(e.Key==Key.Z){Restore(false);e.Handled=true;}if(e.Key==Key.Y){Restore(true);e.Handled=true;}}};
  poll.Tick+=(_,_)=>ReadTestLog();Closed+=(_,_)=>{poll.Stop();testRuntime.Stop();testRuntime.Dispose();};Loaded+=(_,_)=>Fit();ApplyPending=()=>{CommitInspector();SaveChainFields();AutomationModel.Validate(Result);};Refresh();
 }
 internal JsonNode WorkspaceAutomation() {
  var chains=AutomationModel.Chains(Result);
  // The initial graph in an empty workspace is a draft until it is edited.
  if(starterChain!=null&&(chains.Count==0||(chains.Count==1&&JsonNode.DeepEquals(chains[0],starterChain))))
   return originalEmptyAutomation;
  return Result["global"]["studioAutomation"];
 }
 static double Number(JsonNode n,string field)=>n[field] is JsonNode value?Phase6Features.Number(value):0;
 void Safe(Action callback){try{callback();}catch(Exception error){status.Text=error.Message;}}
 void Change(Action callback){CommitInspector();history.Record(Result);callback();history.Record(Result);Refresh();}
 void Restore(bool redo){readInspector=null;var state=redo?history.Redo():history.Undo();if(state==null)return;Result=state;wire=null;Refresh();}
 void SaveChainFields(){if(loading||Chain==null)return;int ms=int.Parse(timeout.Text),steps=int.Parse(budget.Text);if(ms<1||ms>600000||steps<1||steps>100000)throw new InvalidDataException("Проверьте тайм-аут и число шагов.");var chain=Chain;if(chain["name"]?.ToString()==chainName.Text&&chain["timeoutMs"]?.GetValue<int>()==ms&&chain["maxSteps"]?.GetValue<int>()==steps)return;history.Record(Result);chain["name"]=chainName.Text;chain["timeoutMs"]=ms;chain["maxSteps"]=steps;history.Record(Result);Refresh();}
 void Refresh(){layoutPreview=null;loading=true;try{var chains=AutomationModel.Chains(Result);if(!chains.Any(c=>c["id"].ToString()==chainId))chainId=chains.FirstOrDefault()?["id"]?.ToString();chainList.ItemsSource=chains.Select(c=>new Choice(c["id"].ToString(),c["name"].ToString())).ToList();FilterChains();chainList.SelectedItem=chainList.Items.Cast<Choice>().FirstOrDefault(c=>c.Code==chainId);chainName.Text=Chain?["name"]?.ToString()??"";timeout.Text=Chain?["timeoutMs"]?.ToString()??"30000";budget.Text=Chain?["maxSteps"]?.ToString()??"2048";}finally{loading=false;}if(Selected==null)selectedId=Chain?["entry"]?.ToString();Draw();BuildInspector();RefreshChainViews();refreshUsage?.Invoke();if(compactGraph)Fit();}
 void FilterChains(){if(chainList.ItemsSource==null)return;var view=System.Windows.Data.CollectionViewSource.GetDefaultView(chainList.ItemsSource);view.Filter=item=>item is Choice entry&&(entry.Code==chainId||entry.Name.Contains(chainFilter.Text,StringComparison.CurrentCultureIgnoreCase));}
 internal void FitWorkspace()=>Fit();
 public void AddNode(string type,double x,double y){if(Chain==null||!AutomationModel.NodeTypes.Contains(type)||type=="Trigger")return;Change(()=>{var previous=Selected;var next=previous?["next"]?.ToString()??Nodes.FirstOrDefault(n=>n["type"].ToString()=="End")?["id"]?.ToString()??"";var node=AutomationModel.Node(type,Math.Max(0,x),Math.Max(0,y));if(type!="End")node["next"]=next;if(type=="Loop")node["after"]=next;if(type is "Condition" or "Branch")node["outputs"][0]["target"]=next;if(previous!=null&&previous["type"].ToString()!="End")previous["next"]=node["id"].ToString();Nodes.Add(node);selectedId=node["id"].ToString();});}
 void DeleteNode(){if(Selected==null)return;if(Selected["type"].ToString()=="Trigger")throw new InvalidOperationException("Trigger является входом цепочки.");Change(()=>{string id=selectedId;Nodes.Remove(Selected);foreach(var n in Nodes){foreach(string port in new[]{"next","after","onError"})if(n[port]?.ToString()==id)n[port]="";if(n["outputs"] is JsonArray outputs)foreach(var output in outputs)if(output["target"]?.ToString()==id)output["target"]="";}selectedId=null;});}
 void DeleteChain(){if(Chain==null)return;string id=chainId;if(AutomationModel.Actions(Result).Any(a=>a["function"]?.ToString()=="chain"&&a["params"]?["chainId"]?.ToString()==id))throw new InvalidOperationException("Сначала снимите назначения этой цепочки в секторах или других цепочках.");Change(()=>{AutomationModel.Chains(Result).Remove(Chain);chainId=null;selectedId=null;});}
 void SelectNode(string id) {
  CommitInspector();
  if (wire is { } connection) {
   wire = null;
   Connect(connection.Node, connection.Port, connection.Output, id);
   return;
  }
  selectedId = id;
  BuildInspector();
  UpdateGraphStyles();
  DrawLinks();
  DrawMinimap();
  RefreshChainViews();
  SyncLogSelection();
 }
 void SelectNodeAndFocusFault(string id,bool focusFaultyControl) {
  SelectNode(id);
  RevealNode(id);
  if(!focusFaultyControl)return;
  if(nodePropertiesExpander!=null)nodePropertiesExpander.IsExpanded=true;
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   var target=primaryParamControl is Control ctrl?ctrl:FindFirstFocusableInput(primaryParamControl??inspector)??FindFirstFocusableInput(inspector);
   if(target!=null){target.Focus();target.BringIntoView();}
  }));
 }
 static Control FindFirstFocusableInput(DependencyObject root) {
  if(root==null)return null;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) {
   var child=VisualTreeHelper.GetChild(root,i);
   if(child is TextBox tb&&tb.IsEnabled&&tb.IsVisible)return tb;
   if(child is ComboBox cb&&cb.IsEnabled&&cb.IsVisible)return cb;
   var nested=FindFirstFocusableInput(child);
   if(nested!=null)return nested;
  }
  return null;
 }
 void SyncLogSelection() {
  if(string.IsNullOrEmpty(selectedId))return;
  syncingViews=true;
  try {
   if(log.ItemsSource is IEnumerable<DebugRow> rows) {
    var match=rows.LastOrDefault(r=>r.NodeId==selectedId);
    if(match!=null){log.SelectedItem=match;log.ScrollIntoView(match);}
   }
  } finally {syncingViews=false;}
 }
 public void Connect(string source,string port,int output,string target){var a=Nodes.OfType<JsonObject>().First(n=>n["id"].ToString()==source);var b=Nodes.OfType<JsonObject>().First(n=>n["id"].ToString()==target);if(b["type"].ToString()=="Trigger"||source==target&&b["type"].ToString()!="Loop")throw new InvalidOperationException("Недопустимая связь.");Change(()=>{if(port=="output")a["outputs"][output]["target"]=target;else a[port]=target;});}
 void Wire(string source,string port,int output=-1){CommitInspector();wire=(source,port,output);status.Text="Нажмите узел назначения. Esc отменяет соединение.";}
 void BuildInspector(){readInspector=null;inspectorNode=null;primaryParamControl=null;inspector.Children.Clear();var node=Selected;if(node==null){inspector.Children.Add(new TextBlock{Text="Выберите узел. Нажмите выход, затем узел назначения, чтобы соединить их.",TextWrapping=TextWrapping.Wrap});return;}inspectorNode=selectedId;var working=(JsonObject)node.DeepClone();var title=new TextBox{Text=node["name"]?.ToString()};Field(inspector,"Название",title);string type=node["type"].ToString();AutomationActionEditor editor=null;TextBox number=null,variable=null,variableValue=null;ComboBox operation=null;
  if(type=="Action"){editor=new(Result,Approvals,node["action"]?.ToString()??"none",node["params"]?.AsObject()??new());inspector.Children.Add(editor);primaryParamControl=editor;}
  if(type is "Delay" or "Loop"){number=new TextBox{Text=node[type=="Delay"?"delayMs":"count"]?.ToString()};Field(inspector,type=="Delay"?"Задержка, мс":"Число повторов",number);primaryParamControl=number;if(type=="Loop")inspector.Children.Add(new TextBlock{Text="Соедините «Тело» с действиями, конец тела верните в этот Loop. «После» ведёт дальше после всех повторов.",TextWrapping=TextWrapping.Wrap});}
  if(type=="Variable"){variable=new TextBox{Text=node["variable"]?.ToString()};variableValue=new TextBox{Text=node["value"]?.ToString()};operation=new ComboBox{ItemsSource=new[]{"set","add","toggle"},SelectedItem=node["operation"]?.ToString()??"set"};Field(inspector,"Переменная",variable);Field(inspector,"Операция",operation);Field(inspector,"Значение / ${name}",variableValue);primaryParamControl=variable;}
  if(type is "Condition" or "Branch") {foreach(var branch in working["outputs"].AsArray().ToList()){var line=new StackPanel();inspector.Children.Add(line);var label=new TextBox{Text=branch["label"]?.ToString()};Field(line,"Название выхода",label);label.TextChanged+=(_,_)=>branch["label"]=label.Text;var description=new TextBlock{Text=ConditionRules.Describe(branch["when"]),TextWrapping=TextWrapping.Wrap};line.Children.Add(description);Button(line,"Условие этого выхода…",()=>{var dialog=new ConditionWindow(branch["when"].AsObject()){Owner=DialogOwner};if(StudioModalHost.Show(DialogOwner,dialog)==true){branch["when"]=dialog.Result;description.Text=ConditionRules.Describe(dialog.Result);}});}
   Button(inspector,"+ Условный выход",()=>{CommitInspector();Change(()=>Selected["outputs"].AsArray().Add(new JsonObject{["label"]="Ветка "+(Selected["outputs"].AsArray().Count+1),["when"]=ConditionRules.Always(),["target"]=Selected["next"]?.ToString()??""}));});Button(inspector,"Удалить последний выход",()=>{CommitInspector();if(Selected["outputs"].AsArray().Count<=1)throw new InvalidOperationException("Оставьте хотя бы один условный выход.");Change(()=>Selected["outputs"].AsArray().RemoveAt(Selected["outputs"].AsArray().Count-1));});
  }
  readInspector=()=>{working["name"]=title.Text;if(editor!=null){var action=editor.Read();working["action"]=action["function"]?.DeepClone();working["params"]=action["params"]?.DeepClone();}if(number!=null)working[type=="Delay"?"delayMs":"count"]=int.Parse(number.Text);if(variable!=null){working["variable"]=variable.Text;working["value"]=variableValue.Text;working["operation"]=operation.SelectedItem?.ToString();}return working;};Button(inspector,"Применить свойства",()=>{CommitInspector();Draw();BuildInspector();RefreshChainViews();});Button(inspector,"Удалить узел",DeleteNode);
 }
 void CommitInspector(){if(committing||readInspector==null||Nodes==null)return;committing=true;try{var old=Nodes.OfType<JsonObject>().FirstOrDefault(n=>n["id"].ToString()==inspectorNode);if(old==null)return;var next=readInspector();foreach(string field in new[]{"x","y","next","after","onError"})if(old[field]!=null)next[field]=old[field].DeepClone();if(next["outputs"] is JsonArray outputs&&old["outputs"] is JsonArray previous)for(int i=0;i<Math.Min(outputs.Count,previous.Count);i++)outputs[i]["target"]=previous[i]["target"]?.DeepClone();if(old.ToJsonString()==next.ToJsonString())return;history.Record(Result);old.Clear();foreach(var pair in next)old[pair.Key]=pair.Value?.DeepClone();history.Record(Result);}finally{committing=false;}}
 void StartTest(){CommitInspector();SaveChainFields();AutomationModel.Validate(Result);if(Chain==null)return;if(perform.IsChecked==true&&liveRuntime!=null&&JsonNode.Parse(liveRuntime.ChainLog())?["running"]?.ToString() is "1" or "true")throw new InvalidOperationException("Сначала завершите цепочку работающего меню либо используйте пробный запуск без действий.");
  runWindowGuard=null;
  if(perform.IsChecked==true) {
   var fg=MacroSafety.GetForegroundInfo();
   var report=MacroSafety.Analyze(Chain,fg.Title,fg.ProcessName);
   if(report.HasExternalEffects) {
    string actionsSummary=string.Join("\n• ",report.ExternalActions);
    string targetDesc=string.IsNullOrWhiteSpace(report.TargetProcessName)?"Текущее активное окно":$"{report.TargetProcessName} ({report.TargetWindowTitle})";
    var answer=StudioModalHost.Notify(DialogOwner,
     $"Цепочка «{report.MacroName}» выполнит действия с внешним эффектом:\n• {actionsSummary}\n\nЦелевое окно: {targetDesc}\nПри смене активного окна во время выполнения воспроизведение будет автоматически остановлено.\n\nПродолжить?",
     "Подтверждение выполнения цепочки",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
    if(answer!=MessageBoxResult.Yes){status.Text="Выполнение отменено пользователем.";return;}
   }
   runWindowGuard=new ForegroundWindowGuard();
   runWindowGuard.CaptureCurrent();
  }
  viewLive=false;testRuntime.Stop();var settings=(JsonObject)Result.DeepClone();foreach(var p in SettingsDocument.Array(settings,"appProfiles"))foreach(var key in SettingsDocument.Array(p,"pieKeys"))key["enable"]=false;string folder=System.IO.Path.Combine(AppContext.BaseDirectory,"Projects","ChainTests");Directory.CreateDirectory(folder);string path=System.IO.Path.Combine(folder,"input-"+Guid.NewGuid().ToString("N")+".json");WorkspaceDocument.WriteAtomic(path,settings);var doc=WorkspaceDocument.Import(path,folder);File.Delete(path);testRuntime.Start(doc,true,null,Approvals);testRuntime.RunChain(chainId,perform.IsChecked!=true);poll.Start();status.Text=perform.IsChecked==true?"Тест выполняет действия. Смена активного окна или Esc останавливает цепочку.":"Пробный запуск: действия не выполняются, условия и маршруты проверяются.";}
 void ReadTestLog() {
  try {
   string current = (viewLive ? liveRuntime : testRuntime)?.ChainLog() ?? "{}";
   var data = JsonNode.Parse(current);
   if (data?["log"] is not JsonArray lines) {
    if (executingId != null) { executingId = null; UpdateGraphStyles(); }
    status.Text = "Журнал пока пуст.";
    return;
   }
   bool running = data["running"]?.ToString() is "1" or "true";
   if (running && !viewLive && perform.IsChecked == true && runWindowGuard?.HasWindowChanged() == true) {
    testRuntime.CancelChain();
    runWindowGuard = null;
    status.Text = "Выполнение прервано: сменилось активное окно.";
   }
   if (lastLog != current) {
    lastLog = current;
    nodeElapsedMs.Clear();
    var rows = new List<DebugRow>();
    foreach (var line in lines) {
     string nId = line["node"]?.ToString();
     string ev = line["event"]?.ToString() ?? "";
     string msg = line["message"]?.ToString() ?? "";
     long ms = line["elapsedMs"] is JsonValue v && v.TryGetValue<long>(out long parsed) ? parsed : 0;
     if (!string.IsNullOrEmpty(nId)) nodeElapsedMs[nId] = ms;
     bool isErr = ev.Contains("error", StringComparison.OrdinalIgnoreCase) || ev.Contains("fail", StringComparison.OrdinalIgnoreCase) || msg.Contains("error", StringComparison.OrdinalIgnoreCase) || msg.Contains("ошибк", StringComparison.OrdinalIgnoreCase);
     string prefix = isErr ? "⚠ " : "";
     string display = $"{prefix}{ms} ms · {ev} · {(ev == "node" ? msg : nId + " " + msg)}";
     rows.Add(new DebugRow(nId, display, isErr));
    }
    syncingViews = true;
    try {
     log.ItemsSource = rows;
     if (rows.Count > 0) {
      log.ScrollIntoView(rows[^1]);
      if (!logExpanded) {
       logExpanded = true;
       bottomLogBody.Visibility = Visibility.Visible;
      }
     }
    } finally { syncingViews = false; }
    logToggleBtn.Content = $"Журнал ({rows.Count}) " + (logExpanded ? "▾" : "▴");
   }
   string step = running ? lines.LastOrDefault(line => line["event"]?.ToString() == "node")?["node"]?.ToString() : null;
   if (step != executingId) { executingId = step; UpdateGraphStyles(); }
   if (!status.Text.StartsWith("Выполнение прервано:", StringComparison.Ordinal))
    status.Text = (viewLive ? "Работающее меню: " : "Результат теста: ") + data["status"];
   RefreshChainViews();
   if (!running && !viewLive) { poll.Stop(); testRuntime.Stop(); runWindowGuard = null; }
  } catch (IOException) {} catch (System.Text.Json.JsonException) {}
 }
 void SetChainView(string mode) {
  chainViewMode=mode;
  graphArea.Visibility=mode=="graph"?Visibility.Visible:Visibility.Collapsed;
  graphToolsBar.Visibility=mode=="graph"?Visibility.Visible:Visibility.Collapsed;
  chainListView.Visibility=mode=="list"?Visibility.Visible:Visibility.Collapsed;
  chainTimelineView.Visibility=mode=="timeline"?Visibility.Visible:Visibility.Collapsed;
  chainDebugView.Visibility=mode=="debug"?Visibility.Visible:Visibility.Collapsed;
  foreach(var (key,btn) in viewButtons) {
   btn.Tag=key==mode?"Active":null;
  }
  RefreshChainViews();if(mode=="graph")Dispatcher.BeginInvoke(new Action(Fit));
 }
 IReadOnlyList<(JsonObject Node,int Depth)> TraverseChainNodes() {
  var result=new List<(JsonObject Node,int Depth)>();
  var nodes=Nodes?.OfType<JsonObject>().ToArray()??[];
  if(nodes.Length==0)return result;
  var byId=nodes.ToDictionary(ChainGraph.NodeId);
  var seen=new HashSet<string>(StringComparer.Ordinal);
  void Walk(string id,int depth) {
   if(string.IsNullOrEmpty(id)||!seen.Add(id)||!byId.TryGetValue(id,out var n))return;
   result.Add((n,depth));
   string t=ChainGraph.NodeType(n);
   if(t is "Condition" or "Branch") {
    if(n["outputs"] is JsonArray outs)foreach(var o in outs)Walk(o?["target"]?.ToString(),depth+1);
    Walk(n["next"]?.ToString(),depth);
   } else if(t=="Loop") {
    Walk(n["next"]?.ToString(),depth+1);
    Walk(n["after"]?.ToString(),depth);
   } else {
    Walk(n["next"]?.ToString(),depth);
   }
   Walk(n["onError"]?.ToString(),depth+1);
  }
  string entry=Chain?["entry"]?.ToString()??nodes.FirstOrDefault(n=>ChainGraph.NodeType(n)=="Trigger")?["id"]?.ToString()??ChainGraph.NodeId(nodes[0]);
  Walk(entry,0);
  foreach(var n in nodes)if(!seen.Contains(ChainGraph.NodeId(n)))Walk(ChainGraph.NodeId(n),0);
  return result;
 }
 void RefreshChainViews() {
  if(Nodes==null){stepCounter.Text="Нет шагов";stepName.Text="Выберите цепочку";stepSummary.Text="Откройте библиотеку цепочек.";return;}
  var sequence=TraverseChainNodes();
  if(Selected is {} current){
   int i=sequence.ToList().FindIndex(p=>p.Node==current);
   stepCounter.Text=$"Шаг {i+1} из {sequence.Count}";
   stepName.Text=DisplayNode(current);
   string curId=ChainGraph.NodeId(current);
   int delayMs=ChainGraph.Delay(current);
   bool hasRunMs=nodeElapsedMs.TryGetValue(curId,out long runMs);
   stepTimingBadge.Text=(delayMs>0,hasRunMs) switch {
    (true,true)=>$"⏱ Задержка: {delayMs} мс · по журналу: {runMs} мс",
    (true,false)=>$"⏱ Задержка: {delayMs} мс",
    (false,true)=>$"⏱ Отметка в журнале: {runMs} мс",
    _=>"⏱ Без задержки"
   };
   var param=current["params"];string detail=param?["filePath"]?.ToString()??param?["url"]?.ToString()??ChainGraph.NodeSummary(current);
   if(current["action"]?.ToString()=="sendText"&&param?["text"] is JsonArray lines)detail=string.Join(" ",lines.Select(line=>line?.ToString()));
   if(current["action"]?.ToString()=="sendKey")detail=HotkeyText.Display(param?["keys"]?.ToString()??param?["key"]?.ToString()??"");
   stepSummary.Text=string.IsNullOrWhiteSpace(detail)?current["type"]?.ToString()=="Trigger"?"Вызов из сектора":TypeName(ChainGraph.NodeType(current)):detail;
  }
  if(chainViewMode=="graph")return;
  syncingViews=true;
  try {
   var ordered=sequence;
   if(chainViewMode=="list") {
    var rows=ordered.Select(item=>{
     string id=ChainGraph.NodeId(item.Node);
     string type=TypeName(ChainGraph.NodeType(item.Node));
     string name=item.Node["name"]?.ToString()??type;
     string sum=ChainGraph.NodeSummary(item.Node);
     int linksOut=AutomationModel.Connections(item.Node).Count();
     string prefix=item.Depth>0?new string(' ',item.Depth*2)+"↳ ":"";
     string details=string.IsNullOrEmpty(sum)?type:$"{type} · {sum}";
     return new NodeListRow(id,$"{prefix}{name}  [{details}] · связей: {linksOut}");
    }).ToList();
    chainNodeList.ItemsSource=rows;
    chainNodeList.SelectedItem=rows.FirstOrDefault(r=>r.Id==selectedId);
   } else if(chainViewMode=="timeline") {
    long totalMs=ordered.Sum(i=>(long)ChainGraph.Delay(i.Node));
    double maxDelay=Math.Max(1,ordered.Max(i=>(double)ChainGraph.Delay(i.Node)));
    chainTimelineHeader.Text=$"Показаны заданные задержки модели (сумма: {totalMs} мс). Фактическое время выполнения зависит от программ и ОС.";
    chainTimelineList.Children.Clear();
    int step=1;
    foreach(var (node,depth) in ordered) {
     string id=ChainGraph.NodeId(node);
     int ms=ChainGraph.Delay(node);
     string type=TypeName(ChainGraph.NodeType(node));
     string name=node["name"]?.ToString()??type;
     var row=new DockPanel{Margin=new Thickness(depth*14,0,0,0)};
     var rightLbl=new TextBlock{
      Text=ms>0?$"{ms} мс":ChainGraph.NodeSummary(node),
      FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)
     };
     rightLbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
     DockPanel.SetDock(rightLbl,Dock.Right);row.Children.Add(rightLbl);
     row.Children.Add(WorkspaceGlyphs.Icon(WorkspaceGlyphs.Kind(node)));
     var barArea=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
     barArea.Children.Add(new TextBlock{Text=$"{step++}. {name} ({type})",FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis});
     if(ms>0) {
      var track=new Border{Height=5,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,4,0,0),HorizontalAlignment=HorizontalAlignment.Stretch};
      track.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
      var fill=new Border{Height=5,CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Left,Width=Math.Max(14,220*(ms/maxDelay))};
      fill.SetResourceReference(Border.BackgroundProperty,"OrbitAccent");
      track.Child=fill;barArea.Children.Add(track);
     }
     row.Children.Add(barArea);
     var btn=new Button{
      Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,0,5),
      Padding=new Thickness(10,6,10,6),Tag=id
     };
     btn.SetResourceReference(BackgroundProperty,id==selectedId?"OrbitSelection":"OrbitControl");
     string targetId=id;
     btn.Click+=(_,_)=>SelectNode(targetId);
     chainTimelineList.Children.Add(btn);
    }
   } else if(chainViewMode=="debug") {
    var data=JsonNode.Parse(lastLog);
    if(data?["log"] is not JsonArray lines||lines.Count==0) {
     chainDebugSource.Text="Событий пока нет. Нажмите «Тест цепочки», чтобы получить трассу.";
     chainDebugList.ItemsSource=Array.Empty<DebugRow>();
    } else {
     chainDebugSource.Text=viewLive?"Источник: работающий Runtime":
      perform.IsChecked==true?"Источник: тест с выполнением системного ввода":
      "Источник: симуляция / пробный запуск (без системного ввода)";
     var rows=lines.Select(line=>{
      string nId=line["node"]?.ToString();
      string ev=line["event"]?.ToString()??"";
      string msg=line["message"]?.ToString()??"";
      bool isErr=ev.Contains("error",StringComparison.OrdinalIgnoreCase)||ev.Contains("fail",StringComparison.OrdinalIgnoreCase)||msg.Contains("error",StringComparison.OrdinalIgnoreCase)||msg.Contains("ошибк",StringComparison.OrdinalIgnoreCase);
      string display=$"{(isErr?"⚠ ":"")}{line["elapsedMs"]} ms · {ev} · {(ev=="node"?msg:nId+" "+msg)}";
      return new DebugRow(nId,display,isErr);
     }).ToList();
     chainDebugList.ItemsSource=rows;
     if(!string.IsNullOrEmpty(selectedId))chainDebugList.SelectedItem=rows.LastOrDefault(r=>r.NodeId==selectedId);
    }
   }
  } finally {syncingViews=false;}
 }
 Button Button(Panel parent,string title,Action callback){var button=new Button{Content=title,Margin=new Thickness(0,4,5,4),Padding=new Thickness(8,5,8,5)};if(callback!=null)button.Click+=(_,_)=>Safe(callback);parent.Children.Add(button);return button;}
 static void Field(Panel parent,string title,Control input){parent.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,8,0,3),TextWrapping=TextWrapping.Wrap});parent.Children.Add(input);}
 sealed record Choice(string Code,string Name);
 sealed record NodeListRow(string Id,string Title);
 sealed record DebugRow(string NodeId,string Display,bool IsError=false);
}
