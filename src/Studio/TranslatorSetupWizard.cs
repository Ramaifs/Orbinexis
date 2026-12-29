using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

internal sealed class TranslatorSetupWizard : Window {
 readonly TranslatorPreferences initial;
 readonly bool light;
 readonly StackPanel stepBody=new();
 readonly StackPanel progressDots=new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
 readonly TextBlock stepCounter=TranslatorSurface.Text("",12.5,true,"OrbitAccent");
 readonly TextBlock stepTitle=TranslatorSurface.Text("",20,true);
 readonly TextBlock stepSubtitle=TranslatorSurface.Text("",13,false,"OrbitMuted");
 readonly TextBlock summaryText=TranslatorSurface.Text("",12.5,false,"OrbitMuted");
 readonly Button backBtn;
 readonly Button nextBtn;

 int step;
 int gamingMode;      // 0: desktop only, 1: story games (freeze), 2: online/anti-cheat (live + NoHook)
 int typingMode;      // 0: hotkey only + empty input, 1: auto pause in all apps + blacklist
 int learningMode;    // 0: quick translate only, 1: word lookup + vocabulary + Anki
 int engineMode;      // 0: Google HTTP fast keyless, 1: OPUS-MT offline, 2: Local LLM styles

 internal TranslatorPreferences Result { get; private set; }
 internal bool Applied { get; private set; }

 internal TranslatorSetupWizard(Window owner,TranslatorPreferences current,bool isLight) {
  initial=current;
  light=isLight;
  Owner=owner;
  Title="Настроить переводчик под меня";
  Width=590;
  MinWidth=520;
  MaxHeight=680;
  SizeToContent=SizeToContent.Height;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  ShowInTaskbar=false;
  ResizeMode=ResizeMode.NoResize;

  gamingMode=current.LiveScreen||current.NoHook?2:current.WindowOnly||current.CaptureEngine!="GDI"?1:0;
  typingMode=current.Automatic?1:0;
  learningMode=current.WordLookup?1:0;
  engineMode=current.Provider is "opus" or "gemma"?1:current.Provider is "local-llm" or "cloud-llm"?2:0;

  StudioTheme.Apply(this);
  Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Studio;component/TranslatorPrototypeTheme.xaml")});
  TranslatorSurface.Apply(this,light);
  SetResourceReference(BackgroundProperty,"OrbitSurface");

  var shell=new DockPanel{Margin=new(22,18,22,18)};

  // Header
  var header=new StackPanel{Margin=new(0,0,0,14)};
  var topRow=new DockPanel{Margin=new(0,0,0,8)};
  DockPanel.SetDock(progressDots,Dock.Right);
  topRow.Children.Add(progressDots);
  var badge=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var icon=TranslatorIcons.Create("sparkles",15,colorResource:"OrbitAccent");
  icon.Margin=new(0,0,7,0);
  badge.Children.Add(icon);
  badge.Children.Add(stepCounter);
  topRow.Children.Add(badge);
  header.Children.Add(topRow);
  header.Children.Add(stepTitle);
  stepSubtitle.Margin=new(0,4,0,0);
  header.Children.Add(stepSubtitle);
  DockPanel.SetDock(header,Dock.Top);
  shell.Children.Add(header);

  // Footer
  var footerWrap=new StackPanel{Margin=new(0,14,0,0)};
  var summaryBox=new Border{CornerRadius=new(10),BorderThickness=new(1),Padding=new(12,8,12,8),Margin=new(0,0,0,12)};
  summaryBox.SetResourceReference(Border.BackgroundProperty,"TranslatorWell");
  summaryBox.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  summaryBox.Child=summaryText;
  footerWrap.Children.Add(summaryBox);

  var footerButtons=new DockPanel{LastChildFill=false};
  var rightBtns=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  var cancelBtn=TranslatorSurface.Button("Отмена",()=>StudioModalHost.Close(this,false));
  cancelBtn.IsCancel=true;cancelBtn.Margin=new(0);cancelBtn.HorizontalAlignment=HorizontalAlignment.Left;
  backBtn=TranslatorSurface.Button("Назад",()=>{if(step>0){step--;RenderStep();}});
  backBtn.Margin=new(0,0,8,0);
  nextBtn=TranslatorSurface.Button("Далее",()=>{
   if(step<3){step++;RenderStep();return;}
   Result=BuildPreferences();
   Applied=true;
   StudioModalHost.Close(this,true);
  },true);
  nextBtn.Padding=new(16,7,16,7);
  rightBtns.Children.Add(backBtn);
  rightBtns.Children.Add(nextBtn);
  DockPanel.SetDock(rightBtns,Dock.Right);
  DockPanel.SetDock(cancelBtn,Dock.Left);
  footerButtons.Children.Add(rightBtns);
  footerButtons.Children.Add(cancelBtn);
  footerWrap.Children.Add(footerButtons);
  DockPanel.SetDock(footerWrap,Dock.Bottom);
  shell.Children.Add(footerWrap);

  shell.Children.Add(new ScrollViewer{Content=stepBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  Content=shell;
  RenderStep();
 }

 internal static TranslatorPreferences ApplyAnswers(TranslatorPreferences current,int gaming,int typing,int learning,int engine) {
  string provider=engine switch {
   1=>"opus",
   2=>"local-llm",
   _=>"google-http"
  };
  string googleMethod=engine==0?"google-http":current.GoogleMethod;
  bool freeze=gaming==1;
  bool live=gaming==2;
  bool windowOnly=gaming is 1 or 2;
  bool noHook=gaming==2;
  string capture=gaming==0?"GDI":"WGC";
  string ocr="Windows";
  string lookupKey=string.IsNullOrWhiteSpace(current.WordLookupKey)?"Ctrl + Alt + D":current.WordLookupKey;
  return current with {
   Enabled=true,
   Provider=provider,
   GoogleMethod=googleMethod,
   ScreenFreezeFrame=freeze,
   LiveScreen=live,
   WindowOnly=windowOnly,
   NoHook=noHook,
   CaptureEngine=capture,
   OcrEngine=ocr,
   AllowImageUpload=false,
   Automatic=typing==1,
   AutomaticCloud=typing==1,
   AutoAppFilterMode=TranslatorInput.FilterBlacklist,
   OpenOnEmptySelection=true,
   EmptyTranslateMode="single",
   WordLookup=learning==1,
   WordLookupKey=lookupKey
  };
 }

 TranslatorPreferences BuildPreferences()=>ApplyAnswers(initial,gamingMode,typingMode,learningMode,engineMode);

 void RenderStep() {
  stepBody.Children.Clear();
  progressDots.Children.Clear();
  for(int i=0;i<4;i++) {
   var dot=new Border {
    Width=i==step?24:8,Height=8,CornerRadius=new(4),Margin=new(4,0,0,0)
   };
   dot.SetResourceReference(Border.BackgroundProperty,i<=step?"OrbitAccent":"OrbitStroke");
   progressDots.Children.Add(dot);
  }
  stepCounter.Text=$"Настройка под вас · Шаг {step+1} из 4";
  backBtn.Visibility=step>0?Visibility.Visible:Visibility.Collapsed;
  nextBtn.Content=step==3?"Применить настройки":"Далее";

  switch(step) {
   case 0:
    stepTitle.Text="Используете переводчик в играх?";
    stepSubtitle.Text="Подберём безопасный захват экрана и скроем лишние игровые параметры, если они вам не нужны.";
    AddChoice("display","Нет, только программы, браузер и документы",
     "Лёгкий захват GDI и системный Windows OCR. Игровые настройки будут спрятаны в расширенном разделе.",
     gamingMode==0,()=>{gamingMode=0;RenderStep();});
    AddChoice("camera","Да, сюжетные и одиночные игры (с паузой кадра)",
     "Замораживает кадр при нажатии клавиши перевода экрана, изолирует окно игры через WGC.",
     gamingMode==1,()=>{gamingMode=1;RenderStep();});
    AddChoice("shield","Да, онлайн-игры и строгий античит (живой перевод)",
     "Включает живой перевод поверх экрана, WGC и режим без клавиатурного хука (системный RegisterHotKey).",
     gamingMode==2,()=>{gamingMode=2;RenderStep();});
    break;
   case 1: {
    string trKey=string.IsNullOrWhiteSpace(initial.TranslateKey)?"Ctrl + E":initial.TranslateKey;
    stepTitle.Text="Нужен автоперевод после паузы ввода?";
    stepSubtitle.Text=$"Перевод выделенного текста и ручной ввод по {trKey} работают всегда.\nАвтопоказ удобен для переписки.";
    AddChoice("keys","Только по горячей клавише (рекомендуется)",
     $"Выделенный текст переводится по {trKey}, а без выделения сразу открывается пустое окно для ввода своего слова.",
     typingMode==0,()=>{typingMode=0;RenderStep();});
    AddChoice("chat","Да, автоматически после паузы во всех программах",
     "Включает автопоказ при наборе текста везде, кроме защищённого чёрного списка (пароли, терминалы и ваши исключения).",
     typingMode==1,()=>{typingMode=1;RenderStep();});
    break;
   }
   case 2: {
    string lkKey=string.IsNullOrWhiteSpace(initial.WordLookupKey)?"Ctrl + Alt + D":initial.WordLookupKey;
    stepTitle.Text="Изучаете иностранный язык?";
    stepSubtitle.Text="Если словарь и карточки Anki не нужны, уберём их из интерфейса, чтобы ничего не мешало.";
    AddChoice("launch","Нет, нужен только быстрый перевод",
     "Минималистичный интерфейс: никаких кнопок импорта словарей, CSV и Anki на главном экране.",
     learningMode==0,()=>{learningMode=0;RenderStep();});
    AddChoice("book","Да — слово под курсором, личный словарь и Anki",
     $"Включает перевод слова под курсором ({lkKey}), сохранение в «Мои слова» и экспорт в Anki / CSV.",
     learningMode==1,()=>{learningMode=1;RenderStep();});
    break;
   }
   case 3:
    stepTitle.Text="Что важнее: скорость, офлайн или стили ИИ?";
    stepSubtitle.Text="Способ перевода и API-ключи можно изменить в любой момент на вкладке «Перевод».";
    AddChoice("globe","Максимальная скорость без API-ключей (рекомендуется)",
     "Прямой Google Translate HTTP (~60–120 мс) со словарными синонимами и автоматическим резервом через браузер.",
     engineMode==0,()=>{engineMode=0;RenderStep();});
    AddChoice("cpu","Полная приватность и работа без интернета (OPUS-MT)",
     "Локальный перевод RU ↔ EN прямо на процессоре. Ни один символ не отправляется в сеть.",
     engineMode==1,()=>{engineMode=1;RenderStep();});
    AddChoice("sparkles","Умный перевод со стилями через ИИ (LLM)",
     "7 режимов обработки: деловой, разговорный, исправление грамматики, естественное звучание и своя инструкция.",
     engineMode==2,()=>{engineMode=2;RenderStep();});
    break;
  }
  UpdateSummary();
 }

 void AddChoice(string iconName,string title,string description,bool selected,Action onSelect) {
  var row=new DockPanel();
  var badge=new Border{Width=34,Height=34,CornerRadius=new(9),Margin=new(0,0,12,0),VerticalAlignment=VerticalAlignment.Top};
  badge.SetResourceReference(Border.BackgroundProperty,selected?"OrbitAccent":"OrbitControl");
  badge.Child=TranslatorIcons.Create(iconName,16,colorResource:selected?"OrbitAccentText":"OrbitAccent");
  DockPanel.SetDock(badge,Dock.Left);
  row.Children.Add(badge);

  var checkDot=new Border{Width=20,Height=20,CornerRadius=new(10),BorderThickness=new(1.5),Margin=new(10,2,0,0),VerticalAlignment=VerticalAlignment.Top};
  checkDot.SetResourceReference(Border.BorderBrushProperty,selected?"OrbitAccent":"OrbitStroke");
  if(selected) {
   checkDot.SetResourceReference(Border.BackgroundProperty,"OrbitAccent");
   checkDot.Child=TranslatorIcons.Create("check",12,colorResource:"OrbitAccentText");
  }
  DockPanel.SetDock(checkDot,Dock.Right);
  row.Children.Add(checkDot);

  var textCol=new StackPanel();
  textCol.Children.Add(TranslatorSurface.Text(title,14.5,true));
  var sub=TranslatorSurface.Text(description,12.5,false,"OrbitMuted");
  sub.Margin=new(0,3,0,0);
  textCol.Children.Add(sub);
  row.Children.Add(textCol);

  var btn=new Button {
   Content=row,
   HorizontalContentAlignment=HorizontalAlignment.Stretch,
   Padding=new(13,11,13,11),
   Margin=new(0,0,0,9),
   BorderThickness=new(selected?1.5:1)
  };
  btn.SetResourceReference(BackgroundProperty,selected?"OrbitSelection":"TranslatorWell");
  btn.SetResourceReference(BorderBrushProperty,selected?"OrbitAccent":"OrbitStroke");
  AutomationProperties.SetName(btn,title);
  btn.Click+=(_,_)=>onSelect();
  stepBody.Children.Add(btn);
 }

 void UpdateSummary() {
  string trKey=string.IsNullOrWhiteSpace(initial.TranslateKey)?"Ctrl + E":initial.TranslateKey;
  string lkKey=string.IsNullOrWhiteSpace(initial.WordLookupKey)?"Ctrl + Alt + D":initial.WordLookupKey;
  var items=new List<string> {
   gamingMode switch {1=>"Игры: пауза кадра + WGC",2=>"Игры: Live + без хука (античит)",_=>"Программы и сайты"},
   typingMode==1?"Автопоказ: все приложения + Blacklist":$"Вызов: {trKey} (+ пустое окно)",
   learningMode==1?$"Словарь: {lkKey} + Anki":"Без лишних кнопок словаря",
   engineMode switch {1=>"Движок: OPUS-MT (офлайн)",2=>"Движок: Локальная LLM",_=>"Движок: Google HTTP (~60–120 мс)"}
  };
  summaryText.Text="Итоговая конфигурация: "+string.Join("  ·  ",items);
 }
}
