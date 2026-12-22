using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Data;
using System.Globalization;
using Microsoft.Win32;
namespace Studio;

public sealed class ItemLabelConverter : IValueConverter {
 public object Convert(object value,Type type,object parameter,CultureInfo culture)
  =>value?.GetType().GetProperty("Label")?.GetValue(value)?.ToString()
   ??value?.GetType().GetProperty("Name")?.GetValue(value)?.ToString()
   ??value?.ToString()??"";
 public object ConvertBack(object value,Type type,object parameter,CultureInfo culture)=>Binding.DoNothing;
}

public static class StudioTheme {
 static readonly Lazy<ResourceDictionary> Resources=new(()=>new ResourceDictionary{Source=new Uri("/Studio;component/OrbinexisTheme.xaml",UriKind.Relative)});
 public static readonly DependencyProperty HasFieldErrorProperty=DependencyProperty.RegisterAttached(
  "HasFieldError",typeof(bool),typeof(StudioTheme),new FrameworkPropertyMetadata(false));
 public static bool GetHasFieldError(DependencyObject control)=>(bool)control.GetValue(HasFieldErrorProperty);
 public static void SetHasFieldError(DependencyObject control,bool value)=>control.SetValue(HasFieldErrorProperty,value);
 internal static void UseSwitch(params CheckBox[] controls) {
  foreach(var control in controls)control.SetResourceReference(FrameworkElement.StyleProperty,"OrbitSwitch");
 }
 internal static StudioPalette BasePalette {
  get {
   var preferences=StudioPreferences.Current;
   return StudioPalettes.Resolve(preferences.Theme,preferences.CustomPalette,preferences.Theme=="system"&&SystemIsLight());
  }
 }
 internal static StudioPalette Palette {get;private set;}
 public static bool IsLight=>Palette?.IsLight??false;
 public static event Action Changed;
 static bool watchingSystem;
 public static bool SystemIsLight()=>Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize") is { } key?ReadSystemTheme(key):false;
 static bool ReadSystemTheme(RegistryKey key){using(key)return key.GetValue("AppsUseLightTheme") is int value&&value!=0;}
 public static void SetTheme(string mode){StudioPreferences.Current.Update(theme:mode);Refresh();}
 static void ResolvePalette() {
  var palette=BasePalette;
  Palette=palette with {Accent=StudioPreferences.Current.AccentOverride??palette.Accent};
 }
 public static void Refresh() {
  ResolvePalette();
  foreach(Window window in Application.Current.Windows)
   if(window.Resources.MergedDictionaries.Contains(Resources.Value)){ApplyPalette(window);StudioV31Theme.RefreshPalette(window);}
  Changed?.Invoke();
 }
 public static SolidColorBrush Brush(string color)=>(SolidColorBrush)new BrushConverter().ConvertFromString(color);
 public static DrawingBrush DotGrid() {
  var dots=new DrawingBrush(new GeometryDrawing(Brush(Palette.Border),null,new EllipseGeometry(new Point(2,2),0.7,0.7))){
   TileMode=TileMode.Tile,Viewport=new Rect(0,0,18,18),ViewportUnits=BrushMappingMode.Absolute,Stretch=Stretch.None
  };
  dots.Freeze();
  return dots;
 }
 public static void Toggle(Window window) {
  SetTheme(IsLight?"dark":"light");
  if(!window.IsLoaded)ApplyPalette(window);
 }
 internal static void ApplyPaletteIfNeeded(Window window) {
  ApplyPalette(window);
  StudioV31Theme.RefreshPalette(window);
 }
#pragma warning disable WPF0001
 static void ApplyPalette(Window window) {
  window.ThemeMode=IsLight?ThemeMode.Light:ThemeMode.Dark;
  var p=Palette;
  string selected=StudioColor.Mix(p.Control,p.Accent,.20);
  if(new[]{p.Text,p.Muted,p.Error}.Any(text=>StudioColor.Contrast(text,selected)<4.5))selected=p.Control;
  string[] surfaces=[..p.Surfaces,selected];
  string ContrastAccent(double ratio)=>surfaces.All(surface=>StudioColor.Contrast(p.Accent,surface)>=ratio)?p.Accent:p.Text;
  string outline=p.Border;
  for(int step=1;step<=10&&surfaces.Any(surface=>StudioColor.Contrast(outline,surface)<3);step++)
   outline=StudioColor.Mix(p.Border,p.Text,step/10d);
  void Set(object key,string color) {
   var brush=Brush(color);brush.Freeze();window.Resources[key]=brush;
  }
  Set("OrbitBackground",p.Background);Set("OrbitNavigation",p.Navigation);Set("OrbitSurface",p.Surface);
  Set("OrbitControl",p.Control);Set("OrbitStroke",p.Border);Set("OrbitControlStroke",outline);
  Set("OrbitText",p.Text);Set("OrbitMuted",p.Muted);Set("OrbitAccent",p.Accent);
  Set("OrbitCanvas",p.Canvas);Set("OrbitSelection",selected);Set("OrbitError",p.Error);
  string bannerStart=p.IsLight?StudioColor.Mix(p.Surface,p.Accent,.08):StudioColor.Mix(p.Surface,p.Accent,.05);
  if(StudioColor.Contrast(p.Text,bannerStart)<4.5||StudioColor.Contrast(p.Muted,bannerStart)<4.5)bannerStart=p.Surface;
  string bannerEnd=p.IsLight?p.Canvas:p.Background;
  var banner=new LinearGradientBrush(StudioColor.FromHex(bannerStart),StudioColor.FromHex(bannerEnd),135);
  banner.Freeze();window.Resources["OrbitHomeBanner"]=banner;
  string accentHi=StudioColor.Mix(p.Accent,p.IsLight?"#000000":"#FFFFFF",p.IsLight?0.08:0.16);
  var primaryBrush=new LinearGradientBrush(StudioColor.FromHex(accentHi),StudioColor.FromHex(p.Accent),135);
  primaryBrush.Freeze();window.Resources["OrbitPrimaryBrush"]=primaryBrush;
  string running=p.IsLight?"#13754E":"#51C796";
  Set("OrbitRuntimeActive",StudioColor.Contrast(running,p.Navigation)>=3?running:p.Text);
  Set("OrbitHomeStatusOk",StudioColor.Contrast(running,p.Surface)>=4.5?running:p.Text);
  string paused=p.IsLight?"#895000":"#E0B665";
  Set("OrbitRuntimePaused",StudioColor.Contrast(paused,p.Navigation)>=3?paused:p.Text);
  Set("OrbitHomeStatusWarning",StudioColor.Contrast(paused,p.Surface)>=4.5?paused:p.Text);
  Set("OrbitFocus",ContrastAccent(4.5));Set("OrbitControlFocus",ContrastAccent(3));
  Set("OrbitAccentText",StudioColor.OnAccent(p.Accent));
  Set(SystemColors.HighlightBrushKey,selected);Set(SystemColors.HighlightTextBrushKey,p.Text);
  Set(SystemColors.InactiveSelectionHighlightBrushKey,selected);Set(SystemColors.InactiveSelectionHighlightTextBrushKey,p.Text);
 }
#pragma warning restore WPF0001
 public static void Apply(Window window,bool constrainToWorkArea=true) {
  ResolvePalette();
  if(!watchingSystem) {
   watchingSystem=true;
   SystemEvents.UserPreferenceChanged+=(_,_)=>{
    if(StudioPreferences.Current.Theme=="system")Application.Current?.Dispatcher.BeginInvoke(new Action(Refresh));
   };
  }
  window.FontFamily=new FontFamily("Segoe UI");window.FontSize=14;
  window.Resources.MergedDictionaries.Add(Resources.Value);
  window.SetResourceReference(Control.BackgroundProperty,"OrbitBackground");
  window.SetResourceReference(Control.ForegroundProperty,"OrbitText");
  ApplyPalette(window);
  StudioV31Theme.Apply(window);
  window.Loaded+=(_,_)=>{
   if(constrainToWorkArea) {
    var work=SystemParameters.WorkArea;
    window.MaxWidth=work.Width;
    window.MaxHeight=work.Height;
    if(!double.IsNaN(window.Width)&&window.Width>work.Width)window.Width=work.Width;
    if(!double.IsNaN(window.Height)&&window.Height>work.Height)window.Height=work.Height;
    if(window.MinWidth>work.Width)window.MinWidth=Math.Max(280,work.Width-24);
    if(window.MinHeight>work.Height)window.MinHeight=Math.Max(220,work.Height-24);
   }
   if(window.Content is StackPanel panel)window.Content=new ScrollViewer{Content=Detach(window,panel),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   FormatInstructions(window);
  };
 }
 static UIElement Detach(Window window,UIElement content){window.Content=null;return content;}
 static void FormatInstructions(DependencyObject node){
  if(node is TextBlock text && text.TextWrapping==TextWrapping.Wrap && text.Text.Length>90 && !text.Text.Contains(":\\") && !text.Text.Contains("http"))
   text.Text=System.Text.RegularExpressions.Regex.Replace(text.Text,@"(?<=[.!?]) +(?=[А-ЯA-Z«])","\n");
  foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())FormatInstructions(child);
 }

}

public sealed class ButtonTextSelector:DataTemplateSelector {
 readonly DataTemplate text=(DataTemplate)XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='{Binding}' TextWrapping='Wrap'/></DataTemplate>");
 public override DataTemplate SelectTemplate(object item,DependencyObject container)=>item is string?text:null;
}
