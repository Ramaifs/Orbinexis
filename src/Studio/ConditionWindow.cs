using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
namespace Studio;

public sealed class ConditionWindow : Window {
 public JsonObject Result {get;private set;}
 readonly TreeView tree=new();readonly ComboBox kind=new(){DisplayMemberPath="Name",SelectedValuePath="Code"},comparison=new(){ItemsSource=new[]{"eq","ne","contains","gt","gte","lt","lte"}};
 readonly TextBox name=new(),value=new();readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap};
 readonly bool profileMode;
 readonly TextBlock profileOperator=new(){VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6)};
 JsonObject selected;bool loading;
 static readonly (string Code,string Name)[] kinds={
  ("always","Всегда"),("exe","Активное приложение · EXE"),("class","Класс активного окна"),("title","Заголовок активного окна содержит"),("windowExists","Окно существует"),("key","Клавиша удерживается"),("variable","Переменная"),("fileExists","Файл существует"),("folderExists","Папка существует"),("clipboardText","В буфере есть текст"),("clipboardContains","Текст буфера содержит"),("appRunning","Приложение запущено"),("timeRange","Время в диапазоне"),("lastResult","Последнее действие успешно")};
 public ConditionWindow(JsonObject condition,IReadOnlyCollection<string> allowedKinds=null){profileMode=allowedKinds!=null;Result=(JsonObject)condition.DeepClone();Title=profileMode?"Условия профиля":"Условие · AND / OR / NOT";
  MinWidth=480;MinHeight=360;
  Width=Math.Min(790,Math.Max(MinWidth,SystemParameters.WorkArea.Width-24));
  Height=Math.Min(600,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));
  ResizeMode=ResizeMode.CanResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;StudioTheme.Apply(this);
  var root=new DockPanel{Margin=new Thickness(14)};Content=root;
  var bottom=new StackPanel{Margin=new Thickness(0,8,0,0)};bottom.Children.Add(message);var commands=new WrapPanel();bottom.Children.Add(commands);Button(commands,"Применить",()=>{SaveLeaf();ConditionRules.Validate(Result);DialogResult=true;});Button(commands,"Отмена",()=>DialogResult=false);
  var footerBorder=new Border{Child=bottom,BorderThickness=new Thickness(0,1,0,0),Margin=new Thickness(0,8,0,0)};
  footerBorder.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(footerBorder,Dock.Bottom);root.Children.Add(footerBorder);
  var tools=new WrapPanel();DockPanel.SetDock(tools,Dock.Top);root.Children.Add(tools);foreach(string op in new[]{"all","any","not"})Button(tools,op switch{"all"=>"AND","any"=>"OR",_=>"NOT"},()=>Wrap(op));Button(tools,"Добавить условие",()=>{
   SaveLeaf();
   if(selected?["children"] is not JsonArray children)throw new InvalidOperationException("Выберите группу AND/OR.");
   if(selected["op"].ToString()=="not")throw new InvalidOperationException("В NOT допустимо одно условие.");
   if(children.Count>=16)throw new InvalidOperationException("В одной группе допустимо до 16 условий.");
   selected=ConditionRules.Always();children.Add(selected);Refresh();
  });
  Button(tools,"Удалить",()=>{
   if(selected?.Parent is not JsonArray parent)throw new InvalidOperationException("Корень нельзя удалить.");
   if(parent.Count==1)throw new InvalidOperationException("В группе должен остаться хотя бы один элемент.");
   parent.Remove(selected);selected=parent.Parent as JsonObject;Refresh();
  });
  var columns=new Grid();columns.ColumnDefinitions.Add(new());columns.ColumnDefinitions.Add(new(){Width=new GridLength(310)});root.Children.Add(columns);columns.Children.Add(tree);var panel=new StackPanel{Margin=new Thickness(12,0,0,0)};var panelScroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetColumn(panelScroll,1);columns.Children.Add(panelScroll);
  kind.ItemsSource=kinds.Where(k=>!profileMode||allowedKinds.Contains(k.Code)).Select(k=>new Choice(k.Code,profileMode?ProfileKindName(k.Code):k.Name)).ToList();
  if(profileMode) {
   var row=new WrapPanel{Margin=new Thickness(0,8,0,4)};
   row.Children.Add(new TextBlock{Text="Если",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
   kind.Width=185;row.Children.Add(kind);row.Children.Add(profileOperator);
   value.MinWidth=145;row.Children.Add(value);panel.Children.Add(row);
   AutomationProperties.SetName(kind,"Тип условия профиля");
   AutomationProperties.SetName(value,"Значение условия профиля");
   kind.SelectionChanged+=(_,_)=>profileOperator.Text=ProfileOperator(kind.SelectedValue as string);
  } else {
   Field(panel,"Тип проверки",kind);Field(panel,"Имя переменной",name);Field(panel,"Сравнение переменной",comparison);Field(panel,"Значение",value);
  }
  panel.Children.Add(new TextBlock{Text=profileMode?"Для приложения укажите имя процесса, например notepad.exe. Для класса окна укажите точное имя класса.":"Окно: active, ahk_exe Code.exe, ahk_class класс или title заголовок. Время: 09:00-18:00. Клавиши: CTRL, Space, F11.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)});
  Button(panel,"Сохранить проверку",()=>{SaveLeaf();Refresh();});
  tree.SelectedItemChanged+=(_,_)=>{if(loading)return;SaveLeaf();selected=(tree.SelectedItem as TreeViewItem)?.Tag as JsonObject;LoadLeaf();};Refresh();
 }
 void LoadLeaf(){loading=true;try{bool leaf=selected!=null&&selected["op"]==null;kind.IsEnabled=name.IsEnabled=comparison.IsEnabled=value.IsEnabled=leaf;kind.SelectedValue=selected?["kind"]?.ToString()??"always";name.Text=selected?["name"]?.ToString()??"";value.Text=selected?["value"]?.ToString()??"";comparison.SelectedItem=selected?["operator"]?.ToString()??"eq";}finally{loading=false;}}
 void SaveLeaf(){
  if(loading||selected==null||selected["op"]!=null||kind.SelectedValue is not string code)return;
  if(profileMode&&code==selected["kind"]?.ToString()&&value.Text==(selected["value"]?.ToString()??""))return;
  selected["kind"]=code;selected["value"]=value.Text;
  if(code=="variable"){selected["name"]=name.Text;selected["operator"]=comparison.SelectedItem?.ToString()??"eq";}
  else if(!profileMode){selected.Remove("name");selected.Remove("operator");}
 }
 void Wrap(string op){SaveLeaf();var old=selected??Result;var parent=old.Parent as JsonArray;int index=parent?.IndexOf(old)??-1;var group=new JsonObject{["op"]=op,["children"]=op=="not"?new JsonArray(old.DeepClone()):new JsonArray(old.DeepClone(),ConditionRules.Always())};if(parent==null)Result=group;else parent[index]=group;selected=group;Refresh();}
 void Refresh() {
  loading=true;
  try {
   tree.Items.Clear();TreeViewItem active=null;
   TreeViewItem Build(JsonObject node) {
    var title=node["op"]?.ToString() switch{"all"=>"AND","any"=>"OR","not"=>"NOT",_=>profileMode?DescribeProfileCondition(node):ConditionRules.Describe(node)};
    var item=new TreeViewItem{Header=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},Tag=node,IsExpanded=true};
    if(ReferenceEquals(node,selected))active=item;
    if(node["children"] is JsonArray children)foreach(JsonObject child in children.OfType<JsonObject>())item.Items.Add(Build(child));
    return item;
   }
   var root=Build(Result);tree.Items.Add(root);
   active??=root;active.IsSelected=true;active.BringIntoView();selected=(JsonObject)active.Tag;
  } finally { loading=false; }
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
 void Button(Panel parent,string title,Action action){var button=new Button{Content=title,Margin=new Thickness(0,4,6,4)};button.Click+=(_,_)=>{try{action();}catch(Exception error){message.Text=error.Message;}};parent.Children.Add(button);}
 static void Field(Panel parent,string title,Control field){parent.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,9,0,3)});parent.Children.Add(field);}
 sealed record Choice(string Code,string Name);
}
