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
 Rect? selectedPreviewBounds,previewContentBounds;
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
 static Viewbox ColoredGlyph(string data,double size,string hex) {
  var c=new Canvas{Width=24,Height=24};
  c.Children.Add(new System.Windows.Shapes.Path{
   Data=Geometry.Parse(data),Stroke=StudioTheme.Brush(hex),StrokeThickness=1.8,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round
  });
  return new Viewbox{Width=size,Height=size,Child=c,IsHitTestVisible=false};
 }
 FrameworkElement EditorIcon(Sector item,double size,string colorOverride=null) {
  var directory=System.IO.Path.GetDirectoryName(document.FilePath);
  string tint=colorOverride??StudioTheme.Palette.Accent;
  var image=MenuVisuals.Image(item.Node,tint,directory);
  if(image is TextBlock) {
   var fallback=item.Index==0?"Управление/Меню":item.Node["function"]?.ToString() switch {
    "openFolder"=>"Файлы и текст/Папка","sendText"=>"Файлы и текст/Текст","submenu"=>"Файлы и текст/Слои","sendKey"=>"Управление/Клавиши","mediaControl"=>"Мультимедиа/Громкость","runFile"=>"Приложения/Терминал",_=>"Приложения/Приложения"};
   image=MenuVisuals.Image(new JsonObject{["icon"]=new JsonObject{["filePath"]="Orbinexis/"+fallback+".png"}},tint,directory);
  }
  image.Width=image.Height=size;image.VerticalAlignment=VerticalAlignment.Center;return image;
 }
 sealed class DialFace(Point center,double radius,double hub,MenuAppearance.Colors colors):FrameworkElement {
  public readonly List<(Rect Box,bool Active,string Accent)> Rays=new();
  protected override void OnRender(DrawingContext dc) {
   if(radius<2)return;
   var baseColor=StudioTheme.Brush(colors.Accent).Color;
   SolidColorBrush Ink(Color c,byte alpha){var b=new SolidColorBrush(Color.FromArgb(alpha,c.R,c.G,c.B));b.Freeze();return b;}
   Point At(double angle,double length)=>center+new Vector(Math.Cos(angle),Math.Sin(angle))*length;
   var bgBrush=StudioTheme.Brush($"#EB{colors.Background[1..]}");
   if(colors.HubGlow) {
    var glow=new RadialGradientBrush(Ink(baseColor,46).Color,Ink(baseColor,0).Color);
    glow.Freeze();
    dc.DrawEllipse(glow,null,center,radius*1.55,radius*1.55);
   }
   var dash=new Pen(Ink(baseColor,55),1){DashStyle=new DashStyle(new double[]{3,6},0)};dash.Freeze();
   if(colors.DialEnabled) {
    foreach(double r in new[]{radius*.67,radius*1.2})dc.DrawEllipse(null,dash,center,r,r);
    dc.DrawEllipse(null,new Pen(Ink(baseColor,58),1),center,radius,radius);
    var tick=new Pen(Ink(baseColor,92),.9);tick.Freeze();
    for(int i=0;i<120;i++){double a=i*Math.PI/60;dc.DrawLine(tick,At(a,radius),At(a,radius-(i%5==0?6:2)));}
   }
   foreach(var (box,active,rayAccent) in Rays) {
    var link=RadialLayout.Connector(center,hub+3,box);if(link==null)continue;
    var (start,end)=link.Value;double angle=Math.Atan2(end.Y-center.Y,end.X-center.X);
    if(!active){if(colors.DialEnabled)dc.DrawLine(dash,start,end);continue;}
    var rayColor=StudioTheme.Brush(rayAccent).Color;
    var lineColor=rayAccent!=colors.Accent?rayColor:StudioTheme.Brush(colors.LineColor).Color;
    if(colors.BorderStyle=="glow"&&colors.SelectedAlpha>0) {
     var halo=new RadialGradientBrush(Ink(rayColor,(byte)Math.Min(180,colors.SelectedAlpha+14)).Color,Ink(rayColor,0).Color);
     halo.Freeze();
     dc.DrawEllipse(halo,null,new Point(box.X+box.Width/2,box.Y+box.Height/2),box.Width*.75,box.Height*1.3);
    }
    if(colors.ConeEnabled) {
     var wedge=new StreamGeometry();
     using(var g=wedge.Open()){g.BeginFigure(center,true,true);g.LineTo(At(angle-.34,radius*1.25),true,false);g.LineTo(At(angle+.34,radius*1.25),true,false);}
     wedge.Freeze();
     dc.DrawGeometry(new LinearGradientBrush(Ink(rayColor,65).Color,Ink(rayColor,0).Color,center,end){MappingMode=BrushMappingMode.Absolute},null,wedge);
    }
    if(colors.LineEnabled&&colors.LineAlpha>0) {
     if(colors.LineGlow)dc.DrawLine(new Pen(Ink(lineColor,(byte)Math.Clamp(colors.LineAlpha/5,10,70)),colors.LineWidth+5),start,end);
     dc.DrawLine(new Pen(Ink(lineColor,(byte)colors.LineAlpha),colors.LineWidth),start,end);
     if(colors.RingNodeEnabled&&colors.DialEnabled)
      dc.DrawEllipse(Ink(lineColor,255),new Pen(bgBrush,2),At(angle,radius),4.2,4.2);
    }
    var arc=new StreamGeometry();using(var g=arc.Open()){g.BeginFigure(At(angle-.45,hub+4),false,false);g.ArcTo(At(angle+.45,hub+4),new Size(hub+4,hub+4),0,false,SweepDirection.Clockwise,true,false);}
    arc.Freeze();
    dc.DrawGeometry(null,new Pen(Ink(rayColor,255),4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},arc);
   }
   dc.DrawEllipse(bgBrush,new Pen(Ink(baseColor,95),1),center,hub+3,hub+3);
   dc.DrawEllipse(Ink(baseColor,32),new Pen(Ink(baseColor,165),1.2),center,hub,hub);
  }
 }
 void DrawPreview() {
  RefreshPreviewStyle();
  var old=preview.Children.OfType<Button>().Where(b=>b.Tag is JsonObject)
   .ToDictionary(b=>(JsonObject)b.Tag,b=>new Point(Canvas.GetLeft(b),Canvas.GetTop(b)));
  preview.Children.Clear();previewSlots.Clear();selectedPreviewBounds=null;previewContentBounds=null;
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
  var face=new DialFace(center,dial,editorCanvasGuides?hubRadius:radius*scale,colors){Width=preview.ActualWidth,Height=preview.ActualHeight,IsHitTestVisible=false};
  bool useEditorDial=editorCanvasGuides&&colors.RuntimeStyle=="modern";
  bool useEditorAhp=editorCanvasGuides&&colors.RuntimeStyle=="autohotpie";
  bool useEditorClassic=editorCanvasGuides&&colors.RuntimeStyle=="classic";
  if(useEditorDial)preview.Children.Add(face);
  bool previewModern=!editorCanvasGuides&&colors.RuntimeStyle=="modern";
  bool previewAhp=!editorCanvasGuides&&colors.RuntimeStyle=="autohotpie";
  double previewHubR=radius*scale;
  double previewDialR=Math.Max(previewHubR+8*scale,(multi?radii.Min():distance)*scale*.78);
  var occupied=new List<Rect>();
  var area=new Rect(8,8,Math.Max(16,preview.ActualWidth-16),Math.Max(16,usableHeight-16));
  occupied.Add(new Rect(center.X-radius*scale/2,center.Y-radius*scale/2,radius*scale,radius*scale));
  var slotBounds=new Rect[order.Count];
  var slotActive=new bool[order.Count];
  int activeOuterIdx=-1;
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
   slotBounds[slot]=bounds;
   bool disabled=item.Node["enabled"]?.ToString()=="false";
   slotActive[slot]=selected&&!central&&!disabled&&highlight.IsChecked==true;
   if(slotActive[slot])activeOuterIdx=slot;
   if(previewModern&&!central&&!hidden&&RadialLayout.Connector(center,previewHubR,bounds) is {} conn)
    previewDialR=Math.Min(previewDialR,(conn.End-center).Length-7*scale);
  }
  previewDialR=Math.Max(previewHubR+7*scale,previewDialR);
  if(previewModern) {
   var cardPairs=new List<(Rect,bool)>();
   for(int s=1;s<order.Count;s++) {
    var it=items[order[s]];
    if(it.Node["visible"]?.GetValue<bool>()!=false&&(carryingSector??dragPreview)?.Index!=it.Index)
     cardPairs.Add((slotBounds[s],slotActive[s]));
   }
   MenuVisuals.DrawModernBackdrop(preview,center,previewHubR,previewDialR,cardPairs,colors,scale);
  } else if(previewAhp||useEditorAhp) {
   double innerR=Math.Clamp(GeometryValue(menu,"radius",40),6,350)*scale;
   double thick=Math.Clamp(GeometryValue(menu,"thickness",10),0,100)*scale;
   MenuVisuals.DrawAutoHotPieWheel(preview,center,innerR,Math.Max(8*scale,thick),order.Count-1,activeOuterIdx,angle,colors,scale);
  } else if(!editorCanvasGuides||useEditorClassic) {
   MenuVisuals.DrawRing(preview,center,useEditorClassic?hubRadius:previewHubR,colors,scale);
  }
  if(multi)foreach(double ringRadius in radii) {
   var guide=new Ellipse{Width=2*ringRadius*scale,Height=2*ringRadius*scale,Stroke=StudioTheme.Brush(colors.Accent),
    StrokeThickness=scale,Opacity=.35,StrokeDashArray=new DoubleCollection{3,5},IsHitTestVisible=false};
   Canvas.SetLeft(guide,center.X-ringRadius*scale);Canvas.SetTop(guide,center.Y-ringRadius*scale);preview.Children.Add(guide);
  }
  for(int slot=0;slot<order.Count;slot++) {
   var item=items[order[slot]];
   bool central=slot==0,selected=ReferenceEquals(sectors.SelectedItem,item);
   var bounds=slotBounds[slot];
   bool hidden=!central&&item.Node["visible"]?.GetValue<bool>()==false;
   previewSlots.Add((slot,bounds));
   if(selected)selectedPreviewBounds=bounds;
   if(hidden)continue;
   if((carryingSector??dragPreview)?.Index==item.Index)continue;
   previewContentBounds=previewContentBounds is Rect acc?Rect.Union(acc,bounds):bounds;
   bool disabled=item.Node["enabled"]?.ToString()=="false";
   bool active=slotActive[slot];
   bool emphasized=active;
   string sectorAccent=MenuAppearance.SectorAccent(item.Node,colors);
   string lineOverride=MenuAppearance.HasSectorColor(item.Node)?sectorAccent:null;
   if(!central)face.Rays.Add((bounds,active&&useEditorDial,sectorAccent));
   if(emphasized) {
    if(previewModern||(useEditorDial&&colors.BorderStyle=="double"))MenuVisuals.DrawCardBorderFX(preview,bounds,colors,scale,sectorAccent);
    else if((!editorCanvasGuides||useEditorClassic)&&!previewAhp&&!useEditorAhp&&colors.SelectedAlpha>0)MenuVisuals.DrawCardHalo(preview,bounds,colors,sectorAccent);
   }
   if((!editorCanvasGuides||useEditorClassic)&&!previewAhp&&!useEditorAhp&&active&&colors.LineEnabled&&colors.LineAlpha>0) {
    MenuVisuals.DrawSelection(preview,center,useEditorClassic?hubRadius:previewHubR,bounds,colors,scale,lineOverride);
    if(previewModern&&colors.RingNodeEnabled&&colors.DialEnabled)MenuVisuals.DrawRingNode(preview,center,previewDialR,bounds,colors,scale,lineOverride);
   }
   if((!editorCanvasGuides||useEditorClassic)&&!previewAhp&&!useEditorAhp&&emphasized)MenuVisuals.DrawDirection(preview,center,useEditorClassic?hubRadius:previewHubR,bounds,colors,scale,sectorAccent);
   string textHex=MenuVisuals.CardTextHex(colors,item.Node,emphasized);
   string iconHex=colors.CardStyle=="tinted"?textHex:(emphasized?sectorAccent:textHex);
   double cardBorderTh=central?0:(emphasized?(colors.RuntimeStyle=="modern"?colors.BorderWidth:1.6):(colors.CardStyle=="glass"?1.25:1))*scale;
   var button=new Button{Content=item.Node["label"]?.ToString(),Tag=item.Node,Width=bounds.Width,Height=bounds.Height,ToolTip=item.Name,
    Opacity=disabled?.4:1,FontSize=Math.Max(8,(central?11:fontSize)*scale),FontFamily=typeface.FontFamily,Padding=new Thickness((central?4:9)*scale,3*scale,(central?4:7)*scale,3*scale),
    Background=central?Brushes.Transparent:MenuVisuals.CardSurfaceBrush(colors,item.Node,emphasized),
    Foreground=StudioTheme.Brush(textHex),
    BorderBrush=central?Brushes.Transparent:MenuVisuals.CardBorderBrush(colors,item.Node,emphasized),
    BorderThickness=new Thickness(cardBorderTh)};
   if(!central) {
    button.ContentTemplate=MenuVisuals.LabelTemplate(item.Node,textHex,
     System.IO.Path.GetDirectoryName(document.FilePath),scale>=.45,iconHex,labels[slot],scale,colors,emphasized);
   } else if(string.IsNullOrWhiteSpace(button.Content?.ToString()))button.Content="●";
   if(central) {
    if((previewModern||useEditorDial)&&!menus.CanReturn) {
     button.Content=ColoredGlyph("M12 3 A9 9 0 1 0 21 12 H12 Z M15 2 V9 H22 Q21 3 15 2",Math.Clamp((useEditorDial?hubRadius:previewHubR)*0.95,12,24),colors.Text);
    } else {
     var marker=new FrameworkElementFactory(typeof(Ellipse));marker.SetValue(WidthProperty,6*scale);marker.SetValue(HeightProperty,6*scale);
     marker.SetValue(Shape.FillProperty,StudioTheme.Brush(colors.Accent));marker.SetValue(OpacityProperty,.6);button.ContentTemplate=new DataTemplate{VisualTree=marker};
    }
   }
   button.Style=central?(Style)FindResource("RadialCenter"):MenuVisuals.CardStyle((int)Math.Round(colors.Radius*scale),sectorAccent);
   if(editorCanvasGuides||central&&menus.CanReturn) {
    button.ContentTemplate=null;
    button.Foreground=StudioTheme.Brush(textHex);
    button.Padding=new Thickness(0);
    if(central) {
     button.Content=ColoredGlyph(menus.CanReturn?"M21 12 H3 M11 4 L3 12 11 20":"M12 3 A9 9 0 1 0 21 12 H12 Z M15 2 V9 H22 Q21 3 15 2",Math.Min(24,bounds.Width*.5),colors.Text);
     button.ToolTip=menus.CanReturn?"Двойной щелчок · вернуться в предыдущее меню":"Центр";
    } else {
     button.Style=MenuVisuals.CardStyle((int)Math.Round(colors.Radius*scale),sectorAccent);
     button.Background=MenuVisuals.CardSurfaceBrush(colors,item.Node,emphasized);
     button.BorderBrush=MenuVisuals.CardBorderBrush(colors,item.Node,emphasized);
     button.BorderThickness=new Thickness(cardBorderTh);
     var row=new DockPanel{Margin=new Thickness(9*scale,0,9*scale,0)};
     bool showBadge=colors.RuntimeStyle=="modern"&&colors.IconBadge;
     if(showBadge) {
      row.Children.Add(new Border{
       Background=StudioTheme.Brush(StudioColor.Mix(colors.Background,sectorAccent,emphasized?.32:.18)),
       BorderBrush=StudioTheme.Brush(StudioColor.Mix(colors.Background,sectorAccent,emphasized?.58:.28)),
       BorderThickness=new Thickness(1*scale),
       CornerRadius=new CornerRadius(Math.Clamp(colors.Radius*.75,3,10)*scale),
       Width=29*scale,Height=29*scale,Margin=new Thickness(0,0,8*scale,0),
       Child=EditorIcon(item,17*scale,iconHex)
      });
     } else {
      var ic=EditorIcon(item,19*scale,iconHex);ic.Margin=new Thickness(0,0,8*scale,0);
      row.Children.Add(ic);
     }
     if(MenuVisuals.HasChevron(item.Node)){var arrow=ColoredGlyph("M9 5 L16 12 9 19",13*scale,textHex);DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);}
     row.Children.Add(new TextBlock{Text=item.Caption,Foreground=StudioTheme.Brush(textHex),VerticalAlignment=VerticalAlignment.Center,FontSize=Math.Max(8,13*scale),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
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
