using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Studio;

internal sealed record TranslatorLanguageChange(string DirectionMode,string SourceLanguage,string TargetLanguage);

internal sealed class TranslatorLanguagePopover : Window {
 readonly Action<TranslatorLanguageChange> onChange;
 readonly Action onClose;
 readonly Border card;
 readonly Path topCaret;
 readonly Path bottomCaret;
 readonly StackPanel body=new(){Margin=new(14,12,14,12)};
 readonly TextBlock heading=new(){Text="Язык перевода",FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
 readonly Viewbox headingIcon=TranslatorIcons.Create("lang",15);
 readonly Button closeBtn;
 readonly StackPanel packages=new();
 CancellationTokenSource download;
 internal bool ImageMode {get;set;}
 internal Action<TranslatorLanguageChange> CheckPackages {get;set;}
 readonly WrapPanel modeRow=new(){Margin=new(0,10,0,0)};
 readonly StackPanel favoritesSection=new(){Margin=new(0,10,0,0)};
 readonly TextBlock favoritesLabel=new(){Text="Избранные пары",FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,5)};
 readonly WrapPanel favoritesRow=new();
 readonly TextBlock sourceHeader=new(){Text="Исходный",FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new(2,0,0,5)};
 readonly TextBlock targetHeader=new(){Text="Перевод",FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new(2,0,0,5)};
 readonly StackPanel sourceList=new();
 readonly StackPanel targetList=new();
 readonly ScrollViewer sourceScroll=new(){MaxHeight=206,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 readonly ScrollViewer targetScroll=new(){MaxHeight=206,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 readonly IntPtr handle;
 bool isLight;
 internal bool OwnsHandle(IntPtr hwnd)=>hwnd!=IntPtr.Zero&&hwnd==handle;

 internal TranslatorLanguagePopover(Action<TranslatorLanguageChange> onChange,Action onClose) {
  this.onChange=onChange;
  this.onClose=onClose;
  Title="Orbinexis · Выбор языка";
  ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStyle=WindowStyle.None;
  ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.Height;AllowsTransparency=true;
  Width=386;Background=Brushes.Transparent;
  FontFamily=new FontFamily("Segoe UI");

  var header=new DockPanel();
  closeBtn=IconButton("close","Закрыть выбор языка",()=>HidePopover());
  DockPanel.SetDock(closeBtn,Dock.Right);
  header.Children.Add(closeBtn);
  var titleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  headingIcon.Margin=new(0,0,7,0);
  titleRow.Children.Add(headingIcon);
  titleRow.Children.Add(heading);
  header.Children.Add(titleRow);
  body.Children.Add(header);
  body.Children.Add(modeRow);
  body.Children.Add(packages);
  favoritesSection.Children.Add(favoritesLabel);
  favoritesSection.Children.Add(favoritesRow);
  body.Children.Add(favoritesSection);

  var columns=new Grid{Margin=new(0,11,0,0)};
  columns.ColumnDefinitions.Add(new ColumnDefinition());
  columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new(10)});
  columns.ColumnDefinitions.Add(new ColumnDefinition());
  sourceScroll.Content=sourceList;
  targetScroll.Content=targetList;
  var leftCol=new StackPanel();
  leftCol.Children.Add(sourceHeader);leftCol.Children.Add(sourceScroll);
  var rightCol=new StackPanel();
  rightCol.Children.Add(targetHeader);rightCol.Children.Add(targetScroll);
  Grid.SetColumn(rightCol,2);
  columns.Children.Add(leftCol);columns.Children.Add(rightCol);
  body.Children.Add(columns);

  card=new Border {
   CornerRadius=new(14),BorderThickness=new(1),Child=body,Margin=new(6,8,6,8),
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
  var root=new Grid();
  root.Children.Add(card);
  root.Children.Add(topCaret);
  root.Children.Add(bottomCaret);
  Content=root;

  handle=new WindowInteropHelper(this).EnsureHandle();
  SetWindowLongPtr(handle,-20,GetWindowLongPtr(handle,-20)|0x08000000|0x80);
 }

 internal void Open(Rect anchorPill,Rect overlayRect,string directionMode,string sourceCode,string targetCode,
  string detectedCode,string[] favoritePairs,bool supportsDetection,bool light) {
  isLight=light;
  ApplyColors(light);
  string activeSource=directionMode==TranslatorLanguages.Fixed?sourceCode:detectedCode;
  string activeTarget=string.IsNullOrEmpty(targetCode)?"en":targetCode;

  modeRow.Children.Clear();
  modeRow.Children.Add(ModeChip("Автопара RU ↔ EN",directionMode==TranslatorLanguages.Legacy,
   ()=>Select(new(TranslatorLanguages.Legacy,"ru","en"))));
  if(supportsDetection) {
   modeRow.Children.Add(ModeChip("Определить",directionMode==TranslatorLanguages.Detect,
    ()=>Select(new(TranslatorLanguages.Detect,null,activeTarget))));
  }
  string swapFrom=activeSource??(activeTarget=="ru"?"en":"ru");
  if(swapFrom!=activeTarget) {
   var swapBtn=ModeChip(null,false,()=>Select(new(TranslatorLanguages.Fixed,activeTarget,swapFrom)),"swap","Поменять");
   modeRow.Children.Add(swapBtn);
  }

  favoritesRow.Children.Clear();
  var validFavorites=(favoritePairs??Array.Empty<string>())
   .Select(item=>item?.Split(':'))
   .Where(parts=>parts is {Length:2}&&parts[0]!=parts[1]&&TranslatorLanguages.Find(parts[0])!=null&&TranslatorLanguages.Find(parts[1])!=null)
   .Take(8).ToArray();
  favoritesSection.Visibility=validFavorites.Length>0?Visibility.Visible:Visibility.Collapsed;
  foreach(var parts in validFavorites) {
   bool current=directionMode==TranslatorLanguages.Fixed&&parts[0]==sourceCode&&parts[1]==targetCode;
   string from=parts[0],to=parts[1];
   var chip=ModeChip($"{from.ToUpperInvariant()} → {to.ToUpperInvariant()}",current,
    ()=>Select(new(TranslatorLanguages.Fixed,from,to)));
   chip.ToolTip=$"{TranslatorLanguages.Find(from).Name} → {TranslatorLanguages.Find(to).Name}";
   favoritesRow.Children.Add(chip);
  }

  Width=ImageMode?448:386;
  packages.Children.Clear();
  packages.Visibility=ImageMode?Visibility.Visible:Visibility.Collapsed;
  var missing=TranslatorLanguages.Catalog.Where(l=>!OcrPackages.Ready(l.Code)).Select(l=>l.Code).ToArray();
  var savedState=OcrPackages.LoadDownloadState();
  var failedCodes=savedState?.FailedCodes?.Keys.Where(c=>missing.Contains(c)).ToArray()??[];
  var note=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new(2,5,0,5),Foreground=sourceHeader.Foreground};
  var automatic=new TranslatorLanguageChange(TranslatorLanguages.Detect,null,activeTarget);
  if(ImageMode){
   packages.Children.Add(note);
   if(failedCodes.Length>0) {
    string failedNames=string.Join(", ",failedCodes.Select(c=>TranslatorLanguages.Find(c)?.Name??c));
    note.Text=$"⚠ Не удалось загрузить ранее: {failedNames}.";
   } else {
    note.Text=missing.Length==0?"Все языки OCR установлены.":"Не знаете язык на картинке? Можно установить все недостающие пакеты.";
   }
   if(CheckPackages!=null){
    var pkgBtns=new WrapPanel();
    var all=ModeChip(null,false,()=>Fetch(missing,automatic),missing.Length==0?"check":"download",
     missing.Length==0?"Проверить на всех языках":"Загрузить все и проверить · "+OcrPackages.Size(missing));
    pkgBtns.Children.Add(all);
    if(failedCodes.Length>0) {
     var retryFailed=ModeChip($"Повторить неудачные ({failedCodes.Length})",false,()=>Fetch(failedCodes,automatic));
     pkgBtns.Children.Add(retryFailed);
    }
    packages.Children.Add(pkgBtns);
   }
  }
  async void Fetch(string[] codes,TranslatorLanguageChange next){
   if(download!=null)return;
   if(codes.Length==0){Hide();CheckPackages(next);return;}
   var pre=OcrPackages.CheckPreflight(codes);
   if(!pre.Ok){note.Text="⚠ "+pre.Summary;return;}
   using var work=new CancellationTokenSource();
   download=work;
   var cancel=ModeChip("Отменить загрузку",false,()=>work.Cancel());
   packages.Children.Add(cancel);
   var doneCodes=new List<string>();
   var failures=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   try{
    note.Text=pre.Summary;
    int i=0;
    foreach(string code in codes){
     string prefix=$"{++i}/{codes.Length} · {TranslatorLanguages.Find(code).Name} · ";
     note.Text=prefix+"Подготовка…";
     try {
      await OcrPackages.Install(code,new Progress<string>(s=>{if(download==work)note.Text=prefix+s;}),work.Token);
      doneCodes.Add(code);
     }catch(OperationCanceledException) {
      foreach(string rest in codes.Skip(i-1))failures[rest]="Отменено";
      throw;
     }catch(Exception ex) {
      failures[code]=ex.Message;
      note.Text=$"{prefix}Ошибка: {ex.Message}";
     }
    }
    if(failures.Count>0) {
     OcrPackages.SaveDownloadState(new OcrDownloadState([],failures,doneCodes.ToArray(),DateTime.UtcNow));
     note.Text=$"Установлено {doneCodes.Count} из {codes.Length}. Ошибка в {failures.Count} пакетах — можно нажать «Повторить неудачные».";
     var retryNow=ModeChip($"Повторить неудачные ({failures.Count})",false,()=>Fetch(failures.Keys.ToArray(),next));
     packages.Children.Add(retryNow);
    } else {
     OcrPackages.ClearDownloadState();
     if(IsVisible&&!work.IsCancellationRequested){Hide();CheckPackages(next);}
    }
   }catch(OperationCanceledException){
    if(failures.Count>0)OcrPackages.SaveDownloadState(new OcrDownloadState(failures.Keys.ToArray(),failures,doneCodes.ToArray(),DateTime.UtcNow));
    note.Text="Загрузка приостановлена. Прогресс сохранён.";
   }
   catch(Exception e){
    note.Text="Ошибка загрузки · "+e.Message;
   }
   finally{packages.Children.Remove(cancel);download=null;}
  }
  sourceList.Children.Clear();
  targetList.Children.Clear();
  foreach(var lang in TranslatorLanguages.Catalog) {
   string code=lang.Code;
   bool isSrc=directionMode==TranslatorLanguages.Fixed&&code==sourceCode;
   bool isDet=directionMode!=TranslatorLanguages.Fixed&&code==detectedCode;
   var srcBtn=LanguageItem(lang,isSrc,isDet,light,()=>{
    string nextTarget=activeTarget==code?(sourceCode is {Length:>0}&&sourceCode!=code?sourceCode:code=="ru"?"en":"ru"):activeTarget;
    Select(new(TranslatorLanguages.Fixed,code,nextTarget));
   });
   if(ImageMode&&missing.Contains(code)){
    var row=new DockPanel();
    var get=IconButton("download",$"Загрузить OCR · {lang.Name} · {OcrPackages.Size([code])}",()=>{
     var target=activeTarget==code?(code=="ru"?"en":"ru"):activeTarget;
     Fetch([code],new(TranslatorLanguages.Fixed,code,target));
    });
    get.Background=Brush(light?"#EDE6FF":"#352B50");
    get.Foreground=Brush(light?"#6333BC":"#CEB6FF");
    get.Margin=new(3,0,0,3);
    DockPanel.SetDock(get,Dock.Right);
    row.Children.Add(get);row.Children.Add(srcBtn);sourceList.Children.Add(row);
   }else sourceList.Children.Add(srcBtn);

   bool isTgt=directionMode!=TranslatorLanguages.Legacy&&code==activeTarget;
   var tgtBtn=LanguageItem(lang,isTgt,false,light,()=>{
    if(directionMode==TranslatorLanguages.Detect) {
     Select(new(TranslatorLanguages.Detect,null,code));
     return;
    }
    string baseSource=directionMode==TranslatorLanguages.Fixed&&!string.IsNullOrEmpty(sourceCode)
     ?sourceCode:(!string.IsNullOrEmpty(detectedCode)?detectedCode:(code=="ru"?"en":"ru"));
    string nextSource=baseSource==code?(activeTarget!=code?activeTarget:code=="ru"?"en":"ru"):baseSource;
    Select(new(TranslatorLanguages.Fixed,nextSource,code));
   });
   targetList.Children.Add(tgtBtn);
  }

  bool wasVisible=IsVisible;
  if(!wasVisible) {
   Opacity=SystemParameters.ClientAreaAnimation?0:1;
   Show();
  }
  UpdateLayout();
  PositionRelative(anchorPill,overlayRect);
  if(!wasVisible&&SystemParameters.ClientAreaAnimation) {
   BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(110)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  }
 }

 internal void HidePopover() {
  download?.Cancel();
  if(!IsVisible)return;
  Hide();
  onClose?.Invoke();
 }

 void Select(TranslatorLanguageChange change) {
  download?.Cancel();
  Hide();
  onChange(change);
 }

 void ApplyColors(bool light) {
  var surface=Brush(light?"#FFFFFF":"#181A24");
  var border=Brush(light?"#8D6AD8":"#8A72CE");
  var fg=Brush(light?"#212133":"#F4F4FB");
  var muted=Brush(light?"#62657A":"#A8ADBF");
  var secondary=Brush(light?"#EDEDF6":"#232635");
  card.Background=surface;
  card.BorderBrush=border;
  topCaret.Fill=bottomCaret.Fill=surface;
  topCaret.Stroke=bottomCaret.Stroke=border;
  System.Windows.Documents.TextElement.SetForeground(body,fg);
  System.Windows.Documents.TextElement.SetForeground(headingIcon,Brush(light?"#6841C7":"#BDA9FF"));
  heading.Foreground=fg;
  favoritesLabel.Foreground=sourceHeader.Foreground=targetHeader.Foreground=muted;
  closeBtn.Foreground=fg;
  closeBtn.Background=secondary;
  Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=BuildThinScrollBarStyle(light);
 }
 internal static Style BuildThinScrollBarStyle(bool light) {
  string thumb=light?"#C6C4D8":"#3D4157";
  string xaml=$"""
   <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ScrollBar">
    <Setter Property="Width" Value="7"/>
    <Setter Property="MinWidth" Value="7"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template">
     <Setter.Value>
      <ControlTemplate TargetType="ScrollBar">
       <Grid Background="Transparent">
        <Track Name="PART_Track" IsDirectionReversed="True">
         <Track.Thumb>
          <Thumb>
           <Thumb.Template>
            <ControlTemplate TargetType="Thumb">
             <Border CornerRadius="3" Background="{thumb}" Margin="1,2,1,2"/>
            </ControlTemplate>
           </Thumb.Template>
          </Thumb>
         </Track.Thumb>
        </Track>
       </Grid>
      </ControlTemplate>
     </Setter.Value>
    </Setter>
   </Style>
   """;
  return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
 }

 Button ModeChip(string caption,bool selected,Action click,string iconName=null,string iconText=null) {
  var btn=MakeChipButton(selected,isLight);
  if(iconName!=null)btn.Content=TranslatorIcons.WithText(iconName,iconText??"",13,12,selected,gap:5);
  else btn.Content=new TextBlock{Text=caption,FontSize=12,FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal};
  btn.Margin=new(0,0,5,5);
  btn.Padding=new(9,4,9,4);
  if(caption!=null)AutomationProperties.SetName(btn,caption);
  else if(iconText!=null)AutomationProperties.SetName(btn,iconText);
  btn.Click+=(_,_)=>click();
  return btn;
 }

 static Button LanguageItem(TranslatorLanguage lang,bool selected,bool detected,bool light,Action click) {
  var btn=MakeChipButton(selected,light);
  btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  btn.Margin=new(0,0,0,3);
  btn.Padding=new(7,5,7,5);
  var row=new DockPanel();
  if(selected) {
   var check=TranslatorIcons.Create("check",12);
   DockPanel.SetDock(check,Dock.Right);
   row.Children.Add(check);
  }else if(detected) {
   var badge=new TextBlock{Text="авто",FontSize=10,Opacity=.75,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(badge,Dock.Right);
   row.Children.Add(badge);
  }
  var code=new TextBlock {
   Text=lang.Code.ToUpperInvariant(),FontSize=11,FontWeight=FontWeights.SemiBold,Width=26,
   Foreground=Brush(light?(selected?"#5634B0":"#6E7188"):(selected?"#D6C7FF":"#8D92A8")),
   VerticalAlignment=VerticalAlignment.Center
  };
  DockPanel.SetDock(code,Dock.Left);
  row.Children.Add(code);
  row.Children.Add(new TextBlock {
   Text=lang.Name,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,
   FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal,
   VerticalAlignment=VerticalAlignment.Center
  });
  btn.Content=row;
  AutomationProperties.SetName(btn,$"{lang.Name} ({lang.Code})");
  btn.Click+=(_,_)=>click();
  return btn;
 }

 static Button MakeChipButton(bool selected,bool light) {
  var bg=Brush(light?(selected?"#EAE0FF":"#F2F2FA"):(selected?"#3A3059":"#232635"));
  var fg=Brush(light?(selected?"#46249E":"#25263B"):(selected?"#EAE2FF":"#E4E5F2"));
  var borderBrush=Brush(light?(selected?"#9A7EE0":"#E0E0EE"):(selected?"#9278D8":"#303448"));
  var btn=new Button{Background=bg,Foreground=fg,BorderBrush=borderBrush,BorderThickness=new(1),MinHeight=27};
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
  border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
  border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(BorderBrushProperty));
  border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(BorderThicknessProperty));
  border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(PaddingProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));
  cp.SetValue(HorizontalAlignmentProperty,new TemplateBindingExtension(HorizontalContentAlignmentProperty));
  cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(cp);
  var tpl=new ControlTemplate(typeof(Button)){VisualTree=border};
  var hover=new Trigger{Property=IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(OpacityProperty,.86));
  var focused=new Trigger{Property=IsKeyboardFocusedProperty,Value=true};
  focused.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(2)));
  tpl.Triggers.Add(hover);
  tpl.Triggers.Add(focused);
  btn.Template=tpl;
  return btn;
 }

 static Button IconButton(string iconName,string tip,Action click) {
  var btn=new Button{Width=26,Height=26,Padding=new(0),BorderThickness=new(0),ToolTip=tip};
  btn.Content=TranslatorIcons.Create(iconName,13);
  AutomationProperties.SetName(btn,tip);
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
  border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));
  cp.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
  cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(cp);
  var tpl=new ControlTemplate(typeof(Button)){VisualTree=border};
  var hover=new Trigger{Property=IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(OpacityProperty,.8));
  tpl.Triggers.Add(hover);
  btn.Template=tpl;
  btn.Click+=(_,_)=>click();
  return btn;
 }

 void PositionRelative(Rect pill,Rect overlayRect) {
  var dpi=VisualTreeHelper.GetDpi(this);
  int pillCenterX=(int)Math.Round((pill.Left+pill.Width/2.0)*dpi.DpiScaleX);
  int anchorBottom=(int)Math.Round(pill.Bottom*dpi.DpiScaleY);
  int anchorTop=(int)Math.Round(pill.Top*dpi.DpiScaleY);
  if(!ScreenWorkArea.TryGetWorkAreaForPoint(pillCenterX,anchorBottom,out var work,out double targetScaleX)||!GetWindowRect(handle,out var actual))return;
  int overlayLeftPx=(int)Math.Round(overlayRect.Left*dpi.DpiScaleX);
  var anchorPx=new PixelRect(overlayLeftPx,anchorTop,pillCenterX*2-overlayLeftPx,anchorBottom);
  var placed=ScreenWorkArea.ClampPopup(work,anchorPx,actual.Right-actual.Left,actual.Bottom-actual.Top,targetScaleX,preferAbove:false,gapPx:2,horizontalOffsetPx:0);
  double caretLeftDip=Math.Clamp((pillCenterX-placed.X)/targetScaleX-8,22,Math.Max(22,ActualWidth-38));
  topCaret.Visibility=placed.PlacedAbove?Visibility.Collapsed:Visibility.Visible;
  bottomCaret.Visibility=placed.PlacedAbove?Visibility.Visible:Visibility.Collapsed;
  topCaret.Margin=new(caretLeftDip,1,0,0);
  bottomCaret.Margin=new(caretLeftDip,0,0,1);
  SetWindowPos(handle,new IntPtr(-1),placed.X,placed.Y,placed.Width,placed.Height,0x0010);
 }

 static SolidColorBrush Brush(string color) {
  var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
  brush.Freeze();
  return brush;
 }
 [StructLayout(LayoutKind.Sequential)]readonly record struct NativePoint(int X,int Y);
 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr position,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern nint GetWindowLongPtr(IntPtr window,int index);
 [DllImport("user32.dll")]static extern nint SetWindowLongPtr(IntPtr window,int index,nint value);
}
