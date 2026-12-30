using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Microsoft.Win32;

namespace Studio;

public sealed partial class StudioWindow {
 void ShowIconLibrary(Sector sector,bool embedded=false) {
  string projectDirectory=Path.GetDirectoryName(document.FilePath);
  string projectIcons=Path.Combine(projectDirectory,"resources","icons");
  var global=document.Settings["global"].AsObject();
  var metadata=(JsonObject)(global["studioLibrary"]?["icons"]?.DeepClone()??new JsonObject());
  var dialog=CatalogWindow("Библиотека иконок · Orbinexis Studio",900,640);StudioTheme.Apply(dialog);
  var root=new DockPanel{Margin=new Thickness(16)};dialog.Content=root;
  var titleBlock=new StackPanel{Margin=new Thickness(0,0,0,12)};
  titleBlock.Children.Add(new TextBlock{Text="Библиотека иконок",FontSize=28,FontWeight=FontWeights.SemiBold});
  var titleSub=new TextBlock{Text=$"Сектор «{sector.Node["label"]}» · выберите иконку и назначьте её в черновик",
   FontSize=12.5,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap};
  titleSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  titleBlock.Children.Add(titleSub);
  DockPanel.SetDock(titleBlock,Dock.Top);root.Children.Add(titleBlock);
  var commands=new WrapPanel{Margin=new Thickness(0,12,0,0),HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(commands,Dock.Bottom);root.Children.Add(commands);
  var columns=new Grid();columns.ColumnDefinitions.Add(new());columns.ColumnDefinitions.Add(new(){Width=new GridLength(282)});
  columns.SizeChanged+=(_,e)=>columns.ColumnDefinitions[1].Width=new GridLength(Math.Clamp(e.NewSize.Width*.28,235,354));
  root.Children.Add(columns);
  var left=new DockPanel();
  var leftCard=Card(left,"OrbitSurface");leftCard.CornerRadius=new CornerRadius(14);leftCard.Padding=new Thickness(20);leftCard.Margin=new Thickness(0,0,17,0);
  columns.Children.Add(leftCard);
  var filterWrap=new Grid{Margin=new Thickness(0,0,0,8)};
  var filter=new TextBox{Padding=new Thickness(32,6,8,6)};
  AutomationProperties.SetName(filter,"Поиск по названию или тегам");
  var iconSearchSvg=SearchIcon();iconSearchSvg.Margin=new Thickness(10,0,0,0);
  iconSearchSvg.HorizontalAlignment=HorizontalAlignment.Left;iconSearchSvg.VerticalAlignment=VerticalAlignment.Center;iconSearchSvg.IsHitTestVisible=false;
  var filterPlaceholder=new TextBlock{Text="Название или папка",Margin=new Thickness(34,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
  filterPlaceholder.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  filterWrap.Children.Add(filter);filterWrap.Children.Add(iconSearchSvg);filterWrap.Children.Add(filterPlaceholder);
  
  var favorites=new CheckBox{Content="Только избранные",Margin=new Thickness(0,0,0,8)};
  var filterRow=new Grid{Margin=new Thickness(0,0,0,8)};
  filterRow.ColumnDefinitions.Add(new(){Width=new GridLength(1.4,GridUnitType.Star)});filterRow.ColumnDefinitions.Add(new(){Width=new GridLength(10)});filterRow.ColumnDefinitions.Add(new());filterRow.ColumnDefinitions.Add(new(){Width=new GridLength(10)});filterRow.ColumnDefinitions.Add(new());
  var category=new ComboBox();
  AutomationProperties.SetName(category,"Категория иконок");
  var sort=new ComboBox{ItemsSource=new[]{"По папкам","По названию","По дате","По последнему использованию"},SelectedIndex=0};
  Grid.SetColumn(filterWrap,0);Grid.SetColumn(category,2);Grid.SetColumn(sort,4);filterWrap.Margin=new Thickness(0);
  StackPanel FieldCell(string title,UIElement control){var cell=new StackPanel();cell.Children.Add(new TextBlock{Text=title,FontSize=12,Foreground=StudioTheme.Brush(StudioTheme.Palette.Muted),Margin=new Thickness(0,0,0,6)});cell.Children.Add(control);return cell;}
  var searchCell=FieldCell("Поиск",filterWrap);var categoryCell=FieldCell("Папка",category);Grid.SetColumn(categoryCell,2);var sortCell=FieldCell("Сортировка",sort);Grid.SetColumn(sortCell,4);filterRow.Children.Add(searchCell);filterRow.Children.Add(categoryCell);filterRow.Children.Add(sortCell);
  DockPanel.SetDock(filterRow,Dock.Top);left.Children.Add(filterRow);DockPanel.SetDock(favorites,Dock.Top);left.Children.Add(favorites);
  AutomationProperties.SetName(sort,"Сортировка иконок");
  var resultsLabel=new TextBlock{Margin=new Thickness(2,0,0,8),TextWrapping=TextWrapping.Wrap};
  resultsLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(resultsLabel,Dock.Top);left.Children.Add(resultsLabel);
  var missingUsages=new List<MissingIconUsage>();
  var missingBannerText=new TextBlock{FontSize=12.5,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  missingBannerText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  var missingBannerTools=new WrapPanel{Margin=new Thickness(0,6,0,0)};
  var missingBannerBody=new StackPanel();
  missingBannerBody.Children.Add(missingBannerText);
  missingBannerBody.Children.Add(missingBannerTools);
  var missingBanner=new Border{
   Child=missingBannerBody,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,10),Visibility=Visibility.Collapsed
  };
  missingBanner.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  missingBanner.SetResourceReference(Border.BorderBrushProperty,"OrbitError");
  DockPanel.SetDock(missingBanner,Dock.Top);left.Children.Add(missingBanner);
  var list=new ListBox{BorderThickness=new Thickness(0),Background=System.Windows.Media.Brushes.Transparent};
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  var groupStarts=new Dictionary<string,string>();VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
  AutomationProperties.SetName(list,"Иконки");
  var labelConverter=new IconDisplayNameConverter();
  left.Children.Add(list);
  var form=new StackPanel{Margin=new Thickness(14)};
  var inspector=Card(InspectorScroll(form),"OrbitSurface");inspector.CornerRadius=new CornerRadius(14);Grid.SetColumn(inspector,1);columns.Children.Add(inspector);
  var sample=new ContentControl{Width=48,Height=48};
  var sampleBox=new Border{Child=sample,Width=60,Height=60,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,12,0)};
  sampleBox.SetResourceReference(Border.BackgroundProperty,"OrbitBackground");sampleBox.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  var iconHeaderTitle=new TextBlock{Text="Иконка сектора",FontSize=16,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
  var description=new TextBlock{FontSize=11,Margin=new Thickness(0,3,0,0),TextWrapping=TextWrapping.Wrap};description.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  var selectedInfo=new StackPanel{VerticalAlignment=VerticalAlignment.Center};selectedInfo.Children.Add(iconHeaderTitle);selectedInfo.Children.Add(description);
  var iconSpot=new DockPanel{Margin=new Thickness(0,0,0,10)};
  DockPanel.SetDock(sampleBox,Dock.Left);iconSpot.Children.Add(sampleBox);iconSpot.Children.Add(selectedInfo);
  form.Children.Add(iconSpot);
  bool severalProfiles=ProjectMenus().Select(m=>m.ProfileName).Distinct().Count()>1;
  var targetList=new List<(MenuChoice Menu,int Index,JsonObject Node,string Label)>();
  foreach(var menu in ProjectMenus()) {
   var nodes=SettingsDocument.Array(menu.Menu,"functions");
   for(int i=0;i<nodes.Count;i++) {
    var node=nodes[i].AsObject();string caption=node["label"]?.ToString();
    var title=menu.Name=="Главное меню"?menu.Key["name"]?.ToString()??menu.Name:menu.Name;
    targetList.Add((menu,i,node,$"{(severalProfiles?menu.ProfileName+" / ":"")}{title} / {(string.IsNullOrWhiteSpace(caption)?(i==0?"Центр":"Без названия"):caption)}"));
   }
  }
  var pickerTarget=new ComboBox{ItemsSource=targetList.Select(t=>t.Label).ToList(),SelectedIndex=targetList.FindIndex(t=>ReferenceEquals(t.Node,sector.Node))};
  AutomationProperties.SetName(pickerTarget,"Меню и сектор");
  var comparison=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
  var before=new ContentControl();var after=new ContentControl();
  comparison.Children.Add(before);comparison.Children.Add(new TextBlock{Text="→",FontSize=22,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(19,0,19,0)});comparison.Children.Add(after);
  var compareBox=Card(comparison,"OrbitCanvas");compareBox.Padding=new Thickness(14);compareBox.Margin=new Thickness(0,12,0,0);
  void OpenTarget(){
   if(pickerTarget.SelectedIndex<0)return;
   var t=targetList[pickerTarget.SelectedIndex];
   if(embedded)ReleaseWorkspace(true);else StudioModalHost.Close(dialog,false);
   Navigate(StudioPage.Menus);menus.Open(t.Menu.Key,SettingsDocument.Array(t.Menu.Key,"pieMenus").IndexOf(t.Menu.Menu));sectors.SelectedIndex=t.Index;
  }
  var tags=new TextBox();var size=new TextBox{Text=sector.Node["icon"]?["size"]?.ToString()??"24"};
  var monochrome=new CheckBox{Content="Одноцветная иконка",IsChecked=false,Margin=new Thickness(0,12,0,4)};
  var color=new TextBox{Text=sector.Node["icon"]?["tintColor"]?.ToString()??""};
  void Field(string title,TextBox input){
   AutomationProperties.SetName(input,title);
   form.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,9,0,4)});form.Children.Add(input);
  }
  var advancedIcon=new StackPanel();
  Field("Теги · через запятую",tags);Field("Размер · 12–32 px",size);form.Children.Add(monochrome);Field("Цвет · #RRGGBB или акцент меню",color);
  foreach(var child in form.Children.Cast<UIElement>().Skip(1).ToArray()){form.Children.Remove(child);advancedIcon.Children.Add(child);}
  var iconOptions=new Expander{Header="Параметры иконки",Content=advancedIcon,Margin=new Thickness(0,10,0,16)};form.Children.Add(iconOptions);
  var usesHeading=new TextBlock{Text="Где используется",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,4)};
  var usesHost=new StackPanel();
  form.Children.Add(usesHeading);form.Children.Add(usesHost);
  var message=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,9,0,0)};form.Children.Add(message);
  string selected=null,tagsFor=null;
  int tileColumns=4;
  bool refreshing=false;
  Button assignBtn=null,favoriteBtn=null;
  Button selectedTile=null;
  void MarkTile(Button button) {
   bool active=StringComparer.OrdinalIgnoreCase.Equals(button.DataContext as string,selected);
   button.BorderThickness=new Thickness(1);
   if(active)button.SetResourceReference(Control.BorderBrushProperty,"OrbitAccent");else button.BorderBrush=System.Windows.Media.Brushes.Transparent;
   button.SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitCanvas");
   if(active)selectedTile=button;
  }
  void BuildTileTemplate() {
   var tile=new FrameworkElementFactory(typeof(Button));
   tile.SetValue(FrameworkElement.HeightProperty,96.0);tile.SetValue(Control.PaddingProperty,new Thickness(2));tile.SetValue(FrameworkElement.MarginProperty,new Thickness(4));
   tile.SetBinding(AutomationProperties.NameProperty,new System.Windows.Data.Binding("."){Converter=labelConverter});
   tile.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("."));
   var tileRoot=new FrameworkElementFactory(typeof(Grid));
   var body=new FrameworkElementFactory(typeof(StackPanel));
   body.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
   var image=new FrameworkElementFactory(typeof(ContentControl));image.SetValue(FrameworkElement.WidthProperty,24.0);image.SetValue(FrameworkElement.HeightProperty,24.0);
   image.SetBinding(ContentControl.ContentProperty,new System.Windows.Data.Binding("."){Converter=new LibraryIconConverter(projectDirectory)});
   body.AppendChild(image);
   var name=new FrameworkElementFactory(typeof(TextBlock));name.SetValue(TextBlock.FontSizeProperty,11.8);name.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);name.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
   name.SetValue(FrameworkElement.MarginProperty,new Thickness(3,8,3,0));name.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("."){Converter=labelConverter});body.AppendChild(name);
   tileRoot.AppendChild(body);
   tile.AppendChild(tileRoot);
   tile.AddHandler(FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>MarkTile((Button)sender)));
   tile.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,e)=>{
    RememberTags();selected=(string)((Button)sender).DataContext;
    if(selectedTile!=null)MarkTile(selectedTile);
    MarkTile((Button)sender);
    list.SelectedItem=list.Items.Cast<string[]>().FirstOrDefault(row=>row.Contains(selected));
    Pick();e.Handled=true;
   }));
   var tiles=new FrameworkElementFactory(typeof(ItemsControl));tiles.SetBinding(ItemsControl.ItemsSourceProperty,new System.Windows.Data.Binding("."));
   tiles.SetValue(ItemsControl.ItemTemplateProperty,new DataTemplate{VisualTree=tile});
   var panel=new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.UniformGrid));panel.SetValue(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty,tileColumns);
   tiles.SetValue(ItemsControl.ItemsPanelProperty,new ItemsPanelTemplate(panel));var groupRow=new FrameworkElementFactory(typeof(StackPanel));
   var heading=new FrameworkElementFactory(typeof(TextBlock));heading.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
   heading.SetValue(TextBlock.FontSizeProperty,14.0);heading.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("."){Converter=new FolderHeading(groupStarts)});
   var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(MarginProperty,new Thickness(4,13,0,4)));
   var empty=new Trigger{Property=TextBlock.TextProperty,Value=""};empty.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));style.Triggers.Add(empty);heading.SetValue(StyleProperty,style);
   groupRow.AppendChild(heading);groupRow.AppendChild(tiles);list.ItemTemplate=new DataTemplate{VisualTree=groupRow};
  }
  List<string> files=new();
  const string All="Все папки",Legacy="Другие наборы",Unsorted="Без категории";
  static bool Pack(string path)=>path.StartsWith("Orbinexis/",StringComparison.OrdinalIgnoreCase);
  static string Category(string path)=>Pack(path)?path.Split('/')[1]:path.Contains('/')?path[..path.IndexOf('/')]:Unsorted;
  void Scan() {
   string previousCategory=category.SelectedItem as string;
   files=new[]{projectIcons,Path.Combine(MenuVisuals.AssetsRoot,"assets","icons"),Path.Combine(MenuVisuals.AssetsRoot,"upstream","src","icons")}
    .Where(Directory.Exists).SelectMany(folder=>Directory.EnumerateFiles(folder,"*.png",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint})
     .Select(path=>Path.GetRelativePath(folder,path).Replace(Path.DirectorySeparatorChar,'/'))).Where(IconFiles.Safe).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
   var folders=files.Where(Pack).Select(Category).Distinct().OrderBy(x=>x).ToArray();
   titleSub.Text=$"{menus.Current?.ProfileName} · {files.Count(Pack)} значков в наборе Orbinexis · папок {folders.Length}";
   category.ItemsSource=new[]{All}.Concat(folders).Concat(files.Any(f=>!Pack(f))?new[]{Legacy}:Array.Empty<string>()).Concat(files.Where(f=>!Pack(f)).Select(Category).Distinct().Except(folders).OrderBy(x=>x)).ToList();
   category.SelectedItem=previousCategory??All;
   if(category.SelectedIndex<0)category.SelectedIndex=0;
   missingUsages=IconRecovery.FindMissing(document.Settings,projectDirectory,MenuVisuals.AssetsRoot);
   int uniqueMissing=missingUsages.Select(u=>u.MissingPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
   if(uniqueMissing>0) {
    missingBannerText.Text=$"⚠ Потеряно иконок: {uniqueMissing} (используются в {missingUsages.Count} секторах)";
    missingBanner.Visibility=Visibility.Visible;
   } else {
    missingBanner.Visibility=Visibility.Collapsed;
   }
  }
  void ShowMissingIconsDialog() {
   var missing=IconRecovery.FindMissing(document.Settings,projectDirectory,MenuVisuals.AssetsRoot);
   var dlg=CatalogWindow("Потерянные пути иконок",660,520);
   StudioTheme.Apply(dlg);
   var dlgRoot=new DockPanel{Margin=new Thickness(18)};dlg.Content=dlgRoot;
   dlgRoot.Children.Add(new TextBlock{Text="Потерянные пути иконок",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
   DockPanel.SetDock(dlgRoot.Children[0],Dock.Top);
   var foot=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
   DockPanel.SetDock(foot,Dock.Bottom);dlgRoot.Children.Add(foot);
   Command(foot,"Восстановить из папки…",()=>{StudioModalHost.Close(dlg,true);RecoverMissingIconsFromFolder();}).SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   Command(foot,"Закрыть",()=>StudioModalHost.Close(dlg,false)).IsCancel=true;
   var body=new StackPanel();dlgRoot.Children.Add(InspectorScroll(body));
   if(missing.Count==0) {
    body.Children.Add(new TextBlock{Text="✓ Все назначенные иконки найдены на диске."});
   } else {
    foreach(var group in missing.GroupBy(u=>u.MissingPath,StringComparer.OrdinalIgnoreCase)) {
     var itemBox=new StackPanel();
     var pText=new TextBlock{Text="⚠ "+group.Key,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
     pText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
     itemBox.Children.Add(pText);
     foreach(var u in group) {
      var jump=Command(itemBox,$"{u.ProfileName} / {u.MenuName} / {u.SectorLabel}",()=>{
       StudioModalHost.Close(dlg,true);
       if(embedded)ReleaseWorkspace(true);else StudioModalHost.Close(dialog,false);
       var profs=SettingsDocument.Array(document.Settings,"appProfiles");
       var keyObj=SettingsDocument.Array(profs[u.ProfileIndex],"pieKeys")[u.KeyIndex].AsObject();
       Navigate(StudioPage.Menus);menus.Open(keyObj,u.MenuIndex);sectors.SelectedIndex=u.SectorIndex;
      });
      jump.SetResourceReference(StyleProperty,"OrbitGhostButton");
      jump.Margin=new Thickness(0,3,0,0);
     }
     var card=Card(itemBox,"OrbitSurface");card.Padding=new Thickness(12);card.Margin=new Thickness(0,0,0,8);
     body.Children.Add(card);
    }
   }
   StudioModalHost.Show(this,dlg,closeOnBackdropClick:true);
  }
  void RecoverMissingIconsFromFolder() {
   var missing=IconRecovery.FindMissing(document.Settings,projectDirectory,MenuVisuals.AssetsRoot);
   if(missing.Count==0){message.Text="Потерянных иконок не найдено.";return;}
   var folderPicker=new OpenFolderDialog{Title="Выберите папку для поиска потерянных иконок"};
   if(StudioPathPicker.Pick(folderPicker,this)!=true)return;
   var candidates=IconRecovery.MatchInFolder(missing,folderPicker.FolderName);
   var dlg=CatalogWindow("Восстановление иконок из папки",700,560);
   StudioTheme.Apply(dlg);
   var dlgRoot=new DockPanel{Margin=new Thickness(18)};dlg.Content=dlgRoot;
   var head=new StackPanel{Margin=new Thickness(0,0,0,10)};
   head.Children.Add(new TextBlock{Text="Предпросмотр восстановления иконок",FontSize=20,FontWeight=FontWeights.SemiBold});
   var foundCount=candidates.Count(c=>c.MatchingFiles.Count>0);
   var sub=new TextBlock{Text=$"Папка: {folderPicker.FolderName} · найдено совпадений: {foundCount} из {candidates.Count}",FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
   sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   head.Children.Add(sub);
   DockPanel.SetDock(head,Dock.Top);dlgRoot.Children.Add(head);

   var foot=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
   DockPanel.SetDock(foot,Dock.Bottom);dlgRoot.Children.Add(foot);
   var body=new StackPanel();dlgRoot.Children.Add(InspectorScroll(body));
   var pickers=new List<(string MissingPath,CheckBox Enable,ComboBox SourceBox)>();
   foreach(var cand in candidates) {
    var row=new StackPanel();
    var top=new DockPanel();
    var enableCb=new CheckBox{Content=$"{cand.MissingPath}  ({cand.Usages.Count} сект.)",IsChecked=cand.SelectedFile!=null,IsEnabled=cand.MatchingFiles.Count>0,FontWeight=FontWeights.SemiBold};
    top.Children.Add(enableCb);row.Children.Add(top);
    var usagesText=new TextBlock{Text="Используется: "+string.Join(", ",cand.Usages.Take(4).Select(u=>$"{u.MenuName}/{u.SectorLabel}"))+(cand.Usages.Count>4?"…":""),FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(20,3,0,6)};
    usagesText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    row.Children.Add(usagesText);
    if(cand.MatchingFiles.Count==0) {
     var noneText=new TextBlock{Text="Совпадений по имени файла в папке не найдено.",FontSize=12,Margin=new Thickness(20,0,0,0)};
     noneText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
     row.Children.Add(noneText);
    } else {
     var matchRow=new DockPanel{Margin=new Thickness(20,0,0,0)};
     var thumb=new ContentControl{Width=26,Height=26,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
     DockPanel.SetDock(thumb,Dock.Left);matchRow.Children.Add(thumb);
     var combo=new ComboBox{ItemsSource=cand.MatchingFiles,SelectedItem=cand.SelectedFile,ToolTip="Выберите файл для восстановления"};
     void UpdateThumb() {
      if(combo.SelectedItem is string f&&File.Exists(f)) {
       try {
        var bmp=new System.Windows.Media.Imaging.BitmapImage();
        bmp.BeginInit();bmp.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;bmp.UriSource=new Uri(f);bmp.EndInit();bmp.Freeze();
        thumb.Content=new System.Windows.Controls.Image{Source=bmp,Width=24,Height=24};
       } catch {thumb.Content=null;}
      }
     }
     combo.SelectionChanged+=(_,_)=>UpdateThumb();
     UpdateThumb();
     matchRow.Children.Add(combo);
     row.Children.Add(matchRow);
     pickers.Add((cand.MissingPath,enableCb,combo));
    }
    var card=Card(row,"OrbitSurface");card.Padding=new Thickness(12);card.Margin=new Thickness(0,0,0,8);
    body.Children.Add(card);
   }
   Command(foot,"Отмена",()=>StudioModalHost.Close(dlg,false)).IsCancel=true;
   var apply=Command(foot,"Применить восстановление",()=>{
    var chosen=pickers.Where(p=>p.Enable.IsChecked==true&&p.SourceBox.SelectedItem is string s&&File.Exists(s))
     .Select(p=>(p.MissingPath,(string)p.SourceBox.SelectedItem)).ToList();
    if(chosen.Count==0){StudioModalHost.Close(dlg,false);return;}
    int fixedCount=0;
    Edit(_=>fixedCount=IconRecovery.ApplyMatches(document.Settings,projectIcons,chosen));
    Scan();Refresh();
    message.Text=$"Восстановлено иконок в {fixedCount} секторах.";
    StudioModalHost.Close(dlg,true);
   });
   apply.IsEnabled=foundCount>0;
   apply.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   StudioModalHost.Show(this,dlg);
  }
  var showMissingBtn=Command(missingBannerTools,"Показать потерянные",ShowMissingIconsDialog);
  showMissingBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  var recoverMissingBtn=Command(missingBannerTools,"Восстановить из папки…",RecoverMissingIconsFromFolder);
  recoverMissingBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  void RememberTags() {
   if(string.IsNullOrEmpty(tagsFor))return;
   string previous=metadata[tagsFor]?["tags"]?.ToString()??"";
   string updated=tags.Text.Trim();
   if(tags.Text==previous||updated==previous)return;
   metadata[tagsFor]??=new JsonObject();
   metadata[tagsFor]["tags"]=updated;
  }
  void Pick() {
   RememberTags();
   var paths=list.SelectedItem as string[];
   selected=paths?.Contains(selected)==true?selected:paths?.FirstOrDefault();
   tagsFor=selected;
   tags.Text=selected==null?"":metadata[selected]?["tags"]?.ToString()??"";
   usesHost.Children.Clear();
   if(assignBtn!=null)assignBtn.IsEnabled=selected!=null;
   if(favoriteBtn!=null){
    favoriteBtn.IsEnabled=selected!=null;
    favoriteBtn.Content=selected!=null&&metadata[selected]?["favorite"]?.ToString()=="true"?"Убрать из избранного":"В избранное";
   }
   if(selected==null){description.Text="";after.Content=null;sample.Content=null;iconHeaderTitle.Text="Выберите иконку";usesHeading.Text="Где используется";return;}
   iconHeaderTitle.Text=labelConverter.Convert(selected,typeof(string),null,System.Globalization.CultureInfo.CurrentCulture)?.ToString()??"Иконка";
   int usesCount=0;
   foreach(var menu in ProjectMenus()) {
    int menuIndex=SettingsDocument.Array(menu.Key,"pieMenus").IndexOf(menu.Menu);
    var arr=SettingsDocument.Array(menu.Menu,"functions");
    for(int si=0;si<arr.Count;si++) {
     var sec=arr[si];
     if(string.Equals(sec["icon"]?["filePath"]?.ToString(),selected,StringComparison.OrdinalIgnoreCase)) {
      usesCount++;
      int sectorIndex=si;var targetKey=menu.Key;
      var jumpBtn=Command(usesHost,$"{menu.Name} / {sec["label"]}",()=>{
       if(embedded)ReleaseWorkspace(true);else StudioModalHost.Close(dialog,false);
       Navigate(StudioPage.Menus);menus.Open(targetKey,menuIndex);sectors.SelectedIndex=sectorIndex;
      });
      var useRow=new DockPanel();
      var useIcon=MenuVisuals.Image(sec.AsObject(),StudioTheme.Palette.Accent,projectDirectory);useIcon.Margin=new Thickness(0,0,10,0);useRow.Children.Add(useIcon);
      var useLabels=new StackPanel();useLabels.Children.Add(new TextBlock{Text=sec["label"]?.ToString(),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
      var pathLabel=new TextBlock{Text=menu.ProfileName+" / "+menu.Name,FontSize=11,TextWrapping=TextWrapping.Wrap};pathLabel.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");useLabels.Children.Add(pathLabel);useRow.Children.Add(useLabels);
      jumpBtn.Content=useRow;jumpBtn.HorizontalContentAlignment=HorizontalAlignment.Stretch;jumpBtn.SetResourceReference(Control.BackgroundProperty,"OrbitCanvas");
     }
    }
   }
   usesHeading.Text=usesCount==0?"Где используется · не назначена":$"Где используется · {usesCount}";
   if(usesCount==0) {
    var emptyUse=new TextBlock{Text="Иконка не связана ни с одним сектором.",FontSize=12.5,TextWrapping=TextWrapping.Wrap};
    emptyUse.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    usesHost.Children.Add(emptyUse);
   }
   var previewSector=new JsonObject{["icon"]=new JsonObject{["filePath"]=selected,["WBOnly"]=monochrome.IsChecked==true}};
   if(MenuAppearance.Color(color.Text.Trim()))previewSector["icon"]["tintColor"]=color.Text.Trim();
   var image=MenuVisuals.Image(previewSector,MenuAppearance.DefaultAccent,projectDirectory);
   image.Width=image.Height=29;sample.Content=image;sample.Width=sample.Height=30;
   before.Content=EditorIcon(sector,26);after.Content=MenuVisuals.Image(previewSector,MenuAppearance.DefaultAccent,projectDirectory);
   pickerTarget.ToolTip=pickerTarget.SelectedItem;
   var source=IconFiles.Resolve(projectDirectory,MenuVisuals.AssetsRoot,selected);
   description.Text=Category(selected)+(source==null?"":" · "+File.GetLastWriteTime(source).ToString("dd.MM.yyyy"));
   iconHeaderTitle.ToolTip=selected;
  }
  void Refresh(string keep=null) {
   RememberTags();
   var group=category.SelectedItem as string??All;var query=filter.Text.Trim();
   bool havePack=files.Any(Pack);var matches=files.Where(file=>(group==All?(Pack(file)||query.Length>0||favorites.IsChecked==true||!havePack):group==Legacy?!Pack(file):Category(file)==group)&&(favorites.IsChecked!=true||metadata[file]?["favorite"]?.ToString()=="true")&&
     (file+" "+metadata[file]?["tags"]).Contains(query,StringComparison.CurrentCultureIgnoreCase))
    .OrderByDescending(file=>sort.SelectedIndex==3?metadata[file]?["used"]?.ToString()??"":"")
    .ThenByDescending(file=>sort.SelectedIndex==2?File.GetLastWriteTimeUtc(IconFiles.Resolve(projectDirectory,MenuVisuals.AssetsRoot,file)??"missing"):DateTime.MinValue)
    .ThenBy(file=>sort.SelectedIndex==0?Category(file):"",StringComparer.CurrentCultureIgnoreCase).ThenBy(file=>Path.GetFileName(file),StringComparer.CurrentCultureIgnoreCase).ToList();
   selected=matches.FirstOrDefault(file=>StringComparer.OrdinalIgnoreCase.Equals(file,keep??selected))??matches.FirstOrDefault();
   refreshing=true;
   selectedTile=null;
   groupStarts.Clear();var rows=new List<string[]>();
   foreach(var folder in matches.GroupBy(f=>sort.SelectedIndex==0?Category(f):"")){
    if(folder.Key!="")groupStarts[folder.First()]=folder.Key;
    rows.AddRange(folder.Chunk(tileColumns));
   }
   list.ItemsSource=rows;
   list.SelectedItem=list.Items.Cast<string[]>().FirstOrDefault(row=>row.Contains(selected));
   if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=0;
   refreshing=false;
   resultsLabel.Text=matches.Count==0?"Иконки не найдены. Проверьте поиск и фильтры.":$"Найдено · {matches.Count}";
   Pick();
  }
  sort.SelectionChanged+=(_,_)=>Refresh();category.SelectionChanged+=(_,_)=>Refresh();
  list.SelectionChanged+=(_,_)=>{if(!refreshing)Pick();};filter.TextChanged+=(_,_)=>{filterPlaceholder.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Refresh();};
  favorites.Checked+=(_,_)=>Refresh();favorites.Unchecked+=(_,_)=>Refresh();
  monochrome.Checked+=(_,_)=>Pick();monochrome.Unchecked+=(_,_)=>Pick();color.TextChanged+=(_,_)=>Pick();
  void Attempt(Action operation){try{operation();message.Text="";}catch(Exception error){message.Text=error.Message;}}
  Command(commands,"Импортировать…",()=>Attempt(()=>{
   var picker=new OpenFileDialog{Filter="Иконки и приложения|*.png;*.ico;*.svg;*.exe;*.dll"};
   if(StudioPathPicker.Pick(picker,embedded?this:dialog)!=true)return;
   string imported=IconImport.Copy(picker.FileName,projectIcons);
   Scan();filter.Text="";favorites.IsChecked=false;category.SelectedItem=Legacy;Refresh(imported);
   tags.Text=Path.GetFileNameWithoutExtension(picker.FileName);
  }));
  var extractButton=Command(commands,"Из приложения сектора",()=>Attempt(()=>{
   string path=sector.Node["params"]?["filePath"]?.ToString();
   if(string.IsNullOrEmpty(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Сектор не содержит путь к EXE.");
   string imported=IconImport.Copy(path,projectIcons);
   Scan();filter.Text="";favorites.IsChecked=false;category.SelectedItem=Legacy;Refresh(imported);
   tags.Text=Path.GetFileNameWithoutExtension(path);
  }));
  extractButton.IsEnabled=sector.Node["params"]?["filePath"]?.ToString().EndsWith(".exe",StringComparison.OrdinalIgnoreCase)==true;
  favoriteBtn=Command(commands,"В избранное",()=>{if(string.IsNullOrEmpty(selected))return;RememberTags();metadata[selected]??=new JsonObject();metadata[selected]["favorite"]=metadata[selected]["favorite"]?.ToString()!="true";Refresh();});
  if(!embedded)Command(commands,"Отмена",()=>dialog.Finish(false));
  assignBtn=Command(commands,"Назначить",()=>Attempt(()=>{
   if(string.IsNullOrEmpty(selected)||pickerTarget.SelectedIndex<0)return;
   if(!int.TryParse(size.Text,out int pixels)||pixels is <12 or >32)throw new InvalidOperationException("Размер иконки от 12 до 32 пикселей.");
   string tint=color.Text.Trim();
   if(tint.Length>0&&!MenuAppearance.Color(tint))throw new InvalidOperationException("Цвет задаётся как #RRGGBB.");
   RememberTags();metadata[selected]??=new JsonObject();metadata[selected]["used"]=DateTime.UtcNow.ToString("O");
   var icon=new JsonObject{["filePath"]=selected,["WBOnly"]=monochrome.IsChecked==true,["size"]=pixels};
   if(tint.Length>0)icon["tintColor"]=tint;
   Edit(_=>{global["studioLibrary"]??=new JsonObject();global["studioLibrary"]["icons"]=metadata.DeepClone();sector.Node["icon"]=icon;});
   var assigned=targetList[pickerTarget.SelectedIndex];
   dialog.Finish(true);
   menus.Open(assigned.Menu.Key,SettingsDocument.Array(assigned.Menu.Key,"pieMenus").IndexOf(assigned.Menu.Menu));sectors.SelectedIndex=assigned.Index;
  }));
  assignBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  commands.Children.Remove(assignBtn);assignBtn.HorizontalAlignment=HorizontalAlignment.Stretch;assignBtn.HorizontalContentAlignment=HorizontalAlignment.Center;assignBtn.Margin=new Thickness(0,12,0,10);form.Children.Insert(1,assignBtn);
  form.Children.Insert(1,new TextBlock{Text="Назначить сектору",FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,16,0,12)});
  form.Children.Insert(2,new TextBlock{Text="Меню и сектор",Margin=new Thickness(0,4,0,6)});
  form.Children.Insert(3,pickerTarget);form.Children.Insert(4,compareBox);
  var openButton=Command(form,"Открыть сектор",OpenTarget);form.Children.Remove(openButton);form.Children.Insert(6,openButton);
  openButton.HorizontalAlignment=HorizontalAlignment.Stretch;openButton.HorizontalContentAlignment=HorizontalAlignment.Center;
  pickerTarget.SelectionChanged+=(_,_)=>{
   if(pickerTarget.SelectedIndex<0)return;
   var t=targetList[pickerTarget.SelectedIndex];sector=new Sector(t.Node,t.Index);
   extractButton.IsEnabled=sector.Node["params"]?["filePath"]?.ToString().EndsWith(".exe",StringComparison.OrdinalIgnoreCase)==true;
   size.Text=sector.Node["icon"]?["size"]?.ToString()??"24";color.Text=sector.Node["icon"]?["tintColor"]?.ToString()??"";
   monochrome.IsChecked=false;Pick();
  };
   var rowPresenter=new FrameworkElementFactory(typeof(ContentPresenter));
   var rowStyle=new Style(typeof(ListBoxItem));rowStyle.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ListBoxItem)){VisualTree=rowPresenter}));
   rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));list.ItemContainerStyle=rowStyle;
   BuildTileTemplate();
   list.SizeChanged+=(_,_)=>{
    int count=Math.Max(1,(int)((list.ActualWidth-14)/102));
    if(count==tileColumns)return;
    tileColumns=count;BuildTileTemplate();Refresh();
   };
  if(embedded) {
   dialog.ApplyPending=()=>{
    RememberTags();
    if(JsonNode.DeepEquals(global["studioLibrary"]?["icons"]??new JsonObject(),metadata))return;
    EndTextEdit();global["studioLibrary"]??=new JsonObject();global["studioLibrary"]["icons"]=metadata.DeepClone();MarkDirty();
   };
  }
  Scan();var initial=sector.Node["icon"]?["filePath"]?.ToString();Refresh(initial!=null&&Pack(initial)?initial:"Orbinexis/Файлы и текст/Папка.png");
  if(embedded)PresentWorkspace(dialog);else StudioModalHost.Show(this,dialog);
 }
}

sealed class LibraryIconConverter(string directory):System.Windows.Data.IValueConverter {
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture) {
  try{return MenuVisuals.Image(new JsonObject{["icon"]=new JsonObject{["filePath"]=value?.ToString(),["WBOnly"]=value is string file&&!file.StartsWith("Orbinexis/",StringComparison.OrdinalIgnoreCase)&&!file.StartsWith("apps/",StringComparison.OrdinalIgnoreCase)}},MenuAppearance.DefaultAccent,directory);}catch{return null;}
 }
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
}
sealed class IconUsageCountConverter(JsonObject settings):System.Windows.Data.IValueConverter {
 readonly Dictionary<string,int> counts=BuildCounts(settings);
 static Dictionary<string,int> BuildCounts(JsonObject root) {
  var map=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  if(root==null)return map;
  foreach(var p in SettingsDocument.Array(root,"appProfiles"))
   foreach(var k in SettingsDocument.Array(p,"pieKeys"))
    foreach(var m in SettingsDocument.Array(k,"pieMenus"))
     foreach(var s in SettingsDocument.Array(m,"functions")) {
      string path=s["icon"]?["filePath"]?.ToString();
      if(!string.IsNullOrWhiteSpace(path))map[path]=map.GetValueOrDefault(path)+1;
     }
  return map;
 }
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)
  =>value is string path&&counts.TryGetValue(path,out int count)&&count>0?count.ToString():"";
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
}
sealed class IconDisplayNameConverter:System.Windows.Data.IValueConverter {
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture) {
  string name=Path.GetFileNameWithoutExtension(value?.ToString())??"";
  if(name.EndsWith("_black_24dp",StringComparison.OrdinalIgnoreCase))name=name[..^11];
  return System.Text.RegularExpressions.Regex.Replace(name,"(?<=[a-z])(?=[A-Z])|[_-]+"," ");
 }
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
}

sealed class FolderHeading(Dictionary<string,string> headings):System.Windows.Data.IValueConverter {
 public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>value is string[] row&&row.Length>0?headings.GetValueOrDefault(row[0],""):"";
 public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
}
