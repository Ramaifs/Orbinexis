using System.IO;
using System.Text.Json.Nodes;
using System.Windows;

namespace Studio;

public sealed partial class StudioWindow {
 bool actionRunning;
 CancellationTokenSource actionCancellation;
 void ActivateSector(Sector sector) {
  if(menus.Current==null||!sectors.Items.Contains(sector))return;
  if(sector.Index==0&&menus.CanReturn){menus.ReturnToParent();return;}
  if(sector.Node["enabled"]?.ToString()=="false"||sector.Node["visible"]?.ToString()=="false"){status.Text="Сектор недоступен.";return;}
  var code=sector.Node["function"]?.ToString();
  if(code=="submenu") {
   if(sector.Node["params"]?["pieMenuNumber"] is JsonValue value&&value.TryGetValue<int>(out int target))
    menus.Follow(target,sector.Index,previewZoom,sectorInspectorScroll?.VerticalOffset??0);
   return;
  }
  ExecuteAction(sector.Node,sector.Name);
 }
 async void ExecuteAction(JsonObject definition,string name) {
  var code=definition["function"]?.ToString();
  if(definition["enabled"]?.ToString()=="false"||definition["visible"]?.ToString()=="false"){status.Text="Сектор недоступен.";return;}
  if(code is null or "none" or "submenu"||actionRunning)return;
  if(execute.IsChecked!=true){status.Text="Включите «Выполнять встроенные команды» в настройках.";return;}
  string temporary=null;
  bool hidWindow=false;
  actionRunning=true;
  using var cancellation=new CancellationTokenSource();
  actionCancellation=cancellation;
  try {
   var settings=(JsonObject)document.Settings.DeepClone();
   settings["appProfiles"]=new JsonArray(new JsonObject{["name"]="Разовая команда",["enable"]=false,
    ["ahkHandles"]=new JsonArray("ahk_group regApps"),["pieKeys"]=new JsonArray()});
   var parameters=definition["params"].AsObject();
   var chain=AutomationModel.Create(name);
   var nodes=SettingsDocument.Array(chain,"nodes");
   var step=AutomationModel.Node("Action",100,170);
   step["action"]=code;step["params"]=parameters.DeepClone();
   step["next"]=nodes[1]["id"].ToString();
   nodes[0]["next"]=step["id"].ToString();nodes.Insert(1,step);
   var chains=AutomationModel.Chains(settings);
   var needed=MenuPackage.ReferencedChains(new[]{definition},chains);
   int runTimeout=Math.Clamp(needed.Select(node=>node["timeoutMs"]?.GetValue<int>()??30000).Append(30000).Max()+2000,30000,600000);
   chain["timeoutMs"]=runTimeout;
   needed.Add(chain);
   settings["global"]["studioAutomation"]=new JsonObject{["version"]=1,["chains"]=needed};
   string chainId=chain["id"].ToString();
   var approvals=new Dictionary<string,string>(scriptApprovals);
   temporary=Path.Combine(Path.GetTempPath(),"AutoHotPie-command-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(temporary);
   string path=Path.Combine(temporary,"action.json");
   WorkspaceDocument.WriteAtomic(path,settings);
   status.Text="Выполняется: "+name;
   WindowState oldState=WindowState;
   if(IsActive){WindowState=WindowState.Minimized;hidWindow=true;}
   try {
    string result=await Task.Run(()=>{
     var copy=WorkspaceDocument.Import(path,temporary);
     using var session=new RuntimeSession();
     try {
      session.Start(copy,true,null,approvals);session.RunChain(chainId);
      var timeout=DateTime.UtcNow.AddMilliseconds(runTimeout+4000);
      while(DateTime.UtcNow<timeout&&!cancellation.IsCancellationRequested) {
       var log=JsonNode.Parse(session.ChainLog());
       if(log?["status"] is JsonValue state&&log["running"]?.ToString() is "0" or "false")
        return state.ToString();
       Thread.Sleep(45);
      }
      session.CancelChain();
      if(cancellation.IsCancellationRequested)return "cancelled";
      throw new TimeoutException("Время выполнения команды истекло.");
     } finally {session.Stop();}
    });
    status.Text=result=="success"?"Команда выполнена.":"Результат команды: "+result;
   } finally {
    if(hidWindow&&IsLoaded)WindowState=oldState;
   }
  } catch(Exception error){status.Text="Команда не выполнена: "+error.GetBaseException().Message;}
  finally {
   actionRunning=false;actionCancellation=null;
   if(temporary!=null)try{Directory.Delete(temporary,true);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
}
