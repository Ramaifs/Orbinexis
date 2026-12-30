using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Studio;

internal sealed class ImageCropWindow : Window {
 enum DragKind { None, Move, NW, NE, SW, SE }

 readonly BitmapSource sourceImage;
 readonly double? defaultAspect;
 readonly Image previewImage;
 readonly Canvas overlayCanvas;
 readonly System.Windows.Shapes.Path scrimPath;
 readonly Rectangle cropFrame;
 readonly Line gridV1,gridV2,gridH1,gridH2;
 readonly Border handleNW,handleNE,handleSW,handleSE;
 readonly TextBlock sizeReadout;
 readonly WrapPanel aspectBar;
 readonly List<(Button Btn,double? Ratio)> aspectButtons=new();

 Rect imgRect=Rect.Empty;
 Rect cropRect=Rect.Empty;
 double? activeAspect;
 DragKind dragKind=DragKind.None;
 Point dragOrigin;
 Rect dragStartCrop;

 internal Int32Rect SelectedPixelRect {get;private set;}

 internal ImageCropWindow(Window owner,string sourcePath,string title,double? preferredAspect=null)
  :this(owner,LoadImageNoLock(sourcePath),title,preferredAspect){}
 internal ImageCropWindow(Window owner,BitmapSource bitmap,string title,double? preferredAspect=null) {
  sourceImage=bitmap??throw new InvalidDataException("Не удалось открыть выбранное изображение.");
  defaultAspect=preferredAspect;
  activeAspect=preferredAspect;

  Title=title;
  Owner=owner;
  Width=860;Height=640;MinWidth=620;MinHeight=480;
  ResizeMode=ResizeMode.CanResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  StudioTheme.Apply(this);

  var root=new DockPanel{Margin=new Thickness(18)};
  Content=root;

  // Header
  var header=new StackPanel{Margin=new Thickness(0,0,0,10)};
  header.Children.Add(new TextBlock{Text=title,FontSize=20,FontWeight=FontWeights.SemiBold});
  var sub=new TextBlock {
   Text="Перетащите рамку или потяните за уголки, чтобы выбрать нужную область.\nОбрезанная копия сохранится в настройках приложения, исходный файл не изменится.",
   FontSize=12.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,10)
  };
  sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  header.Children.Add(sub);

  var toolbar=new DockPanel();
  sizeReadout=new TextBlock{FontSize=12.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
  sizeReadout.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
  var sizePill=new Border{CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(10,4,10,4),Child=sizeReadout,VerticalAlignment=VerticalAlignment.Center};
  sizePill.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
  sizePill.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  DockPanel.SetDock(sizePill,Dock.Right);
  toolbar.Children.Add(sizePill);

  aspectBar=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  void AddAspect(string label,double? ratio) {
   var btn=new Button{Content=label,Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,6,0),FontSize=12};
   btn.Click+=(_,_)=>{activeAspect=ratio;FitDefaultCrop();SyncAspectStyles();};
   aspectButtons.Add((btn,ratio));
   aspectBar.Children.Add(btn);
  }
  AddAspect("Свободно",null);
  AddAspect("Экран 16:9",16.0/9.0);
  AddAspect("Плашка 16:10",16.0/10.0);
  AddAspect("Квадрат 1:1",1.0);
  var fullBtn=new Button{Content="Всё фото",Padding=new Thickness(10,5,10,5),Margin=new Thickness(4,0,0,0),FontSize=12};
  fullBtn.Click+=(_,_)=>{activeAspect=null;cropRect=imgRect;SyncAspectStyles();RedrawCrop();};
  aspectBar.Children.Add(fullBtn);
  toolbar.Children.Add(aspectBar);
  header.Children.Add(toolbar);
  DockPanel.SetDock(header,Dock.Top);
  root.Children.Add(header);

  // Footer
  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(actions,Dock.Right);
  var cancelBtn=new Button{Content="Отмена",Padding=new Thickness(14,7,14,7),Margin=new Thickness(0,0,8,0),IsCancel=true};
  cancelBtn.Click+=(_,_)=>StudioModalHost.Close(this,false);
  var applyBtn=new Button{Content="Применить и сохранить",Padding=new Thickness(16,7,16,7),IsDefault=true};
  applyBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  applyBtn.Click+=(_,_)=>{
   SelectedPixelRect=ComputePixelRect();
   StudioModalHost.Close(this,true);
  };
  actions.Children.Add(cancelBtn);
  actions.Children.Add(applyBtn);
  footer.Children.Add(actions);
  var srcInfo=new TextBlock {
   Text=$"Исходник: {sourceImage.PixelWidth} × {sourceImage.PixelHeight} px",
   FontSize=12,VerticalAlignment=VerticalAlignment.Center
  };
  srcInfo.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  footer.Children.Add(srcInfo);
  DockPanel.SetDock(footer,Dock.Bottom);
  root.Children.Add(footer);

  // Interactive crop stage
  var stageHost=new Grid{ClipToBounds=true};
  previewImage=new Image{Source=sourceImage,Stretch=Stretch.Uniform,IsHitTestVisible=false};
  RenderOptions.SetBitmapScalingMode(previewImage,BitmapScalingMode.HighQuality);
  stageHost.Children.Add(previewImage);

  overlayCanvas=new Canvas{Background=Brushes.Transparent,ClipToBounds=true};
  scrimPath=new System.Windows.Shapes.Path {
   Fill=new SolidColorBrush(Color.FromArgb(0x9E,0x09,0x0A,0x10)),
   IsHitTestVisible=false
  };
  overlayCanvas.Children.Add(scrimPath);

  cropFrame=new Rectangle{StrokeThickness=2,Fill=Brushes.Transparent,Cursor=Cursors.SizeAll};
  cropFrame.SetResourceReference(Shape.StrokeProperty,"OrbitAccent");
  overlayCanvas.Children.Add(cropFrame);

  Line GridLine() {
   var l=new Line{Stroke=new SolidColorBrush(Color.FromArgb(0x55,0xFF,0xFF,0xFF)),StrokeThickness=1,IsHitTestVisible=false};
   overlayCanvas.Children.Add(l);
   return l;
  }
  gridV1=GridLine();gridV2=GridLine();gridH1=GridLine();gridH2=GridLine();

  Border MakeHandle(Cursor cursor,DragKind kind) {
   var h=new Border {
    Width=14,Height=14,CornerRadius=new CornerRadius(4),
    Background=Brushes.White,BorderThickness=new Thickness(2),Cursor=cursor
   };
   h.SetResourceReference(Border.BorderBrushProperty,"OrbitAccent");
   h.MouseLeftButtonDown+=(s,e)=>StartDrag(kind,e);
   overlayCanvas.Children.Add(h);
   return h;
  }
  handleNW=MakeHandle(Cursors.SizeNWSE,DragKind.NW);
  handleNE=MakeHandle(Cursors.SizeNESW,DragKind.NE);
  handleSW=MakeHandle(Cursors.SizeNESW,DragKind.SW);
  handleSE=MakeHandle(Cursors.SizeNWSE,DragKind.SE);

  cropFrame.MouseLeftButtonDown+=(_,e)=>StartDrag(DragKind.Move,e);
  overlayCanvas.MouseMove+=OnCanvasMouseMove;
  overlayCanvas.MouseLeftButtonUp+=OnCanvasMouseUp;
  overlayCanvas.SizeChanged+=(_,_)=>RecalculateImageBounds(resetCrop:cropRect.IsEmpty);

  stageHost.Children.Add(overlayCanvas);
  var stageCard=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(10),Child=stageHost};
  stageCard.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  stageCard.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  root.Children.Add(stageCard);

  SyncAspectStyles();
 }

 void SyncAspectStyles() {
  foreach(var (btn,ratio) in aspectButtons) {
   bool active=(!activeAspect.HasValue&&!ratio.HasValue)||(activeAspect.HasValue&&ratio.HasValue&&Math.Abs(activeAspect.Value-ratio.Value)<0.01);
   if(active) {
    btn.SetResourceReference(BackgroundProperty,"OrbitSelection");
    btn.SetResourceReference(BorderBrushProperty,"OrbitAccent");
   } else {
    btn.SetResourceReference(BackgroundProperty,"OrbitControl");
    btn.SetResourceReference(BorderBrushProperty,"OrbitStroke");
   }
  }
 }

 void RecalculateImageBounds(bool resetCrop) {
  double cw=overlayCanvas.ActualWidth,ch=overlayCanvas.ActualHeight;
  if(cw<=4||ch<=4||sourceImage.PixelWidth<=0||sourceImage.PixelHeight<=0)return;
  double scale=Math.Min(cw/sourceImage.PixelWidth,ch/sourceImage.PixelHeight);
  double iw=sourceImage.PixelWidth*scale,ih=sourceImage.PixelHeight*scale;
  double ix=(cw-iw)/2.0,iy=(ch-ih)/2.0;
  var prevImg=imgRect;
  imgRect=new Rect(ix,iy,iw,ih);
  if(resetCrop||prevImg.IsEmpty||prevImg.Width<=1||prevImg.Height<=1) {
   FitDefaultCrop();
  } else {
   double nx=(cropRect.X-prevImg.X)/prevImg.Width;
   double ny=(cropRect.Y-prevImg.Y)/prevImg.Height;
   double nw=cropRect.Width/prevImg.Width;
   double nh=cropRect.Height/prevImg.Height;
   cropRect=ClampCrop(new Rect(imgRect.X+nx*imgRect.Width,imgRect.Y+ny*imgRect.Height,nw*imgRect.Width,nh*imgRect.Height));
   RedrawCrop();
  }
 }

 void FitDefaultCrop() {
  if(imgRect.IsEmpty||imgRect.Width<=2||imgRect.Height<=2)return;
  if(!activeAspect.HasValue) {
   double padX=imgRect.Width*0.05,padY=imgRect.Height*0.05;
   cropRect=new Rect(imgRect.X+padX,imgRect.Y+padY,Math.Max(40,imgRect.Width-padX*2),Math.Max(40,imgRect.Height-padY*2));
  } else {
   double ratio=activeAspect.Value;
   double w=imgRect.Width*0.92;
   double h=w/ratio;
   if(h>imgRect.Height*0.92){h=imgRect.Height*0.92;w=h*ratio;}
   cropRect=new Rect(imgRect.X+(imgRect.Width-w)/2.0,imgRect.Y+(imgRect.Height-h)/2.0,Math.Max(40,w),Math.Max(40,h));
  }
  cropRect=ClampCrop(cropRect);
  RedrawCrop();
 }

 Rect ClampCrop(Rect r) {
  double minS=Math.Min(40,Math.Min(imgRect.Width,imgRect.Height));
  double w=Math.Clamp(r.Width,minS,imgRect.Width);
  double h=Math.Clamp(r.Height,minS,imgRect.Height);
  double x=Math.Clamp(r.X,imgRect.Left,imgRect.Right-w);
  double y=Math.Clamp(r.Y,imgRect.Top,imgRect.Bottom-h);
  return new Rect(x,y,w,h);
 }

 void StartDrag(DragKind kind,MouseButtonEventArgs e) {
  if(imgRect.IsEmpty)return;
  dragKind=kind;
  dragOrigin=e.GetPosition(overlayCanvas);
  dragStartCrop=cropRect;
  overlayCanvas.CaptureMouse();
  e.Handled=true;
 }

 void OnCanvasMouseMove(object sender,MouseEventArgs e) {
  if(dragKind==DragKind.None||imgRect.IsEmpty)return;
  var p=e.GetPosition(overlayCanvas);
  double dx=p.X-dragOrigin.X,dy=p.Y-dragOrigin.Y;
  double minS=Math.Min(40,Math.Min(imgRect.Width,imgRect.Height));

  if(dragKind==DragKind.Move) {
   double nx=Math.Clamp(dragStartCrop.X+dx,imgRect.Left,imgRect.Right-dragStartCrop.Width);
   double ny=Math.Clamp(dragStartCrop.Y+dy,imgRect.Top,imgRect.Bottom-dragStartCrop.Height);
   cropRect=new Rect(nx,ny,dragStartCrop.Width,dragStartCrop.Height);
   RedrawCrop();
   return;
  }

  double left=dragStartCrop.Left,top=dragStartCrop.Top,right=dragStartCrop.Right,bottom=dragStartCrop.Bottom;
  if(dragKind is DragKind.NW or DragKind.SW)left=Math.Clamp(dragStartCrop.Left+dx,imgRect.Left,right-minS);
  if(dragKind is DragKind.NE or DragKind.SE)right=Math.Clamp(dragStartCrop.Right+dx,left+minS,imgRect.Right);
  if(dragKind is DragKind.NW or DragKind.NE)top=Math.Clamp(dragStartCrop.Top+dy,imgRect.Top,bottom-minS);
  if(dragKind is DragKind.SW or DragKind.SE)bottom=Math.Clamp(dragStartCrop.Bottom+dy,top+minS,imgRect.Bottom);

  double w=right-left,h=bottom-top;
  if(activeAspect.HasValue) {
   double ratio=activeAspect.Value;
   if(Math.Abs(dx)>=Math.Abs(dy)) {
    h=w/ratio;
    if(dragKind is DragKind.NW or DragKind.NE)top=bottom-h;else bottom=top+h;
   } else {
    w=h*ratio;
    if(dragKind is DragKind.NW or DragKind.SW)left=right-w;else right=left+w;
   }
   // Clamp locked ratio inside image bounds
   if(left<imgRect.Left){double over=imgRect.Left-left;left=imgRect.Left;w-=over;h=w/ratio;if(dragKind is DragKind.NW or DragKind.NE)top=bottom-h;else bottom=top+h;}
   if(right>imgRect.Right){double over=right-imgRect.Right;right=imgRect.Right;w-=over;h=w/ratio;if(dragKind is DragKind.NW or DragKind.NE)top=bottom-h;else bottom=top+h;}
   if(top<imgRect.Top){double over=imgRect.Top-top;top=imgRect.Top;h-=over;w=h*ratio;if(dragKind is DragKind.NW or DragKind.SW)left=right-w;else right=left+w;}
   if(bottom>imgRect.Bottom){double over=bottom-imgRect.Bottom;bottom=imgRect.Bottom;h-=over;w=h*ratio;if(dragKind is DragKind.NW or DragKind.SW)left=right-w;else right=left+w;}
   if(w<minS||h<minS)return;
  }

  cropRect=ClampCrop(new Rect(left,top,Math.Max(minS,right-left),Math.Max(minS,bottom-top)));
  RedrawCrop();
 }

 void OnCanvasMouseUp(object sender,MouseButtonEventArgs e) {
  if(dragKind==DragKind.None)return;
  dragKind=DragKind.None;
  overlayCanvas.ReleaseMouseCapture();
 }

 void RedrawCrop() {
  if(imgRect.IsEmpty||cropRect.IsEmpty)return;
  scrimPath.Data=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(imgRect),new RectangleGeometry(cropRect));
  Canvas.SetLeft(cropFrame,cropRect.Left);
  Canvas.SetTop(cropFrame,cropRect.Top);
  cropFrame.Width=cropRect.Width;
  cropFrame.Height=cropRect.Height;

  double x1=cropRect.Left+cropRect.Width/3.0,x2=cropRect.Left+cropRect.Width*2.0/3.0;
  double y1=cropRect.Top+cropRect.Height/3.0,y2=cropRect.Top+cropRect.Height*2.0/3.0;
  gridV1.X1=gridV1.X2=x1;gridV1.Y1=cropRect.Top;gridV1.Y2=cropRect.Bottom;
  gridV2.X1=gridV2.X2=x2;gridV2.Y1=cropRect.Top;gridV2.Y2=cropRect.Bottom;
  gridH1.Y1=gridH1.Y2=y1;gridH1.X1=cropRect.Left;gridH1.X2=cropRect.Right;
  gridH2.Y1=gridH2.Y2=y2;gridH2.X1=cropRect.Left;gridH2.X2=cropRect.Right;

  void Place(Border h,double cx,double cy){Canvas.SetLeft(h,cx-h.Width/2.0);Canvas.SetTop(h,cy-h.Height/2.0);}
  Place(handleNW,cropRect.Left,cropRect.Top);
  Place(handleNE,cropRect.Right,cropRect.Top);
  Place(handleSW,cropRect.Left,cropRect.Bottom);
  Place(handleSE,cropRect.Right,cropRect.Bottom);

  var px=ComputePixelRect();
  sizeReadout.Text=$"Область: {px.Width} × {px.Height} px";
 }

 Int32Rect ComputePixelRect() {
  if(imgRect.IsEmpty||imgRect.Width<=0||imgRect.Height<=0)return new Int32Rect(0,0,sourceImage.PixelWidth,sourceImage.PixelHeight);
  double sx=sourceImage.PixelWidth/imgRect.Width;
  double sy=sourceImage.PixelHeight/imgRect.Height;
  int x=Math.Clamp((int)Math.Round((cropRect.Left-imgRect.Left)*sx),0,Math.Max(0,sourceImage.PixelWidth-1));
  int y=Math.Clamp((int)Math.Round((cropRect.Top-imgRect.Top)*sy),0,Math.Max(0,sourceImage.PixelHeight-1));
  int w=Math.Clamp((int)Math.Round(cropRect.Width*sx),1,sourceImage.PixelWidth-x);
  int h=Math.Clamp((int)Math.Round(cropRect.Height*sy),1,sourceImage.PixelHeight-y);
  return new Int32Rect(x,y,w,h);
 }

 internal static BitmapImage LoadImageNoLock(string path) {
  if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return null;
  try {
   byte[] bytes=File.ReadAllBytes(path);
   using var ms=new MemoryStream(bytes);
   var bmp=new BitmapImage();
   bmp.BeginInit();
   bmp.CacheOption=BitmapCacheOption.OnLoad;
   bmp.StreamSource=ms;
   bmp.EndInit();
   bmp.Freeze();
   return bmp;
  } catch {return null;}
 }

 internal static Int32Rect CropAndSave(string sourcePath,Int32Rect pixelRect,string destPath,int maxWidth=1920) {
  var src=LoadImageNoLock(sourcePath)??throw new InvalidDataException("Не удалось загрузить исходное изображение.");
  var cropped=Crop(src,pixelRect,maxWidth);
  SaveBackground(cropped,destPath);
  return new Int32Rect(0,0,cropped.PixelWidth,cropped.PixelHeight);
 }
 internal static BitmapSource Crop(BitmapSource src,Int32Rect pixelRect,int maxWidth){
  int x=Math.Clamp(pixelRect.X,0,Math.Max(0,src.PixelWidth-1));
  int y=Math.Clamp(pixelRect.Y,0,Math.Max(0,src.PixelHeight-1));
  int w=Math.Clamp(pixelRect.Width<=0?src.PixelWidth-x:pixelRect.Width,1,src.PixelWidth-x);
  int h=Math.Clamp(pixelRect.Height<=0?src.PixelHeight-y:pixelRect.Height,1,src.PixelHeight-y);
  BitmapSource cropped=new CroppedBitmap(src,new Int32Rect(x,y,w,h));
  if(maxWidth>0&&cropped.PixelWidth>maxWidth) {
   double scale=(double)maxWidth/cropped.PixelWidth;
   cropped=new TransformedBitmap(cropped,new ScaleTransform(scale,scale));
  }
  cropped.Freeze();
  return cropped;
 }
 internal static void SaveBackground(BitmapSource cropped,string destPath){
  string dir=System.IO.Path.GetDirectoryName(destPath);
  if(!string.IsNullOrEmpty(dir))Directory.CreateDirectory(dir);
  string tmp=destPath+".tmp";
  var encoder=new PngBitmapEncoder();
  encoder.Frames.Add(BitmapFrame.Create(cropped));
  using(var fs=File.Create(tmp))encoder.Save(fs);
  File.Move(tmp,destPath,overwrite:true);
 }

 internal static string PickCropAndSave(Window owner,string title,string destFileName,double? preferredAspect=null,int maxWidth=1920) {
  var picker=new Microsoft.Win32.OpenFileDialog {
   Title=title,
   Filter="Изображения (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы (*.*)|*.*"
  };
  if(StudioPathPicker.Pick(picker,owner)!=true||string.IsNullOrWhiteSpace(picker.FileName))return null;
  var cropper=new ImageCropWindow(owner,picker.FileName,title,preferredAspect);
  if(StudioModalHost.Show(owner,cropper)!=true)return null;
  string destPath=System.IO.Path.Combine(StudioPreferences.DefaultRoot,"Backgrounds",destFileName);
  CropAndSave(picker.FileName,cropper.SelectedPixelRect,destPath,maxWidth);
  return destPath;
 }
}
