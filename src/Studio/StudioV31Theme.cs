using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;
public static class StudioV31Theme {
 public static readonly DependencyProperty HintProperty=DependencyProperty.RegisterAttached("Hint",typeof(string),typeof(StudioV31Theme),new FrameworkPropertyMetadata(null));
 public static string GetHint(DependencyObject control)=>(string)control.GetValue(HintProperty);
 public static void SetHint(DependencyObject control,string value)=>control.SetValue(HintProperty,value);
 internal static FrameworkElement SearchField(TextBox input,string hint) {
  SetHint(input,hint);input.Padding=new Thickness(34,9,11,9);
  var grid=new Grid();grid.Children.Add(input);
  var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse("M10 3 A7 7 0 1 0 10 17 A7 7 0 1 0 10 3 M15 15 L21 21"),StrokeThickness=1.6,Width=17,Height=17,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(11,0,0,0),IsHitTestVisible=false};
  icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"OrbitMuted");grid.Children.Add(icon);return grid;
 }
 static readonly Lazy<ResourceDictionary> Current=new(()=>new ResourceDictionary{Source=new Uri("/Studio;component/StudioV31Theme.xaml",UriKind.Relative)});
 static readonly Lazy<ResourceDictionary> TranslatorLegacy=new(()=>{
  var legacy=new ResourceDictionary{Source=new Uri("/Studio;component/OrbinexisTheme.xaml",UriKind.Relative)};
  legacy[typeof(ScrollViewer)]=new Style(typeof(ScrollViewer));legacy[typeof(Expander)]=new Style(typeof(Expander));return legacy;
 });
 internal static void Apply(Window window) {
  if(window.GetType().Name.StartsWith("Translator",StringComparison.Ordinal))return;
  window.Resources.MergedDictionaries.Remove(Current.Value);window.Resources.MergedDictionaries.Add(Current.Value);
  window.FontFamily=new FontFamily("Segoe UI Variable Text");
  RefreshPalette(window);
 }
 internal static void RefreshPalette(Window window) {
  if(window.GetType().Name.StartsWith("Translator",StringComparison.Ordinal))return;
  var palette=StudioTheme.Palette;window.Resources["OrbitV31Link"]=StudioTheme.Brush(StudioColor.Contrast(palette.Accent,palette.Surface)>=4.5?palette.Accent:palette.Text);window.Resources["OrbitNavigationActiveBrush"]=new LinearGradientBrush(StudioColor.FromHex(StudioColor.Mix(palette.Surface,palette.Accent,.12)),StudioColor.FromHex(palette.Navigation),0);
 }
 internal static void PreserveTranslator(ContentControl host,bool translator) {
  if(translator) {
   if(!host.Resources.MergedDictionaries.Contains(TranslatorLegacy.Value))host.Resources.MergedDictionaries.Add(TranslatorLegacy.Value);
   host.FontFamily=new FontFamily("Segoe UI");
  } else {
   host.Resources.MergedDictionaries.Remove(TranslatorLegacy.Value);host.ClearValue(Control.FontFamilyProperty);
  }
 }
 internal static void AlignWorkspaceHeader(FrameworkElement content) {
  content.Margin=new Thickness(0);
  if(content is not DockPanel dock)return;
  foreach(var child in dock.Children.OfType<FrameworkElement>().ToArray()) {
   if(DockPanel.GetDock(child)!=Dock.Top)continue;
   bool heading=child is TextBlock text&&text.FontSize>=23||FindHeading(child);
   if(!heading)continue;
   int index=dock.Children.IndexOf(child);dock.Children.Remove(child);child.Margin=new Thickness(0);child.VerticalAlignment=VerticalAlignment.Center;
   var frame=new Border{MinHeight=85,Child=child};DockPanel.SetDock(frame,Dock.Top);dock.Children.Insert(index,frame);break;
  }
 }
 static bool FindHeading(DependencyObject node) {
  foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) {
   if(child is TextBlock text&&text.FontSize>=23){text.FontSize=27;return true;}
   if(child is Panel or Border&&FindHeading(child))return true;
  }
  return false;
 }
 internal static FrameworkElement WorkspaceTabs(string active,Action<string> navigate) {
  var row=new WrapPanel();
  foreach(var tab in new[]{("records","Записи"),("gestures","Жесты"),("chains","Цепочки действий")}) {
   string id=tab.Item1;var button=new Button{Content=tab.Item2,CommandParameter=id,Tag=id==active?"Active":null,Margin=new Thickness(1),Padding=new Thickness(4,16,4,16)};
   button.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPageTabButton");
   System.Windows.Automation.AutomationProperties.SetName(button,"Макросы · "+tab.Item2);
   button.Click+=(_,_)=>{SelectWorkspaceTab(row,id);navigate(id);};row.Children.Add(button);
  }
  var frame=new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,0,17)};
  frame.Background=Brushes.Transparent;frame.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");return frame;
 }
 internal static void SelectWorkspaceTab(FrameworkElement host,string active) {
  var row=host is Border frame?frame.Child as WrapPanel:host as WrapPanel;
  if(row==null)return;foreach(var button in row.Children.OfType<Button>())button.Tag=button.CommandParameter?.ToString()==active?"Active":null;
 }

}

internal sealed class HomeHeroGround : FrameworkElement {
 Point? pointer;
 internal void Move(Point? position){pointer=position;InvalidateVisual();}
 internal HomeHeroGround(){Loaded+=(_,_)=>StudioTheme.Changed+=InvalidateVisual;Unloaded+=(_,_)=>StudioTheme.Changed-=InvalidateVisual;}
 protected override void OnRender(DrawingContext dc) {
  base.OnRender(dc);var palette=StudioTheme.Palette;var bounds=new Rect(RenderSize);if(bounds.IsEmpty)return;
  var fill=new SolidColorBrush(StudioColor.FromHex(palette.Surface));dc.DrawRoundedRectangle(fill,null,bounds,16,16);
  double dx=pointer is Point p?(p.X/Math.Max(1,ActualWidth)-.5)*.18:0;double dy=pointer is Point q?(q.Y/Math.Max(1,ActualHeight)-.5)*.24:0;
  var accent=StudioColor.FromHex(palette.Accent);var glow=new RadialGradientBrush(Color.FromArgb(StudioTheme.IsLight?(byte)20:(byte)34,accent.R,accent.G,accent.B),Colors.Transparent){Center=new Point(.68+dx,.55+dy),GradientOrigin=new Point(.68+dx,.55+dy),RadiusX=.5,RadiusY=1};dc.DrawRoundedRectangle(glow,null,bounds,16,16);
  var dots=new SolidColorBrush(Color.FromArgb(StudioTheme.IsLight?(byte)14:(byte)25,accent.R,accent.G,accent.B));
  for(double y=10+dy*25;y<ActualHeight-4;y+=20)for(double x=ActualWidth*.35+dx*50;x<ActualWidth-8;x+=20)dc.DrawEllipse(dots,null,new Point(x,y),.7,.7);
 }
}
