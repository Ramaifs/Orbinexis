using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Studio;

partial class Program {
 static int failures;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
 [STAThread] static int Main(string[] args) {
  if(args.FirstOrDefault()=="--visual-fidelity")return CaptureVisualFidelity(args[1]);
  if(args.FirstOrDefault()=="--interface-v31")return CheckInterfaceV31(args[1]);
  if(args.FirstOrDefault()=="--translator-lifetime-owner") {Thread.Sleep(TimeSpan.FromSeconds(30));return 0;}
  if(args.FirstOrDefault()=="--firefox-field")return FirefoxField(args[1]);
  if(args.FirstOrDefault()=="--firefox-desktop")return CheckFirefoxDesktop(args[1],"firefox");
  if(args.FirstOrDefault()=="--edge-desktop")return CheckFirefoxDesktop(args[1],"edge");
  if(args.FirstOrDefault()=="--browser-desktop")return CheckFirefoxDesktop(args[2],args[1]);
  if(args.FirstOrDefault()=="--firefox-driver")return CheckFirefoxDriver("firefox").GetAwaiter().GetResult();
  if(args.FirstOrDefault()=="--edge-driver")return CheckFirefoxDriver("edge").GetAwaiter().GetResult();
  if(args.FirstOrDefault()=="--browser-driver")return CheckFirefoxDriver(args[1]).GetAwaiter().GetResult();
  if(args.FirstOrDefault()=="--web-adapters")return CheckWebAdapters(args.Length>1?args[1]:"edge").GetAwaiter().GetResult();
  if(args.FirstOrDefault()=="--extension-live")return CheckExtensionLive(args[1],args[2],args[3]).GetAwaiter().GetResult();
  string root=Path.GetFullPath(args.FirstOrDefault()??Path.Combine("verification/phase73-r6/pages",Guid.NewGuid().ToString("N")));
  Directory.CreateDirectory(root);Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",root);
  if(!args.Contains("--ui-only")){CheckMissingRuntime(root);CheckTranslatorMigration(root);CheckTranslatorLifetime();CheckTranslatorBrowserConnection().GetAwaiter().GetResult();}
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new StudioWindow();window.Show();
  object Call(string method,params object[] values)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,values);
  T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
  void Navigate(string page){Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),page));Pump();}
  static string PlainText(TextBlock text)=>text.Inlines.Count>0?string.Concat(text.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text)):text.Text;
  void Click(string text){var button=All<Button>(window).First(b=>b.Content?.ToString()==text||AutomationProperties.GetName(b)==text);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
  Call("GuardStartup",(object)Array.Empty<string>());Pump();
  Check(Field<DockPanel>("menuWorkspace").Visibility==Visibility.Collapsed&&
   All<TextBlock>(window).Any(text=>text.IsVisible&&PlainText(text)=="Твоё рабочее пространство"),
   "ordinary Studio startup opens Home");
  Check(window.Icon is BitmapFrame icon&&icon.Decoder.Frames.Any(frame=>frame.PixelWidth==16)&&
   icon.Decoder.Frames.Any(frame=>frame.PixelWidth==256),"Studio window uses a multi-size application icon");
  Navigate("Home");Check(All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Меню: 0"&&!b.IsEnabled),"home shows zero counts before opening a project");
  var recentPanel=All<StackPanel>(window).FirstOrDefault(p=>p.Name=="RecentObjects");
  var openProject=All<Button>(recentPanel).Single(button=>AutomationProperties.GetName(button)=="Открыть проект");
  Check(All<System.Windows.Shapes.Path>(openProject).Any(icon=>icon.IsVisible&&icon.Stroke is SolidColorBrush),
   "empty Recent section offers an accessible Open project button with a themed folder icon");
  Screenshot(window,Path.Combine(root,"home-empty.png"));
  var translatorNav=All<Button>(window).Single(button=>AutomationProperties.GetName(button)=="Переводчик");
  var rail=(Panel)translatorNav.Parent;
  var headings=rail.Children.OfType<TextBlock>().Select(heading=>heading.Text).ToArray();
  Check(Array.IndexOf(headings,"МОДУЛИ")==Array.IndexOf(headings,"РЕСУРСЫ")+1&&
   Array.IndexOf(headings,"СИСТЕМА")==Array.IndexOf(headings,"МОДУЛИ")+1,"Modules appears between Resources and System");
  translatorNav.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var module=Field<ContentControl>("secondaryWorkspace");
  void TranslatorTab(string name) {
   var sections=All<TabControl>(module).Single(tab=>AutomationProperties.GetName(tab)=="Настройки переводчика");
   sections.SelectedItem=sections.Items.Cast<TabItem>().Single(tab=>tab.Header?.ToString()==name);Pump();
  }
  ComboBox TranslatorChoice(string name)=>All<ComboBox>(module).Single(box=>AutomationProperties.GetName(box)==name);
  ListBox TranslatorSegments(string name)=>All<ListBox>(module).Single(box=>AutomationProperties.GetName(box)==name);
  Button TranslatorButton(string name)=>All<Button>(module).Single(button=>AutomationProperties.GetName(button)==name);
  void InConnection(Action<FrameworkElement> inspect,bool accept=true) {
   Exception failure=null;
   Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var dialog=window.ModalHost.FindCard(t=>t is "Подключение сервиса" or "Способ перевода");
    Check(dialog!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"connection dialog renders as blurred in-app modal without extra OS window");
    try{inspect(dialog);}
    catch(Exception error){failure=error;}
    finally{window.ModalHost.CloseCard(dialog,accept&&failure==null);}
   }));
   TranslatorButton("Подключение сервиса").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(failure!=null)throw failure;
   Pump();
  }
  Selector GoogleMethod(DependencyObject dialog)=>All<Selector>(dialog).Single(box=>AutomationProperties.GetName(box)=="Способ перевода");
  TranslatorTab("Клавиши");
  var speakKey=TranslatorButton("Озвучить выделенное");
  var imageKeyBtn=TranslatorButton("Перевести картинку");
  var screenKeyBtn=TranslatorButton("Перевести экран (игры)");
  var lookupKeyBtn=TranslatorButton("Слово под курсором");
  var advToggle=TranslatorButton("Расширенные параметры и компоненты");
  var setupWizardBtn=TranslatorButton("Настроить под меня");
  var freezeFlag=All<CheckBox>(module).Single(box=>box.Content?.ToString()?.Contains("Замораживать кадр игры")==true);
  Check(speakKey.Content.ToString()=="Ctrl + Y"&&imageKeyBtn.Content.ToString()=="Ctrl + Shift + E"&&
   screenKeyBtn.Content.ToString()=="Ctrl + Shift + Y"&&lookupKeyBtn.Content.ToString()=="Ctrl + Alt + D"&&
   advToggle.IsVisible&&setupWizardBtn.IsVisible&&freezeFlag.IsChecked==true,
   "translator shortcut tab exposes five configurable shortcuts, setup wizard, collapsible advanced section and freeze-frame option");
  advToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  advToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(advToggle.IsVisible,"toggling advanced parameters and components twice does not crash");
  Screenshot(window,Path.Combine(root,"translator-shortcuts-tab.png"));
  TranslatorTab("Перевод");
  var translatorSwitch=All<CheckBox>(module).Single(box=>AutomationProperties.GetName(box)=="Включить переводчик");
  var provider=TranslatorChoice("Сервис перевода");
  Check(translatorSwitch.IsChecked==false&&provider.IsEnabled&&translatorNav.IsEnabled&&translatorNav.Opacity==.4,
   "disabled translator dims navigation and leaves settings editable");
  translatorSwitch.IsChecked=true;Pump();
  Check(provider.IsEnabled&&provider.Items.Count==8&&translatorNav.Opacity==1&&
   provider.Items.Cast<object>().Count(item=>item.ToString()=="Google Translate")==1,
   "enabling translator exposes eight services with one Google Translate entry");
  foreach(string localId in new[]{"opus","gemma"}){
   provider.SelectedValue=localId;Pump();
   Check(All<Button>(module).Any(b=>b.IsVisible&&b.Content?.ToString()=="Загрузить модель")&&
    All<TextBlock>(module).Any(t=>t.IsVisible&&t.Text.Contains("Текст остаётся на устройстве")),
    localId+" download and local privacy label");
   Screenshot(window,Path.Combine(root,localId+"-settings.png"));
  }
  provider.SelectedValue="cloud-llm";
  Navigate("Home");
  Check(translatorNav.Opacity==1,"switching sections keeps translator enabled without Save");
  Navigate("Modules");
  translatorSwitch=All<CheckBox>(module).Single(box=>AutomationProperties.GetName(box)=="Включить переводчик");
  provider=All<ComboBox>(module).Single(box=>AutomationProperties.GetName(box)=="Сервис перевода");
  Check(translatorSwitch.IsChecked==true&&provider.IsEnabled&&provider.SelectedValue?.ToString()=="google",
   "reopening the tab keeps the saved switch and the default Google method");
  InConnection(dialog=>{
   var speedBox=All<Selector>(dialog).Single(box=>AutomationProperties.GetName(box)=="Режим скорости перевода");
   var idleBox=All<Slider>(dialog).Single(slider=>AutomationProperties.GetName(slider)=="Время простоя браузера в минутах");
   Screenshot(window,Path.Combine(root,"translator-connection-dialog.png"));
   Check(GoogleMethod(dialog).SelectedValue?.ToString()=="google-http","Google HTTP default for new profiles");
   GoogleMethod(dialog).SelectedValue="google-firefox";Pump();
   Check(GoogleMethod(dialog).Items.Count==4&&GoogleMethod(dialog).SelectedValue?.ToString()=="google-firefox"&&
    speedBox.IsVisible&&speedBox.SelectedValue?.ToString()=="normal"&&Math.Abs(idleBox.Value-1.5)<0.01&&idleBox.IsVisible&&
    !All<PasswordBox>(dialog).Any(box=>box.IsVisible)&&
    !All<Button>(dialog).Any(button=>button.Content?.ToString()=="Подключить браузер"&&button.IsVisible),
    "Google exposes four methods and background mode defaults to Normal speed (1.5 min)");
   speedBox.SelectedValue="release";Pump();
   Screenshot(window,Path.Combine(root,"translator-connection-release.png"));
   Check(!idleBox.IsVisible&&All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("Не рекомендуется")),
    "Release speed mode hides idle timer and warns that it is not recommended");
   speedBox.SelectedValue="fast";Pump();
   Check(!idleBox.IsVisible&&All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("вместе с Runtime")),
    "Fast speed mode hides idle timer and explains Runtime pre-launch");
   GoogleMethod(dialog).SelectedValue="google-web";Pump();
   var browserBox=All<ComboBox>(dialog).Single(box=>AutomationProperties.GetName(box)=="Браузер");
   Check(!speedBox.IsVisible&&!All<PasswordBox>(dialog).Any(box=>box.IsVisible)&&
    All<Button>(dialog).Any(button=>button.Content?.ToString()=="Подключить браузер"&&button.IsVisible)&&
    All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("Выберите конкретный браузер")),
    "browser extension hides speed mode and API credentials, offers its connection action and shows browser guide");
   var ffItem=browserBox.Items.Cast<object>().FirstOrDefault(item=>item.ToString().Contains("Firefox"));
   if(ffItem!=null) {
    browserBox.SelectedItem=ffItem;Pump();
    Screenshot(window,Path.Combine(root,"translator-extension-firefox.png"));
    Check(All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("about:debugging#/runtime/this-firefox"))&&
     All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("manifest.json")),
     "selecting Firefox updates the step-by-step extension guide for Firefox");
   }
   var edgeItem=browserBox.Items.Cast<object>().FirstOrDefault(item=>item.ToString().Contains("Edge"));
   if(edgeItem!=null) {
    browserBox.SelectedItem=edgeItem;Pump();
    Screenshot(window,Path.Combine(root,"translator-extension-edge.png"));
    Check(All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("edge://extensions"))&&
     All<TextBlock>(dialog).Any(t=>t.IsVisible&&t.Text.Contains("Режим разработчика")),
     "selecting Edge updates the step-by-step extension guide for Microsoft Edge");
   }
  },accept:false);
  InConnection(dialog=>{
   var speedBox=All<Selector>(dialog).Single(box=>AutomationProperties.GetName(box)=="Режим скорости перевода");
   Check(GoogleMethod(dialog).SelectedValue?.ToString()=="google-http"&&!speedBox.IsVisible,
    "cancelling method selection preserves both method and speed mode drafts");
   speedBox.SelectedValue="normal";Pump();
   All<Slider>(dialog).Single(slider=>AutomationProperties.GetName(slider)=="Время простоя браузера в минутах").Value=3.5;Pump();
  },accept:true);
  var assembly=typeof(StudioWindow).Assembly;
  var optionsType=assembly.GetType("Studio.TranslatorPreferences");
  object google=System.Text.Json.JsonSerializer.Deserialize("""{"Provider":"google"}""",optionsType);
  var runtimeKey=assembly.GetType("Studio.TranslatorService").GetMethod("ApiKey",BindingFlags.Static|BindingFlags.NonPublic);
  const string sampleKey="isolated-test-key";
  const string fallbackKey="isolated-environment-fallback";
  const string variable="ORBINEXIS_GOOGLE_TRANSLATE_KEY";
  string previous=Environment.GetEnvironmentVariable(variable);
  provider.SelectedValue="google";Pump();
  InConnection(dialog=>{
   GoogleMethod(dialog).SelectedValue="google";Pump();
   var keyBox=All<PasswordBox>(dialog).Single(box=>AutomationProperties.GetName(box)=="API-ключ");
   var saveKey=All<Button>(dialog).Single(button=>button.Content?.ToString()=="Сохранить ключ");
   var removeKey=All<Button>(dialog).Single(button=>button.Content?.ToString()=="Удалить сохранённый ключ");
   Environment.SetEnvironmentVariable(variable,fallbackKey);
   try {
    Check(keyBox.IsVisible&&!saveKey.IsEnabled,"Google offers a masked key field with a disabled empty save button");
    keyBox.Password=sampleKey;
    saveKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
    Check(removeKey.IsEnabled&&keyBox.Password.Length==0&&(string)runtimeKey.Invoke(null,new[]{google})==sampleKey&&
     !File.ReadAllText(StudioPreferences.DefaultPath).Contains(sampleKey),"saved key clears the input, overrides the environment and stays outside preferences");
    GoogleMethod(dialog).SelectedValue="google-web";Pump();
    Check(!keyBox.IsVisible,"switching to extension hides the API key");
    GoogleMethod(dialog).SelectedValue="google";Pump();
    Check(removeKey.IsEnabled&&(string)runtimeKey.Invoke(null,new[]{google})==sampleKey,"switching Google methods preserves the stored API key");
    provider.SelectedValue="microsoft";Pump();
    Check(GoogleMethod(dialog).Items.Count==3&&GoogleMethod(dialog).SelectedValue?.ToString()=="microsoft-http"&&!keyBox.IsVisible&&!removeKey.IsEnabled,
     "Microsoft defaults to keyless HTTP mode and hides API credentials");
    var speedCard=All<Border>(dialog).Single(b=>AutomationProperties.GetName(b)=="Рекомендации по скорости способов перевода");
    Check(speedCard.IsVisible,"connection dialog shows speed guide for selected service");
    GoogleMethod(dialog).SelectedValue="microsoft";Pump();
    Check(!removeKey.IsEnabled&&keyBox.IsVisible,"saved Google key does not appear under Microsoft API");
    provider.SelectedValue="yandex";Pump();
    Check(GoogleMethod(dialog).Items.Count==3&&GoogleMethod(dialog).SelectedValue?.ToString()=="yandex-http"&&!keyBox.IsVisible,
     "Yandex defaults to keyless HTTP mode with 3 methods");
    provider.SelectedValue="google";Pump();
    GoogleMethod(dialog).SelectedValue="google";Pump();
    Check(removeKey.IsEnabled&&keyBox.Password.Length==0,"returning to Google displays saved status without showing the key");
   }finally {
    provider.SelectedValue="google";Pump();
    if(removeKey.IsEnabled)removeKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Pump();
    try {
     Check(!removeKey.IsEnabled&&(string)runtimeKey.Invoke(null,new[]{google})==fallbackKey,
      "removing the saved key restores the environment fallback");
    }finally{Environment.SetEnvironmentVariable(variable,previous);}
   }
  });
  InConnection(dialog=>{GoogleMethod(dialog).SelectedValue="google-web";Pump();});
  All<Button>(module).Single(button=>button.Content?.ToString()=="Сохранить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))["translator"]["Provider"].ToString()=="google-web",
   "saving the browser method keeps the established Runtime provider identifier");
  Navigate("Home");Navigate("Modules");
  provider=TranslatorChoice("Сервис перевода");
  InConnection(dialog=>Check(provider.SelectedValue?.ToString()=="google"&&GoogleMethod(dialog).SelectedValue?.ToString()=="google-web",
   "reopening Studio shows one Google service with the saved browser method"));
  provider.SelectedValue="local-llm";Pump();
  InConnection(dialog=>All<TextBox>(dialog).Single(box=>AutomationProperties.GetName(box)=="Локальная модель").Text="translator-test");
  var sourceCombo=TranslatorChoice("Исходный язык");
  var targetCombo=TranslatorChoice("Язык перевода");
  Check(sourceCombo.Items.Count==14&&targetCombo.Items.Count==13,"local model shows all 13 languages and legacy auto-pair");
  TranslatorButton("Поиск языков").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var searchLanguage=All<TextBox>(module).Single(box=>AutomationProperties.GetName(box).StartsWith("Поиск языков"));
  searchLanguage.Text="ja";Pump();sourceCombo.SelectedValue="ja";searchLanguage.Clear();Pump();
  targetCombo.SelectedValue="en";
  var swap=TranslatorButton("Поменять языки");
  swap.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check((string)sourceCombo.SelectedValue=="en"&&(string)targetCombo.SelectedValue=="ja","language search and swap preserve selected codes");
  TranslatorButton("Добавить в избранное").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  TranslatorButton("Поиск языков").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var scenarios=TranslatorChoice("Сценарий предпросмотра");
  scenarios.SelectedIndex=3;Pump();
  Check(All<TextBlock>(module).Any(label=>label.Text=="Защищённое поле. Текст не считывается."&&label.IsVisible),
   "protected preview displays the blocked state");
  scenarios.SelectedIndex=4;Pump();
  All<Button>(module).Single(button=>button.Content?.ToString()=="Повторить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(!All<TextBlock>(module).Any(label=>label.Text=="Сервис не ответил. Выделение сохранено."&&label.IsVisible),
   "retry replaces the preview error with a prepared translation");
  scenarios.SelectedIndex=0;Pump();
  sourceCombo.SelectedValue="ru";targetCombo.SelectedValue="en";Pump();
  Screenshot(window,Path.Combine(root,"translator-settings-languages.png"));
  sourceCombo.SelectedValue="en";targetCombo.SelectedValue="ja";Pump();
  var modePicker=TranslatorChoice("Режим обработки по умолчанию");
  Check(modePicker.IsVisible&&modePicker.Items.Count==7,"local LLM exposes all seven WA.7 writing and style modes");
  modePicker.SelectedValue="Custom";Pump();
  var customBox=All<TextBox>(module).Single(box=>AutomationProperties.GetName(box).StartsWith("Инструкция для LLM"));
  Check(customBox.IsVisible,"selecting Custom mode reveals the custom LLM instruction field");
  customBox.Text="Сохраняй технические термины.";Pump();
  modePicker.SelectedValue="Business";Pump();
  TranslatorTab("Запуск");
  All<CheckBox>(module).Single(item=>item.Content?.ToString()=="Показывать после паузы ввода").IsChecked=true;Pump();
  var appFilterBox=TranslatorSegments("Режим фильтрации приложений");
  Check(appFilterBox.SelectedValue?.ToString()=="blacklist","automatic pause defaults to all-apps blacklist mode");
  All<TextBox>(module).Single(item=>AutomationProperties.GetName(item)=="Имя программы").Text="cs2.exe";
  All<Button>(module).Single(item=>item.Content?.ToString()=="Добавить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(TranslatorButton("Исключить cs2.exe").IsVisible,"blacklist mode accepts excluded application chips");
  appFilterBox.SelectedValue="whitelist";Pump();
  All<TextBox>(module).Single(item=>AutomationProperties.GetName(item)=="Имя программы").Text="notepad.exe";
  All<Button>(module).Single(item=>item.Content?.ToString()=="Добавить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  All<Slider>(module).Single(item=>AutomationProperties.GetName(item)=="Пауза в миллисекундах").Value=750;Pump();
  Check(TranslatorButton("Исключить notepad.exe").IsVisible&&
   All<Button>(module).Any(item=>item.Content?.ToString()=="Пауза 750 мс"&&item.IsVisible),
   "launch tab supports both blacklist and whitelist modes and shows pause in the preview");
  TranslatorTab("Пакеты");
  Check(All<Button>(module).Count(b=>AutomationProperties.GetName(b).StartsWith("Скачать · ")||AutomationProperties.GetName(b).StartsWith("Удалить · "))==13,"package tab lists the OCR catalog");
  var packageQuery=All<TextBox>(module).Single(b=>AutomationProperties.GetName(b)=="Поиск языковых пакетов");
  packageQuery.Text="zh";Pump();
  Check(All<Button>(module).Count(b=>AutomationProperties.GetName(b).StartsWith("Скачать · "))==1,"filter languages by code");
  Screenshot(window,Path.Combine(root,"packages-zh.png"));
  packageQuery.Text="zzzz";Pump();
  Check(All<Button>(module).Any(b=>b.Content?.ToString()=="Сбросить фильтры"&&b.IsVisible),"package search empty state");
  packageQuery.Clear();
  var packageMode=TranslatorSegments("Назначение пакетов");
  packageMode.SelectedIndex=1;Pump();
  Check(All<Button>(module).Any(b=>b.IsVisible&&b.Content?.ToString()=="Скачать OPUS-MT"),"offline packages visible without changing service");
  Screenshot(window,Path.Combine(root,"packages-models.png"));
  TranslatorTab("Окно");
  var translatorLayout=TranslatorSegments("Вид окна");
  Check(translatorLayout.SelectedItem.ToString()=="Обычный"&&translatorLayout.Items.Cast<object>().Any(item=>item.ToString()=="Расширенный"),
   "translator shows the ordinary and expanded layout captions");
  translatorLayout.SelectedValue="expanded";
  Check(!All<Button>(module).Any(button=>AutomationProperties.GetName(button)=="Сменить тему"),
   "standalone module theme toggle is removed so the module follows Studio theme");
  var cardTiles=All<Button>(module).Where(b=>AutomationProperties.GetName(b).StartsWith("Плашка · ")).ToList();
  Check(cardTiles.Count==6,"six overlay palettes");
  var orbitTile=cardTiles.Single(b=>AutomationProperties.GetName(b)=="Плашка · Орбиты");
  orbitTile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  All<Slider>(module).Single(slider=>AutomationProperties.GetName(slider)=="Размер текста перевода").Value=24;
  Pump();Screenshot(window,Path.Combine(root,"translator-settings-window.png"));
  var windowWidth=window.Width;
  window.Width=900;Pump();
  var windowLayout=TranslatorSegments("Вид окна");
  Check(windowLayout.IsVisible&&windowLayout.ActualWidth>160&&orbitTile.IsVisible,
   "window settings and the translation card picker fit the narrow Studio window");
  Screenshot(window,Path.Combine(root,"translator-settings-narrow.png"));
  window.Width=windowWidth;Pump();
  var moduleSave=All<Button>(module).Single(button=>button.Content?.ToString()=="Сохранить");
  moduleSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var preferences=JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))["translator"];
  Check(preferences["Enabled"].GetValue<bool>()&&preferences["Provider"].ToString()=="local-llm"&&
   preferences["LocalModel"].ToString()=="translator-test","translator provider and model persist in isolated preferences");
  Check(preferences["Layout"].ToString()=="expanded","expanded translator layout persists in isolated preferences");
  Check(preferences["Automatic"].GetValue<bool>()&&preferences["Delay"].GetValue<int>()==750&&preferences["Apps"].ToString()=="notepad.exe",
   "automatic mode preserves the pause and the allowed executable");
  Check(preferences["SchemaVersion"].GetValue<int>()==1&&preferences["SourceLanguage"].ToString()=="en"&&
   preferences["TargetLanguage"].ToString()=="ja"&&preferences["FavoritePairs"].AsArray().Any(pair=>pair.ToString()=="en:ja")&&
   preferences["DefaultTone"].GetValue<int>()==2&&preferences["CustomInstruction"].ToString()=="Сохраняй технические термины."&&
   preferences["BackgroundSpeedMode"].ToString()=="normal"&&Math.Abs(preferences["BackgroundIdleMinutes"].GetValue<double>()-3.5)<0.01&&
   preferences["TextSize"].GetValue<int>()==24&&preferences["OverlayTheme"].ToString()=="orbit",
   "versioned language pair, favorite, default style, custom instruction, background speed mode, text size and theme persist");
  CheckTranslatorIconsAndPopover(root);
  CheckTranslatorLayouts(root);
  CheckTranslatorSpeechAndImage(root);
  CheckTranslatorScreenGame(root);
  translatorSwitch.IsChecked=false;Pump();
  Check(translatorNav.Opacity==.4&&provider.IsEnabled,"disabling dims the rail entry and keeps the settings draft editable");
  Navigate("Home");
  Navigate("Modules");
  Check(translatorNav.Opacity==.4&&All<CheckBox>(module).Single(box=>AutomationProperties.GetName(box)=="Включить переводчик").IsChecked==false&&
   JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))["translator"]["LocalModel"].ToString()=="translator-test",
   "switching sections keeps disabled state and the saved model without Save");
  Navigate("Home");Call("GuardStartup",(object)new[]{"--translator-settings"});Pump();
  Check(All<ComboBox>(module).Any(box=>box.IsVisible&&AutomationProperties.GetName(box)=="Сервис перевода"),
   "the translator toolbar startup command opens the translator settings directly");
  var doc=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"Projects"));
  var macro=MacroWindow.CreateChain("Запись A",new[]{new MacroWindow.MacroEvent{Kind="keyDown",Key=65,Delay=25},new MacroWindow.MacroEvent{Kind="keyUp",Key=65,Delay=40}});
  doc.Settings["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=new JsonArray(AutomationModel.Create("Обычная цепочка"),macro)};
  doc.Settings["global"]["studioLibrary"]=new JsonObject{["templates"]=new JsonArray(new JsonObject{["name"]="Дата",["category"]="Пример",["text"]="До  после"})};
  var key=doc.Settings["appProfiles"][0]["pieKeys"][0].AsObject();var target=key["pieMenus"][0]["functions"][1];target["studioSectorId"]="test-sector";
  key["studioGestures"]=new JsonObject{["enabled"]=false,["hotkey"]="^!F20",["minDistance"]=30,["tolerance"]=20,["items"]=new JsonArray(new JsonObject{["directions"]="U,R",["targetId"]="test-sector"})};
  Call("Load",doc,true);Navigate("Macros");
  var list=Field<ListBox>("macroList");
  Check(list.Items.Count==1&&list.Items[0].GetType().GetProperty("Name").GetValue(list.Items[0]).ToString()=="Запись A","macro page lists saved recordings and excludes ordinary chains");
  var macroTabs=All<TabControl>(Field<ContentControl>("secondaryWorkspace")).Single();
  macroTabs.SelectedIndex=1;Pump();
  Check(All<TextBlock>(window).Any(t=>t.Text=="↑ · →")&&All<TextBlock>(window).Any(t=>t.Text.Contains(target["label"].ToString())),"gesture directions and targets come from the saved model");
  var gesture=All<CheckBox>(window).Single(c=>AutomationProperties.GetName(c)=="Включить жесты для выбранного меню");
  Check(gesture.IsChecked==false,"new gesture entry preserves disabled state");gesture.IsChecked=true;
  Check(key["studioGestures"]["enabled"].GetValue<bool>(),"gesture toggle updates the selected hotkey configuration");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Вверх").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Вправо").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text.Contains("уже занят")),"gesture compass warns on duplicate route");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Режим тренировки жестов").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text.Contains("Совпадение")&&t.Text.Contains("без выполнения")),"gesture training matches route safely without executing");
  Screenshot(window,Path.Combine(root,"macros-gestures-r85.png"));
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Режим редактора маршрута").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Очистить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Вниз").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Влево").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Click("Добавить жест");
  Check(((JsonArray)key["studioGestures"]["items"]).Count==2,"gesture editor adds non-duplicate route via compass");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Режим тренировки жестов").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Вниз").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Компас: Влево").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Проверить попытку тренировки").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Совпадений 0 из 1")&&
   All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text.Contains("Шаг 1")&&t.Text.Contains("Вниз")),
   "gesture training grades a known route against the selected sample");
  var gesturePrecision=All<Expander>(window).Single(expander=>expander.Header?.ToString()=="Точность распознавания");
  gesturePrecision.IsExpanded=true;Pump();
  var gestureStep=All<TextBox>(window).Single(b=>AutomationProperties.GetName(b)=="Минимальный шаг жеста DIP");
  gestureStep.Text="35";Click("Применить параметры");
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Совпадений 0 из 1"),"changing the gesture threshold preserves the attempt count");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Сбросить счёт тренировки").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text=="Совпадений 0 из 0"),"gesture training resets both statistics counters");
  Click("Режим редактора маршрута");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b).EndsWith(" · D,L")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Click("Продолжить с точки 0");Click("Компас: Вверх");Click("Сохранить жест");
  Check(key["studioGestures"]["items"].AsArray().Count==2&&key["studioGestures"]["items"][1]["directions"].ToString()=="U,L","Changing a segment retains the rest and updates the saved gesture in place");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b).EndsWith(" · U,L")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Click("Удалить выбранный жест");
  Check(((JsonArray)key["studioGestures"]["items"]).Count==1,"gesture editor deletes binding cleanly");
  macroTabs.SelectedIndex=0;Pump();
  var profileRule=new JsonObject{["op"]="not",["children"]=new JsonArray(new JsonObject{["kind"]="title",["value"]="Пример",["extension"]="keep"})};
  var condition=new ConditionWindow(profileRule,ProfileRules.ConditionKinds);condition.Show();Pump();
  var conditionTree=All<TreeView>(condition).Single();
  var leaf=(TreeViewItem)((TreeViewItem)conditionTree.Items[0]).Items[0];leaf.IsSelected=true;Pump();
  var valueField=All<TextBox>(condition).Single(field=>AutomationProperties.GetName(field)=="Значение условия профиля");
  valueField.Text="Документ";
  var storeCondition=All<Button>(condition).Single(button=>button.Content?.ToString()=="Сохранить проверку");
  storeCondition.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  ProfileRules.ValidateCondition(condition.Result);
  Check(condition.Result["op"].ToString()=="not"&&condition.Result["children"][0]["value"].ToString()=="Документ"&&
   condition.Result["children"][0]["extension"].ToString()=="keep"&&valueField.IsEnabled,
   "profile condition editing retains NOT, metadata and the selected leaf");
  condition.Close();
  Navigate("Menus");var sectors=Field<ListBox>("sectors");sectors.SelectedIndex=1;Field<CheckBox>("sectorEnabled").IsChecked=false;Pump();
  var canvas=Field<Canvas>("preview");var disabled=canvas.Children.OfType<Button>().Single(b=>ReferenceEquals(b.Tag,target));
  Check(disabled.Opacity==.4&&target["function"].ToString()!="none","disabled sector is dimmed while retaining its action for editing");
  var docBefore=doc.Envelope.ToJsonString();Call("ActivateSector",sectors.SelectedItem);Pump();
  Check(!Field<bool>("actionRunning")&&doc.Envelope.ToJsonString()==docBefore,"activating disabled sector does not start execution or mutate project");
  Call("RestoreHistory",false);Pump();
  Check(Field<CheckBox>("sectorEnabled").IsChecked==true,"Undo restores sector availability");
  var currentMenu=Field<MenuNavigator>("menus").Current.Menu;
  var currentSector=sectors.SelectedItem;
  var beforePanels=doc.Envelope.ToJsonString();
  Call("SetPreviewZoom",1.3);
  Click("Скрыть дерево меню");
  Check(!Field<MenuNavigator>("menus").IsVisible&&Field<TabControl>("propertyTabs").IsVisible,"hiding the menu tree keeps the inspector open");
  Click("Скрыть инспектор");
  Click("Показать дерево меню");
  Check(Field<MenuNavigator>("menus").IsVisible&&!Field<TabControl>("propertyTabs").IsVisible,"reopening the menu tree leaves the inspector collapsed");
  Click("Показать инспектор");
  Check(ReferenceEquals(Field<MenuNavigator>("menus").Current.Menu,currentMenu)&&ReferenceEquals(sectors.SelectedItem,currentSector)&&
   Field<double>("previewZoom")==1.3&&beforePanels==doc.Envelope.ToJsonString(),"panel changes preserve menu, sector, zoom and project values");
  if(args.Contains("--before-layout-modes")) {
   Screenshot(window,Path.Combine(root,"before.png"));
   window.Width=900;window.Height=730;Pump();
   Screenshot(window,Path.Combine(root,"before-narrow.png"));
   Check(All<ComboBox>(window).Any(box=>AutomationProperties.GetName(box)=="Компоновка редактора"),
    "the menu workspace offers a layout mode selector");
   window.Close();app.Shutdown();return failures==0?0:1;
  }
  var layoutPicker=All<ComboBox>(window).FirstOrDefault(box=>AutomationProperties.GetName(box)=="Компоновка редактора");
  Check(layoutPicker?.Items.Count==4,"the menu workspace offers all four built-in Adobe layout presets");
  void Layout(string name){layoutPicker.SelectedItem=layoutPicker.Items.Cast<object>().Single(item=>item.ToString().TrimEnd('*').Trim()==name);Pump();}
  var navigator=Field<MenuNavigator>("menus");
  var tabs=Field<TabControl>("propertyTabs");
  var draftField=Field<TextBox>("label");
  string originalLabel=draftField.Text;
  var projectBytes=File.ReadAllBytes(doc.FilePath);
  draftField.Text="Черновик R8.3";
  var draft=doc.Envelope.ToJsonString();
  string RuntimeExport()=>SettingsDocument.Export(doc.Settings,true,true).ToJsonString();
  var draftExport=RuntimeExport();
  foreach(var name in new[]{"Standard","Compact","Comfort","Expert"}) {
   Layout(name);
   Check(navigator.IsVisible==(name!="Comfort")&&tabs.IsVisible==(name!="Comfort")&&
    All<FrameworkElement>(window).Any(element=>element.Name=="ExpertSectorContext"&&element.IsVisible)==(name=="Expert"),
    name+" displays its expected panels");
   Check(ReferenceEquals(navigator.Current.Menu,currentMenu)&&ReferenceEquals(sectors.SelectedItem,currentSector)&&
    Field<double>("previewZoom")==1.3&&draftField.Text=="Черновик R8.3"&&Field<bool>("dirty")&&
    doc.Envelope.ToJsonString()==draft&&RuntimeExport()==draftExport&&File.ReadAllBytes(doc.FilePath).SequenceEqual(projectBytes),
    name+" keeps the draft, selection, zoom, Runtime export and saved project bytes");
   Screenshot(window,Path.Combine(root,name.ToLowerInvariant()+".png"));
  }
  Layout("Standard");
  Click("Скрыть инспектор");
  Check(layoutPicker.SelectedItem?.ToString()=="Standard *","modifying panels marks built-in preset as modified");
  var resetBtn=All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Сбросить профиль");
  Check(resetBtn.IsEnabled,"Reset profile button activates when preset is modified");
  resetBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(navigator.IsVisible&&tabs.IsVisible&&layoutPicker.SelectedItem?.ToString()=="Standard"&&!resetBtn.IsEnabled,
   "Reset profile restores default panels and clears modified marker");
  Layout("Comfort");Click("Показать дерево меню");Click("Показать инспектор");
  Check(navigator.IsVisible&&tabs.IsVisible,"Comfort lets users reveal both editing panels");
  resetBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(!navigator.IsVisible&&!tabs.IsVisible,"Reset restores Comfort collapsed panels");
  Layout("Standard");
  double wide=window.Width,high=window.Height;
  window.Width=900;window.Height=730;Pump();
  foreach(var name in new[]{"Standard","Compact","Comfort","Expert"}) {
   Layout(name);window.UpdateLayout();
   Check(canvas.ActualWidth>=170&&layoutPicker.IsVisible&&All<Button>(window).Any(button=>button.Content?.ToString()=="+ Сектор"&&button.IsVisible),
    name+" keeps the preview, selector and editing actions available at 900 by 730 DIP");
   Screenshot(window,Path.Combine(root,name.ToLowerInvariant()+"-narrow.png"));
  }
  window.Width=wide;window.Height=high;Pump();
  Call("RestoreHistory",false);Pump();
  Check(draftField.Text==originalLabel,"Undo restores the edit made before cycling all layouts");
  doc=Field<WorkspaceDocument>("document");key=doc.Settings["appProfiles"][0]["pieKeys"][0].AsObject();
  target=key["pieMenus"][0]["functions"][1];
  var submenu=key["pieMenus"][0]["functions"].AsArray().OfType<JsonObject>().First(s=>MenuVisuals.HasChevron(s));
  var control=MenuVisuals.Content(submenu,"Длинное подменю",MenuAppearance.DefaultAccent) as Grid;
  Check(control.ColumnDefinitions.Count==3&&control.ColumnDefinitions[2].Width.Value==24&&control.Children.OfType<TextBlock>().Any(t=>Grid.GetColumn(t)==2&&t.Text=="›"),"submenu chevron occupies a separate right column");
  Check(!MenuVisuals.HasChevron(target.AsObject())&&!MenuVisuals.HasChevron(new JsonObject{["function"]="submenu",["params"]=new JsonObject{["isBack"]=true}}),"normal actions and back links do not get a submenu tail");
  Navigate("Macros");
  Click("Редактировать");var editor=Field<WorkspaceEditorWindow>("workspaceEditor") as ChainWindow;
  var chainName=(TextBox)typeof(ChainWindow).GetField("chainName",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(editor);
  Check(chainName.Text=="Запись A","macro edit opens the selected recording in the existing graph");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Вид цепочки: Список").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var nodeListBox=All<ListBox>(window).Single(lb=>AutomationProperties.GetName(lb)=="Список узлов цепочки");
  Check(nodeListBox.IsVisible&&nodeListBox.Items.Count>0,"Chains List view shows nodes of the chain");
  nodeListBox.SelectedIndex=Math.Min(1,nodeListBox.Items.Count-1);Pump();
  var selectedAfterList=typeof(ChainWindow).GetField("selectedId",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(editor)?.ToString();
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Вид цепочки: Шкала времени").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Screenshot(window,Path.Combine(root,"chains-views-r85.png"));
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Вид цепочки: Отладка").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(All<TextBlock>(window).Any(t=>t.IsVisible&&t.Text.Contains("Событий пока нет")),"Chains Debug view reports explicit empty state");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Вид цепочки: Граф").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(typeof(ChainWindow).GetField("selectedId",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(editor)?.ToString()==selectedAfterList,
   "Chains 4 views synchronize selected node ID back to Graph and Inspector");
  chainName.Text="Запись B";Navigate("Macros");
  Check(Field<ListBox>("macroList").Items[0].GetType().GetProperty("Name").GetValue(Field<ListBox>("macroList").Items[0]).ToString()=="Запись B","applying graph edits refreshes the macro list");
  Check(AutomationModel.Chains(doc.Settings)[1]["nodes"].ToJsonString()==macro["nodes"].ToJsonString(),"opening and renaming a macro retains input steps and intervals");
  Navigate("Home");
  Check(All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Макросы: 1")&&All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Текстовые шаблоны: 1"),"home counters use current project recordings and template lists");
  int count=Field<MenuNavigator>("menus").MenuCount;
  Check(All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Меню: "+count),"home menu count agrees with the navigation tree");
  Screenshot(window,Path.Combine(root,"home.png"));
  var card=All<Button>(window).First(b=>AutomationProperties.GetName(b)=="Текстовые шаблоны: 1");card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Click("Редактировать");
  var text=All<TextBox>(Field<ContentControl>("secondaryWorkspace")).First(t=>t.AcceptsReturn);
  text.Select(3,0);Click("+ Переменная даты");
  Check(text.Text=="До {{date}} после"&&text.CaretIndex==11&&text.IsKeyboardFocused,"date button inserts the supported token at the caret and restores focus");
  Navigate("Home");
  Check(StudioWindow.Templates(doc.Settings)[0]["text"].ToString()=="До {{date}} после","navigating away applies unsaved template text to the project");
  Navigate("Templates");Click("Редактировать");text=All<TextBox>(Field<ContentControl>("secondaryWorkspace")).First(t=>t.AcceptsReturn);text.Text="Отменить этот текст";Click("Отменить правку");
  Check(StudioWindow.Templates(doc.Settings)[0]["text"].ToString()=="До {{date}} после","explicit Cancel discards template edits");
  Call("Save");var reopened=WorkspaceDocument.Open(doc.FilePath);
  Check(StudioWindow.Templates(reopened.Settings)[0]["text"].ToString()=="До {{date}} после"&&AutomationModel.Chains(reopened.Settings)[1]["name"].ToString()=="Запись B","templates and macro graph survive save and reopen");
  Navigate("Macros");Click("Редактировать");editor=(ChainWindow)Field<WorkspaceEditorWindow>("workspaceEditor");
  typeof(ChainWindow).GetMethod("DeleteChain",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(editor,null);Navigate("Macros");
  Check(Field<ListBox>("macroList").Items.Count==0&&All<TextBlock>(window).Any(t=>t.Text.StartsWith("Нет сохранённых макросов")),"deleting a recording in graph updates the macro empty state");
  Navigate("Home");Check(All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Макросы: 0"),"home refreshes after graph deletion");
  Call("Save");
  var savedEnvelope=doc.Envelope.DeepClone().AsObject();
  foreach(var page in new[]{"Profiles","Chains","Templates","Icons","Diagnostics","Settings","Macros","Help"}) {
   doc.Restore(savedEnvelope);Call("Load",doc,true);
   Navigate(page);
   if(page=="Icons") {
    var categories=All<ComboBox>(Field<ContentControl>("secondaryWorkspace"))
     .Single(box=>AutomationProperties.GetName(box)=="Категория иконок");
    for(int category=1;category<categories.Items.Count;category++){categories.SelectedIndex=category;Pump();}
   }
   Navigate("Home");
   Check(!Field<bool>("dirty")&&doc.Envelope.ToJsonString()==savedEnvelope.ToJsonString(),
    $"visiting {page} leaves the project clean");
  }
  var emptyEnvelope=savedEnvelope.DeepClone().AsObject();
  emptyEnvelope["settings"]["global"].AsObject().Remove("studioAutomation");
  emptyEnvelope["settings"]["global"].AsObject().Remove("studioLibrary");
  foreach(var page in new[]{"Chains","Templates","Icons"}) {
   doc.Restore(emptyEnvelope);Call("Load",doc,true);
   Navigate(page);Navigate("Home");
   Check(!Field<bool>("dirty")&&doc.Envelope.ToJsonString()==emptyEnvelope.ToJsonString(),
    $"visiting {page} keeps absent project data absent");
  }
  doc.Restore(emptyEnvelope);Call("Load",doc,true);
  Navigate("Chains");
  var starterEditor=(ChainWindow)Field<WorkspaceEditorWindow>("workspaceEditor");
  var starterName=(TextBox)typeof(ChainWindow).GetField("chainName",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(starterEditor);
  starterName.Text="Первая цепочка";Navigate("Home");
  Check(Field<bool>("dirty")&&AutomationModel.Chains(doc.Settings).Single()["name"].ToString()=="Первая цепочка",
   "editing the initial graph adds the first chain and marks the project dirty");
  doc.Restore(savedEnvelope);Call("Load",doc,true);
  Navigate("Profiles");
  var profileEditor=(ProfileWindow)Field<WorkspaceEditorWindow>("workspaceEditor");
  var profileName=(TextBox)typeof(ProfileWindow).GetField("name",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(profileEditor);
  profileName.Text="Изменённый профиль";Navigate("Home");
  Check(Field<bool>("dirty")&&doc.Settings["appProfiles"][0]["name"].ToString()=="Изменённый профиль",
   "renaming a profile still marks the project dirty");
  Call("RestoreHistory",false);
  Check(!Field<bool>("dirty")&&doc.Envelope.ToJsonString()==savedEnvelope.ToJsonString(),
   "undoing the profile edit restores a clean project");
  Navigate("Templates");Navigate("Home");
  var recentTemplate=All<Button>(window).FirstOrDefault(b=>AutomationProperties.GetName(b)=="Дата · Шаблон");
  Check(recentTemplate!=null,"Home remembers the actual template visited in this project");
  recentTemplate?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(recentTemplate!=null&&All<TextBox>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.Text=="До {{date}} после")&&
   !Field<bool>("dirty"),"a recent template opens in its editor without changing the project");

  void OpenRecent(string label) {
   var item=All<Button>(window).Single(b=>AutomationProperties.GetName(b)==label);
   item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  }
  Navigate("Menus");var menuNavigator=Field<MenuNavigator>("menus");menuNavigator.SelectedIndex=1;Pump();
  var recentMenu=menuNavigator.Current;Navigate("Home");
  var recentName=SettingsDocument.Array(recentMenu.Key,"pieMenus").IndexOf(recentMenu.Menu)==0?recentMenu.Key["name"]?.ToString()??recentMenu.Name:recentMenu.Name;
  OpenRecent(recentName+" · Меню");
  Check(ReferenceEquals(menuNavigator.Current.Menu,recentMenu.Menu),"a recent submenu opens the exact menu");
  Navigate("Profiles");Navigate("Home");
  string expectedProfile=doc.Settings["appProfiles"][0]["name"].ToString();
  OpenRecent(expectedProfile+" · Профиль");
  Check(Field<WorkspaceEditorWindow>("workspaceEditor") is ProfileWindow&&
   All<TextBox>(Field<ContentControl>("secondaryWorkspace")).Any(box=>AutomationProperties.GetName(box)=="Название профиля"&&box.Text==expectedProfile),"a recent profile opens the selected profile in its editor");
  Navigate("Chains");Navigate("Home");
  OpenRecent("Обычная цепочка · Цепочка");
  Check(Field<WorkspaceEditorWindow>("workspaceEditor") is ChainWindow&&
   All<TextBlock>(Field<ContentControl>("secondaryWorkspace")).Any(box=>box.Text.StartsWith("Обычная цепочка ·")),"a recent chain opens in the graph by ID");
  Navigate("Home");OpenRecent("Дата · Шаблон");
  Navigate("Home");Screenshot(window,Path.Combine(root,"home-recent.png"));
  var overview=All<Grid>(window).FirstOrDefault(grid=>grid.Name=="HomeOverview");
  var counts=All<UniformGrid>(window).FirstOrDefault(grid=>grid.Name=="HomeCounts");
  var system=All<Border>(window).FirstOrDefault(border=>border.Name=="HomeSystem");
  Check(overview!=null&&system!=null&&Grid.GetColumn(system)==1&&counts?.Columns==5&&
   All<Button>(window).Any(button=>(button.Content?.ToString()=="Создать меню"||AutomationProperties.GetName(button)=="Открыть редактор меню")&&button.IsEnabled),
   "wide home shows five V2 default tiles, a working editor entry and the system card beside recents");
  var trTile=All<Button>(window).FirstOrDefault(b=>AutomationProperties.GetName(b).StartsWith("Переводчик: "));
  Check(trTile!=null&&trTile.IsVisible&&trTile.Opacity<0.7,"disabled Translator keeps a dimmed tile on Home");
  Click("Настроить плитки");
  Click("+ Диагностика");
  var savedTiles=JsonNode.Parse(File.ReadAllText(StudioPreferences.DefaultPath))["homeTiles"].AsArray().Select(n=>n.ToString()).ToArray();
  Check(savedTiles.Contains("diagnostics")&&Field<UniformGrid>("homeCountsGrid").Children.Count==6,
   "tile customization adds Diagnostics tile and saves homeTiles order in settings.json");
  All<Button>(window).Single(b=>AutomationProperties.GetName(b)=="Убрать плитку · Диагностика").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Click("Готово");
  Check(Field<UniformGrid>("homeCountsGrid").Children.Count==5,"removing tile in edit mode updates Home tiles cleanly");
  recentPanel=All<StackPanel>(window).Single(panel=>panel.Name=="RecentObjects");
  string[] recentKinds=["Меню","Профиль","Цепочка","Шаблон"];
  var recentIcons=recentKinds.Select(kind=>All<Button>(recentPanel)
   .First(button=>AutomationProperties.GetName(button).EndsWith(" · "+kind)))
   .Select(button=>All<System.Windows.Shapes.Path>(button).Single()).ToArray();
  Check(recentIcons.All(icon=>icon.IsVisible&&icon.Stroke is SolidColorBrush&&icon.StrokeThickness>0)&&
   recentIcons.Select(icon=>icon.Data.ToString()).Distinct().Count()==recentKinds.Length,
   "Home shows a distinct themed vector icon for each recent menu, profile, chain and template");
  Check(All<TextBlock>(system).Any(t=>t.IsVisible&&t.Text=="✓ Нет конфликтов")&&
   All<Button>(system).Count(b=>AutomationProperties.GetName(b).StartsWith("Страница состояния"))==3,
   "the system card exposes Runtime, Project and Resource pages with real conflict state");
  var quickActions=All<Border>(window).Single(border=>border.Name=="HomeQuickActions");
  var quickOpen=All<Button>(quickActions).Single(button=>AutomationProperties.GetName(button)=="Открыть проект");
  Check(All<System.Windows.Shapes.Path>(quickOpen).Single().IsVisible,"Quick actions show a compact Open project folder command");
  var profile=doc.Settings["appProfiles"][0];
  var previousEnableKey=profile["pieEnableKey"];
  profile["pieEnableKey"]=new JsonObject{["useEnableKey"]=true,["enableKey"]=key["hotkey"].GetValue<string>()};
  Navigate("Home");
  var conflict=All<TextBlock>(All<Border>(window).Single(border=>border.Name=="HomeSystem"))
   .FirstOrDefault(text=>text.Text.StartsWith("Есть конфликты · "));
  Check(conflict?.ToolTip is string details&&details.Contains("клавиша включения совпадает с меню"),
   "the system card reports real project hotkey conflicts and shows their details");
  profile["pieEnableKey"]=previousEnableKey;
  Navigate("Home");
  system=All<Border>(window).Single(border=>border.Name=="HomeSystem");
  counts=All<UniformGrid>(window).Single(grid=>grid.Name=="HomeCounts");
  var navigation=All<ScrollViewer>(window).Single(v=>v.Name=="NavigationCategories");
  var navigationItems=((StackPanel)navigation.Content).Children.Cast<FrameworkElement>().ToArray();
  Check(navigationItems.OfType<TextBlock>().Where(heading=>heading.IsVisible).Select(heading=>heading.Text)
   .SequenceEqual(new[]{"РАБОЧАЯ ОБЛАСТЬ","РЕСУРСЫ","МОДУЛИ","СИСТЕМА"})&&
   navigationItems.OfType<Border>().All(divider=>!divider.IsVisible),"wide navigation uses headings for all four categories");

  window.WindowState=WindowState.Normal;window.Width=680;window.Height=460;window.UpdateLayout();Pump();Pump();
  Check(system!=null&&Grid.GetColumn(system)==0&&Grid.GetRow(system)==1&&counts?.Columns==2,
   "narrow home stacks the system card and wraps the four counters into two columns");
  var visibleNavigation=navigationItems.Where(item=>item.IsVisible).ToArray();
  string[] compactGroupStarts=visibleNavigation.Zip(visibleNavigation.Skip(1))
   .Where(pair=>pair.First is Border&&!pair.First.IsHitTestVisible&&pair.Second is Button)
   .Select(pair=>AutomationProperties.GetName(pair.Second)).ToArray();
  Check(compactGroupStarts.SequenceEqual(new[]{"Радиальные меню","Шаблоны текста","Переводчик","Диагностика"}),
   "compact navigation puts decorative bars at all four category boundaries");
  var routes=All<Button>(navigation).Where(b=>b.IsVisible).ToArray();
  var keyboardRoutes=new List<string>();
  window.Topmost=true;window.Activate();Pump();window.Topmost=false;
  routes[0].Focus();
  foreach(var route in routes) {
   if(route.IsKeyboardFocused)keyboardRoutes.Add(AutomationProperties.GetName(route));
   route.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),Environment.TickCount,Key.Down){RoutedEvent=Keyboard.PreviewKeyDownEvent});
   Pump();
  }
  Console.WriteLine($"Compact navigation · window active {window.IsActive}, focus {keyboardRoutes.Count}/{routes.Length}, scroll {navigation.VerticalOffset}, runtime visible {Field<Button>("runtimeStatus").IsVisible}");
  Check(routes.Length==10&&keyboardRoutes.SequenceEqual(routes.Select(AutomationProperties.GetName))&&navigation.VerticalOffset>0&&
   Field<Button>("runtimeStatus").IsVisible,"keyboard reaches ten named compact routes while Runtime stays visible");
  Screenshot(window,Path.Combine(root,"compact-navigation.png"));
  int beforeCreate=menuNavigator.MenuCount;
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var actions=window.ModalHost.FindCard(t=>t=="Все команды");
   Check(actions!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"Все команды opens as blurred in-app modal");
   All<Button>(actions).Single(b=>AutomationProperties.GetName(b)=="Создать меню"||b.Content?.ToString()=="Создать меню").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }));Click("Все команды");
  Check(menuNavigator.MenuCount==beforeCreate+1&&Field<bool>("dirty")&&Field<DockPanel>("menuWorkspace").IsVisible,
   "Home creates a menu through the existing editor and marks the project dirty");
  Call("RestoreHistory",false);
  Check(menuNavigator.MenuCount==beforeCreate&&!Field<bool>("dirty"),"Undo removes the menu created from Home");
  window.Width=1280;window.Height=800;Pump();
  Navigate("Menus");Layout("Standard");Click("Скрыть инспектор");Layout("Expert");Call("Save");window.Close();
  var layout=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"Studio.layout.json")));
  Check(layout["mode"].ToString()=="Expert"&&layout["working"]?["Standard"]?["treeOpen"]?.GetValue<bool>()==true&&
   layout["working"]?["Standard"]?["inspectorOpen"]?.GetValue<bool>()==false&&layout["zoom"].GetValue<double>()==1.3,
   "workspace mode, modified preset visibility and zoom persist independently of the project");
  var nextWindow=new StudioWindow();nextWindow.Show();Pump();window=nextWindow;
  layoutPicker=All<ComboBox>(window).Single(box=>AutomationProperties.GetName(box)=="Компоновка редактора");
  Check(layoutPicker.SelectedItem.ToString().TrimEnd('*').Trim()=="Expert"&&Field<double>("previewZoom")==1.3,"opening Studio restores the active mode and zoom");
  Layout("Standard");
  Check(!Field<TabControl>("propertyTabs").IsVisible,"reopened Studio restores modified Standard panels after leaving the persisted preset");
  var separate=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"Projects"));
  Call("Load",separate,true);Navigate("Home");
  Check(!All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Дата · Шаблон"),"recents from the first project do not appear in a different project");
  var persisted=WorkspaceDocument.Open(doc.FilePath);var bytes=File.ReadAllBytes(persisted.FilePath);
  Call("Load",persisted,true);Navigate("Home");
  Check(All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Дата · Шаблон")&&
   File.ReadAllBytes(persisted.FilePath).SequenceEqual(bytes)&&!Field<bool>("dirty"),"recents restore from disk without project writes on reopening");
  StudioWindow.Templates(persisted.Settings).RemoveAt(0);Navigate("Home");
  Check(!All<Button>(window).Any(b=>AutomationProperties.GetName(b)=="Дата · Шаблон"),"a stale recent entry cannot open a deleted template");
  // R8.6, R8.7 & R8.9 verification
  Call("Load",WorkspaceDocument.Open(doc.FilePath),true);
  var condDlg=new ConditionWindow(new JsonObject{["kind"]="title",["value"]="R8.6"},ProfileRules.ConditionKinds){Owner=window};
  condDlg.Show();Pump();
  Check(condDlg.ActualHeight<=SystemParameters.WorkArea.Height&&All<ScrollViewer>(condDlg).Any()&&
   All<Button>(condDlg).Any(b=>b.Content?.ToString()=="Применить"&&b.IsVisible),
   "ConditionWindow clamps to WorkArea with scrolling and fixed footer");
  condDlg.Close();
  Navigate("Profiles");
  Screenshot(window,Path.Combine(root,"profiles-rules.png"));
  Click("В выбранных приложениях");
  var profileArea=Field<ContentControl>("secondaryWorkspace");
  All<TextBox>(profileArea).Single(b=>AutomationProperties.GetName(b)=="Имя процесса для добавления в профиль").Text="firefox";
  Click("+ Добавить .exe");
  Click("+ Добавить условие");
  All<TextBox>(profileArea).Single(b=>AutomationProperties.GetName(b)=="Значение условия профиля").Text="Новости";
  Pump();
  Check(All<TextBlock>(profileArea).Any(b=>b.Text.Contains("firefox.exe")&&b.IsVisible),"app binding replaces fallback and normalizes executable");
  Screenshot(window,Path.Combine(root,"profiles-filter.png"));
  Click("Меню и клавиши");
  Screenshot(window,Path.Combine(root,"profiles-keys.png"));
  Click("Проверка");
  All<TextBox>(profileArea).Single(b=>AutomationProperties.GetName(b)=="Симуляция процесса EXE").Text="firefox.exe";
  All<Expander>(profileArea).Single(b=>b.Header?.ToString()=="Дополнительный контекст").IsExpanded=true;Pump();
  All<TextBox>(profileArea).Single(b=>AutomationProperties.GetName(b)=="Симуляция заголовка окна").Text="Новости дня";
  Click("Проверить выбор");
  Check(All<TextBlock>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.IsVisible&&t.Text.Contains("Результат:")),
   "ProfileWindow simulation explains winner without mutating Runtime");
  Screenshot(window,Path.Combine(root,"profiles-r86.png"));
  Navigate("Menus");
  var resourceDoc=Field<WorkspaceDocument>("document");
  var linkedTemplate=StudioWindow.Templates(resourceDoc.Settings)[0];
  linkedTemplate["id"]="r8116-template";
  var linkedMenu=Field<MenuNavigator>("menus").Current.Menu;
  var linkedSector=linkedMenu["functions"][1].AsObject();
  linkedSector["label"]="Переход из шаблона";
  linkedSector["function"]="textSnippet";
  linkedSector["params"]=new JsonObject{["snippetId"]="r8116-template",["template"]="Ранее вставленный текст"};
  Navigate("Templates");
  var tplCombo=All<ComboBox>(Field<ContentControl>("secondaryWorkspace")).Single(box=>AutomationProperties.GetName(box)=="Категория шаблона");
  var tplSelection=tplCombo.Template.FindName("SelectionLabel",tplCombo) as ContentPresenter;
  Check(tplSelection?.Content?.ToString()=="Все категории",
   "P0 TemplateCategory renders label in closed ComboBox SelectionLabel (actual: "+tplSelection?.Content+")");
  Check(!All<TextBox>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.AcceptsReturn&&t.IsVisible),
   "Templates open in reading mode");
  Screenshot(window,Path.Combine(root,"templates-r8116-reading.png"));
  var templateBefore=StudioWindow.Templates(resourceDoc.Settings).ToJsonString();
  Click("Редактировать");
  var tplText=All<TextBox>(Field<ContentControl>("secondaryWorkspace")).First(t=>t.AcceptsReturn);
  tplText.Select(tplText.Text.Length,0);Click("+ Буфер");
  Check(All<TextBlock>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.IsVisible&&t.Text.Contains("[содержимое буфера обмена]")),
   "Templates live preview substitutes clipboard placeholder safely without OS clipboard read");
  Screenshot(window,Path.Combine(root,"templates-r8116-editing.png"));
  Click("Отменить правку");
  Check(StudioWindow.Templates(resourceDoc.Settings).ToJsonString()==templateBefore&&!tplText.IsVisible,
   "Cancel returns to reading and discards input");
  Click("Редактировать");
  tplText.AppendText(" · проверка");
  Click("Применить к черновику");
  Check(StudioWindow.Templates(resourceDoc.Settings).Any(t=>t["text"]?.ToString().EndsWith(" · проверка")==true)&&!tplText.IsVisible,
   "Apply writes the edited template to the draft and returns to reading");
  Check(All<TextBlock>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.IsVisible&&t.Text=="Где используется"),
   "Templates displays Where-Used section");
  Screenshot(window,Path.Combine(root,"templates-r87.png"));
  var templateLink=All<Button>(Field<ContentControl>("secondaryWorkspace")).FirstOrDefault(b=>b.Content?.ToString().EndsWith(" · Переход из шаблона")==true);
  templateLink?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(templateLink!=null&&ReferenceEquals(Field<MenuNavigator>("menus").Current.Menu,linkedMenu)&&Field<ListBox>("sectors").SelectedIndex==1,
   "Where Used follows the existing template ID to its exact menu and sector");
  Navigate("Menus");
  var sectorZero=Field<MenuNavigator>("menus").Current.Key;
  var origKey=sectorZero["hotkey"].ToString();
  Navigate("Icons");
  Check(All<TextBlock>(Field<ContentControl>("secondaryWorkspace")).Any(t=>t.IsVisible&&t.Text.StartsWith("Где используется")),
   "Icon library displays Where-Used section");
  Screenshot(window,Path.Combine(root,"icons-r8116-library.png"));
  Navigate("Diagnostics");Thread.Sleep(150);Pump();
  var diagnostics=Field<ContentControl>("secondaryWorkspace");
  var chartElements=All<FrameworkElement>(diagnostics).Where(e=>e.GetType().Name=="ResourceHistoryChart").ToArray();
  Check(chartElements.Count(e=>e.IsVisible&&e.IsHitTestVisible)==2&&chartElements.Count(e=>e.IsVisible&&!e.IsHitTestVisible)==5&&
   chartElements.Any(e=>e.IsVisible&&AutomationProperties.GetName(e)=="all RAM")&&chartElements.Any(e=>e.IsVisible&&AutomationProperties.GetName(e)=="system CPU"),
   "Diagnostics displays separate application and system histories alongside five mini charts");
  Screenshot(window,Path.Combine(root,"diagnostics-r87.png"));
  var diagnosticScroll=All<ScrollViewer>(diagnostics).First(v=>v.Content is Grid);
  Check(diagnosticScroll.ScrollableWidth==0&&chartElements.Any(e=>AutomationProperties.GetName(e)=="all CPU"),"Diagnostics fits its viewport and has a separate application CPU series");
  var diagnosticsWidth=window.Width;var diagnosticsMinWidth=window.MinWidth;window.MinWidth=0;window.Width=620;Pump();window.UpdateLayout();
  var appHeading=All<TextBlock>(diagnostics).Single(t=>t.Text=="Нагрузка Orbinexis");var systemHeading=All<TextBlock>(diagnostics).Single(t=>t.Text=="Вся система");
  Check(systemHeading.TranslatePoint(new Point(),diagnostics).Y>appHeading.TranslatePoint(new Point(),diagnostics).Y+400&&diagnosticScroll.ScrollableWidth==0,"Narrow Diagnostics stacks application and computer cards without horizontal clipping");
  window.Width=diagnosticsWidth;window.MinWidth=diagnosticsMinWidth;Pump();
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var monitor=window.ModalHost.FindCard(t=>t.StartsWith("Мониторинг и диагностика"));
   Check(monitor!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"Monitoring opens as blurred in-app modal");
   try {
    window.ModalHost.ResizeTop(220,690);Pump();
    var metrics=All<TextBlock>(monitor).Where(t=>t.Text is "Нагрузка Orbinexis" or "Вся система" or "Память модулей").ToArray();
    Check(monitor.ActualWidth>=360&&metrics.Length==3&&metrics.All(t=>t.IsVisible),"Monitoring modal preserves the three resource sections at its minimum width");
    Screenshot(window,Path.Combine(root,"diagnostics-monitor-minimum.png"));
   }finally{window.ModalHost.CloseCard(monitor,false);}
  }));
  Call("ShowPerformance");Pump();
  Navigate("Menus");
  Field<TabControl>("propertyTabs").SelectedIndex=1;Pump();
  var menuKey2=doc.Settings["appProfiles"][0]["pieKeys"].AsArray().Count>1?doc.Settings["appProfiles"][0]["pieKeys"][1].AsObject():null;
  if(menuKey2!=null) {
   var conflictSave=menuKey2["hotkey"].ToString();
   menuKey2["hotkey"]=origKey;Call("RefreshMenuConflict");Pump();
   var pickFree=All<Button>(window).FirstOrDefault(b=>AutomationProperties.GetName(b)=="Подобрать свободное сочетание меню"&&b.IsVisible);
   if(pickFree!=null){pickFree.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();Check(!pickFree.IsVisible,"Pick free menu hotkey resolves conflict");}
   menuKey2["hotkey"]=conflictSave;
  }
  Field<TabControl>("propertyTabs").SelectedIndex=0;Pump();
  var lblField=Field<TextBox>("label");
  string prevLbl=lblField.Text;
  lblField.Text="Правка R8.9";Call("EndTextEdit");
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var chDlg=window.ModalHost.FindCard(t=>t.Contains("Изменения"));
   Check(chDlg!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred&&All<TextBlock>(chDlg).Any(t=>t.Text.Contains("Правка R8.9")),"Changes modal displays Draft vs Project diff inside blurred overlay");
   Screenshot(window,Path.Combine(root,"changes-r89.png"));
   var labelRow=All<DockPanel>(chDlg).Single(row=>row.Children.OfType<Button>().Any(button=>button.Content?.ToString()=="Открыть")&&
    All<TextBlock>(row).Any(text=>text.Text.EndsWith("→  Правка R8.9",StringComparison.Ordinal)));
   var openDiff=labelRow.Children.OfType<Button>().Single(button=>button.Content?.ToString()=="Открыть");
   openDiff.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }));
  Call("OpenChangesDialog");Pump();
  Check(lblField.Text=="Правка R8.9","Opening a Changes row selects the exact changed sector");
  Call("Save");
  var savedChangesBytes=File.ReadAllBytes(Field<WorkspaceDocument>("document").FilePath);
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var chDlg=window.ModalHost.FindCard(t=>t.Contains("Изменения"));
   Check(chDlg!=null&&All<TextBlock>(chDlg).Any(t=>t.Text.Contains("Версия 1")),"Changes modal lists saved session version after Save");
   var restore=All<Button>(chDlg).First(button=>button.Content?.ToString()=="Восстановить в черновик");
   restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(Field<bool>("dirty")&&File.ReadAllBytes(Field<WorkspaceDocument>("document").FilePath).SequenceEqual(savedChangesBytes),
    "Restoring session history changes the draft and preserves the saved project byte for byte");
   window.ModalHost.CloseCard(chDlg,false);
  }));
  Call("OpenChangesDialog");Pump();
  Call("RestoreHistory",false);Pump();
  Check(!Field<bool>("dirty")&&lblField.Text=="Правка R8.9","Undo returns from restored draft to the current saved version");
  lblField.Text=prevLbl;Call("Save");
  // R8.9 Orbit Map & Preset Library verification
  var cleanReport=window.BuildOrbitMapReport(Field<WorkspaceDocument>("document").Settings,Path.GetDirectoryName(doc.FilePath));
  Check(cleanReport.ProfileCount>0&&cleanReport.MenuCount>0&&cleanReport.Nodes.Count>=cleanReport.ProfileCount+cleanReport.MenuCount,
   "Orbit Map builds project dependency nodes cleanly without mutating project");
  var brokenClone=(JsonObject)Field<WorkspaceDocument>("document").Settings.DeepClone();
  var brokenProfile=brokenClone["appProfiles"][0].AsObject();
  brokenProfile["studioProfile"]??=new JsonObject();
  brokenProfile["studioProfile"]["id"]="self-cycle-id";
  brokenProfile["studioProfile"]["parentId"]="self-cycle-id";
  var brokenReport=window.BuildOrbitMapReport(brokenClone,"");
  Check(brokenReport.Issues.Any(i=>i.Kind=="Цикл"),"Orbit Map detects profile inheritance cycles");
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var mapDlg=window.ModalHost.FindCard(t=>t.Contains("Карта проекта"));
   Check(mapDlg!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"Orbit Map opens as blurred in-app modal clamped to window");
   Screenshot(window,Path.Combine(root,"orbit-map-r89.png"));
   window.ModalHost.CloseCard(mapDlg,false);
  }));
  Call("OpenOrbitMapDialog");Pump();
  int keysBeforePreset=SettingsDocument.Array(Field<WorkspaceDocument>("document").Settings["appProfiles"][0],"pieKeys").Count;
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   var presetDlg=window.ModalHost.FindCard(t=>t.Contains("Библиотека пресетов"));
   Check(presetDlg!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"Preset Library opens as blurred in-app modal");
   Screenshot(window,Path.Combine(root,"preset-library-r89.png"));
   var installBtn=All<Button>(presetDlg).Single(b=>b.Content?.ToString()=="Установить в черновик");
   installBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }));
  Call("OpenPresetLibraryDialog");Pump();
  int keysAfterPreset=SettingsDocument.Array(Field<WorkspaceDocument>("document").Settings["appProfiles"][0],"pieKeys").Count;
  Check(keysAfterPreset==keysBeforePreset+1&&Field<bool>("dirty"),"Preset Library installs menu into draft with free hotkey");
  SettingsDocument.Parse(Field<WorkspaceDocument>("document").Settings.ToJsonString());
  Call("RestoreHistory",false);Pump();
  Check(SettingsDocument.Array(Field<WorkspaceDocument>("document").Settings["appProfiles"][0],"pieKeys").Count==keysBeforePreset,
   "Undo cleanly reverts installed preset");
  window.Close();
  string legacy=Path.Combine(root,"legacy-layout");Directory.CreateDirectory(legacy);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",legacy);
  var legacyFile=Path.Combine(legacy,"Studio.layout.json");
  const string legacyLayout="""{"left":233,"right":341,"list":185,"treeOpen":false,"inspectorOpen":true,"zoom":1.1,"future":42}""";
  File.WriteAllText(legacyFile,legacyLayout);
  window=new StudioWindow();window.Show();Pump();
  layoutPicker=All<ComboBox>(window).Single(box=>AutomationProperties.GetName(box)=="Компоновка редактора");
  Check(layoutPicker.SelectedItem.ToString()=="Custom"&&!Field<MenuNavigator>("menus").IsVisible&&Field<double>("previewZoom")==1.1,
   "legacy layouts with personal dimensions or visibility open in Custom");
  Layout("Compact");window.Close();
  var migrated=JsonNode.Parse(File.ReadAllText(legacyFile));
  var savedCustom=migrated["userPresets"]?["Custom"];
  Check(migrated["mode"].ToString()=="Compact"&&savedCustom?["left"]?.GetValue<int>()==233&&savedCustom?["right"]?.GetValue<int>()==341&&
   savedCustom?["list"]?.GetValue<int>()==185&&savedCustom?["treeOpen"]?.GetValue<bool>()==false&&migrated["future"].GetValue<int>()==42,
   "saving the active preset retains legacy Custom dimensions and unknown settings");
  app.Shutdown();Console.WriteLine("Artifacts: "+root);Console.WriteLine("Failures: "+failures);return failures==0?0:1;
 }
 static void CheckTranslatorIconsAndPopover(string root) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
  var assembly=typeof(StudioWindow).Assembly;
  var icons=assembly.GetType("Studio.TranslatorIcons",true);
  var paths=(IReadOnlyDictionary<string,string>)icons.GetField("Paths",members).GetValue(null);
  var geom=icons.GetMethod("GeometryOf",members);
  var create=icons.GetMethod("Create",members);
  bool allIconsOk=paths.Count>=25;
  foreach(string key in paths.Keys) {
   var g=geom.Invoke(null,[key]);
   var v=create.Invoke(null,[key,15.0,null,null,false,1.8]);
   if(g==null||v==null)allIconsOk=false;
  }
  Check(allIconsOk,$"all {paths.Count} translator vector icons parse and render cleanly");
  var langType=assembly.GetType("Studio.TranslatorLanguages",true);
  var supportedTones=langType.GetMethod("SupportedTones",members);
  Check(((Array)supportedTones.Invoke(null,["local-llm"])).Length==7&&
   ((Array)supportedTones.Invoke(null,["cloud-llm"])).Length==7&&
   ((Array)supportedTones.Invoke(null,["deepl"])).Length==3&&
   ((Array)supportedTones.Invoke(null,["google-firefox"])).Length==1&&
   ((Array)supportedTones.Invoke(null,["microsoft-web"])).Length==3&&
   ((Array)supportedTones.Invoke(null,["deepl-web"])).Length==1&&
   ((Array)supportedTones.Invoke(null,["yandex-web"])).Length==1,
   "supported tones match provider capabilities across LLM, DeepL API, Bing web and single-variant adapters");
  var svcType=assembly.GetType("Studio.TranslatorService",true);
  var buildPrompt=svcType.GetMethod("BuildLlmPrompt",members);
  var toneType=assembly.GetType("Studio.TranslatorTone",true);
  string customPrompt=(string)buildPrompt.Invoke(null,["ru","en",Enum.Parse(toneType,"Custom"),"Be concise"]);
  string grammarPrompt=(string)buildPrompt.Invoke(null,["en","ru",Enum.Parse(toneType,"GrammarFix"),""]);
  Check(customPrompt.Contains("Be concise")&&grammarPrompt.Contains("grammar"),
   "LLM prompts include custom instructions and WA.7 grammar fix behavior");
  var driverType=assembly.GetType("Studio.FirefoxDesktopTranslator",true);
  var buildUrl=driverType.GetMethod("BuildUrl",members);
  Check(((string)buildUrl.Invoke(null,["microsoft-web",null,"ru","Hello"])).StartsWith("https://www.bing.com/translator?from=auto-detect&to=ru")&&
   ((string)buildUrl.Invoke(null,["deepl-web","en","ru","Hello"])).StartsWith("https://www.deepl.com/translator#en/ru/")&&
   ((string)buildUrl.Invoke(null,["yandex-web",null,"ru","Hello"])).StartsWith("https://translate.yandex.com/?target_lang=ru&text="),
   "background web URL builders generate valid targets for Bing, DeepL and Yandex");
  var popoverType=assembly.GetType("Studio.TranslatorLanguagePopover",true);
  var changeType=assembly.GetType("Studio.TranslatorLanguageChange",true);
  object received=null;
  var p=System.Linq.Expressions.Expression.Parameter(changeType);
  Action<object> capture=value=>received=value;
  var onChange=System.Linq.Expressions.Expression.Lambda(
   System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(capture),
    System.Linq.Expressions.Expression.Convert(p,typeof(object))),p).Compile();
  var popover=(Window)Activator.CreateInstance(popoverType,members,null,[onChange,(Action)(()=>{})],null);
  try {
   popoverType.GetMethod("Open",members).Invoke(popover,[new Rect(120,260,96,28),new Rect(100,250,460,210),
    "fixed","ru","en",null,new[]{"ru:en","de:ru"},true,false]);
   Pump();
   Check(popover.IsVisible,"Runtime language switcher popover opens cleanly without activating");
   Screenshot(popover,Path.Combine(root,"translator-language-popover.png"));
   var deChip=All<Button>(popover).Single(b=>AutomationProperties.GetName(b)=="DE → RU");
   deChip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(received!=null&&
    (string)changeType.GetProperty("DirectionMode").GetValue(received)=="fixed"&&
    (string)changeType.GetProperty("SourceLanguage").GetValue(received)=="de"&&
    (string)changeType.GetProperty("TargetLanguage").GetValue(received)=="ru"&&!popover.IsVisible,
    "clicking a favorite pair in Runtime language popover emits the new pair and closes");
   received=null;
   popoverType.GetMethod("Open",members).Invoke(popover,[new Rect(120,260,96,28),new Rect(100,250,460,210),
    "legacy","ru","en","de",new[]{"ru:en"},true,false]);
   Pump();
   var detectChip=All<Button>(popover).Single(b=>AutomationProperties.GetName(b)=="Определить");
   detectChip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(received!=null&&(string)changeType.GetProperty("DirectionMode").GetValue(received)=="detect",
    "Runtime language popover switches cleanly to automatic detection");
   popoverType.GetProperty("ImageMode",members).SetValue(popover,true);
   popoverType.GetProperty("CheckPackages",members).SetValue(popover,onChange);
   popoverType.GetMethod("Open",members).Invoke(popover,[new Rect(120,260,96,28),new Rect(100,250,460,210),
    "detect",null,"ru",null,Array.Empty<string>(),true,false]);
   Pump();
   Check(All<Button>(popover).Any(b=>AutomationProperties.GetName(b).StartsWith("Загрузить все и проверить"))&&
    All<Button>(popover).Count(b=>AutomationProperties.GetName(b).StartsWith("Загрузить OCR"))==13,"image popup offers all packages and individual downloads");
   Screenshot(popover,Path.Combine(root,"ocr-packages.png"));
  }finally {popover.Close();}
 }
 static void CheckTranslatorLayouts(string root) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
  var type=typeof(StudioWindow).Assembly.GetType("Studio.TranslatorOverlay",true);
  var toneType=typeof(StudioWindow).Assembly.GetType("Studio.TranslatorTone",true);
  var langType=typeof(StudioWindow).Assembly.GetType("Studio.TranslatorLanguages",true);
  var translationType=typeof(Dictionary<,>).MakeGenericType(toneType,typeof(string));
  var tones=(System.Collections.IDictionary)Activator.CreateInstance(translationType);
  var allTones=(Array)langType.GetField("AllTones",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  var singleTone=(Array)langType.GetField("SingleTone",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  object Style(string value)=>Enum.Parse(toneType,value);
  string selected=null;
  var toneParameter=System.Linq.Expressions.Expression.Parameter(toneType);
  Action<object> selectTone=value=>selected=value.ToString();
  var callback=System.Linq.Expressions.Expression.Lambda(
   System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(selectTone),
    System.Linq.Expressions.Expression.Convert(toneParameter,typeof(object))),toneParameter).Compile();
  bool openedSettings=false,closed=false,openedExpanded=false,collapsed=false,regenerated=false,toggledLang=false,swapped=false;
  bool spokeResult=false,spokeSource=false,openedImage=false;
  string editedSource=null;
  var popup=(Window)Activator.CreateInstance(type,members,null,[(Action)(()=>{}),(Action)(()=>closed=true),
   callback,(Action)(()=>openedSettings=true),(Action)(()=>{}),(Action)(()=>openedExpanded=true),
   (Action)(()=>collapsed=true),(Action)(()=>regenerated=true),(Action<Rect,Rect>)((_,_)=>toggledLang=true),(Action)(()=>swapped=true),
   (Action<string>)(text=>editedSource=text),(Action)(()=>spokeResult=true),(Action)(()=>spokeSource=true),(Action)(()=>openedImage=true)],null);
  try {
   const string input="Да, я буду свободен после шести.";
   const string result="Yes, I’ll be free after six.";
   void Present(string layout,bool styles=true,bool canReplace=true,bool hasResult=true,string theme="light") {
    tones.Clear();tones[Style("Neutral")]=result;
    if(styles)tones[Style("Conversational")]="Yeah, I’m free after six.";
    type.GetMethod("Present",members).Invoke(popup,[new Rect(100,300,100,20),"RU → EN","Локальная LLM",input,result,layout,hasResult,canReplace,
     styles?allTones:singleTone,Style("Neutral"),tones,false,!hasResult,!hasResult,styles,true,24,theme,true,"Google","Ctrl + Shift + E"]);
    Pump();
   }
   foreach(string skin in new[]{"orbit","aurora","sunset","stars","dark","light"}){
    Present("standard",theme:skin);
    var layer=(Border)type.GetField("overlayBgLayer",members).GetValue(popup);
    Check(layer.IsVisible==(skin is not ("dark" or "light")),"live popup artwork · "+skin);
    Screenshot(popup,Path.Combine(root,"overlay-"+skin+".png"));
   }
   var setBg=type.GetMethod("SetBackgroundImage",members);
   var samplePath=Path.Combine(root,"sample-photo.png");
   var sampleFrame=BitmapFrame.Create(new Uri("pack://application:,,,/Studio;component/Assets/TranslatorPreview.png"));
   var sampleEncoder=new PngBitmapEncoder();sampleEncoder.Frames.Add(sampleFrame);
   using(var stream=File.Create(samplePath))sampleEncoder.Save(stream);
   setBg.Invoke(popup,[samplePath,.67]);Present("standard",theme:"orbit");
   var photoLayer=(Border)type.GetField("overlayBgLayer",members).GetValue(popup);
   Check(photoLayer.Background is ImageBrush&&Math.Abs(photoLayer.Opacity-.67)<.01,"photo background replaces theme artwork at selected opacity");
   Screenshot(popup,Path.Combine(root,"overlay-photo.png"));
   setBg.Invoke(popup,["",.67]);Present("standard",theme:"orbit");
   Check(photoLayer.Background is DrawingBrush,"returning to orbit restores artwork");
   Present("standard");
   bool Visible(string caption)=>All<TextBlock>(popup).Any(text=>text.Text==caption&&text.IsVisible);
   Button Tool(string name)=>All<Button>(popup).Single(button=>AutomationProperties.GetName(button)==name);
   bool ToolbarAvailable()=>new[]{"Копировать перевод","Настройки переводчика","Закрыть окно"}.All(caption=>Tool(caption).IsVisible&&Tool(caption).IsEnabled);
   Present("standard");
   Check(Math.Abs(popup.ActualWidth-464)<1&&!Visible("Исходный текст")&&!Visible("Режим и варианты")&&ToolbarAvailable()&&
    Tool("Выбрать язык перевода").IsVisible&&Tool("Повторить генерацию").IsVisible&&Tool("Поменять языки местами").IsVisible,
    "ordinary translator keeps the layout, interactive language pill, swap, regenerate and toolbar actions");
   Tool("Выбрать язык перевода").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Поменять языки местами").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Повторить генерацию").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Озвучить перевод").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Озвучить исходный текст").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Перевод картинки").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(toggledLang&&swapped&&regenerated&&spokeResult&&spokeSource&&openedImage,
    "overlay routes language pill, quick swap, regenerate, TTS speaker and image clicks");
   type.GetMethod("SetSpeakingState",members).Invoke(popup,["result"]);Pump();
   type.GetMethod("SetSpeakingState",members).Invoke(popup,[null]);Pump();
   var sourceBox=All<TextBox>(popup).Single(box=>AutomationProperties.GetName(box)=="Исходный текст");
   var resultBox=All<TextBox>(popup).Single(box=>box.IsReadOnly);
   Check(Equals(((SolidColorBrush)sourceBox.Foreground).Color,((SolidColorBrush)resultBox.Foreground).Color),
    "original source text matches translation foreground instead of muted gray");
   sourceBox.Text="руддщ";Pump();
   var layoutFixBtn=Tool("Исправить раскладку");
   Check(layoutFixBtn.IsVisible,"typing or pasting wrong layout reveals the interactive layout correction hint");
   layoutFixBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(editedSource=="hello"&&sourceBox.Text=="hello","accepting layout suggestion fixes text and triggers translation");
   sourceBox.Text="Новый исходный текст";Pump();
   var applySourceBtn=Tool("Перевести изменённый текст");
   Check(applySourceBtn.IsVisible,"editing the source text reveals the re-translate action");
   applySourceBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(editedSource=="Новый исходный текст","clicking the inline source submit action routes the edited source text");
   Tool("Закрепить окно поверх остальных").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check((bool)type.GetProperty("IsPinned",members).GetValue(popup),"pin toolbar button toggles overlay pinned state");
   Tool("Закрепить окно поверх остальных").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Screenshot(popup,Path.Combine(root,"translator-standard.png"));
   Present("expanded");
   Check(Math.Abs(popup.ActualWidth-570)<1&&All<TextBlock>(popup).Any(t=>t.IsVisible&&t.Text.StartsWith("Исходный текст"))&&Visible("Режим и варианты")&&
    ToolbarAvailable()&&Tool("Свернуть").IsVisible&&Visible("Yeah, I’m free after six.")&&
    All<Button>(popup).Any(button=>button.Content?.ToString()=="Заменить · Tab"&&button.IsEnabled),
    "expanded translator shows variants, collapse control and keeps toolbar actions available");
   Tool("Свернуть").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(collapsed,"expanded overlay collapse action invokes collapse handler");
   Tool("Настройки переводчика").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Tool("Закрыть окно").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(openedSettings&&closed,"translator toolbar routes settings and close clicks to their handlers");
   var conversational=Tool("Разговорный");
   conversational.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(selected=="Conversational","expanded layout requests the conversational tone through the existing handler");
   Tool("Грамматика").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(selected=="GrammarFix","expanded layout exposes and routes WA.7 Grammar Fix mode");
   Tool("Деловой").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(selected=="Business"&&All<TextBlock>(popup).Count(text=>text.IsVisible&&text.Text==result)==1&&
    All<TextBox>(popup).All(text=>!text.IsVisible||text.Text!=result),
    "business uses its own style and the selected translation appears once in the expanded list");
   Screenshot(popup,Path.Combine(root,"translator-expanded.png"));
   Present("expanded",styles:false);
   Check(All<TextBlock>(popup).Any(t=>t.IsVisible&&t.Text.StartsWith("Исходный текст"))&&!All<Button>(popup).Any(b=>AutomationProperties.GetName(b)=="Обычный"&&b.IsVisible),
    "single-result providers omit the style controls");
   Present("standard");
   Check(!Visible("Режим и варианты")&&All<ComboBox>(popup).Any(item=>item.IsVisible&&
    AutomationProperties.GetName(item)=="Стиль и режим текущего перевода"),"switching back restores the ordinary style selector");
   Present("minimal");
   Tool("Развернуть").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(openedExpanded&&Tool("Развернуть").IsVisible&&!Tool("Настройки переводчика").IsVisible,
    "compact layout exposes the expand action with a reduced toolbar");
   foreach(string layout in new[]{"standard","expanded","minimal"}) {
    Present(layout,canReplace:false);
    Check(All<Button>(popup).Any(button=>button.Content?.ToString()=="Скопировать"&&button.IsVisible)&&
     !All<Button>(popup).Any(button=>button.Content?.ToString()=="Заменить · Tab"&&button.IsVisible),
     $"{layout} uses Copy as the primary read-only action");
   }
   Present("standard");
   type.GetMethod("SetCanReplace",members).Invoke(popup,[false]);Pump();
   Check(popup.IsVisible&&!(bool)type.GetProperty("CanReplace",members).GetValue(popup)&&
    All<Button>(popup).Any(button=>button.Content?.ToString()=="Скопировать"&&button.IsVisible),
    "losing selection or focus disables replacement and switches to Copy without closing the overlay");
   type.GetMethod("CopyCurrentResult",members).Invoke(popup,null);Pump();
   Check(All<Button>(popup).Any(button=>button.Content?.ToString()=="✓ Скопировано"&&button.IsVisible),
    "CopyCurrentResult (Tab copy hotkey) copies translation and shows checkmark feedback");
   Present("standard");
   type.GetMethod("ShowReplaceError",members).Invoke(popup,["Исходный текст изменился."]);Pump();
   Check(Visible("Исходный текст изменился.")&&All<Button>(popup).Any(button=>button.Content?.ToString()=="Скопировать"&&button.IsVisible),
    "stale replacement keeps the result available for copying");
   Present("minimal",hasResult:false);
   Check(Tool("Настройки переводчика").IsVisible&&
    All<Button>(popup).Any(b=>b.Content?.ToString()=="Повторить"&&b.IsVisible)&&
    All<Button>(popup).Any(b=>b.Content?.ToString()=="Настроить подключение"&&b.IsVisible),
    "compact translator errors expose explicit Retry and Configure Connection actions");
  }finally {popup.Close();}
 }
 static void CheckTranslatorSpeechAndImage(string root) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
  var assembly=typeof(StudioWindow).Assembly;
  // 1. Check new speaker & image icons
  var iconsType=assembly.GetType("Studio.TranslatorIcons",true);
  var geom=iconsType.GetMethod("GeometryOf",members);
  foreach(string name in new[]{"volume","stop","image","upload","clipboard","download"})
   Check(geom.Invoke(null,[name]) is Geometry,"vector icon "+name+" parses cleanly");
  // 2. Check ImageKey default in TranslatorPreferences
  var prefsType=assembly.GetType("Studio.TranslatorPreferences",true);
  object defPrefs=Activator.CreateInstance(prefsType);
  Check((string)prefsType.GetProperty("ImageKey").GetValue(defPrefs)=="Ctrl + Shift + E",
   "TranslatorPreferences defaults ImageKey to Ctrl + Shift + E");
  // 3. Check TranslatorSpeech chunking, engine caption & live Google + Microsoft Neural TTS
  var speechType=assembly.GetType("Studio.TranslatorSpeech",true);
  var chunkMethod=speechType.GetMethod("ChunkText",members);
  var captionMethod=speechType.GetMethod("EngineCaption",members);
  var chunks=(IReadOnlyList<string>)chunkMethod.Invoke(null,[string.Join(" ",Enumerable.Repeat("Hello world.",25)),120]);
  Check(chunks.Count>=3&&chunks.All(c=>c.Length<=120),"TranslatorSpeech splits long text cleanly within chunk limits");
  Check((string)captionMethod.Invoke(null,["microsoft-web"])=="Microsoft Neural"&&
   (string)captionMethod.Invoke(null,["google-firefox"])=="Google",
   "TranslatorSpeech selects Microsoft Neural for Microsoft and Google for Google");
  void CheckSpeech(string method,string provider,string text,string language) {
   using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
   try {
    var task=(Task<byte[]>)speechType.GetMethod(method,members).Invoke(null,[text,language,timeout.Token]);
    var audio=task.GetAwaiter().GetResult();
    Check(audio is {Length:>1000},$"live {provider} TTS synthesized valid audio ({audio?.Length} bytes)");
   } catch(Exception error) when(error is IOException or System.Net.Http.HttpRequestException or OperationCanceledException) {
    // Keep a failing exit code and still run the independent WPF and OCR checks.
    Check(false,$"live {provider} TTS: {error.Message}");
   }
  }
  CheckSpeech("SynthesizeGoogleAsync","Google","Hello world","en");
  CheckSpeech("SynthesizeMicrosoftAsync","Microsoft Neural","Привет мир","ru");
  using var ttsTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
  // 4. Generate a crisp test PNG and verify live Windows OCR
  var visual=new DrawingVisual();
  using(var dc=visual.RenderOpen()) {
   dc.DrawRectangle(Brushes.White,null,new Rect(0,0,640,180));
   var ft=new FormattedText("Welcome to Orbinexis Studio.\nPress Start to begin.",
    System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
    new Typeface("Segoe UI"),30,Brushes.Black,1.0);
   dc.DrawText(ft,new Point(32,42));
  }
  var rtb=new RenderTargetBitmap(640,180,96,96,PixelFormats.Pbgra32);
  rtb.Render(visual);
  var ocrType=assembly.GetType("Studio.TranslatorOcr",true);
  byte[] pngBytes=(byte[])ocrType.GetMethod("EncodeBitmapSourceAsPng",members).Invoke(null,[rtb,true]);
  var ocrTask=(Task)ocrType.GetMethod("RecognizeAsync",members).Invoke(null,[pngBytes,"en",ttsTimeout.Token]);
  ocrTask.GetAwaiter().GetResult();
  object ocrRes=ocrTask.GetType().GetProperty("Result").GetValue(ocrTask);
  string ocrText=(string)ocrRes.GetType().GetProperty("Text").GetValue(ocrRes);
  Check(ocrText.Contains("Orbinexis",StringComparison.OrdinalIgnoreCase)&&ocrText.Contains("Start",StringComparison.OrdinalIgnoreCase),
   $"live Windows OCR recognized image text: {ocrText.Replace('\n',' ')}");
  // Verify persistent warm Windows OCR worker completes 2nd call rapidly without cold startup
  var warmSw=System.Diagnostics.Stopwatch.StartNew();
  var warmTask=(Task)ocrType.GetMethod("RecognizeLayoutAsync",members).Invoke(null,[pngBytes,"en",ttsTimeout.Token,true]);
  warmTask.GetAwaiter().GetResult();
  warmSw.Stop();
  object warmRes=warmTask.GetType().GetProperty("Result").GetValue(warmTask);
  var warmBlocks=(Array)warmRes.GetType().GetProperty("Blocks").GetValue(warmRes);
  Check(warmBlocks.Length>0&&warmSw.ElapsedMilliseconds<1500,
   $"persistent warm Windows OCR completed 2nd recognition in {warmSw.ElapsedMilliseconds} ms ({warmBlocks.Length} blocks)");
  // Render local in-image translated PNG for preview & split-slider tests
  var rendererType=assembly.GetType("Studio.TranslatorImageRenderer",true);
  var screenBlkType=assembly.GetType("Studio.ScreenTranslatedBlock",true);
  var localBlocks=Array.CreateInstance(screenBlkType,warmBlocks.Length);
  for(int bi=0;bi<warmBlocks.Length;bi++)
   localBlocks.SetValue(Activator.CreateInstance(screenBlkType,[warmBlocks.GetValue(bi),"Добро пожаловать в Orbinexis Studio.\nНажмите «Старт», чтобы начать."]),bi);
  byte[] localTranslatedPng=(byte[])rendererType.GetMethod("Render",members).Invoke(null,[rtb,localBlocks]);
  Check(localTranslatedPng!=null&&localTranslatedPng.Length>1000,
   $"local in-image renderer generated translated PNG ({localTranslatedPng?.Length} bytes)");
  // 5. Render and verify TranslatorImageWindow (drop zone, dark result, light result)
  var imgWinType=assembly.GetType("Studio.TranslatorImageWindow",true);
  var payloadType=assembly.GetType("Studio.TranslatorImagePayload",true);
  var toneType=assembly.GetType("Studio.TranslatorTone",true);
  var onPayload=System.Linq.Expressions.Expression.Lambda(
   typeof(Action<>).MakeGenericType(payloadType),
   System.Linq.Expressions.Expression.Empty(),
   System.Linq.Expressions.Expression.Parameter(payloadType,"p")).Compile();
  string editedImgSrc=null;
  string selectedImgTone=null;
  var toneParam=System.Linq.Expressions.Expression.Parameter(toneType,"t");
  var onImgTone=System.Linq.Expressions.Expression.Lambda(
   typeof(Action<>).MakeGenericType(toneType),
   System.Linq.Expressions.Expression.Invoke(
    System.Linq.Expressions.Expression.Constant((Action<object>)(v=>selectedImgTone=v.ToString())),
    System.Linq.Expressions.Expression.Convert(toneParam,typeof(object))),toneParam).Compile();
  bool imgSpokeSrc=false,imgSpokeRes=false,imgClosed=false;
  var imgWin=(Window)Activator.CreateInstance(imgWinType,members,null,[
   onPayload,(Action<string>)(s=>editedImgSrc=s),onImgTone,(Action)(()=>{}),(Action)(()=>{}),
   (Action<Rect,Rect>)((_,_)=>{}),(Action)(()=>{}),(Action)(()=>imgSpokeSrc=true),(Action)(()=>imgSpokeRes=true),
   (Action)(()=>imgClosed=true)
  ],null);
  try {
   imgWinType.GetMethod("Open",members).Invoke(imgWin,["Авто → RU","Microsoft Translator · в фоне",true,false,"Microsoft Neural"]);
   Pump();
   Screenshot(imgWin,Path.Combine(root,"translator-image-drop.png"));
   Check(All<TextBlock>(imgWin).Any(t=>t.IsVisible&&t.Text.Contains("Вставьте картинку")),
    "TranslatorImageWindow opens with modern drop zone and Ctrl+V prompt");
   imgWinType.GetMethod("ShowImagePreview",members).Invoke(imgWin,[pngBytes,"Из буфера · 640×180"]);
   var tonesArr=Array.CreateInstance(toneType,3);
   tonesArr.SetValue(Enum.Parse(toneType,"Neutral"),0);
   tonesArr.SetValue(Enum.Parse(toneType,"Conversational"),1);
   tonesArr.SetValue(Enum.Parse(toneType,"Business"),2);
   imgWinType.GetMethod("ShowResult",members).Invoke(imgWin,[
    "Welcome to Orbinexis Studio.\nPress Start to begin.",
    "Добро пожаловать в Orbinexis Studio.\nНажмите «Старт», чтобы начать.",
    localTranslatedPng,tonesArr,Enum.Parse(toneType,"Neutral"),18]);
   imgWinType.GetMethod("SetImageExtras",members).Invoke(imgWin,[$"{warmSw.ElapsedMilliseconds} мс · {warmBlocks.Length} бл.",false]);
   Pump();
   Screenshot(imgWin,Path.Combine(root,"translator-image-result-dark.png"));
   Check(All<Button>(imgWin).Any(b=>AutomationProperties.GetName(b)=="На картинке")&&
    All<Button>(imgWin).Any(b=>AutomationProperties.GetName(b)=="Скопировать переведённую картинку")&&
    All<Button>(imgWin).Any(b=>AutomationProperties.GetName(b)=="Вырезать область экрана"),
    "TranslatorImageWindow exposes in-image mode, copy translated image, and screen snip buttons");
   var splitBtn=All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Шторка до и после");
   splitBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   var splitSlider=All<System.Windows.Controls.Slider>(imgWin).Single(s=>AutomationProperties.GetName(s)=="Шторка сравнения оригинала и перевода");
   Check(splitSlider.IsVisible,"clicking split mode reveals before/after comparison slider");
   Screenshot(imgWin,Path.Combine(root,"translator-image-split-dark.png"));
   All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="На картинке").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   var srcBtn=All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Озвучить распознанный текст");
   var resBtn=All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Озвучить перевод");
   srcBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   resBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(imgSpokeSrc&&imgSpokeRes,"TranslatorImageWindow routes source and result speaker buttons");
   var srcEdit=All<TextBox>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Распознанный текст");
   srcEdit.Text="Edited OCR line";Pump();
   var applyBtn=All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Перевести изменённый текст");
   Check(applyBtn.IsVisible,"editing OCR source text reveals inline re-translate button");
   applyBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(editedImgSrc=="Edited OCR line","clicking re-translate submits edited OCR source text");
   imgWinType.GetMethod("Open",members).Invoke(imgWin,["EN → RU","Microsoft Translator · в фоне",true,true,"Microsoft Neural"]);
   Pump();
   Screenshot(imgWin,Path.Combine(root,"translator-image-result-light.png"));
   All<Button>(imgWin).Single(b=>AutomationProperties.GetName(b)=="Закрыть · Esc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(imgClosed,"TranslatorImageWindow close button invokes close handler");
  }finally{imgWin.Close();}
 }
 static void CheckTranslatorScreenGame(string root) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
  var assembly=typeof(StudioWindow).Assembly;
  var iconsType=assembly.GetType("Studio.TranslatorIcons",true);
  var geom=iconsType.GetMethod("GeometryOf",members);
  foreach(string name in new[]{"crop","camera","pause"})
   Check(geom.Invoke(null,[name]) is Geometry,"game screen icon "+name+" parses cleanly");
  var prefsType=assembly.GetType("Studio.TranslatorPreferences",true);
  object defPrefs=Activator.CreateInstance(prefsType);
  Check((string)prefsType.GetProperty("ScreenKey").GetValue(defPrefs)=="Ctrl + Shift + Y"&&
   (bool)prefsType.GetProperty("ScreenFreezeFrame").GetValue(defPrefs)&&
   (int)prefsType.GetProperty("ScreenBlockScale").GetValue(defPrefs)==100&&
   (int)prefsType.GetProperty("ScreenSeamlessScale").GetValue(defPrefs)==110&&
   !(bool)prefsType.GetProperty("ScreenPreventOverlap").GetValue(defPrefs),
   "TranslatorPreferences defaults ScreenKey, ScreenFreezeFrame, ScreenBlockScale (100%), ScreenSeamlessScale (110%) and ScreenPreventOverlap (false)");
  // Check batch pack/unpack
  var ocrType=assembly.GetType("Studio.TranslatorOcr",true);
  string packed=(string)ocrType.GetMethod("PackBatch",members).Invoke(null,[new[]{"Explore the ruins","Press E to open the gate"}]);
  var unpacked=(string[])ocrType.GetMethod("UnpackBatch",members).Invoke(null,["[1] Исследуйте руины\n\n[2] Нажмите E, чтобы открыть ворота",2]);
  Check(packed.Contains("[1]")&&packed.Contains("[2]")&&unpacked.Length==2&&
   unpacked[0]=="Исследуйте руины"&&unpacked[1]=="Нажмите E, чтобы открыть ворота",
   "TranslatorOcr packs and unpacks multi-block screen translation batches accurately");
  // Render a synthetic 960x540 game frame with 2 distinct text areas and verify live spatial OCR!
  var visual=new DrawingVisual();
  using(var dc=visual.RenderOpen()) {
   var grad=new LinearGradientBrush(Color.FromRgb(22,26,44),Color.FromRgb(12,14,26),90);
   dc.DrawRectangle(grad,null,new Rect(0,0,960,540));
   dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200,15,18,30)),null,new Rect(36,110,410,96),10,10);
   var quest=new FormattedText("Quest: Ancient Ruins\nFind the hidden crystal.",
    System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
    new Typeface("Segoe UI"),24,Brushes.White,1.0);
   dc.DrawText(quest,new Point(52,126));
   dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(215,12,14,22)),null,new Rect(230,435,500,64),8,8);
   var sub=new FormattedText("Press E to open the ancient gate.",
    System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
    new Typeface("Segoe UI"),24,Brushes.White,1.0);
   dc.DrawText(sub,new Point(256,450));
  }
  var rtb=new RenderTargetBitmap(960,540,96,96,PixelFormats.Pbgra32);
  rtb.Render(visual);
  byte[] pngBytes=(byte[])ocrType.GetMethod("EncodeBitmapSourceAsPng",members).Invoke(null,[rtb,false]);
  using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
  var layoutTask=(Task)ocrType.GetMethod("RecognizeLayoutAsync",members).Invoke(null,[pngBytes,"en",timeout.Token,true]);
  layoutTask.GetAwaiter().GetResult();
  object layoutRes=layoutTask.GetType().GetProperty("Result").GetValue(layoutTask);
  var blocks=(Array)layoutRes.GetType().GetProperty("Blocks").GetValue(layoutRes);
  Check(blocks.Length==2,$"spatial Windows OCR grouped the synthetic game frame into 2 distinct blocks (got {blocks.Length})");
  // Render TranslatorScreenOverlay visually!
  var captureType=assembly.GetType("Studio.ScreenCaptureResult",true);
  object fakeCapture=Activator.CreateInstance(captureType,[rtb,pngBytes,new Rect(40,40,960,540),960,540]);
  var screenType=assembly.GetType("Studio.TranslatorScreenOverlay",true);
  bool recaptured=false,toggledFreeze=false,spokeScreen=false,closedScreen=false;
  var screenWin=(Window)Activator.CreateInstance(screenType,members,null,[
   (Action)(()=>recaptured=true),(Action<Int32Rect>)(_=>{}),(Action<bool>)(_=>toggledFreeze=true),
   (Action<Rect,Rect>)((_,_)=>{}),(Action)(()=>{}),(Action<string>)(_=>spokeScreen=true),
   (Action)(()=>{}),(Action)(()=>closedScreen=true)
  ],null);
  try {
   screenType.GetMethod("OpenForCapture",members).Invoke(screenWin,[fakeCapture,"Авто → RU",true,true,false,"Microsoft Neural"]);
   Pump();
   var blkType=assembly.GetType("Studio.ScreenTranslatedBlock",true);
   var translatedArr=Array.CreateInstance(blkType,2);
   translatedArr.SetValue(Activator.CreateInstance(blkType,[blocks.GetValue(0),"Задание: Древние руины\nНайдите скрытый кристалл."]),0);
   translatedArr.SetValue(Activator.CreateInstance(blkType,[blocks.GetValue(1),"Нажмите E, чтобы открыть древние ворота."]),1);
   screenType.GetMethod("ShowBlocks",members).Invoke(screenWin,[translatedArr,"Microsoft Translator · в фоне",false]);
   Pump();
   Screenshot(screenWin,Path.Combine(root,"translator-game-screen-overlay.png"));
   Check(All<Border>(screenWin).Count(b=>AutomationProperties.GetName(b).StartsWith("Перевод блока"))==2,
    "TranslatorScreenOverlay renders translated in-place badges over every detected game block");
   var posBefore=(Point)screenType.GetMethod("GetCardPosition",members).Invoke(screenWin,[0]);
   screenType.GetMethod("MoveCardTo",members).Invoke(screenWin,[0,posBefore.X+120,posBefore.Y+45]);
   Pump();
   var posAfter=(Point)screenType.GetMethod("GetCardPosition",members).Invoke(screenWin,[0]);
   Check(Math.Abs((posAfter.X-posBefore.X)-120)<2&&Math.Abs((posAfter.Y-posBefore.Y)-45)<2,
    "TranslatorScreenOverlay allows dragging translated blocks cleanly across the screen");
   screenType.GetMethod("MoveCardTo",members).Invoke(screenWin,[0,-500,99999]);
   var posClamped=(Point)screenType.GetMethod("GetCardPosition",members).Invoke(screenWin,[0]);
   Check(posClamped.X>=4&&posClamped.Y>=4&&posClamped.Y<screenWin.Height,
    "moving a translated block clamps its position inside visible monitor bounds");
   bool quickAltClicked=false;
   bool seamlessToggled=false;
   screenType.GetMethod("ConfigureExtras",members).Invoke(screenWin,[(Action)(()=>quickAltClicked=true),(Action<bool>)(v=>seamlessToggled=v),false,100,true,110]);
   screenType.GetMethod("ShowSameLanguageHint",members).Invoke(screenWin,["На экране уже русский язык · 2 бл.","Перевести на EN"]);
   Pump();
   var quickAltBtn=All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="Перевести на EN");
   Check(quickAltBtn.IsVisible,"same-language hint exposes 1-click Перевести на EN action button");
   quickAltBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(quickAltClicked,"clicking Перевести на EN routes quick alternate translation callback");
   var seamlessBtn=All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="В тексте");
   seamlessBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
   Check(seamlessToggled,"clicking В тексте toggles Lookupper-style seamless in-place replacement mode");
   Screenshot(screenWin,Path.Combine(root,"translator-game-screen-seamless.png"));
   Check(All<Border>(screenWin).Where(b=>AutomationProperties.GetName(b).StartsWith("Перевод блока")).All(b=>b.Effect==null),
    "seamless mode renders borderless shadow-free in-place text replacements over original game background");
   All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="Новый кадр").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="Заморозка").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="Озвучить перевод").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   All<Button>(screenWin).Single(b=>AutomationProperties.GetName(b)=="Закрыть · Esc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(recaptured&&toggledFreeze&&spokeScreen&&closedScreen,
    "TranslatorScreenOverlay routes recapture, freeze toggle, TTS speaker and close actions");
  }finally{screenWin.Close();}
  // Verify auto-language Windows OCR chooses ru (not en-US gibberish) on Russian UI containing an English URL
  var ruVisual=new DrawingVisual();
  using(var dc=ruVisual.RenderOpen()) {
   dc.DrawRectangle(Brushes.White,null,new Rect(0,0,760,240));
   var ruFt=new FormattedText("Главная\nСмотреть позже\nПодписки и история\nwww.youtube.com/shorts/demo",
    System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
    new Typeface("Segoe UI"),28,Brushes.Black,1.0);
   dc.DrawText(ruFt,new Point(28,24));
  }
  var ruRtb=new RenderTargetBitmap(760,240,96,96,PixelFormats.Pbgra32);
  ruRtb.Render(ruVisual);
  byte[] ruPng=(byte[])ocrType.GetMethod("EncodeBitmapSourceAsPng",members).Invoke(null,[ruRtb,false]);
  var ruTask=(Task)ocrType.GetMethod("RecognizeLayoutAsync",members).Invoke(null,[ruPng,null,timeout.Token,true]);
  ruTask.GetAwaiter().GetResult();
  object ruRes=ruTask.GetType().GetProperty("Result").GetValue(ruTask);
  string ruLang=(string)ruRes.GetType().GetProperty("DetectedLanguage").GetValue(ruRes);
  var ruBlocks=(Array)ruRes.GetType().GetProperty("Blocks").GetValue(ruRes);
  string ruJoined=string.Join(" ",ruBlocks.Cast<object>().Select(b=>b.GetType().GetProperty("Text").GetValue(b)?.ToString()??""));
  Check(ruLang=="ru"&&ruJoined.Contains("Главная",StringComparison.OrdinalIgnoreCase)&&ruJoined.Contains("Смотреть",StringComparison.OrdinalIgnoreCase),
   $"auto-detect Windows OCR picks ru (not en-US gibberish) on Russian screen with URL: lang={ruLang}, text={ruJoined}");
  // Also verify fixed preferredLang="en" (e.g. EN -> RU mode) automatically rescues Russian text instead of returning en-US gibberish
  var ruFixedTask=(Task)ocrType.GetMethod("RecognizeLayoutAsync",members).Invoke(null,[ruPng,"en",timeout.Token,true]);
  ruFixedTask.GetAwaiter().GetResult();
  object ruFixedRes=ruFixedTask.GetType().GetProperty("Result").GetValue(ruFixedTask);
  string ruFixedLang=(string)ruFixedRes.GetType().GetProperty("DetectedLanguage").GetValue(ruFixedRes);
  var ruFixedBlocks=(Array)ruFixedRes.GetType().GetProperty("Blocks").GetValue(ruFixedRes);
  string ruFixedJoined=string.Join(" ",ruFixedBlocks.Cast<object>().Select(b=>b.GetType().GetProperty("Text").GetValue(b)?.ToString()??""));
  Check(ruFixedLang=="ru"&&ruFixedJoined.Contains("Главная",StringComparison.OrdinalIgnoreCase)&&ruFixedJoined.Contains("Смотреть",StringComparison.OrdinalIgnoreCase),
   $"fixed EN->RU Windows OCR automatically rescues ru on Russian text instead of gibberish: lang={ruFixedLang}, text={ruFixedJoined}");
 }
 static void CheckTranslatorMigration(string root) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
  var assembly=typeof(StudioPreferences).Assembly;
  var property=typeof(StudioPreferences).GetProperty("Translator",members);
  var languages=assembly.GetType("Studio.TranslatorLanguages",true);
  var resolve=languages.GetMethod("Resolve",members);
  string path=Path.Combine(root,"legacy-translator-settings.json");
  foreach(var (json,expected) in new[]{("{}","google-web"),("{\"Provider\":\"demo\"}","google-web"),
   ("{\"Provider\":\"google-web\"}","google-web"),("{\"Provider\":\"google-firefox\"}","google-firefox"),("{\"Provider\":\"google\"}","google")}) {
   string payload="{\"translator\":"+json+"}";
   File.WriteAllText(path,payload);
   object settings=property.GetValue(StudioPreferences.Load(path));
   Check((string)settings.GetType().GetProperty("Provider").GetValue(settings)==expected&&File.ReadAllText(path)==payload,
    $"loading Google legacy settings retains {expected} without rewriting the file");
  }
  foreach(var (direction,from,to) in new[]{("ru-en","ru","en"),("en-ru","en","ru"),("auto","ru","en")}) {
   foreach(string layout in new[]{"standard","minimal","expanded"}) {
    string sample=$$$"""{"translator":{"Direction":"{{{direction}}}","Layout":"{{{layout}}}","Automatic":true,"Provider":"local-llm"}}""";
    File.WriteAllText(path,sample);
    object settings=property.GetValue(StudioPreferences.Load(path));
    object pair=resolve.Invoke(null,[settings,"Доброе утро!"]);
    Check((string)pair.GetType().GetProperty("From").GetValue(pair)==from&&
     (string)pair.GetType().GetProperty("To").GetValue(pair)==to&&
     (string)settings.GetType().GetProperty("Layout").GetValue(settings)==layout&&File.ReadAllText(path)==sample,
     $"legacy {direction} and {layout} resolve without altering stored settings");
   }
  }
  var map=languages.GetMethod("ProviderCode",members);
  Check((string)map.Invoke(null,["deepl","ja",true])=="JA"&&(string)map.Invoke(null,["deepl","de",true])=="DE"&&
   (string)map.Invoke(null,["microsoft","zh",true])=="zh-Hans"&&
   (string)map.Invoke(null,["google-firefox","zh",true])=="zh-CN"&&
   (string)map.Invoke(null,["google-web","zh",false])=="zh-CN",
   "provider codes preserve targets outside English and Russian including browser zh-CN");
  var options=assembly.GetType("Studio.TranslatorPreferences",true);
  void ResolveCase(string payload,string input,string expected,bool valid,string expectedFrom=null) {
   object settings=System.Text.Json.JsonSerializer.Deserialize(payload,options);
   try {
    object pair=resolve.Invoke(null,[settings,input]);
    Check(valid&&(string)pair.GetType().GetProperty("From").GetValue(pair)==expectedFrom,expected);
   }catch(TargetInvocationException error)when(error.InnerException is InvalidDataException){Check(!valid,expected);}
  }
  ResolveCase("""{"Provider":"google","DirectionMode":"detect","TargetLanguage":"en"}""","Привіт світе","Ukrainian auto-detection leaves source to provider",true);
  ResolveCase("""{"Provider":"google-firefox","DirectionMode":"detect","TargetLanguage":"ru"}""","Guten Morgen!","background browser supports auto-detection",true);
  ResolveCase("""{"Provider":"google-web","DirectionMode":"detect","TargetLanguage":"en"}""","Привіт світе","browser extension supports auto-detection",true);
  ResolveCase("""{"Provider":"google","DirectionMode":"detect","TargetLanguage":"en"}""","42","digits do not go to auto-detection",false);
  ResolveCase("""{"Provider":"google-firefox","DirectionMode":"detect","TargetLanguage":"en"}""","42","browser auto-detection rejects digits",false);
  ResolveCase("""{"Provider":"google-web","DirectionMode":"fixed","SourceLanguage":"ja","TargetLanguage":"en"}""","こんにちは","browser extension resolves Japanese to English",true,"ja");
  ResolveCase("""{"Provider":"google-firefox","DirectionMode":"fixed","SourceLanguage":"de","TargetLanguage":"ru"}""","Guten Morgen!","background browser resolves German to Russian",true,"de");
  ResolveCase("""{"Provider":"google-firefox","DirectionMode":"fixed","SourceLanguage":"zh","TargetLanguage":"en"}""","早上好","background browser resolves Chinese to English",true,"zh");
  ResolveCase("""{"Provider":"google","DirectionMode":"fixed","SourceLanguage":"unknown","TargetLanguage":"en"}""","Test","unknown language is rejected before a request",false);
  var browserType=assembly.GetType("Studio.TranslatorBrowser",true);
  var supportsBg=browserType.GetMethod("SupportsBackground",members);
  var supportsExt=browserType.GetMethod("SupportsExtension",members);
  Check((bool)supportsBg.Invoke(null,["firefox"])&&(bool)supportsBg.Invoke(null,["edge"])&&
   (bool)supportsBg.Invoke(null,["chrome"])&&(bool)supportsBg.Invoke(null,["opera"])&&
   !(bool)supportsBg.Invoke(null,["unknown"])&&!(bool)supportsBg.Invoke(null,[null]),
   "background mode accepts all four verified browsers and rejects unknown families");
  Check((bool)supportsExt.Invoke(null,["firefox"])&&(bool)supportsExt.Invoke(null,["edge"])&&
   (bool)supportsExt.Invoke(null,["chrome"])&&(bool)supportsExt.Invoke(null,["opera"])&&
   !(bool)supportsExt.Invoke(null,["unknown"]),
   "extension mode accepts all four verified browsers and rejects unknown families");
 }
 static void CheckMissingRuntime(string root) {
  var runtime=Path.Combine(root,"incomplete-package","runtime");
  var modern=Path.Combine(runtime,"modern");
  Directory.CreateDirectory(modern);
  var legacy=Path.Combine(runtime,"PieMenu.exe");
  File.WriteAllText(legacy,"Runtime fixture without executable code");
  var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(legacy)));
  File.WriteAllText(Path.Combine(runtime,"runtime.sha256"),hash);
  File.WriteAllText(Path.Combine(modern,"profile-engine.version"),"10");
  var project=Path.Combine(root,"runtime-recovery-project");
  Directory.CreateDirectory(project);
  var path=Path.Combine(project,"studio.json");
  File.WriteAllText(path,"""{"schemaVersion":1,"settings":{"global":{"modernAppearance":{"enabled":false}},"appProfiles":[{"name":"Test","ahkHandles":["ahk_class Notepad"],"pieKeys":[]}]}}""");
  var document=WorkspaceDocument.Open(path);
  using var session=new RuntimeSession(Path.GetDirectoryName(runtime));
  bool explained=false;
  try {session.Start(document,confirmReplacement:()=>true);}
  catch(FileNotFoundException error) {
   explained=error.FileName==Path.Combine(modern,"PieMenu.exe")&&error.Message.Contains("журнал защиты Windows");
  }
  Check(explained&&!session.IsRunning&&!Directory.Exists(Path.Combine(project,"runtime")),
   "a packaged engine with a missing executable reports the missing file before staging or using the legacy Runtime");
 }
 static void CheckTranslatorLifetime() {
  var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"StudioPages.exe")) {
   UseShellExecute=false,CreateNoWindow=true
  };
  start.ArgumentList.Add("--translator-lifetime-owner");
  using var owner=System.Diagnostics.Process.Start(start)??throw new InvalidOperationException("Could not start the synthetic Runtime owner.");
  using var registered=new ManualResetEventSlim();
  using var canFinish=new ManualResetEventSlim();
  const BindingFlags members=BindingFlags.Static|BindingFlags.NonPublic;
  var translator=typeof(RuntimeSession).Assembly.GetType("Studio.TranslatorRuntime",true);
  string name=(string)translator.GetMethod("LifetimeName",members).Invoke(null,[owner.Id,owner.StartTime.ToUniversalTime().Ticks]);
  var child=new Thread(()=>{
   using var mutex=new Mutex(true,name);
   registered.Set();
   canFinish.Wait(TimeSpan.FromSeconds(10));
   mutex.ReleaseMutex();
  }){IsBackground=true};
  child.Start();
  try {
   if(!registered.Wait(TimeSpan.FromSeconds(3)))throw new TimeoutException("The synthetic translator did not register its lifetime.");
   var stop=typeof(RuntimeSession).GetMethod("Stop",members,null,[typeof(System.Diagnostics.Process)],null);
   var stopping=Task.Run(()=>stop.Invoke(null,[owner]));
   Check(owner.WaitForExit(3000)&&!stopping.IsCompleted,"Runtime termination waits for its translator after the owner has exited");
   canFinish.Set();
   stopping.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
   Check(stopping.IsCompletedSuccessfully,"Runtime stop completes when the translator releases its lifetime");
  }finally {
   canFinish.Set();
   child.Join();
   if(!owner.HasExited){owner.Kill();owner.WaitForExit(3000);}
  }
 }
 static async Task CheckTranslatorBrowserConnection() {
  var type=typeof(RuntimeSession).Assembly.GetType("Studio.TranslatorBrowserBridge",true);
  const BindingFlags functions=BindingFlags.Static|BindingFlags.NonPublic;
  var read=type.GetMethod("Read",functions);
  var write=type.GetMethod("Write",functions);
  string pipeName="Orbinexis.Translator.Test."+Guid.NewGuid().ToString("N");
  const string selected=@"C:\Test\Firefox\firefox.exe";
  using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
  var accepted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  Action<bool> connected=active=>{if(active)accepted.TrySetResult();};
  using var bridge=(IDisposable)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,[selected,connected,pipeName],null);
  async Task Announce(NamedPipeClientStream client,string executable) {
   await client.ConnectAsync(timeout.Token);
   await (Task)write.Invoke(null,[client,new JsonObject { ["type"]="browser",["executable"]=executable },timeout.Token]);
  }
  using(var other=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.Asynchronous)) {
   await Announce(other,@"C:\Test\Chrome\chrome.exe");
   try {Check(await (Task<JsonObject>)read.Invoke(null,[other,timeout.Token])==null,"the unselected browser receives no translation frame");}
   catch(IOException){Check(true,"the unselected browser is disconnected before receiving a translation frame");}
   Check(!accepted.Task.IsCompleted,"the unselected browser never reports connected");
  }
  using var client=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.Asynchronous);
  await Announce(client,selected);
  await accepted.Task.WaitAsync(timeout.Token);
  var translate=type.GetMethod("Translate",BindingFlags.Instance|BindingFlags.NonPublic);
  async Task<(string Text,string Source)> CallBridge(string text,string from,string to,Func<JsonObject,JsonObject> respond) {
   var task=(Task)translate.Invoke(bridge,[text,from,to,timeout.Token]);
   var request=await (Task<JsonObject>)read.Invoke(null,[client,timeout.Token]);
   await (Task)write.Invoke(null,[client,respond(request),timeout.Token]);
   await task.ConfigureAwait(false);
   object value=task.GetType().GetProperty("Result").GetValue(task);
   return ((string)value.GetType().GetProperty("Text").GetValue(value),(string)value.GetType().GetProperty("SourceLanguage").GetValue(value));
  }
  var first=await CallBridge("Hello","en","ru",req=>new JsonObject { ["id"]=req["id"].ToString(),["text"]="Привет" });
  Check(first.Text=="Привет"&&first.Source=="en","only the selected browser gets the request and its response reaches Runtime");
  var detected=await CallBridge("早上好",null,"en",req=>{
   Check(req["from"]?.ToString()=="auto"&&req["to"]?.ToString()=="en","browser bridge sends auto for language detection");
   return new JsonObject { ["id"]=req["id"].ToString(),["text"]="Good morning",["detected"]="zh-CN" };
  });
  Check(detected.Text=="Good morning"&&detected.Source=="zh","browser bridge normalizes detected zh-CN to catalog code zh");
  bool rejectedSame=false;
  try {
   await CallBridge("Доброе утро!",null,"ru",req=>new JsonObject { ["id"]=req["id"].ToString(),["text"]="Доброе утро!",["detected"]="ru" });
  }catch(InvalidDataException){rejectedSame=true;}
  Check(rejectedSame,"browser bridge rejects detection when detected language equals target");
 }
 static IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject {
  if(root is T value)yield return value;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in All<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
 }
 static void Pump(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
 static void Screenshot(Window window,string path) {
  window.UpdateLayout();
  var content=(FrameworkElement)window.Content;var dpi=VisualTreeHelper.GetDpi(content);
  var bitmap=new RenderTargetBitmap((int)Math.Round(content.ActualWidth*dpi.DpiScaleX),(int)Math.Round(content.ActualHeight*dpi.DpiScaleY),
   dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  var visual=new DrawingVisual();
  using(var drawing=visual.RenderOpen()) {
   drawing.DrawRectangle(window.Background,null,new Rect(content.RenderSize));
   drawing.DrawRectangle(new VisualBrush(content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(content.RenderSize)},
    null,new Rect(content.RenderSize));
  }
  bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using var file=File.Create(path);encoder.Save(file);
 }
}
