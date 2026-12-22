using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Studio;

internal sealed record ScreenTranslatedBlock(TranslatorOcrBlock Source,string Translated);

internal sealed class TranslatorScreenOverlay : Window {
 readonly Grid root=new();
 readonly Image freezeImage=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
 readonly Border scrim=new(){Background=Brush("#2E080A14"),Cursor=Cursors.Cross};
 readonly Canvas blocksCanvas=new();
 readonly Canvas selectionCanvas=new(){IsHitTestVisible=false};
 readonly Rectangle selectionBox=new(){
  Stroke=Brush("#C4B2FF"),StrokeThickness=2,RadiusX=6,RadiusY=6,
  Fill=Brush("#28C4B2FF"),Visibility=Visibility.Collapsed
 };
 readonly Border selectionSizeBadge=new(){
  Background=Brush("#E6171923"),CornerRadius=new(6),Padding=new(7,3,7,3),
  Visibility=Visibility.Collapsed
 };
 readonly TextBlock selectionSizeText=new(){Foreground=Brush("#F4F4FB"),FontSize=11.5,FontWeight=FontWeights.SemiBold};

 readonly Border hudBar;
 readonly Border hudBadge;
 readonly TextBlock hudTitle=new(){Text="Перевод экрана",FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,10,0)};
 readonly Button languagePill;
 readonly TextBlock languageLabel=new(){FontSize=12.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Viewbox languageChevron=TranslatorIcons.Create("down",11);
 readonly Button swapBtn;
 readonly Button recaptureBtn;
 readonly Button freezeBtn;
 readonly Button speakBtn;
 readonly Button copyBtn;
 readonly Button closeBtn;

 readonly Border statusPill;
 readonly ProgressBar progress=new(){IsIndeterminate=true,Width=68,Height=3,Margin=new(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
 readonly TextBlock statusText=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center};
 readonly Button retryBtn;

 readonly IntPtr handle;
 readonly Action onRecapture;
 readonly Action<Int32Rect> onRegionSelected;
 readonly Action<bool> onToggleFreeze;
 readonly Action<Rect,Rect> onToggleLanguages;
 readonly Action onSwapLanguages;
 readonly Action<string> onSpeak;
 readonly Action onRetry;
 readonly Action onClose;

 ScreenCaptureResult currentCapture;
 ScreenTranslatedBlock[] currentBlocks=[];
 readonly List<Border> renderedCards=[];
 int selectedIndex=-1;
 bool freezeEnabled=true;
 bool currentLight;
 bool speaking;
 bool dragging;
 Point dragStart;

 internal bool OwnsHandle(IntPtr hwnd)=>hwnd!=IntPtr.Zero&&hwnd==handle;

 internal string SelectedOrAllTranslation {
  get {
   if(selectedIndex>=0&&selectedIndex<currentBlocks.Length)return currentBlocks[selectedIndex].Translated;
   return string.Join("\n\n",currentBlocks.Select(b=>b.Translated).Where(t=>!string.IsNullOrWhiteSpace(t)));
  }
 }

 internal TranslatorScreenOverlay(
  Action onRecapture,
  Action<Int32Rect> onRegionSelected,
  Action<bool> onToggleFreeze,
  Action<Rect,Rect> onToggleLanguages,
  Action onSwapLanguages,
  Action<string> onSpeak,
  Action onRetry,
  Action onClose) {
  this.onRecapture=onRecapture;
  this.onRegionSelected=onRegionSelected;
  this.onToggleFreeze=onToggleFreeze;
  this.onToggleLanguages=onToggleLanguages;
  this.onSwapLanguages=onSwapLanguages;
  this.onSpeak=onSpeak;
  this.onRetry=onRetry;
  this.onClose=onClose;

  Title="Orbinexis · Игровой перевод экрана";
  ShowInTaskbar=false;
  Topmost=true;
  WindowStyle=WindowStyle.None;
  ResizeMode=ResizeMode.NoResize;
  AllowsTransparency=true;
  Background=Brushes.Transparent;
  FontFamily=new FontFamily("Segoe UI");

  selectionSizeBadge.Child=selectionSizeText;
  selectionCanvas.Children.Add(selectionBox);
  selectionCanvas.Children.Add(selectionSizeBadge);

  // Drag region selection on scrim
  scrim.MouseRightButtonUp+=(_,e)=>{e.Handled=true;onClose();};
  scrim.MouseLeftButtonDown+=(_,e)=>{
   if(currentCapture==null)return;
   SelectBlock(-1);
   dragging=true;
   dragStart=e.GetPosition(root);
   scrim.CaptureMouse();
   Canvas.SetLeft(selectionBox,dragStart.X);
   Canvas.SetTop(selectionBox,dragStart.Y);
   selectionBox.Width=0;selectionBox.Height=0;
   selectionBox.Visibility=Visibility.Visible;
   selectionSizeBadge.Visibility=Visibility.Collapsed;
  };
  scrim.MouseMove+=(_,e)=>{
   if(!dragging)return;
   var cur=e.GetPosition(root);
   double x=Math.Min(dragStart.X,cur.X),y=Math.Min(dragStart.Y,cur.Y);
   double w=Math.Abs(cur.X-dragStart.X),h=Math.Abs(cur.Y-dragStart.Y);
   Canvas.SetLeft(selectionBox,x);
   Canvas.SetTop(selectionBox,y);
   selectionBox.Width=w;selectionBox.Height=h;
   if(w>=18&&h>=18&&currentCapture!=null) {
    double sx=currentCapture.PixelWidth/Math.Max(1.0,ActualWidth);
    double sy=currentCapture.PixelHeight/Math.Max(1.0,ActualHeight);
    selectionSizeText.Text=$"{(int)(w*sx)}×{(int)(h*sy)}";
    Canvas.SetLeft(selectionSizeBadge,x);
    Canvas.SetTop(selectionSizeBadge,Math.Max(6,y-26));
    selectionSizeBadge.Visibility=Visibility.Visible;
   }else selectionSizeBadge.Visibility=Visibility.Collapsed;
  };
  scrim.MouseLeftButtonUp+=(_,e)=>{
   if(!dragging)return;
   dragging=false;
   scrim.ReleaseMouseCapture();
   var cur=e.GetPosition(root);
   double x=Math.Min(dragStart.X,cur.X),y=Math.Min(dragStart.Y,cur.Y);
   double w=Math.Abs(cur.X-dragStart.X),h=Math.Abs(cur.Y-dragStart.Y);
   selectionBox.Visibility=Visibility.Collapsed;
   selectionSizeBadge.Visibility=Visibility.Collapsed;
   if(w>=18&&h>=18&&currentCapture!=null&&ActualWidth>0&&ActualHeight>0) {
    double sx=currentCapture.PixelWidth/ActualWidth;
    double sy=currentCapture.PixelHeight/ActualHeight;
    var pxRect=new Int32Rect(
     Math.Clamp((int)Math.Round(x*sx),0,Math.Max(0,currentCapture.PixelWidth-1)),
     Math.Clamp((int)Math.Round(y*sy),0,Math.Max(0,currentCapture.PixelHeight-1)),
     Math.Max(1,(int)Math.Round(w*sx)),
     Math.Max(1,(int)Math.Round(h*sy)));
    onRegionSelected(pxRect);
   }
  };

  // Top floating HUD pill bar
  hudBadge=new Border{Width=26,Height=26,CornerRadius=new(8),Margin=new(0,0,8,0),Child=TranslatorIcons.Create("camera",14)};

  languagePill=MakePillButton();
  var pillInner=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  pillInner.Children.Add(languageLabel);
  languageChevron.Margin=new(4,1,0,0);
  pillInner.Children.Add(languageChevron);
  languagePill.Content=pillInner;
  languagePill.ToolTip="Выбрать язык перевода";
  AutomationProperties.SetName(languagePill,"Выбрать язык перевода экрана");
  languagePill.Click+=(_,_)=>onToggleLanguages(GetPillScreenRect(),GetOverlayScreenRect());

  swapBtn=MakeIconButton("swap","Поменять языки местами",13,28);
  swapBtn.Margin=new(4,0,8,0);
  swapBtn.Click+=(_,_)=>onSwapLanguages();

  recaptureBtn=MakeActionButton("refresh","Новый кадр",()=>onRecapture(),"Сделать свежий снимок экрана и перевести");
  recaptureBtn.Margin=new(0,0,5,0);

  freezeBtn=MakeActionButton("pause","Заморозка",()=>{
   freezeEnabled=!freezeEnabled;
   ApplyFreezeVisual();
   onToggleFreeze(freezeEnabled);
  },"Заморозить кадр игры на время чтения перевода");
  freezeBtn.Margin=new(0,0,5,0);

  speakBtn=MakeIconButton("volume","Озвучить перевод",14,28);
  speakBtn.Margin=new(0,0,5,0);
  speakBtn.Click+=(_,_)=>{
   string txt=SelectedOrAllTranslation;
   if(!string.IsNullOrWhiteSpace(txt))onSpeak(txt);
  };

  copyBtn=MakeIconButton("copy","Скопировать перевод",14,28);
  copyBtn.Margin=new(0,0,5,0);
  copyBtn.Click+=(_,_)=>CopyCurrent();

  closeBtn=MakeIconButton("close","Закрыть · Esc",14,28);
  closeBtn.Click+=(_,_)=>onClose();

  var hudRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  hudRow.Children.Add(hudBadge);
  hudRow.Children.Add(hudTitle);
  hudRow.Children.Add(languagePill);
  hudRow.Children.Add(swapBtn);
  hudRow.Children.Add(recaptureBtn);
  hudRow.Children.Add(freezeBtn);
  hudRow.Children.Add(speakBtn);
  hudRow.Children.Add(copyBtn);
  hudRow.Children.Add(closeBtn);

  hudBar=new Border{
   CornerRadius=new(13),Padding=new(10,7,10,7),BorderThickness=new(1),
   HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
   Child=hudRow,
   Effect=new DropShadowEffect{BlurRadius=18,ShadowDepth=4,Opacity=.42,Color=Colors.Black}
  };

  retryBtn=MakeActionButton("refresh","Повторить",()=>onRetry(),"Повторить перевод экрана");
  retryBtn.Margin=new(8,0,0,0);
  retryBtn.Visibility=Visibility.Collapsed;

  var statusRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  statusRow.Children.Add(progress);
  statusRow.Children.Add(statusText);
  statusRow.Children.Add(retryBtn);

  statusPill=new Border{
   CornerRadius=new(12),Padding=new(13,5,13,5),BorderThickness=new(1),Margin=new(0,8,0,0),
   HorizontalAlignment=HorizontalAlignment.Center,
   Child=statusRow,
   Effect=new DropShadowEffect{BlurRadius=12,ShadowDepth=2,Opacity=.32,Color=Colors.Black}
  };

  var topDock=new StackPanel{
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Top,
   Margin=new(0,14,0,0)
  };
  topDock.Children.Add(hudBar);
  topDock.Children.Add(statusPill);

  root.Children.Add(freezeImage);
  root.Children.Add(scrim);
  root.Children.Add(blocksCanvas);
  root.Children.Add(selectionCanvas);
  root.Children.Add(topDock);
  Content=root;

  PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape){e.Handled=true;onClose();}
  };

  handle=new WindowInteropHelper(this).EnsureHandle();
  ApplyTheme(false);
 }

 internal void OpenForCapture(ScreenCaptureResult capture,string languageCaption,bool canSwap,bool freeze,bool light,string speechEngine) {
  currentCapture=capture;
  freezeEnabled=freeze;
  currentBlocks=[];
  selectedIndex=-1;
  blocksCanvas.Children.Clear();
  renderedCards.Clear();

  Left=capture.MonitorDipRect.Left;
  Top=capture.MonitorDipRect.Top;
  Width=capture.MonitorDipRect.Width;
  Height=capture.MonitorDipRect.Height;
  freezeImage.Source=capture.Bitmap;

  ApplyTheme(light);
  UpdateHeader(languageCaption,canSwap,speechEngine);
  ApplyFreezeVisual();

  bool wasVisible=IsVisible;
  if(!wasVisible) {
   Opacity=SystemParameters.ClientAreaAnimation?0:1;
   Show();
   if(SystemParameters.ClientAreaAnimation) {
    BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(100)));
   }
  }
  Activate();
  Focus();
 }

 internal void UpdateHeader(string languageCaption,bool canSwap,string speechEngine) {
  languageLabel.Text=languageCaption;
  swapBtn.Visibility=canSwap?Visibility.Visible:Visibility.Collapsed;
  speakBtn.ToolTip=$"Озвучить перевод ({speechEngine})";
 }

 internal void SetSpeakingState(bool active) {
  speaking=active;
  ApplySpeechButtonStyle();
 }

 internal void ShowBusy(string message) {
  progress.Visibility=Visibility.Visible;
  statusText.Text=message;
  retryBtn.Visibility=Visibility.Collapsed;
  statusPill.Visibility=Visibility.Visible;
  languagePill.IsEnabled=false;
  swapBtn.IsEnabled=false;
  recaptureBtn.IsEnabled=false;
  speakBtn.IsEnabled=false;
  copyBtn.IsEnabled=false;
 }

 internal void ShowError(string message,bool canRetry=true) {
  progress.Visibility=Visibility.Collapsed;
  statusText.Text=message;
  retryBtn.Visibility=canRetry?Visibility.Visible:Visibility.Collapsed;
  statusPill.Visibility=Visibility.Visible;
  languagePill.IsEnabled=true;
  swapBtn.IsEnabled=true;
  recaptureBtn.IsEnabled=true;
  speakBtn.IsEnabled=currentBlocks.Length>0;
  copyBtn.IsEnabled=currentBlocks.Length>0;
 }

 internal void ShowBlocks(ScreenTranslatedBlock[] blocks,string providerCaption,bool isRegion=false) {
  currentBlocks=blocks??[];
  selectedIndex=-1;
  blocksCanvas.Children.Clear();
  renderedCards.Clear();

  progress.Visibility=Visibility.Collapsed;
  retryBtn.Visibility=Visibility.Collapsed;
  languagePill.IsEnabled=true;
  swapBtn.IsEnabled=true;
  recaptureBtn.IsEnabled=true;
  speakBtn.IsEnabled=currentBlocks.Length>0;
  copyBtn.IsEnabled=currentBlocks.Length>0;

  if(currentBlocks.Length==0) {
   statusText.Text="Текст не найден · выделите нужную область мышью или Esc";
   statusPill.Visibility=Visibility.Visible;
   return;
  }

  double canvasW=ActualWidth>0?ActualWidth:Width;
  double canvasH=ActualHeight>0?ActualHeight:Height;
  double sx=currentCapture!=null&&currentCapture.PixelWidth>0?canvasW/currentCapture.PixelWidth:1.0;
  double sy=currentCapture!=null&&currentCapture.PixelHeight>0?canvasH/currentCapture.PixelHeight:1.0;

  var cardBg=Brush(currentLight?"#FAFFFFFF":"#F7151722");
  var cardBorder=Brush(currentLight?"#A89A84CC":"#AA7E6BB8");
  var cardFg=Brush(currentLight?"#1D1E30":"#F6F5FF");

  for(int i=0;i<currentBlocks.Length;i++) {
   var blk=currentBlocks[i];
   double x=Math.Max(8,blk.Source.X*sx-6);
   double y=Math.Max(78,blk.Source.Y*sy-4);
   double origW=Math.Max(80,blk.Source.Width*sx+16);
   double origH=Math.Max(22,blk.Source.Height*sy+8);
   double maxW=Math.Clamp(Math.Max(origW*1.25,240),180,Math.Max(240,canvasW-x-16));
   double fontSize=Math.Clamp(origH*0.58,13,22);
   if(blk.Translated.Length>120)fontSize=Math.Min(fontSize,15);

   var textBlock=new TextBlock {
    Text=blk.Translated,
    Foreground=cardFg,
    FontSize=fontSize,
    FontWeight=FontWeights.Medium,
    TextWrapping=TextWrapping.Wrap,
    LineHeight=fontSize*1.28
   };
   var card=new Border {
    Background=cardBg,
    BorderBrush=cardBorder,
    BorderThickness=new(1.2),
    CornerRadius=new(8),
    Padding=new(9,5,9,6),
    MinWidth=Math.Min(origW,maxW),
    MaxWidth=maxW,
    MinHeight=origH,
    Child=textBlock,
    Cursor=Cursors.Hand,
    ToolTip=$"Оригинал: {blk.Source.Text}\nКлик — выбрать · Двойной клик — копировать",
    Effect=new DropShadowEffect{BlurRadius=12,ShadowDepth=2,Opacity=.38,Color=Colors.Black}
   };
   AutomationProperties.SetName(card,$"Перевод блока {i+1}");

   int idx=i;
   card.MouseEnter+=(_,_)=>{if(selectedIndex!=idx)card.BorderBrush=Brush(currentLight?"#6841C7":"#C4B2FF");};
   card.MouseLeave+=(_,_)=>{if(selectedIndex!=idx)card.BorderBrush=cardBorder;};
   card.MouseLeftButtonDown+=(_,e)=>{
    e.Handled=true;
    if(e.ClickCount>=2) {
     SelectBlock(idx);
     CopyCurrent();
    }else {
     SelectBlock(selectedIndex==idx?-1:idx);
    }
   };

   double clampedX=Math.Clamp(x,8,Math.Max(8,canvasW-Math.Min(maxW,320)-12));
   double clampedY=Math.Clamp(y,76,Math.Max(76,canvasH-origH-14));
   Canvas.SetLeft(card,clampedX);
   Canvas.SetTop(card,clampedY);
   blocksCanvas.Children.Add(card);
   renderedCards.Add(card);
  }

  string modeLabel=isRegion?"область":$"{currentBlocks.Length} {PluralBlocks(currentBlocks.Length)}";
  statusText.Text=$"{providerCaption} · {modeLabel} · выделите область мышью или Esc";
  statusPill.Visibility=Visibility.Visible;
 }

 void SelectBlock(int index) {
  selectedIndex=index;
  var normal=Brush(currentLight?"#A89A84CC":"#AA7E6BB8");
  var active=Brush(currentLight?"#6841C7":"#C4B2FF");
  for(int i=0;i<renderedCards.Count;i++) {
   bool isSel=i==selectedIndex;
   renderedCards[i].BorderBrush=isSel?active:normal;
   renderedCards[i].BorderThickness=new(isSel?2.0:1.2);
  }
 }

 void CopyCurrent() {
  string txt=SelectedOrAllTranslation;
  if(string.IsNullOrWhiteSpace(txt))return;
  try {
   Clipboard.SetText(txt);
   statusText.Text=selectedIndex>=0?"Блок скопирован в буфер":"Весь перевод скопирован в буфер";
  }catch(ExternalException) {
   statusText.Text="Не удалось скопировать перевод";
  }
 }

 void ApplyFreezeVisual() {
  freezeImage.Visibility=freezeEnabled?Visibility.Visible:Visibility.Collapsed;
  scrim.Background=Brush(freezeEnabled?"#30080A14":"#08000000");
  ApplyFreezeButtonStyle();
 }

 void ApplyTheme(bool light) {
  currentLight=light;
  var hudBg=Brush(light?"#F5FFFFFF":"#F0171923");
  var hudBorder=Brush(light?"#9A84CC":"#7E6BB8");
  var control=Brush(light?"#EAEBF5":"#26293B");
  var fg=Brush(light?"#202133":"#F4F4FB");
  var muted=Brush(light?"#5A5E75":"#B2B7CC");
  var accent=Brush(light?"#6841C7":"#C4B2FF");
  var pillBg=Brush(light?"#EFE8FF":"#2B2542");
  var pillBorder=Brush(light?"#C3B1EE":"#5A4A85");

  hudBar.Background=hudBg;
  hudBar.BorderBrush=hudBorder;
  hudBadge.Background=pillBg;
  hudBadge.SetValue(Control.ForegroundProperty,accent);
  hudTitle.Foreground=fg;

  languagePill.Background=pillBg;
  languagePill.Foreground=accent;
  languagePill.BorderBrush=pillBorder;

  statusPill.Background=hudBg;
  statusPill.BorderBrush=pillBorder;
  statusText.Foreground=muted;
  progress.Foreground=accent;
  progress.Background=control;

  foreach(var btn in new[]{swapBtn,recaptureBtn,copyBtn,closeBtn,retryBtn}) {
   btn.Background=control;
   btn.Foreground=fg;
  }
  ApplyFreezeButtonStyle();
  ApplySpeechButtonStyle();
 }

 void ApplyFreezeButtonStyle() {
  var activeBg=Brush(currentLight?"#EFE8FF":"#2F284A");
  var activeFg=Brush(currentLight?"#6841C7":"#D7C7FF");
  var idleBg=Brush(currentLight?"#EAEBF5":"#26293B");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  freezeBtn.Background=freezeEnabled?activeBg:idleBg;
  freezeBtn.Foreground=freezeEnabled?activeFg:idleFg;
 }

 void ApplySpeechButtonStyle() {
  var activeBg=Brush(currentLight?"#6841C7":"#C4B2FF");
  var activeFg=Brush(currentLight?"#FFFFFF":"#211735");
  var idleBg=Brush(currentLight?"#EAEBF5":"#26293B");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  speakBtn.Content=TranslatorIcons.Create(speaking?"stop":"volume",14);
  speakBtn.Background=speaking?activeBg:idleBg;
  speakBtn.Foreground=speaking?activeFg:idleFg;
 }

 internal Rect GetOverlayScreenRect() {
  if(!GetWindowRect(handle,out var rect))return Rect.Empty;
  var dpi=VisualTreeHelper.GetDpi(this);
  return new Rect(rect.Left/dpi.DpiScaleX,rect.Top/dpi.DpiScaleY,(rect.Right-rect.Left)/dpi.DpiScaleX,(rect.Bottom-rect.Top)/dpi.DpiScaleY);
 }

 internal Rect GetPillScreenRect() {
  if(!IsVisible||languagePill.ActualWidth<=0)return GetOverlayScreenRect();
  var topLeft=languagePill.PointToScreen(new Point(0,0));
  var bottomRight=languagePill.PointToScreen(new Point(languagePill.ActualWidth,languagePill.ActualHeight));
  var dpi=VisualTreeHelper.GetDpi(this);
  return new Rect(topLeft.X/dpi.DpiScaleX,topLeft.Y/dpi.DpiScaleY,
   Math.Max(1,(bottomRight.X-topLeft.X)/dpi.DpiScaleX),Math.Max(1,(bottomRight.Y-topLeft.Y)/dpi.DpiScaleY));
 }

 static string PluralBlocks(int n) {
  int mod100=n%100,mod10=n%10;
  if(mod100 is >=11 and <=14)return "блоков";
  return mod10==1?"блок":mod10 is >=2 and <=4?"блока":"блоков";
 }

 static Button MakeActionButton(string icon,string caption,Action click,string tip) {
  var btn=new Button {
   Content=TranslatorIcons.WithText(icon,caption,13,12,true,gap:5),
   Padding=new(9,5,10,5),BorderThickness=new(0),Cursor=Cursors.Hand,ToolTip=tip,
   Template=RoundedTemplate(8)
  };
  AutomationProperties.SetName(btn,caption);
  btn.Click+=(_,_)=>click();
  return btn;
 }

 static Button MakeIconButton(string icon,string tip,double iconSize,double boxSize) {
  var btn=new Button {
   Content=TranslatorIcons.Create(icon,iconSize),
   Width=boxSize,Height=boxSize,Padding=new(0),BorderThickness=new(0),
   ToolTip=tip,Cursor=Cursors.Hand,Template=RoundedTemplate(8)
  };
  AutomationProperties.SetName(btn,tip);
  return btn;
 }

 static Button MakePillButton() {
  var template=new ControlTemplate(typeof(Button));
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
  border.SetValue(Border.BorderThicknessProperty,new Thickness(1));
  border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  border.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  border.SetValue(Border.PaddingProperty,new Thickness(9,4,8,4));
  var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
  presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
  presenter.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(presenter);
  template.VisualTree=border;
  return new Button{Cursor=Cursors.Hand,Template=template};
 }

 static ControlTemplate RoundedTemplate(double radius) {
  var template=new ControlTemplate(typeof(Button));
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
  border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
  presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
  presenter.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(presenter);
  template.VisualTree=border;
  return template;
 }

 static SolidColorBrush Brush(string hex) {
  var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
  brush.Freeze();
  return brush;
 }

 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
}
