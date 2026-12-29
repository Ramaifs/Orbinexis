using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

/// <summary>
/// Faithful AutoHotPie Classic interface mode (#212529 dark slate + #40C1B3 mint-teal gradient bar,
/// Profile overview with Pie Menus table & More Profile Settings, and 3-tab Menu Editor)
/// operating directly on the shared Orbinexis WorkspaceDocument (studio.json).
/// </summary>
internal sealed class AutoHotPieShellView : DockPanel {
 readonly StudioWindow host;
 readonly ContentControl screenHost=new();
 int selectedProfileIndex,editingKeyIndex=-1,editingMenuIndex,editingSectorIndex=1;
 bool moreSettingsExpanded;

 static SolidColorBrush Hex(string h)=>new((Color)ColorConverter.ConvertFromString(h));
 JsonObject Settings=>host.ActiveDocument?.Settings;
 JsonArray Profiles=>Settings!=null?SettingsDocument.Array(Settings,"appProfiles"):new JsonArray();

 internal AutoHotPieShellView(StudioWindow owner) {
  host=owner;
  AutomationProperties.SetName(this,"Интерфейс AutoHotPie Classic");
  Background=Hex("#212529");

  // Classic AutoHotPie top gradient bar (blue -> mint-teal)
  var topBar=new Border {
   Height=64,
   Background=new LinearGradientBrush(Color.FromRgb(0x20,0xC9,0x97),Color.FromRgb(0x0D,0x6E,0xFD),new Point(0,0.5),new Point(1,0.5))
  };
  var topDock=new DockPanel{Margin=new Thickness(24,0,24,0)};
  topBar.Child=topDock;
  DockPanel.SetDock(topBar,Dock.Top);
  Children.Add(topBar);

  var leftNav=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  leftNav.Children.Add(AhpButton("⚙ Настройки","#343A40",()=>host.InvokeOpenSettingsFromAlt()));
  leftNav.Children.Add(AhpButton("🌐 Переводчик","#343A40",()=>host.InvokeOpenTranslatorFromAlt()));
  leftNav.Children.Add(AhpButton("🎓 Туториал","#343A40",()=>host.InvokeOpenTutorial()));
  var switcher=KandoShellView.BuildInterfaceSwitcher(owner,"autohotpie");
  switcher.Margin=new Thickness(8,0,0,0);
  leftNav.Children.Add(switcher);
  DockPanel.SetDock(leftNav,Dock.Left);topDock.Children.Add(leftNav);

  var saveRunBtn=AhpButton("Сохранить и запустить  ›","#198754",()=>{
   host.InvokeSave();
   if(!host.IsRuntimeRunning)host.InvokeToggleRuntime();
   else host.InvokeRestartRuntime();
  });
  saveRunBtn.FontWeight=FontWeights.Bold;
  saveRunBtn.Padding=new Thickness(18,8,18,8);
  DockPanel.SetDock(saveRunBtn,Dock.Right);topDock.Children.Add(saveRunBtn);

  Children.Add(screenHost);
  RefreshAll();
 }

 internal void RefreshAll() {
  if(editingKeyIndex>=0)screenHost.Content=BuildEditMenuScreen();
  else screenHost.Content=BuildOverviewScreen();
 }

 UIElement BuildOverviewScreen() {
  var root=new DockPanel();
  if(Profiles.Count==0)return new TextBlock{Text="Откройте проект.",Foreground=Brushes.White,Margin=new Thickness(24)};
  selectedProfileIndex=Math.Clamp(selectedProfileIndex,0,Profiles.Count-1);
  var profile=Profiles[selectedProfileIndex].AsObject();

  // Profile selector bar (#343A40)
  var profBar=new Border{Background=Hex("#2B3035"),Padding=new Thickness(24,14,24,14),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(0,0,0,1)};
  var profRow=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  profRow.Children.Add(new TextBlock{Text="Профиль:",FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});

  var profCombo=new ComboBox{MinWidth=260,Margin=new Thickness(0,0,10,0)};
  for(int i=0;i<Profiles.Count;i++)profCombo.Items.Add(Profiles[i]["name"]?.ToString()??$"Профиль {i+1}");
  profCombo.SelectedIndex=selectedProfileIndex;
  profCombo.SelectionChanged+=(_,_)=>{
   if(profCombo.SelectedIndex>=0&&profCombo.SelectedIndex!=selectedProfileIndex) {
    selectedProfileIndex=profCombo.SelectedIndex;RefreshAll();
   }
  };
  profRow.Children.Add(profCombo);

  profRow.Children.Add(AhpButton("+ Новый","#495057",()=>{
   var copy=(JsonObject)Profiles[0].DeepClone();
   copy["name"]=$"Профиль {Profiles.Count+1}";
   copy["ahkHandles"]=new JsonArray("ahk_exe notepad.exe");
   copy["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0};
   Profiles.Add(copy);selectedProfileIndex=Profiles.Count-1;
   host.InvokeMarkDirty();RefreshAll();
  }));
  profRow.Children.Add(AhpButton("✕ Удалить","#6C2B30",()=>{
   if(Profiles.Count<=1)return;
   Profiles.RemoveAt(selectedProfileIndex);selectedProfileIndex=0;
   host.InvokeMarkDirty();RefreshAll();
  }));
  var enCheck=new CheckBox{Content="Включён",Foreground=Brushes.White,IsChecked=ProfileRules.Enabled(profile),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
  enCheck.Checked+=(_,_)=>{profile["enable"]=true;host.InvokeMarkDirty();};
  enCheck.Unchecked+=(_,_)=>{profile["enable"]=false;host.InvokeMarkDirty();};
  profRow.Children.Add(enCheck);
  profBar.Child=profRow;
  DockPanel.SetDock(profBar,Dock.Top);root.Children.Add(profBar);

  // Center table + Add Pie Menu + More Profile Settings
  var body=new StackPanel{MaxWidth=960,Margin=new Thickness(24,20,24,24)};
  var tableHeader=new Grid{Margin=new Thickness(0,0,0,8)};
  foreach(double w in new[]{120,76,190,260,96,44})tableHeader.ColumnDefinitions.Add(new ColumnDefinition{Width=w==260?new GridLength(1,GridUnitType.Star):new GridLength(w)});
  string[] cols=["","Цвет","Клавиша","Название","Глобально",""];
  for(int c=0;c<cols.Length;c++) {
   var th=new TextBlock{Text=cols[c],Foreground=Hex("#ADB5BD"),FontWeight=FontWeights.SemiBold,FontSize=12.5};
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
   foreach(double w in new[]{120,76,190,260,96,44})rowGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=w==260?new GridLength(1,GridUnitType.Star):new GridLength(w)});

   var editBtn=AhpButton("Редактировать","#0D6EFD",()=>{editingKeyIndex=capK;editingMenuIndex=0;editingSectorIndex=1;RefreshAll();});
   editBtn.HorizontalAlignment=HorizontalAlignment.Left;
   Grid.SetColumn(editBtn,0);rowGrid.Children.Add(editBtn);

   var colorBtn=new Button{Width=42,Height=28,Background=Hex(colors?.Accent??"#40C1B3"),BorderBrush=Brushes.White,BorderThickness=new Thickness(1),ToolTip="Оформление меню"};
   colorBtn.Click+=(_,_)=>{host.InvokeOpenAppearance();RefreshAll();};
   Grid.SetColumn(colorBtn,1);rowGrid.Children.Add(colorBtn);

   var hkText=new TextBlock{Text=HotkeyText.Display(key["hotkey"]?.ToString()??""),Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
   Grid.SetColumn(hkText,2);rowGrid.Children.Add(hkText);

   var nameText=new TextBlock{Text=key["name"]?.ToString()??$"Меню {ki+1}",Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
   Grid.SetColumn(nameText,3);rowGrid.Children.Add(nameText);

   var globalChk=new CheckBox{IsChecked=key["globalMenu"]?.GetValue<bool>()==true,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   globalChk.Checked+=(_,_)=>{key["globalMenu"]=true;host.InvokeMarkDirty();};
   globalChk.Unchecked+=(_,_)=>{key["globalMenu"]=false;host.InvokeMarkDirty();};
   Grid.SetColumn(globalChk,4);rowGrid.Children.Add(globalChk);

   var delBtn=AhpButton("✕","#6C2B30",()=>{
    if(keys.Count<=1)return;
    keys.RemoveAt(capK);host.InvokeMarkDirty();RefreshAll();
   });
   delBtn.Padding=new Thickness(8,3,8,3);
   Grid.SetColumn(delBtn,5);rowGrid.Children.Add(delBtn);

   var rowBorder=new Border{Child=rowGrid,Background=Hex("#2B3035"),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,8)};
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
   Header=new TextBlock{Text="Дополнительные настройки профиля (клавиша включения и назначенные программы)",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold},
   IsExpanded=moreSettingsExpanded
  };
  moreExp.Expanded+=(_,_)=>moreSettingsExpanded=true;
  moreExp.Collapsed+=(_,_)=>moreSettingsExpanded=false;

  var moreGrid=new Grid{Margin=new Thickness(0,10,0,0)};
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});
  moreGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});

  // Left box: Profile Enable / Direct Trigger Key
  var leftBox=new StackPanel();
  leftBox.Children.Add(new TextBlock{Text="Прямой вызов профиля (поверх любых окон)",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var meta=profile["studioProfile"] as JsonObject??new JsonObject();
  profile["studioProfile"]=meta;
  var trigRec=new StudioHotkeyRecorder(meta["profileTriggerKey"]?.ToString()??"",showExamples:false);
  trigRec.HotkeyChanged+=hk=>{meta["profileTriggerKey"]=hk;host.InvokeMarkDirty();};
  leftBox.Children.Add(trigRec);
  var trigMode=new ComboBox {
   Margin=new Thickness(0,8,0,0),
   ItemsSource=new[]{new KeyValuePair<string,string>("oneshot","Одноразовое нажатие"),new KeyValuePair<string,string>("toggle","Переключение (вкл/выкл)"),new KeyValuePair<string,string>("hold","Зажатие (отжал — скрыть)")},
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=meta["profileTriggerMode"]?.ToString()??"oneshot"
  };
  trigMode.SelectionChanged+=(_,_)=>{if(trigMode.SelectedValue is string m){meta["profileTriggerMode"]=m;host.InvokeMarkDirty();}};
  leftBox.Children.Add(trigMode);
  var leftCard=new Border{Child=leftBox,Background=Hex("#2B3035"),BorderBrush=Hex("#495057"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(14)};
  Grid.SetColumn(leftCard,0);moreGrid.Children.Add(leftCard);

  // Right box: Assigned Programs
  var rightBox=new StackPanel();
  rightBox.Children.Add(new TextBlock{Text="Назначенные программы (.exe)",Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
  var handles=SettingsDocument.Array(profile,"ahkHandles");
  foreach(var h in handles.ToArray()) {
   string raw=h.ToString();
   var hRow=new DockPanel{Margin=new Thickness(0,0,0,4)};
   var rm=AhpButton("✕","#6C2B30",()=>{handles.Remove(h);if(handles.Count==0)handles.Add("ahk_group regApps");host.InvokeMarkDirty();RefreshAll();});
   rm.Padding=new Thickness(6,2,6,2);
   DockPanel.SetDock(rm,Dock.Right);hRow.Children.Add(rm);
   hRow.Children.Add(new TextBlock{Text=raw.Replace("ahk_exe ","").Replace("ahk_group regApps","Все приложения (по умолчанию)"),Foreground=Hex("#DEE2E6"),VerticalAlignment=VerticalAlignment.Center});
   rightBox.Children.Add(hRow);
  }
  rightBox.Children.Add(AhpButton("+ Добавить программу (Get Focused / 5 сек)","#495057",()=>{
   var picked=RunningWindowPicker.Pick(host,"Назначить программу профилю");
   if(picked==null)return;
   for(int i=handles.Count-1;i>=0;i--)if(handles[i].ToString()=="ahk_group regApps")handles.RemoveAt(i);
   handles.Add("ahk_exe "+picked.Exe);
   host.InvokeMarkDirty();RefreshAll();
  }));
  var rightCard=new Border{Child=rightBox,Background=Hex("#2B3035"),BorderBrush=Hex("#495057"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(14)};
  Grid.SetColumn(rightCard,2);moreGrid.Children.Add(rightCard);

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
  var menu=menus[Math.Clamp(editingMenuIndex,0,menus.Count-1)].AsObject();
  var funcs=SettingsDocument.Array(menu,"functions");

  // Header bar: Back | Key | Menu Name | Test
  var head=new Border{Background=Hex("#2B3035"),Padding=new Thickness(20,12,20,12),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(0,0,0,1)};
  var hDock=new DockPanel();
  var backBtn=AhpButton("‹ Назад к профилю","#495057",()=>{editingKeyIndex=-1;RefreshAll();});
  DockPanel.SetDock(backBtn,Dock.Left);hDock.Children.Add(backBtn);
  var testBtn=AhpButton("▶ Тест меню","#40C1B3",()=>host.InvokeOpenMenuTest(key,menu));
  testBtn.Foreground=Hex("#101418");testBtn.FontWeight=FontWeights.Bold;
  DockPanel.SetDock(testBtn,Dock.Right);hDock.Children.Add(testBtn);

  var mid=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var nameInput=new TextBox{Text=key["name"]?.ToString()??"",FontSize=18,FontWeight=FontWeights.SemiBold,MinWidth=240,Margin=new Thickness(10,0,10,0)};
  nameInput.TextChanged+=(_,_)=>{key["name"]=nameInput.Text;host.InvokeMarkDirty();};
  mid.Children.Add(new TextBlock{Text=$"Клавиша: {HotkeyText.Display(key["hotkey"]?.ToString())}",Foreground=Hex("#40C1B3"),FontSize=16,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,12,0)});
  mid.Children.Add(nameInput);
  hDock.Children.Add(mid);
  head.Child=hDock;
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);

  // Split: Left live ring preview + Right 3 Classic Tabs (Функции, Оформление меню, Параметры запуска)
  var split=new Grid{Margin=new Thickness(18)};
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});
  split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.15,GridUnitType.Star)});

  var preview=new MenuTestPreview();
  preview.Show(Settings,key,menu,System.IO.Path.GetDirectoryName(host.ActiveDocument?.FilePath),profile,simulate:true,showSelection:true);
  var previewCard=new Border{Child=preview,Background=Hex("#181B1F"),BorderBrush=Hex("#3C4249"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
  Grid.SetColumn(previewCard,0);split.Children.Add(previewCard);

  var tabs=new TabControl();
  // Tab 1: Функции
  var fnStack=new StackPanel{Margin=new Thickness(12)};
  var sectorList=new ListBox{MaxHeight=180,Margin=new Thickness(0,0,0,10)};
  for(int i=1;i<funcs.Count;i++)sectorList.Items.Add($"{i}. {funcs[i]["label"]}");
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
  fnStack.Children.Add(secBtns);

  if(editingSectorIndex>=1&&editingSectorIndex<funcs.Count) {
   var sec=funcs[editingSectorIndex].AsObject();
   var lblBox=new TextBox{Text=sec["label"]?.ToString()??""};
   lblBox.TextChanged+=(_,_)=>{sec["label"]=lblBox.Text;host.InvokeMarkDirty();preview.Show(Settings,key,menu,System.IO.Path.GetDirectoryName(host.ActiveDocument?.FilePath),profile,true,true);};
   fnStack.Children.Add(FieldLabel("Подпись сектора"));fnStack.Children.Add(lblBox);
   var fnBox=new ComboBox {
    ItemsSource=new[]{
     new KeyValuePair<string,string>("none","Без действия"),new KeyValuePair<string,string>("launchApplication","Запустить приложение"),
     new KeyValuePair<string,string>("openURL","Открыть сайт"),new KeyValuePair<string,string>("openFolder","Открыть папку"),
     new KeyValuePair<string,string>("sendKey","Нажать клавиши"),new KeyValuePair<string,string>("textSnippet","Вставить шаблон"),
     new KeyValuePair<string,string>("submenu","Подменю")
    },DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=sec["function"]?.ToString()??"none"
   };
   fnBox.SelectionChanged+=(_,_)=>{if(fnBox.SelectedValue is string f){sec["function"]=f;sec["params"]=ActionParameters.Defaults(f);host.InvokeMarkDirty();}};
   fnStack.Children.Add(FieldLabel("Функция"));fnStack.Children.Add(fnBox);
  }
  tabs.Items.Add(new TabItem{Header="Функции",Content=new ScrollViewer{Content=fnStack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});

  // Tab 2: Оформление меню
  var appStack=new StackPanel{Margin=new Thickness(12)};
  appStack.Children.Add(FieldLabel("Радиус центрального кольца (px)"));
  var radBox=new TextBox{Text=menu["radius"]?.ToString()??"34"};
  radBox.TextChanged+=(_,_)=>{if(int.TryParse(radBox.Text,out int r)&&r is >=12 and <=120){menu["radius"]=r;host.InvokeMarkDirty();preview.Show(Settings,key,menu,System.IO.Path.GetDirectoryName(host.ActiveDocument?.FilePath),profile,true,true);}};
  appStack.Children.Add(radBox);
  appStack.Children.Add(FieldLabel("Дистанция карточек (px)"));
  var distBox=new TextBox{Text=menu["labelRadius"]?.ToString()??"72"};
  distBox.TextChanged+=(_,_)=>{if(int.TryParse(distBox.Text,out int d)&&d is >=40 and <=240){menu["labelRadius"]=d;host.InvokeMarkDirty();preview.Show(Settings,key,menu,System.IO.Path.GetDirectoryName(host.ActiveDocument?.FilePath),profile,true,true);}};
  appStack.Children.Add(distBox);
  appStack.Children.Add(AhpButton("Открыть полное «Оформление меню»…","#0D6EFD",()=>{host.InvokeOpenAppearance();RefreshAll();}));
  tabs.Items.Add(new TabItem{Header="Оформление меню",Content=appStack});

  // Tab 3: Параметры запуска
  var launchStack=new StackPanel{Margin=new Thickness(12)};
  launchStack.Children.Add(FieldLabel("Сочетание запуска"));
  var rec=new StudioHotkeyRecorder(key["hotkey"]?.ToString()??"^space",showExamples:true);
  rec.HotkeyChanged+=hk=>{key["hotkey"]=hk;host.InvokeMarkDirty();RefreshAll();};
  launchStack.Children.Add(rec);
  launchStack.Children.Add(FieldLabel("Режим клавиши"));
  var tBox=new ComboBox {
   ItemsSource=new[]{new KeyValuePair<string,string>("oneshot","Одноразовое нажатие"),new KeyValuePair<string,string>("toggle","Переключение (вкл/выкл)"),new KeyValuePair<string,string>("hold","Зажатие (отжал — скрыть)")},
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=ProfileRules.ReadTriggerMode(key["activationMode"])
  };
  var sBox=new ComboBox {
   ItemsSource=new[]{new KeyValuePair<string,string>("click","По клику"),new KeyValuePair<string,string>("hover","По наведению"),new KeyValuePair<string,string>("hoverFurther","При наведении дальше")},
   DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=ProfileRules.ReadSelectionMode(key["activationMode"])
  };
  void SaveAct(){ProfileRules.WriteActivationModes(key,tBox.SelectedValue as string??"oneshot",sBox.SelectedValue as string??"click");host.InvokeMarkDirty();}
  tBox.SelectionChanged+=(_,_)=>SaveAct();
  sBox.SelectionChanged+=(_,_)=>SaveAct();
  launchStack.Children.Add(tBox);
  launchStack.Children.Add(FieldLabel("Выбор опций"));
  launchStack.Children.Add(sBox);
  tabs.Items.Add(new TabItem{Header="Параметры запуска",Content=new ScrollViewer{Content=launchStack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});

  Grid.SetColumn(tabs,2);split.Children.Add(tabs);
  root.Children.Add(split);
  return root;
 }

 static TextBlock FieldLabel(string text)=>new(){Text=text,Foreground=Hex("#ADB5BD"),FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,4)};

 static Button AhpButton(string caption,string bgHex,Action click) {
  var b=new Button{Content=caption,Background=Hex(bgHex),Foreground=Brushes.White,BorderThickness=new Thickness(0),Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0),Cursor=System.Windows.Input.Cursors.Hand};
  b.Click+=(_,_)=>click();
  return b;
 }
}
