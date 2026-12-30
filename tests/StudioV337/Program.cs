using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Studio;

string isolated=Directory.CreateTempSubdirectory("studio-v355-").FullName;
Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",Path.Combine(isolated,"Settings"));
int passed=0,failed=0;
void Check(string name,Action test) {
 try {
  test();
  Console.WriteLine("PASS "+name);
  passed++;
 } catch(Exception ex) {
  Console.WriteLine($"FAIL {name}: {ex.Message}");
  failed++;
 }
}
void Assert(bool cond,string msg){if(!cond)throw new Exception(msg);}

JsonObject SampleSettings() {
 var rootMenu=new JsonObject {
  ["functions"]=new JsonArray(
   MenuEditing.NewSector("Центр"),
   new JsonObject{["label"]="Подменю А",["function"]="submenu",["params"]=new JsonObject{["pieMenuNumber"]=1,["isBack"]=false},["hotkey"]="1",["icon"]=new JsonObject{["filePath"]="missing/alpha.png",["WBOnly"]=false}},
   new JsonObject{["label"]="Сектор 2",["function"]="sendKey",["params"]=new JsonObject{["keys"]=new JsonArray("^c")},["hotkey"]="2",["cardColor"]="#FF6B6B",["icon"]=new JsonObject{["filePath"]="missing/alpha.png",["WBOnly"]=false,["size"]=28}},
   new JsonObject{["label"]="Сектор 3",["function"]="none",["params"]=new JsonObject(),["hotkey"]="3",["icon"]=new JsonObject{["filePath"]="",["WBOnly"]=false}}
  )
 };
 var subMenu=new JsonObject {
  ["functions"]=new JsonArray(
   MenuEditing.NewSector("Центр"),
   new JsonObject{["label"]="Назад",["function"]="submenu",["params"]=new JsonObject{["pieMenuNumber"]=0,["isBack"]=true},["hotkey"]="Backspace",["icon"]=new JsonObject{["filePath"]="",["WBOnly"]=false}},
   new JsonObject{["label"]="Вложенный",["function"]="none",["params"]=new JsonObject(),["hotkey"]="1",["icon"]=new JsonObject{["filePath"]="",["WBOnly"]=false}}
  )
 };
 var key1=new JsonObject {
  ["name"]="Основное меню",["hotkey"]="^e",["enable"]=true,
  ["pieMenus"]=new JsonArray(rootMenu,subMenu),
  ["studioGestures"]=new JsonObject{["enabled"]=true,["hotkey"]="^y",["minDistance"]=30,["tolerance"]=20,["items"]=new JsonArray()}
 };
 var key2=new JsonObject {
  ["name"]="Второе меню",["hotkey"]="^!F1",["enable"]=true,
  ["pieMenus"]=new JsonArray(new JsonObject{["functions"]=new JsonArray(MenuEditing.NewSector("Центр"),MenuEditing.NewSector("А"))})
 };
 var p1=new JsonObject {
  ["name"]="Default Profile",["enable"]=true,["ahkHandles"]=new JsonArray("ahk_group regApps"),
  ["pieEnableKey"]=new JsonObject{["useEnableKey"]=true,["enableKey"]="^!F1"},
  ["studioProfile"]=new JsonObject{["id"]="default",["priority"]=0},
  ["pieKeys"]=new JsonArray(key1,key2)
 };
 var p2=new JsonObject {
  ["name"]="Блокнот Высший",["enable"]=true,["ahkHandles"]=new JsonArray("ahk_exe notepad.exe"),
  ["studioProfile"]=new JsonObject{["id"]="np-hi",["priority"]=10},
  ["pieKeys"]=new JsonArray()
 };
 var p3=new JsonObject {
  ["name"]="Блокнот с условием",["enable"]=true,["ahkHandles"]=new JsonArray("ahk_exe notepad.exe"),
  ["studioProfile"]=new JsonObject{["id"]="np-cond",["priority"]=20,["when"]=new JsonObject{["kind"]="title",["value"]="Секрет"}},
  ["pieKeys"]=new JsonArray()
 };
 var p4=new JsonObject {
  ["name"]="Выключенный",["enable"]=false,["ahkHandles"]=new JsonArray("ahk_exe notepad.exe"),
  ["studioProfile"]=new JsonObject{["id"]="np-off",["priority"]=50},
  ["pieKeys"]=new JsonArray()
 };
 return new JsonObject {
  ["global"]=new JsonObject{["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=new JsonArray()}},
  ["appProfiles"]=new JsonArray(p1,p2,p3,p4)
 };
}

// --- STAGE 3 TESTS ---
Check("Stage3.Item24 Submenu trail breadcrumb and return state restore",()=>{
 Exception staError=null;
 var t=new Thread(()=>{
  try {
   var s=SampleSettings();
   var key=s["appProfiles"][0]["pieKeys"][0].AsObject();
   var nav=new MenuNavigator();
   nav.SetMenus(MenuNavigator.ForKey(key,"Default Profile"));
   nav.SelectedIndex=0;
   nav.Follow(1,selectedSector:2,zoom:1.25,inspectorScroll:140.5);
   var crumbs=nav.BreadcrumbPath();
   Assert(crumbs.Count==2&&crumbs[0].MenuIndex==0&&crumbs[1].MenuIndex==1,"Expected 2-step breadcrumb path 0 -> 1");
   nav.ReturnToParent();
   var restored=nav.ConsumeRestoredState();
   Assert(restored!=null,"Expected restored return state");
   Assert(restored.SelectedSector==2&&Math.Abs(restored.Zoom-1.25)<0.001&&Math.Abs(restored.InspectorScroll-140.5)<0.01,"Restored state mismatch");
   Assert(nav.ConsumeRestoredState()==null,"Restored state should be consumed once");
  } catch(Exception ex) {staError=ex;}
 });
 t.SetApartmentState(ApartmentState.STA);
 t.Start();t.Join();
 if(staError!=null)throw staError;
});

Check("Stage3.Item25 Batch sector edit and single Undo step",()=>{
 var s=SampleSettings();
 var history=new DocumentHistory();
 history.Reset(s);
 var menu=s["appProfiles"][0]["pieKeys"][0]["pieMenus"][0].AsObject();
 int updated=MenuEditing.ApplyBatch(menu,[1,2,3],iconPath:"Orbinexis/Управление/Меню.png",iconSize:22,cardColor:"#58B6FF");
 history.Record(s);
 Assert(updated==3,"Expected 3 sectors updated");
 for(int i=1;i<=3;i++) {
  var fn=menu["functions"][i].AsObject();
  Assert(fn["cardColor"]?.ToString()=="#58B6FF","Card color not applied");
  Assert(fn["icon"]?["size"]?.GetValue<int>()==22,"Icon size not applied");
 }
 var undone=history.Undo();
 Assert(undone!=null,"Undo failed");
 var restoredMenu=undone["appProfiles"][0]["pieKeys"][0]["pieMenus"][0].AsObject();
 Assert(restoredMenu["functions"][1]["cardColor"]==null,"Sector 1 cardColor should revert on single undo");
 Assert(restoredMenu["functions"][2]["cardColor"]?.ToString()=="#FF6B6B","Sector 2 cardColor should revert to original");
});

Check("Stage3.Item26 Profile simulation winner explanation and skip kinds",()=>{
 var s=SampleSettings();
 var items=s["appProfiles"].AsArray();
 var sim=ProfileWindow.EvaluateSimulation(items,"notepad.exe","Безымянный — Блокнот",-1);
 Assert(sim.WinnerName=="Блокнот Высший","Expected Блокнот Высший to win");
 Assert(sim.Skipped.Any(x=>x.Name=="Выключенный"&&x.Kind==ProfileWindow.ProfileSkipKind.Disabled),"Expected Disabled skip kind");
 Assert(sim.Skipped.Any(x=>x.Name=="Блокнот с условием"&&x.Kind==ProfileWindow.ProfileSkipKind.ConditionMismatch),"Expected ConditionMismatch skip kind");
 Assert(sim.Skipped.Any(x=>x.Name=="Default Profile"&&x.Kind==ProfileWindow.ProfileSkipKind.FallbackUnused),"Expected FallbackUnused skip kind");
});

Check("R1 Profile simulation respects class, running processes, conditional fallback and priority",()=>{
 var items=new JsonArray(
  new JsonObject{["name"]="Default",["ahkHandles"]=new JsonArray("ahk_group regApps")},
  new JsonObject{["name"]="Class",["ahkHandles"]=new JsonArray("ahk_class CabinetWClass")},
  new JsonObject{["name"]="Conditional",["ahkHandles"]=new JsonArray("ahk_group regApps"),
   ["studioProfile"]=new JsonObject{["priority"]=2,["when"]=new JsonObject{["kind"]="appRunning",["value"]="note.exe"}}});
 var before=items.ToJsonString();
 Assert(ProfileWindow.EvaluateSimulation(items,"explorer.exe","",-1,"CabinetWClass",_=>false).WinnerName=="Class","Class rule ignored");
 Assert(ProfileWindow.EvaluateSimulation(items,"explorer.exe","",-1,"CabinetWClass",name=>name=="note.exe").WinnerName=="Conditional","Matched condition must participate in priority selection");
 Assert(ProfileWindow.EvaluateSimulation(items,"other.exe","",-1).WinnerName=="Default","Unconditional fallback missing");
 Assert(items.ToJsonString()==before,"Simulation changed source");
});
if(args.Contains("--ocr-download"))Check("R1 Live Chinese model transfer, cancellation and retry",()=>{
 string folder=Directory.CreateTempSubdirectory("orbinexis-model-zh-").FullName;
 try{
  string path=Path.Combine(folder,"chi_sim.traineddata");
  File.WriteAllText(path,"previous");
  var progress=new Progress<string>();
  try{
   OcrPackages.DownloadModel("zh",folder,progress,new CancellationToken(true)).GetAwaiter().GetResult();
   throw new Exception("Expected cancellation");
  }catch(OperationCanceledException){}
  Assert(File.ReadAllText(path)=="previous","Cancellation damaged previous model");
  using var timeout=new CancellationTokenSource(30000);
  OcrPackages.DownloadModel("zh",folder,progress,timeout.Token).GetAwaiter().GetResult();
  Assert(new FileInfo(path).Length==2469156&&!Directory.EnumerateFiles(folder,"*.part").Any(),"Incomplete Chinese model");
 }finally{Directory.Delete(folder,true);}
});
Check("R1 OPUS removal keeps environment, personal files and other packages",()=>{
 string folder=Directory.CreateTempSubdirectory("orbinexis-model-test-").FullName;
 try{
  string[] sample=["opus-env/ready","en-ru/config.json","ru-en/tokenizer.json","en-ru/notes.txt","opus-env/keep","ocr/keep"];
  foreach(string file in sample){
   string path=Path.Combine(folder,file);Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"test");
  }
  TranslationModels.RemoveOpus(folder);
  for(int i=0;i<sample.Length;i++)Assert(File.Exists(Path.Combine(folder,sample[i]))==(i>=3),"Wrong removal scope "+sample[i]);
 }finally{Directory.Delete(folder,true);}
});
Check("Stage3.Item27 Unified hotkey conflicts across menus, enableKey, gestures, translator",()=>{
 var s=SampleSettings();
 var tr=new TranslatorPreferences{Enabled=true,TranslateKey="Ctrl + E",SpeakKey="Ctrl + Y",ImageKey="Ctrl + Shift + E",ScreenKey="Ctrl + Shift + Y"};
 Assert(HotkeyConflicts.ToAhk("Ctrl + Shift + E")==ProfileRules.NormalizeHotkey("^+e"),"ToAhk chord normalization failed");
 var conflicts=HotkeyConflicts.FindConflicts(s,tr);
 Assert(conflicts.Any(c=>c.First.Kind==HotkeySourceKind.Menu&&c.Second.Kind==HotkeySourceKind.Translator),"Missing Menu vs Translator conflict (^e)");
 Assert(conflicts.Any(c=>c.First.Kind==HotkeySourceKind.Gesture&&c.Second.Kind==HotkeySourceKind.Translator),"Missing Gesture vs Translator conflict (^y)");
 Assert(conflicts.Any(c=>c.First.Kind==HotkeySourceKind.ProfileEnableKey&&c.Second.Kind==HotkeySourceKind.Menu),"Missing ProfileEnableKey vs Menu conflict (^!F1)");
 Assert(!HotkeyConflicts.IsHotkeyFree(s,tr,"^e"),"^e must not be free");
 string free=HotkeyConflicts.SuggestFreeAhkHotkey(s,tr);
 Assert(!string.IsNullOrEmpty(free)&&HotkeyConflicts.IsHotkeyFree(s,tr,free),"Suggested hotkey must be free");
});

Check("Stage3.Item32 Missing icon scan, folder match disambiguation, and batch apply",()=>{
 var tmp=Path.Combine(Path.GetTempPath(),"orbinexis-v337-icons-"+Guid.NewGuid().ToString("N"));
 Directory.CreateDirectory(tmp);
 try {
  string projDir=Path.Combine(tmp,"proj");
  string srcDir=Path.Combine(tmp,"backup");
  string sub1=Path.Combine(srcDir,"other");
  string sub2=Path.Combine(srcDir,"missing");
  Directory.CreateDirectory(projDir);Directory.CreateDirectory(sub1);Directory.CreateDirectory(sub2);
  byte[] png1x1=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a8b8AAAAASUVORK5CYII=");
  File.WriteAllBytes(Path.Combine(sub1,"alpha.png"),png1x1);
  File.WriteAllBytes(Path.Combine(sub2,"alpha.png"),png1x1);
  var s=SampleSettings();
  var missing=IconRecovery.FindMissing(s,projDir,tmp);
  Assert(missing.Count==2,"Expected 2 usages of missing/alpha.png");
  var matches=IconRecovery.MatchInFolder(missing,srcDir);
  Assert(matches.Count==1&&matches[0].MatchingFiles.Count==2,"Expected 2 disambiguation matches for alpha.png");
  Assert(matches[0].SelectedFile.EndsWith(Path.Combine("missing","alpha.png"),StringComparison.OrdinalIgnoreCase),"Expected trailing path tie-breaker to pick missing/alpha.png");
  int applied=IconRecovery.ApplyMatches(s,Path.Combine(projDir,"resources","icons"),[(matches[0].MissingPath,matches[0].SelectedFile)]);
  Assert(applied==2,"Expected 2 sectors updated");
  Assert(IconRecovery.FindMissing(s,projDir,tmp).Count==0,"Expected 0 missing icons after recovery");
 } finally {try{Directory.Delete(tmp,true);}catch{}}
});

// --- STAGE 4 TESTS ---
Check("Stage4.Item28 Macro side-effect analysis and foreground window guard",()=>{
 var chain=AutomationModel.Create("Тест макроса");
 var nodes=chain["nodes"].AsArray();
 var act=AutomationModel.Node("Action",100,150);
 act["action"]="runFile";act["params"]=new JsonObject{["filePath"]="notepad.exe"};
 nodes.Insert(1,act);
 var summary=MacroSafety.Analyze(chain,"Документ — Блокнот","notepad.exe");
 Assert(summary.HasExternalEffects&&summary.ExternalActions.Any(a=>a.Contains("notepad.exe")),"Expected external effect summary");
 IntPtr curHwnd=new IntPtr(1001);
 var guard=new ForegroundWindowGuard(()=>curHwnd);
 guard.CaptureCurrent();
 Assert(!guard.HasWindowChanged(),"Should not report change while handle is unchanged");
 curHwnd=new IntPtr(2002);
 Assert(guard.HasWindowChanged(),"Should detect foreground window switch immediately");
});

Check("Stage4.Item29 Chain active path tracing to selected step",()=>{
 var chain=AutomationModel.Create("Путь");
 var nodes=chain["nodes"].AsArray();
 var n1=AutomationModel.Node("Delay",100,150);n1["delayMs"]=100;
 var n2=AutomationModel.Node("Action",100,250);n2["action"]="none";
 var end=nodes[1].AsObject();
 nodes[0]["next"]=n1["id"].ToString();
 n1["next"]=n2["id"].ToString();
 n2["next"]=end["id"].ToString();
 nodes.Insert(1,n1);nodes.Insert(2,n2);
 var path=ChainGraph.ActivePathTo(nodes,nodes[0]["id"].ToString(),n2["id"].ToString());
 Assert(path.Contains(nodes[0]["id"].ToString())&&path.Contains(n1["id"].ToString())&&path.Contains(n2["id"].ToString()),"Active path should contain Trigger->Delay->Action");
 Assert(!path.Contains(end["id"].ToString()),"Active path should stop at selected node");
});

Check("Stage4.Item30 Gesture first divergence detection",()=>{
 var div=GestureRouteCanvas.FindFirstDivergence("U,R,D","U,L,D");
 Assert(div!=null&&div.StepIndex==1&&div.Expected=="R"&&div.Actual=="L","Expected divergence at step index 1");
 Assert(GestureRouteCanvas.FindFirstDivergence("U,R","U,R")==null,"Exact match must have null divergence");
});

Check("Stage4.Item31 Snippet preview uses test placeholder without OS clipboard",()=>{
 string tpl="Дата: {{date}} {{time}} · Буфер: {{clipboard}}";
 Assert(SnippetPreview.UsesClipboard(tpl),"Should detect {{clipboard}}");
 string rendered=SnippetPreview.Render(tpl,new SnippetSampleValues(new DateTime(2026,12,29,14,30,0),"Тест-123"));
 Assert(rendered=="Дата: 29.12.2026 14:30 · Буфер: Тест-123","Rendered snippet mismatch: "+rendered);
});

// --- STAGE 5 TESTS ---
Check("Stage5.Item12 Explicit Auto vs Windows vs Local OCR routing",()=>{
 var autoReady=OcrHeuristics.ResolveRoute("Auto",null,localReady:true);
 Assert(autoReady.PrimaryEngine=="Local"&&autoReady.FallbackEngine=="Windows","Auto with local ready should route Local -> Windows");
 var autoNoLocal=OcrHeuristics.ResolveRoute("Auto",null,localReady:false);
 Assert(autoNoLocal.PrimaryEngine=="Windows"&&autoNoLocal.FallbackEngine==null,"Auto without local should route Windows");
 var explicitWin=OcrHeuristics.ResolveRoute("Windows",null,localReady:true);
 Assert(explicitWin.PrimaryEngine=="Windows"&&explicitWin.FallbackEngine==null,"Explicit Windows must not silently switch to Local");
});

Check("Stage5.Item13 Script scoring, Japanese kanji guard, and close top-2 candidates",()=>{
 Assert(OcrHeuristics.ShouldNotExitEarlyOnRapidOcr("東京の天気",jpnInstalled:true,explicitLang:null),"Must not exit early on Japanese kana+kanji");
 Assert(OcrHeuristics.ShouldNotExitEarlyOnRapidOcr("東京",jpnInstalled:true,explicitLang:null),"Must not exit early on kanji when jpn installed");
 double jaScore=OcrHeuristics.ScoreLineForLanguage("東京の天気です","ja",85);
 double zhScore=OcrHeuristics.ScoreLineForLanguage("東京の天気です","zh",85);
 Assert(jaScore>zhScore,"Japanese with kana must outscore Chinese");
 var close=OcrHeuristics.FindCloseCandidates([new("zh",100,new(10,0,0,0,0,10)),new("ja",90,new(10,0,0,0,0,10))]);
 Assert(close.Length==2&&close[0]=="zh"&&close[1]=="ja","Should report top-2 close candidates");
});

Check("Stage5.Item14 Recent OCR language ordering and bounded LRU model cache",()=>{
 var ordered=OcrHeuristics.OrderModelsByRecent(["eng","rus","jpn","chi_sim"],["jpn","ru"]);
 Assert(ordered[0]=="jpn"&&ordered[1]=="rus","Recently successful languages must be ordered first");
 var cache=new OcrModelLruCache<int>(capacity:2);
 cache.Put("a",1);cache.Put("b",2);
 Assert(cache.TryGet("a",out int va)&&va==1,"LRU get failed");
 string evicted=cache.Put("c",3);
 Assert(evicted=="b"&&cache.Count==2,"Expected least-recently-used key 'b' evicted");
});

Check("Stage5.Item15 Local OCR storage breakdown and full removal preserving dictionary",()=>{
 var tmp=Path.Combine(Path.GetTempPath(),"orbinexis-v337-ocr-"+Guid.NewGuid().ToString("N"));
 string ocrRoot=Path.Combine(tmp,"ocr");
 Directory.CreateDirectory(Path.Combine(ocrRoot,"Scripts"));
 Directory.CreateDirectory(Path.Combine(ocrRoot,"tessdata"));
 Directory.CreateDirectory(Path.Combine(tmp,"tools"));
 try {
  File.WriteAllBytes(Path.Combine(ocrRoot,"Scripts","python.exe"),new byte[1024]);
  File.WriteAllText(Path.Combine(ocrRoot,"ready"),"1");
  File.WriteAllBytes(Path.Combine(ocrRoot,"tessdata","eng.traineddata"),new byte[2048]);
  File.WriteAllText(Path.Combine(tmp,"vocabulary.json"),"[]");
  File.WriteAllText(Path.Combine(tmp,"tools","keep.txt"),"ok");
  var br=OcrPackages.GetStorageBreakdown(ocrRoot);
  Assert(br.EngineInstalled&&br.InstalledModelCount==1&&br.ModelsBytes==2048&&br.EngineBytes>=1024,"Storage breakdown mismatch");
  var (removed,freed)=OcrPackages.RemoveAllLocalOcr(ocrRoot);
  Assert(removed>=3&&freed>=3072&&!Directory.Exists(ocrRoot),"RemoveAllLocalOcr should delete ocr folder");
  Assert(File.Exists(Path.Combine(tmp,"vocabulary.json"))&&File.Exists(Path.Combine(tmp,"tools","keep.txt")),"Dictionary and other modules must be preserved");
 } finally {try{Directory.Delete(tmp,true);}catch{}}
});

Check("Stage5.Item16 OCR preflight checks and persisted download failure state",()=>{
 var tmp=Path.Combine(Path.GetTempPath(),"orbinexis-v337-pre-"+Guid.NewGuid().ToString("N"));
 Directory.CreateDirectory(tmp);
 try {
  var noPy=OcrPackages.CheckPreflight(["zh"],Path.Combine(tmp,"ocr"),pythonCheck:()=>false,freeSpaceReader:_=>2L*1024*1024*1024);
  Assert(!noPy.Ok&&!noPy.PythonReady,"Should fail when Python 3.12 x64 missing");
  var lowDisk=OcrPackages.CheckPreflight(["zh"],Path.Combine(tmp,"ocr"),pythonCheck:()=>true,freeSpaceReader:_=>50L*1024*1024);
  Assert(!lowDisk.Ok&&!lowDisk.DiskSpaceOk,"Should fail when disk space is insufficient");
  var ok=OcrPackages.CheckPreflight(["zh"],Path.Combine(tmp,"ocr"),pythonCheck:()=>true,freeSpaceReader:_=>2L*1024*1024*1024);
  Assert(ok.Ok&&ok.DownloadTrafficBytes<ok.RequiredDiskBytes,"Traffic should be distinct from extracted disk size");
  OcrPackages.SaveDownloadState(new OcrDownloadState(["zh"],new(){["zh"]="timeout"},["en"],DateTime.UtcNow),tmp);
  var loaded=OcrPackages.LoadDownloadState(tmp);
  Assert(loaded!=null&&loaded.FailedCodes.ContainsKey("zh"),"Persisted failure state must survive reload");
 } finally {try{Directory.Delete(tmp,true);}catch{}}
});

Check("Stage5.Item17 Strict batch unpacking flags missing/reordered blocks explicitly",()=>{
 var unpacked=TranslatorOcr.UnpackBatchStrict("[3] Третий блок\n[1] Первый блок",3);
 Assert(unpacked.Translations[0]=="Первый блок"&&unpacked.Translations[2]=="Третий блок","Reordered blocks should unpack by marker");
 Assert(unpacked.MissingIndices.Length==1&&unpacked.MissingIndices[0]==1,"Missing block index 1 must be explicitly flagged");
});

// --- STAGE 6 TESTS ---
Check("Stage6.Item18 Separated telemetry fields (BrowserStartupMs, ServiceLatencyMs, FromCache)",()=>{
 var cold=new TranslatorResult("Привет","en",ElapsedMs:1400,FromCache:false,BrowserStartupMs:1100,ServiceLatencyMs:300);
 Assert(cold.BrowserStartupMs==1100&&cold.ServiceLatencyMs==300&&!cold.FromCache,"Cold telemetry mismatch");
 var cached=cold with {FromCache=true,ElapsedMs=0,BrowserStartupMs=0,ServiceLatencyMs=0};
 Assert(cached.FromCache&&cached.ServiceLatencyMs==0&&cached.ElapsedMs==0,"Cache hit must not report fresh latency");
});

Check("Stage6.Item19 Cache generation token prevents stale in-flight repopulation",()=>{
 long genBefore=TranslationEngine.CacheGeneration;
 TranslationEngine.ClearCache();
 Assert(TranslationEngine.CacheGeneration==genBefore+1,"TranslationEngine.ClearCache must increment generation");
 using var drv=new FirefoxDesktopTranslator();
 long g1=drv.CacheGeneration;
 drv.ClearCache();
 Assert(drv.CacheGeneration==g1+1,"FirefoxDesktopTranslator.ClearCache must increment generation");
 bool storedStale=drv.TryStoreForGeneration("Hello","en","ru",TranslatorTone.Neutral,new TranslatorResult("Привет","en"),g1);
 Assert(!storedStale,"Stale generation response must NOT repopulate cleared cache");
 Assert(!drv.TryGetCached("Hello","en","ru",TranslatorTone.Neutral,out _),"Cleared cache must remain empty");
 bool storedFresh=drv.TryStoreForGeneration("Hello","en","ru",TranslatorTone.Neutral,new TranslatorResult("Привет","en"),drv.CacheGeneration);
 Assert(storedFresh&&drv.TryGetCached("Hello","en","ru",TranslatorTone.Neutral,out var hit)&&hit.FromCache,"Fresh generation should store and serve as FromCache");
});

Check("Stage6.Item20 History updates chosen variant independently without clipboard",()=>{
 var hist=new TranslatorHistory();
 hist.Record("run","бежать","EN → RU","Google",120);
 hist.UpdateLatestTranslation("run","EN → RU","запустить");
 Assert(hist.Items[0].Translation=="запустить","History entry should reflect selected variant");
});

Check("Stage6.Item34 Provider capability summary and error classification",()=>{
 var cloudPrefs=new TranslatorPreferences{Provider="deepl"};
 var cap=TranslatorDiagnostics.DescribeCapabilities(cloudPrefs,(_,__)=>false);
 Assert(cap.NeedsApiKey&&!cap.ApiKeyConfigured,"DeepL API should report API key required & missing");
 var dKey=TranslatorDiagnostics.ClassifyError(new InvalidOperationException("Вставьте и сохраните API-ключ"),cloudPrefs);
 Assert(dKey.Kind==ProviderCheckKind.MissingApiKey,"Expected MissingApiKey classification");
 var dNet=TranslatorDiagnostics.ClassifyError(new HttpRequestException("No such host"),cloudPrefs);
 Assert(dNet.Kind==ProviderCheckKind.NetworkUnreachable,"Expected NetworkUnreachable classification");
 var dCap=TranslatorDiagnostics.ClassifyError(new IOException("Яндекс Переводчик запросил проверку (captcha)"),cloudPrefs);
 Assert(dCap.Kind==ProviderCheckKind.CaptchaOrChallenge,"Expected CaptchaOrChallenge classification");
});

// --- STAGE 7 TESTS ---
Check("Stage7.Item11 Version sync and practical Help topics in HELP.md",()=>{
 Assert(StudioDistribution.CurrentVersion=="3.5.5","Expected CurrentVersion 3.5.5");
 string helpPath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","..","docs","HELP.md"));
 string help=File.ReadAllText(helpPath);
 Assert(help.Contains("v3.5.5"),"HELP.md must reference v3.5.5");
 Assert(help.Contains("Как остановить меню")&&help.Contains("Как распознать китайский")&&help.Contains("Как освободить место")&&help.Contains("Какой способ перевода быстрее"),"HELP.md missing required practical topics");
});

Check("v3.3.8 Microsoft/Yandex HTTP providers, fallback mapping, and speed guidance",()=>{
 Assert(TranslatorService.IsDirectHttp("google-http")&&TranslatorService.IsDirectHttp("microsoft-http")&&TranslatorService.IsDirectHttp("yandex-http"),"All three HTTP providers must be recognized");
 Assert(!TranslatorService.IsDirectHttp("deepl")&&!TranslatorService.IsDirectHttp("microsoft-web"),"Non-HTTP providers must not be flagged as direct HTTP");
 Assert(TranslatorService.FallbackBackgroundProvider("microsoft-http")==FirefoxDesktopTranslator.MicrosoftWebProvider,"microsoft-http fallback must be microsoft-web");
 Assert(TranslatorService.FallbackBackgroundProvider("yandex-http")==FirefoxDesktopTranslator.YandexWebProvider,"yandex-http fallback must be yandex-web");
 Assert(TranslatorService.FallbackBackgroundProvider("google-http")==FirefoxDesktopTranslator.Provider,"google-http fallback must be google-firefox");
 Assert(TranslatorLanguages.SupportsDetection("microsoft-http")&&TranslatorLanguages.SupportsDetection("yandex-http"),"HTTP providers must support language detection");
 Assert(TranslatorLanguages.ProviderCode("microsoft-http","zh",true)=="zh-Hans","microsoft-http Chinese code must map to zh-Hans");
 foreach(var prov in new[]{"google-http","microsoft-http","yandex-http","deepl","opus","gemma","cloud-llm","local-llm"}) {
  var cap=TranslatorDiagnostics.DescribeCapabilities(new TranslatorPreferences{Provider=prov},(_,__)=>false);
  Assert(cap.Methods.Length>0,"Capabilities must list methods for "+prov);
  Assert(!string.IsNullOrWhiteSpace(TranslatorDiagnostics.SpeedSummary(prov)),"SpeedSummary missing for "+prov);
  var (heading,ranking)=TranslatorDiagnostics.SpeedGuide(prov);
  Assert(!string.IsNullOrWhiteSpace(heading)&&ranking.Length>0,"SpeedGuide missing for "+prov);
 }
 var msCap=TranslatorDiagnostics.DescribeCapabilities(new TranslatorPreferences{Provider="microsoft-http"},(_,__)=>false);
 Assert(msCap.Methods.Any(m=>m.StartsWith("HTTP + резерв"))&&!msCap.NeedsApiKey&&msCap.SupportsStyles,"microsoft-http must be keyless HTTP + reserve with 3 styles");
 Assert(TranslatorLanguages.SupportedTones("microsoft-http").Length==3,"microsoft-http must expose Neutral/Conversational/Business styles");
 var yaCap=TranslatorDiagnostics.DescribeCapabilities(new TranslatorPreferences{Provider="yandex-http"},(_,__)=>false);
 Assert(yaCap.Methods.Contains("HTTP + резерв")&&!yaCap.NeedsApiKey,"yandex-http must be keyless HTTP + reserve");
});

Check("v3.3.8 Python 3.12 x64 auto-discovery works without PATH",()=>{
 PythonRuntime.ClearCache();
 string py=PythonRuntime.FindPython312(bypassCache:true);
 Assert(!string.IsNullOrWhiteSpace(py)&&File.Exists(py),"FindPython312 should locate installed Python 3.12 x64 via Registry/LocalAppData");
 Assert(PythonRuntime.IsValidPython312X64(py),"Located Python must pass 3.12 x64 + venv validation");
 Assert(!PythonRuntime.IsValidPython312X64(@"C:\nonexistent-python-312.exe"),"Invalid path must fail validation");
});

Check("v3.3.9 Extended TranslatorChord, multiline speed summary, HelpExampleWindow, and ImageCropWindow",()=>{
 Assert(TranslatorChord.Parse("Ctrl + F2").ToString()=="Ctrl + F2","TranslatorChord must accept F-keys");
 Assert(TranslatorChord.Parse("Alt + 1").ToString()=="Alt + 1","TranslatorChord must accept digits");
 Assert(TranslatorChord.Parse("Ctrl + Shift + Space").ToString()=="Ctrl + Shift + Space","TranslatorChord must accept Space");
 string msSpeed=TranslatorDiagnostics.SpeedSummary("microsoft-http");
 Assert(msSpeed.Contains("\n2)")&&msSpeed.Contains("\n3)"),"SpeedSummary must put 1), 2), 3) on separate lines");
 string tmpDir=Path.Combine(Path.GetTempPath(),"orbinexis-crop-test-"+Guid.NewGuid().ToString("N")[..8]);
 Directory.CreateDirectory(tmpDir);
 try {
  // Create a 120x80 source PNG and test non-locking crop + save + preferences persistence
  string srcPng=Path.Combine(tmpDir,"src.png");
  string dstPng=Path.Combine(tmpDir,"cropped.png");
  var wb=new System.Windows.Media.Imaging.WriteableBitmap(120,80,96,96,System.Windows.Media.PixelFormats.Bgra32,null);
  var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();
  enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(wb));
  using(var fs=File.Create(srcPng))enc.Save(fs);
  var res=ImageCropWindow.CropAndSave(srcPng,new System.Windows.Int32Rect(10,15,60,40),dstPng,1920);
  Assert(res.Width==60&&res.Height==40&&File.Exists(dstPng),"CropAndSave must produce exact 60x40 PNG");
  File.Delete(srcPng); // verify source file was not locked
  string prefsFile=Path.Combine(tmpDir,"settings.json");
  var prefs=StudioPreferences.Load(prefsFile);
  prefs.UpdateBackground(dstPng,0.45);
  var reloaded=StudioPreferences.Load(prefsFile);
  Assert(reloaded.BackgroundImage==dstPng&&Math.Abs(reloaded.BackgroundOpacity-0.45)<0.01,"Studio background preferences must persist");
  reloaded.UpdateTranslator(reloaded.Translator with {OverlayBackgroundImage=dstPng,OverlayBackgroundOpacity=0.55});
  var reloaded2=StudioPreferences.Load(prefsFile);
  Assert(reloaded2.Translator.OverlayBackgroundImage==dstPng&&Math.Abs(reloaded2.Translator.OverlayBackgroundOpacity-0.55)<0.01,"Translator overlay background must persist");
  reloaded2.UpdateTranslator(reloaded2.Translator with {OverlayTheme="aurora",UseOverlayImage=false});
  Assert(TranslationCardTheme.Find("orbit").Id=="orbit"&&TranslationCardTheme.Find("orbit").Pattern is System.Windows.Media.DrawingBrush,"Keep the purple star field theme");
  var savedCard=StudioPreferences.Load(prefsFile).Translator;
  Assert(savedCard.OverlayTheme=="aurora"&&!savedCard.UseOverlayImage&&savedCard.OverlayBackgroundImage==dstPng,"Switching to a built-in theme must keep the personal image");
  var draft=ImageCropWindow.Crop(ImageCropWindow.LoadImageNoLock(dstPng),new Int32Rect(1,2,14,12),1280);
  Assert(draft.PixelWidth==14&&ImageCropWindow.LoadImageNoLock(dstPng).PixelWidth==60,"Draft crop modified saved background");
  reloaded2.UpdateBackground(imagePath:"");
  Assert(string.IsNullOrEmpty(StudioPreferences.Load(prefsFile).BackgroundImage),"Clearing Studio background must remove backgroundImage");
 } finally {
  try{Directory.Delete(tmpDir,true);}catch{}
 }
 Exception staEx=null;
 var th=new Thread(()=>{
  try {
   var demo=new HelpExampleWindow("Как изменить действие сектора?",null);
   demo.Show();
   demo.Close();
  } catch(Exception ex){staEx=ex;}
 });
 th.SetApartmentState(ApartmentState.STA);
 th.Start();th.Join();
 Assert(staEx==null,"HelpExampleWindow failed: "+staEx?.Message);
});

Check("Stage7.Item37 Multi-monitor negative coords, top/left taskbar, and mixed DPI clamping",()=>{
 // Left secondary monitor with negative X coordinates and left taskbar (48px), 150% DPI
 var leftWork=new PixelRect(-1872,40,0,1080);
 var anchor=new PixelRect(-1870,50,-1750,80);
 var placed=ScreenWorkArea.ClampPopup(leftWork,anchor,500,320,dpiScaleX:1.5,preferAbove:true);
 Assert(placed.X>=leftWork.Left&&placed.X+placed.Width<=leftWork.Right,"Popup X escaped negative-coord monitor work area");
 Assert(placed.Y>=leftWork.Top&&placed.Y+placed.Height<=leftWork.Bottom,"Popup Y escaped top taskbar work area");
 Assert(!placed.PlacedAbove,"When anchor is near top taskbar, popup should flip below");
 var dragged=ScreenWorkArea.ClampDragPosition(leftWork,-2200,-100,450,300);
 Assert(dragged.Left==leftWork.Left&&dragged.Top==leftWork.Top,"Dragged window must clamp inside negative monitor work area");
});

Check("Stage7.Item38 Diagnostics worker spike annotation and sanitized JSON report",()=>{
 string spikeOcr=DiagnosticsReport.DetectSpikeAnnotation(20,85,2,3,hasOcrWorker:true,hasBrowserWorker:false);
 Assert(spikeOcr!=null&&spikeOcr.Contains("OCR"),"Expected OCR spike annotation");
 string spikeBr=DiagnosticsReport.DetectSpikeAnnotation(20,120,2,3,hasOcrWorker:false,hasBrowserWorker:true);
 Assert(spikeBr!=null&&spikeBr.Contains("браузер"),"Expected browser spike annotation");
 var snap=new DiagnosticsSnapshot(DateTime.UtcNow,"3.3.7",4.2,115.5,18.7,210.4,3,70.1,15.2,30.2,
  ["12:00:01 Перевод: Секретный текст","12:00:02 Проверка «личная фраза»"]);
 string json=DiagnosticsReport.FormatSanitizedJson(snap);
 Assert(!json.Contains("Секретный текст")&&!json.Contains("личная фраза"),"Sanitized diagnostics report must never leak translation/user text");
 Assert(json.Contains("peakCpuPercent")&&json.Contains("peakRamMiB"),"Report must include session peaks");
});

Check("v3.4.0 3x3 trigger/selection modes, direct profile trigger, and legacy fallback",()=>{
 var legacyClick=new JsonObject{["submenuMode"]=4};
 Assert(ProfileRules.ReadTriggerMode(legacyClick)=="oneshot"&&ProfileRules.ReadSelectionMode(legacyClick)=="click","Legacy submenuMode 4 must map to oneshot+click");
 var legacyHold=new JsonObject{["submenuMode"]=1};
 Assert(ProfileRules.ReadTriggerMode(legacyHold)=="hold"&&ProfileRules.ReadSelectionMode(legacyHold)=="hover","Legacy submenuMode 1 must map to hold+hover");
 var key=new JsonObject{["hotkey"]="^space",["enable"]=true,["pieMenus"]=new JsonArray()};
 ProfileRules.WriteActivationModes(key,"toggle","hoverFurther");
 Assert(ProfileRules.ReadTriggerMode(key["activationMode"])=="toggle"&&ProfileRules.ReadSelectionMode(key["activationMode"])=="hoverFurther","Modern triggerMode/selectionMode must round-trip");
 Assert(key["activationMode"]["submenuMode"].GetValue<int>()==4,"hoverFurther must keep valid legacy submenuMode");
 var doc=new JsonObject{["appProfiles"]=new JsonArray{new JsonObject{
  ["name"]="Default Profile",["enable"]=true,["ahkHandles"]=new JsonArray("ahk_group regApps"),
  ["pieKeys"]=new JsonArray{key.DeepClone()},
  ["studioProfile"]=new JsonObject{["id"]="p1",["profileTriggerKey"]="!F9",["profileTriggerMode"]="hold"}
 }}};
 var profiles=doc["appProfiles"].AsArray();
 var mat=ProfileRules.Materialize(doc);
 Assert(mat["appProfiles"][0]["studioProfile"]["profileTriggerKey"].ToString()=="!f9"&&mat["appProfiles"][0]["studioProfile"]["profileTriggerMode"].ToString()=="hold","Materialize must normalize profileTriggerKey and preserve hold mode");
 var p2=(JsonObject)profiles[0].DeepClone();
 p2["name"]="Second";
 p2["studioProfile"]["id"]="p2";
 profiles.Add(p2);
 var conflicts=ProfileRules.Conflicts(doc);
 Assert(conflicts.Any(c=>c.Contains("клавиша вызова профиля")),"Duplicate profileTriggerKey across profiles must report a conflict");
});

Check("v3.5.5 Kando importer, screenArea condition, dynamic variables, Kando presets, and 3 interfaces",()=>{
 // K1: KandoImporter shortcut conversion & full menu/submenu/condition import
 Assert(KandoImporter.ConvertShortcut("Control+Space")=="^space","Control+Space must normalize to ^space");
 Assert(KandoImporter.ConvertShortcut("Alt+Shift+Q")=="!+q","Alt+Shift+Q must normalize to !+q");
 string tmp=Path.Combine(Path.GetTempPath(),"orbinexis-v355-"+Guid.NewGuid().ToString("N"));
 Directory.CreateDirectory(tmp);
 try {
  string kandoFile=Path.Combine(tmp,"menus.json");
  File.WriteAllText(kandoFile,"""
  {
   "version": "3.0.1",
   "menus": [
    {
     "root": {
      "type": "submenu",
      "name": "Browser Ring",
      "children": [
       {"type": "uri", "name": "Search", "data": {"uri": "https://example.com/?app={{app_name}}"}},
       {"type": "text", "name": "Coords", "data": {"text": "{{pointer_x}},{{pointer_y}}"}, "angle": 90},
       {"type": "submenu", "name": "Nested", "children": [
        {"type": "hotkey", "name": "Close Tab", "data": {"hotkey": "Control+W"}}
       ]}
      ]
     },
     "shortcut": "Alt+Q",
     "centered": true,
     "hoverMode": true,
     "conditions": {"appName": "firefox", "windowName": "Mozilla", "screenArea": {"xMin": 0, "yMin": 0, "xMax": 960, "yMax": 1080}}
    }
   ]
  }
  """);
  var proj=KandoImporter.CreateProjectFromKando(kandoFile,Path.Combine(tmp,"Projects"));
  var profs=SettingsDocument.Array(proj.Settings,"appProfiles");
  Assert(profs.Count==2&&profs[1]["name"].ToString().Contains("Browser Ring"),"Kando conditional menu must create dedicated profile");
  var impKey=profs[1]["pieKeys"][0].AsObject();
  Assert(impKey["hotkey"].ToString()=="!q"&&ProfileRules.ReadSelectionMode(impKey["activationMode"])=="hover","Imported hotkey and hoverMode mismatch");
  Assert(SettingsDocument.Array(impKey,"pieMenus").Count==2,"Nested Kando submenu must be imported as second pieMenu");

  // K4: screenArea condition validation and match
  var areaCond=new JsonObject{["kind"]="screenArea",["value"]="0,0,960,1080"};
  ConditionRules.Validate(areaCond);
  ProfileRules.ValidateCondition(areaCond);
  Assert(ConditionRules.Match(areaCond,new ConditionContext(PointerX:400,PointerY:500)),"Point inside screenArea must match");
  Assert(!ConditionRules.Match(areaCond,new ConditionContext(PointerX:1200,PointerY:500)),"Point outside screenArea must not match");

  // K6: Dynamic context variables in SnippetPreview
  string rendered=SnippetPreview.Render("{{app_name}} | {{window_name}} @ {{pointer_x}},{{pointer_y}}",
   new SnippetSampleValues(new DateTime(2026,12,29,12,0,0),"clip","firefox.exe","Docs",320,240));
  Assert(rendered=="firefox.exe | Docs @ 320,240","Dynamic context variables mismatch: "+rendered);

  // K8: Kando-inspired menu appearance presets
  foreach(string pal in new[]{"clean-circle","neon-lights","purity","rainbow-labels"}) {
   var sCopy=(JsonObject)proj.Settings.DeepClone();
   sCopy["global"]["modernAppearance"]=new JsonObject{["palette"]=pal};
   MenuAppearance.Validate(sCopy);
   var resolved=MenuAppearance.Resolve(sCopy,profs[1]["pieKeys"][0]["pieMenus"][0].AsObject());
   Assert(MenuAppearance.Color(resolved.Accent)&&MenuAppearance.Color(resolved.Background),$"Preset {pal} failed to resolve");
  }

  // Stage 4 & 5 + Impeccable Refactor: Strict interface isolation, real Runtime preview in Kando, and 3D Tutorial!
  impKey["name"]="Браузер";
  profs[1]["name"]="Работа";
  int labelIndex=0;
  foreach(var item in impKey["pieMenus"][0]["functions"].AsArray().Skip(1))item["label"]=new[]{"Поиск","Координаты","Вкладки"}[labelIndex++];
  proj.Save();
  byte[] beforeBytes=File.ReadAllBytes(proj.FilePath);
  string shotDir=Path.GetFullPath(Path.Combine("verification","alt-interfaces"));
  Directory.CreateDirectory(shotDir);
  Exception uiEx=null;
  var th=new Thread(()=>{
   try {
    static void Pump(System.Windows.Threading.Dispatcher d,int ms=80) {
     var frame=new System.Windows.Threading.DispatcherFrame();
     var t=new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(ms),System.Windows.Threading.DispatcherPriority.Background,(_,__)=>{frame.Continue=false;},d);
     t.Start();
     System.Windows.Threading.Dispatcher.PushFrame(frame);
     t.Stop();
    }
    static void SaveShot(System.Windows.Window w,string file) {
     w.UpdateLayout();Pump(w.Dispatcher,110);
     int pw=Math.Max(1,(int)Math.Round(w.ActualWidth)),ph=Math.Max(1,(int)Math.Round(w.ActualHeight));
     var rtb=new System.Windows.Media.Imaging.RenderTargetBitmap(pw,ph,96,96,System.Windows.Media.PixelFormats.Pbgra32);
     rtb.Render(w);
     var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();
     enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
     using var fs=File.Create(file);enc.Save(fs);
    }
    static IEnumerable<System.Windows.DependencyObject> WalkVisual(System.Windows.DependencyObject root) {
     if(root==null)yield break;
     yield return root;
     int n=System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
     for(int i=0;i<n;i++)foreach(var c in WalkVisual(System.Windows.Media.VisualTreeHelper.GetChild(root,i)))yield return c;
    }


    var win=new StudioWindow{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,Width=1280,Height=800,WindowStartupLocation=System.Windows.WindowStartupLocation.Manual,Left=40,Top=40};
    win.Show();
    typeof(StudioWindow).GetMethod("Load",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(win,[proj,true]);
    Pump(win.Dispatcher,90);

    void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    IEnumerable<T> Visible<T>(DependencyObject root) where T:FrameworkElement=>WalkVisual(root).OfType<T>().Where(v=>v.IsVisible);
    Button Find(DependencyObject root,string title)=>Visible<Button>(root).First(b=>AutomationProperties.GetName(b)==title||b.Content as string==title);
    void AfterOpen(Action inspect) {
     win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
      try{Pump(win.Dispatcher,180);Assert(win.ModalHost.IsBlurred&&win.ModalHost.Depth==1,"Expected one blurred modal");inspect();}
      catch(Exception error){uiEx=error;}
      finally{if(win.ModalHost.Depth>0)win.ModalHost.CloseTop();}
     }));
    }
    void Unchanged()=>Assert(File.ReadAllBytes(proj.FilePath).SequenceEqual(beforeBytes),"Interface switch wrote studio.json");
    foreach(var (width,height) in new[]{(1280,800),(900,640),(680,460)}) {
     win.Width=width;win.Height=height;
     foreach(string mode in new[]{"kando","autohotpie"}) {
      bool kando=mode=="kando";
      win.ApplyInterfaceMode(mode);Pump(win.Dispatcher,140);Unchanged();
      FrameworkElement shell=kando?Visible<KandoShellView>(win).Single():Visible<AutoHotPieShellView>(win).Single();
      void Shot(string screen) {
       Pump(win.Dispatcher,120);
       Assert(win.CurrentInterfaceMode==mode&&shell.IsVisible,mode+" lost while showing "+screen);
       Assert(Math.Round(win.ActualWidth)==width&&Math.Round(win.ActualHeight)==height,"Unexpected window size");
       SaveShot(win,Path.Combine(shotDir,$"{mode}-{screen}-{width}x{height}.png"));
      }
      if(!kando){
       Visible<ComboBox>(shell).Single(c=>AutomationProperties.GetName(c)=="Выбор профиля").SelectedIndex=1;
       Pump(win.Dispatcher);Shot("profiles");
       var advanced=Visible<Expander>(shell).First(c=>AutomationProperties.GetName(c)=="Дополнительные настройки профиля");
       advanced.IsExpanded=true;Shot("advanced");advanced.IsExpanded=false;
       Click(Find(shell,"Редактировать"));Pump(win.Dispatcher);
      }
      var preview=Visible<MenuTestPreview>(shell).Single();
      Assert(preview.ActualWidth>160&&preview.ActualHeight>90&&Visible<Button>(preview).Any(b=>b.Tag is int),mode+" real preview missing");
      Shot("editor");
      if(kando&&width==1280) {
       int visibleWindows=PresentationSource.CurrentSources.OfType<PresentationSource>().Count(s=>s.RootVisual is Window{IsVisible:true});
       void CheckOverlay(string control,string title) {
        AfterOpen(()=>{
         Assert(win.ModalHost.TopTitle.Contains(title)&&win.CurrentInterfaceMode==mode,"Wrong dialog for "+control);
         Assert(PresentationSource.CurrentSources.OfType<PresentationSource>().Count(s=>s.RootVisual is Window{IsVisible:true})==visibleWindows,"A separate window appeared");
        });
        Click(Find(shell,control));
        if(uiEx!=null)throw uiEx;
       }
       CheckOverlay("Импорт Kando menus.json","Импорт");
       CheckOverlay("Темы меню","Оформление");
       CheckOverlay("Условия и профили приложений…","Профил");
       Click(Find(shell,"Скрыть или показать панель коллекций"));Pump(win.Dispatcher,260);
       double wide=preview.ActualWidth;
       Click(Find(shell,"Скрыть или показать панель коллекций"));Pump(win.Dispatcher,260);
       Assert(wide>preview.ActualWidth+180,"Sidebar did not collapse");
       Click(Find(shell,"Режим живого теста Runtime"));
       Assert(!preview.EditorSelectionMode,"Live preview did not start");
       Click(Find(shell,"Режим редактирования на холсте Runtime"));
       Click(Visible<Button>(preview).First(b=>b.Tag is 3));Pump(win.Dispatcher);
       Click(Find(shell,"Открыть подменю"));Pump(win.Dispatcher);
       Assert(Visible<TextBlock>(shell).Any(t=>t.Text.Contains("Браузер  ›  Вкладки")),"Missing submenu breadcrumb");
       Click(Find(shell,"Назад к родительскому меню"));Pump(win.Dispatcher);
       Assert(Visible<Button>(preview).Count(b=>b.Tag is int)==3,"Parent not restored");
       Click(Visible<Button>(preview).First(b=>b.Tag is 1));Pump(win.Dispatcher);
       CheckOverlay("Выбрать иконку сектора","Библиотека");
       Unchanged();
      }
      if(kando){
       Click(Visible<Button>(preview).First(b=>b.Tag is 1));
       Shot("sector");
       Click(Find(shell,"Свойства меню"));
      } else {
       var tabs=Visible<TabControl>(shell).Single();
       Assert(tabs.Items.Count==3,"Expected three Classic tabs");
       tabs.SelectedIndex=1;Shot("appearance");
       tabs.SelectedIndex=2;Shot("launch");
       tabs.SelectedIndex=0;
      }
      AfterOpen(()=>{
       Assert(Visible<MenuTestPreview>(win.ModalHost.TopCard).Any(v=>v.ActualHeight>80),"No modal preview");
       Shot("test");
      });
      Click(Find(shell,kando?"Окно теста":"Тест меню"));
      if(uiEx!=null)throw uiEx;
      if(width==1280) {
       win.GuardStartup(["--settings"]);Pump(win.Dispatcher);
       shell=kando?Visible<KandoShellView>(win).Single():Visible<AutoHotPieShellView>(win).Single();
       Assert(win.CurrentInterfaceMode==mode&&Visible<TabControl>(shell).Any(),"Startup settings changed mode");
       win.GuardStartup(["--gestures"]);Pump(win.Dispatcher);
       shell=kando?Visible<KandoShellView>(win).Single():Visible<AutoHotPieShellView>(win).Single();
       Assert(win.CurrentInterfaceMode==mode&&Visible<TextBlock>(shell).Any(t=>t.Text=="Макросы"),"Startup gestures changed mode");
       win.GuardStartup(["--translator-settings"]);Pump(win.Dispatcher);
       shell=kando?Visible<KandoShellView>(win).Single():Visible<AutoHotPieShellView>(win).Single();
       Assert(win.CurrentInterfaceMode==mode&&Visible<CheckBox>(shell).Any(c=>AutomationProperties.GetName(c)=="Включить переводчик"),"Startup translator changed mode");
      }
      win.HandleForwardedActivation(["--translator-settings"]);Pump(win.Dispatcher);
      Assert(Visible<CheckBox>(shell).Any(c=>AutomationProperties.GetName(c)=="Включить переводчик"),"Missing translator power");
      Shot("translator");
      win.HandleForwardedActivation(["--settings"]);Pump(win.Dispatcher);
      Assert(Visible<TabControl>(shell).Any(),"Missing settings tabs");
      Shot("settings");
      win.HandleForwardedActivation(["--gestures"]);Pump(win.Dispatcher);
      Assert(win.CurrentInterfaceMode==mode&&Visible<TextBlock>(shell).Any(t=>t.Text=="Макросы"),"Missing gestures");
      win.InvokeOpenTranslatorFromAlt();win.InvokeOpenSettingsFromAlt();Pump(win.Dispatcher);
      Assert(win.CurrentInterfaceMode==mode&&shell.IsVisible,"Direct command left active shell");
      if(kando)((KandoShellView)shell).OpenEditor();else ((AutoHotPieShellView)shell).OpenEditor();
      Pump(win.Dispatcher);
      if(!kando&&width==1280)Assert(Visible<ComboBox>(shell).Any(c=>AutomationProperties.GetName(c)=="Выбор профиля"),"Profile screen did not return");
      else Assert(Visible<MenuTestPreview>(shell).Any(),"Editor did not return");
      Unchanged();
     }
     win.ApplyInterfaceMode("orbinexis");Pump(win.Dispatcher);
     Assert(win.CurrentInterfaceMode=="orbinexis","Failed to return to Orbinexis Studio");Unchanged();
    }
    win.Width=1280;win.Height=800;
    win.ApplyInterfaceMode("kando");Pump(win.Dispatcher);
    var editor=Visible<KandoShellView>(win).Single();
    Click(Find(editor,"Добавить: Подменю"));Pump(win.Dispatcher);
    Assert(impKey["pieMenus"].AsArray().Count==3,"Missing submenu");
    SettingsDocument.Parse(proj.Envelope.ToJsonString());
    Click(Find(editor,"Отменить · Ctrl+Z"));Pump(win.Dispatcher);
    Assert(!win.IsDirty,"Undo add did not restore project");
    impKey=proj.Settings["appProfiles"][1]["pieKeys"][0].AsObject();
    var nameBox=Visible<TextBox>(Visible<KandoShellView>(win).Single()).First(b=>AutomationProperties.GetName(b)=="Название меню");
    nameBox.Text="Черновик";
    win.ApplyInterfaceMode("autohotpie");win.ApplyInterfaceMode("orbinexis");Pump(win.Dispatcher);
    Assert(win.IsDirty,"Draft lost");
    AfterOpen(()=>{
     SaveShot(win,Path.Combine(shotDir,"unsaved-1280x800.png"));
     Click(Find(win.ModalHost.TopCard,"Отмена"));
    });
    win.Close();
    if(uiEx!=null)throw uiEx;
    Assert(win.IsVisible&&win.IsDirty&&impKey["name"]?.ToString()=="Черновик","Cancel must keep the draft");Unchanged();
    win.InvokeUndoRedo(false);
    Assert(!win.IsDirty,"Undo draft must return to clean state");

    // 4. 3D Tutorial in blurred modal: capture Slide 1, Slide 6 (Selection modes), Slide 9 (3 Interfaces), and compact 900x640
    win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
     Assert(win.ModalHost.IsBlurred&&win.ModalHost.TopCard!=null,"3D tutorial must open inside blurred StudioModalHost");
     SaveShot(win,Path.Combine(shotDir,"tutorial-slide0-1280.png"));
     var nextBtn=WalkVisual(win.ModalHost.TopCard).OfType<System.Windows.Controls.Button>().FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Следующий слайд");
     Assert(nextBtn!=null,"Tutorial Next button must exist");
     for(int step=0;step<5;step++){nextBtn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Pump(win.Dispatcher,40);}
     SaveShot(win,Path.Combine(shotDir,"tutorial-slide5-1280.png"));
     for(int step=0;step<3;step++){nextBtn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Pump(win.Dispatcher,40);}
     SaveShot(win,Path.Combine(shotDir,"tutorial-slide8-1280.png"));
     win.Width=900;win.Height=640;win.UpdateLayout();Pump(win.Dispatcher,120);
     SaveShot(win,Path.Combine(shotDir,"tutorial-compact-900.png"));
     win.ModalHost.CloseTop(true);
    }));
    win.InvokeOpenTutorial();
    win.ApplyInterfaceMode("autohotpie");Pump(win.Dispatcher);
    var classic=Visible<AutoHotPieShellView>(win).Single();
    Visible<ComboBox>(classic).Single(c=>AutomationProperties.GetName(c)=="Выбор профиля").SelectedIndex=1;Pump(win.Dispatcher);
    Click(Find(classic,"Редактировать"));Pump(win.Dispatcher);
    Click(Find(classic,"Вниз"));Pump(win.Dispatcher);
    var editKey=win.ActiveDocument.Settings["appProfiles"][1]["pieKeys"][0];
    Assert(editKey["pieMenus"][0]["functions"][2]["label"].ToString()=="Поиск","Move lost the sector");
    var classicTabs=Visible<TabControl>(classic).Single();
    classicTabs.SelectedIndex=1;Pump(win.Dispatcher);
    Visible<Slider>(classic).First(s=>AutomationProperties.GetName(s)=="Толщина кольца").Value=13;
    Visible<TextBox>(classic).First(b=>AutomationProperties.GetName(b)=="Цвет: Фон").Text="#253038";
    var editedMenu=editKey["pieMenus"][0].AsObject();
    Assert(editedMenu["thickness"].GetValue<int>()==13&&MenuAppearance.Resolve(win.ActiveDocument.Settings,editedMenu).Background=="#253038","Appearance not reflected");
    classicTabs.SelectedIndex=2;Pump(win.Dispatcher);
    Visible<ComboBox>(classic).Single(b=>AutomationProperties.GetName(b)=="Выбор опций").SelectedValue="hoverFurther";
    Assert(editKey["activationMode"]["submenuMode"].GetValue<int>()==4,"Legacy submenu mode out of sync");
    SettingsDocument.Parse(win.ActiveDocument.Envelope.ToJsonString());
    var activeKey=win.ActiveDocument.Settings["appProfiles"][1]["pieKeys"][0];
    activeKey["name"]="Проверка отмены";win.InvokeMarkDirty();
    AfterOpen(()=>{SaveShot(win,Path.Combine(shotDir,"unsaved-900x640.png"));Click(Find(win.ModalHost.TopCard,"Не сохранять"));});
    win.Close();
    if(uiEx!=null)throw uiEx;
    Assert(!win.IsVisible,"Discard did not close the window");Unchanged();
    var saved=WorkspaceDocument.Open(proj.FilePath);
    var separate=Path.Combine(tmp,"save-test");Directory.CreateDirectory(separate);
    var saveFile=Path.Combine(separate,"studio.json");File.Copy(saved.FilePath,saveFile);
    win=new StudioWindow{ShowInTaskbar=false,ShowActivated=false};
    win.Show();
    typeof(StudioWindow).GetMethod("Load",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(win,[WorkspaceDocument.Open(saveFile),true]);
    win.ApplyInterfaceMode("kando");Pump(win.Dispatcher);
    win.ActiveDocument.Settings["appProfiles"][1]["pieKeys"][0]["name"]="Сохранено";win.InvokeMarkDirty();
    AfterOpen(()=>Click(Find(win.ModalHost.TopCard,"Сохранить")));
    win.Close();
    if(uiEx!=null)throw uiEx;
    Assert(!win.IsVisible&&WorkspaceDocument.Open(saveFile).Settings["appProfiles"][1]["pieKeys"][0]["name"]?.ToString()=="Сохранено","Save on close failed");
   } catch(Exception ex){uiEx=ex;}
  });
  th.SetApartmentState(ApartmentState.STA);
  th.Start();th.Join();
  Assert(uiEx==null,"Stage 4/5 UI verification failed: "+uiEx);
  Assert(File.ReadAllBytes(proj.FilePath).SequenceEqual(beforeBytes),"Switching between all 3 interfaces must NOT mutate studio.json on disk");
 } finally {
  try{Directory.Delete(tmp,true);}catch{}
 }
});

Directory.Delete(isolated,true);
Console.WriteLine($"\nStudioV337 total: {passed} passed, {failed} failed.");
return failed==0?0:1;
