using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Runtime.InteropServices;
namespace Studio;

public sealed class Phase6Window : Window {
 public JsonObject Result {get;}
 readonly int menuIndex;
 readonly JsonObject appearanceSettings,appearanceProfile;readonly string resourceDirectory;
 readonly RuntimeSession ownedRuntime;
 readonly MenuExamplePreview menuExample=new(){Height=235,Margin=new Thickness(0,8,0,8)};
 TabControl featureTabs;
 readonly ListBox sectorList=new(){DisplayMemberPath="Name",MinWidth=220},variants=new(){DisplayMemberPath="Name",Height=110},gestureList=new(){DisplayMemberPath="Name",Height=110};
 readonly ComboBox ringAssignment=new(),condition=new(){ItemsSource=Phase6Features.ConditionKinds},replacement=new(){DisplayMemberPath="Name"},gestureTarget=new(){DisplayMemberPath="Name"},symbol=new(){ItemsSource=new[]{"auto","openFolder","openURL","submenu","none"}};
 readonly CheckBox ringsEnabled=new(){Content="Несколько колец для текущего меню"},dynamicEnabled=new(){Content="Динамический сектор"},visible=new(){Content="Показывать сектор",IsChecked=true},gesturesEnabled=new(){Content="Включить жесты для этой горячей клавиши"},clipboard=new(){Content="В буфере есть текст"};
 readonly TextBox radii=new(),value=new(),variantLabel=new(),gestureKey=new(){IsReadOnly=true},step=new(),tolerance=new(),path=new(){IsReadOnly=true},exe=new(),windowClass=new(),title=new();
 readonly ComboBox transition=new(){ItemsSource=new[]{"Ближайшее кольцо","Зазор 20 px между кольцами"}};
 readonly TextBlock message=new(){TextWrapping=TextWrapping.Wrap},dynamicPreview=new(){TextWrapping=TextWrapping.Wrap};
 readonly GestureRouteCanvas trajectory=new(){Height=155,ClipToBounds=true};
 readonly List<(double X,double Y)> points=new();
 readonly List<Target> targets=new();
 bool loading,recording;
 string rawKey;
 JsonObject customCondition;
 JsonObject Menu=>Result["pieMenus"][menuIndex].AsObject();
 Target Selected=>sectorList.SelectedItem as Target;
 JsonObject Dynamic=>Selected.Node["studioDynamic"] as JsonObject;
 JsonObject Gestures=>Result["studioGestures"].AsObject();
 public Phase6Window(JsonObject key,int selectedMenu=0,int selectedSector=0,RuntimeSession runtime=null,JsonObject settings=null,string projectDirectory=null) {
  StudioTheme.UseSwitch(ringsEnabled,dynamicEnabled,visible,gesturesEnabled);
  appearanceSettings=settings;appearanceProfile=key.Parent?.Parent as JsonObject;resourceDirectory=projectDirectory;
  ownedRuntime=runtime;
  Result=(JsonObject)key.DeepClone();menuIndex=selectedMenu;
  StudioTheme.Apply(this);
  Title="Кольца, динамика и жесты";Width=980;Height=830;MinWidth=620;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  Height=Math.Min(Height,Math.Max(MinHeight,SystemParameters.WorkArea.Height-24));
  if(Result["studioGestures"]==null)Result["studioGestures"]=new JsonObject{["enabled"]=false,["hotkey"]="^!F12",["minDistance"]=30,["tolerance"]=20,["items"]=new JsonArray()};
  int mi=0;foreach(var m in SettingsDocument.Array(Result,"pieMenus")){int si=0;foreach(JsonObject sector in SettingsDocument.Array(m,"functions")){targets.Add(new(mi,si,sector,$"Меню {mi}, сектор {si} · {sector["label"]}"));si++;}mi++;}
  var root=new DockPanel{Margin=new Thickness(24)};Content=root;
  var heading=new StackPanel{Margin=new Thickness(0,0,0,22)};heading.Children.Add(new TextBlock{Text="Кольца, динамика и жесты",FontSize=26,FontWeight=FontWeights.SemiBold});var context=new TextBlock{Text=(key["name"]?.ToString()??"Текущее меню")+" · параметры и назначение секторов",FontSize=12,Margin=new Thickness(0,6,0,0)};context.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");heading.Children.Add(context);DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
  var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);bottom.Children.Add(message);
  var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};bottom.Children.Add(buttons);Button(buttons,"Применить",()=>{SaveFields();Phase6Features.Validate(Result);StudioModalHost.Close(this,true);});Button(buttons,"Отмена",()=>StudioModalHost.Close(this,false));
  var workspace=new Grid();workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1.2,GridUnitType.Star)});workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  workspace.RowDefinitions.Add(new());workspace.RowDefinitions.Add(new(){Height=GridLength.Auto});root.Children.Add(workspace);
  var sample=new StackPanel{Margin=new Thickness(16)};
  var preview=new Expander{Header="Предпросмотр меню",Content=sample,IsExpanded=true,Margin=new Thickness(12,0,0,0)};
  var previewCard=new Border{Child=preview,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Padding=new Thickness(12),Margin=new Thickness(17,0,0,0)};previewCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");previewCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  preview.SetResourceReference(Control.ForegroundProperty,"OrbitText");preview.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");Grid.SetColumn(previewCard,1);workspace.Children.Add(previewCard);var sampleLabel=new TextBlock{Text="Нажмите сектор для выбора",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};sampleLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");sample.Children.Add(sampleLabel);sample.Children.Add(menuExample);menuExample.SectorSelected+=i=>sectorList.SelectedIndex=i;
  trajectory.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty,"OrbitCanvas");
  var tabs=new TabControl();tabs.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");workspace.Children.Add(tabs);
  workspace.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=780;workspace.ColumnDefinitions[1].Width=wide?new GridLength(1,GridUnitType.Star):new GridLength(0);Grid.SetColumn(previewCard,wide?1:0);Grid.SetRow(previewCard,wide?0:1);Grid.SetColumnSpan(previewCard,wide?1:2);previewCard.Margin=wide?new Thickness(17,0,0,0):new Thickness(0,14,0,0);preview.IsExpanded=wide;};
  featureTabs=tabs;tabs.SelectionChanged+=(_,_)=>UpdateMenuExample();
  var ringPanel=Panel(tabs,"Кольца");Add(ringPanel,ringsEnabled);Field(ringPanel,"Радиусы в DIP через запятую (1–4, от 80 до 800)",radii);Field(ringPanel,"Переход между кольцами",transition);
  var map=new StackPanel();Add(ringPanel,new TextBlock{Text="Содержимое колец независимо. Центр общий. Выберите сектор и назначьте кольцо.",TextWrapping=TextWrapping.Wrap});Add(ringPanel,map);sectorList.ItemsSource=targets.Where(t=>t.Menu==menuIndex).ToList();map.Children.Add(sectorList);Field(map,"Кольцо выбранного сектора",ringAssignment);
  Button(ringPanel,"Применить радиусы и назначение",SaveRings);
  var dynamicPanel=Panel(tabs,"Динамический сектор");Add(dynamicPanel,new TextBlock{Text="Сектор выбирается на вкладке «Кольца». Варианты проверяются сверху вниз при открытии; основной сектор служит вариантом по умолчанию. Соседи сохраняют позиции.",TextWrapping=TextWrapping.Wrap});Add(dynamicPanel,dynamicEnabled);Add(dynamicPanel,variants);
  Field(dynamicPanel,"Условие: exe / class / title (содержит) / clipboardText / appRunning / fileExists",condition);Field(dynamicPanel,"Значение условия (для clipboardText не нужно)",value);
  Button(dynamicPanel,"Составное условие · AND / OR / NOT…",()=>{var source=customCondition??new JsonObject{["kind"]=condition.SelectedItem?.ToString()??"always",["value"]=value.Text};var dialog=new ConditionWindow(source){Owner=this};if(StudioModalHost.Show(this,dialog)==true){condition.SelectedIndex=-1;customCondition=dialog.Result;dynamicPreview.Text=ConditionRules.Describe(customCondition);value.IsEnabled=false;}});
  replacement.ItemsSource=targets;Field(dynamicPanel,"Скопировать действие и параметры из сектора",replacement);Field(dynamicPanel,"Название в этом состоянии",variantLabel);symbol.SelectedIndex=0;Field(dynamicPanel,"Векторный значок",symbol);Add(dynamicPanel,visible);
  var ruleButtons=new WrapPanel();Add(dynamicPanel,ruleButtons);Button(ruleButtons,"Добавить вариант",()=>SaveVariant(false));Button(ruleButtons,"Изменить вариант",()=>SaveVariant(true));Button(ruleButtons,"Выше",()=>MoveVariant(-1));Button(ruleButtons,"Ниже",()=>MoveVariant(1));Button(ruleButtons,"Удалить",()=>{if(variants.SelectedIndex>=0){Dynamic["variants"].AsArray().RemoveAt(variants.SelectedIndex);RefreshVariants();}});
  Add(dynamicPanel,new Separator());Field(dynamicPanel,"Контекст предпросмотра: EXE",exe);Field(dynamicPanel,"Класс окна",windowClass);Field(dynamicPanel,"Заголовок окна",title);Add(dynamicPanel,clipboard);
  Button(dynamicPanel,"Предпросмотр состояния",()=>{if(Selected==null)return;EnsureDynamic();Dynamic["enabled"]=dynamicEnabled.IsChecked==true;var resolved=Phase6Features.Resolve(Selected.Node,new(exe.Text,windowClass.Text,title.Text,clipboard.IsChecked==true,_=>false,_=>false));dynamicPreview.Text=$"{resolved["label"]} · {resolved["function"]} · значок {resolved["icon"]?["symbol"]??resolved["function"]} · {(resolved["visible"]?.GetValue<bool>()==false?"скрыт":"виден")}";});Add(dynamicPanel,dynamicPreview);
  Add(dynamicPanel,new TextBlock{Text="Для appRunning/fileExists здесь используется отсутствие совпадения. Выберите строку варианта для просмотра его подписи и значка без запуска действия.",TextWrapping=TextWrapping.Wrap});
  var gesturePanel=Panel(tabs,"Жесты");Add(gesturePanel,gesturesEnabled);Field(gesturePanel,"Сочетание для удержания",gestureKey);var keys=new WrapPanel();Add(gesturePanel,keys);Button(keys,"Записать сочетание",BeginRecording);Button(keys,"RButton",()=>SetKey("RButton"));Button(keys,"MButton",()=>SetKey("MButton"));
  Field(gesturePanel,"Минимальный шаг, DIP (8–200)",step);Field(gesturePanel,"Допустимое отклонение, градусов (5–22.5)",tolerance);
  Add(gesturePanel,new TextBlock{Text="Нарисуйте траекторию левой кнопкой внутри поля либо нажмите направления. Исполнение: удержание сочетания → движение → отпускание. Esc, смена окна и тайм-аут отменяют жест.",TextWrapping=TextWrapping.Wrap});Add(gesturePanel,trajectory);Field(gesturePanel,"Распознанная последовательность",path);
  var directions=new WrapPanel();Add(gesturePanel,directions);foreach(string direction in Phase6Features.Directions)Button(directions,direction,()=>{trajectory.Append(direction);});Button(directions,"Очистить",()=>{path.Clear();trajectory.SetRoute("");});
  gestureTarget.ItemsSource=targets.Where(t=>t.Node["function"]?.ToString()!="submenu").ToList();Field(gesturePanel,"Выполнить действие сектора",gestureTarget);
  var gestureButtons=new WrapPanel();Add(gesturePanel,gestureButtons);Button(gestureButtons,"Добавить жест",SaveGesture);Button(gestureButtons,"Удалить жест",()=>{if(gestureList.SelectedIndex>=0){Gestures["items"].AsArray().RemoveAt(gestureList.SelectedIndex);RefreshGestures();}});Add(gesturePanel,gestureList);
  trajectory.Recognition=()=> (int.TryParse(step.Text,out int d)?Math.Clamp(d,8,200):30,double.TryParse(tolerance.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double a)?Math.Clamp(a,5,22.5):20);
  trajectory.RouteChanged+=route=>path.Text=route;
  sectorList.SelectionChanged+=(_,_)=>LoadSector();variants.SelectionChanged+=(_,_)=>LoadVariant();
  ringAssignment.SelectionChanged+=(_,_)=>{if(!loading&&Selected is Target target&&target.Index>0&&ringAssignment.SelectedIndex>=0)target.Node["studioRing"]=ringAssignment.SelectedIndex;};
  dynamicEnabled.Checked+=(_,_)=>{if(!loading){EnsureDynamic();Dynamic["enabled"]=true;}};dynamicEnabled.Unchecked+=(_,_)=>{if(!loading&&Dynamic!=null)Dynamic["enabled"]=false;};
  ComponentDispatcher.ThreadFilterMessage+=FilterKey;root.Unloaded+=(_,_)=>{ComponentDispatcher.ThreadFilterMessage-=FilterKey;SetKey(rawKey);};Closed+=(_,_)=>{ComponentDispatcher.ThreadFilterMessage-=FilterKey;SetKey(rawKey);};Deactivated+=(_,_)=>SetKey(rawKey);
  ringsEnabled.IsChecked=Phase6Features.RingsEnabled(Menu);radii.Text=string.Join(", ",Phase6Features.Radii(Menu).Select(r=>r.ToString(CultureInfo.InvariantCulture)));transition.SelectedIndex=Menu["studioRings"]?["transition"]?.ToString()=="gap"?1:0;RefreshRingChoices();
  gesturesEnabled.IsChecked=Gestures["enabled"]?.GetValue<bool>()==true;SetKey(Gestures["hotkey"]?.ToString()??"^!F12");step.Text=Gestures["minDistance"].ToString();tolerance.Text=Gestures["tolerance"].ToString();RefreshGestures();
  sectorList.SelectedIndex=Math.Clamp(selectedSector,0,sectorList.Items.Count-1);replacement.SelectedItem=Selected;gestureTarget.SelectedIndex=0;condition.SelectedIndex=0;
  condition.SelectionChanged+=(_,_)=>{if(condition.SelectedItem!=null){customCondition=null;value.IsEnabled=true;}};
  foreach(var box in new[]{radii,exe,windowClass,title,path})box.TextChanged+=(_,_)=>UpdateMenuExample();clipboard.Checked+=(_,_)=>UpdateMenuExample();clipboard.Unchecked+=(_,_)=>UpdateMenuExample();ringsEnabled.Checked+=(_,_)=>UpdateMenuExample();ringsEnabled.Unchecked+=(_,_)=>UpdateMenuExample();gestureTarget.SelectionChanged+=(_,_)=>UpdateMenuExample();variants.SelectionChanged+=(_,_)=>UpdateMenuExample();sectorList.SelectionChanged+=(_,_)=>UpdateMenuExample();ringAssignment.SelectionChanged+=(_,_)=>UpdateMenuExample();Loaded+=(_,_)=>UpdateMenuExample();UpdateMenuExample();
 }
 public void SelectTab(int index)=>featureTabs.SelectedIndex=Math.Clamp(index,0,2);
 void UpdateMenuExample(){if(featureTabs==null||Result==null)return;try{var copy=(JsonObject)Menu.DeepClone();if(featureTabs.SelectedIndex==0){var rr=radii.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(s=>double.Parse(s,CultureInfo.InvariantCulture)).ToArray();if(rr.Length is >0 and <=4&&rr.All(r=>r>=80&&r<=800)){copy["studioRings"]=new JsonObject{["enabled"]=ringsEnabled.IsChecked==true,["radii"]=new JsonArray(rr.Select(r=>(JsonNode)JsonValue.Create(r)).ToArray())};}}int selected=Selected?.Index??0;string directions="";if(featureTabs.SelectedIndex==2){directions=path.Text;if(gestureTarget.SelectedItem is Target target&&target.Menu==menuIndex)selected=target.Index;}if(featureTabs.SelectedIndex==1&&variants.SelectedItem is Rule variant&&selected<SettingsDocument.Array(copy,"functions").Count){var source=copy["functions"][selected];var node=variant.Node["sector"].DeepClone();node["studioRing"]=source["studioRing"]?.DeepClone();copy["functions"][selected]=node;}menuExample.Show(copy,selected,new(exe.Text,windowClass.Text,title.Text,clipboard.IsChecked==true),directions,featureTabs.SelectedIndex==1&&variants.SelectedItem==null,featureTabs.SelectedIndex switch{0=>"Радиусы и распределение секторов показаны без запуска действий.",1=>"Контекст меняет только выбранное состояние; позиции остальных секторов сохраняются.",_=>HotkeyText.Display(rawKey)+" · "+directions+" → действие выделенного сектора"},appearanceSettings,resourceDirectory,appearanceProfile);}catch(FormatException){}catch(InvalidOperationException){} }
 void BeginRecording(){ownedRuntime?.PauseForRecording(true);recording=true;gestureKey.Text="Нажмите сочетание (Esc — отмена)";Focus();}
 void SetKey(string key){rawKey=key;gestureKey.Text=HotkeyText.Display(key);bool wasRecording=recording;recording=false;if(wasRecording)ownedRuntime?.PauseForRecording(false);}
 [DllImport("user32.dll")]static extern short GetKeyState(int key);
 [DllImport("user32.dll",EntryPoint="MapVirtualKeyW")]static extern uint MapVirtualKey(uint code,uint type);
 void FilterKey(ref MSG msg,ref bool handled) {
  var hostWin=Window.GetWindow(gestureKey)??this;
  if(!recording||msg.hwnd!=new WindowInteropHelper(hostWin).Handle||msg.message is not (0x100 or 0x104))return;
  int vk=msg.wParam.ToInt32();handled=true;if(vk==0xE5)vk=(int)MapVirtualKey((uint)((msg.lParam.ToInt64()>>16)&255),1);if(vk==0x1B){SetKey(rawKey);return;}if(vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C)return;
  string key=vk==0x20?"Space":vk==9?"Tab":KeyInterop.KeyFromVirtualKey(vk).ToString();if(key.Length==2&&key[0]=='D'&&char.IsDigit(key[1]))key=key[1..];
  string modifiers=(GetKeyState(0x11)<0?"^":"")+(GetKeyState(0x12)<0?"!":"")+(GetKeyState(0x10)<0?"+":"")+(GetKeyState(0x5B)<0||GetKeyState(0x5C)<0?"#":"");SetKey(modifiers+key);
 }
 void SaveFields(){SaveRings();Gestures["enabled"]=gesturesEnabled.IsChecked==true;Gestures["hotkey"]=rawKey;Gestures["minDistance"]=int.Parse(step.Text,CultureInfo.InvariantCulture);Gestures["tolerance"]=double.Parse(tolerance.Text,CultureInfo.InvariantCulture);}
 void SaveRings(){var values=radii.Text.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Select(s=>double.Parse(s,CultureInfo.InvariantCulture)).ToArray();Menu["studioRings"]=new JsonObject{["enabled"]=ringsEnabled.IsChecked==true,["radii"]=new JsonArray(values.Select(r=>(JsonNode)JsonValue.Create(r)).ToArray()),["transition"]=transition.SelectedIndex==1?"gap":"nearest"};Phase6Features.Validate(Result);RefreshRingChoices();message.Text="Радиусы и распределение применены к рабочей копии. Для сохранения нажмите «Применить».";}
 void RefreshRingChoices(){loading=true;try{ringAssignment.ItemsSource=Enumerable.Range(1,Phase6Features.Radii(Menu).Length).Select(i=>"Кольцо "+i).ToArray();if(Selected!=null)ringAssignment.SelectedIndex=Phase6Features.Ring(Selected.Node);}finally{loading=false;}}
 void LoadSector(){if(Selected==null)return;loading=true;try{ringAssignment.SelectedIndex=Phase6Features.Ring(Selected.Node);ringAssignment.IsEnabled=Selected.Index>0;dynamicEnabled.IsChecked=Dynamic?["enabled"]?.GetValue<bool>()==true;RefreshVariants();replacement.SelectedItem=Selected;variantLabel.Text=Selected.Node["label"]?.ToString();}finally{loading=false;}}
 void EnsureDynamic(){if(Selected==null)throw new InvalidOperationException("Выберите сектор.");if(Dynamic==null)Selected.Node["studioDynamic"]=new JsonObject{["enabled"]=dynamicEnabled.IsChecked==true,["variants"]=new JsonArray()};}
 void RefreshVariants(){variants.ItemsSource=(Dynamic?["variants"] as JsonArray??new()).Select((v,i)=>new Rule(i,v.AsObject(),$"{i+1}. {v["when"]?["kind"]} {v["when"]?["value"]} → {v["sector"]?["label"]}")).ToList();}
 void SaveVariant(bool update){EnsureDynamic();JsonObject sector;if(update&&variants.SelectedItem is Rule old&&replacement.SelectedItem==null)sector=(JsonObject)old.Node["sector"].DeepClone();else if(replacement.SelectedItem is Target target)sector=(JsonObject)target.Node.DeepClone();else throw new InvalidOperationException("Выберите действие сектора.");foreach(string field in new[]{"studioDynamic","studioSectorId","studioRing"})sector.Remove(field);sector["label"]=variantLabel.Text;sector["visible"]=visible.IsChecked==true;if(symbol.SelectedItem?.ToString()!="auto")sector["icon"]=new JsonObject{["symbol"]=symbol.SelectedItem?.ToString()??"none"};else sector["icon"]?.AsObject().Remove("symbol");var rule=new JsonObject{["when"]=customCondition?.DeepClone()??new JsonObject{["kind"]=condition.SelectedItem?.ToString(),["value"]=value.Text},["sector"]=sector};var rules=Dynamic["variants"].AsArray();if(update&&variants.SelectedIndex>=0)rules[variants.SelectedIndex]=rule;else rules.Add(rule);RefreshVariants();}
 void LoadVariant(){if(variants.SelectedItem is not Rule rule)return;replacement.SelectedItem=null;condition.SelectedItem=rule.Node["when"]["kind"]?.ToString();value.Text=rule.Node["when"]["value"]?.ToString();variantLabel.Text=rule.Node["sector"]["label"]?.ToString();symbol.SelectedItem=rule.Node["sector"]["icon"]?["symbol"]?.ToString()??"auto";visible.IsChecked=rule.Node["sector"]["visible"]?.GetValue<bool>()??true;dynamicPreview.Text=$"{variantLabel.Text} · {rule.Node["sector"]["function"]} · {symbol.SelectedItem}";customCondition=rule.Node["when"]?["op"]!=null||!Phase6Features.ConditionKinds.Contains(rule.Node["when"]?["kind"]?.ToString())?(JsonObject)rule.Node["when"].DeepClone():null;value.IsEnabled=customCondition==null;}
 void MoveVariant(int delta){int i=variants.SelectedIndex,j=i+delta;var rules=Dynamic?["variants"] as JsonArray;if(rules==null||i<0||j<0||j>=rules.Count)return;var node=rules[i];rules.RemoveAt(i);rules.Insert(j,node);RefreshVariants();variants.SelectedIndex=j;}
 void SaveGesture(){if(gestureTarget.SelectedItem is not Target target)throw new InvalidOperationException("Выберите действие.");target.Node["studioSectorId"]??=Guid.NewGuid().ToString("N");Gestures["items"].AsArray().Add(new JsonObject{["directions"]=path.Text,["targetId"]=target.Node["studioSectorId"].ToString()});RefreshGestures();}
 void RefreshGestures(){gestureList.ItemsSource=Gestures["items"].AsArray().Select((g,i)=>new Rule(i,g.AsObject(),g["directions"]+" → "+targets.FirstOrDefault(t=>t.Node["studioSectorId"]?.ToString()==g["targetId"]?.ToString())?.Name)).ToList();}
 void DrawTokens()=>trajectory.SetRoute(path.Text);

 void Button(Panel parent,string title,Action handler){var button=new Button{Content=title,Margin=new Thickness(0,5,8,5),Padding=new Thickness(9,5,9,5)};button.Click+=(_,_)=>{try{handler();}catch(Exception e){message.Text=e.Message;}};parent.Children.Add(button);}
 static StackPanel Panel(TabControl tabs,string title){var panel=new StackPanel{Margin=new Thickness(12)};panel.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty,"OrbitSurface");var tab=new TabItem{Header=title,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};tab.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");tabs.Items.Add(tab);return panel;}
 static void Add(Panel parent,UIElement child)=>parent.Children.Add(child);
 static void Field(Panel parent,string title,Control input){Add(parent,new TextBlock{Text=title,Margin=new Thickness(0,10,0,4),TextWrapping=TextWrapping.Wrap});Add(parent,input);}
 sealed record Target(int Menu,int Index,JsonObject Node,string Name);
 sealed record Rule(int Index,JsonObject Node,string Name);
}

public sealed partial class StudioWindow {
 void EditPhase6()=>OpenPhase6(0);
 void OpenPhase6(int tab){if(menus.Current is not MenuChoice selected)throw new InvalidOperationException("Откройте проект и выберите меню.");var dialog=new Phase6Window(selected.Key,SettingsDocument.Array(selected.Key,"pieMenus").IndexOf(selected.Menu),Math.Max(0,sectors.SelectedIndex),runtime,document.Settings,System.IO.Path.GetDirectoryName(document.FilePath)){Owner=this};dialog.SelectTab(tab);if(StudioModalHost.Show(this,dialog)!=true)return;Edit(_=>{selected.Key.Clear();foreach(var pair in dialog.Result)selected.Key[pair.Key]=pair.Value?.DeepClone();});}
}
