 using System.Text.Json.Nodes;
 using System.Windows;
 using System.Windows.Automation;
 using System.Windows.Controls;
namespace Studio;
#pragma warning disable WPF0001

public sealed class ProfileWindow : WorkspaceEditorWindow {
 readonly JsonObject settings;
 readonly RuntimeSession runtime;
 readonly string projectDirectory;
 readonly ListBox profiles=new();
 readonly TextBlock summaryHint=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,16)};
 readonly TextBlock ruleValue=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
 readonly TextBlock profileType=new(){FontSize=11.5,Padding=new Thickness(9,5,9,5),VerticalAlignment=VerticalAlignment.Center};
 static string Rules(JsonNode profile)=>string.Join(", ",SettingsDocument.Array(profile,"ahkHandles").Select(h=>h.ToString().Replace("ahk_exe ","").Replace("ahk_group regApps","Для всех приложений")));

 readonly TextBox name=new(),handles=new(){AcceptsReturn=true,MinHeight=65},priority=new(),report=new(){IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=170};
 readonly CheckBox enabled=new(){Content="Профиль включён"};
 readonly ComboBox parent=new(){DisplayMemberPath="Name"},manual=new(){DisplayMemberPath="Name"};
 readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap};
 readonly StackPanel profileMenusV31=new();
 readonly TextBlock conditionSummary=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)};
 readonly Expander advancedRules=new(){Header="Расширенные правила AHK",Margin=new Thickness(0,8,0,4)};
 readonly TextBox simExe=new(){Text="notepad.exe"},simTitle=new();
 readonly ComboBox simManual=new(){DisplayMemberPath="Name"};
 readonly TextBlock simResult=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)},simSkipDetails=new(){TextWrapping=TextWrapping.Wrap,FontSize=12};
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
  StudioTheme.UseSwitch(enabled);
  settings=(JsonObject)source.DeepClone();runtime=session;this.projectDirectory=projectDirectory;
  ThemeMode=ThemeMode.Dark;StudioTheme.Apply(this);
  MinWidth=600;MinHeight=460;
  Width=Math.Min(900,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));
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

  var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new GridLength(.8,GridUnitType.Star)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(17)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(1.35,GridUnitType.Star)});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});columns.RowDefinitions.Add(new());var pageScroll=new ScrollViewer{Content=columns,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};shell.Children.Add(pageScroll);
  var leftInner=new DockPanel();
  var leftTitle=new TextBlock{Text="Мои профили",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,8),Opacity=0.78};
  leftTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  DockPanel.SetDock(leftTitle,Dock.Top);leftInner.Children.Add(leftTitle);
  var tools=new WrapPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(tools,Dock.Bottom);leftInner.Children.Add(tools);
  profiles.BorderThickness=new Thickness(0);profiles.Background=System.Windows.Media.Brushes.Transparent;
  ScrollViewer.SetHorizontalScrollBarVisibility(profiles,ScrollBarVisibility.Disabled);
  profiles.ItemTemplate=WorkspaceGlyphs.Template(value=>{
   var c=(Choice)value;var p=Items[c.Index];string rules=Rules(p);bool common=rules.Contains("Для всех приложений");
   return WorkspaceGlyphs.Row(p["name"]?.ToString(),rules,common?"Слои":"Профиль",common?"#74DDBB":"#93BDFF",ProfileRules.Enabled(p)?"›":"Выкл");
  });
  leftInner.Children.Add(profiles);
  profiles.MinHeight=55;profiles.MaxHeight=220;
  var profileLibrary=SectionCard(leftInner,new Thickness(0,0,0,17));
  var leftStack=new StackPanel();leftStack.Children.Add(profileLibrary);Grid.SetRowSpan(leftStack,2);columns.Children.Add(leftStack);
  Button(tools,"Добавить",()=>{Commit();var p=(JsonObject)Items[0].DeepClone();p["name"]="Новый профиль";p["ahkHandles"]=new JsonArray("ahk_exe notepad.exe");p["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0};Items.Add(p);Refresh(Items.Count-1);});
  Button(tools,"Копия",()=>{Commit();if(selected==null)return;var p=(JsonObject)selected.DeepClone();p["name"]=p["name"]+" — копия";Metadata(p)["id"]=Guid.NewGuid().ToString("N");Items.Add(p);Refresh(Items.Count-1);});
  Button(tools,"Удалить",DeleteProfile);

  var fields=new StackPanel{Margin=new Thickness(0,0,14,0)};
  var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var detailFrame=SectionCard(scroll,new Thickness(0));detailFrame.Padding=new Thickness(24);
  Grid.SetColumn(detailFrame,2);Grid.SetRowSpan(detailFrame,2);columns.Children.Add(detailFrame);
  columns.SizeChanged+=(_,e)=>{
   bool wide=e.NewSize.Width>=720;
   columns.ColumnDefinitions[0].Width=wide?new GridLength(.8,GridUnitType.Star):new GridLength(1,GridUnitType.Star);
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
  Field(simPanel,"Открытое приложение · EXE",simExe);Field(simPanel,"Выбор профиля",simManual);
  var contextFields=new StackPanel{Margin=new Thickness(0,8,0,0)};Field(contextFields,"Заголовок окна",simTitle);
  simPanel.Children.Add(new Expander{Header="Дополнительный контекст",Content=contextFields,IsExpanded=false,Margin=new Thickness(0,8,0,0)});
  var spotStack=new StackPanel();
  var spotOverline=new TextBlock{Text="РЕЗУЛЬТАТ СИМУЛЯЦИИ",FontSize=10.5,FontWeight=FontWeights.SemiBold,Opacity=0.78,Margin=new Thickness(0,0,0,4)};
  spotOverline.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  spotStack.Children.Add(spotOverline);
  simResult.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  spotStack.Children.Add(simResult);
  var spotCard=new Border{Child=spotStack,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,10,0,0)};
  spotCard.Background=StudioTheme.Brush("#162E2F");simResult.Foreground=StudioTheme.Brush("#84E9C6");spotOverline.Foreground=StudioTheme.Brush("#ACCFCA");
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
  simPanel.Children.Add(simRunBtn);leftStack.Children.Add(SectionCard(simPanel,new Thickness(0)));

  // Card 2: Basic settings (name + priority side-by-side)
  var basicCard=new StackPanel();
  var basicHead=new DockPanel{Margin=new Thickness(0,0,0,6)};
  enabled.Margin=new Thickness(10,0,0,0);
  profileType.SetResourceReference(TextBlock.BackgroundProperty,"OrbitSelection");profileType.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(profileType,Dock.Right);basicHead.Children.Add(profileType);
  var profileTitle=new TextBlock{FontSize=24,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};AutomationProperties.SetName(profileTitle,"Выбранный профиль");profileTitle.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=name});basicHead.Children.Add(profileTitle);
  basicCard.Children.Add(basicHead);
  var basicGrid=new Grid();
  basicGrid.ColumnDefinitions.Add(new(){Width=new GridLength(2,GridUnitType.Star)});
  basicGrid.ColumnDefinitions.Add(new(){Width=new GridLength(10)});
  basicGrid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  var nameCell=new StackPanel();Field(nameCell,"Название",name);Grid.SetColumn(nameCell,0);basicGrid.Children.Add(nameCell);
  priority.ToolTip="Большее число побеждает; при равенстве используется порядок в списке профилей";
  var prioCell=new StackPanel();Field(prioCell,"Приоритет",priority);Grid.SetColumn(prioCell,2);basicGrid.Children.Add(prioCell);
  summaryHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");basicCard.Children.Add(summaryHint);
  var summaryRow=new DockPanel{Margin=new Thickness(0,8,0,14)};
  Button(summaryRow,"Изменить правило",()=>{advancedRules.IsExpanded=true;handles.Focus();handles.BringIntoView();});
  DockPanel.SetDock(summaryRow.Children[0],Dock.Right);var when=new StackPanel{VerticalAlignment=VerticalAlignment.Center};when.Children.Add(new TextBlock{Text="Когда включать",FontWeight=FontWeights.SemiBold});ruleValue.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");when.Children.Add(ruleValue);summaryRow.Children.Add(when);basicCard.Children.Add(summaryRow);
  var priorityRow=new DockPanel{Margin=new Thickness(0,6,0,12)};
  var score=new TextBlock{Padding=new Thickness(10,5,10,5),VerticalAlignment=VerticalAlignment.Center};
  score.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=priority});score.SetResourceReference(TextBlock.BackgroundProperty,"OrbitControl");DockPanel.SetDock(score,Dock.Right);priorityRow.Children.Add(score);
  var help=new StackPanel();help.Children.Add(new TextBlock{Text="Приоритет",FontWeight=FontWeights.SemiBold});
  var priorityNote=new TextBlock{Text="При совпадении правил выбирается больший приоритет.",FontSize=12,Margin=new Thickness(0,5,6,0),TextWrapping=TextWrapping.Wrap};priorityNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");help.Children.Add(priorityNote);priorityRow.Children.Add(help);basicCard.Children.Add(priorityRow);
  fields.Children.Add(SectionCard(basicCard,new Thickness(0,0,0,12)));

  // Card 3: Conditions & AHK rules
  var rulesCard=new StackPanel();
  rulesCard.Children.Add(basicGrid);rulesCard.Children.Add(enabled);
  rulesCard.Children.Add(HeadingForConditions());
  rulesCard.Children.Add(conditionSummary);
  var ruleTools=new WrapPanel();rulesCard.Children.Add(ruleTools);
  Button(ruleTools,"Дополнительное условие…",()=>{
   if(selected==null)return;
   var condition=new ConditionWindow(selected["studioProfile"]?["when"] as JsonObject??ConditionRules.Always(),ProfileRules.ConditionKinds){Owner=DialogOwner};
   if(condition.ShowDialog()!=true)return;
   ProfileRules.ValidateCondition(condition.Result);
   Metadata(selected)["when"]=condition.Result.DeepClone();
   RefreshConditionSummary();
  });
  editConditionBtn=ruleTools.Children.OfType<Button>().Last();
  Button(ruleTools,"Убрать условие",()=>{selected?["studioProfile"]?.AsObject().Remove("when");RefreshConditionSummary();});
  var ahk=new StackPanel{Margin=new Thickness(10,4,0,6)};
  rulesCard.Children.Add(ahk);advancedRules.Content=rulesCard;
  ahk.Children.Add(new TextBlock{Text="По одному правилу на строку. Примеры: ahk_exe notepad.exe, ahk_class CabinetWClass. Запасной профиль: ahk_group regApps.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
  System.Windows.Automation.AutomationProperties.SetName(handles,"Правила AHK");
  ahk.Children.Add(handles);
  
  fields.Children.Add(new TextBlock{Text="Меню профиля",FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,12)});fields.Children.Add(profileMenusV31);
  var profileAppearance=new DockPanel{Margin=new Thickness(0,22,0,18)};Button(profileAppearance,"Настроить оформление",EditProfileAppearance);DockPanel.SetDock(profileAppearance.Children[0],Dock.Right);profileAppearance.Children.Add(new TextBlock{Text="Оформление",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});fields.Children.Add(profileAppearance);

  fields.Children.Add(advancedRules);advancedRules.Header="Название, приоритет и правила";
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
  Button(checks,"Проверить конфликты и совместимость",()=>{Commit();var lines=ProfileRules.Conflicts(settings).Concat(ProfileRules.Compatibility(settings)).ToList();report.Text=lines.Count==0?"Конфликтов и неподдержанных команд не найдено.":string.Join("\n",lines);liveExpander.IsExpanded=true;});
  Button(checks,"Проверить сочетания в Windows",()=>{Commit();report.Text=string.Join("\n",SystemHotkeyCheck.Check(settings));liveExpander.IsExpanded=true;});
  fields.Children.Add(SectionCard(new Expander{Header="Наследование и проверки",Content=inheritCard,IsExpanded=false},new Thickness(0,0,0,12)));

  // Card 5: Live Runtime override & report (collapsible)
  var liveCard=new StackPanel();
  Field(liveCard,"Профиль до возврата в Авто",manual);
  var controls=new WrapPanel{Margin=new Thickness(0,6,0,0)};liveCard.Children.Add(controls);
  Button(controls,"Переключить",()=>{if(manual.SelectedItem is Choice choice)runtime.SelectProfile(choice.Index);message.Text="Команда отправлена. Обновите диагностику для подтверждения.";});
  Button(controls,"Обновить диагностику",()=>{ReadDiagnostics();liveExpander.IsExpanded=true;});
  var liveNote=new TextBlock{Text="Переключение относится к профилям последнего запуска. После редактирования сохраните проект и перезапустите меню.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,6,0,8)};
  liveNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  liveCard.Children.Add(liveNote);
  liveCard.Children.Add(report);
  liveExpander.Content=liveCard;
  fields.Children.Add(SectionCard(liveExpander,new Thickness(0)));

  foreach(var section in fields.Children.OfType<Border>()){section.BorderThickness=new Thickness(0);section.Background=System.Windows.Media.Brushes.Transparent;section.Padding=new Thickness(0);section.Margin=new Thickness(0,0,0,20);}
  profiles.SelectionChanged+=(_,_)=>{if(loading)return;int previous=selected==null?-1:Items.IndexOf(selected);try{Commit();Select();}catch(Exception e){loading=true;profiles.SelectedIndex=previous;loading=false;message.Text=e.Message;}};
  // Runtime indices refer to the unchanged snapshot passed on opening, not to edits in this dialog.
  manual.ItemsSource=new[]{new Choice(0,"","Авто")}.Concat(runtime.ProfileNames.Select((name,i)=>new Choice(i+1,"",name))).ToList();manual.SelectedIndex=0;
  Refresh(initialIndex);
  try{RunProfileSimulation();}catch(Exception){}
 }
 void EditProfileAppearance() {
  if(selected==null)return;
  Commit();
  var dialog=new MenuAppearanceWindow(settings,projectDirectory,MenuAppearanceWindow.Scope.Profile,Items.IndexOf(selected)){Owner=DialogOwner};
  if(dialog.ShowDialog()!=true||!dialog.Changed)return;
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
  dialog.ShowDialog();

  void ShowMenu(bool simulate) {
   if(picker.SelectedItem is ProfileMenuChoice item)
    new MenuTestWindow(effective,item.Menu.Key,item.Menu.Menu,projectDirectory,simulate){Owner=dialog}.ShowDialog();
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
  if(string.IsNullOrWhiteSpace(name.Text))throw new InvalidOperationException("Укажите название.");
  if(!int.TryParse(priority.Text,out int rank))throw new InvalidOperationException("Приоритет должен быть целым числом.");
  var rules=handles.Text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  if(rules.Length==0){advancedRules.IsExpanded=true;throw new InvalidOperationException("Укажите EXE или класс окна.");}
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

 public static ProfileSimulationReport EvaluateSimulation(JsonArray items,string exe,string title,int manualChoice) {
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
  var ctx=new SectorContext(Exe:exe,Title:title);
  var candidates=new List<(int Index,string Name,bool IsFallback,int Priority,string Note,bool HasCondition)>();
  var preReasons=new Dictionary<int,(ProfileSkipKind Kind,string Text)>();
  for(int i=0;i<items.Count;i++) {
   var p=items[i];string pName=p["name"]?.ToString()??$"Профиль {i+1}";
   if(!ProfileRules.Enabled(p)){preReasons[i]=(ProfileSkipKind.Disabled,"отключён");continue;}
   var rules=SettingsDocument.Array(p,"ahkHandles").Select(h=>ProfileRules.Handle(h.ToString())).ToArray();
   bool isFallback=rules.Contains("ahk_group regApps",StringComparer.OrdinalIgnoreCase);
   bool matchedApp=!isFallback&&rules.Any(r=>
    r.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase)&&string.Equals(r[8..].Trim(),exe,StringComparison.OrdinalIgnoreCase));
   if(!isFallback&&!matchedApp){preReasons[i]=(ProfileSkipKind.AppRuleMismatch,$"нет совпадения правила для {exe}");continue;}
   bool hasCond=p["studioProfile"]?["when"] is JsonNode;
   bool extraOk=!hasCond||Phase6Features.Matches(p["studioProfile"]["when"],ctx);
   if(!extraOk){preReasons[i]=(ProfileSkipKind.ConditionMismatch,"дополнительное условие не выполнено");continue;}
   candidates.Add((i,pName,isFallback,ProfileRules.Priority(p),isFallback?"Запасной профиль (ahk_group regApps)":"Совпало правило "+exe,hasCond));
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
  advancedRules.IsExpanded=true;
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
  var sim=EvaluateSimulation(Items,simExe.Text,simTitle.Text,manualChoice);
  simResult.Text=sim.Summary;
  simSkipDetails.Text=sim.Skipped.Count==0?"Других профилей нет.":string.Join("\n",sim.Skipped.Select(s=>$"• {s.Name}: {s.Reason}"));
  simSkipActions.Children.Clear();
  foreach(var skip in sim.Skipped) {
   var row=new DockPanel{Margin=new Thickness(0,4,0,0)};
   string btnCaption=skip.Kind switch {
    ProfileSkipKind.Disabled=>"Включить",
    ProfileSkipKind.AppRuleMismatch=>"К правилу",
    ProfileSkipKind.ConditionMismatch=>"К условию",
    ProfileSkipKind.LowerPriority=>"К приоритету",
    ProfileSkipKind.ManualOverride=>"В Авто",
    _=>"Открыть"
   };
   int idx=skip.Index;var k=skip.Kind;
   var jump=new Button{Content=btnCaption,Padding=new Thickness(8,3,8,3),MinHeight=26,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
   jump.SetResourceReference(StyleProperty,"OrbitGhostButton");
   AutomationProperties.SetName(jump,$"{btnCaption} · {skip.Name}");
   jump.Click+=(_,_)=>JumpToProfileIssue(idx,k);
   DockPanel.SetDock(jump,Dock.Right);row.Children.Add(jump);
   var desc=new TextBlock{Text=$"{skip.Name} — {skip.Reason}",FontSize=11.5,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
   desc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   row.Children.Add(desc);
   simSkipActions.Children.Add(row);
  }
 }
 void RefreshProfileMenuSummary() {
  profileMenusV31.Children.Clear();if(selected==null)return;
  string rule=Rules(selected);bool fallback=rule.Contains("Для всех приложений");
  profileType.Text=fallback?"Общий":"По приложению";
  summaryHint.Text=fallback?"Этот профиль используется, когда другие правила не совпали.":"Этот профиль включается, когда вы переходите в выбранное приложение.";
  ruleValue.Text=rule;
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
 void Select(){if(profiles.SelectedItem is not Choice choice)return;selected=Items[choice.Index].AsObject();name.Text=selected["name"]?.ToString();enabled.IsChecked=ProfileRules.Enabled(selected);handles.Text=string.Join("\n",SettingsDocument.Array(selected,"ahkHandles").Select(h=>h.ToString()));loadedHandles=handles.Text;priority.Text=ProfileRules.Priority(selected).ToString();parent.ItemsSource=new[]{new Choice(-1,"","Без наследования")}.Concat(Items.Select((p,i)=>new Choice(i,ProfileRules.Id(p,i),p["name"]?.ToString())).Where(p=>p.Index!=choice.Index)).ToList();parent.SelectedItem=parent.Items.Cast<Choice>().FirstOrDefault(p=>p.Id==(selected["studioProfile"]?["parentId"]?.ToString()??""));RefreshConditionSummary();RefreshProfileMenuSummary();}
 static TextBlock HeadingForConditions()=>new(){Text="Условия профиля",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,0)};
 void RefreshConditionSummary()=>conditionSummary.Text=ConditionWindow.DescribeProfileCondition(selected?["studioProfile"]?["when"]);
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
