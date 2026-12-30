using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Studio;

internal sealed record TranslatorImagePayload(byte[] Bytes,string MimeType,string Label);

internal sealed class TranslatorImageWindow : Window {
 static readonly HashSet<string> ImageExtensions=new(StringComparer.OrdinalIgnoreCase){".png",".jpg",".jpeg",".webp",".bmp",".gif"};

 readonly Border frame;
 readonly ScrollViewer scroll;
 readonly Border headerBar;
 readonly Border badgeCircle;
 readonly TextBlock titleLabel=new(){Text="Перевод картинки",FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Button languagePill;
 readonly TextBlock languageLabel=new(){FontSize=12.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Viewbox languageChevron=TranslatorIcons.Create("down",11);
 readonly Button quickSwap;
 readonly TextBlock providerLabel=new(){FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new(8,0,6,0)};
 readonly Button settingsButton;
 readonly Button closeButton;

 readonly Border dropZone;
 readonly Rectangle dropDash;
 readonly Border dropIconBadge;
 readonly TextBlock dropTitle=new(){Text="Вставьте картинку или перетащите файл",FontSize=16,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,TextAlignment=TextAlignment.Center};
 readonly TextBlock dropHint=new(){Text="Скриншот из буфера (Ctrl + V) или файл PNG, JPG, WebP, BMP",FontSize=12.5,HorizontalAlignment=HorizontalAlignment.Center,TextAlignment=TextAlignment.Center,Margin=new(0,4,0,0)};
 readonly Border clipboardNotice;
 readonly TextBlock clipboardNoticeText=new(){FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Button pastePrimary;
 readonly Button snipDropButton;
 readonly Button pickFileButton;

 readonly StackPanel workspace=new(){Visibility=Visibility.Collapsed};
 readonly Border imageCard;
 readonly ScrollViewer previewScroll=new(){MaxHeight=360,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent};
 readonly Grid previewHost=new(){HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
 readonly ScaleTransform previewZoom=new(1,1);
 readonly Image originalPreviewLayer=new(){MaxHeight=344,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Center,Visibility=Visibility.Collapsed};
 readonly Image previewImage=new(){MaxHeight=344,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Center};
 readonly Rectangle splitDivider=new(){Width=2,Fill=Brushes.White,HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
 readonly DockPanel splitSliderBar=new(){Margin=new(0,8,0,0),Visibility=Visibility.Collapsed};
 readonly TextBlock splitOrigLabel=new(){Text="Оригинал",FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,8,0)};
 readonly TextBlock splitTransLabel=new(){Text="Перевод",FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new(8,0,0,0)};
 readonly Slider splitSlider=new(){Minimum=0,Maximum=100,Value=50,VerticalAlignment=VerticalAlignment.Center};
 readonly TextBlock imageMeta=new(){FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
 readonly StackPanel imageTogglePanel=new(){Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed};
 readonly Button showTranslatedImgBtn;
 readonly Button showOriginalImgBtn;
 readonly Button showSplitImgBtn;
 readonly Button copyTranslatedImgBtn;
 readonly Button saveTranslatedImgBtn;
 readonly Button zoomOutBtn;
 readonly Button zoomResetBtn;
 readonly Button zoomInBtn;
 readonly Button snipAnotherBtn;
 readonly Button pasteAnotherBtn;
 readonly Button pickAnotherBtn;

 readonly StackPanel statusPanel=new(){Margin=new(0,10,0,0),Visibility=Visibility.Collapsed};
 readonly ProgressBar progress=new(){IsIndeterminate=true,Height=3,Margin=new(0,0,0,6)};
 readonly TextBlock statusText=new(){FontSize=12.5,TextWrapping=TextWrapping.Wrap};
 readonly StackPanel errorActions=new(){Orientation=Orientation.Horizontal,Margin=new(0,8,0,0),Visibility=Visibility.Collapsed};
 readonly Button retryBtn;
 readonly Button configureBtn;

 readonly Border sourceCard;
 readonly TextBlock sourceHeader=new(){Text="Распознанный текст",FontSize=11.5,FontWeight=FontWeights.SemiBold};
 readonly TextBox sourceBox=new(){TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,BorderThickness=new(0),
  Background=Brushes.Transparent,Padding=new(0),MaxHeight=96,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
  HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxLength=TranslatorInput.Limit,FontSize=13.5};
 readonly Button speakSourceBtn;
 readonly Button applySourceBtn;

 readonly Border resultCard;
 readonly TextBlock resultHeader=new(){Text="Перевод",FontSize=11.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly TextBlock timingBadge=new(){FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new(8,0,0,0),Visibility=Visibility.Collapsed};
 readonly Button altLangRetryBtn;
 readonly Border blockEditorCard;
 readonly WrapPanel blockChipsRow=new(){Margin=new(0,4,0,6)};
 readonly TextBox blockTextInput=new(){TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=42,MaxHeight=72,FontSize=12.5,Padding=new(6,4,6,4)};
 readonly TextBox blockXInput=new(){Width=48,FontSize=11.5,Padding=new(4,2,4,2)};
 readonly TextBox blockYInput=new(){Width=48,FontSize=11.5,Padding=new(4,2,4,2)};
 readonly TextBox blockWInput=new(){Width=48,FontSize=11.5,Padding=new(4,2,4,2)};
 readonly TextBox blockHInput=new(){Width=48,FontSize=11.5,Padding=new(4,2,4,2)};
 readonly TextBlock blockEditorStatus=new(){FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new(8,0,0,0)};
 readonly Button retranslateBlockBtn;
 ScreenTranslatedBlock[] editableBlocks=[];
 int selectedEditBlock=-1;
 string altCandidateLang;
 Action<string> onRetryWithCandidateLang;
 Action<int,TranslatorOcrBlock> onRetranslateSingleBlock;
 readonly TextBox resultBox=new(){IsReadOnly=true,IsReadOnlyCaretVisible=false,TextWrapping=TextWrapping.Wrap,
  BorderThickness=new(0),Background=Brushes.Transparent,Padding=new(0),MaxHeight=175,
  VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=18};
 readonly ComboBox stylePicker=new(){MinWidth=120,Margin=new(0,0,8,0),DisplayMemberPath="Name",SelectedValuePath="Tone",Visibility=Visibility.Collapsed};
 readonly Button saveWordBtn;
 readonly Button speakResultBtn;
 readonly Button copyResultBtn;
 readonly TextBlock copyFeedback=new(){FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,8,0),Visibility=Visibility.Collapsed};

 readonly TranslateTransform slideTransform=new();
 readonly IntPtr handle;

 readonly Action<TranslatorImagePayload> onImageLoaded;
 readonly Action<string> onEditSource;
 readonly Action<TranslatorTone> onTone;
 readonly Action onRetry;
 readonly Action onOpenSettings;
 readonly Action<Rect,Rect> onToggleLanguages;
 readonly Action onSwapLanguages;
 readonly Action onSpeakSource;
 readonly Action onSpeakResult;
 readonly Action onClose;
 Action onSnipScreen;
 Func<string,string,bool> onSaveWord;

 byte[] originalImageBytes;
 byte[] translatedImageBytes;
 BitmapImage decodedOriginal;
 BitmapImage decodedTranslated;
 int imageViewMode; // 0 = original, 1 = translated, 2 = split
 double zoomFactor=1.0;
 bool wordSaved;
 string submittedSource="";
 string speakingTarget;
 bool currentLight;
 bool updating;
 TranslatorTone[] activeTones=TranslatorLanguages.SingleTone;

 internal bool OwnsHandle(IntPtr hwnd)=>hwnd!=IntPtr.Zero&&hwnd==handle;
 internal string CurrentSourceText=>sourceBox.Text.Trim();
 internal string CurrentResultText=>resultBox.Text.Trim();

 internal void ConfigureExtras(Action snipScreen,Func<string,string,bool> saveWord,
  Action<string> retryWithCandidateLang=null,Action<int,TranslatorOcrBlock> retranslateSingleBlock=null) {
  onSnipScreen=snipScreen;
  onSaveWord=saveWord;
  onRetryWithCandidateLang=retryWithCandidateLang;
  onRetranslateSingleBlock=retranslateSingleBlock;
  snipDropButton.Visibility=snipScreen!=null?Visibility.Visible:Visibility.Collapsed;
  snipAnotherBtn.Visibility=snipScreen!=null?Visibility.Visible:Visibility.Collapsed;
  saveWordBtn.Visibility=saveWord!=null?Visibility.Visible:Visibility.Collapsed;
 }

 internal void SetCloseCandidate(string candidateCode) {
  altCandidateLang=string.IsNullOrWhiteSpace(candidateCode)?null:candidateCode.Trim();
  if(altCandidateLang==null||onRetryWithCandidateLang==null) {
   altLangRetryBtn.Visibility=Visibility.Collapsed;
   return;
  }
  string name=TranslatorLanguages.Find(altCandidateLang)?.Name??altCandidateLang.ToUpperInvariant();
  altLangRetryBtn.Content=$"Повторить как {name} ({altCandidateLang.ToUpperInvariant()})";
  altLangRetryBtn.Visibility=Visibility.Visible;
 }

 internal void SetEditableBlocks(ScreenTranslatedBlock[] blocks,int keepSelection=-1) {
  editableBlocks=blocks??[];
  blockChipsRow.Children.Clear();
  if(editableBlocks.Length==0||onRetranslateSingleBlock==null) {
   selectedEditBlock=-1;
   blockEditorCard.Visibility=Visibility.Collapsed;
   return;
  }
  for(int i=0;i<editableBlocks.Length;i++) {
   int idx=i;
   var blk=editableBlocks[i];
   string tag=(blk.Failed?"⚠ ":"")+ $"#{i+1}";
   var chip=MakeMiniButton(tag,()=>SelectEditableBlock(idx));
   chip.ToolTip=blk.Source.Text;
   chip.Margin=new(0,0,4,4);
   AutomationProperties.SetName(chip,$"Блок OCR {i+1}");
   blockChipsRow.Children.Add(chip);
  }
  blockEditorCard.Visibility=Visibility.Visible;
  SelectEditableBlock(keepSelection>=0&&keepSelection<editableBlocks.Length?keepSelection:0);
 }

 void SelectEditableBlock(int idx) {
  if(idx<0||idx>=editableBlocks.Length){selectedEditBlock=-1;return;}
  selectedEditBlock=idx;
  var blk=editableBlocks[idx];
  blockTextInput.Text=blk.Source.Text;
  blockXInput.Text=Math.Round(blk.Source.X).ToString(System.Globalization.CultureInfo.InvariantCulture);
  blockYInput.Text=Math.Round(blk.Source.Y).ToString(System.Globalization.CultureInfo.InvariantCulture);
  blockWInput.Text=Math.Round(blk.Source.Width).ToString(System.Globalization.CultureInfo.InvariantCulture);
  blockHInput.Text=Math.Round(blk.Source.Height).ToString(System.Globalization.CultureInfo.InvariantCulture);
  blockEditorStatus.Text=blk.Failed?"⚠ Блок не переведён":$"Перевод: {(blk.Translated.Length>48?blk.Translated[..48]+"…":blk.Translated)}";
 }

 void ApplySingleBlockRetranslate() {
  if(selectedEditBlock<0||selectedEditBlock>=editableBlocks.Length||onRetranslateSingleBlock==null)return;
  string newText=blockTextInput.Text.Trim();
  if(string.IsNullOrEmpty(newText))return;
  var old=editableBlocks[selectedEditBlock].Source;
  double Parse(TextBox box,double fb)=>double.TryParse(box.Text.Replace(',','.'),System.Globalization.CultureInfo.InvariantCulture,out double v)&&double.IsFinite(v)?Math.Max(0,v):fb;
  var updated=new TranslatorOcrBlock(
   Parse(blockXInput,old.X),
   Parse(blockYInput,old.Y),
   Math.Max(8,Parse(blockWInput,old.Width)),
   Math.Max(8,Parse(blockHInput,old.Height)),
   newText){LineHeight=old.LineHeight};
  blockEditorStatus.Text="Переводим выбранную строку…";
  onRetranslateSingleBlock(selectedEditBlock,updated);
 }

 internal void SetImageExtras(string timingCaption,bool saved) {
  timingBadge.Text=timingCaption??"";
  timingBadge.Visibility=string.IsNullOrWhiteSpace(timingCaption)?Visibility.Collapsed:Visibility.Visible;
  wordSaved=saved;
  ApplySaveWordStyle();
 }

 internal TranslatorImageWindow(
  Action<TranslatorImagePayload> onImageLoaded,
  Action<string> onEditSource,
  Action<TranslatorTone> onTone,
  Action onRetry,
  Action onOpenSettings,
  Action<Rect,Rect> onToggleLanguages,
  Action onSwapLanguages,
  Action onSpeakSource,
  Action onSpeakResult,
  Action onClose) {
  this.onImageLoaded=onImageLoaded;
  this.onEditSource=onEditSource;
  this.onTone=onTone;
  this.onRetry=onRetry;
  this.onOpenSettings=onOpenSettings;
  this.onToggleLanguages=onToggleLanguages;
  this.onSwapLanguages=onSwapLanguages;
  this.onSpeakSource=onSpeakSource;
  this.onSpeakResult=onSpeakResult;
  this.onClose=onClose;

  Title="Orbinexis · Перевод картинки";
  ShowInTaskbar=false;
  Topmost=true;
  WindowStyle=WindowStyle.None;
  ResizeMode=ResizeMode.NoResize;
  SizeToContent=SizeToContent.Height;
  AllowsTransparency=true;
  AllowDrop=true;
  Width=680;
  MaxHeight=820;
  Background=Brushes.Transparent;
  FontFamily=new FontFamily("Segoe UI");

  // Header
  badgeCircle=new Border{
   Width=30,Height=30,CornerRadius=new(9),Margin=new(0,0,10,0),
   Child=TranslatorIcons.Create("image",16)
  };
  languagePill=MakePillButton();
  var pillInner=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  pillInner.Children.Add(languageLabel);
  languageChevron.Margin=new(5,1,0,0);
  pillInner.Children.Add(languageChevron);
  languagePill.Content=pillInner;
  languagePill.Margin=new(12,0,0,0);
  languagePill.ToolTip="Выбрать язык перевода";
  AutomationProperties.SetName(languagePill,"Выбрать язык перевода");
  languagePill.Click+=(_,_)=>onToggleLanguages(GetPillScreenRect(),GetWindowScreenRect());

  quickSwap=MakeIconButton("swap","Поменять языки местами",13,28);
  quickSwap.Margin=new(5,0,0,0);
  quickSwap.Click+=(_,_)=>onSwapLanguages();

  settingsButton=MakeIconButton("gear","Настройки переводчика",14,30);
  settingsButton.Margin=new(0,0,5,0);
  settingsButton.Click+=(_,_)=>onOpenSettings();

  closeButton=MakeIconButton("close","Закрыть · Esc",14,30);
  closeButton.Click+=(_,_)=>onClose();

  var headerRight=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  headerRight.Children.Add(settingsButton);
  headerRight.Children.Add(closeButton);

  var headerLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  headerLeft.Children.Add(badgeCircle);
  headerLeft.Children.Add(titleLabel);
  headerLeft.Children.Add(languagePill);
  headerLeft.Children.Add(quickSwap);

  var headerDock=new DockPanel{LastChildFill=true};
  DockPanel.SetDock(headerRight,Dock.Right);
  headerDock.Children.Add(headerRight);
  DockPanel.SetDock(headerLeft,Dock.Left);
  headerDock.Children.Add(headerLeft);
  headerDock.Children.Add(providerLabel);

  headerBar=new Border{Padding=new(16,12,14,12),BorderThickness=new(0,0,0,1),Child=headerDock};
  headerBar.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed&&e.OriginalSource is not Button)DragMove();};

  // Drop zone
  dropDash=new Rectangle{
   RadiusX=13,RadiusY=13,StrokeThickness=1.5,
   StrokeDashArray=new DoubleCollection{5,4},
   IsHitTestVisible=false
  };
  dropIconBadge=new Border{
   Width=52,Height=52,CornerRadius=new(15),HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,0,0,12),
   Child=TranslatorIcons.Create("image",26)
  };
  var clipDot=new Ellipse{Width=7,Height=7,Margin=new(0,0,7,0),VerticalAlignment=VerticalAlignment.Center,Fill=Brush("#74DEBF")};
  var clipNoticeRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  clipNoticeRow.Children.Add(clipDot);
  clipNoticeRow.Children.Add(clipboardNoticeText);
  clipboardNotice=new Border{
   CornerRadius=new(12),Padding=new(12,5,13,5),Margin=new(0,12,0,0),
   HorizontalAlignment=HorizontalAlignment.Center,Visibility=Visibility.Collapsed,
   Child=clipNoticeRow
  };

  pastePrimary=MakeActionButton("clipboard","Вставить из буфера · Ctrl + V",true,()=>PasteFromClipboard());
  snipDropButton=MakeActionButton("crop","Вырезать область экрана",false,()=>onSnipScreen?.Invoke());
  pickFileButton=MakeActionButton("upload","Выбрать файл…",false,()=>PickImageFile());
  var dropButtons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,16,0,0)};
  pastePrimary.Margin=new(0,0,8,6);
  snipDropButton.Margin=new(0,0,8,6);
  pickFileButton.Margin=new(0,0,0,6);
  dropButtons.Children.Add(pastePrimary);
  dropButtons.Children.Add(snipDropButton);
  dropButtons.Children.Add(pickFileButton);

  var dropStack=new StackPanel{Margin=new(22,24,22,22),HorizontalAlignment=HorizontalAlignment.Center};
  dropStack.Children.Add(dropIconBadge);
  dropStack.Children.Add(dropTitle);
  dropStack.Children.Add(dropHint);
  dropStack.Children.Add(clipboardNotice);
  dropStack.Children.Add(dropButtons);

  var dropGrid=new Grid();
  dropGrid.Children.Add(dropDash);
  dropGrid.Children.Add(dropStack);
  dropZone=new Border{CornerRadius=new(13),Child=dropGrid,Margin=new(0,2,0,0)};

  // Loaded image card
  showTranslatedImgBtn=MakeMiniButton("На картинке",()=>SetImageViewMode(1));
  showOriginalImgBtn=MakeMiniButton("Оригинал",()=>SetImageViewMode(0));
  showSplitImgBtn=MakeMiniButton("Шторка",()=>SetImageViewMode(2));
  AutomationProperties.SetName(showTranslatedImgBtn,"На картинке");
  AutomationProperties.SetName(showOriginalImgBtn,"Оригинал");
  AutomationProperties.SetName(showSplitImgBtn,"Шторка до и после");

  copyTranslatedImgBtn=MakeIconButton("copy","Скопировать переведённую картинку",13,28);
  copyTranslatedImgBtn.Margin=new(4,0,0,0);
  copyTranslatedImgBtn.Click+=(_,_)=>CopyTranslatedImage();
  saveTranslatedImgBtn=MakeIconButton("download","Сохранить переведённую картинку",13,28);
  saveTranslatedImgBtn.Margin=new(4,0,0,0);
  saveTranslatedImgBtn.Click+=(_,_)=>SaveTranslatedImage();
  imageTogglePanel.Children.Add(showTranslatedImgBtn);
  imageTogglePanel.Children.Add(showOriginalImgBtn);
  imageTogglePanel.Children.Add(showSplitImgBtn);
  imageTogglePanel.Children.Add(copyTranslatedImgBtn);
  imageTogglePanel.Children.Add(saveTranslatedImgBtn);

  zoomOutBtn=MakeIconButton("minus","Уменьшить масштаб",12,26);
  zoomOutBtn.Margin=new(6,0,0,0);
  zoomOutBtn.Click+=(_,_)=>SetZoom(zoomFactor-0.25);
  zoomResetBtn=MakeMiniButton("100%",()=>SetZoom(1.0));
  zoomResetBtn.Margin=new(3,0,3,0);
  AutomationProperties.SetName(zoomResetBtn,"Сбросить масштаб");
  zoomInBtn=MakeIconButton("add","Увеличить масштаб",12,26);
  zoomInBtn.Click+=(_,_)=>SetZoom(zoomFactor+0.25);

  snipAnotherBtn=MakeIconButton("crop","Вырезать область экрана",13,28);
  snipAnotherBtn.Margin=new(6,0,0,0);
  snipAnotherBtn.Click+=(_,_)=>onSnipScreen?.Invoke();
  pasteAnotherBtn=MakeIconButton("clipboard","Вставить новую картинку (Ctrl + V)",13,28);
  pasteAnotherBtn.Margin=new(4,0,0,0);
  pasteAnotherBtn.Click+=(_,_)=>PasteFromClipboard();
  pickAnotherBtn=MakeIconButton("upload","Выбрать другой файл",13,28);
  pickAnotherBtn.Margin=new(4,0,0,0);
  pickAnotherBtn.Click+=(_,_)=>PickImageFile();

  var imgBarRight=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  imgBarRight.Children.Add(imageTogglePanel);
  imgBarRight.Children.Add(zoomOutBtn);
  imgBarRight.Children.Add(zoomResetBtn);
  imgBarRight.Children.Add(zoomInBtn);
  imgBarRight.Children.Add(snipAnotherBtn);
  imgBarRight.Children.Add(pasteAnotherBtn);
  imgBarRight.Children.Add(pickAnotherBtn);

  var imgBar=new DockPanel{Margin=new(0,0,0,8)};
  DockPanel.SetDock(imgBarRight,Dock.Right);
  imgBar.Children.Add(imgBarRight);
  imgBar.Children.Add(imageMeta);

  previewHost.LayoutTransform=previewZoom;
  previewHost.Children.Add(originalPreviewLayer);
  previewHost.Children.Add(previewImage);
  previewHost.Children.Add(splitDivider);
  previewImage.SizeChanged+=(_,_)=>UpdateSplitClip();
  previewHost.SizeChanged+=(_,_)=>UpdateSplitClip();
  previewScroll.Content=previewHost;
  previewScroll.PreviewMouseWheel+=(_,e)=>{
   if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;
   e.Handled=true;
   SetZoom(zoomFactor+(e.Delta>0?0.25:-0.25));
  };

  DockPanel.SetDock(splitOrigLabel,Dock.Left);
  DockPanel.SetDock(splitTransLabel,Dock.Right);
  splitSliderBar.Children.Add(splitOrigLabel);
  splitSliderBar.Children.Add(splitTransLabel);
  splitSliderBar.Children.Add(splitSlider);
  splitSlider.ValueChanged+=(_,_)=>UpdateSplitClip();
  AutomationProperties.SetName(splitSlider,"Шторка сравнения оригинала и перевода");

  var imgStack=new StackPanel();
  imgStack.Children.Add(imgBar);
  var imgFrame=new Border{CornerRadius=new(9),ClipToBounds=true,Child=previewScroll};
  imgStack.Children.Add(imgFrame);
  imgStack.Children.Add(splitSliderBar);
  imageCard=new Border{CornerRadius=new(12),Padding=new(12,10,12,12),BorderThickness=new(1),Child=imgStack};

  // Status + errors
  retryBtn=MakeActionButton("refresh","Повторить",true,()=>onRetry());
  retryBtn.Margin=new(0,0,8,0);
  configureBtn=MakeActionButton("gear","Настроить подключение",false,()=>onOpenSettings());
  errorActions.Children.Add(retryBtn);
  errorActions.Children.Add(configureBtn);
  statusPanel.Children.Add(progress);
  statusPanel.Children.Add(statusText);
  statusPanel.Children.Add(errorActions);

  // Source recognized text card
  speakSourceBtn=MakeIconButton("volume","Озвучить распознанный текст",13,28);
  speakSourceBtn.Click+=(_,_)=>onSpeakSource();
  applySourceBtn=MakeIconButton("arrow","Перевести изменённый текст",13,28);
  applySourceBtn.Margin=new(5,0,0,0);
  applySourceBtn.Visibility=Visibility.Collapsed;
  applySourceBtn.Click+=(_,_)=>SubmitSourceEdit();

  sourceBox.Template=BorderlessTextBoxTemplate();
  resultBox.Template=BorderlessTextBoxTemplate();
  sourceBox.TextChanged+=(_,_)=>{if(!updating)UpdateApplyVisibility();};
  sourceBox.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Shift)==0) {
    e.Handled=true;
    SubmitSourceEdit();
   }
  };
  AutomationProperties.SetName(sourceBox,"Распознанный текст");

  var srcHeadDock=new DockPanel{Margin=new(0,0,0,6)};
  var srcHeadBtns=new StackPanel{Orientation=Orientation.Horizontal};
  srcHeadBtns.Children.Add(speakSourceBtn);
  srcHeadBtns.Children.Add(applySourceBtn);
  DockPanel.SetDock(srcHeadBtns,Dock.Right);
  srcHeadDock.Children.Add(srcHeadBtns);
  srcHeadDock.Children.Add(sourceHeader);

  var srcStack=new StackPanel();
  srcStack.Children.Add(srcHeadDock);
  srcStack.Children.Add(sourceBox);
  sourceCard=new Border{CornerRadius=new(12),Padding=new(12,10,12,10),BorderThickness=new(1),Margin=new(0,10,0,0),Child=srcStack,Visibility=Visibility.Collapsed};

  // Result translation card
  saveWordBtn=MakeIconButton("star","Сохранить в «Мои слова»",14,30);
  saveWordBtn.Margin=new(0,0,6,0);
  saveWordBtn.Visibility=Visibility.Collapsed;
  saveWordBtn.Click+=(_,_)=>{
   if(onSaveWord==null||string.IsNullOrWhiteSpace(CurrentResultText))return;
   if(onSaveWord(CurrentSourceText,CurrentResultText)){wordSaved=true;ApplySaveWordStyle();}
  };
  speakResultBtn=MakeIconButton("volume","Озвучить перевод",14,30);
  speakResultBtn.Margin=new(0,0,6,0);
  speakResultBtn.Click+=(_,_)=>onSpeakResult();
  copyResultBtn=MakeActionButton("copy","Скопировать",true,()=>CopyTranslation());

  stylePicker.SelectionChanged+=(_,_)=>{
   if(!updating&&stylePicker.SelectedValue is TranslatorTone selected)onTone(selected);
  };
  AutomationProperties.SetName(stylePicker,"Стиль перевода");
  AutomationProperties.SetName(resultBox,"Перевод текста с картинки");

  var resHeadRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  resHeadRow.Children.Add(resultHeader);
  resHeadRow.Children.Add(timingBadge);
  altLangRetryBtn=MakeMiniButton("Повторить другим языком",()=>{if(altCandidateLang!=null)onRetryWithCandidateLang?.Invoke(altCandidateLang);});
  altLangRetryBtn.Margin=new(8,0,0,0);
  altLangRetryBtn.Visibility=Visibility.Collapsed;
  resHeadRow.Children.Add(altLangRetryBtn);
  var resHeadDock=new DockPanel{Margin=new(0,0,0,6)};
  resHeadDock.Children.Add(resHeadRow);

  // Per-block inline OCR text + bbox editor (re-translates ONLY the edited block)
  retranslateBlockBtn=MakeActionButton("arrow","Перевести строку",true,ApplySingleBlockRetranslate);
  AutomationProperties.SetName(retranslateBlockBtn,"Перевести только выбранную строку");
  var bboxRow=new WrapPanel{Margin=new(0,6,0,6),VerticalAlignment=VerticalAlignment.Center};
  void AddCoord(string lbl,TextBox tb){
   bboxRow.Children.Add(new TextBlock{Text=lbl,FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,3,0),Opacity=.75});
   tb.Margin=new(0,0,8,0);bboxRow.Children.Add(tb);
  }
  AddCoord("X:",blockXInput);AddCoord("Y:",blockYInput);AddCoord("W:",blockWInput);AddCoord("H:",blockHInput);
  bboxRow.Children.Add(retranslateBlockBtn);
  bboxRow.Children.Add(blockEditorStatus);
  var blkStack=new StackPanel();
  blkStack.Children.Add(new TextBlock{Text="Правка распознанной строки и рамки (перевод одного блока)",FontSize=11.5,FontWeight=FontWeights.SemiBold,Opacity=.82});
  blkStack.Children.Add(blockChipsRow);
  blkStack.Children.Add(blockTextInput);
  blkStack.Children.Add(bboxRow);
  blockEditorCard=new Border{CornerRadius=new(12),Padding=new(12,9,12,9),BorderThickness=new(1),Margin=new(0,10,0,0),Child=blkStack,Visibility=Visibility.Collapsed};

  var resFooter=new DockPanel{Margin=new(0,10,0,0)};
  var resActions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  resActions.Children.Add(copyFeedback);
  resActions.Children.Add(saveWordBtn);
  resActions.Children.Add(speakResultBtn);
  resActions.Children.Add(copyResultBtn);
  DockPanel.SetDock(resActions,Dock.Right);
  resFooter.Children.Add(resActions);
  resFooter.Children.Add(stylePicker);

  var resStack=new StackPanel();
  resStack.Children.Add(resHeadDock);
  resStack.Children.Add(resultBox);
  resStack.Children.Add(resFooter);
  resultCard=new Border{CornerRadius=new(12),Padding=new(12,10,12,12),BorderThickness=new(1),Margin=new(0,10,0,0),Child=resStack,Visibility=Visibility.Collapsed};

  workspace.Children.Add(imageCard);
  workspace.Children.Add(statusPanel);
  workspace.Children.Add(blockEditorCard);
  workspace.Children.Add(sourceCard);
  workspace.Children.Add(resultCard);

  var bodyContent=new StackPanel{Margin=new(16,14,16,16)};
  bodyContent.Children.Add(dropZone);
  bodyContent.Children.Add(workspace);

  scroll=new ScrollViewer{
   Content=bodyContent,
   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
   MaxHeight=730
  };

  var shell=new DockPanel();
  DockPanel.SetDock(headerBar,Dock.Top);
  shell.Children.Add(headerBar);
  shell.Children.Add(scroll);

  frame=new Border{
   CornerRadius=new(16),BorderThickness=new(1),Child=shell,Margin=new(8),
   Effect=new DropShadowEffect{BlurRadius=22,ShadowDepth=6,Opacity=.38,Color=Colors.Black}
  };
  var root=new Grid{RenderTransform=slideTransform};
  root.Children.Add(frame);
  Content=root;
  StudioTheme.Apply(this);
  Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Studio;component/TranslatorPrototypeTheme.xaml")});
  Background=Brushes.Transparent;
  // Keyboard & Drag-Drop
  PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape) {e.Handled=true;onClose();return;}
   if(e.Key==Key.V&&(Keyboard.Modifiers&ModifierKeys.Control)!=0) {
    // Allow normal text paste when focused inside editable sourceBox, unless clipboard holds an image!
    if(sourceBox.IsKeyboardFocused&&!HasClipboardImageOrImageFile())return;
    e.Handled=true;
    PasteFromClipboard();
   }
  };
  PreviewDragOver+=(_,e)=>{
   bool valid=ExtractDroppedImagePath(e.Data)!=null;
   e.Effects=valid?DragDropEffects.Copy:DragDropEffects.None;
   e.Handled=true;
   if(valid)dropDash.Stroke=Brush(currentLight?"#6841C7":"#C4B2FF");
  };
  DragLeave+=(_,_)=>ApplyTheme(currentLight);
  Drop+=(_,e)=>{
   ApplyTheme(currentLight);
   string path=ExtractDroppedImagePath(e.Data);
   if(path!=null){e.Handled=true;LoadFromFile(path);}
  };

  handle=new WindowInteropHelper(this).EnsureHandle();
  ApplyTheme(false);
 }

 internal void Open(string languageCaption,string providerCaption,bool canSwap,bool light,string speechEngine) {
  ApplyTheme(light);
  UpdateHeader(languageCaption,providerCaption,canSwap,speechEngine);
  RefreshClipboardHint();
  bool wasVisible=IsVisible;
  if(!wasVisible) {
   Opacity=SystemParameters.ClientAreaAnimation?0:1;
   slideTransform.Y=SystemParameters.ClientAreaAnimation?6:0;
   Show();
   CenterOnCursorMonitor();
   if(SystemParameters.ClientAreaAnimation) {
    var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
    BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(130)){EasingFunction=ease});
    slideTransform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(130)){EasingFunction=ease});
   }
  }
  Activate();
  Focus();
 }

 internal void UpdateHeader(string languageCaption,string providerCaption,bool canSwap,string speechEngine) {
  languageLabel.Text=languageCaption;
  languagePill.ToolTip=$"{languageCaption} · Нажмите, чтобы сменить язык";
  quickSwap.Visibility=canSwap?Visibility.Visible:Visibility.Collapsed;
  providerLabel.Text=providerCaption;
  providerLabel.ToolTip=providerCaption;
  speakSourceBtn.ToolTip=$"Озвучить распознанный текст ({speechEngine})";
  speakResultBtn.ToolTip=$"Озвучить перевод ({speechEngine})";
 }

 internal void SetSpeakingState(string target) {
  speakingTarget=target;
  ApplySpeechButtonStyle();
 }

 internal void ShowImagePreview(byte[] bytes,string label) {
  originalImageBytes=bytes;
  translatedImageBytes=null;
  decodedTranslated=null;
  imageViewMode=0;
  wordSaved=false;
  timingBadge.Visibility=Visibility.Collapsed;
  imageTogglePanel.Visibility=Visibility.Collapsed;
  splitSliderBar.Visibility=Visibility.Collapsed;
  originalPreviewLayer.Visibility=Visibility.Collapsed;
  splitDivider.Visibility=Visibility.Collapsed;
  previewImage.Clip=null;
  SetZoom(1.0);
  imageMeta.Text=label;
  try {
   decodedOriginal=TranslatorOcr.DecodeImage(bytes);
   previewImage.Source=decodedOriginal;
   originalPreviewLayer.Source=decodedOriginal;
  }catch {
   decodedOriginal=null;
   previewImage.Source=null;
   originalPreviewLayer.Source=null;
  }
  dropZone.Visibility=Visibility.Collapsed;
  workspace.Visibility=Visibility.Visible;
  sourceCard.Visibility=Visibility.Collapsed;
  resultCard.Visibility=Visibility.Collapsed;
  copyFeedback.Visibility=Visibility.Collapsed;
  ApplySaveWordStyle();
  UpdateLayout();
 }

 internal void ShowBusy(string message) {
  statusPanel.Visibility=Visibility.Visible;
  progress.Visibility=Visibility.Visible;
  statusText.Text=message;
  errorActions.Visibility=Visibility.Collapsed;
  languagePill.IsEnabled=false;
  quickSwap.IsEnabled=false;
  stylePicker.IsEnabled=false;
 }

 internal void ShowError(string message,bool canRetry=true,bool showConfigure=true) {
  statusPanel.Visibility=Visibility.Visible;
  progress.Visibility=Visibility.Collapsed;
  statusText.Text=message;
  retryBtn.Visibility=canRetry?Visibility.Visible:Visibility.Collapsed;
  configureBtn.Visibility=showConfigure?Visibility.Visible:Visibility.Collapsed;
  errorActions.Visibility=canRetry||showConfigure?Visibility.Visible:Visibility.Collapsed;
  languagePill.IsEnabled=true;
  quickSwap.IsEnabled=true;
  stylePicker.IsEnabled=true;
 }

 internal void ShowResult(string recognizedSource,string translatedText,byte[] translatedImage,
  TranslatorTone[] supportedTones,TranslatorTone selectedTone,int textSize) {
  statusPanel.Visibility=Visibility.Collapsed;
  languagePill.IsEnabled=true;
  quickSwap.IsEnabled=true;

  if(translatedImage!=null&&translatedImage.Length>0) {
   translatedImageBytes=translatedImage;
   try{decodedTranslated=TranslatorOcr.DecodeImage(translatedImage);}catch{decodedTranslated=null;}
   imageTogglePanel.Visibility=decodedTranslated!=null?Visibility.Visible:Visibility.Collapsed;
   SetImageViewMode(decodedTranslated!=null?1:0);
  }else {
   translatedImageBytes=null;
   decodedTranslated=null;
   imageTogglePanel.Visibility=Visibility.Collapsed;
   SetImageViewMode(0);
  }

  submittedSource=(recognizedSource??"").Trim();
  updating=true;
  sourceBox.Text=submittedSource;
  updating=false;
  applySourceBtn.Visibility=Visibility.Collapsed;
  sourceHeader.Text=string.IsNullOrEmpty(submittedSource)?"Распознанный текст":$"Распознанный текст  ·  {submittedSource.Length} симв.";
  sourceCard.Visibility=string.IsNullOrEmpty(submittedSource)?Visibility.Collapsed:Visibility.Visible;
  speakSourceBtn.IsEnabled=!string.IsNullOrEmpty(submittedSource);

  string finalTranslation=(translatedText??"").Trim();
  resultBox.Text=finalTranslation;
  resultBox.FontSize=Math.Clamp(textSize,15,24);
  resultHeader.Text=string.IsNullOrEmpty(finalTranslation)?"Перевод":$"Перевод  ·  {finalTranslation.Length} симв.";
  resultCard.Visibility=string.IsNullOrEmpty(finalTranslation)?Visibility.Collapsed:Visibility.Visible;
  speakResultBtn.IsEnabled=!string.IsNullOrEmpty(finalTranslation);
  copyResultBtn.IsEnabled=!string.IsNullOrEmpty(finalTranslation);
  copyFeedback.Visibility=Visibility.Collapsed;

  bool hasTones=supportedTones is {Length:>1}&&!string.IsNullOrEmpty(submittedSource);
  if(hasTones) {
   if(!activeTones.SequenceEqual(supportedTones)) {
    activeTones=supportedTones;
    updating=true;
    stylePicker.ItemsSource=activeTones.Select(item=>new ToneOption(item,TranslatorLanguages.ToneName(item))).ToArray();
    updating=false;
   }
   updating=true;
   stylePicker.SelectedValue=selectedTone;
   updating=false;
  }
  stylePicker.IsEnabled=true;
  stylePicker.Visibility=hasTones?Visibility.Visible:Visibility.Collapsed;
  UpdateLayout();
 }

 internal void ResetToDropZone() {
  originalImageBytes=null;
  translatedImageBytes=null;
  decodedOriginal=null;
  decodedTranslated=null;
  imageViewMode=0;
  wordSaved=false;
  previewImage.Source=null;
  originalPreviewLayer.Source=null;
  previewImage.Clip=null;
  splitSliderBar.Visibility=Visibility.Collapsed;
  splitDivider.Visibility=Visibility.Collapsed;
  originalPreviewLayer.Visibility=Visibility.Collapsed;
  SetZoom(1.0);
  submittedSource="";
  sourceBox.Text="";
  resultBox.Text="";
  timingBadge.Visibility=Visibility.Collapsed;
  workspace.Visibility=Visibility.Collapsed;
  dropZone.Visibility=Visibility.Visible;
  RefreshClipboardHint();
 }

 internal bool TryAutoPasteFreshClipboard(ref string lastHash) {
  try {
   if(!Clipboard.ContainsImage())return false;
   var bmp=Clipboard.GetImage();
   if(bmp==null)return false;
   byte[] png=TranslatorOcr.EncodeBitmapSourceAsPng(bmp);
   string hash=Convert.ToHexString(SHA256.HashData(png));
   if(string.Equals(hash,lastHash,StringComparison.Ordinal))return false;
   lastHash=hash;
   string label=$"Из буфера · {bmp.PixelWidth}×{bmp.PixelHeight}";
   ShowImagePreview(png,label);
   onImageLoaded?.Invoke(new(png,"image/png",label));
   return true;
  }catch(ExternalException) {
   return false;
  }
 }

 internal Rect GetWindowScreenRect() {
  if(!GetWindowRect(handle,out var rect))return Rect.Empty;
  var dpi=VisualTreeHelper.GetDpi(this);
  return new Rect(rect.Left/dpi.DpiScaleX,rect.Top/dpi.DpiScaleY,(rect.Right-rect.Left)/dpi.DpiScaleX,(rect.Bottom-rect.Top)/dpi.DpiScaleY);
 }

 internal Rect GetPillScreenRect() {
  if(!IsVisible||languagePill.ActualWidth<=0)return GetWindowScreenRect();
  var topLeft=languagePill.PointToScreen(new Point(0,0));
  var bottomRight=languagePill.PointToScreen(new Point(languagePill.ActualWidth,languagePill.ActualHeight));
  var dpi=VisualTreeHelper.GetDpi(this);
  return new Rect(topLeft.X/dpi.DpiScaleX,topLeft.Y/dpi.DpiScaleY,
   Math.Max(1,(bottomRight.X-topLeft.X)/dpi.DpiScaleX),Math.Max(1,(bottomRight.Y-topLeft.Y)/dpi.DpiScaleY));
 }

 void SetImageViewMode(int mode) {
  if(decodedTranslated==null)mode=0;
  imageViewMode=mode;
  if(mode==0) {
   originalPreviewLayer.Visibility=Visibility.Collapsed;
   splitDivider.Visibility=Visibility.Collapsed;
   splitSliderBar.Visibility=Visibility.Collapsed;
   previewImage.Clip=null;
   previewImage.Source=decodedOriginal;
  }else if(mode==1) {
   originalPreviewLayer.Visibility=Visibility.Collapsed;
   splitDivider.Visibility=Visibility.Collapsed;
   splitSliderBar.Visibility=Visibility.Collapsed;
   previewImage.Clip=null;
   previewImage.Source=decodedTranslated;
  }else {
   originalPreviewLayer.Source=decodedOriginal;
   originalPreviewLayer.Visibility=Visibility.Visible;
   previewImage.Source=decodedTranslated;
   splitDivider.Visibility=Visibility.Visible;
   splitSliderBar.Visibility=Visibility.Visible;
   UpdateSplitClip();
  }
  ApplyToggleStyles();
 }

 void UpdateSplitClip() {
  if(imageViewMode!=2){previewImage.Clip=null;return;}
  double w=previewImage.ActualWidth>0?previewImage.ActualWidth:previewHost.ActualWidth;
  double h=previewImage.ActualHeight>0?previewImage.ActualHeight:previewHost.ActualHeight;
  if(w<=0||h<=0)return;
  double splitX=w*(splitSlider.Value/100.0);
  previewImage.Clip=new RectangleGeometry(new Rect(splitX,0,Math.Max(0,w-splitX),h));
  splitDivider.Margin=new Thickness(splitX-1,0,0,0);
  splitDivider.Height=h;
 }

 void SetZoom(double factor) {
  zoomFactor=Math.Clamp(Math.Round(factor*4)/4.0,0.5,3.0);
  previewZoom.ScaleX=zoomFactor;
  previewZoom.ScaleY=zoomFactor;
  var sb=zoomFactor>1.01?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
  previewScroll.HorizontalScrollBarVisibility=sb;
  previewScroll.VerticalScrollBarVisibility=sb;
  zoomResetBtn.Content=$"{(int)Math.Round(zoomFactor*100)}%";
  Dispatcher.BeginInvoke(new Action(UpdateSplitClip),System.Windows.Threading.DispatcherPriority.Loaded);
 }

 void CopyTranslatedImage() {
  var img=decodedTranslated??decodedOriginal;
  if(img==null)return;
  try {
   Clipboard.SetImage(img);
   copyTranslatedImgBtn.Content=TranslatorIcons.Create("check",13,Brush("#36D399"));
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1400)};
   timer.Tick+=(_,_)=>{timer.Stop();copyTranslatedImgBtn.Content=TranslatorIcons.Create("copy",13);};
   timer.Start();
  }catch(ExternalException){}
 }

 void RefreshClipboardHint() {
  bool has=HasClipboardImageOrImageFile();
  clipboardNoticeText.Text="В буфере есть картинка - нажмите Ctrl + V";
  clipboardNotice.Visibility=has?Visibility.Visible:Visibility.Collapsed;
 }

 static bool HasClipboardImageOrImageFile() {
  try {
   if(Clipboard.ContainsImage())return true;
   if(Clipboard.ContainsFileDropList()) {
    var files=Clipboard.GetFileDropList();
    return files!=null&&files.Cast<string>().Any(IsImageFile);
   }
  }catch(ExternalException){}
  return false;
 }

 static bool IsImageFile(string path)=>!string.IsNullOrWhiteSpace(path)&&File.Exists(path)&&ImageExtensions.Contains(System.IO.Path.GetExtension(path));

 static string ExtractDroppedImagePath(IDataObject data) {
  if(data==null||!data.GetDataPresent(DataFormats.FileDrop))return null;
  if(data.GetData(DataFormats.FileDrop) is string[] files)return files.FirstOrDefault(IsImageFile);
  return null;
 }

 internal bool PasteFromClipboard() {
  try {
   if(Clipboard.ContainsImage()) {
    var bmp=Clipboard.GetImage();
    if(bmp!=null) {
     byte[] png=TranslatorOcr.EncodeBitmapSourceAsPng(bmp);
     string label=$"Из буфера · {bmp.PixelWidth}×{bmp.PixelHeight}";
     ShowImagePreview(png,label);
     onImageLoaded?.Invoke(new(png,"image/png",label));
     return true;
    }
   }
   if(Clipboard.ContainsFileDropList()) {
    string file=Clipboard.GetFileDropList()?.Cast<string>().FirstOrDefault(IsImageFile);
    if(file!=null) {LoadFromFile(file);return true;}
   }
  }catch(ExternalException) {
   ShowClipboardEmpty("Не удалось прочитать буфер обмена. Повторите Ctrl + V.");
   return false;
  }
  ShowClipboardEmpty("В буфере обмена нет картинки. Сделайте скриншот (Win + Shift + S) или выберите файл.");
  return false;
 }

 void ShowClipboardEmpty(string message) {
  if(workspace.Visibility==Visibility.Visible)ShowError(message,false,false);
  else {
   clipboardNoticeText.Text=message;
   clipboardNotice.Visibility=Visibility.Visible;
  }
 }

 void PickImageFile() {
  var dialog=new OpenFileDialog {
   Title="Выберите картинку для перевода",
   Filter="Изображения (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif|Все файлы (*.*)|*.*",
   CheckFileExists=true
  };
  if(StudioPathPicker.Pick(dialog,this)==true)LoadFromFile(dialog.FileName);
 }

 internal void LoadFromFile(string path) {
  if(!IsImageFile(path))return;
  try {
   var info=new FileInfo(path);
   if(info.Length>12*1024*1024) {
    ShowClipboardEmpty("Файл слишком большой (максимум 12 МБ).");
    return;
   }
   byte[] raw=File.ReadAllBytes(path);
   string ext=System.IO.Path.GetExtension(path).ToLowerInvariant();
   string mime=ext switch {".jpg" or ".jpeg"=>"image/jpeg",".webp"=>"image/webp",".gif"=>"image/gif",".bmp"=>"image/bmp",_=>"image/png"};
   // Decode & re-encode tiny or BMP/GIF images as PNG so OCR and web adapters always get clean bytes.
   byte[] normalized=raw;
   if(mime is "image/bmp" or "image/gif") {
    var bmp=TranslatorOcr.DecodeImage(raw);
    normalized=TranslatorOcr.EncodeBitmapSourceAsPng(bmp);
    mime="image/png";
   }
   string label=$"{System.IO.Path.GetFileName(path)} · {Math.Max(1,info.Length/1024)} КБ";
   ShowImagePreview(normalized,label);
   onImageLoaded?.Invoke(new(normalized,mime,label));
  }catch(Exception) {
   ShowClipboardEmpty("Не удалось прочитать выбранное изображение.");
  }
 }

 void SaveTranslatedImage() {
  if(translatedImageBytes==null)return;
  var dialog=new SaveFileDialog {
   Title="Сохранить переведённую картинку",
   Filter="PNG изображение (*.png)|*.png|JPEG изображение (*.jpg)|*.jpg",
   FileName="translated-image.png"
  };
  if(StudioPathPicker.Pick(dialog,this)==true) {
   try{File.WriteAllBytes(dialog.FileName,translatedImageBytes);}catch(IOException){}
  }
 }

 void UpdateApplyVisibility() {
  string trimmed=sourceBox.Text.Trim();
  bool changed=!string.IsNullOrEmpty(trimmed)&&!string.Equals(trimmed,submittedSource,StringComparison.Ordinal);
  applySourceBtn.Visibility=changed?Visibility.Visible:Visibility.Collapsed;
 }

 void SubmitSourceEdit() {
  string edited=sourceBox.Text.Trim();
  if(string.IsNullOrEmpty(edited))return;
  submittedSource=edited;
  applySourceBtn.Visibility=Visibility.Collapsed;
  onEditSource?.Invoke(edited);
 }

 void CopyTranslation() {
  if(string.IsNullOrWhiteSpace(resultBox.Text))return;
  try {
   Clipboard.SetText(resultBox.Text);
   copyFeedback.Text="✓ Скопировано";
   copyFeedback.Visibility=Visibility.Visible;
  }catch(ExternalException) {
   copyFeedback.Text="Ошибка копирования";
   copyFeedback.Visibility=Visibility.Visible;
  }
 }

 void ApplyTheme(bool light) {
  currentLight=light;
  TranslatorSurface.Apply(this,light);
  var surface=Brush(light?"#FFFFFF":"#171923");
  var headerBg=Brush(light?"#F8F8FD":"#1D202D");
  var well=Brush(light?"#F3F4FA":"#212433");
  var control=Brush(light?"#EAEBF5":"#282C3E");
  var border=Brush(light?"#D4D6E6":"#383D54");
  var frameBorder=Brush(light?"#9A84CC":"#7E6BB8");
  var fg=Brush(light?"#202133":"#F4F4FB");
  var muted=Brush(light?"#60647A":"#A4A9BD");
  var accent=Brush(light?"#6841C7":"#C4B2FF");
  var accentText=Brush(light?"#FFFFFF":"#211735");
  var pillBg=Brush(light?"#EFE8FF":"#2B2542");
  var pillBorder=Brush(light?"#C3B1EE":"#5A4A85");
  var mintBg=Brush(light?"#E6F7F2":"#1D332E");
  var mintFg=Brush(light?"#126B59":"#74DEBF");

  frame.Background=surface;
  frame.BorderBrush=frameBorder;
  scroll.Resources[typeof(ScrollBar)]=TranslatorLanguagePopover.BuildThinScrollBarStyle(light);
  headerBar.Background=headerBg;
  headerBar.BorderBrush=border;
  badgeCircle.Background=pillBg;
  badgeCircle.SetValue(Control.ForegroundProperty,accent);
  titleLabel.Foreground=fg;
  providerLabel.Foreground=muted;

  languagePill.Background=pillBg;
  languagePill.Foreground=accent;
  languagePill.BorderBrush=pillBorder;

  dropZone.Background=well;
  dropDash.Stroke=border;
  dropIconBadge.Background=pillBg;
  dropIconBadge.SetValue(Control.ForegroundProperty,accent);
  dropTitle.Foreground=fg;
  dropHint.Foreground=muted;
  clipboardNotice.Background=mintBg;
  clipboardNoticeText.Foreground=mintFg;

  imageCard.Background=well;
  imageCard.BorderBrush=border;
  imageMeta.Foreground=muted;
  splitOrigLabel.Foreground=muted;
  splitTransLabel.Foreground=accent;
  splitDivider.Fill=accent;
  timingBadge.Foreground=muted;

  progress.Foreground=accent;
  progress.Background=control;
  statusText.Foreground=muted;

  sourceCard.Background=well;
  sourceCard.BorderBrush=border;
  sourceHeader.Foreground=muted;
  sourceBox.Foreground=fg;
  sourceBox.CaretBrush=fg;

  blockEditorCard.Background=well;
  blockEditorCard.BorderBrush=border;
  blockTextInput.Background=surface;blockTextInput.Foreground=fg;blockTextInput.CaretBrush=fg;
  foreach(var coord in new[]{blockXInput,blockYInput,blockWInput,blockHInput}){coord.Background=surface;coord.Foreground=fg;coord.CaretBrush=fg;}
  blockEditorStatus.Foreground=muted;
  retranslateBlockBtn.Background=accent;retranslateBlockBtn.Foreground=accentText;
  altLangRetryBtn.Background=pillBg;altLangRetryBtn.Foreground=accent;

  resultCard.Background=headerBg;
  resultCard.BorderBrush=pillBorder;
  resultHeader.Foreground=accent;
  resultBox.Foreground=fg;
  copyFeedback.Foreground=mintFg;

  pastePrimary.Background=accent;pastePrimary.Foreground=accentText;
  copyResultBtn.Background=accent;copyResultBtn.Foreground=accentText;
  retryBtn.Background=accent;retryBtn.Foreground=accentText;
  applySourceBtn.Background=accent;applySourceBtn.Foreground=accentText;

  foreach(var btn in new[]{pickFileButton,snipDropButton,configureBtn,settingsButton,closeButton,quickSwap,snipAnotherBtn,pasteAnotherBtn,pickAnotherBtn,copyTranslatedImgBtn,saveTranslatedImgBtn,zoomOutBtn,zoomResetBtn,zoomInBtn,speakSourceBtn,speakResultBtn}) {
   btn.Background=control;
   btn.Foreground=fg;
  }
  ApplyToggleStyles();
  ApplySpeechButtonStyle();
  ApplySaveWordStyle();
 }

 void ApplyToggleStyles() {
  var activeBg=Brush(currentLight?"#6841C7":"#C4B2FF");
  var activeFg=Brush(currentLight?"#FFFFFF":"#211735");
  var idleBg=Brush(currentLight?"#EAEBF5":"#282C3E");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  showTranslatedImgBtn.Background=imageViewMode==1?activeBg:idleBg;
  showTranslatedImgBtn.Foreground=imageViewMode==1?activeFg:idleFg;
  showOriginalImgBtn.Background=imageViewMode==0?activeBg:idleBg;
  showOriginalImgBtn.Foreground=imageViewMode==0?activeFg:idleFg;
  showSplitImgBtn.Background=imageViewMode==2?activeBg:idleBg;
  showSplitImgBtn.Foreground=imageViewMode==2?activeFg:idleFg;
 }

 void ApplySaveWordStyle() {
  var activeBg=Brush(currentLight?"#6841C7":"#C4B2FF");
  var activeFg=Brush(currentLight?"#FFFFFF":"#211735");
  var idleBg=Brush(currentLight?"#EAEBF5":"#282C3E");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  saveWordBtn.Background=wordSaved?activeBg:idleBg;
  saveWordBtn.Foreground=wordSaved?activeFg:idleFg;
  saveWordBtn.ToolTip=wordSaved?"Сохранено в «Мои слова»":"Сохранить в «Мои слова»";
 }

 static ControlTemplate BorderlessTextBoxTemplate() {
  var template=new ControlTemplate(typeof(TextBox));
  var host=new FrameworkElementFactory(typeof(ScrollViewer));
  host.Name="PART_ContentHost";
  host.SetValue(Control.BackgroundProperty,Brushes.Transparent);
  host.SetValue(Control.BorderThicknessProperty,new Thickness(0));
  host.SetValue(Control.PaddingProperty,new Thickness(0));
  template.VisualTree=host;
  return template;
 }

 void ApplySpeechButtonStyle() {
  var activeBg=Brush(currentLight?"#6841C7":"#C4B2FF");
  var activeFg=Brush(currentLight?"#FFFFFF":"#211735");
  var idleBg=Brush(currentLight?"#EAEBF5":"#282C3E");
  var idleFg=Brush(currentLight?"#202133":"#F4F4FB");
  bool srcOn=speakingTarget=="source";
  bool resOn=speakingTarget=="result";
  speakSourceBtn.Content=TranslatorIcons.Create(srcOn?"stop":"volume",13);
  speakSourceBtn.Background=srcOn?activeBg:idleBg;
  speakSourceBtn.Foreground=srcOn?activeFg:idleFg;
  speakResultBtn.Content=TranslatorIcons.Create(resOn?"stop":"volume",14);
  speakResultBtn.Background=resOn?activeBg:idleBg;
  speakResultBtn.Foreground=resOn?activeFg:idleFg;
 }

 void CenterOnCursorMonitor() {
  GetCursorPos(out var pt);
  var monitor=MonitorFromPoint(pt,2);
  var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  var area=GetMonitorInfo(monitor,ref info)?info.Work:new NativeRect{Right=(int)SystemParameters.WorkArea.Width,Bottom=(int)SystemParameters.WorkArea.Height};
  var dpi=VisualTreeHelper.GetDpi(this);
  double left=area.Left/dpi.DpiScaleX,top=area.Top/dpi.DpiScaleY;
  double width=(area.Right-area.Left)/dpi.DpiScaleX,height=(area.Bottom-area.Top)/dpi.DpiScaleY;
  double w=ActualWidth>0?ActualWidth:Width;
  double h=ActualHeight>0?ActualHeight:360;
  Left=Math.Clamp(left+(width-w)/2,left+12,Math.Max(left+12,left+width-w-12));
  Top=Math.Clamp(top+(height-h)/2,top+12,Math.Max(top+12,top+height-h-12));
 }

 static Button MakeActionButton(string icon,string caption,bool primary,Action click) {
  var btn=new Button {
   Content=TranslatorIcons.WithText(icon,caption,14,13,primary,gap:7),
   Padding=new(14,8,15,8),BorderThickness=new(0),Cursor=Cursors.Hand,
   FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal,
   Template=RoundedTemplate(9)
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

 static Button MakeMiniButton(string text,Action click) {
  var btn=new Button {
   Content=text,Padding=new(10,4,10,4),Margin=new(0,0,4,0),FontSize=11.5,FontWeight=FontWeights.SemiBold,
   BorderThickness=new(0),Cursor=Cursors.Hand,Template=RoundedTemplate(7)
  };
  btn.Click+=(_,_)=>click();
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

 sealed record ToneOption(TranslatorTone Tone,string Name);

 [StructLayout(LayoutKind.Sequential)]struct NativePoint{public int X,Y;}
 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")]static extern bool GetCursorPos(out NativePoint point);
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
 [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
}
