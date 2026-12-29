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

internal sealed record ScreenTranslatedBlock(TranslatorOcrBlock Source,string Translated,bool Failed=false) {
 public ScreenTranslatedBlock(TranslatorOcrBlock source,string translated):this(source,translated,false){}
}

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
 readonly Button seamlessBtn;
 readonly Button speakBtn;
 readonly Button copyBtn;
 readonly Button closeBtn;

 readonly Border statusPill;
 readonly ProgressBar progress=new(){IsIndeterminate=true,Width=68,Height=3,Margin=new(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
 readonly TextBlock statusText=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center};
 readonly Button retryBtn;
 readonly Button retryMissingBtn;
 readonly Button quickTranslateAltBtn;

 readonly IntPtr handle;
 readonly Action onRecapture;
 readonly Action<Int32Rect> onRegionSelected;
 readonly Action<bool> onToggleFreeze;
 readonly Action<Rect,Rect> onToggleLanguages;
 readonly Action onSwapLanguages;
 readonly Action<string> onSpeak;
 readonly Action onRetry;
 readonly Action onClose;
 Action onRetryMissing;
 Action onQuickTranslateAlt;
 Action<bool> onToggleSeamless;

 ScreenCaptureResult currentCapture;
 byte[] captureBgra;
 int captureW,captureH,captureStride;
 ScreenTranslatedBlock[] currentBlocks=[];
 string lastProviderCaption="";
 bool lastWasRegion;
 string pendingHintMessage,pendingHintButton;
 readonly List<Border> renderedCards=[];
 int selectedIndex=-1;
 int topCardZIndex;
 int dragCardIndex=-1;
 Point dragCardOriginMouse;
 double dragCardOriginLeft,dragCardOriginTop;
 bool dragCardMoved;
 bool freezeEnabled=true;
 bool seamlessEnabled;
 int blockScalePercent=100;
 int seamlessScalePercent=110;
 bool preventOverlap;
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

  seamlessBtn=MakeActionButton("sparkles","В тексте",()=>{
   seamlessEnabled=!seamlessEnabled;
   ApplyFreezeVisual();
   ApplySeamlessButtonStyle();
   onToggleSeamless?.Invoke(seamlessEnabled);
   if(currentBlocks.Length>0) {
    string hMsg=pendingHintMessage,hBtn=pendingHintButton;
    ShowBlocks(currentBlocks,lastProviderCaption,lastWasRegion);
    if(!string.IsNullOrEmpty(hMsg)&&!string.IsNullOrEmpty(hBtn))ShowSameLanguageHint(hMsg,hBtn);
   }
  },"Заменять буквы прямо в игре/программе без рамок (как в Lookupper)");
  seamlessBtn.Margin=new(0,0,5,0);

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
  hudRow.Children.Add(seamlessBtn);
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

  retryMissingBtn=MakeActionButton("refresh","Повторить пропущенные",()=>onRetryMissing?.Invoke(),"Повторить перевод только пропущенных блоков");
  retryMissingBtn.Margin=new(8,0,0,0);
  retryMissingBtn.Visibility=Visibility.Collapsed;

  quickTranslateAltBtn=MakeActionButton("arrow","Перевести на EN",()=>onQuickTranslateAlt?.Invoke(),"Переключить направление и перевести экран");
  quickTranslateAltBtn.Margin=new(8,0,0,0);
  quickTranslateAltBtn.Visibility=Visibility.Collapsed;

  var statusRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  statusRow.Children.Add(progress);
  statusRow.Children.Add(statusText);
  statusRow.Children.Add(retryBtn);
  statusRow.Children.Add(retryMissingBtn);
  statusRow.Children.Add(quickTranslateAltBtn);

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
  captureBgra=null;captureW=0;captureH=0;captureStride=0;
  freezeEnabled=freeze;
  currentBlocks=[];
  pendingHintMessage=null;pendingHintButton=null;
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

 internal void SetRetryMissingHandler(Action retryMissing)=>onRetryMissing=retryMissing;

 internal void ConfigureExtras(Action quickTranslateAlt,Action<bool> toggleSeamless=null,bool seamless=false,int blockScale=100,bool avoidOverlap=false,int seamlessScale=110) {
  onQuickTranslateAlt=quickTranslateAlt;
  onToggleSeamless=toggleSeamless;
  seamlessEnabled=seamless;
  blockScalePercent=Math.Clamp(blockScale<=0?100:blockScale,70,150);
  seamlessScalePercent=Math.Clamp(seamlessScale<=0?110:seamlessScale,70,150);
  preventOverlap=avoidOverlap;
  ApplySeamlessButtonStyle();
  ApplyFreezeVisual();
 }

 internal void ShowSameLanguageHint(string message,string buttonCaption) {
  pendingHintMessage=message;
  pendingHintButton=buttonCaption;
  statusText.Text=message;
  quickTranslateAltBtn.Content=TranslatorIcons.WithText("arrow",buttonCaption,12,12,true,gap:5);
  AutomationProperties.SetName(quickTranslateAltBtn,buttonCaption);
  quickTranslateAltBtn.Visibility=onQuickTranslateAlt!=null?Visibility.Visible:Visibility.Collapsed;
  statusPill.Visibility=Visibility.Visible;
 }

 void EnsureCapturePixels() {
  if(captureBgra!=null||currentCapture?.Bitmap==null)return;
  try {
   var bmp=currentCapture.Bitmap;
   var bgra=bmp.Format==PixelFormats.Bgra32?bmp:new System.Windows.Media.Imaging.FormatConvertedBitmap(bmp,PixelFormats.Bgra32,null,0);
   captureW=bgra.PixelWidth;captureH=bgra.PixelHeight;captureStride=captureW*4;
   captureBgra=new byte[captureH*captureStride];
   bgra.CopyPixels(captureBgra,captureStride,0);
  }catch {
   captureBgra=null;
  }
 }

 internal void ShowBusy(string message) {
  progress.Visibility=Visibility.Visible;
  statusText.Text=message;
  retryBtn.Visibility=Visibility.Collapsed;
  quickTranslateAltBtn.Visibility=Visibility.Collapsed;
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
  quickTranslateAltBtn.Visibility=Visibility.Collapsed;
  statusPill.Visibility=Visibility.Visible;
  languagePill.IsEnabled=true;
  swapBtn.IsEnabled=true;
  recaptureBtn.IsEnabled=true;
  speakBtn.IsEnabled=currentBlocks.Length>0;
  copyBtn.IsEnabled=currentBlocks.Length>0;
 }

 internal void ShowBlocks(ScreenTranslatedBlock[] blocks,string providerCaption,bool isRegion=false) {
  currentBlocks=blocks??[];
  lastProviderCaption=providerCaption??"";
  lastWasRegion=isRegion;
  pendingHintMessage=null;pendingHintButton=null;
  selectedIndex=-1;
  topCardZIndex=0;
  dragCardIndex=-1;
  dragCardMoved=false;
  blocksCanvas.Children.Clear();
  renderedCards.Clear();

  progress.Visibility=Visibility.Collapsed;
  retryBtn.Visibility=Visibility.Collapsed;
  retryMissingBtn.Visibility=Visibility.Collapsed;
  quickTranslateAltBtn.Visibility=Visibility.Collapsed;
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

  if(seamlessEnabled)EnsureCapturePixels();

  var defaultCardBg=Brush(currentLight?"#FAFFFFFF":"#F7151722");
  var defaultCardBorder=Brush(currentLight?"#A89A84CC":"#AA7E6BB8");
  var defaultCardFg=Brush(currentLight?"#1D1E30":"#F6F5FF");
  var hoverBorder=Brush(currentLight?"#6841C7":"#C4B2FF");
  double cardScale=Math.Clamp(blockScalePercent,70,150)/100.0;
  double seamlessScale=Math.Clamp(seamlessScalePercent,70,150)/100.0;
  double activeScale=seamlessEnabled?seamlessScale:cardScale;
  double topMinY=seamlessEnabled?4:76;
  var originals=new Rect[currentBlocks.Length];
  var placedRects=new Rect[currentBlocks.Length];

  for(int i=0;i<currentBlocks.Length;i++) {
   var blk=currentBlocks[i];
   double rawW=Math.Max(16,blk.Source.Width*sx);
   double rawH=Math.Max(12,blk.Source.Height*sy);
   double padH=seamlessEnabled?6:Math.Clamp(16*cardScale,8,20);
   double padV=seamlessEnabled?3:Math.Clamp(8*cardScale,4,12);
   double origW=Math.Max(seamlessEnabled?22:80,rawW+padH);
   double origH=Math.Max(seamlessEnabled?16:22,rawH+padV);
   double x=Math.Max(seamlessEnabled?2:8,blk.Source.X*sx-(seamlessEnabled?2:6));
   double y=Math.Max(topMinY,blk.Source.Y*sy-(seamlessEnabled?1:4));
   double maxW=seamlessEnabled
    ?Math.Clamp(Math.Max(origW*1.18,origW+28),Math.Max(origW,48),Math.Max(100,canvasW-x-6))
    :Math.Clamp(Math.Max(origW*1.25,240),180,Math.Max(240,canvasW-x-16));

   double lineDipH;
   if(blk.Source.LineHeight>0) {
    lineDipH=blk.Source.LineHeight*sy;
   }else {
    int explicitLines=Math.Max(1,blk.Source.Text.Split('\n').Length);
    lineDipH=rawH/explicitLines;
    if(explicitLines==1&&rawH>=34&&blk.Source.Text.Length>=24&&rawW/Math.Max(1,rawH)<10.0)
     lineDipH=rawH/Math.Max(2,(int)Math.Round(rawH/22.0));
   }
   double fontSize;
   if(seamlessEnabled) {
    // Windows OCR tight glyph height is ~0.92..1.05x WPF Segoe UI FontSize -> 0.94 matches original size at 100%, 110% default is crisp and slightly larger.
    fontSize=Math.Clamp(lineDipH*0.94*seamlessScale,10.5,42.0);
    if(blk.Translated.Length>blk.Source.Text.Length*1.4&&blk.Translated.Length>24&&seamlessScale<=1.15)
     fontSize=Math.Max(10.5,fontSize*0.93);
   }else {
    // Preserve classic readable card font sizing (13..22 px base) scaled by user's block scale slider.
    double classicBase=Math.Clamp(Math.Max(22,lineDipH+8)*0.62,13.0,22.0);
    if(blk.Translated.Length>120)classicBase=Math.Min(classicBase,15.0);
    fontSize=Math.Clamp(classicBase*cardScale,10.0,34.0);
   }

   Brush cardBg=defaultCardBg,cardBorder=defaultCardBorder,cardFg=defaultCardFg;
   if(blk.Failed) {
    cardBorder=Brush("#F3A64B");
    cardBg=Brush(currentLight?"#FFF7EB":"#F72B2118");
    cardFg=Brush(currentLight?"#7A3E00":"#FFD39B");
   } else if(seamlessEnabled) {
    var sampled=TranslatorLiveStabilizer.SampleSeamlessColors(captureBgra,captureW,captureH,captureStride,blk.Source);
    var sbBg=new SolidColorBrush(sampled.Background);sbBg.Freeze();
    var sbFg=new SolidColorBrush(sampled.Foreground);sbFg.Freeze();
    cardBg=sbBg;
    cardFg=sbFg;
    cardBorder=Brushes.Transparent;
   }

   var textBlock=new TextBlock {
    Text=blk.Failed?$"⚠ Не переведено: {blk.Source.Text}":blk.Translated,
    Foreground=cardFg,
    FontSize=fontSize,
    FontWeight=seamlessEnabled&&!blk.Failed?FontWeights.Normal:FontWeights.Medium,
    TextWrapping=TextWrapping.Wrap,
    LineHeight=fontSize*(seamlessEnabled?1.2:1.28),
    VerticalAlignment=VerticalAlignment.Center
   };
   var card=new Border {
    Background=cardBg,
    BorderBrush=cardBorder,
    BorderThickness=new(seamlessEnabled?1.0:1.2),
    CornerRadius=new(seamlessEnabled?2:8),
    Padding=seamlessEnabled?new Thickness(3,1,4,1):new Thickness(Math.Clamp(9*activeScale,5,12),Math.Clamp(5*activeScale,3,8),Math.Clamp(9*activeScale,5,12),Math.Clamp(6*activeScale,3,9)),
    MinWidth=Math.Min(origW,maxW),
    MaxWidth=maxW,
    MinHeight=origH,
    Child=textBlock,
    Cursor=Cursors.SizeAll,
    ToolTip=$"Оригинал: {blk.Source.Text}\nПеретягивание - переместить · Клик - выбрать · Двойной клик - копировать",
    Effect=seamlessEnabled?null:new DropShadowEffect{BlurRadius=10,ShadowDepth=2,Opacity=.34,Color=Colors.Black}
   };
   AutomationProperties.SetName(card,$"Перевод блока {i+1}");

   int idx=i;
   Brush idleBorder=cardBorder;
   card.MouseEnter+=(_,_)=>{if(selectedIndex!=idx)card.BorderBrush=hoverBorder;};
   card.MouseLeave+=(_,_)=>{if(selectedIndex!=idx&&dragCardIndex!=idx)card.BorderBrush=idleBorder;};
   card.MouseLeftButtonDown+=(_,e)=>{
    e.Handled=true;
    Panel.SetZIndex(card,++topCardZIndex);
    if(e.ClickCount>=2) {
     dragCardIndex=-1;
     dragCardMoved=false;
     SelectBlock(idx);
     CopyCurrent();
     return;
    }
    dragCardIndex=idx;
    dragCardMoved=false;
    dragCardOriginMouse=e.GetPosition(blocksCanvas);
    dragCardOriginLeft=Canvas.GetLeft(card);
    dragCardOriginTop=Canvas.GetTop(card);
    if(double.IsNaN(dragCardOriginLeft))dragCardOriginLeft=0;
    if(double.IsNaN(dragCardOriginTop))dragCardOriginTop=0;
    card.CaptureMouse();
   };
   card.MouseMove+=(_,e)=>{
    if(dragCardIndex!=idx||!card.IsMouseCaptured)return;
    e.Handled=true;
    var pos=e.GetPosition(blocksCanvas);
    double dx=pos.X-dragCardOriginMouse.X;
    double dy=pos.Y-dragCardOriginMouse.Y;
    if(!dragCardMoved&&Math.Abs(dx)<4&&Math.Abs(dy)<4)return;
    if(!dragCardMoved) {
     dragCardMoved=true;
     SelectBlock(idx);
    }
    MoveCardTo(idx,dragCardOriginLeft+dx,dragCardOriginTop+dy);
   };
   card.MouseLeftButtonUp+=(_,e)=>{
    if(dragCardIndex!=idx)return;
    e.Handled=true;
    bool moved=dragCardMoved;
    dragCardIndex=-1;
    dragCardMoved=false;
    if(card.IsMouseCaptured)card.ReleaseMouseCapture();
    if(!moved)SelectBlock(selectedIndex==idx?-1:idx);
   };
   card.LostMouseCapture+=(_,_)=>{
    if(dragCardIndex==idx){dragCardIndex=-1;dragCardMoved=false;}
   };

   card.Measure(new Size(maxW,double.PositiveInfinity));
   double measuredW=Math.Max(card.MinWidth,card.DesiredSize.Width);
   double measuredH=Math.Max(card.MinHeight,card.DesiredSize.Height);
   double clampedX=Math.Clamp(x,seamlessEnabled?2:6,Math.Max(seamlessEnabled?2:6,canvasW-measuredW-4));
   double clampedY=Math.Clamp(y,topMinY,Math.Max(topMinY,canvasH-measuredH-4));
   originals[i]=new Rect(clampedX,clampedY,measuredW,measuredH);
   placedRects[i]=originals[i];
   blocksCanvas.Children.Add(card);
   renderedCards.Add(card);
  }

  if(preventOverlap&&placedRects.Length>1) {
   placedRects=ResolveBlockOverlaps(placedRects,originals,canvasW,canvasH,topMinY);
  }
  for(int i=0;i<renderedCards.Count;i++) {
   Canvas.SetLeft(renderedCards[i],placedRects[i].X);
   Canvas.SetTop(renderedCards[i],placedRects[i].Y);
  }

  int failedCount=currentBlocks.Count(b=>b.Failed);
  int okCount=currentBlocks.Length-failedCount;
  string countLabel=$"{currentBlocks.Length} {PluralBlocks(currentBlocks.Length)}";
  string modeLabel=isRegion?$"область · {countLabel}":countLabel;
  if(failedCount>0) {
   statusText.Text=$"⚠ Переведено {okCount} из {currentBlocks.Length} · {providerCaption}";
   retryMissingBtn.Visibility=onRetryMissing!=null?Visibility.Visible:Visibility.Collapsed;
  } else {
   statusText.Text=$"{providerCaption} · {modeLabel} · блоки можно перетягивать · выделите область или Esc";
   retryMissingBtn.Visibility=Visibility.Collapsed;
  }
  statusPill.Visibility=Visibility.Visible;
 }

 internal static Rect[] ResolveBlockOverlaps(Rect[] rects,Rect[] originals,double canvasW,double canvasH,double topMinY=4) {
  if(rects==null||rects.Length<=1)return rects??[];
  var result=(Rect[])rects.Clone();
  var order=Enumerable.Range(0,result.Length)
   .OrderBy(i=>originals[i].Top)
   .ThenBy(i=>originals[i].Left)
   .ToArray();
  var placed=new List<int>(result.Length);
  const double gapX=4.0,gapY=3.0;

  foreach(int idx in order) {
   var r=result[idx];
   for(int iter=0;iter<8;iter++) {
    int hit=-1;
    foreach(int p in placed) {
     var pr=result[p];
     if(r.Left<pr.Right+1&&r.Right+1>pr.Left&&r.Top<pr.Bottom+1&&r.Bottom+1>pr.Top) {
      hit=p;
      break;
     }
    }
    if(hit<0)break;
    var prHit=result[hit];
    double origCy=originals[idx].Top+originals[idx].Height*0.5;
    double hitCy=originals[hit].Top+originals[hit].Height*0.5;
    bool sameRow=Math.Abs(origCy-hitCy)<=Math.Max(originals[idx].Height,originals[hit].Height)*0.55;
    if(sameRow&&originals[idx].Left>=originals[hit].Left-4) {
     double tryX=prHit.Right+gapX;
     if(tryX+r.Width<=canvasW-4){r.X=tryX;continue;}
    }
    double tryY=prHit.Bottom+gapY;
    if(tryY+r.Height<=canvasH-4) {
     r.Y=tryY;
    }else {
     double tryRight=prHit.Right+gapX;
     if(tryRight+r.Width<=canvasW-4)r.X=tryRight;
     else break;
    }
   }
   r.X=Math.Clamp(r.X,4,Math.Max(4,canvasW-r.Width-4));
   r.Y=Math.Clamp(r.Y,topMinY,Math.Max(topMinY,canvasH-r.Height-4));
   result[idx]=r;
   placed.Add(idx);
  }
  return result;
 }

 internal void MoveCardTo(int index,double targetX,double targetY) {
  if(index<0||index>=renderedCards.Count)return;
  var card=renderedCards[index];
  double cw=ActualWidth>0?ActualWidth:Width;
  double ch=ActualHeight>0?ActualHeight:Height;
  double cardW=card.ActualWidth>0?card.ActualWidth:card.MinWidth;
  double cardH=card.ActualHeight>0?card.ActualHeight:card.MinHeight;
  double clampedX=Math.Clamp(targetX,4,Math.Max(4,cw-cardW-4));
  double clampedY=Math.Clamp(targetY,4,Math.Max(4,ch-cardH-4));
  Canvas.SetLeft(card,clampedX);
  Canvas.SetTop(card,clampedY);
  Panel.SetZIndex(card,++topCardZIndex);
 }

 internal Point GetCardPosition(int index) {
  if(index<0||index>=renderedCards.Count)return new Point(double.NaN,double.NaN);
  return new Point(Canvas.GetLeft(renderedCards[index]),Canvas.GetTop(renderedCards[index]));
 }

 void SelectBlock(int index) {
  selectedIndex=index;
  var normal=seamlessEnabled?Brushes.Transparent:Brush(currentLight?"#A89A84CC":"#AA7E6BB8");
  var active=Brush(currentLight?"#6841C7":"#C4B2FF");
  for(int i=0;i<renderedCards.Count;i++) {
   bool isSel=i==selectedIndex;
   renderedCards[i].BorderBrush=isSel?active:normal;
   renderedCards[i].BorderThickness=new(isSel?2.0:(seamlessEnabled?1.0:1.2));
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
  scrim.Background=Brush(freezeEnabled?(seamlessEnabled?"#06000000":"#30080A14"):"#08000000");
  ApplyFreezeButtonStyle();
 }

 void ApplySeamlessButtonStyle() {
  var activeBg=Brush(currentLight?"#EFE8FF":"#2F284A");
  var activeFg=Brush(currentLight?"#6841C7":"#D7C7FF");
  var idleBg=Brush(currentLight?"#EAEBF5":"#26293B");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  seamlessBtn.Background=seamlessEnabled?activeBg:idleBg;
  seamlessBtn.Foreground=seamlessEnabled?activeFg:idleFg;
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
  quickTranslateAltBtn.Background=accent;
  quickTranslateAltBtn.Foreground=Brush(light?"#FFFFFF":"#211735");
  ApplyFreezeButtonStyle();
  ApplySeamlessButtonStyle();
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
