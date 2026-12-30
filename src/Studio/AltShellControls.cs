using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

internal static class AltShellControls {
 internal static void ApplyPalette(FrameworkElement root,string mode) {
  if(mode is not ("kando" or "autohotpie"))return;
  bool classic=mode=="autohotpie";
  if(!classic&&StudioTheme.IsLight)return;
  void Paint(string color,params string[] keys) {
   var brush=StudioTheme.Brush(color);
   foreach(string key in keys)root.Resources[key]=brush;
  }
  Paint(classic?"#212529":"#19191E","OrbitCanvas","OrbitBackground","TranslatorWell");
  Paint(classic?"#2B3035":"#222226","OrbitSurface","OrbitNavigation");
  Paint(classic?"#343A40":"#333339","OrbitControl");
  Paint(classic?"#3C4249":"#43434B","OrbitStroke","OrbitControlStroke");
  Paint(classic?"#254D50":"#494369","OrbitSelection");
  Paint(classic?"#40C1B3":"#C3B5FF","OrbitAccent","OrbitPrimaryBrush","OrbitControlFocus","OrbitFocus");
  Paint("#101418","OrbitAccentText");
  Paint(classic?"#F8F9FA":"#EEEEEF","OrbitText");
  Paint(classic?"#BFC7CE":"#C7C7CF","OrbitMuted");
  Paint("#FF9898","OrbitError");
  root.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
 }

 internal static void SettingsLayout(TabControl tabs,string mode) {
  if(tabs==null)return;
  tabs.SizeChanged-=ArrangeCategories;
  if(mode=="kando") {
   tabs.SizeChanged+=ArrangeCategories;
   PlaceCategories(tabs,tabs.ActualWidth);
  } else tabs.ClearValue(Control.TemplateProperty);
 }
 static void ArrangeCategories(object sender,SizeChangedEventArgs e)=>PlaceCategories((TabControl)sender,e.NewSize.Width);
 static void PlaceCategories(TabControl tabs,double width) {
  if(width<760){tabs.ClearValue(Control.TemplateProperty);return;}
  if(tabs.ReadLocalValue(Control.TemplateProperty)!=DependencyProperty.UnsetValue)return;
  tabs.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
   <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="TabControl">
    <DockPanel>
     <Border DockPanel.Dock="Left" Width="220" Background="{DynamicResource OrbitControl}" CornerRadius="0,12,0,12" Padding="10,12" Margin="0,0,16,0">
      <StackPanel IsItemsHost="True"/>
     </Border>
     <ContentPresenter ContentSource="SelectedContent"/>
    </DockPanel>
   </ControlTemplate>
   """);
 }

 internal static void Field(Panel panel,string title,FrameworkElement element) {
  var label=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12,Margin=new Thickness(0,9,0,4)};
  label.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  AutomationProperties.SetName(element,title);
  panel.Children.Add(label);panel.Children.Add(element);
 }

 internal static void SectorFields(StudioWindow host,Panel panel,JsonObject key,JsonObject menu,int index,Action refresh,Action rebuild,Action<int> enter) {
  var item=menu["functions"][index].AsObject();
  string action=item["function"]?.ToString()??"none";
  var options=new Dictionary<string,string>{
   ["none"]="Без действия",["submenu"]="Подменю",["launchApplication"]="Запустить приложение",
   ["openURL"]="Открыть сайт",["openFile"]="Открыть файл",["openFolder"]="Открыть папку",
   ["sendKey"]="Нажать клавиши",["textSnippet"]="Вставить шаблон",["sendText"]="Вставить текст",
   ["chain"]="Цепочка действий",["switchApplication"]="Перейти к приложению"
  };
  if(!options.ContainsKey(action))options[action]="Другое действие";
  var type=new ComboBox{ItemsSource=options.Select(p=>new KandoShellView.ChoiceOption(p.Key,p.Value)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=action};
  type.SelectionChanged+=(_,_)=>{
   if(type.SelectedValue is not string next||next==action)return;
   if(next=="submenu")MenuEditing.CreateSubmenu(key,menu,index);
   else {item["function"]=next;item["params"]=ActionParameters.Defaults(next);}
   host.InvokeMarkDirty();rebuild();
  };
  Field(panel,"Тип действия",type);
  var parameters=item["params"] as JsonObject??new JsonObject();
  if(action=="submenu") {
   if(int.TryParse(parameters["pieMenuNumber"]?.ToString(),out int target)&&target>=0&&target<key["pieMenus"].AsArray().Count) {
    var open=new Button{Content=parameters["isBack"]?.ToString()=="true"?"К родительскому меню":"Открыть подменю",Margin=new Thickness(0,6,0,0)};
    open.Click+=(_,_)=>enter(target);panel.Children.Add(open);
   }
  } else if(action=="chain") {
   var chains=host.ActiveDocument.Settings["global"]?["studioAutomation"]?["chains"] as JsonArray??new();
   var box=new ComboBox{ItemsSource=chains.Select(c=>new KandoShellView.ChoiceOption(c["id"]?.ToString(),c["name"]?.ToString())).ToArray(),
    DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=parameters["chainId"]?.ToString()};
   box.SelectionChanged+=(_,_)=>{if(box.SelectedValue is string id){item["params"]??=parameters;parameters["chainId"]=id;host.InvokeMarkDirty();refresh();}};
   Field(panel,"Цепочка",box);
   var edit=new Button{Content="Редактор цепочек",Margin=new Thickness(0,5,0,0)};
   edit.Click+=(_,_)=>{host.EditAltChains();rebuild();};panel.Children.Add(edit);
  } else if(action!="none"&&options[action]!="Другое действие") {
   string field=action switch{"openURL"=>"url","sendKey"=>"keys","sendText"=>"text","textSnippet"=>"template",_=>"filePath"};
   bool multiline=field is "text" or "template";
   var input=new TextBox{Text=parameters[field] is JsonArray values?string.Join(multiline?"\n":", ",values.Select(x=>x.ToString())):parameters[field]?.ToString()??"",
    TextWrapping=TextWrapping.Wrap,AcceptsReturn=multiline,MinHeight=multiline?60:32};
   input.TextChanged+=(_,_)=>{
    item["params"]??=parameters;
    if(field is "keys" or "text") {
     var parts=field=="keys"?input.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries):input.Text.Replace("\r","").Split('\n');
     parameters[field]=new JsonArray(parts.Select(p=>(JsonNode)JsonValue.Create(p)).ToArray());
     if(field=="keys"){parameters["keyDelay"]??=20;parameters["delayKeyRelease"]??=false;}
    } else parameters[field]=input.Text;
    host.InvokeMarkDirty();refresh();
   };
   Field(panel,field switch{"keys"=>"Клавиши через запятую","url"=>"Адрес сайта","filePath"=>"Путь","text"=>"Текст",_=>"Шаблон"},input);
   if(field is "url" or "template" or "filePath") {
    var vars=new WrapPanel();
    foreach(var (token,label) in new[]{("app_name","Приложение"),("window_name","Окно"),("pointer_x","Курсор X"),("pointer_y","Курсор Y")}) {
     string value="{{"+token+"}}";
     var b=new Button{Content=label,ToolTip="Вставить "+value,FontSize=11,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,4,4,0)};
     AutomationProperties.SetName(b,"Вставить переменную "+label);
     b.Click+=(_,_)=>{int start=input.SelectionStart;input.SelectedText=value;input.Select(start+value.Length,0);input.Focus();};
     vars.Children.Add(b);
    }
    panel.Children.Add(vars);
   }
  }
  var icon=new Button{Content=KandoShellView.LabelWithIcon("M3 4 H21 V20 H3 Z M3 16 L9 10 L14 15 L17 12 L21 16","Выбрать иконку"),Margin=new Thickness(0,9,0,4)};
  AutomationProperties.SetName(icon,"Выбрать иконку сектора");
  icon.Click+=(_,_)=>{host.EditAltIcon(item,index);refresh();};panel.Children.Add(icon);
  foreach(var (field,label) in new[]{("visible","Показывать сектор"),("enabled","Разрешить действие")}) {
   var check=new CheckBox{Content=label,IsChecked=item[field]?.ToString()!="false",Margin=new Thickness(0,6,0,0)};
   StudioTheme.UseSwitch(check);
   check.Click+=(_,_)=>{item[field]=check.IsChecked==true;host.InvokeMarkDirty();refresh();};
   panel.Children.Add(check);
  }
 }
}
