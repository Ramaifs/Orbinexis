using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

public sealed partial class StudioWindow {
 UIElement BuildHelpPageV31() {
  var page=new StackPanel{MaxWidth=1160};
  var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var titleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  titleRow.Children.Add(new TextBlock{Text="Справка",FontSize=27,FontWeight=FontWeights.SemiBold});
  var verBadge=Card(new TextBlock{Text=$"v{StudioDistribution.CurrentVersion}",FontSize=12,FontWeight=FontWeights.SemiBold},"OrbitControl");
  verBadge.CornerRadius=new CornerRadius(7);verBadge.Padding=new Thickness(8,3,8,3);verBadge.Margin=new Thickness(10,4,0,0);verBadge.VerticalAlignment=VerticalAlignment.Center;
  titleRow.Children.Add(verBadge);
  var tutBtn=Command(titleRow,"🎓 Визуальный туториал (3D)",InvokeOpenTutorial);
  tutBtn.Margin=new Thickness(14,2,0,0);
  tutBtn.Padding=new Thickness(12,5,12,5);
  AutomationProperties.SetName(tutBtn,"Открыть визуальный туториал из Справки");
  title.Children.Add(titleRow);
  var subtitle=new TextBlock{Text=$"Orbinexis Studio v{StudioDistribution.CurrentVersion} · выберите задачу или найдите ответ по ключевым словам.",FontSize=12.5,Margin=new Thickness(0,6,0,0)};
  subtitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");title.Children.Add(subtitle);page.Children.Add(new Border{MinHeight=85,Child=title});
  var search=new TextBox{Margin=new Thickness(0,0,0,17)};AutomationProperties.SetName(search,"Поиск по справке");page.Children.Add(StudioV31Theme.SearchField(search,"Например, как остановить меню или распознать китайский"));
  var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new GridLength(.8,GridUnitType.Star)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(17)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(1.35,GridUnitType.Star)});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});page.Children.Add(columns);
  var topics=new StackPanel{Margin=new Thickness(20)};var left=Card(topics,"OrbitSurface");left.VerticalAlignment=VerticalAlignment.Top;columns.Children.Add(left);
  var detail=new StackPanel();var right=new StackPanel();Grid.SetColumn(right,2);columns.Children.Add(right);var article=Card(detail,"OrbitSurface");article.Padding=new Thickness(30);article.Margin=new Thickness(0,0,0,17);right.Children.Add(article);

  var trPrefs=StudioPreferences.Load(StudioPreferences.DefaultPath).Translator;
  string trKey=string.IsNullOrWhiteSpace(trPrefs.TranslateKey)?"Ctrl + E":trPrefs.TranslateKey;
  string imgKey=string.IsNullOrWhiteSpace(trPrefs.ImageKey)?"Ctrl + Shift + E":trPrefs.ImageKey;
  string scrKey=string.IsNullOrWhiteSpace(trPrefs.ScreenKey)?"Ctrl + Shift + Y":trPrefs.ScreenKey;
  string spkKey=string.IsNullOrWhiteSpace(trPrefs.SpeakKey)?"Ctrl + Y":trPrefs.SpeakKey;

  var useful=new StackPanel{Margin=new Thickness(20)};useful.Children.Add(new TextBlock{Text="Полезные клавиши",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)});
  foreach(var item in new[]{
   ("Найти команду","Ctrl + K"),
   ("Сохранить проект","Ctrl + S"),
   ("Отменить правку","Ctrl + Z"),
   ("Показать дерево меню","Ctrl + Shift + F1"),
   ("Показать свойства","Ctrl + Shift + F2"),
   ("Перевести выделенное",trKey),
   ("Озвучить выделенное",spkKey),
   ("Перевести картинку",imgKey),
   ("Перевести экран (игры)",scrKey)
  }) {
   var row=new DockPanel{Margin=new Thickness(0,0,0,8)};var keys=new TextBlock{Text=item.Item2,FontSize=12,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)};DockPanel.SetDock(keys,Dock.Right);row.Children.Add(keys);row.Children.Add(new TextBlock{Text=item.Item1});useful.Children.Add(row);
  }
  var guide=new WrapPanel{Margin=new Thickness(0,12,0,0)};useful.Children.Add(guide);
  var guideBtn=Command(guide,"Полное руководство",ShowHelp);
  AutomationProperties.SetName(guideBtn,"Открыть полное руководство");
  right.Children.Add(Card(useful,"OrbitSurface"));
  var entries=new (string Group,string Title,string Body,string Action,Action Run,bool AlwaysEnabled)[]{
   ("Первое меню","Как изменить действие сектора?",
    "Откройте редактор и выберите сектор на круге или в списке слева.\nСправа задайте подпись, выберите действие и заполните его параметры.\n\nНажмите «Тест меню», чтобы попробовать навигацию без запуска программ.\nEsc завершит тест.\nСохраните изменения сочетанием Ctrl + S.",
    "Открыть редактор",()=>Navigate(StudioPage.Menus),false),
   ("Первое меню","Как вернуться из подменю?",
    "Нажмите на центр подменю со стрелкой либо выберите нужный уровень в навигационной цепочке сверху холста.\nПри возврате редактор восстановит выбранный сектор, масштаб и прокрутку инспектора.",
    "Открыть редактор",()=>Navigate(StudioPage.Menus),false),
   ("Первое меню","Как поменять иконку?",
    "Выберите сектор, затем нажмите на значок рядом с подписью.\nВ библиотеке выберите иконку и нажмите «Назначить».\nПотерянные пути иконок можно восстановить пакетно из папки.",
    "Библиотека иконок",()=>Navigate(StudioPage.Icons),false),
   ("Настройка","Почему выбран этот профиль?",
    "Откройте «Профили» → «Проверка» и выберите окно или введите имя процесса.\nРезультат покажет победившее правило и кнопки прямого перехода к условию, правилу или приоритету каждого пропущенного профиля.\nНа вкладке «Меню и клавиши» можно ограничить вызов меню дополнительной клавишей. Сам профиль выбирают правила окна или команда в трее.",
    "Открыть профили",()=>Navigate(StudioPage.Profiles),false),
   ("Настройка","Как записать макрос?",
    "В разделе «Макросы» выберите «Записи» и нажмите «Записать макрос».\nПосле отсчёта выполните действия и завершите запись (Esc или F12).\nПеред выполнением Studio показывает список внешних действий и останавливает макрос при смене активного окна.",
    "Открыть макросы",()=>Navigate(StudioPage.Macros),false),
   ("Настройка","Как настроить жест мыши?",
    "Откройте «Макросы» → «Жесты».\nНарисуйте маршрут и назначьте сектор.\nВ режиме тренировки показана наложенная траектория, первая точка расхождения и влияние шага, допуска и сглаживания.",
    "Открыть жесты",()=>{macroTabIndex=1;Navigate(StudioPage.Macros);},false),
   ("Настройка","Как вставить готовый текст?",
    "Создайте шаблон текста с переменными {{date}}, {{time}} и {{clipboard}}.\nРядом с редактором сразу отображается тестовый предпросмотр.\nРеальный буфер подставляется только после отдельного подтверждения.",
    "Открыть шаблоны",()=>Navigate(StudioPage.Templates),false),
   ("Настройка","Как включить автозагрузку?",
    "Откройте «Настройки» → «Runtime» и включите «Запускать вместе с Windows».\nРядом показаны фактический путь и состояние регистрации запуска.",
    "Настройки Runtime",()=>OpenSettingsTab(1),true),
   ("Устранение проблем","Как остановить меню?",
    "Остановить Runtime можно кнопкой в боковой панели или в разделе «Настройки» → «Runtime».\nЧтобы временно приостановить горячие клавиши без закрытия Runtime, нажмите правой кнопкой по значку Orbinexis в системном трее и выберите паузу.\nАктивную цепочку можно прервать клавишей Esc.",
    "Управление Runtime",()=>OpenSettingsTab(1),true),
   ("Устранение проблем","Как распознать китайский?",
    $"Откройте «Переводчик» → «Пакеты» → «Текст на изображениях» и загрузите языковой пакет OCR «Китайский».\nПервый пакет автоматически настроит Python 3.12 и RapidOCR.\nВыберите Auto или Local, сохраните настройки и перезапустите Runtime.\nПакеты также можно скачать прямо из окна перевода картинки ({imgKey}).",
    "Компоненты переводчика",()=>Navigate(StudioPage.Modules),true),
   ("Устранение проблем","Как освободить место?",
    "Откройте «Настройки» → «Оптимизация», чтобы очистить устаревшие сессии Runtime и старые установщики (активная и последняя рабочая сессии защищены).\nОтдельно в «Переводчик» → «Пакеты» можно очистить кэш переводов, удалить отдельные языки OCR или «Удалить весь локальный OCR» без потери словаря и других модулей.",
    "Очистка и оптимизация",()=>OpenSettingsTab(2),true),
   ("Устранение проблем","Почему после сохранения работает старое меню?",
    "Сохранение записывает проект на диск.\nДля применения новой версии к работающему меню требуется перезапуск Runtime.\nStudio сохраняет черновик и запрашивает подтверждение замены работающей сессии.",
    "Сравнить изменения",OpenChangesDialog,false),
   ("Устранение проблем","Где посмотреть нагрузку программы?",
    "В «Диагностике» показаны текущие значения и пики CPU/RAM за сессию, отметки запуска OCR и фонового браузера.\nТакже доступен экспорт обезличенного отчёта без текстов переводов.",
    "Открыть диагностику",()=>Navigate(StudioPage.Diagnostics),true)
  };
  var buttons=new List<(Button Button,string Text)>();
  void Select(int index) {
   foreach(var item in buttons) {
    item.Button.Tag=null;
    item.Button.SetResourceReference(BackgroundProperty,"OrbitCanvas");
    item.Button.SetResourceReference(BorderBrushProperty,"OrbitStroke");
    item.Button.FontWeight=FontWeights.Normal;
   }
   buttons[index].Button.Tag="Active";
   buttons[index].Button.SetResourceReference(BackgroundProperty,"OrbitSelection");
   buttons[index].Button.SetResourceReference(BorderBrushProperty,"OrbitAccent");
   buttons[index].Button.FontWeight=FontWeights.SemiBold;
   detail.Children.Clear();var entry=entries[index];
   detail.Children.Add(new TextBlock{Text=entry.Title,FontSize=24,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
   var body=new TextBlock{Text=entry.Body,FontSize=16,LineHeight=26,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,18)};body.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");detail.Children.Add(body);
   var actions=new WrapPanel();detail.Children.Add(actions);
   var open=Command(actions,entry.Action,entry.Run);
   open.IsEnabled=document!=null||entry.AlwaysEnabled;
   open.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   AutomationProperties.SetName(open,entry.Action);
   var demo=Command(actions,"Просмотреть пример",()=>StudioModalHost.Show(this,new HelpExampleWindow(entry.Title,this)));
   demo.Margin=new Thickness(10,0,0,0);
   AutomationProperties.SetName(demo,"Просмотреть пример");
  }
  string group=null;
  for(int i=0;i<entries.Length;i++) {
   int index=i;var entry=entries[i];if(group!=entry.Group){group=entry.Group;topics.Children.Add(new TextBlock{Text=group,FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted),Margin=new Thickness(4,i==0?0:18,0,8)});}
   var button=Command(topics,entry.Title,()=>Select(index));
   button.Content=new TextBlock{Text=entry.Title,TextWrapping=TextWrapping.Wrap};
   AutomationProperties.SetName(button,entry.Title);
   button.MinHeight=44;
   button.Padding=new Thickness(13,10,13,10);
   button.Margin=new Thickness(0,0,0,6);
   button.BorderThickness=new Thickness(1);
   button.HorizontalAlignment=HorizontalAlignment.Stretch;
   button.HorizontalContentAlignment=HorizontalAlignment.Left;
   button.SetResourceReference(BackgroundProperty,"OrbitCanvas");
   button.SetResourceReference(BorderBrushProperty,"OrbitStroke");
   button.FontWeight=FontWeights.Normal;
   buttons.Add((button,entry.Title+" "+entry.Body));
  }
  search.TextChanged+=(_,_)=>{int first=-1;for(int i=0;i<buttons.Count;i++){bool match=buttons[i].Text.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase);buttons[i].Button.Visibility=match?Visibility.Visible:Visibility.Collapsed;if(match&&first<0)first=i;}if(first>=0)Select(first);else{detail.Children.Clear();detail.Children.Add(new TextBlock{Text="Ответов не найдено.\nПопробуйте другое слово.",TextWrapping=TextWrapping.Wrap});}};
  columns.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=720;Grid.SetColumnSpan(left,wide?1:3);Grid.SetColumn(right,wide?2:0);Grid.SetRow(right,wide?0:1);Grid.SetColumnSpan(right,wide?1:3);right.Margin=wide?new Thickness(0):new Thickness(0,17,0,0);};Select(0);return InspectorScroll(page);
 }
}
