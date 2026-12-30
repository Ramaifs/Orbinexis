 using System.Text.Json.Nodes;
 using System.Windows;
 using System.Windows.Automation;
 using System.Windows.Controls;
namespace Studio;
#pragma warning disable WPF0001

public sealed partial class ProfileWindow : WorkspaceEditorWindow {
 readonly JsonObject settings;
 readonly RuntimeSession runtime;
 readonly string projectDirectory;
 readonly ListBox profiles=new();
 readonly TextBlock summaryHint=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,16)};
 readonly StackPanel rulePage=new(),keyPage=new(),testPage=new(),conditionRows=new(),appEditor=new();
 readonly WrapPanel nav=new();
 readonly TextBox simClass=new();
 readonly Expander rankPanel=new();
 readonly Button commonMode=new(),appMode=new();
 readonly TextBlock rankCaption=new();
 readonly TextBlock gateExample=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,0)};
 readonly DockPanel profileHead=new(){Margin=new(0,0,0,8)};
 readonly Button checkSectionBtn=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(12,10,12,10)};
 readonly CheckBox profileTriggerToggle=new(){Content="Вызывать профиль клавишей поверх любых окон"};
 readonly Button profileTriggerCaptureBtn=new(){Padding=new Thickness(14,7,14,7),MinHeight=34,FontWeight=FontWeights.SemiBold};
 readonly ComboBox profileTriggerModeBox=new(){ItemsSource=new[]{"Одноразовое нажатие (по умолчанию)","Переключение (1-е — вкл, 2-е — выкл)","Зажатие (отжал — убрать меню Runtime)"}};
 readonly TextBlock profileTriggerExample=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,6,0,0)};
 readonly StackPanel profileTriggerDetails=new(){Margin=new Thickness(0,8,0,0)};
 bool capturingProfileTrigger,checkingMode;
 string currentProfileTriggerKey="";
 int activeProfileTab;
 Button clearConditionBtn;
 Action updateRow;
 readonly TextBlock profileType=new(){FontSize=11.5,Padding=new Thickness(9,5,9,5),VerticalAlignment=VerticalAlignment.Center};
 static string Rules(JsonNode profile) {
  string baseRules=string.Join(", ",SettingsDocument.Array(profile,"ahkHandles").Select(h=>h.ToString().Replace("ahk_exe ","").Replace("ahk_group regApps","Для всех приложений")));
  if(profile?["pieEnableKey"]?["useEnableKey"]?.GetValue<bool>()==true) {
   string keyDisp=HotkeyText.Display(profile["pieEnableKey"]?["enableKey"]?.ToString()??"");
   if(!string.IsNullOrWhiteSpace(keyDisp))return baseRules+"  ·  ⌨ "+keyDisp;
  }
  return baseRules;
 }

 readonly TextBox name=new(),handles=new(){AcceptsReturn=true,MinHeight=65},priority=new(),report=new(){IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=170};
 readonly CheckBox enabled=new(){Content="Профиль включён"};
 readonly CheckBox enableKeyToggle=new(){Content="Использовать дополнительную клавишу"};
 readonly CheckBox enableKeyPassThrough=new(){Content="Передавать обычное действие клавиши"};
 readonly ComboBox enableKeyMode=new(){ItemsSource=new[]{"Переключение (нажал — вкл/выкл)","Удержание (пока клавиша нажата)"}};
 readonly Button enableKeyCaptureBtn=new(){Padding=new Thickness(14,7,14,7),MinHeight=34,FontWeight=FontWeights.SemiBold};
 readonly TextBlock enableKeyConflict=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,6,0,0)};
 readonly StackPanel enableKeyDetails=new(){Margin=new Thickness(0,8,0,0)};
 readonly WrapPanel ruleChips=new(){Margin=new Thickness(0,4,0,8)};
 readonly TextBox quickExeBox=new(){MinWidth=165,VerticalContentAlignment=VerticalAlignment.Center};
 bool capturingEnableKey;
 string currentEnableKey="";
 readonly ComboBox parent=new(){DisplayMemberPath="Name"},manual=new(){DisplayMemberPath="Name"};
 readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap};
 readonly StackPanel profileMenusV31=new();
 readonly TextBlock conditionSummary=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)};
 readonly Expander advancedRules=new(){Header="Расширенные правила AHK",Margin=new Thickness(0,8,0,4)};
 readonly TextBox simExe=new(){Text="notepad.exe"},simTitle=new();
 readonly ComboBox simManual=new(){DisplayMemberPath="Name"};
 readonly TextBlock simResult=new(){TextWrapping=TextWrapping.Wrap,FontSize=12.5,Margin=new Thickness(0,4,0,0)},simSkipDetails=new(){TextWrapping=TextWrapping.Wrap,FontSize=12};
 readonly TextBlock simWinnerName=new(){FontSize=16.5,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,2)};
 readonly TextBlock simStatusPillText=new(){FontSize=11,FontWeight=FontWeights.SemiBold};
 readonly Border simStatusPill=new(){CornerRadius=new CornerRadius(6),Padding=new Thickness(8,3,8,3)};
 readonly TextBlock simPriorityPillText=new(){FontSize=11,FontWeight=FontWeights.SemiBold};
 readonly Border simPriorityPill=new(){CornerRadius=new CornerRadius(6),Padding=new Thickness(8,3,8,3),Margin=new Thickness(6,0,0,0)};
 readonly Border simAccentBar=new(){Width=3.5,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,2,10,2)};
 readonly StackPanel simSkipActions=new(){Margin=new Thickness(0,6,0,2)};
 readonly Expander liveExpander=new(){Header="Ручной выбор в запущенном Runtime и журнал",IsExpanded=false};
 Button editConditionBtn;
 string loadedHandles;
 JsonObject selected;bool loading;
 public JsonArray Result {get;private set;}
 internal bool ChangedFrom(JsonObject target)=>!JsonNode.DeepEquals(target["appProfiles"],Result)||
  !JsonNode.DeepEquals(target["global"]["modernAppearance"],settings["global"]["modernAppearance"]);
 internal void ApplyTo(JsonObject target) {
  target["appProfiles"]=Result.DeepClone();
  MenuAppearanceWindow.CopyValue(target["global"].AsObject(),settings["global"].AsObject(),"modernAppearance");
 }
 JsonArray Items=>SettingsDocument.Array(settings,"appProfiles");
 internal int SelectedProfileIndex=>profiles.SelectedIndex;
 public ProfileWindow(JsonObject source,RuntimeSession session,int initialIndex=0,string projectDirectory=null) {
  StudioTheme.UseSwitch(enabled,enableKeyToggle,enableKeyPassThrough,profileTriggerToggle);
  settings=(JsonObject)source.DeepClone();runtime=session;this.projectDirectory=projectDirectory;
  ThemeMode=ThemeMode.Dark;StudioTheme.Apply(this);
  MinWidth=600;MinHeight=460;
  Width=Math.Min(1120,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));
  Height=Math.Min(830,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));
  ResizeMode=ResizeMode.CanResize;
  Title="Профили и диагностика";
  var shell=new DockPanel{Margin=new Thickness(16)};Content=shell;
  var pageHead=new StackPanel{Margin=new Thickness(0,0,0,12)};
  pageHead.Children.Add(new TextBlock{Text="Профили",FontSize=28,FontWeight=FontWeights.SemiBold});
  var pageSub=new TextBlock{Text="Задайте, какое меню будет открываться в каждом приложении.",FontSize=12.5,Margin=new Thickness(0,2,0,0)};
  pageSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  pageHead.Children.Add(pageSub);
  DockPanel.SetDock(pageHead,Dock.Top);shell.Children.Add(pageHead);

  var bottom=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(buttons,Dock.Right);bottom.Children.Add(buttons);
  message.VerticalAlignment=VerticalAlignment.Center;bottom.Children.Add(message);
  DockPanel.SetDock(bottom,Dock.Bottom);shell.Children.Add(bottom);
  ApplyPending=()=>{Commit();ProfileRules.Validate(settings);MenuAppearance.Validate(settings);var errors=ProfileRules.Conflicts(settings).Where(s=>s.StartsWith("Ошибка:")).ToList();if(errors.Count>0)throw new InvalidOperationException(string.Join("\n",errors));Result=(JsonArray)Items.DeepClone();};
  Button(buttons,"Отмена",()=>Finish(false));
  Button(buttons,"Сохранить профили",()=>{ApplyPending();Finish(true);});
  buttons.Children.OfType<Button>().Last().SetResourceReference(StyleProperty,"OrbitPrimaryButton");

  Border SectionCard(UIElement child,Thickness margin) {
   var c=new Border{Child=child,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(16),Margin=margin};
   c.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
   c.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   return c;
  }

  var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new GridLength(.58,GridUnitType.Star)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(17)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(1.35,GridUnitType.Star)});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});columns.RowDefinitions.Add(new());var pageScroll=new ScrollViewer{Content=columns,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};shell.Children.Add(pageScroll);
  var leftInner=new DockPanel();
  var leftTitle=new TextBlock{Text="Мои профили",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,8),Opacity=0.78};
  leftTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  DockPanel.SetDock(leftTitle,Dock.Top);leftInner.Children.Add(leftTitle);
  var tools=new WrapPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(tools,Dock.Bottom);leftInner.Children.Add(tools);
  profiles.BorderThickness=new Thickness(0);profiles.Background=System.Windows.Media.Brushes.Transparent;
  ScrollViewer.SetHorizontalScrollBarVisibility(profiles,ScrollBarVisibility.Disabled);
  var listRows=new Dictionary<int,ContentControl>();
  FrameworkElement ProfileRow(int index){
   var item=Items[index];
   bool current=ReferenceEquals(item,selected);
   string rules=current?handles.Text.Replace("\r","").Replace("\n",", ").Replace("ahk_exe ","").Replace(CommonHandle,"Общий профиль"):Rules(item);
   bool common=rules.Contains("Общий профиль")||rules.Contains("Для всех приложений");
   if(common&&item["studioProfile"]?["when"]!=null)rules="По условиям окна";
   bool on=current?enabled.IsChecked==true:ProfileRules.Enabled(item);
   return WorkspaceGlyphs.Row(current?name.Text:item["name"]?.ToString(),string.IsNullOrWhiteSpace(rules)?"Выберите приложение":rules,
    common?"Слои":"Профиль",common?"#74DDBB":"#93BDFF",on?"›":"Выкл");
  }
  profiles.ItemTemplate=WorkspaceGlyphs.Template(value=>{
   int index=((Choice)value).Index;
   return listRows[index]=new ContentControl{Content=ProfileRow(index),HorizontalContentAlignment=HorizontalAlignment.Stretch};
  });
  void UpdateRow(){
   if(!loading&&selected!=null&&listRows.TryGetValue(Items.IndexOf(selected),out var row))row.Content=ProfileRow(Items.IndexOf(selected));
  }
  name.TextChanged+=(_,_)=>UpdateRow();
  handles.TextChanged+=(_,_)=>UpdateRow();
  enabled.Checked+=(_,_)=>UpdateRow();enabled.Unchecked+=(_,_)=>UpdateRow();
  updateRow=UpdateRow;
  leftInner.Children.Add(profiles);
  profiles.MinHeight=55;profiles.MaxHeight=390;
  var profileLibrary=SectionCard(leftInner,new Thickness(0,0,0,12));
  var leftStack=new StackPanel();leftStack.Children.Add(profileLibrary);
  var checkSectionTitle=new TextBlock{Text="ДИАГНОСТИКА",FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,2,0,6),Opacity=0.68};
  checkSectionTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  leftStack.Children.Add(checkSectionTitle);
  checkSectionBtn.Content=WorkspaceGlyphs.Row("Проверка","Симуляция окна и живая диагностика","Поиск","#74DDBB","›");
  AutomationProperties.SetName(checkSectionBtn,"Проверка");
  checkSectionBtn.ToolTip="Проверить, какой профиль сработает для окна, и посмотреть диагностику Runtime";
  checkSectionBtn.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");
  checkSectionBtn.SetResourceReference(Control.BorderBrushProperty,"OrbitStroke");
  checkSectionBtn.Click+=(_,_)=>{try{Commit();ShowCheckSection();}catch(Exception ex){message.Text=ex.Message;}};
  leftStack.Children.Add(checkSectionBtn);
  Grid.SetRowSpan(leftStack,2);columns.Children.Add(leftStack);
  Button(tools,"Добавить",()=>{Commit();var p=(JsonObject)Items[0].DeepClone();p["name"]="Новый профиль";p["ahkHandles"]=new JsonArray("ahk_exe notepad.exe");p["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0};Items.Add(p);Refresh(Items.Count-1);});
  Button(tools,"Копия",()=>{Commit();if(selected==null)return;var p=(JsonObject)selected.DeepClone();p["name"]=p["name"]+" — копия";Metadata(p)["id"]=Guid.NewGuid().ToString("N");Items.Add(p);Refresh(Items.Count-1);});
  Button(tools,"Удалить",DeleteProfile);

  var fields=new StackPanel{Margin=new Thickness(0,0,14,18)};
  var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var detailFrame=SectionCard(scroll,new Thickness(0));detailFrame.Padding=new Thickness(18);
  Grid.SetColumn(detailFrame,2);Grid.SetRowSpan(detailFrame,2);columns.Children.Add(detailFrame);
  columns.SizeChanged+=(_,e)=>{
   bool wide=e.NewSize.Width>=720;
   columns.ColumnDefinitions[0].Width=wide?new GridLength(.58,GridUnitType.Star):new GridLength(1,GridUnitType.Star);
   columns.ColumnDefinitions[1].Width=wide?new GridLength(17):new GridLength(0);
   columns.ColumnDefinitions[2].Width=wide?new GridLength(1.35,GridUnitType.Star):new GridLength(0);
   Grid.SetColumnSpan(leftStack,wide?1:3);Grid.SetRowSpan(leftStack,wide?2:1);leftStack.Height=double.NaN;
   leftStack.Margin=wide?new Thickness(0):new Thickness(0,0,0,17);
   Grid.SetColumn(detailFrame,wide?2:0);Grid.SetRow(detailFrame,wide?0:1);Grid.SetColumnSpan(detailFrame,wide?1:3);Grid.SetRowSpan(detailFrame,wide?2:1);
  };
  void Field(Panel target,string caption,Control control){target.Children.Add(new TextBlock{Text=caption,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,5)});target.Children.Add(control);}

  // Card 1 (top): Simulation — winner and reason visible immediately above the fold.
  var simPanel=new StackPanel();
  var simHead=new DockPanel{Margin=new Thickness(0,0,0,8)};
  Button(simHead,"Проверить выбор",RunProfileSimulation);
  var simRunBtn=simHead.Children.OfType<Button>().Last();
  simHead.Children.Remove(simRunBtn);simRunBtn.Margin=new Thickness(0,14,0,4);simRunBtn.HorizontalAlignment=HorizontalAlignment.Stretch;simRunBtn.HorizontalContentAlignment=HorizontalAlignment.Center;
  simRunBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  DockPanel.SetDock(simRunBtn,Dock.Right);
  simHead.Children.Add(new TextBlock{Text="Какой профиль сработает?",FontSize=18,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
  simPanel.Children.Add(simHead);
  AutomationProperties.SetName(simExe,"Симуляция процесса EXE");
  AutomationProperties.SetName(simTitle,"Симуляция заголовка окна");
  AutomationProperties.SetName(simManual,"Симуляция ручного выбора");
  var pickTest=new WrapPanel();
  Button(pickTest,"Выбрать открытое окно",()=>{
   var window=RunningWindowPicker.Pick(DialogOwner);
   if(window==null)return;
   simExe.Text=window.Exe;simTitle.Text=window.Title;simClass.Text=window.ClassName;RunProfileSimulation();
  });
  simPanel.Children.Add(pickTest);
  Field(simPanel,"Приложение · EXE",simExe);Field(simPanel,"Выбор профиля",simManual);
  var contextFields=new StackPanel{Margin=new Thickness(0,8,0,0)};Field(contextFields,"Заголовок окна",simTitle);Field(contextFields,"Класс окна",simClass);
  simPanel.Children.Add(new Expander{Header="Дополнительный контекст",Content=contextFields,IsExpanded=false,Margin=new Thickness(0,8,0,0)});
  var spotHeader=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  simStatusPill.Child=simStatusPillText;
  simPriorityPill.Child=simPriorityPillText;
  simPriorityPill.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
  simPriorityPillText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  spotHeader.Children.Add(simStatusPill);
  spotHeader.Children.Add(simPriorityPill);
  var spotContent=new StackPanel();
  spotContent.Children.Add(spotHeader);
  spotContent.Children.Add(simWinnerName);
  simResult.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  spotContent.Children.Add(simResult);
  var spotRow=new DockPanel();
  DockPanel.SetDock(simAccentBar,Dock.Left);
  spotRow.Children.Add(simAccentBar);
  spotRow.Children.Add(spotContent);
  var spotCard=new Border{Child=spotRow,CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1),Padding=new Thickness(12,11,12,11),Margin=new Thickness(0,10,0,0)};
  spotCard.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  spotCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  simPanel.Children.Add(spotCard);
  simSkipDetails.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  simSkipDetails.Margin=new Thickness(4,6,0,2);
  var simSkipContainer=new StackPanel();
  simSkipContainer.Children.Add(simSkipDetails);
  simSkipContainer.Children.Add(simSkipActions);
  simPanel.Children.Add(new Expander{Header="Причины пропуска остальных профилей",Content=simSkipContainer,IsExpanded=false,Margin=new Thickness(0,8,0,0)});
  var simNote=new TextBlock{Text="Симуляция не переключает активное окно и профиль Runtime.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
  simNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  simPanel.Children.Add(simNote);
  simPanel.Children.Add(simRunBtn);testPage.Children.Add(simPanel);

  enabled.Content="Включён";enabled.Margin=new(10,0,0,0);
  DockPanel.SetDock(enabled,Dock.Right);profileHead.Children.Add(enabled);
  name.FontSize=19;name.FontWeight=FontWeights.SemiBold;
  AutomationProperties.SetName(name,"Название профиля");
  profileHead.Children.Add(name);fields.Children.Add(profileHead);
  fields.Children.Add(nav);
  foreach(var (caption,index) in new[]{("Правила выбора",0),("Меню и клавиши",1)})
   Button(nav,caption,()=>ShowPage(index));
  foreach(var page in new[]{rulePage,keyPage,testPage}){
   page.Margin=new(0,14,0,0);fields.Children.Add(page);
  }
  ShowPage(0);
  var scopeHead=new DockPanel();
  profileType.SetResourceReference(TextBlock.BackgroundProperty,"OrbitSelection");
  profileType.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(profileType,Dock.Right);scopeHead.Children.Add(profileType);
  scopeHead.Children.Add(new TextBlock{Text="Где использовать профиль?",FontSize=17,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
  rulePage.Children.Add(scopeHead);
  var modes=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new(0,10,0,10)};
  modes.SizeChanged+=(_,e)=>modes.Columns=e.NewSize.Width<410?1:2;
  void Mode(Button button,string title,string hint){
   var content=new StackPanel();
   content.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
   var note=new TextBlock{Text=hint,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new(0,4,0,0)};
   note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");content.Children.Add(note);
   button.Content=content;button.Padding=new(12);button.Margin=new(0,3,7,3);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   AutomationProperties.SetName(button,title);modes.Children.Add(button);
  }
  Mode(commonMode,"Общий профиль","Для всех окон, если нет более точного правила.");
  Mode(appMode,"В выбранных приложениях","Добавьте окна из списка или введите имя программы.");
  commonMode.Click+=(_,_)=>{
   if(handles.Text.Trim()=="ahk_group regApps"){UpdateScope();return;}
   if(!string.IsNullOrWhiteSpace(handles.Text)&&StudioModalHost.Notify(DialogOwner,"Убрать привязку к приложениям? Дополнительные условия сохранятся.","Общий профиль",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   handles.Text="ahk_group regApps";
  };
  appMode.Click+=(_,_)=>{
   if(handles.Text.Trim()==CommonHandle)handles.Clear();
   appEditor.Visibility=Visibility.Visible;quickExeBox.Focus();
  };
  rulePage.Children.Add(modes);
  rulePage.Children.Add(appEditor);

  var quickRuleRow=new WrapPanel{Margin=new(0,0,0,4)};
  Button(quickRuleRow,"+ Выбрать окно",()=>{
   var picked=RunningWindowPicker.Pick(DialogOwner,"Выберите приложение для профиля");
   if(picked!=null)AddRuleLine("ahk_exe "+picked.Exe);
  });
  var appLine=new DockPanel();
  DockPanel.SetDock(quickRuleRow,Dock.Right);appLine.Children.Add(quickRuleRow);
  appLine.Children.Add(ruleChips);appEditor.Children.Add(appLine);
  var ahk=new StackPanel();
  advancedRules.Content=ahk;

  var manualAddRow=new DockPanel{Margin=new Thickness(0,0,0,8)};
  var addExeBtn=new Button{Content="+ Добавить .exe",Padding=new Thickness(10,5,10,5),Margin=new Thickness(8,0,0,0)};
  addExeBtn.Click+=(_,_)=>{
   string raw=quickExeBox.Text.Trim();
   if(string.IsNullOrEmpty(raw))return;
   if(!raw.StartsWith("ahk_",StringComparison.OrdinalIgnoreCase)) {
    if(!raw.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))raw+=".exe";
    raw="ahk_exe "+raw;
   }
   AddRuleLine(raw);
   quickExeBox.Clear();
  };
  DockPanel.SetDock(addExeBtn,Dock.Right);
  manualAddRow.Children.Add(addExeBtn);
  quickExeBox.ToolTip="Введите имя процесса, например Code.exe или Photoshop.exe";
  AutomationProperties.SetName(quickExeBox,"Имя процесса для добавления в профиль");
  manualAddRow.Children.Add(quickExeBox);
  appEditor.Children.Add(manualAddRow);
  manualAddRow.Margin=new(0,0,0,4);

  var manualRulesNote=new TextBlock {
   Text="Текстовый список правил (по одному на строку).\nПримеры: ahk_exe notepad.exe, ahk_class CabinetWClass.\nЗапасной профиль: ahk_group regApps.",
   TextWrapping=TextWrapping.Wrap,FontSize=11.5,Margin=new Thickness(0,2,0,5)
  };
  manualRulesNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  ahk.Children.Add(manualRulesNote);
  System.Windows.Automation.AutomationProperties.SetName(handles,"Правила AHK");
  handles.TextChanged+=(_,_)=>{if(!loading)RefreshRuleChips();};
  ahk.Children.Add(handles);

  rulePage.Children.Add(HeadingForConditions());
  rulePage.Children.Add(conditionRows);
  conditionSummary.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  rulePage.Children.Add(conditionSummary);
  var toolsRow=new WrapPanel();
  Button(toolsRow,"+ Добавить условие",AddCondition);
  editConditionBtn=toolsRow.Children.OfType<Button>().Last();
  Button(toolsRow,"Группы и исключения…",()=>{
   if(selected==null)return;
   var condition=new ConditionWindow(selected["studioProfile"]?["when"] as JsonObject??NewCondition(),ProfileRules.ConditionKinds){Owner=DialogOwner};
   if(StudioModalHost.Show(DialogOwner,condition)!=true)return;
   ProfileRules.ValidateCondition(condition.Result);
   Metadata(selected)["when"]=condition.Result.DeepClone();
   RefreshConditionSummary();
  });
  Button(toolsRow,"Убрать условия",()=>{selected?["studioProfile"]?.AsObject().Remove("when");RefreshConditionSummary();});
  clearConditionBtn=toolsRow.Children.OfType<Button>().Last();
  rulePage.Children.Add(toolsRow);
  var rankBody=new StackPanel();
  Field(rankBody,"Приоритет",priority);
  rankBody.Children.Add(TranslatorSurface.Text("Выигрывает большее число. При равенстве выбирается первый профиль в списке.",12,false,"OrbitMuted"));
  priority.TextChanged+=(_,_)=>rankCaption.Text="Если совпало несколько профилей   ·   Приоритет "+priority.Text;
  rankCaption.TextWrapping=TextWrapping.Wrap;
  rankPanel.Header=rankCaption;rankPanel.Content=rankBody;rankPanel.Margin=new(0,10,0,0);
  rulePage.Children.Add(rankPanel);rulePage.Children.Add(advancedRules);
  var summaryRow=new DockPanel();
  var check=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  Button(check,"Проверить",()=>ShowPage(2));
  DockPanel.SetDock(check,Dock.Right);summaryRow.Children.Add(check);
  summaryHint.VerticalAlignment=VerticalAlignment.Center;summaryHint.Margin=new(0,0,10,0);
  summaryRow.Children.Add(summaryHint);
  var summaryBox=SectionCard(summaryRow,new Thickness(0,8,0,0));
  summaryBox.Padding=new(12,6,8,6);summaryBox.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  rulePage.Children.Add(summaryBox);
  enabled.Checked+=(_,_)=>UpdateScope();enabled.Unchecked+=(_,_)=>UpdateScope();
  keyPage.Children.Add(new TextBlock{Text="Меню профиля",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,10)});
  keyPage.Children.Add(profileMenusV31);

  var triggerPanel=new StackPanel();
  triggerPanel.Children.Add(new TextBlock{Text="Вызов профиля по клавише",FontSize=15.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  var triggerDesc=new TextBlock {
   Text="Позволяет вызвать этот профиль и его меню поверх любого окна без переключения правил.",
   FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)
  };
  triggerDesc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  triggerPanel.Children.Add(triggerDesc);
  profileTriggerToggle.Margin=new Thickness(0,0,0,4);
  AutomationProperties.SetName(profileTriggerToggle,"Вызывать профиль клавишей");
  triggerPanel.Children.Add(profileTriggerToggle);
  var trigCaptureRow=new DockPanel{Margin=new Thickness(0,4,0,8)};
  profileTriggerCaptureBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(profileTriggerCaptureBtn,"Клавиша вызова профиля");
  var clearTrigBtn=new Button{Content="Сбросить",Padding=new Thickness(10,6,10,6),Margin=new Thickness(8,0,0,0)};
  clearTrigBtn.Click+=(_,_)=>{
   capturingProfileTrigger=false;
   currentProfileTriggerKey="";
   profileTriggerToggle.IsChecked=false;
   SaveProfileTriggerToSelected();
   RefreshProfileTriggerUi();
  };
  DockPanel.SetDock(clearTrigBtn,Dock.Right);
  trigCaptureRow.Children.Add(clearTrigBtn);
  trigCaptureRow.Children.Add(profileTriggerCaptureBtn);
  profileTriggerDetails.Children.Add(trigCaptureRow);
  AutomationProperties.SetName(profileTriggerModeBox,"Режим вызова профиля");
  Field(profileTriggerDetails,"Режим клавиши вызова",profileTriggerModeBox);
  profileTriggerExample.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  profileTriggerDetails.Children.Add(profileTriggerExample);
  triggerPanel.Children.Add(profileTriggerDetails);

  profileTriggerToggle.Checked+=(_,_)=>{if(!loading){SaveProfileTriggerToSelected();RefreshProfileTriggerUi();}};
  profileTriggerToggle.Unchecked+=(_,_)=>{if(!loading){capturingProfileTrigger=false;SaveProfileTriggerToSelected();RefreshProfileTriggerUi();}};
  profileTriggerModeBox.SelectionChanged+=(_,_)=>{if(!loading){SaveProfileTriggerToSelected();RefreshProfileTriggerUi();}};
  profileTriggerCaptureBtn.Click+=(_,_)=>{
   capturingProfileTrigger=!capturingProfileTrigger;
   RefreshProfileTriggerUi();
   if(capturingProfileTrigger)profileTriggerCaptureBtn.Focus();
  };
  profileTriggerCaptureBtn.LostKeyboardFocus+=(_,_)=>{if(capturingProfileTrigger){capturingProfileTrigger=false;RefreshProfileTriggerUi();}};
  profileTriggerCaptureBtn.PreviewKeyDown+=(_,e)=>{
   if(!capturingProfileTrigger)return;
   var k=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
   if(k==System.Windows.Input.Key.Escape){capturingProfileTrigger=false;RefreshProfileTriggerUi();e.Handled=true;return;}
   string ahkKey=CaptureKeyToAhk(e);
   if(string.IsNullOrEmpty(ahkKey))return;
   e.Handled=true;
   capturingProfileTrigger=false;
   currentProfileTriggerKey=ahkKey;
   profileTriggerToggle.IsChecked=true;
   SaveProfileTriggerToSelected();
   RefreshProfileTriggerUi();
  };
  var triggerCard=new Border{Child=triggerPanel,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,14)};
  triggerCard.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  triggerCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  keyPage.Children.Add(triggerCard);

  var enableKeyPanel=new StackPanel();
  enableKeyPanel.Children.Add(new TextBlock{Text="Дополнительная клавиша для всех меню",FontSize=15.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  var enableKeyDesc=new TextBlock {
   Text="Когда профиль уже выбран, эта клавиша разрешает вызов его меню. Для смены профиля используйте правила или меню в трее.",
   FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)
  };
  enableKeyDesc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  enableKeyPanel.Children.Add(enableKeyDesc);
  enableKeyToggle.Margin=new Thickness(0,0,0,4);
  AutomationProperties.SetName(enableKeyToggle,"Использовать дополнительную клавишу");
  enableKeyPanel.Children.Add(enableKeyToggle);

  var keyCaptureRow=new DockPanel{Margin=new Thickness(0,4,0,8)};
  enableKeyCaptureBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(enableKeyCaptureBtn,"Записать дополнительную клавишу");
  var clearEnableKeyBtn=new Button{Content="Сбросить",Padding=new Thickness(10,6,10,6),Margin=new Thickness(8,0,0,0)};
  clearEnableKeyBtn.Click+=(_,_)=>{
   capturingEnableKey=false;
   currentEnableKey="capslock";
   SaveEnableKeyToSelected();
   RefreshEnableKeyUi();
  };
  DockPanel.SetDock(clearEnableKeyBtn,Dock.Right);
  keyCaptureRow.Children.Add(clearEnableKeyBtn);
  keyCaptureRow.Children.Add(enableKeyCaptureBtn);
  enableKeyDetails.Children.Add(keyCaptureRow);
  Field(enableKeyDetails,"Режим клавиши",enableKeyMode);
  enableKeyPassThrough.Margin=new Thickness(0,8,0,0);
  enableKeyDetails.Children.Add(enableKeyPassThrough);
  enableKeyDetails.Children.Add(enableKeyConflict);enableKeyDetails.Children.Add(gateExample);
  enableKeyPanel.Children.Add(enableKeyDetails);

  enableKeyToggle.Checked+=(_,_)=>{if(!loading){SaveEnableKeyToSelected();RefreshEnableKeyUi();}};
  enableKeyToggle.Unchecked+=(_,_)=>{if(!loading){capturingEnableKey=false;SaveEnableKeyToSelected();RefreshEnableKeyUi();}};
  enableKeyMode.SelectionChanged+=(_,_)=>{if(!loading){SaveEnableKeyToSelected();RefreshEnableKeyUi();}};
  enableKeyPassThrough.Checked+=(_,_)=>{if(!loading){SaveEnableKeyToSelected();RefreshEnableKeyUi();}};
  enableKeyPassThrough.Unchecked+=(_,_)=>{if(!loading){SaveEnableKeyToSelected();RefreshEnableKeyUi();}};
  enableKeyCaptureBtn.Click+=(_,_)=>{
   capturingEnableKey=!capturingEnableKey;
   RefreshEnableKeyUi();
   if(capturingEnableKey)enableKeyCaptureBtn.Focus();
  };
  enableKeyCaptureBtn.LostKeyboardFocus+=(_,_)=>{if(capturingEnableKey){capturingEnableKey=false;RefreshEnableKeyUi();}};
  enableKeyCaptureBtn.PreviewKeyDown+=(_,e)=>{
   if(!capturingEnableKey)return;
   var k=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
   if(k==System.Windows.Input.Key.Escape){capturingEnableKey=false;RefreshEnableKeyUi();e.Handled=true;return;}
   string ahkKey=CaptureKeyToAhk(e);
   if(string.IsNullOrEmpty(ahkKey))return;
   e.Handled=true;
   capturingEnableKey=false;
   currentEnableKey=ahkKey;
   enableKeyToggle.IsChecked=true;
   SaveEnableKeyToSelected();
   RefreshEnableKeyUi();
  };
  var enableKeyCard=new Border{Child=enableKeyPanel,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,16)};
  enableKeyCard.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  enableKeyCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  keyPage.Children.Add(enableKeyCard);
  var profileAppearance=new DockPanel{Margin=new Thickness(0,22,0,18)};Button(profileAppearance,"Настроить оформление",EditProfileAppearance);DockPanel.SetDock(profileAppearance.Children[0],Dock.Right);profileAppearance.Children.Add(new TextBlock{Text="Оформление",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});keyPage.Children.Add(profileAppearance);


  // Card 4: Inheritance & Checks
  var inheritCard=new StackPanel();
  inheritCard.Children.Add(new TextBlock{Text="Наследование и проверки",FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  parent.ToolTip="Дочернее меню заменяет родительское по горячей клавише целиком, включая подменю. Отключённое дочернее меню подавляет наследуемое. Правила окна, приоритет и клавиша включения задаются отдельно.";
  Field(inheritCard,"Наследовать меню профиля",parent);
  var inheritanceTools=new WrapPanel{Margin=new Thickness(0,4,0,0)};inheritCard.Children.Add(inheritanceTools);
  Button(inheritanceTools,"Только меню родителя",()=>{Commit();if(string.IsNullOrEmpty(selected["studioProfile"]?["parentId"]?.ToString()))throw new InvalidOperationException("Сначала выберите родителя.");selected["pieKeys"]=new JsonArray();message.Text="Локальные меню удалены из копии. Используются меню родителя.";});
  Button(inheritanceTools,"Копировать наследуемые меню",()=>{Commit();selected["pieKeys"]=ProfileRules.EffectiveKeys(Items,Items.IndexOf(selected));message.Text="Наследуемые меню скопированы для редактирования в основном окне.";});
  var appearanceTools=new WrapPanel();inheritCard.Children.Add(appearanceTools);
  Button(appearanceTools,"Оформление профиля…",EditProfileAppearance);
  Button(appearanceTools,"Просмотр меню профиля…",()=>PreviewProfileMenus());
  var checks=new WrapPanel();inheritCard.Children.Add(checks);
  Button(checks,"Проверить конфликты и совместимость",()=>{Commit();var lines=ProfileRules.Conflicts(settings).Concat(ProfileRules.Compatibility(settings)).ToList();report.Text=lines.Count==0?"Конфликтов и неподдержанных команд не найдено.":string.Join("\n",lines);liveExpander.IsExpanded=true;ShowPage(2);});
  Button(checks,"Проверить сочетания в Windows",()=>{Commit();report.Text=string.Join("\n",SystemHotkeyCheck.Check(settings));liveExpander.IsExpanded=true;ShowPage(2);});
  keyPage.Children.Add(SectionCard(new Expander{Header="Наследование и проверки",Content=inheritCard,IsExpanded=false},new Thickness(0,0,0,12)));

  // Card 5: Live Runtime override & report (collapsible)
  var liveCard=new StackPanel();
  Field(liveCard,"Профиль до возврата в Авто",manual);
  var controls=new WrapPanel{Margin=new Thickness(0,6,0,0)};liveCard.Children.Add(controls);
  Button(controls,"Переключить",()=>{if(manual.SelectedItem is Choice choice)runtime.SelectProfile(choice.Index);message.Text="Команда отправлена. Обновите диагностику для подтверждения.";});
  Button(controls,"Обновить диагностику",()=>{ReadDiagnostics();liveExpander.IsExpanded=true;ShowPage(2);});
  var liveNote=new TextBlock{Text="Переключение относится к профилям последнего запуска. После редактирования сохраните проект и перезапустите меню.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,6,0,8)};
  liveNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  liveCard.Children.Add(liveNote);
  liveCard.Children.Add(report);
  liveExpander.Content=liveCard;
  testPage.Children.Add(liveExpander);

  profiles.SelectionChanged+=(_,_)=>{if(loading)return;int previous=selected==null?-1:Items.IndexOf(selected);try{Commit();Select();if(checkingMode)ShowPage(activeProfileTab);}catch(Exception e){loading=true;profiles.SelectedIndex=previous;loading=false;message.Text=e.Message;}};
  profiles.PreviewMouseLeftButtonDown+=(_,_)=>{if(checkingMode)Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{if(checkingMode)ShowPage(activeProfileTab);}));};
  // Runtime indices refer to the unchanged snapshot passed on opening, not to edits in this dialog.
  manual.ItemsSource=new[]{new Choice(0,"","Авто")}.Concat(runtime.ProfileNames.Select((name,i)=>new Choice(i+1,"",name))).ToList();manual.SelectedIndex=0;
  Refresh(initialIndex);
  try{RunProfileSimulation();}catch(Exception){}
 }
 void EditProfileAppearance() {
  if(selected==null)return;
  Commit();
  var dialog=new MenuAppearanceWindow(settings,projectDirectory,MenuAppearanceWindow.Scope.Profile,Items.IndexOf(selected)){Owner=DialogOwner};
  if(StudioModalHost.Show(DialogOwner,dialog)!=true||!dialog.Changed)return;
  message.Text="Оформление обновлено в черновике профилей.";
 }
 void PreviewProfileMenus(int startIndex=0) {
  if(selected==null)return;
  Commit();
  var effective=ProfileRules.Materialize(settings);
  var active=effective["appProfiles"][Items.IndexOf(selected)];
  string profileName=active["name"]?.ToString()??"Профиль";
  var choices=SettingsDocument.Array(active,"pieKeys").Where(ProfileRules.Enabled)
   .SelectMany(key=>MenuNavigator.ForKey(key.AsObject(),profileName))
   .Select(menu=>new ProfileMenuChoice(menu,$"{menu.KeyName} / {menu.Name}")).ToList();
  if(choices.Count==0){message.Text="В выбранном профиле нет доступных меню.";return;}
  var dialog=new Window{Title="Меню профиля · "+profileName,Width=640,SizeToContent=SizeToContent.Height,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=DialogOwner};
  StudioTheme.Apply(dialog);
  var panel=new StackPanel{Margin=new Thickness(18)};dialog.Content=panel;
  var picker=new ComboBox{ItemsSource=choices,DisplayMemberPath="Name",SelectedIndex=Math.Clamp(startIndex,0,choices.Count-1)};
  System.Windows.Automation.AutomationProperties.SetName(picker,"Меню профиля");
  panel.Children.Add(picker);
  var tools=new WrapPanel{Margin=new Thickness(0,8,0,0)};panel.Children.Add(tools);
  Button(tools,"Предпросмотр меню",()=>ShowMenu(false));
  Button(tools,"Тест меню",()=>ShowMenu(true));
  tools.Children.Add(new Button{Content="Закрыть",IsCancel=true});
  StudioModalHost.Show(DialogOwner,dialog,closeOnBackdropClick:true);

  void ShowMenu(bool simulate) {
   if(picker.SelectedItem is ProfileMenuChoice item)
    StudioModalHost.Show(DialogOwner,new MenuTestWindow(effective,item.Menu.Key,item.Menu.Menu,projectDirectory,simulate){Owner=DialogOwner});
  }
 }
 void Button(Panel panel,string title,Action handler){var b=new Button{Content=title,Margin=new Thickness(0,5,7,5),Padding=new Thickness(8,5,8,5)};b.Click+=(_,_)=>{try{handler();}catch(Exception e){message.Text=e.Message;}};panel.Children.Add(b);}
 static JsonObject Metadata(JsonObject profile) {
  profile["studioProfile"]??=new JsonObject();
  return profile["studioProfile"].AsObject();
 }
 void DeleteProfile() {
  if(selected==null||Items.Count==1)throw new InvalidOperationException("Должен остаться хотя бы один профиль.");
  int index=Items.IndexOf(selected);
  string id=ProfileRules.Id(selected,index);
  if(Items.Any(p=>p["studioProfile"]?["parentId"]?.ToString()==id))
   throw new InvalidOperationException("Сначала измените родителя у дочерних профилей.");
  // Keep the IDs of legacy profiles whose positions will shift.
  for(int i=index+1;i<Items.Count;i++) {
   var profile=Items[i].AsObject();
   if(profile["studioProfile"]?["id"]==null)Metadata(profile)["id"]=ProfileRules.Id(profile,i);
  }
  Items.RemoveAt(index);selected=null;Refresh(0);
 }
 void Commit() {
  if(selected==null)return;
  if(Condition!=null)ProfileRules.ValidateCondition(Condition);
  if(string.IsNullOrWhiteSpace(name.Text))throw new InvalidOperationException("Укажите название.");
  if(!int.TryParse(priority.Text,out int rank))throw new InvalidOperationException("Приоритет должен быть целым числом.");
  var rules=handles.Text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  if(rules.Length==0){ShowPage(0);advancedRules.IsExpanded=true;throw new InvalidOperationException("Укажите EXE или класс окна.");}
  if(handles.Text!=loadedHandles) {
   selected["ahkHandles"]=new JsonArray(rules.Select(r=>(JsonNode)JsonValue.Create(ProfileRules.Handle(r))).ToArray());
   loadedHandles=handles.Text;
  }
  if(name.Text!=selected["name"]?.ToString())selected["name"]=name.Text;
  bool isEnabled=enabled.IsChecked==true;
  if(isEnabled!=ProfileRules.Enabled(selected))selected["enable"]=isEnabled;
  if(rank!=ProfileRules.Priority(selected))Metadata(selected)["priority"]=rank;
  if(parent.SelectedItem is Choice choice&&choice.Id!=(selected["studioProfile"]?["parentId"]?.ToString()??""))
   Metadata(selected)["parentId"]=choice.Id;
 }
 void Refresh(int index){loading=true;profiles.ItemsSource=Items.Select((p,i)=>new Choice(i,ProfileRules.Id(p,i),$"{p["name"]}  ·  #{ProfileRules.Priority(p)}"+(ProfileRules.Enabled(p)?"":" · выкл"))).ToList();simManual.ItemsSource=new[]{new Choice(-1,"","Авто")}.Concat(Items.Select((p,i)=>new Choice(i,ProfileRules.Id(p,i),p["name"]?.ToString()))).ToList();if(simManual.SelectedIndex<0)simManual.SelectedIndex=0;profiles.SelectedIndex=index;loading=false;Select();}
 public enum ProfileSkipKind { Disabled, AppRuleMismatch, ConditionMismatch, LowerPriority, FallbackUnused, ManualOverride }
 public sealed record ProfileSkipEntry(int Index,string Name,ProfileSkipKind Kind,string Reason);
 public sealed record ProfileSimulationReport(int WinnerIndex,string WinnerName,string Summary,IReadOnlyList<ProfileSkipEntry> Skipped);

 public static ProfileSimulationReport EvaluateSimulation(JsonArray items,string exe,string title,int manualChoice,string windowClass="",Func<string,bool> running=null) {
  exe=(exe??"").Trim();title=(title??"").Trim();
  var skipped=new List<ProfileSkipEntry>();
  if(manualChoice>=0&&manualChoice<items.Count) {
   string mName=items[manualChoice]["name"]?.ToString()??"Профиль";
   for(int i=0;i<items.Count;i++) {
    if(i==manualChoice)continue;
    string pName=items[i]["name"]?.ToString()??$"Профиль {i+1}";
    skipped.Add(new(i,pName,ProfileSkipKind.ManualOverride,"уступил ручному выбору"));
   }
   return new(manualChoice,mName,$"Результат: {mName}\nПричина: Ручной выбор имеет приоритет над правилами приложений, условиями и приоритетом.",skipped);
  }
  var ctx=new SectorContext(Exe:exe,Title:title,WindowClass:windowClass,AppRunning:running);
  var candidates=new List<(int Index,string Name,bool IsFallback,int Priority,string Note,bool HasCondition)>();
  var preReasons=new Dictionary<int,(ProfileSkipKind Kind,string Text)>();
  for(int i=0;i<items.Count;i++) {
   var p=items[i];string pName=p["name"]?.ToString()??$"Профиль {i+1}";
   if(!ProfileRules.Enabled(p)){preReasons[i]=(ProfileSkipKind.Disabled,"отключён");continue;}
   var rules=SettingsDocument.Array(p,"ahkHandles").Select(h=>ProfileRules.Handle(h.ToString())).ToArray();
   bool isFallback=rules.Contains("ahk_group regApps",StringComparer.OrdinalIgnoreCase);
   bool matchedApp=rules.Any(r=>
    r.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase)&&string.Equals(r[10..].Trim(),windowClass,StringComparison.OrdinalIgnoreCase)||
    r.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)&&string.Equals(r[8..].Trim(),exe,StringComparison.OrdinalIgnoreCase));
   if(!isFallback&&!matchedApp){preReasons[i]=(ProfileSkipKind.AppRuleMismatch,$"нет совпадения правила для {exe}");continue;}
   bool hasCond=p["studioProfile"]?["when"] is JsonNode;
   bool extraOk=!hasCond||Phase6Features.Matches(p["studioProfile"]["when"],ctx);
   if(!extraOk){preReasons[i]=(ProfileSkipKind.ConditionMismatch,"дополнительное условие не выполнено");continue;}
   bool fallback=isFallback&&!matchedApp&&!hasCond;
   candidates.Add((i,pName,fallback,ProfileRules.Priority(p),fallback?"Общий профиль":matchedApp?"Совпало правило "+exe:"Условия для всех окон",hasCond));
  }
  var specific=candidates.Where(c=>!c.IsFallback).OrderByDescending(c=>c.Priority).ThenBy(c=>c.Index).FirstOrDefault();
  var chosen=candidates.Any(c=>!c.IsFallback)?specific:candidates.OrderByDescending(c=>c.Priority).ThenBy(c=>c.Index).FirstOrDefault();
  for(int i=0;i<items.Count;i++) {
   if(chosen.Name!=null&&i==chosen.Index)continue;
   string pName=items[i]["name"]?.ToString()??$"Профиль {i+1}";
   if(preReasons.TryGetValue(i,out var r))skipped.Add(new(i,pName,r.Kind,r.Text));
   else {
    var cand=candidates.First(c=>c.Index==i);
    if(cand.IsFallback&&!chosen.IsFallback)
     skipped.Add(new(i,pName,ProfileSkipKind.FallbackUnused,"запасной профиль не потребовался"));
    else {
     string why=cand.Priority<chosen.Priority
      ?$"уступил по приоритету (#{cand.Priority} против #{chosen.Priority})"
      :$"одинаковый приоритет (#{cand.Priority}), но стоит ниже в списке (№{cand.Index+1} против №{chosen.Index+1})";
     skipped.Add(new(i,pName,ProfileSkipKind.LowerPriority,why));
    }
   }
  }
  if(chosen.Name==null)
   return new(-1,null,$"Результат: нет совпадений для «{exe}».",skipped);
  int samePriorityCount=candidates.Count(c=>!c.IsFallback&&c.Priority==chosen.Priority);
  string condNote=chosen.HasCondition?" · доп. условие выполнено":"";
  string reason=chosen.IsFallback?"Совпавших правил приложений нет, применён запасной профиль.":
   samePriorityCount>1?$"Одинаковый приоритет (#{chosen.Priority}): выбран первый по порядку списка (№{chosen.Index+1}, {chosen.Note}{condNote}).":
   $"Наибольший приоритет (#{chosen.Priority}, позиция №{chosen.Index+1}): {chosen.Note}{condNote}.";
  return new(chosen.Index,chosen.Name,$"Результат: {chosen.Name}\nПричина: {reason}",skipped);
 }

 void JumpToProfileIssue(int profileIndex,ProfileSkipKind kind) {
  if(kind==ProfileSkipKind.ManualOverride){simManual.SelectedIndex=0;RunProfileSimulation();return;}
  if(profileIndex<0||profileIndex>=Items.Count)return;
  profiles.SelectedIndex=profileIndex;
  ShowPage(0);rankPanel.IsExpanded=kind==ProfileSkipKind.LowerPriority;
  advancedRules.IsExpanded=kind==ProfileSkipKind.AppRuleMismatch;
  Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
   switch(kind) {
    case ProfileSkipKind.Disabled:enabled.Focus();enabled.BringIntoView();break;
    case ProfileSkipKind.AppRuleMismatch:handles.Focus();handles.BringIntoView();break;
    case ProfileSkipKind.ConditionMismatch:editConditionBtn?.Focus();conditionSummary.BringIntoView();break;
    case ProfileSkipKind.LowerPriority:priority.Focus();priority.SelectAll();priority.BringIntoView();break;
    default:handles.Focus();handles.BringIntoView();break;
   }
  }));
 }

 void RunProfileSimulation() {
  Commit();
  int manualChoice=(simManual.SelectedItem as Choice)?.Index??-1;
  var sim=EvaluateSimulation(Items,simExe.Text,simTitle.Text,manualChoice,simClass.Text,IsRunning);
  simResult.Text=sim.Summary;
  if(sim.WinnerIndex>=0&&sim.WinnerIndex<Items.Count) {
   var winObj=Items[sim.WinnerIndex];
   bool isFallback=sim.Summary.Contains("запасной профиль",StringComparison.OrdinalIgnoreCase);
   simWinnerName.Text=$"Результат: {sim.WinnerName??"Профиль"}";
   simStatusPillText.Text=isFallback?"◌ Запасной профиль":"✓ Сработал профиль";
   simStatusPill.Background=StudioTheme.Brush(isFallback?"#2B2742":"#17382F");
   simStatusPillText.Foreground=StudioTheme.Brush(isFallback?"#C5B3FF":"#7CE6BD");
   simAccentBar.Background=StudioTheme.Brush(isFallback?"#9A86F5":"#51C796");
   simPriorityPillText.Text=$"Приоритет #{ProfileRules.Priority(winObj)}";
   simPriorityPill.Visibility=Visibility.Visible;
   int reasonAt=sim.Summary.IndexOf("Причина:",StringComparison.Ordinal);
   simResult.Text=reasonAt>=0?sim.Summary[(reasonAt+8)..].Trim():sim.Summary;
  } else {
   simWinnerName.Text="Профиль не найден";
   simStatusPillText.Text="⚠ Нет совпадений";
   simStatusPill.Background=StudioTheme.Brush("#3A1F26");
   simStatusPillText.Foreground=StudioTheme.Brush("#FF8B99");
   simAccentBar.Background=StudioTheme.Brush("#FF6E80");
   simPriorityPill.Visibility=Visibility.Collapsed;
   simResult.Text=sim.Summary;
  }
  simSkipDetails.Text=sim.Skipped.Count==0?"Других профилей нет.":string.Join("\n",sim.Skipped.Select(s=>$"• {s.Name}: {s.Reason}"));
  simSkipActions.Children.Clear();
  foreach(var skip in sim.Skipped) {
   var row=new DockPanel{Margin=new Thickness(0,5,0,0)};
   string btnCaption=skip.Kind switch {
    ProfileSkipKind.Disabled=>"Включить",
    ProfileSkipKind.AppRuleMismatch=>"К правилу",
    ProfileSkipKind.ConditionMismatch=>"К условию",
    ProfileSkipKind.LowerPriority=>"К приоритету",
    ProfileSkipKind.ManualOverride=>"В Авто",
    _=>"Открыть"
   };
   string tagCaption=skip.Kind switch {
    ProfileSkipKind.Disabled=>"Выкл",
    ProfileSkipKind.AppRuleMismatch=>"Приложение",
    ProfileSkipKind.ConditionMismatch=>"Условие",
    ProfileSkipKind.LowerPriority=>"Приоритет",
    ProfileSkipKind.ManualOverride=>"Ручной",
    _=>"Запасной"
   };
   int idx=skip.Index;var k=skip.Kind;
   var jump=new Button{Content=btnCaption,Padding=new Thickness(9,3,9,3),MinHeight=26,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
   jump.SetResourceReference(StyleProperty,"OrbitGhostButton");
   AutomationProperties.SetName(jump,$"{btnCaption} · {skip.Name}");
   jump.Click+=(_,_)=>JumpToProfileIssue(idx,k);
   DockPanel.SetDock(jump,Dock.Right);row.Children.Add(jump);
   var tagPill=new Border{CornerRadius=new CornerRadius(5),Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
   tagPill.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
   var tagTxt=new TextBlock{Text=tagCaption,FontSize=10.5,FontWeight=FontWeights.SemiBold};
   tagTxt.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
   tagPill.Child=tagTxt;
   DockPanel.SetDock(tagPill,Dock.Left);row.Children.Add(tagPill);
   var desc=new TextBlock{Text=$"{skip.Name} — {skip.Reason}",FontSize=11.5,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
   desc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   row.Children.Add(desc);
   simSkipActions.Children.Add(row);
  }
 }

 void AddRuleLine(string rule) {
  var list=handles.Text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToList();
  list.RemoveAll(r=>r.Equals("ahk_group regApps",StringComparison.OrdinalIgnoreCase));
  if(!list.Any(r=>r.Equals(rule,StringComparison.OrdinalIgnoreCase)))list.Add(rule);
  handles.Text=string.Join("\n",list);
  RefreshRuleChips();
 }

 void RemoveRuleLine(string rule) {
  var list=handles.Text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
   .Where(r=>!r.Equals(rule,StringComparison.OrdinalIgnoreCase)).ToList();
  handles.Text=string.Join("\n",list);
  RefreshRuleChips();
 }

 void RefreshRuleChips() {
  UpdateScope();
  ruleChips.Children.Clear();
  var list=handles.Text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  if(list.Length==0) {
   var empty=new TextBlock{Text="Выберите окно или введите имя программы, например firefox.exe.",TextWrapping=TextWrapping.Wrap,FontSize=12};
   empty.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   ruleChips.Children.Add(empty);
   return;
  }
  foreach(string raw in list) {
   string ruleCopy=raw;
   string label=raw.Equals("ahk_group regApps",StringComparison.OrdinalIgnoreCase)?"Все остальные (запасной)"
    :raw.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)?"Приложение: "+raw[8..].Trim()
    :raw.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase)?"Класс окна: "+raw[10..].Trim()
    :raw;
   var chipPanel=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var lbl=new TextBlock{Text=label,FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
   chipPanel.Children.Add(lbl);
   var rm=new Button{Content="×",Padding=new Thickness(4,0,4,0),MinHeight=20,MinWidth=20,FontSize=12,BorderThickness=new Thickness(0),Background=System.Windows.Media.Brushes.Transparent};
   rm.ToolTip="Удалить правило";
   rm.Click+=(_,_)=>RemoveRuleLine(ruleCopy);
   chipPanel.Children.Add(rm);
   var chip=new Border{Child=chipPanel,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(9,4,6,4),Margin=new Thickness(0,0,6,6)};
   chip.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
   chip.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   ruleChips.Children.Add(chip);
  }
 }

 static string CaptureKeyToAhk(System.Windows.Input.KeyEventArgs e) {
  var key=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
  if(key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl
     or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
     or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift
     or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin)return null;
  var mods=System.Windows.Input.Keyboard.Modifiers;
  string prefix="";
  if((mods&System.Windows.Input.ModifierKeys.Control)!=0)prefix+="^";
  if((mods&System.Windows.Input.ModifierKeys.Alt)!=0)prefix+="!";
  if((mods&System.Windows.Input.ModifierKeys.Shift)!=0)prefix+="+";
  int vk=System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
  string keyName=vk switch {
   0x14=>"capslock",0x90=>"numlock",0x91=>"scrolllock",0x13=>"pause",
   0x20=>"space",0x09=>"tab",0x2D=>"insert",0x2E=>"delete",0x24=>"home",0x23=>"end",0x21=>"pgup",0x22=>"pgdn",
   >=0x70 and <=0x87=>"f"+(vk-0x6F),
   >=0x41 and <=0x5A=>((char)(vk+32)).ToString(),
   >=0x30 and <=0x39=>((char)vk).ToString(),
   _=>null
  };
  return keyName==null?null:prefix+keyName;
 }

 void SaveProfileTriggerToSelected() {
  if(selected==null)return;
  var meta=Metadata(selected);
  if(profileTriggerToggle.IsChecked==true&&!string.IsNullOrWhiteSpace(currentProfileTriggerKey)) {
   meta["profileTriggerKey"]=currentProfileTriggerKey;
   meta["profileTriggerMode"]=profileTriggerModeBox.SelectedIndex switch{1=>"toggle",2=>"hold",_=>"oneshot"};
  } else {
   meta.Remove("profileTriggerKey");
   meta.Remove("profileTriggerMode");
  }
  updateRow?.Invoke();
 }

 void RefreshProfileTriggerUi() {
  bool on=profileTriggerToggle.IsChecked==true;
  profileTriggerDetails.Visibility=on?Visibility.Visible:Visibility.Collapsed;
  string disp=string.IsNullOrWhiteSpace(currentProfileTriggerKey)?"Не назначена":HotkeyText.Display(currentProfileTriggerKey);
  profileTriggerCaptureBtn.Content=capturingProfileTrigger?"Нажмите клавишу или сочетание… (Esc — отмена)":$"⌨  Клавиша вызова: {disp}";
  profileTriggerExample.Text=profileTriggerModeBox.SelectedIndex switch {
   1=>$"1-е нажатие {disp} включает профиль и открывает меню, 2-е нажатие выключает.",
   2=>$"Удерживайте {disp} для работы с меню. При отпускании меню Runtime сразу скрывается.",
   _=>$"Одноразовое нажатие {disp} открывает меню этого профиля поверх любого окна."
  };
 }

 void SaveEnableKeyToSelected() {
  if(selected==null)return;
  var ek=selected["pieEnableKey"] as JsonObject??new JsonObject();
  selected["pieEnableKey"]=ek;
  ek["useEnableKey"]=enableKeyToggle.IsChecked==true;
  ek["enableKey"]=string.IsNullOrWhiteSpace(currentEnableKey)?"capslock":currentEnableKey;
  ek["toggle"]=enableKeyMode.SelectedIndex!=1;
  ek["sendOriginalFunc"]=enableKeyPassThrough.IsChecked==true;
 }

 void RefreshEnableKeyUi() {
  bool on=enableKeyToggle.IsChecked==true;
  enableKeyDetails.Visibility=on?Visibility.Visible:Visibility.Collapsed;
  string disp=string.IsNullOrWhiteSpace(currentEnableKey)?"Не назначена":HotkeyText.Display(currentEnableKey);
  enableKeyCaptureBtn.Content=capturingEnableKey?"Нажмите клавишу или сочетание… (Esc — отмена)":$"⌨  Клавиша: {disp}  (нажмите, чтобы изменить)";
  gateExample.Text=enableKeyMode.SelectedIndex==1?$"Удерживайте {disp} и нажмите сочетание меню.":$"Нажмите {disp} для включения меню. Повторное нажатие их выключит.";
  if(on&&selected!=null&&!string.IsNullOrWhiteSpace(currentEnableKey)) {
   var conflictKey=SettingsDocument.Array(selected,"pieKeys").FirstOrDefault(k=>ProfileRules.HotkeysOverlap(k["hotkey"]?.ToString()??"",currentEnableKey));
   if(conflictKey!=null) {
    enableKeyConflict.Text=$"⚠ Совпадает с горячей клавишей меню «{conflictKey["name"]}». Выберите другую клавишу.";
    enableKeyConflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
   } else {
    enableKeyConflict.Text="✓ Клавиша свободна и готова для включения этого профиля.";
    enableKeyConflict.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
   }
  } else {
   enableKeyConflict.Text="";
  }
 }
 void RefreshProfileMenuSummary() {
  profileMenusV31.Children.Clear();if(selected==null)return;
  UpdateScope();
  int index=0;
  foreach(var key in ProfileRules.EffectiveKeys(Items,Items.IndexOf(selected)).Where(ProfileRules.Enabled)) {
   int position=0;
   foreach(var choice in MenuNavigator.ForKey(key.AsObject(),name.Text)){
    bool root=position++==0;int target=index++;
    string title=root?key["name"]?.ToString()??choice.Name:choice.Name;
    int count=Math.Max(0,SettingsDocument.Array(choice.Menu,"functions").Count-1);
    var row=WorkspaceGlyphs.Row(title,root?$"Секторов · {count}   {HotkeyText.Display(key["hotkey"]?.ToString())}":$"Подменю · секторов {count}",root?"Меню":"Слои",root?"#BFA8FF":"#78DFC2");
    var button=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,0,10),Padding=new Thickness(12,9,12,9)};
    AutomationProperties.SetName(button,title);button.SetResourceReference(Control.BackgroundProperty,"OrbitCanvas");
    button.Click+=(_,_)=>{try{PreviewProfileMenus(target);}catch(Exception ex){message.Text=ex.Message;}};profileMenusV31.Children.Add(button);
   }
  }
  if(profileMenusV31.Children.Count==0)profileMenusV31.Children.Add(new TextBlock{Text="Локальных меню нет. Проверьте наследование профиля.",TextWrapping=TextWrapping.Wrap});
 }
 void Select() {
  if(profiles.SelectedItem is not Choice choice)return;
  loading=true;
  try {
   selected=Items[choice.Index].AsObject();
   name.Text=selected["name"]?.ToString();
   enabled.IsChecked=ProfileRules.Enabled(selected);
   handles.Text=string.Join("\n",SettingsDocument.Array(selected,"ahkHandles").Select(h=>h.ToString()));
   loadedHandles=handles.Text;
   priority.Text=ProfileRules.Priority(selected).ToString();
   var ek=selected["pieEnableKey"] as JsonObject;
   capturingEnableKey=false;
   enableKeyToggle.IsChecked=ek?["useEnableKey"]?.GetValue<bool>()==true;
   currentEnableKey=ek?["enableKey"]?.ToString()??"capslock";
   enableKeyMode.SelectedIndex=(ek?["toggle"]?.GetValue<bool>()??true)?0:1;
   enableKeyPassThrough.IsChecked=ek?["sendOriginalFunc"]?.GetValue<bool>()==true;
   capturingProfileTrigger=false;
   currentProfileTriggerKey=selected["studioProfile"]?["profileTriggerKey"]?.ToString()??"";
   profileTriggerToggle.IsChecked=!string.IsNullOrWhiteSpace(currentProfileTriggerKey);
   profileTriggerModeBox.SelectedIndex=(selected["studioProfile"]?["profileTriggerMode"]?.ToString()) switch{"toggle"=>1,"hold"=>2,_=>0};
   parent.ItemsSource=new[]{new Choice(-1,"","Без наследования")}.Concat(Items.Select((p,i)=>new Choice(i,ProfileRules.Id(p,i),p["name"]?.ToString())).Where(p=>p.Index!=choice.Index)).ToList();
   parent.SelectedItem=parent.Items.Cast<Choice>().FirstOrDefault(p=>p.Id==(selected["studioProfile"]?["parentId"]?.ToString()??""));
  } finally {loading=false;}
  RefreshRuleChips();
  RefreshProfileTriggerUi();
  RefreshEnableKeyUi();
  RefreshConditionSummary();
  RefreshProfileMenuSummary();
  if(testPage.Visibility==Visibility.Visible)RunProfileSimulation();
 }
 static TextBlock HeadingForConditions()=>new(){Text="Дополнительные условия",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,0)};
 void ReadDiagnostics(){var text=runtime.Diagnostics();if(!text.StartsWith('{')){report.Text=text;return;}var data=JsonNode.Parse(text);report.Text=$"Профиль: {data["name"] ?? "не выбран"}\nПричина: {Describe(data["reason"]?.ToString())}\nОкно: {data["exe"]} / {data["class"]}\nСобытий: {data["events"]}; обработчик: {data["hookActive"]}\nОшибка: {data["error"]}\n"+string.Join("\n",(data["candidates"] as JsonArray??new()).Select(c=>$"{c["index"]}. {c["name"]}: {Describe(c["rule"]?.ToString())} [{Describe(c["result"]?.ToString())}], приоритет {c["priority"]}, родитель {c["parent"]}"));}
 static string Describe(string value)=>value switch {
  "manual until Auto"=>"Ручной выбор до возврата в Авто",
  "matched rule; priority descending, then profile order"=>"Совпадение правила, затем приоритет и порядок профилей",
  "fallback (no application match)"=>"Запасной профиль: совпадений приложений нет",
  "no enabled match"=>"Нет подходящих включённых профилей",
  "no match"=>"Нет совпадения","disabled"=>"Отключён","fallback"=>"Запасной профиль",
  "additional rule matched"=>"Дополнительное условие выполнено",
  "additional rule did not match"=>"Дополнительное условие не выполнено",
  "selected"=>"Выбран","ineligible"=>"Не участвует",
  "rejected by manual choice, application match, priority or order"=>"Уступил ручному выбору, совпадению, приоритету или порядку",
  _=>value??""
 };
 sealed record Choice(int Index,string Id,string Name);
 sealed record ProfileMenuChoice(MenuChoice Menu,string Name);
}
