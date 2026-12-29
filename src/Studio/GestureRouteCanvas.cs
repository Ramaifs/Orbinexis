using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Studio;

// A route is one editable sequence. Each stroke extends the chosen node.
internal sealed class GestureRouteCanvas : Canvas {
 internal event Action<string> RouteChanged;
 internal bool Smooth {get;set;}
 internal Action<bool> NavigateHistory {get;set;}
 internal bool Compass {get;set;}
 internal int Anchor=>anchor;
 internal void Direction(string token) {
  var tokens=Route.Split(',',StringSplitOptions.RemoveEmptyEntries).ToList();
  if(anchor<0||anchor>=tokens.Count){Append(token);return;}
  tokens[anchor]=token;Commit(string.Join(",",tokens));
 }
 internal void Choose(int i){anchor=i;Rebuild();Focus();}
 double Radius=>Math.Max(0,Math.Min(ActualWidth,ActualHeight)/2-21);
 static Point Polar(Point origin,int i,double radius)=>origin+new Vector(Math.Sin(i*Math.PI/4),-Math.Cos(i*Math.PI/4))*radius;
 static readonly string[] words={"Вверх","Вправо-вверх","Вправо","Вправо-вниз","Вниз","Влево-вниз","Влево","Влево-вверх"};
 static readonly ControlTemplate circle=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button"><Grid><Ellipse Name="edge" Fill="{TemplateBinding Background}" Stroke="{TemplateBinding BorderBrush}" StrokeThickness="1"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="edge" Property="Stroke" Value="{DynamicResource OrbitFocus}"/></Trigger><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="edge" Property="StrokeThickness" Value="2"/></Trigger></ControlTemplate.Triggers></ControlTemplate>""");
 internal Func<(int Distance,double Tolerance)> Recognition {get;set;}=()=> (30,20);
 internal bool Training {get;set;}
 internal bool LastChangeWasStroke {get;private set;}
 internal string TrainingRoute {get;set;}
 internal int DivergenceVertexIndex {get;set;}=-1;
 internal IReadOnlyList<(double X,double Y)> LastAttemptStroke {get;private set;}=Array.Empty<(double,double)>();
 internal string Route {get;private set;}="";

 public sealed record GestureDivergence(int StepIndex,string Expected,string Actual,string Explanation);
 public static GestureDivergence FindFirstDivergence(string expectedRoute,string actualRoute) {
  var exp=(expectedRoute??"").Split(',',StringSplitOptions.RemoveEmptyEntries);
  var act=(actualRoute??"").Split(',',StringSplitOptions.RemoveEmptyEntries);
  if(exp.Length==0||act.Length==0)return null;
  int min=Math.Min(exp.Length,act.Length);
  for(int i=0;i<min;i++) {
   if(!string.Equals(exp[i],act[i],StringComparison.Ordinal))
    return new(i,exp[i],act[i],$"Расхождение на шаге {i+1}: ожидалось {exp[i]}, получено {act[i]}.");
  }
  if(act.Length<exp.Length)
   return new(act.Length,exp[act.Length],"",$"Не хватает шага {act.Length+1}: ожидалось {exp[act.Length]}.");
  if(act.Length>exp.Length)
   return new(exp.Length,"",act[exp.Length],$"Лишний шаг {exp.Length+1}: получено {act[exp.Length]}.");
  return null;
 }
 readonly List<(double X,double Y)> stroke=new();
 readonly List<string> history=[""];
 int anchor=-1,historyIndex;
 bool drawing;
 string prefix="";
 Point[] vertices=[];
 internal GestureRouteCanvas() {
  Focusable=true;ClipToBounds=true;
  SetResourceReference(BackgroundProperty,"OrbitCanvas");
  AutomationProperties.SetName(this,"Траектория жеста");
  ToolTip="Рисуйте несколькими движениями. Нажмите точку, чтобы продолжить с неё. Esc возвращает выбор к концу. Ctrl+Z отменяет изменение.";
  SizeChanged+=(_,_)=>Rebuild();
 }
 internal void SetRoute(string route) {Route=route??"";anchor=-1;Rebuild();}
 internal void Append(string direction) {
  LastChangeWasStroke=false;
  var tokens=Route.Split(',',StringSplitOptions.RemoveEmptyEntries);
  int take=anchor<0?tokens.Length:Math.Min(anchor,tokens.Length);
  Commit(string.Join(",",tokens.Take(take).Append(direction)));
 }
 void Commit(string value) {
  var parts=new List<string>();
  foreach(var token in value.Split(',',StringSplitOptions.RemoveEmptyEntries))if(parts.LastOrDefault()!=token&&parts.Count<32)parts.Add(token);
  value=string.Join(",",parts);
  if(historyIndex<history.Count-1)history.RemoveRange(historyIndex+1,history.Count-historyIndex-1);
  if(history[historyIndex]!=value){history.Add(value);historyIndex=history.Count-1;}
  Route=value;anchor=-1;Rebuild();RouteChanged?.Invoke(Route);
 }
 Point[] LayoutRoute(string route)=>Layout(route,ActualWidth,ActualHeight,Compass?Math.Max(24,(Radius-27)*1.05):Math.Max(32,Math.Min(ActualWidth,ActualHeight)-46));
 internal static Point[] Layout(string route,double width,double height,double span) {
  var points=new List<Point>{new(0,0)};
  foreach(string token in route.Split(',',StringSplitOptions.RemoveEmptyEntries)) {
   int i=Array.IndexOf(Phase6Features.Directions,token);if(i<0)continue;
   double a=i*Math.PI/4;var p=points[^1];points.Add(new(p.X+Math.Sin(a),p.Y-Math.Cos(a)));
  }
  double minX=points.Min(p=>p.X),maxX=points.Max(p=>p.X),minY=points.Min(p=>p.Y),maxY=points.Max(p=>p.Y);
  double step=span/Math.Max(1,Math.Max(maxX-minX,maxY-minY));
  return points.Select(p=>new Point(width/2+(p.X-(minX+maxX)/2)*step,height/2+(p.Y-(minY+maxY)/2)*step)).ToArray();
 }
 void Rebuild() {
  Children.Clear();vertices=LayoutRoute(Route);
  if(Compass&&Radius>=55)for(int i=0;i<8;i++) {
   var pt=Polar(new Point(ActualWidth/2,ActualHeight/2),i,Radius);
   string token=Phase6Features.Directions[i];bool active=Route.Split(',').Contains(token);
   var arrow=new System.Windows.Shapes.Path{Data=Geometry.Parse("M8 1 V15 M2 7 L8 1 14 7"),StrokeThickness=1.4,StrokeLineJoin=PenLineJoin.Round,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(i*45),Width=16,Height=16};
   arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,active?"OrbitText":"OrbitMuted");
   var btn=new Button{Template=circle,Width=32,Height=32,MinHeight=0,MinWidth=0,Margin=new Thickness(0),Padding=new Thickness(0),Content=arrow,ToolTip=words[i]};
   btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitControl");btn.SetResourceReference(Button.BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   AutomationProperties.SetName(btn,"Компас: "+words[i]);btn.Click+=(_,_)=>Direction(token);
   SetLeft(btn,pt.X-16);SetTop(btn,pt.Y-16);Children.Add(btn);
  }
  for(int i=0;i<vertices.Length;i++) {
   int index=i;bool chosen=index==anchor;
   var marker=new Button{Content=i.ToString(),Template=circle,Width=chosen?24:20,Height=chosen?24:20,MinWidth=0,MinHeight=0,Padding=new Thickness(0),Margin=new Thickness(0),FontSize=10,Opacity=anchor>=0&&i>anchor?.5:1};
   marker.SetResourceReference(BackgroundProperty,chosen?"OrbitSelection":"OrbitCanvas");
   marker.SetResourceReference(Button.BorderBrushProperty,chosen?"OrbitAccent":"OrbitStroke");
   marker.ToolTip=$"Продолжить с точки {i}";AutomationProperties.SetName(marker,$"Продолжить с точки {i}");
   var pt=vertices[i];double offset=vertices.Take(i).Count(p=>(p-pt).Length<3)*20;
   SetLeft(marker,pt.X-marker.Width/2+offset);SetTop(marker,pt.Y-marker.Height/2+(i==0?19:-19));
   marker.PreviewMouseLeftButtonDown+=(_,e)=>{anchor=index;BeginStroke(e);e.Handled=true;};
   marker.Click+=(_,_)=>Choose(index);Children.Add(marker);
  }
  InvalidateVisual();
 }
 void BeginStroke(MouseButtonEventArgs e) {
  Focus();var tokens=Route.Split(',',StringSplitOptions.RemoveEmptyEntries);
  prefix=Training?"":string.Join(",",tokens.Take(anchor<0?tokens.Length:anchor));
  stroke.Clear();var p=e.GetPosition(this);stroke.Add((p.X,p.Y));drawing=true;CaptureMouse();InvalidateVisual();
 }
 protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){base.OnMouseLeftButtonDown(e);if(!e.Handled){
   int hit=Array.FindLastIndex(vertices,p=>(p-e.GetPosition(this)).Length<10);
   if(hit>=0)anchor=hit;
   BeginStroke(e);e.Handled=true;}}
 protected override void OnMouseMove(MouseEventArgs e) {
  base.OnMouseMove(e);if(!drawing||e.LeftButton!=MouseButtonState.Pressed)return;
  var p=e.GetPosition(this);if(stroke.Count<4096)stroke.Add((p.X,p.Y));InvalidateVisual();
 }
 protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
  base.OnMouseLeftButtonUp(e);if(!drawing)return;drawing=false;ReleaseMouseCapture();
  var last=e.GetPosition(this);if(stroke.Count<4096)stroke.Add((last.X,last.Y));
  var settings=Recognition();
  var input=stroke;
  if(Smooth&&stroke.Count>2){
   input=new(stroke);
   for(int i=1;i<stroke.Count-1;i++)input[i]=((stroke[i-1].X+2*stroke[i].X+stroke[i+1].X)/4,(stroke[i-1].Y+2*stroke[i].Y+stroke[i+1].Y)/4);
  }
  LastAttemptStroke=Training?stroke.ToArray():Array.Empty<(double,double)>();
  string next=Phase6Features.Recognize(input,settings.Distance,settings.Tolerance);
  LastChangeWasStroke=true;
  if(!string.IsNullOrEmpty(next))Commit(string.IsNullOrEmpty(prefix)?next:prefix+","+next);
  else if(Training)Commit("");
  LastChangeWasStroke=false;stroke.Clear();Rebuild();e.Handled=true;
 }
 protected override void OnLostMouseCapture(MouseEventArgs e){base.OnLostMouseCapture(e);if(drawing){drawing=false;stroke.Clear();InvalidateVisual();}}
 protected override void OnPreviewKeyDown(KeyEventArgs e) {
  if(e.Key==Key.Escape){anchor=-1;Rebuild();e.Handled=true;}
  else if(NavigateHistory!=null&&e.Key is Key.Z or Key.Y&&Keyboard.Modifiers==ModifierKeys.Control){NavigateHistory(e.Key==Key.Y);e.Handled=true;}
  else if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control&&historyIndex>0){Route=history[--historyIndex];anchor=-1;Rebuild();RouteChanged?.Invoke(Route);e.Handled=true;}
  base.OnPreviewKeyDown(e);
 }
 protected override void OnRender(DrawingContext dc) {
  base.OnRender(dc);
  var ink=StudioTheme.Brush(StudioTheme.Palette.Accent);
  if(Compass&&Radius>=55){
   var center=new Point(ActualWidth/2,ActualHeight/2);
   var soft=ink.Clone();soft.Opacity=.24;var pen=new Pen(soft,1);var dashed=new Pen(soft,1){DashStyle=DashStyles.Dash};
   dc.DrawEllipse(null,pen,center,Radius,Radius);double r=Radius-24;
   dc.DrawEllipse(null,pen,center,r,r);
   for(int i=0;i<8;i++)dc.DrawLine(dashed,center,Polar(center,i,Radius-17));
   for(int i=0;i<120;i++){var unit=new Vector(Math.Cos(i*Math.PI/60),Math.Sin(i*Math.PI/60));dc.DrawLine(pen,center+unit*r,center+unit*(r-(i%5==0?6:3)));}
   dc.DrawEllipse(soft,null,center,3,3);
  }
  if(Training&&!string.IsNullOrEmpty(TrainingRoute)) {
   var templatePoints=LayoutRoute(TrainingRoute);
   var templateBrush=StudioTheme.Brush("#64DFBC").Clone();templateBrush.Opacity=.72;
   Paint(dc,templatePoints,templateBrush,2.4,-1);
   if(LastAttemptStroke.Count>1) {
    var rawOrigin=templatePoints.Length>0?templatePoints[0]:new Point(LastAttemptStroke[0].X,LastAttemptStroke[0].Y);
    var overlayBrush=StudioTheme.Brush("#F6C57B").Clone();overlayBrush.Opacity=.55;
    Paint(dc,LastAttemptStroke.Select(p=>rawOrigin+new Vector(p.X-LastAttemptStroke[0].X,p.Y-LastAttemptStroke[0].Y)).ToArray(),overlayBrush,1.8,-1);
   }
   Paint(dc,vertices,ink,3.4,anchor);
   if(DivergenceVertexIndex>=0&&templatePoints.Length>0) {
    int markerIdx=Math.Clamp(DivergenceVertexIndex,0,Math.Max(0,templatePoints.Length-1));
    var pt=markerIdx<vertices.Length?vertices[markerIdx]:templatePoints[markerIdx];
    var alertBrush=StudioTheme.Brush("#FF6B6B");
    var haloBrush=alertBrush.Clone();haloBrush.Opacity=.28;
    dc.DrawEllipse(haloBrush,new Pen(alertBrush,2),pt,13,13);
    dc.DrawEllipse(alertBrush,null,pt,4.5,4.5);
   }
  } else {
   Paint(dc,vertices,ink,3.4,anchor);
  }
  if(stroke.Count>1){
   var origin=Training||vertices.Length==0?new Point(stroke[0].X,stroke[0].Y):vertices[anchor<0?vertices.Length-1:anchor];
   Paint(dc,stroke.Select(p=>origin+new Vector(p.X-stroke[0].X,p.Y-stroke[0].Y)).ToArray(),ink,2.6,-1);
  }
 }
 internal static void Paint(DrawingContext dc,Point[] path,Brush ink,double width,int from) {
  if(path.Length==0)return;
  var line=new Pen(ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
  var glow=new Pen(ink,width*3.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
  for(int i=1;i<path.Length;i++){
   bool dim=from>=0&&i>from;
   dc.PushOpacity(dim?.3:1);
   if(!dim){dc.PushOpacity(.13);dc.DrawLine(glow,path[i-1],path[i]);dc.Pop();}
   dc.DrawLine(dim?new Pen(ink,width*.75){DashStyle=DashStyles.Dash}:line,path[i-1],path[i]);
   if(i==path.Length-1){
    var v=path[i]-path[i-1];if(v.Length>.01){v.Normalize();var tail=path[i]-v*width*3;var normal=new Vector(v.Y,-v.X)*width*2;dc.DrawLine(line,path[i],tail+normal);dc.DrawLine(line,path[i],tail-normal);}
   }
   dc.Pop();
  }
  dc.DrawEllipse(StudioTheme.Brush(StudioTheme.Palette.Canvas),new Pen(ink,width*.83),path[0],width*1.7,width*1.7);
 }
}
internal sealed class GestureThumbnail(string route,Brush ink):FrameworkElement {
 protected override void OnRender(DrawingContext dc)=>GestureRouteCanvas.Paint(dc,GestureRouteCanvas.Layout(route,ActualWidth,ActualHeight,Math.Min(ActualWidth,ActualHeight)-10),ink,1.65,-1);
}
