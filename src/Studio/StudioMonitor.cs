using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Studio;

public sealed partial class StudioWindow {
 void ShowPerformance()=>BuildPerformance(false);
 void BuildPerformance(bool embedded) {
  var dialog=CatalogWindow("Мониторинг и диагностика · Orbinexis Studio",1080,790);StudioTheme.Apply(dialog);dialog.MinWidth=360;
  var root=new DockPanel();dialog.Content=root;
  var heading=new DockPanel{MinHeight=85};DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
  var headingActions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(headingActions,Dock.Right);heading.Children.Add(headingActions);
  bool sampling=true;Button pause=null;Action redraw=null,samplingChanged=null;
  pause=Command(headingActions,"Приостановить",()=>{sampling=!sampling;pause.Content=sampling?"Приостановить":"Продолжить";samplingChanged?.Invoke();});
  AutomationProperties.SetName(pause,"Приостановить или продолжить мониторинг");
  var exportReportBtn=Command(headingActions,"Экспорт отчёта…",null);
  AutomationProperties.SetName(exportReportBtn,"Экспортировать обезличенный отчёт диагностики");
  exportReportBtn.SetResourceReference(StyleProperty,"OrbitGhostButton");
  var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};heading.Children.Add(title);
  title.Children.Add(new TextBlock{Text="Диагностика",FontSize=27,FontWeight=FontWeights.SemiBold});
  var subtitle=new TextBlock{Text="Процессы Orbinexis · последние 60 секунд",FontSize=12,Margin=new Thickness(0,6,0,0),TextTrimming=TextTrimming.CharacterEllipsis};subtitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");title.Children.Add(subtitle);
  heading.SizeChanged+=(_,e)=>{
   bool narrow=e.NewSize.Width>0&&e.NewSize.Width<520;
   DockPanel.SetDock(headingActions,narrow?Dock.Bottom:Dock.Right);
   headingActions.Margin=narrow?new Thickness(0,8,0,8):new Thickness(0);
  };
  var body=new Grid();body.ColumnDefinitions.Add(new(){Width=new GridLength(1.52,GridUnitType.Star)});body.ColumnDefinitions.Add(new(){Width=new GridLength(17)});body.ColumnDefinitions.Add(new());
  for(int i=0;i<5;i++)body.RowDefinitions.Add(new(){Height=i is 1 or 3?new GridLength(17):GridLength.Auto});
  var viewport=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch};root.Children.Add(viewport);
  Border Panel(UIElement content){var card=new Border{Child=content,Padding=new Thickness(20),CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1)};card.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");card.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");return card;}
  TextBlock Text(string value,double size=14,bool strong=false) {var t=new TextBlock{Text=value,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};t.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");return t;}
  string metric="ram",group="all",systemMetric="cpu";
  AppResourceMonitor.Reading latest=null;SystemResourceMonitor.Reading latestSystem=null;
  var systemSampler=new SystemResourceMonitor();
  double peakCpu=0,peakRamMiB=0;
  double? prevModulesMiB=null;

  // Compact single-screen summary strip (current CPU/RAM + session peaks, ideal on narrow windows)
  var compactGrid=new UniformGrid{Columns=4};
  TextBlock MakeCompactCell(string label) {
   var cell=new StackPanel{Margin=new Thickness(4,0,4,0)};
   var cap=Text(label,11);cap.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   var val=Text("—",15,true);val.Margin=new Thickness(0,2,0,0);
   cell.Children.Add(cap);cell.Children.Add(val);
   compactGrid.Children.Add(cell);
   return val;
  }
  var compactCpuNow=MakeCompactCell("CPU сейчас");
  var compactCpuPeak=MakeCompactCell("Пик CPU");
  var compactRamNow=MakeCompactCell("RAM сейчас");
  var compactRamPeak=MakeCompactCell("Пик RAM");
  var compactSummaryCard=Panel(compactGrid);
  compactSummaryCard.Padding=new Thickness(14,10,14,10);
  compactSummaryCard.Margin=new Thickness(0,0,0,14);
  DockPanel.SetDock(compactSummaryCard,Dock.Top);
  root.Children.Insert(1,compactSummaryCard);
  compactSummaryCard.SizeChanged+=(_,e)=>compactGrid.Columns=e.NewSize.Width<460?2:4;

  var appPanel=new Grid();appPanel.ColumnDefinitions.Add(new(){Width=new GridLength(234)});appPanel.ColumnDefinitions.Add(new());
  appPanel.RowDefinitions.Add(new(){Height=GridLength.Auto});appPanel.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var metrics=new StackPanel{Margin=new Thickness(0,0,18,0)};appPanel.Children.Add(metrics);
  var detail=new DockPanel{LastChildFill=true};Grid.SetColumn(detail,1);appPanel.Children.Add(detail);
  var appHead=new DockPanel();DockPanel.SetDock(appHead,Dock.Top);detail.Children.Add(appHead);
  var stamp=Text("Первый замер…",11);stamp.VerticalAlignment=VerticalAlignment.Center;stamp.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(stamp,Dock.Right);appHead.Children.Add(stamp);appHead.Children.Add(Text("Нагрузка Orbinexis",18,true));
  var reading=Text("Ожидание данных",16,true);reading.Margin=new Thickness(0,14,0,20);DockPanel.SetDock(reading,Dock.Top);detail.Children.Add(reading);AutomationProperties.SetName(reading,"Нагрузка Orbinexis · выбранный показатель");
  var scopeTabs=new WrapPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(scopeTabs,Dock.Top);detail.Children.Add(scopeTabs);
  var scopeRam=Command(scopeTabs,"Память",()=>{metric="ram";redraw?.Invoke();});
  var scopeCpu=Command(scopeTabs,"Процессор",()=>{metric="cpu";redraw?.Invoke();});
  foreach(var tab in new[]{scopeRam,scopeCpu})tab.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
  var appGraph=new Grid{MinHeight=220};
  var graphs=new Dictionary<string,(ResourceHistoryChart Cpu,ResourceHistoryChart Ram)>();
  foreach(string id in new[]{"all","studio","runtime","modules"}) {
   string caption=id switch {"studio"=>"Studio","runtime"=>"Runtime","modules"=>"Modules",_=>"Orbinexis"};
   var cpu=new ResourceHistoryChart{Detailed=true,Visibility=Visibility.Collapsed,SeriesName=caption+" · CPU",SeriesBrush=MetricBrush("CPU")};
   var ram=new ResourceHistoryChart{Detailed=true,Visibility=Visibility.Collapsed,MemoryMetric=true,SeriesName=caption+" · память",SeriesBrush=MetricBrush(id=="all"?"RAM":caption)};
   AutomationProperties.SetName(cpu,id+" CPU");AutomationProperties.SetName(ram,id+" RAM");graphs[id]=(cpu,ram);appGraph.Children.Add(cpu);appGraph.Children.Add(ram);
  }
  var rows=new Dictionary<string,(Button Button,TextBlock Value,ResourceHistoryChart Mini)>();
  foreach(string name in new[]{"CPU","RAM","Runtime","Studio","Modules"}) {
   string id=name is "CPU" or "RAM"?"all":name.ToLowerInvariant();
   var button=Command(metrics,name,()=>{group=id;metric=name=="CPU"?"cpu":"ram";redraw?.Invoke();});
   button.Margin=new Thickness(0,2,0,2);button.Padding=new Thickness(9,8,9,8);button.MinHeight=68;
   button.HorizontalContentAlignment=HorizontalAlignment.Stretch;AutomationProperties.SetName(button,name);
   var row=new DockPanel();button.Content=row;
   var mini=new ResourceHistoryChart{Compact=true,IsHitTestVisible=false,Focusable=false,Width=72,Height=38,SeriesBrush=MetricBrush(name),MemoryMetric=name!="CPU"};
   DockPanel.SetDock(mini,Dock.Right);row.Children.Add(mini);
   var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};labels.Children.Add(Text(name,13,true));
   var value=Text("…",11);value.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");value.Margin=new Thickness(0,3,3,0);labels.Children.Add(value);row.Children.Add(labels);
   rows[name]=(button,value,mini);
  }
  var note=Text("RAM — сумма рабочих наборов процессов. Общие страницы могут учитываться повторно.",11);note.Margin=new Thickness(0,14,0,0);note.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(note,Dock.Bottom);detail.Children.Add(note);
  var breakdown=Text("",13);breakdown.Margin=new Thickness(0,10,0,0);DockPanel.SetDock(breakdown,Dock.Bottom);detail.Children.Add(breakdown);
  detail.Children.Add(appGraph);
  var appCard=Panel(appPanel);Grid.SetColumnSpan(appCard,3);body.Children.Add(appCard);
  var right=new Grid();right.ColumnDefinitions.Add(new());right.ColumnDefinitions.Add(new());right.RowDefinitions.Add(new(){Height=GridLength.Auto});right.RowDefinitions.Add(new(){Height=GridLength.Auto});
  Grid.SetRow(right,2);Grid.SetColumnSpan(right,3);body.Children.Add(right);
  var systemPanel=new Grid();foreach(var size in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,new GridLength(1,GridUnitType.Star),new GridLength(130),GridLength.Auto})systemPanel.RowDefinitions.Add(new(){Height=size});
  var systemHead=new DockPanel();systemPanel.Children.Add(systemHead);
  var computer=Text("Компьютер",11);computer.VerticalAlignment=VerticalAlignment.Center;computer.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");DockPanel.SetDock(computer,Dock.Right);systemHead.Children.Add(computer);systemHead.Children.Add(Text("Вся система",18,true));
  var systemMetrics=new UniformGrid{Columns=2};Grid.SetRow(systemMetrics,2);systemPanel.Children.Add(systemMetrics);
  var systemCpu=Command(systemMetrics,"CPU · …",()=>{systemMetric="cpu";redraw?.Invoke();});var systemRam=Command(systemMetrics,"RAM · …",()=>{systemMetric="ram";redraw?.Invoke();});
  var systemPlots=new Grid();Grid.SetRow(systemPlots,4);systemPanel.Children.Add(systemPlots);
  var systemCpuPlot=new ResourceHistoryChart{Detailed=true,SeriesName="CPU всей системы",SeriesBrush=MetricBrush("PCcpu")};AutomationProperties.SetName(systemCpuPlot,"system CPU");var systemRamPlot=new ResourceHistoryChart{Detailed=true,SeriesName="RAM всей системы",SeriesBrush=MetricBrush("PCram"),Visibility=Visibility.Collapsed};systemPlots.Children.Add(systemCpuPlot);systemPlots.Children.Add(systemRamPlot);
  var systemNote=Text("Ожидание системного замера",11);systemNote.Margin=new Thickness(0,12,0,0);systemNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");Grid.SetRow(systemNote,5);systemPanel.Children.Add(systemNote);
  var systemCard=Panel(systemPanel);systemCard.MinHeight=274;systemCard.Margin=new Thickness(0,0,12,0);right.Children.Add(systemCard);

  var parts=new StackPanel();parts.Children.Add(Text("Память модулей",18,true));
  var partReadings=new Dictionary<string,TextBlock>();
  foreach(var item in new[]{("studio","Studio"),("runtime","Runtime"),("modules","Переводчик и другие окна")}) {
   var row=new DockPanel{Margin=new Thickness(0,18,0,0)};var value=Text("…",14,true);DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);row.Children.Add(Text(item.Item2,13));parts.Children.Add(row);partReadings[item.Item1]=value;
  }
  var partsNote=Text("Модули с общим процессом учитываются вместе с ним.",11);partsNote.Margin=new Thickness(0,18,0,0);partsNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");parts.Children.Add(partsNote);var partsCard=Panel(parts);Grid.SetColumn(partsCard,1);right.Children.Add(partsCard);

  var journalPanel=new StackPanel();var journalHead=new DockPanel();journalPanel.Children.Add(journalHead);
  var journalTools=new WrapPanel();DockPanel.SetDock(journalTools,Dock.Right);journalHead.Children.Add(journalTools);
  var observations=new System.Collections.ObjectModel.ObservableCollection<string>();
  var journal=new ListBox{ItemsSource=observations,MaxHeight=220,MinHeight=110,Margin=new Thickness(0,14,0,0)};
  var journalView=System.Windows.Data.CollectionViewSource.GetDefaultView(observations);
  Command(journalTools,"Очистить",observations.Clear);journalHead.Children.Add(Text("События",18,true));
  var search=new TextBox{Margin=new Thickness(0,12,0,0)};AutomationProperties.SetName(search,"Фильтр журнала диагностики");journalPanel.Children.Add(StudioV31Theme.SearchField(search,"Найти событие"));
  search.TextChanged+=(_,_)=>journalView.Filter=string.IsNullOrEmpty(search.Text)?null:item=>item is string value&&value.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase);
  journalPanel.Children.Add(journal);var runtimeDetails=Text("Сессия Runtime не подключена.",12);runtimeDetails.Margin=new Thickness(0,14,0,0);runtimeDetails.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");journalPanel.Children.Add(runtimeDetails);
  var journalNote=Text("Показаны изменения, замеченные во время открытого мониторинга. Вводимый текст и содержимое переводов не записываются.",11);journalNote.Margin=new Thickness(0,8,0,0);journalNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");journalPanel.Children.Add(journalNote);
  var journalCard=Panel(journalPanel);Grid.SetRow(journalCard,4);Grid.SetColumnSpan(journalCard,3);body.Children.Add(journalCard);
  string observedState=null;int observedProcesses=-1;
  void Journal(string message){observations.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"  "+message);while(observations.Count>100)observations.RemoveAt(observations.Count-1);}

  AppResourceMonitor.Group Group(string id)=>latest==null?new(null,0,0):id switch {"studio"=>latest.Studio,"runtime"=>latest.Runtime,"modules"=>latest.Modules,_=>new(latest.Cpu,latest.Memory,latest.Processes)};
  string Percent(double? value)=>value is {} n?$"{n:F1} %":"…";
  void RefreshDisplay() {
   var selected=Group(group);string label=group switch {"studio"=>"Studio","runtime"=>"Runtime","modules"=>"Модули и другие окна",_=>"Orbinexis целиком"};
   foreach(var button in new[]{systemCpu,systemRam})button.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
   foreach(var (key,row) in rows) {
    string id=key is "CPU" or "RAM"?"all":key.ToLowerInvariant();
    bool active=id==group&&(id!="all"||(key=="CPU")==(metric=="cpu"));
    var value=Group(id);row.Value.Text=key=="CPU"?Percent(value.Cpu):value.Processes>0?$"{value.Memory/1048576d:F1} МиБ":"Нет процессов";
    row.Button.SetResourceReference(Control.BackgroundProperty,active?"OrbitControl":"OrbitSurface");
    row.Button.BorderBrush=active?MetricBrush(key):Brushes.Transparent;
    if(id!="all")partReadings[id].Text=row.Value.Text;
   }
   scopeTabs.Visibility=group=="all"?Visibility.Collapsed:Visibility.Visible;
   scopeRam.Tag=metric=="ram"?"Active":null;scopeCpu.Tag=metric=="cpu"?"Active":null;
   breakdown.Text=$"Процессов · {selected.Processes}     CPU · {Percent(selected.Cpu)}     RAM · {selected.Memory/1048576d:F1} МиБ";
   foreach(var pair in graphs){pair.Value.Cpu.Visibility=pair.Key==group&&metric=="cpu"?Visibility.Visible:Visibility.Collapsed;pair.Value.Ram.Visibility=pair.Key==group&&metric=="ram"?Visibility.Visible:Visibility.Collapsed;}
   reading.Foreground=MetricBrush(metric=="cpu"?"CPU":group switch {"runtime"=>"Runtime","studio"=>"Studio","modules"=>"Modules",_=>"RAM"});
   reading.Text=metric=="ram"?$"RAM {label} · {selected.Memory/1048576d:F1} МиБ":"CPU "+label+" · "+Percent(selected.Cpu);

   if(latestSystem is {} sys) {
    systemCpu.Content="CPU · "+Percent(sys.Cpu);systemRam.Content="RAM · "+Percent(sys.MemoryPercent);
    systemNote.Text=sys.MemoryTotal>0?$"Занято {sys.MemoryUsed/1073741824d:F2} ГиБ из {sys.MemoryTotal/1073741824d:F2} ГиБ ОЗУ":"Системный замер недоступен";
    if(sys.ProcessorGroupOnly)systemNote.Text+=" · CPU текущей группы процессоров";
   }
   systemCpu.Tag=systemMetric=="cpu"?"Active":null;systemRam.Tag=systemMetric=="ram"?"Active":null;
   systemCpuPlot.Visibility=systemMetric=="cpu"?Visibility.Visible:Visibility.Collapsed;systemRamPlot.Visibility=systemMetric=="ram"?Visibility.Visible:Visibility.Collapsed;
  }
  void Update() {
   latest=appResources.Sample(runtime.IsRunning?runtime.Id:0,runtime.ConfigurationPath);latestSystem=systemSampler.Sample();
   double curRamMiB=latest.Memory/1048576d;
   if(latest.Cpu is {} curCpu&&curCpu>peakCpu)peakCpu=curCpu;
   if(curRamMiB>peakRamMiB)peakRamMiB=curRamMiB;
   compactCpuNow.Text=Percent(latest.Cpu);
   compactCpuPeak.Text=$"{peakCpu:F1} %";
   compactRamNow.Text=$"{curRamMiB:F1} МиБ";
   compactRamPeak.Text=$"{peakRamMiB:F1} МиБ";
   foreach(var item in graphs){var value=Group(item.Key);if(value.Cpu is {} cpu)item.Value.Cpu.Add(cpu);item.Value.Ram.CapacityMiB=latestSystem.MemoryTotal/1048576d;if(value.Processes>0)item.Value.Ram.Add(value.Memory/1048576d);else item.Value.Ram.ClearSamples();}
   foreach(var (key,row) in rows) {
    var value=Group(key is "CPU" or "RAM"?"all":key.ToLowerInvariant());
    if(key=="CPU"){if(value.Cpu is {} usage)row.Mini.Add(usage);}
    else if(value.Processes>0)row.Mini.Add(value.Memory/1048576d);else row.Mini.ClearSamples();
   }
   if(latestSystem.Cpu is {} systemValue)systemCpuPlot.Add(systemValue);if(latestSystem.MemoryPercent is {} memoryPercent)systemRamPlot.Add(memoryPercent);
   stamp.Text=DateTime.Now.ToString("HH:mm:ss")+(latest.Partial?" · неполные данные":"");
   var state=ReadRuntimeState();string signature=state.Description+"|"+state.Profile+"|"+state.ChainActive+"|"+state.Error;
   if(signature!=observedState){observedState=signature;Journal(state.Description+(string.IsNullOrEmpty(state.Profile)?"":" · "+state.Profile));}
   double curModulesMiB=latest.Modules.Memory/1048576d;
   if(prevModulesMiB.HasValue||observedProcesses>=0) {
    var workers=DiagnosticsReport.DetectActiveWorkers();
    string spike=DiagnosticsReport.DetectSpikeAnnotation(prevModulesMiB,curModulesMiB,observedProcesses,latest.Processes,workers.HasOcrWorker,workers.HasBrowserWorker);
    if(spike!=null)Journal(spike);
   }
   prevModulesMiB=curModulesMiB;
   if(observedProcesses!=latest.Processes){observedProcesses=latest.Processes;Journal("Процессов Orbinexis · "+latest.Processes);}
   runtimeDetails.Text=state.Running?state.Description+(state.Profile==null?"":" · "+state.Profile):latest.Runtime.Processes>0?"Работает Runtime другой сессии или сборки. Эта Studio к нему не подключена.":"Runtime не запущен.";
   redraw?.Invoke();
  }
  exportReportBtn.Click+=(_,_)=>{
   var picker=new Microsoft.Win32.SaveFileDialog{
    Title="Экспорт отчёта диагностики",
    Filter="Отчёт JSON (*.json)|*.json",
    FileName=$"orbinexis-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.json"
   };
   if(StudioPathPicker.Pick(picker,embedded?this:dialog)!=true)return;
   var snap=new DiagnosticsSnapshot(
    DateTime.UtcNow,
    StudioDistribution.CurrentVersion,
    latest?.Cpu,
    (latest?.Memory??0)/1048576d,
    peakCpu,
    peakRamMiB,
    latest?.Processes??0,
    (latest?.Studio.Memory??0)/1048576d,
    (latest?.Runtime.Memory??0)/1048576d,
    (latest?.Modules.Memory??0)/1048576d,
    observations.ToArray());
   System.IO.File.WriteAllText(picker.FileName,DiagnosticsReport.FormatSanitizedJson(snap));
   Journal("Отчёт диагностики сохранён (без текстов переводов).");
  };
  body.SizeChanged+=(_,e)=>{
   bool wide=e.NewSize.Width>=645;
   appPanel.ColumnDefinitions[0].Width=new GridLength(wide?230:0);
   Grid.SetColumn(metrics,wide?0:1);Grid.SetRow(detail,wide?0:1);metrics.Margin=new Thickness(0,0,wide?18:0,wide?0:16);
   Grid.SetColumnSpan(systemCard,wide?1:2);Grid.SetColumn(partsCard,wide?1:0);Grid.SetColumnSpan(partsCard,wide?1:2);Grid.SetRow(partsCard,wide?0:1);
   systemCard.Margin=new Thickness(0,0,wide?12:0,wide?0:12);
  };
  var host=embedded?(Window)this:dialog;var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};timer.Tick+=(_,_)=>Update();
  void RefreshSampling(){if(!sampling||!root.IsLoaded||!root.IsVisible||host.WindowState==WindowState.Minimized){timer.Stop();return;}if(!timer.IsEnabled){Update();timer.Start();}}
  redraw=RefreshDisplay;samplingChanged=RefreshSampling;
  EventHandler stateChanged=(_,_)=>RefreshSampling();host.StateChanged+=stateChanged;
  root.Loaded+=(_,_)=>RefreshSampling();root.IsVisibleChanged+=(_,_)=>RefreshSampling();root.Unloaded+=(_,_)=>{timer.Stop();host.StateChanged-=stateChanged;};dialog.Closed+=(_,_)=>{timer.Stop();host.StateChanged-=stateChanged;};
  redraw?.Invoke();if(embedded)PresentWorkspace(dialog);else StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
}
