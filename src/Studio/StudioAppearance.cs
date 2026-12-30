using System.IO;
using System.Text.Json.Nodes;

namespace Studio;

public sealed partial class StudioWindow {
 void EditAppearance()=>OpenAppearance(MenuAppearanceWindow.Scope.Project,0);
 void EditMenuAppearance()=>OpenAppearance(MenuAppearanceWindow.Scope.Menu,0);
 void OpenAppearance(MenuAppearanceWindow.Scope scope,int initialTab=0,MenuChoice choice=null) {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  EndTextEdit();
  var selected=choice??menus.Current;
  var profiles=SettingsDocument.Array(document.Settings,"appProfiles");
  var owner=selected?.Key?.Parent?.Parent;
  int index=owner==null?0:Math.Max(0,profiles.IndexOf(owner));
  var dialog=new MenuAppearanceWindow(document.Settings,Path.GetDirectoryName(document.FilePath),scope,index,selected,initialTab){Owner=this};
  if(StudioModalHost.Show(this,dialog)!=true||!dialog.Changed)return;
  MarkDirty();RefreshSectorInspectorMeta();DrawPreview();RefreshStudioSettings();
  status.Text="Оформление применено к черновику. Сохраните проект и перезапустите меню.";
 }
 void EditSectorIcon(){if(document==null||sectors.SelectedItem is not Sector selected)return;ShowIconLibrary(selected);}
 sealed record AppearanceChoice(string Code,string Name);
}
