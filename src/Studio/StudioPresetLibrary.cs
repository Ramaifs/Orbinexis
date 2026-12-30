using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Studio;

public sealed record PresetSectorDef(string Label,string Function,string Keys);
public sealed record StudioPresetItem(string Id,string Kind,string Title,string Description,IReadOnlyList<PresetSectorDef> Sectors);

public sealed partial class StudioWindow {
 public static IReadOnlyList<StudioPresetItem> BuiltInPresets { get; } = [
  new("menu-nav","Меню","Базовая навигация","Четыре быстрых действия для браузера и проводника: Назад, Вперёд, Поиск и Закрыть вкладку.",[
   new("Назад","sendKey","!{Left}"),
   new("Вперёд","sendKey","!{Right}"),
   new("Поиск","sendKey","^f"),
   new("Закрыть вкладку","sendKey","^w")
  ]),
  new("menu-media","Меню","Медиа и звук","Управление воспроизведением и громкостью без отрыва от текущего окна.",[
   new("Пауза / Старт","sendKey","{Media_Play_Pause}"),
   new("Следующий трек","sendKey","{Media_Next}"),
   new("Громче","sendKey","{Volume_Up}"),
   new("Тише","sendKey","{Volume_Down}")
  ]),
  new("menu-dev","Меню","Разработка и правка","Шесть частых сочетаний для редакторов кода: Копировать, Вставить, Отменить, Повторить, Поиск и Комментарий.",[
   new("Копировать","sendKey","^c"),
   new("Вставить","sendKey","^v"),
   new("Отменить","sendKey","^z"),
   new("Повторить","sendKey","^y"),
   new("Поиск в проекте","sendKey","^+f"),
   new("Комментарий","sendKey","^/")
  ]),
  new("profile-text","Профиль","Текст и буфер","Отдельный профиль с готовым радиальным меню для работы с текстом и буфером обмена.",[
   new("Копировать","sendKey","^c"),
   new("Вырезать","sendKey","^x"),
   new("Вставить","sendKey","^v"),
   new("Выделить всё","sendKey","^a")
  ])
 ];

 internal void InstallBuiltInPreset(StudioPresetItem preset) {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
  if(profiles.Count==0)throw new InvalidOperationException("В проекте нет профилей.");
  JsonObject templateKey=profiles.SelectMany(p=>SettingsDocument.Array(p,"pieKeys")).FirstOrDefault()?.AsObject();
  if(templateKey==null)throw new InvalidOperationException("В проекте нет базового меню для шаблона.");

  EndTextEdit();
  var settings=document.Settings;
  var allProfiles=SettingsDocument.Array(settings,"appProfiles");
  JsonObject targetProfile;
  if(preset.Kind=="Профиль") {
   var existingNames=allProfiles.Select(p=>p["name"]?.ToString()??"").ToHashSet(StringComparer.OrdinalIgnoreCase);
   string name=preset.Title;
   for(int n=2;existingNames.Contains(name);n++)name=$"{preset.Title} {n}";
   targetProfile=new JsonObject {
    ["name"]=name,
    ["enable"]=true,
    ["ahkHandles"]=new JsonArray(),
    ["pieKeys"]=new JsonArray(),
    ["studioProfile"]=new JsonObject{["id"]=Guid.NewGuid().ToString("N"),["priority"]=0}
   };
  } else {
   targetProfile=allProfiles[0].AsObject();
  }

  var installedKey=MenuEditing.CreateRoot(settings,targetProfile,templateKey);
  var keyNames=SettingsDocument.Array(targetProfile,"pieKeys")
   .Where(k=>!ReferenceEquals(k,installedKey))
   .Select(k=>k["name"]?.ToString()??"")
   .ToHashSet(StringComparer.OrdinalIgnoreCase);
  string keyName=preset.Title;
  for(int n=2;keyNames.Contains(keyName);n++)keyName=$"{preset.Title} {n}";
  installedKey["name"]=keyName;

  var menu=SettingsDocument.Array(installedKey,"pieMenus")[0].AsObject();
  var funcs=new JsonArray(MenuEditing.NewSector("Центр"));
  foreach(var s in preset.Sectors) {
   var sec=MenuEditing.NewSector(s.Label);
   sec["function"]=s.Function;
   sec["params"]=new JsonObject {
    ["keys"]=new JsonArray(JsonValue.Create(s.Keys)),
    ["keyDelay"]=20,
    ["delayKeyRelease"]=false
   };
   funcs.Add(sec);
  }
  menu["functions"]=funcs;
  if(preset.Kind=="Профиль")allProfiles.Add(targetProfile);

  Load(document,false);
  Navigate(StudioPage.Menus);
  menus.Open(installedKey,0);
  MarkDirty();
  status.Text=$"Пресет «{preset.Title}» добавлен в черновик (можно отменить через Ctrl + Z).";
 }

 internal Window CreatePresetLibraryDialog() {
  if(document==null)throw new InvalidOperationException("Откройте проект для работы с библиотекой пресетов.");
  var workArea=SystemParameters.WorkArea;
  var dialog=new Window {
   Title="Библиотека пресетов · Orbinexis Studio",
   Owner=this,
   Width=Math.Min(860,Math.Max(640,workArea.Width-80)),
   Height=Math.Min(580,Math.Max(440,workArea.Height-80)),
   MinWidth=600,
   MinHeight=400,
   MaxWidth=workArea.Width,
   MaxHeight=workArea.Height,
   ResizeMode=ResizeMode.CanResize,
   WindowStartupLocation=WindowStartupLocation.CenterOwner
  };
  StudioTheme.Apply(dialog);

  var root=new DockPanel{Margin=new Thickness(16)};
  dialog.Content=root;

  var header=new StackPanel{Margin=new Thickness(0,0,0,12)};
  header.Children.Add(new TextBlock{Text="Библиотека пресетов меню и профилей",FontSize=17,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock {
   Text="Установка добавляет копию в черновик с автоматическим подбором свободной клавиши и полной поддержкой Undo (Ctrl + Z).",
   Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap
  };
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  header.Children.Add(sub);
  DockPanel.SetDock(header,Dock.Top);
  root.Children.Add(header);

  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var closeBtn=new Button{Content="Закрыть",IsCancel=true,Padding=new Thickness(16,6,16,6)};
  DockPanel.SetDock(closeBtn,Dock.Right);
  footer.Children.Add(closeBtn);
  var importFileBtn=new Button{Content="Импортировать пакет (.ahpprofile.json)…",Padding=new Thickness(12,6,12,6)};
  importFileBtn.Click+=(_,_)=>Guard(()=>{
   var picker=new OpenFileDialog{Filter="Пакет профиля AutoHotPie|*.ahpprofile.json"};
   if(StudioPathPicker.Pick(picker,this)!=true)return;
   string dir=Path.GetDirectoryName(document.FilePath);
   EndTextEdit();
   MenuPackage.ImportProfile(document.Settings,picker.FileName,dir);
   Load(document,false);
   MarkDirty();
   status.Text="Пакет профиля импортирован в черновик.";
   StudioModalHost.Close(dialog,true);
  });
  footer.Children.Add(importFileBtn);
  DockPanel.SetDock(footer,Dock.Bottom);
  root.Children.Add(footer);

  var body=new Grid();
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.95,GridUnitType.Star),MinWidth=220});
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.25,GridUnitType.Star),MinWidth=260});
  root.Children.Add(body);

  var left=new DockPanel();
  var kindFilter=new ComboBox{ItemsSource=new[]{"Все","Меню","Профиль"},SelectedIndex=0,Margin=new Thickness(0,0,0,8)};
  AutomationProperties.SetName(kindFilter,"Фильтр пресетов по типу");
  DockPanel.SetDock(kindFilter,Dock.Top);
  left.Children.Add(kindFilter);

  var list=new ListBox();
  AutomationProperties.SetName(list,"Список пресетов");
  left.Children.Add(list);
  Grid.SetColumn(left,0);
  body.Children.Add(left);

  var detailPanel=new StackPanel{Margin=new Thickness(14)};
  var detailScroll=new ScrollViewer{Content=detailPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var detailCard=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Child=detailScroll};
  detailCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  detailCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(detailCard,2);
  body.Children.Add(detailCard);

  List<StudioPresetItem> shown=BuiltInPresets.ToList();
  void RefreshList() {
   string kind=kindFilter.SelectedItem?.ToString()??"Все";
   shown=BuiltInPresets.Where(p=>kind=="Все"||p.Kind==kind).ToList();
   list.ItemsSource=shown.Select(p=>$"[{p.Kind}] {p.Title}").ToList();
   list.SelectedIndex=shown.Count>0?0:-1;
  }

  void RenderDetail() {
   detailPanel.Children.Clear();
   int idx=list.SelectedIndex;
   if(idx<0||idx>=shown.Count)return;
   var preset=shown[idx];
   detailPanel.Children.Add(new TextBlock{Text=$"{preset.Kind} · {preset.Title}",FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
   var desc=new TextBlock{Text=preset.Description,Margin=new Thickness(0,6,0,12),TextWrapping=TextWrapping.Wrap};
   desc.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   detailPanel.Children.Add(desc);

   detailPanel.Children.Add(new TextBlock{Text=$"Состав ({preset.Sectors.Count} секторов)",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
   foreach(var s in preset.Sectors)
    detailPanel.Children.Add(new TextBlock{Text=$"• {s.Label}  ({s.Keys})",Margin=new Thickness(6,0,0,4)});

   var installBtn=new Button {
    Content="Установить в черновик",
    Style=(Style)FindResource("OrbitPrimaryButton"),
    Padding=new Thickness(16,8,16,8),
    HorizontalAlignment=HorizontalAlignment.Left,
    Margin=new Thickness(0,14,0,0)
   };
   installBtn.Click+=(_,_)=>Guard(()=>{InstallBuiltInPreset(preset);StudioModalHost.Close(dialog,true);});
   detailPanel.Children.Add(installBtn);
  }

  kindFilter.SelectionChanged+=(_,_)=>RefreshList();
  list.SelectionChanged+=(_,_)=>RenderDetail();
  RefreshList();
  RenderDetail();
  return dialog;
 }

 void OpenPresetLibraryDialog()=>StudioModalHost.Show(this,CreatePresetLibraryDialog(),closeOnBackdropClick:true);
}
