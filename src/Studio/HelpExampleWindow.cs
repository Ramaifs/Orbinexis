using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

internal sealed class HelpExampleWindow : Window {
 sealed record DemoStep(string Title,string Caption,int ActiveSector,string HighlightArea,string CalloutText,bool SubmenuLevel=false,string BadgeText=null);

 readonly DemoStep[] steps;
 int stepIndex;
 int interactiveSector;
 readonly TextBlock stepCounter=new(){FontSize=11.5,FontWeight=FontWeights.SemiBold};
 readonly TextBlock stepTitle=new(){FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};
 readonly TextBlock stepCaption=new(){FontSize=13.5,LineHeight=22,TextWrapping=TextWrapping.Wrap};
 readonly TextBlock interactiveFeedback=new(){FontSize=12.5,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
 readonly Canvas stage=new(){Width=440,Height=295,ClipToBounds=true};
 readonly StackPanel mockInspector=new();
 readonly StackPanel dotsRow=new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
 readonly Button prevBtn=new(){Content="← Назад",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0)};
 readonly Button nextBtn=new(){Content="Далее →",Padding=new Thickness(14,6,14,6)};

 internal HelpExampleWindow(string topicTitle,Window owner) {
  Title="Наглядный пример · "+topicTitle;
  Owner=owner;
  Width=820;Height=540;MinWidth=680;MinHeight=460;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  ShowInTaskbar=false;
  StudioTheme.Apply(this);

  steps=StepsFor(topicTitle);
  var root=new DockPanel{Margin=new Thickness(20)};Content=root;

  var header=new StackPanel{Margin=new Thickness(0,0,0,14)};
  stepCounter.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  stepCaption.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  header.Children.Add(stepCounter);
  header.Children.Add(stepTitle);
  header.Children.Add(stepCaption);
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);

  var footer=new DockPanel{Margin=new Thickness(0,14,0,0)};
  var navBtns=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  prevBtn.Click+=(_,_)=>{if(stepIndex>0){stepIndex--;Render();}};
  nextBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  nextBtn.Click+=(_,_)=>{if(stepIndex<steps.Length-1){stepIndex++;Render();}else StudioModalHost.Close(this,true);};
  var closeBtn=new Button{Content="Закрыть",IsCancel=true,Padding=new Thickness(12,6,12,6),Margin=new Thickness(8,0,0,0)};
  closeBtn.Click+=(_,_)=>StudioModalHost.Close(this,false);
  navBtns.Children.Add(prevBtn);navBtns.Children.Add(nextBtn);navBtns.Children.Add(closeBtn);
  DockPanel.SetDock(navBtns,Dock.Right);footer.Children.Add(navBtns);
  footer.Children.Add(dotsRow);
  DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);

  var body=new Grid();
  body.ColumnDefinitions.Add(new(){Width=new GridLength(460)});
  body.ColumnDefinitions.Add(new(){Width=new GridLength(16)});
  body.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});

  var stageCard=new Border{CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(10),Child=stage};
  stageCard.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  stageCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  body.Children.Add(stageCard);

  var rightPanel=new StackPanel();
  var inspLabel=new TextBlock{Text="ИНТЕРАКТИВНЫЙ ПРОТОТИП",FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)};
  inspLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  rightPanel.Children.Add(inspLabel);
  rightPanel.Children.Add(mockInspector);
  interactiveFeedback.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusOk");
  rightPanel.Children.Add(interactiveFeedback);
  var rightCard=new Border{CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(16),Child=new ScrollViewer{Content=rightPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
  rightCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  rightCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(rightCard,2);body.Children.Add(rightCard);

  root.Children.Add(body);
  AutomationProperties.SetName(stage,"Интерактивный прототип радиального меню");
  Render();
 }

 static DemoStep[] StepsFor(string title) {
  if(title.Contains("действие сектора",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Выберите сектор на прототипе","Нажмите на любой сектор на круге слева — он подсветится акцентным кольцом.\nСправа сразу откроются его свойства.",0,"sector","Сектор 1 выбран: можно менять подпись и действие"),
    new("2. Задайте подпись и действие","В инспекторе выберите тип команды (например, «Открыть программу», «Горячая клавиша» или «Подменю»).\nЗаполните путь или клавишу и проверьте результат.",1,"inspector","Действие: Открыть приложение → Code.exe"),
    new("3. Проверьте в «Тест меню» и сохраните","Нажмите «Тест меню» для безопасной проверки без запуска программ.\nEsc завершает тест, а Ctrl + S сохраняет проект.",2,"save","Тест пройден · Нажмите Ctrl + S для сохранения")
   ];
  }
  if(title.Contains("подменю",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Вход во вложенное подменю","Нажмите на сектор с типом «Подменю» — откроется внутренний уровень меню.\nСверху появится навигационная цепочка уровней.",1,"submenu","Уровень: Главное меню › Папки",SubmenuLevel:true),
    new("2. Возврат через центр или цепочку","Нажмите на центральную кнопку со стрелкой «←» на круге или кликните по нужному уровню в цепочке сверху.\nВыбранный сектор, масштаб и прокрутка восстановятся автоматически.",0,"hub","Нажмите на центр «←» на прототипе, чтобы вернуться",SubmenuLevel:true)
   ];
  }
  if(title.Contains("иконку",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Выберите нужный сектор","Кликните по сектору на круге слева.\nРядом с полем подписи отображается текущая иконка сектора.",2,"sector","Выбран сектор «Запуск»"),
    new("2. Назначьте иконку из библиотеки","Откройте «Библиотеку иконок», выберите значок и нажмите «Назначить».\nЕсли старые пути иконок потерялись, используйте «Восстановить из папки…».",2,"icon","Иконка обновлена · Поддерживаются PNG, ICO и вектор",BadgeText:"★")
   ];
  }
  if(title.Contains("профиль",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Правила и клавиша включения","Профиль выбирается по активному окну (EXE / класс) либо включается отдельной клавишей.\nДобавить приложение можно кнопкой «+ Из открытых окон…».",0,"profile","Правило: Приложение Code.exe · Приоритет #10"),
    new("2. Проверка в симуляции","В карточке «Какой профиль сработает?» укажите процесс и нажмите «Проверить выбор».\nСимуляция покажет победителя и причины пропуска остальных профилей.",1,"sim","✓ Сработал профиль «Разработка» (приоритет #10)")
   ];
  }
  if(title.Contains("остановить меню",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Остановка из Studio","Нажмите кнопку остановки Runtime в левой боковой панели или в «Настройки → Runtime».\nАктивную цепочку действий можно мгновенно прервать клавишей Esc.",0,"stop","Runtime остановлен · Горячие клавиши освобождены"),
    new("2. Временная пауза из трея","Нажмите правой кнопкой по значку Orbinexis в системном трее Windows и выберите «Приостановить горячие клавиши».\nRuntime останется в памяти, но клавиши временно не будут перехватываться.",3,"tray","Трей: пауза горячих клавиш без перезапуска")
   ];
  }
  if(title.Contains("китайский",StringComparison.OrdinalIgnoreCase)||title.Contains("освободить место",StringComparison.OrdinalIgnoreCase)) {
   return [
    new("1. Откройте кэш и пакеты OCR","В разделе «Переводчик» нажмите «Кэш и пакеты OCR» (или раскройте «Расширенные параметры и компоненты» на вкладке «Клавиши»).\nТам же находится кнопка «Открыть папку» с файлами пакетов.",0,"ocr","Папка: Settings\\Translation · Кэш и языки OCR"),
    new("2. Установка или безопасная очистка","Выберите язык (например, «Китайский») и нажмите «Загрузить» — Python 3.12 установится автоматически.\nДля очистки старых сессий откройте «Настройки → Оптимизация».",2,"clean","Активная и последняя рабочая сессии защищены")
   ];
  }
  return [
   new("1. Выберите элемент на прототипе","Нажмите на любой сектор на круге слева, чтобы увидеть, как меню реагирует на выбор.\nСправа отображается контекстная подсказка для выбранного шага.",0,"sector","Нажимайте на сектора и центр круга слева"),
   new("2. Примените настройку и проверьте","После настройки сохраните проект (Ctrl + S) и перезапустите Runtime, чтобы изменения сразу заработали.",2,"save","Готово к работе в Runtime")
  ];
 }

 void Render() {
  var step=steps[stepIndex];
  interactiveSector=step.ActiveSector;
  stepCounter.Text=$"ШАГ {stepIndex+1} ИЗ {steps.Length}";
  stepTitle.Text=step.Title;
  stepCaption.Text=step.Caption;
  prevBtn.IsEnabled=stepIndex>0;
  nextBtn.Content=stepIndex<steps.Length-1?"Далее →":"Понятно";
  interactiveFeedback.Text="Попробуйте кликнуть по секторам на круге слева.";

  dotsRow.Children.Clear();
  for(int i=0;i<steps.Length;i++) {
   var dot=new Ellipse{Width=i==stepIndex?18:8,Height=8,Margin=new Thickness(0,0,6,0)};
   dot.SetResourceReference(Shape.FillProperty,i==stepIndex?"OrbitAccent":"OrbitStroke");
   dotsRow.Children.Add(dot);
  }
  DrawPrototype(step);
 }

 void DrawPrototype(DemoStep step) {
  stage.Children.Clear();
  double cx=220,cy=152;

  if(step.SubmenuLevel) {
   var crumb=new Border{CornerRadius=new CornerRadius(7),Padding=new Thickness(10,4,10,4),BorderThickness=new Thickness(1)};
   crumb.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
   crumb.SetResourceReference(Border.BorderBrushProperty,"OrbitAccent");
   crumb.Child=new TextBlock{Text="Главное меню  ›  Папки  (нажмите на уровень или центр ←)",FontSize=11.5,FontWeight=FontWeights.SemiBold};
   Canvas.SetLeft(crumb,14);Canvas.SetTop(crumb,10);
   stage.Children.Add(crumb);
  }

  // Outer dial ring
  var ring=new Ellipse{Width=150,Height=150,StrokeThickness=1.5,StrokeDashArray=new DoubleCollection{4,4},Opacity=0.55};
  ring.SetResourceReference(Shape.StrokeProperty,"OrbitAccent");
  Canvas.SetLeft(ring,cx-75);Canvas.SetTop(ring,cy-75);
  stage.Children.Add(ring);

  string[] labels=step.SubmenuLevel
   ?["Документы","Проекты","Загрузки","Скриншоты"]
   :["Браузер","Редактор","Запуск","Профили"];
  (double dx,double dy)[] offsets=[(0,-96),(118,0),(0,96),(-118,0)];

  // Direction ray to active sector
  var targetOff=offsets[Math.Clamp(interactiveSector,0,3)];
  var ray=new Line{X1=cx,Y1=cy,X2=cx+targetOff.dx*0.62,Y2=cy+targetOff.dy*0.62,StrokeThickness=2.5};
  ray.SetResourceReference(Shape.StrokeProperty,"OrbitAccent");
  stage.Children.Add(ray);

  // Center hub
  var hubBtn=new Button {
   Content=step.SubmenuLevel?"←":"◎",
   Width=56,Height=56,FontSize=20,FontWeight=FontWeights.Bold,
   BorderThickness=new Thickness(2),Padding=new Thickness(0)
  };
  hubBtn.SetResourceReference(BackgroundProperty,"OrbitSurface");
  hubBtn.SetResourceReference(BorderBrushProperty,"OrbitAccent");
  hubBtn.Click+=(_,_)=>{
   interactiveFeedback.Text=step.SubmenuLevel
    ?"✓ Возврат на верхний уровень выполнен — редактор восстановил прошлый сектор."
    :"✓ Центр меню: в подменю клик сюда возвращает на уровень выше.";
  };
  Canvas.SetLeft(hubBtn,cx-28);Canvas.SetTop(hubBtn,cy-28);
  stage.Children.Add(hubBtn);

  // 4 clickable prototype sectors
  for(int i=0;i<4;i++) {
   int idx=i;
   bool active=idx==interactiveSector;
   string iconPrefix=active&&!string.IsNullOrEmpty(step.BadgeText)?step.BadgeText+" ":"";
   var btn=new Button {
    Content=iconPrefix+labels[i],
    MinWidth=104,Height=36,Padding=new Thickness(12,6,12,6),
    FontWeight=active?FontWeights.SemiBold:FontWeights.Normal,
    BorderThickness=new Thickness(active?1.8:1)
   };
   btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
   btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   btn.Click+=(_,_)=>{
    interactiveSector=idx;
    interactiveFeedback.Text=$"✓ Выбран сектор «{labels[idx]}» — справа обновились его параметры.";
    DrawPrototype(step);
   };
   Canvas.SetLeft(btn,cx+offsets[i].dx-52);
   Canvas.SetTop(btn,cy+offsets[i].dy-18);
   stage.Children.Add(btn);
  }

  // Right-side mock inspector readout
  mockInspector.Children.Clear();
  void Row(string k,string v) {
   var card=new Border{CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,8)};
   card.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
   card.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   var st=new StackPanel();
   var kl=new TextBlock{Text=k,FontSize=11};kl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   var vl=new TextBlock{Text=v,FontSize=13,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
   st.Children.Add(kl);st.Children.Add(vl);card.Child=st;
   mockInspector.Children.Add(card);
  }
  Row("Выбранный сектор",labels[Math.Clamp(interactiveSector,0,3)]);
  Row("Что происходит на этом шаге",step.CalloutText);
  Row("Подсказка","Нажмите «Далее →» для перехода к следующему шагу или кликните по любому сектору на круге.");
 }
}
