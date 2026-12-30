using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public sealed record OcrPreflightReport(
 bool Ok,
 bool PythonReady,
 bool DiskSpaceOk,
 long AvailableBytes,
 long RequiredDiskBytes,
 long DownloadTrafficBytes,
 string Summary,
 IReadOnlyList<string> Errors
);

public sealed record OcrStorageBreakdown(
 long EngineBytes,
 long ModelsBytes,
 int InstalledModelCount,
 bool EngineInstalled
);

public sealed record OcrDownloadState(
 string[] PendingCodes,
 Dictionary<string,string> FailedCodes,
 string[] CompletedCodes,
 DateTime UpdatedUtc
);

internal static class OcrPackages {
 record Model(string Name,int Size,string Hash);
 const long EngineDownloadBytes=125L*1024*1024;
 const long EngineDiskBytes=341L*1024*1024;
 const long SafetyMarginBytes=64L*1024*1024;

 static readonly Dictionary<string,Model> catalog=new() {
  ["ru"]=new("rus",3861738,"E16E5E036CCE1D9EC2B00063CF8B54472625B9E14D893A169E2B0DEDEB4DF225"),
  ["en"]=new("eng",4113088,"7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2"),
  ["de"]=new("deu",1525436,"19D219BBB6672C869D20A9636C6816A81EB9A71796CB93EBE0CB1530E2CDB22D"),
  ["es"]=new("spa",2294433,"6F2E04D02774A18F01BED44B1111F2CD7F3BA7AC9DC4373CD3F898A40EA6B464"),
  ["fr"]=new("fra",1130365,"CED037562E8C80C13122DECE28DD477D399AF80911A28791A66A63AC1E3445CA"),
  ["it"]=new("ita",2701314,"B8F89E1E785118DAC4D51AE042C029A64EDB5C3EE42EF73027A6D412748D8827"),
  ["pt"]=new("por",1982756,"C4932B937207A9514B7514D518B931A99938C02A28A5A5A553F8599ED58B7DEB"),
  ["uk"]=new("ukr",3825102,"D59E53E2BDED32F4445F124B4B00240FCAC7E8044C003AB822CCB94F0B3DB59B"),
  ["pl"]=new("pol",4765518,"C4476CDBC0E33D898D32345122B7BE1CBF85ACE15F920F06C7714756E1EF79B2"),
  ["tr"]=new("tur",4550554,"7393381111E1152420FC4092CB44EEF4237580D21B92BF30D7D221AAD192C6B7"),
  ["ja"]=new("jpn",2471260,"1F5DE9236D2E85F5FDF4B3C500F2D4926F8D9449F28F5394472D9E8D83B91B4D"),
  ["ko"]=new("kor",1677415,"6B85E11D9BBF07863B97B3523B1B112844C43E713DF8B66418A081FD1060B3B2"),
  ["zh"]=new("chi_sim",2469156,"A5FCB6F0DB1E1D6D8522F39DB4E848F05984669172E584E8D76B6B3141E1F730"),
 };
 static string Root=>Path.Combine(TranslationModels.Root,"ocr");
 internal static string Python=>Path.Combine(Root,"Scripts","python.exe");
 static string Data=>Path.Combine(Root,"tessdata");
 static string FileOf(Model m)=>Path.Combine(Data,m.Name+".traineddata");
 static bool Installed(Model m)=>new FileInfo(FileOf(m)) is {Exists:true} info&&info.Length==m.Size;
 static bool Engine=>File.Exists(Python)&&File.Exists(Path.Combine(Root,"ready"));
 internal static bool Ready(string code)=>Engine&&Models(code).Length>0;
 internal static string CodeFor(string model)=>catalog.FirstOrDefault(x=>x.Value.Name==model).Key;
 internal static string[] Models(string code)=>catalog.Where(x=>(code==null||x.Key==code)&&Installed(x.Value)).Select(x=>x.Value.Name).ToArray();
 internal static string Size(IEnumerable<string> codes) {
  long modelBytes=codes.Where(catalog.ContainsKey).Sum(c=>(long)catalog[c].Size);
  if(Engine)return $"{modelBytes/1048576d:F1} МиБ";
  return $"трафик ~{(modelBytes+EngineDownloadBytes)/1048576d:F0} МиБ · на диске ~{(modelBytes+EngineDiskBytes)/1048576d:F0} МиБ";
 }

 static bool CheckPython312X64()=>PythonRuntime.FindPython312()!=null;

 static long AvailableDiskSpace(string path) {
  try {
   string root=Path.GetPathRoot(Path.GetFullPath(path));
   if(string.IsNullOrEmpty(root))return long.MaxValue;
   return new DriveInfo(root).AvailableFreeSpace;
  } catch {return long.MaxValue;}
 }

 internal static OcrPreflightReport CheckPreflight(IEnumerable<string> codes,string rootOverride=null,
  Func<bool> pythonCheck=null,Func<string,long> freeSpaceReader=null) {
  var validCodes=codes?.Where(catalog.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()??[];
  string targetRoot=rootOverride??Root;
  bool engineInstalled=File.Exists(Path.Combine(targetRoot,"Scripts","python.exe"))&&File.Exists(Path.Combine(targetRoot,"ready"));
  long modelBytes=validCodes.Sum(c=>(long)catalog[c].Size);
  long traffic=modelBytes+(engineInstalled?0:EngineDownloadBytes);
  long diskNeed=modelBytes+(engineInstalled?0:EngineDiskBytes)+SafetyMarginBytes;
  bool pyOk=engineInstalled||(pythonCheck?.Invoke()??CheckPython312X64());
  long free=freeSpaceReader?.Invoke(targetRoot)??AvailableDiskSpace(targetRoot);
  bool diskOk=free>=diskNeed;
  var errors=new List<string>();
  if(!pyOk)errors.Add("Python 3.12 (x64) не найден — при установке будет загружен автоматически (~26 МиБ) или установите вручную.");
  if(!diskOk)errors.Add($"Недостаточно места на диске: доступно {free/1048576d:F0} МиБ, требуется около {diskNeed/1048576d:F0} МиБ.");
  string summary=errors.Count==0
   ?$"Готово к загрузке: трафик ~{traffic/1048576d:F1} МиБ, место на диске ~{(diskNeed-SafetyMarginBytes)/1048576d:F1} МиБ (свободно {free/1048576d:F0} МиБ)."
   :string.Join(" ",errors);
  return new(errors.Count==0,pyOk,diskOk,free,diskNeed,traffic,summary,errors);
 }

 internal static OcrStorageBreakdown GetStorageBreakdown(string rootOverride=null) {
  string targetRoot=rootOverride??Root;
  string tessDir=Path.Combine(targetRoot,"tessdata");
  bool engineInstalled=File.Exists(Path.Combine(targetRoot,"Scripts","python.exe"))&&File.Exists(Path.Combine(targetRoot,"ready"));
  long modelsBytes=0;int modelCount=0;
  if(Directory.Exists(tessDir)) {
   foreach(string f in Directory.EnumerateFiles(tessDir,"*.traineddata")) {
    try{modelsBytes+=new FileInfo(f).Length;modelCount++;}catch{}
   }
  }
  long totalBytes=0;
  if(Directory.Exists(targetRoot)) {
   foreach(string f in Directory.EnumerateFiles(targetRoot,"*",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true})) {
    try{totalBytes+=new FileInfo(f).Length;}catch{}
   }
  }
  long engineBytes=Math.Max(0,totalBytes-modelsBytes);
  return new(engineBytes,modelsBytes,modelCount,engineInstalled);
 }

 internal static (int RemovedFiles,long FreedBytes) RemoveAllLocalOcr(string rootOverride=null) {
  TranslationLibrary.ShutdownOcrDaemon();
  string targetRoot=rootOverride??Root;
  if(!Directory.Exists(targetRoot))return (0,0);
  int count=0;long freed=0;
  foreach(string f in Directory.EnumerateFiles(targetRoot,"*",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true})) {
   try{freed+=new FileInfo(f).Length;count++;}catch{}
  }
  Directory.Delete(targetRoot,true);
  ClearDownloadState(rootOverride==null?null:Path.GetDirectoryName(targetRoot));
  return (count,freed);
 }

 static string DownloadStatePath(string modelsRootOverride=null)=>
  Path.Combine(modelsRootOverride??TranslationModels.Root,"ocr-download-state.json");

 internal static OcrDownloadState LoadDownloadState(string modelsRootOverride=null) {
  try {
   string p=DownloadStatePath(modelsRootOverride);
   if(!File.Exists(p))return null;
   return JsonSerializer.Deserialize<OcrDownloadState>(File.ReadAllText(p));
  } catch {return null;}
 }

 internal static void SaveDownloadState(OcrDownloadState state,string modelsRootOverride=null) {
  try {
   string p=DownloadStatePath(modelsRootOverride);
   Directory.CreateDirectory(Path.GetDirectoryName(p));
   File.WriteAllText(p,JsonSerializer.Serialize(state));
  } catch {}
 }

 internal static void ClearDownloadState(string modelsRootOverride=null) {
  try {
   string p=DownloadStatePath(modelsRootOverride);
   if(File.Exists(p))File.Delete(p);
  } catch {}
 }

 static readonly HttpClient client=new();
 static readonly SemaphoreSlim gate=new(1,1);
 internal static async Task Install(string code,IProgress<string> progress,CancellationToken ct){
  await gate.WaitAsync(ct);
  try{
   var diskCheck=CheckPreflight([code],pythonCheck:()=>true);
   if(!diskCheck.DiskSpaceOk)throw new IOException(diskCheck.Summary);
   async Task Run(string exe,params string[] args){
    using var p=TranslationModels.Start(exe,args);
    var errors=p.StandardError.ReadToEndAsync();
    var output=p.StandardOutput.ReadToEndAsync();
    try{await p.WaitForExitAsync(ct);}
    catch(OperationCanceledException){if(!p.HasExited)p.Kill(true);await p.WaitForExitAsync();throw;}
    await output;
    if(p.ExitCode!=0)throw new IOException((await errors).Trim().Split('\n').LastOrDefault());
   }
   if(!Engine){
    string python312=File.Exists(Python)?Python:await PythonRuntime.EnsurePython312Async(progress,ct);
    progress.Report("Устанавливаем локальный OCR и библиотеки · трафик ~125 МиБ, на диске ~341 МиБ…");
    if(!File.Exists(Python))await Run(python312,"-I","-m","venv",Root);
    await Run(Python,"-I","-m","pip","install","--disable-pip-version-check","--only-binary=:all:","rapidocr-onnxruntime==1.4.4","tesserocr==2.13.0");
    await Run(Python,"-I","-c","import tesserocr,rapidocr_onnxruntime");
    File.WriteAllText(Path.Combine(Root,"ready"),"1");
   }
   await DownloadModel(code,Data,progress,ct);
  }finally{gate.Release();}
 }
 internal static async Task DownloadModel(string code,string directory,IProgress<string> progress,CancellationToken ct){
  var m=catalog[code];
  string target=Path.Combine(directory,m.Name+".traineddata");
  string temp=target+"."+Guid.NewGuid()+".part";
  try{
   ct.ThrowIfCancellationRequested();
   Directory.CreateDirectory(directory);
   using var input=await client.GetStreamAsync($"https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/4.1.0/{m.Name}.traineddata",ct);
   using(var output=File.Create(temp)){
    var buf=new byte[65536];
    int count;
    while((count=await input.ReadAsync(buf,ct))>0){
     if(output.Length+count>m.Size)throw new IOException("Неверный размер модели.");
     await output.WriteAsync(buf.AsMemory(0,count),ct);
     progress.Report($"Загрузка · {100*output.Length/m.Size}%");
    }
   }
   using(var file=File.OpenRead(temp))
    if(Convert.ToHexString(await SHA256.HashDataAsync(file,ct))!=m.Hash)throw new IOException("Контрольная сумма модели не совпала.");
   ct.ThrowIfCancellationRequested();
   File.Move(temp,target,true);
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 static string Marker=>Path.Combine(TranslationModels.Root,"clear-cache");
 internal static string CacheAckPath=>Path.Combine(TranslationModels.Root,"clear-cache.ack");
 internal static DateTime CacheStamp=>File.GetLastWriteTimeUtc(Marker);
 internal static string ReadCacheToken(){try{return File.Exists(Marker)?File.ReadAllText(Marker).Trim():"";}catch{return "";}}
 internal static void WriteCacheAck(string token){try{Directory.CreateDirectory(TranslationModels.Root);File.WriteAllText(CacheAckPath,token??"");}catch{}}
 internal static string RequestGlobalCacheClear() {
  Directory.CreateDirectory(TranslationModels.Root);
  string token=Guid.NewGuid().ToString("N");
  File.WriteAllText(Marker,token);
  TranslationEngine.ClearCache();
  return token;
 }
 internal static string[] Debris(){
  var cutoff=DateTime.UtcNow.AddDays(-1);
  var files=Directory.Exists(Data)?Directory.EnumerateFiles(Data,"*.part").Where(f=>
    catalog.Values.Any(m=>f.StartsWith(FileOf(m)+".",StringComparison.OrdinalIgnoreCase))&&
    Guid.TryParseExact(Path.GetFileNameWithoutExtension(f).Split('.').Last(),"N",out _)):Enumerable.Empty<string>();
  var audio=Directory.EnumerateFiles(Path.GetTempPath(),"orbinexis-tts-*.mp3").Where(f=>
    Guid.TryParseExact(Path.GetFileNameWithoutExtension(f)["orbinexis-tts-".Length..],"N",out _));
  var opus=from pair in new[]{"ru-en","en-ru"}
           from name in new[]{"config.part","encoder_model_quantized.part","decoder_model_quantized.part","tokenizer.part"}
           let path=Path.Combine(TranslationModels.Root,pair,name)
           where File.Exists(path) select path;
  return files.Concat(audio).Concat(opus).Where(f=>File.GetLastWriteTimeUtc(f)<cutoff).ToArray();
 }
 internal static void Controls(Panel list,TextBlock state,Action installed=null){
  var title=TranslatorSurface.Text("",15,true);title.Margin=new(0,14,0,4);
  list.Children.Add(title);
  list.Children.Add(TranslatorSurface.Text("Скачайте язык исходного текста. Если вы его не знаете, скачайте все языки и выберите «Авто» для изображения.",12,false,"OrbitMuted"));
  var storageHeader=new DockPanel{Margin=new(0,4,0,4)};
  var openFolderBtn=new Button{Content="Открыть папку",Padding=new(9,3,9,3),FontSize=11.5,MinHeight=26};
  System.Windows.Automation.AutomationProperties.SetName(openFolderBtn,"Открыть папку хранилища переводчика");
  openFolderBtn.Click+=(_,_)=>{
   try {
    Directory.CreateDirectory(TranslationModels.Root);
    using var _=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(TranslationModels.Root){UseShellExecute=true});
   } catch(Exception ex){state.Text=ex.Message;}
  };
  DockPanel.SetDock(openFolderBtn,Dock.Right);
  storageHeader.Children.Add(openFolderBtn);
  storageHeader.Children.Add(TranslatorSurface.Text("Кэш переводов и языковые пакеты OCR",13,true));
  var storage=new StackPanel();storage.Children.Add(storageHeader);
  var storageInfo=TranslatorSurface.Text("",12,false,"OrbitMuted");
  storage.Children.Add(storageInfo);
  void UpdateStorageInfo() {
   var s=GetStorageBreakdown();
   string engText=s.EngineInstalled?$"{s.EngineBytes/1048576d:F1} МиБ (установлен)":"не установлен (~341 МиБ на диске, трафик ~125 МиБ)";
   string modText=$"{s.InstalledModelCount} шт. · {s.ModelsBytes/1048576d:F1} МиБ";
   storageInfo.Text=$"Папка пакетов: {TranslationModels.Root}\nБиблиотеки OCR (Python/RapidOCR): {engText}\nЯзыковые модели (tessdata): {modText}";
  }
  var filters=new DockPanel{Margin=new(0,8,0,8)};
  var only=new CheckBox{Content="Установленные",VerticalAlignment=VerticalAlignment.Center,Margin=new(8,0,0,0)};
  DockPanel.SetDock(only,Dock.Right);filters.Children.Add(only);
  var query=new TextBox{ToolTip="Название языка или код, например zh"};
  System.Windows.Automation.AutomationProperties.SetName(query,"Поиск языковых пакетов");
  filters.Children.Add(query);
  var all=new Button{Padding=new(12,7,12,7),HorizontalAlignment=HorizontalAlignment.Left};
  all.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  all.Margin=new(0,9,0,0);
  var status=TranslatorSurface.Text("",12,true);
  status.Margin=new(0,6,0,6);
  list.Children.Add(all);list.Children.Add(status);
  list.Children.Add(TranslatorSurface.Text("Поиск по названию или коду",12,false,"OrbitMuted"));
  list.Children.Add(filters);
  var rows=new StackPanel();
  list.Children.Add(rows);
  CancellationTokenSource active=null;
  string failed=null;
  string[] Missing()=>catalog.Where(x=>!Ready(x.Key)).Select(x=>x.Key).ToArray();
  async Task Fetch(string[] codes){
   if(active!=null){active.Cancel();return;}
   if(codes.Length==0)return;
   using var work=new CancellationTokenSource();
   active=work;
   string current=codes[0];
   try{
    var pre=CheckPreflight(codes);
    if(!pre.DiskSpaceOk){status.Text=pre.Summary;return;}
    if((!Engine||codes.Length>1)&&StudioModalHost.Notify(
      $"Языков для загрузки · {codes.Length}\nТрафик ≈ {pre.DownloadTrafficBytes/1048576d:F1} МиБ. Свободное место с запасом ≈ {pre.RequiredDiskBytes/1048576d:F0} МиБ.\n"+
      (pre.PythonReady?"":"Дополнительно будет установлен Python 3.12 (около 26 МиБ).\n")+"Начать загрузку?",
      "Языки для изображений",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    failed=null;Refresh();all.BringIntoView();
    int completed=0;
    foreach(string code in codes){
     current=code;
     string label=$"{++completed} из {codes.Length} · {TranslatorLanguages.Find(code).Name} · ";
     status.Text=label+"Подготовка…";
     await Install(code,new Progress<string>(text=>{if(active==work&&current==code)status.Text=label+text;}),work.Token);
     installed?.Invoke();
     Refresh();
    }
    status.Text="Готово. Установлено языков за этот раз · "+completed;
   }catch(OperationCanceledException){status.Text="Загрузка отменена. Установленные языки сохранены.";}
   catch(Exception e){failed=current;status.Text=TranslatorLanguages.Find(current).Name+" · "+e.Message;}
   finally{active=null;Refresh();}
  }
  void Refresh(bool rescan=true){
   if(rescan)UpdateStorageInfo();
   string[] remaining=Missing();
   title.Text=$"Языки распознавания   ·   установлено {catalog.Count-remaining.Length} из {catalog.Count}";
   all.Content=active!=null?"Отменить загрузку":remaining.Length==0?"Все языки установлены":$"Скачать все · {remaining.Sum(c=>catalog[c].Size)/1048576d:F1} МиБ"+(Engine?"":" + движок");
   all.IsEnabled=active!=null||remaining.Length>0;
   string term=query.Text.Trim();
   rows.Children.Clear();
   foreach(var lang in TranslatorLanguages.Catalog){
    string code=lang.Code;
    var model=catalog[code];
    bool ready=Ready(code);
    if(only.IsChecked==true&&!ready||!lang.Name.Contains(term,StringComparison.OrdinalIgnoreCase)&&!code.Contains(term,StringComparison.OrdinalIgnoreCase))continue;
    var row=new DockPanel{Margin=new(0,6,0,6)};
    string action=ready?"Удалить":failed==code?"Повторить":"Скачать";
    var button=TranslatorSurface.ActionButton(ready?"close":"download",action,async ()=>{
     if(active!=null)return;
     if(!Ready(code)){await Fetch([code]);return;}
     try{Remove("Язык распознавания · "+lang.Name,[FileOf(model)]);status.Text=state.Text;}
     catch(Exception e){status.Text=e.Message;}
    },tip:action+" · "+lang.Name,iconSize:15);
    System.Windows.Automation.AutomationProperties.SetName(button,action+" · "+lang.Name);
    button.IsEnabled=active==null;
    DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
    var info=new StackPanel();
    info.Children.Add(TranslatorSurface.Text(lang.Name+"   ·   "+code.ToUpperInvariant(),13.5,true));
    info.Children.Add(TranslatorSurface.Text($"{model.Size/1048576d:F1} МиБ"+(ready?"   ✓ Установлен":""),12,false,ready?"TranslatorMint":"OrbitMuted"));
    row.Children.Add(info);
    rows.Children.Add(row);rows.Children.Add(TranslatorSurface.Rule());
   }
   if(rows.Children.Count==0){
    rows.Children.Add(TranslatorSurface.Text("Подходящих пакетов нет.",13));
    rows.Children.Add(TranslatorSurface.Button("Сбросить фильтры",()=>{query.Clear();only.IsChecked=false;}));
   }
  }
  all.Click+=async (_,_)=>await Fetch(Missing());
  query.TextChanged+=(_,_)=>Refresh(false);
  only.Checked+=(_,_)=>Refresh(false);only.Unchecked+=(_,_)=>Refresh(false);
  rows.IsVisibleChanged+=(_,_)=>{if(rows.IsVisible)Refresh();};
  Refresh();
  list.Children.Add(storage);
  var cleanup=new WrapPanel();
  list.Children.Add(cleanup);
  void ActionButton(string caption,Action action){
   var b=new Button{Content=caption,Margin=new(0,0,6,6),Padding=new(9,5,9,5),FontSize=12};
   System.Windows.Automation.AutomationProperties.SetName(b,caption);
   b.Click+=(_,_)=>{
    try{if(active==null)action();else state.Text="Дождитесь окончания загрузки или отмените её.";}
    catch(Exception e){state.Text=e.Message;}
   };
   cleanup.Children.Add(b);
  }
  void Remove(string title,string[] files){
   state.Text="";
   var existing=files.Where(File.Exists).ToArray();
   if(existing.Length==0){state.Text="Нет файлов для удаления.";return;}
   double size=existing.Sum(f=>new FileInfo(f).Length)/1048576d;
   if(StudioModalHost.Notify($"{title} · {existing.Length} файлов · {size:F2} МиБ. Удалить?","Хранилище переводчика",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   foreach(string file in existing)File.Delete(file);
   Refresh();state.Text=$"Удалено файлов · {existing.Length}. Освобождено {size:F2} МиБ.";
  }
  ActionButton("Удалить все языки",()=>Remove("Все языковые пакеты OCR. Движок останется",catalog.Values.Select(FileOf).ToArray()));
  ActionButton("Удалить весь локальный OCR",()=>{
   var s=GetStorageBreakdown();
   if(!Directory.Exists(Root)){state.Text="Локальный OCR не установлен.";return;}
   double totalMiB=(s.EngineBytes+s.ModelsBytes)/1048576d;
   if(StudioModalHost.Notify($"Удалить весь локальный OCR (библиотеки Python/RapidOCR и {s.InstalledModelCount} языковых моделей, всего {totalMiB:F1} МиБ)?\n\nСловарь, OPUS, PaddleOCR и настройки переводчика останутся нетронутыми. При необходимости OCR можно установить снова.","Удаление локального OCR",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   var (removed,freed)=RemoveAllLocalOcr();
   Refresh();
   state.Text=$"Локальный OCR удалён ({removed} файлов, освобождено {freed/1048576d:F1} МиБ). Словарь и остальные модули сохранены.";
  });
  ActionButton("Очистить кэш переводов",()=>{
   string token=RequestGlobalCacheClear();
   bool ack=false;
   for(int i=0;i<10;i++) {
    try{if(File.Exists(CacheAckPath)&&File.ReadAllText(CacheAckPath).Trim()==token){ack=true;break;}}catch{}
    Thread.Sleep(150);
   }
   state.Text=ack
    ?"Кэш Studio и Runtime синхронно очищен (подтверждено воркером). История сохранена."
    :"Кэш Studio очищен (поколение обновлено). Runtime синхронизируется автоматически. История сохранена.";
  });
  ActionButton("Временные файлы",()=>Remove("Остатки загрузок OCR, OPUS и озвучки старше суток",Debris()));
 }
}
