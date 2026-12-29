using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace Studio;

public sealed class MacroWindow : Window {
 const int MaxEvents=120;
 readonly ObservableCollection<MacroEvent> events=new();
 readonly Stopwatch clock=new();
 readonly DispatcherTimer countdown=new(){Interval=TimeSpan.FromSeconds(1)};
 readonly HashSet<int> held=new();
 readonly TextBox name=new(){Text="Новый макрос"};
 readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};
 readonly DataGrid grid=new(){AutoGenerateColumns=false,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single};
 readonly Hook keyboardProc,mouseProc;
 IntPtr keyboard,mouse;
 int seconds,mouseButtons;
 long previous,lastMove;
 bool stopQueued;
 Action refreshCaptureState;
 public JsonObject Result{get;private set;}

 public MacroWindow() {
  Title="Запись макроса";Width=880;Height=650;MinWidth=560;MinHeight=440;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  keyboardProc=KeyboardEvent;mouseProc=MouseEvent;
  StudioTheme.Apply(this);
  var root=new DockPanel{Margin=new Thickness(16)};Content=root;
  var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
  var title=new DockPanel{Margin=new Thickness(0,0,0,16)};
  var state=new TextBlock{Text="Готово",FontSize=12,VerticalAlignment=VerticalAlignment.Center};
  var badge=new Border{Child=state,CornerRadius=new CornerRadius(8),Padding=new Thickness(10,5,10,5),VerticalAlignment=VerticalAlignment.Center};badge.SetResourceReference(Border.BackgroundProperty,"OrbitControl");DockPanel.SetDock(badge,Dock.Right);title.Children.Add(badge);
  title.Children.Add(new TextBlock{Text="Запись макроса",FontSize=26,FontWeight=FontWeights.SemiBold});top.Children.Add(title);
  var info=new StackPanel{Margin=new Thickness(16)};
  info.Children.Add(new TextBlock{Text="Название записи",FontSize=12,Margin=new Thickness(0,0,0,5)});info.Children.Add(name);
  message.Text="Начните запись, затем переключитесь в нужное окно. Esc или F12 останавливает запись.";message.FontSize=12;message.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");info.Children.Add(message);
  var infoCard=new Border{Child=info,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,12)};infoCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");infoCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");top.Children.Add(infoCard);
  var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
  Button Add(string label,Action operation) {
   var button=new Button{Content=label,Margin=new Thickness(0,4,8,0),Padding=new Thickness(12,7,12,7)};buttons.Children.Add(button);
   System.Windows.Automation.AutomationProperties.SetName(button,label);
   button.Click+=(_,_)=>{try{operation();}catch(Exception error){message.Text=error.Message;}refreshCaptureState?.Invoke();};return button;
  }
  var start=Add("Начать запись",()=>{if(keyboard!=IntPtr.Zero||countdown.IsEnabled)return;seconds=3;message.Text="Запись начнётся через 3 секунды.";countdown.Start();});start.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  var stop=Add("Остановить",()=>EndRecording());
  var remove=Add("Удалить шаг",()=>{if(keyboard==IntPtr.Zero&&grid.SelectedItem is MacroEvent step)events.Remove(step);});
  var clear=Add("Очистить",()=>{if(keyboard==IntPtr.Zero&&!countdown.IsEnabled)events.Clear();});
  var save=Add("Сохранить как цепочку",()=>{if(keyboard!=IntPtr.Zero||countdown.IsEnabled)return;grid.CommitEdit(DataGridEditingUnit.Row,true);Result=CreateChain(name.Text,events);StudioModalHost.Close(this,true);});save.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  Add("Отмена",()=>StudioModalHost.Close(this,false));
  var eventHead=new DockPanel{Margin=new Thickness(14,12,14,10)};
  var eventCount=new TextBlock{FontSize=12,VerticalAlignment=VerticalAlignment.Center};eventCount.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(eventCount,Dock.Right);eventHead.Children.Add(eventCount);
  eventHead.Children.Add(new TextBlock{Text="Шаги записи",FontWeight=FontWeights.SemiBold,FontSize=16});
  var body=new DockPanel();DockPanel.SetDock(eventHead,Dock.Top);body.Children.Add(eventHead);
  var gridCard=new Border{Child=body,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(0,0,0,8)};gridCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");gridCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");root.Children.Add(gridCard);
  grid.BorderThickness=new Thickness(0);grid.HeadersVisibility=DataGridHeadersVisibility.Column;grid.GridLinesVisibility=DataGridGridLinesVisibility.Horizontal;
  grid.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");grid.SetResourceReference(Control.ForegroundProperty,"OrbitText");grid.SetResourceReference(DataGrid.RowBackgroundProperty,"OrbitSurface");grid.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty,"OrbitControl");grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty,"OrbitStroke");
  var headerStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
  headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("OrbitControl")));
  headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("OrbitMuted")));
  headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("OrbitStroke")));
  headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0,0,0,1)));
  headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,9,8,9)));grid.ColumnHeaderStyle=headerStyle;
  grid.CanUserSortColumns=false;grid.CanUserResizeRows=false;
  grid.Margin=new Thickness(10,0,10,0);grid.MinRowHeight=34;body.Children.Add(grid);grid.ItemsSource=events;
  grid.Columns.Add(new DataGridTextColumn{Header="Пауза, мс",Width=110,Binding=new Binding(nameof(MacroEvent.Delay)){UpdateSourceTrigger=UpdateSourceTrigger.LostFocus}});
  grid.Columns.Add(new DataGridTextColumn{Header="Действие",Width=new DataGridLength(1,DataGridLengthUnitType.Star),Binding=new Binding(nameof(MacroEvent.Kind)){Converter=new MacroKindCaption()},IsReadOnly=true});
  grid.Columns.Add(new DataGridTextColumn{Header="Код / кнопка",Width=150,Binding=new Binding("."){Converter=new MacroDetailCaption()},IsReadOnly=true});
  grid.Columns.Add(new DataGridTextColumn{Header="X",Width=65,Binding=new Binding(nameof(MacroEvent.X)),IsReadOnly=true});
  grid.Columns.Add(new DataGridTextColumn{Header="Y",Width=65,Binding=new Binding(nameof(MacroEvent.Y)),IsReadOnly=true});
  refreshCaptureState=()=>{
   bool recording=keyboard!=IntPtr.Zero,waiting=countdown.IsEnabled;
   state.Text=recording?"Идёт запись":waiting?$"Начало через {seconds} с":events.Count>0?"Проверка записи":"Готово";
   state.SetResourceReference(TextBlock.ForegroundProperty,recording?"OrbitError":waiting?"OrbitHomeStatusWarning":"OrbitHomeStatusOk");
   eventCount.Text=$"{events.Count} из {MaxEvents} событий · {events.Sum(e=>e.Delay)} мс";
   start.IsEnabled=!recording&&!waiting;stop.IsEnabled=recording||waiting;remove.IsEnabled=!recording&&!waiting&&grid.SelectedItem!=null;clear.IsEnabled=save.IsEnabled=!recording&&!waiting&&events.Count>0;
  };
  events.CollectionChanged+=(_,_)=>refreshCaptureState();grid.SelectionChanged+=(_,_)=>refreshCaptureState();
  grid.CellEditEnding+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>refreshCaptureState()));
  grid.SizeChanged+=(_,e)=>{grid.Columns[3].Visibility=grid.Columns[4].Visibility=e.NewSize.Width<650?Visibility.Collapsed:Visibility.Visible;};refreshCaptureState();
  countdown.Tick+=(_,_)=>{
   if(--seconds>0){message.Text=$"Запись начнётся через {seconds} с.";refreshCaptureState();return;}
   countdown.Stop();
   try{BeginRecording();}catch(Exception error){EndRecording();message.Text=error.Message;}
  };
  root.Unloaded+=(_,_)=>EndRecording(false);
  Closed+=(_,_)=>EndRecording(false);
 }
 void BeginRecording() {
  events.Clear();held.Clear();mouseButtons=0;previous=lastMove=0;stopQueued=false;
  keyboard=SetWindowsHookEx(13,keyboardProc,GetModuleHandle(null),0);
  mouse=SetWindowsHookEx(14,mouseProc,GetModuleHandle(null),0);
  if(keyboard==IntPtr.Zero||mouse==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
  clock.Restart();grid.IsEnabled=false;message.Text="Идёт запись. Esc или F12 останавливает запись.";refreshCaptureState?.Invoke();
 }
 void EndRecording(bool activate=true) {
  countdown.Stop();clock.Stop();
  if(keyboard!=IntPtr.Zero){UnhookWindowsHookEx(keyboard);keyboard=IntPtr.Zero;}
  if(mouse!=IntPtr.Zero){UnhookWindowsHookEx(mouse);mouse=IntPtr.Zero;}
  refreshCaptureState?.Invoke();
  if(!activate)return;
  grid.IsEnabled=true;message.Text=$"Записано {events.Count} шагов. Паузы можно изменить в таблице.";
  if(IsLoaded)Activate();
 }
 void Record(MacroEvent step) {
  if(events.Count>=MaxEvents){QueueStop();return;}
  long now=clock.ElapsedMilliseconds;
  step.Delay=events.Count==0?0:(int)Math.Min(60000,now-previous);
  events.Add(step);previous=now;
  if(events.Count==MaxEvents)QueueStop();
 }
 void QueueStop(){if(stopQueued)return;stopQueued=true;Dispatcher.BeginInvoke(new Action(()=>EndRecording()));}
 IntPtr KeyboardEvent(int code,IntPtr messageId,IntPtr data) {
  if(code>=0&&!stopQueued) {
   var input=Marshal.PtrToStructure<KeyData>(data);
   int message=messageId.ToInt32(),key=(int)input.Key;
   bool down=message is 0x100 or 0x104;
   if((input.Flags&0x10)==0) {
    if(key is 0x7B or 0x1B){if(down)QueueStop();return new IntPtr(1);}
    if(down?held.Add(key):held.Remove(key))Record(new(){Kind=down?"keyDown":"keyUp",Key=key});
   }
  }
  return CallNextHookEx(IntPtr.Zero,code,messageId,data);
 }
 IntPtr MouseEvent(int code,IntPtr messageId,IntPtr data) {
  if(code>=0&&!stopQueued) {
   var input=Marshal.PtrToStructure<MouseData>(data);
   if((input.Flags&1)==0) {
    int message=messageId.ToInt32();
    var step=new MacroEvent{X=input.X,Y=input.Y};
    if(message==0x200&&mouseButtons>0&&clock.ElapsedMilliseconds-lastMove>=35) {
     step.Kind="mouseMove";lastMove=clock.ElapsedMilliseconds;Record(step);
    }else if(message is >=0x201 and <=0x208 && message is not (0x203 or 0x206)) {
     bool down=message is 0x201 or 0x204 or 0x207;
     step.Kind=down?"mouseDown":"mouseUp";step.Button=message<=0x202?"Left":message<=0x205?"Right":"Middle";
     mouseButtons=Math.Max(0,mouseButtons+(down?1:-1));Record(step);
    }else if(message==0x20A) {
     step.Kind="wheel";step.Delta=unchecked((short)(input.Data>>16));Record(step);
    }
   }
  }
  return CallNextHookEx(IntPtr.Zero,code,messageId,data);
 }
 public static JsonObject CreateChain(string name,IReadOnlyCollection<MacroEvent> events) {
  if(string.IsNullOrWhiteSpace(name)||name.Length>120||events.Count is <1 or >MaxEvents)
   throw new InvalidOperationException("Укажите название до 120 символов и запишите от 1 до 120 событий.");
  if(events.Any(step=>step.Delay is <0 or >60000)||events.Sum(step=>step.Delay)>540000)
   throw new InvalidOperationException("Пауза должна быть от 0 до 60 секунд, суммарная длительность до 9 минут.");
  var chain=AutomationModel.Create(name.Trim());
  chain["studioMacro"]=true;chain["timeoutMs"]=Math.Max(30000,events.Sum(step=>step.Delay)+15000);
  var nodes=SettingsDocument.Array(chain,"nodes");
  var trigger=nodes[0].AsObject();var end=nodes[1].AsObject();nodes.RemoveAt(1);
  JsonObject previous=trigger;
  void Attach(JsonObject node){previous["next"]=node["id"].ToString();nodes.Add(node);previous=node;}
  double y=160;
  foreach(var step in events) {
   if(step.Delay>0){var pause=AutomationModel.Node("Delay",100,y);pause["delayMs"]=step.Delay;Attach(pause);y+=95;}
   var action=AutomationModel.Node("Action",100,y);action["name"]=step.Detail;action["action"]="macroInput";
   var data=new JsonObject{["kind"]=step.Kind};
   if(step.Kind is "keyDown" or "keyUp")data["key"]=step.Key;
   else {
    data["x"]=step.X;data["y"]=step.Y;
    if(step.Kind=="wheel")data["delta"]=step.Delta;
    if(step.Kind is "mouseDown" or "mouseUp")data["button"]=step.Button;
   }
   ActionParameters.Validate("macroInput",data);
   action["params"]=data;Attach(action);y+=95;
  }
  end["y"]=y;Attach(end);
  return chain;
 }
 public sealed class MacroEvent {
  public int Delay{get;set;}
  public string Kind{get;set;}
  public int Key{get;set;}
  public string Button{get;set;}
  public int X{get;set;}
  public int Y{get;set;}
  public int Delta{get;set;}
  public string Detail=>Kind is "keyDown" or "keyUp"?$"VK {Key:X2}":Kind=="wheel"?Delta.ToString():Button??"Перемещение";
 }
 [StructLayout(LayoutKind.Sequential)] struct KeyData {public uint Key,Scan,Flags,Time;public UIntPtr Extra;}
 [StructLayout(LayoutKind.Sequential)] struct MouseData {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
 delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
 [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,Hook callback,IntPtr module,uint thread);
 [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
 [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr message,IntPtr data);
}

internal sealed class MacroKindCaption : IValueConverter {
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>value?.ToString() switch {"keyDown"=>"Нажатие клавиши","keyUp"=>"Отпускание клавиши","mouseDown"=>"Нажатие кнопки мыши","mouseUp"=>"Отпускание кнопки мыши","mouseMove"=>"Перемещение мыши","wheel"=>"Прокрутка",_=>value?.ToString()??""};
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>Binding.DoNothing;
}
internal sealed class MacroDetailCaption : IValueConverter {
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture) {
  if(value is not MacroWindow.MacroEvent step)return "";
  return step.Kind is "keyDown" or "keyUp"?System.Windows.Input.KeyInterop.KeyFromVirtualKey(step.Key).ToString():step.Kind=="wheel"?step.Delta.ToString():step.Button switch {"Left"=>"Левая кнопка","Right"=>"Правая кнопка","Middle"=>"Средняя кнопка",_=>step.Detail};
 }
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>Binding.DoNothing;
}
