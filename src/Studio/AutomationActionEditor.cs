using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Studio;

public sealed class AutomationActionEditor : StackPanel {
 readonly JsonObject settings;readonly Dictionary<string,string> approvals;readonly ComboBox action=new(){DisplayMemberPath="Name",SelectedValuePath="Code"};
 readonly StackPanel fields=new();readonly Dictionary<string,TextBox> values=new();readonly Dictionary<string,CheckBox> flags=new();JsonObject parameters=new();ComboBox chainChoice;JsonObject when,yes,no;string current;bool loading;
 public static readonly (string Code,string Name)[] Choices={
  ("launchBatch","Запустить BAT / CMD"),("mediaControl","Управление проигрывателем"),("none","Без действия"),("launchApplication","Запустить приложение"),("switchApplication","Запустить / активировать"),("activateApplication","Активировать окно"),("openFile","Открыть файл"),("openFolder","Открыть папку"),("openURL","Открыть URL"),("sendKey","Нажать клавиши"),("sendText","Вставить текст"),("moveWindow","Переместить окно"),("resizeWindow","Изменить размер окна"),("mouseClick","Щелчок мыши"),("menuSelect","Команда меню окна"),("repeatLastFunction","Повторить действие"),("setVolume","Громкость"),("muteVolume","Отключение звука"),("waitEvent","Ожидать условие / событие"),("chain","Вызвать цепочку"),("conditional","Действие по условию"),("runScript","AutoHotkey-скрипт с разрешением"),("textSnippet","Вставить шаблон"),("windowLayout","Управление расположением окна"),("macroInput","Шаг записи макроса")};
 public AutomationActionEditor(JsonObject project,Dictionary<string,string> scriptApprovals,string code="none",JsonObject data=null){settings=project;approvals=scriptApprovals;Children.Add(new TextBlock{Text="Действие",Margin=new Thickness(0,8,0,3)});Children.Add(action);Children.Add(fields);action.SelectionChanged+=(_,_)=>{if(loading)return;current=action.SelectedValue?.ToString()??"none";parameters=ActionParameters.Defaults(current);Build();};Set(code,data??ActionParameters.Defaults(code));}
 public void Set(string code,JsonObject data){loading=true;current=code;parameters=(JsonObject)data.DeepClone();action.ItemsSource=Choices.Where(c=>c.Code is not ("mediaControl" or "macroInput")||code==c.Code).Select(c=>new Choice(c.Code,c.Name)).ToList();action.SelectedValue=code;loading=false;Build();}
 void Build(){fields.Children.Clear();values.Clear();flags.Clear();chainChoice=null;when=(JsonObject)(parameters["when"]?.DeepClone()??ConditionRules.Always());yes=(JsonObject)(parameters["then"]?.DeepClone()??new JsonObject{["function"]="none",["params"]=new JsonObject()});no=(JsonObject)(parameters["else"]?.DeepClone()??new JsonObject{["function"]="none",["params"]=new JsonObject()});
  void Text(string key,string title,string fallback=""){var input=new TextBox{Text=parameters[key]?.ToString()??fallback,MinWidth=80};values[key]=input;fields.Children.Add(new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,3)});fields.Children.Add(input);}
  if(current is "launchApplication" or "switchApplication" or "openFolder" or "openFile" or "runScript" or "launchBatch") {Text("filePath","Путь к файлу или папке");Button("Выбрать…",()=>{if(current=="openFolder"){var picker=new OpenFolderDialog();if(StudioPathPicker.Pick(picker,Window.GetWindow(this))==true)values["filePath"].Text=picker.FolderName;}else{var picker=new OpenFileDialog{Filter=current=="launchBatch"?"BAT / CMD|*.bat;*.cmd":current=="runScript"?"AutoHotkey|*.ahk":current is "launchApplication" or "switchApplication"?"Приложения|*.exe":"Файлы|*.*"};if(StudioPathPicker.Pick(picker,Window.GetWindow(this))==true)values["filePath"].Text=picker.FileName;}});}
  if(current=="runScript") {Text("timeoutMs","Тайм-аут скрипта, мс","5000");Button("Разрешить этот .ahk для текущей сессии…",()=>{string file=Path.GetFullPath(values["filePath"].Text);if(!File.Exists(file)||!file.EndsWith(".ahk",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Выберите существующий .ahk.");string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));if(StudioModalHost.Notify(Window.GetWindow(this),file+"\nSHA-256: "+hash+"\n\nРазрешить выполнение этого файла? Скрипт работает с обычными правами пользователя. Разрешение действует до закрытия Studio и только для этого содержимого.","Разрешение скрипта",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){approvals[file]=hash;fields.Children.Add(new TextBlock{Text="Разрешён этот SHA-256 в текущей сессии.",TextWrapping=TextWrapping.Wrap});}});}
  if(current=="openURL")Text("url","Адрес HTTP / HTTPS");
  if(current=="mediaControl"){Text("command","Команда: previous / playPause / next / stop / open","playPause");Text("playerExe","EXE только для этого действия (пусто — общий выбор проигрывателя)");Button("Выбрать EXE…",()=>{var picker=new OpenFileDialog{Filter="Приложения|*.exe"};if(StudioPathPicker.Pick(picker,Window.GetWindow(this))==true)values["playerExe"].Text=picker.FileName;});}
  if(current=="sendText"){Text("text","Текст (поддерживается ${variable})");values["text"].Text=string.Join(Environment.NewLine,(parameters["text"] as JsonArray??new()).Select(n=>n?.ToString()));values["text"].AcceptsReturn=true;values["text"].MinHeight=80;values["text"].TextWrapping=TextWrapping.Wrap;}
  if(current=="sendKey"){Text("keys","Клавиши AutoHotkey через запятую, например ^s");values["keys"].Text=string.Join(", ",(parameters["keys"] as JsonArray??new()).Select(n=>n?.ToString()));}
  if(current=="textSnippet") {
   var templates=StudioWindow.Templates(settings).OfType<JsonObject>().ToList();
   var library=new ComboBox{ItemsSource=templates.Select(v=>v["name"]?.ToString()).ToList()};
   fields.Children.Add(new TextBlock{Text="Из библиотеки шаблонов"});fields.Children.Add(library);
   Text("template","Текст · {{date}}, {{time}}, {{clipboard}}");
   values["template"].AcceptsReturn=true;values["template"].MinHeight=120;
   library.SelectionChanged+=(_,_)=>{if(library.SelectedIndex>=0)values["template"].Text=templates[library.SelectedIndex]["text"]?.ToString()??"";};
  }
  if(current=="windowLayout") {
   Text("target","Окно: active / ahk_exe имя.exe / ahk_class класс","active");
   Text("monitor","Номер монитора","1");
   var layouts=new[]{new Choice("maximize","Развернуть"),new Choice("minimize","Свернуть"),new Choice("restore","Восстановить"),
    new Choice("left","Левая половина"),new Choice("right","Правая половина"),new Choice("monitor","Перенести на монитор")};
   var choice=new ComboBox{ItemsSource=layouts,DisplayMemberPath="Name",SelectedValuePath="Code",SelectedValue=parameters["layout"]?.ToString()??"maximize"};
   var stored=new TextBox{Text=choice.SelectedValue?.ToString()??"maximize"};values["layout"]=stored;
   fields.Children.Add(new TextBlock{Text="Расположение",Margin=new Thickness(0,8,0,4)});fields.Children.Add(choice);
   choice.SelectionChanged+=(_,_)=>stored.Text=choice.SelectedValue?.ToString()??"maximize";
  }
  if(current=="macroInput") {
   Text("kind","Событие: keyDown / keyUp / mouseDown / mouseUp / mouseMove / wheel");
   if(parameters["key"]!=null)Text("key","Виртуальный код клавиши");
   if(parameters["x"]!=null){Text("x","X");Text("y","Y");}
   if(parameters["button"]!=null)Text("button","Кнопка: Left / Right / Middle");
   if(parameters["delta"]!=null)Text("delta","Прокрутка");
  }
  if(current is "activateApplication" or "moveWindow" or "resizeWindow")Text("target","Цель: active / ahk_exe имя.exe / ahk_class класс","active");
  if(current=="moveWindow"){Text("x","X","100");Text("y","Y","100");}if(current=="resizeWindow"){Text("width","Ширина","800");Text("height","Высота","600");}
  if(current=="setVolume")Text("volume","Громкость 0–100","50");if(current=="muteVolume")Text("state","Состояние: on / off / toggle","toggle");
  if(current=="mouseClick") {
   Text("button","Кнопка: left / right / middle","right");
   foreach(var (key,title) in new[]{("ctrl","Ctrl"),("shift","Shift"),("alt","Alt"),("drag","Удержание для перетаскивания")}) {
    var flag=new CheckBox{Content=title,IsChecked=parameters[key]?.ToString()=="true",Margin=new Thickness(0,8,0,0)};
    flags.Add(key,flag);fields.Children.Add(flag);
   }
  }
  if(current=="menuSelect"){Text("menuPath","Пункты меню через запятую");values["menuPath"].Text=string.Join(", ",(parameters["menuPath"] as JsonArray??new()).Select(n=>n?.ToString()));}
  if(current=="repeatLastFunction")Text("timeout","Тайм-аут повтора","1");
  if(current=="chain"){chainChoice=new ComboBox{DisplayMemberPath="Name",SelectedValuePath="Code",ItemsSource=AutomationModel.Chains(settings).Select(c=>new Choice(c["id"].ToString(),c["name"].ToString())).ToList()};fields.Children.Add(chainChoice);chainChoice.SelectedValue=parameters["chainId"]?.ToString();}
  if(current is "conditional" or "waitEvent") {var summary=new TextBlock{Text=ConditionRules.Describe(when),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,4)};fields.Children.Add(summary);Button("Настроить условие…",()=>{var dialog=new ConditionWindow(when){Owner=Window.GetWindow(this)};if(StudioModalHost.Show(Window.GetWindow(this),dialog)==true){when=dialog.Result;summary.Text=ConditionRules.Describe(when);}});}
  if(current=="waitEvent")Text("timeoutMs","Тайм-аут ожидания, мс","5000");
  if(current=="conditional")foreach(bool affirmative in new[]{true,false})Button(affirmative?"Если да — действие…":"Иначе — действие…",()=>{var source=affirmative?yes:no;var dialog=new AutomationActionWindow(settings,approvals,source){Owner=Window.GetWindow(this)};if(StudioModalHost.Show(Window.GetWindow(this),dialog)==true){if(affirmative)yes=dialog.Result;else no=dialog.Result;}});
 }
 public JsonObject Read(){var p=(JsonObject)parameters.DeepClone();foreach(var pair in values){string text=pair.Value.Text;if(pair.Key is "x" or "y" or "width" or "height" or "volume" or "timeoutMs" or "monitor" or "key" or "delta")p[pair.Key]=int.Parse(text,System.Globalization.CultureInfo.InvariantCulture);else if(pair.Key=="timeout")p[pair.Key]=double.Parse(text,System.Globalization.CultureInfo.InvariantCulture);else if(pair.Key is "text" or "keys" or "menuPath")p[pair.Key]=new JsonArray((pair.Key=="text"?text.Replace("\r","").Split('\n'):text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)).Select(s=>(JsonNode)JsonValue.Create(s)).ToArray());else p[pair.Key]=text;}
  foreach(var flag in flags)p[flag.Key]=flag.Value.IsChecked==true;
  if(current=="sendKey"){p["keyDelay"]=20;p["delayKeyRelease"]=false;}if(current=="chain")p["chainId"]=chainChoice?.SelectedValue?.ToString()??"";if(current is "conditional" or "waitEvent")p["when"]=when.DeepClone();if(current=="conditional"){p["then"]=yes.DeepClone();p["else"]=no.DeepClone();}return new JsonObject{["function"]=current,["params"]=p};}
 void Button(string title,Action callback){var button=new Button{Content=title,Margin=new Thickness(0,7,0,0)};button.Click+=(_,_)=>{try{callback();}catch(Exception error){StudioModalHost.Notify(Window.GetWindow(this),error.Message,"Проверка действия");}};fields.Children.Add(button);}
 sealed record Choice(string Code,string Name);
}
public sealed class AutomationActionWindow : Window {
 public JsonObject Result {get;private set;}
 public AutomationActionWindow(JsonObject settings,Dictionary<string,string> approvals,JsonObject source){Title="Действие";Width=500;Height=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;StudioTheme.Apply(this);var root=new DockPanel{Margin=new Thickness(14)};Content=root;var buttons=new WrapPanel();DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);var editor=new AutomationActionEditor(settings,approvals,source["function"]?.ToString()??"none",source["params"]?.AsObject()??new());root.Children.Add(new ScrollViewer{Content=editor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});var apply=new Button{Content="Применить",Margin=new Thickness(0,8,8,0)};buttons.Children.Add(apply);apply.Click+=(_,_)=>{try{Result=editor.Read();AutomationModel.ValidateAction(Result["function"].ToString(),Result["params"].AsObject(),AutomationModel.Chains(settings).Select(c=>c["id"].ToString()).ToHashSet());StudioModalHost.Close(this,true);}catch(Exception error){StudioModalHost.Notify(Window.GetWindow(root)??this,error.Message,"Проверка действия");}};var cancel=new Button{Content="Отмена",Margin=new Thickness(0,8,0,0),IsCancel=true};buttons.Children.Add(cancel);cancel.Click+=(_,_)=>StudioModalHost.Close(this,false);}
}
