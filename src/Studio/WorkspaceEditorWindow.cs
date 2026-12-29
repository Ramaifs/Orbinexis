using System.Windows;

namespace Studio;

public class WorkspaceEditorWindow : Window {
 internal Action<bool> Completion {get;set;}
 internal Action ApplyPending {get;set;}
 protected Window DialogOwner=>Completion==null?this:Owner;
 public void Finish(bool accepted) {
  if(Completion!=null)Completion(accepted);
  else StudioModalHost.Close(this,accepted);
 }
 protected override void OnClosed(EventArgs e) {
  base.OnClosed(e);
  Completion=null;ApplyPending=null;Content=null;
  Resources.MergedDictionaries.Clear();Owner=null;
 }
}
