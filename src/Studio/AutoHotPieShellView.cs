using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

/// <summary>
/// AutoHotPie Classic interface mode (#212529 dark slate + #40C1B3 mint-teal gradient bar,
/// Profile overview with Pie Menus table, 3-tab Menu Editor with authentic Runtime preview,
/// and isolated in-shell Modules (Translator) and Settings screens that never revert to Orbinexis).
/// </summary>
internal sealed class AutoHotPieShellView : DockPanel, IAltShellView {
 enum AhpSection { Profiles, Translator, Settings, Gestures }

 readonly StudioWindow host;
 readonly ContentControl screenHost=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
 int editingTab;
 UIElement gestures;
 readonly Ellipse runtimeDot=new(){Width=8,Height=8,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};
 readonly TextBlock runtimeLabel=new(){FontSize=12,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
 readonly Button navProfilesBtn,navTranslatorBtn,navSettingsBtn,saveRunBtn;
 AhpSection activeSection=AhpSection.Profiles;
 int selectedProfileIndex,editingKeyIndex=-1,editingMenuIndex,editingSectorIndex=1;
 bool moreSettingsExpanded;

 static SolidColorBrush Hex(string h)=>new((Color)ColorConverter.ConvertFromString(h));
 JsonObject Settings=>host.ActiveDocument?.Settings;
 JsonArray Profiles=>Settings!=null?SettingsDocument.Array(Settings,"appProfiles"):new JsonArray();

 internal AutoHotPieShellView(StudioWindow owner) {
  host=owner;
  AltShellControls.ApplyPalette(this,"autohotpie");
  AutomationProperties.SetName(this,"Интерфейс AutoHotPie Classic");
  Background=Hex("#212529");

  // Classic AutoHotPie top gradient bar (mint-teal -> blue)
  var topBar=new Border {
   MinHeight=71,
   Background=new LinearGradientBrush(Color.FromRgb(0x20,0xC9,0x97),Color.FromRgb(0x0D,0x6E,0xFD),new Point(0,0.5),new Point(1,0.5))
  };
  var topDock=new Grid{Margin=new Thickness(10,6,10,6)};
  topDock.RowDefinitions.Add(new(){Height=GridLength.Auto});
  topDock.RowDefinitions.Add(new(){Height=GridLength.Auto});
  topDock.VerticalAlignment=VerticalAlignment.Center;
  topBar.Child=topDock;
  DockPanel.SetDock(topBar,Dock.Top);
  Children.Add(topBar);

  var leftNav=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  navProfilesBtn=AhpButton("Профили и меню","#1B2025",()=>SwitchSection(AhpSection.Profiles));
  navTranslatorBtn=AhpButton("Модули · Переводчик","#343A40",()=>SwitchSection(AhpSection.Translator));
  navSettingsBtn=AhpButton("Настройки","#343A40",()=>SwitchSection(AhpSection.Settings));
  AutomationProperties.SetName(navProfilesBtn,"AutoHotPie: Профили и меню");
  AutomationProperties.SetName(navTranslatorBtn,"AutoHotPie: Модули и Переводчик");
  AutomationProperties.SetName(navSettingsBtn,"AutoHotPie: Настройки");
  var tutBtn=AhpButton("Туториал","#343A40",()=>host.InvokeOpenTutorial());
  var switcher=KandoShellView.BuildInterfaceSwitcher(owner,"autohotpie");
  switcher.Margin=new Thickness(6,0,0,0);
  leftNav.Children.Add(navProfilesBtn);leftNav.Children.Add(navTranslatorBtn);
  leftNav.Children.Add(navSettingsBtn);leftNav.Children.Add(tutBtn);leftNav.Children.Add(switcher);
  leftNav.HorizontalAlignment=HorizontalAlignment.Left;topDock.Children.Add(leftNav);

  var rightBar=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var rtStatus=new Border{
   Background=new SolidColorBrush(Color.FromArgb(0xD6,0x10,0x14,0x18)),
   CornerRadius=new CornerRadius(8),Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center
  };
  var rtRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  runtimeDot.Fill=Hex("#ADB5BD");
  rtRow.Children.Add(runtimeDot);rtRow.Children.Add(runtimeLabel);
  rtStatus.Child=rtRow;
  rightBar.Children.Add(rtStatus);

  saveRunBtn=AhpButton("Сохранить и запустить","#198754",host.SaveAndRunAlt);
  saveRunBtn.FontWeight=FontWeights.Bold;
  saveRunBtn.Padding=new Thickness(16,8,16,8);
  saveRunBtn.Margin=new Thickness(0);
  rightBar.Children.Add(saveRunBtn);
  topDock.Children.Add(rightBar);
  SizeChanged+=(_,e)=>{
   bool small=e.NewSize.Width<1170;
   Grid.SetRow(rightBar,small?1:0);
   leftNav.HorizontalAlignment=small?HorizontalAlignment.Center:HorizontalAlignment.Left;
   rightBar.HorizontalAlignment=small?HorizontalAlignment.Center:HorizontalAlignment.Right;
   rightBar.Margin=small?new Thickness(0,5,0,0):new Thickness(0);
   if(small&&leftNav.Children.Contains(switcher)){leftNav.Children.Remove(switcher);rightBar.Children.Insert(0,switcher);}
   else if(!small&&rightBar.Children.Contains(switcher)){rightBar.Children.Remove(switcher);leftNav.Children.Add(switcher);}
   switcher.Margin=new Thickness(4,0,8,0);
  };

  Children.Add(screenHost);
  var s=host.ReadRuntimeSummary();
  RefreshRuntimeStatus(s.Running,s.Description,s.ColorKey,s.Profile);
  UpdateNavStyles();
  RefreshAll();
 }

 internal void OpenEditor()=>SwitchSection(AhpSection.Profiles);
 internal void OpenGestures(UIElement content){gestures=content;SwitchSection(AhpSection.Gestures);}
 public void OpenTranslatorModule()=>SwitchSection(AhpSection.Translator);
 public void OpenSettingsView()=>SwitchSection(AhpSection.Settings);
 public void DetachSharedControls(){screenHost.Content=null;}

 public void RefreshRuntimeStatus(bool running,string statusText,string colorKey,string profile) {
  runtimeDot.SetResourceReference(Shape.FillProperty,string.IsNullOrEmpty(colorKey)?"OrbitMuted":colorKey);
  runtimeLabel.Text=running?"Runtime активен":"Runtime остановлен";
  runtimeLabel.ToolTip=string.IsNullOrWhiteSpace(profile)?runtimeLabel.Text:$"{runtimeLabel.Text} · {profile}";
  saveRunBtn.IsEnabled=Settings!=null;
  saveRunBtn.Content=running?"Сохранить и обновить Runtime":"Сохранить и запустить";
 }

 public void RefreshAll() {
  if(activeSection==AhpSection.Gestures) {if(gestures is FrameworkElement{Parent:null})screenHost.Content=WrapSection("Жесты",gestures);return;}
  if(activeSection==AhpSection.Translator) {
   screenHost.Content=WrapSection("Модули · Переводчик",host.BuildTranslatorModuleView());
   return;
  }
  if(activeSection==AhpSection.Settings) {
   screenHost.Content=WrapSection("Настройки Studio и Runtime",host.AcquireSharedSettingsPage());
   return;
  }
  if(Profiles.Count==0||selectedProfileIndex>=Profiles.Count||editingKeyIndex>=Profiles[selectedProfileIndex]["pieKeys"].AsArray().Count)editingKeyIndex=-1;
  if(editingKeyIndex>=0)screenHost.Content=BuildEditMenuScreen();
  else screenHost.Content=BuildOverviewScreen();
 }

 void SwitchSection(AhpSection next) {
  if(activeSection==next&&next==AhpSection.Translator)return;
  if(next!=AhpSection.Gestures)gestures=null;
  screenHost.Content=null;
  activeSection=next;
  UpdateNavStyles();
  RefreshAll();
 }

 void UpdateNavStyles() {
  navProfilesBtn.Background=Hex(activeSection==AhpSection.Profiles?"#1B2025":"#343A40");
  navTranslatorBtn.Background=Hex(activeSection==AhpSection.Translator?"#1B2025":"#343A40");
  navSettingsBtn.Background=Hex(activeSection==AhpSection.Settings?"#1B2025":"#343A40");
 }

 UIElement WrapSection(string title,UIElement inner) {
  var dock=new DockPanel();
  var subBar=new Border{Background=Hex("#2B3035"),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(20,10,20,10)};
  var row=new DockPanel();
  var back=AhpButton("Назад к профилям","#495057",()=>{editingKeyIndex=-1;OpenEditor();});
  back.Content=KandoShellView.LabelWithIcon("M15 5 L8 12 L15 19","Назад к профилям");
  back.Margin=new Thickness(0);
  DockPanel.SetDock(back,Dock.Right);row.Children.Add(back);
  var titles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  titles.Children.Add(new TextBlock{Text=title,Foreground=Brushes.White,FontSize=15,FontWeight=FontWeights.SemiBold});
  row.Children.Add(titles);
  subBar.Child=row;
  DockPanel.SetDock(subBar,Dock.Top);dock.Children.Add(subBar);
  dock.Children.Add(new Border{Child=inner,Padding=new Thickness(14,8,14,0)});
  return dock;
 }

 UIElement BuildOverviewScreen() {
  var root=new DockPanel();
  if(Profiles.Count==0)return new TextBlock{Text="Откройте проект.",Foreground=Brushes.White,Margin=new Thickness(24)};
  selectedProfileIndex=Math.Clamp(selectedProfileIndex,0,Profiles.Count-1);
  var profile=Profiles[selectedProfileIndex].AsObject();

  // Profile selector bar (#2B3035)
  var profBar=new Border{Background=Hex("#2B3035"),Padding=new Thickness(10,14,10,14),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(0,0,0,1)};
  var profRow=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  profRow.Children.Add(new TextBlock{Text="Профиль:",FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});

  var profCombo=new ComboBox{Width=242,Margin=new Thickness(0,0,10,0)};
  profBar.SizeChanged+=(_,e)=>profCombo.Width=Math.Clamp(e.NewSize.Width-568,114,290);
  AutomationProperties.SetName(profCombo,"Выбор профиля");
  for(int i=0;i<Profiles.Count;i++)profCombo.Items.Add(Profiles[i]["name"]?.ToString()??$"Профиль {i+1}");
  profCombo.SelectedIndex=selectedProfileIndex;
  profCombo.SelectionChanged+=(_,_)=>{
   if(profCombo.SelectedIndex>=0&&profCombo.SelectedIndex!=selectedProfileIndex) {
    selectedProfileIndex=profCombo.SelectedIndex;RefreshAll();
   }
  };
  profRow.Children.Add(profCombo);

  void CreateProfile(bool duplicate) {
   var form=new StackPanel{Margin=new Thickness(18)};
   var name=new TextBox{Text=duplicate?profile["name"]+" (копия)":$"Профиль {Profiles.Count+1}"};
   AltShellControls.Field(form,"Название профиля",name);
   var program=new TextBox();
   AltShellControls.Field(form,"Программа (.exe)",program);
   var choose=AhpButton("Выбрать окно","#495057",()=>{
    if(RunningWindowPicker.Pick(host,"Выберите программу") is {} window)program.Text=window.Exe;
   });
   form.Children.Add(choose);
   var ok=AhpButton("Создать","#198754",()=>host.ModalHost.CloseTop(true));
   ok.HorizontalAlignment=HorizontalAlignment.Right;
   void Validate()=>ok.IsEnabled=name.Text.Trim().Length>0&&program.Text.Trim().EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
   name.TextChanged+=(_,_)=>Validate();program.TextChanged+=(_,_)=>Validate();Validate();
   form.Children.Add(ok);
   if(host.ModalHost.ShowElement(duplicate?"Копировать профиль":"Новый профиль",form,440)!=true)return;
   var copy=(JsonObject)(duplicate?profile:StarterProfiles.BuildCleanSettings()["appProfiles"][0]).DeepClone();
   if(!duplicate)copy["pieKeys"]=new JsonArray();
   copy["name"]=name.Text.Trim();
   copy["ahkHandles"]=new JsonArray("ahk_exe "+System.IO.Path.GetFileName(program.Text.Trim()));
   copy["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0};
   copy["enable"]=true;
   Profiles.Add(copy);selectedProfileIndex=Profiles.Count-1;
   host.InvokeMarkDirty();RefreshAll();
  }
  profRow.Children.Add(AhpButton("+ Новый","#495057",()=>CreateProfile(false)));
  profRow.Children.Add(AhpButton("Копировать","#495057",()=>CreateProfile(true)));
  var delete=AhpButton("Удалить","#6C2B30",()=>{
   if(selectedProfileIndex==0||StudioModalHost.Confirm(host,"Удалить профиль?",$"Убрать «{profile["name"]}» и его меню из проекта?","Удалить",isDanger:true)!=MessageBoxResult.Yes)return;
   Profiles.RemoveAt(selectedProfileIndex);selectedProfileIndex=0;
   host.InvokeMarkDirty();RefreshAll();
  });
  delete.IsEnabled=selectedProfileIndex!=0;profRow.Children.Add(delete);
  var enCheck=new CheckBox{Content="Включён",Foreground=Brushes.White,IsChecked=ProfileRules.Enabled(profile),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
  enCheck.Checked+=(_,_)=>{profile["enable"]=true;host.InvokeMarkDirty();};
  enCheck.Unchecked+=(_,_)=>{profile["enable"]=false;host.InvokeMarkDirty();};
  profRow.Children.Add(enCheck);
  profBar.Child=profRow;
  DockPanel.SetDock(profBar,Dock.Top);root.Children.Add(profBar);

  // Center table + Add Pie Menu + More Profile Settings
  var body=new StackPanel{MaxWidth=960,Margin=new Thickness(24,20,24,24)};
  var tableHeader=new Grid{Margin=new Thickness(11,0,11,8)};
  foreach(double w in new[]{142,60,122,260,94,44})tableHeader.ColumnDefinitions.Add(new ColumnDefinition{Width=w==260?new GridLength(1,GridUnitType.Star):new GridLength(w)});
  string[] cols=["","Цвет","Клавиша","Название","Глобально",""];
  for(int c=0;c<cols.Length;c++) {
   var th=new TextBlock{Text=cols[c],Foreground=Hex("#ADB5BD"),FontWeight=FontWeights.SemiBold,FontSize=12.5};
   if(c is 1 or 4)th.HorizontalAlignment=HorizontalAlignment.Center;
   Grid.SetColumn(th,c);tableHeader.Children.Add(th);
  }
  body.Children.Add(tableHeader);

  var keys=SettingsDocument.Array(profile,"pieKeys");
  for(int ki=0;ki<keys.Count;ki++) {
   int capK=ki;
   var key=keys[ki].AsObject();
   var firstMenu=SettingsDocument.Array(key,"pieMenus").FirstOrDefault()?.AsObject();
   var colors=firstMenu!=null?MenuAppearance.Resolve(Settings,firstMenu,profile:profile):null;

   var rowGrid=new Grid();
   foreach(double w in new[]{142,60,122,260,94,44})rowGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=w==260?new GridLength(1,GridUnitType.Star):new GridLength(w)});

   var editBtn=AhpButton("Редактировать","#0D6EFD",()=>{editingKeyIndex=capK;editingMenuIndex=0;editingTab=0;editingSectorIndex=1;RefreshAll();});
   editBtn.HorizontalAlignment=HorizontalAlignment.Left;
   Grid.SetColumn(editBtn,0);rowGrid.Children.Add(editBtn);

   var colorBtn=new Button{Width=30,Height=30,Background=Hex(colors?.Accent??"#40C1B3"),BorderBrush=Brushes.White,BorderThickness=new Thickness(1),ToolTip="Оформление меню"};
   AutomationProperties.SetName(colorBtn,"Оформление меню "+key["name"]);
   colorBtn.Click+=(_,_)=>{host.EditAltMenu(key,firstMenu);RefreshAll();};
   Grid.SetColumn(colorBtn,1);rowGrid.Children.Add(colorBtn);

   var hkText=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=HotkeyText.Display(key["hotkey"]?.ToString()??""),Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
   Grid.SetColumn(hkText,2);rowGrid.Children.Add(hkText);

   var nameText=new TextBlock{Text=key["name"]?.ToString()??$"Меню {ki+1}",Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
   nameText.TextWrapping=TextWrapping.Wrap;
   Grid.SetColumn(nameText,3);rowGrid.Children.Add(nameText);

   var globalChk=new CheckBox{IsChecked=key["globalMenu"]?.GetValue<bool>()==true,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   AutomationProperties.SetName(globalChk,"Глобальное меню "+key["name"]);
   globalChk.IsEnabled=selectedProfileIndex==0;
   globalChk.ToolTip=selectedProfileIndex==0?"Показывать во всех профилях":"Глобальные меню задаются в основном профиле";
   globalChk.Checked+=(_,_)=>{key["globalMenu"]=true;host.InvokeMarkDirty();};
   globalChk.Unchecked+=(_,_)=>{key["globalMenu"]=false;host.InvokeMarkDirty();};
   Grid.SetColumn(globalChk,4);rowGrid.Children.Add(globalChk);

   var delBtn=AhpButton("Удалить меню","#6C2B30",()=>{
    if(StudioModalHost.Confirm(host,"Удалить меню?",$"Убрать «{key["name"]}» из профиля?","Удалить",isDanger:true)!=MessageBoxResult.Yes)return;
    keys.RemoveAt(capK);host.InvokeMarkDirty();RefreshAll();
   });
   delBtn.Content=KandoShellView.VectorGlyph("M5 5 L19 19 M19 5 L5 19");
   delBtn.Padding=new Thickness(8,3,8,3);
   Grid.SetColumn(delBtn,5);rowGrid.Children.Add(delBtn);

   var rowBorder=new Border{Child=rowGrid,Background=Hex("#2B3035"),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(0),Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,-1)};
   body.Children.Add(rowBorder);
  }

  var addPieBtn=AhpButton("+ Добавить круговое меню","#40C1B3",()=>{
   var used=keys.Select(k=>ProfileRules.NormalizeHotkey(k["hotkey"]?.ToString()??"")).ToHashSet(StringComparer.OrdinalIgnoreCase);
   string freeHk=new[]{"!q","!w","!e","!z","^!f1","^!f2","f8"}.FirstOrDefault(h=>!used.Contains(h))??"^!f11";
   keys.Add(MenuEditing.CreateKey($"Круговое меню {keys.Count+1}",freeHk));
   host.InvokeMarkDirty();RefreshAll();
  });
  addPieBtn.Foreground=Hex("#101418");
  addPieBtn.FontWeight=FontWeights.Bold;
  addPieBtn.Padding=new Thickness(20,10,20,10);
  addPieBtn.HorizontalAlignment=HorizontalAlignment.Center;
  addPieBtn.Margin=new Thickness(0,12,0,20);
  body.Children.Add(addPieBtn);

  // Expandable "More Profile Settings"
  var moreExp=new Expander {
   Header=new TextBlock{Text="Дополнительные настройки профиля",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold},
   IsExpanded=moreSettingsExpanded
  };
  AutomationProperties.SetName(moreExp,"Дополнительные настройки профиля");
  moreExp.Expanded+=(_,_)=>moreSettingsExpanded=true;
  moreExp.Collapsed+=(_,_)=>moreSettingsExpanded=false;

  var moreGrid=new Grid{Margin=new Thickness(0,10,0,0)};
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});

  var leftBox=new StackPanel();
  leftBox.Children.Add(new TextBlock{Text="Прямой вызов профиля",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var meta=profile["studioProfile"] as JsonObject??new JsonObject();
  void EnsureMeta()=>profile["studioProfile"]??=meta;
  var trigRec=new StudioHotkeyRecorder(meta["profileTriggerKey"]?.ToString()??"",showExamples:false,optional:true);
  trigRec.HotkeyChanged+=hk=>{
   EnsureMeta();
   if(hk.Length==0){meta.Remove("profileTriggerKey");meta.Remove("profileTriggerMode");}
   else meta["profileTriggerKey"]=hk;
   host.InvokeMarkDirty();
  };
  leftBox.Children.Add(trigRec);
  var trigMode=new ComboBox {
   Margin=new Thickness(0,8,0,0),
   ItemsSource=new[]{new KandoShellView.ChoiceOption("oneshot","Одноразовое нажатие"),new KandoShellView.ChoiceOption("toggle","Переключение (вкл/выкл)"),new KandoShellView.ChoiceOption("hold","Удержание")},
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=meta["profileTriggerMode"]?.ToString()??"oneshot"
  };
  trigMode.SelectionChanged+=(_,_)=>{if(trigMode.SelectedValue is string m){EnsureMeta();meta["profileTriggerMode"]=m;host.InvokeMarkDirty();}};
  leftBox.Children.Add(trigMode);
  var leftCard=new Border{Child=leftBox,Background=Hex("#2B3035"),BorderBrush=Hex("#495057"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(14)};
  Grid.SetColumn(leftCard,0);moreGrid.Children.Add(leftCard);

  var rightBox=new StackPanel();
  rightBox.Children.Add(new TextBlock{Text="Назначенные программы (.exe)",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
  AutomationProperties.SetName(trigMode,"Режим прямого вызова профиля");
  var handles=SettingsDocument.Array(profile,"ahkHandles");
  foreach(var h in handles.ToArray()) {
   string raw=h.ToString();
   var hRow=new DockPanel{Margin=new Thickness(0,0,0,4)};
   var rm=AhpButton("Убрать программу","#6C2B30",()=>{handles.Remove(h);if(handles.Count==0)handles.Add("ahk_group regApps");host.InvokeMarkDirty();RefreshAll();});
   rm.Content=KandoShellView.VectorGlyph("M5 5 L19 19 M19 5 L5 19");
   rm.Padding=new Thickness(6,2,6,2);
   DockPanel.SetDock(rm,Dock.Right);hRow.Children.Add(rm);
   hRow.Children.Add(new TextBlock{Text=raw.Replace("ahk_exe ","").Replace("ahk_group regApps","Все приложения (по умолчанию)"),Foreground=Hex("#DEE2E6"),VerticalAlignment=VerticalAlignment.Center});
   rightBox.Children.Add(hRow);
  }
  rightBox.Children.Add(AhpButton("Добавить программу","#495057",()=>{
   var picked=RunningWindowPicker.Pick(host,"Назначить программу профилю");
   if(picked==null)return;
   for(int i=handles.Count-1;i>=0;i--)if(handles[i].ToString()=="ahk_group regApps")handles.RemoveAt(i);
   if(!handles.Any(h=>string.Equals(h.ToString(),"ahk_exe "+picked.Exe,StringComparison.OrdinalIgnoreCase)))handles.Add("ahk_exe "+picked.Exe);
   host.InvokeMarkDirty();RefreshAll();
  }));
  var rightCard=new Border{Child=rightBox,Background=Hex("#2B3035"),BorderBrush=Hex("#495057"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(14)};
  Grid.SetColumn(rightCard,2);moreGrid.Children.Add(rightCard);

  rightBox.Children.Add(AhpButton("Условия профиля","#495057",()=>{host.EditAltProfile(selectedProfileIndex);RefreshAll();}));
  moreExp.Content=moreGrid;
  body.Children.Add(moreExp);

  root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  return root;
 }

 UIElement BuildEditMenuScreen() {
  var root=new DockPanel();
  var profile=Profiles[Math.Clamp(selectedProfileIndex,0,Profiles.Count-1)].AsObject();
  var keys=SettingsDocument.Array(profile,"pieKeys");
  var key=keys[Math.Clamp(editingKeyIndex,0,keys.Count-1)].AsObject();
  var menus=SettingsDocument.Array(key,"pieMenus");
  editingMenuIndex=Math.Clamp(editingMenuIndex,0,menus.Count-1);
  var menu=menus[editingMenuIndex].AsObject();
  host.SelectAltMenu(key,editingMenuIndex);
  var funcs=SettingsDocument.Array(menu,"functions");

  var head=new Border{Background=Hex("#2B3035"),Padding=new Thickness(20,12,20,12),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(0,0,0,1)};
  var hDock=new DockPanel();
  var backBtn=AhpButton("Назад к профилю","#495057",()=>{editingKeyIndex=-1;RefreshAll();});
  backBtn.Content=KandoShellView.LabelWithIcon("M15 5 L8 12 L15 19","Назад к профилю");
  DockPanel.SetDock(backBtn,Dock.Left);hDock.Children.Add(backBtn);
  backBtn.VerticalAlignment=VerticalAlignment.Center;
  var testBtn=AhpButton("Тест меню","#40C1B3",()=>host.InvokeOpenMenuTest(key,menu));
  testBtn.VerticalAlignment=VerticalAlignment.Center;
  testBtn.Foreground=Hex("#101418");testBtn.FontWeight=FontWeights.Bold;
  DockPanel.SetDock(testBtn,Dock.Right);hDock.Children.Add(testBtn);

  var mid=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var nameInput=new TextBox{Text=key["name"]?.ToString()??"",FontSize=17,FontWeight=FontWeights.SemiBold,Width=224,Margin=new Thickness(10,0,10,0)};
  hDock.SizeChanged+=(_,e)=>nameInput.Width=e.NewSize.Width<710?150:224;
  AutomationProperties.SetName(nameInput,"Название меню");
  nameInput.TextChanged+=(_,_)=>{key["name"]=nameInput.Text;host.InvokeMarkDirty();};
  mid.Children.Add(new TextBlock{Text=$"Клавиша: {HotkeyText.Display(key["hotkey"]?.ToString())}",Foreground=Hex("#40C1B3"),FontSize=15.5,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,12,0)});
  mid.Children.Add(nameInput);
  hDock.Children.Add(mid);
  head.Child=hDock;
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);

  var split=new Grid{Margin=new Thickness(10)};
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.15,GridUnitType.Star)});

  var preview=new MenuTestPreview{EditorSelectionMode=true};
  void UpdatePreview() {
   preview.Show(Settings,key,menu,System.IO.Path.GetDirectoryName(host.ActiveDocument?.FilePath),profile,false,true);
   preview.SetSelectedSector(editingSectorIndex);
  }
  void Enter(int target){editingMenuIndex=target;editingSectorIndex=1;RefreshAll();}
  preview.SubmenuIndexChanged+=Enter;
  preview.SectorSelected+=index=>{if(index>0){editingSectorIndex=index;editingTab=0;RefreshAll();}};
  UpdatePreview();
  var previewCard=new Border{Child=preview,Background=Hex("#181B1F"),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),ClipToBounds=true};
  Grid.SetColumn(previewCard,0);split.Children.Add(previewCard);

  var tabs=new TabControl{Background=Hex("#2B3035"),BorderBrush=Hex("#3C4249")};
  tabs.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
   <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="TabControl">
    <DockPanel>
     <UniformGrid Rows="1" DockPanel.Dock="Top" IsItemsHost="True"/>
     <Border BorderBrush="{TemplateBinding BorderBrush}" Background="{TemplateBinding Background}" BorderThickness="1">
      <ContentPresenter ContentSource="SelectedContent"/>
     </Border>
    </DockPanel>
   </ControlTemplate>
   """);
  split.SizeChanged+=(_,e)=>{
   split.ColumnDefinitions[2].Width=new GridLength(Math.Clamp(e.NewSize.Width*.47,350,620));
   tabs.FontSize=e.NewSize.Width<960?12:14;
  };
  var fnStack=new StackPanel{Margin=new Thickness(12)};
  var sectorList=new ListBox{MaxHeight=152,Margin=new Thickness(0,0,0,10)};
  AutomationProperties.SetName(sectorList,"Секторы меню");
  for(int i=1;i<funcs.Count;i++)sectorList.Items.Add(new ListBoxItem{Content=$"{i}. {funcs[i]["label"]}"});
  editingSectorIndex=Math.Clamp(editingSectorIndex,1,Math.Max(1,funcs.Count-1));
  if(sectorList.Items.Count>0)sectorList.SelectedIndex=editingSectorIndex-1;
  sectorList.SelectionChanged+=(_,_)=>{if(sectorList.SelectedIndex>=0){editingSectorIndex=sectorList.SelectedIndex+1;RefreshAll();}};
  fnStack.Children.Add(sectorList);

  var secBtns=new WrapPanel{Margin=new Thickness(0,0,0,10)};
  secBtns.Children.Add(AhpButton("+ Сектор","#40C1B3",()=>{
   funcs.Add(new JsonObject{["label"]=$"Сектор {funcs.Count}",["function"]="none",["params"]=new JsonObject(),["hotkey"]="",["enable"]=true,["enabled"]=true,["visible"]=true,["icon"]=new JsonObject{["filePath"]="",["size"]=24,["WBOnly"]=true}});
   editingSectorIndex=funcs.Count-1;host.InvokeMarkDirty();RefreshAll();
  }));
  secBtns.Children.Add(AhpButton("Удалить сектор","#6C2B30",()=>{
   if(funcs.Count<=2||editingSectorIndex<1||editingSectorIndex>=funcs.Count)return;
   funcs.RemoveAt(editingSectorIndex);editingSectorIndex=Math.Max(1,editingSectorIndex-1);host.InvokeMarkDirty();RefreshAll();
  }));
  foreach(int step in new[]{-1,1}) {
   var move=AhpButton(step<0?"Вверх":"Вниз","#495057",()=>{
    MenuEditing.Move(menu,editingSectorIndex,editingSectorIndex+step);
    editingSectorIndex+=step;host.InvokeMarkDirty();RefreshAll();
   });
   move.IsEnabled=editingSectorIndex+step>0&&editingSectorIndex+step<funcs.Count;
   secBtns.Children.Add(move);
  }
  foreach(Button b in secBtns.Children){b.Padding=new Thickness(7,4,7,4);b.FontSize=12;}
  fnStack.Children.Add(secBtns);

  if(editingSectorIndex>=1&&editingSectorIndex<funcs.Count) {
   var sec=funcs[editingSectorIndex].AsObject();
   var lblBox=new TextBox{Text=sec["label"]?.ToString()??""};
   lblBox.TextChanged+=(_,_)=>{
    sec["label"]=lblBox.Text;host.InvokeMarkDirty();UpdatePreview();
    if(sectorList.SelectedItem is ListBoxItem row)row.Content=$"{editingSectorIndex}. {lblBox.Text}";
   };
   AltShellControls.Field(fnStack,"Подпись сектора",lblBox);
   AltShellControls.SectorFields(host,fnStack,key,menu,editingSectorIndex,UpdatePreview,RefreshAll,Enter);
  }
  void Tab(string label,StackPanel content) {
   var tab=new TabItem{Header=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center},
    Padding=new Thickness(6,5,6,5),Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
   tab.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="TabItem">
     <Border Name="tab" Padding="4,8" CornerRadius="5,5,0,0" Background="Transparent" BorderThickness="1,1,1,0">
      <ContentPresenter ContentSource="Header" HorizontalAlignment="Center" VerticalAlignment="Center"/>
     </Border>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="tab" Property="BorderBrush" Value="#68737D"/></Trigger>
      <Trigger Property="IsSelected" Value="True">
       <Setter TargetName="tab" Property="Background" Value="#2B3035"/>
       <Setter TargetName="tab" Property="BorderBrush" Value="#495057"/>
       <Setter Property="Foreground" Value="White"/>
       <Setter Property="FontWeight" Value="SemiBold"/>
      </Trigger>
      <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="tab" Property="BorderBrush" Value="#40C1B3"/></Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
    """);
   AutomationProperties.SetName(tab,label);tabs.Items.Add(tab);
  }
  Tab("Функции",fnStack);
  var appStack=new StackPanel{Margin=new Thickness(10,4,10,10)};
  foreach(var (field,title,min,max) in new[]{("radius","Радиус кольца",12,120),("thickness","Толщина кольца",1,60),("labelRadius","Дистанция карточек",40,240),("pieAngle","Поворот",0,359)}) {
   var row=new DockPanel();
   var value=new TextBlock{MinWidth=54,TextAlignment=TextAlignment.Right,Text=menu[field]+(field=="pieAngle"?"°":" пкс")};
   DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);
   var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Value=Phase6Features.Number(menu[field])};
   AutomationProperties.SetName(slider,title);
   slider.ValueChanged+=(_,_)=>{
    menu[field]=(int)slider.Value;value.Text=menu[field]+(field=="pieAngle"?"°":" пкс");host.InvokeMarkDirty();UpdatePreview();
   };
   var caption=FieldLabel(title);caption.Margin=new Thickness(0,0,0,0);caption.VerticalAlignment=VerticalAlignment.Center;caption.Width=133;
   row.Children.Add(caption);row.Children.Add(slider);row.Margin=new Thickness(0,7,0,0);appStack.Children.Add(row);
  }
  var colors=MenuAppearance.Resolve(Settings,menu,profile:profile);
  var fields=new Dictionary<string,TextBox>();
  var colorGrid=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3};
  appStack.Children.Add(colorGrid);
  foreach(var (field,title,hex) in new[]{("backgroundColor","Фон",colors.Background),("selectionColor","Выделение",colors.Accent),("fontColor","Текст",colors.Text)}) {
   var row=new DockPanel();
   var swatch=new Border{Width=18,Height=26,CornerRadius=new CornerRadius(4),Background=Hex(hex),Margin=new Thickness(0,0,8,0)};
   row.Children.Add(swatch);
   var input=new TextBox{Text=hex,FontSize=12,Padding=new Thickness(2),MaxLength=7,ToolTip="Цвет в формате #RRGGBB"};
   fields[field]=input;AutomationProperties.SetName(input,"Цвет: "+title);
   input.TextChanged+=(_,_)=>{
    if(!MenuAppearance.Color(input.Text)){input.BorderBrush=Hex("#FF8080");return;}
    input.ClearValue(Control.BorderBrushProperty);swatch.Background=Hex(input.Text);
    if(fields.Values.Any(t=>!MenuAppearance.Color(t.Text)))return;
    foreach(var (name,box) in fields) {
     var c=Hex(box.Text).Color;
     int alpha=menu[name] is JsonArray{Count:>3} rgba?rgba[3].GetValue<int>():255;
     menu[name]=new JsonArray((int)c.R,(int)c.G,(int)c.B,alpha);
    }
    menu["studioStyle"]??=new JsonObject();
    menu["studioStyle"]["palette"]="original";
    menu["studioStyle"]["accent"]=fields["selectionColor"].Text;
    host.InvokeMarkDirty();UpdatePreview();
   };
   row.Children.Add(input);var group=new StackPanel{Margin=new Thickness(0,0,5,0)};colorGrid.Children.Add(group);AltShellControls.Field(group,title,row);
  }
  var full=AhpButton("Полное оформление меню…","#0D6EFD",()=>{host.EditAltMenu(key,menu);RefreshAll();});
  full.Margin=new Thickness(0,12,0,0);appStack.Children.Add(full);
  Tab("Оформление меню",appStack);

  var launchStack=new StackPanel{Margin=new Thickness(12)};
  launchStack.Children.Add(FieldLabel("Сочетание запуска"));
  var rec=new StudioHotkeyRecorder(key["hotkey"]?.ToString()??"^space",showExamples:false);
  rec.HotkeyChanged+=hk=>{key["hotkey"]=hk;host.InvokeMarkDirty();RefreshAll();};
  launchStack.Children.Add(rec);
  launchStack.Children.Add(FieldLabel("Режим клавиши"));
  var tBox=new ComboBox {
   ItemsSource=new[]{new KandoShellView.ChoiceOption("oneshot","Одноразовое нажатие"),new KandoShellView.ChoiceOption("toggle","Переключение (вкл/выкл)"),new KandoShellView.ChoiceOption("hold","Удержание")},
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=ProfileRules.ReadTriggerMode(key["activationMode"])
  };
  var sBox=new ComboBox {
   ItemsSource=new[]{new KandoShellView.ChoiceOption("click","По клику"),new KandoShellView.ChoiceOption("hover","По наведению"),new KandoShellView.ChoiceOption("hoverFurther","При наведении дальше")},
   DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=ProfileRules.ReadSelectionMode(key["activationMode"])
  };
  void SaveAct(){ProfileRules.WriteActivationModes(key,tBox.SelectedValue as string??"oneshot",sBox.SelectedValue as string??"click");host.InvokeMarkDirty();}
  tBox.SelectionChanged+=(_,_)=>SaveAct();
  sBox.SelectionChanged+=(_,_)=>SaveAct();
  launchStack.Children.Add(tBox);
  launchStack.Children.Add(FieldLabel("Выбор опций"));
  launchStack.Children.Add(sBox);
  var center=new CheckBox{Content="Открывать по центру экрана",Margin=new Thickness(0,12,0,0),IsChecked=key["activationMode"]?["openMenuInCenter"]?.ToString()=="true"};
  center.Click+=(_,_)=>{key["activationMode"]??=new JsonObject();key["activationMode"]["openMenuInCenter"]=center.IsChecked==true;host.InvokeMarkDirty();};
  launchStack.Children.Add(center);
  AutomationProperties.SetName(tBox,"Режим клавиши");AutomationProperties.SetName(sBox,"Выбор опций");
  Tab("Параметры запуска",launchStack);
  tabs.SelectedIndex=editingTab;
  tabs.SelectionChanged+=(_,e)=>{if(e.Source==tabs)editingTab=tabs.SelectedIndex;};

  Grid.SetColumn(tabs,2);split.Children.Add(tabs);
  root.Children.Add(split);
  return root;
 }

 static TextBlock FieldLabel(string text)=>new(){Text=text,Foreground=Hex("#ADB5BD"),FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,4)};

 static Button AhpButton(string caption,string bgHex,Action click) {
  var b=new Button{Content=caption,Background=Hex(bgHex),Foreground=Brushes.White,BorderThickness=new Thickness(0),Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,6,0),Cursor=System.Windows.Input.Cursors.Hand};
  AutomationProperties.SetName(b,caption);
  if(bgHex=="#40C1B3")b.Foreground=Hex("#101418");
  b.Click+=(_,_)=>click();
  return b;
 }
}
