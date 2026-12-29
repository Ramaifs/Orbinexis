using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
namespace Studio;

public sealed partial class StudioWindow {
 static bool UsesActionDialog(string code)=>AutomationModel.ExtraActions.Contains(code)||code is "mouseClick" or "menuSelect" or "repeatLastFunction";
 readonly Dictionary<string,string> scriptApprovals=new(StringComparer.OrdinalIgnoreCase);
 readonly Button automationActionButton=new(){Content="Настроить действие…",Margin=new Thickness(0,8,0,0)};
 readonly TextBlock automationSummary=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)};
 void RecordMacro() {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  if(AutomationModel.Chains(document.Settings).Count>=128)throw new InvalidOperationException("Достигнут лимит в 128 цепочек.");
  var dialog=new MacroWindow{Owner=this};
  if(StudioModalHost.Show(this,dialog)!=true)return;
  EndTextEdit();document.Settings["global"]["studioAutomation"]??=new JsonObject{["version"]=1,["chains"]=new JsonArray()};
  AutomationModel.Chains(document.Settings).Add(dialog.Result);MarkDirty();
  status.Text="Макрос сохранён как цепочка. Его можно назначить сектору или найти через поиск команд.";
  Navigate(StudioPage.Macros);
 }
 void EditChains(){if(document==null)throw new InvalidOperationException("Откройте проект.");var dialog=new ChainWindow(document.Settings,scriptApprovals,runtime){Owner=this};if(StudioModalHost.Show(this,dialog)!=true)return;EndTextEdit();document.Settings["global"]["studioAutomation"]=dialog.Result["global"]["studioAutomation"]?.DeepClone();scriptApprovals.Clear();foreach(var pair in dialog.Approvals)scriptApprovals[pair.Key]=pair.Value;Load(document,false);MarkDirty();status.Text="Цепочки применены. Сохраните проект и перезапустите меню.";}
 void OpenChainsWorkspace(string requestedChainId) {
  var editor=new ChainWindow(document.Settings,scriptApprovals,runtime){Owner=this};
  editor.MacroNavigationRequested=tab=>{macroTabIndex=tab=="gestures"?1:0;Navigate(StudioPage.Macros);};
  if((requestedChainId??pendingMacroId) is string id)editor.SelectChain(id);
  bool test=pendingMacroTest;pendingMacroId=null;pendingMacroTest=false;
  editor.JumpToUsage=(p,k,m,f)=>Guard(()=>{
   var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
   if(p<0||p>=profiles.Count)return;
   var keys=SettingsDocument.Array(profiles[p],"pieKeys");
   if(k<0||k>=keys.Count)return;
   Navigate(StudioPage.Menus);
   menus.Open(keys[k].AsObject(),m);
   if(f>=0&&f<sectors.Items.Count)sectors.SelectedIndex=f;
  });
  PresentWorkspace(editor,()=>{
   scriptApprovals.Clear();foreach(var pair in editor.Approvals)scriptApprovals[pair.Key]=pair.Value;
   var global=document.Settings["global"].AsObject();
   var automation=editor.WorkspaceAutomation();
   if(!JsonNode.DeepEquals(global["studioAutomation"],automation)) {
    EndTextEdit();
    if(automation==null)global.Remove("studioAutomation");
    else global["studioAutomation"]=automation.DeepClone();
    Load(document,false);MarkDirty();
   }
   RememberRecent(StudioPage.Chains,AutomationModel.Chains(document.Settings).FirstOrDefault(chain=>chain["id"]?.ToString()==editor.SelectedChainId));
  });
  if(test)Dispatcher.BeginInvoke(new Action(()=>Guard(editor.TestSelectedChain)));
 }
 void OpenProfilesWorkspace(int index) {
  var editor=new ProfileWindow(document.Settings,runtime,index,System.IO.Path.GetDirectoryName(document.FilePath)){Owner=this};
  PresentWorkspace(editor,()=>{
   if(editor.ChangedFrom(document.Settings)) {
    EndTextEdit();editor.ApplyTo(document.Settings);Load(document,false);MarkDirty();
   }
   RememberRecent(StudioPage.Profiles,SettingsDocument.Array(document.Settings,"appProfiles").ElementAtOrDefault(editor.SelectedProfileIndex));
  });
 }
 void EditAutomationAction(){if(document==null||sectors.SelectedItem is not Sector selected)return;var dialog=new AutomationActionWindow(document.Settings,scriptApprovals,selected.Node){Owner=this};if(StudioModalHost.Show(this,dialog)!=true)return;Edit(_=>{selected.Node["function"]=dialog.Result["function"]?.DeepClone();selected.Node["params"]=dialog.Result["params"]?.DeepClone();});}
 void ConfigureAutomationEditor(string code,JsonObject parameters){bool advanced=UsesActionDialog(code);automationActionButton.Visibility=advanced?Visibility.Visible:Visibility.Collapsed;automationSummary.Visibility=advanced?Visibility.Visible:Visibility.Collapsed;if(!advanced)return;argument.Visibility=Visibility.Collapsed;automationSummary.Text=code switch{"chain"=>"Цепочка: "+(AutomationModel.Chains(document.Settings).FirstOrDefault(c=>c["id"]?.ToString()==parameters["chainId"]?.ToString())?["name"]?.ToString()??"не выбрана"),"conditional"=>ConditionRules.Describe(parameters["when"]),"runScript"=>"Скрипт: "+parameters["filePath"],_=>""};}
}
