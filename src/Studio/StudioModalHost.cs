using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Studio;

public sealed class StudioModalHost {
 sealed class ModalSession {
  public Window SourceWindow {get;init;}
  public string Title {get;set;}
  public Grid Layer {get;init;}
  public Border Card {get;init;}
  public DispatcherFrame Frame {get;init;}
  public IInputElement PreviousFocus {get;init;}
  public bool? Result {get;set;}
  public bool Closed {get;set;}
  public Action OnResize {get;init;}
 }

 static readonly Dictionary<Window,ModalSession> activeByWindow=new();
 readonly StudioWindow owner;
 readonly FrameworkElement blurTarget;
 readonly Grid hostLayer;
 readonly List<ModalSession> stack=new();

 internal StudioModalHost(StudioWindow owner,FrameworkElement blurTarget,Grid hostLayer) {
  this.owner=owner;
  this.blurTarget=blurTarget;
  this.hostLayer=hostLayer;
  owner.SizeChanged+=(_,_)=>{foreach(var s in stack.ToArray())s.OnResize?.Invoke();};
  owner.Closed+=(_,_)=>{
   foreach(var s in stack.ToArray())FinishSession(s,false);
  };
 }

 public int Depth=>stack.Count;
 public bool IsBlurred=>blurTarget.Effect is BlurEffect;
 public FrameworkElement TopCard=>stack.Count>0?stack[^1].Card:null;
 public string TopTitle=>stack.Count>0?stack[^1].Title:null;
 public FrameworkElement FindCard(Func<string,bool> predicate)=>stack.LastOrDefault(s=>predicate(s.Title??""))?.Card;
 public void CloseTop(bool? result=false){if(stack.Count>0)FinishSession(stack[^1],result);}
 public void CloseCard(FrameworkElement card,bool? result=false){var s=stack.LastOrDefault(x=>ReferenceEquals(x.Card,card));if(s!=null)FinishSession(s,result);}
 public void ResizeTop(double width,double height) {
  if(stack.Count==0)return;
  var card=stack[^1].Card;
  double availW=Math.Max(360,owner.ActualWidth-44);
  double availH=Math.Max(300,owner.ActualHeight-44);
  double minW=card.MinWidth>0?Math.Min(card.MinWidth,availW):0;
  card.Width=Math.Clamp(width,minW,availW);
  if(!double.IsNaN(height)&&height>0)card.Height=Math.Min(height,availH);
  card.UpdateLayout();
 }

 internal static StudioModalHost Resolve(Window candidate) {
  if(candidate is StudioWindow sw&&sw.ModalHost!=null)return sw.ModalHost;
  if(candidate?.Owner is StudioWindow parent&&parent.ModalHost!=null)return parent.ModalHost;
  if(candidate!=null&&activeByWindow.TryGetValue(candidate,out var existing)) {
   var host=Application.Current?.Windows.OfType<StudioWindow>().FirstOrDefault(w=>w.ModalHost!=null&&w.ModalHost.stack.Contains(existing));
   if(host!=null)return host.ModalHost;
  }
  return Application.Current?.Windows.OfType<StudioWindow>().FirstOrDefault(w=>w.IsLoaded&&w.ModalHost!=null)?.ModalHost;
 }

 internal static bool IsHosted(Window dialog)=>dialog!=null&&activeByWindow.ContainsKey(dialog);

 internal static void Close(Window dialog,bool? result=null) {
  if(dialog==null)return;
  if(activeByWindow.TryGetValue(dialog,out var session)) {
   var host=Resolve(dialog);
   host?.FinishSession(session,result);
   return;
  }
  try {
   if(result.HasValue&&dialog.IsLoaded)dialog.DialogResult=result;
   else dialog.Close();
  } catch(InvalidOperationException) {
   dialog.Close();
  }
 }

 internal static bool? Show(Window ownerWindow,Window dialog,bool closeOnBackdropClick=false,bool showHeader=true) {
  var host=Resolve(ownerWindow);
  if(host==null||!host.owner.IsVisible) {
   if(ownerWindow!=null&&ownerWindow.IsLoaded&&ownerWindow.IsVisible&&dialog.Owner==null)dialog.Owner=ownerWindow;
   return dialog.ShowDialog();
  }
  return host.ShowWindowAsOverlay(dialog,closeOnBackdropClick,showHeader);
 }

 internal static MessageBoxResult Confirm(Window ownerWindow,string title,string message,string confirmLabel="Да",string cancelLabel="Отмена",bool isDanger=false) {
  var host=Resolve(ownerWindow);
  if(host==null||!host.owner.IsVisible) {
   return MessageBox.Show(ownerWindow,message,title,MessageBoxButton.YesNo,
    isDanger?MessageBoxImage.Warning:MessageBoxImage.Question,MessageBoxResult.No);
  }
  bool? accepted=false;
  var body=new StackPanel{Margin=new Thickness(22,18,22,20)};
  var text=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,FontSize=13.5,LineHeight=21};
  text.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  body.Children.Add(new ScrollViewer{Content=text,MaxHeight=184,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
  Action<bool?> finish=null;
  var cancelBtn=new Button{Content=cancelLabel,Padding=new Thickness(15,7,15,7),Margin=new Thickness(0,0,8,0),IsCancel=true};
  cancelBtn.Click+=(_,_)=>finish?.Invoke(false);
  var okBtn=new Button{Content=confirmLabel,Padding=new Thickness(16,7,16,7),IsDefault=true};
  okBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  if(isDanger) {
   okBtn.Background=StudioTheme.Brush("#A73343");
   okBtn.Foreground=Brushes.White;
  }
  okBtn.Click+=(_,_)=>finish?.Invoke(true);
  footer.Children.Add(cancelBtn);
  footer.Children.Add(okBtn);
  body.Children.Add(footer);
  accepted=host.ShowElement(title,body,460,double.NaN,closeOnBackdropClick:true,showHeader:true,bindClose:cb=>finish=cb);
  return accepted==true?MessageBoxResult.Yes:MessageBoxResult.No;
 }

 internal MessageBoxResult ConfirmProjectChanges() {
  var body=new StackPanel{Margin=new Thickness(22,18,22,22)};
  body.Children.Add(new TextBlock{Text="Сохранить изменения проекта?",FontSize=18,FontWeight=FontWeights.SemiBold});
  var hint=new TextBlock{Text="Если продолжить без сохранения, последние изменения будут потеряны.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,20)};
  hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  body.Children.Add(hint);
  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  body.Children.Add(actions);
  var result=MessageBoxResult.Cancel;
  void Add(string label,MessageBoxResult answer) {
   var button=new Button{Content=label,Padding=new Thickness(14,7,14,7),Margin=new Thickness(8,0,0,0)};
   AutomationProperties.SetName(button,label);
   if(answer==MessageBoxResult.Yes)button.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
   if(answer==MessageBoxResult.No)button.SetResourceReference(Control.ForegroundProperty,"OrbitError");
   button.Click+=(_,_)=>{result=answer;CloseTop(true);};
   actions.Children.Add(button);
  }
  Add("Не сохранять",MessageBoxResult.No);
  Add("Отмена",MessageBoxResult.Cancel);
  Add("Сохранить",MessageBoxResult.Yes);
  return ShowElement("Несохранённые изменения",body,494)==true?result:MessageBoxResult.Cancel;
 }

 internal static MessageBoxResult Notify(string message,string title,MessageBoxButton buttons=MessageBoxButton.OK,
  MessageBoxImage icon=MessageBoxImage.None,MessageBoxResult defaultResult=MessageBoxResult.None)=>
  Notify(null,message,title,buttons,icon,defaultResult);
 internal static MessageBoxResult Notify(Window owner,string message,string title,MessageBoxButton buttons=MessageBoxButton.OK,
  MessageBoxImage icon=MessageBoxImage.None,MessageBoxResult defaultResult=MessageBoxResult.None) {
  var host=Resolve(owner);
  if(host==null||!host.owner.IsVisible)return owner==null?MessageBox.Show(message,title,buttons,icon,defaultResult):MessageBox.Show(owner,message,title,buttons,icon,defaultResult);
  if(buttons==MessageBoxButton.YesNo)return Confirm(host.owner,title,message,"Да","Нет",icon==MessageBoxImage.Warning);
  var body=new DockPanel{Margin=new Thickness(20)};
  var close=new Button{Content="Закрыть",HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
  close.Click+=(_,_)=>host.CloseTop();
  DockPanel.SetDock(close,Dock.Bottom);body.Children.Add(close);
  body.Children.Add(new ScrollViewer{MaxHeight=180,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap}});
  host.ShowElement(title,body,480,closeOnBackdropClick:true);
  return MessageBoxResult.OK;
 }

 internal bool? ShowElement(string title,UIElement content,double preferredWidth=680,double preferredHeight=double.NaN,
  bool closeOnBackdropClick=false,bool showHeader=true,Action<Action<bool?>> bindClose=null,Window backingWindow=null) {
  var frame=new DispatcherFrame();
  var prevFocus=Keyboard.FocusedElement;
  bool autoHeight=double.IsNaN(preferredHeight)||preferredHeight<=0;

  var scrim=new Border {
   Background=new SolidColorBrush(StudioTheme.IsLight?Color.FromArgb(0x66,0xE8,0xEA,0xF4):Color.FromArgb(0x8A,0x08,0x09,0x10)),
   IsHitTestVisible=true
  };

  var cardDock=new DockPanel();
  if(showHeader) {
   var headerDock=new DockPanel{Margin=new Thickness(18,12,12,10)};
   var closeBtn=new Button {
    Content=KandoShellView.VectorGlyph("M5 5 L19 19 M19 5 L5 19",15),MinWidth=30,MinHeight=30,Padding=new Thickness(6,2,6,2),
    ToolTip="Закрыть · Esc",VerticalAlignment=VerticalAlignment.Center
   };
   closeBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitGhostButton");
   AutomationProperties.SetName(closeBtn,"Закрыть диалог");
   DockPanel.SetDock(closeBtn,Dock.Right);
   headerDock.Children.Add(closeBtn);

   string cleanTitle=(title??"").Replace(" · Orbinexis Studio","",StringComparison.Ordinal);
   var titleText=new TextBlock {
    Text=cleanTitle,FontSize=15,FontWeight=FontWeights.SemiBold,
    VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
   };
   titleText.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
   headerDock.Children.Add(titleText);

   var headerBorder=new Border{Child=headerDock,BorderThickness=new Thickness(0,0,0,1)};
   headerBorder.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
   DockPanel.SetDock(headerBorder,Dock.Top);
   cardDock.Children.Add(headerBorder);

   closeBtn.Click+=(_,_)=>{
    if(stack.Count>0&&ReferenceEquals(stack[^1].Frame,frame))FinishSession(stack[^1],false);
   };
  }
  cardDock.Children.Add(content);

  var scaleTx=new ScaleTransform(1,1);
  var card=new Border {
   Child=cardDock,
   CornerRadius=new CornerRadius(16),
   BorderThickness=new Thickness(1),
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=scaleTx,
   ClipToBounds=false,
   Effect=new DropShadowEffect{BlurRadius=32,ShadowDepth=8,Opacity=0.45,Color=Colors.Black}
  };
  card.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  card.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  AutomationProperties.SetName(card,title??"Диалог");
  KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);
  KeyboardNavigation.SetControlTabNavigation(card,KeyboardNavigationMode.Cycle);

  if(backingWindow!=null) {
   foreach(var dict in backingWindow.Resources.MergedDictionaries) {
    if(!card.Resources.MergedDictionaries.Contains(dict))card.Resources.MergedDictionaries.Add(dict);
   }
   foreach(var key in backingWindow.Resources.Keys) {
    try{card.Resources[key]=backingWindow.Resources[key];}catch{}
   }
  }

  AltShellControls.ApplyPalette(card,owner.CurrentInterfaceMode);
  void ApplySizing() {
   double ownerW=owner.ActualWidth>100?owner.ActualWidth:(!double.IsNaN(owner.Width)&&owner.Width>100?owner.Width:1200);
   double ownerH=owner.ActualHeight>100?owner.ActualHeight:(!double.IsNaN(owner.Height)&&owner.Height>100?owner.Height:760);
   double availW=Math.Max(360,ownerW-44);
   double availH=Math.Max(300,ownerH-44);
   card.MaxWidth=availW;
   card.MaxHeight=availH;
   if(backingWindow!=null&&backingWindow.MinWidth>0)card.MinWidth=Math.Min(backingWindow.MinWidth,availW);
   if(backingWindow!=null&&backingWindow.MinHeight>0)card.MinHeight=Math.Min(backingWindow.MinHeight,availH);
   if(!double.IsNaN(preferredWidth)&&preferredWidth>0) {
    card.Width=Math.Min(preferredWidth,availW);
   } else {
    card.Width=double.NaN;
   }
   if(!autoHeight) {
    card.Height=Math.Min(preferredHeight,availH);
   } else {
    card.Height=double.NaN;
   }
  }
  ApplySizing();

  var layer=new Grid();
  layer.Children.Add(scrim);
  layer.Children.Add(card);

  var session=new ModalSession {
   SourceWindow=backingWindow,
   Title=title??"",
   Layer=layer,
   Card=card,
   Frame=frame,
   PreviousFocus=prevFocus,
   OnResize=ApplySizing
  };

  if(closeOnBackdropClick) {
   scrim.MouseLeftButtonDown+=(_,_)=>FinishSession(session,false);
  }
  card.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape&&!e.Handled) {
    if(Keyboard.FocusedElement is ComboBox cb&&cb.IsDropDownOpen)return;
    e.Handled=true;
    FinishSession(session,false);
   }
  };
  card.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,e)=>{
   if(e.OriginalSource is Button b&&b.IsCancel&&!session.Closed) {
    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
     if(!session.Closed)FinishSession(session,false);
    }));
   }
  }),handledEventsToo:true);

  bindClose?.Invoke(res=>FinishSession(session,res));
  if(backingWindow!=null)activeByWindow[backingWindow]=session;

  stack.Add(session);
  hostLayer.Children.Add(layer);
  hostLayer.Visibility=Visibility.Visible;
  UpdateBlurState();

  if(SystemParameters.ClientAreaAnimation) {
   var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
   layer.Opacity=0;
   layer.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(140)){EasingFunction=ease});
   scaleTx.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(0.96,1,TimeSpan.FromMilliseconds(150)){EasingFunction=ease});
   scaleTx.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(0.96,1,TimeSpan.FromMilliseconds(150)){EasingFunction=ease});
  }

  owner.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   if(!session.Closed) {
    card.Focusable=true;
    if(!card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))card.Focus();
   }
  }));

  Dispatcher.PushFrame(frame);
  return session.Result;
 }

 bool? ShowWindowAsOverlay(Window dialog,bool closeOnBackdropClick,bool showHeader) {
  var content=dialog.Content as UIElement;
  if(content==null)return dialog.ShowDialog();
  dialog.Content=null;
  double prefW=dialog.Width;
  double prefH=dialog.SizeToContent is SizeToContent.Height or SizeToContent.WidthAndHeight?double.NaN:dialog.Height;
  if(dialog is WorkspaceEditorWindow wew&&wew.Completion==null) {
   wew.Completion=accepted=>Close(wew,accepted);
  }
  try {
   return ShowElement(dialog.Title,content,prefW,prefH,closeOnBackdropClick,showHeader,backingWindow:dialog);
  } finally {
   if(dialog is WorkspaceEditorWindow wew2)wew2.Completion=null;
   if(activeByWindow.ContainsKey(dialog))activeByWindow.Remove(dialog);
   try{dialog.Close();}catch{}
  }
 }

 void FinishSession(ModalSession session,bool? result) {
  if(session.Closed)return;
  session.Closed=true;
  session.Result=result;
  if(session.SourceWindow!=null)activeByWindow.Remove(session.SourceWindow);
  stack.Remove(session);
  hostLayer.Children.Remove(session.Layer);
  UpdateBlurState();
  if(stack.Count==0) {
   hostLayer.Visibility=Visibility.Collapsed;
   if(session.PreviousFocus!=null) {
    owner.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
     try{Keyboard.Focus(session.PreviousFocus);}catch{}
    }));
   }
  } else {
   var top=stack[^1].Card;
   owner.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
    try{if(!top.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))top.Focus();}catch{}
   }));
  }
  session.Frame.Continue=false;
 }

 void UpdateBlurState() {
  bool active=stack.Count>0;
  blurTarget.IsEnabled=!active;
  if(active) {
   if(blurTarget.Effect is not BlurEffect)
    blurTarget.Effect=new BlurEffect{Radius=14,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Performance};
  } else {
   blurTarget.Effect=null;
  }
  for(int i=0;i<stack.Count;i++) {
   bool isTop=i==stack.Count-1;
   stack[i].Card.IsEnabled=isTop;
   stack[i].Card.Effect=isTop
    ?new DropShadowEffect{BlurRadius=32,ShadowDepth=8,Opacity=0.45,Color=Colors.Black}
    :new BlurEffect{Radius=6,KernelType=KernelType.Gaussian};
  }
 }
}
