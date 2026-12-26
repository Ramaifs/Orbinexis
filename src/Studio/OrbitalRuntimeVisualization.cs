using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Studio;

internal enum OrbitalRuntimeState { Stopped, Unknown, Active, Paused, Chain, Error }

internal readonly record struct HomeOrbitSpec(string Id,string Label,Color Color,bool Enabled=true);

internal sealed class OrbitalRuntimeVisualization : FrameworkElement {
 const double Tilt=-0.23,EllipseRatio=0.87;
 static readonly double CosTilt=Math.Cos(Tilt),SinTilt=Math.Sin(Tilt);
 static readonly double CosInv=Math.Cos(-Tilt),SinInv=Math.Sin(-Tilt);

 sealed class OrbitTrack {
  public string Id="";
  public string Label="";
  public Color Color;
  public double Ratio;
  public double Speed;
  public double Angle;
  public bool Dashed;
  public SolidColorBrush Brush;
  public Pen RingPen,RingHoverPen,NodePen,NodeHoverPen;
  public Pen[] TrailPens,TrailHoverPens;
  public Point LastScreen;
 }

 sealed class OrbitSnapshot {
  public double Lx,Ly,Vx,Vy;
  public Color Color;
 }

 sealed class Flyer {
  public double Lx,Ly,Vx,Vy,Life=1.0;
  public Color Color;
  public readonly List<Point> Trail=new(28);
 }

 readonly ContainerVisual drawing=new();
 readonly DrawingVisual backdrop=new(),orbitsVisual=new(),flyersVisual=new(),disc=new(),chainArc=new();
 readonly DispatcherTimer frames=new(DispatcherPriority.Render){Interval=TimeSpan.FromSeconds(1d/60)};
 readonly ScrollViewer viewport;
 readonly List<OrbitTrack> tracks=[];
 readonly Dictionary<string,double> savedAngles=new(StringComparer.Ordinal);
 readonly Dictionary<string,OrbitSnapshot> lastSnapshots=new(StringComparer.Ordinal);
 readonly List<Flyer> flyers=[];
 IReadOnlyList<HomeOrbitSpec> requestedSpecs;
 StudioPalette palette;
 OrbitalRuntimeState state;
 Window owner;
 bool motionEnabled;
 long previousFrame;
 Point center;
 double radius;
 int hoverIndex=-2;
 Brush background,surface,glow,spokeBrush;
 Pen discOutline,arcPen,spokePen;
 internal Brush Marker {get;private set;}
 internal double Phase {get;private set;}
 internal bool IsAnimating {get;private set;}
 internal event Action<string> OrbitClicked;
 internal event Action<string> OrbitHovered;
 internal event Action<string> OrbitHoveredId;

 internal void SetExternalHighlight(string id) {
  int next=string.IsNullOrEmpty(id)?-2:tracks.FindIndex(t=>string.Equals(t.Id,id,StringComparison.Ordinal));
  if(next==hoverIndex)return;
  hoverIndex=next;
  DrawOrbits();
  DrawDisc();
 }

 internal OrbitalRuntimeVisualization(ScrollViewer viewport) {
  this.viewport=viewport;
  Name="HomeRuntimeOrbit";
  IsHitTestVisible=true;
  ClipToBounds=false;
  ToolTipService.SetInitialShowDelay(this,120);
  AddVisualChild(drawing);
  drawing.Children.Add(backdrop);
  drawing.Children.Add(orbitsVisual);
  drawing.Children.Add(flyersVisual);
  drawing.Children.Add(disc);
  drawing.Children.Add(chainArc);
  frames.Tick+=OnFrame;
  Loaded+=OnLoaded;
  Unloaded+=OnUnloaded;
  IsVisibleChanged+=(_,_)=>RefreshRendering();
 }

 internal void Update(StudioPalette nextPalette,OrbitalRuntimeState nextState,bool animate)
  =>UpdateOrbits(nextPalette,nextState,animate,requestedSpecs??DefaultSpecs());

 internal void UpdateOrbits(StudioPalette nextPalette,OrbitalRuntimeState nextState,bool animate,
  IReadOnlyList<HomeOrbitSpec> specs,IReadOnlyList<string> flyOffIds=null) {
  var nextSpecs=(specs??DefaultSpecs()).Where(s=>s.Enabled).ToArray();
  bool tracksChanged=HasTracksChanged(nextSpecs);
  bool appearanceChanged=palette!=nextPalette||state!=nextState||tracksChanged;
  requestedSpecs=specs??DefaultSpecs();
  state=nextState;
  motionEnabled=animate;
  if(flyOffIds!=null) {
   foreach(var fid in flyOffIds) {
    if(lastSnapshots.TryGetValue(fid,out var snap)) {
     var f=new Flyer{Lx=snap.Lx,Ly=snap.Ly,Vx=snap.Vx,Vy=snap.Vy,Color=snap.Color};
     f.Trail.Add(new Point(snap.Lx,snap.Ly));
     flyers.Add(f);
    }
   }
  }
  if(tracksChanged)RebuildTracks(nextSpecs,nextPalette);
  if(appearanceChanged) {
   palette=nextPalette;
   SetPaint();
   Draw();
  }
  RefreshRendering();
 }

 static HomeOrbitSpec[] DefaultSpecs()=>[
  new("menus","Радиальные меню",Color.FromRgb(200,182,255)),
  new("profiles","Профили",Color.FromRgb(140,200,255)),
  new("chains","Цепочки действий",Color.FromRgb(116,222,191)),
  new("templates","Шаблоны текста",Color.FromRgb(246,199,107))
 ];

 bool HasTracksChanged(HomeOrbitSpec[] nextSpecs) {
  if(tracks.Count!=nextSpecs.Length)return true;
  for(int i=0;i<nextSpecs.Length;i++)
   if(tracks[i].Id!=nextSpecs[i].Id||tracks[i].Color!=nextSpecs[i].Color||tracks[i].Label!=nextSpecs[i].Label)return true;
  return false;
 }

 void RebuildTracks(HomeOrbitSpec[] specs,StudioPalette activePalette) {
  tracks.Clear();
  int n=specs.Length;
  for(int i=0;i<n;i++) {
   var s=specs[i];
   double ratio=n<=1?.64:(.34+(i/(double)(n-1))*.70);
   double speed=(i%2==0?1:-1)*Math.Max(.36,1.15-i*.15);
   if(!savedAngles.TryGetValue(s.Id,out double angle)) {
    angle=(i*1.85+0.4)%(Math.PI*2);
    savedAngles[s.Id]=angle;
   }
   tracks.Add(new OrbitTrack{
    Id=s.Id,Label=s.Label,Color=s.Color,Ratio=ratio,Speed=speed,Angle=angle,Dashed=i==n-1&&n>1
   });
  }
  if(activePalette!=null)ApplyTrackBrushes(activePalette);
 }

 protected override int VisualChildrenCount=>1;
 protected override Visual GetVisualChild(int index)=>index==0?drawing:throw new ArgumentOutOfRangeException(nameof(index));
 protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) {
  base.OnRenderSizeChanged(sizeInfo);
  Draw();
  RefreshRendering();
 }

 void OnLoaded(object sender,RoutedEventArgs args) {
  owner=Window.GetWindow(this);
  if(owner!=null)owner.StateChanged+=OwnerStateChanged;
  viewport.ScrollChanged+=ViewportChanged;
  RefreshRendering();
 }

 void OnUnloaded(object sender,RoutedEventArgs args) {
  viewport.ScrollChanged-=ViewportChanged;
  if(owner!=null)owner.StateChanged-=OwnerStateChanged;
  owner=null;
  RefreshRendering();
 }

 void OwnerStateChanged(object sender,EventArgs args)=>RefreshRendering();
 void ViewportChanged(object sender,ScrollChangedEventArgs args)=>RefreshRendering();

 void RefreshRendering() {
  bool visibleActive=IsVisible&&owner is {WindowState:not WindowState.Minimized}&&
   ActualWidth>0&&ActualHeight>0&&InViewport();
  bool animate=motionEnabled&&(state is OrbitalRuntimeState.Active or OrbitalRuntimeState.Chain)&&visibleActive;
  bool tick=animate||(visibleActive&&flyers.Count>0);
  IsAnimating=animate;
  if(tick) {
   if(!frames.IsEnabled) {
    previousFrame=Stopwatch.GetTimestamp();
    frames.Start();
   }
  } else frames.Stop();
 }

 bool InViewport() {
  if(!viewport.IsAncestorOf(this)||viewport.ViewportWidth<=0||viewport.ViewportHeight<=0)return false;
  var origin=TranslatePoint(new Point(),viewport);
  return new Rect(origin,RenderSize).IntersectsWith(new Rect(0,0,viewport.ViewportWidth,viewport.ViewportHeight));
 }

 void OnFrame(object sender,EventArgs args) {
  long now=Stopwatch.GetTimestamp();
  double delta=Math.Min(Stopwatch.GetElapsedTime(previousFrame,now).TotalSeconds,.05);
  previousFrame=now;
  bool advanceOrbits=motionEnabled&&(state is OrbitalRuntimeState.Active or OrbitalRuntimeState.Chain);
  if(advanceOrbits) {
   double mult=state==OrbitalRuntimeState.Chain?1.8:1.0;
   Phase+=delta*mult;
   for(int i=0;i<tracks.Count;i++) {
    if(hoverIndex==i)continue;
    tracks[i].Angle+=delta*0.42*tracks[i].Speed*mult;
    savedAngles[tracks[i].Id]=tracks[i].Angle;
   }
  }
  if(flyers.Count>0)StepFlyers(delta);
  DrawOrbits();
  DrawFlyers();
  if(state==OrbitalRuntimeState.Chain&&advanceOrbits)DrawChainArc();
  if(flyers.Count==0&&!IsAnimating)RefreshRendering();
 }

 void StepFlyers(double delta) {
  double accel=Math.Pow(1.015,delta*60);
  for(int i=flyers.Count-1;i>=0;i--) {
   var f=flyers[i];
   f.Lx+=f.Vx*delta;f.Ly+=f.Vy*delta;
   f.Vx*=accel;f.Vy*=accel;
   f.Life-=delta*0.72;
   f.Trail.Add(new Point(f.Lx,f.Ly));
   if(f.Trail.Count>24)f.Trail.RemoveAt(0);
   if(f.Life<=0)flyers.RemoveAt(i);
  }
 }

 protected override void OnMouseMove(MouseEventArgs e) {
  base.OnMouseMove(e);
  UpdateHover(e.GetPosition(this));
 }

 protected override void OnMouseLeave(MouseEventArgs e) {
  base.OnMouseLeave(e);
  if(hoverIndex!=-2) {
   hoverIndex=-2;
   Cursor=Cursors.Arrow;
   ToolTip=null;
   OrbitHovered?.Invoke(null);
   DrawOrbits();
   DrawDisc();
  }
 }

 protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
  base.OnMouseLeftButtonUp(e);
  UpdateHover(e.GetPosition(this));
  if(hoverIndex==-1)OrbitClicked?.Invoke("runtime");
  else if(hoverIndex>=0&&hoverIndex<tracks.Count)OrbitClicked?.Invoke(tracks[hoverIndex].Id);
 }

 void UpdateHover(Point pos) {
  if(radius<=0){hoverIndex=-2;return;}
  double dx=pos.X-center.X,dy=pos.Y-center.Y;
  double lx=dx*CosInv-dy*SinInv,ly=dx*SinInv+dy*CosInv;
  double dist=Math.Sqrt(lx*lx+ly*ly);
  int next=-2;
  if(dist<=19) {
   next=-1;
  } else {
   for(int i=tracks.Count-1;i>=0;i--) {
    var s=tracks[i].LastScreen;
    double sx=pos.X-s.X,sy=pos.Y-s.Y;
    if(Math.Sqrt(sx*sx+sy*sy)<=16){next=i;break;}
   }
   if(next==-2) {
    double ey=ly/EllipseRatio;
    double eDist=Math.Sqrt(lx*lx+ey*ey);
    double best=11;
    for(int i=0;i<tracks.Count;i++) {
     double d=Math.Abs(eDist-radius*tracks[i].Ratio);
     if(d<best){best=d;next=i;}
    }
   }
  }
  if(next!=hoverIndex) {
   hoverIndex=next;
   Cursor=hoverIndex>=-1?Cursors.Hand:Cursors.Arrow;
   string tip=hoverIndex==-1?"Runtime · управление":hoverIndex>=0&&hoverIndex<tracks.Count?tracks[hoverIndex].Label+" · открыть":null;
   ToolTip=tip;
   OrbitHovered?.Invoke(tip);
   OrbitHoveredId?.Invoke(hoverIndex>=0&&hoverIndex<tracks.Count?tracks[hoverIndex].Id:null);
   DrawOrbits();
   DrawDisc();
  }
 }

 void SetPaint() {
  string Resolve(string color) {
   for(int step=1;step<=10;step++) {
    if(StudioColor.Contrast(color,palette.Background)>=3&&StudioColor.Contrast(color,palette.Surface)>=3)break;
    color=StudioColor.Mix(color,palette.Text,step/10d);
   }
   return color;
  }
  string color=Resolve(state switch {
   OrbitalRuntimeState.Active=>palette.Accent,
   OrbitalRuntimeState.Paused=>"#D6AB72",
   OrbitalRuntimeState.Chain=>"#78B8EF",
   OrbitalRuntimeState.Error=>"#E17E91",
   _=>palette.Muted
  });
  var rgb=StudioColor.FromHex(color);
  Color Ink(byte opacity)=>Color.FromArgb(opacity,rgb.R,rgb.G,rgb.B);
  background=Solid(StudioColor.FromHex(palette.Background));
  surface=Solid(StudioColor.FromHex(palette.Surface));
  var orbitBrush=Solid(rgb);
  Marker=state==OrbitalRuntimeState.Active?Solid(StudioColor.FromHex(Resolve("#51C796"))):orbitBrush;
  var radial=new RadialGradientBrush {
   GradientStops=new GradientStopCollection {
    new GradientStop(Ink(0x2E),0.0),
    new GradientStop(Ink(0x12),0.48),
    new GradientStop(Ink(0x00),1.0)
   }
  };
  radial.Freeze();glow=radial;
  spokeBrush=Solid(Ink(0x18));
  spokePen=Stroke(spokeBrush,1);
  discOutline=Stroke(orbitBrush,1.5);
  arcPen=Stroke(orbitBrush,2);
  ApplyTrackBrushes(palette);
 }

 void ApplyTrackBrushes(StudioPalette activePalette) {
  const int segs=22;
  foreach(var t in tracks) {
   string hex=$"#{t.Color.R:X2}{t.Color.G:X2}{t.Color.B:X2}";
   for(int step=1;step<=10;step++) {
    if(StudioColor.Contrast(hex,activePalette.Background)>=3&&StudioColor.Contrast(hex,activePalette.Surface)>=3)break;
    hex=StudioColor.Mix(hex,activePalette.Text,step/10d);
   }
   var c=StudioColor.FromHex(hex);
   t.Brush=Solid(c);
   t.RingPen=Stroke(Solid(Color.FromArgb(0x4E,c.R,c.G,c.B)),1.15,t.Dashed?new DashStyle([3,5],0):null);
   t.RingHoverPen=Stroke(Solid(Color.FromArgb(0xCC,c.R,c.G,c.B)),1.9,t.Dashed?new DashStyle([3,5],0):null);
   t.NodePen=Stroke(t.Brush,1.35);
   t.NodeHoverPen=Stroke(t.Brush,1.8);
   t.TrailPens=new Pen[segs];
   t.TrailHoverPens=new Pen[segs];
   for(int s=0;s<segs;s++) {
    double t1=(s+1)/(double)segs;
    byte aNorm=(byte)Math.Clamp(Math.Round(Math.Pow(t1,2.2)*0.68*255),0,255);
    byte aHov=(byte)Math.Clamp(Math.Round(Math.Pow(t1,2.2)*0.88*255),0,255);
    var pNorm=new Pen(Solid(Color.FromArgb(aNorm,c.R,c.G,c.B)),2.2*(.3+.7*t1)){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    pNorm.Freeze();
    var pHov=new Pen(Solid(Color.FromArgb(aHov,c.R,c.G,c.B)),2.85*(.3+.7*t1)){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    pHov.Freeze();
    t.TrailPens[s]=pNorm;
    t.TrailHoverPens[s]=pHov;
   }
  }
 }

 void Draw() {
  if(palette==null||ActualWidth<=0||ActualHeight<=0)return;
  center=new Point(ActualWidth*.52,ActualHeight*.50);
  radius=Math.Min(ActualWidth*.43,ActualHeight*.42);
  using(var context=backdrop.RenderOpen()) {
   context.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
   for(int k=0;k<8;k++) {
    double ang=k*Math.PI/4;
    context.DrawLine(spokePen,
     ToScreen(Math.Cos(ang)*radius*0.26,Math.Sin(ang)*radius*0.26*EllipseRatio),
     ToScreen(Math.Cos(ang)*radius*1.06,Math.Sin(ang)*radius*1.06*EllipseRatio));
   }
  }
  DrawOrbits();
  DrawFlyers();
  DrawDisc();
  DrawChainArc();
 }

 void DrawOrbits() {
  if(palette==null||radius<=0)return;
  using var context=orbitsVisual.RenderOpen();
  for(int i=0;i<tracks.Count;i++) {
   var t=tracks[i];
   double r=radius*t.Ratio;
   bool active=hoverIndex==i;
   // Draw tilted ellipse ring
   context.PushTransform(new MatrixTransform(CosTilt,SinTilt,-SinTilt,CosTilt,center.X,center.Y));
   context.DrawEllipse(null,active?t.RingHoverPen:t.RingPen,new Point(),r,r*EllipseRatio);
   context.Pop();

   double a=t.Angle;
   double dir=t.Speed>=0?1:-1;
   double lx=Math.Cos(a)*r,ly=Math.Sin(a)*r*EllipseRatio;
   var pos=ToScreen(lx,ly);
   t.LastScreen=pos;

   double flySpeed=185;
   double tx=-Math.Sin(a)*dir,ty=Math.Cos(a)*EllipseRatio*dir;
   double nx=Math.Cos(a),ny=Math.Sin(a)*EllipseRatio;
   lastSnapshots[t.Id]=new OrbitSnapshot{Lx=lx,Ly=ly,Vx=(tx*.78+nx*.55)*flySpeed,Vy=(ty*.78+ny*.55)*flySpeed,Color=t.Brush.Color};

   // 22-segment gradient comet trail using pre-frozen pens (zero per-frame allocations)
   const int segs=22;
   double trail=0.72*dir;
   var pens=active?t.TrailHoverPens:t.TrailPens;
   if(pens!=null) {
    for(int s=0;s<segs;s++) {
     double t0=s/(double)segs,t1=(s+1)/(double)segs;
     double a0=a-trail*(1-t0),a1=a-trail*(1-t1);
     var p0=ToScreen(Math.Cos(a0)*r,Math.Sin(a0)*r*EllipseRatio);
     var p1=ToScreen(Math.Cos(a1)*r,Math.Sin(a1)*r*EllipseRatio);
     context.DrawLine(pens[s],p0,p1);
    }
   }

   // Minimalist hollow orbital node + center dot
   double outerR=active?8.6:6.6;
   double innerR=active?2.9:2.2;
   context.DrawEllipse(surface,active?t.NodeHoverPen:t.NodePen,pos,outerR,outerR);
   context.DrawEllipse(t.Brush,null,pos,innerR,innerR);
  }
 }

 void DrawFlyers() {
  using var context=flyersVisual.RenderOpen();
  if(flyers.Count==0||radius<=0)return;
  foreach(var f in flyers) {
   for(int s=1;s<f.Trail.Count;s++) {
    double p=s/(double)f.Trail.Count;
    byte a=(byte)Math.Clamp(Math.Round(Math.Pow(p,2)*f.Life*0.75*255),0,255);
    if(a==0)continue;
    var pen=new Pen(new SolidColorBrush(Color.FromArgb(a,f.Color.R,f.Color.G,f.Color.B)),Math.Max(0.6,p*2.6)){
     StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round
    };
    context.DrawLine(pen,ToScreen(f.Trail[s-1].X,f.Trail[s-1].Y),ToScreen(f.Trail[s].X,f.Trail[s].Y));
   }
   byte alpha=(byte)Math.Clamp(Math.Round(f.Life*255),0,255);
   var headBrush=new SolidColorBrush(Color.FromArgb(alpha,f.Color.R,f.Color.G,f.Color.B));
   var headPen=new Pen(headBrush,1.4);
   double scale=Math.Max(.35,f.Life);
   var pHead=ToScreen(f.Lx,f.Ly);
   context.DrawEllipse(surface,headPen,pHead,6.6*scale,6.6*scale);
   context.DrawEllipse(headBrush,null,pHead,2.2*scale,2.2*scale);
  }
 }

 void DrawDisc() {
  if(palette==null||radius<=0)return;
  using var context=disc.RenderOpen();
  bool coreActive=hoverIndex==-1;
  context.DrawEllipse(surface,discOutline,center,coreActive?19:17,coreActive?19:17);
  DrawArc(context,center,coreActive?10:8,0,Math.Tau*.83);
  context.DrawEllipse(Marker,null,center,coreActive?4.5:3.5,coreActive?4.5:3.5);
 }

 void DrawChainArc() {
  using var context=chainArc.RenderOpen();
  if(state==OrbitalRuntimeState.Chain&&radius>0)DrawArc(context,center,radius*1.08,-Math.PI/2,Math.Tau*(Phase%5)/5);
 }

 void DrawArc(DrawingContext context,Point c,double r,double start,double sweep) {
  if(sweep<=0)return;
  var geometry=new StreamGeometry();
  using(var path=geometry.Open()) {
   path.BeginFigure(PointOnCircle(c,r,start),false,false);
   path.ArcTo(PointOnCircle(c,r,start+sweep),new Size(r,r),0,sweep>Math.PI,SweepDirection.Clockwise,true,false);
  }
  geometry.Freeze();
  context.DrawGeometry(null,arcPen,geometry);
 }

 static Point ToScreen(Point center,double lx,double ly)
  =>new(center.X+lx*CosTilt-ly*SinTilt,center.Y+lx*SinTilt+ly*CosTilt);
 Point ToScreen(double lx,double ly)=>ToScreen(center,lx,ly);
 static Point PointOnCircle(Point c,double r,double angle)=>new(c.X+Math.Cos(angle)*r,c.Y+Math.Sin(angle)*r);
 static SolidColorBrush Solid(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
 static Pen Stroke(Brush brush,double thickness,DashStyle dash=null) {
  var pen=new Pen(brush,thickness);
  if(dash!=null)pen.DashStyle=dash;
  pen.Freeze();return pen;
 }
}
