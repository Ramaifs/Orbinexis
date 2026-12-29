using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Studio;

internal static class TranslatorSurface {
 internal static SolidColorBrush Color(string hex) {
  var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
  brush.Freeze();
  return brush;
 }
 internal static void Apply(FrameworkElement view,bool light) {
  foreach(var (key,day,night) in new[]{
   ("OrbitCanvas","#F4F4FA","#101117"),("OrbitSurface","#FFFFFF","#191B24"),
   ("OrbitControl","#EDEDF6","#222431"),("OrbitStroke","#DCDDEA","#303341"),
   ("OrbitControlStroke","#DCDDEA","#303341"),("OrbitText","#212133","#F4F4FB"),
   ("OrbitMuted","#62657A","#A8ADBF"),("OrbitAccent","#6841C7","#BDA9FF"),
   ("OrbitFocus","#6841C7","#BDA9FF"),("OrbitControlFocus","#6841C7","#BDA9FF"),
   ("OrbitSelection","#EEE7FF","#302943"),("OrbitAccentText","#FFFFFF","#211738"),
   ("TranslatorWell","#F8F8FD","#14151E"),("TranslatorMint","#14715E","#74DEBF"),
   ("TranslatorResultBg","#F5F1FF","#1E1B31"),("TranslatorResultBorder","#8566D6","#9E89F0")
  })view.Resources[key]=Color(light?day:night);
  view.SetResourceReference(TextElement.ForegroundProperty,"OrbitText");
 }
 internal static Border Card(UIElement content,Thickness padding=default,double radius=17) {
  var frame=new Border{Child=content,Padding=padding,CornerRadius=new(radius),BorderThickness=new(1)};
  frame.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  frame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  return frame;
 }
 internal static TextBlock Text(string text,double size=14,bool strong=false,string color="OrbitText") {
  var label=new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  if(strong)label.FontWeight=FontWeights.SemiBold;
  label.SetResourceReference(TextBlock.ForegroundProperty,color);
  return label;
 }
 internal static Border Rule() {
  var rule=new Border{Height=1,Margin=new(0,14,0,14)};
  rule.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  return rule;
 }
 internal static Button Button(string caption,Action action,bool primary=false,string tip=null) {
  var button=new Button{Content=caption,Padding=new(10,6,10,6),Margin=new(0,0,5,0),ToolTip=tip};
  StyleButton(button,primary,tip,action);
  return button;
 }
 internal static Button IconButton(string iconName,Action action,string tip,double iconSize=14,bool primary=false,bool filled=false) {
  var button=new Button{Content=TranslatorIcons.Create(iconName,iconSize,filled:filled),Width=32,Height=31,Padding=new(0),Margin=new(0,0,5,0),ToolTip=tip};
  StyleButton(button,primary,tip,action);
  return button;
 }
 internal static Button ActionButton(string iconName,string caption,Action action,bool primary=false,string tip=null,double iconSize=14) {
  var button=new Button{Content=TranslatorIcons.WithText(iconName,caption,iconSize,gap:6),Padding=new(10,6,10,6),Margin=new(0,0,5,0),ToolTip=tip??caption};
  StyleButton(button,primary,tip??caption,action);
  return button;
 }
 static void StyleButton(Button button,bool primary,string tip,Action action) {
  if(primary) {
   button.Background=Color("#BAA3FF");
   button.Foreground=Color("#211738");
   button.BorderThickness=new(0);
   button.FontWeight=FontWeights.SemiBold;
  }
  if(tip!=null)AutomationProperties.SetName(button,tip);
  button.Click+=(_,_)=>action();
 }
}

internal sealed record TranslatorPreviewSettings(bool Enabled,string Provider,string Direction,string From,string To,string Layout,
 TranslatorTone Tone,int TextSize,bool ShowOriginal,string Shortcut,bool Automatic,int Delay,string CustomInstruction="",
 Func<TranslatorPreferences> LivePreferencesProvider=null);

internal sealed class TranslatorStudioPreview : Border {
 static readonly (string Name,string Layout)[] modes={("A  ·  Обычный","standard"),("B  ·  Компактный","minimal"),("C  ·  Расширенный","expanded")};
 static readonly Lazy<Dictionary<string,string[]>> sampleText=new(()=>{
  using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/Studio;component/Assets/TranslatorPreview.json")).Stream;
  return JsonSerializer.Deserialize<Dictionary<string,string[]>>(stream);
 });
 readonly ComboBox scenario;
 readonly StackPanel scene=new(){MaxWidth=510,VerticalAlignment=VerticalAlignment.Center};
 readonly DockPanel footer=new(){Margin=new(17,11,15,11)};
 readonly TextBlock modeText;
 readonly Action<string> changeLayout;
 readonly Action showWindowSettings;
 readonly Action showProviderSettings;
 readonly Action enable;
 readonly DispatcherTimer pause;
 readonly TranslatorSpeech previewSpeech;
 TranslatorPreviewSettings settings;
 TranslatorTone? selectedTone;
 readonly HashSet<TranslatorTone> shownTones=new();
 bool hidden,replaced,retried,regenerated;
 int sampleSource;
 string liveInput="Привет, как дела?";
 string liveResult;
 string liveMeta;
 string liveError;
 TranslatorSynonymGroup[] liveSynonyms;
 bool liveBusy;
 CancellationTokenSource liveWork;

 internal TranslatorStudioPreview(Action<string> changeLayout,Action showWindowSettings,Action showProviderSettings,Action enable) {
  this.changeLayout=changeLayout;this.showWindowSettings=showWindowSettings;this.showProviderSettings=showProviderSettings;this.enable=enable;
  previewSpeech=new TranslatorSpeech(Dispatcher,_=>{});
  Unloaded+=(_,_)=>{liveWork?.Cancel();previewSpeech.Stop();};
  CornerRadius=new(17);BorderThickness=new(1);
  SetResourceReference(BackgroundProperty,"OrbitSurface");
  SetResourceReference(BorderBrushProperty,"OrbitStroke");
  var chrome=new DockPanel();
  var header=new DockPanel{Margin=new(19,12,17,12)};
  scenario=new ComboBox{MinWidth=138,MaxWidth=182,ItemsSource=new[]{"Переписка","Длинный текст","Только чтение","Защищённое поле","Ошибка сервиса","Живой тест"},SelectedIndex=0};
  AutomationProperties.SetName(scenario,"Сценарий предпросмотра");
  scenario.SelectionChanged+=(_,_)=>Reset();
  DockPanel.SetDock(scenario,Dock.Right);header.Children.Add(scenario);
  header.Children.Add(TranslatorIcons.WithText("display","Предпросмотр",17,17,true,"OrbitText",gap:9));
  DockPanel.SetDock(header,Dock.Top);chrome.Children.Add(header);
  DockPanel.SetDock(footer,Dock.Bottom);chrome.Children.Add(footer);
  var stage=new Grid{MinHeight=465,ClipToBounds=true};
  stage.Children.Add(new Image{
   Source=new BitmapImage(new Uri("pack://application:,,,/Studio;component/Assets/TranslatorPreview.png")),
   Stretch=Stretch.UniformToFill
  });
  scene.Margin=new(24,22,24,66);
  stage.Children.Add(scene);
  var nav=new StackPanel{Orientation=Orientation.Horizontal};
  var prevBtn=TranslatorSurface.IconButton("left",()=>Cycle(-1),"Предыдущий вид",13);
  prevBtn.Foreground=Brushes.White;prevBtn.Background=Brushes.Transparent;prevBtn.BorderThickness=new(0);
  var nextBtn=TranslatorSurface.IconButton("right",()=>Cycle(1),"Следующий вид",13);
  nextBtn.Foreground=Brushes.White;nextBtn.Background=Brushes.Transparent;nextBtn.BorderThickness=new(0);nextBtn.Margin=new(0);
  nav.Children.Add(prevBtn);
  modeText=TranslatorSurface.Text("",13,true);
  modeText.Foreground=Brushes.White;
  modeText.MinWidth=132;modeText.TextAlignment=TextAlignment.Center;
  nav.Children.Add(modeText);
  nav.Children.Add(nextBtn);
  stage.Children.Add(new Border{Child=nav,Padding=new(5,3,5,3),CornerRadius=new(22),Margin=new(0,0,0,14),
   Background=TranslatorSurface.Color("#EA171529"),BorderBrush=TranslatorSurface.Color("#557D769B"),BorderThickness=new(1),
   HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom});
  chrome.Children.Add(stage);
  Child=chrome;
  pause=new DispatcherTimer();
  pause.Tick+=(_,_)=>{pause.Stop();hidden=false;Render();};
 }

 TranslationCardTheme theme=TranslationCardTheme.Find("dark");
 Brush artwork;
 double artOpacity;
 internal void SetCard(string id,Brush background,double opacity){
  theme=TranslationCardTheme.Find(id);artwork=background;artOpacity=opacity;
 }
 internal void Present(TranslatorPreviewSettings next) {
  if(settings!=null&&(settings.From!=next.From||settings.To!=next.To||settings.Tone!=next.Tone||
     settings.Provider!=next.Provider||settings.Direction!=next.Direction||settings.CustomInstruction!=next.CustomInstruction)) {
   selectedTone=null;shownTones.Clear();replaced=false;retried=false;regenerated=false;
  }
  settings=next;
  Render();
 }
 void Reset() {
  pause?.Stop();liveWork?.Cancel();liveBusy=false;liveError=null;
  hidden=replaced=retried=regenerated=false;sampleSource=0;
  selectedTone=null;shownTones.Clear();Render();
 }
 void Cycle(int step) {
  int index=Array.FindIndex(modes,mode=>mode.Layout==settings.Layout);
  changeLayout(modes[(Math.Max(0,index)+step+modes.Length)%modes.Length].Layout);
 }
 async void RunLiveTranslation() {
  if(settings==null||string.IsNullOrWhiteSpace(liveInput))return;
  liveWork?.Cancel();
  var cts=new CancellationTokenSource();
  liveWork=cts;
  liveBusy=true;
  liveError=null;
  Render();
  try {
   var prefs=settings.LivePreferencesProvider?.Invoke()??new TranslatorPreferences {
    Provider=settings.Provider,DirectionMode=settings.Direction,SourceLanguage=settings.From,TargetLanguage=settings.To,
    DefaultTone=settings.Tone,CustomInstruction=settings.CustomInstruction
   };
   if(TranslatorService.IsBrowser(prefs.Provider)) {
    liveResult=null;
    liveMeta=null;
    liveSynonyms=null;
    liveError="Для мгновенного теста в Studio выберите Google Translate · HTTP, API или локальную модель.";
   }else {
    var pair=TranslatorLanguages.Resolve(prefs,liveInput.Trim());
    var res=(await TranslationEngine.Run(prefs,[liveInput.Trim()],pair,prefs.DefaultTone,cts.Token))[0];
    if(cts.IsCancellationRequested)return;
    liveResult=res.Text;
    liveSynonyms=res.Synonyms;
    string caption=TranslatorService.Providers.FirstOrDefault(p=>p.Value==prefs.Provider).Caption??prefs.Provider;
    liveMeta=res.FromCache?$"{caption} · Кэш (<1 мс)":$"{caption} · {res.ElapsedMs} мс";
   }
  }catch(OperationCanceledException){}
  catch(Exception ex) {
   if(!cts.IsCancellationRequested)liveError=ex.Message;
  }finally {
   if(ReferenceEquals(liveWork,cts)){liveBusy=false;Render();}
   cts.Dispose();
  }
 }
 string SampleForTone(Dictionary<string,string[]> samples,string from,string to,TranslatorTone style,int example) {
  string longTail(string code)=>example==1?" "+samples[code][5]:"";
  return style switch {
   TranslatorTone.Neutral=>samples[to][2]+longTail(to),
   TranslatorTone.Conversational=>samples[to][3]+longTail(to),
   TranslatorTone.Business=>samples[to][4]+longTail(to),
   TranslatorTone.GrammarFix=>samples[from][2]+longTail(from),
   TranslatorTone.Natural=>samples[to][regenerated?2:3]+longTail(to),
   TranslatorTone.Rewrite=>samples[to][regenerated?3:4]+longTail(to),
   TranslatorTone.Custom=>string.IsNullOrWhiteSpace(settings.CustomInstruction)
    ?samples[to][2]+longTail(to)
    :samples[to][regenerated?4:3]+longTail(to),
   _=>samples[to][2]+longTail(to)
  };
 }
 Border BuildResultCard(UIElement content,Thickness margin) {
  var resCard=new Border {
   Child=content,CornerRadius=new(10),BorderThickness=new(1.25),Padding=new(11,8,11,8),Margin=margin
  };
  resCard.SetResourceReference(Border.BackgroundProperty,"TranslatorResultBg");
  resCard.SetResourceReference(Border.BorderBrushProperty,"TranslatorResultBorder");
  return resCard;
 }
 void Render() {
  if(settings==null)return;
  var samples=sampleText.Value;
  bool compact=settings.Layout=="minimal",expanded=settings.Layout=="expanded";
  modeText.Text=modes.FirstOrDefault(mode=>mode.Layout==settings.Layout).Name??modes[0].Name;
  string to=samples.ContainsKey(settings.To??"")?settings.To:"en";
  var sourceOptions=samples.Keys.Where(code=>code!=to).ToArray();
  string from=settings.Direction==TranslatorLanguages.Fixed&&samples.ContainsKey(settings.From??"")?settings.From:sourceOptions[sampleSource%sourceOptions.Length];
  int example=scenario.SelectedIndex;
  bool liveMode=example==5;
  bool blocked=example==3,readOnly=example==2,failed=example==4&&!retried;
  var supportedTones=TranslatorLanguages.SupportedTones(settings.Provider);
  bool supportsStyles=supportedTones.Length>1;
  bool canRegenerate=TranslatorLanguages.SupportsCustomInstruction(settings.Provider);
  TranslatorTone tone=supportsStyles?TranslatorLanguages.CoerceTone(settings.Provider,selectedTone??settings.Tone):TranslatorTone.Neutral;
  shownTones.Add(tone);
  string original=liveMode?liveInput:SampleForTone(samples,from,from,TranslatorTone.Neutral,example);
  string result=liveMode?(liveResult??"Нажмите «Перевести», чтобы проверить реальную скорость ответа."):SampleForTone(samples,from,to,tone,example);
  scene.Children.Clear();footer.Children.Clear();
  var editor=new StackPanel();
  var (editorIcon,editorCaption)=new[]{("chat","Сообщение"),("book","Черновик письма"),("book","Режим чтения"),("shield","Пароль"),("chat","Сообщение"),("sparkles","Живой тренажёр")}[Math.Clamp(example,0,5)];
  var editorTitle=TranslatorIcons.WithText(editorIcon,editorCaption,14,13,false,brush:TranslatorSurface.Color("#E4E1F4"),gap:7);
  editorTitle.Margin=new(0,0,0,9);
  editor.Children.Add(editorTitle);
  if(liveMode) {
   var inputRow=new DockPanel();
   var runBtn=Button(liveBusy?"…":"Перевести",RunLiveTranslation,true);
   runBtn.IsEnabled=!liveBusy;
   runBtn.Margin=new(8,0,0,0);
   DockPanel.SetDock(runBtn,Dock.Right);
   inputRow.Children.Add(runBtn);
   var liveBox=new TextBox {
    Text=liveInput,FontSize=13.5,AcceptsReturn=false,
    Background=TranslatorSurface.Color("#1D1E2E"),Foreground=Brushes.White,
    BorderBrush=TranslatorSurface.Color("#444963"),CaretBrush=Brushes.White,Padding=new(9,6,9,6)
   };
   AutomationProperties.SetName(liveBox,"Текст для живого теста");
   liveBox.TextChanged+=(_,_)=>{liveInput=liveBox.Text;};
   liveBox.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;RunLiveTranslation();}};
   inputRow.Children.Add(liveBox);
   editor.Children.Add(inputRow);
   var hint=TranslatorLayoutHelper.TrySuggestCorrection(liveInput);
   if(hint!=null) {
    var fixRow=new DockPanel{Margin=new(0,7,0,0)};
    var fixBtn=Button($"Исправить: «{hint.SuggestedText}»",()=>{liveInput=hint.SuggestedText;RunLiveTranslation();},true);
    fixBtn.Padding=new(8,3,8,3);fixBtn.FontSize=11.5;
    DockPanel.SetDock(fixBtn,Dock.Right);
    fixRow.Children.Add(fixBtn);
    fixRow.Children.Add(TranslatorSurface.Text("Обнаружена неверная раскладка",12,false,"OrbitAccent"));
    editor.Children.Add(fixRow);
   }
  }else {
   var selection=TranslatorSurface.Text("",14);
   selection.Inlines.Add(new Run(blocked?"••••••••••":replaced?result:original){
    Foreground=Brushes.White,Background=blocked||replaced?Brushes.Transparent:TranslatorSurface.Color("#69A187FA")});
   editor.Children.Add(selection);
  }
  var editorCard=TranslatorSurface.Card(editor,new(17,13,17,15),12);
  editorCard.Background=TranslatorSurface.Color("#D0151525");editorCard.BorderBrush=TranslatorSurface.Color("#647D769B");
  scene.Children.Add(editorCard);
  var body=new StackPanel();
  var face=new Grid();
  var artLayer=new Border{Background=artwork,Opacity=artOpacity,CornerRadius=new(13),IsHitTestVisible=false};
  face.Children.Add(artLayer);face.Children.Add(body);
  body.Margin=new(15,10,15,14);
  var popup=TranslatorSurface.Card(face,new(0),14);
  TranslatorSurface.Apply(popup,theme.Id=="light");
  popup.Background=theme.Surface;
  if(artwork!=null){
   popup.Resources["TranslatorResultBg"]=TranslatorSurface.Color(theme.Id=="light"?"#E8F5F1FF":"#B7161427");
   popup.Resources["TranslatorWell"]=TranslatorSurface.Color(theme.Id=="light"?"#E8F1F1F8":"#AF171723");
   popup.Resources["TranslatorResultBorder"]=TranslatorSurface.Color(theme.Accent);
  }
  popup.Margin=new(compact?20:expanded?0:10,10,compact?20:expanded?0:10,0);
  popup.MaxWidth=compact?380:expanded?560:465;
  popup.BorderBrush=TranslatorSurface.Color(theme.Accent);
  var speechBubble=new Grid();
  speechBubble.Children.Add(popup);
  if(!compact&&settings.Enabled&&!blocked&&!replaced&&!hidden&&!pause.IsEnabled) {
   var pointer=new Path{
    Data=Geometry.Parse("M 0 8 L 8 0 L 16 8"),StrokeThickness=1,Margin=new(37,3,0,0),
    HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false
   };
   pointer.Fill=theme.Surface;pointer.Stroke=popup.BorderBrush;
   speechBubble.Children.Add(pointer);
  }
  scene.Children.Add(speechBubble);
  if(pause.IsEnabled)body.Children.Add(TranslatorSurface.Text($"Пауза ввода · {settings.Delay} мс…"));
  else if(!settings.Enabled&&!liveMode)Status(body,"Переводчик выключен","Включить",enable);
  else if(blocked)body.Children.Add(TranslatorSurface.Text("Защищённое поле. Текст не считывается."));
  else if(replaced)Status(body,"Текст заменён","Вернуть оригинал",()=>{replaced=false;Render();});
  else if(hidden)Status(body,"Окно закрыто","Показать перевод",()=>{hidden=false;Render();});
  else {
   var head=new DockPanel();
   var tools=new StackPanel{Orientation=Orientation.Horizontal};
   if(!failed)tools.Children.Add(TranslatorSurface.IconButton("volume",async ()=>{
    if(!string.IsNullOrWhiteSpace(result))await previewSpeech.ToggleOrSpeakAsync("preview",result,to,settings.Provider);
   },$"Озвучить перевод ({TranslatorSpeech.EngineCaption(settings.Provider)})",13));
   if(!failed)tools.Children.Add(TranslatorSurface.IconButton("copy",()=>Copy(result),"Скопировать перевод",13));
   if(!failed&&canRegenerate)tools.Children.Add(TranslatorSurface.IconButton("refresh",()=>{regenerated=!regenerated;Render();},"Повторить генерацию",13));
   if(!failed) {
    if(expanded)tools.Children.Add(TranslatorSurface.IconButton("collapse",()=>changeLayout("standard"),"Свернуть",13));
    else tools.Children.Add(TranslatorSurface.IconButton("expand",()=>changeLayout("expanded"),"Развернуть",13));
   }
   if(!compact||failed)tools.Children.Add(TranslatorSurface.IconButton("gear",showWindowSettings,"Настройки окна",13));
   var closeBtn=TranslatorSurface.IconButton("close",()=>{hidden=true;Render();},"Закрыть перевод",13);
   closeBtn.Margin=new(0);
   tools.Children.Add(closeBtn);
   DockPanel.SetDock(tools,Dock.Right);head.Children.Add(tools);

   var langRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var langPill=new Border{CornerRadius=new(7),Padding=new(8,3,7,3),BorderThickness=new(1),Margin=new(0,0,7,0)};
   langPill.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
   langPill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   var pillInner=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   pillInner.Children.Add(TranslatorSurface.Text($"{from.ToUpperInvariant()} → {to.ToUpperInvariant()}",12.5,true,"OrbitAccent"));
   var chev=TranslatorIcons.Create("down",11,colorResource:"OrbitAccent");
   chev.Margin=new(4,1,0,0);
   pillInner.Children.Add(chev);
   langPill.Child=pillInner;
   langRow.Children.Add(langPill);
   if(!compact) {
    string service=liveMode&&!string.IsNullOrWhiteSpace(liveMeta)
     ?liveMeta
     :(TranslatorService.Providers.FirstOrDefault(item=>item.Value==settings.Provider).Caption??"")+(settings.Provider switch {"google-http"=>" · ~65 мс","microsoft-http"=>" · ~130 мс","yandex-http"=>" · ~150 мс",_=>""});
    var serviceText=TranslatorSurface.Text(service,12,false,"OrbitMuted");
    serviceText.TextTrimming=TextTrimming.CharacterEllipsis;serviceText.TextWrapping=TextWrapping.NoWrap;
    langRow.Children.Add(serviceText);
   }
   head.Children.Add(langRow);
   body.Children.Add(head);

   if(failed||(liveMode&&!string.IsNullOrWhiteSpace(liveError))) {
    var errText=TranslatorSurface.Text(liveMode?liveError:"Сервис не ответил. Выделение сохранено.");
    errText.Margin=new(0,8,0,0);
    body.Children.Add(errText);
    var actions=new WrapPanel{Margin=new(0,10,0,0)};
    actions.Children.Add(Button("Повторить",()=>{if(liveMode)RunLiveTranslation();else{retried=true;Render();}},true));
    actions.Children.Add(Button("Настроить подключение",showProviderSettings));
    body.Children.Add(actions);
   }else {
    if(settings.ShowOriginal&&!compact) {
     if(expanded) {
      string fromName=TranslatorLanguages.Find(from)?.Name??from.ToUpperInvariant();
      var srcHead=TranslatorSurface.Text($"Исходный текст  ·  {fromName}  ·  {original.Length} симв.",11.5,true,"OrbitMuted");
      srcHead.Margin=new(0,10,0,4);
      body.Children.Add(srcHead);
     }
     // White/crisp foreground and calm neutral container (matches upgraded TranslatorOverlay)
     var sourceCard=TranslatorSurface.Card(Scroll(TranslatorSurface.Text(original,13,false,"OrbitText"),expanded?105:65),new(10,7,10,7),9);
     sourceCard.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
     sourceCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
     sourceCard.Margin=new(0,expanded?0:10,0,0);
     body.Children.Add(sourceCard);
    }
    if(expanded&&supportsStyles&&!liveMode) {
     var list=new StackPanel{Margin=new(0,10,0,4)};
     list.Children.Add(TranslatorSurface.Text("Варианты стиля",12,true,"OrbitMuted"));
     foreach(var value in supportedTones) {
      var choice=new StackPanel();
      choice.Children.Add(TranslatorSurface.Text(TranslatorLanguages.ToneName(value),12,true,value==tone?"OrbitAccent":"OrbitMuted"));
      choice.Children.Add(TranslatorSurface.Text(shownTones.Contains(value)?SampleForTone(samples,from,to,value,example):"Показать вариант",
       value==tone?Math.Max(14,settings.TextSize-3):14,value==tone));
      var button=Button(TranslatorLanguages.ToneName(value),()=>{selectedTone=value;Render();});
      button.Content=choice;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Margin=new(0,4,0,0);
      if(value==tone)button.SetResourceReference(Control.BackgroundProperty,"OrbitSelection");
      list.Children.Add(button);
     }
     body.Children.Add(Scroll(list,185));
    }else if(expanded) {
     string toName=TranslatorLanguages.Find(to)?.Name??to.ToUpperInvariant();
     var resHead=TranslatorSurface.Text($"Перевод  ·  {toName}  ·  {result.Length} симв.",11.5,true,"OrbitAccent");
     resHead.Margin=new(0,10,0,4);
     body.Children.Add(resHead);
     body.Children.Add(BuildResultCard(Scroll(TranslatorSurface.Text(liveBusy?"Перевод…":result,settings.TextSize,true),155),new(0,0,0,10)));
    }else if(compact) {
     var compactRow=new DockPanel{Margin=new(0,8,0,0),LastChildFill=true};
     var compactAction=Button(readOnly||liveMode?"Скопировать":"Заменить  ·  Tab",()=>{if(readOnly||liveMode)Copy(result);else{replaced=true;Render();}},true);
     compactAction.Margin=new(10,0,0,0);
     DockPanel.SetDock(compactAction,Dock.Right);
     compactRow.Children.Add(compactAction);
     compactRow.Children.Add(BuildResultCard(Scroll(TranslatorSurface.Text(liveBusy?"Перевод…":result,Math.Min(settings.TextSize,20),true),80),new(0)));
     body.Children.Add(compactRow);
    }else {
     body.Children.Add(BuildResultCard(Scroll(TranslatorSurface.Text(liveBusy?"Перевод…":result,liveMode&&liveResult==null?14:settings.TextSize,liveResult!=null||!liveMode),145),new(0,10,0,10)));
    }
    if(liveMode&&liveSynonyms is {Length:>0}&&!compact) {
     var synRow=new WrapPanel{Margin=new(0,0,0,8)};
     int added=0;
     foreach(var g in liveSynonyms) {
      foreach(var term in g.Terms) {
       if(added>=6)break;
       string copyTerm=term;
       var chip=Button(copyTerm,()=>{liveResult=copyTerm;Copy(copyTerm);Render();});
       chip.Padding=new(8,2,8,2);chip.FontSize=11.5;chip.Margin=new(0,2,5,2);
       synRow.Children.Add(chip);
       added++;
      }
      if(added>=6)break;
     }
     body.Children.Add(synRow);
    }
    if(!compact) {
     var lower=new DockPanel{LastChildFill=true};
     var replace=Button(readOnly||liveMode?"Скопировать":"Заменить  ·  Tab",()=>{if(readOnly||liveMode)Copy(result);else{replaced=true;Render();}},true);
     DockPanel.SetDock(replace,Dock.Right);lower.Children.Add(replace);
     if(supportsStyles&&!expanded) {
      var picker=new ComboBox {
       ItemsSource=supportedTones.Select(TranslatorLanguages.ToneName).ToArray(),
       SelectedIndex=Math.Max(0,Array.IndexOf(supportedTones,tone)),
       HorizontalAlignment=HorizontalAlignment.Left,MinWidth=112
      };
      AutomationProperties.SetName(picker,"Стиль и режим текущего перевода");
      picker.SelectionChanged+=(_,_)=>{
       if(picker.SelectedIndex>=0&&picker.SelectedIndex<supportedTones.Length){selectedTone=supportedTones[picker.SelectedIndex];Render();}
      };
      lower.Children.Add(picker);
     }else {
      lower.Children.Add(TranslatorSurface.Text(supportsStyles?"Выбран режим: "+TranslatorLanguages.ToneName(tone)
       :expanded?"Один вариант · стили в Microsoft / DeepL API / LLM":"Один вариант",12,false,"OrbitMuted"));
     }
     body.Children.Add(lower);
    }
   }
  }
  var reset=TranslatorSurface.ActionButton("reset","Сбросить пример",Reset,iconSize:13);
  DockPanel.SetDock(reset,Dock.Right);footer.Children.Add(reset);
  var commands=new WrapPanel();
  var go=TranslatorSurface.ActionButton("play",liveMode?"Тест HTTP":"Перевести  "+settings.Shortcut,()=>{
   if(liveMode)RunLiveTranslation();else{hidden=replaced=false;Render();}
  },iconSize:13);
  go.IsEnabled=(settings.Enabled||liveMode)&&!blocked;commands.Children.Add(go);
  if(!liveMode) {
   var tryLive=TranslatorSurface.ActionButton("sparkles","Живой тест",()=>{scenario.SelectedIndex=5;},iconSize:13);
   commands.Children.Add(tryLive);
  }
  if(settings.Direction!=TranslatorLanguages.Fixed&&!blocked&&!liveMode)
   commands.Children.Add(TranslatorSurface.IconButton("swap",()=>{sampleSource++;ResetOutput();},"Изменить язык примера",13));
  if(settings.Automatic&&settings.Enabled&&!blocked&&!liveMode&&!TranslatorService.IsBrowser(settings.Provider))
   commands.Children.Add(Button($"Пауза {settings.Delay} мс",()=>{
    pause.Interval=TimeSpan.FromMilliseconds(Math.Clamp(settings.Delay,200,5000));pause.Start();Render();
   }));
  footer.Children.Add(commands);
 }
 void ResetOutput(){hidden=replaced=retried=false;Render();}
 static void Status(Panel body,string text,string caption,Action action) {
  var status=new DockPanel();
  var button=Button(caption,action);DockPanel.SetDock(button,Dock.Right);status.Children.Add(button);
  status.Children.Add(TranslatorSurface.Text(text));body.Children.Add(status);
 }
 static ScrollViewer Scroll(UIElement content,double height)=>new(){Content=content,MaxHeight=height,
  VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 static void Copy(string value) {
  try{Clipboard.SetText(value);}
  catch(System.Runtime.InteropServices.ExternalException){}
 }
 static Button Button(string caption,Action action,bool primary=false,string tip=null)=>TranslatorSurface.Button(caption,action,primary,tip);
}
