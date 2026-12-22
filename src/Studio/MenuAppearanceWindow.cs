using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Studio;

internal sealed class MenuAppearanceWindow : Window {
 internal enum Scope { Project, Profile, Menu }
 sealed record Choice(string Code,string Name);
 sealed record PreviewMenu(MenuChoice Choice,string Name);
 sealed record Row(FrameworkElement Container,Control Input,TextBlock Source,Button Reset,Border Swatch);
 static readonly Choice[] Palettes=[new("orbinexis","Orbinexis · индиго"),new("signature","Signature"),
  new("original","Из исходного профиля"),new("green","Тёмная · зелёная"),new("blue","Тёмная · синяя"),
  new("violet","Тёмная · фиолетовая"),new("amber","Тёмная · янтарная"),new("light","Светлая"),new("custom","Свои цвета")];
 static readonly Choice[] Shapes=[new("rounded","Скруглённые карточки"),new("square","Прямоугольные"),new("pill","Капсулы")];
 static readonly Choice[] Toggles=[new("true","Включено"),new("false","Выключено")];

 readonly JsonObject source,draft;
 readonly string directory;
 readonly JsonObject emptyMenu=new();
 readonly ListBox scope=new(){ItemsSource=new[]{"Проект","Профиль","Меню"},Padding=new Thickness(2)};
 readonly ComboBox profiles=new(){DisplayMemberPath="Name",Width=180};
 readonly ComboBox menus=new(){DisplayMemberPath="Name",Width=254};
 readonly MenuTestPreview preview=new();
 readonly TextBlock context=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,10)};
 readonly TextBlock previewContext=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,6,10,9)};
 readonly TextBlock error=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
 readonly Button apply=new(){Content="Применить",IsDefault=true,MinWidth=106,Margin=new Thickness(8,0,0,0)};
 readonly Dictionary<string,Row> rows=new();
 readonly Dictionary<string,string> errors=new();
 int profileIndex,menuIndex;
 Scope activeScope;
 bool updating;
 JsonArray ProfileItems=>SettingsDocument.Array(draft,"appProfiles");
 JsonObject ActiveProfile=>ProfileItems[profileIndex].AsObject();
 MenuChoice ActiveMenu=>menus.SelectedItem is PreviewMenu selected?selected.Choice:null;
 internal bool Changed {get;private set;}

 internal MenuAppearanceWindow(JsonObject settings,string directory,Scope initialScope,int initialProfile=0,MenuChoice initialMenu=null) {
  source=settings;draft=(JsonObject)settings.DeepClone();this.directory=directory;
  MenuAppearance.NormalizeLegacy(draft);
  Title="Оформление меню";Width=1100;Height=740;MinWidth=595;MinHeight=410;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  StudioTheme.Apply(this);

  var root=new DockPanel{UseLayoutRounding=true,SnapsToDevicePixels=true};
  Content=new Border{Child=root,Padding=new Thickness(16)};
  var footer=new StackPanel{Margin=new Thickness(0,10,0,0)};
  DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  error.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Polite);
  footer.Children.Add(error);
  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  footer.Children.Add(actions);
  actions.Children.Add(new Button{Content="Отмена",IsCancel=true,MinWidth=88});
  apply.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  actions.Children.Add(apply);

  var header=new StackPanel();
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  header.Children.Add(Heading("Оформление меню",24));
  var controls=new WrapPanel{Margin=new Thickness(0,6,0,0)};
  header.Children.Add(controls);
  var horizontal=new FrameworkElementFactory(typeof(StackPanel));
  horizontal.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
  scope.ItemsPanel=new ItemsPanelTemplate(horizontal);
  ScrollViewer.SetVerticalScrollBarVisibility(scope,ScrollBarVisibility.Disabled);
  LabelControl(controls,"Уровень оформления",scope);
  LabelControl(controls,"Профиль предпросмотра",profiles);
  LabelControl(controls,"Меню предпросмотра",menus);
  context.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  header.Children.Add(context);

  var content=new Grid();
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.05,GridUnitType.Star)});
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  root.Children.Add(content);
  var fields=new StackPanel{Margin=new Thickness(12,9,12,10)};
  var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  scroll.Resources.Add(typeof(ScrollBar),FindResource("OrbitVerticalScrollBar"));
  AutomationProperties.SetName(scroll,"Параметры оформления");
  content.Children.Add(Surface(scroll));

  fields.Children.Add(Heading("Пресет и палитра"));
  AddChoice(fields,"palette","Пресет или палитра",Palettes);
  AddChoice(fields,"widgetStyle","Форма карточек",Shapes);
  AddText(fields,"background","Фон",ParseColor);
  AddText(fields,"text","Цвет текста",ParseColor);
  var effects=Heading("Эффекты");effects.Margin=new Thickness(0,14,0,4);fields.Children.Add(effects);
  AddText(fields,"accent","Акцент",ParseColor);
  AddText(fields,"highlightPercent","Подсветка направления",value=>ParseNumber(value,0,40));
  AddText(fields,"fillAlpha","Непрозрачность карточек",value=>ParseNumber(value,0,255));
  AddChoice(fields,"lineEnabled","Линия выбора",Toggles,boolean:true);
  var additional=new StackPanel{Margin=new Thickness(0,0,0,6)};
  var expanderLabel=new TextBlock{Text="Дополнительные эффекты",FontWeight=FontWeights.SemiBold};
  expanderLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  fields.Children.Add(new Expander{Header=expanderLabel,Content=additional,Margin=new Thickness(0,9,0,0)});
  AddText(additional,"selectedFillAlpha","Непрозрачность выбранной карточки",value=>ParseNumber(value,0,255));
  AddText(additional,"lineColor","Цвет линии",ParseColor);
  AddText(additional,"lineAlpha","Непрозрачность линии",value=>ParseNumber(value,0,255));
  AddText(additional,"lineWidth","Толщина линии",value=>ParseNumber(value,1,16));
  AddChoice(additional,"lineGlow","Свечение линии",Toggles,boolean:true);
  AddChoice(additional,"lineSmooth","Сглаживание линии",Toggles,boolean:true);

  var previewPanel=new DockPanel();
  var previewSurface=Surface(previewPanel);previewSurface.ClipToBounds=true;Grid.SetColumn(previewSurface,2);content.Children.Add(previewSurface);
  var previewTitle=Heading("Предпросмотр Runtime");previewTitle.Margin=new Thickness(10,8,10,8);
  DockPanel.SetDock(previewTitle,Dock.Top);previewPanel.Children.Add(previewTitle);
  previewContext.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(previewContext,Dock.Bottom);previewPanel.Children.Add(previewContext);
  previewPanel.Children.Add(preview);

  updating=true;
  profiles.ItemsSource=ProfileItems.Select((item,index)=>new Choice(index.ToString(),ProfileName(item))).ToList();
  profileIndex=Math.Clamp(initialProfile,0,ProfileItems.Count-1);profiles.SelectedIndex=profileIndex;
  activeScope=initialScope;scope.SelectedIndex=(int)activeScope;
  LoadMenus(initialMenu==null?null:DraftMenu(initialMenu.Menu));
  updating=false;
  scope.SelectionChanged+=(_,_)=>SelectContext();
  profiles.SelectionChanged+=(_,_)=>SelectContext();
  menus.SelectionChanged+=(_,_)=>SelectContext();
  preview.MenuChanged+=menu=>{
   if(menus.Items.Cast<PreviewMenu>().FirstOrDefault(candidate=>ReferenceEquals(candidate.Choice.Menu,menu)) is {} choice)
    menus.SelectedItem=choice;
  };
  apply.Click+=(_,_)=>Apply();
  Refresh();
 }

 void SelectContext() {
  if(updating)return;
  updating=true;
  try {
   if(errors.Count>0) {
    scope.SelectedIndex=(int)activeScope;profiles.SelectedIndex=profileIndex;menus.SelectedIndex=menuIndex;
    error.Text="Исправьте значение или сбросьте строку перед сменой уровня.";
    return;
   }
   activeScope=(Scope)scope.SelectedIndex;
   if(profiles.SelectedIndex!=profileIndex) {
    var previous=ActiveMenu?.Menu;
    profileIndex=profiles.SelectedIndex;
    LoadMenus(previous);
   }
   menuIndex=menus.SelectedIndex;
  } finally {updating=false;}
  Refresh();
 }
 void LoadMenus(JsonObject selected) {
  var choices=ProfileRules.RuntimeKeySources(ProfileItems,profileIndex).SelectMany(key=>MenuNavigator.ForKey(key.AsObject(),ProfileName(ActiveProfile)))
   .Select(menu=>new PreviewMenu(menu,menu.KeyName+" / "+menu.Name+(ProfileRules.Enabled(menu.Key)?"":" · выключено"))).ToList();
  menus.ItemsSource=choices;menus.IsEnabled=choices.Count>0;
  menuIndex=choices.FindIndex(choice=>ReferenceEquals(choice.Choice.Menu,selected));
  if(menuIndex<0&&choices.Count>0)menuIndex=0;
  menus.SelectedIndex=menuIndex;
 }
 JsonObject DraftMenu(JsonObject original) {
  var localKey=original.Parent.Parent;
  var localProfile=localKey.Parent.Parent;
  int p=SettingsDocument.Array(source,"appProfiles").IndexOf(localProfile);
  int k=SettingsDocument.Array(localProfile,"pieKeys").IndexOf(localKey);
  int m=SettingsDocument.Array(localKey,"pieMenus").IndexOf(original);
  return ProfileItems[p]["pieKeys"][k]["pieMenus"][m].AsObject();
 }
 (JsonObject Parent,string Property) Target(bool ensure) {
  if(activeScope==Scope.Project)return (draft["global"].AsObject(),"modernAppearance");
  if(activeScope==Scope.Menu)return (ActiveMenu?.Menu,"studioStyle");
  if(ensure)ActiveProfile["studioProfile"]??=new JsonObject();
  return (ActiveProfile["studioProfile"] as JsonObject,"menuAppearance");
 }
 JsonObject Local(bool ensure=false) {
  var target=Target(ensure);
  if(target.Parent==null)return null;
  if(ensure)target.Parent[target.Property]??=new JsonObject();
  return target.Parent[target.Property] as JsonObject;
 }
 bool IsOwn(JsonObject options,string key)=>options?[key]!=null||key=="highlightPercent"&&options?["selectedAlpha"]!=null;
 void SetField(string key,JsonNode value) {
  var options=Local(true);
  if(options==null)return;
  if(key=="highlightPercent")options.Remove("selectedAlpha");
  options[key]=value;
  errors.Remove(key);
  Refresh(key);
 }
 void ResetField(string key) {
  var options=Local();
  options?.Remove(key);
  if(key=="highlightPercent")options?.Remove("selectedAlpha");
  if(options is {Count:0}) {
   var target=Target(false);
   target.Parent.Remove(target.Property);
  }
  errors.Remove(key);
  Refresh();
 }
 void Refresh(string editing=null) {
  updating=true;
  try {
   var item=ActiveMenu;
   var menu=item?.Menu??emptyMenu;
   var level=MenuAppearance.ResolveWithSources(draft,menu,ActiveProfile,activeScope!=Scope.Project,activeScope==Scope.Menu);
   var local=Local();
   var colors=level.Colors;
   var values=new Dictionary<string,string>{
    ["palette"]=level.Palette,["widgetStyle"]=level.Shape,["background"]=colors.Background,["text"]=colors.Text,["accent"]=colors.Accent,
    ["highlightPercent"]=Math.Round(colors.HighlightPercent).ToString(CultureInfo.InvariantCulture),
    ["fillAlpha"]=colors.FillAlpha.ToString(),["selectedFillAlpha"]=colors.SelectedFillAlpha.ToString(),
    ["lineEnabled"]=Flag(colors.LineEnabled),["lineColor"]=colors.LineColor,["lineAlpha"]=colors.LineAlpha.ToString(),
    ["lineWidth"]=colors.LineWidth.ToString(),["lineGlow"]=Flag(colors.LineGlow),["lineSmooth"]=Flag(colors.LineSmooth)
   };
   foreach(var (key,row) in rows) {
    bool projectColor=activeScope==Scope.Project&&level.Palette=="custom";
    bool visible=key is not ("background" or "text")||projectColor;
    bool editable=(activeScope!=Scope.Menu||item!=null)&&(key!="accent"||activeScope!=Scope.Project||projectColor);
    bool own=IsOwn(local,key)&&editable;
    row.Container.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
    row.Input.IsEnabled=editable;
    StudioTheme.SetHasFieldError(row.Input,errors.ContainsKey(key));
    row.Reset.IsEnabled=editable&&(own||errors.ContainsKey(key));
    if(key!=editing&&!errors.ContainsKey(key)) {
     if(row.Input is TextBox text)text.Text=values[key];
     else ((ComboBox)row.Input).SelectedValue=values[key];
    }
    string value=key=="highlightPercent"?values[key]+"%":values[key];
    if(row.Swatch!=null)row.Swatch.Background=StudioTheme.Brush(values[key]);
    if(row.Input is ComboBox picker&&picker.SelectedItem is Choice choice)value=choice.Name;
    row.Source.Text=value+" · "+(own?"Задано здесь":level.Sources[key]);
    row.Source.SetResourceReference(TextBlock.ForegroundProperty,own?"OrbitFocus":"OrbitMuted");
   }
   var owner=item?.Key.Parent?.Parent;
   context.Text=activeScope switch {
    Scope.Project=>"Значения по умолчанию для проекта.",
    Scope.Profile=>"Переопределения профиля «"+ProfileName(ActiveProfile)+"».",
    _ when item==null=>"У этого профиля нет меню для редактирования.",
    _ when !ReferenceEquals(owner,ActiveProfile)=>"Исходное меню профиля «"+ProfileName(owner)+"». Правка применяется во всех наследующих профилях.",
    _=>"Переопределения выбранного меню."
   };
   previewContext.Text=item==null?"У этого профиля нет меню для предпросмотра.":
    "Действующее оформление · "+ProfileName(ActiveProfile)+" / "+item.Name;
   preview.Show(draft,item?.Key,item?.Menu,directory,ActiveProfile,showSelection:true);
   apply.IsEnabled=errors.Count==0;
   error.Text=errors.Values.FirstOrDefault()??"";
  } finally {updating=false;}
 }
 void Apply() {
  if(errors.Count>0)return;
  try {MenuAppearance.Validate(draft);}
  catch(InvalidDataException exception){error.Text=exception.Message;return;}
  Changed=CopyValue(source["global"].AsObject(),draft["global"].AsObject(),"modernAppearance");
  var originals=SettingsDocument.Array(source,"appProfiles");
  for(int p=0;p<ProfileItems.Count;p++) {
   var original=originals[p].AsObject();
   var profile=ProfileItems[p];
   var metadata=profile["studioProfile"] as JsonObject;
   var previous=original["studioProfile"] as JsonObject;
   if(!JsonNode.DeepEquals(previous?["menuAppearance"],metadata?["menuAppearance"])) {
    original["studioProfile"]??=new JsonObject();
    Changed|=CopyValue(original["studioProfile"].AsObject(),metadata,"menuAppearance");
   }
   var keys=SettingsDocument.Array(profile,"pieKeys");
   for(int k=0;k<keys.Count;k++) {
    var draftMenus=SettingsDocument.Array(keys[k],"pieMenus");
    for(int m=0;m<draftMenus.Count;m++)
     Changed|=CopyValue(original["pieKeys"][k]["pieMenus"][m].AsObject(),draftMenus[m].AsObject(),"studioStyle");
   }
  }
  DialogResult=true;
 }
 internal static bool CopyValue(JsonObject target,JsonObject from,string property) {
  var value=from?[property];
  if(JsonNode.DeepEquals(target[property],value))return false;
  if(value==null)target.Remove(property);else target[property]=value.DeepClone();
  return true;
 }

 void AddText(Panel panel,string key,string title,Func<string,JsonNode> parse) {
  var input=new TextBox{VerticalContentAlignment=VerticalAlignment.Center};
  AddRow(panel,key,title,input,key is "background" or "text" or "accent" or "lineColor");
  input.TextChanged+=(_,_)=>{
   if(updating)return;
   try {SetField(key,parse(input.Text.Trim()));}
   catch(FormatException exception) {
    errors[key]=title+". "+exception.Message;
    StudioTheme.SetHasFieldError(input,true);
    rows[key].Reset.IsEnabled=true;apply.IsEnabled=false;error.Text=errors[key];
   }
  };
 }
 void AddChoice(Panel panel,string key,string title,Choice[] choices,bool boolean=false) {
  var input=new ComboBox{ItemsSource=choices,DisplayMemberPath="Name",SelectedValuePath="Code"};
  AddRow(panel,key,title,input);
  input.SelectionChanged+=(_,_)=>{
   if(updating||input.SelectedValue is not string value)return;
   SetField(key,boolean?JsonValue.Create(value=="true"):JsonValue.Create(value));
  };
 }
 void AddRow(Panel panel,string key,string title,Control input,bool color=false) {
  var row=new Grid{Margin=new Thickness(0,5,0,5)};
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.9,GridUnitType.Star),MinWidth=80});
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(34)});
  var caption=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
  var sourceText=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
  AutomationProperties.SetName(sourceText,"Источник: "+title);
  var labels=new StackPanel{Margin=new Thickness(0,0,7,0)};
  labels.Children.Add(caption);labels.Children.Add(sourceText);row.Children.Add(labels);
  AutomationProperties.SetName(input,title);AutomationProperties.SetLabeledBy(input,caption);
  input.VerticalAlignment=VerticalAlignment.Center;
  Border swatch=null;
  if(color) {
   swatch=new Border{Width=15,Height=15,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,0,6,0),
    BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center};
   swatch.SetResourceReference(Border.BorderBrushProperty,"OrbitControlStroke");
   var editor=new DockPanel();DockPanel.SetDock(swatch,Dock.Left);editor.Children.Add(swatch);editor.Children.Add(input);
   Grid.SetColumn(editor,1);row.Children.Add(editor);
  } else {
   Grid.SetColumn(input,1);row.Children.Add(input);
  }
  var reset=new Button{Content="↶",Margin=new Thickness(4,0,0,0),Padding=new Thickness(1),
   VerticalAlignment=VerticalAlignment.Center,ToolTip="Сбросить и использовать унаследованное значение"};
  AutomationProperties.SetName(reset,"Сбросить: "+title);
  reset.Click+=(_,_)=>ResetField(key);
  Grid.SetColumn(reset,2);row.Children.Add(reset);panel.Children.Add(row);
  rows.Add(key,new Row(row,input,sourceText,reset,swatch));
 }
 static void LabelControl(Panel parent,string title,Control control) {
  var stack=new StackPanel{Margin=new Thickness(0,0,10,2)};
  var label=new TextBlock{Text=title,FontSize=12,Margin=new Thickness(0,0,0,3)};
  label.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  AutomationProperties.SetName(control,title);AutomationProperties.SetLabeledBy(control,label);
  stack.Children.Add(label);stack.Children.Add(control);parent.Children.Add(stack);
 }
 static TextBlock Heading(string text,double size=17)=>new(){Text=text,FontSize=size,FontWeight=FontWeights.SemiBold};
 static Border Surface(UIElement child) {
  var border=new Border{Child=child,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8)};
  border.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  border.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  return border;
 }
 static string ProfileName(JsonNode profile)=>profile?["name"]?.ToString()??"Профиль";
 static string Flag(bool value)=>value?"true":"false";
 static JsonNode ParseColor(string value)=>MenuAppearance.Color(value)?JsonValue.Create(value.ToUpperInvariant()):
  throw new FormatException("Введите цвет как #RRGGBB.");
 static JsonNode ParseNumber(string text,int min,int max)=>
  int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)&&value>=min&&value<=max?
   JsonValue.Create(value):throw new FormatException($"Введите целое число от {min} до {max}.");
}
