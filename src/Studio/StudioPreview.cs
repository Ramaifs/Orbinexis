using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Studio;

public sealed partial class StudioWindow {
 SectorDrag dragPreview,pressedSector,carryingSector;
 int dragTarget=-1;
 SectorGhost ghost;
 readonly List<(int Slot,Rect Bounds)> previewSlots=new();
 List<(int Slot,Rect Bounds)> frozenSlots;
 Rect? selectedPreviewBounds;
 bool editorCanvasGuides=true;

 void ConfigureDrag() {
  preview.Background=Brushes.Transparent;
  foreach(var surface in new FrameworkElement[]{preview,sectors}) {
   surface.AllowDrop=true;
   surface.PreviewMouseLeftButtonDown+=(_,e)=>{
    pressedSector=null;
    var clicked=surface==preview?PreviewSector(e.OriginalSource as DependencyObject):RowSector(e.OriginalSource as DependencyObject);
    if(clicked==null||menus.Current==null)return;
    if(e.ClickCount==2){e.Handled=true;Guard(()=>ActivateSector(clicked));return;}
    dragStart=e.GetPosition(surface);
    if(clicked.Index>0)pressedSector=new(menus.Current.Menu,clicked.Index);
   };
   surface.PreviewMouseLeftButtonUp+=(_,_)=>pressedSector=null;
   surface.PreviewMouseMove+=(_,e)=>{
    if(e.LeftButton!=MouseButtonState.Pressed||pressedSector==null||!ReferenceEquals(pressedSector.Menu,menus.Current?.Menu))return;
    var point=e.GetPosition(surface);
    if(Math.Abs(point.X-dragStart.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(point.Y-dragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    var drag=pressedSector;pressedSector=null;e.Handled=true;StartSectorDrag(surface,drag);
   };
   surface.DragOver+=(_,e)=>HandleDrag(e,surface==preview,false);
   surface.Drop+=(_,e)=>HandleDrag(e,surface==preview,true);
   surface.DragLeave+=(_,e)=>{if(!new Rect(surface.RenderSize).Contains(e.GetPosition(surface)))ClearDragPreview();};
  }
 }
 Sector PreviewSector(DependencyObject source) {
  for(var visual=source;visual is Visual;visual=VisualTreeHelper.GetParent(visual))
   if(visual is Button{Tag:JsonObject node})return sectors.Items.OfType<Sector>().FirstOrDefault(item=>ReferenceEquals(item.Node,node));
  return null;
 }
 Sector RowSector(DependencyObject source)=>ItemsControl.ContainerFromElement(sectors,source) is ListBoxItem row?row.Content as Sector:null;

 void StartSectorDrag(FrameworkElement source,SectorDrag drag) {
  var root=(UIElement)((System.Windows.Documents.AdornerDecorator)Content).Child;
  var layer=AdornerLayer.GetAdornerLayer(root)??throw new InvalidOperationException("Не найден слой перетаскивания.");
  var sector=(Sector)sectors.Items[drag.Index];
  // Render the drag card directly. Capturing a live WPF button can preserve its
  // Canvas offset or pump messages during rendering, yielding an empty snapshot.
  var icon=MenuVisuals.Image(sector.Node,"#A6D85B",System.IO.Path.GetDirectoryName(document.FilePath)) as Image;
  ghost=new SectorGhost(root,sector.Node["label"]?.ToString()??sector.Name,icon?.Source){IsHitTestVisible=false};
  layer?.Add(ghost);
  carryingSector=drag;frozenSlots=previewSlots.ToList();
  var row=sectors.ItemContainerGenerator.ContainerFromIndex(drag.Index) as ListBoxItem;
  if(row!=null)row.Opacity=0;
  DrawPreview();UpdateDragGhost(null,EventArgs.Empty);
  ghost.UpdateLayout();Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render,new Action(()=>{}));
  CompositionTarget.Rendering+=UpdateDragGhost;
  GiveFeedbackEventHandler feedback=(_,_)=>{UpdateDragGhost(null,EventArgs.Empty);ghost?.UpdateLayout();Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render,new Action(()=>{}));};source.GiveFeedback+=feedback;
  try{DragDrop.DoDragDrop(source,drag,DragDropEffects.Move);}
  finally{
   CompositionTarget.Rendering-=UpdateDragGhost;source.GiveFeedback-=feedback;
   layer?.Remove(ghost);ghost=null;frozenSlots=null;carryingSector=null;
   if(row!=null)row.Opacity=1;
   ClearDragPreview();DrawPreview();
  }
 }
 void UpdateDragGhost(object sender,EventArgs e) {
  if(ghost!=null&&GetCursorPos(out var cursor))ghost.Move(((UIElement)ghost.AdornedElement).PointFromScreen(new Point(cursor.X,cursor.Y)));
 }
 int RadialTarget(Point point) {
  var slots=frozenSlots??previewSlots;
  if(slots.Count==0)return 0;
  if(slots[0].Bounds.Contains(point))return 0;
  double Distance(Rect bounds)=>(point-new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2)).Length;
  var nearest=slots.Where(slot=>slot.Slot>0).OrderBy(slot=>Distance(slot.Bounds)).FirstOrDefault();
  if(dragTarget>0&&dragTarget<slots.Count&&nearest.Slot!=dragTarget&&
     Distance(nearest.Bounds)+10>=Distance(slots[dragTarget].Bounds))return dragTarget;
  return nearest.Slot;
 }
 int ListTarget(DragEventArgs e) {
  double y=e.GetPosition(sectors).Y;
  for(int index=0;index<sectors.Items.Count;index++)
   if(sectors.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row) {
    double top=row.TranslatePoint(new Point(),sectors).Y-((row.RenderTransform as TranslateTransform)?.Y??0);
    if(y>=top&&y<top+row.ActualHeight)return index;
   }
  return 0;
 }
 void HandleDrag(DragEventArgs e,bool radial,bool drop) {
  e.Handled=true;e.Effects=DragDropEffects.None;
  if(e.Data.GetData(typeof(SectorDrag)) is not SectorDrag drag||!ReferenceEquals(drag.Menu,menus.Current?.Menu))return;
  int target=radial?RadialTarget(e.GetPosition(preview)):ListTarget(e);
  if(target<=0){ClearDragPreview();return;}
  e.Effects=DragDropEffects.Move;
  if(drop)CommitSectorMove(drag.Index,target);else ShowDragPreview(drag.Index,target);
 }
 void ShowDragPreview(int from,int target) {
  if(menus.Current==null||from<=0||target<=0||from>=sectors.Items.Count||target>=sectors.Items.Count)return;
  if(dragPreview?.Index==from&&dragTarget==target)return;
  frozenSlots??=previewSlots.ToList();
  dragPreview=new SectorDrag(menus.Current.Menu,from);dragTarget=target;DrawPreview();
  for(int i=1;i<sectors.Items.Count;i++)
   if(sectors.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem row)
    row.RenderTransform=new TranslateTransform(0,from<target&&i>from&&i<=target?-8:from>target&&i>=target&&i<from?8:0);
 }
 void ClearDragPreview() {
  if(dragPreview==null)return;
  dragPreview=null;dragTarget=-1;if(carryingSector==null)frozenSlots=null;
  for(int i=0;i<sectors.Items.Count;i++)
   if(sectors.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem row)row.RenderTransform=Transform.Identity;
  DrawPreview();
 }
 void CommitSectorMove(int from,int target){ClearDragPreview();Edit(menu=>MenuEditing.Move(menu,from,target));sectors.SelectedIndex=target;}

  sealed class SectorImageConverter(StudioWindow owner):System.Windows.Data.IValueConverter {
  public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>value is Sector s?owner.EditorIcon(s,16):null;
  public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
 }
 FrameworkElement EditorIcon(Sector item,double size) {
  var directory=System.IO.Path.GetDirectoryName(document.FilePath);
  var image=MenuVisuals.Image(item.Node,StudioTheme.Palette.Accent,directory);
  if(image is TextBlock) {
   var fallback=item.Index==0?"Управление/Меню":item.Node["function"]?.ToString() switch {
    "openFolder"=>"Файлы и текст/Папка","sendText"=>"Файлы и текст/Текст","submenu"=>"Файлы и текст/Слои","sendKey"=>"Управление/Клавиши","mediaControl"=>"Мультимедиа/Громкость","runFile"=>"Приложения/Терминал",_=>"Приложения/Приложения"};
   image=MenuVisuals.Image(new JsonObject{["icon"]=new JsonObject{["filePath"]="Orbinexis/"+fallback+".png"}},StudioTheme.Palette.Accent,directory);
  }
  image.Width=image.Height=size;image.VerticalAlignment=VerticalAlignment.Center;return image;
 }
 sealed class DialFace(Point center,double radius,double hub,string accent):FrameworkElement {
  public readonly List<(Rect Box,bool Active)> Rays=new();
  protected override void OnRender(DrawingContext dc) {
   if(radius<2)return;
   var color=StudioTheme.Brush(accent).Color;
   SolidColorBrush Ink(byte alpha)=>new(Color.FromArgb(alpha,color.R,color.G,color.B));
   Point At(double angle,double length)=>center+new Vector(Math.Cos(angle),Math.Sin(angle))*length;
   var glow=new RadialGradientBrush(Ink(52).Color,Ink(0).Color);
   dc.DrawEllipse(glow,null,center,radius*1.65,radius*1.65);
   var dash=new Pen(Ink(55),1){DashStyle=new DashStyle(new double[]{3,6},0)};
   foreach(double r in new[]{radius*.67,radius*1.2})dc.DrawEllipse(null,dash,center,r,r);
   dc.DrawEllipse(null,new Pen(Ink(54),1),center,radius,radius);
   var tick=new Pen(Ink(95),.9);
   for(int i=0;i<120;i++){double a=i*Math.PI/60;dc.DrawLine(tick,At(a,radius),At(a,radius-(i%5==0?6:2)));}
   foreach(var (box,active) in Rays) {
    var link=RadialLayout.Connector(center,hub,box);if(link==null)continue;
    var (start,end)=link.Value;double angle=Math.Atan2(end.Y-center.Y,end.X-center.X);
    if(!active){dc.DrawLine(dash,start,end);continue;}
    var halo=new RadialGradientBrush(Ink(35).Color,Ink(0).Color);
    dc.DrawEllipse(halo,null,new Point(box.X+box.Width/2,box.Y+box.Height/2),box.Width*.75,box.Height*1.3);
    var wedge=new StreamGeometry();
    using(var g=wedge.Open()){g.BeginFigure(center,true,true);g.LineTo(At(angle-.34,radius*1.25),true,false);g.LineTo(At(angle+.34,radius*1.25),true,false);}
    dc.DrawGeometry(new LinearGradientBrush(Ink(65).Color,Ink(0).Color,center,end){MappingMode=BrushMappingMode.Absolute},null,wedge);
    dc.DrawLine(new Pen(Ink(44),7),start,end);dc.DrawLine(new Pen(Ink(255),2),start,end);
    dc.DrawEllipse(Ink(255),new Pen(StudioTheme.Brush(StudioTheme.Palette.Surface),2),At(angle,radius),4.2,4.2);
    var arc=new StreamGeometry();using(var g=arc.Open()){g.BeginFigure(At(angle-.45,hub+5),false,false);g.ArcTo(At(angle+.45,hub+5),new Size(hub+5,hub+5),0,false,SweepDirection.Clockwise,true,false);}
    dc.DrawGeometry(null,new Pen(Ink(255),4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},arc);
   }
   dc.DrawEllipse(StudioTheme.Brush(StudioTheme.Palette.Surface),new Pen(Ink(85),1),center,hub+3,hub+3);
   dc.DrawEllipse(Ink(37),new Pen(Ink(160),1),center,hub,hub);
  }
 }
 void DrawPreview() {
  RefreshPreviewStyle();
  var old=preview.Children.OfType<Button>().Where(b=>b.Tag is JsonObject)
   .ToDictionary(b=>(JsonObject)b.Tag,b=>new Point(Canvas.GetLeft(b),Canvas.GetTop(b)));
  preview.Children.Clear();previewSlots.Clear();selectedPreviewBounds=null;
  if(sectors.Items.Count==0||menus.Current==null||preview.ActualWidth<16||preview.ActualHeight<16)return;
  var menu=menus.Current.Menu;var colors=MenuAppearance.Resolve(document.Settings,menu);
  var items=sectors.Items.Cast<Sector>().ToList();
  var order=dragPreview==null?Enumerable.Range(0,items.Count).ToList():SectorPlacement.Order(items.Count,dragPreview.Index,dragTarget);
  bool multi=Phase6Features.RingsEnabled(menu);
  int Ring(int index)=>multi?Phase6Features.Ring(items[index].Node):0;
  var groups=order.Skip(1).GroupBy(Ring).ToDictionary(group=>group.Key,group=>group.ToList());
  double radius=Math.Clamp(GeometryValue(menu,"radius",40)+GeometryValue(menu,"thickness",10),6,450);
  double distance=RadialLayout.Distance(radius,GeometryValue(menu,"labelRadius",80),items.Count-1);
  if(editorCanvasGuides&&!multi)distance=Math.Max(distance,178);
  var radii=Phase6Features.Radii(menu);
  double angle=GeometryValue(menu,"pieAngle",0);
  double bottomReserve=preview.ActualHeight>220?54:0;
  double usableHeight=Math.Max(16,preview.ActualHeight-bottomReserve);
  var center=new Point(preview.ActualWidth/2,usableHeight/2);
  var cards=new Rect[order.Count];
  var labels=new string[order.Count];
  var appearance=document.Settings["global"]?["globalAppearance"];
  double fontSize=Math.Max(12,appearance?["fontSize"] is JsonNode fontValue?Phase6Features.Number(fontValue):12);
  string fontName=appearance?["font"]?.ToString();
  var typeface=new Typeface(string.IsNullOrWhiteSpace(fontName)?"Segoe UI":fontName);
  double pixelsPerDip=VisualTreeHelper.GetDpi(preview).PixelsPerDip;
  for(int slot=1;slot<order.Count;slot++) {
   int index=order[slot],ring=Ring(index);
   var group=groups[ring];
   var item=items[index].Node;
   string text=item["label"]?.ToString()??"";
   if(item["hotkey"]?.ToString() is {Length:>0} key)text+="  ["+key+"]";
   labels[slot]=text;
   double inset=(item["icon"]?["size"] is JsonNode size&&Phase6Features.Number(size)>0?Phase6Features.Number(size)+18:42);
   var measure=new FormattedText(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
    typeface,fontSize,Brushes.Black,pixelsPerDip);
   double rawWidth=Math.Ceiling(measure.WidthIncludingTrailingWhitespace+inset+16+(MenuVisuals.HasChevron(item)?24:0));
   double width=editorCanvasGuides?Math.Clamp(rawWidth,170,220):Math.Clamp(rawWidth,156,232);
   cards[slot]=RadialLayout.Card(new Point(),RadialLayout.Angle(group.IndexOf(index),group.Count,angle),
    multi?radii[Math.Clamp(ring,0,radii.Length-1)]:distance,width,editorCanvasGuides?54:Math.Max(colors.Height,Math.Ceiling(measure.Height+16)));
  }
  double extentX=cards.Skip(1).Select(c=>Math.Max(-c.Left,c.Right)).Append(radius).Max();
  double extentY=cards.Skip(1).Select(c=>Math.Max(-c.Top,c.Bottom)).Append(radius).Max();
  double scale=Math.Max(.01,Math.Min(1,Math.Min((center.X-10)/extentX,(center.Y-10)/extentY)));
  double dial=(multi?radii.Min():distance)*scale*.79,hubRadius=Math.Min(dial*.33,40);
  if(editorCanvasGuides&&!multi) {
   foreach(var card in cards.Skip(1)) {
    var box=new Rect(center.X+card.X*scale,center.Y+card.Y*scale,card.Width*scale,card.Height*scale);
    if(RadialLayout.Connector(center,hubRadius,box) is {} connector)dial=Math.Min(dial,(connector.End-center).Length-7);
   }
   dial=Math.Max(hubRadius+7,dial);
  }
  var face=new DialFace(center,dial,editorCanvasGuides?hubRadius:radius*scale,StudioTheme.Palette.Accent){Width=preview.ActualWidth,Height=preview.ActualHeight,IsHitTestVisible=false};
  preview.Children.Add(face);
  if(!editorCanvasGuides)MenuVisuals.DrawRing(preview,center,radius*scale,colors,scale);
  if(multi)foreach(double ringRadius in radii) {
   var guide=new Ellipse{Width=2*ringRadius*scale,Height=2*ringRadius*scale,Stroke=StudioTheme.Brush(colors.Accent),
    StrokeThickness=scale,Opacity=.35,StrokeDashArray=new DoubleCollection{3,5},IsHitTestVisible=false};
   Canvas.SetLeft(guide,center.X-ringRadius*scale);Canvas.SetTop(guide,center.Y-ringRadius*scale);preview.Children.Add(guide);
  }
  var occupied=new List<Rect>();
  var area=new Rect(8,8,Math.Max(16,preview.ActualWidth-16),Math.Max(16,usableHeight-16));
  occupied.Add(new Rect(center.X-radius*scale/2,center.Y-radius*scale/2,radius*scale,radius*scale));
  for(int slot=0;slot<order.Count;slot++) {
   var item=items[order[slot]];
   bool central=slot==0,selected=ReferenceEquals(sectors.SelectedItem,item);
   var unscaled=cards[slot];
   double hub=editorCanvasGuides?hubRadius*2:Math.Max(16,radius*scale*1.6);
   var bounds=central?new Rect(center.X-hub/2,center.Y-hub/2,hub,hub):
    RadialLayout.Place(new Rect(center.X+unscaled.X*scale,center.Y+unscaled.Y*scale,unscaled.Width*scale,unscaled.Height*scale),area,occupied,3*scale);
   if(frozenSlots!=null&&slot<frozenSlots.Count)bounds=frozenSlots[slot].Bounds;
   bool hidden=!central&&item.Node["visible"]?.GetValue<bool>()==false;
   if(!central&&!hidden)occupied.Add(bounds);
   previewSlots.Add((slot,bounds));
   if(selected)selectedPreviewBounds=bounds;
   if(hidden)continue;
   if((carryingSector??dragPreview)?.Index==item.Index)continue;
   bool disabled=item.Node["enabled"]?.ToString()=="false";
   bool active=selected&&!central&&!disabled&&highlight.IsChecked==true;
   bool emphasized=active;
   if(!central)face.Rays.Add((bounds,active&&editorCanvasGuides));
   if(!editorCanvasGuides&&emphasized&&colors.SelectedAlpha>0)MenuVisuals.DrawCardHalo(preview,bounds,colors);
   if(!editorCanvasGuides&&active&&colors.LineEnabled&&colors.LineAlpha>0)MenuVisuals.DrawSelection(preview,center,radius*scale,bounds,colors,scale);
   if(!editorCanvasGuides&&emphasized)MenuVisuals.DrawDirection(preview,center,radius*scale,bounds,colors,scale);
   var button=new Button{Content=item.Node["label"]?.ToString(),Tag=item.Node,Width=bounds.Width,Height=bounds.Height,ToolTip=item.Name,
    Opacity=disabled?.4:1,FontSize=Math.Max(8,(central?11:fontSize)*scale),FontFamily=typeface.FontFamily,Padding=new Thickness((central?4:9)*scale,3*scale,(central?4:7)*scale,3*scale),
    Background=central?Brushes.Transparent:StudioTheme.Brush($"#{(emphasized?colors.SelectedFillAlpha:colors.FillAlpha):X2}"+colors.Background[1..]),
    Foreground=StudioTheme.Brush(colors.Text),
    BorderBrush=central?Brushes.Transparent:StudioTheme.Brush(emphasized?colors.Accent:"#353C46"),
    BorderThickness=new Thickness(central?0:(emphasized?1.6:1)*scale)};
   if(!central)button.ContentTemplate=MenuVisuals.LabelTemplate(item.Node,colors.Text,
    System.IO.Path.GetDirectoryName(document.FilePath),scale>=.45,emphasized?colors.Accent:colors.Text,labels[slot],scale);
   else if(string.IsNullOrWhiteSpace(button.Content?.ToString()))button.Content="●";
   if(central) {
    var marker=new FrameworkElementFactory(typeof(Ellipse));marker.SetValue(WidthProperty,6*scale);marker.SetValue(HeightProperty,6*scale);
    marker.SetValue(Shape.FillProperty,StudioTheme.Brush(colors.Accent));marker.SetValue(OpacityProperty,.6);button.ContentTemplate=new DataTemplate{VisualTree=marker};
   }
   button.Style=central?(Style)FindResource("RadialCenter"):MenuVisuals.CardStyle((int)Math.Round(colors.Radius*scale),colors.Accent);
   if(editorCanvasGuides||central&&menus.CanReturn) {
    var p=StudioTheme.Palette;button.ContentTemplate=null;
    button.Foreground=StudioTheme.Brush(p.Text);
    button.Padding=new Thickness(0);
    if(central) {
     button.Content=SvgGlyph(menus.CanReturn?"M21 12 H3 M11 4 L3 12 11 20":"M12 3 A9 9 0 1 0 21 12 H12 Z M15 2 V9 H22 Q21 3 15 2",Math.Min(24,hub*.5));
     button.ToolTip=menus.CanReturn?"Двойной щелчок · вернуться в предыдущее меню":"Центр";
    } else {
     button.Style=MenuVisuals.CardStyle(10,p.Accent);
     button.Background=StudioTheme.Brush(emphasized?StudioColor.Mix(p.Surface,p.Accent,.21):StudioColor.Mix(p.Surface,p.Accent,.06));
     button.BorderBrush=StudioTheme.Brush(emphasized?p.Accent:StudioColor.Mix(p.Border,p.Accent,.15));
     button.BorderThickness=new Thickness(1);
     var row=new DockPanel{Margin=new Thickness(9*scale,0,9*scale,0)};
     row.Children.Add(new Border{Background=StudioTheme.Brush(StudioColor.Mix(p.Surface,p.Accent,emphasized?.32:.15)),CornerRadius=new CornerRadius(7),Width=29*scale,Height=29*scale,Margin=new Thickness(0,0,8*scale,0),Child=EditorIcon(item,17*scale)});
     if(MenuVisuals.HasChevron(item.Node)){var arrow=SvgGlyph("M9 5 L16 12 9 19",13*scale);DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);}
     row.Children.Add(new TextBlock{Text=item.Caption,VerticalAlignment=VerticalAlignment.Center,FontSize=Math.Max(8,13*scale),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
     button.Content=row;
    }
   }
   button.Click+=(_,_)=>sectors.SelectedItem=item;
   Canvas.SetLeft(button,bounds.X);Canvas.SetTop(button,bounds.Y);preview.Children.Add(button);
   if(dragPreview!=null&&old.TryGetValue(item.Node,out var before)){
    button.BeginAnimation(Canvas.LeftProperty,new DoubleAnimation(before.X,bounds.X,TimeSpan.FromMilliseconds(110)){FillBehavior=FillBehavior.Stop});
    button.BeginAnimation(Canvas.TopProperty,new DoubleAnimation(before.Y,bounds.Y,TimeSpan.FromMilliseconds(110)){FillBehavior=FillBehavior.Stop});
   }
  }
  if(previewZoom>1.01)CenterPreviewViewport();
 }
 [StructLayout(LayoutKind.Sequential)] struct CursorPoint {public int X,Y;}
 [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] static extern bool GetCursorPos(out CursorPoint point);
 sealed class SectorGhost(UIElement root,string label,ImageSource image):Adorner(root) {
  Point point;
  public void Move(Point next){if(next==point)return;point=next;InvalidateVisual();}
  protected override void OnRender(DrawingContext dc) {
   var text=new FormattedText(label,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
    new Typeface("Segoe UI"),13,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=240,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
   var bounds=new Rect(point.X+12,point.Y+14,text.Width+56,40);
   dc.DrawRoundedRectangle(StudioTheme.Brush("#32465C"),new Pen(StudioTheme.Brush("#A1C1F1"),1),bounds,8,8);
   if(image!=null)dc.DrawImage(image,new Rect(bounds.X+10,bounds.Y+8,24,24));
   dc.DrawText(text,new Point(bounds.X+42,bounds.Y+11));
  }
 }
}
