using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

public sealed partial class StudioWindow {
 string selectedMacroId,pendingMacroId;
 bool pendingMacroTest;
 int macroTabIndex;
 ListBox macroList;

 string MacroNodeCaption(JsonNode node) {
  if(node?["action"]?.ToString()!="macroInput")return actions.FirstOrDefault(a=>a.Code==node?["action"]?.ToString())?.Name??node?["action"]?.ToString()??"Действие";
  var data=node["params"]??node["parameters"];string kind=data?["kind"]?.ToString();
  int code=data?["key"]?.GetValue<int>()??0;string key=code>0?KeyInterop.KeyFromVirtualKey(code).ToString():"Клавиша";
  return kind switch {"keyDown"=>key+" · нажатие","keyUp"=>key+" · отпускание","mouseMove" or "mouseDown" or "mouseUp" or "wheel"=>ChainGraph.NodeSummary(node.AsObject()),_=>"Действие мыши"};
 }
 IEnumerable<(JsonNode Node,long Time,string Caption)> RecordingSteps(JsonObject recording) {
  var events=new List<(JsonNode Node,long Time)>();long elapsed=0;
  foreach(var node in SettingsDocument.Array(recording,"nodes").OfType<JsonObject>()) {
   if(ChainGraph.NodeType(node)=="Delay"){elapsed+=ChainGraph.Delay(node);continue;}
   if(ChainGraph.NodeType(node) is not ("Trigger" or "End"))events.Add((node,elapsed));
  }
  string Modifier(int code)=>code switch {17 or 162 or 163=>"Ctrl",16 or 160 or 161=>"Shift",18 or 164 or 165=>"Alt",91 or 92=>"Win",_=>null};
  for(int i=0;i<events.Count;i++) {
   var (node,time)=events[i];var keys=new List<int>();int cursor=i;
   while(cursor<events.Count&&events[cursor].Node["action"]?.ToString()=="macroInput"&&events[cursor].Node["params"]?["kind"]?.ToString()=="keyDown") {
    int key=events[cursor++].Node["params"]["key"].GetValue<int>();keys.Add(key);if(Modifier(key)==null)break;
   }
   if(keys.Count>1&&Modifier(keys[^1])==null&&cursor+keys.Count<=events.Count&&
    keys.AsEnumerable().Reverse().Select((k,j)=>events[cursor+j].Node["params"]?["kind"]?.ToString()=="keyUp"&&events[cursor+j].Node["params"]?["key"]?.GetValue<int>()==k).All(match=>match)) {
    yield return (node,time,string.Join(" + ",keys.Select(k=>Modifier(k)??KeyInterop.KeyFromVirtualKey(k).ToString())));
    i=cursor+keys.Count-1;continue;
   }
   yield return (node,time,node["type"]?.ToString()=="Action"?MacroNodeCaption(node):node["name"]?.ToString()??"Шаг");
  }
 }
 UIElement BuildMacrosPage() {
  var page=new StackPanel{MaxWidth=1580};
  var pageHead=new DockPanel{MinHeight=85};page.Children.Add(pageHead);var pageCopy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};pageHead.Children.Add(pageCopy);
  pageCopy.Children.Add(new TextBlock{Text="Макросы",FontSize=27,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,2)});
  var pageSub=new TextBlock{Text="Записывайте действия и выбирайте, как их запускать.",FontSize=12.5,Margin=new Thickness(0,6,0,0)};
  pageSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  pageCopy.Children.Add(pageSub);
  var tabs=new TabControl();
  var macroNavigation=StudioV31Theme.WorkspaceTabs(macroTabIndex==1?"gestures":"records",tab=>{if(tab=="chains")Navigate(StudioPage.Chains);else tabs.SelectedIndex=tab=="gestures"?1:0;});
  page.Children.Add(macroNavigation);page.Children.Add(tabs);
  tabs.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='TabControl'><ContentPresenter ContentSource='SelectedContent'/></ControlTemplate>");
  tabs.SelectionChanged+=(_,_)=>StudioV31Theme.SelectWorkspaceTab(macroNavigation,tabs.SelectedIndex==1?"gestures":"records");

  // Tab 0: Macro recordings
  var panel=new StackPanel();var recCard=Card(panel,"OrbitSurface");recCard.Background=Brushes.Transparent;recCard.BorderThickness=new Thickness(0);recCard.CornerRadius=new CornerRadius(14);tabs.Items.Add(new TabItem{Header="Записи",Content=recCard});
  var toolsDock=new DockPanel{Margin=new Thickness(0,0,0,10)};
  var tools=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  var recBtn=Command(tools,"Записать макрос",RecordMacro);recBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  var edit=Command(tools,"Редактировать",()=>OpenSelectedMacro(false));
  var test=Command(tools,"Тест записи",null);
  test.ToolTip="Подсветить шаги без отправки команд";
  tools.Children.Remove(edit);tools.Children.Remove(test);
  toolsDock.Children.Add(tools);
  pageHead.Children.Remove(pageCopy);DockPanel.SetDock(toolsDock,Dock.Right);toolsDock.VerticalAlignment=VerticalAlignment.Center;toolsDock.Margin=new Thickness(16,0,0,0);pageHead.Children.Add(toolsDock);pageHead.Children.Add(pageCopy);
  var macros=document==null?new List<MacroEntry>():AutomationModel.Chains(document.Settings).OfType<JsonObject>()
   .Where(chain=>chain["studioMacro"]?.ToString()=="true")
   .Select(chain=>new MacroEntry(chain["id"].ToString(),chain["name"]?.ToString()??"Макрос",chain)).ToList();
  macroList=new ListBox{ItemsSource=macros,MaxHeight=300,MinHeight=56,BorderThickness=new Thickness(0),Background=Brushes.Transparent};
  ScrollViewer.SetHorizontalScrollBarVisibility(macroList,ScrollBarVisibility.Disabled);
  macroList.ItemTemplate=WorkspaceGlyphs.Template(value=>{
   var entry=(MacroEntry)value;var nodes=SettingsDocument.Array(entry.Value,"nodes").OfType<JsonObject>().ToList();
   var duration=nodes.Sum(n=>(long)ChainGraph.Delay(n));int count=RecordingSteps(entry.Value).Count();
   return WorkspaceGlyphs.Row(entry.Name,$"Действий · {count}   {duration/1000d:F2} с","Макрос","#BAA8FF");
  });
  AutomationProperties.SetName(macroList,"Сохранённые макросы");
  var library=new Grid{Margin=new Thickness(0,4,0,0)};library.ColumnDefinitions.Add(new(){Width=new GridLength(.8,GridUnitType.Star)});library.ColumnDefinitions.Add(new(){Width=new GridLength(1.35,GridUnitType.Star)});
  library.RowDefinitions.Add(new(){Height=GridLength.Auto});library.RowDefinitions.Add(new(){Height=GridLength.Auto});panel.Children.Add(library);
  var libraryList=new StackPanel{Margin=new Thickness(20)};
  var recHeading=new DockPanel();libraryList.Children.Add(recHeading);
  var countBadge=new TextBlock{Text=macros.Count.ToString(),Padding=new Thickness(7,3,7,3),VerticalAlignment=VerticalAlignment.Top};countBadge.SetResourceReference(TextBlock.BackgroundProperty,"OrbitControl");DockPanel.SetDock(countBadge,Dock.Right);recHeading.Children.Add(countBadge);
  recHeading.Children.Add(new TextBlock{Text="Мои записи",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,14)});
  var libraryFrame=Card(libraryList,"OrbitSurface");libraryFrame.Margin=new Thickness(0,0,17,0);libraryFrame.VerticalAlignment=VerticalAlignment.Top;library.Children.Add(libraryFrame);
  var search=new TextBox{Margin=new Thickness(0,0,0,8),ToolTip="Поиск по имени макроса"};AutomationProperties.SetName(search,"Поиск макросов");var macroSearch=StudioV31Theme.SearchField(search,"Найти запись");macroSearch.Visibility=macros.Count>5?Visibility.Visible:Visibility.Collapsed;libraryList.Children.Add(macroSearch);
  search.TextChanged+=(_,_)=>{var view=System.Windows.Data.CollectionViewSource.GetDefaultView(macroList.ItemsSource);view.Filter=item=>item is MacroEntry entry&&entry.Name.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase);};
  libraryList.Children.Add(macroList);
  var macroDetail=new StackPanel{Margin=new Thickness(20)};var detailFrame=Card(macroDetail,"OrbitSurface");detailFrame.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(detailFrame,1);library.Children.Add(detailFrame);
  var steps=new StackPanel{Margin=new Thickness(0,14,0,0)};
  library.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=680;Grid.SetColumn(detailFrame,wide?1:0);Grid.SetRow(detailFrame,wide?0:1);Grid.SetColumnSpan(libraryFrame,wide?1:2);Grid.SetColumnSpan(detailFrame,wide?1:2);libraryFrame.Margin=wide?new Thickness(0,0,17,0):new Thickness(0,0,0,17);};
  var selectedMacroTitle=new TextBlock{FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,20)};var detailHead=new DockPanel();macroDetail.Children.Add(detailHead);
  var deleteRecording=Command(detailHead,"Удалить запись",()=> {
   if(macroList.SelectedItem is not MacroEntry entry)return;
   if(AutomationModel.Actions(document.Settings).Any(n=>n["function"]?.ToString()=="chain"&&n["params"]?["chainId"]?.ToString()==entry.Id))throw new InvalidOperationException("Сначала снимите назначения этой записи.");
   if(StudioModalHost.Notify(this,$"Удалить запись «{entry.Name}» из проекта?","Макросы",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   EndTextEdit();AutomationModel.Chains(document.Settings).Remove(entry.Value);MarkDirty();Navigate(StudioPage.Macros);
  });deleteRecording.Content=WorkspaceGlyphs.Icon("Удалить",16,"#FA939F");deleteRecording.ToolTip="Удалить запись";deleteRecording.SetResourceReference(StyleProperty,"OrbitGhostButton");DockPanel.SetDock(deleteRecording,Dock.Right);detailHead.Children.Add(selectedMacroTitle);
  var captions=new DockPanel{Margin=new Thickness(0,10,0,0)};macroDetail.Children.Add(captions);
  var elapsedCaption=new TextBlock{Text="От начала записи",FontSize=11};elapsedCaption.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(elapsedCaption,Dock.Right);captions.Children.Add(elapsedCaption);
  captions.Children.Add(new TextBlock{Text="Последовательность действий",FontSize=12});
  var details=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};details.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");details.Visibility=Visibility.Collapsed;macroDetail.Children.Add(details);macroDetail.Children.Add(steps);
  var macroTools=new WrapPanel{Margin=new Thickness(0,12,0,0)};macroTools.Children.Add(test);
  var runMacroBtn=Command(macroTools,"Выполнить макрос…",()=>RunSelectedMacroWithGuard());
  runMacroBtn.ToolTip="Показать сводку внешних действий и запустить с защитой от смены активного окна";
  macroTools.Children.Add(edit);macroDetail.Children.Add(macroTools);
  int playVersion=0;
  steps.Unloaded+=(_,_)=>playVersion++;
  test.Click+=async (_,_)=>{
   int version=++playVersion;var clock=System.Diagnostics.Stopwatch.StartNew();
   foreach(var part in steps.Children.OfType<Border>().ToArray()){
    int wait=(int)Math.Clamp((long)part.Tag-clock.ElapsedMilliseconds,0,600000);
    while(wait>0){await System.Threading.Tasks.Task.Delay(Math.Min(wait,100));if(version!=playVersion||!part.IsVisible)return;wait=(int)((long)part.Tag-clock.ElapsedMilliseconds);}
    if(version!=playVersion||!part.IsVisible)return;
    part.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
    await System.Threading.Tasks.Task.Delay(120);
    part.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
   }
  };
  macroDetail.Children.Add(new TextBlock{Text="Тест подсветит шаги без отправки команд. Редактирование открывает общий граф.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,16,0,0),Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)});
  macroList.SelectionChanged+=(_,_)=>{
   var selected=macroList.SelectedItem as MacroEntry;playVersion++;deleteRecording.IsEnabled=selected!=null;details.Visibility=selected==null?Visibility.Visible:Visibility.Collapsed;captions.Visibility=selected==null?Visibility.Collapsed:Visibility.Visible;selectedMacroId=selected?.Id;edit.IsEnabled=test.IsEnabled=runMacroBtn.IsEnabled=selected!=null;
   steps.Children.Clear();
   if(selected==null){selectedMacroTitle.Text="Выберите запись";details.Text="Нет сохранённых макросов. Нажмите «Записать макрос…», чтобы создать первый.";return;}
   var nodes=SettingsDocument.Array(selected.Value,"nodes");
   steps.Children.Clear();
   selectedMacroTitle.Text=selected.Name;
   int order=0;
   foreach(var (node,elapsed,caption) in RecordingSteps(selected.Value)) {
    var line=new DockPanel{Margin=new Thickness(10,1,10,1)};
    var time=new TextBlock{Text=$"{elapsed/1000d:F2} с",FontSize=11.5,VerticalAlignment=VerticalAlignment.Center};time.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(time,Dock.Right);line.Children.Add(time);
    var number=new TextBlock{Text=(++order).ToString("00"),Width=32,FontFamily=new FontFamily("Consolas"),VerticalAlignment=VerticalAlignment.Center};number.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(number,Dock.Left);line.Children.Add(number);
    line.Children.Add(WorkspaceGlyphs.Icon(WorkspaceGlyphs.Kind(node),16));
    var button=Command(line,caption,()=>OpenSelectedMacro(false));button.SetResourceReference(StyleProperty,"OrbitGhostButton");button.ToolTip="Открыть редактор цепочки";button.HorizontalContentAlignment=HorizontalAlignment.Left;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.MinHeight=32;button.Margin=new Thickness(6,0,0,0);
    var strip=new Border{Child=line,Tag=elapsed,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,0,4)};strip.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");steps.Children.Add(strip);
   }

   int keyEvents=0,mouseEvents=0,otherActions=0,delays=0;
   long delay=0;
   foreach(var node in nodes) {
    string nt=node["type"]?.ToString();
    if(nt=="Delay"){delays++;delay+=node["delayMs"]?.GetValue<int>()??0;}
    else if(nt=="Action") {
     string fn=node["action"]?.ToString();
     if(fn is "sendKey" or "sendText"||fn=="macroInput"&&((node["params"]??node["parameters"])?["kind"]?.ToString() is "keyDown" or "keyUp"))keyEvents++;
     else if(fn=="mouseClick")mouseEvents++;
     else otherActions++;
    }
   }
   int totalActions=keyEvents+mouseEvents+otherActions;
   details.Text=$"{totalActions} действия · {delay/1000d:F2} с · от начала записи";
   details.ToolTip=$"Клавиши · {keyEvents}, мышь · {mouseEvents}, прочие · {otherActions}, задержки · {delays}";
  };
  macroList.MouseDoubleClick+=(_,_)=>{if(macroList.SelectedItem!=null)OpenSelectedMacro(false);};
  macroList.SelectedItem=macros.FirstOrDefault(m=>m.Id==selectedMacroId)??macros.FirstOrDefault();
  if(macroList.SelectedItem==null){deleteRecording.IsEnabled=false;captions.Visibility=Visibility.Collapsed;details.Visibility=Visibility.Visible;edit.IsEnabled=test.IsEnabled=runMacroBtn.IsEnabled=false;details.Text="Нет сохранённых макросов. Нажмите «Записать макрос…», чтобы создать первый.";}

  // Tab 1: Gesture Studio (shared config, assignments list, 8-way compass, drawing trajectory & safe training)
  var gesturesRoot=new StackPanel{Margin=new Thickness(4,0,4,0)};
  tabs.Items.Add(new TabItem{Header="Жесты",Content=gesturesRoot});
  bool available=document!=null&&menus.Current!=null;
  var key=menus.Current?.Key;

  JsonObject EnsureGestureConfig()=>(JsonObject)(key?["studioGestures"]?.DeepClone()??
   new JsonObject{["enabled"]=false,["hotkey"]="^!F12",["minDistance"]=30,["tolerance"]=20,["items"]=new JsonArray()});

  bool TryCommitGestures(JsonObject config) {
   if(key==null||document==null)return false;
   var candidate=(JsonObject)document.Settings.DeepClone();
   int profile=SettingsDocument.Array(document.Settings,"appProfiles").IndexOf(key.Parent.Parent);
   int index=SettingsDocument.Array(key.Parent.Parent,"pieKeys").IndexOf(key);
   candidate["appProfiles"][profile]["pieKeys"][index]["studioGestures"]=config.DeepClone();
   Phase6Features.Validate(candidate["appProfiles"][profile]["pieKeys"][index].AsObject());
   Phase6Features.ValidateGestureConflicts(candidate);
   EndTextEdit();key["studioGestures"]=config;MarkDirty();
   return true;
  }

  var topFields=new StackPanel{Margin=new Thickness(14,12,14,12)};
  var topCard=Card(topFields,"OrbitSurface");topCard.CornerRadius=new CornerRadius(14);topCard.Margin=new Thickness(0,0,0,12);


  var initModel=key?["studioGestures"];
  var enabled=new CheckBox{Content="Жесты включены",IsEnabled=available,IsChecked=initModel?["enabled"]?.GetValue<bool>()==true,MinHeight=32};
  AutomationProperties.SetName(enabled,"Включить жесты для выбранного меню");
  void RefreshEnabledText()=>enabled.Content="Распознавание";
  RefreshEnabledText();
  StudioTheme.UseSwitch(enabled);
  var topHead=new DockPanel{Margin=new Thickness(0,0,0,6)};
  DockPanel.SetDock(enabled,Dock.Right);topHead.Children.Add(enabled);
  topFields.Children.Add(topHead);

  var holdPicker=new ComboBox{IsEnabled=available,Margin=new Thickness(0,5,0,10)};
  var currentKey=initModel?["hotkey"]?.ToString()??"^!F12";
  string[] holdKeys=new[]{"RButton","MButton",currentKey}.Distinct().ToArray();
  holdPicker.ItemsSource=holdKeys.Select(k=>k=="RButton"?"Правая кнопка мыши":k=="MButton"?"Средняя кнопка мыши":HotkeyText.Display(k)).Append("Выбрать клавишу…").ToArray();
  holdPicker.SelectedIndex=Array.IndexOf(holdKeys,currentKey);
  bool syncingHold=false;
  holdPicker.SelectionChanged+=(_,_)=>Guard(()=>{
   if(syncingHold||holdPicker.SelectedIndex<0)return;
   try {
    if(holdPicker.SelectedIndex==holdKeys.Length){OpenPhase6(2);Navigate(StudioPage.Macros);return;}
    var cfg=EnsureGestureConfig();cfg["hotkey"]=holdKeys[holdPicker.SelectedIndex];
    if(TryCommitGestures(cfg)){currentKey=cfg["hotkey"].ToString();}
   }finally{syncingHold=true;holdPicker.SelectedIndex=Array.IndexOf(holdKeys,currentKey);syncingHold=false;}
  });
  topFields.Children.Add(new TextBlock{Text="Кнопка удержания",FontSize=12});topFields.Children.Add(holdPicker);

  var sharedParamsRow=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var stepBox=new TextBox{Width=68,Text=(initModel?["minDistance"]?.GetValue<int>()??30).ToString(CultureInfo.InvariantCulture),IsEnabled=available,Margin=new Thickness(0,0,10,0)};
  AutomationProperties.SetName(stepBox,"Минимальный шаг жеста DIP");
  var tolBox=new TextBox{Width=68,Text=(initModel?["tolerance"] is JsonNode t?Phase6Features.Number(t):20).ToString(CultureInfo.InvariantCulture),IsEnabled=available,Margin=new Thickness(0,0,10,0)};
  AutomationProperties.SetName(tolBox,"Допустимое отклонение угла");
  Action applySharedAction=null;
  void Parameter(string title,TextBox input,double min,double max,double tick) {
   var line=new DockPanel{Margin=new Thickness(0,4,0,2)};
   input.MinHeight=26;input.Height=27;input.Width=54;input.Margin=new Thickness(0);input.Padding=new Thickness(5,1,5,1);DockPanel.SetDock(input,Dock.Right);line.Children.Add(input);
   line.Children.Add(new TextBlock{Text=title,FontSize=12,VerticalAlignment=VerticalAlignment.Center});
   sharedParamsRow.Children.Add(line);
   var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=tick,IsSnapToTickEnabled=true,Value=double.Parse(input.Text,CultureInfo.InvariantCulture),Margin=new Thickness(0,2,0,6)};
   AutomationProperties.SetName(slider,title);
   slider.ValueChanged+=(_,_)=>input.Text=slider.Value.ToString(CultureInfo.InvariantCulture);
   input.LostFocus+=(_,_)=>{if(double.TryParse(input.Text.Replace(',','.'),CultureInfo.InvariantCulture,out double value)&&value>=min&&value<=max)slider.Value=value;};
   sharedParamsRow.Children.Add(slider);
  }
  Parameter("Минимальный шаг · DIP",stepBox,8,200,1);Parameter("Допуск угла · °",tolBox,5,22.5,.5);
  var smooth=new CheckBox{Content="Сглаживание",IsChecked=initModel?["studioSmooth"]?.GetValue<bool>()==true,Margin=new Thickness(0,6,0,2)};StudioTheme.UseSwitch(smooth);
  sharedParamsRow.Children.Add(smooth);
  sharedParamsRow.Children.Add(new TextBlock{Text="Уменьшает дрожание при рисовании и тренировке в Studio.",FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,10),Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)});
  var saveShared=Command(sharedParamsRow,"Применить параметры",()=>applySharedAction?.Invoke());saveShared.IsEnabled=available;saveShared.Margin=new Thickness(0);
  topFields.Children.Add(new Expander{Header="Точность распознавания",Content=sharedParamsRow,IsExpanded=true,IsEnabled=available});
  topFields.Children.Add(new TextBlock{Text="Кнопка и параметры распознавания общие для жестов меню.",TextWrapping=TextWrapping.Wrap,FontSize=11.5,Margin=new Thickness(0,10,0,10),Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)});
  var tryRuntime=Command(topFields,"Проверить в Runtime  →",()=>{
   if(key?["studioGestures"]?["enabled"]?.GetValue<bool>()!=true){status.Text="Сначала включите распознавание жестов.";return;}
   if(StudioModalHost.Notify(this,"Сохранить проект и запустить Runtime для проверки жестов? Назначенные действия могут выполняться.","Проверка жестов",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Run();
  });tryRuntime.IsEnabled=available;

  // Two-column Gesture Workspace: Left = bindings list, Right = canvas + 8-way compass + trainer
  var split=new Grid();
  split.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  split.ColumnDefinitions.Add(new(){Width=new GridLength(1.1,GridUnitType.Star)});
  split.RowDefinitions.Add(new(){Height=GridLength.Auto});
  split.RowDefinitions.Add(new(){Height=GridLength.Auto});
  split.ColumnDefinitions.Add(new());split.RowDefinitions.Add(new(){Height=GridLength.Auto});
  gesturesRoot.Children.Add(split);split.Children.Add(topCard);topCard.VerticalAlignment=VerticalAlignment.Top;

  var listPanel=new StackPanel{Margin=new Thickness(16)};
  var listCard=Card(listPanel,"OrbitSurface");listCard.CornerRadius=new CornerRadius(14);listCard.Margin=new Thickness(0,0,12,0);
  split.Children.Add(listCard);
  var listTitle=new TextBlock{FontSize=15.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,14)};
  listPanel.Children.Add(listTitle);listCard.VerticalAlignment=VerticalAlignment.Top;
  var sampleHint=new TextBlock{Text="Нажмите на сохранённый жест, чтобы выбрать образец.",
   FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8),Visibility=Visibility.Collapsed};
  sampleHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  listPanel.Children.Add(sampleHint);
  var bindingsHost=new StackPanel();
  listPanel.Children.Add(bindingsHost);

  // Release summary card ("При отпускании") at bottom of left column.
  var releaseStack=new StackPanel();
  var releaseOverline=new TextBlock{Text="При отпускании",FontSize=11,Margin=new Thickness(0,0,0,3)};
  releaseOverline.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var releaseActionText=new TextBlock{Text="Не выбрано",FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
  var releaseRouteText=new TextBlock{Text="Маршрут не задан",FontSize=12,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(0,3,0,0)};
  releaseRouteText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  releaseStack.Children.Add(releaseOverline);releaseStack.Children.Add(releaseActionText);releaseStack.Children.Add(releaseRouteText);
  var releaseSummaryCard=new Border{Child=releaseStack,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,8,0,0)};
  releaseSummaryCard.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
  releaseSummaryCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  listPanel.Children.Add(releaseSummaryCard);

  var labPanel=new StackPanel{Margin=new Thickness(16)};
  var labCard=Card(labPanel,"OrbitSurface");labCard.CornerRadius=new CornerRadius(14);
  Grid.SetColumn(labCard,1);split.Children.Add(labCard);

  void AdaptGestures(double w) {
   bool stack=w>0&&w<640,wide=w>=884||w==0;
   split.ColumnDefinitions[0].Width=new GridLength(stack?0:Math.Clamp(w*.24,202,298));
   split.ColumnDefinitions[2].Width=new GridLength(wide?Math.Clamp(w*.27,258,330):0);
   Grid.SetColumn(listCard,stack?1:0);Grid.SetRow(labCard,stack?1:0);Grid.SetColumn(topCard,wide?2:1);Grid.SetRow(topCard,wide?0:stack?2:1);
   listCard.Margin=new Thickness(0,0,stack?0:12,stack?12:0);topCard.Margin=new Thickness(wide?12:0,wide?0:12,0,0);
  }
  gesturesRoot.SizeChanged+=(_,e)=>AdaptGestures(e.NewSize.Width);
  AdaptGestures(0);

  bool trainingMode=false;
  string currentDirections="";
  var routeHistory=new List<string>{""};
  int routeHistoryPos=0;
  int selectedSampleIndex=0,editing=-1;
  int trainHits=0,trainAttempts=0;
  var points=new List<(double X,double Y)>();

  var modeDock=new DockPanel{Margin=new Thickness(0,0,0,8)};
  var resetStatsBtn=new Button{Content="Сбросить счёт",Padding=new Thickness(8,4,8,4),FontSize=12,Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Center};
  resetStatsBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(resetStatsBtn,"Сбросить счёт тренировки");
  var modeRow=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  var modeEditBtn=new Button{Content="Создать жест",Margin=new Thickness(0,0,6,0),IsEnabled=available};
  var modeTrainBtn=new Button{Content="Тренировка",IsEnabled=available};
  AutomationProperties.SetName(modeEditBtn,"Режим редактора маршрута");
  AutomationProperties.SetName(modeTrainBtn,"Режим тренировки жестов");
  modeRow.Children.Add(modeEditBtn);modeRow.Children.Add(modeTrainBtn);
  modeDock.Children.Add(modeRow);
  labPanel.Children.Add(modeDock);
  var modeHint=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
  modeHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  labPanel.Children.Add(modeHint);

  // Training sample + stats bar (visible only in training mode)
  var trainInfoDock=new StackPanel{Margin=new Thickness(0,0,0,8),Visibility=Visibility.Collapsed};
  var scoreRow=new DockPanel{LastChildFill=false};
  var trainStatsText=new TextBlock{Text="Совпадений 0 из 0",FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
  trainStatsText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(resetStatsBtn,Dock.Right);scoreRow.Children.Add(resetStatsBtn);
  scoreRow.Children.Add(trainStatsText);
  var trainSampleText=new TextBlock{Text="Образец: не выбран",FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
  trainSampleText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  trainInfoDock.Children.Add(trainSampleText);
  trainInfoDock.Children.Add(scoreRow);
  labPanel.Children.Add(trainInfoDock);

  var drawCanvas=new GestureRouteCanvas{Height=302,Compass=true,Smooth=smooth.IsChecked==true,ClipToBounds=true,IsEnabled=available};
  drawCanvas.Background=StudioTheme.DotGrid();
  var canvasBorder=new Border{
   Child=drawCanvas,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,8)
  };
  canvasBorder.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  canvasBorder.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var routeInput=new Grid();
  routeInput.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  routeInput.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  routeInput.RowDefinitions.Add(new(){Height=GridLength.Auto});
  routeInput.RowDefinitions.Add(new(){Height=GridLength.Auto});
  routeInput.Children.Add(canvasBorder);
  labPanel.Children.Add(routeInput);

  // Step controls: undo, redo, remove last step (+ check attempt in training mode)
  var stepControlsRow=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,6)};
  var routeUndoBtn=new Button{Content=SvgGlyph("M 9 6 L 4 11 L 9 16 M 4 11 H 14 Q 20 11 20 17",20,null),MinWidth=34,MinHeight=28,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,0,4,0),IsEnabled=false,ToolTip="Отменить изменение маршрута"};
  routeUndoBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(routeUndoBtn,"Отменить шаг маршрута");
  var routeRedoBtn=new Button{Content=SvgGlyph("M 15 6 L 20 11 L 15 16 M 20 11 H 10 Q 4 11 4 17",20,null),MinWidth=34,MinHeight=28,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,0,4,0),IsEnabled=false,ToolTip="Повторить изменение маршрута"};
  routeRedoBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(routeRedoBtn,"Повторить шаг маршрута");
  var routeBackspaceBtn=new Button{Content="Убрать шаг",MinHeight=28,Padding=new Thickness(8,2,8,2),Margin=new Thickness(0,0,4,0),IsEnabled=false,ToolTip="Убрать последнее направление"};
  routeBackspaceBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(routeBackspaceBtn,"Убрать последний шаг маршрута");
  var trainCheckBtn=new Button{Content="Проверить попытку",MinHeight=26,Padding=new Thickness(9,2,9,2),Visibility=Visibility.Collapsed,ToolTip="Сравнить текущую попытку с образцом без выполнения действия"};
  AutomationProperties.SetName(trainCheckBtn,"Проверить попытку тренировки");
  stepControlsRow.Children.Add(routeUndoBtn);stepControlsRow.Children.Add(routeRedoBtn);stepControlsRow.Children.Add(routeBackspaceBtn);stepControlsRow.Children.Add(trainCheckBtn);
  labPanel.Children.Add(stepControlsRow);

  var clearRoute=Command(stepControlsRow,"Очистить",null);
  AutomationProperties.SetName(clearRoute,"Компас: Очистить");clearRoute.IsEnabled=available;
  smooth.Checked+=(_,_)=>drawCanvas.Smooth=true;smooth.Unchecked+=(_,_)=>drawCanvas.Smooth=false;
  var routeReadout=new TextBlock{Text="Маршрут: не задан",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
  labPanel.Children.Add(routeReadout);
  var feedbackText=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
  labPanel.Children.Add(feedbackText);
  var trainImpactText=new TextBlock{FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8),Visibility=Visibility.Collapsed};
  trainImpactText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  labPanel.Children.Add(trainImpactText);

  var assignRow=new StackPanel();
  var assignHead=new DockPanel{Margin=new Thickness(0,0,0,12)};
  var removeGesture=Command(assignHead,"Удалить жест",null);removeGesture.Content=WorkspaceGlyphs.Icon("Удалить",16,"#F19AA8");removeGesture.ToolTip="Удалить жест";AutomationProperties.SetName(removeGesture,"Удалить выбранный жест");removeGesture.SetResourceReference(StyleProperty,"OrbitGhostButton");DockPanel.SetDock(removeGesture,Dock.Right);
  assignHead.Children.Add(new TextBlock{Text="Назначение",FontSize=16,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
  topFields.Children.Insert(0,assignHead);topFields.Children.Insert(1,assignRow);
  var newGesture=Command(listPanel,"＋  Новый жест",null);newGesture.IsEnabled=available;AutomationProperties.SetName(newGesture,"Новый жест");newGesture.HorizontalAlignment=HorizontalAlignment.Stretch;newGesture.Margin=new Thickness(0,12,0,0);
  string ActionCaption(string code)=>code=="none"?"Без действия":actions.FirstOrDefault(action=>action.Code==code)?.Name??code;
  var sectorChoices=key==null?Array.Empty<GestureSectorChoice>():Phase6Features.BaseSectors(key)
   .Select((s,idx)=>new GestureSectorChoice(s,$"{s["label"]}"))
   .Where(c=>c.Sector["function"]?.ToString()!="submenu").ToArray();
  var targetPicker=new ComboBox{ItemsSource=sectorChoices,ItemTemplate=WorkspaceGlyphs.Template(o=>{var choice=(GestureSectorChoice)o;return WorkspaceGlyphs.Row(choice.Name,"","Заметка","#BDA7FF","",EditorIcon(new Sector(choice.Sector,1),17));}),IsEnabled=available&&sectorChoices.Length>0,Margin=new Thickness(0,4,0,8)};
  if(sectorChoices.Length>0)targetPicker.SelectedIndex=Math.Max(0,Array.FindIndex(sectorChoices,c=>c.Sector["function"]?.ToString()!="none"));
  AutomationProperties.SetName(targetPicker,"Действие жеста");
  assignRow.Children.Add(new TextBlock{Text="Действие при отпускании",FontSize=12.5});
  assignRow.Children.Add(targetPicker);
  var addGestureBtn=new Button{Content="Добавить жест",IsEnabled=available&&sectorChoices.Length>0};
  addGestureBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  assignRow.Children.Add(addGestureBtn);

  static string DirectionArrow(string token)=>token switch {
   "U"=>"↑","UR"=>"↗","R"=>"→","DR"=>"↘","D"=>"↓","DL"=>"↙","L"=>"←","UL"=>"↖",_=>token
  };
  static string DirectionWord(string token)=>token switch {
   "U"=>"Вверх","UR"=>"Вправо-вверх","R"=>"Вправо","DR"=>"Вправо-вниз",
   "D"=>"Вниз","DL"=>"Влево-вниз","L"=>"Влево","UL"=>"Влево-вверх",_=>token
  };
  static string DirectionCaption(string token)=>DirectionArrow(token)+" "+DirectionWord(token);

  (string Dirs,string Label) GetSelectedSample() {
   var items=key?["studioGestures"]?["items"] as JsonArray;
   if(items==null||items.Count==0)return ("","");
   int idx=Math.Clamp(selectedSampleIndex,0,items.Count-1);
   var item=items[idx];
   string dirs=item["directions"]?.ToString()??"";
   string lbl=Phase6Features.BaseSectors(key).FirstOrDefault(s=>s["studioSectorId"]?.ToString()==item["targetId"]?.ToString())?["label"]?.ToString()??"Сектор";
   return (dirs,lbl);
  }

  void DrawCompassPath() {
   drawCanvas.Training=trainingMode;drawCanvas.TrainingRoute=GetSelectedSample().Dirs;
   drawCanvas.SetRoute(currentDirections);
  }

  void RecordRoute(string next) {
   next??="";
   if(routeHistoryPos<routeHistory.Count-1)routeHistory.RemoveRange(routeHistoryPos+1,routeHistory.Count-1-routeHistoryPos);
   if(routeHistory[routeHistoryPos]!=next){routeHistory.Add(next);routeHistoryPos=routeHistory.Count-1;}
   currentDirections=next;
  }

  void UpdateReleaseSummary() {
   var sample=GetSelectedSample();
   var tokens=currentDirections.Split(',',StringSplitOptions.RemoveEmptyEntries);
   if(trainingMode&&!string.IsNullOrEmpty(sample.Dirs)) {
    releaseActionText.Text=sample.Label;
    releaseRouteText.Text=string.Join("  ·  ",sample.Dirs.Split(',',StringSplitOptions.RemoveEmptyEntries).Select(DirectionArrow));
   } else if(tokens.Length>0) {
    string targetName=(targetPicker.SelectedItem as GestureSectorChoice)?.Sector["label"]?.ToString()??"Выберите действие";
    releaseActionText.Text=targetName;
    releaseRouteText.Text=string.Join("  ·  ",tokens.Select(DirectionArrow));
   } else if(!string.IsNullOrEmpty(sample.Dirs)) {
    releaseActionText.Text="Новый жест";
    releaseRouteText.Text="Выберите направление";
   } else {
    releaseActionText.Text="Не назначено";
    releaseRouteText.Text="Маршрут не задан";
   }
  }

  static string CompareSampleAttempt(string[] expected,string[] actual) {
   int minLen=Math.Min(expected.Length,actual.Length);
   for(int i=0;i<minLen;i++) {
    if(!string.Equals(expected[i],actual[i],StringComparison.Ordinal))
     return $"Шаг {i+1} · нужно {DirectionWord(expected[i])}, получено {DirectionWord(actual[i])}.";
   }
   if(actual.Length<expected.Length)
    return $"Шаг {actual.Length+1} · пропущено направление: {DirectionWord(expected[actual.Length])}.";
   if(actual.Length>expected.Length)
    return $"Шаг {expected.Length+1} · лишнее направление: {DirectionWord(actual[expected.Length])}.";
   return null;
  }

  void UpdateRouteFeedback(bool countTrainingAttempt=false) {
   var tokens=currentDirections.Split(',',StringSplitOptions.RemoveEmptyEntries);
   routeReadout.Text=tokens.Length==0?"Маршрут: не задан":"Маршрут: "+string.Join("  ·  ",tokens.Select(DirectionCaption));
   routeUndoBtn.IsEnabled=available&&routeHistoryPos>0;
   routeRedoBtn.IsEnabled=available&&routeHistoryPos<routeHistory.Count-1;
   routeBackspaceBtn.IsEnabled=available&&tokens.Length>0;
   var items=key?["studioGestures"]?["items"] as JsonArray;
   JsonObject match=tokens.Length==0?null:items?.OfType<JsonObject>().FirstOrDefault(it=>it["directions"]?.ToString()==currentDirections);
   string matchLabel=match==null?null:Phase6Features.BaseSectors(key).FirstOrDefault(s=>s["studioSectorId"]?.ToString()==match["targetId"]?.ToString())?["label"]?.ToString()??"Сектор";
   var sample=GetSelectedSample();
   var sampleTokens=sample.Dirs.Split(',',StringSplitOptions.RemoveEmptyEntries);

   trainInfoDock.Visibility=trainingMode?Visibility.Visible:Visibility.Collapsed;
   resetStatsBtn.Visibility=trainingMode?Visibility.Visible:Visibility.Collapsed;
   trainCheckBtn.Visibility=trainingMode?Visibility.Visible:Visibility.Collapsed;
   trainCheckBtn.IsEnabled=available&&tokens.Length>0;
   sampleHint.Visibility=trainingMode&&sampleTokens.Length>0?Visibility.Visible:Visibility.Collapsed;
   modeHint.Text=trainingMode?"Повторите выбранный образец. Тренировка не запускает действие.":"Стрелки добавляют шаги. Выберите точку и нажмите стрелку для правки или рисуйте от неё дальше.";
   trainSampleText.Text=sampleTokens.Length==0?"Образец: нет сохранённых жестов":$"Образец · {string.Join(", ",sampleTokens.Select(DirectionWord))} · {sample.Label}";

   if(trainingMode) {
    assignRow.Visibility=Visibility.Collapsed;
    modeEditBtn.ClearValue(StyleProperty);
    modeTrainBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
    bool isExactSample=sampleTokens.Length>0&&string.Equals(currentDirections,sample.Dirs,StringComparison.Ordinal);
    var div=sampleTokens.Length>0&&tokens.Length>0?GestureRouteCanvas.FindFirstDivergence(sample.Dirs,currentDirections):null;
    drawCanvas.DivergenceVertexIndex=div?.StepIndex??-1;
    drawCanvas.InvalidateVisual();
    if(countTrainingAttempt&&(tokens.Length>0||points.Count>1)) {
     trainAttempts++;
     if(isExactSample)trainHits++;
    }
    trainStatsText.Text=$"Совпадений {trainHits} из {trainAttempts}";
    int curDist=int.TryParse(stepBox.Text,CultureInfo.InvariantCulture,out int dVal)?Math.Clamp(dVal,8,200):30;
    double curTol=double.TryParse(tolBox.Text.Replace(',','.'),CultureInfo.InvariantCulture,out double tVal)?Math.Clamp(tVal,5,22.5):20;
    string smoothHint=smooth.IsChecked==true?"Сглаживание ВКЛ (убирает мелкое дрожание, может сглаживать короткие углы)":"Сглаживание ВЫКЛ (фиксирует резкие повороты, но чувствительнее к дрожанию)";
    string altHint="";
    if(!isExactSample&&drawCanvas.LastAttemptStroke.Count>2&&!string.IsNullOrEmpty(sample.Dirs)) {
     var raw=drawCanvas.LastAttemptStroke.ToList();
     var toggled=smooth.IsChecked!=true?raw.Select((p,idx)=>idx>0&&idx<raw.Count-1?((raw[idx-1].X+2*p.X+raw[idx+1].X)/4,(raw[idx-1].Y+2*p.Y+raw[idx+1].Y)/4):p).ToList():raw;
     if(string.Equals(Phase6Features.Recognize(toggled,curDist,curTol),sample.Dirs,StringComparison.Ordinal))
      altHint=$" Совет: {(smooth.IsChecked==true?"отключение":"включение")} сглаживания дало бы точное совпадение.";
     else if(curTol<22&&string.Equals(Phase6Features.Recognize(raw,curDist,22.5),sample.Dirs,StringComparison.Ordinal))
      altHint=" Совет: увеличение допуска угла помогло бы распознать эту траекторию.";
    }
    trainImpactText.Text=$"Порог шага {curDist} DIP · допуск ±{curTol:0.#}° · {smoothHint}.{altHint}";
    trainImpactText.Visibility=Visibility.Visible;
    if(tokens.Length==0) {
     if(points.Count>1||drawCanvas.LastAttemptStroke.Count>1) {
      feedbackText.Text=$"Движение короче минимального шага ({curDist} DIP) — проведите линию длиннее.";
      feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
     } else {
      feedbackText.Text="Нарисуйте движение мышью или выберите направления на компасе — действие не выполняется.";
      feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
     }
    } else if(isExactSample) {
     feedbackText.Text=$"✓ Совпадение: {string.Join(", ",tokens.Select(DirectionWord))} · {sample.Label} (без выполнения)";
     feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
    } else if(sampleTokens.Length>0) {
     string diff=CompareSampleAttempt(sampleTokens,tokens);
     feedbackText.Text=diff??"Совпадений среди назначений нет.";
     feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
    } else {
     feedbackText.Text="Совпадений среди назначений нет.";
     feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    }
   } else {
    drawCanvas.DivergenceVertexIndex=-1;
    trainImpactText.Visibility=Visibility.Collapsed;
    assignRow.Visibility=Visibility.Visible;
    modeEditBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
    modeTrainBtn.ClearValue(StyleProperty);
    if(match!=null&&items.IndexOf(match)!=editing) {
     feedbackText.Text=$"Маршрут {string.Join(" → ",tokens)} уже занят: {matchLabel}. Очистите или выберите другой.";
     feedbackText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
     addGestureBtn.IsEnabled=false;
    } else {
     feedbackText.Text=tokens.Length==0?"":editing>=0?"Измените направление или продолжите жест.":"Маршрут свободен.";
     feedbackText.SetResourceReference(TextBlock.ForegroundProperty,tokens.Length==0?"OrbitMuted":"OrbitHomeStatusOk");
     addGestureBtn.IsEnabled=available&&tokens.Length>0&&targetPicker.SelectedItem!=null;
    }
   }
   UpdateReleaseSummary();
  }

  void RebuildBindingsList() {
   bindingsHost.Children.Clear();
   listTitle.Text="Мои жесты   "+(key?["studioGestures"]?["items"]?.AsArray().Count??0);
   removeGesture.IsEnabled=editing>=0&&!trainingMode;
   addGestureBtn.Content=editing>=0?"Сохранить жест":"Добавить жест";
   var items=key?["studioGestures"]?["items"] as JsonArray;
   if(items!=null&&items.Count>0) {
    selectedSampleIndex=Math.Clamp(selectedSampleIndex,0,items.Count-1);
    for(int idx=0;idx<items.Count;idx++) {
     var item=items[idx];
     string dirs=item["directions"]?.ToString()??"";
     var directions=dirs.Split(',',StringSplitOptions.RemoveEmptyEntries);
     string displayPath=string.Join(" · ",directions.Select(DirectionArrow));
     var target=Phase6Features.BaseSectors(key).FirstOrDefault(s=>s["studioSectorId"]?.ToString()==item["targetId"]?.ToString());
     string label=target?["label"]?.ToString()??"Сектор недоступен";
     string fn=target?["function"]?.ToString()??"";

     int capturedIdx=idx;
     string ink=new[]{"#B5A0FF","#64DFBC","#87B9FF","#FFA597","#F6C57B"}[idx%5];
     var thumb=new GestureThumbnail(dirs,StudioTheme.Brush(ink)){Width=28,Height=28};
     var row=WorkspaceGlyphs.Row(label,displayPath,"",ink,"›",thumb);
     var rowCard=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(8,7,8,7),Margin=new Thickness(0,0,0,6),ToolTip=ActionCaption(fn)};
     AutomationProperties.SetName(rowCard,"Жест · "+label+" · "+dirs);
     bool active=idx==(trainingMode?selectedSampleIndex:editing);
     rowCard.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
     if(active)rowCard.SetResourceReference(BorderBrushProperty,"OrbitAccent");else rowCard.BorderBrush=Brushes.Transparent;
     rowCard.Click+=(_,_)=>{
      selectedSampleIndex=capturedIdx;
      if(!trainingMode){editing=capturedIdx;targetPicker.SelectedItem=sectorChoices.FirstOrDefault(c=>c.Sector==target);StartRoute(dirs);}
      else StartRoute("");
      RebuildBindingsList();DrawCompassPath();
     };
     bindingsHost.Children.Add(rowCard);
    }
   } else {
    bindingsHost.Children.Add(new TextBlock{Text="Назначений пока нет. Добавьте направления и действия справа.",TextWrapping=TextWrapping.Wrap});
   }
   UpdateRouteFeedback();
  }

  targetPicker.SelectionChanged+=(_,_)=>UpdateReleaseSummary();
  routeUndoBtn.Click+=(_,_)=>{if(routeHistoryPos<=0)return;routeHistoryPos--;currentDirections=routeHistory[routeHistoryPos];points.Clear();DrawCompassPath();UpdateRouteFeedback();};
  routeRedoBtn.Click+=(_,_)=>{if(routeHistoryPos>=routeHistory.Count-1)return;routeHistoryPos++;currentDirections=routeHistory[routeHistoryPos];points.Clear();DrawCompassPath();UpdateRouteFeedback();};
  routeBackspaceBtn.Click+=(_,_)=>{
   var parts=currentDirections.Split(',',StringSplitOptions.RemoveEmptyEntries);
   if(parts.Length==0)return;
   RecordRoute(string.Join(",",parts.Take(parts.Length-1)));
   points.Clear();DrawCompassPath();UpdateRouteFeedback();
  };
  resetStatsBtn.Click+=(_,_)=>{trainHits=0;trainAttempts=0;UpdateRouteFeedback();};
  trainCheckBtn.Click+=(_,_)=>UpdateRouteFeedback(countTrainingAttempt:true);

  void StartRoute(string route){routeHistory.Clear();routeHistory.Add(route);routeHistoryPos=0;currentDirections=route;DrawCompassPath();UpdateRouteFeedback();}
  clearRoute.Click+=(_,_)=>{RecordRoute("");DrawCompassPath();UpdateRouteFeedback();};
  newGesture.Click+=(_,_)=>{trainingMode=false;editing=-1;StartRoute("");RebuildBindingsList();};
  removeGesture.Click+=(_,_)=>Guard(()=>{
   if(editing<0)return;var config=EnsureGestureConfig();config["items"].AsArray().RemoveAt(editing);
   if(TryCommitGestures(config)){editing=-1;StartRoute("");RebuildBindingsList();}
  });
  drawCanvas.NavigateHistory=redo=>{var b=redo?routeRedoBtn:routeUndoBtn;if(b.IsEnabled)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
  drawCanvas.Recognition=()=> (int.TryParse(stepBox.Text,out int d)?Math.Clamp(d,8,200):30,
   double.TryParse(tolBox.Text.Replace(',','.'),CultureInfo.InvariantCulture,out double t)?Math.Clamp(t,5,22.5):20);
  drawCanvas.RouteChanged+=route=>{RecordRoute(route);UpdateRouteFeedback(countTrainingAttempt:trainingMode&&drawCanvas.LastChangeWasStroke);};

  string draftRoute="";
  modeEditBtn.Click+=(_,_)=>{if(trainingMode){trainingMode=false;StartRoute(draftRoute);RebuildBindingsList();}};
  modeTrainBtn.Click+=(_,_)=>{if(!trainingMode){draftRoute=currentDirections;trainingMode=true;StartRoute(draftRoute);RebuildBindingsList();}};

  applySharedAction=()=>{
   var cfg=EnsureGestureConfig();
   if(!int.TryParse(stepBox.Text,CultureInfo.InvariantCulture,out int dist)||!double.TryParse(tolBox.Text.Replace(',','.'),CultureInfo.InvariantCulture,out double tol))
    throw new InvalidOperationException("Укажите числа для шага (8–200) и допуска (5–22.5).");
   cfg["studioSmooth"]=smooth.IsChecked==true;cfg["minDistance"]=dist;cfg["tolerance"]=tol;
   if(TryCommitGestures(cfg)) {
    status.Text="Общие параметры жестов применены.";
    UpdateRouteFeedback();
   }
  };

  addGestureBtn.Click+=(_,_)=>Guard(()=>{
   if(string.IsNullOrEmpty(currentDirections)||targetPicker.SelectedItem is not GestureSectorChoice choice)return;
   var cfg=EnsureGestureConfig();
   bool temporaryId=choice.Sector["studioSectorId"]==null;
   if(temporaryId)choice.Sector["studioSectorId"]=Guid.NewGuid().ToString("N");
   var arr=cfg["items"] as JsonArray??new JsonArray();
   var assignment=new JsonObject{["directions"]=currentDirections,["targetId"]=choice.Sector["studioSectorId"].ToString()};
   if(editing>=0)arr[editing]=assignment;else arr.Add(assignment);
   cfg["items"]=arr;
   bool accepted;
   try{accepted=TryCommitGestures(cfg);}catch{if(temporaryId)choice.Sector.Remove("studioSectorId");throw;}
   if(accepted) {
    status.Text=editing>=0?"Жест обновлён.":"Жест добавлен.";
    editing=-1;StartRoute("");RebuildBindingsList();
   }
  });

  bool updatingGesture=false;
  void EnableGesture()=>Guard(()=>{
   if(key==null||updatingGesture)return;
   try {
    var cfg=EnsureGestureConfig();cfg["enabled"]=enabled.IsChecked==true;
    TryCommitGestures(cfg);
   } catch {updatingGesture=true;enabled.IsChecked=key["studioGestures"]?["enabled"]?.GetValue<bool>()==true;updatingGesture=false;throw;}
  });
  enabled.Checked+=(_,_)=>{EnableGesture();RefreshEnabledText();};
  enabled.Unchecked+=(_,_)=>{EnableGesture();RefreshEnabledText();};

  RebuildBindingsList();
  void PageMode(){toolsDock.Visibility=tabs.SelectedIndex==1?Visibility.Collapsed:Visibility.Visible;pageSub.Text=tabs.SelectedIndex==1?(menus.Current?.ProfileName+" / "+menus.Current?.Name):"Записывайте действия и выбирайте, как их запускать.";}
  tabs.SelectedIndex=macroTabIndex;PageMode();
  tabs.SelectionChanged+=(_,eventArgs)=>{if(ReferenceEquals(eventArgs.Source,tabs)){macroTabIndex=tabs.SelectedIndex;PageMode();}};
  return InspectorScroll(page);
 }

 void OpenSelectedMacro(bool test) {
  if(macroList?.SelectedItem is not MacroEntry selected)throw new InvalidOperationException("Выберите сохранённый макрос.");
  selectedMacroId=pendingMacroId=selected.Id;pendingMacroTest=test;Navigate(StudioPage.Chains);
 }

 async void RunSelectedMacroWithGuard() {
  if(document==null||macroList?.SelectedItem is not MacroEntry selected)throw new InvalidOperationException("Выберите сохранённый макрос.");
  if(actionRunning)return;
  var fg=MacroSafety.GetForegroundInfo();
  var summary=MacroSafety.Analyze(selected.Value,fg.Title,fg.ProcessName);
  string effects=summary.ExternalActions.Count==0?"Только внутренние шаги без внешнего ввода.":"• "+string.Join("\n• ",summary.ExternalActions);
  string targetDesc=string.IsNullOrWhiteSpace(summary.TargetProcessName)?"Активное окно после сворачивания Studio":$"{summary.TargetProcessName} ({summary.TargetWindowTitle})";
  if(StudioModalHost.Notify(this,
     $"Выполнить макрос «{summary.MacroName}» ({summary.TotalSteps} шагов)?\n\nДействия с внешним эффектом:\n{effects}\n\nЦелевое окно: {targetDesc}\nЕсли активное окно сменится во время воспроизведения, выполнение будет автоматически остановлено.",
     "Подтверждение запуска макроса",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
   return;
  string temporary=null;
  bool hidWindow=false;
  actionRunning=true;
  try {
   var settings=(JsonObject)document.Settings.DeepClone();
   foreach(var p in SettingsDocument.Array(settings,"appProfiles"))foreach(var k in SettingsDocument.Array(p,"pieKeys"))k["enable"]=false;
   int runTimeout=Math.Clamp(selected.Value["timeoutMs"]?.GetValue<int>()??30000,30000,600000);
   string chainId=selected.Id;
   var approvals=new Dictionary<string,string>(scriptApprovals);
   temporary=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"AutoHotPie-macro-"+Guid.NewGuid().ToString("N"));
   System.IO.Directory.CreateDirectory(temporary);
   string path=System.IO.Path.Combine(temporary,"macro.json");
   WorkspaceDocument.WriteAtomic(path,settings);
   status.Text="Выполняется макрос: "+selected.Name;
   WindowState oldState=WindowState;
   if(IsActive){WindowState=WindowState.Minimized;hidWindow=true;}
   await System.Threading.Tasks.Task.Delay(180);
   var guard=new ForegroundWindowGuard();
   guard.CaptureCurrent();
   bool abortedByFocus=false;
   try {
    string result=await System.Threading.Tasks.Task.Run(()=>{
     var copy=WorkspaceDocument.Import(path,temporary);
     using var session=new RuntimeSession();
     try {
      session.Start(copy,true,null,approvals);
      session.RunChain(chainId,false);
      var deadline=DateTime.UtcNow.AddMilliseconds(runTimeout+4000);
      while(DateTime.UtcNow<deadline) {
       if(guard.HasWindowChanged()) {
        abortedByFocus=true;
        session.CancelChain();
        return "window_changed";
       }
       var logJson=JsonNode.Parse(session.ChainLog());
       if(logJson?["status"] is JsonValue state&&logJson["running"]?.ToString() is "0" or "false")
        return state.ToString();
       Thread.Sleep(45);
      }
      session.CancelChain();
      throw new TimeoutException("Время выполнения макроса истекло.");
     } finally {session.Stop();}
    });
    status.Text=abortedByFocus?"Макрос остановлен: сменилось активное окно.":result=="success"?"Макрос выполнен.":"Результат макроса: "+result;
   } finally {
    if(hidWindow&&IsLoaded)WindowState=oldState;
   }
  } catch(Exception error) {
   status.Text="Макрос не выполнен: "+error.GetBaseException().Message;
  } finally {
   actionRunning=false;
   if(temporary!=null)try{System.IO.Directory.Delete(temporary,true);}catch{}
  }
 }

 sealed record MacroEntry(string Id,string Name,JsonObject Value);
 sealed record GestureSectorChoice(JsonObject Sector,string Name);
}
