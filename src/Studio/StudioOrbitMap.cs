using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Studio;

public sealed record OrbitMapIssue(string Kind,string Source,string Detail,Action Navigate);
public sealed record OrbitMapNode(string Id,string Kind,string Title,string Summary,IReadOnlyList<string> Links,IReadOnlyList<string> Issues,Action Navigate);
public sealed record OrbitMapReport(
 int ProfileCount,
 int MenuCount,
 int ChainCount,
 int TemplateCount,
 IReadOnlyList<OrbitMapNode> Nodes,
 IReadOnlyList<OrbitMapIssue> Issues);

public sealed partial class StudioWindow {
 public OrbitMapReport BuildOrbitMapReport(JsonObject settings,string projectDirectory) {
  var nodes=new List<OrbitMapNode>();
  var issues=new List<OrbitMapIssue>();
  var profiles=SettingsDocument.Array(settings,"appProfiles");
  var chains=AutomationModel.Chains(settings);
  var templates=Templates(settings);
  var chainById=chains.Where(c=>!string.IsNullOrWhiteSpace(c?["id"]?.ToString()))
   .GroupBy(c=>c["id"].ToString(),StringComparer.Ordinal)
   .ToDictionary(g=>g.Key,g=>g.First().AsObject(),StringComparer.Ordinal);
  var profileById=profiles.Select((p,i)=>(Profile:p.AsObject(),Index:i,Id:p["studioProfile"]?["id"]?.ToString()??""))
   .Where(x=>!string.IsNullOrWhiteSpace(x.Id))
   .GroupBy(x=>x.Id,StringComparer.Ordinal)
   .ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);

  int menuCount=0;
  for(int pIndex=0;pIndex<profiles.Count;pIndex++) {
   var profile=profiles[pIndex].AsObject();
   int capturedProfile=pIndex;
   string pName=profile["name"]?.ToString()??$"Профиль {pIndex+1}";
   string pId=profile["studioProfile"]?["id"]?.ToString()??$"profile-{pIndex}";
   string parentId=profile["studioProfile"]?["parentId"]?.ToString()??"";
   var pLinks=new List<string>();
   var pIssues=new List<string>();

   if(!string.IsNullOrWhiteSpace(parentId)) {
    if(!profileById.TryGetValue(parentId,out var parent)) {
     string msg=$"Наследование: родительский профиль ({parentId}) не найден.";
     pIssues.Add(msg);
     issues.Add(new("Битая ссылка",pName,msg,()=>ShowPage(StudioPage.Profiles,index:capturedProfile)));
    } else {
     pLinks.Add("Наследует от: "+(parent.Profile["name"]?.ToString()??parentId));
     var seen=new HashSet<string>(StringComparer.Ordinal){pId};
     string cur=parentId;
     while(!string.IsNullOrWhiteSpace(cur)&&profileById.TryGetValue(cur,out var next)) {
      if(!seen.Add(cur)) {
       string msg="Обнаружен цикл наследования профилей.";
       pIssues.Add(msg);
       issues.Add(new("Цикл",pName,msg,()=>ShowPage(StudioPage.Profiles,index:capturedProfile)));
       break;
      }
      cur=next.Profile["studioProfile"]?["parentId"]?.ToString()??"";
     }
    }
   }

   var keys=SettingsDocument.Array(profile,"pieKeys");
   foreach(var keyNode in keys) {
    var key=keyNode.AsObject();
    string kName=key["name"]?.ToString()??"Меню";
    string hotkey=key["hotkey"]?.ToString()??"";
    pLinks.Add($"Меню: {kName} ({(string.IsNullOrWhiteSpace(hotkey)?"без клавиши":hotkey)})");
    var pieMenus=SettingsDocument.Array(key,"pieMenus");
    for(int mIndex=0;mIndex<pieMenus.Count;mIndex++) {
     menuCount++;
     var menu=pieMenus[mIndex].AsObject();
     int capturedMenu=mIndex;
     string mTitle=mIndex==0?$"{pName} / {kName}":$"{pName} / {kName} · Подменю {mIndex}";
     var mLinks=new List<string>();
     var mIssues=new List<string>();
     var sectorsList=SettingsDocument.Array(menu,"functions");
     for(int sIndex=0;sIndex<sectorsList.Count;sIndex++) {
      var sector=sectorsList[sIndex].AsObject();
      int capturedSector=sIndex;
      string sLabel=sector["label"]?.ToString();
      if(string.IsNullOrWhiteSpace(sLabel))sLabel=sIndex==0?"Центр":$"Сектор {sIndex}";
      string fn=sector["function"]?.ToString()??"none";
      Action navSector=()=>{Navigate(StudioPage.Menus);menus.Open(key,capturedMenu);sectors.SelectedIndex=capturedSector;};

      if(fn=="submenu") {
       bool isBack=sector["params"]?["isBack"]?.GetValue<bool>()==true;
       int target=sector["params"]?["pieMenuNumber"]?.GetValue<int>()??-1;
       if(target<0||target>=pieMenus.Count) {
        string msg=$"Сектор «{sLabel}»: битая ссылка на подменю #{target}.";
        mIssues.Add(msg);
        issues.Add(new("Битая ссылка",mTitle,msg,navSector));
       } else {
        mLinks.Add($"Сектор «{sLabel}» → {(isBack?"Возврат":"Подменю")} #{target}");
        if(!isBack&&target==mIndex) {
         string msg=$"Сектор «{sLabel}»: подменю ссылается само на себя (#{target}).";
         mIssues.Add(msg);
         issues.Add(new("Цикл",mTitle,msg,navSector));
        }
       }
      } else if(fn=="chain") {
       string chainId=sector["params"]?["chainId"]?.ToString()??"";
       if(string.IsNullOrWhiteSpace(chainId)||!chainById.TryGetValue(chainId,out var chainObj)) {
        string msg=$"Сектор «{sLabel}»: цепочка ({chainId}) не найдена.";
        mIssues.Add(msg);
        issues.Add(new("Битая ссылка",mTitle,msg,navSector));
       } else {
        mLinks.Add($"Сектор «{sLabel}» → Цепочка «{chainObj["name"]?.ToString()??chainId}»");
       }
      }

      string iconPath=sector["icon"]?["filePath"]?.ToString()??"";
      if(!string.IsNullOrWhiteSpace(iconPath)&&!string.IsNullOrWhiteSpace(projectDirectory)) {
       string resolved=IconFiles.Resolve(projectDirectory,MenuVisuals.AssetsRoot,iconPath);
       if(string.IsNullOrWhiteSpace(resolved)||!File.Exists(resolved)) {
        string msg=$"Сектор «{sLabel}»: не найден файл иконки «{iconPath}».";
        mIssues.Add(msg);
        issues.Add(new("Отсутствует ресурс",mTitle,msg,navSector));
       }
      }
     }
     nodes.Add(new(
      $"menu:{pIndex}:{kName}:{mIndex}",
      mIndex==0?"Меню":"Подменю",
      mTitle,
      $"Секторов: {sectorsList.Count} · Связей: {mLinks.Count}",
      mLinks,
      mIssues,
      ()=>{Navigate(StudioPage.Menus);menus.Open(key,capturedMenu);}));
    }
   }

   nodes.Add(new(
    $"profile:{pIndex}",
    "Профиль",
    pName,
    $"Меню: {keys.Count}"+(pIssues.Count>0?$" · Проблем: {pIssues.Count}":""),
    pLinks,
    pIssues,
    ()=>ShowPage(StudioPage.Profiles,index:capturedProfile)));
  }

  foreach(var chainNode in chains) {
   var chain=chainNode.AsObject();
   string id=chain["id"]?.ToString()??"";
   string name=chain["name"]?.ToString()??"Цепочка";
   bool isMacro=chain["studioMacro"]?.ToString()=="true";
   var cLinks=new List<string>();
   var cIssues=new List<string>();
   var cNodes=SettingsDocument.Array(chain,"nodes");
   foreach(var node in cNodes) {
    if(node["type"]?.ToString()!="Action"||node["action"]?.ToString()!="chain")continue;
    string targetId=node["params"]?["chainId"]?.ToString()??"";
    if(string.IsNullOrWhiteSpace(targetId)||!chainById.TryGetValue(targetId,out var targetChain)) {
     string msg=$"Узел ссылается на отсутствующую цепочку ({targetId}).";
     cIssues.Add(msg);
     issues.Add(new("Битая ссылка",name,msg,()=>ShowPage(StudioPage.Chains,chainId:id)));
    } else {
     cLinks.Add($"Вызывает цепочку «{targetChain["name"]?.ToString()??targetId}»");
     if(HasChainCycle(id,targetId,chainById)) {
      string msg=$"Цикл вызова цепочек с «{targetChain["name"]?.ToString()??targetId}».";
      cIssues.Add(msg);
      issues.Add(new("Цикл",name,msg,()=>ShowPage(StudioPage.Chains,chainId:id)));
     }
    }
   }
   nodes.Add(new(
    $"chain:{id}",
    isMacro?"Макрос":"Цепочка",
    name,
    $"Узлов: {cNodes.Count} · Связей: {cLinks.Count}",
    cLinks,
    cIssues,
    ()=>ShowPage(StudioPage.Chains,chainId:id)));
  }

  return new OrbitMapReport(profiles.Count,menuCount,chains.Count,templates.Count,nodes,issues);
 }

 static bool HasChainCycle(string startId,string firstTarget,Dictionary<string,JsonObject> chainById) {
  var visited=new HashSet<string>(StringComparer.Ordinal);
  var stack=new Stack<string>();
  stack.Push(firstTarget);
  while(stack.Count>0) {
   string current=stack.Pop();
   if(string.Equals(current,startId,StringComparison.Ordinal))return true;
   if(!visited.Add(current)||!chainById.TryGetValue(current,out var obj))continue;
   foreach(var node in SettingsDocument.Array(obj,"nodes")) {
    if(node["type"]?.ToString()=="Action"&&node["action"]?.ToString()=="chain") {
     string next=node["params"]?["chainId"]?.ToString()??"";
     if(!string.IsNullOrWhiteSpace(next))stack.Push(next);
    }
   }
  }
  return false;
 }

 internal Window CreateOrbitMapDialog() {
  if(document==null)throw new InvalidOperationException("Откройте проект для просмотра карты связей.");
  string projectDir=string.IsNullOrWhiteSpace(document.FilePath)?"":Path.GetDirectoryName(document.FilePath);
  var report=BuildOrbitMapReport(document.Settings,projectDir);

  var workArea=SystemParameters.WorkArea;
  var dialog=new Window {
   Title="Карта проекта · Orbinexis Studio",
   Owner=this,
   Width=Math.Min(920,Math.Max(680,workArea.Width-80)),
   Height=Math.Min(640,Math.Max(460,workArea.Height-80)),
   MinWidth=640,
   MinHeight=420,
   MaxWidth=workArea.Width,
   MaxHeight=workArea.Height,
   ResizeMode=ResizeMode.CanResize,
   WindowStartupLocation=WindowStartupLocation.CenterOwner
  };
  StudioTheme.Apply(dialog);

  var root=new DockPanel{Margin=new Thickness(16)};
  dialog.Content=root;

  var header=new StackPanel{Margin=new Thickness(0,0,0,12)};
  header.Children.Add(new TextBlock{Text="Карта зависимостей проекта (Orbit Map)",FontSize=17,FontWeight=FontWeights.SemiBold});
  string issueSummary=report.Issues.Count==0?"✓ Битых ссылок и циклов не найдено":$"⚠ Найдено проблем: {report.Issues.Count}";
  var subtitle=new TextBlock {
   Text=$"Профили: {report.ProfileCount} · Меню: {report.MenuCount} · Цепочки: {report.ChainCount} · Шаблоны: {report.TemplateCount} · {issueSummary}",
   Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap
  };
  subtitle.SetResourceReference(TextBlock.ForegroundProperty,report.Issues.Count==0?"OrbitHomeStatusOk":"OrbitHomeStatusWarning");
  header.Children.Add(subtitle);
  DockPanel.SetDock(header,Dock.Top);
  root.Children.Add(header);

  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var closeBtn=new Button{Content="Закрыть",IsCancel=true,Padding=new Thickness(16,6,16,6),HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(closeBtn,Dock.Right);
  footer.Children.Add(closeBtn);
  var note=new TextBlock{Text="Режим чтения: проверка связей и циклов не изменяет проект.",VerticalAlignment=VerticalAlignment.Center};
  note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  footer.Children.Add(note);
  DockPanel.SetDock(footer,Dock.Bottom);
  root.Children.Add(footer);

  var body=new Grid();
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.05,GridUnitType.Star),MinWidth=240});
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.15,GridUnitType.Star),MinWidth=260});
  root.Children.Add(body);

  var left=new DockPanel();
  var filterRow=new DockPanel{Margin=new Thickness(0,0,0,8)};
  var filterBox=new TextBox{Padding=new Thickness(10,6,10,6)};
  AutomationProperties.SetName(filterBox,"Фильтр карты проекта");
  var onlyIssues=new CheckBox{Content="Только проблемы",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
  DockPanel.SetDock(onlyIssues,Dock.Right);
  filterRow.Children.Add(onlyIssues);
  filterRow.Children.Add(filterBox);
  DockPanel.SetDock(filterRow,Dock.Top);
  left.Children.Add(filterRow);

  var list=new ListBox();
  AutomationProperties.SetName(list,"Узлы карты проекта");
  left.Children.Add(list);
  Grid.SetColumn(left,0);
  body.Children.Add(left);

  var rightPanel=new StackPanel{Margin=new Thickness(12)};
  var rightScroll=new ScrollViewer{Content=rightPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var rightCard=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Child=rightScroll};
  rightCard.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  rightCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(rightCard,2);
  body.Children.Add(rightCard);

  List<OrbitMapNode> filtered=report.Nodes.ToList();
  void RefreshList() {
   string q=filterBox.Text.Trim();
   bool issuesOnly=onlyIssues.IsChecked==true;
   filtered=report.Nodes.Where(n=>
    (!issuesOnly||n.Issues.Count>0)&&
    (q.Length==0||n.Title.Contains(q,StringComparison.CurrentCultureIgnoreCase)||n.Kind.Contains(q,StringComparison.CurrentCultureIgnoreCase)))
    .ToList();
   list.ItemsSource=filtered.Select(n=>$"[{(n.Issues.Count>0?"⚠ ":string.Empty)}{n.Kind}] {n.Title}").ToList();
   list.SelectedIndex=filtered.Count>0?0:-1;
  }

  void RenderSelected() {
   rightPanel.Children.Clear();
   int idx=list.SelectedIndex;
   if(idx<0||idx>=filtered.Count) {
    rightPanel.Children.Add(new TextBlock{Text="Выберите объект слева для просмотра связей и переходов.",TextWrapping=TextWrapping.Wrap});
    return;
   }
   var node=filtered[idx];
   rightPanel.Children.Add(new TextBlock{Text=$"{node.Kind} · {node.Title}",FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
   var sum=new TextBlock{Text=node.Summary,Margin=new Thickness(0,4,0,10),TextWrapping=TextWrapping.Wrap};
   sum.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   rightPanel.Children.Add(sum);

   if(node.Navigate!=null) {
    var goBtn=new Button{Content="Перейти к объекту",Style=(Style)FindResource("OrbitPrimaryButton"),Padding=new Thickness(14,6,14,6),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,12)};
    goBtn.Click+=(_,_)=>{StudioModalHost.Close(dialog,true);Guard(node.Navigate);};
    rightPanel.Children.Add(goBtn);
   }

   if(node.Issues.Count>0) {
    var ih=new TextBlock{Text="Проблемы целостности",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,0,6)};
    ih.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
    rightPanel.Children.Add(ih);
    foreach(var issue in node.Issues) {
     var row=new TextBlock{Text="• "+issue,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,0,4)};
     row.SetResourceReference(TextBlock.ForegroundProperty,"OrbitHomeStatusWarning");
     rightPanel.Children.Add(row);
    }
   }

   rightPanel.Children.Add(new TextBlock{Text="Исходящие связи",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,6)});
   if(node.Links.Count==0) {
    var empty=new TextBlock{Text="Связей нет.",Margin=new Thickness(4,0,0,4)};
    empty.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    rightPanel.Children.Add(empty);
   } else {
    foreach(var link in node.Links)
     rightPanel.Children.Add(new TextBlock{Text="→ "+link,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,0,4)});
   }
  }

  filterBox.TextChanged+=(_,_)=>RefreshList();
  onlyIssues.Checked+=(_,_)=>RefreshList();
  onlyIssues.Unchecked+=(_,_)=>RefreshList();
  list.SelectionChanged+=(_,_)=>RenderSelected();
  RefreshList();
  RenderSelected();
  return dialog;
 }

 void OpenOrbitMapDialog()=>StudioModalHost.Show(this,CreateOrbitMapDialog(),closeOnBackdropClick:true);
}
