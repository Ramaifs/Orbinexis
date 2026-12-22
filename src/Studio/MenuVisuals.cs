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
 public static DataTemplate LabelTemplate(JsonObject sector,string color,string directory,bool showIcon,string iconColor=null,string displayText=null,double scale=1) {
  var panel=new FrameworkElementFactory(typeof(DockPanel));
  if(HasChevron(sector)) {
   var arrow=new FrameworkElementFactory(typeof(TextBlock));arrow.SetValue(TextBlock.TextProperty,"›");arrow.SetValue(DockPanel.DockProperty,Dock.Right);
   arrow.SetValue(FrameworkElement.WidthProperty,24*scale);arrow.SetValue(TextBlock.FontSizeProperty,20*scale);
   arrow.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Right);arrow.SetValue(TextBlock.ForegroundProperty,StudioTheme.Brush(color));
   arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);panel.AppendChild(arrow);
  }
  if(showIcon) {
   var source=Image(sector,iconColor??color,directory);var icon=new FrameworkElementFactory(source.GetType());
   icon.SetValue(FrameworkElement.WidthProperty,source.Width*scale);icon.SetValue(FrameworkElement.HeightProperty,source.Height*scale);
   icon.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,6*scale,0));icon.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
   if(source is Image image)icon.SetValue(System.Windows.Controls.Image.SourceProperty,image.Source);
   if(source is Rectangle rect){icon.SetValue(Shape.FillProperty,rect.Fill);icon.SetValue(UIElement.OpacityMaskProperty,rect.OpacityMask);}
   if(source is TextBlock glyph){icon.SetValue(TextBlock.TextProperty,glyph.Text);icon.SetValue(TextBlock.FontSizeProperty,21*scale);icon.SetValue(TextBlock.ForegroundProperty,glyph.Foreground);}
   panel.AppendChild(icon);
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
 internal static FrameworkElement RuntimeContent(JsonObject sector,string label,string color,string iconColor,string directory,double scale) {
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
  icon.Width*=scale;icon.Height*=scale;
  icon.HorizontalAlignment=HorizontalAlignment.Left;icon.VerticalAlignment=VerticalAlignment.Center;
  double requestedSize=sector["icon"]?["size"] is JsonValue size&&size.TryGetValue<double>(out double pixels)?pixels:0;
  content.ColumnDefinitions[0].Width=new GridLength((requestedSize>0?requestedSize+6:30)*scale);
  content.ColumnDefinitions[2].Width=new GridLength((HasChevron(sector)?24:0)*scale);
  if(content.Children.Count==3)((TextBlock)content.Children[2]).FontSize=20*scale;
  return content;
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
 internal static void DrawCardHalo(Canvas preview,Rect card,MenuAppearance.Colors colors) {
  var accent=StudioTheme.Brush(colors.Accent).Color;
  var center=Color.FromArgb((byte)colors.SelectedAlpha,accent.R,accent.G,accent.B);
  var edge=Color.FromArgb(0,accent.R,accent.G,accent.B);
  var halo=new Ellipse{Width=1.44*card.Width,Height=2.7*card.Height,Fill=new RadialGradientBrush(center,edge),IsHitTestVisible=false};
  Canvas.SetLeft(halo,card.Left-.22*card.Width);Canvas.SetTop(halo,card.Top-.85*card.Height);preview.Children.Add(halo);
 }
 internal static void DrawDirection(Canvas preview,Point center,double radius,Rect card,MenuAppearance.Colors colors,double scale) {
  var delta=new Point(card.Left+card.Width/2,card.Top+card.Height/2)-center;
  double angle=Math.Atan2(delta.Y,delta.X),arc=Math.PI/8;
  Point At(double a)=>center+new Vector(Math.Cos(a),Math.Sin(a))*radius;
  var path=new System.Windows.Shapes.Path{
   Data=new PathGeometry(new[]{new PathFigure(At(angle-arc),new[]{new ArcSegment(At(angle+arc),new Size(radius,radius),0,false,SweepDirection.Clockwise,true)},false)}),
   Stroke=StudioTheme.Brush(colors.Accent),StrokeThickness=4*scale,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
   IsHitTestVisible=false};
  preview.Children.Add(path);
 }
 internal static void DrawSelection(Canvas preview,Point center,double radius,Rect card,MenuAppearance.Colors colors,double scale) {
  if(RadialLayout.Connector(center,radius,card) is not { } connector)return;
  void AddLine(double width,double opacity) {
   var line=new Line{X1=connector.Start.X,Y1=connector.Start.Y,X2=connector.End.X,Y2=connector.End.Y,Stroke=StudioTheme.Brush(colors.LineColor),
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
