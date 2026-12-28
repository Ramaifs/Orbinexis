using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

internal static class OcrPackages {
 record Model(string Name,int Size,string Hash);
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
 internal static string Size(IEnumerable<string> codes)=>$"{codes.Sum(c=>catalog[c].Size)/1048576d:F1} МиБ"+(Engine?"":" + движок ~341 МиБ");
 static readonly HttpClient client=new();
 static readonly SemaphoreSlim gate=new(1,1);
 internal static async Task Install(string code,IProgress<string> progress,CancellationToken ct){
  var m=catalog[code];
  await gate.WaitAsync(ct);
  string temp=FileOf(m)+"."+Guid.NewGuid()+".part";
  try{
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
    progress.Report("Устанавливаем локальный OCR и библиотеки · около 341 МиБ на диске…");
    if(!File.Exists(Python))await Run("py.exe","-3.12","-m","venv",Root);
    await Run(Python,"-I","-m","pip","install","--disable-pip-version-check","--only-binary=:all:","rapidocr-onnxruntime==1.4.4","tesserocr==2.13.0");
    await Run(Python,"-I","-c","import tesserocr,rapidocr_onnxruntime");
    File.WriteAllText(Path.Combine(Root,"ready"),"1");
   }
   Directory.CreateDirectory(Data);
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
   File.Move(temp,FileOf(m),true);
  }finally{gate.Release();if(File.Exists(temp))File.Delete(temp);}
 }
 static string Marker=>Path.Combine(TranslationModels.Root,"clear-cache");
 internal static DateTime CacheStamp=>File.GetLastWriteTimeUtc(Marker);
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
 internal static void Controls(Panel list,TextBlock state){
  list.Children.Add(TranslatorSurface.Text("Языки OCR для картинок · Local для экрана",13,true,"OrbitMuted"));
  list.Children.Add(TranslatorSurface.Text("Первый пакет требует Python 3.12 и около 341 МиБ для движка. Авто использует установленные языки.",12,false,"OrbitMuted"));
  var row=new DockPanel{Margin=new(0,6,0,10)};
  var button=new Button{MinWidth=105,Padding=new(10,4,10,4)};
  var combo=new ComboBox{ItemsSource=TranslatorLanguages.Catalog.Select(l=>$"{l.Name} · {catalog[l.Code].Size/1048576d:F1} МиБ").ToArray(),SelectedIndex=0,Margin=new(0,0,8,0)};
  string Code()=>TranslatorLanguages.Catalog[combo.SelectedIndex].Code;
  void Refresh()=>button.Content=Ready(Code())?"Переустановить":"Загрузить";
  combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0)Refresh();};
  CancellationTokenSource active=null;
  button.Click+=async (_,_)=>{
   if(active!=null){active.Cancel();return;}
   using var work=new CancellationTokenSource();
   active=work;combo.IsEnabled=false;button.Content="Отмена";
   try{
    await Install(Code(),new Progress<string>(s=>{if(active==work)state.Text=s;}),work.Token);
    state.Text="Пакет установлен · "+TranslatorLanguages.Find(Code()).Name;
   }catch(OperationCanceledException){state.Text="Загрузка отменена.";}
   catch(Exception e){state.Text="Ошибка установки OCR · "+e.Message;}
   finally{active=null;combo.IsEnabled=true;Refresh();}
  };
  Refresh();DockPanel.SetDock(button,Dock.Right);
  row.Children.Add(button);row.Children.Add(combo);list.Children.Add(row);
  var cleanup=new WrapPanel();
  list.Children.Add(cleanup);
  void ActionButton(string caption,Action action){
   var b=new Button{Content=caption,Margin=new(0,0,6,6),Padding=new(9,5,9,5),FontSize=12};
   b.Click+=(_,_)=>{
    try{if(active==null)action();else state.Text="Дождитесь окончания загрузки или отмените её.";}
    catch(Exception e){state.Text=e.Message;}
   };
   cleanup.Children.Add(b);
  }
  void Remove(string title,string[] files){
   var existing=files.Where(File.Exists).ToArray();
   if(existing.Length==0){state.Text="Нет файлов для удаления.";return;}
   double size=existing.Sum(f=>new FileInfo(f).Length)/1048576d;
   if(MessageBox.Show($"{title} · {existing.Length} файлов · {size:F2} МиБ. Удалить?","Хранилище переводчика",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   foreach(string file in existing)File.Delete(file);
   Refresh();state.Text=$"Удалено файлов · {existing.Length}. Освобождено {size:F2} МиБ.";
  }
  ActionButton("Удалить язык",()=>Remove("OCR · "+TranslatorLanguages.Find(Code()).Name,[FileOf(catalog[Code()])]));
  ActionButton("Удалить все языки",()=>Remove("Все языковые пакеты OCR. Движок останется",catalog.Values.Select(FileOf).ToArray()));
  ActionButton("Очистить кэш переводов",()=>{
   Directory.CreateDirectory(TranslationModels.Root);
   File.WriteAllText(Marker,Guid.NewGuid().ToString());
   TranslationEngine.ClearCache();
   state.Text="Кэш Studio очищен. Runtime обновится в течение 5 секунд. История сохранена.";
  });
  ActionButton("Временные файлы",()=>Remove("Остатки загрузок OCR, OPUS и озвучки старше суток",Debris()));
 }
}
