using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Studio;

public sealed partial class StudioWindow {
 sealed record SavedSnapshot(int Version,string Time,JsonObject Envelope);
 sealed record ChangeDiffRow(string Label,string OldValue,string NewValue,Action Open);

 readonly List<SavedSnapshot> sessionHistory=[];
 int saveVersionCounter=1;

 void RecordSessionSnapshot() {
  if(string.IsNullOrEmpty(savedState))return;
  if(JsonNode.Parse(savedState) is not JsonObject prev)return;
  sessionHistory.Insert(0,new(saveVersionCounter++,DateTime.Now.ToString("HH:mm:ss"),prev));
  if(sessionHistory.Count>10)sessionHistory.RemoveRange(10,sessionHistory.Count-10);
 }

 List<ChangeDiffRow> ComputeDraftDiffs() {
  if(document==null||string.IsNullOrEmpty(savedState))return [];
  return CompareVersions(JsonNode.Parse(savedState).AsObject(),document.Envelope);
 }
 List<ChangeDiffRow> CompareVersions(JsonObject saved,JsonObject draft) {
  var list=new List<ChangeDiffRow>();
  var savedRoot=saved["settings"].AsObject();
  var draftRoot=draft["settings"].AsObject();

  var savedProfiles=SettingsDocument.Array(savedRoot,"appProfiles");
  var draftProfiles=SettingsDocument.Array(draftRoot,"appProfiles");
  if(savedProfiles.Count!=draftProfiles.Count) {
   list.Add(new("Профили · количество",savedProfiles.Count.ToString(),draftProfiles.Count.ToString(),()=>Navigate(StudioPage.Profiles)));
  }
  int pMin=Math.Min(savedProfiles.Count,draftProfiles.Count);
  for(int pi=0;pi<pMin;pi++) {
   int profileIndex=pi;
   Action openProfile=()=>ShowPage(StudioPage.Profiles,index:profileIndex);
   var sp=savedProfiles[pi].AsObject();var dp=draftProfiles[pi].AsObject();
   string pName=dp["name"]?.ToString()??$"Профиль {pi+1}";
   if(sp["name"]?.ToString()!=dp["name"]?.ToString())
    list.Add(new($"Профиль {pi+1} · Название",sp["name"]?.ToString()??"",dp["name"]?.ToString()??"",openProfile));
   if(ProfileRules.Priority(sp)!=ProfileRules.Priority(dp))
    list.Add(new($"{pName} · Приоритет",ProfileRules.Priority(sp).ToString(),ProfileRules.Priority(dp).ToString(),openProfile));
   if(ProfileRules.Enabled(sp)!=ProfileRules.Enabled(dp))
    list.Add(new($"{pName} · Доступность",ProfileRules.Enabled(sp)?"Включён":"Выключен",ProfileRules.Enabled(dp)?"Включён":"Выключен",openProfile));

   var sKeys=SettingsDocument.Array(sp,"pieKeys");
   var dKeys=SettingsDocument.Array(dp,"pieKeys");
   if(sKeys.Count!=dKeys.Count)
    list.Add(new($"{pName} · Число меню",sKeys.Count.ToString(),dKeys.Count.ToString(),()=>Navigate(StudioPage.Menus)));
   int kMin=Math.Min(sKeys.Count,dKeys.Count);
   for(int ki=0;ki<kMin;ki++) {
    var sk=sKeys[ki].AsObject();var dk=dKeys[ki].AsObject();
    var menuChoices=MenuNavigator.ForKey(dk,pName).ToArray();
    string keyPath=FormatMenuBreadcrumb(menuChoices.FirstOrDefault());
    if(sk["name"]?.ToString()!=dk["name"]?.ToString())
     list.Add(new($"{keyPath} · Название",sk["name"]?.ToString()??"",dk["name"]?.ToString()??"",()=>{Navigate(StudioPage.Menus);menus.Open(dk,0);}));
    if(sk["hotkey"]?.ToString()!=dk["hotkey"]?.ToString())
     list.Add(new($"{keyPath} · Сочетание",HotkeyText.Display(sk["hotkey"]?.ToString()),HotkeyText.Display(dk["hotkey"]?.ToString()),()=>{Navigate(StudioPage.Menus);menus.Open(dk,0);}));
    var sMenus=SettingsDocument.Array(sk,"pieMenus");
    var dMenus=SettingsDocument.Array(dk,"pieMenus");
    int mMin=Math.Min(sMenus.Count,dMenus.Count);
    for(int mi=0;mi<mMin;mi++) {
     int menuIndex=mi;
     string menuPath=FormatMenuBreadcrumb(menuChoices[menuIndex]);
     void OpenMenu(){Navigate(StudioPage.Menus);menus.Open(dk,menuIndex);}
     var sFuncs=SettingsDocument.Array(sMenus[mi],"functions");
     var dFuncs=SettingsDocument.Array(dMenus[mi],"functions");
     if(sFuncs.Count!=dFuncs.Count)
      list.Add(new($"{menuPath} · Число секторов",sFuncs.Count.ToString(),dFuncs.Count.ToString(),OpenMenu));
     int fMin=Math.Min(sFuncs.Count,dFuncs.Count);
     for(int fi=0;fi<fMin;fi++) {
      int sectorIndex=fi;
      void OpenSector(){OpenMenu();sectors.SelectedIndex=sectorIndex;}
      var sf=sFuncs[fi];var df=dFuncs[fi];
      string sLbl=sf["label"]?.ToString()??"";string dLbl=df["label"]?.ToString()??"";
      string sectorPath=$"{menuPath}  ›  {(fi==0?"Центр":$"Сектор {fi}")}";
      if(sLbl!=dLbl)list.Add(new($"{sectorPath} · Подпись",sLbl,dLbl,OpenSector));
      string sFn=sf["function"]?.ToString()??"";string dFn=df["function"]?.ToString()??"";
      if(sFn!=dFn)list.Add(new($"{sectorPath} · Действие",sFn,dFn,OpenSector));
      string sEn=sf["enabled"]?.ToString()!="false"?"Вкл":"Выкл";
      string dEn=df["enabled"]?.ToString()!="false"?"Вкл":"Выкл";
      if(sEn!=dEn)list.Add(new($"{sectorPath} · Доступность",sEn,dEn,OpenSector));
     }
    }
   }
  }

  var sChains=AutomationModel.Chains(savedRoot);
  var dChains=AutomationModel.Chains(draftRoot);
  if(sChains.ToJsonString()!=dChains.ToJsonString())
   list.Add(new("Цепочки действий",$"Сохранено: {sChains.Count}",$"В черновике: {dChains.Count}",()=>Navigate(StudioPage.Chains)));

  var sTpl=Templates(savedRoot);
  var dTpl=Templates(draftRoot);
  if(sTpl.ToJsonString()!=dTpl.ToJsonString())
   list.Add(new("Текстовые шаблоны",$"Сохранено: {sTpl.Count}",$"В черновике: {dTpl.Count}",()=>Navigate(StudioPage.Templates)));

  if(list.Count==0&&!JsonNode.DeepEquals(saved,draft))
   list.Add(new("Параметры проекта","Сохранённая версия","Изменения в черновике",null));
  return list;
 }

 void OpenChangesDialog() {
  if(document==null)throw new InvalidOperationException("Откройте проект для просмотра изменений и истории.");
  EndTextEdit();
  var dialog=CatalogWindow("Изменения и история · Orbinexis Studio",860,620);
  dialog.ResizeMode=ResizeMode.CanResize;
  StudioTheme.Apply(dialog);
  var rootPanel=new StackPanel{Margin=new Thickness(18)};
  dialog.Content=new ScrollViewer{Content=rootPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};

  void PopulateChanges() {
   rootPanel.Children.Clear();
   var diffs=ComputeDraftDiffs();
   string runtimeProject=runtime.ProjectPath;
   bool attached=runtime.IsRunning;
   bool running=attached||runtime.TryReadOtherProject(out runtimeProject);
   bool sameProject=running&&string.Equals(runtimeProject,document.FilePath,StringComparison.OrdinalIgnoreCase);
   string diskRev=attached&&sameProject?ReadSavedRuntimeRevision():null;
   bool revisionKnown=!string.IsNullOrEmpty(diskRev)&&!string.IsNullOrEmpty(runtime.LoadedRevision);
   bool runtimeSynced=revisionKnown&&runtime.LoadedRevision==diskRev;
   var (runtimeSummary,runtimeDetail)=(!running,!string.IsNullOrWhiteSpace(runtimeProject)&&!sameProject,
    attached&&sameProject&&runtime.WithoutMenus,revisionKnown,runtimeSynced) switch {
    (true,_,_,_,_) => ("Остановлен","При запуске загрузится сохранённая версия проекта."),
    (_,true,_,_,_) => ("Другой проект","Runtime запущен для другого файла проекта."),
    (_,_,true,_,_) => ("Без радиального меню","Радиальные меню отключены в этой сессии."),
    (_,_,_,false,_) => ("Версия неизвестна","Не удалось сравнить загруженную ревизию с файлом проекта."),
    (_,_,_,_,true) => ("Актуальная версия","Работающий Runtime соответствует сохранённому проекту."),
    _ => ("Есть новая версия","На диске есть новая версия. Перезапустите Runtime, чтобы применить её.")
   };

   rootPanel.Children.Add(new TextBlock{Text="Изменения и история",FontSize=24,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)});

   // Top 3 summary cards
   var trio=new UniformGrid{Columns=3,Margin=new Thickness(0,0,0,14)};
   void SummaryCard(string heading,string detail,int col) {
    var inner=new StackPanel{Margin=new Thickness(12)};
    inner.Children.Add(new TextBlock{Text=heading,FontWeight=FontWeights.SemiBold,FontSize=15});
    var sub=new TextBlock{Text=detail,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0),FontSize=12.5};
    sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    inner.Children.Add(sub);
    var c=Card(inner,"OrbitSurface");
    c.Margin=new Thickness(col==0?0:6,0,col==2?0:6,0);
    trio.Children.Add(c);
   }
   SummaryCard("Черновик",diffs.Count==0?"Совпадает с проектом":$"Несохранённых правок: {diffs.Count}",0);
   SummaryCard("Проект на диске",$"Сохранений в сессии: {sessionHistory.Count}",1);
   SummaryCard("Runtime",runtimeSummary,2);
   rootPanel.Children.Add(trio);

   // Draft diffs section
   var diffBody=new StackPanel{Margin=new Thickness(14)};
   diffBody.Children.Add(new TextBlock{Text="Проект → Черновик",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
   if(diffs.Count==0) {
    var clean=new TextBlock{Text="Несохранённых изменений нет.",TextWrapping=TextWrapping.Wrap};
    clean.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
    diffBody.Children.Add(clean);
   } else {
    foreach(var d in diffs) {
     var row=new DockPanel{Margin=new Thickness(0,0,0,6)};
     if(d.Open!=null) {
      var openBtn=Command(row,"Открыть",()=>{StudioModalHost.Close(dialog,true);d.Open();});
      DockPanel.SetDock(openBtn,Dock.Right);
     }
     var txt=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
     txt.Children.Add(new TextBlock{Text=d.Label,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
     var vals=new TextBlock{Text=$"{d.OldValue}  →  {d.NewValue}",TextWrapping=TextWrapping.Wrap,FontSize=12.5};
     vals.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
     txt.Children.Add(vals);
     row.Children.Add(txt);
     diffBody.Children.Add(row);
    }
    var diffCmds=new WrapPanel{Margin=new Thickness(0,8,0,0)};
    Command(diffCmds,"Отменить последнюю правку",()=>{RestoreHistory(false);PopulateChanges();});
    var saveBtn=Command(diffCmds,"Сохранить проект",()=>{Save();PopulateChanges();});
    saveBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
    diffBody.Children.Add(diffCmds);
   }
   var diffCard=Card(diffBody,"OrbitSurface");diffCard.Margin=new Thickness(0,0,0,12);
   rootPanel.Children.Add(diffCard);

   // Runtime sync section
   var rtBody=new StackPanel{Margin=new Thickness(14)};
   rtBody.Children.Add(new TextBlock{Text="Runtime → Проект",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
   var rtMsg=new TextBlock{
    Text=runtimeDetail,
    TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)
   };
   rtMsg.SetResourceReference(TextBlock.ForegroundProperty,runtimeSynced?"OrbitHomeStatusOk":"OrbitMuted");
   rtBody.Children.Add(rtMsg);
   var rtRow=new WrapPanel();
   Command(rtRow,sameProject?"Перезапустить Runtime":"Запустить этот проект",()=>{StudioModalHost.Close(dialog,true);Run();});
   rtBody.Children.Add(rtRow);
   var rtCard=Card(rtBody,"OrbitSurface");rtCard.Margin=new Thickness(0,0,0,12);
   rootPanel.Children.Add(rtCard);

   // Session save history
   var histBody=new StackPanel{Margin=new Thickness(14)};
   histBody.Children.Add(new TextBlock{Text="История сохранений в сессии",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
   var histNote=new TextBlock{
    Text="Восстановление переносит прошлую сохранённую копию в черновик (можно отменить по Ctrl + Z). Сохранение на диск выполняется отдельно.",
    TextWrapping=TextWrapping.Wrap,FontSize=12.5,Margin=new Thickness(0,0,0,8)
   };
   histNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   histBody.Children.Add(histNote);
   if(sessionHistory.Count==0) {
    histBody.Children.Add(new TextBlock{Text="Здесь появятся последние десять версий, сохранённых в этой сессии.",TextWrapping=TextWrapping.Wrap});
   } else {
    foreach(var snap in sessionHistory) {
     var row=new DockPanel{Margin=new Thickness(0,0,0,6)};
     var snapCopy=snap;
     var restoreBtn=Command(row,"Восстановить в черновик",()=>{
      EndTextEdit();
      history.Record(document.Envelope);
      document.Restore((JsonObject)snapCopy.Envelope.DeepClone());
      int menuIndex=menus.SelectedIndex,sectorIndex=sectors.SelectedIndex;
      Load(document,false);
      menus.SelectedIndex=Math.Clamp(menuIndex,0,Math.Max(0,menus.MenuCount-1));
      sectors.SelectedIndex=Math.Clamp(sectorIndex,0,Math.Max(0,sectors.Items.Count-1));
      MarkDirty();
      status.Text=$"Версия {snapCopy.Version} восстановлена в черновик.";
      PopulateChanges();
     });
     AutomationProperties.SetName(restoreBtn,$"Восстановить версию {snap.Version}");
     DockPanel.SetDock(restoreBtn,Dock.Right);
     row.Children.Add(new TextBlock{Text=$"Версия {snap.Version} · {snap.Time}",VerticalAlignment=VerticalAlignment.Center});
     histBody.Children.Add(row);
    }
   }
   rootPanel.Children.Add(Card(histBody,"OrbitSurface"));
  }

  PopulateChanges();
  StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
}
