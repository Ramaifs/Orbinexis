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
using System.Windows.Threading;

namespace Studio;

internal sealed class TranslatorOverlay : Window {
 readonly Button languagePill;
 readonly TextBlock languageLabel=new(){FontSize=12.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Viewbox languageChevron=TranslatorIcons.Create("down",11);
 readonly Button quickSwap;
 readonly TextBlock providerLabel=new(){FontSize=11.5,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new(2,5,0,0)};
 readonly TextBox source=new(){TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,BorderThickness=new(0),MinHeight=22,
  Background=Brushes.Transparent,Padding=new(0),MaxHeight=76,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
  HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxLength=TranslatorInput.Limit,Foreground=Brush("#F4F4FB")};
 readonly TextBlock sourcePlaceholder=new(){Text="Введите или вставьте текст…",FontSize=13.5,IsHitTestVisible=false,
  VerticalAlignment=VerticalAlignment.Top,Visibility=Visibility.Collapsed,Margin=new(2,1,0,0)};
 readonly Button applySource;
 readonly Button speakSource;
 readonly Border original=new(){CornerRadius=new(9),Padding=new(10,7,8,7),Background=Brush("#212432"),
  BorderThickness=new(1),BorderBrush=Brush("#2E3245"),Margin=new(0,10,0,0)};
 readonly Border layoutBanner=new(){CornerRadius=new(8),Padding=new(9,5,8,5),BorderThickness=new(1),
  Margin=new(0,7,0,0),Visibility=Visibility.Collapsed};
 readonly TextBlock layoutHintText=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 readonly Button layoutFixButton=MakeButton("Исправить · Tab",true);
 readonly TextBlock sourceLabel=SectionLabel("Исходный текст");
 readonly TextBlock resultLabel=SectionLabel("Перевод");
 readonly TextBlock variantsLabel=SectionLabel("Режим и варианты");
 readonly TextBox result=new(){IsReadOnly=true,IsReadOnlyCaretVisible=false,TextWrapping=TextWrapping.Wrap,FontSize=20,MinHeight=24,
  Foreground=Brush("#F4F4FB"),Background=Brushes.Transparent,BorderThickness=new(0),Padding=new(0),
  MaxHeight=155,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 readonly Border resultCard=new(){CornerRadius=new(10),Padding=new(11,9,11,9),BorderThickness=new(1.25),
  Background=Brush("#1E1B31"),BorderBrush=Brush("#9580E8"),Margin=new(0,10,0,8)};
 readonly WrapPanel synonymPanel=new(){Margin=new(0,0,0,6),Visibility=Visibility.Collapsed};
 readonly Border historyCard=new(){CornerRadius=new(9),Padding=new(8,6,8,6),BorderThickness=new(1),
  Margin=new(0,8,0,2),Visibility=Visibility.Collapsed};
 readonly StackPanel historyList=new();
 readonly ProgressBar progress=new(){IsIndeterminate=true,Height=2,Foreground=Brush("#B79FFF"),
  Background=Brush("#343049"),Visibility=Visibility.Collapsed,Margin=new(0,4,0,0)};
 readonly Button replace=MakeButton("Заменить · Tab",true);
 readonly Button saveWord=ToolbarButton("star","Сохранить в «Мои слова»");
 readonly Button pinButton=ToolbarButton("pin","Закрепить окно поверх остальных");
 readonly Button historyButton=ToolbarButton("history","История переводов сессии");
 readonly Button speakResult=ToolbarButton("volume","Озвучить перевод");
 readonly Button copy=ToolbarButton("copy","Копировать перевод");
 readonly Button openImage=ToolbarButton("image","Перевод картинки");
 readonly Button regenerate=ToolbarButton("refresh","Повторить генерацию");
 readonly Button copyResult=MakeButton("Скопировать",true);
 readonly Button settings=ToolbarButton("gear","Настройки переводчика");
 readonly TextBlock actionError=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,0),Visibility=Visibility.Collapsed};
 readonly Button expand=ToolbarButton("expand","Развернуть");
 readonly Button collapse=ToolbarButton("collapse","Свернуть");
 readonly Button dismiss=ToolbarButton("close","Закрыть окно");
 readonly Button retry=MakeButton("Повторить",true);
 readonly Button configureError=MakeButton("Настроить подключение");
 readonly ComboBox stylePicker=new(){MinWidth=112,Margin=new(0,0,8,0),DisplayMemberPath="Name",SelectedValuePath="Tone"};
 readonly StackPanel expandedTones=new(){Margin=new(0,3,0,8)};
 readonly StackPanel toneButtons=new();
 readonly DockPanel controls=new(){Margin=new(0,4,0,0)};
 readonly Border frame;
 readonly Border overlayBgLayer=new(){CornerRadius=new(13),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
 string lastBgPath;
 DateTime lastBgWriteUtc;
 readonly Path topCaret;
 readonly Path bottomCaret;
 readonly TranslateTransform slideTransform=new();
 readonly Action<TranslatorTone> onTone;
 readonly Action<string> onEditSource;
 readonly DispatcherTimer liveTypingTimer;
 readonly DispatcherTimer copyFeedbackTimer;
 readonly IntPtr handle;
 Func<string,string,bool> onSaveWord;
 Func<IReadOnlyList<TranslatorHistoryEntry>> getHistory;
 Action<TranslatorHistoryEntry> onSelectHistory;
 bool updating;
 string submittedSource="";
 string speakingTarget;
 bool currentLight;
 bool isPinned;
 bool isSavedWord;
 bool manuallyDragged;
 bool placedForSession;
 bool manualInputMode;
 LayoutSuggestion currentLayoutHint;
 TranslatorTone[] activeTones=TranslatorLanguages.SingleTone;
 internal event Action<string> VariantChosen;
 internal bool CanReplace=>replace.IsEnabled;
 internal bool IsPinned=>isPinned;
 internal bool HasLayoutHint=>currentLayoutHint!=null&&layoutBanner.Visibility==Visibility.Visible;
 internal bool IsSourceFocused=>source.IsKeyboardFocused;
 internal bool OwnsHandle(IntPtr hwnd)=>hwnd!=IntPtr.Zero&&hwnd==handle;
 internal void CopyCurrentResult()=>CopyText(result.Text);

 internal void ConfigureExtras(
  Func<string,string,bool> saveWordAction,
  Func<IReadOnlyList<TranslatorHistoryEntry>> historyProvider,
  Action<TranslatorHistoryEntry> selectHistoryAction) {
  onSaveWord=saveWordAction;
  getHistory=historyProvider;
  onSelectHistory=selectHistoryAction;
 }

 double patternOpacity=.7;
 internal void SetBackgroundImage(string path,double opacity) {
  patternOpacity=Math.Clamp(opacity,0.08,.85);
  double clamped=Math.Clamp(opacity<=0?0.32:opacity,0.08,0.85);
  if(string.IsNullOrWhiteSpace(path)||!System.IO.File.Exists(path)) {
   lastBgPath=null;
   overlayBgLayer.Background=null;
   overlayBgLayer.Visibility=Visibility.Collapsed;
   return;
  }
  DateTime writeUtc;
  try{writeUtc=System.IO.File.GetLastWriteTimeUtc(path);}catch{writeUtc=DateTime.MinValue;}
  if(!string.Equals(lastBgPath,path,StringComparison.OrdinalIgnoreCase)||lastBgWriteUtc!=writeUtc) {
   var bmp=ImageCropWindow.LoadImageNoLock(path);
   if(bmp==null) {
    lastBgPath=null;
    overlayBgLayer.Background=null;
    overlayBgLayer.Visibility=Visibility.Collapsed;
    return;
   }
   var brush=new ImageBrush(bmp){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center};
   RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);
   brush.Freeze();
   overlayBgLayer.Background=brush;
   lastBgPath=path;
   lastBgWriteUtc=writeUtc;
  }
  overlayBgLayer.Opacity=clamped;
  overlayBgLayer.Visibility=Visibility.Visible;
 }

 internal void SetCanReplace(bool canReplace) {
  if(!IsVisible)return;
  bool hasResult=replace.Visibility==Visibility.Visible||copyResult.Visibility==Visibility.Visible||copy.IsEnabled;
  if(hasResult)SetResultAction(true,canReplace);
 }
 internal void SetSpeakingState(string target) {
  speakingTarget=target;
  ApplySpeechButtonStyle();
 }

 internal TranslatorOverlay(Action apply,Action close,Action<TranslatorTone> tone,Action openSettings,Action tryAgain,
  Action openExpanded,Action collapseView,Action regenerateAction,Action<Rect,Rect> toggleLanguages,Action swapLanguages,
  Action<string> editSource=null,Action speakResultAction=null,Action speakSourceAction=null,Action openImageAction=null) {
  onTone=tone;
  onEditSource=editSource;
  Title="Orbinexis · Переводчик";
  ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStyle=WindowStyle.None;
  ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.Height;AllowsTransparency=true;
  Width=450;MaxHeight=520;Background=Brushes.Transparent;
  FontFamily=new FontFamily("Segoe UI");

  liveTypingTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(320)};
  liveTypingTimer.Tick+=(_,_)=>{
   liveTypingTimer.Stop();
   string edited=source.Text.Trim();
   if(!string.IsNullOrEmpty(edited)&&!string.Equals(edited,submittedSource,StringComparison.Ordinal)) {
    submittedSource=edited;
    applySource.Visibility=Visibility.Collapsed;
    onEditSource?.Invoke(edited);
   }
  };
  copyFeedbackTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1200)};
  copyFeedbackTimer.Tick+=(_,_)=>{
   copyFeedbackTimer.Stop();
   RestoreCopyVisuals();
  };

  var panel=new StackPanel{Margin=new(15,12,15,10)};
  var header=new DockPanel{LastChildFill=true,Background=Brushes.Transparent};
  header.MouseLeftButtonDown+=(_,e)=>{
   if(e.ButtonState==MouseButtonState.Pressed&&e.OriginalSource is not Button) {
    try {
     SetActivatable(true);
     DragMove();
     manuallyDragged=true;
     topCaret.Visibility=bottomCaret.Visibility=Visibility.Collapsed;
     ClampWindowToCurrentMonitor();
    }catch{}
   }
  };
  dismiss.ToolTip="Закрыть · Esc";
  dismiss.Click+=(_,_)=>{isPinned=false;manuallyDragged=false;placedForSession=false;historyCard.Visibility=Visibility.Collapsed;close();};
  settings.Click+=(_,_)=>openSettings();
  expand.Click+=(_,_)=>openExpanded();
  collapse.Click+=(_,_)=>collapseView();
  regenerate.Click+=(_,_)=>regenerateAction();
  speakResult.Click+=(_,_)=>speakResultAction?.Invoke();
  openImage.Click+=(_,_)=>openImageAction?.Invoke();
  pinButton.Click+=(_,_)=>{
   isPinned=!isPinned;
   ApplyPinButtonStyle();
  };
  historyButton.Click+=(_,_)=>ToggleHistoryDrawer();
  saveWord.Click+=(_,_)=>{
   if(string.IsNullOrWhiteSpace(submittedSource)||string.IsNullOrWhiteSpace(result.Text))return;
   if(onSaveWord!=null) {
    onSaveWord(submittedSource,result.Text);
    isSavedWord=true;
    ApplySaveWordStyle();
   }
  };

  var toolbar=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  toolbar.Children.Add(speakResult);
  toolbar.Children.Add(saveWord);
  toolbar.Children.Add(copy);
  toolbar.Children.Add(regenerate);
  toolbar.Children.Add(historyButton);
  toolbar.Children.Add(pinButton);
  toolbar.Children.Add(openImage);
  toolbar.Children.Add(settings);
  toolbar.Children.Add(expand);
  toolbar.Children.Add(collapse);
  toolbar.Children.Add(dismiss);
  DockPanel.SetDock(toolbar,Dock.Right);
  header.Children.Add(toolbar);

  languagePill=MakePillButton();
  var pillContent=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  pillContent.Children.Add(languageLabel);
  languageChevron.Margin=new(5,1,0,0);
  pillContent.Children.Add(languageChevron);
  languagePill.Content=pillContent;
  languagePill.ToolTip="Выбрать язык перевода";
  AutomationProperties.SetName(languagePill,"Выбрать язык перевода");
  languagePill.Click+=(_,_)=>toggleLanguages(GetPillScreenRect(),GetOverlayScreenRect());

  quickSwap=ToolbarButton("swap","Поменять языки местами");
  quickSwap.Width=26;quickSwap.MinHeight=26;quickSwap.Margin=new(4,0,0,0);
  quickSwap.Content=TranslatorIcons.Create("swap",13);
  quickSwap.Click+=(_,_)=>swapLanguages();

  var leftHeader=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  leftHeader.Children.Add(languagePill);
  leftHeader.Children.Add(quickSwap);
  DockPanel.SetDock(leftHeader,Dock.Left);
  header.Children.Add(leftHeader);
  header.Children.Add(new Border{Background=Brushes.Transparent});

  panel.Children.Add(header);
  panel.Children.Add(providerLabel);
  panel.Children.Add(actionError);

  var historyHead=new DockPanel{Margin=new(2,0,2,5)};
  historyHead.Children.Add(new TextBlock{Text="Недавние переводы",FontSize=11.5,FontWeight=FontWeights.SemiBold,Foreground=Brush("#A8ADBF")});
  var historyBody=new StackPanel();
  historyBody.Children.Add(historyHead);
  historyBody.Children.Add(new ScrollViewer{Content=historyList,MaxHeight=155,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  historyCard.Child=historyBody;
  panel.Children.Add(historyCard);

  AutomationProperties.SetName(source,"Исходный текст");
  source.ToolTip="Введите или отредактируйте текст · Enter — перевести";
  source.Template=MakeBorderlessTextBoxTemplate();
  result.Template=MakeBorderlessTextBoxTemplate();
  applySource=ToolbarButton("arrow","Перевести изменённый текст");
  applySource.Width=26;applySource.MinHeight=26;applySource.Margin=new(4,0,0,0);
  applySource.Content=TranslatorIcons.Create("arrow",13);
  applySource.VerticalAlignment=VerticalAlignment.Bottom;
  applySource.Visibility=Visibility.Collapsed;
  applySource.Click+=(_,_)=>SubmitSourceEdit(keepFocus:false);
  speakSource=ToolbarButton("volume","Озвучить исходный текст");
  speakSource.Width=26;speakSource.MinHeight=26;speakSource.Margin=new(6,0,0,0);
  speakSource.Content=TranslatorIcons.Create("volume",13);
  speakSource.VerticalAlignment=VerticalAlignment.Bottom;
  speakSource.Click+=(_,_)=>speakSourceAction?.Invoke();
  source.PreviewMouseLeftButtonDown+=(_,_)=>{
   if(!source.IsKeyboardFocused) {
    SetActivatable(true);
    Activate();
    source.Focus();
   }
  };
  source.GotKeyboardFocus+=(_,_)=>{
   UpdateApplySourceVisibility();
  };
  source.LostKeyboardFocus+=(_,_)=>{
   if(!manualInputMode&&!isPinned)SetActivatable(false);
   UpdateApplySourceVisibility();
  };
  source.TextChanged+=(_,_)=>{
   UpdatePlaceholderVisibility();
   if(updating)return;
   UpdateApplySourceVisibility();
   UpdateLayoutSuggestion(source.Text);
   string trimmed=source.Text.Trim();
   if(!string.IsNullOrEmpty(trimmed)) {
    liveTypingTimer.Interval=TimeSpan.FromMilliseconds(320);
    liveTypingTimer.Stop();
    liveTypingTimer.Start();
   }else {
    liveTypingTimer.Stop();
   }
  };
  DataObject.AddPastingHandler(source,(_,e)=>{
   Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
    UpdatePlaceholderVisibility();
    UpdateLayoutSuggestion(source.Text);
    string trimmed=source.Text.Trim();
    if(!string.IsNullOrEmpty(trimmed)) {
     liveTypingTimer.Interval=TimeSpan.FromMilliseconds(90);
     liveTypingTimer.Stop();
     liveTypingTimer.Start();
    }
   }));
  });
  source.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Tab) {
    if(currentLayoutHint!=null&&layoutBanner.Visibility==Visibility.Visible) {
     e.Handled=true;
     AcceptLayoutSuggestion();
     return;
    }
    if(!CanReplace&&!string.IsNullOrWhiteSpace(result.Text)&&copyResult.Visibility==Visibility.Visible) {
     e.Handled=true;
     CopyText(result.Text);
     return;
    }
   }
   if(e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Shift)==0) {
    e.Handled=true;
    liveTypingTimer.Stop();
    SubmitSourceEdit(keepFocus:manualInputMode);
   }
  };

  var sourceInputHost=new Grid();
  sourceInputHost.Children.Add(sourcePlaceholder);
  sourceInputHost.Children.Add(source);

  var sourceRow=new DockPanel{LastChildFill=true};
  var sourceBtns=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom};
  sourceBtns.Children.Add(speakSource);
  sourceBtns.Children.Add(applySource);
  DockPanel.SetDock(sourceBtns,Dock.Right);
  sourceRow.Children.Add(sourceBtns);
  sourceRow.Children.Add(sourceInputHost);
  var sourceBlock=new StackPanel();
  sourceBlock.Children.Add(sourceLabel);
  sourceBlock.Children.Add(sourceRow);
  original.Child=sourceBlock;

  var layoutRow=new DockPanel{LastChildFill=true};
  layoutFixButton.MinHeight=25;layoutFixButton.Padding=new(9,3,9,3);layoutFixButton.FontSize=11.5;
  layoutFixButton.Margin=new(8,0,0,0);
  layoutFixButton.Click+=(_,_)=>AcceptLayoutSuggestion();
  AutomationProperties.SetName(layoutFixButton,"Исправить раскладку");
  DockPanel.SetDock(layoutFixButton,Dock.Right);
  layoutRow.Children.Add(layoutFixButton);
  var layoutLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var kbIcon=TranslatorIcons.Create("keyboard",14,colorResource:"OrbitAccent");
  kbIcon.Margin=new(0,0,7,0);
  layoutLeft.Children.Add(kbIcon);
  layoutLeft.Children.Add(layoutHintText);
  layoutRow.Children.Add(layoutLeft);
  layoutBanner.Child=layoutRow;

  var resultStack=new StackPanel();
  resultStack.Children.Add(result);
  resultStack.Children.Add(progress);
  resultCard.Child=resultStack;

  resultLabel.Margin=new(0,10,0,0);
  panel.Children.Add(original);
  panel.Children.Add(layoutBanner);
  panel.Children.Add(resultLabel);
  panel.Children.Add(resultCard);
  panel.Children.Add(synonymPanel);
  expandedTones.Children.Add(variantsLabel);
  expandedTones.Children.Add(toneButtons);
  panel.Children.Add(new ScrollViewer{Content=expandedTones,MaxHeight=195,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  configureError.Margin=new(0,0,6,0);
  retry.Margin=new(0,0,6,0);
  actions.Children.Add(configureError);
  actions.Children.Add(retry);
  actions.Children.Add(replace);
  actions.Children.Add(copyResult);
  DockPanel.SetDock(actions,Dock.Right);
  controls.Children.Add(actions);
  controls.Children.Add(stylePicker);

  AutomationProperties.SetName(stylePicker,"Стиль и режим текущего перевода");
  stylePicker.SelectionChanged+=(_,_)=>{
   if(!updating&&stylePicker.SelectedValue is TranslatorTone selected)onTone(selected);
  };
  retry.Click+=(_,_)=>tryAgain();
  configureError.Click+=(_,_)=>openSettings();
  replace.Click+=(_,_)=>apply();
  copy.Click+=(_,_)=>CopyText(result.Text);
  copyResult.ToolTip="Скопировать перевод · Tab";
  copyResult.Click+=(_,_)=>CopyText(result.Text);

  var body=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  var shell=new DockPanel();
  DockPanel.SetDock(controls,Dock.Bottom);
  controls.Margin=new(15,0,15,12);
  shell.Children.Add(controls);
  shell.Children.Add(body);

  var frameInner=new Grid();
  frameInner.Children.Add(overlayBgLayer);
  frameInner.Children.Add(shell);
  frame=new Border {
   Background=Brush("#191B24"),BorderBrush=Brush("#7A67AD"),BorderThickness=new(1),
   CornerRadius=new(14),Child=frameInner,Margin=new(6,8,6,8),
   Effect=new DropShadowEffect{BlurRadius=16,ShadowDepth=4,Opacity=.32,Color=Colors.Black}
  };
  topCaret=new Path {
   Data=Geometry.Parse("M 0 8 L 8 0 L 16 8"),StrokeThickness=1,
   HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
   IsHitTestVisible=false,Visibility=Visibility.Collapsed
  };
  bottomCaret=new Path {
   Data=Geometry.Parse("M 0 0 L 8 8 L 16 0"),StrokeThickness=1,
   HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
   IsHitTestVisible=false,Visibility=Visibility.Collapsed
  };
  var root=new Grid{RenderTransform=slideTransform};
  root.Children.Add(frame);
  root.Children.Add(topCaret);
  root.Children.Add(bottomCaret);
  Content=root;
  StudioTheme.Apply(this);
  Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Studio;component/TranslatorPrototypeTheme.xaml")});
  Background=Brushes.Transparent;
  // Re-apply borderless templates after theme merge so FieldOutline never paints inside source/result
  source.Template=MakeBorderlessTextBoxTemplate();
  result.Template=MakeBorderlessTextBoxTemplate();

  handle=new WindowInteropHelper(this).EnsureHandle();
  SetActivatable(false);
  IsVisibleChanged+=(_,_)=>{
   if(!IsVisible) {
    liveTypingTimer.Stop();
    copyFeedbackTimer.Stop();
    manuallyDragged=false;
    placedForSession=false;
    manualInputMode=false;
    historyCard.Visibility=Visibility.Collapsed;
    SetActivatable(false);
   }
  };
 }

 static ControlTemplate MakeBorderlessTextBoxTemplate() {
  var scroll=new FrameworkElementFactory(typeof(ScrollViewer));
  scroll.Name="PART_ContentHost";
  scroll.SetValue(FocusableProperty,false);
  scroll.SetValue(KeyboardNavigation.IsTabStopProperty,false);
  scroll.SetValue(Control.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
  scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,new TemplateBindingExtension(ScrollViewer.HorizontalScrollBarVisibilityProperty));
  scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,new TemplateBindingExtension(ScrollViewer.VerticalScrollBarVisibilityProperty));
  return new ControlTemplate(typeof(TextBox)){VisualTree=scroll};
 }

 void SetActivatable(bool activatable) {
  nint style=GetWindowLongPtr(handle,-20)|0x80;
  SetWindowLongPtr(handle,-20,activatable?(style&~0x08000000):(style|0x08000000));
 }
 void UpdatePlaceholderVisibility() {
  sourcePlaceholder.Visibility=string.IsNullOrEmpty(source.Text)?Visibility.Visible:Visibility.Collapsed;
 }
 void UpdateApplySourceVisibility() {
  string trimmed=source.Text.Trim();
  bool changed=!string.IsNullOrEmpty(trimmed)&&!string.Equals(trimmed,submittedSource,StringComparison.Ordinal);
  applySource.Visibility=changed?Visibility.Visible:Visibility.Collapsed;
 }
 void UpdateLayoutSuggestion(string text) {
  currentLayoutHint=TranslatorLayoutHelper.TrySuggestCorrection(text);
  if(currentLayoutHint==null) {
   layoutBanner.Visibility=Visibility.Collapsed;
   return;
  }
  string preview=currentLayoutHint.SuggestedText.Length>42
   ?currentLayoutHint.SuggestedText[..42]+"…"
   :currentLayoutHint.SuggestedText;
  layoutHintText.Text=$"Возможно, не та раскладка: «{preview}»";
  layoutBanner.Visibility=Visibility.Visible;
 }
 void AcceptLayoutSuggestion() {
  if(currentLayoutHint==null)return;
  string fixedText=currentLayoutHint.SuggestedText;
  currentLayoutHint=null;
  layoutBanner.Visibility=Visibility.Collapsed;
  liveTypingTimer.Stop();
  updating=true;
  source.Text=fixedText;
  source.CaretIndex=fixedText.Length;
  updating=false;
  UpdatePlaceholderVisibility();
  submittedSource=fixedText;
  applySource.Visibility=Visibility.Collapsed;
  onEditSource?.Invoke(fixedText);
 }
 void SubmitSourceEdit(bool keepFocus) {
  string edited=source.Text.Trim();
  if(string.IsNullOrEmpty(edited))return;
  submittedSource=edited;
  applySource.Visibility=Visibility.Collapsed;
  if(!keepFocus) {
   Keyboard.ClearFocus();
   if(!isPinned)SetActivatable(false);
  }
  onEditSource?.Invoke(edited);
 }

 internal void OpenManualInput(string languageCaption,string providerCaption,string layout,bool canSwap,int textSize,string theme,
  string speechEngine,string imageShortcut) {
  manualInputMode=true;
  isSavedWord=false;
  currentLayoutHint=null;
  layoutBanner.Visibility=Visibility.Collapsed;
  synonymPanel.Children.Clear();
  synonymPanel.Visibility=Visibility.Collapsed;
  Present(Rect.Empty,languageCaption,providerCaption,"","Введите или вставьте текст сверху…",layout=="minimal"?"standard":layout,
   false,false,TranslatorLanguages.SingleTone,TranslatorTone.Neutral,new Dictionary<TranslatorTone,string>(),
   false,false,false,false,canSwap,textSize,theme,true,speechEngine,imageShortcut);
  original.Visibility=Visibility.Visible;
  UpdatePlaceholderVisibility();
  SetActivatable(true);
  Activate();
  source.Focus();
  source.CaretIndex=source.Text.Length;
 }

 internal void SetTranslationExtras(TranslatorSynonymGroup[] synonyms,string timingBadge,bool saved) {
  isSavedWord=saved;
  ApplySaveWordStyle();
  if(!string.IsNullOrWhiteSpace(timingBadge)&&providerLabel.Visibility==Visibility.Visible) {
   providerLabel.Text=timingBadge;
   providerLabel.ToolTip=timingBadge;
  }
  synonymPanel.Children.Clear();
  if(synonyms is {Length:>0}&&Width>400) {
   int count=0;
   foreach(var group in synonyms) {
    if(!string.IsNullOrWhiteSpace(group.PartOfSpeech)) {
     var pos=new TextBlock {
      Text=group.PartOfSpeech,FontSize=11,FontWeight=FontWeights.SemiBold,
      Foreground=Brush(currentLight?"#6A52B8":"#B59EFF"),
      VerticalAlignment=VerticalAlignment.Center,Margin=new(count>0?6:0,2,5,2)
     };
     synonymPanel.Children.Add(pos);
    }
    foreach(string term in group.Terms) {
     if(count>=8)break;
     string termCopy=term;
     var chip=MakeButton(termCopy);
     chip.MinHeight=24;chip.Padding=new(8,2,8,2);chip.FontSize=12;chip.FontWeight=FontWeights.Normal;
     chip.Margin=new(0,2,5,2);
     chip.Background=Brush(currentLight?"#EFE8FF":"#272340");
     chip.Foreground=Brush(currentLight?"#322366":"#E9E2FF");
     chip.ToolTip=$"Выбрать вариант «{termCopy}» (буфер обмена не меняется; копирование — «Скопировать», замена — Tab)";
     chip.Click+=(_,_)=>{
      result.Text=termCopy;
      VariantChosen?.Invoke(termCopy);
      isSavedWord=TranslationLibrary.IsSavedQuick(source.Text,termCopy);
      ApplySaveWordStyle();
      foreach(var b in synonymPanel.Children.OfType<Button>()) {
       bool active=ReferenceEquals(b,chip);
       b.BorderBrush=Brush(active?(currentLight?"#6841C7":"#C4B2FF"):(currentLight?"#D6D8E8":"#383D54"));
       b.BorderThickness=new Thickness(active?1.5:1);
      }
     };
     synonymPanel.Children.Add(chip);
     count++;
    }
    if(count>=8)break;
   }
   synonymPanel.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
  }else {
   synonymPanel.Visibility=Visibility.Collapsed;
  }
 }

 void ToggleHistoryDrawer() {
  if(historyCard.Visibility==Visibility.Visible) {
   historyCard.Visibility=Visibility.Collapsed;
   return;
  }
  historyList.Children.Clear();
  var items=getHistory?.Invoke();
  if(items==null||items.Count==0) {
   historyList.Children.Add(new TextBlock {
    Text="История этой сессии пока пуста.",FontSize=12,
    Foreground=Brush(currentLight?"#62657A":"#A8ADBF"),Margin=new(2,2,2,2)
   });
  }else {
   foreach(var entry in items) {
    var itemCopy=entry;
    var row=new StackPanel();
    var top=new DockPanel();
    var meta=new TextBlock {
     Text=entry.ElapsedMs>0?$"{entry.PairCaption} · {entry.ElapsedMs} мс":entry.PairCaption,
     FontSize=10.5,Foreground=Brush(currentLight?"#6A52B8":"#B59EFF")
    };
    DockPanel.SetDock(meta,Dock.Right);
    top.Children.Add(meta);
    top.Children.Add(new TextBlock {
     Text=entry.Source,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,
     Foreground=Brush(currentLight?"#212133":"#F4F4FB")
    });
    row.Children.Add(top);
    row.Children.Add(new TextBlock {
     Text=entry.Translation,FontSize=12.5,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,
     Foreground=Brush(currentLight?"#4B329C":"#D7C7FF"),Margin=new(0,1,0,0)
    });
    var btn=MakeButton("");
    btn.Content=row;
    btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
    btn.Padding=new(8,5,8,5);btn.Margin=new(0,2,0,2);
    btn.Background=Brush(currentLight?"#F4F4FA":"#212432");
    btn.Click+=(_,_)=>{
     historyCard.Visibility=Visibility.Collapsed;
     onSelectHistory?.Invoke(itemCopy);
    };
    historyList.Children.Add(btn);
   }
  }
  historyCard.Visibility=Visibility.Visible;
 }

 internal void Present(Rect anchor,string languageCaption,string providerCaption,string input,string text,string layout,
  bool hasResult,bool canReplace,TranslatorTone[] supportedTones,TranslatorTone selectedTone,
  IReadOnlyDictionary<TranslatorTone,string> translations,bool busy=false,bool canRetry=false,bool showErrorActions=false,
  bool canRegenerate=false,bool canSwap=false,int textSize=20,string theme="dark",bool showOriginal=true,
  string speechEngine="Google",string imageShortcut="Ctrl + Shift + E") {
  bool expanded=layout=="expanded";
  bool compact=layout=="minimal";
  bool tones=supportedTones is {Length:>1};
  Width=expanded?570:compact?380:464;
  MaxHeight=expanded?560:470;
  languageLabel.Text=languageCaption;
  languagePill.ToolTip=$"{languageCaption} · Нажмите, чтобы сменить язык";
  languagePill.IsEnabled=!busy;
  quickSwap.Visibility=canSwap&&!busy?Visibility.Visible:Visibility.Collapsed;
  providerLabel.Text=compact?"":providerCaption;
  providerLabel.ToolTip=providerCaption;
  providerLabel.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  actionError.Visibility=Visibility.Collapsed;

  if(!source.IsKeyboardFocused||!string.Equals(source.Text.Trim(),(input??"").Trim(),StringComparison.Ordinal)) {
   submittedSource=(input??"").Trim();
   updating=true;
   source.Text=input??"";
   updating=false;
   source.ScrollToHome();
  }else {
   submittedSource=(input??"").Trim();
  }
  UpdatePlaceholderVisibility();
  if(!busy)UpdateLayoutSuggestion(source.Text);
  source.MaxHeight=expanded?116:72;
  applySource.Visibility=Visibility.Collapsed;
  sourceLabel.Text=string.IsNullOrEmpty(input)?"Исходный текст":$"Исходный текст  ·  {input.Length} симв.";
  resultLabel.Text=hasResult&&!string.IsNullOrEmpty(text)?$"Перевод  ·  {text.Length} симв.":"Перевод";
  sourceLabel.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
  resultLabel.Visibility=expanded&&!tones?Visibility.Visible:Visibility.Collapsed;
  original.Visibility=(!showOriginal&&!manualInputMode)||compact||(string.IsNullOrEmpty(input)&&!manualInputMode)?Visibility.Collapsed:Visibility.Visible;

  result.Text=text;
  result.MaxHeight=expanded?190:155;
  result.ScrollToHome();
  result.FontSize=hasResult?Math.Clamp(textSize,14,32):14;
  progress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
  if(!hasResult||busy) {
   synonymPanel.Children.Clear();
   synonymPanel.Visibility=Visibility.Collapsed;
  }

  SetResultAction(hasResult,canReplace);
  if(copyFeedbackTimer.IsEnabled){copyFeedbackTimer.Stop();RestoreCopyVisuals();}
  speakResult.Visibility=hasResult&&!busy?Visibility.Visible:Visibility.Collapsed;
  speakResult.IsEnabled=hasResult&&!busy;
  speakResult.ToolTip=$"Озвучить перевод ({speechEngine})";
  saveWord.Visibility=hasResult&&!busy&&!compact&&!string.IsNullOrWhiteSpace(submittedSource)&&onSaveWord!=null?Visibility.Visible:Visibility.Collapsed;
  historyButton.Visibility=!compact&&getHistory!=null?Visibility.Visible:Visibility.Collapsed;
  pinButton.Visibility=!compact?Visibility.Visible:Visibility.Collapsed;
  speakSource.ToolTip=$"Озвучить оригинал ({speechEngine})";
  speakSource.IsEnabled=!busy&&!string.IsNullOrWhiteSpace(input);
  openImage.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  openImage.ToolTip=$"Перевод картинки · {imageShortcut}";
  retry.Visibility=canRetry?Visibility.Visible:Visibility.Collapsed;
  configureError.Visibility=showErrorActions?Visibility.Visible:Visibility.Collapsed;
  regenerate.Visibility=hasResult&&!busy&&canRegenerate?Visibility.Visible:Visibility.Collapsed;
  settings.Visibility=compact&&(hasResult||busy)?Visibility.Collapsed:Visibility.Visible;
  expand.Visibility=!expanded&&hasResult?Visibility.Visible:Visibility.Collapsed;
  collapse.Visibility=expanded&&hasResult?Visibility.Visible:Visibility.Collapsed;

  bool light=theme=="light";
  ApplyColors(light);
  var palette=TranslationCardTheme.Find(theme);
  frame.Background=palette.Surface;
  topCaret.Fill=bottomCaret.Fill=palette.Surface;
  if(lastBgPath==null){
   overlayBgLayer.Background=palette.Pattern;
   overlayBgLayer.Visibility=palette.Pattern==null?Visibility.Collapsed:Visibility.Visible;
   overlayBgLayer.Opacity=patternOpacity;
  }
  providerLabel.Effect=null;
  if(palette.Pattern!=null||lastBgPath!=null) {
   if(lastBgPath!=null){
    providerLabel.Foreground=light?Brush("#212133"):Brush("#F4F4FB");
    providerLabel.Effect=new DropShadowEffect{BlurRadius=4,ShadowDepth=0,Opacity=.95,Color=light?Colors.White:Colors.Black};
   }
   resultCard.Background=Brush(light?"#E8F5F1FF":"#B7161427");
   original.Background=Brush(light?"#E8F1F1F8":"#AF171723");
   topCaret.Stroke=bottomCaret.Stroke=frame.BorderBrush=resultCard.BorderBrush=Brush(palette.Accent);
  }

  bool showVariants=(hasResult||translations.Count>0)&&tones&&!compact;
  if(!activeTones.SequenceEqual(supportedTones)) {
   activeTones=supportedTones;
   updating=true;
   stylePicker.ItemsSource=activeTones.Select(item=>new ToneOption(item,TranslatorLanguages.ToneName(item))).ToArray();
   updating=false;
  }
  updating=true;
  stylePicker.SelectedValue=selectedTone;
  updating=false;
  stylePicker.IsEnabled=!busy;
  stylePicker.Visibility=showVariants&&!expanded?Visibility.Visible:Visibility.Collapsed;

  toneButtons.Children.Clear();
  if(expanded&&showVariants) {
   foreach(var value in activeTones) {
    bool selected=hasResult&&selectedTone==value;
    string alternative=translations.GetValueOrDefault(value);
    var button=MakeButton("");
    ConfigureTone(button,TranslatorLanguages.ToneName(value),alternative,selected,!busy,true,light);
    var toneCopy=value;
    button.Click+=(_,_)=>onTone(toneCopy);
    toneButtons.Children.Add(button);
   }
  }
  expandedTones.Visibility=expanded&&showVariants?Visibility.Visible:Visibility.Collapsed;
  resultCard.Visibility=expanded&&tones&&hasResult?Visibility.Collapsed:Visibility.Visible;

  bool wasVisible=IsVisible;
  if(!wasVisible) {
   Opacity=SystemParameters.ClientAreaAnimation?0:1;
   slideTransform.Y=SystemParameters.ClientAreaAnimation?4:0;
   Show();
  }
  UpdateLayout();
  if(!wasVisible||!placedForSession) {
   if(!manuallyDragged)Position(anchor,compact);
   placedForSession=true;
  } else {
   ClampWindowToCurrentMonitor();
  }
  if(!wasVisible&&SystemParameters.ClientAreaAnimation) {
   var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
   BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(125)){EasingFunction=ease});
   slideTransform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(4,0,TimeSpan.FromMilliseconds(125)){EasingFunction=ease});
  }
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

 internal void ShowActionError(string message) {
  actionError.Text=message;
  actionError.Visibility=Visibility.Visible;
 }
 internal void ShowReplaceError(string message) {
  SetResultAction(true,false);
  ShowActionError(message);
 }
 void SetResultAction(bool hasResult,bool canReplace) {
  replace.IsEnabled=hasResult&&canReplace;
  replace.Visibility=replace.IsEnabled?Visibility.Visible:Visibility.Collapsed;
  copyResult.Visibility=hasResult&&!canReplace?Visibility.Visible:Visibility.Collapsed;
  copy.Visibility=copyResult.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
  copy.IsEnabled=hasResult;
 }
 void CopyText(string value) {
  if(string.IsNullOrEmpty(value))return;
  try {
   Clipboard.SetText(value);
   copyResult.Content="✓ Скопировано";
   copyResult.Background=Brush(currentLight?"#168A66":"#4CD4A4");
   copyResult.Foreground=Brush(currentLight?"#FFFFFF":"#10261E");
   copy.Content=TranslatorIcons.Create("check",14);
   copy.Background=Brush(currentLight?"#168A66":"#4CD4A4");
   copy.Foreground=Brush(currentLight?"#FFFFFF":"#10261E");
   copyFeedbackTimer.Stop();
   copyFeedbackTimer.Start();
  }catch(ExternalException) {ShowActionError("Не удалось скопировать перевод. Повторите копирование.");}
 }
 void RestoreCopyVisuals() {
  copyResult.Content="Скопировать";
  copyResult.Background=Brush("#C4B2FF");
  copyResult.Foreground=Brush("#211735");
  copy.Content=TranslatorIcons.Create("copy",14);
  var secondary=Brush(currentLight?"#EDEDF6":"#232635");
  var foreground=Brush(currentLight?"#212133":"#F4F4FB");
  copy.Background=secondary;
  copy.Foreground=foreground;
 }
 void ApplyColors(bool light) {
  currentLight=light;
  TranslatorSurface.Apply(this,light);
  var surface=Brush(light?"#FFFFFF":"#191B24");
  var secondary=Brush(light?"#F1F1F8":"#212432");
  var neutralStroke=Brush(light?"#DDDDEA":"#2E3245");
  var foreground=Brush(light?"#212133":"#F4F4FB");
  var muted=Brush(light?"#62657A":"#A8ADBF");
  var border=Brush(light?"#9A84CC":"#7E6BB8");
  var resultBg=Brush(light?"#F5F1FF":"#1E1B31");
  var resultBorder=Brush(light?"#8566D6":"#9E89F0");
  var accent=Brush(light?"#5A35B8":"#D7C7FF");
  var pillBg=Brush(light?"#EFE8FF":"#2B2542");
  var pillBorder=Brush(light?"#C3B1EE":"#5A4A85");
  actionError.Foreground=foreground;
  frame.Background=surface;
  frame.BorderBrush=border;
  topCaret.Fill=bottomCaret.Fill=surface;
  topCaret.Stroke=bottomCaret.Stroke=border;
  original.Background=secondary;
  original.BorderBrush=neutralStroke;
  resultCard.Background=resultBg;
  resultCard.BorderBrush=resultBorder;
  result.Background=Brushes.Transparent;
  layoutBanner.Background=pillBg;
  layoutBanner.BorderBrush=pillBorder;
  layoutHintText.Foreground=foreground;
  historyCard.Background=secondary;
  historyCard.BorderBrush=neutralStroke;
  source.CaretBrush=foreground;
  source.SelectionBrush=pillBg;
  sourcePlaceholder.Foreground=muted;
  applySource.Background=Brush(light?"#6841C7":"#C4B2FF");
  applySource.Foreground=Brush(light?"#FFFFFF":"#211735");
  languagePill.Background=pillBg;
  languagePill.Foreground=accent;
  languagePill.BorderBrush=pillBorder;
  providerLabel.Foreground=sourceLabel.Foreground=resultLabel.Foreground=variantsLabel.Foreground=muted;
  source.Foreground=foreground;
  result.Foreground=foreground;
  configureError.Background=secondary;configureError.Foreground=foreground;
  foreach(var button in new[]{speakResult,speakSource,openImage,copy,regenerate,settings,dismiss,expand,collapse,quickSwap,historyButton}) {
   button.Foreground=foreground;
   button.Background=secondary;
  }
  ApplySpeechButtonStyle();
  ApplyPinButtonStyle();
  ApplySaveWordStyle();
 }
 void ApplyPinButtonStyle() {
  bool light=currentLight;
  var secondary=Brush(light?"#F1F1F8":"#212432");
  var foreground=Brush(light?"#212133":"#F4F4FB");
  var activeBg=Brush(light?"#6841C7":"#C4B2FF");
  var activeFg=Brush(light?"#FFFFFF":"#211735");
  pinButton.Background=isPinned?activeBg:secondary;
  pinButton.Foreground=isPinned?activeFg:foreground;
  pinButton.ToolTip=isPinned?"Открепить окно":"Закрепить окно поверх остальных";
 }
 void ApplySaveWordStyle() {
  bool light=currentLight;
  var secondary=Brush(light?"#F1F1F8":"#212432");
  var foreground=Brush(light?"#212133":"#F4F4FB");
  var activeBg=Brush(light?"#EFE8FF":"#362C59");
  var activeFg=Brush(light?"#6841C7":"#F2C96B");
  saveWord.Content=TranslatorIcons.Create("star",14,filled:isSavedWord);
  saveWord.Background=isSavedWord?activeBg:secondary;
  saveWord.Foreground=isSavedWord?activeFg:foreground;
  saveWord.ToolTip=isSavedWord?"Сохранено в «Мои слова»":"Сохранить в «Мои слова»";
 }
 void ApplySpeechButtonStyle() {
  bool light=currentLight;
  var secondary=Brush(light?"#F1F1F8":"#212432");
  var foreground=Brush(light?"#212133":"#F4F4FB");
  var activeBg=Brush(light?"#6841C7":"#C4B2FF");
  var activeFg=Brush(light?"#FFFFFF":"#211735");
  bool resActive=speakingTarget=="result";
  bool srcActive=speakingTarget=="source";
  speakResult.Content=TranslatorIcons.Create(resActive?"stop":"volume",14);
  speakResult.Background=resActive?activeBg:secondary;
  speakResult.Foreground=resActive?activeFg:foreground;
  speakSource.Content=TranslatorIcons.Create(srcActive?"stop":"volume",13);
  speakSource.Background=srcActive?activeBg:secondary;
  speakSource.Foreground=srcActive?activeFg:foreground;
 }
 static void ConfigureTone(Button button,string caption,string translated,bool selected,bool available,bool expanded,bool light) {
  var name=new TextBlock{Text=caption,FontWeight=FontWeights.SemiBold,FontSize=12,
   Foreground=Brush(light?(selected?"#5A35B8":"#62657A"):(selected?"#D7C7FF":"#A8ADBF"))};
  var row=new StackPanel();
  row.Children.Add(name);
  row.Children.Add(new TextBlock {
   Text=string.IsNullOrEmpty(translated)?"Показать вариант":translated,
   TextWrapping=TextWrapping.Wrap,
   FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal,
   Foreground=Brush(light?(string.IsNullOrEmpty(translated)?"#7A7D92":"#212133"):(string.IsNullOrEmpty(translated)?"#8E92A8":"#F4F4FB")),
   Margin=new(0,3,0,0)
  });
  button.Content=row;
  AutomationProperties.SetName(button,caption);
  AutomationProperties.SetItemStatus(button,selected?"Выбран":"");
  button.Background=Brush(light?(selected?"#EAE0FF":"#F2F2FA"):(selected?"#3A3059":"#232635"));
  button.Foreground=Brush(light?"#262135":"#E5E3F7");
  button.IsEnabled=available;
  button.HorizontalContentAlignment=expanded?HorizontalAlignment.Left:HorizontalAlignment.Center;
  button.Margin=expanded?new(0,3,0,3):new(0,0,6,0);
  button.Padding=new(10,7,10,7);
 }
 static Button ToolbarButton(string iconName,string caption) {
  var button=MakeButton("");
  button.Width=27;button.MinHeight=27;button.Padding=new(0);button.Margin=new(3,0,0,0);
  button.Content=TranslatorIcons.Create(iconName,13.5);
  button.ToolTip=caption;
  AutomationProperties.SetName(button,caption);
  return button;
 }
 static Button MakePillButton() {
  var button=new Button{MinHeight=27,Padding=new(9,3,8,3),BorderThickness=new(1),VerticalAlignment=VerticalAlignment.Center};
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
  border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
  border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(BorderBrushProperty));
  border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(BorderThicknessProperty));
  border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(PaddingProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));
  cp.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
  cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(cp);
  var tpl=new ControlTemplate(typeof(Button)){VisualTree=border};
  var hover=new Trigger{Property=IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(OpacityProperty,.85));
  var disabled=new Trigger{Property=IsEnabledProperty,Value=false};
  disabled.Setters.Add(new Setter(OpacityProperty,.5));
  tpl.Triggers.Add(hover);tpl.Triggers.Add(disabled);
  button.Template=tpl;
  return button;
 }
 static TextBlock SectionLabel(string caption)=>new(){Text=caption,FontSize=12,FontWeight=FontWeights.SemiBold,
  Foreground=Brush("#C7BDDD"),Margin=new(0,0,0,4)};
 static Button MakeButton(string caption,bool primary=false) {
  var button=new Button{Content=caption,MinHeight=31,Padding=new(10,4,10,4),FontSize=12,
   FontWeight=FontWeights.SemiBold,Background=Brush(primary?"#C4B2FF":"#2A2D41"),
   Foreground=Brush(primary?"#211735":"#E5E3F7"),BorderThickness=new(0)};
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
  border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
  border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(PaddingProperty));
  var text=new FrameworkElementFactory(typeof(ContentPresenter));
  text.SetValue(HorizontalAlignmentProperty,new TemplateBindingExtension(HorizontalContentAlignmentProperty));
  text.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(text);
  var template=new ControlTemplate(typeof(Button)){VisualTree=border};
  var hover=new Trigger{Property=IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(OpacityProperty,.84));
  var focused=new Trigger{Property=IsKeyboardFocusedProperty,Value=true};
  focused.Setters.Add(new Setter(Border.BorderBrushProperty,Brush("#C4B2FF")));
  focused.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1.5)));
  var disabled=new Trigger{Property=IsEnabledProperty,Value=false};
  disabled.Setters.Add(new Setter(OpacityProperty,.4));
  template.Triggers.Add(hover);template.Triggers.Add(focused);template.Triggers.Add(disabled);
  button.Template=template;
  return button;
 }
 void ClampWindowToCurrentMonitor() {
  if(!GetWindowRect(handle,out var actual))return;
  int w=actual.Right-actual.Left,h=actual.Bottom-actual.Top;
  int cx=(actual.Left+actual.Right)/2;
  int cy=(actual.Top+actual.Bottom)/2;
  if(!ScreenWorkArea.TryGetWorkAreaForPoint(cx,cy,out var work,out double _))return;
  var clamped=ScreenWorkArea.ClampDragPosition(work,actual.Left,actual.Top,w,h);
  if(clamped.Left!=actual.Left||clamped.Top!=actual.Top||clamped.Width!=w||clamped.Height!=h)
   SetWindowPos(handle,new IntPtr(-1),clamped.Left,clamped.Top,clamped.Width,clamped.Height,0x0010);
 }
 void Position(Rect anchor,bool compact) {
  var point=anchor.IsEmpty?new NativePoint():new NativePoint((int)anchor.Left,(int)anchor.Bottom);
  if(anchor.IsEmpty)GetCursorPos(out point);
  if(!ScreenWorkArea.TryGetWorkAreaForPoint(point.X,point.Y,out var work,out double dpiScaleX)||!GetWindowRect(handle,out var actual))return;
  var anchorPx=anchor.IsEmpty
   ?new PixelRect(point.X,point.Y,point.X,point.Y)
   :new PixelRect((int)anchor.Left,(int)anchor.Top,(int)anchor.Right,(int)anchor.Bottom);
  var placed=ScreenWorkArea.ClampPopup(work,anchorPx,actual.Right-actual.Left,actual.Bottom-actual.Top,dpiScaleX,preferAbove:true,gapPx:6,horizontalOffsetPx:-24);
  if(compact||anchor.IsEmpty) {
   topCaret.Visibility=bottomCaret.Visibility=Visibility.Collapsed;
  }else {
   topCaret.Visibility=placed.PlacedAbove?Visibility.Collapsed:Visibility.Visible;
   bottomCaret.Visibility=placed.PlacedAbove?Visibility.Visible:Visibility.Collapsed;
   topCaret.Margin=new(placed.CaretLeftDip,1,0,0);
   bottomCaret.Margin=new(placed.CaretLeftDip,0,0,1);
  }
  SetWindowPos(handle,new IntPtr(-1),placed.X,placed.Y,placed.Width,placed.Height,0x0010);
 }
 static SolidColorBrush Brush(string color) {
  var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
  brush.Freeze();
  return brush;
 }
 sealed record ToneOption(TranslatorTone Tone,string Name) {
  public override string ToString()=>Name;
 }
 [StructLayout(LayoutKind.Sequential)]readonly record struct NativePoint(int X,int Y);
 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")]static extern bool GetCursorPos(out NativePoint point);
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr position,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern nint GetWindowLongPtr(IntPtr window,int index);
 [DllImport("user32.dll")]static extern nint SetWindowLongPtr(IntPtr window,int index,nint value);
}
