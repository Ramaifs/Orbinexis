using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Studio;

internal static class TranslatorImageRenderer {
 static readonly Typeface DefaultTypeface=new(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Medium,FontStretches.Normal);

 internal static byte[] Render(BitmapSource source,IReadOnlyList<ScreenTranslatedBlock> blocks) {
  if(source==null)throw new ArgumentNullException(nameof(source));
  int w=source.PixelWidth,h=source.PixelHeight;
  if(w<=0||h<=0)return TranslatorOcr.EncodeBitmapSourceAsPng(source,false);
  if(blocks==null||blocks.Count==0)return TranslatorOcr.EncodeBitmapSourceAsPng(source,false);

  var bgra=source.Format==PixelFormats.Bgra32?source:new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
  int stride=w*4;
  var pixels=new byte[h*stride];
  bgra.CopyPixels(pixels,stride,0);

  var visual=new DrawingVisual();
  using(var dc=visual.RenderOpen()) {
   dc.DrawImage(source,new Rect(0,0,w,h));

   foreach(var item in blocks) {
    if(item==null||string.IsNullOrWhiteSpace(item.Translated))continue;
    var b=item.Source;
    var colors=TranslatorLiveStabilizer.SampleAdaptiveColors(pixels,w,h,stride,b);
    var opaqueBg=Color.FromArgb(255,colors.Background.R,colors.Background.G,colors.Background.B);
    var bgBrush=new SolidColorBrush(opaqueBg);bgBrush.Freeze();
    var fgBrush=new SolidColorBrush(colors.Foreground);fgBrush.Freeze();
    var penBrush=new SolidColorBrush(colors.Border);penBrush.Freeze();
    var pen=new Pen(penBrush,1.0);pen.Freeze();

    double padX=Math.Clamp(b.Height*0.12,4,10);
    double padY=Math.Clamp(b.Height*0.08,3,7);
    double boxX=Math.Max(2,b.X-padX);
    double boxY=Math.Max(2,b.Y-padY);
    double targetW=Math.Max(b.Width+padX*2,Math.Min(w-boxX-2,b.Width*1.16+padX*2));
    double boxW=Math.Clamp(targetW,Math.Min(w-4,44),Math.Max(20,w-boxX-2));
    double baseH=Math.Max(22,b.Height+padY*2);

    double innerW=Math.Max(20,boxW-padX*2);
    int srcLines=Math.Max(1,item.Source.Text.Split('\n').Length);
    int trLines=Math.Max(1,item.Translated.Split('\n').Length);
    int estLines=Math.Max(srcLines,trLines);
    if(estLines==1&&b.Height>=46&&item.Source.Text.Length>=24)
     estLines=Math.Max(2,(int)Math.Round(b.Height/34.0));
    double lineH=b.Height/Math.Max(1,estLines);
    double maxFont=Math.Clamp(lineH*0.76,12,36);
    double minFont=Math.Clamp(Math.Min(11,lineH*0.36),9.5,12);
    FormattedText best=null;
    for(double fs=maxFont;fs>=minFont;fs-=Math.Max(0.8,(maxFont-minFont)/10.0)) {
     var ft=BuildText(item.Translated.Trim(),fs,fgBrush,innerW);
     best=ft;
     if(ft.Height<=baseH-padY*1.2&&ft.WidthIncludingTrailingWhitespace<=innerW+1)break;
    }
    best??=BuildText(item.Translated.Trim(),minFont,fgBrush,innerW);

    double boxH=Math.Max(baseH,best.Height+padY*2);
    if(boxY+boxH>h-2)boxY=Math.Max(2,h-2-boxH);
    boxH=Math.Min(boxH,Math.Max(18,h-boxY-2));

    double radius=Math.Clamp(Math.Min(boxW,boxH)*0.16,3,8);
    dc.DrawRoundedRectangle(bgBrush,pen,new Rect(boxX,boxY,boxW,boxH),radius,radius);

    double textX=boxX+padX;
    double textY=boxY+Math.Max(padY*0.6,(boxH-best.Height)/2.0);
    dc.PushClip(new RectangleGeometry(new Rect(boxX+1,boxY+1,Math.Max(1,boxW-2),Math.Max(1,boxH-2))));
    dc.DrawText(best,new Point(textX,textY));
    dc.Pop();
   }
  }

  var rtb=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
  rtb.Render(visual);
  rtb.Freeze();
  var encoder=new PngBitmapEncoder();
  encoder.Frames.Add(BitmapFrame.Create(rtb));
  using var ms=new MemoryStream();
  encoder.Save(ms);
  return ms.ToArray();
 }

 static FormattedText BuildText(string text,double fontSize,Brush foreground,double maxWidth) {
  var ft=new FormattedText(
   text,
   CultureInfo.CurrentUICulture,
   FlowDirection.LeftToRight,
   DefaultTypeface,
   fontSize,
   foreground,
   1.0) {
   MaxTextWidth=Math.Max(16,maxWidth),
   Trimming=TextTrimming.CharacterEllipsis
  };
  return ft;
 }
}
