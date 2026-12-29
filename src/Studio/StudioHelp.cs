using System.Windows;
using System.Windows.Controls;
namespace Studio;
public sealed partial class StudioWindow {
 void ShowHelp() {
  var dialog=new Window{Title="Справка Orbinexis Studio",Width=820,Height=680,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner};StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(20)};dialog.Content=root;
  var tools=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(tools,Dock.Top);root.Children.Add(tools);
  var categories=new ComboBox{ItemsSource=new[]{"Все темы","Меню и профили","Действия и ресурсы","Runtime"},SelectedIndex=0,MinWidth=185,Margin=new Thickness(0,0,8,0)};
  System.Windows.Automation.AutomationProperties.SetName(categories,"Темы справки");
  DockPanel.SetDock(categories,Dock.Left);tools.Children.Add(categories);
  var filter=new TextBox{ToolTip="Поиск по инструкциям"};System.Windows.Automation.AutomationProperties.SetName(filter,"Поиск по инструкциям");tools.Children.Add(filter);
  var content=new StackPanel();root.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var topics=new System.Collections.Generic.List<(string Title,string Text)>();
  using var reader=new System.IO.StreamReader(typeof(StudioWindow).Assembly.GetManifestResourceStream("Studio.Help"));
  foreach(var line in reader.ReadToEnd().Split('\n')) {
   var parts=line.Split('|');if(parts.Length<4||parts[1].Trim() is "Сценарий" or "---")continue;
   topics.Add((parts[1].Trim(),parts[2].Trim().Replace(". ",".\n")));
  }
  topics.Add(("Остановка макроса","Физический Escape останавливает воспроизведение и не передаётся приложению.\nEscape внутри макроса выполняется как обычный шаг.\nОстановка также доступна в трее: «Отменить цепочку действий»."));
  topics.Add(("Оформление меню","Нажмите «Оформление меню…» в главном окне.\nВыберите палитру и стиль карточек, затем примените изменения.\nСохраните проект и перезапустите меню.\n«Размеры и угол…» меняет геометрию выбранного меню."));
  static string Category(string title)=>title switch {
   "Положение «Частых программ»" or "Правка меню" or "Оформление" or "Оформление меню" or "Перенос" or "Условия профиля"=>"Меню и профили",
   "Трей" or "Мониторинг и конфликты" or "Остановка макроса"=>"Runtime",
   _=>"Действия и ресурсы"
  };
  void Refresh() {
   content.Children.Clear();
   foreach(var topic in topics) {
    if(categories.SelectedIndex>0&&Category(topic.Title)!=categories.SelectedItem as string)continue;
    if(!(topic.Title+" "+topic.Text).Contains(filter.Text.Trim(),System.StringComparison.CurrentCultureIgnoreCase))continue;
    content.Children.Add(Heading(topic.Title));
    content.Children.Add(new TextBlock{Text=topic.Text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,22),LineHeight=24});
   }
   if(content.Children.Count==0)content.Children.Add(new TextBlock{Text="По заданным фильтрам темы не найдены."});
  }
  categories.SelectionChanged+=(_,_)=>Refresh();filter.TextChanged+=(_,_)=>Refresh();Refresh();StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
}
