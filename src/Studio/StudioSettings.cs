using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

public sealed partial class StudioWindow {
 ScrollViewer settingsPage;
 TabControl settingsTabs;
 ComboBox settingsTheme,settingsOptTrSpeed,settingsInterfaceMode;
 CheckBox settingsReturnPointer,settingsRmbBack;
 TextBox settingsAccent;
 Slider settingsOptTrIdle,settingsBgOpacity;
 Panel settingsOptTrIdlePanel;
 Border settingsBgThumb;
 TextBlock settingsBgStatus,settingsBgOpacityReadout;
 Button settingsBgClearBtn;
 CheckBox settingsLine,settingsGlow,settingsRuntimeStatus,settingsRuntimeAnimation,settingsStartup;
 CheckBox settingsOptTrayIdle,settingsOptCacheTrim,settingsOptLightOverlay,settingsOptLowPoll,settingsOptTrAuto,settingsOptTrFreeze;
 TextBlock settingsMenu,settingsStartupDetails,settingsAccentError,settingsOptTrSpeedHint,settingsOptTrIdleReadout;
 TextBlock settingsOptRuntimeBadgeText,settingsOptTrBadgeText;
 Button settingsStudioSwatch,settingsMenuSwatch,settingsRuntimeCommand;
 string startupError;
 bool syncingSettings;

 UIElement BuildSettingsPage() {
  if(settingsPage!=null){RefreshStudioSettings();return settingsPage;}
  var content=new StackPanel{MaxWidth=1160,HorizontalAlignment=HorizontalAlignment.Stretch};
  var settingsHeading=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  settingsHeading.Children.Add(new TextBlock{Text="Настройки",FontSize=27,FontWeight=FontWeights.SemiBold});
  var settingsSub=new TextBlock{Text="Параметры Studio, Runtime и рабочего пространства",FontSize=12.5,Margin=new Thickness(0,6,0,0)};settingsSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");settingsHeading.Children.Add(settingsSub);
  content.Children.Add(new Border{MinHeight=85,Child=settingsHeading});

  settingsTabs=new TabControl();
  AutomationProperties.SetName(settingsTabs,"Разделы настроек");
  var tabsCard=Card(settingsTabs,"OrbitSurface");
  tabsCard.CornerRadius=new CornerRadius(14);
  tabsCard.Padding=new Thickness(18);
  content.Children.Add(tabsCard);

  // Tab 1: Studio
  var appearance=new StackPanel{Margin=new Thickness(2,4,2,2)};
  var studioTab=new TabItem{Header="Studio",Content=appearance};
  settingsTabs.Items.Add(studioTab);

  appearance.Children.Add(Heading("Интерфейс Studio"));
  var advancedAppearance=new StackPanel();
  void Label(Panel panel,string text)=>panel.Children.Add(new TextBlock{Text=text,Margin=new Thickness(0,9,0,5),TextWrapping=TextWrapping.Wrap});
  Label(advancedAppearance,"Тема Studio");
  settingsTheme=new ComboBox{ItemsSource=StudioPalettes.Names.Select(name=>new AppearanceChoice(name.ToLowerInvariant(),name)).ToArray(),DisplayMemberPath="Name",SelectedValuePath="Code"};
  AutomationProperties.SetName(settingsTheme,"Тема Studio");advancedAppearance.Children.Add(settingsTheme);
  Label(appearance,"Акцент Studio");
  var accentNote=new TextBlock{Text="Выбор цвета не меняет вид меню Runtime.",FontSize=12,Margin=new Thickness(0,0,0,12)};accentNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");appearance.Children.Add(accentNote);
  var swatches=new WrapPanel{Margin=new Thickness(0,8,0,20)};appearance.Children.Add(swatches);
  foreach(string hex in new[]{"#AF9BFF","#78B6FF","#74DEBF","#F2C879","#EE92B6","#C9CEDA"}){string color=hex;var swatch=new Button{Content=new Ellipse{Width=24,Height=24,Fill=StudioTheme.Brush(color)},ToolTip=color,MinWidth=32,MinHeight=32,Padding=new Thickness(3),Margin=new Thickness(0,0,8,0)};AutomationProperties.SetName(swatch,"Акцент Studio "+color);swatch.Click+=(_,_)=>{settingsAccent.Text=color;ApplySettingsAccent();};swatches.Children.Add(swatch);}
  Label(advancedAppearance,"Свой цвет · #RRGGBB");
  var accentRow=new DockPanel();
  settingsStudioSwatch=ColorSwatch("Выбрать акцент Studio",EditStudioAccent);
  DockPanel.SetDock(settingsStudioSwatch,Dock.Right);accentRow.Children.Add(settingsStudioSwatch);
  settingsAccent=new TextBox{MaxLength=7};AutomationProperties.SetName(settingsAccent,"Акцентный цвет Studio");accentRow.Children.Add(settingsAccent);
  advancedAppearance.Children.Add(accentRow);
  settingsAccentError=new TextBlock{TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed,Margin=new Thickness(0,4,0,0)};
  settingsAccentError.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  AutomationProperties.SetLiveSetting(settingsAccentError,AutomationLiveSetting.Polite);
  advancedAppearance.Children.Add(settingsAccentError);
  settingsAccent.TextChanged+=(_,_)=>ShowAccentError(null);
  var accentCommands=new WrapPanel{Margin=new Thickness(0,7,0,0)};
  advancedAppearance.Children.Add(accentCommands);
  Command(accentCommands,"Применить акцент",ApplySettingsAccent);
  settingsRuntimeStatus=new CheckBox{Content="Показывать состояние Runtime",MinHeight=44};advancedAppearance.Children.Add(settingsRuntimeStatus);
  settingsRuntimeStatus.ToolTip="Состояние и подсказка кнопки в нижней части навигации.";
  var paletteCommands=new WrapPanel{Margin=new Thickness(0,12,0,0)};
  advancedAppearance.Children.Add(paletteCommands);
  Command(paletteCommands,"Редактор палитры…",EditStudioPalette);
  Command(paletteCommands,"Импорт JSON…",ImportStudioPalette);
  Command(paletteCommands,"Экспорт JSON…",ExportStudioPalette);

  var optJumpRow=new DockPanel{Margin=new Thickness(0,14,0,0)};
  var openOptBtn=Command(optJumpRow,"Открыть оптимизацию",()=>settingsTabs.SelectedIndex=2);
  DockPanel.SetDock(openOptBtn,Dock.Right);
  var optJumpCopy=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
  optJumpCopy.Children.Add(new TextBlock{Text="Анимации и производительность",FontWeight=FontWeights.SemiBold});
  var optJumpSub=new TextBlock{Text="Переходы, фон Studio, облегчённый Runtime и память переводчика вынесены во вкладку «Оптимизация».",TextWrapping=TextWrapping.Wrap,FontSize=12.5};
  optJumpSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  optJumpCopy.Children.Add(optJumpSub);
  optJumpRow.Children.Add(optJumpCopy);
  appearance.Children.Add(optJumpRow);
  appearance.Children.Add(new Expander{Header="Тема и дополнительные параметры Studio",Content=advancedAppearance,Margin=new Thickness(0,18,0,0)});

  // Custom Studio background image card with built-in cropper
  var bgCardInner=new StackPanel();
  var bgTopRow=new DockPanel();
  settingsBgThumb=new Border{Width=96,Height=54,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center};
  settingsBgThumb.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  settingsBgThumb.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(settingsBgThumb,Dock.Left);
  bgTopRow.Children.Add(settingsBgThumb);
  var bgMeta=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  bgMeta.Children.Add(new TextBlock{Text="Фон приложения",FontSize=14,FontWeight=FontWeights.SemiBold});
  settingsBgStatus=new TextBlock{Text="Используется стандартный фон Studio.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,8)};
  settingsBgStatus.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  bgMeta.Children.Add(settingsBgStatus);
  var bgBtns=new WrapPanel();
  var bgPickBtn=Command(bgBtns,"Выбрать и обрезать…",()=>{
   SettingsChange(()=>{
    string saved=ImageCropWindow.PickCropAndSave(this,"Обрезка фона приложения","studio-bg.png",16.0/9.0,1920);
    if(saved==null)return;
    StudioPreferences.Current.UpdateBackground(imagePath:saved);
    RefreshStudioBackground();
    status.Text="Фон приложения обновлён.";
   });
  });
  AutomationProperties.SetName(bgPickBtn,"Выбрать фон приложения");
  settingsBgClearBtn=Command(bgBtns,"Убрать фон",()=>{
   SettingsChange(()=>{
    StudioPreferences.Current.UpdateBackground(imagePath:"");
    RefreshStudioBackground();
    status.Text="Собственный фон приложения убран.";
   });
  });
  AutomationProperties.SetName(settingsBgClearBtn,"Убрать фон приложения");
  bgMeta.Children.Add(bgBtns);
  bgTopRow.Children.Add(bgMeta);
  bgCardInner.Children.Add(bgTopRow);
  var bgOpacityHead=new DockPanel{Margin=new Thickness(0,10,0,0)};
  settingsBgOpacityReadout=new TextBlock{FontSize=12.5,FontWeight=FontWeights.SemiBold};
  settingsBgOpacityReadout.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  DockPanel.SetDock(settingsBgOpacityReadout,Dock.Right);
  bgOpacityHead.Children.Add(settingsBgOpacityReadout);
  bgOpacityHead.Children.Add(new TextBlock{Text="Яркость фона приложения",FontSize=12.5});
  bgCardInner.Children.Add(bgOpacityHead);
  settingsBgOpacity=new Slider{Minimum=10,Maximum=85,TickFrequency=5,IsSnapToTickEnabled=true,Margin=new Thickness(0,4,0,0)};
  AutomationProperties.SetName(settingsBgOpacity,"Яркость фона приложения");
  settingsBgOpacity.ValueChanged+=(_,_)=>{
   if(syncingSettings)return;
   double op=Math.Round(settingsBgOpacity.Value/100.0,2);
   settingsBgOpacityReadout.Text=$"{(int)Math.Round(op*100)}%";
   SettingsChange(()=>{
    StudioPreferences.Current.UpdateBackground(opacity:op);
    RefreshStudioBackground();
   });
  };
  bgCardInner.Children.Add(settingsBgOpacity);
  var bgCard=Card(bgCardInner,"OrbitControl");
  bgCard.CornerRadius=new CornerRadius(12);bgCard.Padding=new Thickness(14,12,14,12);bgCard.Margin=new Thickness(0,14,0,4);
  appearance.Children.Add(bgCard);

  // Interface Mode switcher (Orbinexis Studio / Kando Style / AutoHotPie Classic) + Tutorial + Kando Import
  var ifaceInner=new StackPanel();
  ifaceInner.Children.Add(new TextBlock{Text="Интерфейс приложения и обучение",FontSize=14,FontWeight=FontWeights.SemiBold});
  var ifaceSub=new TextBlock{
   Text="Переключайте стиль редактора мгновенно — все три интерфейса работают с одним и тем же проектом studio.json.",
   FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,10)
  };
  ifaceSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  ifaceInner.Children.Add(ifaceSub);
  settingsInterfaceMode=new ComboBox {
   ItemsSource=new[]{
    new AppearanceChoice("orbinexis","Orbinexis Studio (по умолчанию)"),
    new AppearanceChoice("kando","Kando Style (коллекции и док элементов)"),
    new AppearanceChoice("autohotpie","AutoHotPie Classic (классическая таблица и вкладки)")
   },DisplayMemberPath="Name",SelectedValuePath="Code",Margin=new Thickness(0,0,0,10)
  };
  AutomationProperties.SetName(settingsInterfaceMode,"Режим интерфейса Studio");
  settingsInterfaceMode.SelectionChanged+=(_,_)=>{
   if(syncingSettings)return;
   if(settingsInterfaceMode.SelectedValue is string mode)ApplyInterfaceMode(mode);
  };
  ifaceInner.Children.Add(settingsInterfaceMode);
  var ifaceBtns=new WrapPanel();
  var openTutBtn=Command(ifaceBtns,"🎓 Визуальный туториал (3D)",InvokeOpenTutorial);
  AutomationProperties.SetName(openTutBtn,"Открыть визуальный туториал из настроек");
  var importKandoBtn=Command(ifaceBtns,"⬇ Импорт меню из Kando…",()=>{
   string path=KandoImporter.HasDefaultKandoMenus()?KandoImporter.DefaultKandoMenusPath:null;
   if(path==null) {
    var dlg=new Microsoft.Win32.OpenFileDialog{Title="Выберите Kando menus.json",Filter="Kando menus.json|*.json"};
    if(dlg.ShowDialog(this)!=true)return;
    path=dlg.FileName;
   }
   if(document==null) {
    var importedDoc=KandoImporter.CreateProjectFromKando(path,WorkspaceDocument.DefaultProjectsRoot);
    Load(importedDoc);
    status.Text="Создан новый проект из Kando menus.json.";
   } else {
    var res=KandoImporter.ImportIntoSettings(document.Settings,path);
    Load(document,false);MarkDirty();
    status.Text=$"Импортировано из Kando: меню — {res.MenusImported}, элементов — {res.ItemsImported}.";
   }
  });
  AutomationProperties.SetName(importKandoBtn,"Импортировать меню из Kando");
  ifaceInner.Children.Add(ifaceBtns);
  var ifaceCard=Card(ifaceInner,"OrbitControl");
  ifaceCard.CornerRadius=new CornerRadius(12);ifaceCard.Padding=new Thickness(14,12,14,12);ifaceCard.Margin=new Thickness(0,10,0,4);
  appearance.Children.Add(ifaceCard);

  appearance.Children.Add(BuildSettingsUpdateSection());

  // Tab 2: Runtime
  var runtimeFields=new StackPanel{Margin=new Thickness(2,4,2,2)};
  var runtimeTab=new TabItem{Header="Runtime",Content=runtimeFields};
  settingsTabs.Items.Add(runtimeTab);

  runtimeFields.Children.Add(Heading("Runtime"));
  runtimeFields.Children.Add(BuildLaunchShortcutSection());
  var menuRow=new DockPanel();
  settingsMenuSwatch=ColorSwatch("Выбрать акцент меню Runtime",EditRuntimeAccent);
  DockPanel.SetDock(settingsMenuSwatch,Dock.Right);menuRow.Children.Add(settingsMenuSwatch);
  settingsMenu=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)};menuRow.Children.Add(settingsMenu);
  runtimeFields.Children.Add(menuRow);
  settingsGlow=new CheckBox{Content="Свечение линии"};settingsLine=new CheckBox{Content="Линия выбора"};
  runtimeFields.Children.Add(settingsGlow);runtimeFields.Children.Add(settingsLine);
  var menuCommands=new WrapPanel();runtimeFields.Children.Add(menuCommands);
  Command(menuCommands,"Предпросмотр меню",PreviewMenu);
  Command(menuCommands,"Оформление меню…",EditAppearance);
  Command(menuCommands,"Переопределения меню…",EditMenuAppearance);
  Command(menuCommands,"Размеры и угол…",EditGeometry);
  runtimeFields.Children.Add(modern);runtimeFields.Children.Add(highlight);
  settingsReturnPointer=new CheckBox{Content="Возвращать курсор в исходную точку после выбора",MinHeight=38};
  settingsRmbBack=new CheckBox{Content="ПКМ возвращает на уровень назад в подменю (или закрывает меню)",MinHeight=38};
  StudioTheme.UseSwitch(settingsReturnPointer,settingsRmbBack);
  AutomationProperties.SetName(settingsReturnPointer,"Возвращать курсор после выбора");
  AutomationProperties.SetName(settingsRmbBack,"ПКМ возвращает на уровень назад");
  void SetGlobalBehaviorFlag(string key,bool val) {
   if(syncingSettings||document==null)return;
   var ma=document.Settings["global"]?["modernAppearance"] as JsonObject??new JsonObject();
   document.Settings["global"]["modernAppearance"]=ma;
   ma[key]=val;MarkDirty();
  }
  settingsReturnPointer.Checked+=(_,_)=>SetGlobalBehaviorFlag("returnPointer",true);
  settingsReturnPointer.Unchecked+=(_,_)=>SetGlobalBehaviorFlag("returnPointer",false);
  settingsRmbBack.Checked+=(_,_)=>SetGlobalBehaviorFlag("rmbBack",true);
  settingsRmbBack.Unchecked+=(_,_)=>SetGlobalBehaviorFlag("rmbBack",false);
  runtimeFields.Children.Add(settingsReturnPointer);
  runtimeFields.Children.Add(settingsRmbBack);
  settingsStartup=new CheckBox{Content="Запускать вместе с Windows"};runtimeFields.Children.Add(settingsStartup);
  settingsStartupDetails=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,10)};
  settingsStartupDetails.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");runtimeFields.Children.Add(settingsStartupDetails);
  runtimeFields.Children.Add(execute);
  settingsRuntimeCommand=Command(runtimeFields,"Запустить Runtime",ToggleRuntimeFromStudio);
  runtimeFields.Children.Add(new TextBlock{Text="Runtime работает самостоятельно после закрытия Studio. Изменения меню применяются после сохранения проекта и перезапуска Runtime.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)});
  Command(runtimeFields,"Плагины…",EditPlugins);

  // Tab 3: Оптимизация (3 distinct sections: Studio, Runtime, Module)
  var optRoot=new StackPanel{Margin=new Thickness(0,4,0,0)};
  var optTab=new TabItem{Header="Оптимизация",Content=optRoot};
  settingsTabs.Items.Add(optTab);

  var optGrid=new Grid{Margin=new Thickness(0,0,0,12)};
  optGrid.ColumnDefinitions.Add(new());optGrid.ColumnDefinitions.Add(new());
  optGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});optGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});
  optRoot.Children.Add(optGrid);

  var (studioOptCard,studioOptBody,_)=BuildOptimizationCard(
   "Оптимизация Studio","Редактор и фоновое окно",Color.FromRgb(200,182,255),
   "M3 8 L12 3 L21 8 L12 13 Z M3 12 L12 17 L21 12 M3 16 L12 21 L21 16","Интерфейс");
  var (runtimeOptCard,runtimeOptBody,runtimeBadge)=BuildOptimizationCard(
   "Оптимизация Runtime","Фоновый процесс радиальных меню",Color.FromRgb(116,222,191),
   "M3 12 H7 L10 5 L14 19 L17 12 H21","Остановлен");
  settingsOptRuntimeBadgeText=runtimeBadge;
  optGrid.Children.Add(studioOptCard);
  optGrid.Children.Add(runtimeOptCard);

  settingsRuntimeAnimation=new CheckBox{Content="Переходы и анимация орбит на главной",MinHeight=44};
  settingsOptTrayIdle=new CheckBox{Content="Экономия ресурсов в фоне",MinHeight=44};
  settingsOptCacheTrim=new CheckBox{Content="Автоочистка кэша иконок",MinHeight=44};
  AddOptRow(studioOptBody,settingsRuntimeAnimation,"Плавная подсветка интерфейса и движение сфер на главной.");
  AddOptRow(studioOptBody,settingsOptTrayIdle,"Приостанавливать перерисовку, когда окно свёрнуто в трей.");
  AddOptRow(studioOptBody,settingsOptCacheTrim,"Освобождать неиспользуемую память миниатюр при долгой работе.");

  settingsOptLightOverlay=new CheckBox{Content="Облегчённый оверлей Runtime",MinHeight=44};
  settingsOptLowPoll=new CheckBox{Content="Щадящая проверка активного окна",MinHeight=44};
  AddOptRow(runtimeOptBody,settingsOptLightOverlay,"Отключить мягкие тени и размытие меню для игр и слабых ПК.");
  AddOptRow(runtimeOptBody,settingsOptLowPoll,"Снизить частоту опроса профилей при простое для экономии CPU.");
  var diagRow=new DockPanel{Margin=new Thickness(0,10,0,0)};
  var openDiagBtn=Command(diagRow,"Диагностика",()=>Navigate(StudioPage.Diagnostics));openDiagBtn.Content=InlineIconButtonContent("M3 12 H7 L10 5 L14 19 L17 12 H21","Диагностика");AutomationProperties.SetName(openDiagBtn,"Диагностика");
  DockPanel.SetDock(openDiagBtn,Dock.Right);
  var diagText=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};
  diagText.Children.Add(new TextBlock{Text="Нагрузка CPU и памяти",FontWeight=FontWeights.SemiBold});
  var diagSub=new TextBlock{Text="Мониторинг процессов Studio и Runtime в реальном времени.",FontSize=12.5,TextWrapping=TextWrapping.Wrap};
  diagSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  diagText.Children.Add(diagSub);
  diagRow.Children.Add(diagText);
  runtimeOptBody.Children.Add(diagRow);

  // Module Optimization Card (Translator - synced two-way without altering Translator module UI)
  var openModBtn=new Button{Content="Открыть модуль",Padding=new Thickness(10,5,10,5),FontSize=12.5,Margin=new Thickness(8,0,0,0)};
  AutomationProperties.SetName(openModBtn,"Открыть модуль переводчика");
  openModBtn.Click+=(_,_)=>Guard(()=>Navigate(StudioPage.Modules));
  var (moduleOptCard,moduleOptBody,trBadge)=BuildOptimizationCard(
   "Оптимизация модуля · Переводчик","Баланс скорости ответа и расхода оперативной памяти",Color.FromRgb(233,162,255),
   "M4 6 H14 M9 4 V6 M6 6 C6 10 8.5 13 12 14.5 M12 6 C11 9.5 8.5 12 5 14 M13 20 L17 10 L21 20 M14.2 17 H19.8",
   "Выключен",openModBtn);
  settingsOptTrBadgeText=trBadge;
  optRoot.Children.Add(moduleOptCard);

  var optModGrid=new Grid();
  optModGrid.ColumnDefinitions.Add(new());optModGrid.ColumnDefinitions.Add(new());
  optModGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});optModGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});
  moduleOptBody.Children.Add(optModGrid);

  var modLeft=new StackPanel();
  var modRight=new StackPanel();
  optModGrid.Children.Add(modLeft);optModGrid.Children.Add(modRight);

  Label(modLeft,"Скорость фонового браузера");
  settingsOptTrSpeed=new ComboBox{
   ItemsSource=new AppearanceChoice[]{
    new(FirefoxDesktopTranslator.SpeedFast,"Быстрый (запуск с Runtime)"),
    new(FirefoxDesktopTranslator.SpeedNormal,"Обычный (закрывать при простое)"),
    new(FirefoxDesktopTranslator.SpeedRelease,"Освобождение (не рекомендуется)")
   },
   DisplayMemberPath="Name",SelectedValuePath="Code"
  };
  AutomationProperties.SetName(settingsOptTrSpeed,"Скорость фонового браузера");
  modLeft.Children.Add(settingsOptTrSpeed);

  settingsOptTrIdlePanel=new StackPanel{Margin=new Thickness(0,8,0,0)};
  var idleHead=new DockPanel();
  settingsOptTrIdleReadout=new TextBlock{FontWeight=FontWeights.SemiBold};
  settingsOptTrIdleReadout.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(settingsOptTrIdleReadout,Dock.Right);idleHead.Children.Add(settingsOptTrIdleReadout);
  idleHead.Children.Add(new TextBlock{Text="Закрывать браузер через"});
  settingsOptTrIdlePanel.Children.Add(idleHead);
  settingsOptTrIdle=new Slider{Minimum=.5,Maximum=10,TickFrequency=.5,IsSnapToTickEnabled=true,Margin=new Thickness(0,4,0,0)};
  AutomationProperties.SetName(settingsOptTrIdle,"Оптимизация: время простоя браузера");
  settingsOptTrIdlePanel.Children.Add(settingsOptTrIdle);
  modLeft.Children.Add(settingsOptTrIdlePanel);

  settingsOptTrSpeedHint=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12.5,Margin=new Thickness(0,6,0,6)};
  settingsOptTrSpeedHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  modLeft.Children.Add(settingsOptTrSpeedHint);
  var syncHint=new TextBlock{
   Text="Изменения здесь синхронизированы с настройками внутри модуля «Переводчик».",
   TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,2,0,0)
  };
  syncHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var note=Card(syncHint,"OrbitControl");note.Padding=new Thickness(14,10,14,10);note.Margin=new Thickness(0,10,0,0);modLeft.Children.Add(note);

  settingsOptTrAuto=new CheckBox{Content="Показывать после паузы ввода",MinHeight=44};
  string initScreenKey=string.IsNullOrWhiteSpace(StudioPreferences.Current.Translator.ScreenKey)?"Ctrl + Shift + Y":StudioPreferences.Current.Translator.ScreenKey;
  settingsOptTrFreeze=new CheckBox{Content=$"Замораживать кадр игры ({initScreenKey})",MinHeight=44};
  AddOptRow(modRight,settingsOptTrAuto,"Автоматический перевод выделения в разрешённых приложениях.");
  AddOptRow(modRight,settingsOptTrFreeze,"Фиксирует кадр экрана при захвате вместо постоянного слежения.");

  AddStorageCard(optRoot);

  // Tab 4: Рабочее пространство
  var workspaceFields=new StackPanel{Margin=new Thickness(2,4,2,2)};
  var workspaceTab=new TabItem{Header="Рабочее пространство",Content=workspaceFields};
  settingsTabs.Items.Add(workspaceTab);
  workspaceFields.Children.Add(Heading("Рабочее пространство"));
  workspaceFields.Children.Add(new TextBlock{Text="Размеры панелей, видимость и масштаб сохраняются для Studio при закрытии окна.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});
  Command(workspaceFields,"Открыть панели и масштаб",()=>Navigate(StudioPage.Menus));

  void AdaptOpt(double w) {
   bool narrow=w>0&&w<720;
   Grid.SetColumn(runtimeOptCard,narrow?0:1);Grid.SetRow(runtimeOptCard,narrow?1:0);
   Grid.SetColumnSpan(studioOptCard,narrow?2:1);Grid.SetColumnSpan(runtimeOptCard,narrow?2:1);
   studioOptCard.Margin=new Thickness(0,0,narrow?0:12,narrow?12:0);
   runtimeOptCard.Margin=new Thickness(0);
   Grid.SetColumn(modRight,narrow?0:1);Grid.SetRow(modRight,narrow?1:0);
   Grid.SetColumnSpan(modLeft,narrow?2:1);Grid.SetColumnSpan(modRight,narrow?2:1);
   modLeft.Margin=new Thickness(0,0,narrow?0:18,narrow?10:0);
  }
  optRoot.SizeChanged+=(_,e)=>AdaptOpt(e.NewSize.Width);
  AdaptOpt(0);

  StudioTheme.UseSwitch(settingsLine,settingsGlow,settingsStartup,settingsRuntimeStatus,settingsRuntimeAnimation,
   settingsOptTrayIdle,settingsOptCacheTrim,settingsOptLightOverlay,settingsOptLowPoll,settingsOptTrAuto,settingsOptTrFreeze);
  foreach(var control in new[]{settingsLine,settingsGlow,settingsStartup,settingsRuntimeStatus,modern,highlight})control.MinHeight=44;

  // Wire handlers
  settingsTheme.SelectionChanged+=(_,_)=>{
   if(settingsTheme.SelectedValue is string theme)SettingsChange(()=>StudioTheme.SetTheme(theme));
  };
  settingsRuntimeStatus.Checked+=(_,_)=>SetRuntimeStatusPreference();settingsRuntimeStatus.Unchecked+=(_,_)=>SetRuntimeStatusPreference();
  settingsRuntimeAnimation.Checked+=(_,_)=>SetRuntimeAnimationPreference();
  settingsRuntimeAnimation.Unchecked+=(_,_)=>SetRuntimeAnimationPreference();
  settingsOptTrayIdle.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(reduceBackgroundUsage:true);status.Text="Экономия ресурсов в фоне включена.";});
  settingsOptTrayIdle.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(reduceBackgroundUsage:false);status.Text="Экономия ресурсов в фоне отключена.";});
  settingsOptCacheTrim.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(autoTrimIconCache:true);status.Text="Автоочистка кэша иконок включена.";});
  settingsOptCacheTrim.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(autoTrimIconCache:false);status.Text="Автоочистка кэша иконок отключена.";});
  settingsOptLightOverlay.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(lightweightRuntimeOverlay:true);status.Text="Облегчённый оверлей Runtime включён.";});
  settingsOptLightOverlay.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(lightweightRuntimeOverlay:false);status.Text="Стандартный рендер оверлея Runtime.";});
  settingsOptLowPoll.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(lowPowerWindowPolling:true);status.Text="Щадящий опрос окон Runtime включён.";});
  settingsOptLowPoll.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.Update(lowPowerWindowPolling:false);status.Text="Стандартный опрос окон Runtime.";});

  settingsOptTrSpeed.SelectionChanged+=(_,_)=>{
   if(!syncingSettings&&settingsOptTrSpeed.SelectedValue is string mode)
    SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(speedMode:mode);status.Text="Режим скорости переводчика обновлён.";});
  };
  settingsOptTrIdle.ValueChanged+=(_,_)=>{
   if(!syncingSettings)
    SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(idleMinutes:Math.Round(settingsOptTrIdle.Value,1));status.Text="Время простоя браузера переводчика обновлено.";});
  };
  settingsOptTrAuto.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(automatic:true);status.Text="Автоперевод после паузы ввода включён.";});
  settingsOptTrAuto.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(automatic:false);status.Text="Автоперевод после паузы ввода выключен.";});
  settingsOptTrFreeze.Checked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(screenFreezeFrame:true);status.Text="Заморозка кадра при переводе экрана включена.";});
  settingsOptTrFreeze.Unchecked+=(_,_)=>SettingsChange(()=>{StudioPreferences.Current.UpdateTranslatorOptimization(screenFreezeFrame:false);status.Text="Заморозка кадра при переводе экрана выключена.";});

  settingsLine.Checked+=(_,_)=>SetSettingsLine("lineEnabled",settingsLine.IsChecked==true);settingsLine.Unchecked+=(_,_)=>SetSettingsLine("lineEnabled",false);
  settingsGlow.Checked+=(_,_)=>SetSettingsLine("lineGlow",settingsGlow.IsChecked==true);settingsGlow.Unchecked+=(_,_)=>SetSettingsLine("lineGlow",false);
  settingsStartup.Checked+=(_,_)=>SetStartupPreference(true);settingsStartup.Unchecked+=(_,_)=>SetStartupPreference(false);

  settingsPage=InspectorScroll(content);RefreshStudioSettings();return settingsPage;
 }

 static (Border Card,StackPanel Body,TextBlock BadgeText) BuildOptimizationCard(
  string title,string subtitle,Color accent,string iconData,string badgeText,Button extraButton=null) {
  var outer=new StackPanel();
  var topBarBrush=new SolidColorBrush(Color.FromArgb(0xB8,accent.R,accent.G,accent.B));topBarBrush.Freeze();
  outer.Children.Add(new Border{Height=2,Margin=new Thickness(16,0,16,0),CornerRadius=new CornerRadius(2),Background=topBarBrush});

  var body=new StackPanel{Margin=new Thickness(22,18,22,20)};
  outer.Children.Add(body);

  var head=new DockPanel{Margin=new Thickness(0,0,0,10)};
  var rightGroup=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var pill=new Border{CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1),Padding=new Thickness(8,3,8,3),VerticalAlignment=VerticalAlignment.Center};
  pill.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
  pill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var pillText=new TextBlock{Text=badgeText,FontSize=12};
  pillText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  pill.Child=pillText;
  rightGroup.Children.Add(pill);
  if(extraButton!=null)rightGroup.Children.Add(extraButton);
  DockPanel.SetDock(rightGroup,Dock.Right);head.Children.Add(rightGroup);

  var titleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var badge=HomeTileBadge(iconData,accent);badge.Width=badge.Height=38;badge.Margin=new Thickness(0,0,10,0);
  titleRow.Children.Add(badge);
  var titleCopy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  titleCopy.Children.Add(new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.Bold});
  var subText=new TextBlock{Text=subtitle,FontSize=12,TextWrapping=TextWrapping.Wrap};
  subText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  titleCopy.Children.Add(subText);
  titleRow.Children.Add(titleCopy);
  head.Children.Add(titleRow);
  body.Children.Add(head);

  var sep=new Border{Height=1,Margin=new Thickness(0,0,0,8)};
  sep.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  body.Children.Add(sep);
  var frame=Card(outer,"OrbitSurface");frame.CornerRadius=new CornerRadius(16);
  void ApplyColors(){var palette=StudioTheme.Palette;string hue=accent.ToString()[3..];hue="#"+hue;
   frame.Background=new LinearGradientBrush(StudioColor.FromHex(palette.Surface),StudioColor.FromHex(StudioColor.Mix(palette.Surface,hue,.115)),0);
   frame.BorderBrush=StudioTheme.Brush(StudioColor.Mix(palette.Border,hue,.29));
  }
  ApplyColors();frame.Loaded+=(_,_)=>StudioTheme.Changed+=ApplyColors;frame.Unloaded+=(_,_)=>StudioTheme.Changed-=ApplyColors;
  return (frame,body,pillText);
 }

 static void AddOptRow(Panel parent,CheckBox toggle,string hint) {
  string label=toggle.Content?.ToString()??"";
  AutomationProperties.SetName(toggle,label);
  toggle.MinHeight=62;
  toggle.Margin=new Thickness(-6,3,-6,3);
  toggle.Padding=new Thickness(12,10,12,10);
  var content=new StackPanel{Margin=new Thickness(0,0,10,0)};
  content.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold});
  var caption=new TextBlock{Text=hint,FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
  caption.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  content.Children.Add(caption);
  toggle.Content=content;
  if(parent.Children.Count>2){var line=new Border{Height=1,Opacity=.35,Margin=new Thickness(6,0,6,0)};line.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");parent.Children.Add(line);}
  parent.Children.Add(toggle);
 }

 void OpenSettingsTab(int index) {
  Navigate(StudioPage.Settings);
  if(settingsTabs!=null&&index>=0&&index<settingsTabs.Items.Count)settingsTabs.SelectedIndex=index;
 }

 void SettingsChange(Action change) {
  if(syncingSettings)return;
  try {change();}catch(Exception error){status.Text="Не удалось изменить настройку: "+error.Message;}
  RefreshStudioSettings();
 }
 void SetRuntimeStatusPreference()=>SettingsChange(()=>{
  StudioPreferences.Current.Update(showRuntimeStatus:settingsRuntimeStatus.IsChecked==true);
  StudioTheme.Refresh();
 });
 void SetRuntimeAnimationPreference()=>SettingsChange(()=>{
  StudioPreferences.Current.Update(animateRuntime:settingsRuntimeAnimation.IsChecked==true);
  StudioTheme.Refresh();
 });
 void SetStartupPreference(bool enabled) {
  if(syncingSettings)return;
  startupError=null;
  SettingsChange(()=>{
   try {WriteStartupPreference(enabled);}
   catch(Exception error){startupError=error.Message;throw;}
  });
 }
 void WriteStartupPreference(bool enabled) {
  if(enabled) {
   if(document==null)throw new InvalidOperationException("Откройте и сохраните проект для автозапуска.");
   string command=StudioStartup.Command(Environment.ProcessPath,document.FilePath);
   Save();StudioStartup.Set(command);
   status.Text="Автозапуск Runtime включён для текущего проекта. Studio при входе в Windows не открывается.";
  } else {StudioStartup.Set(null);status.Text="Автозапуск Orbinexis выключен.";}
 }
 void ShowAccentError(string message) {
  StudioTheme.SetHasFieldError(settingsAccent,message!=null);
  AutomationProperties.SetHelpText(settingsAccent,message??"");
  settingsAccentError.Text=message??"";
  settingsAccentError.Visibility=message==null?Visibility.Collapsed:Visibility.Visible;
 }
 void ApplySettingsAccent() {
  string color=settingsAccent.Text.Trim().ToUpperInvariant();
  if(!StudioColor.IsHex(color)) {
   const string message="Укажите акцент как #RRGGBB.";
   ShowAccentError(message);
   throw new InvalidOperationException(message);
  }
  StoreStudioAccent(color);
  ShowAccentError(null);
 }
 void StoreStudioAccent(string color) {
  StudioPreferences.Current.Update(accent:color);
  StudioTheme.Refresh();status.Text="Акцент Studio сохранён.";
 }
 void SetSettingsLine(string name,bool value) {
  if(syncingSettings)return;
  EndTextEdit();SetPreviewStyle(name,JsonValue.Create(value));RefreshStudioSettings();
 }
 void RefreshStudioSettings() {
  preview.Background=StudioTheme.DotGrid();
  RefreshHomeOrbit();
  RefreshRailRuntimeStatus();
  RefreshStudioBackground();
  if(settingsTheme==null)return;
  RefreshSettingsRuntimeCommand();
  syncingSettings=true;
  try {
   var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
   settingsTheme.SelectedValue=prefs.Theme;
   if(settingsInterfaceMode!=null)settingsInterfaceMode.SelectedValue=prefs.InterfaceMode;
   if(settingsReturnPointer!=null&&settingsRmbBack!=null) {
    bool hasDoc=document!=null;
    settingsReturnPointer.IsEnabled=settingsRmbBack.IsEnabled=hasDoc;
    settingsReturnPointer.IsChecked=hasDoc&&document.Settings["global"]?["modernAppearance"]?["returnPointer"]?.GetValue<bool>()==true;
    settingsRmbBack.IsChecked=!hasDoc||document.Settings["global"]?["modernAppearance"]?["rmbBack"]?.GetValue<bool>()!=false;
   }
   settingsAccent.Text=StudioTheme.Palette.Accent;
   settingsStudioSwatch.Background=StudioTheme.Brush(StudioTheme.Palette.Accent);
   settingsRuntimeStatus.IsChecked=prefs.ShowRuntimeStatus;
   settingsRuntimeAnimation.IsChecked=prefs.AnimateRuntime;
   settingsOptTrayIdle.IsChecked=prefs.ReduceBackgroundUsage;
   settingsOptCacheTrim.IsChecked=prefs.AutoTrimIconCache;
   settingsOptLightOverlay.IsChecked=prefs.LightweightRuntimeOverlay;
   settingsOptLowPoll.IsChecked=prefs.LowPowerWindowPolling;
   if(settingsBgThumb!=null) {
    var bgBmp=ImageCropWindow.LoadImageNoLock(prefs.BackgroundImage);
    bool hasBg=bgBmp!=null;
    if(hasBg) {
     var brush=new ImageBrush(bgBmp){Stretch=Stretch.UniformToFill};
     brush.Freeze();
     settingsBgThumb.Background=brush;
     settingsBgThumb.Child=null;
    } else {
     settingsBgThumb.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
     var emptyThumb=new TextBlock{Text="Без фото",FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
     emptyThumb.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
     settingsBgThumb.Child=emptyThumb;
    }
    settingsBgStatus.Text=hasBg
     ?"Своё изображение настроено.\nНажмите «Выбрать и обрезать…», чтобы заменить фон."
     :"Используется стандартный фон Studio.\nМожно загрузить свою картинку и обрезать её прямо в приложении.";
    settingsBgClearBtn.IsEnabled=hasBg;
    settingsBgOpacity.IsEnabled=hasBg;
    int pct=(int)Math.Round(prefs.BackgroundOpacity*100);
    settingsBgOpacity.Value=Math.Clamp(pct,10,85);
    settingsBgOpacityReadout.Text=$"{pct}%";
   }

   var tr=prefs.Translator;
   string speedMode=tr.BackgroundSpeedMode is FirefoxDesktopTranslator.SpeedFast or FirefoxDesktopTranslator.SpeedRelease?tr.BackgroundSpeedMode:FirefoxDesktopTranslator.SpeedNormal;
   double idleMinutes=tr.BackgroundIdleMinutes<=0?FirefoxDesktopTranslator.DefaultIdleMinutes:Math.Clamp(tr.BackgroundIdleMinutes,0.5,10.0);
   settingsOptTrSpeed.SelectedValue=speedMode;
   settingsOptTrIdle.Value=idleMinutes;
   settingsOptTrIdleReadout.Text=$"{idleMinutes:0.#} мин";
   settingsOptTrIdlePanel.Visibility=speedMode==FirefoxDesktopTranslator.SpeedNormal?Visibility.Visible:Visibility.Collapsed;
   settingsOptTrSpeedHint.Text=speedMode switch {
    FirefoxDesktopTranslator.SpeedFast=>"Браузер остаётся открытым на отдельном рабочем столе, пока работает Runtime — быстрый ответ, но выше расход памяти.",
    FirefoxDesktopTranslator.SpeedRelease=>"Не рекомендуется: браузер закрывается сразу после каждого перевода — минимум ОЗУ, но каждый запуск будет заметно медленнее.",
    _=>$"Браузер открывается на отдельном рабочем столе при переводе и закрывается через {idleMinutes:0.#} мин бездействия."
   };
   settingsOptTrAuto.IsChecked=tr.Automatic;
   settingsOptTrFreeze.IsChecked=tr.ScreenFreezeFrame;
   string curScreenKey=string.IsNullOrWhiteSpace(tr.ScreenKey)?"Ctrl + Shift + Y":tr.ScreenKey;
   settingsOptTrFreeze.Content=$"Замораживать кадр игры ({curScreenKey})";
   settingsOptTrBadgeText.Text=tr.Enabled?"Включён":"Выключен";
   settingsOptTrBadgeText.SetResourceReference(TextBlock.ForegroundProperty,tr.Enabled?"OrbitHomeStatusOk":"OrbitMuted");

   bool available=document!=null&&menus.Current!=null;
   settingsLine.IsEnabled=settingsGlow.IsEnabled=modern.IsEnabled=highlight.IsEnabled=available;
   settingsMenuSwatch.Visibility=available?Visibility.Visible:Visibility.Collapsed;
   settingsMenu.Text="Откройте проект и выберите меню для настройки оформления.";
   if(available) {
    var colors=MenuAppearance.Resolve(document.Settings,menus.Current.Menu);
    settingsMenu.Text=$"Акцент меню «{menus.Current.Name}»\n{colors.Accent}";
    settingsMenuSwatch.Background=StudioTheme.Brush(colors.Accent);
    settingsLine.IsChecked=colors.LineEnabled;settingsGlow.IsChecked=colors.LineGlow;
   }
  } finally {syncingSettings=false;}
  RefreshStartupSettings();
 }
 void RefreshStartupSettings() {
  syncingSettings=true;
  try {
   string command=StudioStartup.Read();
   bool enabled=!string.IsNullOrEmpty(command);
   settingsStartup.IsChecked=enabled;
   settingsStartup.IsEnabled=enabled||document!=null;
   settingsStartupDetails.ToolTip=command;
   string details=!enabled?"При входе в Windows запускается Runtime сохранённого проекта.":
    document!=null&&command.EndsWith(" --project \""+document.FilePath+"\"",StringComparison.OrdinalIgnoreCase)?"Автозагрузка включена для открытого проекта.":"Автозагрузка включена для другого проекта.";
   UpdateStartupDetails(startupError,details);
  } catch(Exception error){settingsStartup.IsEnabled=false;UpdateStartupDetails(error.Message,"Автозапуск недоступен.");}
  finally {syncingSettings=false;}
 }
 void EditRuntimeAccent() {
  if(document==null||menus.Current is not MenuChoice selected)return;
  var current=MenuAppearance.Resolve(document.Settings,selected.Menu);
  var inherited=MenuAppearance.Resolve(document.Settings,selected.Menu,useMenuAccent:false);
  EditAccent("Акцент меню Runtime",current.Accent,inherited.Accent,color=>{
   var style=selected.Menu["studioStyle"] as JsonObject;
   if(color==null&&style?.ContainsKey("accent")!=true)return;
   EndTextEdit();
   if(color!=null) {
    if(style==null){style=new JsonObject();selected.Menu["studioStyle"]=style;}
    style["accent"]=color;
   } else {
    style.Remove("accent");
    if(style.Count==0)selected.Menu.Remove("studioStyle");
   }
   MarkDirty();DrawPreview();RefreshStudioSettings();
   status.Text="Акцент меню изменён. Сохраните проект и перезапустите Runtime.";
  });
 }
 Button ColorSwatch(string name,Action edit) {
  var swatch=new Button{Width=34,Height=34,Padding=new Thickness(0),Margin=new Thickness(8,0,0,0),
   VerticalAlignment=VerticalAlignment.Center,ToolTip=name};
  AutomationProperties.SetName(swatch,name);
  swatch.Click+=(_,_)=>Guard(edit);
  swatch.SetResourceReference(Border.BorderBrushProperty,"OrbitControlStroke");
  return swatch;
 }
 void RefreshSettingsRuntimeCommand()=>RenderSettingsRuntimeCommand(ReadRuntimeState());
 void RenderSettingsRuntimeCommand(RuntimeState state) {
  if(settingsRuntimeCommand==null)return;
  settingsRuntimeCommand.Content=state.Running?"Остановить Runtime":"Запустить Runtime";
  settingsRuntimeCommand.ToolTip=state.Description;
  settingsRuntimeCommand.IsEnabled=state.Running||document!=null;
  if(settingsOptRuntimeBadgeText!=null) {
   settingsOptRuntimeBadgeText.Text=state.Description;
   settingsOptRuntimeBadgeText.SetResourceReference(TextBlock.ForegroundProperty,state.ColorKey);
  }
 }
 void UpdateStartupDetails(string error,string details) {
  StudioTheme.SetHasFieldError(settingsStartup,error!=null);
  settingsStartupDetails.SetResourceReference(TextBlock.ForegroundProperty,error==null?"OrbitMuted":"OrbitError");
  settingsStartupDetails.Text=error==null?details:details+"\n"+error;
  AutomationProperties.SetHelpText(settingsStartup,settingsStartupDetails.Text);
 }
}
