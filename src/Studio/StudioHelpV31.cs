using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

public sealed partial class StudioWindow {
 UIElement BuildHelpPageV31() {
  var page=new StackPanel{MaxWidth=1160};
  var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};title.Children.Add(new TextBlock{Text="Справка",FontSize=27,FontWeight=FontWeights.SemiBold});
  var subtitle=new TextBlock{Text="Выберите задачу или найдите ответ по ключевым словам.",FontSize=12.5,Margin=new Thickness(0,6,0,0)};subtitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");title.Children.Add(subtitle);page.Children.Add(new Border{MinHeight=85,Child=title});
  var search=new TextBox{Margin=new Thickness(0,0,0,17)};System.Windows.Automation.AutomationProperties.SetName(search,"Поиск по справке");page.Children.Add(StudioV31Theme.SearchField(search,"Например, как записать макрос"));
  var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new GridLength(.8,GridUnitType.Star)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(17)});columns.ColumnDefinitions.Add(new(){Width=new GridLength(1.35,GridUnitType.Star)});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});columns.RowDefinitions.Add(new(){Height=GridLength.Auto});page.Children.Add(columns);
  var topics=new StackPanel{Margin=new Thickness(20)};var left=Card(topics,"OrbitSurface");left.VerticalAlignment=VerticalAlignment.Top;columns.Children.Add(left);
  var detail=new StackPanel();var right=new StackPanel();Grid.SetColumn(right,2);columns.Children.Add(right);var article=Card(detail,"OrbitSurface");article.Padding=new Thickness(30);article.Margin=new Thickness(0,0,0,17);right.Children.Add(article);
  var useful=new StackPanel{Margin=new Thickness(20)};useful.Children.Add(new TextBlock{Text="Полезные клавиши",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)});
  foreach(var item in new[]{("Найти команду","Ctrl + K"),("Сохранить проект","Ctrl + S"),("Отменить правку","Ctrl + Z"),("Показать дерево меню","Ctrl + Shift + F1"),("Показать свойства","Ctrl + Shift + F2")}) {
   var row=new DockPanel{Margin=new Thickness(0,0,0,8)};var keys=new TextBlock{Text=item.Item2,FontSize=12,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted)};DockPanel.SetDock(keys,Dock.Right);row.Children.Add(keys);row.Children.Add(new TextBlock{Text=item.Item1});useful.Children.Add(row);
  }
  var guide=new WrapPanel{Margin=new Thickness(0,12,0,0)};useful.Children.Add(guide);Command(guide,"Полное руководство",ShowHelp);right.Children.Add(Card(useful,"OrbitSurface"));
  var entries=new (string Group,string Title,string Body,string Action,Action Run)[]{
   ("Первое меню","Как изменить действие сектора?","Откройте редактор и выберите сектор на круге или в списке слева. Справа задайте подпись, выберите действие и заполните его параметры.\n\nНажмите «Тест меню», чтобы попробовать навигацию без запуска программ. Esc завершит тест. Сохраните изменения сочетанием Ctrl + S.","Открыть редактор",()=>Navigate(StudioPage.Menus)),
   ("Первое меню","Как вернуться из подменю?","Нажмите на центр подменю со стрелкой. Меню вернётся на предыдущий уровень по пути открытия. В корневом меню стрелка не показывается.","Открыть редактор",()=>Navigate(StudioPage.Menus)),
   ("Первое меню","Как поменять иконку?","Выберите сектор, затем нажмите на значок рядом с подписью. В библиотеке выберите иконку и нажмите «Назначить». Изменение попадёт в черновик проекта.","Библиотека иконок",()=>Navigate(StudioPage.Icons)),
   ("Настройка","Почему выбран этот профиль?","Откройте «Профили» и укажите процесс и контекст в симуляции. Результат покажет победившее правило и причины пропуска остальных профилей. Симуляция не меняет активное окно или профиль Runtime.","Открыть профили",()=>Navigate(StudioPage.Profiles)),
   ("Настройка","Как записать макрос?","В разделе «Макросы» выберите «Записи» и нажмите «Записать макрос». После отсчёта выполните действия и завершите запись. Сохраните её как цепочку. Шаги можно редактировать и проверять в общем графе.","Открыть макросы",()=>Navigate(StudioPage.Macros)),
   ("Настройка","Как настроить жест мыши?","Откройте «Макросы» → «Жесты». Нарисуйте маршрут и назначьте сектор. Следующий штрих продолжает маршрут. Нажмите на точку, чтобы изменить продолжение с неё. Тренировка проверяет образец без выполнения команды.","Открыть жесты",()=>{macroTabIndex=1;Navigate(StudioPage.Macros);}),
   ("Настройка","Как вставить готовый текст?","Создайте шаблон текста. В редакторе сектора выберите действие текстового шаблона и свяжите его с записью. Переменные даты, времени и буфера подставляются при выполнении.","Открыть шаблоны",()=>Navigate(StudioPage.Templates)),
   ("Настройка","Как включить автозагрузку?","Откройте «Настройки» → «Runtime» и включите «Запускать вместе с Windows». Рядом показаны фактический путь и состояние регистрации запуска.","Настройки Runtime",()=>OpenSettingsTab(1)),
   ("Устранение проблем","Почему после сохранения работает старое меню?","Сохранение записывает проект на диск. Для применения новой версии к работающему меню требуется перезапуск Runtime. Studio сохраняет черновик и запрашивает подтверждение замены работающей сессии.","Сравнить изменения",OpenChangesDialog),
   ("Устранение проблем","Где посмотреть нагрузку программы?","В «Диагностике» показана сумма процессов Orbinexis с отдельными группами Studio, Runtime и модулей. Показатели компьютера находятся в карточке «Вся система». На Главной CPU и RAM относятся к программе.","Открыть диагностику",()=>Navigate(StudioPage.Diagnostics))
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
   var actions=new WrapPanel();detail.Children.Add(actions);var open=Command(actions,entry.Action,entry.Run);open.IsEnabled=document!=null||index>=7;open.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  }
  string group=null;
  for(int i=0;i<entries.Length;i++) {
   int index=i;var entry=entries[i];if(group!=entry.Group){group=entry.Group;topics.Children.Add(new TextBlock{Text=group,FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted),Margin=new Thickness(4,i==0?0:18,0,8)});}
   var button=Command(topics,entry.Title,()=>Select(index));
   button.Content=new TextBlock{Text=entry.Title,TextWrapping=TextWrapping.Wrap};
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
  search.TextChanged+=(_,_)=>{int first=-1;for(int i=0;i<buttons.Count;i++){bool match=buttons[i].Text.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase);buttons[i].Button.Visibility=match?Visibility.Visible:Visibility.Collapsed;if(match&&first<0)first=i;}if(first>=0)Select(first);else{detail.Children.Clear();detail.Children.Add(new TextBlock{Text="Ответов не найдено. Попробуйте другое слово.",TextWrapping=TextWrapping.Wrap});}};
  columns.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=720;Grid.SetColumnSpan(left,wide?1:3);Grid.SetColumn(right,wide?2:0);Grid.SetRow(right,wide?0:1);Grid.SetColumnSpan(right,wide?1:3);right.Margin=wide?new Thickness(0):new Thickness(0,17,0,0);};Select(0);return InspectorScroll(page);
 }
}
