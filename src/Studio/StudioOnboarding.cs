using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Studio;

public sealed partial class StudioWindow {
 Border shellUpdateBanner;
 TextBlock shellUpdateText;
 Button shellUpdateAutoBtn,shellUpdateGithubBtn;
 UpdateCheckResult latestDetectedUpdate;
 CancellationTokenSource updateWorkCts;

 Border BuildUpdateBanner() {
  var row=new DockPanel{Margin=new Thickness(22,7,22,7)};
  var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(actions,Dock.Right);
  row.Children.Add(actions);

  shellUpdateAutoBtn=new Button{
   Content="Обновить автоматически",Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,8,0),
   Visibility=Visibility.Collapsed
  };
  shellUpdateAutoBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(shellUpdateAutoBtn,"Обновить программу автоматически");
  shellUpdateAutoBtn.Click+=(_,_)=>Guard(()=>RunAutomaticUpdateAsync(latestDetectedUpdate,shellUpdateText,shellUpdateAutoBtn));
  actions.Children.Add(shellUpdateAutoBtn);

  shellUpdateGithubBtn=new Button{
   Content="Перейти на GitHub",Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,6,0)
  };
  AutomationProperties.SetName(shellUpdateGithubBtn,"Перейти к версиям на GitHub");
  shellUpdateGithubBtn.Click+=(_,_)=>Guard(()=>StudioDistribution.OpenReleasesInBrowser(latestDetectedUpdate?.ReleasesPageUrl));
  actions.Children.Add(shellUpdateGithubBtn);

  var dismissBtn=new Button{Content="×",MinWidth=28,MinHeight=28,Padding=new Thickness(6,2,6,2),ToolTip="Скрыть уведомление для этой версии"};
  dismissBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(dismissBtn,"Скрыть подсказку обновления");
  dismissBtn.Click+=(_,_)=>{
   shellUpdateBanner.Visibility=Visibility.Collapsed;
   if(latestDetectedUpdate?.LatestVersion is {Length:>0} ver)
    StudioPreferences.Current.UpdateUpdater(dismissedVersion:ver);
  };
  actions.Children.Add(dismissBtn);

  var left=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var dot=new Ellipse{Width=8,Height=8,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
  dot.SetResourceReference(Shape.FillProperty,"OrbitFocus");
  left.Children.Add(dot);

  shellUpdateText=new TextBlock{
   VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,FontSize=13,FontWeight=FontWeights.Medium,
   Cursor=System.Windows.Input.Cursors.Hand
  };
  shellUpdateText.MouseLeftButtonUp+=(_,_)=>Guard(()=>StudioDistribution.OpenReleasesInBrowser(latestDetectedUpdate?.ReleasesPageUrl));
  left.Children.Add(shellUpdateText);
  row.Children.Add(left);

  shellUpdateBanner=new Border{
   Name="StudioUpdateBanner",Child=row,BorderThickness=new Thickness(0,0,0,1),Visibility=Visibility.Collapsed
  };
  shellUpdateBanner.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  shellUpdateBanner.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(shellUpdateBanner,Dock.Top);
  return shellUpdateBanner;
 }

 internal void PresentUpdateBanner(UpdateCheckResult result) {
  if(result==null||!result.HasUpdate||shellUpdateBanner==null)return;
  latestDetectedUpdate=result;
  var dist=StudioDistribution.Current;
  if(dist.IsInstalled&&!string.IsNullOrWhiteSpace(result.InstallerDownloadUrl)) {
   shellUpdateText.Text=$"Доступна новая версия Orbinexis Studio v{result.LatestVersion} (текущая v{result.CurrentVersion}). Можно обновиться автоматически или открыть страницу релизов на GitHub.";
   shellUpdateAutoBtn.Visibility=Visibility.Visible;
   shellUpdateGithubBtn.Content="Открыть GitHub";
  } else {
   shellUpdateText.Text=$"Доступна новая версия Orbinexis Studio v{result.LatestVersion} (текущая v{result.CurrentVersion}). Нажмите, чтобы перейти на GitHub и скачать обновление.";
   shellUpdateAutoBtn.Visibility=Visibility.Collapsed;
   shellUpdateGithubBtn.Content="Перейти на GitHub";
   shellUpdateGithubBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  }
  shellUpdateBanner.Visibility=Visibility.Visible;
 }

 async void RunAutomaticUpdateAsync(UpdateCheckResult update,TextBlock feedbackText,Button triggerButton) {
  var dist=StudioDistribution.Current;
  if(!dist.IsInstalled) {
   StudioDistribution.OpenReleasesInBrowser(update?.ReleasesPageUrl);
   return;
  }
  if(update==null||!update.HasUpdate)return;
  updateWorkCts?.Cancel();
  var cts=new CancellationTokenSource();
  updateWorkCts=cts;
  if(triggerButton!=null)triggerButton.IsEnabled=false;
  try {
   var progress=new Progress<string>(msg=>{
    if(feedbackText!=null)feedbackText.Text=msg;
    status.Text=msg;
   });
   string installerExe=await dist.DownloadInstallerAsync(update,progress,cts.Token);
   cts.Token.ThrowIfCancellationRequested();
   string projectPath=document?.FilePath;
   string summary=$"Версия {update.CurrentVersion} → {update.LatestVersion} · {new FileInfo(installerExe).Length/1048576d:F1} МиБ\n"+
    $"Проект · {projectPath??"не открыт"}\n\nStudio сохранит изменения перед закрытием. Активное меню будет остановлено после проверки пакета. После обновления его можно запустить на Главной.";
   if(StudioModalHost.Notify(this,summary,"Установить обновление?",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) {
    if(feedbackText!=null)feedbackText.Text="Установка отменена. Studio продолжает работу.";
    return;
   }
   cts.Token.ThrowIfCancellationRequested();
   if(projectPath!=document?.FilePath)throw new IOException("Открытый проект изменился. Повторите обновление.");
   if(feedbackText!=null)feedbackText.Text="Запуск установщика обновления…";
   if(actionRunning)throw new InvalidOperationException("Сначала завершите выполнение действия.");
   ReleaseWorkspace(true);
   if(dirty&&document!=null)Save();
   dist.LaunchDownloadedInstallerAndExit(installerExe,null,projectPath);
   Close();
  } catch(OperationCanceledException e) {
   status.Text=cts.IsCancellationRequested?"Загрузка обновления отменена.":"Обновление отменено. "+e.Message;
   if(feedbackText!=null)feedbackText.Text=status.Text;
  } catch(Exception error) {
   string msg="Не удалось выполнить автоматическое обновление: "+error.Message;
   if(feedbackText!=null)feedbackText.Text=msg;
   status.Text=msg;
  } finally {
   if(triggerButton!=null)triggerButton.IsEnabled=true;
  }
 }

 async Task CheckUpdatesOnSubsequentStartupAsync(int launchNumber) {
  // Per specification: never prompt during the very first launch; only check after first launch / restart.
  if(launchNumber<2)return;
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  var dist=StudioDistribution.Current;
  if(dist.IsInstalled&&!prefs.AutoCheckUpdates)return;
  try {
   using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(8));
   var check=await dist.CheckForUpdatesAsync(cancel:cts.Token);
   if(!check.HasUpdate)return;
   if(string.Equals(check.LatestVersion,prefs.DismissedUpdateVersion,StringComparison.OrdinalIgnoreCase))return;
   PresentUpdateBanner(check);
  } catch {
   // Silent when offline or before public GitHub repository has its first published release.
  }
 }

 UIElement BuildSettingsUpdateSection() {
  var dist=StudioDistribution.Current;
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  var (card,body,badge)=BuildOptimizationCard(
   "Обновление и первоначальная настройка",
   dist.IsInstalled
    ?"Установленная версия (.exe) · поддерживается автоматическое обновление и переход на GitHub"
    :"Портативная версия (ZIP) · подсказка о новых релизах со ссылкой на GitHub",
   Color.FromRgb(120,182,255),
   "M12 3 V15 M7 10 L12 15 L17 10 M4 19 H20",
   $"v{StudioDistribution.CurrentVersion} · "+(dist.IsInstalled?"Установлена":"Portable ZIP"));

  var wizardRow=new DockPanel{Margin=new Thickness(0,2,0,12)};
  var openWizardBtn=Command(wizardRow,"Мастер настройки…",()=>OpenOnboardingWizard());
  AutomationProperties.SetName(openWizardBtn,"Открыть мастер первоначальной настройки");
  DockPanel.SetDock(openWizardBtn,Dock.Right);
  var wizardCopy=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
  wizardCopy.Children.Add(new TextBlock{Text="Первоначальная настройка для нового пользователя",FontWeight=FontWeights.SemiBold});
  var wizardSub=new TextBlock{
   Text="Пошаговый выбор темы, стартовых примеров или чистого профиля, переводчика и автозапуска.",
   FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)
  };
  wizardSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  wizardCopy.Children.Add(wizardSub);
  wizardRow.Children.Add(wizardCopy);
  body.Children.Add(wizardRow);

  var divider=new Border{Height=1,Margin=new Thickness(0,0,0,12)};
  divider.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  body.Children.Add(divider);

  var updateFeedback=new TextBlock{
   TextWrapping=TextWrapping.Wrap,FontSize=12.5,Margin=new Thickness(0,8,0,0),
   Text=dist.IsInstalled
    ?"Автоматическое обновление загружает новый однофайловый установщик и обновляет Studio с сохранением ваших папок Settings и Projects."
    :"В портативной ZIP-версии встроенная установка обновлений отключена. При выходе новой версии Studio покажет подсказку при запуске для перехода на GitHub."
  };
  updateFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");

  if(dist.IsInstalled) {
   var autoToggle=new CheckBox{
    Content="Проверять обновления при запуске Studio",
    IsChecked=prefs.AutoCheckUpdates,MinHeight=40,Margin=new Thickness(0,0,0,10)
   };
   StudioTheme.UseSwitch(autoToggle);
   AutomationProperties.SetName(autoToggle,"Проверять обновления при запуске Studio");
   autoToggle.Checked+=(_,_)=>Guard(()=>StudioPreferences.Current.UpdateUpdater(autoCheck:true));
   autoToggle.Unchecked+=(_,_)=>Guard(()=>StudioPreferences.Current.UpdateUpdater(autoCheck:false));
   body.Children.Add(autoToggle);

   body.Children.Add(new TextBlock{Text="Адрес репозитория GitHub или JSON-манифеста обновлений",FontSize=12.5,Margin=new Thickness(0,0,0,5)});
   var urlRow=new DockPanel{Margin=new Thickness(0,0,0,10)};
   var urlBox=new TextBox{Text=prefs.UpdateSourceUrl??dist.RepoUrl,Padding=new Thickness(10,6,10,6)};
   AutomationProperties.SetName(urlBox,"Адрес источника обновлений");
   var saveUrlBtn=Command(urlRow,"Сохранить адрес",()=>{
    string raw=urlBox.Text.Trim();
    if(raw.Length>0&&!StudioDistribution.IsSafeWebOrLocalUri(raw,allowFile:true))
     throw new InvalidDataException("Укажите корректный HTTP(S)-адрес репозитория GitHub или JSON-манифеста.");
    StudioPreferences.Current.UpdateUpdater(sourceUrl:raw);
    updateFeedback.Text="Источник обновлений сохранён.";
   });
   saveUrlBtn.Margin=new Thickness(8,0,0,0);
   DockPanel.SetDock(saveUrlBtn,Dock.Right);
   urlRow.Children.Add(urlBox);
   body.Children.Add(urlRow);

   var btns=new WrapPanel();
   Button applyAutoBtn=null;
   var checkNowBtn=Command(btns,"Проверить обновления",null);
   AutomationProperties.SetName(checkNowBtn,"Проверить наличие обновлений");
   applyAutoBtn=Command(btns,"Обновить автоматически",()=>RunAutomaticUpdateAsync(latestDetectedUpdate,updateFeedback,applyAutoBtn));
   applyAutoBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   applyAutoBtn.IsEnabled=latestDetectedUpdate?.HasUpdate==true&&!string.IsNullOrWhiteSpace(latestDetectedUpdate.InstallerDownloadUrl);
   AutomationProperties.SetName(applyAutoBtn,"Установить обновление автоматически");

   var openGhBtn=Command(btns,"Открыть GitHub вручную",()=>StudioDistribution.OpenReleasesInBrowser(urlBox.Text.Trim()));
   AutomationProperties.SetName(openGhBtn,"Открыть релизы на GitHub вручную");

   checkNowBtn.Click+=async(_,_)=>{
    checkNowBtn.IsEnabled=false;
    updateFeedback.Text="Проверяем наличие новой версии…";
    try {
     var res=await StudioDistribution.Current.CheckForUpdatesAsync(urlBox.Text.Trim());
     latestDetectedUpdate=res;
     if(res.HasUpdate) {
      badge.Text=$"Доступна v{res.LatestVersion}";
      PresentUpdateBanner(res);
      bool canAuto=!string.IsNullOrWhiteSpace(res.InstallerDownloadUrl);
      applyAutoBtn.IsEnabled=canAuto;
      updateFeedback.Text=canAuto
       ?$"Найдена новая версия v{res.LatestVersion}. Нажмите «Обновить автоматически» или откройте GitHub."
       :$"Найдена новая версия v{res.LatestVersion}, но прямой EXE-установщик не прикреплён. Скачайте релиз вручную на GitHub.";
     } else {
      applyAutoBtn.IsEnabled=false;
      updateFeedback.Text=$"У вас установлена актуальная версия Orbinexis Studio (v{StudioDistribution.CurrentVersion}).";
     }
    } catch(Exception error) {
     updateFeedback.Text="Проверка обновлений: "+error.Message;
    } finally {
     checkNowBtn.IsEnabled=true;
    }
   };
   body.Children.Add(btns);
  } else {
   var btns=new WrapPanel();
   var openGhBtn=Command(btns,"Перейти к версиям на GitHub",()=>StudioDistribution.OpenReleasesInBrowser());
   openGhBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   AutomationProperties.SetName(openGhBtn,"Перейти к версиям на GitHub");
   body.Children.Add(btns);
  }

  body.Children.Add(updateFeedback);
  card.Margin=new Thickness(0,18,0,0);
  return card;
 }

 internal void CreateNewProjectDialog() {
  if(!ConfirmChanges())return;
  var dialog=CatalogWindow("Создать новый проект",560,420);
  StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(20)};
  dialog.Content=root;

  var foot=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
  DockPanel.SetDock(foot,Dock.Bottom);
  root.Children.Add(foot);

  var body=new StackPanel();
  root.Children.Add(InspectorScroll(body));
  body.Children.Add(new TextBlock{Text="Новый проект Studio",FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var sub=new TextBlock{
   Text="Проект будет сохранён в папке Projects рядом с программой.",
   FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)
  };
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  body.Children.Add(sub);

  bool useStarter=false;
  string chosenHotkey="!q";

  var cleanRadio=new RadioButton{
   GroupName="NewProjKind",IsChecked=true,Margin=new Thickness(0,0,0,10),
   Content=BuildOptionLabel("Чистый профиль (без примеров)","Одно базовое радиальное меню из 4 пустых секторов для настройки с нуля.")
  };
  AutomationProperties.SetName(cleanRadio,"Чистый профиль без примеров");
  var starterRadio=new RadioButton{
   GroupName="NewProjKind",IsChecked=false,Margin=new Thickness(0,0,0,14),
   Content=BuildOptionLabel("Стандартный набор примеров","Готовые нейтральные меню «Быстрые действия» и «Навигация и медиа».")
  };
  AutomationProperties.SetName(starterRadio,"Стандартный набор примеров");
  cleanRadio.Checked+=(_,_)=>useStarter=false;
  starterRadio.Checked+=(_,_)=>useStarter=true;
  body.Children.Add(cleanRadio);
  body.Children.Add(starterRadio);

  body.Children.Add(new TextBlock{Text="Горячая клавиша вызова главного меню",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,6)});
  var hkRow=new WrapPanel();
  var presets=new[]{("!q","Alt + Q"),("^space","Ctrl + Space"),("!z","Alt + Z"),("^!F1","Ctrl + Alt + F1")};
  var hkButtons=new List<(string Code,Button Btn)>();
  void SelectHk(string code) {
   chosenHotkey=code;
   foreach(var (c,b) in hkButtons)b.Tag=c==code?"Active":null;
  }
  foreach(var (code,cap) in presets) {
   string c=code;
   var btn=Command(hkRow,cap,()=>SelectHk(c));
   btn.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
   hkButtons.Add((c,btn));
  }
  SelectHk("!q");
  body.Children.Add(hkRow);

  Command(foot,"Отмена",()=>StudioModalHost.Close(dialog,false)).IsCancel=true;
  var createBtn=Command(foot,"Создать проект",()=>Guard(()=>{
   var created=useStarter
    ?StarterProfiles.CreateStandardStarterProject(primaryHotkey:chosenHotkey)
    :StarterProfiles.CreateCleanProject(hotkey:chosenHotkey);
   Load(created);
   StudioPreferences.Current.RememberLastProject(created.FilePath);
   StudioModalHost.Close(dialog,true);
   Navigate(StudioPage.Menus);
  }));
  createBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  StudioModalHost.Show(this,dialog);
 }

 static StackPanel BuildOptionLabel(string title,string description) {
  var sp=new StackPanel{Margin=new Thickness(4,-2,0,2)};
  sp.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
  var desc=new TextBlock{Text=description,FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
  desc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  sp.Children.Add(desc);
  return sp;
 }

 internal bool OpenOnboardingWizard(bool isFirstRun=false) {
  var dist=StudioDistribution.Current;
  var prefs=StudioPreferences.Load(StudioPreferences.DefaultPath);
  string existingStarter=StarterProfiles.FindDefaultProjectPath();
  bool hasPreinstalledStandard=!dist.IsCleanPreset||existingStarter!=null;

  var dialog=CatalogWindow("Первоначальная настройка · Orbinexis Studio",760,610);
  dialog.MinWidth=620;
  dialog.MinHeight=500;
  StudioTheme.Apply(dialog);

  string selectedTheme=prefs.Theme;
  string selectedAccent=StudioTheme.Palette.Accent;
  string selectedInterface=prefs.InterfaceMode;
  string profileChoice=hasPreinstalledStandard?"standard":"clean";
  string selectedHotkey=hasPreinstalledStandard?"^space":"!q";
  string selectedTriggerMode="oneshot";
  string selectedSelectionMode="click";
  string importedJsonPath=null;
  var kandoDetect=KandoImporter.InspectDefault();
  bool enableTranslator=prefs.Translator.Enabled||true;
  string translatorDirection="legacy";
  bool enableWindowsStartup=false;
  bool openMenusAfterFinish=true;
  bool openTutorialAfterFinish=false;
  int step=0;

  var root=new DockPanel{Margin=new Thickness(24,20,24,20)};
  dialog.Content=root;

  // Step indicator header
  var topBar=new StackPanel{Margin=new Thickness(0,0,0,16)};
  DockPanel.SetDock(topBar,Dock.Top);
  root.Children.Add(topBar);

  var topBadgeRow=new DockPanel{Margin=new Thickness(0,0,0,8)};
  var editionPillText=new TextBlock{
   FontSize=11.5,FontWeight=FontWeights.SemiBold,
   Text=(dist.IsInstalled?"Установленная версия":"Портативная ZIP-версия")+" · "+(hasPreinstalledStandard?"Стандартный набор":"Чистая без профилей")
  };
  editionPillText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  var editionPill=Card(editionPillText,"OrbitControl");
  editionPill.CornerRadius=new CornerRadius(6);
  editionPill.Padding=new Thickness(9,3,9,3);
  DockPanel.SetDock(editionPill,Dock.Right);
  topBadgeRow.Children.Add(editionPill);

  var stepCounterText=new TextBlock{FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
  stepCounterText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  topBadgeRow.Children.Add(stepCounterText);
  topBar.Children.Add(topBadgeRow);

  var stepTitle=new TextBlock{FontSize=24,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
  topBar.Children.Add(stepTitle);
  var stepSubtitle=new TextBlock{FontSize=13.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,12)};
  stepSubtitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  topBar.Children.Add(stepSubtitle);

  var progressBars=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=5};
  var stepPills=new Border[5];
  for(int i=0;i<5;i++) {
   var bar=new Border{Height=5,CornerRadius=new CornerRadius(2.5),Margin=new Thickness(i==0?0:4,0,i==4?0:4,0)};
   stepPills[i]=bar;
   progressBars.Children.Add(bar);
  }
  topBar.Children.Add(progressBars);

  // Footer navigation
  var footer=new DockPanel{Margin=new Thickness(0,16,0,0)};
  DockPanel.SetDock(footer,Dock.Bottom);
  root.Children.Add(footer);

  var skipBtn=new Button{Content=isFirstRun?"Пропустить настройку":"Закрыть",Padding=new Thickness(12,7,12,7)};
  skipBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(skipBtn,"Пропустить первоначальную настройку");
  DockPanel.SetDock(skipBtn,Dock.Left);
  footer.Children.Add(skipBtn);

  var navRight=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(navRight,Dock.Right);
  footer.Children.Add(navRight);

  var backBtn=new Button{Content="Назад",Padding=new Thickness(16,7,16,7),Margin=new Thickness(0,0,8,0)};
  AutomationProperties.SetName(backBtn,"Предыдущий шаг");
  var nextBtn=new Button{Content="Далее",Padding=new Thickness(20,7,20,7)};
  nextBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(nextBtn,"Следующий шаг");
  navRight.Children.Add(backBtn);
  navRight.Children.Add(nextBtn);

  var stageHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
  root.Children.Add(InspectorScroll(stageHost));

  // --- Step 1: Interface Mode + Theme & Accent ---
  FrameworkElement BuildStep1() {
   var panel=new StackPanel();
   panel.Children.Add(Heading("Предпочитаемый интерфейс"));
   var uiSub=new TextBlock{
    Text="Выберите привычное расположение редактора. Все три интерфейса работают с одним и тем же проектом studio.json и переключаются в любой момент.",
    FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)
   };
   uiSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   panel.Children.Add(uiSub);

   var uiGrid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,0,0,18)};
   var uiCards=new List<(string Code,Button Btn)>();
   void PickInterface(string code) {
    selectedInterface=code;
    foreach(var (c,b) in uiCards) {
     bool active=c==code;
     b.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
     b.SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
     b.BorderThickness=new Thickness(active?2:1);
    }
   }
   foreach(var (code,title,desc) in new[]{
    ("orbinexis","Orbinexis Studio","Современный интерфейс по умолчанию с боковой навигацией и орбитами"),
    ("kando","Kando Style","Коллекции слева, холст и док «Добавить элементы» снизу, инспектор справа"),
    ("autohotpie","AutoHotPie Classic","Классическая бирюзовая шапка, таблица меню и 3 вкладки редактора")}) {
    string c=code;
    var cardStack=new StackPanel();
    cardStack.Children.Add(new TextBlock{Text=title,FontSize=13.5,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
    var d=new TextBlock{Text=desc,FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
    d.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    cardStack.Children.Add(d);
    var btn=new Button{Content=cardStack,Padding=new Thickness(12,10,12,10),Margin=new Thickness(0,0,8,0),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top};
    AutomationProperties.SetName(btn,"Интерфейс "+title);
    btn.Click+=(_,_)=>PickInterface(c);
    uiCards.Add((c,btn));
    uiGrid.Children.Add(btn);
   }
   PickInterface(selectedInterface);
   panel.Children.Add(uiGrid);

   panel.Children.Add(Heading("Тема оформления"));
   var themeWrap=new WrapPanel{Margin=new Thickness(0,0,0,18)};
   var themeBtns=new List<(string Code,Button Btn)>();
   void PickTheme(string code) {
    selectedTheme=code;
    StudioTheme.SetTheme(code);
    StudioTheme.ApplyPaletteIfNeeded(dialog);
    foreach(var (c,b) in themeBtns)b.Tag=c==code?"Active":null;
   }
   foreach(var (code,title) in new[]{("classic","Тёмная Orbinexis"),("light","Светлая"),("system","Как в Windows")}) {
    string c=code;
    var btn=Command(themeWrap,title,()=>PickTheme(c));
    btn.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
    btn.Padding=new Thickness(14,8,14,8);
    AutomationProperties.SetName(btn,"Тема "+title);
    themeBtns.Add((c,btn));
   }
   foreach(var (c,b) in themeBtns)b.Tag=c==selectedTheme?"Active":null;
   panel.Children.Add(themeWrap);

   panel.Children.Add(Heading("Акцентный цвет интерфейса"));
   var accentSub=new TextBlock{
    Text="Изменяет подсветку активных элементов и кнопок Studio. Оформление радиальных меню настраивается отдельно в проекте.",
    FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)
   };
   accentSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   panel.Children.Add(accentSub);

   var swatchRow=new WrapPanel{Margin=new Thickness(0,0,0,12)};
   var swatchBorders=new List<(string Hex,Button Btn)>();
   void PickAccent(string hex) {
    selectedAccent=hex;
    StudioPreferences.Current.Update(accent:hex);
    StudioTheme.Refresh();
    foreach(var (h,b) in swatchBorders)b.BorderThickness=new Thickness(string.Equals(h,hex,StringComparison.OrdinalIgnoreCase)?2.5:1);
   }
   foreach(var (hex,name) in new[]{
    ("#AF9BFF","Аметист"),("#78B6FF","Сапфир"),("#74DEBF","Мята"),
    ("#F2C879","Янтарь"),("#EE92B6","Роза"),("#C9CEDA","Графит")}) {
    string h=hex;
    var inner=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    inner.Children.Add(new Ellipse{Width=18,Height=18,Fill=StudioTheme.Brush(h),Margin=new Thickness(0,0,8,0)});
    inner.Children.Add(new TextBlock{Text=name,VerticalAlignment=VerticalAlignment.Center});
    var btn=new Button{Content=inner,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,8)};
    AutomationProperties.SetName(btn,"Акцент "+name);
    btn.Click+=(_,_)=>PickAccent(h);
    swatchBorders.Add((h,btn));
    swatchRow.Children.Add(btn);
   }
   foreach(var (h,b) in swatchBorders)b.BorderThickness=new Thickness(string.Equals(h,selectedAccent,StringComparison.OrdinalIgnoreCase)?2.5:1);
   panel.Children.Add(swatchRow);

   var portableNote=new TextBlock{
    Text="Все настройки сохраняются портативно в папке Settings\\ рядом с программой, а ваши меню — в папке Projects\\.",
    FontSize=12.5,TextWrapping=TextWrapping.Wrap
   };
   portableNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   var noteCard=Card(portableNote,"OrbitSurface");
   noteCard.Padding=new Thickness(14,11,14,11);
   noteCard.CornerRadius=new CornerRadius(12);
   panel.Children.Add(noteCard);
   return panel;
  }

  // --- Step 2: Starter Profile & Hotkey (context-aware for Standard vs Clean!) ---
  FrameworkElement BuildStep2() {
   var panel=new StackPanel();
   var contextText=new TextBlock{
    FontSize=13,TextWrapping=TextWrapping.Wrap,
    Text=hasPreinstalledStandard
     ?"В вашем комплекте доступны нейтральные стартовые примеры меню («Быстрые действия» и «Навигация и медиа»). Вы можете оставить их, начать с пустого меню или импортировать свой файл."
     :"Выбрана чистая комплектация без предустановленных профилей. Создайте новый чистый профиль, добавьте стартовые примеры или работайте только с модулем переводчика."
   };
   var contextBanner=Card(contextText,"OrbitControl");
   contextBanner.Padding=new Thickness(14,10,14,10);
   contextBanner.CornerRadius=new CornerRadius(10);
   contextBanner.Margin=new Thickness(0,0,0,14);
   panel.Children.Add(contextBanner);

   var hkSection=new StackPanel{Margin=new Thickness(0,8,0,0)};
   var importLabel=new TextBlock{FontSize=12.5,Margin=new Thickness(24,2,0,8),TextWrapping=TextWrapping.Wrap};
   importLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");

   void UpdateStep2Visibility() {
    hkSection.Visibility=profileChoice is "standard" or "clean"?Visibility.Visible:Visibility.Collapsed;
    importLabel.Visibility=profileChoice=="import"&&!string.IsNullOrEmpty(importedJsonPath)?Visibility.Visible:Visibility.Collapsed;
    importLabel.Text=importedJsonPath!=null?"Выбран файл: "+importedJsonPath:"";
   }

   RadioButton MakeChoice(string id,string title,string desc) {
    var rb=new RadioButton{
     GroupName="OnboardingProfile",IsChecked=profileChoice==id,Margin=new Thickness(0,0,0,10),
     Content=BuildOptionLabel(title,desc)
    };
    AutomationProperties.SetName(rb,title);
    rb.Checked+=(_,_)=>{profileChoice=id;UpdateStep2Visibility();};
    return rb;
   }

   if(hasPreinstalledStandard) {
    panel.Children.Add(MakeChoice("standard","Стандартные примеры меню (рекомендуется)",
     "Профиль «Основной профиль» с готовыми меню «Быстрые действия» (Копировать, Вставить, Поиск, Снимок) и «Навигация и медиа»."));
    panel.Children.Add(MakeChoice("clean","Чистый профиль без примеров",
     "Одно пустое радиальное меню из 4 секторов для самостоятельной настройки с нуля."));
   } else {
    panel.Children.Add(MakeChoice("clean","Создать чистый профиль (рекомендуется для чистой сборки)",
     "Создаёт проект в Projects\\Main с одним базовым радиальным меню из 4 пустых секторов."));
    panel.Children.Add(MakeChoice("standard","Добавить нейтральные примеры меню",
     "Создаёт готовые меню «Быстрые действия» и «Навигация и медиа» со встроенными иконками Orbinexis."));
   }

   var importRow=new StackPanel();
   var importRadio=MakeChoice("import","Импортировать существующий JSON-профиль",
    "Перенести ваш AHPSettings.json из AutoHotPie или studio.json из другой копии Orbinexis Studio.");
   importRow.Children.Add(importRadio);
   var pickFileBtn=new Button{Content="Выбрать JSON-файл…",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(24,0,0,8),Padding=new Thickness(12,5,12,5)};
   AutomationProperties.SetName(pickFileBtn,"Выбрать JSON-файл для импорта");
   pickFileBtn.Click+=(_,_)=>{
    var picker=new OpenFileDialog{Title="Выберите файл настроек",Filter="Настройки JSON|*.json"};
    if(StudioPathPicker.Pick(picker,this)==true) {
     importedJsonPath=picker.FileName;
     importRadio.IsChecked=true;
     profileChoice="import";
     UpdateStep2Visibility();
    }
   };
   importRow.Children.Add(pickFileBtn);
   importRow.Children.Add(importLabel);
   panel.Children.Add(importRow);

   var kandoRow=new StackPanel();
   string kandoDesc=kandoDetect.Found
    ?$"Найдена установка Kando ({kandoDetect.MenuCount} меню). Импорт в 1 клик перенесёт все меню, подменю, клавиши и условия."
    :"Выберите файл menus.json из Kando (%APPDATA%\\kando\\menus.json) для переноса всех меню в Orbinexis.";
   var kandoRadio=MakeChoice("kando","Импортировать меню из Kando (menus.json)",kandoDesc);
   kandoRow.Children.Add(kandoRadio);
   var pickKandoBtn=new Button{Content=kandoDetect.Found?"Выбрать другой menus.json…":"Выбрать menus.json из Kando…",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(24,0,0,8),Padding=new Thickness(12,5,12,5)};
   AutomationProperties.SetName(pickKandoBtn,"Выбрать Kando menus.json");
   pickKandoBtn.Click+=(_,_)=>{
    var picker=new OpenFileDialog{Title="Выберите Kando menus.json",Filter="Kando menus.json|*.json"};
    if(StudioPathPicker.Pick(picker,this)==true) {
     importedJsonPath=picker.FileName;
     kandoRadio.IsChecked=true;
     profileChoice="kando";
     UpdateStep2Visibility();
    }
   };
   kandoRow.Children.Add(pickKandoBtn);
   panel.Children.Add(kandoRow);

   panel.Children.Add(MakeChoice("none","Без радиальных меню (только Переводчик или настройка позже)",
    "Не создавать профили меню сейчас — можно сразу пользоваться переводчиком или создать проект позже на Главной."));

   panel.Children.Add(hkSection);
   UpdateStep2Visibility();
   return panel;
  }

  // --- Step 3: Hotkeys (Examples + Live Keyboard Capture + Sequential Recording) ---
  FrameworkElement BuildStep3Hotkeys() {
   var panel=new StackPanel();
   panel.Children.Add(Heading("Сочетание вызова главного радиального меню"));
   var hkDesc=new TextBlock {
    Text="Выберите готовый пример или нажмите на кнопку и прожмите нужное сочетание на клавиатуре.\nЕсли комбинация перехватывается Windows, включите последовательную запись.",
    FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)
   };
   hkDesc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   panel.Children.Add(hkDesc);

   var recorder=new StudioHotkeyRecorder(selectedHotkey,showExamples:true){Margin=new Thickness(0,0,0,16)};
   recorder.HotkeyChanged+=hk=>selectedHotkey=hk;
   panel.Children.Add(recorder);

   panel.Children.Add(Heading("Режим клавиши и выбор опций"));
   var modeGrid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,4,0,10)};
   var trigPanel=new StackPanel{Margin=new Thickness(0,0,10,0)};
   trigPanel.Children.Add(new TextBlock{Text="Режим клавиши вызова",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
   var trigBox=new ComboBox {
    ItemsSource=new[]{
     new ActionChoice("oneshot","Одноразовое нажатие (по умолчанию)"),
     new ActionChoice("toggle","Переключение (1-е вкл / 2-е выкл)"),
     new ActionChoice("hold","Зажатие (отжал — убрать меню)")
    },DisplayMemberPath="Name",SelectedValuePath="Code",SelectedValue=selectedTriggerMode
   };
   AutomationProperties.SetName(trigBox,"Режим клавиши в мастере настройки");
   trigBox.SelectionChanged+=(_,_)=>{if(trigBox.SelectedValue is string c)selectedTriggerMode=c;};
   trigPanel.Children.Add(trigBox);
   modeGrid.Children.Add(trigPanel);

   var selPanel=new StackPanel();
   selPanel.Children.Add(new TextBlock{Text="Выбор опций в меню",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
   var selBox=new ComboBox {
    ItemsSource=new[]{
     new ActionChoice("click","По клику (по умолчанию)"),
     new ActionChoice("hover","По наведению"),
     new ActionChoice("hoverFurther","При наведении дальше (к краю)")
    },DisplayMemberPath="Name",SelectedValuePath="Code",SelectedValue=selectedSelectionMode
   };
   AutomationProperties.SetName(selBox,"Режим выбора опций в мастере настройки");
   selBox.SelectionChanged+=(_,_)=>{if(selBox.SelectedValue is string c)selectedSelectionMode=c;};
   selPanel.Children.Add(selBox);
   modeGrid.Children.Add(selPanel);
   panel.Children.Add(modeGrid);
   return panel;
  }

  // --- Step 3: Built-in Translator ---
  FrameworkElement BuildStep3() {
   var panel=new StackPanel();
   var toggle=new CheckBox{
    Content="Включить встроенный переводчик текста, картинок и экрана",
    IsChecked=enableTranslator,MinHeight=44,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)
   };
   StudioTheme.UseSwitch(toggle);
   AutomationProperties.SetName(toggle,"Включить переводчик при первоначальной настройке");
   panel.Children.Add(toggle);

   var detailsPanel=new StackPanel{IsEnabled=enableTranslator,Opacity=enableTranslator?1:.5};
   toggle.Checked+=(_,_)=>{enableTranslator=true;detailsPanel.IsEnabled=true;detailsPanel.Opacity=1;};
   toggle.Unchecked+=(_,_)=>{enableTranslator=false;detailsPanel.IsEnabled=false;detailsPanel.Opacity=.5;};

   detailsPanel.Children.Add(new TextBlock{Text="Направление перевода по умолчанию",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,0,8)});
   var dirWrap=new WrapPanel{Margin=new Thickness(0,0,0,16)};
   var dirBtns=new List<(string Code,Button Btn)>();
   void PickDir(string code) {
    translatorDirection=code;
    foreach(var (c,b) in dirBtns)b.Tag=c==code?"Active":null;
   }
   foreach(var (code,cap) in new[]{
    ("legacy","Автопара RU ↔ EN"),
    ("detect","Определять автоматически → RU"),
    ("en-ru","Английский → Русский")}) {
    string c=code;
    var b=Command(dirWrap,cap,()=>PickDir(c));
    b.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
    dirBtns.Add((c,b));
   }
   PickDir(translatorDirection);
   detailsPanel.Children.Add(dirWrap);

   var curTr=StudioPreferences.Current.Translator;
   string curTrKey=string.IsNullOrWhiteSpace(curTr.TranslateKey)?"Ctrl + E":curTr.TranslateKey;
   string curSpKey=string.IsNullOrWhiteSpace(curTr.SpeakKey)?"Ctrl + Y":curTr.SpeakKey;
   string curImKey=string.IsNullOrWhiteSpace(curTr.ImageKey)?"Ctrl + Shift + E":curTr.ImageKey;
   string curScKey=string.IsNullOrWhiteSpace(curTr.ScreenKey)?"Ctrl + Shift + Y":curTr.ScreenKey;
   var shortcutsInfo=new StackPanel();
   shortcutsInfo.Children.Add(new TextBlock{Text="Горячие клавиши модуля (можно изменить в разделе «Переводчик»):",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
   foreach(var (keys,desc) in new[]{
    (curTrKey,"Мгновенный перевод выделенного текста с заменой по Tab"),
    (curSpKey,"Озвучивание выделенного текста или перевода"),
    (curImKey,"Перевод изображения из буфера обмена или файла"),
    (curScKey,"Экранный перевод игр и приложений (Freeze / Live OCR)")}) {
    var r=new DockPanel{Margin=new Thickness(0,3,0,3)};
    var chip=ShortcutKeys(keys);
    chip.Margin=new Thickness(0,0,12,0);
    DockPanel.SetDock(chip,Dock.Left);
    r.Children.Add(chip);
    var t=new TextBlock{Text=desc,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,FontSize=13};
    t.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    r.Children.Add(t);
    shortcutsInfo.Children.Add(r);
   }
   var scCard=Card(shortcutsInfo,"OrbitSurface");
   scCard.Padding=new Thickness(14,12,14,12);
   scCard.CornerRadius=new CornerRadius(12);
   detailsPanel.Children.Add(scCard);
   panel.Children.Add(detailsPanel);
   return panel;
  }

  // --- Step 4: Autostart, Update summary & Finish ---
  FrameworkElement BuildStep4() {
   var panel=new StackPanel();
   bool isPublishedStudioExe=string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath),"Studio.exe",StringComparison.OrdinalIgnoreCase);
   bool willHaveProject=profileChoice!="none"||existingStarter!=null;

   var startupToggle=new CheckBox{
    Content="Запускать фоновый Runtime вместе с Windows",
    IsChecked=enableWindowsStartup&&isPublishedStudioExe&&willHaveProject,
    IsEnabled=isPublishedStudioExe&&willHaveProject,
    MinHeight=42,Margin=new Thickness(0,0,0,6)
   };
   StudioTheme.UseSwitch(startupToggle);
   AutomationProperties.SetName(startupToggle,"Запускать вместе с Windows");
   startupToggle.Checked+=(_,_)=>enableWindowsStartup=true;
   startupToggle.Unchecked+=(_,_)=>enableWindowsStartup=false;
   panel.Children.Add(startupToggle);

   var openEditorToggle=new CheckBox{
    Content="Открыть редактор радиальных меню после завершения",
    IsChecked=openMenusAfterFinish&&willHaveProject,
    IsEnabled=willHaveProject,
    MinHeight=42,Margin=new Thickness(0,0,0,14)
   };
   StudioTheme.UseSwitch(openEditorToggle);
   openEditorToggle.Checked+=(_,_)=>openMenusAfterFinish=true;
   openEditorToggle.Unchecked+=(_,_)=>openMenusAfterFinish=false;
   panel.Children.Add(openEditorToggle);

   var summary=new StackPanel();
   summary.Children.Add(new TextBlock{Text="Сводка конфигурации",FontWeight=FontWeights.SemiBold,FontSize=15,Margin=new Thickness(0,0,0,8)});
   void SummaryLine(string k,string v) {
    var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
    var val=new TextBlock{Text=v,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
    DockPanel.SetDock(val,Dock.Right);
    row.Children.Add(val);
    var key=new TextBlock{Text=k,Margin=new Thickness(0,0,12,0)};
    key.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    row.Children.Add(key);
    summary.Children.Add(row);
   }
   SummaryLine("Интерфейс Studio",selectedInterface switch {
    "kando"=>"Kando Style",
    "autohotpie"=>"AutoHotPie Classic",
    _=>"Orbinexis Studio (по умолчанию)"
   });
   SummaryLine("Хранение данных","Портативно (Settings\\ и Projects\\ в папке программы)");
   SummaryLine("Профиль и меню",profileChoice switch {
    "standard"=>"Стандартные примеры («Быстрые действия», «Навигация и медиа»)",
    "clean"=>"Чистый профиль (1 меню на 4 сектора)",
    "kando"=>"Импорт меню из Kando (menus.json)",
    "import"=>"Импорт из выбранного JSON",
    _=>"Без радиальных меню"
   });
   if(profileChoice is "standard" or "clean")
    SummaryLine("Клавиша и режимы",$"{HotkeyText.Display(selectedHotkey)} · {ProfileRules.TriggerModeLabel(selectedTriggerMode)} · {ProfileRules.SelectionModeLabel(selectedSelectionMode)}");
   string curTrKey4=string.IsNullOrWhiteSpace(StudioPreferences.Current.Translator.TranslateKey)?"Ctrl + E":StudioPreferences.Current.Translator.TranslateKey;
   SummaryLine("Модуль «Переводчик»",enableTranslator?$"Включён ({curTrKey4})":"Выключен");
   SummaryLine("Система обновлений",dist.IsInstalled
    ?"Автоматическое обновление и ручной переход на GitHub"
    :"Портативный архив · подсказка о новой версии со ссылкой на GitHub");

   var sumCard=Card(summary,"OrbitSurface");
   sumCard.Padding=new Thickness(16,14,16,14);
   sumCard.CornerRadius=new CornerRadius(12);
   panel.Children.Add(sumCard);

   // First-run concrete action step («Открыть тестовое меню» / «Перевести тестовую фразу») + hotkey reminder chip
   var tryStack=new StackPanel();
   tryStack.Children.Add(new TextBlock{Text="Попробуйте первое действие прямо сейчас",FontWeight=FontWeights.SemiBold,FontSize=14.5,Margin=new Thickness(0,0,0,4)});
   var tryFeedback=new TextBlock{Text="Безопасная проверка до закрытия мастера: можно открыть симуляцию меню или посмотреть пример перевода.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
   tryFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   tryStack.Children.Add(tryFeedback);
   var tryBtns=new WrapPanel();
   var tryMenuBtn=Command(tryBtns,"Открыть тестовое меню",()=>{
    var previewDoc=profileChoice=="clean"
     ?StarterProfiles.CreateCleanProject(hotkey:selectedHotkey)
     :StarterProfiles.CreateStandardStarterProject(primaryHotkey:selectedHotkey);
    var firstKey=SettingsDocument.Array(SettingsDocument.Array(previewDoc.Settings,"appProfiles")[0],"pieKeys")[0].AsObject();
    var firstMenu=SettingsDocument.Array(firstKey,"pieMenus")[0].AsObject();
    StudioModalHost.Show(this,new MenuTestWindow(previewDoc.Settings,firstKey,firstMenu,System.IO.Path.GetDirectoryName(previewDoc.FilePath),true){Owner=this});
    tryFeedback.Text=$"✓ Тестовое меню проверено! В работе открывайте его сочетанием {HotkeyText.Display(selectedHotkey)}.";
    tryFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
   });
   tryMenuBtn.IsEnabled=profileChoice!="none";
   AutomationProperties.SetName(tryMenuBtn,"Открыть тестовое радиальное меню");
   var tryPhraseBtn=Command(tryBtns,"Перевести фразу",()=>{
    string sample=translatorDirection=="en-ru"?"Good morning, Orbinexis! → Доброе утро, Orbinexis!":
     "Hello, Orbinexis! → Привет, Orbinexis!";
    tryFeedback.Text=$"✓ Пример перевода ({sample}).\nВ любой программе выделите текст и нажмите {curTrKey4} (Tab — заменить).";
    tryFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
   });
   tryPhraseBtn.IsEnabled=enableTranslator;
   AutomationProperties.SetName(tryPhraseBtn,"Проверить перевод тестовой фразы");
   var tutorialBtn=Command(tryBtns,"🎓 Визуальный туториал",()=>{
    StudioTutorialOverlay.Show(this,HotkeyText.Display(selectedHotkey));
   });
   AutomationProperties.SetName(tutorialBtn,"Открыть визуальный туториал");
   tryStack.Children.Add(tryBtns);

   var openTutToggle=new CheckBox {
    Content="Открыть визуальный туториал (3D-карточки) после завершения",
    IsChecked=openTutorialAfterFinish,MinHeight=38,Margin=new Thickness(0,8,0,0)
   };
   StudioTheme.UseSwitch(openTutToggle);
   openTutToggle.Checked+=(_,_)=>openTutorialAfterFinish=true;
   openTutToggle.Unchecked+=(_,_)=>openTutorialAfterFinish=false;
   panel.Children.Add(openTutToggle);

   var reminderRow=new WrapPanel{Margin=new Thickness(0,8,0,0),VerticalAlignment=VerticalAlignment.Center};
   var remLabel=new TextBlock{Text="Запомните сочетание для повтора:",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
   remLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   reminderRow.Children.Add(remLabel);
   if(profileChoice is "standard" or "clean")reminderRow.Children.Add(ShortcutKeys(HotkeyText.Display(selectedHotkey)));
   if(enableTranslator)reminderRow.Children.Add(ShortcutKeys(curTrKey4));
   tryStack.Children.Add(reminderRow);

   var tryCard=Card(tryStack,"OrbitCanvas");
   tryCard.Padding=new Thickness(14,12,14,12);
   tryCard.CornerRadius=new CornerRadius(12);
   tryCard.Margin=new Thickness(0,12,0,0);
   panel.Children.Add(tryCard);
   return panel;
  }

  void RenderStep() {
   stepCounterText.Text=$"ШАГ {step+1} ИЗ 5";
   (stepTitle.Text,stepSubtitle.Text)=step switch {
    0=>("Добро пожаловать в Orbinexis Studio","Выберите предпочитаемый интерфейс, тему и акцентный цвет."),
    1=>("Рабочий профиль и импорт","Начните со стандартных примеров, чистого листа или перенесите меню из Kando / AutoHotPie."),
    2=>("Клавиши и режимы меню","Назначьте сочетание нажатием клавиш или из примеров и выберите режим работы меню."),
    3=>("Встроенный переводчик","Быстрый перевод текста, изображений и экрана в любом приложении."),
    _=>("Готово к запуску","Проверьте автозапуск, протестируйте меню и откройте визуальный туториал.")
   };
   for(int i=0;i<5;i++) {
    stepPills[i].SetResourceReference(Border.BackgroundProperty,i<=step?"OrbitFocus":"OrbitControl");
    stepPills[i].Opacity=i==step?1:(i<step?.7:.45);
   }
   backBtn.Visibility=step>0?Visibility.Visible:Visibility.Collapsed;
   nextBtn.Content=step==4?"Завершить настройку":"Далее";
   AutomationProperties.SetName(nextBtn,step==4?"Завершить настройку":"Следующий шаг");
   stageHost.Content=step switch {
    0=>BuildStep1(),
    1=>BuildStep2(),
    2=>BuildStep3Hotkeys(),
    3=>BuildStep3(),
    _=>BuildStep4()
   };
  }

  void FinishSetup() {
   // 0. Persist selected interface mode
   StudioPreferences.Current.UpdateInterfaceMode(selectedInterface);

   // 1. Apply Translator settings
   var curTr=StudioPreferences.Load(StudioPreferences.DefaultPath).Translator;
   var nextTr=translatorDirection switch {
    "detect"=>curTr with {DirectionMode=TranslatorLanguages.Detect,TargetLanguage="ru",Direction="auto"},
    "en-ru"=>curTr with {DirectionMode=TranslatorLanguages.Fixed,SourceLanguage="en",TargetLanguage="ru",Direction="en-ru"},
    _=>curTr with {DirectionMode=TranslatorLanguages.Legacy,SourceLanguage="ru",TargetLanguage="en",Direction="auto"}
   };
   StudioPreferences.Current.UpdateTranslator(nextTr);
   StudioPreferences.Current.SetTranslatorEnabled(enableTranslator);

   // 2. Create or load chosen workspace project
   WorkspaceDocument targetDoc=null;
   if(profileChoice=="kando") {
    string kPath=!string.IsNullOrWhiteSpace(importedJsonPath)&&File.Exists(importedJsonPath)?importedJsonPath:KandoImporter.DefaultKandoMenusPath;
    if(!File.Exists(kPath))throw new InvalidDataException("Файл Kando menus.json не найден. Выберите файл вручную на шаге 2.");
    targetDoc=KandoImporter.CreateProjectFromKando(kPath,WorkspaceDocument.DefaultProjectsRoot);
   } else if(profileChoice=="import") {
    if(string.IsNullOrWhiteSpace(importedJsonPath)||!File.Exists(importedJsonPath))
     throw new InvalidDataException("Выберите существующий JSON-файл профиля или другой вариант на шаге 2.");
    targetDoc=WorkspaceDocument.Import(importedJsonPath,WorkspaceDocument.DefaultProjectsRoot);
   } else if(profileChoice=="standard") {
    string preinstalledStarter=System.IO.Path.Combine(WorkspaceDocument.DefaultProjectsRoot,StarterProfiles.StarterFolderName,"studio.json");
    if(File.Exists(preinstalledStarter)) {
     targetDoc=WorkspaceDocument.Open(preinstalledStarter);
     var firstKey=SettingsDocument.Array(SettingsDocument.Array(targetDoc.Settings,"appProfiles")[0],"pieKeys").FirstOrDefault()?.AsObject();
     if(firstKey!=null&&!string.IsNullOrWhiteSpace(selectedHotkey)) {
      firstKey["hotkey"]=selectedHotkey;
      ProfileRules.WriteActivationModes(firstKey,selectedTriggerMode,selectedSelectionMode);
      targetDoc.Save();
     }
    } else {
     targetDoc=StarterProfiles.CreateStandardStarterProject(primaryHotkey:selectedHotkey);
     var firstKey=SettingsDocument.Array(SettingsDocument.Array(targetDoc.Settings,"appProfiles")[0],"pieKeys").FirstOrDefault()?.AsObject();
     if(firstKey!=null){ProfileRules.WriteActivationModes(firstKey,selectedTriggerMode,selectedSelectionMode);targetDoc.Save();}
    }
   } else if(profileChoice=="clean") {
    targetDoc=StarterProfiles.CreateCleanProject(hotkey:selectedHotkey);
    var firstKey=SettingsDocument.Array(SettingsDocument.Array(targetDoc.Settings,"appProfiles")[0],"pieKeys").FirstOrDefault()?.AsObject();
    if(firstKey!=null){ProfileRules.WriteActivationModes(firstKey,selectedTriggerMode,selectedSelectionMode);targetDoc.Save();}
   }

   if(targetDoc!=null) {
    Load(targetDoc);
   }

   // 3. Apply Windows startup if requested
   if(enableWindowsStartup&&targetDoc!=null&&
      string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath),"Studio.exe",StringComparison.OrdinalIgnoreCase)) {
    try {
     StudioStartup.Set(StudioStartup.Command(Environment.ProcessPath,targetDoc.FilePath));
    } catch(Exception error) {
     status.Text="Проект создан, но автозапуск не удалось включить: "+error.Message;
    }
   }

   StudioPreferences.Current.CompleteOnboarding(targetDoc?.FilePath);
   ApplyInterfaceMode(selectedInterface);
   RefreshStudioSettings();
   if(selectedInterface=="orbinexis") {
    if(targetDoc!=null&&openMenusAfterFinish)Navigate(StudioPage.Menus);
    else if(!enableTranslator||targetDoc!=null)Navigate(StudioPage.Home);
    else Navigate(StudioPage.Modules);
   }
   string menuKeyReminder=targetDoc!=null?$" Сочетание меню: {HotkeyText.Display(selectedHotkey)}.":"";
   string trKeyNow=string.IsNullOrWhiteSpace(StudioPreferences.Current.Translator.TranslateKey)?"Ctrl + E":StudioPreferences.Current.Translator.TranslateKey;
   string trKeyReminder=enableTranslator?$" Переводчик: {trKeyNow}.":"";
   status.Text=targetDoc!=null
    ?$"Первоначальная настройка завершена.{menuKeyReminder}{trKeyReminder} Нажмите «Запустить меню» сверху справа."
    :$"Первоначальная настройка завершена.{trKeyReminder}";
   if(openTutorialAfterFinish)
    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>StudioTutorialOverlay.Show(this,HotkeyText.Display(selectedHotkey))));
  }

  backBtn.Click+=(_,_)=>{if(step>0){step--;RenderStep();}};
  nextBtn.Click+=(_,_)=>Guard(()=>{
   if(step<4) {
    if(step==1&&profileChoice=="import"&&(string.IsNullOrWhiteSpace(importedJsonPath)||!File.Exists(importedJsonPath)))
     throw new InvalidDataException("Выберите JSON-файл для импорта или другой вариант профиля.");
    step++;
    RenderStep();
    return;
   }
   FinishSetup();
   StudioModalHost.Close(dialog,true);
  });
  skipBtn.Click+=(_,_)=>{
   if(isFirstRun) {
    string fallbackProj=StarterProfiles.FindDefaultProjectPath();
    if(fallbackProj!=null&&document==null)Guard(()=>Load(WorkspaceDocument.Open(fallbackProj)));
    StudioPreferences.Current.CompleteOnboarding(document?.FilePath);
   }
   StudioModalHost.Close(dialog,false);
  };

  RenderStep();
  return StudioModalHost.Show(this,dialog)==true;
 }
}
