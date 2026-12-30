using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Studio;

public sealed partial class StudioWindow {
 static JsonArray Plugins(JsonObject settings)=>settings["global"]?["studioPlugins"] as JsonArray??new JsonArray();
 static (JsonObject Manifest,string Hash) ReadPlugin(string path,JsonObject settings) {
  if(!File.Exists(path)||new FileInfo(path).Length>128*1024)throw new InvalidDataException("Манифест плагина должен быть файлом JSON до 128 КиБ.");
  byte[] bytes=File.ReadAllBytes(path);
  using var reader=new StreamReader(new MemoryStream(bytes));
  var plugin=JsonNode.Parse(reader.ReadToEnd()) as JsonObject??throw new InvalidDataException("Некорректный манифест.");
  if(plugin["format"]?.ToString()!="AutoHotPie.Plugin"||plugin["version"]?.ToString()!="1"||
     string.IsNullOrWhiteSpace(plugin["name"]?.ToString())||plugin["name"].ToString().Length>120)
   throw new InvalidDataException("Поддерживается AutoHotPie.Plugin версии 1 с названием.");
  var commands=SettingsDocument.Array(plugin,"commands");
  if(commands.Count is <1 or >64)throw new InvalidDataException("Плагин должен содержать от 1 до 64 команд.");
  var chainIds=AutomationModel.Chains(settings).Select(chain=>chain["id"].ToString()).ToHashSet();
  foreach(var command in commands) {
   string label=command["label"]?.ToString(),code=command["function"]?.ToString();
   if(string.IsNullOrWhiteSpace(label)||label.Length>120||code==null||!ActionParameters.Supported.Contains(code)||code is "submenu" or "macroInput")
    throw new InvalidDataException("Некорректная команда плагина.");
   var parameters=command["params"] as JsonObject??throw new InvalidDataException("У команды отсутствуют параметры.");
   AutomationModel.ValidateAction(code,parameters,chainIds);
  }
  return (plugin,Convert.ToHexString(SHA256.HashData(bytes)));
 }
 void AddPluginCommands(List<CatalogEntry> results) {
  var errors=new List<string>();
  foreach(var entry in Plugins(document.Settings).Where(p=>p["enabled"]?.ToString()=="true")) {
   try {
    var plugin=ReadPlugin(entry["path"].ToString(),document.Settings);
    if(plugin.Hash!=entry["hash"]?.ToString())throw new InvalidDataException("Файл изменился. Подтвердите его в настройках плагинов.");
    foreach(JsonObject command in SettingsDocument.Array(plugin.Manifest,"commands")) {
     var copy=(JsonObject)command.DeepClone();
     string name=copy["label"].ToString();
     results.Add(new(name,"Плагин · "+entry["name"],null,()=>ExecuteAction(copy,name)));
    }
   }catch(Exception error){errors.Add(entry["name"]+": "+error.Message);}
  }
  if(errors.Count>0)status.Text=string.Join(" | ",errors);
 }
 void EditPlugins() {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  var plugins=(JsonArray)Plugins(document.Settings).DeepClone();
  var dialog=CatalogWindow("Плагины",680,450);StudioTheme.Apply(dialog);
  var panel=new DockPanel{Margin=new Thickness(16)};dialog.Content=panel;
  var message=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
  DockPanel.SetDock(message,Dock.Bottom);panel.Children.Add(message);
  var controls=new WrapPanel{Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(controls,Dock.Bottom);panel.Children.Add(controls);
  var list=new ListBox{DisplayMemberPath="Display"};panel.Children.Add(list);
  void Refresh(int i) {
   list.ItemsSource=plugins.Select(p=>new PluginEntry(p,p["name"]+" · "+(p["enabled"]?.ToString()=="true"?"включён":"выключен"))).ToList();
   list.SelectedIndex=Math.Clamp(i,-1,list.Items.Count-1);
  }
  void Try(Action action){try{action();}catch(Exception error){message.Text=error.Message;}}
  Command(controls,"Добавить манифест…",()=>Try(()=>{
   var picker=new OpenFileDialog{Filter="Манифест плагина|*.json"};
   if(StudioPathPicker.Pick(picker,dialog)!=true)return;
   if(plugins.Count>=32)throw new InvalidOperationException("Можно добавить до 32 плагинов.");
   if(plugins.Any(p=>string.Equals(p["path"]?.ToString(),picker.FileName,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Этот файл уже добавлен.");
   var manifest=ReadPlugin(picker.FileName,document.Settings);
   plugins.Add(new JsonObject{["name"]=manifest.Manifest["name"].ToString(),["path"]=picker.FileName,["enabled"]=false,["hash"]=manifest.Hash});
   Refresh(plugins.Count-1);
  }));
  Command(controls,"Включить / подтвердить",()=>Try(()=>{
   if(list.SelectedItem is not PluginEntry item)return;
   var plugin=ReadPlugin(item.Value["path"].ToString(),document.Settings);
   string body=string.Join("\n",SettingsDocument.Array(plugin.Manifest,"commands").Select(c=>c["label"]+" ("+c["function"]+")"));
   if(StudioModalHost.Confirm(this,"Команды плагина · включить?",body,"Включить","Отмена")!=MessageBoxResult.Yes)return;
   item.Value["enabled"]=true;item.Value["hash"]=plugin.Hash;Refresh(list.SelectedIndex);
  }));
  Command(controls,"Выключить",()=>{if(list.SelectedItem is PluginEntry item){item.Value["enabled"]=false;Refresh(list.SelectedIndex);}});
  Command(controls,"Удалить из списка",()=>{if(list.SelectedItem is PluginEntry item){plugins.Remove(item.Value);Refresh(0);}});
  Command(controls,"Сохранить",()=>{
   EndTextEdit();document.Settings["global"]["studioPlugins"]=plugins.DeepClone();MarkDirty();StudioModalHost.Close(dialog,true);
  });
  Refresh(0);StudioModalHost.Show(this,dialog);
 }
 sealed record PluginEntry(JsonNode Value,string Display);
}
