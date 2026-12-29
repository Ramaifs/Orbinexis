using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

internal sealed record RunningWindowInfo(string Exe,string Title,string ClassName) {
 public string Caption=>string.IsNullOrWhiteSpace(Title)?Exe:$"{Exe}  —  {Title}";
}

internal static class RunningWindowPicker {
 delegate bool EnumWindowsProc(IntPtr hwnd,IntPtr lParam);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumWindowsProc proc,IntPtr lParam);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder sb,int max);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder sb,int max);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();

 internal static RunningWindowInfo CaptureForeground() {
  IntPtr hwnd=GetForegroundWindow();
  if(hwnd==IntPtr.Zero)return null;
  GetWindowThreadProcessId(hwnd,out uint pid);
  if(pid==0)return null;
  string exe="";
  try {
   using var p=Process.GetProcessById((int)pid);
   exe=p.ProcessName+".exe";
  } catch {return null;}
  var tb=new StringBuilder(256);
  GetWindowText(hwnd,tb,tb.Capacity);
  var cb=new StringBuilder(256);
  GetClassName(hwnd,cb,cb.Capacity);
  return new(exe,tb.ToString().Trim(),cb.ToString().Trim());
 }

 internal static List<RunningWindowInfo> ListVisible() {
  var list=new List<RunningWindowInfo>();
  var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  int selfPid=Environment.ProcessId;
  EnumWindows((hwnd,_)=>{
   if(!IsWindowVisible(hwnd))return true;
   var tb=new StringBuilder(256);
   if(GetWindowText(hwnd,tb,tb.Capacity)<=0)return true;
   string title=tb.ToString().Trim();
   if(title.Length==0)return true;
   GetWindowThreadProcessId(hwnd,out uint pid);
   if(pid==0||pid==(uint)selfPid)return true;
   string exe="";
   try {
    using var p=Process.GetProcessById((int)pid);
    exe=p.ProcessName+".exe";
   } catch {return true;}
   var cb=new StringBuilder(256);
   GetClassName(hwnd,cb,cb.Capacity);
   string cls=cb.ToString().Trim();
   if(seen.Add(exe+"|"+title))list.Add(new(exe,title,cls));
   return true;
  },IntPtr.Zero);
  return list.OrderBy(w=>w.Exe,StringComparer.OrdinalIgnoreCase).ThenBy(w=>w.Title,StringComparer.OrdinalIgnoreCase).ToList();
 }

 internal static RunningWindowInfo Pick(Window owner,string title="Выберите открытое окно") {
  var items=ListVisible();
  var dlg=new Window {
   Owner=owner,Title=title,Width=520,Height=420,MinWidth=380,MinHeight=300,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false
  };
  StudioTheme.Apply(dlg);
  var root=new DockPanel{Margin=new Thickness(16)};dlg.Content=root;
  var head=new TextBlock{Text="Выберите приложение из списка открытых окон.\nИмя процесса, класс и заголовок подставятся автоматически.",TextWrapping=TextWrapping.Wrap,FontSize=12.5,Margin=new Thickness(0,0,0,10)};
  head.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);

  var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
  RunningWindowInfo chosen=null;
  var list=new ListBox{ItemsSource=items,DisplayMemberPath="Caption"};
  if(items.Count>0)list.SelectedIndex=0;
  var countdownBtn=new Button{Content="⏱ Захватить окно через 5 сек",Margin=new Thickness(0,0,8,0),Padding=new Thickness(12,6,12,6)};
  AutomationProperties.SetName(countdownBtn,"Захватить окно через 5 секунд");
  System.Windows.Threading.DispatcherTimer captureTimer=null;
  int remaining=5;
  countdownBtn.Click+=(_,_)=>{
   if(captureTimer!=null){captureTimer.Stop();captureTimer=null;countdownBtn.Content="⏱ Захватить окно через 5 сек";return;}
   remaining=5;
   countdownBtn.Content=$"Переключитесь на нужное окно… ({remaining})";
   captureTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   captureTimer.Tick+=(_,_)=>{
    remaining--;
    if(remaining>0){countdownBtn.Content=$"Переключитесь на нужное окно… ({remaining})";return;}
    captureTimer.Stop();captureTimer=null;
    chosen=CaptureForeground();
    if(chosen!=null)StudioModalHost.Close(dlg,true);
    else countdownBtn.Content="⏱ Захватить окно через 5 сек";
   };
   captureTimer.Start();
  };
  root.Unloaded+=(_,_)=>{captureTimer?.Stop();captureTimer=null;};
  var cancel=new Button{Content="Отмена",IsCancel=true,Margin=new Thickness(0,0,8,0),Padding=new Thickness(14,6,14,6)};
  var ok=new Button{Content="Выбрать",IsDefault=true,Padding=new Thickness(16,6,16,6)};
  ok.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  ok.Click+=(_,_)=>{chosen=list.SelectedItem as RunningWindowInfo;if(chosen!=null)StudioModalHost.Close(dlg,true);};
  list.MouseDoubleClick+=(_,_)=>{chosen=list.SelectedItem as RunningWindowInfo;if(chosen!=null)StudioModalHost.Close(dlg,true);};
  footer.Children.Add(countdownBtn);footer.Children.Add(cancel);footer.Children.Add(ok);
  DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  root.Children.Add(list);
  return StudioModalHost.Show(owner,dlg)==true?chosen:null;
 }
}

public sealed class ConditionWindow : Window {
 public JsonObject Result {get;private set;}
 readonly TreeView tree=new(){BorderThickness=new Thickness(0),Background=Brushes.Transparent};
 readonly ComboBox kind=new(){DisplayMemberPath="Name",SelectedValuePath="Code"},comparison=new(){ItemsSource=new[]{"eq","ne","contains","gt","gte","lt","lte"}};
 readonly TextBox name=new(),value=new();
 readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap};
 readonly TextBlock previewFormula=new(){TextWrapping=TextWrapping.Wrap,FontSize=13,FontWeight=FontWeights.Medium};
 readonly bool profileMode;
 readonly ComboBox constantChoice=new(){ItemsSource=new[]{"Всегда","Никогда"}};
 readonly TextBlock profileOperator=new(){VerticalAlignment=VerticalAlignment.Center,FontSize=12.5,FontWeight=FontWeights.SemiBold};
 readonly Border operatorBadge=new(){CornerRadius=new CornerRadius(7),Padding=new Thickness(10,4,10,4),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,6,0,6)};
 readonly Button pickWindowBtn=new(){Content="Выбрать из открытых окон…",Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,8,0,0),HorizontalAlignment=HorizontalAlignment.Left};
 readonly WrapPanel areaPresetsRow=new(){Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
 JsonObject selected;bool loading;
 static readonly (string Code,string Name)[] kinds={
  ("always","Всегда"),("exe","Активное приложение · EXE"),("class","Класс активного окна"),("title","Заголовок активного окна содержит"),("screenArea","Область экрана (x1,y1,x2,y2)"),("windowExists","Окно существует"),("key","Клавиша удерживается"),("variable","Переменная"),("fileExists","Файл существует"),("folderExists","Папка существует"),("clipboardText","В буфере есть текст"),("clipboardContains","Текст буфера содержит"),("appRunning","Приложение запущено"),("timeRange","Время в диапазоне"),("lastResult","Последнее действие успешно")};

 public ConditionWindow(JsonObject condition,IReadOnlyCollection<string> allowedKinds=null) {
  profileMode=allowedKinds!=null;
  Result=(JsonObject)condition.DeepClone();
  Title=profileMode?"Условия профиля":"Условие · AND / OR / NOT";
  MinWidth=520;MinHeight=400;
  Width=Math.Min(860,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));
  Height=Math.Min(650,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));
  ResizeMode=ResizeMode.CanResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  StudioTheme.Apply(this);

  Border Card(UIElement child,Thickness pad,Thickness margin,string bg="OrbitSurface") {
   var b=new Border{Child=child,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=pad,Margin=margin};
   b.SetResourceReference(Border.BackgroundProperty,bg);
   b.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   return b;
  }

  var root=new DockPanel{Margin=new Thickness(18)};Content=root;

  // Header + live readable formula preview
  var header=new StackPanel{Margin=new Thickness(0,0,0,12)};
  header.Children.Add(new TextBlock{Text=profileMode?"Условия профиля":"Конструктор условий",FontSize=21,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock {
   Text=profileMode
    ?"Выберите правило слева. Объедините его с другими или сделайте исключением."
    :"Собирайте логические группы AND, OR и NOT.\nВыберите элемент в дереве слева для редактирования.",
   FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,10)
  };
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  header.Children.Add(sub);

  var previewInner=new StackPanel();
  var previewOverline=new TextBlock{Text="ИТОГОВОЕ УСЛОВИЕ",FontSize=10.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,3)};
  previewOverline.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  previewInner.Children.Add(previewOverline);
  previewInner.Children.Add(previewFormula);
  header.Children.Add(Card(previewInner,new Thickness(12,9,12,9),new Thickness(0),"OrbitControl"));
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);

  // Fixed footer
  var bottom=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var commands=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(commands,Dock.Right);bottom.Children.Add(commands);
  message.VerticalAlignment=VerticalAlignment.Center;
  message.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  bottom.Children.Add(message);
  var cancelBtn=Button(commands,"Отмена",()=>StudioModalHost.Close(this,false));
  cancelBtn.IsCancel=true;cancelBtn.Padding=new Thickness(14,6,14,6);
  var applyBtn=Button(commands,"Применить",()=>{SaveLeaf();ConditionRules.Validate(Result);StudioModalHost.Close(this,true);});
  applyBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");applyBtn.Padding=new Thickness(16,6,16,6);
  var footerBorder=new Border{Child=bottom,BorderThickness=new Thickness(0,1,0,0),Margin=new Thickness(0,12,0,0)};
  footerBorder.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(footerBorder,Dock.Bottom);root.Children.Add(footerBorder);

  // Styled toolbar
  var toolsRow=new WrapPanel{Margin=new Thickness(0,0,0,10)};
  DockPanel.SetDock(toolsRow,Dock.Top);root.Children.Add(toolsRow);
  foreach(var (op,caption,tip) in new[]{("all","AND","Все условия в группе должны выполняться"),("any","OR","Достаточно выполнения любого условия в группе"),("not","NOT","Инвертировать выбранное условие")}) {
   var b=Button(toolsRow,profileMode?op switch{"all"=>"Все вместе","any"=>"Любое из","not"=>"Исключить",_=>caption}:caption,()=>Wrap(op));
   b.ToolTip=tip;b.Padding=new Thickness(12,5,12,5);b.FontWeight=FontWeights.SemiBold;
  }
  var addBtn=Button(toolsRow,"Добавить условие",()=>{
   SaveLeaf();
   if(profileMode&&selected?["children"]==null){Wrap("all");return;}
   if(selected?["children"] is not JsonArray children)throw new InvalidOperationException("Сначала выберите группу AND или OR (или оберните текущее условие кнопкой AND / OR).");
   if(selected["op"].ToString()=="not")throw new InvalidOperationException("Исключение может содержать одно условие или одну группу.");
   if(children.Count>=16)throw new InvalidOperationException("В одной группе допустимо до 16 условий.");
   selected=NewLeaf();children.Add(selected);Refresh();
  });
  addBtn.Padding=new Thickness(12,5,12,5);
  var delBtn=Button(toolsRow,"Удалить",()=>{
   if(selected?.Parent is not JsonArray parent)throw new InvalidOperationException("Корневой элемент нельзя удалить.");
   if(parent.Count==1)throw new InvalidOperationException("В группе должен остаться хотя бы один элемент.");
   parent.Remove(selected);selected=parent.Parent as JsonObject;Refresh();
  });
  delBtn.Padding=new Thickness(12,5,12,5);

  // Main two-card workspace
  var columns=new Grid();
  columns.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  columns.ColumnDefinitions.Add(new(){Width=new GridLength(14)});
  columns.ColumnDefinitions.Add(new(){Width=new GridLength(1.1,GridUnitType.Star)});
  root.Children.Add(columns);

  var leftBox=new DockPanel();
  var leftTitle=new TextBlock{Text="Дерево условий",FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,8)};
  leftTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(leftTitle,Dock.Top);leftBox.Children.Add(leftTitle);
  leftBox.Children.Add(tree);
  columns.Children.Add(Card(leftBox,new Thickness(12),new Thickness(0)));

  var panel=new StackPanel();
  var rightTitle=new TextBlock{Text="Параметры выбранной проверки",FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)};
  rightTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  panel.Children.Add(rightTitle);

  kind.ItemsSource=kinds.Where(k=>!profileMode||allowedKinds.Contains(k.Code)).Select(k=>new Choice(k.Code,profileMode?ProfileKindName(k.Code):k.Name)).ToList();
  operatorBadge.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
  profileOperator.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  operatorBadge.Child=profileOperator;

  if(profileMode) {
   Field(panel,"Если",kind);
   panel.Children.Add(operatorBadge);
   Field(panel,"Значение",value);
   panel.Children.Add(constantChoice);
   constantChoice.SelectionChanged+=(_,_)=>{if(!loading&&kind.SelectedValue as string=="always")value.Text=constantChoice.SelectedIndex==0?"true":"false";};
   AutomationProperties.SetName(kind,"Тип условия профиля");
   AutomationProperties.SetName(value,"Значение условия профиля");
   pickWindowBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
   pickWindowBtn.Click+=(_,_)=>{
    var picked=RunningWindowPicker.Pick(this,"Выберите окно для условия");
    if(picked==null)return;
    string code=kind.SelectedValue as string;
    if(code=="class")value.Text=picked.ClassName;
    else if(code=="title")value.Text=picked.Title;
    else {
     if(code=="always")kind.SelectedValue="exe";
     value.Text=picked.Exe;
    }
   };
   panel.Children.Add(pickWindowBtn);
   int sw=(int)SystemParameters.PrimaryScreenWidth,sh=(int)SystemParameters.PrimaryScreenHeight;
   foreach(var (label,coords) in new[]{
    ("Левая половина",$"0,0,{sw/2},{sh}"),
    ("Правая половина",$"{sw/2},0,{sw},{sh}"),
    ("Верх",$"{0},0,{sw},{sh/2}"),
    ("Низ",$"0,{sh/2},{sw},{sh}"),
    ("Центр",$"{sw/4},{sh/4},{sw*3/4},{sh*3/4}")}) {
    string c=coords;
    var presetBtn=new Button{Content=label,Padding=new Thickness(8,4,8,4),Margin=new Thickness(0,0,6,6),FontSize=11.5};
    presetBtn.Click+=(_,_)=>{value.Text=c;};
    areaPresetsRow.Children.Add(presetBtn);
   }
   panel.Children.Add(areaPresetsRow);
   kind.SelectionChanged+=(_,_)=>{
    if(!loading)value.Text=kind.SelectedValue as string=="always"?"true":kind.SelectedValue as string=="screenArea"?$"0,0,{sw/2},{sh}":"";
    UpdateOperatorUi();
   };
  } else {
   Field(panel,"Тип проверки",kind);Field(panel,"Имя переменной",name);Field(panel,"Сравнение переменной",comparison);Field(panel,"Значение",value);
  }

  var hint=new TextBlock {
   Text=profileMode
    ?"Для приложения укажите имя процесса, например notepad.exe.\nДля класса окна укажите точное имя класса.\nМожно выбрать открытое окно кнопкой выше."
    :"Окно: active, ahk_exe Code.exe, ahk_class класс или title заголовок.\nВремя: 09:00-18:00.\nКлавиши: CTRL, Space, F11.",
   TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,12,0,12)
  };
  hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  panel.Children.Add(hint);

  var saveLeafBtn=Button(panel,"Сохранить проверку",()=>{SaveLeaf();Refresh();});
  saveLeafBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  saveLeafBtn.HorizontalAlignment=HorizontalAlignment.Left;
  saveLeafBtn.Padding=new Thickness(14,6,14,6);

  var panelScroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var rightCard=Card(panelScroll,new Thickness(16),new Thickness(0));
  Grid.SetColumn(rightCard,2);
  columns.Children.Add(rightCard);

  tree.SelectedItemChanged+=(_,_)=>{if(loading)return;SaveLeaf();selected=(tree.SelectedItem as TreeViewItem)?.Tag as JsonObject;LoadLeaf();};
  Refresh();
 }

 void UpdateOperatorUi() {
  string code=kind.SelectedValue as string;
  bool constant=code=="always"&&selected?["op"]==null;
  value.Visibility=constant?Visibility.Collapsed:Visibility.Visible;
  constantChoice.Visibility=constant?Visibility.Visible:Visibility.Collapsed;
  if(constant)constantChoice.SelectedIndex=value.Text is "false" or "False" or "0"?1:0;
  profileOperator.Text=constant?"":ProfileOperator(code);
  operatorBadge.Visibility=string.IsNullOrEmpty(profileOperator.Text)?Visibility.Collapsed:Visibility.Visible;
  pickWindowBtn.Visibility=code is "exe" or "class" or "title" or "appRunning" or "always"?Visibility.Visible:Visibility.Collapsed;
  areaPresetsRow.Visibility=code=="screenArea"?Visibility.Visible:Visibility.Collapsed;
 }

 void LoadLeaf() {
  loading=true;
  try {
   bool leaf=selected!=null&&selected["op"]==null;
   kind.IsEnabled=name.IsEnabled=comparison.IsEnabled=value.IsEnabled=pickWindowBtn.IsEnabled=leaf;
   kind.SelectedValue=selected?["kind"]?.ToString()??"always";
   name.Text=selected?["name"]?.ToString()??"";
   value.Text=selected?["value"]?.ToString()??"";
   comparison.SelectedItem=selected?["operator"]?.ToString()??"eq";
   if(profileMode)UpdateOperatorUi();
  } finally {loading=false;}
 }

 void SaveLeaf() {
  if(loading||selected==null||selected["op"]!=null||kind.SelectedValue is not string code)return;
  if(profileMode&&code==selected["kind"]?.ToString()&&value.Text==(selected["value"]?.ToString()??""))return;
  selected["kind"]=code;selected["value"]=value.Text;
  if(code=="variable"){selected["name"]=name.Text;selected["operator"]=comparison.SelectedItem?.ToString()??"eq";}
  else if(!profileMode){selected.Remove("name");selected.Remove("operator");}
 }

 JsonObject NewLeaf()=>profileMode?new JsonObject{["kind"]="title",["value"]=""}:ConditionRules.Always();
 void Wrap(string op) {
  SaveLeaf();
  var old=selected??Result;
  var parent=old.Parent as JsonArray;
  int index=parent?.IndexOf(old)??-1;
  var group=new JsonObject{["op"]=op,["children"]=op=="not"?new JsonArray(old.DeepClone()):new JsonArray(old.DeepClone(),NewLeaf())};
  if(parent==null)Result=group;else parent[index]=group;
  selected=group;
  Refresh();
 }

 void Refresh() {
  loading=true;
  try {
   message.Text="";
   tree.Items.Clear();TreeViewItem active=null;
   TreeViewItem Build(JsonObject node) {
    string op=node["op"]?.ToString();
    UIElement headerEl;
    if(op is "all" or "any" or "not") {
     string label=op switch{"all"=>"AND · все условия","any"=>"OR · любое условие",_=>"NOT · кроме"};
     if(profileMode)label=op switch{"all"=>"Все условия","any"=>"Любое условие",_=>"Кроме"};
     var badge=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,2,0,2)};
     badge.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
     var txt=new TextBlock{Text=label,FontSize=12,FontWeight=FontWeights.SemiBold};
     txt.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
     badge.Child=txt;
     headerEl=badge;
    } else {
     headerEl=new TextBlock{Text=profileMode?DescribeProfileCondition(node):ConditionRules.Describe(node),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,3)};
    }
    var item=new TreeViewItem{Header=headerEl,Tag=node,IsExpanded=true};
    if(ReferenceEquals(node,selected))active=item;
    if(node["children"] is JsonArray children)foreach(JsonObject child in children.OfType<JsonObject>())item.Items.Add(Build(child));
    return item;
   }
   var root=Build(Result);tree.Items.Add(root);
   active??=root;active.IsSelected=true;active.BringIntoView();selected=(JsonObject)active.Tag;
   previewFormula.Text=profileMode?DescribeProfileCondition(Result):ConditionRules.Describe(Result);
  } finally {loading=false;}
  LoadLeaf();
 }

 internal static string DescribeProfileCondition(JsonNode node) {
  if(node==null)return "Дополнительное условие не задано";
  if(node is not JsonObject rule)return node.ToJsonString();
  if(rule["children"] is JsonArray children&&rule["op"]?.ToString() is "all" or "any" or "not") {
   var clauses=children.Select(DescribeProfileCondition);
   return rule["op"].ToString() switch{
    "all"=>"("+string.Join(" И ",clauses)+")",
    "any"=>"("+string.Join(" ИЛИ ",clauses)+")",
    _=>"НЕ ("+string.Join(", ",clauses)+")"
   };
  }
  string code=rule["kind"]?.ToString();
  if(!ProfileRules.ConditionKinds.Contains(code))return rule.ToJsonString();
  if(code=="always")return rule["value"]?.ToString() is "false" or "False" or "0"?"Никогда":"Всегда";
  return $"Если {ProfileKindName(code)} {ProfileOperator(code)} «{rule["value"]}»";
 }
 static string ProfileKindName(string code)=>code switch{
  "always"=>"Постоянное условие","exe"=>"Активное приложение","class"=>"Класс окна",
  "title"=>"Заголовок окна","appRunning"=>"Процесс",_=>code
 };
 static string ProfileOperator(string code)=>code switch{"title"=>"содержит","appRunning"=>"запущен","always"=>"имеет значение",null=>"",_=>"совпадает с"};
 Button Button(Panel parent,string title,Action action){var button=new Button{Content=title,Margin=new Thickness(0,4,6,4)};button.Click+=(_,_)=>{try{action();}catch(Exception error){message.Text=error.Message;}};parent.Children.Add(button);return button;}
 static void Field(Panel parent,string title,Control field){parent.Children.Add(new TextBlock{Text=title,FontSize=12.5,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,4)});parent.Children.Add(field);}
 sealed record Choice(string Code,string Name);
}
