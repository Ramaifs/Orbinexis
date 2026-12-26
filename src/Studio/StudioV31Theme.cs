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
  var palette=StudioTheme.Palette;
  window.Resources["OrbitV31Link"]=StudioTheme.Brush(StudioColor.Contrast(palette.Accent,palette.Surface)>=4.5?palette.Accent:palette.Text);
  window.Resources["OrbitNavigationActiveBrush"]=new LinearGradientBrush(StudioColor.FromHex(StudioColor.Mix(palette.Surface,palette.Accent,.12)),StudioColor.FromHex(palette.Navigation),0);
  var selBorder=StudioTheme.Brush(StudioColor.Mix(palette.Border,palette.Accent,.45));selBorder.Freeze();
  window.Resources["OrbitSelectionBorder"]=selBorder;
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
 sealed record BgOrbit(double Cx,double Cy,double Rx,double Ry,double Tilt,double Speed,double Phase,byte RingAlpha,bool Cyan,double Depth);
 static readonly BgOrbit[] AmbientOrbits=[
  new(.74,.52,.36,.78,-0.28,0.18,0.4,34,false,1.0),
  new(.22,.82,.28,.62,0.22,-0.14,2.1,26,true,-0.65),
  new(.52,.18,.42,.74,-0.12,0.11,4.2,22,false,0.45)
 ];
 static readonly (double X,double Y,double R,double Phase,double Depth)[] Stars=[
  (.08,.18,1.1,0.3,0.4),(.16,.72,0.9,1.2,0.8),(.27,.30,1.2,2.4,0.6),(.35,.84,0.8,0.8,0.3),
  (.46,.16,1.0,3.1,0.9),(.54,.68,0.9,4.5,0.5),(.63,.24,1.2,1.9,1.0),(.78,.14,1.1,5.2,0.7),
  (.86,.78,1.3,2.8,1.1),(.92,.36,0.9,0.5,0.4),(.41,.48,0.85,3.7,0.6),(.69,.88,1.0,1.4,0.8)
 ];
 readonly System.Windows.Threading.DispatcherTimer ticker=new(System.Windows.Threading.DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(16)};
 double targetDx,targetDy,targetTilt;
 double currentDx,currentDy,currentTilt;
 double phase;
 long lastTick;
 Window host;
 internal void Move(Point? position) {
  if(position is Point p&&ActualWidth>8&&ActualHeight>8) {
   double nx=Math.Clamp((p.X/ActualWidth-.5)*2.0,-1.0,1.0);
   double ny=Math.Clamp((p.Y/ActualHeight-.5)*2.0,-1.0,1.0);
   targetDx=nx*0.055;
   targetDy=ny*0.065;
   targetTilt=nx*ny*4.2;
  } else {
   targetDx=0;targetDy=0;targetTilt=0;
  }
  SyncAnimation();
 }
 bool NeedsEasing=>Math.Abs(targetDx-currentDx)>0.00025||Math.Abs(targetDy-currentDy)>0.00025||Math.Abs(targetTilt-currentTilt)>0.005;
 internal HomeHeroGround() {
  Loaded+=(_,_)=>{
   StudioTheme.Changed+=OnThemeChanged;
   host=Window.GetWindow(this);
   if(host!=null)host.StateChanged+=OnHostStateChanged;
   SyncAnimation();
  };
  Unloaded+=(_,_)=>{
   ticker.Stop();
   StudioTheme.Changed-=OnThemeChanged;
   if(host!=null)host.StateChanged-=OnHostStateChanged;
   host=null;
  };
  IsVisibleChanged+=(_,_)=>SyncAnimation();
  ticker.Tick+=(_,_)=>{
   long now=System.Diagnostics.Stopwatch.GetTimestamp();
   double dt=Math.Min(System.Diagnostics.Stopwatch.GetElapsedTime(lastTick,now).TotalSeconds,.05);
   lastTick=now;
   if(StudioPreferences.Current.AnimateRuntime)phase+=dt;
   double smooth=1.0-Math.Exp(-dt*5.4);
   currentDx+=(targetDx-currentDx)*smooth;
   currentDy+=(targetDy-currentDy)*smooth;
   currentTilt+=(targetTilt-currentTilt)*smooth;
   if(!NeedsEasing) {
    currentDx=targetDx;currentDy=targetDy;currentTilt=targetTilt;
    if(!StudioPreferences.Current.AnimateRuntime)ticker.Stop();
   }
   InvalidateVisual();
  };
 }
 void OnThemeChanged(){SyncAnimation();InvalidateVisual();}
 void OnHostStateChanged(object s,EventArgs e)=>SyncAnimation();
 internal void SyncAnimation() {
  bool visible=IsLoaded&&IsVisible&&host is {WindowState:not WindowState.Minimized};
  bool run=visible&&(StudioPreferences.Current.AnimateRuntime||NeedsEasing);
  if(run) {
   if(!ticker.IsEnabled){lastTick=System.Diagnostics.Stopwatch.GetTimestamp();ticker.Start();}
  } else ticker.Stop();
 }
 protected override void OnRender(DrawingContext dc) {
  base.OnRender(dc);
  var palette=StudioTheme.Palette;
  var bounds=new Rect(RenderSize);
  if(bounds.IsEmpty||ActualWidth<8||ActualHeight<8)return;
  bool light=StudioTheme.IsLight;
  var accent=StudioColor.FromHex(palette.Accent);
  var cyan=light?Color.FromRgb(42,146,184):Color.FromRgb(92,208,214);
  var violet=light?Color.FromRgb(118,96,214):Color.FromRgb(152,118,255);
  double w=ActualWidth,h=ActualHeight;

  // Rich cosmic gradient base (smooth diagonal deep space, no horizontal banding)
  Color bgTop=light?StudioColor.FromHex(StudioColor.Mix(palette.Surface,palette.Accent,.07))
   :StudioColor.FromHex(StudioColor.Mix("#0A0D1A",palette.Accent,.08));
  Color bgMid=light?StudioColor.FromHex(StudioColor.Mix(palette.Canvas,palette.Accent,.04))
   :StudioColor.FromHex(StudioColor.Mix("#0F1224",palette.Accent,.10));
  Color bgBot=light?StudioColor.FromHex(palette.Surface)
   :StudioColor.FromHex(StudioColor.Mix("#090C16",palette.Surface,.24));
  var baseGrad=new LinearGradientBrush {
   StartPoint=new Point(0,0),EndPoint=new Point(1,1),
   GradientStops=new GradientStopCollection {
    new GradientStop(bgTop,0.0),new GradientStop(bgMid,0.52),new GradientStop(bgBot,1.0)
   }
  };
  dc.DrawRoundedRectangle(baseGrad,null,bounds,16,16);

  double dx=currentDx,dy=currentDy,tilt=currentTilt;

  // Clip all ambient cosmic elements cleanly to the rounded hero card
  dc.PushClip(new RectangleGeometry(bounds,16,16));

  // Flying ambient background orbits with smooth corner-relative 3D parallax & gently moving luminous satellites
  foreach(var o in AmbientOrbits) {
   double cx=w*(o.Cx+dx*0.55*o.Depth),cy=h*(o.Cy+dy*0.55*o.Depth);
   double rx=w*o.Rx,ry=h*o.Ry;
   var tint=o.Cyan?cyan:accent;
   byte ringA=light?(byte)(o.RingAlpha*0.65):o.RingAlpha;
   var ringPen=new Pen(new SolidColorBrush(Color.FromArgb(ringA,tint.R,tint.G,tint.B)),1.0);
   dc.PushTransform(new RotateTransform(o.Tilt*57.2958+tilt*o.Depth,cx,cy));
   dc.DrawEllipse(null,ringPen,new Point(cx,cy),rx,ry);

   // Moving luminous satellite + subtle arc trail
   double ang=o.Phase+phase*o.Speed;
   double cosT=Math.Cos(ang),sinT=Math.Sin(ang);
   var sat=new Point(cx+cosT*rx,cy+sinT*ry);
   double trailStep=o.Speed>=0?-0.16:0.16;
   var trailStart=new Point(cx+Math.Cos(ang+trailStep)*rx,cy+Math.Sin(ang+trailStep)*ry);
   var trailGrad=new LinearGradientBrush(Color.FromArgb(0,tint.R,tint.G,tint.B),Color.FromArgb(light?(byte)90:(byte)145,tint.R,tint.G,tint.B),trailStart,sat){MappingMode=BrushMappingMode.Absolute};
   dc.DrawLine(new Pen(trailGrad,1.6){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},trailStart,sat);
   dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(light?(byte)50:(byte)72,tint.R,tint.G,tint.B)),null,sat,5.2,5.2);
   dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(light?(byte)170:(byte)220,tint.R,tint.G,tint.B)),null,sat,2.1,2.1);
   dc.Pop();
  }

  // Soft star dust with layered parallax
  foreach(var s in Stars) {
   double twinkle=0.55+0.45*Math.Sin(phase*1.1+s.Phase);
   byte a=(byte)Math.Clamp(Math.Round((light?48:96)*twinkle),12,180);
   var col=s.Phase>2.5?cyan:accent;
   dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(a,col.R,col.G,col.B)),null,new Point(w*s.X+dx*260*s.Depth,h*s.Y+dy*110*s.Depth),s.R,s.R);
  }
  dc.Pop();
 }
}
