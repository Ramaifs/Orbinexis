using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Studio;

public sealed partial class StudioWindow {
 public static JsonArray Templates(JsonObject settings)=>settings["global"]?["studioLibrary"]?["templates"] as JsonArray??new JsonArray();
 WorkspaceEditorWindow CatalogWindow(string title,int width,int height)=>new(){Title=title,Width=width,Height=height,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner};
 static JsonObject ActionDefinition(string code,JsonObject parameters)=>new(){["function"]=code,["params"]=parameters};

 static System.Windows.Shapes.Path SearchIcon() {
  var icon=new System.Windows.Shapes.Path{Width=16,Height=16,Stretch=System.Windows.Media.Stretch.Uniform,
   StrokeThickness=1.6,StrokeStartLineCap=System.Windows.Media.PenLineCap.Round,
   StrokeEndLineCap=System.Windows.Media.PenLineCap.Round,
   Data=System.Windows.Media.Geometry.Parse("M 11,7 A 4,4 0 1 1 3,7 A 4,4 0 1 1 11,7 M 10,10 L 15,15")};
  icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"OrbitText");
  return icon;
 }

 void OpenCommandPalette() {
  var results=new List<CatalogEntry>();
  results.AddRange(destinations.Select(destination=>new CatalogEntry(destination.Title,"Раздел",()=>Navigate(destination.Page))));
  results.Add(new("Первоначальная настройка · Мастер первого запуска и выбора профиля","Настройки / Быстрый старт",()=>OpenOnboardingWizard()));
  results.Add(new("Создать новый проект · Чистый профиль или стандартные примеры","Проект / Создать",CreateNewProjectDialog));
  results.Add(new("Обновление программы · Проверить версию или перейти на GitHub","Настройки / Studio · обновления",()=>OpenSettingsTab(0)));
  results.Add(new("Оптимизация · Studio, Runtime, переводчик, память, CPU","Настройки / Оптимизация",()=>OpenSettingsTab(2)));
  results.Add(new("Переходы и анимация орбит","Настройки / Оптимизация · отключение анимации",()=>OpenSettingsTab(2)));
  results.Add(new("Скорость фонового браузера переводчика","Настройки / Оптимизация · память и скорость",()=>OpenSettingsTab(2)));
  results.Add(new("Автозагрузка · Запускать вместе с Windows","Настройки / Runtime · автостарт вход",()=>OpenSettingsTab(1)));
  results.Add(new("Тема и акцент Studio","Настройки / Studio · цвет палитра",()=>OpenSettingsTab(0)));
  results.Add(new("Рабочее пространство · панели и масштаб","Настройки / Рабочее пространство",()=>OpenSettingsTab(3)));
  if(document!=null) {
  results.Add(new("Изменения и история · Сравнить черновик, проект и Runtime","Проект / Черновик · История",OpenChangesDialog));
  results.Add(new("Карта проекта · Связи, циклы и битые ссылки (Orbit Map)","Проект / Диагностика связей",OpenOrbitMapDialog));
  results.Add(new("Библиотека пресетов · Готовые меню и профили","Проект / Пресеты и пакеты",OpenPresetLibraryDialog));
  foreach(var (profile,index) in SettingsDocument.Array(document.Settings,"appProfiles").Select((profile,index)=>(profile,index)))
   results.Add(new(profile["name"]?.ToString()??"Профиль","Профили",()=>ShowPage(StudioPage.Profiles,index:index)));
  foreach(var menu in ProjectMenus()) {
   int menuIndex=SettingsDocument.Array(menu.Key,"pieMenus").IndexOf(menu.Menu);
   string path=FormatMenuBreadcrumb(menu);
   string menuTitle=menuIndex==0?menu.Key["name"]?.ToString()??menu.Name:menu.Name;
   results.Add(new(menuTitle,path,()=>{Navigate(StudioPage.Menus);menus.Open(menu.Key,menuIndex);}));
   foreach(var (sector,index) in SettingsDocument.Array(menu.Menu,"functions").Select((sector,index)=>(sector.AsObject(),index))) {
    string label=sector["label"]?.ToString();
    if(index==0&&sector["function"]?.ToString()=="none"||string.IsNullOrWhiteSpace(label))continue;
    results.Add(new(label,path+"  ›  "+(index==0?"Центр":$"Сектор {index}"),()=>{
     Navigate(StudioPage.Menus);menus.Open(menu.Key,menuIndex);sectors.SelectedIndex=index;
    },()=> {
     menus.Open(menu.Key,menuIndex);sectors.SelectedIndex=index;
     if(sectors.SelectedItem is Sector selected)ActivateSector(selected);
    }));
   }
  }
  foreach(var chain in AutomationModel.Chains(document.Settings)) {
   string id=chain["id"].ToString(),name=chain["name"]?.ToString()??"Цепочка";
   results.Add(new(name,chain["studioMacro"]?.ToString()=="true"?"Макрос":"Цепочка",
    ()=>ShowPage(StudioPage.Chains,chainId:id),
    ()=>ExecuteAction(ActionDefinition("chain",new(){["chainId"]=id}),name)));
  }
  int tplIndex=0;
  foreach(var template in Templates(document.Settings)) {
   int currentIndex=tplIndex++;
   string name=template["name"]?.ToString()??"Шаблон",text=template["text"]?.ToString()??"";
   results.Add(new(name,"Шаблон · "+template["category"],
    ()=>ShowPage(StudioPage.Templates,index:currentIndex),
    ()=>ExecuteAction(ActionDefinition("textSnippet",new(){["template"]=text}),name)));
  }
  AddPluginCommands(results);
  }
  var dialog=CatalogWindow("Поиск команд",720,520);dialog.MinWidth=460;dialog.MinHeight=320;StudioTheme.Apply(dialog);
  var layout=new DockPanel{Margin=new Thickness(16)};dialog.Content=layout;
  var filter=new TextBox{Padding=new Thickness(35,8,10,8),MinHeight=42};
  AutomationProperties.SetName(filter,"Поиск по названию");
  var searchField=new Grid{Margin=new Thickness(0,0,0,12)};
  searchField.Children.Add(filter);
  var searchIcon=SearchIcon();searchIcon.Margin=new Thickness(13,0,0,0);
  searchIcon.HorizontalAlignment=HorizontalAlignment.Left;searchIcon.VerticalAlignment=VerticalAlignment.Center;searchIcon.IsHitTestVisible=false;
  searchField.Children.Add(searchIcon);
  var placeholder=new TextBlock{Text="Найти раздел, меню или действие",Margin=new Thickness(37,0,0,0),
   VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,TextTrimming=TextTrimming.CharacterEllipsis};
  placeholder.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");searchField.Children.Add(placeholder);
  DockPanel.SetDock(searchField,Dock.Top);layout.Children.Add(searchField);
  var footer=new WrapPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  var body=new Grid();layout.Children.Add(body);
  var list=new ListBox();body.Children.Add(list);
  AutomationProperties.SetName(list,"Результаты поиска");
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  var itemStyle=new Style(typeof(ListBoxItem),list.TryFindResource(typeof(ListBoxItem)) as Style);
  itemStyle.Setters.Add(new Setter(AutomationProperties.NameProperty,new Binding(nameof(CatalogEntry.Display))));
  itemStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding(nameof(CatalogEntry.Display))));
  list.ItemContainerStyle=itemStyle;
  var itemLayout=new FrameworkElementFactory(typeof(StackPanel));
  var itemName=new FrameworkElementFactory(typeof(TextBlock));
  itemName.SetBinding(TextBlock.TextProperty,new Binding(nameof(CatalogEntry.Name)));
  itemName.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
  itemName.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
  itemLayout.AppendChild(itemName);
  var itemPath=new FrameworkElementFactory(typeof(TextBlock));
  itemPath.SetBinding(TextBlock.TextProperty,new Binding(nameof(CatalogEntry.Context)));
  itemPath.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  itemPath.SetValue(TextBlock.FontSizeProperty,12d);
  itemPath.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
  itemLayout.AppendChild(itemPath);
  list.ItemTemplate=new DataTemplate{VisualTree=itemLayout};
  var empty=new TextBlock{Text="Ничего не найдено. Попробуйте другое название или часть пути.",
   TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Margin=new Thickness(24),
   VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
  empty.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");body.Children.Add(empty);
  Action chosen=null;
  void Select(bool execute) {
   if(list.SelectedItem is not CatalogEntry item)return;
   chosen=execute?item.Run:item.Open;
   if(chosen==null)return;
   StudioModalHost.Close(dialog,true);
  }
  var open=Command(footer,"Перейти",()=>Select(false));open.ToolTip="Enter";
  var runAction=Command(footer,"Выполнить",()=>Select(true));runAction.ToolTip="Ctrl + Enter";
  void RefreshActions() {
   open.IsEnabled=(list.SelectedItem as CatalogEntry)?.Open!=null;
   runAction.IsEnabled=(list.SelectedItem as CatalogEntry)?.Run!=null;
  }
  list.SelectionChanged+=(_,_)=>RefreshActions();
  void Filter() {
   placeholder.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
   var words=filter.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
   list.ItemsSource=results.Where(item=>words.All(word=>item.Display.Contains(word,StringComparison.CurrentCultureIgnoreCase))).ToList();
   list.SelectedIndex=list.Items.Count>0?0:-1;
   empty.Visibility=list.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
   RefreshActions();
  }
  filter.TextChanged+=(_,_)=>Filter();Filter();
  layout.PreviewKeyDown+=(_,e)=>{
   bool choosing=filter.IsKeyboardFocused||list.IsKeyboardFocusWithin;
   if(e.Key==Key.Enter&&choosing){e.Handled=true;Select(Keyboard.Modifiers.HasFlag(ModifierKeys.Control));}
   else if(e.Key==Key.Escape){StudioModalHost.Close(dialog,false);e.Handled=true;}
   else if(choosing&&list.Items.Count>0&&e.Key is Key.Up or Key.Down) {
    list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Down?1:-1),0,list.Items.Count-1);
    list.ScrollIntoView(list.SelectedItem);e.Handled=true;
   }
  };
  list.MouseDoubleClick+=(_,_)=>Select(false);
  layout.Loaded+=(_,_)=>filter.Focus();
  if(StudioModalHost.Show(this,dialog,closeOnBackdropClick:true)==true)chosen?.Invoke();
 }

 void EditTemplates()=>BuildTemplates(false);
 void OpenTemplatesWorkspace(int index)=>BuildTemplates(true,index);
 void BuildTemplates(bool embedded,int index=0) {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  var values=(JsonArray)Templates(document.Settings).DeepClone();
  var dialog=CatalogWindow("Текстовые шаблоны",720,550);StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(16)};dialog.Content=root;
  var head=new StackPanel{Margin=new Thickness(0,0,0,12)};
  head.Children.Add(new TextBlock{Text="Шаблоны текста",FontSize=28,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock{Text="Повторно используемые фрагменты с переменными даты, времени и буфера",FontSize=12.5,Margin=new Thickness(0,2,0,0)};
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  head.Children.Add(sub);
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);

  var footer=new WrapPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  var left=new DockPanel();
  var searchWrap=new Grid{Margin=new Thickness(0,0,0,8)};
  var search=new TextBox{Padding=new Thickness(32,6,8,6)};
  System.Windows.Automation.AutomationProperties.SetName(search,"Поиск шаблонов");
  var tplSearchIcon=SearchIcon();tplSearchIcon.Margin=new Thickness(10,0,0,0);
  tplSearchIcon.HorizontalAlignment=HorizontalAlignment.Left;tplSearchIcon.VerticalAlignment=VerticalAlignment.Center;tplSearchIcon.IsHitTestVisible=false;
  var tplSearchPlaceholder=new TextBlock{Text="Поиск шаблонов…",Margin=new Thickness(34,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
  tplSearchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  searchWrap.Children.Add(search);searchWrap.Children.Add(tplSearchIcon);searchWrap.Children.Add(tplSearchPlaceholder);
  DockPanel.SetDock(searchWrap,Dock.Top);left.Children.Add(searchWrap);
  var categories=new ComboBox{Margin=new Thickness(0,0,0,8)};
  System.Windows.Automation.AutomationProperties.SetName(categories,"Категория шаблона");
  DockPanel.SetDock(categories,Dock.Top);left.Children.Add(categories);
  var empty=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,8),Visibility=Visibility.Collapsed};
  DockPanel.SetDock(empty,Dock.Top);left.Children.Add(empty);
  var list=new ListBox{DisplayMemberPath="Name",BorderThickness=new Thickness(0)};left.Children.Add(list);
  var leftCard=Card(left,"OrbitSurface");
  leftCard.CornerRadius=new CornerRadius(14);leftCard.Padding=new Thickness(20);leftCard.Width=316;leftCard.Margin=new Thickness(0,0,17,0);leftCard.VerticalAlignment=VerticalAlignment.Top;
  DockPanel.SetDock(leftCard,Dock.Left);root.Children.Add(leftCard);
  root.SizeChanged+=(_,e)=>leftCard.Width=Math.Clamp(e.NewSize.Width*.314,180,350);

  var panel=new StackPanel{Margin=new Thickness(0,0,12,0)};
  var rightCard=Card(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},"OrbitSurface");
  rightCard.CornerRadius=new CornerRadius(14);rightCard.Padding=new Thickness(20);rightCard.VerticalAlignment=VerticalAlignment.Top;
  root.Children.Add(rightCard);
  var readHeader=new StackPanel{Margin=new Thickness(0,0,0,8)};
  var templateTitle=new TextBlock{FontSize=20,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
  var templateCategory=new TextBlock{FontSize=12,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap};
  templateCategory.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  readHeader.Children.Add(templateTitle);readHeader.Children.Add(templateCategory);panel.Children.Add(readHeader);
  var editor=new StackPanel();panel.Children.Add(editor);
  var name=new TextBox();var category=new TextBox();var text=new TextBox{AcceptsReturn=true,MinHeight=145,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  void Field(string title,TextBox input){
   System.Windows.Automation.AutomationProperties.SetName(input,title);
   editor.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,8,0,4)});editor.Children.Add(input);
  }
  Field("Название",name);Field("Категория",category);Field("Текст",text);
  void InsertToken(string token){int start=text.SelectionStart;text.SelectedText=token;text.Select(start+token.Length,0);text.Focus();}
  var tokensRow=new WrapPanel{Margin=new Thickness(0,6,0,0)};
  editor.Children.Add(tokensRow);
  Command(tokensRow,"+ Переменная даты",()=>InsertToken("{{date}}"));
  Command(tokensRow,"+ Время",()=>InsertToken("{{time}}"));
  Command(tokensRow,"+ Буфер",()=>InsertToken("{{clipboard}}"));
  var contentLabel=new TextBlock{Text="Текст шаблона",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,4)};
  panel.Children.Add(contentLabel);
  var sourceText=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,8,10,8)};
  var sourceBox=Card(sourceText,"OrbitCanvas");panel.Children.Add(sourceBox);
  var previewLabel=new TextBlock{Text="Как будет выглядеть ответ (тестовые значения)",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,4)};
  panel.Children.Add(previewLabel);
  var sampleClipRow=new DockPanel{Margin=new Thickness(0,2,0,8)};
  var checkLiveClipBtn=Command(sampleClipRow,"Проверить с реальным буфером…",null);
  checkLiveClipBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  checkLiveClipBtn.Margin=new Thickness(8,0,0,0);checkLiveClipBtn.Visibility=Visibility.Collapsed;
  DockPanel.SetDock(checkLiveClipBtn,Dock.Right);
  var sampleClipLabel=new TextBlock{Text="Тест {{clipboard}}:",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
  sampleClipLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(sampleClipLabel,Dock.Left);sampleClipRow.Children.Add(sampleClipLabel);
  var sampleClipInput=new TextBox{Text="[содержимое буфера обмена]",MinWidth=120};
  System.Windows.Automation.AutomationProperties.SetName(sampleClipInput,"Тестовое значение буфера обмена");
  sampleClipRow.Children.Add(sampleClipInput);
  panel.Children.Add(sampleClipRow);
  var previewText=new TextBlock{TextWrapping=TextWrapping.Wrap};
  var previewBox=new Border{Child=previewText,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(16)};
  previewBox.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  previewBox.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  panel.Children.Add(previewBox);
  var usesLabel=new TextBlock{Text="Где используется",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,16,0,4)};
  var usagePanel=new StackPanel();usesLabel.FontSize=18;usesLabel.Margin=new Thickness(0,18,0,12);usagePanel.Children.Add(usesLabel);
  var usesHost=new StackPanel();usagePanel.Children.Add(usesHost);DockPanel.SetDock(usagePanel,Dock.Bottom);left.Children.Insert(left.Children.Count-1,usagePanel);
  var note=new TextBlock{Text="Дата и время берутся на момент просмотра. Системный буфер здесь не читается.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(14)};note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");var noteFrame=Card(note,"OrbitControl");noteFrame.Margin=new Thickness(0,16,0,0);panel.Children.Add(noteFrame);
  var message=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(message);
  JsonNode selected=null,created=null;
  bool refreshing=false,editing=false,loadingFields=false;
  Button addButton=null,editButton=null,deleteButton=null,applyButton=null,cancelButton=null,closeButton=null;
  void UpdateTemplateExtras() {
   string raw=text.Text??"";
   sourceText.Text=raw.Length==0?"Шаблон пуст":raw;
   bool usesClip=SnippetPreview.UsesClipboard(raw);
   sampleClipRow.Visibility=selected!=null&&usesClip?Visibility.Visible:Visibility.Collapsed;
   checkLiveClipBtn.Visibility=selected!=null&&usesClip?Visibility.Visible:Visibility.Collapsed;
   string resolved=SnippetPreview.Render(raw,new SnippetSampleValues(DateTime.Now,string.IsNullOrEmpty(sampleClipInput.Text)?"[содержимое буфера обмена]":sampleClipInput.Text));
   previewText.Text=string.IsNullOrEmpty(resolved)?"Шаблон пуст":resolved;
   usesHost.Children.Clear();
   int count=0;
   if(selected==null||editing)return;
   string templateId=selected["id"]?.ToString();
   foreach(var menu in ProjectMenus()) {
    int menuIndex=SettingsDocument.Array(menu.Key,"pieMenus").IndexOf(menu.Menu);
    var arr=SettingsDocument.Array(menu.Menu,"functions");
    for(int si=0;si<arr.Count;si++) {
     var sec=arr[si];
     string link=sec["params"]?["snippetId"]?.ToString();
     bool matches=string.IsNullOrEmpty(link)?sec["params"]?["template"]?.ToString()==raw
      :string.Equals(link,templateId,StringComparison.Ordinal);
     if(sec["function"]?.ToString()=="textSnippet"&&matches) {
      count++;
      string lbl=$"{menu.ProfileName} / {menu.Name} · {sec["label"]}";
      int sectorIndex=si;var targetKey=menu.Key;
      var jumpBtn=Command(usesHost,lbl,()=>{
       if(embedded)ReleaseWorkspace(true);else StudioModalHost.Close(dialog,false);
       Navigate(StudioPage.Menus);menus.Open(targetKey,menuIndex);sectors.SelectedIndex=sectorIndex;
      });
      jumpBtn.HorizontalContentAlignment=HorizontalAlignment.Left;
     }
    }
   }
   if(count==0) {
    var none=new TextBlock{Text="Этот шаблон пока не назначен ни одному сектору.",FontSize=12.5,TextWrapping=TextWrapping.Wrap};
    none.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    usesHost.Children.Add(none);
   }
  }
  text.TextChanged+=(_,_)=>{if(!loadingFields)UpdateTemplateExtras();};
  sampleClipInput.TextChanged+=(_,_)=>UpdateTemplateExtras();
  checkLiveClipBtn.Click+=(_,_)=>{
   string raw=text.Text??"";
   if(!SnippetPreview.UsesClipboard(raw))return;
   if(StudioModalHost.Notify(embedded?this:dialog,
      "Прочитать текущее содержимое системного буфера обмена для предпросмотра подстановки?\nДанные останутся только на экране и не будут изменены.",
      "Подтверждение чтения буфера обмена",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
    return;
   string liveClip="";
   try {liveClip=Clipboard.ContainsText()?Clipboard.GetText():"[в буфере нет текста]";}
   catch {liveClip="[не удалось прочитать буфер]";}
   if(liveClip.Length>2000)liveClip=liveClip[..2000]+"…";
   string rendered=SnippetPreview.Render(raw,new SnippetSampleValues(DateTime.Now,liveClip));
   var dlg=CatalogWindow("Предпросмотр с текущим буфером",560,360);
   StudioTheme.Apply(dlg);
   var p=new DockPanel{Margin=new Thickness(18)};dlg.Content=p;
   var h=new TextBlock{Text="Итоговый текст при вставке сейчас:",FontWeight=FontWeights.SemiBold,FontSize=15,Margin=new Thickness(0,0,0,10)};
   DockPanel.SetDock(h,Dock.Top);p.Children.Add(h);
   var foot=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
   DockPanel.SetDock(foot,Dock.Bottom);p.Children.Add(foot);
   Command(foot,"Копировать результат",()=>{try{Clipboard.SetText(rendered);message.Text="Готовый текст скопирован в буфер.";}catch{}StudioModalHost.Close(dlg,true);}).SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   Command(foot,"Закрыть",()=>StudioModalHost.Close(dlg,false)).IsCancel=true;
   p.Children.Add(new TextBox{Text=rendered,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   StudioModalHost.Show(this,dlg,closeOnBackdropClick:true);
  };
  void UpdateMode() {
   bool hasSelection=selected!=null;
   Visibility Show(bool value)=>value?Visibility.Visible:Visibility.Collapsed;
   search.IsEnabled=categories.IsEnabled=!editing;
   list.IsHitTestVisible=list.Focusable=!editing;
   KeyboardNavigation.SetTabNavigation(list,editing?KeyboardNavigationMode.None:KeyboardNavigationMode.Continue);
   editor.Visibility=Show(editing);
   sourceBox.Visibility=contentLabel.Visibility=Visibility.Collapsed;
   previewBox.Visibility=previewLabel.Visibility=Show(hasSelection);
   usesHost.Visibility=usesLabel.Visibility=Show(hasSelection&&!editing);
   addButton.Visibility=editButton.Visibility=deleteButton.Visibility=Show(!editing);
   closeButton.Visibility=Show(!embedded&&!editing);
   editButton.IsEnabled=deleteButton.IsEnabled=hasSelection;
   applyButton.Visibility=cancelButton.Visibility=Show(editing);
   templateTitle.Text=editing?"Редактирование шаблона":selected?["name"]?.ToString()??"Выберите шаблон";
   string group=selected?["category"]?.ToString();
   templateCategory.Text=editing?"Изменения попадут в черновик проекта при применении."
    :hasSelection?(string.IsNullOrWhiteSpace(group)?"Без категории":group):"Можно выбрать шаблон слева или создать новый.";
  }
  void Pick(JsonNode node) {
   loadingFields=true;
   selected=node;name.Text=node?["name"]?.ToString()??"";category.Text=node?["category"]?.ToString()??"";text.Text=node?["text"]?.ToString()??"";
   loadingFields=false;
   UpdateMode();
   UpdateTemplateExtras();
  }
  void Commit() {
   if(selected==null||!editing)return;
   bool renamed=name.Text!=(selected["name"]?.ToString()??"");
   bool recategorized=category.Text!=(selected["category"]?.ToString()??"");
   bool changedText=text.Text!=(selected["text"]?.ToString()??"");
   if(!renamed&&!recategorized&&!changedText)return;
   if(string.IsNullOrWhiteSpace(name.Text)||name.Text.Length>120||category.Text.Length>120||text.Text.Length>32768)
    throw new InvalidOperationException("Укажите название до 120 символов и текст до 32 768 символов.");
   if(renamed)selected["name"]=name.Text.Trim();
   if(recategorized)selected["category"]=category.Text.Trim();
   if(changedText)selected["text"]=text.Text;
  }
  void Refresh(JsonNode node) {
   refreshing=true;
   string group=(categories.SelectedItem as TemplateCategory)?.Name;
   var entries=values.Select(value=>new TemplateEntry(value,value["name"]?.ToString(),value["category"]?.ToString()??"")).ToList();
   var groups=new[]{new TemplateCategory(null,"Все категории")}.Concat(entries.Select(entry=>entry.Category).Distinct(StringComparer.CurrentCultureIgnoreCase)
    .OrderBy(item=>item,StringComparer.CurrentCultureIgnoreCase).Select(item=>new TemplateCategory(item,item.Length==0?"Без категории":item))).ToList();
   categories.DisplayMemberPath=nameof(TemplateCategory.Label);
   categories.ItemsSource=groups;
   categories.SelectedItem=groups.FirstOrDefault(item=>StringComparer.CurrentCultureIgnoreCase.Equals(item.Name,group))??groups[0];
   group=((TemplateCategory)categories.SelectedItem).Name;
   var items=entries.Where(entry=>(group==null||StringComparer.CurrentCultureIgnoreCase.Equals(entry.Category,group))&&
    (entry.Name+" "+entry.Category+" "+entry.Value["text"]?.ToString()).Contains(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)).ToList();
   list.ItemsSource=items;list.SelectedItem=items.FirstOrDefault(item=>ReferenceEquals(item.Value,node));refreshing=false;
   Pick((list.SelectedItem as TemplateEntry)?.Value);
   empty.Text=values.Count==0?"Шаблонов пока нет. Нажмите «Добавить», чтобы создать первый.":"По заданным фильтрам шаблоны не найдены.";
   empty.Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;
  }
  void Edit(Action handler){try{handler();message.Text="";}catch(Exception error){message.Text=error.Message;}}
  list.SelectionChanged+=(_,_)=>{
   if(refreshing)return;
   if(editing){
    refreshing=true;list.SelectedItem=list.Items.OfType<TemplateEntry>().FirstOrDefault(item=>ReferenceEquals(item.Value,selected));refreshing=false;
    return;
   }
   try{Commit();Pick((list.SelectedItem as TemplateEntry)?.Value);}
   catch(Exception error){message.Text=error.Message;refreshing=true;list.SelectedItem=list.Items.OfType<TemplateEntry>().FirstOrDefault(item=>ReferenceEquals(item.Value,selected));refreshing=false;}
  };
  search.TextChanged+=(_,_)=>{tplSearchPlaceholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Edit(()=>{Commit();Refresh(selected);});};
  categories.SelectionChanged+=(_,_)=>{if(!refreshing)Edit(()=>{Commit();Refresh(selected);});};
  void BeginEditing() {
   if(selected==null)return;
   editing=true;UpdateMode();UpdateTemplateExtras();
   name.Focus();name.SelectAll();
  }
  addButton=Command(footer,"Добавить",()=>Edit(()=>{
   if(values.Count>=512)throw new InvalidOperationException("Достигнут лимит в 512 шаблонов.");
   var node=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["name"]="Новый шаблон",["category"]="",["text"]=""};values.Add(node);
   created=node;search.Text="";categories.SelectedIndex=0;Refresh(node);BeginEditing();
  }));
  editButton=Command(footer,"Редактировать",BeginEditing);
  editButton.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  void ApplyLibrary() {
   if(JsonNode.DeepEquals(Templates(document.Settings),values))return;
   EndTextEdit();document.Settings["global"]["studioLibrary"]??=new JsonObject();
   document.Settings["global"]["studioLibrary"]["templates"]=values.DeepClone();MarkDirty();
  }
  deleteButton=Command(footer,"Удалить выбранный",()=>Edit(()=>{
   if(selected==null)return;
   if(StudioModalHost.Notify(embedded?this:dialog,$"Удалить шаблон «{selected["name"]}» из черновика проекта?",
    "Удаление шаблона",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   values.Remove(selected);ApplyLibrary();Refresh(values.FirstOrDefault());
  }));
  dialog.ApplyPending=()=>{
   if(!editing)return;
   Commit();ApplyLibrary();created=null;editing=false;Refresh(selected);
  };
  applyButton=Command(footer,"Применить к черновику",()=>Edit(()=>{dialog.ApplyPending();editButton.Focus();}));
  applyButton.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  cancelButton=Command(footer,"Отменить правку",()=>Edit(()=>{
   var keep=selected;
   if(created!=null){values.Remove(created);keep=values.FirstOrDefault();}
   created=null;editing=false;Refresh(keep);editButton.Focus();
  }));
  closeButton=Command(footer,"Закрыть",()=>dialog.Finish(true));
  Refresh(values.ElementAtOrDefault(index));
  if(embedded)PresentWorkspace(dialog,()=>RememberRecent(StudioPage.Templates,Templates(document.Settings).ElementAtOrDefault(values.IndexOf(selected))));
  else StudioModalHost.Show(this,dialog);
 }
 sealed record TemplateEntry(JsonNode Value,string Name,string Category);
 sealed record TemplateCategory(string Name,string Label);
 sealed record CatalogEntry(string Name,string Context,Action Open,Action Run=null) {
  public string Display=>Name+"  ·  "+Context;
 }
}
