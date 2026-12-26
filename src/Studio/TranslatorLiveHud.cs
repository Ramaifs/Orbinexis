using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

internal sealed record LiveLogItem(string Original,string Translated,DateTime Timestamp);

internal sealed class TranslatorLiveHud:Window {
 readonly Border shell,logDrawer;
 readonly Ellipse statusDot;
 readonly TextBlock statusText,emptyLogText;
 readonly Button zoneBtn,fullScreenBtn,pauseBtn,peekBtn,logBtn,closeBtn;
 readonly StackPanel logList;
 readonly List<LiveLogItem> logItems=new();
 readonly Action onPickZone,onClearZone,onClose;
 readonly Action<bool> onPauseChanged,onPeekChanged;
 readonly Func<string,Task> onSpeak;
 readonly bool light;
 bool paused,peeking,logOpen;
 IntPtr handle;

 internal IntPtr Handle=>handle;

 internal TranslatorLiveHud(bool light,Action onPickZone,Action onClearZone,Action<bool> onPauseChanged,Action<bool> onPeekChanged,
  Func<string,Task> onSpeak,Action onClose) {
  this.light=light;
  this.onPickZone=onPickZone;
  this.onClearZone=onClearZone;
  this.onPauseChanged=onPauseChanged;
  this.onPeekChanged=onPeekChanged;
  this.onSpeak=onSpeak;
  this.onClose=onClose;

  WindowStyle=WindowStyle.None;
  AllowsTransparency=true;
  Background=Brushes.Transparent;
  Topmost=true;
  ShowActivated=false;
  ShowInTaskbar=false;
  ResizeMode=ResizeMode.NoResize;
  SizeToContent=SizeToContent.WidthAndHeight;

  SourceInitialized+=(_,_)=>{
   handle=new WindowInteropHelper(this).Handle;
   SetWindowDisplayAffinity(handle,0x11);
  };

  var surface=Brush(light?"#F4F5FA":"#181B26");
  var border=Brush(light?"#D4D7E6":"#31364A");
  var fg=Brush(light?"#1E2030":"#F4F5FB");
  var muted=Brush(light?"#5A6075":"#A5ADC4");
  var chipBg=Brush(light?"#E9EBF5":"#25293A");

  var stack=new StackPanel();

  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  statusDot=new Ellipse{Width=8,Height=8,Fill=Brush("#36D399"),Margin=new(2,0,7,0),VerticalAlignment=VerticalAlignment.Center};
  statusText=new TextBlock{
   Text="Live · Весь экран",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=fg,
   VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,10,0)
  };
  row.Children.Add(statusDot);
  row.Children.Add(statusText);

  zoneBtn=MakeHudBtn("crop","Зона","Выделить область субтитров или чата",chipBg,fg,()=>this.onPickZone());
  fullScreenBtn=MakeHudBtn("display","Весь экран","Сбросить зону и переводить весь экран",chipBg,fg,()=>this.onClearZone());
  fullScreenBtn.Visibility=Visibility.Collapsed;
  pauseBtn=MakeHudBtn("pause","Пауза","Поставить Live на паузу",chipBg,fg,TogglePause);
  peekBtn=MakeHudBtn("eye","Оригинал","Скрыть карточки, чтобы увидеть оригинал",chipBg,fg,TogglePeek);
  logBtn=MakeHudBtn("history","Лог","Журнал последних фраз Live",chipBg,fg,ToggleLog);
  closeBtn=MakeHudBtn("close",null,"Остановить Live · Esc",Brush(light?"#F4E2E5":"#38232A"),Brush(light?"#B8344B":"#FF8FA3"),()=>this.onClose());

  row.Children.Add(zoneBtn);
  row.Children.Add(fullScreenBtn);
  row.Children.Add(pauseBtn);
  row.Children.Add(peekBtn);
  row.Children.Add(logBtn);
  row.Children.Add(closeBtn);

  shell=new Border {
   Background=surface,BorderBrush=border,BorderThickness=new(1),
   CornerRadius=new(11),Padding=new(10,6,8,6),
   Child=row,Cursor=Cursors.SizeAll
  };
  shell.MouseLeftButtonDown+=(_,e)=>{
   if(e.ButtonState==MouseButtonState.Pressed) {
    try{DragMove();}catch{}
   }
  };
  stack.Children.Add(shell);

  logList=new StackPanel();
  emptyLogText=new TextBlock {
   Text="Пока нет распознанных фраз. Новые строки появятся здесь.",
   FontSize=12,Foreground=muted,TextWrapping=TextWrapping.Wrap,Margin=new(4,8,4,8)
  };
  logList.Children.Add(emptyLogText);

  var logScroll=new ScrollViewer {
   MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=logList
  };
  logDrawer=new Border {
   Width=420,Margin=new(0,6,0,0),Padding=new(10,8,10,8),
   Background=surface,BorderBrush=border,BorderThickness=new(1),CornerRadius=new(11),
   Visibility=Visibility.Collapsed,Child=logScroll
  };
  stack.Children.Add(logDrawer);

  Content=new Border{Padding=new(6),Child=stack};
  AutomationProperties.SetName(this,"Панель живого перевода");
 }

 internal void PositionForFrame(Rect frameDip) {
  Left=Math.Max(12,frameDip.Left+Math.Max(12,(frameDip.Width-440)/2));
  Top=Math.Max(10,frameDip.Top+12);
 }

 internal void SetZoneInfo(Int32Rect? pixelZone) {
  if(pixelZone is {} z&&!z.IsEmpty) {
   statusText.Text=paused?$"Пауза · Зона {z.Width}×{z.Height}":$"Live · Зона {z.Width}×{z.Height}";
   fullScreenBtn.Visibility=Visibility.Visible;
  }else {
   statusText.Text=paused?"Пауза · Весь экран":"Live · Весь экран";
   fullScreenBtn.Visibility=Visibility.Collapsed;
  }
 }

 internal void AddLogEntry(string original,string translated) {
  if(string.IsNullOrWhiteSpace(translated))return;
  string norm=TranslatorLiveStabilizer.NormalizeText(translated);
  if(logItems.Count>0&&TranslatorLiveStabilizer.Similarity(logItems[0].Translated,translated)>=0.90)return;
  logItems.Insert(0,new(original??"",translated.Trim(),DateTime.Now));
  if(logItems.Count>20)logItems.RemoveRange(20,logItems.Count-20);
  RebuildLogUi();
 }

 void RebuildLogUi() {
  logList.Children.Clear();
  if(logItems.Count==0) {
   logList.Children.Add(emptyLogText);
   return;
  }
  var fg=Brush(light?"#1E2030":"#F4F5FB");
  var muted=Brush(light?"#5A6075":"#9CA4BC");
  var itemBg=Brush(light?"#ECEEF7":"#222636");
  var btnBg=Brush(light?"#DDE0EE":"#2E3348");
  foreach(var item in logItems) {
   var grid=new Grid();
   grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var texts=new StackPanel{Margin=new(0,0,8,0)};
   texts.Children.Add(new TextBlock{Text=item.Translated,FontSize=12.5,Foreground=fg,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Medium});
   if(!string.IsNullOrWhiteSpace(item.Original)&&!string.Equals(item.Original,item.Translated,StringComparison.OrdinalIgnoreCase))
    texts.Children.Add(new TextBlock{Text=item.Original,FontSize=11,Foreground=muted,TextWrapping=TextWrapping.Wrap,Margin=new(0,2,0,0)});
   grid.Children.Add(texts);

   var btns=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};
   var copyBtn=MakeHudBtn("copy",null,"Скопировать перевод",btnBg,fg,null);
   copyBtn.Click+=(_,_)=>{
    try{Clipboard.SetText(item.Translated);}catch{}
    copyBtn.Content=TranslatorIcons.Create("check",12,Brush("#36D399"));
   };
   var speakBtn=MakeHudBtn("volume",null,"Озвучить перевод",btnBg,fg,()=>{if(onSpeak!=null)_=onSpeak(item.Translated);});
   btns.Children.Add(copyBtn);
   btns.Children.Add(speakBtn);
   Grid.SetColumn(btns,1);
   grid.Children.Add(btns);

   logList.Children.Add(new Border {
    Background=itemBg,CornerRadius=new(8),Padding=new(8,6,6,6),Margin=new(0,0,0,5),Child=grid
   });
  }
 }

 void TogglePause() {
  paused=!paused;
  statusDot.Fill=Brush(paused?"#F5A623":"#36D399");
  var fg=Brush(light?"#1E2030":"#F4F5FB");
  pauseBtn.Content=TranslatorIcons.WithText(paused?"play":"pause",paused?"Продолжить":"Пауза",12,11.5,true,brush:fg,gap:5);
  statusText.Text=paused?statusText.Text.Replace("Live ·","Пауза ·"):statusText.Text.Replace("Пауза ·","Live ·");
  onPauseChanged?.Invoke(paused);
 }

 void TogglePeek() {
  peeking=!peeking;
  var activeBg=Brush(light?"#6841C7":"#C4B2FF");
  var activeFg=Brush(light?"#FFFFFF":"#211735");
  var idleBg=Brush(light?"#E9EBF5":"#25293A");
  var idleFg=Brush(light?"#1E2030":"#F4F5FB");
  peekBtn.Background=peeking?activeBg:idleBg;
  peekBtn.Foreground=peeking?activeFg:idleFg;
  peekBtn.Content=TranslatorIcons.WithText("eye","Оригинал",12,11.5,true,brush:peeking?activeFg:idleFg,gap:5);
  onPeekChanged?.Invoke(peeking);
 }

 void ToggleLog() {
  logOpen=!logOpen;
  logDrawer.Visibility=logOpen?Visibility.Visible:Visibility.Collapsed;
  var activeBg=Brush(light?"#6841C7":"#C4B2FF");
  var activeFg=Brush(light?"#FFFFFF":"#211735");
  var idleBg=Brush(light?"#E9EBF5":"#25293A");
  var idleFg=Brush(light?"#1E2030":"#F4F5FB");
  logBtn.Background=logOpen?activeBg:idleBg;
  logBtn.Foreground=logOpen?activeFg:idleFg;
  logBtn.Content=TranslatorIcons.WithText("history","Лог",12,11.5,true,brush:logOpen?activeFg:idleFg,gap:5);
 }

 internal static Task<Int32Rect?> SelectZoneAsync(Rect monitorDip,int pixelWidth,int pixelHeight,string prompt,bool light) {
  var tcs=new TaskCompletionSource<Int32Rect?>();
  var canvas=new Canvas{Background=new SolidColorBrush(Color.FromArgb(92,10,12,20)),Cursor=Cursors.Cross};
  var guide=new Border {
   Background=Brush(light?"#F4F5FA":"#181B26"),BorderBrush=Brush("#8C67F6"),BorderThickness=new(1.5),
   CornerRadius=new(10),Padding=new(14,8,14,8),IsHitTestVisible=false,
   Child=new TextBlock{Text=prompt,FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brush(light?"#1E2030":"#F4F5FB")}
  };
  var sizePill=new Border {
   Background=Brush("#181B26"),BorderBrush=Brush("#8C67F6"),BorderThickness=new(1),
   CornerRadius=new(7),Padding=new(8,3,8,3),Visibility=Visibility.Collapsed,IsHitTestVisible=false
  };
  var sizeText=new TextBlock{FontSize=11.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White};
  sizePill.Child=sizeText;
  var box=new Rectangle {
   Stroke=Brush("#B394FF"),StrokeThickness=2,StrokeDashArray=new DoubleCollection{5,3},
   Fill=new SolidColorBrush(Color.FromArgb(42,140,103,246)),Visibility=Visibility.Collapsed,IsHitTestVisible=false
  };
  canvas.Children.Add(box);
  canvas.Children.Add(guide);
  canvas.Children.Add(sizePill);

  var picker=new Window {
   WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
   Topmost=true,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
   Left=monitorDip.Left,Top=monitorDip.Top,Width=monitorDip.Width,Height=monitorDip.Height,
   Content=canvas
  };
  picker.SourceInitialized+=(_,_)=>{
   SetWindowDisplayAffinity(new WindowInteropHelper(picker).Handle,0x11);
  };
  picker.Loaded+=(_,_)=>{
   Canvas.SetLeft(guide,Math.Max(16,(monitorDip.Width-guide.ActualWidth)/2));
   Canvas.SetTop(guide,22);
   picker.Activate();
   picker.Focus();
  };

  Point? start=null;
  bool finished=false;
  void Done(Int32Rect? result) {
   if(finished)return;
   finished=true;
   picker.Close();
   tcs.TrySetResult(result);
  }
  picker.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Done(null);};
  picker.MouseRightButtonDown+=(_,_)=>Done(null);
  canvas.MouseLeftButtonDown+=(_,e)=>{
   start=e.GetPosition(canvas);
   canvas.CaptureMouse();
   box.Visibility=Visibility.Visible;
   sizePill.Visibility=Visibility.Visible;
   Canvas.SetLeft(box,start.Value.X);
   Canvas.SetTop(box,start.Value.Y);
   box.Width=1;box.Height=1;
  };
  canvas.MouseMove+=(_,e)=>{
   if(start is not {} p)return;
   var cur=e.GetPosition(canvas);
   double x=Math.Min(p.X,cur.X),y=Math.Min(p.Y,cur.Y);
   double w=Math.Abs(cur.X-p.X),h=Math.Abs(cur.Y-p.Y);
   Canvas.SetLeft(box,x);Canvas.SetTop(box,y);box.Width=w;box.Height=h;
   double sx=pixelWidth/Math.Max(1,monitorDip.Width);
   double sy=pixelHeight/Math.Max(1,monitorDip.Height);
   sizeText.Text=$"{(int)Math.Round(w*sx)} × {(int)Math.Round(h*sy)} px";
   Canvas.SetLeft(sizePill,Math.Min(monitorDip.Width-110,x+w+8));
   Canvas.SetTop(sizePill,Math.Max(8,y-26));
  };
  canvas.MouseLeftButtonUp+=(_,e)=>{
   if(start is not {} p)return;
   canvas.ReleaseMouseCapture();
   var cur=e.GetPosition(canvas);
   double x=Math.Min(p.X,cur.X),y=Math.Min(p.Y,cur.Y);
   double w=Math.Abs(cur.X-p.X),h=Math.Abs(cur.Y-p.Y);
   if(w<16||h<12){Done(null);return;}
   double sx=pixelWidth/Math.Max(1,monitorDip.Width);
   double sy=pixelHeight/Math.Max(1,monitorDip.Height);
   int px=Math.Clamp((int)Math.Round(x*sx),0,Math.Max(0,pixelWidth-1));
   int py=Math.Clamp((int)Math.Round(y*sy),0,Math.Max(0,pixelHeight-1));
   int pw=Math.Clamp((int)Math.Round(w*sx),16,Math.Max(1,pixelWidth-px));
   int ph=Math.Clamp((int)Math.Round(h*sy),12,Math.Max(1,pixelHeight-py));
   Done(new Int32Rect(px,py,pw,ph));
  };
  picker.Closed+=(_,_)=>tcs.TrySetResult(null);
  picker.Show();
  return tcs.Task;
 }

 static Button MakeHudBtn(string icon,string label,string tip,Brush bg,Brush fg,Action onClick) {
  var template=new ControlTemplate(typeof(Button));
  var b=new FrameworkElementFactory(typeof(Border));
  b.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
  b.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  b.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
  var p=new FrameworkElementFactory(typeof(ContentPresenter));
  p.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
  p.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  b.AppendChild(p);
  template.VisualTree=b;

  var btn=new Button {
   Content=string.IsNullOrEmpty(label)?TranslatorIcons.Create(icon,12,fg):TranslatorIcons.WithText(icon,label,12,11.5,true,brush:fg,gap:5),
   Background=bg,Foreground=fg,ToolTip=tip,Cursor=Cursors.Hand,
   Padding=string.IsNullOrEmpty(label)?new Thickness(6,5,6,5):new Thickness(8,4,9,4),
   Margin=new(3,0,0,0),BorderThickness=new(0),Template=template
  };
  AutomationProperties.SetName(btn,string.IsNullOrEmpty(label)?tip:label);
  if(onClick!=null)btn.Click+=(_,_)=>onClick();
  return btn;
 }

 static SolidColorBrush Brush(string hex) {
  var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
  brush.Freeze();
  return brush;
 }

 [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr h,uint mode);
}
