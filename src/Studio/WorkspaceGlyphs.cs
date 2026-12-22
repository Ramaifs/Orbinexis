using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Studio;

internal static class WorkspaceGlyphs {
 // Original 24-unit outlines from the v3.1 library, plus graph-specific symbols.
 static readonly Dictionary<string,string> paths=new(){
  ["Приложения"]="M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z",
  ["Калькулятор"]="M5 3h14v18H5zM8 7h8m-8 4h.3m3.7 0h.3m3.7 0h.3M8 14.5h.3m3.7 0h.3m3.7 0V18M8 18h.3m3.7 0h.3",
  ["Браузер"]="M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM2 12h20M12 2q-9 10 0 20 9-10 0-20Z",
  ["Терминал"]="M4 4h16q2 0 2 2v12q0 2-2 2H4q-2 0-2-2V6q0-2 2-2ZM6 9l3 3-3 3m6 0h5",
  ["Заметка"]="M15 4H5q-2 0-2 2v13q0 2 2 2h13q2 0 2-2v-7M9 12 19 2l3 3-10 10-4 1Z",
  ["Переводчик"]="M2 5h12M8 2v3m-3 3c1 3 4 6 7 7m0-10c-1 6-5 10-10 12m10 4 5-12 5 12m-8-4h6",
  ["Снимок"]="M3 9V4h5m8 0h5v5M3 15v5h5m8 0h5v-5M16 12a4 4 0 1 1-8 0 4 4 0 1 1 8 0Z",
  ["Папка"]="M2 6q0-2 2-2h5l2 3h9q2 0 2 2v9q0 2-2 2H4q-2 0-2-2zM3 10h18",
  ["Текст"]="M5 3h11l3 3v15H5zM9 8h6M9 12h6M9 16h4",
  ["Закрепить"]="M7 3h10l-1 8 4 4H4l4-4zM12 15v7",
  ["Копирование"]="M9 9h12v12H9zM5 15H3V3h12v2",
  ["Сохранение"]="M4 3h13l4 4v13q0 1-1 1H4q-1 0-1-1V4q0-1 1-1ZM8 3v6h8V3M7 21v-7h10v7",
  ["Ссылка"]="M8 11l-3 3a4 4 0 0 0 6 6l3-3m2-4 3-3a4 4 0 0 0-6-6l-3 3m-1 8 6-6",
  ["Слои"]="M2 7l10-5 10 5-10 5ZM2 12l10 5 10-5M2 17l10 5 10-5",
  ["Клавиши"]="M4 5h16q2 0 2 2v10q0 2-2 2H4q-2 0-2-2V7q0-2 2-2ZM6 9h.2M10 9h.2M14 9h.2M18 9h.2M6 12h.2M10 12h.2M14 12h.2M18 12h.2M8 15h8",
  ["Курсор"]="M4 3l16 7-7 3 6 6-2 2-6-6-3 6Z",
  ["Мышь"]="M5 10a7 7 0 0 1 14 0v5a7 7 0 0 1-14 0zM12 3v6",
  ["Макрос"]="M15 15l4 4 M4 3l6 17 2-7 7-2L4 3z M16 3v4 M20 5h-4",
  ["Меню"]="M10 3a9 9 0 1 0 11 11H10Z M14 2v8h8a9 9 0 0 0-8-8Z",
  ["Профиль"]="M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM4 21v-2a6 6 0 0 1 6-5h4a6 6 0 0 1 6 5v2",
  ["Параметры"]="M3 7h3m5 0h10M3 17h10m5 0h3M11 7a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0ZM18 17a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0Z",
  ["Настройки"]="M9 5V2h6v3l3 1 2-1 2 4-2 2v2l2 2-2 4-2-1-3 1v3H9v-3l-3-1-2 1-2-4 2-2v-2L2 9l2-4 2 1Z M15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0",
  ["Поиск"]="M18 10.5a7.5 7.5 0 1 1-15 0 7.5 7.5 0 1 1 15 0ZM16 16l5 5",
  ["Музыка"]="M9 17V5l12-2v12M9 9l12-2M9 17a3.5 3 0 1 1-7 0 3.5 3 0 1 1 7 0ZM21 15a3.5 3 0 1 1-7 0 3.5 3 0 1 1 7 0Z",
  ["Пуск"]="M6 4q0-2 2-1l13 8q1 1 0 2L8 21q-2 1-2-1Z",
  ["Пауза"]="M8 5v14M16 5v14",
  ["Стоп"]="M5 5h14v14H5Z",
  ["Громкость"]="M11 5 6 9H2v6h4l5 4ZM15.5 8.5a5 5 0 0 1 0 7m3-10a9 9 0 0 1 0 13",
  ["Камера"]="M4 7h3l2-3h6l2 3h3q1 0 1 1v10q0 1-1 1H4q-1 0-1-1V8q0-1 1-1Zm11.5 6a3.5 3.5 0 1 0-7 0 3.5 3.5 0 1 0 7 0",
  ["Изображение"]="M4 4h16q1 0 1 1v14q0 1-1 1H4q-1 0-1-1V5q0-1 1-1Zm5 5a1.5 1.5 0 1 0-3 0 1.5 1.5 0 1 0 3 0Zm12 6-5-5-10 10",
  ["Время"]="M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM12 6v6l4 2",
  ["Нагрузка"]="M2 12h5l3-9 4 18 3-9h5",
  ["История"]="M3 12a9 9 0 1 0 2.5-6L3 9m0-5v5h5m4-2v5l4 2",
  ["Цепочка"]="M3 3h7v6H3z M14 15h7v6h-7zM6 9v7q0 2 2 2h6m-4-12h6q2 0 2 2v3",
  ["Пакет"]="M3 7l9-5 9 5v10l-9 5-9-5ZM3 7l9 5 9-5m-9 5v10M7 5l9 5",
  ["Обновление"]="M20 9a8.6 8.6 0 0 0-16-1M20 4v5h-5m-11 6a8.6 8.6 0 0 0 16 1M4 20v-5h5",
  ["Просмотр"]="M2 12Q12-4 22 12 12 28 2 12ZM15 12a3 3 0 1 1-6 0 3 3 0 1 1 6 0Z",
  ["Фокус"]="M4 10V4h6m4 0h6v6M4 14v6h6m4 0h6v-6",
  ["Условие"]="M12 2 L22 12 12 22 2 12 Z M12 8 V13 M12 16 V16.2",
  ["Ветвление"]="M5 4 V17 Q5 20 8 20 H17 M5 11 H14 Q18 11 18 7 V4 M15 7 L18 4 21 7 M14 17 L17 20 14 23",
  ["Переменная"]="M8 4 Q5 4 5 8 Q5 12 2 12 Q5 12 5 16 Q5 20 8 20 M16 4 Q19 4 19 8 Q19 12 22 12 Q19 12 19 16 Q19 20 16 20 M10 10 L14 14 M14 10 L10 14",
  ["Удалить"]="M3 6 H21 M9 6 V3 H15 V6 M5 6 L6 21 H18 L19 6 M10 10 V17 M14 10 V17",
  ["Ввод"]="M5 5 V18 H18 M13 13 L18 18 13 23",
  ["Прокрутка"]="M12 2 V22 M7 7 L12 2 17 7 M7 17 L12 22 17 17",
 };
 internal static string Kind(JsonNode node)=>node?["type"]?.ToString() switch {
  "Trigger"=>"Пуск","End"=>"Стоп","Delay"=>"Время","Loop"=>"Обновление","Variable"=>"Переменная","Condition"=>"Условие","Branch"=>"Ветвление",
  _=>node?["action"]?.ToString() switch {
   "macroInput"=>node["params"]?["kind"]?.ToString() switch {"keyDown"=>"Клавиши","keyUp"=>"Ввод","mouseMove"=>"Курсор","wheel"=>"Прокрутка",_=>"Мышь"},
   "sendText"=>"Текст","sendKey"=>"Клавиши","mouseClick"=>"Мышь","openFolder"=>"Папка","openURL" or "openUrl"=>"Браузер","runFile" or "run"=>"Терминал","mediaControl"=>"Громкость","chain"=>"Цепочка",_=>"Приложения"
  }
 };
 internal static FrameworkElement Icon(string name,double size=16,string ink=null) {
  var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(paths.GetValueOrDefault(name,paths["Цепочка"])),StrokeThickness=1.7,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
  if(ink==null)p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"OrbitText");else p.Stroke=StudioTheme.Brush(ink);
  var c=new Canvas{Width=24,Height=24};c.Children.Add(p);return new Viewbox{Width=size,Height=size,Child=c,VerticalAlignment=VerticalAlignment.Center};
 }
 internal static FrameworkElement Row(string title,string note,string icon,string ink,string badge="›",FrameworkElement custom=null) {
  var row=new DockPanel{LastChildFill=true,MinHeight=37};
  var tint=StudioTheme.Brush(ink);tint.Opacity=.13;
  row.Children.Add(new Border{Width=34,Height=34,CornerRadius=new CornerRadius(9),Background=tint,Child=custom??Icon(icon,18,ink),Margin=new Thickness(0,0,10,0)});
  if(badge!=""){var b=new TextBlock{Text=badge,VerticalAlignment=VerticalAlignment.Center,FontSize=badge=="›"?18:11,Margin=new Thickness(6,0,0,0)};b.SetResourceReference(TextBlock.ForegroundProperty,badge=="›"?"OrbitMuted":"OrbitHomeStatusOk");DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);}
  var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  body.Children.Add(new TextBlock{Text=title,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold,ToolTip=title});
  if(note!=""){var sub=new TextBlock{Text=note,ToolTip=note,FontSize=11.5,Margin=new Thickness(0,4,0,0),TextTrimming=TextTrimming.CharacterEllipsis};sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");body.Children.Add(sub);}
  row.Children.Add(body);return row;
 }
 internal static DataTemplate Template(Func<object,FrameworkElement> render) {
  var item=new FrameworkElementFactory(typeof(ContentPresenter));
  item.SetBinding(ContentPresenter.ContentProperty,new System.Windows.Data.Binding("."){Converter=new RowConverter(render)});
  return new DataTemplate{VisualTree=item};
 }
 sealed class RowConverter(Func<object,FrameworkElement> render):System.Windows.Data.IValueConverter {
  public object Convert(object value,Type t,object p,System.Globalization.CultureInfo c)=>value==null||value==System.Windows.Data.BindingOperations.DisconnectedSource?null:render(value);
  public object ConvertBack(object value,Type t,object p,System.Globalization.CultureInfo c)=>System.Windows.Data.Binding.DoNothing;
 }
}
