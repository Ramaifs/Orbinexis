using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Studio;

public sealed partial class StudioWindow {
 void SetSectorEnabled(bool enabled) {
  if(loading||sectors.SelectedItem is not Sector selected)return;
  EndTextEdit();selected.Node["enabled"]=enabled;MarkDirty();RefreshSectorInspectorMeta();DrawPreview();
 }
 readonly Slider directionHighlight=new(){Minimum=0,Maximum=40,TickFrequency=1,IsSnapToTickEnabled=true};
 readonly CheckBox connectorVisible=new(){Content="Линия выбора"};
 readonly CheckBox connectorGlow=new(){Content="Мягкое свечение линии"};
 readonly TextBlock highlightValue=new(){HorizontalAlignment=HorizontalAlignment.Right};
 bool syncingPreviewStyle;

 void BuildPreviewStyle(Panel panel) {
  var heading=new DockPanel{Margin=new Thickness(0,0,0,6)};
  DockPanel.SetDock(highlightValue,Dock.Right);
  heading.Children.Add(highlightValue);
  var caption=new TextBlock{Text="Выделение направления",TextWrapping=TextWrapping.Wrap};
  heading.Children.Add(caption);
  panel.Children.Add(heading);
  AutomationProperties.SetLabeledBy(directionHighlight,caption);
  panel.Children.Add(directionHighlight);
  panel.Children.Add(connectorVisible);
  panel.Children.Add(connectorGlow);
  directionHighlight.AddHandler(Thumb.DragStartedEvent,new DragStartedEventHandler((_,_)=>BeginTextEdit()));
  directionHighlight.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((_,_)=>EndTextEdit()));
  directionHighlight.ValueChanged+=(_,_)=>SetPreviewStyle("highlightPercent",(int)directionHighlight.Value);
  connectorVisible.Checked+=(_,_)=>SetPreviewStyle("lineEnabled",true);
  connectorVisible.Unchecked+=(_,_)=>SetPreviewStyle("lineEnabled",false);
  connectorGlow.Checked+=(_,_)=>SetPreviewStyle("lineGlow",true);
  connectorGlow.Unchecked+=(_,_)=>SetPreviewStyle("lineGlow",false);
  RefreshPreviewStyle();
 }

 void RefreshPreviewStyle() {
  syncingPreviewStyle=true;
  try {
   bool available=document!=null&&menus.Current!=null;
   directionHighlight.IsEnabled=connectorVisible.IsEnabled=connectorGlow.IsEnabled=available;
   if(!available)return;
   var colors=MenuAppearance.Resolve(document.Settings,menus.Current.Menu);
   directionHighlight.Value=Math.Round(colors.HighlightPercent);
   highlightValue.Text=$"{colors.HighlightPercent:0}%";
   connectorVisible.IsChecked=colors.LineEnabled;
   connectorGlow.IsChecked=colors.LineGlow;
   RefreshStudioSettings();
  } finally {syncingPreviewStyle=false;}
 }

 void SetPreviewStyle(string key,JsonNode value) {
  if(syncingPreviewStyle||loading||menus.Current is not MenuChoice selected)return;
  if(selected.Menu["studioStyle"] is not JsonObject style) {
   style=new JsonObject();
   selected.Menu["studioStyle"]=style;
  }
  if(JsonNode.DeepEquals(style[key],value))return;
  style[key]=value;
  MarkDirty();
  DrawPreview();
 }
}
