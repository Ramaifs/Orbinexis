using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
namespace Studio;
public static class MenuVisuals {
 const int PreviewCacheLimit=96;
 static readonly Dictionary<string,BitmapSource> images=new(StringComparer.OrdinalIgnoreCase);
 static readonly Queue<string> imageOrder=new();
 internal static void ClearPreviewCache() {
  images.Clear();
  imageOrder.Clear();
 }
 static BitmapSource PreviewBitmap(string file) {
  if(images.TryGetValue(file,out var cached))return cached;
  using var stream=File.OpenRead(file);
  var bitmap=new BitmapImage();
  bitmap.BeginInit();
  bitmap.CacheOption=BitmapCacheOption.OnLoad;
  var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
  var frame=decoder.Frames[0];
  if(frame.PixelWidth>=frame.PixelHeight)bitmap.DecodePixelWidth=96;
  else bitmap.DecodePixelHeight=96;
  stream.Position=0;
  bitmap.StreamSource=stream;
  bitmap.EndInit();
  bitmap.Freeze();
  if(imageOrder.Count==PreviewCacheLimit)images.Remove(imageOrder.Dequeue());
  imageOrder.Enqueue(file);
  images.Add(file,bitmap);
  return bitmap;
 }
 public static string AssetsRoot{get;set;}=AppContext.BaseDirectory;
 public static bool HasChevron(JsonObject sector)=>sector["function"]?.ToString()=="submenu"&&sector["params"]?["isBack"]?.ToString()!="true";
 public static DataTemplate LabelTemplate(JsonObject sector,string color,string directory,bool showIcon,string iconColor=null,string displayText=null,double scale=1,MenuAppearance.Colors appearance=null,bool active=false) {
  var panel=new FrameworkElementFactory(typeof(DockPanel));
  if(HasChevron(sector)) {
   var arrow=new FrameworkElementFactory(typeof(TextBlock));arrow.SetValue(TextBlock.TextProperty,"›");arrow.SetValue(DockPanel.DockProperty,Dock.Right);
   arrow.SetValue(FrameworkElement.WidthProperty,24*scale);arrow.SetValue(TextBlock.FontSizeProperty,20*scale);
   arrow.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Right);arrow.SetValue(TextBlock.ForegroundProperty,StudioTheme.Brush(color));
   arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);panel.AppendChild(arrow);
  }
  if(showIcon) {
   var source=Image(sector,iconColor??color,directory);
   bool useBadge=appearance is {RuntimeStyle:"modern",IconBadge:true};
   double iconDim=useBadge?Math.Clamp(source.Width,14,22)*scale:source.Width*scale;
   var icon=new FrameworkElementFactory(source.GetType());
   icon.SetValue(FrameworkElement.WidthProperty,iconDim);icon.SetValue(FrameworkElement.HeightProperty,iconDim);
   icon.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
   if(source is Image image)icon.SetValue(System.Windows.Controls.Image.SourceProperty,image.Source);
   if(source is Rectangle rect){icon.SetValue(Shape.FillProperty,rect.Fill);icon.SetValue(UIElement.OpacityMaskProperty,rect.OpacityMask);}
   if(source is TextBlock glyph){icon.SetValue(TextBlock.TextProperty,glyph.Text);icon.SetValue(TextBlock.FontSizeProperty,(useBadge?16:21)*scale);icon.SetValue(TextBlock.ForegroundProperty,glyph.Foreground);icon.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);}
   if(useBadge) {
    string badgeAccent=MenuAppearance.SectorAccent(sector,appearance);
    double badgeSize=Math.Max(20*scale,iconDim+10*scale);
    var badge=new FrameworkElementFactory(typeof(Border));
    badge.SetValue(FrameworkElement.WidthProperty,badgeSize);badge.SetValue(FrameworkElement.HeightProperty,badgeSize);
    badge.SetValue(Border.CornerRadiusProperty,new CornerRadius(Math.Clamp(appearance.Radius*.75,3,10)*scale));
    badge.SetValue(Border.BackgroundProperty,StudioTheme.Brush(StudioColor.Mix(appearance.Background,badgeAccent,active?.32:.18)));
    badge.SetValue(Border.BorderBrushProperty,StudioTheme.Brush(StudioColor.Mix(appearance.Background,badgeAccent,active?.58:.28)));
    badge.SetValue(Border.BorderThicknessProperty,new Thickness(1*scale));
    badge.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,8*scale,0));
    badge.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
    icon.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
    badge.AppendChild(icon);
    panel.AppendChild(badge);
   } else {
    icon.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,6*scale,0));
    panel.AppendChild(icon);
   }
  }
  var text=new FrameworkElementFactory(typeof(TextBlock));
  if(displayText==null)text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());else text.SetValue(TextBlock.TextProperty,displayText);
  text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
  text.SetValue(TextBlock.ForegroundProperty,StudioTheme.Brush(color));text.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);panel.AppendChild(text);
  return new DataTemplate{VisualTree=panel};
 }
 public static FrameworkElement Content(JsonObject sector,string label,string color,string projectDirectory=null,bool icon=true,string iconColor=null) {
  var panel=new Grid();panel.ColumnDefinitions.Add(new(){Width=new GridLength(icon?34:0)});panel.ColumnDefinitions.Add(new());panel.ColumnDefinitions.Add(new(){Width=new GridLength(HasChevron(sector)?24:0)});
  if(icon)panel.Children.Add(Image(sector,iconColor??color,projectDirectory));
  var text=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Foreground=StudioTheme.Brush(color)};
  Grid.SetColumn(text,1);panel.Children.Add(text);
  if(HasChevron(sector)) {
   var arrow=new TextBlock{Text="›",FontSize=20,Foreground=StudioTheme.Brush(color),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
   Grid.SetColumn(arrow,2);panel.Children.Add(arrow);
  }
  return panel;
 }
 public static FrameworkElement Image(JsonObject sector,string color,string projectDirectory=null){var icon=sector["icon"];double size=icon?["size"] is JsonValue value&&value.TryGetValue<int>(out int pixels)?Math.Clamp(pixels,12,32):24;string tint=icon?["tintColor"]?.ToString();if(MenuAppearance.Color(tint))color=tint;string file=IconFiles.Resolve(projectDirectory,AssetsRoot,sector["icon"]?["filePath"]?.ToString());if(file!=null&&IconFiles.Png(file)){try{var source=PreviewBitmap(file);if(sector["icon"]?["WBOnly"]?.ToString().Equals("true",StringComparison.OrdinalIgnoreCase)==true)return new Rectangle{Width=size,Height=size,Fill=StudioTheme.Brush(color),OpacityMask=new ImageBrush(source){Stretch=Stretch.Uniform},VerticalAlignment=VerticalAlignment.Center};return new Image{Source=source,Width=size,Height=size,Stretch=Stretch.Uniform};}catch(Exception e)when(e is IOException or NotSupportedException or FileFormatException){}}
  return new TextBlock{Width=size,Height=size,Text=sector["params"]?["isBack"]?.ToString().Equals("true",StringComparison.OrdinalIgnoreCase)==true?"‹":sector["function"]?.ToString()=="submenu"?"›":sector["function"]?.ToString()=="openFolder"?"▱":sector["function"]?.ToString()=="mediaControl"?"♫":"▣",Foreground=StudioTheme.Brush(color),FontSize=21,VerticalAlignment=VerticalAlignment.Center};
 }
 internal static FrameworkElement RuntimeContent(JsonObject sector,string label,string color,string iconColor,string directory,double scale,MenuAppearance.Colors appearance=null,bool active=false) {
  var content=(Grid)Content(sector,label,color,directory,iconColor:iconColor);
  var icon=(FrameworkElement)content.Children[0];
  if(icon is TextBlock glyph) {
   string action=sector["params"]?["isBack"]?.ToString()=="true"?"back":
    sector["icon"]?["symbol"]?.ToString() is { Length:>0 } symbol?symbol:sector["function"]?.ToString();
   string data=action switch {
    "back"=>"M13 1 L5 9 L13 17",
    "openFolder"=>"M1 5 V1 H8 L11 5 H18 V17 H1 Z",
    "openURL"=>"M11 11 A5.5 5 0 1 1 0 11 A5.5 5 0 1 1 11 11 M18 6 A5.5 5 0 1 1 7 6 A5.5 5 0 1 1 18 6 M6 11 L12 6",
    "submenu"=>"M4 1 L12 9 L4 17",
    _=>"M1 2 H17 M1 9 H13 M1 16 H17"
   };
   var canvas=new Canvas{Width=20,Height=20};
   canvas.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=glyph.Foreground,StrokeThickness=2});
   icon=new Viewbox{Width=20,Height=20,Child=canvas};
   content.Children.RemoveAt(0);content.Children.Insert(0,icon);
  }
  double requestedSize=sector["icon"]?["size"] is JsonValue size&&size.TryGetValue<double>(out double pixels)?pixels:0;
  bool useBadge=appearance is {RuntimeStyle:"modern",IconBadge:true};
  if(useBadge) {
   string badgeAccent=MenuAppearance.SectorAccent(sector,appearance);
   content.Children.RemoveAt(0);
   double iconDim=(requestedSize>0?Math.Clamp(requestedSize,14,24):18)*scale;
   icon.Width=iconDim;icon.Height=iconDim;
   icon.HorizontalAlignment=HorizontalAlignment.Center;icon.VerticalAlignment=VerticalAlignment.Center;
   double badgeSize=Math.Max(22,iconDim+10*scale);
   var badgeFill=StudioTheme.Brush(StudioColor.Mix(appearance.Background,badgeAccent,active?.32:.18));
   var badgeBorder=StudioTheme.Brush(StudioColor.Mix(appearance.Background,badgeAccent,active?.58:.28));
   var badge=new Border{
    Width=badgeSize,Height=badgeSize,CornerRadius=new CornerRadius(Math.Clamp(appearance.Radius*.75,3,10)*scale),
    Background=badgeFill,BorderBrush=badgeBorder,BorderThickness=new Thickness(1*scale),
    HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Child=icon
   };
   content.Children.Insert(0,badge);
   content.ColumnDefinitions[0].Width=new GridLength(badgeSize+9*scale);
  } else {
   icon.Width*=scale;icon.Height*=scale;
   icon.HorizontalAlignment=HorizontalAlignment.Left;icon.VerticalAlignment=VerticalAlignment.Center;
   content.ColumnDefinitions[0].Width=new GridLength((requestedSize>0?requestedSize+6:30)*scale);
  }
  content.ColumnDefinitions[2].Width=new GridLength((HasChevron(sector)?24:0)*scale);
  if(content.Children.Count==3)((TextBlock)content.Children[2]).FontSize=20*scale;
  return content;
 }
 internal static void DrawModernBackdrop(Canvas preview,Point center,double hubRadius,double dialRadius,IReadOnlyList<(Rect Bounds,bool Active)> cards,MenuAppearance.Colors colors,double scale) {
  var visual=new DialLayer(center,hubRadius,dialRadius,cards,colors,scale){
   Width=preview.ActualWidth>0?preview.ActualWidth:1000,
   Height=preview.ActualHeight>0?preview.ActualHeight:1000,
   IsHitTestVisible=false
  };
  preview.Children.Add(visual);
  DrawRing(preview,center,hubRadius,colors,scale);
 }
 internal static void DrawDirectionCone(Canvas preview,Point center,double coneLength,Rect card,MenuAppearance.Colors colors) {
  var delta=new Point(card.Left+card.Width/2,card.Top+card.Height/2)-center;
  double angle=Math.Atan2(delta.Y,delta.X);
  var accent=StudioTheme.Brush(colors.Accent).Color;
  Point At(double a,double r)=>center+new Vector(Math.Cos(a),Math.Sin(a))*r;
  var end=At(angle,coneLength);
  var wedge=new StreamGeometry();
  using(var g=wedge.Open()){g.BeginFigure(center,true,true);g.LineTo(At(angle-.34,coneLength),true,false);g.LineTo(At(angle+.34,coneLength),true,false);}
  wedge.Freeze();
  var fill=new LinearGradientBrush(Color.FromArgb(68,accent.R,accent.G,accent.B),Color.FromArgb(0,accent.R,accent.G,accent.B),center,end){MappingMode=BrushMappingMode.Absolute};
  fill.Freeze();
  preview.Children.Add(new System.Windows.Shapes.Path{Data=wedge,Fill=fill,IsHitTestVisible=false});
 }
 internal static Brush CardSurfaceBrush(MenuAppearance.Colors colors,JsonObject sector,bool active) {
  string accent=MenuAppearance.SectorAccent(sector,colors);
  bool hasOwn=MenuAppearance.HasSectorColor(sector);
  int alpha=active?colors.SelectedFillAlpha:colors.FillAlpha;
  bool isModern=colors.RuntimeStyle=="modern";
  if(colors.CardStyle=="glass") {
   // Liquid Glass (Glass Dock reference): translucent glossy body + top frost highlight + soft lower refraction.
   byte topA=(byte)Math.Clamp(Math.Round(alpha*(active?0.78:0.64)+26),24,235);
   byte midA=(byte)Math.Clamp(Math.Round(alpha*(active?0.58:0.44)),16,215);
   byte botA=(byte)Math.Clamp(Math.Round(alpha*(active?0.68:0.52)+14),20,225);
   var cTop=StudioColor.FromHex(StudioColor.Mix(StudioColor.Mix(colors.Background,accent,active?0.30:(hasOwn?0.24:0.10)),"#FFFFFF",active?0.26:0.20));
   var cMid=StudioColor.FromHex(StudioColor.Mix(colors.Background,accent,active?0.28:(hasOwn?0.22:0.08)));
   var cBot=StudioColor.FromHex(StudioColor.Mix(StudioColor.Mix(colors.Background,accent,active?0.22:(hasOwn?0.18:0.06)),"#FFFFFF",0.12));
   var b=new LinearGradientBrush {
    StartPoint=new Point(0.05,0),EndPoint=new Point(0.35,1),
    GradientStops=new GradientStopCollection {
     new GradientStop(Color.FromArgb(topA,cTop.R,cTop.G,cTop.B),0.0),
     new GradientStop(Color.FromArgb(midA,cMid.R,cMid.G,cMid.B),0.46),
     new GradientStop(Color.FromArgb(botA,cBot.R,cBot.G,cBot.B),1.0)
    }
   };
   b.Freeze();return b;
  }
  if(colors.CardStyle=="tinted") {
   string fillHex=StudioColor.Mix(colors.Background,accent,active?0.86:(hasOwn?0.74:0.64));
   var cTop=StudioColor.FromHex(StudioColor.Mix(fillHex,"#FFFFFF",active?0.14:0.08));
   var cBot=StudioColor.FromHex(StudioColor.Mix(fillHex,"#000000",0.12));
   byte a=(byte)Math.Clamp(alpha,30,255);
   var b=new LinearGradientBrush(Color.FromArgb(a,cTop.R,cTop.G,cTop.B),Color.FromArgb(a,cBot.R,cBot.G,cBot.B),90);
   b.Freeze();return b;
  }
  if(colors.CardStyle=="transparent") {
   byte a=(byte)Math.Clamp(Math.Round((alpha/255.0)*(active?96:(hasOwn?48:26))),0,130);
   var c=StudioColor.FromHex(active||hasOwn?StudioColor.Mix(colors.Background,accent,active?0.45:0.35):colors.Background);
   var b=new SolidColorBrush(Color.FromArgb(a,c.R,c.G,c.B));b.Freeze();return b;
  }
  // Classic card surface
  string bgHex=colors.Background;
  if(active&&isModern&&colors.CardTintPercent>0)bgHex=StudioColor.Mix(bgHex,accent,colors.CardTintPercent/100.0);
  else if(hasOwn)bgHex=StudioColor.Mix(bgHex,accent,active?0.26:0.14);
  return StudioTheme.Brush($"#{(byte)Math.Clamp(alpha,0,255):X2}"+bgHex[1..]);
 }
 internal static Brush CardBorderBrush(MenuAppearance.Colors colors,JsonObject sector,bool active) {
  string accent=MenuAppearance.SectorAccent(sector,colors);
  bool hasOwn=MenuAppearance.HasSectorColor(sector);
  bool isModern=colors.RuntimeStyle=="modern";
  if(colors.CardStyle=="glass") {
   var acc=StudioColor.FromHex(accent);
   Color topC=active?Color.FromArgb(245,acc.R,acc.G,acc.B):(hasOwn?Color.FromArgb(185,acc.R,acc.G,acc.B):Color.FromArgb(148,255,255,255));
   Color midC=active?Color.FromArgb(175,acc.R,acc.G,acc.B):Color.FromArgb(68,255,255,255);
   Color botC=active?Color.FromArgb(215,acc.R,acc.G,acc.B):(hasOwn?Color.FromArgb(125,acc.R,acc.G,acc.B):Color.FromArgb(110,255,255,255));
   var b=new LinearGradientBrush {
    StartPoint=new Point(0,0),EndPoint=new Point(0.4,1),
    GradientStops=new GradientStopCollection {
     new GradientStop(topC,0.0),new GradientStop(midC,0.5),new GradientStop(botC,1.0)
    }
   };
   b.Freeze();return b;
  }
  if(colors.CardStyle=="tinted") {
   string rim=StudioColor.Mix(accent,"#FFFFFF",active?0.58:0.24);
   return StudioTheme.Brush(rim);
  }
  if(colors.CardStyle=="transparent") {
   var acc=StudioColor.FromHex(accent);
   var b=new SolidColorBrush(Color.FromArgb(active?(byte)255:(hasOwn?(byte)185:(byte)115),acc.R,acc.G,acc.B));
   b.Freeze();return b;
  }
  if(active)return StudioTheme.Brush(accent);
  if(hasOwn)return StudioTheme.Brush(StudioColor.Mix(colors.Background,accent,0.58));
  string idleHex=isModern?StudioColor.Mix(colors.Background,accent,.24):"#353C46";
  return StudioTheme.Brush(idleHex);
 }
 internal static string CardTextHex(MenuAppearance.Colors colors,JsonObject sector,bool active) {
  if(colors.CardStyle=="tinted") {
   string accent=MenuAppearance.SectorAccent(sector,colors);
   string fillHex=StudioColor.Mix(colors.Background,accent,active?0.86:0.68);
   return StudioColor.Contrast("#FFFFFF",fillHex)>=3.6?"#FFFFFF":"#141820";
  }
  return colors.Text;
 }
 internal static void DrawRingNode(Canvas preview,Point center,double dialRadius,Rect card,MenuAppearance.Colors colors,double scale,string accentOverride=null) {
  var delta=new Point(card.Left+card.Width/2,card.Top+card.Height/2)-center;
  double angle=Math.Atan2(delta.Y,delta.X);
  var pt=center+new Vector(Math.Cos(angle),Math.Sin(angle))*dialRadius;
  double r=4.2*scale;
  var dot=new Ellipse{Width=r*2,Height=r*2,Fill=StudioTheme.Brush(accentOverride??colors.LineColor),Stroke=StudioTheme.Brush(colors.Background),StrokeThickness=2*scale,IsHitTestVisible=false};
  Canvas.SetLeft(dot,pt.X-r);Canvas.SetTop(dot,pt.Y-r);preview.Children.Add(dot);
 }
 internal static void DrawCardBorderFX(Canvas preview,Rect card,MenuAppearance.Colors colors,double scale,string accentOverride=null) {
  string accHex=accentOverride??colors.Accent;
  if(colors.BorderStyle=="double") {
   var accent=StudioTheme.Brush(accHex).Color;
   var outer=new Border{
    Width=card.Width+8*scale,Height=card.Height+8*scale,
    CornerRadius=new CornerRadius((colors.Radius+4)*scale),
    BorderBrush=new SolidColorBrush(Color.FromArgb(120,accent.R,accent.G,accent.B)),
    BorderThickness=new Thickness(1.4*scale),IsHitTestVisible=false
   };
   Canvas.SetLeft(outer,card.Left-4*scale);Canvas.SetTop(outer,card.Top-4*scale);preview.Children.Add(outer);
  } else if(colors.BorderStyle=="glow"&&colors.SelectedAlpha>0) {
   DrawCardHalo(preview,card,colors,accHex);
  }
 }
 internal static void DrawAutoHotPieWheel(Canvas preview,Point center,double innerR,double thickness,int count,int activeIndex,double angleOffset,MenuAppearance.Colors colors,double scale) {
  double outerR=innerR+thickness;
  var bg=StudioTheme.Brush($"#E6{colors.Background[1..]}");
  var acc=StudioTheme.Brush(colors.Accent);
  var ring=new Ellipse{Width=outerR*2,Height=outerR*2,Fill=bg,Stroke=acc,StrokeThickness=Math.Max(1.5,2*scale),IsHitTestVisible=false};
  Canvas.SetLeft(ring,center.X-outerR);Canvas.SetTop(ring,center.Y-outerR);preview.Children.Add(ring);
  if(count>0&&activeIndex>0&&activeIndex<=count) {
   double step=360.0/count;
   double startDeg=(activeIndex-1)*step+angleOffset-90;
   double a0=startDeg*Math.PI/180,a1=(startDeg+step)*Math.PI/180;
   Point Pt(double a,double r)=>center+new Vector(Math.Cos(a),Math.Sin(a))*r;
   var seg=new StreamGeometry();
   using(var g=seg.Open()) {
    g.BeginFigure(Pt(a0,innerR),true,true);
    g.LineTo(Pt(a0,outerR),true,false);
    g.ArcTo(Pt(a1,outerR),new Size(outerR,outerR),0,step>180,SweepDirection.Clockwise,true,false);
    g.LineTo(Pt(a1,innerR),true,false);
    g.ArcTo(Pt(a0,innerR),new Size(innerR,innerR),0,step>180,SweepDirection.Counterclockwise,true,false);
   }
   seg.Freeze();
   preview.Children.Add(new System.Windows.Shapes.Path{Data=seg,Fill=acc,Opacity=0.88,IsHitTestVisible=false});
  }
  var hole=new Ellipse{Width=innerR*2,Height=innerR*2,Fill=StudioTheme.Brush($"#CC{colors.Background[1..]}"),Stroke=StudioTheme.Brush("#55FFFFFF"),StrokeThickness=1*scale,IsHitTestVisible=false};
  Canvas.SetLeft(hole,center.X-innerR);Canvas.SetTop(hole,center.Y-innerR);preview.Children.Add(hole);
 }
 sealed class DialLayer(Point center,double hub,double dial,IReadOnlyList<(Rect Bounds,bool Active)> cards,MenuAppearance.Colors colors,double scale):FrameworkElement {
  protected override void OnRender(DrawingContext dc) {
   var accent=StudioTheme.Brush(colors.Accent).Color;
   SolidColorBrush Ink(byte alpha){var b=new SolidColorBrush(Color.FromArgb(alpha,accent.R,accent.G,accent.B));b.Freeze();return b;}
   Point At(double a,double r)=>center+new Vector(Math.Cos(a),Math.Sin(a))*r;
   if(colors.HubGlow) {
    double glowR=Math.Max(dial*1.48,hub*2.6);
    var glow=new RadialGradientBrush(Color.FromArgb(46,accent.R,accent.G,accent.B),Color.FromArgb(0,accent.R,accent.G,accent.B));
    glow.Freeze();
    dc.DrawEllipse(glow,null,center,glowR,glowR);
   }
   if(colors.DialEnabled&&dial>hub+4) {
    var dash=new Pen(Ink(52),1*scale){DashStyle=new DashStyle(new double[]{3,6},0)};dash.Freeze();
    foreach(double r in new[]{dial*.67,dial*1.18})dc.DrawEllipse(null,dash,center,r,r);
    var mainPen=new Pen(Ink(58),1*scale);mainPen.Freeze();
    dc.DrawEllipse(null,mainPen,center,dial,dial);
    var tickPen=new Pen(Ink(92),.9*scale);tickPen.Freeze();
    for(int i=0;i<120;i++) {
     double a=i*Math.PI/60;
     dc.DrawLine(tickPen,At(a,dial),At(a,dial-(i%5==0?6:2)*scale));
    }
    foreach(var (box,active) in cards) {
     var link=RadialLayout.Connector(center,hub+3*scale,box);
     if(link==null)continue;
     var (start,end)=link.Value;
     if(!active){dc.DrawLine(dash,start,end);continue;}
     if(colors.ConeEnabled)DrawCone(dc,accent,end,dial*1.22);
    }
   } else if(colors.ConeEnabled) {
    foreach(var (box,active) in cards) {
     if(!active)continue;
     var link=RadialLayout.Connector(center,hub+3*scale,box);
     if(link!=null)DrawCone(dc,accent,link.Value.End,Math.Max(dial,hub*2.2));
    }
   }
   // Double-ring hub backdrop
   double outerHub=hub+3*scale;
   var hubFill=StudioTheme.Brush($"#E8{colors.Background[1..]}");
   var outerPen=new Pen(Ink(95),1*scale);outerPen.Freeze();
   dc.DrawEllipse(hubFill,outerPen,center,outerHub,outerHub);
   var innerPen=new Pen(Ink(165),1.2*scale);innerPen.Freeze();
   dc.DrawEllipse(Ink(32),innerPen,center,hub,hub);
  }
  void DrawCone(DrawingContext dc,Color accent,Point end,double coneLen) {
   double angle=Math.Atan2(end.Y-center.Y,end.X-center.X);
   Point At(double a,double r)=>center+new Vector(Math.Cos(a),Math.Sin(a))*r;
   var wedge=new StreamGeometry();
   using(var g=wedge.Open()){g.BeginFigure(center,true,true);g.LineTo(At(angle-.34,coneLen),true,false);g.LineTo(At(angle+.34,coneLen),true,false);}
   wedge.Freeze();
   var grad=new LinearGradientBrush(Color.FromArgb(68,accent.R,accent.G,accent.B),Color.FromArgb(0,accent.R,accent.G,accent.B),center,end){MappingMode=BrushMappingMode.Absolute};
   grad.Freeze();
   dc.DrawGeometry(grad,null,wedge);
  }
 }
 internal static void DrawCenterPieEmblem(Canvas preview,Point center,double hubRadius,MenuAppearance.Colors colors,double scale) {
  double size=Math.Clamp(hubRadius*0.95,12,24);
  var path=new System.Windows.Shapes.Path{
   Data=Geometry.Parse("M12 3 A9 9 0 1 0 21 12 H12 Z M15 2 V9 H22 Q21 3 15 2"),
   Stroke=StudioTheme.Brush(colors.Text),StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
  };
  var c=new Canvas{Width=24,Height=24};c.Children.Add(path);
  var vb=new Viewbox{Width=size,Height=size,Child=c,IsHitTestVisible=false,Opacity=0.88};
  Canvas.SetLeft(vb,center.X-size/2);Canvas.SetTop(vb,center.Y-size/2);preview.Children.Add(vb);
 }
 internal static void DrawCenterMarker(Canvas preview,Point center,MenuAppearance.Colors colors,double scale) {
  var dot=new Ellipse{Width=6*scale,Height=6*scale,Fill=StudioTheme.Brush(colors.Accent),Opacity=.6,IsHitTestVisible=false};
  Canvas.SetLeft(dot,center.X-3*scale);Canvas.SetTop(dot,center.Y-3*scale);preview.Children.Add(dot);
 }
 internal static void DrawRing(Canvas preview,Point center,double radius,MenuAppearance.Colors colors,double scale) {
  var ring=new Ellipse{Width=2*radius,Height=2*radius,Fill=Brushes.Transparent,
   Stroke=StudioTheme.Brush(colors.Accent),StrokeThickness=2*scale,IsHitTestVisible=false};
  Canvas.SetLeft(ring,center.X-radius);Canvas.SetTop(ring,center.Y-radius);preview.Children.Add(ring);
 }
 internal static void DrawCardHalo(Canvas preview,Rect card,MenuAppearance.Colors colors,string accentOverride=null) {
  var accent=StudioTheme.Brush(accentOverride??colors.Accent).Color;
  var center=Color.FromArgb((byte)colors.SelectedAlpha,accent.R,accent.G,accent.B);
  var edge=Color.FromArgb(0,accent.R,accent.G,accent.B);
  var halo=new Ellipse{Width=1.44*card.Width,Height=2.7*card.Height,Fill=new RadialGradientBrush(center,edge),IsHitTestVisible=false};
  Canvas.SetLeft(halo,card.Left-.22*card.Width);Canvas.SetTop(halo,card.Top-.85*card.Height);preview.Children.Add(halo);
 }
 internal static void DrawDirection(Canvas preview,Point center,double radius,Rect card,MenuAppearance.Colors colors,double scale,string accentOverride=null) {
  var delta=new Point(card.Left+card.Width/2,card.Top+card.Height/2)-center;
  double angle=Math.Atan2(delta.Y,delta.X),arc=Math.PI/8;
  Point At(double a)=>center+new Vector(Math.Cos(a),Math.Sin(a))*radius;
  var path=new System.Windows.Shapes.Path{
   Data=new PathGeometry(new[]{new PathFigure(At(angle-arc),new[]{new ArcSegment(At(angle+arc),new Size(radius,radius),0,false,SweepDirection.Clockwise,true)},false)}),
   Stroke=StudioTheme.Brush(accentOverride??colors.Accent),StrokeThickness=4*scale,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
   IsHitTestVisible=false};
  preview.Children.Add(path);
 }
 internal static void DrawSelection(Canvas preview,Point center,double radius,Rect card,MenuAppearance.Colors colors,double scale,string accentOverride=null) {
  if(RadialLayout.Connector(center,radius,card) is not { } connector)return;
  var lineBrush=StudioTheme.Brush(accentOverride??colors.LineColor);
  void AddLine(double width,double opacity) {
   var line=new Line{X1=connector.Start.X,Y1=connector.Start.Y,X2=connector.End.X,Y2=connector.End.Y,Stroke=lineBrush,
    StrokeThickness=width*scale,Opacity=opacity,IsHitTestVisible=false};
   if(!colors.LineSmooth)RenderOptions.SetEdgeMode(line,EdgeMode.Aliased);
   preview.Children.Add(line);
  }
  if(colors.LineGlow) {
   AddLine(colors.LineWidth+8,colors.LineAlpha/3187.5);
   AddLine(colors.LineWidth+3,colors.LineAlpha/1275d);
  }
  AddLine(colors.LineWidth,colors.LineAlpha/255d);
 }
 public static Style CardStyle(int radius,string accent=MenuAppearance.DefaultAccent){var border=new FrameworkElementFactory(typeof(Border));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});border.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});border.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);var grid=new FrameworkElementFactory(typeof(Grid));grid.AppendChild(border);var outline=new FrameworkElementFactory(typeof(Border),"HoverOutline");outline.SetValue(Border.BorderBrushProperty,Brushes.Transparent);outline.SetValue(Border.BorderThicknessProperty,new Thickness(2));outline.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));outline.SetValue(UIElement.IsHitTestVisibleProperty,false);grid.AppendChild(outline);var template=new ControlTemplate(typeof(Button)){VisualTree=grid};foreach(var property in new[]{UIElement.IsMouseOverProperty,UIElement.IsKeyboardFocusedProperty}){var trigger=new Trigger{Property=property,Value=true};trigger.Setters.Add(new Setter(Border.BorderBrushProperty,StudioTheme.Brush(accent),"HoverOutline"));template.Triggers.Add(trigger);}var style=new Style(typeof(Button));style.Setters.Add(new Setter(Control.TemplateProperty,template));return style;}
 public static string Extract(string executable,string iconDirectory){if(!File.Exists(executable)||!(System.IO.Path.GetExtension(executable).ToLowerInvariant() is ".exe" or ".dll"))return null;uint n=ExtractIconEx(executable,0,out var large,out var small,1);try{var handle=large!=IntPtr.Zero?large:small;if(n==0||handle==IntPtr.Zero)return null;var bitmap=Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(32,32));var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));string name="apps/"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(executable))))[..20]+".png";string file=System.IO.Path.Combine(iconDirectory,name);Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));using var stream=File.Create(file);encoder.Save(stream);return name;}finally{if(large!=IntPtr.Zero)DestroyIcon(large);if(small!=IntPtr.Zero)DestroyIcon(small);}}
 [DllImport("shell32.dll",EntryPoint="ExtractIconExW",CharSet=CharSet.Unicode)]static extern uint ExtractIconEx(string file,int index,out IntPtr large,out IntPtr small,uint count);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
}
